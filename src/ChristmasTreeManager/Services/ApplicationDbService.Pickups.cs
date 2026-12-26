using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Radzen;
using System.Data;
using System.Linq.Dynamic.Core;

namespace ChristmasTreeManager.Services;

public partial class ApplicationDbService
{
    public async Task<IQueryable<Registration>> GetRegistrations(Query? query = null)
    {
        await Require(Rights.PickupsRead, Rights.PickupsExport);
        // Straße und Annahmestelle gehören zu jeder Zeile, auch ohne „$expand“ in der Adresse.
        var items = _context.Active(configuration).Include(item => item.Street).Include(item => item.RegistrationPoint).AsQueryable();

        if (query is not null)
        {
            if (!string.IsNullOrEmpty(query.Expand))
            {
                var propertiesToExpand = query.Expand.Split(',');
                foreach (var p in propertiesToExpand)
                {
                    items = items.Include(p.Trim());
                }
            }

            ApplyQuery(ref items, query);
        }

        return await Task.FromResult(items.Select(Registration.FromEntity).AsQueryable());
    }

    public async Task<IQueryable<RegistrationExport>> GetRegistrationsForCollectionTour(string collectionTourId)
    {
        var current = await RequireTour(Rights.ToursRead, collectionTourId);
        return (await GetCollectionStreetGroups(collectionTourId, WithoutMail(current, Rights.ToursRead)))
            .SelectMany(street => street.Pickups).AsQueryable();
    }

    /// <summary>Beim Umfang „Zugeordnete Touren“ zeigt keine Tourausgabe die E-Mail.</summary>
    private static bool WithoutMail(Access current, string right) => current.ScopeOf(right) != Rights.AllTours;

    private async Task<List<CollectionStreetGroup>> GetCollectionStreetGroups(string collectionTourId, bool withoutMail, bool printMap = false)
    {
        var registrations = await _context.Active(configuration).AsNoTracking()
            .Where(item => item.Street.CollectionTourId == collectionTourId)
            .Include(item => item.Street)
            .OrderBy(item => item.Street.CollectionTourOrderNumber)
            .ThenBy(item => item.Street.Name)
            .ThenBy(item => item.StreetId)
            .ThenBy(item => item.Housenumber)
            .ThenBy(item => item.HousenumberPostfix)
            .ThenBy(item => item.Id)
            .ToListAsync();

        return registrations.GroupBy(item => new { item.StreetId, item.Street.CollectionTourOrderNumber, item.Street.Name })
            .Select(group => new CollectionStreetGroup(group.Key.StreetId, group.Key.CollectionTourOrderNumber, group.Key.Name,
                group.Select(r => RegistrationExport.FromEntity(r, printMap)).Select(pickup =>
                {
                    if (withoutMail) pickup.Mail = string.Empty;
                    return pickup;
                }).ToList()))
            .ToList();
    }

    public async Task<Registration?> GetRegistrationById(string id)
    {
        await Require(Rights.PickupsEdit);
        var items = _context.Active(configuration)
            .Include(i => i.Street)
            .Include(i => i.RegistrationPoint)
            .Where(i => i.Id == id)
            .AsNoTracking();

        var itemToReturn = items.FirstOrDefault();
        if (itemToReturn is null) return null;

        return await Task.FromResult(Registration.FromEntity(itemToReturn));
    }

    /// <summary>
    /// Alle Abholungen für die Liste. Straße, deren Sammeltour und Annahmestelle werden ausdrücklich geladen,
    /// ohne Änderungsverfolgung, damit die Tour dem Stand der Datenbank entspricht.
    /// </summary>
    public async Task<List<PickupRow>> GetPickupRows(CancellationToken cancellationToken = default)
    {
        await Require(Rights.PickupsRead);
        var entities = await PickupQuery().ToListAsync(cancellationToken);
        return entities.Select(PickupRow.FromEntity).ToList();
    }

    /// <summary>
    /// Eine Abholung mit ihrer Tour, frisch gelesen; <c>null</c>, wenn es die ID nicht gibt. Mit „Abholungen erfassen“
    /// allein nur Abholungen, die das Konto in dieser Sitzung erfasst hat, für die Meldung nach dem Speichern.
    /// </summary>
    public async Task<PickupRow?> GetPickupRowById(string id, CancellationToken cancellationToken = default)
    {
        var current = await Require(Rights.PickupsRead, Rights.PickupsCreate);
        if (!current.Has(Rights.PickupsRead) && !_createdInSession.Contains(id)) throw new AccessDeniedException(current.DeniedText(Rights.PickupsRead));
        var entity = await PickupQuery().FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
        return entity is null ? null : PickupRow.FromEntity(entity);
    }

    internal async Task<PickupPage> SearchAsync(PickupListCriteria criteria, int page)
    {
        await Require(Rights.PickupsRead);
        return await PickupSearch.Load(_context, configuration, criteria, page);
    }

    private IQueryable<RegistrationEntity> PickupQuery()
    {
        return _context.Active(configuration)
            .AsNoTracking()
            .Include(i => i.Street).ThenInclude(s => s.CollectionTour)
            .Include(i => i.RegistrationPoint);
    }

    public async Task<Registration> CreateRegistration(string user, Registration registration)
    {
        await Require(Rights.PickupsCreate);
        var entity = registration.ToEntity();
        ActionSeason.RequireCurrent(configuration, entity.RegistrationDate);
        entity.CreatedBy = user;
        entity.CreatedAt = DateTime.UtcNow;
        entity.UpdatedBy = string.Empty;
        entity.UpdatedAt = DateTime.UtcNow;
        var change = _context.Record(entity, user, "Anmeldung angelegt");

        try
        {
            await using var tx = _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync() : null;
            await ActionSeason.RequireOpen(_context, [ActionSeason.Year(entity.RegistrationDate)]);
            _context.Registrations.Add(entity);
            _context.SaveChanges();
            if (tx != null) await tx.CommitAsync();
        }
        catch
        {
            _context.Entry(change).State = EntityState.Detached;
            _context.Entry(entity).State = EntityState.Detached;
            throw;
        }

        // FromEntity reads the street and registration point; load them in case they were not tracked by this context.
        _context.Entry(entity).Reference(e => e.Street).Load();
        _context.Entry(entity).Reference(e => e.RegistrationPoint).Load();
        updates?.Publish();
        _createdInSession.Add(entity.Id);

        return Registration.FromEntity(entity);
    }

    public async Task<Registration> UpdateRegistration(string user, string id, Registration registration)
    {
        await Require(Rights.PickupsEdit);
        await using var tx = _context.Database.CurrentTransaction == null
            ? await _context.Database.BeginTransactionAsync() : null;
        await ActionSeason.RequireOpen(_context, [ActionSeason.Year(registration.RegistrationDate)]);
        ActionSeason.RequireCurrent(configuration, registration.RegistrationDate);
        var itemToUpdate = await _context.Active(configuration).AsNoTracking().SingleOrDefaultAsync(i => i.Id == id);
        if (itemToUpdate == null || itemToUpdate.EditVersion != registration.EditVersion)
            throw new DbUpdateConcurrencyException("Diese Abholung wurde inzwischen geändert.");
        var cached = _context.Registrations.Local.FirstOrDefault(r => r.Id == id);
        if (cached != null) _context.Entry(cached).State = EntityState.Detached;
        var entryToUpdate = _context.Attach(itemToUpdate);
        entryToUpdate.Entity.EditVersion = Guid.NewGuid();
        entryToUpdate.Entity.RegistrationPointId = registration.RegistrationPointId!;
        entryToUpdate.Entity.RegistrationDate = registration.RegistrationDate;
        entryToUpdate.Entity.Customer = registration.Customer!;
        if (itemToUpdate.StreetId != registration.StreetId || itemToUpdate.Housenumber != registration.Housenumber ||
            itemToUpdate.HousenumberPostfix != registration.HousenumberPostfix)
        {
            entryToUpdate.Entity.PickupLatitude = null;
            entryToUpdate.Entity.PickupLongitude = null;
            entryToUpdate.Property(r => r.PickupLatitude).IsModified = true;
            entryToUpdate.Property(r => r.PickupLongitude).IsModified = true;
        }
        entryToUpdate.Entity.StreetId = registration.StreetId!;
        entryToUpdate.Entity.Housenumber = registration.Housenumber!.Value;
        entryToUpdate.Entity.HousenumberPostfix = registration.HousenumberPostfix;
        entryToUpdate.Entity.Phone = registration.Phone!;
        entryToUpdate.Entity.Mail = registration.Mail!;
        entryToUpdate.Entity.TreeCount = registration.TreeCount;
        entryToUpdate.Entity.Donation = registration.Donation;
        entryToUpdate.Entity.Comment = registration.Comment;
        entryToUpdate.Entity.UpdatedBy = user;
        entryToUpdate.Entity.UpdatedAt = DateTime.UtcNow;
        _context.ChangeTracker.DetectChanges();
        var fields = entryToUpdate.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name switch
        {
            nameof(RegistrationEntity.TreeCount) => "Baumzahl",
            nameof(RegistrationEntity.Customer) => "Name",
            nameof(RegistrationEntity.RegistrationDate) => "Datum",
            nameof(RegistrationEntity.RegistrationPointId) => "Annahmestelle",
            nameof(RegistrationEntity.DonationCents) => "Betrag",
            nameof(RegistrationEntity.Phone) or nameof(RegistrationEntity.Mail) => "Kontakt",
            nameof(RegistrationEntity.Comment) => "Hinweis",
            nameof(RegistrationEntity.StreetId) or nameof(RegistrationEntity.Housenumber) or nameof(RegistrationEntity.HousenumberPostfix) => "Adresse",
            _ => null
        }).Where(f => f != null).Distinct();
        var change = _context.Record(itemToUpdate, user, "Bearbeitet · " + string.Join(", ", fields.DefaultIfEmpty("Anmeldung")));
        try
        {
            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            registration.EditVersion = itemToUpdate.EditVersion;
            updates?.Publish();
        }
        finally
        {
            entryToUpdate.State = EntityState.Detached;
            _context.Entry(change).State = EntityState.Detached;
        }

        // FromEntity liest Straße und Annahmestelle. Dieser Kontext hat sie nicht unbedingt geladen, und nach einem Wechsel
        // gehören sie zur neuen Zuordnung: Die gespeicherte Abholung samt beider Beziehungen frisch lesen.
        var saved = await PickupQuery().FirstAsync(i => i.Id == id);
        return Registration.FromEntity(saved);
    }

    public async Task<Registration> DeleteRegistration(string id)
    {
        var actor = await Require(Rights.PickupsDelete);
        // FromEntity reads the street and registration point; load them with the registration, because this context may not track them.
        var itemToDelete = _context.Active(configuration)
            .Include(i => i.Street)
            .Include(i => i.RegistrationPoint)
            .FirstOrDefault(i => i.Id == id);

        if (itemToDelete is null)
        {
            throw new Exception("Item no longer available");
        }

        var change = _context.Record(itemToDelete, actor.UserName ?? actor.UserId ?? "Orga", "Anmeldung gelöscht");
        _context.Registrations.Remove(itemToDelete);
        try
        {
            _context.SaveChanges();
        }
        catch
        {
            _context.Entry(change).State = EntityState.Detached;
            _context.Entry(itemToDelete).State = EntityState.Unchanged;
            throw;
        }

        updates?.Publish();
        return Registration.FromEntity(itemToDelete);
    }
}

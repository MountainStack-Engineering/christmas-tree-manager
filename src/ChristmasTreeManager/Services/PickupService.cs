using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using Radzen;

namespace ChristmasTreeManager.Services;

internal sealed class PickupService(ApplicationDbContext context, AccessService access, IConfiguration? configuration, RunUpdates? updates) : DataService(context, access)
{
    // Abholungen, die dieses Konto in dieser Sitzung erfasst hat: Mit „Abholungen erfassen“ allein liest es nur diese.
    private readonly Dictionary<string, Guid> _createdInSession = new(StringComparer.Ordinal);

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

        var rows = (await items.AsNoTracking().ToListAsync()).Select(Registration.FromEntity).ToList();
        var paypal = await ExportPersonName.PayPalIds(_context, rows.Select(r => r.Id!));
        foreach (var row in rows) row.PayPalName = paypal.Contains(row.Id!);
        return rows.AsQueryable();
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

        var registration = Registration.FromEntity(itemToReturn);
        registration.Parts = await _context.RegistrationParts.AsNoTracking().Where(p => p.RegistrationId == id)
            .OrderBy(p => p.RegistrationDate).Select(p => new RegistrationBooking(p.RegistrationPoint.Name,
                p.RegistrationDate, p.TreeCount, p.DonationCents / 100m)).ToListAsync();
        return registration;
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
        if (!current.Has(Rights.PickupsRead) && !_createdInSession.ContainsKey(id)) throw new AccessDeniedException(current.DeniedText(Rights.PickupsRead));
        var entity = await PickupQuery().FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
        if (!current.Has(Rights.PickupsRead) && entity?.EditVersion != _createdInSession[id]) return null;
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
            .Include(i => i.Assignment).ThenInclude(a => a!.Tour)
            .Include(i => i.Street).ThenInclude(s => s.CollectionTour)
            .Include(i => i.RegistrationPoint);
    }

    public async Task<Registration> CreateRegistration(string user, Registration registration)
    {
        var current = await Require(Rights.PickupsCreate);
        var entity = registration.ToEntity();
        ActionSeason.RequireCurrent(configuration, entity.RegistrationDate);
        entity.CreatedBy = user;
        entity.CreatedAt = DateTime.UtcNow;
        entity.UpdatedBy = string.Empty;
        entity.UpdatedAt = DateTime.UtcNow;
        PickupChange? change = null;
        string? mergedId;
        Registration result;

        try
        {
            await using var tx = _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync() : null;
            await RegistrationMerge.LockAsync(_context);
            await ActionSeason.RequireOpen(_context, [ActionSeason.Year(entity.RegistrationDate)]);
            mergedId = await RegistrationMerge.TryMergeAsync(_context, entity, user);
            if (mergedId == null) _context.Registrations.Add(entity);
            change = _context.Record(entity, user, mergedId == null ? "Anmeldung angelegt" : "Anmeldung zusammengeführt");
            change.PickupId = mergedId ?? entity.Id;
            await _context.SaveChangesAsync();
            // Reine Erfassung darf beim Zusammenführen keine fremden Daten zurücklesen.
            result = mergedId != null && !current.Has(Rights.PickupsRead)
                ? registration : Registration.FromEntity(await PickupQuery().FirstAsync(i => i.Id == (mergedId ?? entity.Id)));
            if (tx != null) await tx.CommitAsync();
        }
        finally
        {
            DetachPart(entity.Id);
            if (change != null) _context.Entry(change).State = EntityState.Detached;
            _context.Entry(entity).State = EntityState.Detached;
        }

        updates?.Publish();
        if (mergedId == null) _createdInSession[entity.Id] = entity.EditVersion;
        else if (!current.Has(Rights.PickupsRead)) result.Id = null;
        result.Merged = mergedId != null;
        return result;
    }

    private void DetachPart(string id)
    {
        if (_context.RegistrationParts.Local.FirstOrDefault(p => p.Id == id) is { } part)
            _context.Entry(part).State = EntityState.Detached;
    }

    public async Task<Registration> UpdateRegistration(string user, string id, Registration registration)
    {
        await Require(Rights.PickupsEdit);
        await using var tx = _context.Database.CurrentTransaction == null
            ? await _context.Database.BeginTransactionAsync() : null;
        await RegistrationMerge.LockAsync(_context);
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
            await _context.RunAssignments.Where(a => a.RegistrationId == id).ExecuteDeleteAsync();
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
            var target = await RegistrationMerge.TryMergeAsync(_context, itemToUpdate, user, editing: true);
            if (target != null)
            {
                entryToUpdate.State = EntityState.Detached;
                await _context.PayPalImports.Where(p => p.RegistrationId == id).ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.OriginId, p => p.OriginId ?? id)
                    .SetProperty(p => p.RegistrationId, target));
                await _context.PickupChanges.Where(c => c.PickupId == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.PickupId, target));
                var removed = await _context.Registrations.Where(r => r.Id == id && r.EditVersion == registration.EditVersion
                    && r.CollectionRevision == itemToUpdate.CollectionRevision).ExecuteDeleteAsync();
                if (removed != 1) throw new DbUpdateConcurrencyException();
                change.PickupId = target;
                change.Action = "Nach Korrektur zusammengeführt";
            }
            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            registration.EditVersion = itemToUpdate.EditVersion;
            id = target ?? id;
            updates?.Publish();
        }
        finally
        {
            DetachPart(itemToUpdate.Id);
            entryToUpdate.State = EntityState.Detached;
            _context.Entry(change).State = EntityState.Detached;
        }

        // FromEntity liest Straße und Annahmestelle. Dieser Kontext hat sie nicht unbedingt geladen, und nach einem Wechsel
        // gehören sie zur neuen Zuordnung: Die gespeicherte Abholung samt beider Beziehungen frisch lesen.
        var saved = await PickupQuery().FirstAsync(i => i.Id == id);
        var result = Registration.FromEntity(saved);
        result.Merged = saved.Id != itemToUpdate.Id;
        return result;
    }

    public async Task<Registration> DeleteRegistration(string id, PickupRow? expected = null)
    {
        var actor = await Require(Rights.PickupsDelete);
        var active = _context.Active(configuration);
        var itemToDelete = await active.AsNoTracking().Include(r => r.Street).Include(r => r.RegistrationPoint)
            .SingleOrDefaultAsync(r => r.Id == id);
        if (itemToDelete is null || (expected is not null && expected.Id != id))
            throw new DbUpdateConcurrencyException();

        var version = expected?.EditVersion ?? itemToDelete.EditVersion;
        var revision = expected?.CollectionRevision ?? itemToDelete.CollectionRevision;
        await using var tx = await _context.Database.BeginTransactionAsync();
        await ActionSeason.RequireOpen(_context, [ActionSeason.Year(itemToDelete.RegistrationDate)]);
        var deleted = await active.Where(r => r.Id == id && r.EditVersion == version && r.CollectionRevision == revision)
            .ExecuteDeleteAsync();
        if (deleted != 1) throw new DbUpdateConcurrencyException();
        var change = _context.Record(itemToDelete, actor.UserName ?? actor.UserId ?? "Orga", "Anmeldung gelöscht");
        try
        {
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
        }
        finally { _context.Entry(change).State = EntityState.Detached; }

        var tracked = _context.Registrations.Local.FirstOrDefault(r => r.Id == id);
        if (tracked is not null) _context.Entry(tracked).State = EntityState.Detached;
        updates?.Publish();
        return Registration.FromEntity(itemToDelete);
    }
}

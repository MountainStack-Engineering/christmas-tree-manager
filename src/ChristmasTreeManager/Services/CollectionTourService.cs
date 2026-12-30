using System.Text.Json;
using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using Radzen;

namespace ChristmasTreeManager.Services;

internal sealed class CollectionTourService(ApplicationDbContext context, AccessService access, IConfiguration? configuration, RunUpdates? updates) : DataService(context, access)
{
    public async Task<IQueryable<CollectionTourEntity>> GetCollectionTourEntities()
    {
        var current = await Require(Rights.ToursRead);
        return InScope(_context.CollectionTours.AsQueryable(), ToursOf(current, Rights.ToursRead));
    }

    private static IQueryable<CollectionTourEntity> InScope(IQueryable<CollectionTourEntity> tours, IReadOnlySet<string>? scope)
    {
        if (scope is null) return tours;
        var ids = scope.ToArray();
        return tours.Where(tour => ids.Contains(tour.Id));
    }

    /// <summary>
    /// Die Tourliste mit „Sammeltouren lesen“, nur Touren im Umfang. Als Auswahl für Abholungen und Straßen nur Id und
    /// Name aller Touren: ohne „Sammeltouren lesen“ immer, mit <paramref name="forChoice"/> auch dann, wenn das Konto
    /// zusätzlich Touren lesen darf, sofern es „Straßen pflegen“ oder „Abholungen suchen und lesen“ hat. Die Rechte
    /// addieren sich, ein engerer Tourumfang verkleinert die Auswahl nicht. Der Zweck allein erteilt kein Recht.
    /// </summary>
    public async Task<IQueryable<CollectionTour>> GetCollectionTours(Query? query = null, bool forChoice = false)
    {
        var current = await Require(Rights.ToursRead, Rights.PickupsRead, Rights.StreetsMaintain);
        if (!current.Has(Rights.ToursRead) || (forChoice && (current.Has(Rights.PickupsRead) || current.Has(Rights.StreetsMaintain))))
        {
            var choices = await _context.CollectionTours.AsNoTracking().OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
                .Select(tour => new { tour.Id, tour.Name }).ToListAsync();
            return choices.Select(tour => new CollectionTour { Id = tour.Id, Name = tour.Name }).AsQueryable();
        }

        var items = InScope(_context.CollectionTours.AsQueryable(), ToursOf(current, Rights.ToursRead));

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

        return await Task.FromResult(items.Select(CollectionTour.FromEntity).AsQueryable());
    }

    public async Task<List<CollectionTourSummary>> GetCollectionTourSummaries()
    {
        var current = await Require(Rights.ToursRead);
        var active = _context.Active(configuration);
        var tours = await InScope(_context.CollectionTours.AsNoTracking(), ToursOf(current, Rights.ToursRead)).OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
            .Select(tour => new
            {
                Tour = tour,
                TreeCount = active.Where(r => (r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId) == tour.Id).Sum(item => (long)item.TreeCount)
            })
            .ToListAsync();

        return tours.Select(item => new CollectionTourSummary(CollectionTour.FromEntity(item.Tour),
            item.TreeCount)).ToList();
    }

    /// <summary>Das Tourdetail mit Kopf, Zählern und Abholungen; beim Umfang „Zugeordnete Touren“ ohne E-Mail.</summary>
    public async Task<CollectionTourDetail?> GetCollectionTourDetail(string id)
    {
        var current = await RequireTour(Rights.ToursRead, id);
        var tour = await GetCollectionTourById(id);
        if (tour is null) return null;

        var streetCount = await _context.Streets.CountAsync(street => street.CollectionTourId == id);
        return new(tour, streetCount, await GetCollectionStreetGroups(id, WithoutMail(current, Rights.ToursRead)));
    }

    /// <summary>
    /// Die Ausgabe einer Tour, für PDF mit „Tour als PDF ausdrucken“, für CSV und Excel mit „Sammellisten als Datei
    /// ausgeben“, jeweils nur für Touren im Umfang. Das PDF enthält weder Telefon noch E-Mail, die Dateien beim Umfang
    /// „Zugeordnete Touren“ keine E-Mail.
    /// </summary>
    public async Task<CollectionTourExport?> GetCollectionTourExport(string collectionTourId, CollectionTourOutput output)
    {
        var right = output == CollectionTourOutput.Pdf ? Rights.ToursPrint : Rights.ToursExport;
        var current = await RequireTour(right, collectionTourId);
        var tour = await GetCollectionTourById(collectionTourId);
        if (tour is null) return null;

        var pickups = (await GetCollectionStreetGroups(collectionTourId, WithoutMail(current, right),
            printMap: output == CollectionTourOutput.Pdf)).SelectMany(street => street.Pickups).ToList();
        var paypal = await ExportPersonName.PayPalIds(_context, pickups.Select(r => r.Id));
        foreach (var pickup in pickups)
        {
            pickup.PayPalName = paypal.Contains(pickup.Id);
            if (output == CollectionTourOutput.Pdf)
            {
                pickup.Phone = string.Empty;
                pickup.Mail = string.Empty;
            }
        }

        return CollectionTourExport.Create(tour, pickups);
    }

    /// <summary>Der Tourkopf für Tourdetail, Ausgabe und Bearbeitungsformular, mit „Sammeltouren lesen“ und nur im Umfang.</summary>
    public async Task<CollectionTour?> GetCollectionTourById(string id)
    {
        await RequireTour(Rights.ToursRead, id);
        var tour = await _context.CollectionTours.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
        return tour is null ? null : CollectionTour.FromEntity(tour);
    }

    public async Task<CollectionTour> CreateCollectionTour(string user, CollectionTour collectionTour)
    {
        await Require(Rights.ToursMaintain);
        ValidateTourName(collectionTour);
        var entity = collectionTour.ToEntity();
        entity.CreatedBy = user;
        entity.CreatedAt = DateTime.UtcNow;
        entity.UpdatedBy = string.Empty;
        entity.UpdatedAt = DateTime.UtcNow;

        try
        {
            _context.CollectionTours.Add(entity);
            await _context.SaveChangesAsync();
            updates?.Publish();
        }
        catch
        {
            _context.Entry(entity).State = EntityState.Detached;
            throw;
        }

        return CollectionTour.FromEntity(entity);
    }

    public async Task<CollectionTour> UpdateCollectionTour(string user, string id, CollectionTour collectionTour)
    {
        await Require(Rights.ToursMaintain);
        ValidateTourName(collectionTour);
        var item = await _context.CollectionTours.FirstOrDefaultAsync(tour => tour.Id == id)
            ?? throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");

        item.Name = collectionTour.Name!;
        item.Vehicle = collectionTour.Vehicle;
        item.Driver = collectionTour.Driver;
        item.TeamLeader = collectionTour.TeamLeader;
        item.Staff = collectionTour.Staff;
        item.UpdatedBy = user;
        item.UpdatedAt = DateTime.UtcNow;
        try
        {
            await _context.SaveChangesAsync();
            updates?.Publish();
        }
        catch
        {
            _context.Entry(item).State = EntityState.Detached;
            throw;
        }

        return CollectionTour.FromEntity(item);
    }

    private static void ValidateTourName(CollectionTour tour)
    {
        if (string.IsNullOrWhiteSpace(tour.Name))
            throw new ArgumentException("Geben Sie einen Namen ein.", nameof(tour));
        tour.Name = tour.Name.Trim();
    }

    public async Task<List<string>> GetCollectionTourStreetNames(string tourId)
    {
        await Require(Rights.ToursMaintain);
        return await StreetNamesOf(tourId);
    }

    private Task<List<string>> StreetNamesOf(string tourId) =>
        _context.Streets.Where(street => street.CollectionTourId == tourId)
            .OrderBy(street => street.Name).ThenBy(street => street.Id)
            .Select(street => street.Name).ToListAsync();

    public async Task<CollectionTour> DeleteCollectionTour(string id)
    {
        await Require(Rights.ToursMaintain);
        var stored = await _context.CollectionTours.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id)
            ?? throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");
        var tour = CollectionTour.FromEntity(stored);
        var streets = await StreetNamesOf(id);
        if (streets.Count > 0) throw new CollectionTourHasStreetsException(streets);
        if (await _context.RunAssignments.AnyAsync(a => a.TourId == id))
            throw new DbUpdateConcurrencyException("Diese Tour hat noch zugeteilte Abholungen.");

        try
        {
            // Der Fremdschlüssel schützt auch gegen neue Zuordnungen nach der Abfrage.
            // Die direkte Anweisung löst keine Änderungen an verfolgten Straßen aus.
            var deleted = await _context.CollectionTours.Where(item => item.Id == id).ExecuteDeleteAsync();
            if (deleted == 0) throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");
        }
        catch (System.Data.Common.DbException)
        {
            streets = await StreetNamesOf(id);
            if (streets.Count > 0) throw new CollectionTourHasStreetsException(streets);
            throw;
        }

        updates?.Publish();
        return tour;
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
            .Where(item => (item.Assignment != null ? item.Assignment.TourId : item.Street.CollectionTourId) == collectionTourId)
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

    private static string CoverKey(string? id) => id == null ? "default" : "tour:" + id;

    private TourCover DefaultCover() => TourCover.Default() with
    {
        Phone = configuration?["Aktion:Kummernummer"] ?? "",
        Contact = configuration?["Aktion:Kontakt"] ?? ""
    };

    private static SavedCover ReadCover(TourCoverEntity row) =>
        new(JsonSerializer.Deserialize<TourCover>(row.Content)!, row.Revision, true);

    internal async Task<SavedCover> LoadCover(string? id)
    {
        if (id == null) await Require(Rights.ToursMaintain);
        else await RequireTour(Rights.ToursPrint, id);

        var key = CoverKey(id);
        var fallback = CoverKey(null);
        var rows = await _context.TourCovers.AsNoTracking()
            .Where(x => x.Id == key || x.Id == fallback).ToListAsync();
        if (rows.FirstOrDefault(x => x.Id == key) is { } own) return ReadCover(own);
        var template = rows.Count == 0 ? DefaultCover() : ReadCover(rows[0]).Text;
        return new(template, Guid.Empty, false);
    }

    // null setzt die Tour auf die gemeinsame Vorlage bzw. die Vorlage auf die Grundwerte zurück.
    internal async Task SaveCover(string? id, Guid revision, TourCover? text)
    {
        await Require(Rights.ToursMaintain);
        if (text is not null && (!text.IsValid() || id == null && text.Number.Length != 0))
            throw new ArgumentException("Bitte prüfe die Textlängen. Hinweise und Sicherheit dürfen jeweils bis zu sieben Zeilen enthalten.");

        var key = CoverKey(id);
        var row = await _context.TourCovers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key);
        if ((row?.Revision ?? Guid.Empty) != revision) throw new DbUpdateConcurrencyException();
        if (row == null && text == null) return;
        var entity = row ?? new TourCoverEntity
        {
            Id = key, CollectionTourId = id,
            Content = ""
        };
        try
        {
            if (text == null) _context.TourCovers.Remove(entity);
            else
            {
                if (row == null) _context.Add(entity);
                else _context.Attach(entity);
                entity.Revision = Guid.NewGuid();
                entity.Content = JsonSerializer.Serialize(text);
            }
            await _context.SaveChangesAsync();
        }
        finally { _context.Entry(entity).State = EntityState.Detached; }
    }
}

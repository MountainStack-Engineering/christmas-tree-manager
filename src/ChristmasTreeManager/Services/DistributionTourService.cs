using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using Radzen;

namespace ChristmasTreeManager.Services;

internal sealed class DistributionTourService(ApplicationDbContext context, AccessService access, IConfiguration? configuration = null) : DataService(context, access)
{
    public async Task<List<FlyerResult>> History(string? tourId)
    {
        await Require(Rights.FlyersRead);
        return await _context.FlyerResults.AsNoTracking()
            .Where(r => tourId == null || r.TourId == tourId)
            .OrderByDescending(r => r.Year).ThenBy(r => r.TourName).ToListAsync();
    }

    public async Task<FlyerResult> SaveResult(string id, int year, long planned, int minutes, long leftOver, Guid? revision)
    {
        await Require(Rights.FlyersRead);
        await Require(Rights.FlyersMaintain);
        if (year != ExportNames.Year(configuration)) throw new SeasonException("Die Saison hat gewechselt. Bitte neu laden.");
        if (minutes is < 1 or > 1440) throw new ArgumentException("Bitte 1 bis 1440 Minuten angeben.");
        if (leftOver < 0 || leftOver > planned) throw new ArgumentException($"Bitte 0 bis {planned} Restzettel angeben.");

        await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await ActionSeason.RequireOpen(_context, [year]);
        var tour = await _context.DistributionTours.AsNoTracking().Where(t => t.Id == id)
            .Select(t => new { t.Name, Count = t.Streets.Sum(s => (long)s.DistributionTourFormCount) }).SingleOrDefaultAsync();
        if (tour == null || tour.Count == 0 || tour.Count != planned)
            throw new SeasonException("Die Tour oder die Zettelmenge hat sich geändert. Bitte neu laden.");

        var stored = await _context.FlyerResults.AsNoTracking().SingleOrDefaultAsync(r => r.TourId == id && r.Year == year);
        if (stored?.Revision != revision || (stored != null && stored.Planned != planned))
            throw new SeasonException("Die Rückmeldung oder die geplante Menge hat sich geändert. Bitte prüfen und neu laden.");

        var result = stored ?? new FlyerResult { Year = year, TourId = id, TourName = tour.Name, Planned = planned };
        var entry = stored == null ? _context.FlyerResults.Add(result) : _context.FlyerResults.Attach(result);
        try
        {
            result.LeftOver = leftOver;
            result.Minutes = minutes;
            result.Revision = Guid.NewGuid();
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return result;
        }
        finally { entry.State = EntityState.Detached; }
    }

    public async Task<IQueryable<DistributionTourEntity>> GetDistributionTourEntities()
    {
        await Require(Rights.FlyersRead);
        return _context.DistributionTours.AsQueryable();
    }

    /// <summary>Die Zetteltouren mit „Zettelverteilung lesen und ausgeben“; als Auswahl für Straßen nur Id und Name.</summary>
    public async Task<IQueryable<DistributionTour>> GetDistributionTours(Query? query = null)
    {
        var current = await Require(Rights.FlyersRead, Rights.StreetsMaintain);
        if (!current.Has(Rights.FlyersRead))
        {
            var choices = await _context.DistributionTours.AsNoTracking().OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
                .Select(tour => new { tour.Id, tour.Name }).ToListAsync();
            return choices.Select(tour => new DistributionTour { Id = tour.Id, Name = tour.Name }).AsQueryable();
        }

        var items = _context.DistributionTours.AsQueryable();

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

        return await Task.FromResult(items.Select(DistributionTour.FromEntity).AsQueryable());
    }

    /// <summary>Alle Zetteltouren nach Namen, bei gleichem Namen nach ID, mit der Zahl ihrer Straßen und Zettel.</summary>
    public async Task<List<DistributionTourSummary>> GetDistributionTourSummaries(CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersRead);
        var tours = await _context.DistributionTours.AsNoTracking().OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
            .Select(tour => new
            {
                Tour = tour,
                StreetCount = tour.Streets.Count,
                FormCount = tour.Streets.Sum(street => (long)street.DistributionTourFormCount)
            })
            .ToListAsync(cancellationToken);

        return tours.Select(item => new DistributionTourSummary(DistributionTour.FromEntity(item.Tour), item.StreetCount, item.FormCount)).ToList();
    }

    /// <summary>
    /// Die Straßen einer Zetteltour nach Namen, bei gleichem Namen nach ID, nur mit den Feldern der Zettelverteilung.
    /// Tourdetail, PDF-Vorschau und Ausdruck lesen dieselbe Auswahl; die Straßendateien lesen ihre Zeilen mit dem Straßenrecht über <see cref="GetStreets"/>.
    /// </summary>
    private async Task<List<Street>> GetDistributionTourStreets(string distributionTourId, CancellationToken cancellationToken)
    {
        return await FlyerStreets(_context.Streets.AsNoTracking()
            .Where(street => street.DistributionTourId == distributionTourId)
            .OrderBy(street => street.Name).ThenBy(street => street.Id))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Die Felder einer Straße, die „Zettelverteilung lesen und ausgeben“ zeigt: Name, Postleitzahl, Ort, Ortsteil,
    /// Hausnummern, Zetteltour und Zettelzahl. Sammeltour samt Besetzung, Position und Bearbeiter fehlen.
    /// </summary>
    internal static IQueryable<Street> FlyerStreets(IQueryable<StreetEntity> streets) => streets.Select(street => new Street
    {
        Id = street.Id,
        ZipCode = street.ZipCode,
        City = street.City,
        District = street.District,
        Name = street.Name,
        LowestHouseNumber = street.LowestHouseNumber,
        HighestHouseNumber = street.HighestHouseNumber,
        DistributionTourId = street.DistributionTourId,
        DistributionTourFormCount = street.DistributionTourFormCount
    });

    public async Task<DistributionTourDetail?> GetDistributionTourDetail(string id, CancellationToken cancellationToken = default)
    {
        var tour = await GetDistributionTourById(id, cancellationToken);
        if (tour is null) return null;
        var streets = await GetDistributionTourStreets(id, cancellationToken);
        var year = ExportNames.Year(configuration);
        var key = DistributionTourExport.StreetKey(streets);
        var route = await _context.FlyerRoutes.AsNoTracking().SingleOrDefaultAsync(
            r => r.Year == year && r.TourId == id && r.StreetKey == key, cancellationToken);
        return new(tour, streets) { Route = route };
    }

    public async Task<DistributionTourExport?> GetDistributionTourExport(string distributionTourId, CancellationToken cancellationToken = default)
    {
        var detail = await GetDistributionTourDetail(distributionTourId, cancellationToken);
        if (detail is null) return null;
        var export = DistributionTourExport.Create(detail.Tour, detail.Streets.ToList());
        export.Route = detail.Route;
        return export;
    }

    /// <summary>Alle druckbaren Zetteltouren mit ihren Straßen in einer Abfrage, jeweils nach Namen und ID.</summary>
    public async Task<List<DistributionTourExport>> GetDistributionTourExports(CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersRead);
        var streets = FlyerStreets(_context.Streets.AsNoTracking());
        var tours = await _context.DistributionTours.AsNoTracking().AsSingleQuery()
            .Where(tour => tour.Streets.Any() && (tour.Name != "Kein Austragen" ||
                tour.Streets.Any(street => street.DistributionTourFormCount > 0)))
            .OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
            .Select(tour => new DistributionTourExport
            {
                Id = tour.Id,
                Name = tour.Name,
                Staff = tour.Staff,
                Streets = streets.Where(street => street.DistributionTourId == tour.Id)
                    .OrderBy(street => street.Name).ThenBy(street => street.Id).ToList()
            })
            .ToListAsync(cancellationToken);

        // Karten separat laden, damit ein Bild nur einmal je Tour übertragen wird.
        var year = ExportNames.Year(configuration);
        var ids = tours.Select(t => t.Id!).ToArray();
        var routes = await _context.FlyerRoutes.AsNoTracking().Where(r => r.Year == year && ids.Contains(r.TourId))
            .ToDictionaryAsync(r => r.TourId, cancellationToken);
        foreach (var tour in tours)
            if (routes.TryGetValue(tour.Id!, out var route) && route.StreetKey == DistributionTourExport.StreetKey(tour.Streets))
                tour.Route = route;
        return tours;
    }

    /// <summary>Tourübersicht für den Sammeldruck, mit der Anzahl nicht zugeordneter Straßen nur mit Straßenrecht.</summary>
    public async Task<DistributionTourPrintPreview> GetDistributionTourPrintPreview(CancellationToken cancellationToken = default)
    {
        var current = await Require(Rights.FlyersRead);
        var rows = await _context.DistributionTours.AsNoTracking()
            .Where(tour => tour.Name != "Kein Austragen" || tour.Streets.Any(street => street.DistributionTourFormCount > 0))
            .OrderBy(tour => tour.Name).ThenBy(tour => tour.Id)
            .Select(tour => new DistributionTourPrintRow(tour.Name, tour.Streets.Count,
                tour.Streets.Sum(street => (long)street.DistributionTourFormCount)))
            .ToListAsync(cancellationToken);
        int? unassigned = current.Has(Rights.StreetsRead)
            ? await _context.Streets.CountAsync(street => street.DistributionTourId == null, cancellationToken)
            : null;
        return new(rows.Where(row => row.StreetCount > 0).ToList(), rows.Count(row => row.StreetCount == 0), unassigned);
    }

    public async Task<DistributionTour?> GetDistributionTourById(string id, CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersRead);
        var tour = await _context.DistributionTours.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        return tour is null ? null : DistributionTour.FromEntity(tour);
    }

    public async Task<DistributionTour> CreateDistributionTour(string user, DistributionTour distributionTour, CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersMaintain);
        ValidateTourName(distributionTour);
        var entity = distributionTour.ToEntity();
        entity.CreatedBy = user;
        entity.CreatedAt = DateTime.UtcNow;
        entity.UpdatedBy = string.Empty;
        entity.UpdatedAt = DateTime.UtcNow;

        try
        {
            _context.DistributionTours.Add(entity);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _context.Entry(entity).State = EntityState.Detached;
            throw;
        }

        return DistributionTour.FromEntity(entity);
    }

    public async Task<DistributionTour> UpdateDistributionTour(string user, string id, DistributionTour distributionTour, CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersMaintain);
        ValidateTourName(distributionTour);
        var item = await _context.DistributionTours.FirstOrDefaultAsync(tour => tour.Id == id, cancellationToken)
            ?? throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");

        item.Name = distributionTour.Name!;
        item.Staff = distributionTour.Staff;
        item.UpdatedBy = user;
        item.UpdatedAt = DateTime.UtcNow;
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _context.Entry(item).State = EntityState.Detached;
            throw;
        }

        return DistributionTour.FromEntity(item);
    }

    private static void ValidateTourName(DistributionTour tour)
    {
        if (string.IsNullOrWhiteSpace(tour.Name))
            throw new ArgumentException("Bitte Tournamen angeben.", nameof(tour));
        tour.Name = tour.Name.Trim();
        tour.Staff = (tour.Staff ?? string.Empty).Trim();
    }

    public async Task<List<string>> GetDistributionTourStreetNames(string tourId, CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersRead);
        return await _context.Streets.Where(street => street.DistributionTourId == tourId)
            .OrderBy(street => street.Name).ThenBy(street => street.Id)
            .Select(street => street.Name).ToListAsync(cancellationToken);
    }

    /// <summary>Löscht eine Zetteltour ohne Straßen. Eine Tour mit Straßen bleibt samt ihren Straßen bestehen.</summary>
    public async Task<DistributionTour> DeleteDistributionTour(string id, CancellationToken cancellationToken = default)
    {
        await Require(Rights.FlyersMaintain);
        var tour = await GetDistributionTourById(id, cancellationToken)
            ?? throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");
        var streets = await GetDistributionTourStreetNames(id, cancellationToken);
        if (streets.Count > 0) throw new DistributionTourHasStreetsException(streets);

        try
        {
            // Wie bei der Sammeltour: Der Fremdschlüssel schützt auch gegen eine Zuordnung nach der Abfrage,
            // und die direkte Anweisung ändert keine verfolgte Straße.
            var deleted = await _context.DistributionTours.Where(item => item.Id == id).ExecuteDeleteAsync(cancellationToken);
            if (deleted == 0) throw new DbUpdateConcurrencyException("Diese Tour ist nicht mehr verfügbar.");
        }
        catch (System.Data.Common.DbException)
        {
            streets = await GetDistributionTourStreetNames(id, cancellationToken);
            if (streets.Count > 0) throw new DistributionTourHasStreetsException(streets);
            throw;
        }

        return tour;
    }
}

using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

public sealed record RunTour(string Id, string Name, string Vehicle, bool CanOperate);
public sealed record RunStop(string Id, string TourId, string StreetId, string Street, string Zip, string City,
    uint Number, string Suffix, uint Trees, string Customer, string Comment, string Phone,
    CollectionStatus Status, long Revision)
{
    public string? AssignmentLabel { get; init; }
    public Guid EditVersion { get; init; }
    public string Address => $"{Street} {Number}{Suffix}";
    public MapPoint? Point { get; init; }
    public MapPoint? PickupPoint { get; init; }
    public string? Note { get; init; }
    public string? ReportedBy { get; init; }
    public DateTime? ReportedAt { get; init; }
}

internal readonly record struct TreeProgress(long Open, long Collected, long Missing)
{
    internal long Checked => Collected + Missing;
    internal long Total => Open + Checked;
    internal string Label => $"{Checked} von {Total} {(Total == 1 ? "Baum" : "Bäumen")} geprüft";

    internal static TreeProgress From(IEnumerable<RunStop> stops) => From(stops.Select(s => (s.Status, s.Trees)));

    internal static TreeProgress From(IEnumerable<(CollectionStatus Status, uint Trees)> stops)
    {
        long open = 0, collected = 0, missing = 0;
        foreach (var stop in stops)
        {
            switch (stop.Status)
            {
                case CollectionStatus.Collected: collected += stop.Trees; break;
                case CollectionStatus.Missing: missing += stop.Trees; break;
                default: open += stop.Trees; break;
            }
        }
        return new(open, collected, missing);
    }
}

public sealed record CollectionRun(List<RunTour> Tours, List<RunStop> Stops);

public sealed class CollectionRunService(IServiceScopeFactory scopes, AccessService access, IConfiguration? config = null, RunUpdates? updates = null)
{
    private async Task<Access> CheckAsync(string? tourId, CrewSession? crew, bool write = false)
    {
        if (crew != null)
        {
            await using var scope = scopes.CreateAsyncScope();
            var provider = scope.ServiceProvider;
            await TourPassService.VerifyAsync(provider.GetRequiredService<ApplicationDbContext>(), access,
                provider.GetService<IHostEnvironment>(), crew, tourId);
            return Access.Of(true, false, "crew:" + crew.Callsign, null, new Dictionary<string, string>
            {
                [Rights.ToursRead] = Rights.AssignedTours, [Rights.ToursOperate] = Rights.AssignedTours
            }, new HashSet<string> { crew.TourId });
        }
        var current = await access.CurrentAsync();
        if (!current.Has(Rights.ToursRead)) throw new AccessDeniedException(current.DeniedText(Rights.ToursRead));
        if (tourId != null && !current.CoversTour(Rights.ToursRead, tourId))
            throw new AccessDeniedException(Rights.Denied(Rights.TourNotAssigned));
        if (write && !current.CoversTour(Rights.ToursOperate, tourId))
            throw new AccessDeniedException(current.DeniedText(Rights.ToursOperate));
        return current;
    }

    internal async Task RequireDriverAsync(string tourId, CrewSession? crew)
    {
        if (string.IsNullOrWhiteSpace(tourId)) throw new AccessDeniedException("Tour fehlt.");
        var current = await CheckAsync(tourId, crew, write: true);
        if (!current.Active && !current.Developer)
            throw new AccessDeniedException("Bitte zuerst die Rollenrechte aktivieren.");
    }

    public async Task<CollectionRun> LoadAsync(string? tourId, CrewSession? crew = null)
    {
        var current = await CheckAsync(tourId, crew);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var query = db.CollectionTours.AsNoTracking();
        if (tourId != null) query = query.Where(t => t.Id == tourId);
        else if (current.ScopeOf(Rights.ToursRead) != Rights.AllTours)
        {
            var assigned = current.Tours.ToArray();
            query = query.Where(t => assigned.Contains(t.Id));
        }
        var rows = await query.OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Select(t => new { t.Id, t.Name, t.Vehicle }).ToListAsync();
        var tours = rows.Select(t => new RunTour(t.Id, t.Name, t.Vehicle,
            current.CoversTour(Rights.ToursOperate, t.Id))).ToList();
        if (tours.Count == 0) return new(tours, []);
        var ids = tours.Select(t => t.Id).ToArray();
        // In der Übersicht keine Kontakt- oder Freitextdaten laden.
        var detail = tourId != null;
        var showPhone = detail && crew == null;
        var stops = await db.Active(config).AsNoTracking()
            .Where(r => (r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId) != null && ids.Contains((r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId)))
            .OrderBy(r => r.Street.CollectionTourOrderNumber).ThenBy(r => r.Street.Name).ThenBy(r => r.StreetId)
            .ThenBy(r => r.Housenumber).ThenBy(r => r.HousenumberPostfix).ThenBy(r => r.Id)
            .Select(r => new RunStop(r.Id, (r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId)!, r.StreetId, r.Street.Name,
                r.Street.ZipCode, r.Street.City, r.Housenumber, r.HousenumberPostfix, r.TreeCount,
                detail ? r.Customer : "", detail ? r.Comment : "", showPhone ? r.Phone : "",
                r.CollectionStatus, r.CollectionRevision)
            {
                AssignmentLabel = r.Assignment == null ? null : r.Assignment.Retry ? "Nachsammlung" : "Unterstützung",
                EditVersion = r.EditVersion,
                PickupPoint = r.PickupLatitude != null && r.PickupLongitude != null
                    ? new MapPoint(r.PickupLatitude.Value, r.PickupLongitude.Value) : null,
                Note = detail ? r.CrewNote : null,
                ReportedBy = detail && r.CollectionChangedBy != null && r.CollectionChangedBy.StartsWith("crew:")
                    ? r.CollectionChangedBy.Substring(5) : null,
                ReportedAt = r.CollectionChangedAt
            }).ToListAsync();
        return new(tours, stops.Select(s => s with { Point = s.PickupPoint ?? LocalAddresses.Find(s) }).ToList());
    }

    // Ein bedingtes UPDATE sichert Tour, Stopp und Version auch gegen parallele Änderungen ab.
    public Task<bool> SetStatusAsync(RunStop stop, CollectionStatus status, CrewSession? crew = null)
    {
        if (!Enum.IsDefined(status)) throw new ArgumentOutOfRangeException(nameof(status));
        return UpdateAsync(stop, status, stop.Note, stop.PickupPoint, crew);
    }

    public Task<bool> SaveInfoAsync(RunStop stop, string? note, MapPoint? point, CrewSession? crew = null)
    {
        if (note?.Length > 500) throw new ArgumentOutOfRangeException(nameof(note));
        if (point != null && !(point.Lat is >= 47.79 and <= 47.96 && point.Lng is >= 12.54 and <= 12.80))
            throw new ArgumentOutOfRangeException(nameof(point));
        return UpdateAsync(stop, stop.Status, note?.Trim(), point, crew);
    }

    private async Task<bool> UpdateAsync(RunStop stop, CollectionStatus status, string? note, MapPoint? point, CrewSession? crew)
    {
        var current = await CheckAsync(stop.TourId, crew, write: true);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = DateTime.UtcNow;
        var actor = current.UserId ?? current.UserName;
        await using var transaction = await db.Database.BeginTransactionAsync();
        var rows = db.Active(config);
        if (crew != null)
            rows = rows.Where(r => db.TourPasses.Any(p => p.Digest == crew.Digest
                && p.CollectionTourId == (r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId) && p.ExpiresUtc > now));
        double? latitude = point?.Lat, longitude = point?.Lng;
        var saved = await rows
            .Where(r => r.Id == stop.Id && (r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId) == stop.TourId
                && r.EditVersion == stop.EditVersion && r.CollectionRevision == stop.Revision && r.StreetId == stop.StreetId
                && r.Street.Name == stop.Street && r.Street.ZipCode == stop.Zip && r.Street.City == stop.City
                && r.Housenumber == stop.Number && r.HousenumberPostfix == stop.Suffix && r.TreeCount == stop.Trees)
            .ExecuteUpdateAsync(set => set
                .SetProperty(r => r.CollectionStatus, status)
                .SetProperty(r => r.CrewNote, note)
                .SetProperty(r => r.PickupLatitude, latitude)
                .SetProperty(r => r.PickupLongitude, longitude)
                .SetProperty(r => r.CollectionRevision, r => r.CollectionRevision + 1)
                .SetProperty(r => r.CollectionChangedAt, now)
                .SetProperty(r => r.CollectionChangedBy, actor)) == 1;
        if (!saved) return false;
        var action = status == stop.Status ? "Einsatzinfo geändert" : status switch
        {
            CollectionStatus.Collected => "Abgeholt", CollectionStatus.Missing => "Baum fehlt", _ => "Wieder offen"
        };
        var year = ExportNames.Year(config);
        db.PickupChanges.Add(new PickupChange
        {
            Year = year, PickupId = stop.Id, Actor = current.UserName ?? actor ?? "Tourteam",
            AtUtc = now, Action = action
        });
        db.DispatchEntries.Add(new() { Year = year, TourId = stop.TourId, AtUtc = now, Kind = DispatchKind.Pickup,
            Text = action + (status == stop.Status ? "" : $" · {stop.Trees} " + (stop.Trees == 1 ? "Baum" : "Bäume")) });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        updates?.Publish();
        return true;
    }
}

using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

internal sealed record VehicleRow(string Id, string Tour, string Vehicle, TreeProgress Progress,
    bool HasStops, bool Finished, DateTime? Estimate, VehicleFix? Fix,
    string State, bool Problem, bool Lost, long CollectedLastHour);
internal sealed record FleetSnapshot(DateTime Now, TreeProgress Progress, List<VehicleRow> Tours,
    bool Finished, DateTime? Estimate, long Unassigned, bool HasUnassigned, bool MayDispatch);

internal sealed class FleetService(IServiceScopeFactory scopes, AccessService access, CollectionRunService runs,
    VehiclePositions positions, TimeProvider clock, IConfiguration config)
{
    internal async Task<string?> ReportAsync(RunTour tour, CrewSession? crew, Guid sender, double lat, double lng,
        double accuracy, long timestamp, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        if (timestamp < now.AddSeconds(-30).ToUnixTimeMilliseconds() || timestamp > now.AddSeconds(5).ToUnixTimeMilliseconds()
            || !(accuracy is > 0 and <= 200))
            return "Kein aktuelles, genaues GPS-Signal. Neuer Versuch folgt.";
        if (!(lat is >= 47.79 and <= 47.96 && lng is >= 12.54 and <= 12.80))
            return "Außerhalb des Einsatzgebiets. Kein Standort gesendet.";
        await runs.RequireDriverAsync(tour.Id, crew);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var year = ExportNames.Year(config);
        if (!await db.CollectionTours.AnyAsync(t => t.Id == tour.Id && t.Vehicle == tour.Vehicle, token)
            || await db.SeasonReports.AnyAsync(s => s.Year == year, token))
            throw new AccessDeniedException("Tour oder Fahrzeug nicht mehr verfügbar.");
        var fix = new VehicleFix(new MapPoint(lat, lng), (int)Math.Ceiling(accuracy), DateTimeOffset.FromUnixTimeMilliseconds(timestamp).UtcDateTime);
        token.ThrowIfCancellationRequested();
        if (!positions.Update(tour.Id, year, tour.Vehicle, sender, fix))
            throw new AccessDeniedException("Ein anderes Gerät meldet bereits für diese Tour.");
        if (token.IsCancellationRequested) positions.Stop(tour.Id, sender);
        return null;
    }

    internal void Stop(string tour, Guid sender) => positions.Stop(tour, sender);

    internal async Task<FleetSnapshot?> LoadAsync(CancellationToken token)
    {
        var current = await access.CurrentAsync(token);
        if (!current.MayViewFleet)
            return null;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var year = ExportNames.Year(config);
        var now = clock.GetUtcNow().UtcDateTime;
        var dayStart = TimeZoneInfo.ConvertTimeToUtc(TimeZoneInfo.ConvertTimeFromUtc(now, PayPalApi.Berlin).Date, PayPalApi.Berlin);
        var cutoff = now.AddHours(-1) > dayStart ? now.AddHours(-1) : dayStart;
        var tours = await db.CollectionTours.OrderBy(t => t.Name)
            .Select(t => new { t.Id, t.Name, t.Vehicle }).ToListAsync(token);
        var pickups = await db.Active(config).Select(r => new
            { r.Id, Tour = (r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId), r.CollectionStatus, r.TreeCount }).ToListAsync(token);
        var reports = await db.PickupChanges.Where(c => c.Year == year && c.AtUtc >= cutoff &&
                (c.Action == "Abgeholt" || c.Action == "Baum fehlt"))
            .GroupBy(c => c.PickupId).Select(g => new { Id = g.Key, At = g.Max(c => c.AtUtc) })
            .ToDictionaryAsync(c => c.Id, c => c.At, token);

        var entries = db.DispatchEntries.AsNoTracking().Where(e => e.Year == year);
        var states = await DispatchService.LastStates(entries);
        var problems = await DispatchService.Unanswered(entries).Where(e => e.Kind == DispatchKind.Problem)
            .Select(e => e.TourId).Distinct().ToListAsync(token);
        var groups = pickups.ToLookup(r => r.Tour);
        var rows = new List<VehicleRow>();
        foreach (var t in tours)
        {
            var group = groups[t.Id];
            var progress = TreeProgress.From(group.Select(r => (r.CollectionStatus, r.TreeCount)));
            var done = group.Any() && group.All(r => r.CollectionStatus != CollectionStatus.Open);
            var events = group.Where(r => r.CollectionStatus != CollectionStatus.Open && reports.ContainsKey(r.Id))
                .Select(r => new CompletedPickup(reports[r.Id], r.TreeCount));
            var state = states.GetValueOrDefault(t.Id, "");
            if (state == "Fertig" && progress.Open > 0) state = "Neu offen";
            var problem = problems.Contains(t.Id);
            var held = problem || state is "Pause" or "Abladen";
            var speed = group.Where(r => r.CollectionStatus == CollectionStatus.Collected &&
                reports.TryGetValue(r.Id, out var at) && at <= now).Sum(r => (long)r.TreeCount);
            rows.Add(new(t.Id, t.Name, t.Vehicle, progress, group.Any(), done,
                held ? null : CollectionForecast.Estimate(events, progress.Open, now), positions.Latest(t.Id, year, t.Vehicle),
                state, problem, positions.Lost(t.Id, year, t.Vehicle), speed));
        }
        var pending = rows.Where(r => r.HasStops && !r.Finished).ToList();
        var unassigned = pickups.Where(r => string.IsNullOrEmpty(r.Tour) && r.CollectionStatus == CollectionStatus.Open).ToList();
        var end = pending.Count > 0 && unassigned.Count == 0 && pending.All(t => t.Estimate != null)
            ? pending.Max(r => r.Estimate) : null;
        return new(now, TreeProgress.From(pickups.Select(r => (r.CollectionStatus, r.TreeCount))), rows,
            pickups.Count > 0 && pending.Count == 0 && unassigned.Count == 0, end,
            unassigned.Sum(r => (long)r.TreeCount), unassigned.Count != 0, current.MayDispatch);
    }
}

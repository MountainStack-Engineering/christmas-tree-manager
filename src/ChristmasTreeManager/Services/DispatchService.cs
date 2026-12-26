using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

internal sealed record RadioView(string State, List<DispatchEntry> Inbox, int Problems);
internal sealed record DispatchView(List<RunTour> Tours, List<RunStop> Work, List<DispatchEntry> Pending,
    List<DispatchEntry> History, Dictionary<string,string> States, int Total);

internal sealed class DispatchService(IServiceScopeFactory scopes, AccessService access, CollectionRunService runs,
    IConfiguration config, RunUpdates updates)
{
    internal static readonly string[] States = ["Unterwegs", "Pause", "Abladen", "Fertig"];
    internal const int PageSize = 25;
    private int Year => ExportNames.Year(config);

    private async Task RequireCommand()
    {
        if (!(await access.CurrentAsync()).MayDispatch)
            throw new AccessDeniedException("Die Einsatzleitung benötigt Lese- und Einsatzrechte für alle Touren.");
    }

    private IQueryable<DispatchEntry> Entries(ApplicationDbContext db) =>
        db.DispatchEntries.AsNoTracking().Where(e => e.Year == Year);

    internal static IQueryable<DispatchEntry> Unanswered(IQueryable<DispatchEntry> entries) =>
        entries.Where(e => (e.Kind == DispatchKind.Problem || e.Kind == DispatchKind.Message) &&
            !entries.Any(a => a.ReplyTo == e.Id));

    internal static Task<Dictionary<string,string>> LastStates(IQueryable<DispatchEntry> entries) =>
        entries.Where(e => e.Kind == DispatchKind.State)
            .GroupBy(e => e.TourId).Select(g => g.OrderByDescending(e => e.Id).First())
            .ToDictionaryAsync(e => e.TourId, e => e.Text);

    internal async Task<RadioView> Radio(string tour, CrewSession? crew)
    {
        await runs.RequireDriverAsync(tour, crew);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var events = Entries(db).Where(e => e.TourId == tour);
        var pending = await Unanswered(events).OrderBy(e => e.Id).ToListAsync();
        var state = await events.Where(e => e.Kind == DispatchKind.State).OrderByDescending(e => e.Id)
            .Select(e => e.Text).FirstOrDefaultAsync();
        return new(state ?? "", pending.Where(e => e.Kind == DispatchKind.Message).ToList(),
            pending.Count(e => e.Kind == DispatchKind.Problem));
    }

    internal async Task<DispatchView> Read(int page)
    {
        await RequireCommand();
        var run = await runs.LoadAsync(null);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var events = Entries(db);
        var pending = await Unanswered(events).OrderBy(e => e.Id).ToListAsync();
        var history = await events.OrderByDescending(e => e.Id).Skip(page * PageSize).Take(PageSize).ToListAsync();
        return new(run.Tours, run.Stops.Where(s => s.Status != CollectionStatus.Collected).ToList(),
            pending, history, await LastStates(events), await events.CountAsync());
    }

    private async Task Write(string tour, Func<ApplicationDbContext, int, Task> work)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        int year = Year;
        await ActionSeason.RequireOpen(db, [year]);
        if (!await db.CollectionTours.AnyAsync(t => t.Id == tour))
            throw new SeasonException("Bitte eine gültige Tour wählen.");
        await work(db, year);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        updates.Publish();
    }

    private static void Add(ApplicationDbContext db, int year, string tour, DispatchKind kind, string text, long? reply = null)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 240)
            throw new SeasonException("Bitte 1 bis 240 Zeichen eingeben.");
        db.DispatchEntries.Add(new() { Year = year, TourId = tour, AtUtc = DateTime.UtcNow, Kind = kind,
            Text = text.Trim(), ReplyTo = reply });
    }

    internal Task FromCrew(string tour, CrewSession? crew, DispatchKind kind, string text = "", long? reply = null) =>
        Write(tour, async (db, year) =>
        {
            await runs.RequireDriverAsync(tour, crew);
            switch (kind)
            {
                case DispatchKind.Received:
                    await Answer(db, year, tour, DispatchKind.Message, reply, "Empfang bestätigt");
                    break;
                case DispatchKind.Problem:
                    Add(db, year, tour, kind, text);
                    break;
                case DispatchKind.State when States.Contains(text):
                    if (text == "Fertig" && await db.Active(config).AnyAsync(r => r.CollectionStatus == CollectionStatus.Open &&
                        (r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId) == tour))
                        throw new SeasonException("Auf dieser Tour sind noch Bäume offen.");
                    Add(db, year, tour, kind, text);
                    break;
                default: throw new SeasonException("Unbekannter Fahrzeugstatus.");
            }
        });

    private static async Task Answer(ApplicationDbContext db, int year, string tour, DispatchKind original,
        long? reply, string text)
    {
        var entries = db.DispatchEntries.Where(e => e.Year == year && e.TourId == tour);
        if (!await Unanswered(entries).AnyAsync(e => e.Id == reply && e.Kind == original))
            throw new SeasonException("Meldung bereits bearbeitet oder nicht verfügbar.");
        Add(db, year, tour, original == DispatchKind.Message ? DispatchKind.Received : DispatchKind.Resolved, text, reply);
    }

    internal Task Send(string tour, string text, long? problem = null) => Write(tour, async (db, year) =>
    {
        await RequireCommand();
        if (problem.HasValue) await Answer(db, year, tour, DispatchKind.Problem, problem, text);
        else Add(db, year, tour, DispatchKind.Message, text);
    });

    internal Task Assign(string tour, IReadOnlyCollection<RunStop> selection, bool retry) => Write(tour, async (db, year) =>
    {
        await RequireCommand();
        if (selection.Count == 0) throw new SeasonException("Bitte Abholungen auswählen.");
        var ids = selection.Select(s => s.Id).Distinct().ToArray();
        var rows = await db.Active(config).Include(r => r.Assignment).Include(r => r.Street)
            .Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id);
        long trees = 0;
        foreach (var stop in selection)
        {
            if (!rows.Remove(stop.Id, out var r) || r.EditVersion != stop.EditVersion ||
                r.CollectionRevision != stop.Revision || r.CollectionStatus != stop.Status ||
                (r.Assignment?.TourId ?? r.Street.CollectionTourId) != stop.TourId ||
                r.CollectionStatus == CollectionStatus.Collected || !retry && (tour == stop.TourId || r.CollectionStatus != CollectionStatus.Open))
                throw new SeasonException("Auswahl überholt oder ungültig. Bitte neu auswählen.");
            var saved = await db.Active(config).Where(x => x.Id == r.Id && x.CollectionRevision == stop.Revision &&
                x.CollectionStatus == stop.Status && x.EditVersion == stop.EditVersion &&
                (x.Assignment != null ? x.Assignment.TourId : x.Street.CollectionTourId) == stop.TourId)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(x => x.CollectionRevision, x => x.CollectionRevision + 1)
                    .SetProperty(x => x.EditVersion, Guid.NewGuid())
                    .SetProperty(x => x.CollectionStatus, CollectionStatus.Open)
                    .SetProperty(x => x.CollectionChangedAt, DateTime.UtcNow)
                    .SetProperty(x => x.CollectionChangedBy, "Einsatzleitung"));
            if (saved != 1) throw new SeasonException("Die Abholung wurde inzwischen bearbeitet.");
            r.Assignment ??= new RunAssignment { RegistrationId = r.Id, TourId = tour };
            r.Assignment.TourId = tour;
            r.Assignment.Retry = retry;
            db.Record(r, "Einsatzleitung", retry ? "Nachsammlung zugeteilt" : "Unterstützung zugeteilt");
            trees += r.TreeCount;
        }
        var description = (retry ? "Nachsammlung" : "Unterstützung") + $" · {trees} " + (trees == 1 ? "Baum" : "Bäume");
        Add(db, year, tour, retry ? DispatchKind.Retry : DispatchKind.Support, description);
        Add(db, year, tour, DispatchKind.Message, description + " neu in deiner Tour. Bitte die Liste prüfen.");
        var state = await Entries(db).Where(e => e.TourId == tour && e.Kind == DispatchKind.State)
            .OrderByDescending(e => e.Id).Select(e => e.Text).FirstOrDefaultAsync();
        if (state == "Fertig") Add(db, year, tour, DispatchKind.State, "Neu zugeteilt");
    });
}

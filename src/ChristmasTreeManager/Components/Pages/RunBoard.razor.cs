using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Components;

namespace ChristmasTreeManager.Components.Pages;

public partial class RunBoard : IDisposable
{
    [Parameter] public CrewSession? Crew { get; set; }
    private readonly CancellationTokenSource lifetime = new();
    private bool stale;
    private int loading, searchVersion;
    private RunUpdates? updates;
    private readonly SemaphoreSlim wake = new(0, 1);
    private void Wake()
    {
        try { wake.Release(); }
        catch (SemaphoreFullException) { }
    }
    private RunStop? editing;
    private string note = "";
    private MapPoint? pin;
    private bool picking;
    private string? info;
    [Parameter] public string? TourId { get; set; }
    [Parameter] public string? StartStop { get; set; }
    private bool Overview => TourId == null;
    private static readonly string[] Palette = ["#ae2014", "#1a5cb6", "#06775c", "#8540b0", "#ac560e", "#096879", "#ad2967", "#434993"];
    private CollectionRun? run;
    private List<RunStop> shown = [];
    private Dictionary<string, RunTour> byTour = [];
    private Dictionary<string, string> colors = [];
    private Dictionary<string, int> positions = [];
    private ILookup<string, RunStop> groups = default!;
    private RunStop? active, undo;
    private CollectionStatus previous;
    private bool busy, mapFirst;
    private string? denied, warning;
    private string filterTour = "", filterStatus = "", search = "";

    protected override async Task OnInitializedAsync()
    {
        mapFirst = Overview;
        await Refresh();
    }

    private static string RunUrl(string tour, string? stop = null) =>
        $"collection-tours/{Uri.EscapeDataString(tour)}/run" + (stop == null ? "" : $"?stopp={Uri.EscapeDataString(stop)}");
    private static string BerlinTime(DateTime time) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(time, DateTimeKind.Utc),
            TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).ToString("dd.MM. HH:mm");
    private static string Phone(string text) => new(text.Where(c => char.IsAsciiDigit(c) || c == '+').ToArray());
    private static int Percent(long part, long total) => total == 0 ? 0 : (int)(100m * part / total);
    private static string Label(CollectionStatus value) => value switch
    {
        CollectionStatus.Collected => "Abgeholt",
        CollectionStatus.Missing => "Baum fehlt",
        _ => "Offen"
    };

    private string Color(RunStop stop) => Overview ? colors[stop.TourId] : stop.Status switch
    {
        CollectionStatus.Collected => "#087753",
        CollectionStatus.Missing => "#b55b00",
        _ => "#b91e12"
    };

    private ElementReference stopCard;
    private bool focusStop;

    private async Task PickRow(string id)
    {
        await Select(id);
        focusStop = active?.Id == id;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            updates = Services.GetService<RunUpdates>();
            if (updates != null) updates.Changed += Wake;
            _ = WatchAsync(lifetime.Token);
        }
        if (focusStop && run != null && active != null)
        {
            focusStop = false;
            await stopCard.FocusAsync();
        }
    }

    private async Task Search()
    {
        var generation = ++searchVersion;
        await Task.Delay(220);
        if (generation == searchVersion && !lifetime.IsCancellationRequested) await Filter();
    }

    private async Task Select(string id)
    {
        if (editing != null || busy || !shown.Any(s => s.Id == id)) return;
        await ReloadSelection(id);
    }

    private Task FocusTour(string id) { filterTour = id; return Filter(); }
    private Task ShowUnmapped() { filterStatus = "Unmapped"; mapFirst = false; return Filter(); }
    private Task ShowMissing() { filterStatus = "Missing"; return Filter(); }
    private Task Reset() { filterTour = filterStatus = search = ""; return Filter(); }
    private Task Filter() => ReloadSelection(null);
    private async Task ToggleMap()
    {
        await ReloadSelection(active?.Id);
        mapFirst = !mapFirst;
    }

    private int request;
    private async Task ReloadSelection(string? preferred)
    {
        if (busy) return;
        await Load(preferred);
    }

    private void Display(string? preferred)
    {
        if (run == null) return;
        var query = search.Trim();
        shown = run.Stops.Where(s => (filterTour.Length == 0 || s.TourId == filterTour) &&
            (filterStatus.Length == 0 || (filterStatus == "Unmapped" ? s.Point == null : s.Status.ToString() == filterStatus)) &&
            (query.Length == 0 || s.Address.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || s.Customer.Contains(query, StringComparison.CurrentCultureIgnoreCase))).ToList();
        groups = shown.ToLookup(s => s.TourId);
        active = shown.FirstOrDefault(s => s.Id == preferred);
        if (!Overview || filterTour != "" || filterStatus == "Unmapped")
            active ??= shown.FirstOrDefault(s => s.Status == CollectionStatus.Open) ?? shown.FirstOrDefault();
    }

    private async Task Refresh()
    {
        if (busy) return;
        busy = true;
        warning = null;
        undo = null;
        await Load(run == null ? StartStop : active?.Id);
        busy = false;
    }

    private async Task WatchAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await wake.WaitAsync(TimeSpan.FromSeconds(30), token);
                await Task.Delay(150, token);
                // Änderungen während einer laufenden Anfrage danach abgleichen.
                while (busy || loading > 0) await Task.Delay(150, token);
                if (denied != null || run == null) continue;
                await Load(active?.Id, live: true);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public void Dispose()
    {
        if (updates != null) updates.Changed -= Wake;
        lifetime.Cancel();
        lifetime.Dispose();
    }

    private void EditInfo(RunStop stop)
    {
        editing = stop;
        note = stop.Note ?? "";
        pin = stop.PickupPoint;
        info = warning = null;
    }

    private void CancelEdit()
    {
        editing = null;
        picking = false;
    }

    private void PickPoint()
    {
        mapFirst = true;
        picking = true;
    }

    private void SetPoint(MapPoint point)
    {
        if (!picking || editing == null) return;
        pin = point;
        picking = false;
    }

    private async Task SaveInfo()
    {
        if (editing is not { } stop || busy || picking) return;
        busy = true;
        warning = null;
        ++request;
        try
        {
            var saved = await Service.SaveInfoAsync(stop, note, pin, Crew);
            if (saved) info = "Einsatzinfo gespeichert.";
            else warning = "Der Stopp wurde inzwischen geändert. Bitte den neuen Stand prüfen.";
            CancelEdit();
            await Load(stop.Id);
        }
        catch (AccessDeniedException ex) { run = null; denied = ex.Message; }
        catch (Exception ex)
        {
            warning = "Einsatzinfo konnte nicht gespeichert werden. Bitte erneut versuchen.";
            Logger.LogError(ex, "Einsatzinfo konnte nicht gespeichert werden");
        }
        finally { busy = false; }
    }

    private async Task Load(string? preferred, bool live = false)
    {
        var generation = ++request;
        loading++;
        try
        {
            var current = await Service.LoadAsync(TourId, Crew);
            if (generation != request) return;
            if (live && !stale && run != null && run.Tours.SequenceEqual(current.Tours) &&
                run.Stops.SequenceEqual(current.Stops)) return;
            stale = false;
            run = current;
            if (editing != null && (!run.Stops.Contains(editing) || !run.Tours.Any(t => t.CanOperate)))
            {
                CancelEdit();
                warning = "Der Stopp wurde inzwischen geändert. Bitte die Einsatzinfo erneut prüfen.";
            }
            if (undo != null && !run.Stops.Contains(undo)) undo = null;
            byTour = run.Tours.ToDictionary(t => t.Id);
            colors = run.Tours.Select((t, i) => (t.Id, Color: Palette[i % Palette.Length])).ToDictionary(t => t.Id, t => t.Color);
            positions = run.Stops.GroupBy(s => s.TourId).SelectMany(g => g.Select((s,i) => (s.Id, Position:i+1)))
                .ToDictionary(t => t.Id, t => t.Position);
            Display(preferred);
        }
        catch (Exception) when (generation != request) { }
        catch (AccessDeniedException ex) { run = null; denied = ex.Message; }
        catch (Exception ex)
        {
            if (live) { stale = true; return; }
            run = null;
            warning = "Stand konnte nicht geladen werden. Bitte Verbindung prüfen und erneut laden.";
            Logger.LogError(ex, "Einsatzdaten konnten nicht geladen werden");
        }
        finally
        {
            loading--;
            if (generation == request && live && !lifetime.IsCancellationRequested) StateHasChanged();
        }
    }

    private Task Undo() => undo == null ? Task.CompletedTask : Save(undo, previous, true);

    private async Task Save(RunStop stop, CollectionStatus status, bool revert = false)
    {
        if (busy || Overview || stop != (revert ? undo : active)) return;
        ++request;
        info = null;
        busy = true;
        warning = null;
        undo = null;
        try
        {
            var next = stop.Id;
            if (!revert && status != CollectionStatus.Open)
            {
                var index = shown.IndexOf(stop);
                var following = shown.Skip(index + 1).Concat(shown.Take(index));
                next = following.FirstOrDefault(s => s.Status == CollectionStatus.Open ||
                    (filterStatus == "Missing" && s.Status == CollectionStatus.Missing))?.Id ?? stop.Id;
            }
            var saved = await Service.SetStatusAsync(stop, status, Crew);
            if (!saved) warning = "Der Stopp wurde inzwischen geändert. Bitte den neuen Stand prüfen.";
            if (revert) filterStatus = "";
            await Load(saved ? next : stop.Id);
            if (saved && !revert)
            {
                // Ein Doppeltipp darf den folgenden Stopp nicht gleich mit quittieren.
                await Task.Delay(350);
                previous = stop.Status;
                undo = run?.Stops.FirstOrDefault(s => s.Id == stop.Id && s.Revision == stop.Revision + 1);
            }
        }
        catch (AccessDeniedException ex) { run = null; denied = ex.Message; }
        catch (Exception ex)
        {
            warning = "Speichern konnte nicht bestätigt werden. Bitte den Stand aktualisieren.";
            Logger.LogError(ex, "Einsatzstatus konnte nicht gespeichert werden");
        }
        finally { busy = false; }
    }
}

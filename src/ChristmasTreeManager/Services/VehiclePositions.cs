namespace ChristmasTreeManager.Services;

internal sealed record VehicleFix(MapPoint Point, int Accuracy, DateTime AtUtc);

// Die eine CTM-Instanz hält nur die aktuelle Position je Tour im Arbeitsspeicher.
// Die Kennung entsteht serverseitig pro Freigabe und wird nie an andere Geräte übermittelt.
internal sealed class VehiclePositions : IDisposable
{
    private readonly Dictionary<string, Entry> entries = new();
    private sealed record Entry(Guid Sender, int Year, string Vehicle, VehicleFix Fix);
    private readonly TimeProvider clock;
    private readonly ITimer timer;
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(90);

    public VehiclePositions(TimeProvider clock)
    {
        this.clock = clock;
        var interval = TimeSpan.FromSeconds(10);
        timer = clock.CreateTimer(_ => Trim(), null, interval, interval);
    }

    private void Trim()
    {
        lock (entries)
        {
            var cutoff = clock.GetUtcNow().UtcDateTime - Lifetime;
            foreach (var id in entries.Where(p => p.Value.Fix.AtUtc <= cutoff).Select(p => p.Key).ToList())
                entries.Remove(id);
        }
    }

    internal bool Update(string tour, int year, string vehicle, Guid sender, VehicleFix fix)
    {
        lock (entries)
        {
            Trim();
            if (entries.TryGetValue(tour, out var previous) && previous.Year == year && previous.Vehicle == vehicle &&
                (previous.Sender != sender || previous.Fix.AtUtc > fix.AtUtc)) return false;
            entries[tour] = new(sender, year, vehicle, fix);
            return true;
        }
    }

    internal void Stop(string tour, Guid sender)
    {
        lock (entries)
            if (entries.TryGetValue(tour, out var entry) && entry.Sender == sender) entries.Remove(tour);
    }

    internal VehicleFix? Latest(string tour, int year, string vehicle)
    {
        lock (entries)
            return entries.TryGetValue(tour, out var entry) && entry.Year == year && entry.Vehicle == vehicle &&
                clock.GetUtcNow().UtcDateTime - entry.Fix.AtUtc < Lifetime ? entry.Fix : null;
    }

    public void Dispose() => timer.Dispose();
}

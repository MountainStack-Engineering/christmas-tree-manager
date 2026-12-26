namespace ChristmasTreeManager.Services;

public readonly record struct CompletedPickup(DateTime AtUtc, uint Trees);

public static class CollectionForecast
{
    // Die erste Meldung markiert nur den Beginn der Messung. Ihre Bäume wurden davor gesammelt.
    public static DateTime? Estimate(IEnumerable<CompletedPickup> reports, long open, DateTime nowUtc)
    {
        if (open <= 0) return null;
        var samples = reports.Where(p => p.AtUtc <= nowUtc && p.AtUtc >= nowUtc.AddHours(-1) && p.Trees > 0)
            .GroupBy(p => p.AtUtc).OrderBy(g => g.Key).ToList();
        if (samples.Count < 3 || samples[^1].Key - samples[0].Key < TimeSpan.FromMinutes(3)
            || nowUtc - samples[^1].Key > TimeSpan.FromMinutes(20)) return null;
        long checkedTrees = samples.Skip(1).Sum(g => g.Sum(p => (long)p.Trees));
        var minutes = (nowUtc - samples[0].Key).TotalMinutes * open / checkedTrees;
        return minutes > 720 ? null : nowUtc.AddMinutes(Math.Ceiling(minutes));
    }
}

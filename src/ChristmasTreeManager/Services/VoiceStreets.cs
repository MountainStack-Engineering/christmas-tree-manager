using ChristmasTreeManager.Models;
using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

// Die Einträge kommen aus genau der Straßenliste, die das Formular anzeigt.
internal sealed class VoiceStreets
{
    internal sealed record MatchResult(int Start, Street[] Streets, bool Exact, string? Key);
    private sealed record Entry(string Key, string Sound, Street[] Streets);
    private static readonly string[] Endings = ["strasse", "platz", "gasse", "weg", "ring"];
    private readonly Entry[] entries;

    public VoiceStreets(IEnumerable<Street> streets)
    {
        entries = streets.Where(s => !string.IsNullOrWhiteSpace(s.Name) && !string.IsNullOrWhiteSpace(s.Id))
            .GroupBy(s => Key(s.Name!))
            .Where(g => g.Key is not ("" or "keinestrasse" or "spende"))
            .Select(g => new Entry(g.Key, Sound(g.Key), g.ToArray())).ToArray();
    }

    internal static string Key(string value)
    {
        var key = Regex.Replace(value.ToLowerInvariant().Replace("ß", "ss"), @"[\s.\-‐‑–]+", "");
        if (key.EndsWith("str", StringComparison.Ordinal)) key += "asse";
        return key.StartsWith("sankt", StringComparison.Ordinal) ? "st" + key[5..] : key;
    }

    // Lautähnlichkeit liefert nur Vorschläge, nie eine automatische Zuordnung.
    private static string Sound(string value) => value
        .Replace("ä", "e").Replace("ö", "oe").Replace("ü", "ue")
        .Replace("ph", "f").Replace("th", "t").Replace("dt", "t").Replace("ck", "k").Replace("chs", "x")
        .Replace("ay", "ei").Replace("ey", "ei").Replace("ai", "ei").Replace("ie", "i")
        .Replace('p', 'b').Replace('d', 't').Replace('g', 'k');

    internal static string Place(Street street) => string.Join(", ",
        new[] { street.District, street.City }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));

    internal static bool NamedPlace(Street street, string response) =>
        new[] { street.City, street.District, Place(street) }.Any(s => !string.IsNullOrWhiteSpace(s) && Key(s) == response);

    internal MatchResult? Find(string before, string number, string after)
    {
        before = Regex.Replace(before, @"(?:[\s.,:;!?-]|\bund)+$", "");
        var parts = Regex.Matches(before, @"[\p{L}’']+").Cast<Match>().TakeLast(7);
        var hits = new List<(Entry Entry, int Start, int Score)>();
        foreach (var part in parts)
        {
            var key = Key(before[part.Index..]);
            if (key.Length is 0 or > 64 || Endings.Contains(key) ||
                key.Any(c => !char.IsLetter(c) && c is not ('’' or '\''))) continue;
            var sound = Sound(key);
            foreach (var entry in entries)
            {
                if (entry.Key == key)
                {
                    // „Sankt aus Waldstraße“ kann St.-Oswald-Straße meinen. Ein
                    // kürzerer exakter Teiltreffer darf dann nicht automatisch gewinnen.
                    var longer = hits.FirstOrDefault(h => h.Start < part.Index && h.Entry.Key.Length > key.Length + 2);
                    if (longer.Entry == null) return MatchStreet(entry, part.Index, number, after);
                    hits = hits.Where(h => h.Start == longer.Start).ToList();
                    hits.Add((entry, longer.Start, longer.Score));
                    break;
                }
                if (key.Length < 5 || entry.Key.Length < 5) continue;
                var score = SimilarityCost(key, sound, entry);
                if (score > 0) hits.Add((entry, part.Index, score));
            }
        }
        // Bei mehreren Schreibvarianten derselben Straße nur die beste verwenden.
        var candidates = hits.OrderBy(h => (double)h.Score / StemLength(h.Entry.Key)).ThenBy(h => h.Start).DistinctBy(h => h.Entry.Key)
            .Select(h => (h.Score, Hit: MatchStreet(h.Entry, h.Start, number, after)))
            .Where(h => h.Hit.Streets.Length > 0).ToArray();
        if (candidates.Length == 0) return null;
        var best = candidates[0];
        var streets = candidates.Where(h => h.Score <= best.Score + 1 && h.Hit.Start == best.Hit.Start)
            .SelectMany(h => h.Hit.Streets).Take(4).ToArray();
        return new(best.Hit.Start, streets, false, null);
    }

    private static MatchResult MatchStreet(Entry entry, int start, string number, string after)
    {
        if (number == "") return new(start, [entry.Streets[0]], true, entry.Key);
        return new(start, ByNumber(entry.Streets, number, after), true, entry.Key);
    }

    internal static Street[] ByNumber(Street[] streets, string number, string after)
    {
        var matches = streets.Where(s => InRange(s, number)).ToArray();
        var place = Regex.Match(after, @"^[\s,.;-]*(in\s+)?([\p{L} -]+)");
        if (place.Success)
        {
            var key = Key(Regex.Replace(place.Groups[2].Value.Trim(), @"\s+und$", ""));
            var local = matches.Where(s => NamedPlace(s, key)).ToArray();
            if (local.Length > 0) matches = local;
            else if (place.Groups[1].Success || streets.Any(s => NamedPlace(s, key))) matches = [];
        }
        return matches;
    }

    internal static bool InRange(Street street, string number) => uint.TryParse(number, out var n)
        && n > 0 && n >= street.LowestHouseNumber && n <= street.HighestHouseNumber;

    private static int StemLength(string key)
    {
        foreach (var ending in Endings)
            if (key.EndsWith(ending, StringComparison.Ordinal)) return Math.Max(1, key.Length - ending.Length);
        return key.Length;
    }

    private static int SimilarityCost(string key, string sound, Entry entry)
    {
        if (sound == entry.Sound) return 1;
        var left = key.AsSpan();
        var right = entry.Key.AsSpan();
        foreach (var ending in Endings)
        {
            if (!right.EndsWith(ending, StringComparison.Ordinal)) continue;
            right = right[..^ending.Length];
            if (!left.EndsWith(ending, StringComparison.Ordinal))
            {
                if (left.Length >= 5 && left.SequenceEqual(right)) return 2;
                right = entry.Key.AsSpan();
            }
            else left = left[..^ending.Length];
            break;
        }
        // Die gemeinsame Endung „Straße“ allein ist kein ausreichender Treffer.
        var length = Math.Min(left.Length, right.Length);
        if (length < 3) return 0;
        var limit = Math.Min(4, Math.Max(1, length / 3));
        if (Math.Abs(left.Length - right.Length) > limit) return 0;
        var cost = Distance(left, right, limit);
        return cost <= limit ? cost : 0;
    }

    private static int Distance(ReadOnlySpan<char> left, ReadOnlySpan<char> right, int limit)
    {
        Span<int> row = stackalloc int[right.Length + 1];
        for (int j = 0; j <= right.Length; j++) row[j] = j;
        for (int i = 1; i <= left.Length; i++)
        {
            int diagonal = row[0], min = row[0] = i;
            for (int j = 1; j <= right.Length; j++)
            {
                var old = row[j];
                row[j] = Math.Min(Math.Min(old, row[j - 1]) + 1, diagonal + (left[i - 1] == right[j - 1] ? 0 : 1));
                diagonal = old;
                min = Math.Min(min, row[j]);
            }
            if (min > limit) return limit + 1;
        }
        return row[^1];
    }
}

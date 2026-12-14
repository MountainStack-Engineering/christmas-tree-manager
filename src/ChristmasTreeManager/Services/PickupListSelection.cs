using ChristmasTreeManager.Models;
using System.Globalization;

namespace ChristmasTreeManager.Services;

public enum PickupSort
{
    NewestFirst,
    NameAscending,
    StreetAndHousenumber
}

/// <summary>
/// Typisierte Kriterien der Abholungsliste. Suchtext und Filterwerte sind Daten: Sie werden nur mit den
/// geladenen Zeilen verglichen und gelangen nie in einen Abfrage- oder Sortierausdruck.
/// </summary>
public sealed record PickupListCriteria
{
    public string SearchText { get; init; } = string.Empty;

    public string? RegistrationPointId { get; init; }

    /// <summary>Nur Abholungen dieser Sammeltour. Wird von <see cref="WithoutTour"/> übersteuert.</summary>
    public string? CollectionTourId { get; init; }

    /// <summary>Nur Abholungen, deren Straße zu keiner Sammeltour gehört.</summary>
    public bool WithoutTour { get; init; }

    public PickupSort Sort { get; init; } = PickupSort.NewestFirst;

    /// <summary>Suche oder Filter grenzen die Liste ein; die Sortierung allein tut das nicht.</summary>
    public bool IsFiltered =>
        !string.IsNullOrWhiteSpace(SearchText) || !string.IsNullOrEmpty(RegistrationPointId) || !string.IsNullOrEmpty(CollectionTourId) || WithoutTour;
}

/// <summary>
/// Auswahl und Reihenfolge der Abholungsliste. Ohne Abhängigkeit von Oberfläche, Navigation oder
/// Komponentenzustand, damit Liste und späterer Export dieselbe Regel verwenden.
/// </summary>
public static class PickupListSelection
{
    // Vergleich und Sortierung folgen ausdrücklich der deutschen Kultur, nicht der des Servers.
    private static readonly CompareInfo German = CultureInfo.GetCultureInfo("de-DE").CompareInfo;

    public static List<PickupRow> Apply(IEnumerable<PickupRow> rows, PickupListCriteria criteria)
    {
        var words = (criteria.SearchText ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var selected = rows.Where(row => MatchesFilters(row, criteria) && MatchesSearch(row, words));
        return Order(selected, criteria.Sort).ToList();
    }

    private static bool MatchesFilters(PickupRow row, PickupListCriteria criteria)
    {
        if (!string.IsNullOrEmpty(criteria.RegistrationPointId) && !string.Equals(row.RegistrationPointId, criteria.RegistrationPointId, StringComparison.Ordinal))
            return false;
        if (criteria.WithoutTour)
            return row.CollectionTourId is null;
        return string.IsNullOrEmpty(criteria.CollectionTourId) || string.Equals(row.CollectionTourId, criteria.CollectionTourId, StringComparison.Ordinal);
    }

    /// <summary>Jedes Wort muss in Name, Straße mit Hausnummer und Zusatz, Telefon, E-Mail, Betrag oder Kommentar vorkommen.</summary>
    private static bool MatchesSearch(PickupRow row, string[] words)
    {
        if (words.Length == 0) return true;
        var haystack = string.Join(' ', row.Customer, row.Address, row.Phone, row.Mail, row.Donation.ToString("C", CultureInfo.GetCultureInfo("de-DE")), row.Comment);
        return words.All(word => German.IndexOf(haystack, word, CompareOptions.IgnoreCase) >= 0);
    }

    /// <summary>Vollständig bestimmte Reihenfolge; der letzte Schlüssel ist immer die ID.</summary>
    private static IOrderedEnumerable<PickupRow> Order(IEnumerable<PickupRow> rows, PickupSort sort)
    {
        var text = Comparer<string>.Create((a, b) => German.Compare(a, b, CompareOptions.IgnoreCase));
        var ordered = sort switch
        {
            PickupSort.NameAscending => rows
                .OrderBy(r => r.Customer, text)
                .ThenBy(r => r.CreatedAt),
            PickupSort.StreetAndHousenumber => rows
                .OrderBy(r => r.StreetName, text)
                .ThenBy(r => r.Housenumber)
                .ThenBy(r => r.HousenumberPostfix, text),
            _ => rows
                .OrderByDescending(r => r.RegistrationDate.Date)
                .ThenByDescending(r => r.CreatedAt)
        };
        return ordered.ThenBy(r => r.Id, StringComparer.Ordinal);
    }
}

using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

internal sealed partial record PayPalAddress(string Street, string Number, string Suffix, bool UsedExtra)
{
    [GeneratedRegex(@"^(?<street>.+?)\s*(?<number>[0-9]+)\s*(?<suffix>[a-zA-Z]?)$", RegexOptions.NonBacktracking)]
    private static partial Regex NumberLast();

    [GeneratedRegex(@"^(?<number>[0-9]+)(?<suffix>[a-zA-Z]?)\s+(?<street>\p{L}[\p{L} .-]*)$", RegexOptions.NonBacktracking)]
    private static partial Regex NumberFirst();

    [GeneratedRegex(@"[0-9]\s*[a-zA-Z]?\s*[-–/]\s*[0-9]", RegexOptions.NonBacktracking)]
    private static partial Regex NumberRange();

    internal static PayPalAddress? Parse(PayPalPayment source)
    {
        // Keep the original text for the review dialog and correspondence.
        var line = source.Address.Replace("\u2060", " ").Replace("\u200B", " ").Replace("\uFEFF", " ").Trim();
        if (NumberRange().IsMatch(line)) return null;
        var parts = NumberLast().Match(line);
        if (!parts.Success) parts = NumberFirst().Match(line);
        var usedExtra = !parts.Success && source.Extra != "";
        if (usedExtra)
        {
            if (NumberRange().IsMatch(source.Extra)) return null;
            parts = NumberLast().Match($"{line} {source.Extra}");
        }
        if (!parts.Success) return null;
        var street = parts.Groups["street"].Value.TrimEnd();
        if (street.EndsWith(',')) street = street[..^1].TrimEnd();
        if (street.Length == 0) return null;
        return new(street, parts.Groups["number"].Value, parts.Groups["suffix"].Value, usedExtra);
    }

    private static string Place(string value) => value.Trim().ToLowerInvariant().Replace("ß", "ss");

    private static string Key(string value)
    {
        var key = StreetNames.Key(value);
        // Only the separator immediately before Straße may vary.
        if (key.EndsWith("-strasse", StringComparison.Ordinal)) key = key[..^8] + "strasse";
        return key;
    }

    internal PayPalStreet? Resolve(PayPalPayment source, List<PayPalStreet> streets)
    {
        if (source.Country is not ("" or "DE") || source.PostalCode == "" && source.City == "" ||
            !uint.TryParse(Number, out var number) || number == 0) return null;
        var city = Place(source.City);
        var location = city.Split('/', StringSplitOptions.TrimEntries);
        var name = Key(Street);
        bool MatchesStreet(string value)
        {
            var key = Key(value);
            if (key == name) return true;
            return name.StartsWith("an d. ", StringComparison.Ordinal) &&
                (key == "an der " + name[6..] || key == "an dem " + name[6..]);
        }
        bool MatchesCity(PayPalStreet s) =>
            city == "" || Place(s.City) == city || Place(s.District) == city ||
            (location is [var town, var district] && town != "" && district != "" &&
                Place(s.City) == town && Place(s.District) == district);

        var possible = streets.Where(s => s.Covers(number)
            && (source.PostalCode == "" || s.Zip.Trim() == source.PostalCode)
            && MatchesStreet(s.Name) && MatchesCity(s)).Take(2).ToList();
        return possible.Count == 1 ? possible[0] : null;
    }

    internal bool HasNote(PayPalPayment source, PayPalStreet street) =>
        !UsedExtra && source.Extra != "" &&
        (source.PostalCode == "" || Place(source.City) != Place(street.City) ||
            Place(source.Extra) != Place(street.District));
}

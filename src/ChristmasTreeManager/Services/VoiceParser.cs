using ChristmasTreeManager.Models;
using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

internal static class VoiceParser
{
    private static readonly Dictionary<string, string> Numbers = GermanNumbers();

    private static Dictionary<string, string> GermanNumbers()
    {
        string[] units = ["", "ein", "zwei", "drei", "vier", "fünf", "sechs", "sieben", "acht", "neun"];
        string[] teens = ["zehn", "elf", "zwölf", "dreizehn", "vierzehn", "fünfzehn", "sechzehn", "siebzehn", "achtzehn", "neunzehn"];
        string[] tens = ["", "", "zwanzig", "dreißig", "vierzig", "fünfzig", "sechzig", "siebzig", "achtzig", "neunzig"];
        var result = new Dictionary<string, string> { ["eins"] = "1", ["einen"] = "1" };
        for (int i = 1; i < 100; i++)
        {
            string word = i < 10 ? units[i] : i < 20 ? teens[i - 10]
                : (i % 10 == 0 ? "" : units[i % 10] + "und") + tens[i / 10];
            result[Normalize(word)] = i.ToString();
        }
        return result;
    }

    private static string Normalize(string input) =>
        input.Trim().ToLowerInvariant().Replace("ß", "ss").Replace("str.", "strasse");

    internal static string Fill(PickupForm form, List<Street> streets, string text)
    {
        if (text.Length is 0 or > 2000) return "Bitte den Text prüfen.";
        var normal = Regex.Replace(Normalize(text), @"\b\p{L}+\b", m => Numbers.GetValueOrDefault(m.Value, m.Value));
        var names = Regex.Matches(text, @"\b(?:mein Name ist|ich heiße|ich heisse|Name\s*[:,]?|Familie)\s+([\p{L}-]+(?:\s+[\p{L}-]+)?)", RegexOptions.IgnoreCase);
        if (names.Count == 1 && form.Customer.Length == 0) form.Customer = names[0].Groups[1].Value;

        // Eine Baumzahl direkt nach der Straße ist keine Hausnummer.
        const string trees = @"\b([1-9]\d?)\s*(?:christ|weihnachts|tannen)?b(?:aum|äume)\b";
        var count = Regex.Matches(normal, trees);
        if (count.Count == 1 && form.TreeCount == PickupForm.PrefilledTreeCount)
            form.TreeCount = count[0].Groups[1].Value;
        if (form.StreetId.Length == 0 && form.Housenumber.Length == 0 && form.HousenumberPostfix.Length == 0)
            FillAddress(form, streets, Regex.Replace(normal, trees, "."));

        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(form.Customer)) missing.Add("Name");
        if (form.StreetId.Length == 0 || form.Housenumber.Length == 0) missing.Add("Abholadresse");
        if (count.Count != 1 || form.TreeCount != count[0].Groups[1].Value) missing.Add("Baumzahl");
        return missing.Count == 0 ? "Bitte die übernommenen Angaben und den Betrag prüfen."
            : $"Bitte {string.Join(", ", missing)} und Betrag im Formular prüfen oder ergänzen.";
    }

    private static void FillAddress(PickupForm form, List<Street> streets, string normal)
    {
        var addresses = new List<(Street Street, string Number, string Suffix)>();
        foreach (var street in streets.Where(s => !string.IsNullOrWhiteSpace(s.Name)))
        {
            var key = Normalize(street.Name!);
            if (!normal.Contains(key, StringComparison.Ordinal)) continue;
            foreach (Match m in Regex.Matches(normal, @"\b" + Regex.Escape(key) + @"\s*[,-]?\s*(?:hausnummer\s*)?(\d{1,5})(?:\s*([a-z])\b)?\b"))
            {
                if (uint.TryParse(m.Groups[1].Value, out var number) && number >= street.LowestHouseNumber && number <= street.HighestHouseNumber)
                    addresses.Add((street, m.Groups[1].Value, m.Groups[2].Value));
            }
        }
        if (addresses.Count != 1) return;
        var hit = addresses[0];
        form.StreetId = hit.Street.Id!;
        form.Housenumber = hit.Number;
        form.HousenumberPostfix = hit.Suffix;
    }
}

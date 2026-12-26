using ChristmasTreeManager.Models;
using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

internal static class VoiceParser
{
    internal static void Fill(PickupForm form, List<Street> streets, string text)
    {
        if (text.Length is 0 or > 2000) return;
        static string Normal(string input) => input.Trim().ToLowerInvariant().Replace("ß","ss").Replace("str.", "strasse");
        string[] words = ["null","eins","zwei","drei","vier","fünf","sechs","sieben","acht","neun","zehn","elf","zwölf"];
        var normal = Normal(text);
        normal = Regex.Replace(normal, @"\b(ein|einen|eins|zwei|drei|vier|fünf|sechs|sieben|acht|neun|zehn|elf|zwölf)\b",
            m => Math.Max(1,Array.IndexOf(words,m.Value)).ToString());
        var name = Regex.Match(text, @"\b(?:mein Name ist|ich heiße|Name\s*[:,]?|Familie)\s+([\p{L}-]+(?:\s+[\p{L}-]+)?)", RegexOptions.IgnoreCase);
        if (name.Success && form.Customer.Length == 0) form.Customer = name.Groups[1].Value;
        var count = Regex.Matches(normal, @"\b([1-9]\d?)\s*(?:christ|weihnachts|tannen)?b(?:aum|äume)\b");
        if (count.Count == 1 && form.TreeCount == PickupForm.PrefilledTreeCount) form.TreeCount = count[0].Groups[1].Value;
        if (form.StreetId.Length != 0 || form.Housenumber.Length != 0) return;
        var addresses = new List<(Street Street,string Number,string Suffix)>();
        foreach (var street in streets.Where(s => !string.IsNullOrWhiteSpace(s.Name)))
        {
            var key = Normal(street.Name!);
            if (!normal.Contains(key, StringComparison.Ordinal)) continue;
            foreach (Match m in Regex.Matches(normal, @"\b" + Regex.Escape(key) + @"\s*,?\s*(?:hausnummer\s*)?(\d{1,5})(?:\s*([a-z])\b)?\b"))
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

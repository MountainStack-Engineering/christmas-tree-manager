using ChristmasTreeManager.Models;
using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

public sealed class VoiceIntake
{
    private static readonly Dictionary<string, string> Numbers = GermanNumbers();

    private static Dictionary<string, string> GermanNumbers()
    {
        string[] units = ["", "ein", "zwei", "drei", "vier", "fünf", "sechs", "sieben", "acht", "neun"];
        string[] teens = ["zehn", "elf", "zwölf", "dreizehn", "vierzehn", "fünfzehn", "sechzehn", "siebzehn", "achtzehn", "neunzehn"];
        string[] tens = ["", "", "zwanzig", "dreißig", "vierzig", "fünfzig", "sechzig", "siebzig", "achtzig", "neunzig"];
        var result = new Dictionary<string, string> { ["eins"] = "1", ["einen"] = "1", ["null"] = "0", ["hundert"] = "100" };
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

    private enum Field { Start, Name, Address, Number, Count, Amount, Point }
    private Field question;
    private string? pendingStreet;
    private const RegexOptions IgnoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string TreePattern = @"\b(\d{1,4})\s*(?:christ|weihnachts|tannen)?b(?:aum|äume)\b";
    private const string EuroPattern = @"(?<![\d.,])(\d{1,9})(?:[.,](\d{1,2})|\s+komma\s+(\d{1,2}))?\s*(?:euro\b|€)(?:\s+(?:und\s+)?(\d{1,2})\b(?!\s*(?:christ|weihnachts|tannen)?b(?:aum|äume)\b)(?:\s*cent\b)?)?";
    private const string Person = @"[\p{L}][\p{L}'’\-]*(?: +[\p{L}][\p{L}'’\-]*){0,3}";

    public static PickupForm EmptyAfter(PickupForm previous)
    {
        var next = previous.NextEntry();
        next.TreeCount = next.Donation = "";
        return next;
    }

    private string Ask(Field field, string prompt)
    {
        question = field;
        return prompt;
    }

    private static string Fold(string s) => Regex.Replace(Normalize(s), @"[\s.\-]+", "");
    private static string Words(string s) =>
        Regex.Replace(Normalize(s), @"\b\p{L}+\b", m => Numbers.GetValueOrDefault(m.Value, m.Value));

    // Nur ein vollständiger, eindeutiger Dialog liefert null und darf gespeichert werden.
    public string? Read(PickupForm form, List<Street> streets, List<RegistrationPoint> points, string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript) || transcript.Length > 2000)
            return "Bitte noch einmal sprechen.";
        var text = Regex.Replace(transcript.Trim(), @"\s+", " ").Trim(' ', '.', '!', '?', ',');
        if (Regex.IsMatch(text, @"\b(oder|vielleicht|ungefähr|weiß nicht|weiss nicht|doch nicht)\b", IgnoreCase))
            return "Das war nicht eindeutig. Bitte die Angabe wiederholen.";

        var note = Regex.Match(text, @"\b(?:Hinweis|Kommentar)\s*[:,-]?\s+(.+)$", IgnoreCase);
        if (note.Success)
        {
            form.Comment = note.Groups[1].Value;
            text = text[..note.Index].TrimEnd(' ', '.', ',');
        }
        var normal = Words(text);
        if (Regex.Matches(normal, TreePattern).Count > 1 || Regex.Matches(normal, EuroPattern).Count > 1 ||
            Regex.Matches(normal, @"\b(?:name|familie)\b").Count > 1)
        {
            form.TreeCount = form.Donation = "";
            return "Mehrere Angaben erkannt. Bitte nur eine Anmeldung auf einmal diktieren.";
        }
        var location = Regex.Replace(Regex.Replace(normal, TreePattern, "."), EuroPattern, ".");
        var addressStart = ReadAddress(form, streets, location);
        ReadName(form, text, location, addressStart);
        ReadNumbers(form, normal);
        ReadPoint(form, points, text);

        if (form.Customer.Length == 0) return Ask(Field.Name, "Auf welchen Namen? Bitte Vor- und Nachname oder Familie mit Nachnamen sagen.");
        if (form.StreetId.Length == 0 && pendingStreet != null)
            return Ask(Field.Number, "Welche Hausnummer? Bei mehreren Orten bitte die Adresse im Formular auswählen.");
        var selected = streets.SingleOrDefault(s => s.Id == form.StreetId);
        if (selected == null || !ValidNumber(selected, form.Housenumber))
            return Ask(Field.Address, "Wie lauten Straße und Hausnummer?");
        if (!PickupForm.TryParseCount(form.TreeCount, out var count) || count == 0)
            return Ask(Field.Count, "Wie viele Bäume sind es?");
        if (!PickupForm.TryParseAmount(form.Donation, out _))
            return Ask(Field.Amount, "Wie hoch ist der Gesamtbetrag in Euro?");
        if (!points.Any(p => p.Id == form.RegistrationPointId))
            return Ask(Field.Point, "Welche Annahmestelle soll ich verwenden?");
        return null;
    }

    private void ReadNumbers(PickupForm form, string normal)
    {
        var trees = Regex.Matches(normal, TreePattern);
        var euros = Regex.Matches(normal, EuroPattern);
        var bare = Regex.Match(normal, @"^(?:betrag |anzahl |baumzahl )?(\d{1,9})(?:[.,](\d{1,2}))?$");
        if (trees.Count > 0) form.TreeCount = trees.Count == 1 ? trees[0].Groups[1].Value : "";
        else if (question == Field.Count && bare.Success && !bare.Groups[2].Success)
            form.TreeCount = bare.Groups[1].Value;
        if (euros.Count > 0)
        {
            form.Donation = "";
            if (euros.Count == 1)
            {
                var parts = euros[0].Groups;
                var cents = new[] { parts[2], parts[3], parts[4] }.Where(g => g.Success).ToList();
                if (cents.Count <= 1)
                    form.Donation = parts[1].Value + (cents.Count == 0 ? "" : "," +
                        (parts[4].Success ? parts[4].Value.PadLeft(2, '0') : cents[0].Value));
            }
        }
        else if (question == Field.Amount && bare.Success)
            form.Donation = bare.Groups[1].Value + (bare.Groups[2].Success ? "," + bare.Groups[2].Value : "");
    }

    private void ReadPoint(PickupForm form, List<RegistrationPoint> points, string text)
    {
        var point = Regex.Match(text, @"\bAnnahmestelle\s*[:,-]?\s+([^,.;!?]+)", IgnoreCase);
        if (point.Success || question == Field.Point)
        {
            var spoken = Fold(point.Success ? point.Groups[1].Value : text);
            var hits = points.Where(p => !string.IsNullOrWhiteSpace(p.Name) && Fold(p.Name) == spoken).ToList();
            form.RegistrationPointId = hits.Count == 1 ? hits[0].Id! : "";
        }
    }

    private int ReadAddress(PickupForm form, List<Street> streets, string location)
    {
        // Zahlen für Bäume und Beträge dürfen nie als Hausnummer dienen.
        var addresses = new List<(Street Street, string Number, string Suffix)>();
        var possible = new List<Street>();
        int addressStart = -1;
        var foldedLocation = Fold(location);
        foreach (var street in streets.Where(s => !string.IsNullOrWhiteSpace(s.Name)))
        {
            var key = Fold(street.Name!);
            if (key.Length == 0 || !foldedLocation.Contains(key, StringComparison.Ordinal)) continue;
            var pattern = @"\b" + string.Join(@"[\s.\-]*", key.Select(c => Regex.Escape(c.ToString()))) + @"(?!\p{L})";
            foreach (Match m in Regex.Matches(location, pattern))
            {
                possible.Add(street);
                addressStart = m.Index;
                var number = Regex.Match(location[(m.Index + m.Length)..], @"^[\s,.-]*(?:hausnummer\s*)?(\d{1,5})(?:\s*([a-z])\b)?\b");
                if (number.Success && ValidNumber(street, number.Groups[1].Value))
                    addresses.Add((street, number.Groups[1].Value, number.Groups[2].Value));
            }
        }
        if (possible.Count != 0)
        {
            form.StreetId = form.Housenumber = form.HousenumberPostfix = "";
            var names = possible.Select(s => Fold(s.Name!)).Distinct().ToList();
            pendingStreet = names.Count == 1 ? names[0] : null;
            if (addresses.Count == 1 && pendingStreet != null)
            {
                var hit = addresses[0];
                form.StreetId = hit.Street.Id!;
                form.Housenumber = hit.Number;
                form.HousenumberPostfix = hit.Suffix;
            }
        }
        else if (pendingStreet != null && (question == Field.Number || location.StartsWith("hausnummer ")))
        {
            var number = Regex.Match(location, @"^(?:hausnummer\s*)?(\d{1,5})\s*([a-z])?$");
            if (number.Success)
            {
                var hits = streets.Where(s => Fold(s.Name ?? "") == pendingStreet && ValidNumber(s, number.Groups[1].Value)).ToList();
                form.StreetId = hits.Count == 1 ? hits[0].Id! : "";
                form.Housenumber = number.Groups[1].Value;
                form.HousenumberPostfix = number.Groups[2].Value;
            }
        }
        return addressStart;
    }

    private void ReadName(PickupForm form, string text, string location, int addressStart)
    {
        var firstPart = Regex.Split(text, @"[,.;!?]")[0].Trim();
        if (addressStart > 0 && addressStart < firstPart.Length && Normalize(firstPart).StartsWith(location[..addressStart], StringComparison.Ordinal))
            firstPart = firstPart[..addressStart].Trim();
        firstPart = Regex.Replace(firstPart, @"\s+(?:in der|in den|am|im|aus der|aus dem|wohnhaft in|wohnt in der)$", "", IgnoreCase);
        if (Regex.IsMatch(firstPart, @"^(?:an|in|am|im|von|aus|der|die|das|ich bin hier|hallo|vielen dank|bitte|und|es sind|wir haben|neue anmeldung)\b", IgnoreCase)) return;
        var name = Regex.Match(firstPart, @"^(?:(?:mein name ist|ich heiße|ich heisse|ich bin|name|familie|für|anmeldung für)\s*[:,-]?\s+)?(" + Person + ")$", IgnoreCase);
        if (addressStart == 0 || !name.Success) return;
        var person = name.Groups[1];
        // Eine freie Einzelangabe kann ein zusammengezogener Vor- und Nachname sein.
        // Ein einzelner Nachname ist mit „Familie …“ oder „Name …“ möglich.
        if (person.Index == 0 && !person.Value.Contains(' ')) return;
        if (person.Value.Split(' ').Any(word => word.Length is < 2 or > 40)) return;
        if (question != Field.Name && form.Customer != "" && person.Index == 0) return;
        if (!Regex.IsMatch(firstPart, @"\b(annahmestelle|straße|adresse|hausnummer|betrag|hinweis|kommentar|bäume|baum|euro|bitte|danke|abbrechen|korrektur|nicht|ja|nein|hallo|untertitel|tschüss|zuschauen|zuhören|aufnahme|speichern|stopp|stop)\b", IgnoreCase)
            && !Regex.IsMatch(Words(firstPart), @"\d"))
            form.Customer = person.Value;
    }

    private static bool ValidNumber(Street street, string value) =>
        uint.TryParse(value, out var number) && number > 0 && number >= street.LowestHouseNumber && number <= street.HighestHouseNumber;
}

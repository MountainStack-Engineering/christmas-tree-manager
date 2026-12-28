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
        var result = new Dictionary<string, string> { ["zwo"] = "2", ["eins"] = "1", ["einen"] = "1", ["null"] = "0", ["hundert"] = "100" };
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

    private enum Field { Start, Name, Address, ConfirmAddress, Number, Count, Amount, Point }
    private Field question;
    private bool awaitingChoice;
    private const string ChooseDraft = "Eine andere Anmeldung ist noch offen. Sag „Weiter“ für den bisherigen Entwurf oder „Neue Anmeldung“ zum Neustart.";
    private string? pendingStreet;
    private VoiceStreets? directory;
    private Address[] choices = [];
    private const RegexOptions IgnoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string TreeUnit = @"(?:(?:christ|krist|weihnachts|tannen)[\s-]*)?b(?:aum|äume|aeume|eume)\b";
    private const string TreePattern = @"\b(\d{1,4})\s*" + TreeUnit;
    private const string HouseLabel = @"(?:(?:haus\s*)?(?:nummer|nr\.?)\s*[:,-]?\s*)";
    private const string EuroPattern = @"(?<![\d.,])(\d{1,9})(?:[.,](\d{1,2})|\s+komma\s+(\d{1,2}))?\s*(?:euro\b|€)(?:(?:\s+|,\s*(?=\d{1,2}\s*cent\b))(?:und\s+)?(\d{1,2})\b(?!\s*(?:euro\b|€|" + TreeUnit + @"))(?:\s*cent\b)?)?";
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
    private static string Words(string s)
    {
        // Nur getrennte Zahlwörter mit eindeutigem Hausnummernzusatz zusammenziehen.
        // „8 und 20 Euro“ sind zwei Angaben.
        var words = Regex.Replace(Normalize(s), @"\b(\p{L}+) und (\p{L}+)(?= (?:[a-z]|[bcd]e)\b)", m =>
            Numbers.GetValueOrDefault(m.Value.Replace(" ", ""), m.Value));
        words = Regex.Replace(words, @"\b\p{L}+\b", m => Numbers.GetValueOrDefault(m.Value, m.Value));
        words = Regex.Replace(words, @"\b(\d{1,5})\s+([bcd])e\b", "$1 $2");
        words = Regex.Replace(words, @"\b(?:baumzahl|anzahl der bäume)\s*[:,-]?\s*(\d{1,4})\b(?!\s*(?:euro\b|€))", "$1 bäume");
        // Die lokale Erkennung schreibt Zahl und Einheit manchmal als ein Wort.
        return Regex.Replace(words, @"\b(\p{L}+?)(?=" + TreeUnit + ")", m =>
            Numbers.TryGetValue(m.Value, out var number) ? number + " " : m.Value);
    }

    // KI darf nur vollständige Textstellen zuordnen. Zahlen und Einheiten werden weiterhin lokal gelesen.
    internal static string? Arrange(string source, string[] quotes)
    {
        var (name, street, number, trees, amount, point, note) =
            (quotes[0], quotes[1], quotes[2], quotes[3], quotes[4], quotes[5], quotes[6]);
        if (quotes.All(string.IsNullOrWhiteSpace) ||
            Regex.IsMatch(source, @"\b(oder|vielleicht|ungefähr|weiß nicht|weiss nicht|doch nicht)\b", IgnoreCase)) return null;
        var remaining = source;
        foreach (var quote in quotes.Where(q => q.Length > 0).OrderByDescending(q => q.Length))
        {
            if (quote.Length > 500 || quote.Trim() != quote) return null;
            var match = Regex.Match(remaining, @"(?<![\p{L}\d])" + Regex.Escape(quote) + @"(?![\p{L}\d])", IgnoreCase);
            if (!match.Success) return null;
            remaining = remaining.Remove(match.Index, match.Length).Insert(match.Index, " ");
        }
        if (Regex.IsMatch(remaining, @"\b(annahmestelle|hinweis|kommentar)\b", IgnoreCase)) return null;
        if (Regex.IsMatch(Words(remaining), @"\d") && !Regex.IsMatch(source, @"\b(nein|korrektur|sondern|ich meine|doch)\b", IgnoreCase))
            return null;
        if (name != "" && !Regex.IsMatch(name, "^" + Person + "$", IgnoreCase)) return null;
        if (street != "" && !Regex.IsMatch(street, @"^[\p{L} .’'\-]+$")) return null;
        if (number != "" && !Regex.IsMatch(Words(number), @"^\d{1,5}\s*[a-z]?$")) return null;
        if (trees != "" && !Regex.IsMatch(Words(trees), "^" + TreePattern + "$")) return null;
        if (amount != "" && !Regex.IsMatch(Words(amount), "^" + EuroPattern + "$")) return null;
        if (point != "" && !Regex.IsMatch(point, @"^[\p{L} .’'\-]+$")) return null;
        var parts = new List<string>();
        if (name != "") parts.Add(name.Contains(' ') ? name : "Name " + name);
        if (street != "") parts.Add((street + " " + number).TrimEnd());
        else if (number != "") parts.Add("Hausnummer " + number);
        if (trees != "") parts.Add(trees);
        if (amount != "") parts.Add(amount);
        if (point != "") parts.Add("Annahmestelle " + point);
        if (note != "") parts.Add("Hinweis " + note);
        return string.Join(", ", parts);
    }

    // Nur ein vollständiger, eindeutiger Dialog liefert null und darf gespeichert werden.
    public string? Read(PickupForm form, List<Street> streets, List<RegistrationPoint> points, string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript) || transcript.Length > 2000)
            return "Bitte noch einmal sprechen.";
        var text = Regex.Replace(transcript.Trim(), @"\s+", " ").Trim(' ', '.', '!', '?', ',');
        if (awaitingChoice)
        {
            if (!text.Equals("weiter", StringComparison.OrdinalIgnoreCase)) return ChooseDraft;
            awaitingChoice = false;
            return NextQuestion(form, streets, points);
        }
        if (Regex.IsMatch(text, @"\b(oder|vielleicht|ungefähr|weiß nicht|weiss nicht|doch nicht)\b", IgnoreCase))
            return "Das war nicht eindeutig. Bitte die Angabe wiederholen.";

        if (question == Field.ConfirmAddress && choices.Length > 0)
        {
            if (ChooseAddress(form, text)) return NextQuestion(form, streets, points);
            if (Regex.IsMatch(text, @"^(?:nein|falsch|stimmt nicht|keine davon)$", IgnoreCase))
            {
                choices = [];
                return Ask(Field.Address, "Bitte Straße und Hausnummer wiederholen.");
            }
            if (Regex.IsMatch(Words(text), @"^(?:ja|genau|richtig|stimmt|korrekt|(?:nummer )?\d+)$") ||
                choices.Length > 1 && !Regex.IsMatch(Words(text), @"\d"))
                return NextQuestion(form, streets, points);
            choices = [];
        }
        var note = Regex.Match(text, @"\b(?:Hinweis|Kommentar)\s*[:,-]?\s+(.+)$", IgnoreCase);
        if (note.Success)
        {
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
        // Eine neue Person oder Adresse ist keine Antwort auf die letzte Rückfrage.
        // Bis zur Klärung darf auch ein nachgereichter Betrag nicht den alten Entwurf abschließen.
        if (ConflictsWithDraft(form, streets, text, location))
        {
            awaitingChoice = true;
            return ChooseDraft;
        }
        if (note.Success) form.Comment = note.Groups[1].Value;
        var addressStart = ReadAddress(form, streets, location);
        ReadName(form, text, location, addressStart);
        ReadNumbers(form, normal);
        if (Regex.IsMatch(location, @"\bcent\b")) form.Donation = "";
        ReadPoint(form, points, text);
        return NextQuestion(form, streets, points);
    }

    private bool ConflictsWithDraft(PickupForm form, List<Street> streets, string text, string location)
    {
        if (form.Customer == "" && form.StreetId == "" && pendingStreet == null) return false;
        var spoken = new PickupForm();
        directory ??= new VoiceStreets(streets);
        var probe = new VoiceIntake { directory = directory };
        var start = probe.ReadAddress(spoken, streets, location);
        if (start >= 0)
        {
            if (form.StreetId != "" && (spoken.StreetId != form.StreetId ||
                spoken.Housenumber != form.Housenumber || spoken.HousenumberPostfix != form.HousenumberPostfix))
                return true;
            if (pendingStreet != null && pendingStreet != probe.pendingStreet) return true;
        }
        if (form.Customer == "" || (question == Field.Point && start < 0)) return false;
        probe.ReadName(spoken, text, location, start);
        return spoken.Customer != "" && !spoken.Customer.Equals(form.Customer, StringComparison.OrdinalIgnoreCase);
    }

    private string? NextQuestion(PickupForm form, List<Street> streets, List<RegistrationPoint> points)
    {
        if (choices.Length == 1)
            return Ask(Field.ConfirmAddress, $"Meinst du {choices[0].WithPlace}? Ja oder nein?");
        if (choices.Length > 1)
        {
            var labels = choices.Select(c => c.WithPlace).ToArray();
            if (labels.Length > 3 || labels.Distinct().Count() != labels.Length)
            {
                choices = [];
                return Ask(Field.Address, "Bitte die Adresse mit Ort wiederholen oder im Formular auswählen.");
            }
            var options = string.Join(". ", labels.Select((label, i) => $"{i + 1}. {label}"));
            return Ask(Field.ConfirmAddress, $"Welche Adresse? {options}. Bitte die Nummer sagen.");
        }
        if (form.Customer.Length == 0) return Ask(Field.Name, "Auf welchen Namen? Bitte Vor- und Nachname.");
        if (form.StreetId.Length == 0 && pendingStreet != null)
            return Ask(Field.Number, "Welche Hausnummer?");
        var selected = streets.SingleOrDefault(s => s.Id == form.StreetId);
        if (selected == null || !VoiceStreets.InRange(selected, form.Housenumber))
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
        // Baumzahl und Eurobeträge wurden vor dem Abgleich entfernt.
        var numbers = Regex.Matches(location, @"(?<!\d)(\d{1,5})(?:\s*([a-z])\b)?(?![\p{L}\d])");
        if (numbers.Count > 1) return -1;
        var match = numbers.Count == 1 ? numbers[0] : null;
        var number = match?.Groups[1].Value ?? "";
        var suffix = match?.Groups[2].Value ?? "";
        var before = match == null ? location : location[..match.Index];
        var after = match == null ? "" : location[(match.Index + match.Length)..];
        before = Regex.Replace(before.TrimEnd(), HouseLabel + "$", "");

        if (pendingStreet != null && number != "" && before.Trim(' ', '.', ',') == "" &&
            (question == Field.Number || Regex.IsMatch(location, "^" + HouseLabel)))
        {
            var sections = streets.Where(s => VoiceStreets.Key(s.Name ?? "") == pendingStreet).ToArray();
            ResolveAddress(form, VoiceStreets.ByNumber(sections, number, after), number, suffix, true);
            return -1;
        }

        if (string.IsNullOrWhiteSpace(before)) return -1;
        var found = (directory ??= new VoiceStreets(streets)).Find(before, number, after);
        if (found == null) return -1;
        if (found.Exact) pendingStreet = found.Key;
        ResolveAddress(form, found.Streets, number, suffix, found.Exact);
        return found.Start;
    }

    private void ResolveAddress(PickupForm form, Street[] options, string number, string suffix, bool exact)
    {
        form.StreetId = form.Housenumber = form.HousenumberPostfix = "";
        choices = [];
        if (options.Length == 0)
        {
            pendingStreet = null;
            return;
        }
        if (exact && options.Length == 1)
        {
            Accept(form, new(options[0], number, suffix));
            return;
        }
        pendingStreet = null;
        choices = options.Select(s => new Address(s, number, suffix)).ToArray();
    }

    private void Accept(PickupForm form, Address address)
    {
        choices = [];
        pendingStreet = VoiceStreets.Key(address.Street.Name!);
        if (address.Number == "") return;
        form.StreetId = address.Street.Id!;
        form.Housenumber = address.Number;
        form.HousenumberPostfix = address.Suffix;
    }

    private bool ChooseAddress(PickupForm form, string text)
    {
        var answer = Words(text);
        if (choices.Length == 1)
        {
            if (answer is not ("ja" or "ja genau" or "ja bitte" or "genau" or "richtig" or "stimmt" or "korrekt")
                && VoiceStreets.Key(answer) != VoiceStreets.Key(choices[0].Street.Name!)) return false;
            Accept(form, choices[0]);
            return true;
        }
        var pick = Regex.Match(answer, @"^(?:(?:nummer|die|option) )?(1|2|3|erste|zweite|dritte)$");
        if (pick.Success)
        {
            int index = pick.Groups[1].Value switch { "1" or "erste" => 0, "2" or "zweite" => 1, _ => 2 };
            if (index >= choices.Length) return false;
            Accept(form, choices[index]);
            return true;
        }
        var key = VoiceStreets.Key(Regex.Replace(answer, @"^in\s+", ""));
        var matches = choices.Where(c => VoiceStreets.NamedPlace(c.Street, key) ||
            VoiceStreets.Key(c.Street.Name!) == key).ToArray();
        if (matches.Length != 1) return false;
        Accept(form, matches[0]);
        return true;
    }

    private sealed record Address(Street Street, string Number, string Suffix)
    {
        public string Label => $"{Street.Name?.Trim()} {Number}{Suffix}".TrimEnd();
        public string WithPlace => VoiceStreets.Place(Street) is { Length: > 0 } place ? $"{Label} in {place}" : Label;
    }

    private void ReadName(PickupForm form, string text, string location, int addressStart)
    {
        var firstPart = Regex.Split(text, @"[,.;!?]")[0].Trim();
        if (addressStart > 0 && addressStart < firstPart.Length && Normalize(firstPart).StartsWith(location[..addressStart], StringComparison.Ordinal))
            firstPart = firstPart[..addressStart].Trim();
        firstPart = Regex.Replace(firstPart, @"\s+(?:in der|in den|am|im|aus der|aus dem|wohnhaft in|wohnt in der)$", "", IgnoreCase);
        if (Regex.IsMatch(firstPart, @"^(?:an|in|am|im|von|aus|der|die|das|ich bin hier|hallo|vielen dank|bitte|und|es sind|wir haben|neue anmeldung)\b", IgnoreCase)) return;
        var name = Regex.Match(firstPart, @"^(?:(?:mein name ist|ich heiße|ich heisse|ich bin|name|familie|herr|frau|für|anmeldung für)\s*[:,-]?\s+)?(" + Person + ")$", IgnoreCase);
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
}

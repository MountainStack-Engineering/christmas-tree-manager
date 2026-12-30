using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

internal static class ExportPersonName
{
    private static readonly HashSet<string> Particles = new(StringComparer.OrdinalIgnoreCase)
    {
        "von", "van", "der", "den", "dem", "zu", "zur", "zum", "vom", "de", "del", "della",
        "da", "das", "dos", "di", "du", "des", "la", "le", "auf", "am", "im", "in", "ten", "ter"
    };

    private static readonly HashSet<string> Organizations = new(StringComparer.OrdinalIgnoreCase)
    {
        "Firma", "Fa.", "Fa", "GmbH", "gGmbH", "AG", "KG", "OHG", "UG", "GbR", "e.V.", "e.V",
        "e.K.", "eG", "Verein", "Feuerwehr", "Stadt", "Gemeinde", "Kindergarten", "Schule", "Praxis",
        "Hotel", "Gasthof", "Bäckerei", "Apotheke", "Hausverwaltung", "Autohaus", "Team", "Gruppe",
        "Jugendgruppe", "Jugendfeuerwehr", "Pfadfinder", "Löschzug", "Wache", "Außenwache", "FF", "FFW"
    };

    // Der ursprüngliche Datensatz behält beim Zusammenführen seinen Namen. Spätere
    // Teilbuchungen und Zusatzspenden ändern deshalb nicht die Namensreihenfolge.
    internal static async Task<HashSet<string>> PayPalIds(ApplicationDbContext db, IEnumerable<string> ids)
    {
        var keys = ids.ToArray();
        if (keys.Length == 0) return [];
        return await db.PayPalImports.AsNoTracking()
            .Where(p => p.RegistrationId != null && keys.Contains(p.RegistrationId) && p.ExtraDonationCents == null
                && (p.OriginId == null || p.OriginId == p.RegistrationId))
            .Select(p => p.RegistrationId!).ToHashSetAsync();
    }

    internal static string Staff(string? value)
    {
        var text = value?.Trim() ?? "";
        if (text.Contains('\n') || text.Contains('\r') || text.Contains('"')) return text;
        var people = text.Split([";", "/", "&", " + ", " und "], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (people.Length > 1)
        {
            var names = people.Select(person => Format(person)).ToArray();
            return names.SequenceEqual(people) ? text : string.Join("; ", names);
        }
        // "Müller, Max" ist bereits formatiert. "Müller Max, Huber Eva" sind zwei Helfer.
        var entries = text.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length > 1 && entries.All(e => Format(e) != e))
            return string.Join("; ", entries.Select(person => Format(person)));
        return Format(text);
    }

    internal static string Format(string? value, bool givenFirst = false)
    {
        var name = value?.Trim() ?? "";
        if (name.Contains(',') || name.Contains('\n') || name.Contains('\r')) return name;
        var parts = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || parts.Any(Organizations.Contains) ||
            parts.Any(p => !p.Any(char.IsLetter) || p.Any(c => !char.IsLetter(c) && c is not ('-' or '\'' or '’' or '.'))))
            return name;

        // Manuelle Erfassung: "Nachname Vorname". PayPal: "Vorname Nachname".
        if (givenFirst)
        {
            var surname = parts.Length - 1;
            while (surname > 0 && Particles.Contains(parts[surname - 1])) surname--;
            if (surname == 0 || parts[^1].EndsWith('.')) return name;
            return $"{string.Join(' ', parts[surname..])}, {string.Join(' ', parts[..surname])}";
        }

        var start = 0;
        while (start < parts.Length && parts[start] is "Dr." or "Prof." or "Herr" or "Frau" or "Familie" or "Fam.") start++;
        var end = start;
        while (end < parts.Length && Particles.Contains(parts[end])) end++;
        if (end >= parts.Length || parts[end].EndsWith('.')) return name;
        var given = parts[..start].Concat(parts[(end + 1)..]);
        var rest = string.Join(' ', given);
        var family = string.Join(' ', parts[start..(end + 1)]);
        return rest.Length == 0 ? family : $"{family}, {rest}";
    }
}

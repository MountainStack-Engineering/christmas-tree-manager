using System.Globalization;

namespace ChristmasTreeManager.Services;

public static class ExportNames
{
    public static int Year(IConfiguration? config) =>
        DateOnly.TryParseExact(config?["Aktion:Abholtag"], "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var day) ? day.Year : ActionSeason.Year(DateTime.UtcNow);

    public static string Download(IConfiguration? config, string? requested, string fallback)
    {
        var name = string.IsNullOrWhiteSpace(requested) ? fallback : requested;
        var title = name switch
        {
            "Registrations" => "Anmeldungen",
            "RegistrationPoints" => "Annahmestellen",
            "Streets" => "Strassen",
            "sammeltouren" => "Sammeltouren",
            "zetteltouren" => "Zetteltouren",
            "sammeltour" => "Sammeltour",
            "zetteltour" => "Zetteltour",
            _ when name.StartsWith("sammeltour-", StringComparison.Ordinal) => "Sammeltour_" + CollectionTourFiles.Slug(name["sammeltour-".Length..]),
            _ when name.StartsWith("zetteltour-", StringComparison.Ordinal) => "Zetteltour_" + CollectionTourFiles.Slug(name["zetteltour-".Length..]),
            _ => null
        };
        // Keep explicit custom names from legacy links, without paths or control characters.
        var result = title == null ? CollectionTourFiles.Slug(name) : $"Aktion-Christbaum-{Year(config)}_{title}";
        if (result.Length == 0) return $"Aktion-Christbaum-{Year(config)}_Ausgabe";
        return result[..Math.Min(result.Length, 150)].TrimEnd('-', '_');
    }
}

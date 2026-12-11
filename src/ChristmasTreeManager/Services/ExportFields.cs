using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

/// <summary>
/// Die Felder je Ausgabe. Abfrageparameter erweitern nie Umfang oder Spalten: Ein Filter, eine Sortierung, eine
/// Auswahl oder Erweiterung auf ein Feld, das die Ausgabe für das Konto nicht enthält, ist unzulässig (400).
/// </summary>
public static partial class ExportFields
{
    /// <summary>PDF und Vorschau einer Tour: je Abholung Adresse, Name, Bäume und Kommentar.</summary>
    public static IReadOnlySet<string> Pdf { get; } = new HashSet<string>(["Address", "Customer", "TreeCount", "Comment"], StringComparer.Ordinal);

    /// <summary>CSV und Excel einer Tour beim Umfang „Alle Touren“.</summary>
    public static IReadOnlySet<string> TourFile { get; } = new HashSet<string>(["Id", "Address", "Customer", "TreeCount", "Comment", "Phone", "Mail"], StringComparer.Ordinal);

    /// <summary>CSV und Excel einer Tour beim Umfang „Zugeordnete Touren“: ohne Mail.</summary>
    public static IReadOnlySet<string> TourFileWithoutMail { get; } = new HashSet<string>(["Id", "Address", "Customer", "TreeCount", "Comment", "Phone"], StringComparer.Ordinal);

    /// <summary>PDF einer Zetteltour: je Straße Ort, Name und Zettelzahl.</summary>
    public static IReadOnlySet<string> FlyerPdf { get; } = new HashSet<string>(["City", "Name", "DistributionTourFormCount"], StringComparer.Ordinal);

    /// <summary>Die Spalten einer Liste als Datei: die einfachen Eigenschaften ihres Zeilentyps, wie CSV und Excel sie schreiben.</summary>
    public static IReadOnlySet<string> Columns(Type row) => ExportService.GetProperties(row).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);

    private static readonly HashSet<string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        "and", "or", "not", "eq", "ne", "gt", "ge", "lt", "le", "null", "true", "false", "asc", "desc", "as", "in", "it", "np",
        "contains", "startswith", "endswith", "tolower", "toupper", "trim", "length", "DateTime", "DateTimeOffset", "Guid"
    };

    /// <summary>
    /// Nennen alle Abfrageparameter nur Felder dieser Ausgabe? Filter und Sortierung dürfen außerdem über die erlaubten
    /// Erweiterungen (<paramref name="navigations"/>) gehen, etwa die Straße einer Abholung; eine Auswahl nennt nur
    /// Spalten der Ausgabe, eine Erweiterung nur eine erlaubte.
    /// </summary>
    public static bool Allows(IQueryCollection query, IReadOnlySet<string> fields, params string[] navigations)
    {
        foreach (var (key, values) in query)
        {
            var name = key.TrimStart('$').ToLowerInvariant();
            var text = string.Join(",", values.ToArray());
            switch (name)
            {
                case "skip" or "top":
                    if (values.Any(value => !int.TryParse(value, out var number) || number < 0)) return false;
                    break;
                case "select":
                    // Eine Auswahl nennt Spalten der Ausgabe; ein umbenanntes Feld („X as Y“) oder ein Pfad ist keine Spalte.
                    if (Items(text).Any(item => !fields.Contains(item))) return false;
                    break;
                case "expand":
                    if (Items(text).Any(item => !navigations.Contains(item, StringComparer.Ordinal))) return false;
                    break;
                case "filter" or "orderby":
                    if (!OnlyFields(text, fields, navigations)) return false;
                    break;
            }
        }

        return true;
    }

    private static IEnumerable<string> Items(string text) => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Ein Ausdruck in Schreibweise der Abfragen („Name eq 'x'“, „x => x.Name == "x"“, „it.Name“): nur diese Felder.</summary>
    private static bool OnlyFields(string expression, IReadOnlySet<string> fields, string[] navigations)
    {
        var text = Literal().Replace(expression, " ");
        var parameters = Lambda().Matches(text).Select(match => match.Groups[1].Value).Append("it").ToHashSet(StringComparer.Ordinal);
        // „x.Name“ des Lambda-Parameters ist das Feld „Name“.
        foreach (var parameter in parameters) text = Regex.Replace(text, $@"(?<![\w.]){Regex.Escape(parameter)}\s*\.", " ");
        return Identifier().Matches(text).All(match =>
            Words.Contains(match.Value) || parameters.Contains(match.Value) || fields.Contains(match.Value) || navigations.Contains(match.Value, StringComparer.Ordinal));
    }

    [GeneratedRegex("'(?:[^']|'')*'|\"(?:[^\"\\\\]|\\\\.)*\"")]
    private static partial Regex Literal();

    [GeneratedRegex(@"(?<![\w.])([A-Za-z_]\w*)\s*=>")]
    private static partial Regex Lambda();

    [GeneratedRegex(@"(?<![\w.])[A-Za-z_][A-Za-z0-9_]*")]
    private static partial Regex Identifier();
}

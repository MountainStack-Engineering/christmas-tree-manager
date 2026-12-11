using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

/// <summary>
/// Die Felder je Tourausgabe. Abfrageparameter erweitern nie Umfang oder Spalten: Ein Filter, eine Sortierung, eine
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

    private static readonly HashSet<string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        "and", "or", "not", "eq", "ne", "gt", "ge", "lt", "le", "null", "true", "false", "asc", "desc", "as", "in", "it",
        "contains", "startswith", "endswith", "tolower", "toupper", "trim", "length"
    };

    /// <summary>Nennen alle Abfrageparameter nur Felder dieser Ausgabe?</summary>
    public static bool Allows(IQueryCollection query, IReadOnlySet<string> fields)
    {
        foreach (var (key, values) in query)
        {
            var name = key.TrimStart('$').ToLowerInvariant();
            if (name is "skip" or "top")
            {
                if (values.Any(value => !int.TryParse(value, out var number) || number < 0)) return false;
                continue;
            }

            if (name is not ("filter" or "orderby" or "select" or "expand")) continue;
            var text = Literal().Replace(string.Join(" ", values.ToArray()), " ");
            if (Identifier().Matches(text).Any(match => !Words.Contains(match.Value) && !fields.Contains(match.Value))) return false;
        }

        return true;
    }

    [GeneratedRegex("'(?:[^']|'')*'|\"(?:[^\"\\\\]|\\\\.)*\"")]
    private static partial Regex Literal();

    [GeneratedRegex(@"(?<![\w.])[A-Za-z_][A-Za-z0-9_]*")]
    private static partial Regex Identifier();
}

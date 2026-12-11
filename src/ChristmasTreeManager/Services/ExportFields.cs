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
    /// Nennen alle Abfrageparameter nur Felder dieser Ausgabe? Filter und Sortierung dürfen außerdem genau die Pfade in
    /// <paramref name="paths"/> nennen („Street/Name“), etwa die Straße einer Abholung, die als Spalte in der Datei
    /// steht; ein anderes Feld einer verknüpften Entität ist unzulässig, auch wenn eine Spalte so heißt. Eine Auswahl nennt
    /// nur Spalten der Ausgabe, eine Erweiterung nur die Entität eines erlaubten Pfads.
    /// </summary>
    public static bool Allows(IQueryCollection query, IReadOnlySet<string> fields, params string[] paths)
    {
        var navigations = paths.Select(path => path.Split('/')[0]).ToHashSet(StringComparer.Ordinal);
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
                    if (Items(text).Any(item => !navigations.Contains(item))) return false;
                    break;
                case "filter" or "orderby":
                    if (!OnlyFields(text, fields, paths)) return false;
                    break;
            }
        }

        return true;
    }

    private static IEnumerable<string> Items(string text) => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Ein Ausdruck in Schreibweise der Abfragen („Street/Name eq 'x'“, „x => x.Street.Name == "x"“, „it.Name“): Jeder
    /// Eigenschaftspfad ist ein Feld der Ausgabe oder einer der erlaubten Pfade. Methodenaufrufe („.Contains(…)“) zählen nicht.
    /// </summary>
    private static bool OnlyFields(string expression, IReadOnlySet<string> fields, string[] paths)
    {
        var text = Literal().Replace(expression, " ");
        var parameters = Lambda().Matches(text).Select(match => match.Groups[1].Value).Append("it").ToHashSet(StringComparer.Ordinal);
        // „x.Name“ des Lambda-Parameters ist das Feld „Name“.
        foreach (var parameter in parameters) text = Regex.Replace(text, $@"(?<![\w.]){Regex.Escape(parameter)}\s*\.", " ");
        return PropertyPath().Matches(text).All(match =>
        {
            var segments = Regex.Split(match.Value, @"\s*[/.]\s*");
            if (segments.Length == 1)
                return Words.Contains(match.Value) || parameters.Contains(match.Value) || fields.Contains(match.Value);
            return paths.Contains(string.Join("/", segments), StringComparer.Ordinal);
        });
    }

    [GeneratedRegex("'(?:[^']|'')*'|\"(?:[^\"\\\\]|\\\\.)*\"")]
    private static partial Regex Literal();

    [GeneratedRegex(@"(?<![\w.])([A-Za-z_]\w*)\s*=>")]
    private static partial Regex Lambda();

    /// <summary>Ein Bezeichner oder Pfad („Street/Name“, „Street.Name“); ein Punkt vor einem Methodenaufruf beendet ihn.</summary>
    [GeneratedRegex(@"(?<![\w.])[A-Za-z_]\w*(?:\s*(?:/|\.(?!\s*[A-Za-z_]\w*\s*\())\s*[A-Za-z_]\w*)*")]
    private static partial Regex PropertyPath();
}

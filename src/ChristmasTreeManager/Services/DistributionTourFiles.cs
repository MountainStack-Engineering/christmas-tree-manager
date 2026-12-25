namespace ChristmasTreeManager.Services;

/// <summary>Dateinamen der Zettelverteilung ohne Endung, mit derselben Schreibweise wie bei den Sammeltouren.</summary>
public static class DistributionTourFiles
{
    public const string ListName = "zetteltouren";

    private const string FilterPrefix = "x => x.DistributionTourId == ";

    public static string StreetFilter(string id) => FilterPrefix + Literal(id);

    public static bool IsStreetFilter(string? filter) => filter?.StartsWith(FilterPrefix, StringComparison.Ordinal) == true;

    /// <summary>Die ID als Zeichenkette im Filterausdruck; Rückstrich und Anführungszeichen sind maskiert.</summary>
    private static string Literal(string id) => $"\"{id.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    public static string DetailName(string? name)
    {
        var slug = CollectionTourFiles.Slug(name);
        return slug.Length == 0 ? "zetteltour" : $"zetteltour-{slug}";
    }
}

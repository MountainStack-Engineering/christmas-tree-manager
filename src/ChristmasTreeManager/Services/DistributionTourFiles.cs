namespace ChristmasTreeManager.Services;

/// <summary>Dateinamen der Zettelverteilung ohne Endung, mit derselben Schreibweise wie bei den Sammeltouren.</summary>
public static class DistributionTourFiles
{
    public const string ListName = "zetteltouren";

    public static string DetailName(string? name)
    {
        var slug = CollectionTourFiles.Slug(name);
        return slug.Length == 0 ? "zetteltour" : $"zetteltour-{slug}";
    }
}

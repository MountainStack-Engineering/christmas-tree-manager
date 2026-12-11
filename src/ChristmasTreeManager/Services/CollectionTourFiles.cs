using System.Text;
using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

public static class CollectionTourFiles
{
    public const string ListName = "sammeltouren";

    public static string DetailName(string? name)
    {
        var slug = Slug(name);
        return slug.Length == 0 ? "sammeltour" : $"sammeltour-{slug}";
    }

    /// <summary>Der Tourname für einen Dateinamen: klein, Umlaute als ae, oe, ue und ß als ss, alles andere als Bindestrich.</summary>
    public static string Slug(string? name)
    {
        var nameForFile = (name ?? string.Empty).Normalize(NormalizationForm.FormC).ToLowerInvariant()
            .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        return Regex.Replace(nameForFile, "[^a-z0-9]+", "-").Trim('-');
    }
}

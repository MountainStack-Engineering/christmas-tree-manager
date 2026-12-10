using System.Text;
using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

public static class CollectionTourFiles
{
    public const string ListName = "sammeltouren";

    public static string DetailName(string? name)
    {
        var nameForFile = (name ?? string.Empty).Normalize(NormalizationForm.FormC).ToLowerInvariant()
            .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        var slug = Regex.Replace(nameForFile, "[^a-z0-9]+", "-").Trim('-');
        return slug.Length == 0 ? "sammeltour" : $"sammeltour-{slug}";
    }
}

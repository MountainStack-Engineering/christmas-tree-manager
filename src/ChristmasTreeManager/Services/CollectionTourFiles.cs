using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

public static class CollectionTourFiles
{
    public const string ListName = "sammeltouren";

    public static string DetailName(string? name)
    {
        var normalized = (name ?? string.Empty).ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var letters = string.Concat(normalized.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        var slug = Regex.Replace(letters, @"[^\p{L}\p{Nd}]+", "-").Trim('-');
        return slug.Length == 0 ? "sammeltour" : $"sammeltour-{slug}";
    }
}

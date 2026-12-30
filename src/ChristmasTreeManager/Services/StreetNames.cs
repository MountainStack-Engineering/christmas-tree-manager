namespace ChristmasTreeManager.Services;

internal static class StreetNames
{
    private static readonly string[] Suffixes = ["strasse", "str.", "str"];

    // Nur die Endung vereinheitlichen. Der restliche Name muss exakt passen.
    internal static string Key(string value)
    {
        var name = value.Trim().ToLowerInvariant().Replace("ß", "ss");
        foreach (var suffix in Suffixes)
        {
            if (name.EndsWith(suffix, StringComparison.Ordinal))
                return name[..^suffix.Length].TrimEnd() + "strasse";
        }
        return name;
    }
}

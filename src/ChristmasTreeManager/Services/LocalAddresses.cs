using System.Globalization;

namespace ChristmasTreeManager.Services;

public sealed record MapPoint(double Lat, double Lng);

internal static class LocalAddresses
{
    private static readonly Lazy<Dictionary<string, MapPoint?>> Lookup = new(Read);

    public static MapPoint? Find(RunStop stop) =>
        Find(stop.Zip, stop.Street, $"{stop.Number}{stop.Suffix}");

    internal static MapPoint? Find(string zip, string street, string number) =>
        Lookup.Value.GetValueOrDefault(Key(zip, street, number));

    private static string Key(string zip, string street, string number)
    {
        var name = street.Trim().ToLowerInvariant().Replace("ß", "ss");
        if (name.EndsWith("str.", StringComparison.Ordinal)) name = name[..^1] + "asse";
        return $"{zip.Trim()}|{name}|{number.Replace(" ", "").ToLowerInvariant()}";
    }

    private static Dictionary<string, MapPoint?> Read()
    {
        using var stream = typeof(LocalAddresses).Assembly.GetManifestResourceStream("CollectionAddresses")!;
        using var reader = new StreamReader(stream);
        var result = new Dictionary<string, MapPoint?>();
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split('\t');
            var key = Key(fields[0], fields[1], fields[2]);
            var point = new MapPoint(double.Parse(fields[3], CultureInfo.InvariantCulture),
                double.Parse(fields[4], CultureInfo.InvariantCulture));
            // Keine geratenen Hausnummern, auch nicht bei mehreren Treffern.
            if (!result.TryAdd(key, point) && result[key] != point) result[key] = null;
        }
        return result;
    }
}

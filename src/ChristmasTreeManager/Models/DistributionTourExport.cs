using System.Security.Cryptography;
using System.Text;
using ChristmasTreeManager.Data.Application;

namespace ChristmasTreeManager.Models;

public class DistributionTourExport
{
    public string? Id { get; set; }

    public string? Name { get; set; }

    public string Staff { get; set; } = string.Empty;

    public List<Street> Streets { get; set; } = [];

    internal FlyerRoute? Route { get; set; }

    // Umteilungen und neue Hausnummernbereiche machen einen gespeicherten Plan ungültig.
    internal static string StreetKey(IEnumerable<Street> streets)
    {
        var rows = streets.OrderBy(s => s.Id, StringComparer.Ordinal).Select(s => FormattableString.Invariant(
            $"{s.Id}|{s.Name}|{s.ZipCode}|{s.City}|{s.District}|{s.LowestHouseNumber}|{s.HighestHouseNumber}|{s.DistributionTourFormCount}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', rows))));
    }

    public static DistributionTourExport Create(DistributionTour tour, List<Street> streets)
    {
        return new DistributionTourExport()
        {
            Id = tour.Id,
            Name = tour.Name,
            Staff = tour.Staff,
            Streets = streets
        };
    }
}

public sealed record DistributionTourPrintRow(string Name, int StreetCount, long FormCount);

public sealed record DistributionTourPrintPreview(
    IReadOnlyList<DistributionTourPrintRow> Tours, int EmptyTourCount, int? UnassignedStreetCount);

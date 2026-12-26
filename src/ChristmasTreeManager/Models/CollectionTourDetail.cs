namespace ChristmasTreeManager.Models;

public sealed record CollectionTourSummary(CollectionTour Tour, long TreeCount);

internal static class TreeLabel
{
    internal static string For(long count) => count == 1 ? "1 Baum" : $"{count} Bäume";
}

public sealed record CollectionStreetGroup(string Id, uint Position, string Name, IReadOnlyList<RegistrationExport> Pickups);

public sealed record CollectionTourDetail(CollectionTour Tour, int StreetCount, IReadOnlyList<CollectionStreetGroup> Streets)
{
    public IEnumerable<RegistrationExport> Pickups => Streets.SelectMany(street => street.Pickups);
}

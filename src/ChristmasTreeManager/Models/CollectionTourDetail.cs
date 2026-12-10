namespace ChristmasTreeManager.Models;

public sealed record CollectionTourSummary(CollectionTour Tour, int StreetCount, int PickupCount, long TreeCount);

public sealed record CollectionStreetGroup(string Id, uint Position, string Name, IReadOnlyList<RegistrationExport> Pickups);

public sealed record CollectionTourDetail(CollectionTour Tour, int StreetCount, IReadOnlyList<CollectionStreetGroup> Streets)
{
    public IEnumerable<RegistrationExport> Pickups => Streets.SelectMany(street => street.Pickups);
}

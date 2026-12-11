namespace ChristmasTreeManager.Models;

public sealed record DistributionTourSummary(DistributionTour Tour, int StreetCount, long FormCount);

/// <summary>Eine Zetteltour mit ihren Straßen nach Namen, bei gleichem Namen nach ID.</summary>
public sealed record DistributionTourDetail(DistributionTour Tour, IReadOnlyList<Street> Streets)
{
    public long FormCount => Streets.Sum(street => (long)street.DistributionTourFormCount);
}

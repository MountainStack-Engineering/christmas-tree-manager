namespace ChristmasTreeManager.Services;

public sealed class DistributionTourHasStreetsException(IReadOnlyList<string> streets)
    : InvalidOperationException("Tour kann nicht gelöscht werden")
{
    public IReadOnlyList<string> Streets { get; } = streets;
}

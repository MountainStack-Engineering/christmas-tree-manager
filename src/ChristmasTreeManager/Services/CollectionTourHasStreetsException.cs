namespace ChristmasTreeManager.Services;

public sealed class CollectionTourHasStreetsException(IReadOnlyList<string> streets)
    : InvalidOperationException("Tour kann nicht gelöscht werden")
{
    public IReadOnlyList<string> Streets { get; } = streets;
}

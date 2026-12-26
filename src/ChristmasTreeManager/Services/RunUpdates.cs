namespace ChristmasTreeManager.Services;

// One app instance. Deliver only an invalidation, every subscriber rechecks its own access.
public sealed class RunUpdates
{
    internal event Action? Changed;
    internal void Publish() => Changed?.Invoke();
}

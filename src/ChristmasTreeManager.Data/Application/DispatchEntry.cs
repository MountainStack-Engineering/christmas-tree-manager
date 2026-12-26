using System.ComponentModel.DataAnnotations;

namespace ChristmasTreeManager.Data.Application;

// Overrides the street plan only for this registration. Deleted with it.
public sealed class RunAssignment
{
    [Key] public required string RegistrationId { get; set; }
    public required string TourId { get; set; }
    public CollectionTourEntity Tour { get; set; } = null!;
    public bool Retry { get; set; }
}

public enum DispatchKind { State, Problem, Resolved, Message, Received, Support, Retry, Pickup }

public sealed class DispatchEntry
{
    [Key] public long Id { get; set; }
    public int Year { get; set; }
    public DateTime AtUtc { get; set; }
    public required string TourId { get; set; }
    public DispatchKind Kind { get; set; }
    public required string Text { get; set; }
    public long? ReplyTo { get; set; }
}

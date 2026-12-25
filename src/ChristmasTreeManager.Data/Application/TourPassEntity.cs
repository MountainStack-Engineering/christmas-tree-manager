using System.ComponentModel.DataAnnotations;

namespace ChristmasTreeManager.Data.Application;

// Each print has its own tour code, PIN verifier and attempt counter.
public sealed class TourPassEntity
{
    [Key] public required string Digest { get; set; }
    public required string CollectionTourId { get; set; }
    public CollectionTourEntity CollectionTour { get; set; } = null!;
    public required string IssuerId { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public string? PinHash { get; set; }
    public int Attempts { get; set; }
    public DateTime? LastAttemptUtc { get; set; }
}

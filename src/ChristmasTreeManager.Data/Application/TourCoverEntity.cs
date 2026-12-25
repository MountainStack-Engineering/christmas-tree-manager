using System.ComponentModel.DataAnnotations;

namespace ChristmasTreeManager.Data.Application;

// Ohne Tour-Fremdschlüssel handelt es sich um die gemeinsame Vorlage der Sammeltouren.
public sealed class TourCoverEntity
{
    [Key] public required string Id { get; set; }
    public string? CollectionTourId { get; set; }
    public CollectionTourEntity? CollectionTour { get; set; }
    public required string Content { get; set; }
    [ConcurrencyCheck] public Guid Revision { get; set; }
}

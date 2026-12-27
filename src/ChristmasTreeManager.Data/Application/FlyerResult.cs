using System.ComponentModel.DataAnnotations;

namespace ChristmasTreeManager.Data.Application;

// Historische Planwerte bleiben auch nach einer Neueinteilung der Straßen erhalten.
public sealed class FlyerResult
{
    public int Year { get; set; }
    public required string TourId { get; set; }
    public required string TourName { get; set; }
    public long Planned { get; set; }
    public long LeftOver { get; set; }
    public int Minutes { get; set; }
    [ConcurrencyCheck] public Guid Revision { get; set; }
}

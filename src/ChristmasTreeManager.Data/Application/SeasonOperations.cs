using System.ComponentModel.DataAnnotations;

namespace ChristmasTreeManager.Data.Application;

// No names, addresses, text or previous values of pickups are copied into the log.
public sealed class PickupChange
{
    [Key] public long Id { get; set; }
    public int Year { get; set; }
    public DateTime AtUtc { get; set; }
    public required string PickupId { get; set; }
    public required string Actor { get; set; }
    public required string Action { get; set; }
}

public sealed class SeasonPlan
{
    [Key, System.ComponentModel.DataAnnotations.Schema.DatabaseGenerated(System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedOption.None)]
    public int Year { get; set; }
    public DateOnly Pickup { get; set; }
    public DateOnly ImportFrom { get; set; }
    public required string Marker { get; set; }
}

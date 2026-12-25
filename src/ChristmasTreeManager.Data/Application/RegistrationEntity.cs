using System.ComponentModel.DataAnnotations;

namespace ChristmasTreeManager.Data.Application;

public enum CollectionStatus { Open, Collected, Missing }

public class RegistrationEntity : AuditableEntity
{
    [Key]
    public required string Id { get; set; }

    public required string RegistrationPointId { get; set; }
    public RegistrationPointEntity RegistrationPoint { get; set; } = null!;

    public DateTime RegistrationDate { get; set; } = DateTime.UtcNow;

    public required string Customer { get; set; }

    public required string StreetId { get; set; }
    public StreetEntity Street { get; set; } = null!;

    public required uint Housenumber { get; set; }

    public string HousenumberPostfix { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string Mail { get; set; } = string.Empty;

    public uint TreeCount { get; set; } = 1;

    public double Donation { get; set; } = 0.0;

    public string Comment { get; set; } = string.Empty;

    public CollectionStatus CollectionStatus { get; set; }
    public long CollectionRevision { get; set; }
    public DateTime? CollectionChangedAt { get; set; }
    public string? CollectionChangedBy { get; set; }
    public string? CrewNote { get; set; }
    public double? PickupLatitude { get; set; }
    public double? PickupLongitude { get; set; }

    public string DisplayHousenumber
    {
        get
        {
            return Housenumber.ToString() + HousenumberPostfix;
        }
    }
}

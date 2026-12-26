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

    [ConcurrencyCheck] public Guid EditVersion { get; set; }
    public long DonationCents { get; set; }

    // Existing form and export contracts expose euros. Persistence and sums use cents.
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal Donation
    {
        get => DonationCents / 100m;
        set => DonationCents = ToCents(value);
    }

    public static long ToCents(decimal value)
    {
        if (value < 0 || value > 999999999.99m)
            throw new ArgumentOutOfRangeException(nameof(value));
        return checked((long)decimal.Round(value * 100m, 0, MidpointRounding.AwayFromZero));
    }

    public string Comment { get; set; } = string.Empty;

    public RunAssignment? Assignment { get; set; }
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

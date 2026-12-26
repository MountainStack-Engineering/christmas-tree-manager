using System.ComponentModel.DataAnnotations;

namespace ChristmasTreeManager.Data.Application;

// Nur zusätzliche Buchungen. Der Rest des Gesamtbetrags und der Baumzahl
// gehört zur ursprünglichen Anmeldung mit deren Datum und Annahmestelle.
public sealed class RegistrationPart
{
    [Key] public required string Id { get; set; }
    public required string RegistrationId { get; set; }
    public RegistrationEntity Registration { get; set; } = null!;
    public required string RegistrationPointId { get; set; }
    public RegistrationPointEntity RegistrationPoint { get; set; } = null!;
    public DateTime RegistrationDate { get; set; }
    public uint TreeCount { get; set; }
    public long DonationCents { get; set; }
}

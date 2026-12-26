using System.ComponentModel.DataAnnotations;

namespace ChristmasTreeManager.Data.Application;

// Der Schlüssel bleibt nach dem Löschen der Abholung für die Dublettenprüfung erhalten.
public sealed class PayPalImportEntity
{
    [Key] public required string PaymentKey { get; set; }
    // Separat vom Fall einer nachträglich gelöschten Abholung.
    public bool Dismissed { get; set; }
    public string? RegistrationId { get; set; }
    // Bei einer Zusammenführung bleibt die ursprüngliche Buchung für die Auswertung erhalten.
    public string? OriginId { get; set; }
    public RegistrationEntity? Registration { get; set; }
    // Nur für separat bezahlte Spenden belegt. Eine Anmeldung behält ihren ursprünglichen Betrag.
    public long? ExtraDonationCents { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime ImportedAt { get; set; }
}

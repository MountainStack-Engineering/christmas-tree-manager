using System.ComponentModel.DataAnnotations;

namespace ChristmasTreeManager.Data.Application;

// Nur offene Nachfragen. Keine Kopie von Mailadresse, Nachricht oder Zahlungsdetails.
public sealed class PayPalInquiry
{
    [Key] public required string PaymentKey { get; set; }
    public int Year { get; set; }
    public DateTime StartedUtc { get; set; }
}

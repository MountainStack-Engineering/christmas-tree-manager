namespace ChristmasTreeManager.Services;

internal sealed record PayPalMail(string Link, string Label)
{
    internal static PayPalMail? Create(PayPalItem item)
    {
        var payment = item.Source;
        var email = payment.Email.Trim();
        if (!TaskRecipient.Valid(email)) return null;

        var ask = item is PayPalDraft { Open: true, AddressNeedsReview: true };
        var action = $"Aktion Christbaum {ActionSeason.Year(payment.Day)}";
        var kind = item is PayPalDonation ? "Spende" : "Zahlung";
        var subject = ask ? $"{action} – Rückfrage zur Abholadresse" : $"{action} – Vielen Dank für Ihre {kind}";
        var body = $"Guten Tag,\r\n\r\nvielen Dank für Ihre {kind} über PayPal am {payment.Day:dd.MM.yyyy} zur {action}!\r\n\r\n";
        if (ask)
        {
            body += "Leider konnten wir Ihre Abholadresse nicht eindeutig zuordnen. "
                + "Damit wir Ihren Christbaum am richtigen Ort abholen, antworten Sie bitte auf diese E-Mail "
                + "mit Ihrer vollständigen Abholadresse.\r\n\r\n"
                + "Straße und Hausnummer (ggf. mit Zusatz)\r\nPostleitzahl und Ort\r\nOrtsteil (falls vorhanden)\r\n\r\n"
                + "Vielen Dank für Ihre Hilfe!\r\n\r\n";
        }
        body += "Freundliche Grüße\r\nIhr Team der Aktion Christbaum\r\nFreiwillige Feuerwehren Stadt Traunstein und Surberg";

        var at = email.LastIndexOf('@');
        var to = Uri.EscapeDataString(email[..at]) + email[at..];
        var link = $"mailto:{to}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";
        return new(link, ask ? "Adresse per E-Mail klären" : "E-Mail schreiben");
    }
}

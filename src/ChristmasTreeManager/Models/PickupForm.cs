using System.Globalization;
using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Models;

/// <summary>Meldung zu einem Feld des Erfassungsformulars.</summary>
public sealed record PickupFormError(string Field, string Label, string Message);

/// <summary>
/// Eingaben des Erfassungsformulars. Hausnummer, Baumanzahl und Betrag bleiben Text, damit sie leer sein
/// können und jede Eingabe eine deutsche Meldung statt einer Ausnahme ergibt. Erst nach bestandener Prüfung
/// entsteht daraus eine <see cref="Registration"/>.
/// </summary>
public sealed partial class PickupForm
{
    public DateTime? RegistrationDate { get; set; }

    public string RegistrationPointId { get; set; } = string.Empty;

    public string Customer { get; set; } = string.Empty;

    public string StreetId { get; set; } = string.Empty;

    public string Housenumber { get; set; } = string.Empty;

    public string HousenumberPostfix { get; set; } = string.Empty;

    public string TreeCount { get; set; } = string.Empty;

    public string Donation { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string Mail { get; set; } = string.Empty;

    public string Comment { get; set; } = string.Empty;

    /// <summary>Startwert des Felds „Anzahl Bäume“ im neuen Formular und im Folgeformular: 1 Baum.</summary>
    public const string PrefilledTreeCount = "1";

    /// <summary>Startwert des Felds „Betrag in Euro“ im neuen Formular und im Folgeformular: 3 Euro.</summary>
    public const string PrefilledDonation = "3";

    /// <summary>
    /// Neues Formular mit dem heutigen Tag. Anzahl Bäume ist mit 1 und Betrag mit 3 Euro vorbelegt. Beide Werte
    /// stehen als Text im Feld, lassen sich ändern und leeren und werden so gespeichert, wie sie dort stehen;
    /// der Betrag rechnet nicht mit der Anzahl der Bäume mit.
    /// </summary>
    public static PickupForm CreateDefault(DateTime today, string? onlyRegistrationPointId = null) => new()
    {
        RegistrationDate = AsCalendarDay(today),
        RegistrationPointId = onlyRegistrationPointId ?? string.Empty,
        TreeCount = PrefilledTreeCount,
        Donation = PrefilledDonation
    };

    /// <summary>
    /// Folgeformular nach „Speichern &amp; neu“: Datum und Annahmestelle bleiben, Anzahl Bäume steht wieder auf 1
    /// und Betrag wieder auf 3 Euro, alles andere ist leer.
    /// </summary>
    public PickupForm NextEntry() => new()
    {
        RegistrationDate = RegistrationDate is null ? null : AsCalendarDay(RegistrationDate.Value),
        RegistrationPointId = RegistrationPointId,
        TreeCount = PrefilledTreeCount,
        Donation = PrefilledDonation
    };

    /// <summary>
    /// Prüft alle Pflichtfelder in Formularreihenfolge. Liefert nur bei bestandener Prüfung eine Abholung.
    /// </summary>
    public bool TryCreateRegistration(out Registration? registration, out IReadOnlyList<PickupFormError> errors)
    {
        var found = new List<PickupFormError>();
        uint housenumber = 0, treeCount = 0;
        decimal donation = 0;

        if (RegistrationDate is null)
            found.Add(new(nameof(RegistrationDate), "Anmeldedatum", "Bitte Anmeldedatum angeben."));
        if (string.IsNullOrWhiteSpace(RegistrationPointId))
            found.Add(new(nameof(RegistrationPointId), "Annahmestelle", "Bitte Annahmestelle auswählen."));
        if (string.IsNullOrWhiteSpace(Customer))
            found.Add(new(nameof(Customer), "Name", "Bitte Namen angeben."));
        if (string.IsNullOrWhiteSpace(StreetId))
            found.Add(new(nameof(StreetId), "Straße", "Bitte Straße auswählen."));

        if (string.IsNullOrWhiteSpace(Housenumber))
            found.Add(new(nameof(Housenumber), "Hausnummer", "Bitte Hausnummer angeben."));
        else if (!TryParseCount(Housenumber, out housenumber) || housenumber < 1)
            found.Add(new(nameof(Housenumber), "Hausnummer", "Bitte nur die Zahl angeben. Buchstaben wie „b“ gehören in „Zusatz“."));

        if (string.IsNullOrWhiteSpace(TreeCount))
            found.Add(new(nameof(TreeCount), "Anzahl Bäume", "Bitte Anzahl der Bäume angeben."));
        else if (!TryParseCount(TreeCount, out treeCount))
            found.Add(new(nameof(TreeCount), "Anzahl Bäume", "Bitte die Anzahl der Bäume als ganze Zahl angeben."));

        if (string.IsNullOrWhiteSpace(Donation))
            found.Add(new(nameof(Donation), "Betrag", "Bitte Betrag angeben."));
        else if (!TryParseAmount(Donation, out donation))
            found.Add(new(nameof(Donation), "Betrag", "Bitte den Betrag als Zahl angeben, zum Beispiel 12,50."));

        errors = found;
        if (found.Count > 0)
        {
            registration = null;
            return false;
        }

        registration = new Registration
        {
            RegistrationDate = AsCalendarDay(RegistrationDate!.Value),
            RegistrationPointId = RegistrationPointId,
            Customer = Customer.Trim(),
            StreetId = StreetId,
            Housenumber = housenumber,
            HousenumberPostfix = HousenumberPostfix.Trim(),
            TreeCount = treeCount,
            Donation = donation,
            Phone = Phone.Trim(),
            Mail = Mail.Trim(),
            Comment = Comment.Trim()
        };
        return true;
    }

    /// <summary>Ganze Zahl ohne Vorzeichen aus den Ziffern 0 bis 9; alles andere, auch ein Überlauf, ist ungültig.</summary>
    public static bool TryParseCount(string? text, out uint value) =>
        uint.TryParse((text ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);

    /// <summary>Betrag mit Dezimalkomma wie „12,50“; ein Punkt und ein angehängtes Eurozeichen sind erlaubt.</summary>
    public static bool TryParseAmount(string? text, out decimal value)
    {
        value = 0;
        var match = AmountPattern().Match((text ?? string.Empty).Trim());
        if (!match.Success) return false;

        var normalized = match.Groups["whole"].Value + (match.Groups["cents"].Success ? "." + match.Groups["cents"].Value : string.Empty);
        return decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// Der Kalendertag als UTC-Wert: Postgres speichert das Anmeldedatum als Zeitpunkt mit Zeitzone und nimmt nur UTC an.
    /// Es wird nichts umgerechnet, der Tag bleibt der eingegebene.
    /// </summary>
    private static DateTime AsCalendarDay(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);

    [GeneratedRegex(@"^(?<whole>[0-9]{1,9})(?:[.,](?<cents>[0-9]{1,2}))?(?:\s*€)?$", RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();
}

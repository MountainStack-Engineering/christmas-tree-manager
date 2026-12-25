namespace ChristmasTreeManager.Services;

/// <summary>Ein Fachrecht des Katalogs mit fester Kennung, Bezeichnung, Bereich und Wirkung, wie im Editor.</summary>
public sealed record Right(string Id, string Group, string Label, bool Scoped, string[] Needs, bool Privileged, string Effect);

/// <summary>Eine Aktion der Profilseite; jedes angemeldete Konto hat sie, sie steht nicht im Editor.</summary>
public sealed record ProfileAction(string Id, string Label, string Effect);

/// <summary>
/// Rechtekatalog, Startbelegung und Meldungen der Rollenrechte (Spezifikation 32). Rechte stehen als Rollen-Claims
/// (<see cref="ClaimType"/>), Tourzuordnungen als Konto-Claims (<see cref="TourClaimType"/>) im Identity-Speicher.
/// </summary>
public static class Rights
{
    /// <summary>Rollen-Claim eines Rechts. Wert: die Kennung, bei Sammlungsrechten mit Umfang, etwa „sammlung.lesen:zugeordnet“.</summary>
    public const string ClaimType = "ctm:recht";

    /// <summary>Konto-Claim einer Sammeltour-Zuordnung. Wert: die Id der Sammeltour.</summary>
    public const string TourClaimType = "ctm:sammeltour";

    /// <summary>Kennzeichen der Entwickleranmeldung „admin“; wirkt nur in der Entwicklungsumgebung.</summary>
    public const string DeveloperClaimType = "ctm:entwickler";

    public const string AllTours = "alle";
    public const string AssignedTours = "zugeordnet";
    public const string SuperUser = "SuperUser";

    public const string Admin = "verwaltung.konten";
    public const string PickupsCreate = "abholungen.erfassen";
    public const string PickupsRead = "abholungen.lesen";
    public const string PickupsEdit = "abholungen.aendern";
    public const string PickupsDelete = "abholungen.loeschen";
    public const string PickupsExport = "abholungen.exportieren";
    public const string PayPalImport = "geld.paypal";
    public const string Money = "geld.kennzahlen";
    public const string ToursRead = "sammlung.lesen";
    public const string ToursPrint = "sammlung.ausdruck";
    public const string ToursExport = "sammlung.exportieren";
    public const string ToursOperate = "sammlung.einsatz";
    public const string ToursMaintain = "sammlung.pflegen";
    public const string FlyersRead = "zettel.lesen";
    public const string FlyersMaintain = "zettel.pflegen";
    public const string StreetsRead = "strassen.lesen";
    public const string StreetsMaintain = "strassen.pflegen";
    public const string PointsRead = "annahmestellen.lesen";
    public const string PointsMaintain = "annahmestellen.pflegen";

    public static IReadOnlyList<(string Id, string Label)> Groups { get; } =
    [
        ("abholungen", "Abholungen"),
        ("geld", "Geld"),
        ("sammlung", "Sammlung"),
        ("zettel", "Zettelverteilung"),
        ("strassen", "Straßen"),
        ("annahmestellen", "Annahmestellen"),
        ("verwaltung", "Verwaltung")
    ];

    public static IReadOnlyList<Right> Catalog { get; } =
    [
        new(PickupsCreate, "abholungen", "Abholungen erfassen", false, [], false,
            "Neue Abholung samt Betrag anlegen. Auswahl aller Annahmestellen und Straßen, Tour in der Meldung, nur selbst Erfasstes dieser Sitzung."),
        new(PickupsRead, "abholungen", "Abholungen suchen und lesen", false, [], false,
            "Liste, Suche, Filter und Trefferzahl mit allen Feldern samt Telefon, E-Mail und Betrag; auf Start Bäume je Tag und Annahmestelle, zuletzt Erfasstes."),
        new(PickupsEdit, "abholungen", "Abholungen korrigieren", false, [PickupsRead], false,
            "Abholung öffnen und jedes Feld samt Betrag ändern, auch über „Korrigieren“ im Tourdetail."),
        new(PickupsDelete, "abholungen", "Abholungen löschen", false, [PickupsRead], false,
            "Abholung endgültig löschen. Nötig auch, um eine Straße oder Annahmestelle mit Abholungen zu löschen."),
        new(PickupsExport, "abholungen", "Abholungen als Datei ausgeben", false, [PickupsRead], false,
            "CSV und Excel der Abholungsliste mit allen 20 Spalten samt Telefon, E-Mail und Betrag."),
        new(PayPalImport, "geld", "PayPal-Zahlungen importieren", false, [PickupsRead, PickupsCreate], false,
            "Zahlungseingänge mit Abholadresse aus PayPal lesen und nach Prüfung als Abholung übernehmen."),
        new(Money, "geld", "Einnahmen und Spenden sehen", false, [], false,
            "Auf Start die Summen „Einnahmen“ und „Spenden“ und ihr Verlauf je Tag."),
        new(ToursRead, "sammlung", "Sammeltouren lesen", true, [], false,
            "Tourkarten auf Start, Tourliste, Tourdetail mit Kopf und Suche. Bei zugeordneten Touren nur diese und ohne E-Mail."),
        new(ToursPrint, "sammlung", "Tour als PDF ausdrucken", true, [ToursRead], false,
            "PDF des Tourdetails samt Vorschau: Kopf, Adresse, Name, Bäume, Kommentar, Summe; ohne Telefon und E-Mail."),
        new(ToursExport, "sammlung", "Sammellisten als Datei ausgeben", true, [ToursRead], false,
            "CSV und Excel von Tourliste und Tourdetail samt Vorschau, mit Telefon und E-Mail; bei zugeordneten Touren ohne E-Mail."),
        new(ToursOperate, "sammlung", "Abholstatus im Einsatz ändern", true, [ToursRead], false,
            "Abholungen der freigegebenen Sammeltouren als abgeholt oder fehlend markieren und wieder öffnen."),
        new(ToursMaintain, "sammlung", "Sammeltouren pflegen", false, [ToursRead], false,
            "Touren anlegen, Name, Team und Fahrzeug ändern, leere Touren löschen. Nur mit Umfang „Alle Touren“."),
        new(FlyersRead, "zettel", "Zettelverteilung lesen und ausgeben", false, [], false,
            "Zetteltouren mit Straßen und Zettelzahl, Tourliste als PDF, CSV und Excel, Tourdetail als PDF."),
        new(FlyersMaintain, "zettel", "Zettelverteilung pflegen", false, [FlyersRead], false,
            "Zetteltouren anlegen, ändern und löschen."),
        new(StreetsRead, "strassen", "Straßen lesen und ausgeben", false, [], false,
            "Straßenliste mit Touren, Position und Zettelzahl, als CSV und Excel; auf Start „Zu klären“."),
        new(StreetsMaintain, "strassen", "Straßen pflegen", false, [StreetsRead], false,
            "Straßen anlegen, ändern, Touren zuordnen und löschen; mit Abholungen nur zusammen mit „Abholungen löschen“."),
        new(PointsRead, "annahmestellen", "Annahmestellen lesen und ausgeben", false, [], false,
            "Liste mit Name und Adresse, als CSV und Excel."),
        new(PointsMaintain, "annahmestellen", "Annahmestellen pflegen", false, [PointsRead], false,
            "Annahmestellen anlegen, ändern und löschen; mit Abholungen nur zusammen mit „Abholungen löschen“."),
        new(Admin, "verwaltung", "Benutzer, Rollen und Rechte verwalten", false, [], true,
            "Alle Konten sehen, anlegen, ändern, löschen; Rollen, Touren und Rechte vergeben, höchstens bis zu den eigenen Rechten. Auch die technischen Adressen für Berichte und Uploads.")
    ];

    public static IReadOnlyList<ProfileAction> ProfileActions { get; } =
    [
        new("konto.profil", "Eigenes Profil lesen", "Die heutige Profilseite öffnen; das eigene Konto mit Id, Name, E-Mail, Bestätigung und Rollen lesen."),
        new("konto.passwort", "Eigenes Passwort ändern", "Mit dem bisherigen Passwort ein neues setzen."),
        new("konto.abmelden", "Abmelden", "Die eigene Anmeldung beenden.")
    ];

    /// <summary>Vorlagen der Startbelegung in ihrer Reihenfolge; je Recht der Umfang („alle“ oder „zugeordnet“).</summary>
    public static IReadOnlyList<(string Template, IReadOnlyDictionary<string, string> Grants)> Templates { get; } =
    [
        ("Orga", Catalog.ToDictionary(right => right.Id, _ => AllTours)),
        ("Annahme", new Dictionary<string, string> { [PickupsCreate] = AllTours, [PickupsRead] = AllTours, [PickupsEdit] = AllTours }),
        ("Tourteam", new Dictionary<string, string> { [ToursRead] = AssignedTours, [ToursPrint] = AssignedTours, [ToursOperate] = AssignedTours })
    ];

    public static Right? Find(string id) => Catalog.FirstOrDefault(right => right.Id == id);

    public static string LabelOf(string id) => Find(id)?.Label ?? ProfileActions.FirstOrDefault(a => a.Id == id)?.Label ?? id;

    public static string ScopeLabel(string scope) => scope == AssignedTours ? "Zugeordnete Touren" : "Alle Touren";

    /// <summary>Claim-Wert eines Rechts mit seinem Umfang.</summary>
    public static string ClaimValue(string right, string scope) => Find(right)?.Scoped == true ? $"{right}:{(scope == AssignedTours ? AssignedTours : AllTours)}" : right;

    /// <summary>Liest einen Claim-Wert; unbekannte Kennungen ergeben <c>null</c> und wirken nicht.</summary>
    public static (string Right, string Scope)? Parse(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var parts = value.Split(':', 2);
        var right = Find(parts[0]);
        if (right is null) return null;
        var scope = right.Scoped && parts.Length == 2 && parts[1] == AssignedTours ? AssignedTours : AllTours;
        return (right.Id, scope);
    }

    // ---- Meldungen ----

    public const string NoRights = "Ihr Konto hat noch keine Fachrechte. Bitte wenden Sie sich für die Freischaltung an die Orga.";
    public const string RoleNote = "Rollen bestimmen, was ihre Konten sehen und bearbeiten dürfen. Ein Konto hat die Rechte aller seiner Rollen. Neue Rollen haben noch kein Recht.";
    public const string NoRightYet = "Noch kein Fachrecht. Konten sehen nur ihr Profil.";
    public const string OwnAccount = "Ihr eigenes Konto ändert ein anderes Konto mit Verwaltungsrecht.";
    public const string LastAdmin = "Danach hätte kein nutzbares Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert.";
    public const string TourNotAssigned = "Diese Tour ist Ihrem Konto nicht zugeordnet.";
    public const string TechnicalLocked = "Rollenrechte sind nicht eingeschaltet. Bis dahin hat kein Konto das Recht „Benutzer, Rollen und Rechte verwalten“.";
    public const string NotActivePrefix = "Rollenrechte sind nicht eingeschaltet";
    public const string AlreadyActive = "Rollenrechte sind schon eingeschaltet. Nichts wurde geändert.";
    public const string OnlyAllTours = "Nur mit dem Umfang „Alle Touren“.";
    public const string FieldNotAllowed = "Dieses Feld ist für Ihr Konto nicht freigegeben.";
    public const string ForeignAccountCover = "Passwort, E-Mail und Löschen eines fremden Kontos gehen nur, wenn Sie jedes seiner Rechte selbst haben.";
    public const string AdminAccountSecret = "Passwort und E-Mail eines Kontos mit Verwaltungsrecht ändert nur die Person selbst oder „Passwort vergessen“.";

    /// <summary>„Ihrem Konto fehlt das Recht „…“.“</summary>
    public static string Missing(string right) => $"Ihrem Konto fehlt das Recht „{LabelOf(right)}“.";

    /// <summary>Die Zugriffsmeldung einer Seite: „Kein Zugriff. … Bitte wenden Sie sich an die Orga.“</summary>
    public static string Denied(string reason) => $"Kein Zugriff. {reason} Bitte wenden Sie sich an die Orga.";

    public static string BeyondOwn(IEnumerable<string> missing) => $"Sie können nur Rechte vergeben, die Sie selbst haben: {string.Join(", ", missing)}.";

    public static string Saved(string role, int count) => $"Rechte gespeichert: {role}, {count} {(count == 1 ? "Recht" : "Rechte")}.";

    public static string LockHint(string dependent) => $"Wird für „{LabelOf(dependent)}“ gebraucht.";

    /// <summary>Alle Meldungen der Verwaltungsregeln, an denen das Benutzerformular eine Ablehnung des Servers erkennt.</summary>
    public static bool IsRuleMessage(string message) =>
        message.Contains(OwnAccount, StringComparison.Ordinal) || message.Contains(LastAdmin, StringComparison.Ordinal)
        || message.Contains("Sie können nur Rechte vergeben", StringComparison.Ordinal) || message.Contains("Ihrem Konto fehlt das Recht", StringComparison.Ordinal)
        || message.Contains(ForeignAccountCover, StringComparison.Ordinal) || message.Contains(AdminAccountSecret, StringComparison.Ordinal)
        || message.Contains(NotActivePrefix, StringComparison.Ordinal);
}

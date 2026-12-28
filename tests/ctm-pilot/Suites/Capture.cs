/// <summary>Erfassung auf der Seite „Abholung erfassen“: Beispiele P1-E1 bis P1-E5, P1-K2 und P1-K3.</summary>
static class Capture
{
    private static async Task<UiSession> OpenForm(IServiceProvider services) => await UiSession.Start<AddRegistration>(services, "registration/add");

    private static async Task Fill(UiSession session, string? date, string customer, string? street, string housenumber, string postfix, string trees, string amount)
    {
        if (date is not null) await session.Type("RegistrationDate", date);
        await session.Choose("RegistrationPointId", Stock.PointName);
        await session.Type("Customer", customer);
        if (street is not null) await session.Choose("StreetId", street);
        await session.Type("Housenumber", housenumber);
        await session.Type("HousenumberPostfix", postfix);
        await session.Type("TreeCount", trees);
        await session.Type("Donation", amount);
    }

    public static async Task P1_E1_SaveReportsTour(IServiceProvider services, Checks checks)
    {
        // Gegeben: Testhof, Ahornweg auf Tour Nord, Birkenallee auf Tour Süd, noch keine Abholung.
        var before = await Store.PickupCount(services);
        checks.That("P1-E1", "Gegeben: noch keine Abholung im Bestand", before == 0, $"Abholungen={before}");

        await using var session = await OpenForm(services);
        await Fill(session, "2026-12-12", "Erika Beispiel", "Ahornweg", "7", "b", "2", "20");
        checks.That("P1-K3", "P1-E1: Unter der Straße steht vorab die Tour", session.Tree().ById("tour-hint")?.Text().Trim() == "Kommt auf Tour Nord", session.Tree().ById("tour-hint")?.Text());
        await session.Save(Pilot.Trigger.SaveButton);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().ToListAsync());
        var row = stored.FirstOrDefault();
        checks.That("P1-E1", "Die Datenbank enthält genau diese eine Abholung",
            stored.Count == 1 && row!.Customer == "Erika Beispiel" && row.StreetId == Stock.Ahornweg && row.Housenumber == 7 && row.HousenumberPostfix == "b"
            && row.TreeCount == 2 && row.Donation == 20.0m && row.RegistrationPointId == Stock.PointId && row.RegistrationDate.Date == new DateTime(2026, 12, 12),
            stored.Count != 1 ? $"Abholungen={stored.Count}" : $"{row!.Customer}, {row.StreetId} {row.Housenumber}{row.HousenumberPostfix}, Bäume={row.TreeCount}, Betrag={row.Donation}, Datum={row.RegistrationDate:O}");
        checks.That("P1-K8", "P1-E1: Auditfelder der gespeicherten Abholung sind gesetzt", row is not null && row.CreatedBy == "Anonymous" && row.CreatedAt > DateTime.UtcNow.AddMinutes(-10),
            row is null ? "keine Zeile" : $"CreatedBy={row.CreatedBy}, CreatedAt={row.CreatedAt:O}");

        // Die Seite wechselt zur Liste; in der Adresse steht nur die ID der gespeicherten Abholung.
        checks.That("P1-K3", "P1-E1: Wechsel zur Liste ohne Neuladen, Adresse enthält nur die ID",
            session.Nav.Navigations.Count == 1 && session.Nav.Navigations[0] == ($"http://localhost/registrations?saved={row?.Id}", false),
            $"Navigationen=[{string.Join(", ", session.Nav.Navigations)}]");
        await session.Show<Registrations>();

        var status = session.Tree().ById("status");
        checks.That("P1-E1", "Statusausgabe zeigt die gespeicherte Abholung und ihre Tour",
            session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Erika Beispiel, Ahornweg 7b. Sie steht auf Tour Nord.", $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
        var link = status?.All(n => n.Name == "a").SingleOrDefault();
        checks.That("P1-E1", "Statusausgabe hat den Link „Tour Nord öffnen“ zur heutigen Touransicht",
            link?.Text().Trim() == "Tour Nord öffnen" && session.PathOf(link) == $"/collection-tours/{Stock.NordId}/registrations", $"Link: {link?.Text()} -> {link?.Attr("href")}");
        checks.That("P1-E1", "Statusausgabe steht mit Statusrolle im gemeinsamen Rahmen auf der Liste",
            status?.Attr("role") == "status" && session.PageShown<Registrations>() && session.Tree().Component is MainLayout, $"role={status?.Attr("role")}");
        var highlighted = session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).ToList();
        checks.That("P1-E1", "Die gespeicherte Zeile ist in der Liste markiert",
            highlighted.Count == 1 && highlighted[0].All(n => n.Attr("id") == $"edit-{row?.Id}").Any() && highlighted[0].Text().Contains("Erika Beispiel"), $"markierte Zeilen={highlighted.Count}");
        // Die Touransicht der Sammlung zeigt die Abholung auf Tour Nord und nicht auf Tour Süd.
        var nord = await TourView.Rows(services, Stock.NordId);
        var sued = await TourView.Rows(services, Stock.SuedId);
        checks.That("P1-K3", "P1-E1: Die Abholung steht in der Touransicht von Tour Nord und nicht von Tour Süd",
            nord.Count(r => r.Id == row?.Id) == 1 && sued.All(r => r.Id != row?.Id), $"Nord={nord.Count}, Süd={sued.Count}");
        checks.That("P1-E1", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P1_E2_MissingStreetOnSave(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Gegeben: Name, Hausnummer 7, Zusatz b, 2 Bäume, Betrag 20 und leere Straße.
        await Fill(session, "2026-12-12", "Erika Beispiel", street: null, "7", "b", "2", "20");
        await session.Save(Pilot.Trigger.SaveButton);

        var street = session.Field("StreetId");
        var described = (street.Attr("aria-describedby") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        checks.That("P1-E2", "Unter „Straße“ steht „Bitte Straße auswählen.“", session.ErrorAt("StreetId") == "Bitte Straße auswählen." && session.LabelOf("f-StreetId") == "Straße",
            $"Meldung: {session.ErrorAt("StreetId") ?? "keine"}, Beschriftung: {session.LabelOf("f-StreetId")}");
        checks.That("P1-E2", "Das Feld ist als ungültig markiert und mit der Meldung verknüpft",
            street.Attr("aria-invalid") == "true" && described.Contains("f-StreetId-err") && session.Tree().ById("f-StreetId-err")?.Text().Trim() == "Bitte Straße auswählen.",
            $"aria-invalid={street.Attr("aria-invalid")}, aria-describedby={street.Attr("aria-describedby")}");
        checks.That("P1-E2", "Alle anderen Eingaben stehen noch da",
            session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName && session.Value("Customer") == "Erika Beispiel"
            && session.Value("Housenumber") == "7" && session.Value("HousenumberPostfix") == "b" && session.Value("TreeCount") == "2" && session.Value("Donation") == "20",
            $"{session.Value("RegistrationDate")} | {session.ChosenText("RegistrationPointId")} | {session.Value("Customer")} | {session.Value("Housenumber")}{session.Value("HousenumberPostfix")} | {session.Value("TreeCount")} | {session.Value("Donation")}");
        var after = await Store.PickupCount(services);
        checks.That("P1-E2", "Es gibt keine neue Abholung und keine Navigation", after == before && session.Nav.Navigations.Count == 0, $"vorher={before}, nachher={after}");

        var summary = session.Tree().ById("err-summary");
        checks.That("P1-K8", "P1-E2: Die Fehlerliste hat die Alarmrolle und nennt Feld und Meldung", summary?.Attr("role") == "alert" && summary.Text().Contains("Straße: Bitte Straße auswählen."), summary?.Text());
        checks.That("P1-K2", "P1-E2: Der Fokus geht nach dem Rendern ins erste fehlerhafte Feld", session.Js.LastFocus == "f-StreetId", $"Fokusziel: {session.Js.LastFocus ?? "keins"}");
        checks.That("P1-K2", "P1-E2: Nur das fehlende Feld ist ungültig markiert", session.Tree().All(n => n.Attr("aria-invalid") == "true").Count() == 1 && session.VisibleErrors().Count == 1,
            $"[{string.Join(", ", session.VisibleErrors())}]");
        checks.That("P1-E2", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P1_E3_MissingHousenumberOnCtrlEnter(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Gegeben: Straße Ahornweg, leere Hausnummer, sonst gültige Angaben. Nach dem Öffnen steht der Fokus im Feld Name.
        await Fill(session, "2026-12-12", "Erika Beispiel", "Ahornweg", "", "b", "2", "20");
        checks.That("P1-E3", "Gegeben: Der Fokus steht nach dem Öffnen im Feld Name", session.Js.FocusCalls.FirstOrDefault() == "f-Customer", $"Fokusziele: [{string.Join(", ", session.Js.FocusCalls)}]");

        await session.Save(Pilot.Trigger.CtrlEnterHotKey);

        checks.That("P1-E3", "Unter „Hausnummer“ steht „Bitte Hausnummer angeben.“",
            session.ErrorAt("Housenumber") == "Bitte Hausnummer angeben." && session.LabelOf("f-Housenumber") == "Hausnummer" && session.Field("Housenumber").Attr("aria-invalid") == "true",
            $"Meldung: {session.ErrorAt("Housenumber") ?? "keine"}");
        checks.That("P1-E3", "Die Eingaben bleiben",
            session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName && session.Value("Customer") == "Erika Beispiel"
            && session.ChosenText("StreetId").StartsWith("Ahornweg") && session.Value("HousenumberPostfix") == "b" && session.Value("TreeCount") == "2" && session.Value("Donation") == "20",
            $"{session.Value("Customer")} | {session.ChosenText("StreetId")} | {session.Value("HousenumberPostfix")} | {session.Value("TreeCount")} | {session.Value("Donation")}");
        var after = await Store.PickupCount(services);
        checks.That("P1-E3", "Es gibt keine neue Abholung und keine Navigation", after == before && session.Nav.Navigations.Count == 0, $"vorher={before}, nachher={after}");

        var entry = session.CtrlEnterEntry();
        checks.That("P1-K2", "P1-E3: Strg+Enter wirkt in jedem Feld, auch in Zahlen-, Datums- und mehrzeiligen Feldern (keine Ausschlussregel)", entry.Exclude == Exclude.None, $"Exclude={entry.Exclude}");
        checks.That("P1-E3", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P1_E4_SaveAndNewKeepsDateAndPoint(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Gegeben: gültige Abholung „Jonas Muster, Eichenstraße 12“, Anmeldedatum 12.12.2026, Annahmestelle Testhof.
        // 2 Bäume und Betrag 10 sind eingegeben und unterscheiden sich von der Vorbelegung 1 Baum und 3 Euro.
        await Fill(session, "2026-12-12", "Jonas Muster", "Eichenstraße", "12", "", "2", "10");
        checks.That("P1-E4", "Gegeben: Im Formular stehen die eingegebenen Werte 2 Bäume und Betrag 10",
            session.Value("TreeCount") == "2" && session.Value("Donation") == "10", $"Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}'");
        await session.Save(Pilot.Trigger.SaveAndNewButton);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().Where(r => r.Customer == "Jonas Muster").ToListAsync());
        var after = await Store.PickupCount(services);
        checks.That("P1-E4", "Die Abholung ist gespeichert, mit den eingegebenen 2 Bäumen und Betrag 10",
            after == before + 1 && stored.Count == 1 && stored[0].StreetId == Stock.Eichenstrasse && stored[0].Housenumber == 12 && stored[0].TreeCount == 2 && stored[0].Donation == 10.0m
            && stored[0].RegistrationDate.Date == new DateTime(2026, 12, 12),
            $"vorher={before}, nachher={after}, Jonas Muster={stored.Count}, Bäume={stored.FirstOrDefault()?.TreeCount}, Betrag={stored.FirstOrDefault()?.Donation}");
        checks.That("P1-E4", "Das Formular bleibt offen mit Anmeldedatum 12.12.2026 und Annahmestelle Testhof",
            session.PageShown<AddRegistration>() && session.Nav.Navigations.Count == 0 && session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName,
            $"Datum={session.Value("RegistrationDate")}, Annahmestelle={session.ChosenText("RegistrationPointId")}, Navigationen={session.Nav.Navigations.Count}");
        checks.That("P1-E4", "Name, Straße und Hausnummer sind leer",
            session.Value("Customer") == "" && session.Value("StreetId") == "" && session.Value("Housenumber") == "",
            $"Name='{session.Value("Customer")}' Straße='{session.Value("StreetId")}' Hausnummer='{session.Value("Housenumber")}'");
        checks.That("P1-E4", "Anzahl Bäume steht auf 1 und Betrag auf 3",
            session.Value("TreeCount") == "1" && session.Value("Donation") == "3", $"Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}'");
        checks.That("P1-E4", "Die Statusausgabe auf dem offenen Formular nennt die gespeicherte Abholung",
            session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Jonas Muster, Eichenstraße 12. Sie steht auf Tour Nord." && session.Tree().ById("status")?.Attr("role") == "status",
            $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
        checks.That("P1-K3", "P1-E4: Der Fokus steht nach „Speichern & neu“ im Namen, Zusatz und Kontaktfelder sind leer",
            session.Js.LastFocus == "f-Customer" && session.Value("HousenumberPostfix") == "" && session.Value("Phone") == "" && session.Value("Mail") == "" && session.Value("Comment") == "",
            $"Fokusziel: {session.Js.LastFocus ?? "keins"}");
        checks.That("P1-E4", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P1_E5_SaveWarnsWithoutTour(IServiceProvider services, Checks checks)
    {
        // Gegeben: Lindenstraße ohne Sammeltour; das Paket für Straßen ist noch nicht umgesetzt.
        var linden = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(s => s.Id == Stock.Lindenstrasse));
        checks.That("P1-E5", "Gegeben: Die Lindenstraße hat keine Sammeltour", linden.CollectionTourId is null, $"CollectionTourId={linden.CollectionTourId}");

        await using var session = await OpenForm(services);
        await Fill(session, "2026-12-12", "Otto Ohnetour", "Lindenstraße", "4", "", "1", "10");
        checks.That("P1-K3", "P1-E5: Unter der Straße warnt die Vorschau vor der fehlenden Tour",
            session.Tree().ById("tour-hint")?.Text().Trim() == "Lindenstraße gehört noch zu keiner Sammeltour. Speichern geht trotzdem.", session.Tree().ById("tour-hint")?.Text());
        await session.Save(Pilot.Trigger.SaveButton);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().Where(r => r.Customer == "Otto Ohnetour").ToListAsync());
        checks.That("P1-E5", "Die Abholung ist gespeichert",
            stored.Count == 1 && stored[0].StreetId == Stock.Lindenstrasse && stored[0].Housenumber == 4 && stored[0].TreeCount == 1 && stored[0].Donation == 10.0m, $"Otto Ohnetour={stored.Count}");
        var id = stored.FirstOrDefault()?.Id;

        await session.Show<Registrations>();
        var status = session.Tree().ById("status");
        checks.That("P1-E5", "Statusausgabe warnt vor der fehlenden Sammeltour",
            session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Otto Ohnetour, Lindenstraße 4. Achtung: Lindenstraße gehört noch zu keiner Sammeltour." && status?.Attr("role") == "status",
            $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
        var link = status?.All(n => n.Name == "a").SingleOrDefault();
        checks.That("P1-E5", "Der Link „Straße einer Tour zuordnen“ führt zur heutigen Straßenseite „/streets“",
            link?.Text().Trim() == "Straße einer Tour zuordnen" && session.PathOf(link) == "/streets", $"Link: {link?.Text()} -> {link?.Attr("href")}");
        var highlighted = session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).ToList();
        checks.That("P1-K3", "P1-E5: Die gespeicherte Zeile ist markiert und zeigt „keine Tour“", highlighted.Count == 1 && highlighted[0].Text().Contains("Otto Ohnetour") && highlighted[0].Text().Contains("keine Tour"),
            $"markierte Zeilen={highlighted.Count}");

        var nord = await TourView.Rows(services, Stock.NordId);
        var sued = await TourView.Rows(services, Stock.SuedId);
        checks.That("P1-E5", "Weder Tour Nord noch Tour Süd zeigt die Abholung", id is not null && nord.All(r => r.Id != id) && sued.All(r => r.Id != id),
            $"Nord=[{string.Join(", ", nord.Select(r => r.Address))}], Süd=[{string.Join(", ", sued.Select(r => r.Address))}]");
        checks.That("P1-E5", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>
    /// Vorbelegung beim Öffnen der Erfassung: 1 Baum und 3 Euro. Beide Felder lassen sich leeren. Dann steht auf
    /// jedem der drei Speicherwege die Pflichtmeldung am Feld, die Eingaben bleiben, und es entsteht keine Abholung.
    /// </summary>
    public static async Task PrefillOnOpen(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);

        checks.That("P1-K2", "Beim Öffnen der Erfassung stehen Anzahl Bäume auf 1 und Betrag auf 3",
            session.Value("TreeCount") == "1" && session.Value("Donation") == "3", $"Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}'");
        var others = new[] { "Customer", "StreetId", "Housenumber", "HousenumberPostfix", "Phone", "Mail", "Comment" };
        checks.That("P1-K2", "Beim Öffnen sind Name, Straße, Hausnummer, Zusatz, Telefon, E-Mail und Kommentar leer; vorbelegt sind nur Bäume und Betrag",
            others.All(name => session.Value(name) == ""), string.Join(", ", others.Where(name => session.Value(name) != "").Select(name => $"{name}='{session.Value(name)}'")));

        // Sonst gültige Angaben. Nur die beiden vorbelegten Felder werden ausdrücklich geleert.
        await session.Type("RegistrationDate", "2026-12-12");
        await session.Choose("RegistrationPointId", Stock.PointName);
        await session.Type("Customer", "Lars Leerfeld");
        await session.Choose("StreetId", "Birkenallee");
        await session.Type("Housenumber", "6");
        await session.Type("TreeCount", "");
        await session.Type("Donation", "");

        var ways = new[] { (Pilot.Trigger.SaveButton, "„Speichern“"), (Pilot.Trigger.SaveAndNewButton, "„Speichern & neu“"), (Pilot.Trigger.CtrlEnterHotKey, "Strg+Enter") };
        foreach (var (trigger, way) in ways)
        {
            await session.Save(trigger);

            var shown = session.VisibleErrors();
            checks.That("P1-K2", $"Geleerte Vorbelegung, {way}: Am Feld stehen „Bitte Anzahl der Bäume angeben.“ und „Bitte Betrag angeben.“, sonst keine Meldung",
                session.ErrorAt("TreeCount") == "Bitte Anzahl der Bäume angeben." && session.ErrorAt("Donation") == "Bitte Betrag angeben." && shown.Count == 2
                && session.Field("TreeCount").Attr("aria-invalid") == "true" && session.Field("Donation").Attr("aria-invalid") == "true",
                $"[{string.Join(" | ", shown)}]");
            var after = await Store.PickupCount(services);
            checks.That("P1-K2", $"Geleerte Vorbelegung, {way}: keine neue Abholung, das Formular bleibt offen, die geleerten Felder bleiben leer und die übrigen Eingaben stehen noch da",
                after == before && session.Nav.Navigations.Count == 0 && session.PageShown<AddRegistration>() && session.Value("TreeCount") == "" && session.Value("Donation") == ""
                && session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName && session.Value("Customer") == "Lars Leerfeld"
                && session.ChosenText("StreetId").StartsWith("Birkenallee") && session.Value("Housenumber") == "6",
                $"vorher={before}, nachher={after}, Navigationen={session.Nav.Navigations.Count}, Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}' Name='{session.Value("Customer")}'");
        }
        checks.That("P1-K2", "Vorbelegung beim Öffnen: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>
    /// Gültige Erfassung, in der nur die Anzahl der Bäume geändert wird; der vorbelegte Betrag bleibt unberührt.
    /// Strg+Enter ist die erste Speicheraktion: genau eine Abholung, Wechsel zur Liste, kein Folgeformular.
    /// </summary>
    public static async Task CtrlEnterSavesWithUntouchedAmount(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Baumzahl 4 statt der vorbelegten 1. Das Feld Betrag bekommt keine Eingabe.
        await session.Type("RegistrationDate", "2026-12-12");
        await session.Choose("RegistrationPointId", Stock.PointName);
        await session.Type("Customer", "Tina Tastatur");
        await session.Choose("StreetId", "Birkenallee");
        await session.Type("Housenumber", "5");
        await session.Type("TreeCount", "4");
        checks.That("P1-K2", "Der Betrag rechnet nicht mit der Anzahl der Bäume mit: Bei 4 Bäumen steht er weiter auf 3",
            session.Value("TreeCount") == "4" && session.Value("Donation") == "3", $"Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}'");
        var focusCalls = session.Js.FocusCalls.Count;

        // Die erste Speicheraktion dieser Erfassung ist das Tastenkürzel.
        await session.Save(Pilot.Trigger.CtrlEnterHotKey);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().Where(r => r.Customer == "Tina Tastatur").ToListAsync());
        var after = await Store.PickupCount(services);
        var row = stored.FirstOrDefault();
        checks.That("P1-K2", "Strg+Enter als erste Speicheraktion einer gültigen Erfassung speichert genau eine neue Abholung",
            after == before + 1 && stored.Count == 1 && row!.StreetId == Stock.Birkenallee && row.Housenumber == 5 && row.RegistrationPointId == Stock.PointId
            && row.RegistrationDate.Date == new DateTime(2026, 12, 12) && session.VisibleErrors().Count == 0 && session.Tree().ById("save-error") is null,
            $"vorher={before}, nachher={after}, Tina Tastatur={stored.Count}, Meldungen=[{string.Join(" | ", session.VisibleErrors())}]");
        checks.That("P1-K2", "Die Abholung hat die eingegebene Baumzahl 4 und den unberührten vorbelegten Betrag 3",
            stored.Count == 1 && row!.TreeCount == 4 && row.Donation == 3.0m, row is null ? "keine Abholung" : $"Bäume={row.TreeCount}, Betrag={row.Donation}");
        checks.That("P1-K2", "Strg+Enter wechselt nach dem Speichern zur Abholungsliste; die Adresse enthält nur die ID",
            session.Nav.Navigations.Count == 1 && session.Nav.Navigations[0] == ($"http://localhost/registrations?saved={row?.Id}", false),
            $"Navigationen=[{string.Join(", ", session.Nav.Navigations)}]");
        // Ein Folgeformular hätte geleerte Felder, eine Statusmeldung am Formular und den Fokus erneut im Namen.
        checks.That("P1-K2", "Strg+Enter öffnet kein Folgeformular: Die Eingaben stehen unverändert da, das Formular zeigt keine Statusmeldung und setzt den Fokus nicht neu",
            session.Value("Customer") == "Tina Tastatur" && session.Value("Housenumber") == "5" && session.Value("TreeCount") == "4" && session.Value("Donation") == "3"
            && session.StatusLines().Count == 0 && session.Js.FocusCalls.Count == focusCalls,
            $"Name='{session.Value("Customer")}' Bäume='{session.Value("TreeCount")}', Statusausgabe=[{string.Join(" | ", session.StatusLines())}], Fokusziele=[{string.Join(", ", session.Js.FocusCalls)}]");

        await session.Show<Registrations>();
        var marked = session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).ToList();
        string Cell(string label) => marked.Count == 1 ? Regex.Replace(marked[0].All(n => n.Name == "td" && n.Attr("data-label") == label).Single().Text(), @"\s+", " ").Trim() : "";
        checks.That("P1-K2", "Nach Strg+Enter zeigt die Liste die Meldung zur Tour und die markierte Zeile mit 4 Bäumen und 3,00 €",
            session.PageShown<Registrations>() && !session.PageShown<AddRegistration>()
            && session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Tina Tastatur, Birkenallee 5. Sie steht auf Tour Süd."
            && marked.Count == 1 && marked[0].Text().Contains("Tina Tastatur") && Cell("Bäume") == "4" && Cell("Betrag") == "3,00 €",
            $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}], markierte Zeilen={marked.Count}, Bäume='{Cell("Bäume")}', Betrag='{Cell("Betrag")}'");
        checks.That("P1-K2", "Strg+Enter im Erfolgsfall: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Formularregeln aus P1-K2 und P1-K8, die kein Beispiel abdeckt.</summary>
    public static async Task FormRules(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenForm(services);
        var page = session.PageNode<AddRegistration>();

        checks.That("P1-K2", "Die einzige Annahmestelle ist vorgewählt, das Anmeldedatum ist heute",
            session.ChosenText("RegistrationPointId") == Stock.PointName && session.Value("RegistrationDate") == DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            $"{session.ChosenText("RegistrationPointId")} | {session.Value("RegistrationDate")}");
        checks.That("P1-K2", "Kein positives tabindex: Die Tab-Reihenfolge folgt dem Formular", Markup.PositiveTabIndexes(page).Count == 0, string.Join(", ", Markup.PositiveTabIndexes(page)));
        var order = page.All(n => n.HasClass("ctm-pickup-form")).Single().All(n => n.Name is "input" or "select" or "textarea").Select(n => n.Attr("name")).ToList();
        checks.That("P1-K2", "Feldreihenfolge wie im Entwurf",
            order.SequenceEqual(["RegistrationDate", "RegistrationPointId", "Customer", "StreetId", "Housenumber", "HousenumberPostfix", "TreeCount", "Donation", "Phone", "Mail", "Comment"]), string.Join(", ", order));
        var unlabeled = Markup.FieldsWithoutLabel(page);
        checks.That("P1-K8", "Jedes Eingabefeld des Formulars hat eine verknüpfte Beschriftung, auch „Zusatz“", unlabeled.Count == 0 && session.LabelOf("f-HousenumberPostfix") == "Zusatz" && session.LabelOf("f-RegistrationPointId") == "Annahmestelle",
            $"ohne Beschriftung: [{string.Join(", ", unlabeled)}]");
        checks.That("P1-K2", "Am Formular steht der Hinweis „Strg + Enter speichert.“", Regex.Replace(page.Text(), @"\s+", " ").Contains("Strg + Enter speichert."), "Hinweis fehlt");
        var voice = page.All(n => n.HasClass("ops-voice")).Single();
        var models = voice.All(n => n.Name == "select" && n.Attr("id") == "voice-model").Single();
        checks.That("P1-K8", "Die lokale Modellwahl ist beschriftet und bietet Genau vor Schnell an",
            session.LabelOf("voice-model") == "Lokale Erkennung" &&
            models.All(n => n.Name == "option").Select(n => n.Attr("value")).SequenceEqual(["small", "base"]), "");
        checks.That("P1-K2", "Spracherfassung startet mit einem Mikrofonknopf ohne Dateiauswahl",
            voice.All(n => n.Name == "button" && n.Attr("aria-pressed") == "false").Single().Text().Contains("Mikrofon starten")
            && !page.All(n => n.Name == "input" && n.Attr("type") == "file").Any(), "");
        var contact = page.All(n => n.Name == "details" && n.HasClass("ctm-more")).SingleOrDefault();
        checks.That("P1-K2", "Telefon, E-Mail und Kommentar sind freiwillig und aufklappbar",
            contact is not null && contact.All(n => n.Name == "summary").Single().Text().Trim() == "Telefon, E-Mail und Kommentar (freiwillig)"
            && contact.All(n => n.Name is "input" or "textarea").Select(n => n.Attr("name")).SequenceEqual(["Phone", "Mail", "Comment"]), contact?.Text());
        checks.That("P1-K2", "Kein Link führt auf /registration/edit", session.Tree().All(n => n.Name == "a" && (n.Attr("href") ?? "").Contains("registration/edit")).Count() == 0, "Link gefunden");
        checks.That("P1-K3", "Ohne gewählte Straße erklärt die Vorschau, woher die Tour kommt", session.Tree().ById("tour-hint")?.Text().Trim() == "Die Tour ergibt sich aus der Straße.", session.Tree().ById("tour-hint")?.Text());
        checks.That("P1-K3", "Ohne erfasste Abholung zeigt „In dieser Sitzung erfasst“ einen kurzen Hinweis",
            page.All(n => n.Name == "aside").Single().Text().Contains("In dieser Sitzung erfasst") && page.All(n => n.Name == "aside").Single().Text().Contains("Noch nichts."), page.All(n => n.Name == "aside").Single().Text());

        // Alle Pflichtfelder leer, die vorbelegten ausdrücklich geleert: jede deutsche Meldung des Pilots steht am Feld.
        await session.Type("RegistrationDate", "");
        await session.Choose("RegistrationPointId", "Bitte wählen");
        await session.Type("TreeCount", "");
        await session.Type("Donation", "");
        await session.Save(Pilot.Trigger.SaveButton);
        var expected = new Dictionary<string, string>
        {
            ["RegistrationDate"] = "Bitte Anmeldedatum angeben.",
            ["RegistrationPointId"] = "Bitte Annahmestelle auswählen.",
            ["Customer"] = "Bitte Namen angeben.",
            ["StreetId"] = "Bitte Straße auswählen.",
            ["Housenumber"] = "Bitte Hausnummer angeben.",
            ["TreeCount"] = "Bitte Anzahl der Bäume angeben.",
            ["Donation"] = "Bitte Betrag angeben."
        };
        var wrong = expected.Where(e => session.ErrorAt(e.Key) != e.Value).Select(e => $"{e.Key}: {session.ErrorAt(e.Key) ?? "keine"}").ToList();
        checks.That("P1-K2", "Leeres Formular: alle sieben deutschen Pflichtfeldmeldungen stehen am Feld", wrong.Count == 0 && session.VisibleErrors().Count == 7, string.Join(" | ", wrong));
        checks.That("P1-K2", "Leeres Formular: Fehlerzusammenfassung nennt die Zahl der fehlenden Angaben, Fokus im ersten Feld",
            (session.Tree().ById("err-summary")?.Text().Contains("Bitte 7 Angaben ergänzen.") ?? false) && session.Js.LastFocus == "f-RegistrationDate", $"Fokusziel: {session.Js.LastFocus}");

        // Eingaben, die keine Zahl sind, ergeben eine Feldmeldung und nie eine Ausnahme.
        var before = await Store.PickupCount(services);
        await Fill(session, "2026-12-12", "Ines Eingabe", "Birkenallee", "7b", "", "zwei", "12 Euro");
        await session.Save(Pilot.Trigger.SaveAndNewButton);
        checks.That("P1-K2", "„7b“ als Hausnummer, „zwei“ als Baumanzahl und „12 Euro“ als Betrag: Feldmeldungen, nichts gespeichert",
            session.ErrorAt("Housenumber") == "Bitte nur die Zahl angeben. Buchstaben wie „b“ gehören in „Zusatz“." && session.ErrorAt("TreeCount") == "Bitte die Anzahl der Bäume als ganze Zahl angeben."
            && session.ErrorAt("Donation") == "Bitte den Betrag als Zahl angeben, zum Beispiel 12,50." && await Store.PickupCount(services) == before && session.Value("Housenumber") == "7b" && session.Errors.Count == 0,
            $"[{string.Join(" | ", session.VisibleErrors())}] {session.ErrorText}");

        // Betrag mit Dezimalkomma, bei invarianter Kultur des Testrechners.
        await Fill(session, "2026-12-12", "Ines Eingabe", "Birkenallee", "9", "", "1", "12,50");
        await session.Type("Phone", "0151 0000 0009");
        await session.Type("Comment", "Baum liegt im Hof");
        await session.Save(Pilot.Trigger.SaveButton);
        var ines = await Store.Query(services, db => db.Registrations.AsNoTracking().SingleOrDefaultAsync(r => r.Customer == "Ines Eingabe"));
        checks.That("P1-K2", "Betrag „12,50“ wird als 12,5 gespeichert, Telefon und Kommentar ebenfalls",
            ines is not null && ines.Donation == 12.5m && ines.Phone == "0151 0000 0009" && ines.Comment == "Baum liegt im Hof" && ines.Housenumber == 9, ines is null ? "nicht gespeichert" : $"Betrag={ines.Donation}");
        await session.Show<Registrations>();
        var inesRow = session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).SingleOrDefault();
        checks.That("P1-K4", "Die Liste zeigt Betrag und Datum in deutscher Schreibweise", inesRow is not null && inesRow.Text().Contains("12,50 €") && inesRow.Text().Contains("12.12.2026"), inesRow?.Text());
        checks.That("P1-K2", "Formularregeln: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Sperre gegen doppeltes Speichern und der Fall, dass die Datenbank das Speichern ablehnt.</summary>
    public static async Task SaveGuards(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using (var session = await OpenForm(services))
        {
            await Fill(session, "2026-12-12", "Dora Doppelt", "Birkenallee", "2", "", "1", "5");
            await session.Save(Pilot.Trigger.SaveButton);
            await session.Save(Pilot.Trigger.SaveButton);
            await session.Save(Pilot.Trigger.CtrlEnterHotKey);
            await session.Save(Pilot.Trigger.SaveAndNewButton);
            var after = await Store.PickupCount(services);
            checks.That("P1-K2", "Zweimal „Speichern“, danach Strg+Enter und „Speichern & neu“ ergeben genau einen Datensatz und eine Navigation",
                after == before + 1 && session.Nav.Navigations.Count == 1 && session.Errors.Count == 0, $"vorher={before}, nachher={after}, Navigationen={session.Nav.Navigations.Count} {session.ErrorText}");
        }

        // Die Straße verschwindet in einem zweiten Datenkontext, während das Formular offen ist.
        await Store.Query(services, async db =>
        {
            db.Streets.Add(new StreetEntity { Id = "ex-st-weg", Name = "Wegfallgasse", ZipCode = "99999", City = Stock.City, District = "Mitte" });
            return await db.SaveChangesAsync();
        });
        before = await Store.PickupCount(services);
        await using (var session = await OpenForm(services))
        {
            await Fill(session, "2026-12-12", "Frieda Fehler", "Wegfallgasse", "1", "a", "2", "7,50");
            await Store.Query(services, db => db.Streets.Where(s => s.Id == "ex-st-weg").ExecuteDeleteAsync());
            await session.Save(Pilot.Trigger.SaveButton);

            var alert = session.Tree().ById("save-error");
            checks.That("P1-K2", "Scheitert das Speichern in der Datenbank, zeigt die Seite eine deutsche Meldung mit Alarmrolle",
                alert?.Attr("role") == "alert" && alert.Text().Contains("Die Abholung konnte nicht gespeichert werden."), alert?.Text() ?? "keine Meldung");
            checks.That("P1-K2", "Gescheitertes Speichern: keine Navigation, kein Datensatz, alle Eingaben bleiben",
                session.Nav.Navigations.Count == 0 && await Store.PickupCount(services) == before && session.Value("Customer") == "Frieda Fehler" && session.Value("Housenumber") == "1"
                && session.Value("HousenumberPostfix") == "a" && session.Value("TreeCount") == "2" && session.Value("Donation") == "7,50" && session.Errors.Count == 0,
                $"Navigationen={session.Nav.Navigations.Count}, Abholungen={await Store.PickupCount(services)} {session.ErrorText}");

            await session.Choose("StreetId", "Kastanienweg");
            await session.Save(Pilot.Trigger.SaveButton);
            checks.That("P1-K2", "Nach gescheitertem Speichern gelingt ein neuer Versuch mit derselben Seite",
                await Store.PickupCount(services) == before + 1 && session.Nav.Navigations.Count == 1 && session.Errors.Count == 0, $"Abholungen={await Store.PickupCount(services)} {session.ErrorText}");
        }
    }

    /// <summary>„In dieser Sitzung erfasst“: höchstens fünf, auch per „Speichern“ erfasste, bleibt beim Seitenwechsel.</summary>
    public static async Task SessionList(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenForm(services);
        for (var i = 1; i <= 5; i++)
        {
            await Fill(session, null, $"Serie {i}", i % 2 == 0 ? "Lindenstraße" : "Ahornweg", (10 + i).ToString(), "", "1", "5");
            await session.Save(Pilot.Trigger.SaveAndNewButton);
        }
        checks.That("P1-K3", "Nach „Speichern & neu“ nennt die Statusausgabe die Abholung und dass Datum und Annahmestelle übernommen sind",
            session.StatusLines().SequenceEqual(["Abholung gespeichert: Serie 5, Ahornweg 15. Sie steht auf Tour Nord.", "Datum und Annahmestelle sind übernommen.", "Tour Nord öffnen"]),
            $"[{string.Join(" | ", session.StatusLines())}]");

        await Fill(session, null, "Serie 6", "Birkenallee", "16", "", "1", "5");
        await session.Save(Pilot.Trigger.SaveButton);
        await session.Show<Registrations>();
        session.Nav.Place("registration/add");
        await session.Show<AddRegistration>();

        var items = session.PageNode<AddRegistration>().All(n => n.Name == "aside").Single().All(n => n.Name == "li").Select(li => Regex.Replace(li.Text(), @"\s+", " ").Trim()).ToList();
        checks.That("P1-K3", "„In dieser Sitzung erfasst“ zeigt die letzten fünf mit Tour oder „keine Tour“, die per „Speichern“ erfasste zuerst, auch nach dem Wechsel zur Liste und zurück",
            items.SequenceEqual(["Serie 6, Birkenallee 16Tour Süd", "Serie 5, Ahornweg 15Tour Nord", "Serie 4, Lindenstraße 14keine Tour", "Serie 3, Ahornweg 13Tour Nord", "Serie 2, Lindenstraße 12keine Tour"]),
            $"[{string.Join(" | ", items)}]");
        checks.That("P1-K3", "Die Meldung der Liste steht nach dem Wechsel zum Formular nicht mehr da", session.StatusLines().Count == 0, $"[{string.Join(" | ", session.StatusLines())}]");
        checks.That("P1-K3", "Sitzungsliste: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Die Statusmeldung liest die Tour frisch: Eine Zuordnung in einem zweiten Datenkontext zählt.</summary>
    public static async Task TourAssignedWhileFormIsOpen(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenForm(services);
        await Fill(session, "2026-12-12", "Nora Nachtrag", "Lindenstraße", "8", "", "1", "5");
        var hintBefore = session.Tree().ById("tour-hint")?.Text().Trim();
        await Store.Query(services, db => db.Streets.Where(s => s.Id == Stock.Lindenstrasse).ExecuteUpdateAsync(s => s.SetProperty(x => x.CollectionTourId, Stock.SuedId)));

        await session.Save(Pilot.Trigger.SaveButton);
        await session.Show<Registrations>();
        checks.That("P1-K3", "Wird die Lindenstraße bei offenem Formular in einem zweiten Datenkontext einer Tour zugeordnet, meldet die Statusausgabe die Tour statt der Warnung",
            hintBefore == "Lindenstraße gehört noch zu keiner Sammeltour. Speichern geht trotzdem."
            && session.StatusLines().SequenceEqual(["Abholung gespeichert: Nora Nachtrag, Lindenstraße 8. Sie steht auf Tour Süd.", "Tour Süd öffnen"]) && session.Errors.Count == 0,
            $"vorher: {hintBefore} | [{string.Join(" | ", session.StatusLines())}] {session.ErrorText}");
    }
}

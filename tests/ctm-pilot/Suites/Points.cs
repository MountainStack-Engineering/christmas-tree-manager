/// <summary>
/// Annahmestellen aus Paket P3 (Issue #18): P3-K3, P3-K6 und das Beispiel E6 der Spezifikation. Die Prüfungen laufen
/// unter den Kennungen P3-K3, P3-K6 und P3-E6, im Lauf wie im Nachweis der CI.
/// </summary>
static class RegistrationPointExamples
{
    private const string Bahnhof = "Annahme Bahnhof";
    private const string BahnhofAddress = "Bahnhofstraße 2, 99999 Musterstadt";
    private const string BahnhofId = "p3-rp-bahnhof";
    private const string TesthofAddress = "Testweg 1, 99999 Musterstadt";
    private const string NameMessage = "Bitte Namen angeben.";
    private const string AddressMessage = "Bitte Adresse angeben.";
    private const string ExportHeader = "Id,Name,Address,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt";
    private const string ListAddress = "http://localhost/registration-points";

    public static async Task Run(Checks checks, TestMailbox mailbox)
    {
        var mailsBefore = mailbox.Messages.Count;
        foreach (var (test, name) in new (Func<IServiceProvider, Checks, Task> Test, string Name)[]
        {
            (E6_NewPointIsOfferedInCapture, "P3-E6"), (ListShowsPointsInGermanOrder, "Liste, P3-K3"),
            (CreateAndEditThroughLinks, "Anlegen und Bearbeiten, P3-K3"), (FieldMessages, "Feldmeldungen, P3-K3"),
            (SaveGuards, "doppeltes Absenden und Speicherfehler, P3-K3"), (EmptyListAndUnknownId, "Leerzustand und unbekannte ID, P3-K3"),
            (SharedRulesOnEveryView, "gemeinsame Regeln, P3-K6"), (ExportLinksKeepTheirAddresses, "Exportlinks, P3-K6"),
            (ExportKeepsSelectionAndOrder, "Exportauswahl, P3-K6"), (DeleteStaysReachable, "Löschen, P3-K6")
        })
        {
            await Store.Run(checks, $"Annahmestellen: {name}", async (services, databaseWasNew) =>
            {
                if (!databaseWasNew) throw new InvalidOperationException("Der Abschnitt braucht eine frische Datenbank.");
                await Stock.SeedMasterData(services);
                await test(services, checks);
            });
        }

        // G5: Die Abschnitte liefen auf frischen SQLite-Datenbanken mit dem Test-Postfach; keiner hat eine E-Mail ausgelöst.
        checks.That("P3-K6", "G5: Kein Ablauf der Annahmestellen hat eine E-Mail ausgelöst; das Test-Postfach ist unverändert",
            mailbox.Messages.Count == mailsBefore, $"vorher={mailsBefore}, nachher={mailbox.Messages.Count}");
    }

    private static Task<UiSession> List(IServiceProvider services) =>
        UiSession.Start<RegistrationPoints>(services, "registration-points", signedIn: true);

    private static Task<UiSession> Add(IServiceProvider services) =>
        UiSession.Start<AddRegistrationPoint>(services, "registration-point/add", signedIn: true);

    private static Task<UiSession> Edit(IServiceProvider services, string id) =>
        UiSession.Start<EditRegistrationPoint>(services, $"registration-point/edit/{Uri.EscapeDataString(id)}", signedIn: true);

    private static Node Link(Node scope, string label) =>
        scope.All(node => node.Name == "a" && node.Text().Trim() == label).First();

    private static List<Node> Rows(UiSession session) =>
        session.PageNode<RegistrationPoints>().All(node => node.Name == "tbody").SelectMany(body => body.All(node => node.Name == "tr")).ToList();

    private static List<string> Names(UiSession session) =>
        Rows(session).Select(row => row.All(node => node.HasClass("ctm-row-title")).Single().Text().Trim()).ToList();

    private static Node Row(UiSession session, string id) => Rows(session).Single(row => row.Attr("data-point-id") == id);

    private static string Cell(Node row, string label) =>
        row.All(node => node.Name == "td" && node.Attr("data-label") == label).Single().Text().Trim();

    private static string? Heading(UiSession session) => session.Tree().ById("page-title")?.Text().Trim();

    private static string Saved(string name) => $"Annahmestelle gespeichert: {name}. Sie steht jetzt in der Erfassung zur Auswahl.";

    private static string Shown(IEnumerable<string> values) => $"[{string.Join(", ", values)}]";

    private static Task<List<RegistrationPointEntity>> Stored(IServiceProvider services) =>
        Store.Query(services, db => db.RegistrationPoints.AsNoTracking().OrderBy(point => point.Name).ThenBy(point => point.Id).ToListAsync());

    private static Task AddPoint(IServiceProvider services, string id, string name, string address) => Store.Query(services, async db =>
    {
        db.RegistrationPoints.Add(new RegistrationPointEntity { Id = id, Name = name, Address = address });
        return await db.SaveChangesAsync();
    });

    /// <summary>Die Annahmestellen in der Auswahl „Annahmestelle“ der Erfassung: Text und Wert je Eintrag.</summary>
    private static List<(string Text, string Value)> Offered(UiSession capture) =>
        capture.Field("RegistrationPointId").All(node => node.Name == "option").Select(option => (option.Text().Trim(), option.Attr("value") ?? string.Empty)).ToList();

    private static async Task E6_NewPointIsOfferedInCapture(IServiceProvider services, Checks checks)
    {
        // Gegeben: nur die Annahmestelle „Annahmestelle Testhof“.
        var given = await Stored(services);
        checks.That("P3-E6", "Gegeben: nur die Annahmestelle „Annahmestelle Testhof“", given.Select(point => point.Name).SequenceEqual([Stock.PointName]), Shown(given.Select(point => point.Name)));

        // Wenn: Die Orga legt „Annahme Bahnhof“ mit der Adresse „Bahnhofstraße 2, 99999 Musterstadt“ an ...
        await using var session = await List(services);
        await session.Follow<AddRegistrationPoint>(Link(session.PageNode<RegistrationPoints>(), "Neue Annahmestelle"));
        checks.That("P3-E6", "Der Link „Neue Annahmestelle“ der Liste öffnet die eigene Seite „Neue Annahmestelle“, keinen Dialog",
            session.Nav.Uri == "http://localhost/registration-point/add" && session.PageShown<AddRegistrationPoint>() && Heading(session) == "Neue Annahmestelle" && session.OpenedDialogs.Count == 0,
            $"{session.Nav.Uri} | {Heading(session)} | Dialoge={session.OpenedDialogs.Count}");
        await session.Type("Name", Bahnhof);
        await session.Type("Address", BahnhofAddress);
        await session.Save(Pilot.Trigger.SaveButton);

        var stored = await Stored(services);
        var saved = stored.SingleOrDefault(point => point.Name == Bahnhof);
        checks.That("P3-E6", "„Speichern“ legt „Annahme Bahnhof“ mit der Adresse „Bahnhofstraße 2, 99999 Musterstadt“ an und wechselt zur Liste",
            stored.Count == 2 && saved?.Address == BahnhofAddress && session.Nav.Navigations.LastOrDefault() == (ListAddress, false),
            $"{Shown(stored.Select(point => $"{point.Name}: {point.Address}"))} {Shown(session.Nav.Navigations.Select(navigation => navigation.Uri))}");
        await session.Show<RegistrationPoints>();
        checks.That("P3-E6", "Die Statusausgabe der Liste meldet „Annahmestelle gespeichert: Annahme Bahnhof. Sie steht jetzt in der Erfassung zur Auswahl.“",
            session.Tree().ById("status")?.Attr("role") == "status" && session.StatusLines().SequenceEqual([Saved(Bahnhof)]), Shown(session.StatusLines()));

        // Dann: Die Liste der Annahmestellen zeigt „Annahme Bahnhof“ vor „Annahmestelle Testhof“ ...
        checks.That("P3-E6", "Die Liste der Annahmestellen zeigt „Annahme Bahnhof“ vor „Annahmestelle Testhof“",
            Names(session).SequenceEqual([Bahnhof, Stock.PointName]) && Cell(Row(session, saved?.Id ?? string.Empty), "Adresse") == BahnhofAddress, Shown(Names(session)));

        // ... und öffnet danach „Abholung erfassen“: einmal über die Aktion im Rahmen, einmal in einer neuen Sitzung mit frischem Lesekontext.
        List<(string Text, string Value)> expected = [("Bitte wählen", string.Empty), (Bahnhof, saved?.Id ?? string.Empty), (Stock.PointName, Stock.PointId)];
        await session.Follow<AddRegistration>(session.Tree().All(node => node.Name == "a" && node.HasClass("ctm-side-cta")).Single());
        checks.That("P3-E6", "„Abholung erfassen“ im Rahmen öffnet die Erfassung; die Auswahl „Annahmestelle“ bietet „Annahme Bahnhof“ unter der gespeicherten ID an",
            session.Nav.Uri == "http://localhost/registration/add" && session.LabelOf("f-RegistrationPointId") == "Annahmestelle" && Offered(session).SequenceEqual(expected),
            Shown(Offered(session).Select(option => $"{option.Text}={option.Value}")));

        await using var capture = await UiSession.Start<AddRegistration>(services, "registration/add", signedIn: true);
        var offered = Offered(capture);
        await capture.Choose("RegistrationPointId", Bahnhof);
        checks.That("P3-E6", "Die frisch geöffnete Erfassung bietet „Annahme Bahnhof“ in derselben deutschen Reihenfolge vor „Annahmestelle Testhof“ an, und die Stelle lässt sich wählen",
            offered.SequenceEqual(expected) && saved is not null && capture.Value("RegistrationPointId") == saved.Id && capture.ChosenText("RegistrationPointId") == Bahnhof,
            $"{Shown(offered.Select(option => $"{option.Text}={option.Value}"))} gewählt={capture.Value("RegistrationPointId")}");
        checks.That("P3-E6", "Keine Renderfehler", session.Errors.Count == 0 && capture.Errors.Count == 0, session.ErrorText + capture.ErrorText);
    }

    private static async Task ListShowsPointsInGermanOrder(IServiceProvider services, Checks checks)
    {
        // Zwei Stellen unterscheiden sich nur in der Großschreibung; die später sortierte ID steht zuerst in der Datenbank.
        await Stock.SeedThreePickups(services);
        await AddPoint(services, "p3-rp-zentrale", "Zentrale", "Zentralplatz 9, 99999 Musterstadt");
        await AddPoint(services, "p3-rp-doppel-b", "Doppelhof", "Hofweg 2, 99999 Musterstadt");
        await AddPoint(services, "p3-rp-doppel-a", "doppelhof", "Hofweg 1, 99999 Musterstadt");
        await AddPoint(services, "p3-rp-aerzte", "Ärztehaus", "Arztweg 3, 99999 Musterstadt");

        await using var session = await List(services);
        var page = session.PageNode<RegistrationPoints>();
        var rows = Rows(session);
        checks.That("P3-K3", "Die Liste steht nach deutschen Namensregeln: „Ärztehaus“ bei A, bei gleichem Namen entscheidet die ID",
            Names(session).SequenceEqual([Stock.PointName, "Ärztehaus", "doppelhof", "Doppelhof", "Zentrale"])
            && rows.Select(row => row.Attr("data-point-id")).SequenceEqual([Stock.PointId, "p3-rp-aerzte", "p3-rp-doppel-a", "p3-rp-doppel-b", "p3-rp-zentrale"]),
            Shown(rows.Select(row => row.Attr("data-point-id") ?? "?")));
        var testhof = Row(session, Stock.PointId);
        checks.That("P3-K3", "Jede Zeile zeigt Name, Adresse und die Zahl der Abholungen der Stelle",
            Heading(session) == "Annahmestellen" && Cell(testhof, "Adresse") == TesthofAddress && Cell(testhof, "Abholungen") == "3"
            && rows.Where(row => row.Attr("data-point-id") != Stock.PointId).All(row => Cell(row, "Abholungen") == "0") && Cell(Row(session, "p3-rp-aerzte"), "Adresse") == "Arztweg 3, 99999 Musterstadt",
            Shown(rows.Select(row => $"{Cell(row, "Adresse")}: {Cell(row, "Abholungen")}")));
        var edits = rows.Select(row => row.All(node => node.Name == "a").Single()).ToList();
        checks.That("P3-K3", "Jede Zeile hat den sichtbaren Link „Bearbeiten“ mit dem zugänglichen Namen „{Name} bearbeiten“ zur Seite dieser Stelle",
            edits.All(edit => edit.Text().Trim() == "Bearbeiten") && edits.Select(edit => edit.Attr("aria-label")).SequenceEqual(Names(session).Select(name => $"{name} bearbeiten"))
            && edits.Select(session.PathOf).SequenceEqual(rows.Select(row => $"/registration-point/edit/{row.Attr("data-point-id")}")),
            Shown(edits.Select(edit => $"{edit.Attr("aria-label")} -> {edit.Attr("href")}")));
        var create = page.All(node => node.HasClass("ctm-page-head")).Single().All(node => node.Name == "a" && node.Text().Trim() == "Neue Annahmestelle").SingleOrDefault();
        checks.That("P3-K3", "Im Kopf der Liste steht „Neue Annahmestelle“ zur eigenen Seite; kein Dialog, keine Renderfehler",
            session.PathOf(create) == "/registration-point/add" && session.OpenedDialogs.Count == 0 && session.Errors.Count == 0, $"{create?.Attr("href")} {session.ErrorText}");
    }

    private static async Task CreateAndEditThroughLinks(IServiceProvider services, Checks checks)
    {
        await using var session = await List(services);
        await session.Follow<AddRegistrationPoint>(Link(session.PageNode<RegistrationPoints>(), "Neue Annahmestelle"));
        // Leerraum um die Eingaben wird nicht gespeichert.
        await session.Type("Name", $"  {Bahnhof} ");
        await session.Type("Address", $" {BahnhofAddress}  ");
        await session.Save(Pilot.Trigger.SaveButton);
        await session.Show<RegistrationPoints>();

        // Frischer Lesekontext: Name, Adresse und der bisherige Audit-Benutzer.
        var created = (await Stored(services)).SingleOrDefault(point => point.Id != Stock.PointId);
        checks.That("P3-K3", "Anlegen über „Neue Annahmestelle“: Name und Adresse stehen ohne Leerraum in der Datenbank, erstellt vom bisherigen Audit-Benutzer",
            created is { Name: Bahnhof, Address: BahnhofAddress, CreatedBy: "Anonymous" } && created.CreatedAt > DateTime.UtcNow.AddMinutes(-10),
            created is null ? "keine neue Stelle" : $"'{created.Name}' | '{created.Address}' | {created.CreatedBy} | {created.CreatedAt:O}");
        checks.That("P3-K3", "Anlegen: Die Liste meldet die gespeicherte Stelle in der Statusausgabe und sortiert sie ein",
            session.StatusLines().SequenceEqual([Saved(Bahnhof)]) && Names(session).SequenceEqual([Bahnhof, Stock.PointName]), $"{Shown(session.StatusLines())} {Shown(Names(session))}");

        var id = created?.Id ?? string.Empty;
        await session.Follow<EditRegistrationPoint>(Link(Row(session, id), "Bearbeiten"));
        checks.That("P3-K3", "„Bearbeiten“ öffnet die eigene Seite „Annahme Bahnhof bearbeiten“ mit der ID in der Adresse und den gespeicherten Angaben; die Meldung der Liste ist weg",
            session.Nav.Uri == $"http://localhost/registration-point/edit/{id}" && Heading(session) == $"{Bahnhof} bearbeiten" && session.Value("Name") == Bahnhof
            && session.Value("Address") == BahnhofAddress && session.StatusLines().Count == 0 && session.OpenedDialogs.Count == 0,
            $"{session.Nav.Uri} | {Heading(session)} | {session.Value("Name")} | {session.Value("Address")} | {Shown(session.StatusLines())}");

        await session.Type("Name", "Zentrale Annahme");
        await session.Type("Address", "Marktplatz 5, 99999 Musterstadt");
        await session.Save(Pilot.Trigger.SaveButton);
        var navigated = session.Nav.Navigations.LastOrDefault() == (ListAddress, false);
        await session.Show<RegistrationPoints>();

        var stored = await Stored(services);
        var changed = stored.SingleOrDefault(point => point.Id == id);
        checks.That("P3-K3", "Ändern: Dieselbe Stelle trägt in der Datenbank den neuen Namen und die neue Adresse, geändert vom bisherigen Audit-Benutzer; es entsteht keine zweite",
            stored.Count == 2 && changed is { Name: "Zentrale Annahme", Address: "Marktplatz 5, 99999 Musterstadt", UpdatedBy: "Anonymous", CreatedBy: "Anonymous" } && changed.CreatedAt == created?.CreatedAt,
            Shown(stored.Select(point => $"{point.Id}: {point.Name} | {point.Address} | {point.UpdatedBy}")));
        checks.That("P3-K3", "Ändern: Die Seite wechselt zur Liste, die Statusausgabe nennt den neuen Namen, und die Liste zeigt die neue Reihenfolge",
            navigated && session.StatusLines().SequenceEqual([Saved("Zentrale Annahme")]) && Names(session).SequenceEqual([Stock.PointName, "Zentrale Annahme"])
            && Cell(Row(session, id), "Adresse") == "Marktplatz 5, 99999 Musterstadt", $"{Shown(session.StatusLines())} {Shown(Names(session))}");

        await using var capture = await UiSession.Start<AddRegistration>(services, "registration/add", signedIn: true);
        checks.That("P3-K3", "Die Erfassung bietet die geänderte Stelle sofort unter derselben ID an",
            Offered(capture).SequenceEqual([("Bitte wählen", string.Empty), (Stock.PointName, Stock.PointId), ("Zentrale Annahme", id)]), Shown(Offered(capture).Select(option => $"{option.Text}={option.Value}")));
        checks.That("P3-K3", "Anlegen und Ändern: Keine Renderfehler", session.Errors.Count == 0 && capture.Errors.Count == 0, session.ErrorText + capture.ErrorText);
    }

    private static async Task FieldMessages(IServiceProvider services, Checks checks)
    {
        var before = (await Stored(services)).Count;
        await using var session = await Add(services);
        string[] Described(string field) => (session.Field(field).Attr("aria-describedby") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Flagged(string field) => session.Field(field).Attr("aria-invalid") == "true" && Described(field).Contains($"f-{field}-err")
            && session.Tree().ById($"f-{field}-err") is { } message && message.Attr("role") == "alert" && !message.Attributes.ContainsKey("hidden");

        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P3-K3", "Ohne Angaben steht unter „Name“ „Bitte Namen angeben.“ und unter „Adresse“ „Bitte Adresse angeben.“",
            session.ErrorAt("Name") == NameMessage && session.ErrorAt("Address") == AddressMessage && session.LabelOf("f-Name") == "Name" && session.LabelOf("f-Address") == "Adresse",
            $"{session.ErrorAt("Name") ?? "keine"} | {session.ErrorAt("Address") ?? "keine"}");
        checks.That("P3-K3", "Jedes fehlerhafte Feld trägt aria-invalid und ist über aria-describedby mit seiner Meldung verknüpft; die Meldung ist ein Alarm",
            Flagged("Name") && Flagged("Address"), $"Name: {session.Field("Name").Attr("aria-invalid")} {Shown(Described("Name"))}, Adresse: {session.Field("Address").Attr("aria-invalid")} {Shown(Described("Address"))}");
        var summary = session.Tree().ById("err-summary");
        checks.That("P3-K3", "Die Fehlerliste nennt als Alarm beide Felder mit ihrer Meldung, und der Fokusaufruf geht ins erste fehlerhafte Feld",
            summary?.Attr("role") == "alert" && summary.All(node => node.Name == "button").Select(node => node.Text().Trim()).SequenceEqual([$"Name: {NameMessage}", $"Adresse: {AddressMessage}"])
            && session.Js.FocusCalls.SequenceEqual(["f-Name"]), $"{summary?.Text()} Fokus={Shown(session.Js.FocusCalls)}");
        await session.Click(summary!.All(node => node.Name == "button").Last());
        checks.That("P3-K3", "Ein Eintrag der Fehlerliste setzt den Fokus in sein Feld", session.Js.LastFocus == "f-Address", session.Js.LastFocus);

        // Nur Leerzeichen gelten als fehlend; die andere Eingabe bleibt stehen.
        await session.Type("Name", "   ");
        await session.Type("Address", BahnhofAddress);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P3-K3", "Ein Name nur aus Leerzeichen gilt als fehlend: Meldung am Namen, keine an der Adresse, die Adresse bleibt stehen, Fokus im Namen",
            session.ErrorAt("Name") == NameMessage && session.ErrorAt("Address") is null && Flagged("Name") && session.Field("Address").Attr("aria-invalid") is null
            && session.Value("Address") == BahnhofAddress && session.Js.LastFocus == "f-Name", $"{session.ErrorAt("Name")} | {session.ErrorAt("Address")} | {session.Value("Address")} | {session.Js.LastFocus}");

        await session.Type("Name", Bahnhof);
        await session.Type("Address", "  ");
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P3-K3", "Eine Adresse nur aus Leerzeichen gilt als fehlend: Meldung an der Adresse, keine am Namen, der Name bleibt stehen, Fokus in der Adresse",
            session.ErrorAt("Address") == AddressMessage && session.ErrorAt("Name") is null && Flagged("Address") && session.Field("Name").Attr("aria-invalid") is null
            && session.Value("Name") == Bahnhof && session.Js.LastFocus == "f-Address" && session.VisibleErrors().SequenceEqual([AddressMessage]),
            $"{session.ErrorAt("Name")} | {session.ErrorAt("Address")} | {session.Value("Name")} | {session.Js.LastFocus}");
        var after = (await Stored(services)).Count;
        checks.That("P3-K3", "Bei jedem Feldfehler bleibt die Seite stehen, und es entsteht keine Annahmestelle",
            after == before && session.Nav.Navigations.Count == 0 && session.PageShown<AddRegistrationPoint>() && session.Tree().ById("form-error") is null && session.OpenedDialogs.Count == 0,
            $"vorher={before}, nachher={after}, Navigationen={session.Nav.Navigations.Count}");

        await session.Type("Address", BahnhofAddress);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P3-K3", "Mit ergänzter Adresse speichert dieselbe Seite genau eine Annahmestelle",
            (await Stored(services)).Count == before + 1 && session.Nav.Navigations.SequenceEqual([(ListAddress, false)]), Shown(session.Nav.Navigations.Select(navigation => navigation.Uri)));

        // Bearbeiten: Ein geleerter Name ändert nichts an der gespeicherten Stelle.
        await using var edit = await Edit(services, Stock.PointId);
        await edit.Type("Name", string.Empty);
        await edit.Save(Pilot.Trigger.SaveButton);
        var testhof = (await Stored(services)).Single(point => point.Id == Stock.PointId);
        checks.That("P3-K3", "Bearbeiten mit geleertem Namen: Meldung am Namen, Adresse bleibt stehen, die gespeicherte Stelle bleibt unverändert",
            edit.ErrorAt("Name") == NameMessage && edit.Value("Address") == TesthofAddress && Heading(edit) == $"{Stock.PointName} bearbeiten" && edit.Js.LastFocus == "f-Name"
            && testhof is { Name: Stock.PointName, Address: TesthofAddress } && edit.Nav.Navigations.Count == 0, $"{edit.ErrorAt("Name")} | {testhof.Name} | {testhof.Address}");
        checks.That("P3-K3", "Feldmeldungen: Keine Renderfehler", session.Errors.Count == 0 && edit.Errors.Count == 0, session.ErrorText + edit.ErrorText);
    }

    private static async Task SaveGuards(IServiceProvider services, Checks checks)
    {
        var before = (await Stored(services)).Count;
        await using (var session = await Add(services))
        {
            await session.Type("Name", Bahnhof);
            await session.Type("Address", BahnhofAddress);
            await session.Save(Pilot.Trigger.SaveButton);
            await session.Save(Pilot.Trigger.SaveButton);
            var stored = await Stored(services);
            checks.That("P3-K3", "Zweimaliges Absenden erzeugt genau eine Annahmestelle und eine Navigation",
                stored.Count == before + 1 && stored.Count(point => point.Name == Bahnhof) == 1 && session.Nav.Navigations.Count == 1 && session.Errors.Count == 0,
                $"vorher={before}, nachher={stored.Count}, Navigationen={session.Nav.Navigations.Count} {session.ErrorText}");
        }

        // Die Stelle verschwindet in einem zweiten Datenkontext, während ihre Seite offen ist.
        await AddPoint(services, "p3-rp-weg", "Annahme Wegfall", "Wegfallgasse 1, 99999 Musterstadt");
        await using var edit = await Edit(services, "p3-rp-weg");
        await edit.Type("Name", "Annahme Neu");
        await edit.Type("Address", "Neuweg 2, 99999 Musterstadt");
        await Store.Query(services, db => db.RegistrationPoints.Where(point => point.Id == "p3-rp-weg").ExecuteDeleteAsync());
        await edit.Save(Pilot.Trigger.SaveButton);

        var alert = edit.Tree().ById("form-error");
        checks.That("P3-K3", "Wurde die Stelle inzwischen gelöscht, zeigt die Seite einen deutschen Hinweis mit Alarmrolle",
            alert?.Attr("role") == "alert" && alert.Text().Contains("Die Annahmestelle konnte nicht gespeichert werden.") && alert.Text().Contains("Ihre Eingaben stehen noch da.")
            && !alert.Text().Contains("Item no longer available"), alert?.Text() ?? "kein Hinweis");
        var remaining = await Stored(services);
        checks.That("P3-K3", "Gescheitertes Speichern: keine Navigation, keine neue oder geänderte Stelle, die Eingaben bleiben stehen",
            edit.Nav.Navigations.Count == 0 && edit.PageShown<EditRegistrationPoint>() && edit.Value("Name") == "Annahme Neu" && edit.Value("Address") == "Neuweg 2, 99999 Musterstadt"
            && remaining.Count == before + 1 && remaining.All(point => point.Name != "Annahme Neu") && edit.StatusLines().Count == 0 && edit.Errors.Count == 0,
            $"Navigationen={edit.Nav.Navigations.Count} {Shown(remaining.Select(point => point.Name))} {edit.ErrorText}");
    }

    private static async Task EmptyListAndUnknownId(IServiceProvider services, Checks checks)
    {
        foreach (var address in new[] { "registration-point/edit/gibt-es-nicht", "registration-point/edit" })
        {
            await using var unknown = await UiSession.Start<EditRegistrationPoint>(services, address, signedIn: true);
            var page = unknown.PageNode<EditRegistrationPoint>();
            var back = page.All(node => node.Name == "a").ToList();
            checks.That("P3-K3", $"Adresse „/{address}“ zeigt „Annahmestelle nicht gefunden“ mit dem Rückweg „Alle Annahmestellen“ und kein Formular",
                Heading(unknown) == "Annahmestelle nicht gefunden" && back.Count == 1 && back[0].Text().Trim() == "Alle Annahmestellen" && unknown.PathOf(back[0]) == "/registration-points"
                && page.All(node => node.Name is "form" or "input" or "button").Count() == 0 && unknown.Errors.Count == 0, $"{Heading(unknown)} {unknown.ErrorText}");
        }

        await Store.Query(services, db => db.RegistrationPoints.ExecuteDeleteAsync());
        await using var session = await List(services);
        var empty = session.PageNode<RegistrationPoints>().All(node => node.HasClass("ctm-empty")).SingleOrDefault();
        var action = empty?.All(node => node.Name == "a").SingleOrDefault();
        checks.That("P3-K3", "Ohne Annahmestellen zeigt die Liste „Noch keine Annahmestelle“ mit „Neue Annahmestelle“ statt einer Tabelle",
            empty?.All(node => node.Name == "h2").Single().Text().Trim() == "Noch keine Annahmestelle" && action?.Text().Trim() == "Neue Annahmestelle" && session.PathOf(action) == "/registration-point/add"
            && session.PageNode<RegistrationPoints>().All(node => node.Name == "table").Count() == 0 && session.Errors.Count == 0, $"{empty?.Text()} {session.ErrorText}");

        await session.Follow<AddRegistrationPoint>(action!);
        await session.Type("Name", Stock.PointName);
        await session.Type("Address", TesthofAddress);
        await session.Save(Pilot.Trigger.SaveButton);
        await session.Show<RegistrationPoints>();
        checks.That("P3-K3", "Aus dem Leerzustand angelegt, steht die erste Annahmestelle in der Liste", Names(session).SequenceEqual([Stock.PointName]) && session.Errors.Count == 0, Shown(Names(session)));
    }

    /// <summary>Die gemeinsamen Regeln am Markup jeder Ansicht: Liste mit Zeilen und leer, „Neue Annahmestelle“, Bearbeiten, beide auch im Fehlerzustand, und die Seite ohne Treffer.</summary>
    private static async Task SharedRulesOnEveryView(IServiceProvider services, Checks checks)
    {
        await Stock.SeedThreePickups(services);
        await AddPoint(services, BahnhofId, Bahnhof, BahnhofAddress);

        await using var list = await List(services);
        await using var add = await Add(services);
        await using var addInvalid = await Add(services);
        await addInvalid.Save(Pilot.Trigger.SaveButton);
        await using var edit = await Edit(services, Stock.PointId);
        await using var editInvalid = await Edit(services, Stock.PointId);
        await editInvalid.Type("Name", " ");
        await editInvalid.Type("Address", string.Empty);
        await editInvalid.Save(Pilot.Trigger.SaveButton);
        await using var unknown = await Edit(services, "gibt-es-nicht");
        var listRows = Rows(list);
        var configuration = services.GetRequiredService<IConfiguration>();

        // Die leere Liste zuletzt: Die übrigen Ansichten sind schon gerendert.
        await Store.Query(services, db => db.RegistrationPoints.ExecuteDeleteAsync());
        await using var emptyList = await List(services);

        var forms = new (string Name, UiSession Session, Node Page)[]
        {
            ("Neue Annahmestelle", add, add.PageNode<AddRegistrationPoint>()), ("Neue Annahmestelle mit Fehlern", addInvalid, addInvalid.PageNode<AddRegistrationPoint>()),
            ("Bearbeiten", edit, edit.PageNode<EditRegistrationPoint>()), ("Bearbeiten mit Fehlern", editInvalid, editInvalid.PageNode<EditRegistrationPoint>())
        };
        (string Name, UiSession Session, Node Page)[] views =
        [
            .. forms, ("Liste", list, list.PageNode<RegistrationPoints>()), ("leere Liste", emptyList, emptyList.PageNode<RegistrationPoints>()),
            ("Annahmestelle nicht gefunden", unknown, unknown.PageNode<EditRegistrationPoint>())
        ];

        // Schaltflächen und Links in Knopfform: Klasse des Rahmens und mindestens 44 Pixel.
        var used = new HashSet<string>();
        var unstyled = new List<string>();
        foreach (var (name, _, page) in views)
        {
            foreach (var control in page.All(node => node.Name is "button" or "a"))
            {
                var classes = (control.Attr("class") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray();
                if (classes.Contains("ctm-btn") || classes.Contains("ctm-link-btn")) used.Add(string.Join(" ", classes));
                else unstyled.Add($"{name}: <{control.Name} class=\"{control.Attr("class")}\">{control.Text().Trim()}");
            }
        }
        var small = Rules.ButtonClassesBelow44(used);
        checks.That("P3-K6", "Jede Schaltfläche und jeder Link in Knopfform der Annahmestellen-Seiten nutzt ctm-btn oder ctm-link-btn",
            unstyled.Count == 0 && new[] { "ctm-btn", "ctm-btn primary", "ctm-btn small", "ctm-btn ghost", "ctm-btn danger", "ctm-link-btn" }.All(used.Contains), $"{Shown(unstyled)} verwendet={Shown(used)}");
        checks.That("P3-K6", $"Keine der {used.Count} verwendeten Klassenkombinationen liegt unter 44 Pixeln; Felder sind ebenfalls mindestens 44 Pixel hoch",
            small.Count == 0 && Regex.IsMatch(Rules.StyleBody(".ctm-field input, .ctm-field select, .ctm-field textarea"), @"min-height:\s*44px"), Shown(small));

        // Tabelle mit den Klassen und Beschriftungen, an denen die Kartenregeln für das Smartphone greifen.
        var table = list.PageNode<RegistrationPoints>().All(node => node.Name == "table").Single();
        var cells = listRows.Select(row => row.Children.Where(child => child.Name == "td").ToList()).ToList();
        checks.That("P3-K6", "Die Tabelle nutzt ctm-table mit title-cell, data-label „Adresse“ und „Abholungen“ sowie action-cell in jeder Zeile",
            table.HasClass("ctm-table") && cells.Count == 2 && cells.All(row => row.Count == 4 && row[0].HasClass("title-cell") && row[1].Attr("data-label") == "Adresse"
                && row[2].Attr("data-label") == "Abholungen" && row[2].HasClass("num") && row[3].HasClass("action-cell") && row[3].All(node => node.Name == "a").Count() == 1)
            && table.All(node => node.Name == "th").All(header => header.Attr("scope") == "col") && table.All(node => node.Name == "caption").Single().Text().Trim() == "Annahmestellen",
            Shown(cells.SelectMany(row => row.Select(cell => $"{cell.Attr("class")}/{cell.Attr("data-label")}"))));
        checks.That("P3-K6", "Stylesheet: Am Smartphone werden die Zeilen zu Karten mit Beschriftung je Angabe, „Bearbeiten“ steht in voller Breite darunter",
            Rules.StyleBody(".ctm-table thead", phone: true) == "display: none;" && Rules.StyleBody(".ctm-table td[data-label]::before", phone: true).Contains("content: attr(data-label)")
            && Rules.StyleBody(".ctm-table td.title-cell", phone: true).Contains("display: block") && Rules.StyleBody(".ctm-table td.action-cell", phone: true).Contains("display: block")
            && Rules.StyleBody(".ctm-row-actions .ctm-btn", phone: true).Contains("width: 100%") && listRows.All(row => row.All(node => node.HasClass("ctm-row-actions")).Count() == 1),
            Rules.StyleBody(".ctm-table td.action-cell", phone: true));
        checks.That("P3-K6", "Die Zeilenaktion ist ein sichtbarer Link; keine Zeile braucht einen Doppelklick, und keine Ansicht öffnet einen Dialog",
            listRows.All(row => !row.Events.ContainsKey("ondblclick") && row.All(node => node.Name == "a" && node.Text().Trim() == "Bearbeiten" && node.Attr("href") is not null).Count() == 1)
            && views.All(view => view.Session.OpenedDialogs.Count == 0), Shown(listRows.Select(row => string.Join("/", row.Events.Keys))));

        // Formulare: Speicherleiste, Beschriftungen, einspaltiges Layout.
        var bars = forms.Select(form => (form.Name, Bars: form.Page.All(node => node.HasClass("ctm-form-actions") && node.HasClass("sticky")).ToList())).ToList();
        checks.That("P3-K6", "Die Aktionsleiste jedes Formulars trägt ctm-form-actions sticky und enthält „Speichern“ und „Abbrechen“ zur Liste",
            bars.All(form => form.Bars.Count == 1 && form.Bars[0].All(node => node.Name == "button" && node.Attr("type") == "submit" && node.Text().Trim() == "Speichern").Count() == 1
                && form.Bars[0].All(node => node.Name == "a" && node.Text().Trim() == "Abbrechen" && node.Attr("href") == "registration-points").Count() == 1),
            Shown(bars.Select(form => $"{form.Name}: {form.Bars.Count}")));
        checks.That("P3-K6", "Stylesheet: Die Speicherleiste klebt am Smartphone über der unteren Navigation; das einspaltige Formular ist auf den Rahmen begrenzt",
            Rules.StyleBody(".ctm-form-actions.sticky", phone: true).Contains("position: sticky") && Rules.StyleBody(".ctm-form-actions.sticky", phone: true).Contains("bottom: calc(65px + env(safe-area-inset-bottom))")
            && Rules.StyleBody(".ctm-form-layout.single") == "grid-template-columns: minmax(0, 720px);" && Rules.StyleBody(".ctm-form-actions .ctm-spacer") == "flex: 1;"
            && forms.All(form => form.Page.All(node => node.HasClass("ctm-form-layout") && node.HasClass("single")).Count() == 1),
            $"{Rules.StyleBody(".ctm-form-actions.sticky", phone: true)} | {Rules.StyleBody(".ctm-form-layout.single")}");
        var unlabelled = forms.SelectMany(form => Markup.FieldsWithoutLabel(form.Page).Select(field => $"{form.Name}: {field}")).ToList();
        checks.That("P3-K6", "Jedes Feld hat eine verknüpfte Beschriftung: „Name“ und „Adresse“, beide als Pflichtfeld gekennzeichnet",
            unlabelled.Count == 0 && forms.All(form => form.Page.All(node => node.Name is "input" or "select" or "textarea").Select(field => form.Session.LabelOf(field.Attr("id")!)).SequenceEqual(["Name", "Adresse"])
                && form.Page.All(node => node.Name == "input").All(field => field.Attr("aria-required") == "true")), Shown(unlabelled));
        var tabIndexes = views.SelectMany(view => Markup.PositiveTabIndexes(view.Session.Tree())).ToList();
        checks.That("P3-K6", "Kein positives tabindex im Rahmen und auf den Annahmestellen-Seiten", tabIndexes.Count == 0, Shown(tabIndexes));
        checks.That("P3-K6", "Stylesheet: Der blaue Fokusrahmen gilt im ganzen Rahmen und damit für Links, Schaltflächen und Felder dieser Seiten",
            Regex.IsMatch(Rules.StyleBody(".ctm-app :focus-visible"), @"outline:\s*3px solid var\(--ctm-focus\)"), Rules.StyleBody(".ctm-app :focus-visible"));

        // Fehlerzustand: deutsche Meldungen, Alarmrolle, Fokusaufruf, Eingaben bleiben.
        checks.That("P3-K6", "Im Fehlerzustand stehen deutsche Meldungen am Feld, die Fehlerliste ist ein Alarm, der Fokusaufruf geht ins erste fehlerhafte Feld, und die Seite bleibt",
            new[] { addInvalid, editInvalid }.All(form => form.VisibleErrors().SequenceEqual([NameMessage, AddressMessage]) && form.Tree().ById("err-summary")?.Attr("role") == "alert"
                && form.Js.LastFocus == "f-Name" && form.Nav.Navigations.Count == 0) && editInvalid.Value("Name") == " " && Heading(editInvalid) == $"{Stock.PointName} bearbeiten",
            $"{Shown(addInvalid.VisibleErrors())} {Shown(editInvalid.VisibleErrors())}");

        // Rahmen: Statusausgabe, aktiver Menüeintrag, Rückweg.
        string? Back(UiSession session) => session.Tree().All(node => node.Name == "a" && node.HasClass("ctm-back")).Select(link => $"{link.Text().Trim()} -> {session.PathOf(link)}").SingleOrDefault();
        string? Current(UiSession session, string menu) => session.Tree().All(node => node.Name == "nav" && node.Attr("aria-label") == menu).Single()
            .All(node => node.Name == "a" && node.Attr("aria-current") == "page").Select(link => link.Text().Trim()).SingleOrDefault();
        checks.That("P3-K6", "Jede Ansicht steht im gemeinsamen Rahmen mit Statusausgabe; aktiv sind „Annahmestellen“ links und „Mehr“ unten",
            views.All(view => view.Session.Tree().Component is MainLayout && view.Session.Tree().ById("status")?.Attr("role") == "status"
                && Current(view.Session, "Hauptmenü") == "Annahmestellen" && Current(view.Session, "Hauptmenü unten") == "Mehr"),
            Shown(views.Select(view => $"{view.Name}: {Current(view.Session, "Hauptmenü")}/{Current(view.Session, "Hauptmenü unten")}")));
        checks.That("P3-K6", "Rückweg: Die Unterseiten zeigen im Rahmen „Alle Annahmestellen“ zur Liste, die Liste selbst keinen Rückweg",
            new[] { add, addInvalid, edit, editInvalid, unknown }.All(session => Back(session) == "Alle Annahmestellen -> /registration-points") && Back(list) is null && Back(emptyList) is null,
            Shown(views.Select(view => $"{view.Name}: {Back(view.Session) ?? "keiner"}")));

        // Adressen und Zugriffsschutz bleiben.
        string[] Routes(Type page) => page.GetCustomAttributes<RouteAttribute>().Select(route => route.Template).Order(StringComparer.Ordinal).ToArray();
        checks.That("P3-K6", "Die bisherigen Adressen bleiben und verlangen die Anmeldung; Bearbeiten nimmt die ID aus der Adresse",
            Routes(typeof(RegistrationPoints)).SequenceEqual(["/registration-points"]) && Routes(typeof(AddRegistrationPoint)).SequenceEqual(["/registration-point/add"])
            && Routes(typeof(EditRegistrationPoint)).SequenceEqual(["/registration-point/edit", "/registration-point/edit/{Id}"])
            && new[] { typeof(RegistrationPoints), typeof(AddRegistrationPoint), typeof(EditRegistrationPoint) }.All(page => page.IsDefined(typeof(AuthorizeAttribute))),
            Shown(Routes(typeof(EditRegistrationPoint))));

        // Die englischen Resttexte und der alte Name der heutigen Seiten kommen nicht mehr vor.
        string[] leftovers = ["Add", "Address", "Addresse", "is required", "Cannot save", "Item no longer available", "Another user", "Reload", "Close", "Anmeldestelle", "Abbruch", "Error", "Export "];
        var found = views.SelectMany(view => leftovers.Where(word => Regex.IsMatch(view.Page.Text() + " " + string.Join(" ", view.Page.All(node => node.Attr("aria-label") is not null).Select(node => node.Attr("aria-label"))) + " ",
            $@"(?<![\p{{L}}]){Regex.Escape(word.Trim())}(?![\p{{L}}])")).Select(word => $"{view.Name}: {word}")).ToList();
        checks.That("P3-K3", "Die englischen Resttexte und „Anmeldestelle“ der heutigen Seiten kommen auf keiner Ansicht mehr vor", found.Count == 0, Shown(found));

        // G5: echte Komponenten im echten Rahmen, frische SQLite-Datenbank, Test-Postfach statt Mailserver.
        checks.That("P3-K6", "G5: Die Prüfungen rendern die echten Seiten im Rahmen gegen eine frische SQLite-Datenbank; die Mail-Einstellungen zeigen auf das Test-Postfach",
            list.PageShown<RegistrationPoints>() && add.PageShown<AddRegistrationPoint>() && edit.PageShown<EditRegistrationPoint>()
            && await Store.Query(services, db => Task.FromResult(db.Database.ProviderName)) == "Microsoft.EntityFrameworkCore.Sqlite"
            && IPAddress.TryParse(configuration.GetValue<string>("Smtp:Host"), out var host) && IPAddress.IsLoopback(host) && configuration.GetValue<int>("Smtp:Port") == Store.Mailbox?.Port,
            $"Smtp={configuration.GetValue<string>("Smtp:Host")}:{configuration.GetValue<int>("Smtp:Port")}");
        var errors = views.Where(view => view.Session.Errors.Count > 0).Select(view => $"{view.Name}: {view.Session.ErrorText}").ToList();
        checks.That("P3-K6", "Gemeinsame Regeln: Keine Renderfehler auf den sieben Ansichten", errors.Count == 0 && views.Length == 7, Shown(errors));
    }

    /// <summary>Übergang bis zum Export-Paket: beschriftete Links auf die bisherigen Adressen, ohne Auswahl für alle Annahmestellen.</summary>
    private static async Task ExportLinksKeepTheirAddresses(IServiceProvider services, Checks checks)
    {
        // „Annahme Bahnhof“ steht in der Datenbank hinter dem Testhof und in der Datei davor.
        await AddPoint(services, BahnhofId, Bahnhof, BahnhofAddress);
        await using var session = await List(services);
        var head = session.PageNode<RegistrationPoints>().All(node => node.HasClass("ctm-page-head")).Single();
        var group = head.All(node => node.HasClass("ctm-export")).Single();
        var links = group.All(node => node.Name == "a").ToList();
        var targets = links.Select(link => Uri.UnescapeDataString(session.PathOf(link) ?? string.Empty)).ToList();
        checks.That("P3-K6", "Im Kopf der Liste steht die Aktion „Exportieren“ mit den Links „CSV“ und „Excel“ in Knopfform",
            group.Attr("role") == "group" && session.Tree().ById(group.Attr("aria-labelledby") ?? string.Empty)?.Text().Trim() == "Exportieren"
            && links.Select(link => link.Text().Trim()).SequenceEqual(["CSV", "Excel"]) && links.All(link => link.HasClass("ctm-btn") && link.HasClass("small") && link.Attributes.ContainsKey("download"))
            && links.Select(link => link.Attr("aria-label")).SequenceEqual(["Annahmestellen exportieren als CSV", "Annahmestellen exportieren als Excel"]), group.Text());
        checks.That("P3-K6", "Die Links führen ohne Skript auf die bisherigen Adressen export/registrationpoints/csv und export/registrationpoints/excel und sind per Tastatur erreichbar",
            targets.SequenceEqual(["/export/registrationpoints/csv(fileName='RegistrationPoints')?$orderby=Name,Id", "/export/registrationpoints/excel(fileName='RegistrationPoints')?$orderby=Name,Id"])
            && links.All(link => link.Events.Count == 0 && link.Attr("tabindex") is null), Shown(targets));

        var csv = await Download(services, targets[0]);
        var (_, csvRows) = await CollectionExamples.ReadCsv(csv);
        checks.That("P3-K6", "Die CSV-Datei hinter dem Link enthält alle Annahmestellen mit den sieben bisherigen Spalten, nach Namen",
            csv.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Annahmestellen.csv" && string.Join(",", csvRows[0]) == ExportHeader && csvRows.Count == 3 && csvRows.All(row => row.Length == 7)
            && csvRows.Skip(1).Select(row => (row[0], row[1], row[2])).SequenceEqual([(BahnhofId, Bahnhof, BahnhofAddress), (Stock.PointId, Stock.PointName, TesthofAddress)]),
            Shown(csvRows.Select(row => string.Join(";", row))));
        var excel = await Download(services, targets[1]);
        var excelRows = CollectionExamples.ReadExcel(excel).Select(row => row.Select(cell => cell.Value).ToArray()).ToList();
        checks.That("P3-K6", "Die Excel-Datei hinter dem Link enthält dieselben Spalten und Zeilen in derselben Reihenfolge",
            excel.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Annahmestellen.xlsx" && string.Join(",", excelRows[0]) == ExportHeader && excelRows.Count == 3
            && excelRows.Skip(1).Select(row => (row[0], row[1], row[2])).SequenceEqual([(BahnhofId, Bahnhof, BahnhofAddress), (Stock.PointId, Stock.PointName, TesthofAddress)]),
            Shown(excelRows.Select(row => string.Join(";", row))));
        checks.That("P3-K6", "Exportlinks: Keine Navigation durch die Seite selbst, keine Renderfehler", session.Nav.Navigations.Count == 0 && session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>
    /// Übergang bis zum Export-Paket: Wie bisher lässt sich eine Auswahl in eigener Reihenfolge exportieren. Die Liste selbst
    /// hat keine Suche; „Auswahl exportieren“ gibt Filter und Sortierung an die bisherigen Adressen weiter.
    /// </summary>
    private static async Task ExportKeepsSelectionAndOrder(IServiceProvider services, Checks checks)
    {
        const string lindeId = "p3-rp-linde";
        const string linde = "Hof \"Zur Linde\" \\ O'Neil & Söhne +1 #2 100%";
        const string orga = "orga@beispiel.de";
        const string annahme = "annahme@beispiel.de";
        await AddPoint(services, BahnhofId, Bahnhof, BahnhofAddress);
        await AddPoint(services, lindeId, linde, "Lindenweg 5, 99999 Musterstadt");
        await Store.Query(services, async db =>
        {
            foreach (var point in await db.RegistrationPoints.ToListAsync())
            {
                (point.CreatedBy, point.UpdatedBy, var created, var updated) = point.Id switch
                {
                    BahnhofId => (annahme, orga, 2, 5),
                    lindeId => (annahme, string.Empty, 3, 3),
                    _ => (orga, string.Empty, 1, 1)
                };
                point.CreatedAt = new DateTime(2026, 1, created, 8, 0, 0, DateTimeKind.Utc);
                point.UpdatedAt = new DateTime(2026, 1, updated, 8, 0, 0, DateTimeKind.Utc);
            }
            return await db.SaveChangesAsync();
        });
        var stored = await Stored(services);
        string[] allByName = [BahnhofId, Stock.PointId, lindeId];

        await using var session = await List(services);
        Node Page() => session.PageNode<RegistrationPoints>();
        Node Group() => Page().All(node => node.HasClass("ctm-export")).Single();
        // Der Pfad lesbar, die Abfrage so kodiert, wie der Browser sie sendet.
        List<string> Targets() => Group().All(node => node.Name == "a").Select(link => session.PathOf(link)!.Split('?', 2)).Select(parts => $"{Uri.UnescapeDataString(parts[0])}?{parts[1]}").ToList();
        string? Hint() => session.Tree().ById("export-hint")?.Text().Trim();
        bool HintDescribesGroup() => Group().Attr("aria-describedby") == "export-hint" && Group().All(node => node.Attr("id") == "export-hint" && node.HasClass("ctm-hint")).Count() == 1;
        async Task<List<string>> CsvIds()
        {
            var file = await Download(services, Targets()[0]);
            var (_, rows) = await CollectionExamples.ReadCsv(file);
            return file.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Annahmestellen.csv" && string.Join(",", rows[0]) == ExportHeader ? rows.Skip(1).Select(row => row[0]).ToList() : ["unerwartete Datei"];
        }
        async Task<List<string>> ExcelIds()
        {
            var file = await Download(services, Targets()[1]);
            var rows = CollectionExamples.ReadExcel(file).Select(row => row.Select(cell => cell.Value).ToArray()).ToList();
            return file.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Annahmestellen.xlsx" && string.Join(",", rows[0]) == ExportHeader ? rows.Skip(1).Select(row => row[0]).ToList() : ["unerwartete Datei"];
        }
        async Task Choose(string text, string sort, string direction)
        {
            await session.Type("ExportText", text);
            await session.Choose("ExportSort", sort);
            await session.Choose("ExportDirection", direction);
        }
        const string defaultQuery = "?$orderby=Name,Id";
        string[] defaultTargets = [$"/export/registrationpoints/csv(fileName='RegistrationPoints'){defaultQuery}", $"/export/registrationpoints/excel(fileName='RegistrationPoints'){defaultQuery}"];
        var listNames = Names(session);

        // Aufbau: aufklappbar unter dem Kopf, beschriftete Felder; ohne Auswahl bleibt alles wie im Entwurf.
        var choice = Page().All(node => node.Name == "details").Single();
        var fields = choice.All(node => node.Name is "input" or "select").ToList();
        string[] sorts = ["Name", "Adresse", "Erstelldatum", "Ersteller", "Änderungsdatum", "Bearbeiter"];
        checks.That("P3-K6", "Unter dem Kopf der Liste steht aufklappbar „Auswahl exportieren“ mit den beschrifteten Feldern „Enthält“, „Sortieren nach“ und „Reihenfolge“",
            choice.HasClass("ctm-more") && choice.Attr("open") is null && choice.All(node => node.Name == "summary").Single().Text().Trim() == "Auswahl exportieren"
            && Markup.FieldsWithoutLabel(Page()).Count == 0 && fields.Select(field => session.LabelOf(field.Attr("id")!)).SequenceEqual(["Enthält", "Sortieren nach", "Reihenfolge"])
            && choice.All(node => node.HasClass("ctm-field")).Select(wrap => wrap.All(node => node.Name is "input" or "select").Count()).SequenceEqual([1, 1, 1]) && fields.All(field => !field.Attributes.ContainsKey("disabled")) && Regex.IsMatch(Rules.StyleBody(".ctm-more summary"), @"min-height:\s*44px")
            && session.Tree().ById(session.Field("ExportText").Attr("aria-describedby") ?? string.Empty)?.Text().Trim() == "Name, Adresse, Ersteller oder Bearbeiter. Groß- und Kleinschreibung zählt."
            && session.Field("ExportSort").All(node => node.Name == "option").Select(option => option.Text().Trim()).SequenceEqual(sorts)
            && session.Field("ExportDirection").All(node => node.Name == "option").Select(option => option.Text().Trim()).SequenceEqual(["Aufsteigend", "Absteigend"]),
            $"{choice.Text().Trim()} | ohne Beschriftung: {Shown(Markup.FieldsWithoutLabel(Page()))}");
        checks.That("P3-K6", "Ohne Auswahl bleiben die Links bei allen Annahmestellen nach Namen, und im Kopf steht kein Hinweis",
            Targets().SequenceEqual(defaultTargets) && Hint() is null && Group().Attr("aria-describedby") is null && session.ChosenText("ExportSort") == "Name" && session.ChosenText("ExportDirection") == "Aufsteigend"
            && (await CsvIds()).SequenceEqual(allByName), $"{Shown(Targets())} | {Hint()}");

        // Auswahl über den Text: nur die passende Annahmestelle steht in beiden Dateien.
        await session.Type("ExportText", "Bahnhof");
        const string bahnhofFilter = "x => x.Name.Contains(\"Bahnhof\") || x.Address.Contains(\"Bahnhof\") || x.CreatedBy.Contains(\"Bahnhof\") || x.UpdatedBy.Contains(\"Bahnhof\")";
        checks.That("P3-K6", "„Enthält: Bahnhof“ gibt Filter und Sortierung an die bisherigen Adressen weiter; der Hinweis im Kopf nennt „1 von 3 Annahmestellen“",
            Targets().Select(target => Uri.UnescapeDataString(target)).SequenceEqual(defaultTargets.Select(target => target.Replace(defaultQuery, $"?$filter={bahnhofFilter}&$orderby=Name,Id")))
            && Hint() == "Die Dateien enthalten 1 von 3 Annahmestellen, sortiert nach Name aufsteigend." && HintDescribesGroup(), $"{Shown(Targets())} | {Hint()}");
        var bahnhofCsv = await CsvIds();
        var bahnhofExcel = await ExcelIds();
        checks.That("P3-K6", "Die CSV- und die Excel-Datei hinter den Links enthalten dann nur „Annahme Bahnhof“, mit den sieben bisherigen Spalten",
            bahnhofCsv.SequenceEqual([BahnhofId]) && bahnhofExcel.SequenceEqual([BahnhofId]), $"CSV={Shown(bahnhofCsv)} Excel={Shown(bahnhofExcel)}");

        // Der Text wird in Name, Adresse, Ersteller und Bearbeiter gesucht; Groß- und Kleinschreibung zählt.
        var found = new List<string>();
        foreach (var (text, expected, count) in new (string Text, string[] Expected, int Count)[]
        {
            ("Testhof", [Stock.PointId], 1), ("Lindenweg", [lindeId], 1), (orga, [BahnhofId, Stock.PointId], 2), ("annahme@", [BahnhofId, lindeId], 2),
            ("  Bahnhof  ", [BahnhofId], 1), ("bahnhof", [], 0), ("Musterstadt", allByName, 3)
        })
        {
            await session.Type("ExportText", text);
            var ids = await CsvIds();
            if (!ids.SequenceEqual(expected) || !(await ExcelIds()).SequenceEqual(expected) || Hint() != $"Die Dateien enthalten {count} von 3 Annahmestellen, sortiert nach Name aufsteigend.")
                found.Add($"{text}: {Shown(ids)} | {Hint()}");
        }
        checks.That("P3-K6", "Der Text wird in Name, Adresse, Ersteller und Bearbeiter gesucht, ohne Leerraum am Rand; Groß- und Kleinschreibung zählt; die Zahl im Hinweis stimmt mit der Datei überein",
            found.Count == 0, Shown(found));

        // Sonderzeichen bleiben Suchtext: Sie verändern weder die Adresse noch den Filter.
        await session.Type("ExportText", linde);
        var lindeIds = await CsvIds();
        var lindeHint = Hint();
        await session.Type("ExportText", "\") || true || x.Name.Contains(\"");
        var breakOut = await CsvIds();
        checks.That("P3-K6", "Anführungszeichen, Rückstrich, &, +, # und % im Text bleiben Suchtext: Die Datei enthält genau die passende Stelle, ein Ausbruch aus dem Filter findet nichts",
            lindeIds.SequenceEqual([lindeId]) && lindeHint == "Die Dateien enthalten 1 von 3 Annahmestellen, sortiert nach Name aufsteigend."
            && breakOut.Count == 0 && Hint() == "Die Dateien enthalten 0 von 3 Annahmestellen, sortiert nach Name aufsteigend.", $"{Shown(lindeIds)} | {lindeHint} | {Shown(breakOut)} | {Hint()}");

        // Eigene Reihenfolge: jede Spalte der bisherigen Liste, auf- und absteigend, bei Gleichstand nach ID.
        await Choose(string.Empty, "Änderungsdatum", "Absteigend");
        var newestCsv = await CsvIds();
        var newestExcel = await ExcelIds();
        checks.That("P3-K6", "„Sortieren nach Änderungsdatum, absteigend“ ohne Text liefert alle Annahmestellen in dieser Reihenfolge, in CSV und Excel",
            Targets().Select(target => Uri.UnescapeDataString(target)).SequenceEqual(defaultTargets.Select(target => target.Replace(defaultQuery, "?$orderby=UpdatedAt desc,Id")))
            && Hint() == "Die Dateien enthalten alle Annahmestellen, sortiert nach Änderungsdatum absteigend." && HintDescribesGroup()
            && newestCsv.SequenceEqual([BahnhofId, lindeId, Stock.PointId]) && newestExcel.SequenceEqual(newestCsv), $"{Shown(Targets())} | {Hint()} | {Shown(newestCsv)}");
        var keys = new Func<RegistrationPointEntity, string>[]
        {
            point => point.Name, point => point.Address, point => point.CreatedAt.ToString("O", CultureInfo.InvariantCulture), point => point.CreatedBy,
            point => point.UpdatedAt.ToString("O", CultureInfo.InvariantCulture), point => point.UpdatedBy
        };
        var wrongOrder = new List<string>();
        for (var index = 0; index < sorts.Length; index++)
        {
            foreach (var descending in new[] { false, true })
            {
                await Choose(string.Empty, sorts[index], descending ? "Absteigend" : "Aufsteigend");
                var expected = (descending ? stored.OrderByDescending(keys[index], StringComparer.Ordinal) : stored.OrderBy(keys[index], StringComparer.Ordinal))
                    .ThenBy(point => point.Id, StringComparer.Ordinal).Select(point => point.Id).ToList();
                var ids = await CsvIds();
                if (!ids.SequenceEqual(expected)) wrongOrder.Add($"{sorts[index]} {(descending ? "absteigend" : "aufsteigend")}: {Shown(ids)} statt {Shown(expected)}");
            }
        }
        checks.That("P3-K6", "Jede der sechs Spalten sortiert die Datei auf- und absteigend, bei Gleichstand nach ID", wrongOrder.Count == 0 && stored.Count == 3, Shown(wrongOrder));

        // Auswahl und Reihenfolge zusammen.
        await Choose("annahme@", "Name", "Absteigend");
        var combinedCsv = await CsvIds();
        var combinedExcel = await ExcelIds();
        checks.That("P3-K6", "Auswahl und Reihenfolge wirken zusammen: „annahme@“ nach Name absteigend liefert die Linde vor dem Bahnhof",
            combinedCsv.SequenceEqual([lindeId, BahnhofId]) && combinedExcel.SequenceEqual(combinedCsv)
            && Hint() == "Die Dateien enthalten 2 von 3 Annahmestellen, sortiert nach Name absteigend.", $"{Shown(combinedCsv)} | {Hint()}");

        // Die Liste selbst bleibt ohne Suche, und das Zurücksetzen führt zum Gesamtexport.
        var namesWithSelection = Names(session);
        await Choose(" ", "Name", "Aufsteigend");
        checks.That("P3-K6", "Die Auswahl gilt nur für die Dateien: Die Liste zeigt weiter alle Annahmestellen nach Namen und hat keine Suche; ohne Auswahl gelten wieder die Links für alle",
            listNames.SequenceEqual([Bahnhof, Stock.PointName, linde]) && namesWithSelection.SequenceEqual(listNames) && Names(session).SequenceEqual(listNames)
            && !Page().All(node => node.Name == "form" || node.Attr("role") == "search").Any() && Targets().SequenceEqual(defaultTargets) && Hint() is null,
            $"{Shown(namesWithSelection)} | {Shown(Targets())} | {Hint()}");
        checks.That("P3-K6", "Exportauswahl: Keine Navigation durch die Seite selbst, kein Dialog, keine Renderfehler",
            session.Nav.Navigations.Count == 0 && session.OpenedDialogs.Count == 0 && session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Ruft die Aktion des echten Controllers auf, zu deren Route die Adresse des Links gehört, samt Dateiname und Abfrage.</summary>
    private static async Task<FileStreamResult> Download(IServiceProvider services, string pathAndQuery)
    {
        var parts = pathAndQuery.Split('?', 2);
        var address = Regex.Match(parts[0], @"^/export/registrationpoints/(csv|excel)\(fileName='([^']*)'\)$");
        if (!address.Success) throw new InvalidOperationException($"Unerwartete Exportadresse: {pathAndQuery}");
        var template = $"/export/registrationpoints/{address.Groups[1].Value}(fileName='{{fileName}}')";
        var method = typeof(ExportController).GetMethods().Single(candidate => candidate.GetCustomAttributes<HttpGetAttribute>().Any(route => route.Template == template));
        await using var scope = services.CreateAsyncScope();
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService(), scope.ServiceProvider.GetRequiredService<AccessService>())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        controller.Request.QueryString = new QueryString(parts.Length > 1 ? $"?{parts[1]}" : string.Empty);
        return (FileStreamResult)await (Task<IActionResult>)method.Invoke(controller, [address.Groups[2].Value])!;
    }

    /// <summary>Übergang bis zum Paket für das Löschen: die einfache Rückfrage, erreichbar über „Löschen“ in der Aktionsleiste.</summary>
    private static async Task DeleteStaysReachable(IServiceProvider services, Checks checks)
    {
        await Stock.SeedThreePickups(services);
        await AddPoint(services, BahnhofId, Bahnhof, BahnhofAddress);
        await using var session = await List(services);
        await session.Follow<EditRegistrationPoint>(Link(Row(session, BahnhofId), "Bearbeiten"));

        // Die Rückfrage von Radzen meldet sich als „alertdialog“.
        static List<Node> Dialogs(UiSession owner) => owner.Tree().All(node => node.Attr("role") is "dialog" or "alertdialog").ToList();
        Node Dialog() => Dialogs(session).Single();
        Node DialogButton(string text) => Dialog().All(node => node.Name == "button" && node.Text().Trim() == text).Single();
        int FocusOnTrigger() => session.Js.FocusCalls.Count(target => target == "delete-point");
        async Task OpenQuestion(int number)
        {
            await session.ClickWithoutWaiting(session.Tree().ById("delete-point")!);
            await session.WaitFor(() => session.OpenedDialogs.Count == number, $"Rückfrage {number} öffnet sich");
        }

        var bar = session.PageNode<EditRegistrationPoint>().All(node => node.HasClass("ctm-form-actions")).Single();
        var delete = bar.All(node => node.Name == "button" && node.Attr("id") == "delete-point").SingleOrDefault();
        checks.That("P3-K6", "„Löschen“ steht als beschriftete Schaltfläche mit ctm-btn danger in der Aktionsleiste der Bearbeiten-Seite",
            delete is not null && delete.Text().Trim() == "Löschen" && delete.Attr("class") == "ctm-btn danger" && delete.Attr("type") == "button" && delete.Attr("aria-label") is null
            && !delete.Attributes.ContainsKey("disabled"), delete is null ? "keine Schaltfläche" : $"{delete.Text().Trim()} class={delete.Attr("class")}");
        await using (var add = await Add(services))
        {
            checks.That("P3-K6", "„Neue Annahmestelle“ bietet kein „Löschen“ an", add.Tree().ById("delete-point") is null && add.PageNode<AddRegistrationPoint>().All(node => node.Name == "button").Count() == 1, "Löschen sichtbar");
        }

        // Abbrechen und Esc lassen den Bestand unverändert und geben den Fokus an den Auslöser zurück.
        var before = await Stored(services);
        await OpenQuestion(1);
        var question = Dialog().Text();
        checks.That("P3-K6", "„Löschen“ öffnet die einfache Rückfrage „Annahmestelle löschen“; sie spricht von der Annahmestelle, nicht von der Anmeldestelle",
            session.OpenedDialogs[^1] == "Annahmestelle löschen" && Dialog().All(node => node.HasClass("rz-dialog-title")).Single().Text().Trim() == "Annahmestelle löschen"
            && question.Contains("Sind Sie sicher, dass Sie diese Annahmestelle löschen wollen?") && !question.Contains("Anmeldestelle")
            && Dialog().All(node => node.Name == "button").Select(node => node.Text().Trim()).SequenceEqual(["Abbrechen", "Löschen"]), $"{session.OpenedDialogs[^1]}: {question}");
        await session.ClickWithoutWaiting(DialogButton("Abbrechen"));
        await session.WaitFor(() => FocusOnTrigger() == 1, "Fokus nach Abbrechen");
        var afterCancel = await Stored(services);
        await OpenQuestion(2);
        var escaped = await session.EscapeRadzenDialog();
        await session.WaitFor(() => FocusOnTrigger() == 2, "Fokus nach Esc");
        var afterEscape = await Stored(services);
        checks.That("P3-K6", "Abbrechen und Esc schließen die Rückfrage, lassen den Bestand unverändert und geben den Fokus an „Löschen“ zurück",
            escaped && afterCancel.Select(point => point.Id).SequenceEqual(before.Select(point => point.Id)) && afterEscape.Select(point => point.Id).SequenceEqual(before.Select(point => point.Id))
            && await Store.PickupCount(services) == 3 && Dialogs(session).Count == 0 && session.Js.LastFocus == "delete-point"
            && session.PageShown<EditRegistrationPoint>() && !session.Tree().ById("delete-point")!.Attributes.ContainsKey("disabled") && session.Tree().ById("form-error") is null,
            $"Esc={escaped}, Stellen={afterEscape.Count}, Fokus={session.Js.LastFocus}");

        // Bestätigen löscht über den bisherigen Dienst und führt zur Liste.
        await OpenQuestion(3);
        await session.ClickWithoutWaiting(DialogButton("Löschen"));
        await session.WaitFor(() => session.Nav.Uri == ListAddress, "Löschen öffnet die Liste");
        await session.Show<RegistrationPoints>();
        var afterDelete = await Stored(services);
        checks.That("P3-K6", "Bestätigen löscht die Annahmestelle über den bisherigen Dienst und führt zur Liste mit einer Meldung in der Statusausgabe",
            afterDelete.Select(point => point.Id).SequenceEqual([Stock.PointId]) && session.StatusLines().SequenceEqual([$"Annahmestelle gelöscht: {Bahnhof}."]) && Names(session).SequenceEqual([Stock.PointName])
            && await Store.PickupCount(services) == 3 && session.Errors.Count == 0, $"{Shown(afterDelete.Select(point => point.Id))} {Shown(session.StatusLines())} {session.ErrorText}");

        // Wie bisher nimmt die Annahmestelle ihre Abholungen mit; die Rückfrage dazu folgt im Paket für das Löschen.
        await session.Follow<EditRegistrationPoint>(Link(Row(session, Stock.PointId), "Bearbeiten"));
        await OpenQuestion(4);
        await session.ClickWithoutWaiting(DialogButton("Löschen"));
        await session.WaitFor(() => session.Nav.Uri == ListAddress, "Löschen öffnet die Liste erneut");
        await session.Show<RegistrationPoints>();
        checks.That("P3-K6", "Der bisherige Dienst löscht wie heute die Abholungen der Stelle mit; die Liste zeigt danach den Leerzustand",
            (await Stored(services)).Count == 0 && await Store.PickupCount(services) == 0 && session.PageNode<RegistrationPoints>().All(node => node.HasClass("ctm-empty")).Count() == 1
            && session.Errors.Count == 0, $"Stellen={(await Stored(services)).Count}, Abholungen={await Store.PickupCount(services)} {session.ErrorText}");

        // Scheitert das Löschen, steht ein deutscher Hinweis als Alarm auf der Seite, keine Meldung „Error“.
        await AddPoint(services, "p3-rp-weg", "Annahme Wegfall", "Wegfallgasse 1, 99999 Musterstadt");
        await using var failing = await Edit(services, "p3-rp-weg");
        await failing.ClickWithoutWaiting(failing.Tree().ById("delete-point")!);
        await failing.WaitFor(() => failing.OpenedDialogs.Count == 1, "Rückfrage öffnet sich");
        await Store.Query(services, db => db.RegistrationPoints.Where(point => point.Id == "p3-rp-weg").ExecuteDeleteAsync());
        await failing.ClickWithoutWaiting(Dialogs(failing).Single().All(node => node.Name == "button" && node.Text().Trim() == "Löschen").Single());
        await failing.WaitFor(() => failing.Tree().ById("form-error") is not null, "Hinweis nach gescheitertem Löschen");
        var alert = failing.Tree().ById("form-error")!;
        checks.That("P3-K6", "Scheitert das Löschen, erscheint ein deutscher Hinweis als Alarm statt der Meldung „Error“; die Seite bleibt, der Fokus geht zurück auf „Löschen“",
            alert.Attr("role") == "alert" && alert.Text().Contains("Die Annahmestelle konnte nicht gelöscht werden.") && !failing.Tree().Text().Contains("Error")
            && failing.Nav.Navigations.Count == 0 && failing.Js.LastFocus == "delete-point" && failing.StatusLines().Count == 0 && failing.Errors.Count == 0,
            $"{alert.Text().Trim()} Fokus={failing.Js.LastFocus} {failing.ErrorText}");
    }
}

/// <summary>Abholungsliste: Beispiele P1-E6 und P1-E7 und P1-K4.</summary>
static class Listing
{
    private static async Task<UiSession> OpenList(IServiceProvider services, string address = "registrations") => await UiSession.Start<Registrations>(services, address);

    private static List<string> Names(UiSession session) =>
        session.Tree().All(n => n.Name == "tbody").SelectMany(b => b.All(n => n.HasClass("ctm-row-title"))).Select(n => n.Text().Trim()).ToList();

    private static string? Count(UiSession session) => session.Tree().ById("result-count")?.Text().Trim();

    private static async Task Search(UiSession session, string text)
    {
        await session.Type("q", text);
        // Enter im Suchfeld löst im Browser das Absenden der Suchleiste aus.
        await session.Submit("ctm-searchbar");
    }

    public static async Task SeasonStart(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);
        var empty = session.Tree().All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        var action = empty?.All(n => n.Name == "a").SingleOrDefault();
        checks.That("P1-K4", "Saisonstart: Ohne Abholungen erklärt die Liste den nächsten Schritt mit „Abholung erfassen“",
            empty is not null && empty.Text().Contains("Noch keine Abholungen erfasst") && action?.Text().Trim() == "Abholung erfassen" && session.PathOf(action) == "/registration/add"
            && session.Tree().All(n => n.Name == "table").Count() == 0 && Count(session) is null
            && session.Tree().ById("result-tree-count") is null && session.Errors.Count == 0, $"{empty?.Text()} {session.ErrorText}");
    }

    public static async Task P1_E6_SearchFindsOneRow(IServiceProvider services, Checks checks)
    {
        // Gegeben: „Lea Probe, Ahornweg 3“, „Erika Beispiel, Ahornweg 7b“ und „Karl Test, Birkenallee 21“.
        await using var session = await OpenList(services);
        var given = Names(session);
        checks.That("P1-E6", "Gegeben: drei Abholungen, ohne Suche steht „3 Abholungen“ über der Liste",
            given.Order().SequenceEqual(["Erika Beispiel", "Karl Test", "Lea Probe"]) && Count(session) == "3 Abholungen", $"[{string.Join(", ", given)}] {Count(session)}");

        await Search(session, "Ahornweg 7");

        var rows = session.Tree().All(n => n.Name == "tbody").SelectMany(b => b.All(n => n.Name == "tr")).ToList();
        var edit = rows.FirstOrDefault()?.All(n => n.Name == "button" && n.Text().Trim() == "Bearbeiten").SingleOrDefault();
        checks.That("P1-E6", "Die Liste zeigt genau eine Zeile „Erika Beispiel“ mit „Bearbeiten“",
            rows.Count == 1 && Names(session).SequenceEqual(["Erika Beispiel"]) && rows[0].Text().Contains("Ahornweg 7b") && edit is not null && edit.Events.ContainsKey("onclick"),
            $"Zeilen=[{string.Join(", ", Names(session))}]");
        checks.That("P1-E6", "Darüber steht „1 von 3 Abholungen“", Count(session) == "1 von 3 Abholungen", Count(session));
        checks.That("P1-K4", "P1-E6: Suchtext steht nicht in der Adresse der Seite", session.Nav.Navigations.Count == 0 && !session.Nav.Uri.Contains("Ahornweg"), session.Nav.Uri);
        checks.That("P1-E6", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P1_E7_SearchWithoutHit(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);
        await Search(session, "Zypressenhain");

        var tree = session.Tree();
        var empty = tree.All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        var reset = tree.All(n => n.Name == "button" && n.Text().Trim() == "Suche zurücksetzen").ToList();
        checks.That("P1-E7", "Statt der Tabelle steht „Keine Abholung gefunden“",
            tree.All(n => n.Name == "table").Count() == 0 && empty is not null && empty.All(n => n.Name == "h2").Single().Text().Trim() == "Keine Abholung gefunden" && empty.Text().Contains("„Zypressenhain“"),
            empty?.Text() ?? "kein Leerzustand");
        checks.That("P1-E7", "Die Schaltfläche „Suche zurücksetzen“ steht im Leerzustand", reset.Count == 1 && empty is not null && empty.All(n => n == reset[0]).Any() && reset[0].HasClass("ctm-btn"),
            $"Schaltflächen={reset.Count}");
        checks.That("P1-K4", "P1-E7: Über dem Leerzustand steht „0 von 3 Abholungen“", Count(session) == "0 von 3 Abholungen", Count(session));

        string? TreeCount() => session.Tree().ById("result-tree-count")?.Text().Trim();
        checks.That("P1-K4", "Ohne Treffer steht „0 Bäume“ neben der Trefferzahl", TreeCount() == "0 Bäume", TreeCount());

        await session.Click(reset[0]);
        checks.That("P1-E7", "Nach „Suche zurücksetzen“ zeigt die Liste wieder alle drei Abholungen",
            Names(session).Count == 3 && Count(session) == "3 Abholungen" && session.Value("q") == "" && session.Tree().All(n => n.HasClass("ctm-empty")).Count() == 0,
            $"[{string.Join(", ", Names(session))}] {Count(session)}");
        checks.That("P1-K4", "Nach dem Zurücksetzen zählen wieder alle sechs Bäume", TreeCount() == "6 Bäume", TreeCount());

        await session.Choose("tour", Stock.NordName);
        checks.That("P1-K4", "Der Tourfilter zählt nur die drei Bäume der beiden sichtbaren Abholungen",
            Count(session) == "2 von 3 Abholungen" && TreeCount() == "3 Bäume", $"{Count(session)} | {TreeCount()}");
        await session.Choose("sort", "Straße und Hausnummer");
        checks.That("P1-K4", "Die Sortierung ändert die Baumzahl nicht", TreeCount() == "3 Bäume", TreeCount());
        await Search(session, "Lea Probe");
        checks.That("P1-K4", "Bleibt in der Suche ein einzelner Baum sichtbar, steht dort „1 Baum“",
            Count(session) == "1 von 3 Abholungen" && TreeCount() == "1 Baum", $"{Count(session)} | {TreeCount()}");
        checks.That("P1-E7", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Suche, kombinierte Filter und die drei Sortierungen einmal über die gerenderte Liste.</summary>
    public static async Task RenderedSelection(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);

        await Search(session, "Ahornweg 3");
        checks.That("P1-K4", "Im Bestand mit Ahornweg ab Hausnummer 3 findet „Ahornweg 3“ nur Lea Probe", Names(session).SequenceEqual(["Lea Probe"]), string.Join(", ", Names(session)));
        await Search(session, "erika AHORNWEG");
        checks.That("P1-K4", "„erika AHORNWEG“ findet Erika Beispiel", Names(session).SequenceEqual(["Erika Beispiel"]), string.Join(", ", Names(session)));
        await Search(session, "0021");
        checks.That("P1-K4", "Die Suche findet über das Telefon", Names(session).SequenceEqual(["Karl Test"]), string.Join(", ", Names(session)));
        await Search(session, "\"Erika' (or) \"x\" or 1 eq 1");
        checks.That("P1-K4", "Eine Suche mit Anführungszeichen, Klammern und dem Wort or liefert ohne Fehler den Leerzustand",
            session.Tree().All(n => n.HasClass("ctm-empty")).Count() == 1 && Names(session).Count == 0 && session.Errors.Count == 0, session.ErrorText);

        await session.Click(session.NativeButton("Suche zurücksetzen"));
        await session.Choose("tour", "Ohne Tour");
        var noHit = session.Tree().All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        checks.That("P1-K4", "Ein Filter ohne Treffer zeigt den Leerzustand", noHit is not null && noHit.Text().Contains("Keine Abholung gefunden") && noHit.Text().Contains("„dieser Auswahl“") && Count(session) == "0 von 3 Abholungen",
            noHit?.Text() ?? "kein Leerzustand");

        var ottoId = await Stock.AddPickup(services, "Otto Ohnetour", Stock.Lindenstrasse, 4, "", 11, 1, 10, comment: "Baum liegt vor dem Gartentor");
        await using var list = await OpenList(services);
        checks.That("P1-K4", "Sortierung „Neueste zuerst“ ist die Vorgabe", list.ChosenText("sort") == "Neueste zuerst" && Names(list).SequenceEqual(["Erika Beispiel", "Otto Ohnetour", "Karl Test", "Lea Probe"]),
            string.Join(", ", Names(list)));
        await list.Choose("sort", "Name A–Z");
        checks.That("P1-K4", "Sortierung „Name A–Z“", Names(list).SequenceEqual(["Erika Beispiel", "Karl Test", "Lea Probe", "Otto Ohnetour"]) && Count(list) == "4 Abholungen", string.Join(", ", Names(list)));
        await list.Choose("sort", "Straße und Hausnummer");
        checks.That("P1-K4", "Sortierung „Straße und Hausnummer“", Names(list).SequenceEqual(["Lea Probe", "Erika Beispiel", "Karl Test", "Otto Ohnetour"]), string.Join(", ", Names(list)));

        await list.Choose("tour", "Ohne Tour");
        checks.That("P1-K4", "Der Filter „Ohne Tour“ zeigt genau die Abholung der Lindenstraße", Names(list).SequenceEqual(["Otto Ohnetour"]) && Count(list) == "1 von 4 Abholungen", $"{string.Join(", ", Names(list))} | {Count(list)}");
        await list.Choose("tour", Stock.NordName);
        await list.Choose("stelle", Stock.PointName);
        await Search(list, "probe");
        checks.That("P1-K4", "Suche, Annahmestelle und Tour lassen sich kombinieren", Names(list).SequenceEqual(["Lea Probe"]) && Count(list) == "1 von 4 Abholungen", $"{string.Join(", ", Names(list))} | {Count(list)}");
        await Search(list, "gartentor");
        checks.That("P1-K4", "Der Tourfilter gilt bei der Suche über den Kommentar weiter: Tour Nord blendet den Treffer der Lindenstraße aus",
            Names(list).Count == 0 && list.ChosenText("tour") == Stock.NordName && Count(list) == "0 von 4 Abholungen", $"{string.Join(", ", Names(list))} | {Count(list)}");
        await list.Choose("tour", "Ohne Tour");
        checks.That("P1-K4", "Die Suche findet über den Kommentar: „gartentor“ zeigt Otto Ohnetour mit seinem Kommentar",
            Names(list).SequenceEqual(["Otto Ohnetour"]) && Count(list) == "1 von 4 Abholungen" && list.Tree().All(n => n.HasClass("ctm-cell-sub")).Any(n => n.Text().Trim() == "Baum liegt vor dem Gartentor"),
            $"{string.Join(", ", Names(list))} | {Count(list)}");

        await list.Click(list.NativeButton("Suche zurücksetzen"));
        checks.That("P1-K4", "„Suche zurücksetzen“ leert Suchtext und beide Filter, die Sortierung bleibt",
            list.Value("q") == "" && list.ChosenText("stelle") == "Alle" && list.ChosenText("tour") == "Alle" && list.ChosenText("sort") == "Straße und Hausnummer" && Names(list).Count == 4,
            $"q='{list.Value("q")}' stelle={list.ChosenText("stelle")} tour={list.ChosenText("tour")} sort={list.ChosenText("sort")}");

        var tourOptions = list.Field("tour").All(n => n.Name == "option").Select(n => n.Text().Trim()).ToList();
        var otto = list.Tree().All(n => n.Name == "tr").Single(tr => tr.All(n => n.Attr("id") == $"edit-{ottoId}").Any());
        var nordLink = list.Tree().All(n => n.Name == "tbody").Single().All(n => n.Name == "a" && n.Text().Trim() == Stock.NordName).First();
        checks.That("P1-K4", "Tourfilter bietet Alle, die Sammeltouren und „Ohne Tour“; die Tourspalte führt zur heutigen Touransicht oder zeigt „keine Tour“",
            tourOptions.SequenceEqual(["Alle", Stock.NordName, Stock.SuedName, "Ohne Tour"]) && otto.Text().Contains("keine Tour") && list.PathOf(nordLink) == $"/collection-tours/{Stock.NordId}/registrations",
            $"[{string.Join(", ", tourOptions)}] {nordLink.Attr("href")}");
        var unlabeled = Markup.FieldsWithoutLabel(list.PageNode<Registrations>());
        checks.That("P1-K8", "Jedes Eingabefeld der Suchleiste hat eine verknüpfte Beschriftung", unlabeled.Count == 0 && list.LabelOf("f-q") == "Suchen" && list.LabelOf("f-sort") == "Sortieren",
            $"ohne Beschriftung: [{string.Join(", ", unlabeled)}]");
        var cells = otto.All(n => n.Name == "td").Select(n => n.Attr("data-label")).Where(l => l is not null).ToList();
        checks.That("P1-K8", "Die Zeilen tragen die Beschriftungen für die mobile Kartenansicht", cells.SequenceEqual(["Adresse", "Bäume", "Betrag", "Tour", "Annahme"]), string.Join(", ", cells));
        checks.That("P1-K4", "Gerenderte Auswahl: Keine Renderfehler", session.Errors.Count == 0 && list.Errors.Count == 0, session.ErrorText + list.ErrorText);
    }

    /// <summary>Vorläufige Übergänge zu Bearbeiten, Löschen und Export, bis die Folgetickets sie ablösen.</summary>
    public static async Task RowActionsAndExport(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);
        var erikaId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Erika Beispiel").Select(r => r.Id).SingleAsync());
        var leaId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Lea Probe").Select(r => r.Id).SingleAsync());

        var buttons = session.Tree().All(n => n.Name == "tbody").Single().All(n => n.Name == "button").ToList();
        var labels = buttons.Select(b => b.Attr("aria-label")).ToList();
        checks.That("P1-K4", "„Bearbeiten“ und „Löschen“ haben je Zeile einen eindeutigen zugänglichen Namen",
            labels.Count == 8 && labels.Distinct().Count() == 8 && labels.Contains("Erika Beispiel bearbeiten") && labels.Contains("Erika Beispiel löschen") && buttons.All(b => b.HasClass("ctm-btn") && b.Events.ContainsKey("onclick")),
            string.Join(", ", labels));
        checks.That("P1-K8", "Kein Doppelklick nötig: Die Zeilen haben keinen Doppelklick-Handler, die Aktionen sind Schaltflächen",
            session.Tree().All(n => n.Events.ContainsKey("ondblclick")).Count() == 0 && session.Tree().All(n => n.Component is RadzenDataGrid<Registration>).Count() == 0, "Doppelklick-Handler gefunden");

        // Bearbeiten: Suche und Sortierung setzen, Dialog öffnen, im zweiten Datenkontext ändern, schließen.
        await Search(session, "Ahornweg");
        await session.Choose("sort", "Name A–Z");
        await session.ClickWithoutWaiting(session.Tree().ById($"edit-{erikaId}")!);
        await session.WaitFor(() => session.DialogOpen<EditRegistration>(), "Bearbeitungsdialog öffnet sich");
        checks.That("P1-K4", "„Bearbeiten“ öffnet den bestehenden Dialog mit dem Titel „Abholung bearbeiten“",
            session.DialogOpen<EditRegistration>() && session.OpenedDialogs.SequenceEqual(["Abholung bearbeiten"]), string.Join(", ", session.OpenedDialogs));
        await Store.Query(services, db => db.Registrations.Where(r => r.Id == leaId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Customer, "Lea Geändert")));
        await session.ClickWithoutWaiting(session.DialogNode<EditRegistration>().All(n => n.IsButton("Abbruch")).Single());
        await session.WaitFor(() => !session.DialogOpen<EditRegistration>(), "Bearbeitungsdialog schließt");
        checks.That("P1-K4", "Nach dem Schließen des Dialogs bleiben Suche und Sortierung erhalten, Liste und Trefferzahl sind aktuell",
            session.Value("q") == "Ahornweg" && session.ChosenText("sort") == "Name A–Z" && Names(session).SequenceEqual(["Erika Beispiel", "Lea Geändert"]) && Count(session) == "2 von 4 Abholungen",
            $"q='{session.Value("q")}' sort={session.ChosenText("sort")} [{string.Join(", ", Names(session))}] {Count(session)}");
        checks.That("P1-K8", "Nach dem Schließen des Dialogs geht der Fokus zurück auf „Bearbeiten“ der Zeile", session.Js.LastFocus == $"edit-{erikaId}", session.Js.LastFocus);

        // Löschen behält die Rückfrage: Abbrechen erhält die Abholung, Bestätigen löscht über den bestehenden Dienst.
        var before = await Store.PickupCount(services);
        await session.ClickWithoutWaiting(session.Tree().ById($"delete-{leaId}")!);
        await session.WaitFor(() => session.OpenedDialogs.Count == 2, "Rückfrage öffnet sich");
        var question = session.Tree().All(n => n.HasClass("rz-dialog-confirm-message") || n.HasClass("rz-dialog-alert-message")).Select(n => n.Text().Trim()).FirstOrDefault()
            ?? string.Concat(session.Tree().All(n => n.HasClass("rz-dialog-content")).Select(n => n.Text()));
        checks.That("P1-K4", "„Löschen“ fragt nach und spricht von der Abholung", session.OpenedDialogs[^1] == "Abholung löschen" && question.Contains("diese Abholung löschen"), $"{session.OpenedDialogs[^1]}: {question}");
        await session.ClickWithoutWaiting(session.Tree().All(n => n.IsButton("Abbrechen")).Single());
        await session.WaitFor(() => session.ClosedResults.Count == 2, "Rückfrage schließt nach Abbrechen");
        checks.That("P1-K4", "Abbrechen der Rückfrage erhält die Abholung und gibt den Fokus an „Löschen“ zurück",
            await Store.PickupCount(services) == before && Names(session).Contains("Lea Geändert") && session.Js.LastFocus == $"delete-{leaId}", $"Abholungen={await Store.PickupCount(services)}, Fokus={session.Js.LastFocus}");

        await session.ClickWithoutWaiting(session.Tree().ById($"delete-{leaId}")!);
        await session.WaitFor(() => session.OpenedDialogs.Count == 3, "Rückfrage öffnet sich erneut");
        await session.ClickWithoutWaiting(session.Tree().All(n => n.IsButton("Löschen")).Single());
        await session.WaitFor(() => session.ClosedResults.Count == 3 && !Names(session).Contains("Lea Geändert"), "Rückfrage schließt nach Bestätigen");
        checks.That("P1-K4", "Bestätigen löscht die Abholung; Suche bleibt, Liste und Trefferzahl sind aktuell",
            await Store.PickupCount(services) == before - 1 && Names(session).SequenceEqual(["Erika Beispiel"]) && Count(session) == "1 von 3 Abholungen" && session.Value("q") == "Ahornweg",
            $"Abholungen={await Store.PickupCount(services)} [{string.Join(", ", Names(session))}] {Count(session)}");

        // Export, vorläufig: Die Aktion sagt, was sie liefert, und ruft die bestehende Adresse ohne Suchparameter auf.
        await Search(session, "Geheimsuche");
        var export = session.Tree().All(n => n.HasClass("ctm-export")).Single();
        var exportButtons = export.All(n => n.Name == "button").ToList();
        checks.That("P1-K4", "Die Exportaktion sagt, was sie liefert: „Alle Abholungen exportieren“ als CSV und Excel, mit Hinweis zu Suche und Filter",
            export.Attr("role") == "group" && session.Tree().ById(export.Attr("aria-labelledby") ?? "")?.Text().Trim() == "Alle Abholungen exportieren"
            && exportButtons.Select(b => b.Text().Trim()).SequenceEqual(["CSV", "Excel"]) && exportButtons.Select(b => b.Attr("aria-label")).SequenceEqual(["Alle Abholungen exportieren als CSV", "Alle Abholungen exportieren als Excel"])
            && export.Text().Contains("Suche und Filter werden noch nicht in die Datei übernommen."), export.Text());
        await session.Click(exportButtons[0]);
        await session.Click(exportButtons[1]);
        var targets = session.Nav.Navigations.Select(n => (Uri: Uri.UnescapeDataString(n.Uri), n.ForceLoad)).ToList();
        checks.That("P1-K4", "Der Export steuert die bestehenden Adressen an; sie enthalten weder Suchtext noch Filter- oder Sortierparameter",
            targets.SequenceEqual([("http://localhost/export/registrations/csv(fileName='Registrations')?$expand=RegistrationPoint,Street", true), ("http://localhost/export/registrations/excel(fileName='Registrations')?$expand=RegistrationPoint,Street", true)]),
            string.Join(" | ", targets));
        checks.That("P1-K4", "Zeilenaktionen und Export: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Suche, Annahmestelle und Tour zusammen an der gerenderten Liste; jeder Filter allein zeigt etwas anderes.</summary>
    public static async Task RenderedCombination(IServiceProvider services, Checks checks)
    {
        await using var list = await OpenList(services);
        string Shown() => $"{string.Join(", ", Names(list))} | {Count(list)}";

        checks.That("P1-K4", "Gerenderte Liste: „Neueste zuerst“ stellt bei gleichem Anmeldedatum die zuletzt erfasste Abholung nach oben",
            Names(list).SequenceEqual(["Erika Beispiel", "Otto Ohnetour", "Nora Nachbar", "Jonas Muster", "Karl Test", "Lea Probe"]) && Count(list) == "6 Abholungen", Shown());

        await Search(list, "gartentor");
        var comments = list.Tree().All(n => n.HasClass("ctm-cell-sub")).Select(n => n.Text().Trim()).ToList();
        checks.That("P1-K4", "Gerenderte Liste: Die Suche nach „gartentor“ findet beide Abholungen mit diesem Wort im Kommentar",
            Names(list).SequenceEqual(["Otto Ohnetour", "Jonas Muster"]) && Count(list) == "2 von 6 Abholungen" && comments.Contains("Baum liegt vor dem Gartentor") && comments.Contains("Gartentor klemmt"), Shown());
        await list.Choose("tour", Stock.NordName);
        checks.That("P1-K4", "Gerenderte Liste: Kommentarsuche und Tour Nord zusammen zeigen nur Jonas Muster", Names(list).SequenceEqual(["Jonas Muster"]) && Count(list) == "1 von 6 Abholungen", Shown());
        await list.Choose("stelle", Stock.PointName);
        checks.That("P1-K4", "Gerenderte Liste: Kommt die Annahmestelle Testhof dazu, bleibt kein Treffer",
            Names(list).Count == 0 && Count(list) == "0 von 6 Abholungen" && list.Tree().All(n => n.HasClass("ctm-empty")).Count() == 1, Shown());
        await list.Choose("stelle", Stock.SecondPointName);
        checks.That("P1-K4", "Gerenderte Liste: Mit der Annahmestelle Rathaus steht Jonas Muster wieder da", Names(list).SequenceEqual(["Jonas Muster"]) && Count(list) == "1 von 6 Abholungen", Shown());

        await Search(list, "");
        await list.Choose("sort", "Name A–Z");
        var both = Names(list);
        await list.Choose("stelle", "Alle");
        var tourOnly = Names(list);
        await list.Choose("tour", "Alle");
        await list.Choose("stelle", Stock.SecondPointName);
        var pointOnly = Names(list);
        checks.That("P1-K4", "Gerenderte Liste: Tour Nord und Annahmestelle Rathaus zusammen zeigen weniger als jeder Filter allein",
            both.SequenceEqual(["Jonas Muster", "Nora Nachbar"]) && tourOnly.SequenceEqual(["Erika Beispiel", "Jonas Muster", "Lea Probe", "Nora Nachbar"]) && pointOnly.SequenceEqual(["Jonas Muster", "Karl Test", "Nora Nachbar"])
            && Count(list) == "3 von 6 Abholungen",
            $"beide=[{string.Join(", ", both)}] Tour=[{string.Join(", ", tourOnly)}] Annahmestelle=[{string.Join(", ", pointOnly)}] {Count(list)}");

        await list.Choose("stelle", "Alle");
        await list.Choose("tour", Stock.NordName);
        await list.Choose("sort", "Straße und Hausnummer");
        var addresses = list.Tree().All(n => n.Name == "td" && n.Attr("data-label") == "Adresse").Select(td => td.Children.First().Text().Trim()).ToList();
        checks.That("P1-K4", "Gerenderte Liste: „Straße und Hausnummer“ ordnet die Hausnummern einer Straße als Zahl: Ahornweg 3, 7b, 12, danach die Eichenstraße",
            Names(list).SequenceEqual(["Lea Probe", "Erika Beispiel", "Nora Nachbar", "Jonas Muster"]) && addresses.SequenceEqual(["Ahornweg 3", "Ahornweg 7b", "Ahornweg 12", "Eichenstraße 12"]),
            $"{Shown()} [{string.Join(", ", addresses)}]");
        checks.That("P1-K4", "Kombinierte Auswahl: Keine Renderfehler", list.Errors.Count == 0, list.ErrorText);
    }

    /// <summary>Fällt die korrigierte Abholung aus den Suchtreffern, bleibt der Tastaturfokus an einer erreichbaren Stelle der Liste.</summary>
    public static async Task EditedRowLeavesSearch(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);
        var karlId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Karl Test").Select(r => r.Id).SingleAsync());
        var total = await Store.PickupCount(services);

        await Search(session, "Karl");
        var found = Names(session);
        await session.ClickWithoutWaiting(session.Tree().ById($"edit-{karlId}")!);
        await session.WaitFor(() => session.DialogOpen<EditRegistration>(), "Bearbeitungsdialog öffnet sich");
        // Die Korrektur im bestehenden Dialog ändert das einzige Merkmal, das zur Suche passt.
        await session.ChangeInDialog<EditRegistration>("Customer", "Carl Test");
        await session.SubmitRadzenDialog<EditRegistration>("Speichern");

        var stored = await Store.Query(services, db => db.Registrations.Where(r => r.Id == karlId).Select(r => r.Customer).SingleAsync());
        var title = session.Tree().ById("page-title");
        checks.That("P1-K8", "Fällt die bearbeitete Abholung aus den Suchtreffern, geht der Fokus nach dem Dialog auf die Überschrift der Liste",
            found.SequenceEqual(["Karl Test"]) && stored == "Carl Test" && !session.DialogOpen<EditRegistration>() && session.Tree().ById($"edit-{karlId}") is null
            && session.Js.LastFocus == "page-title" && title?.Name == "h1" && title.Attr("tabindex") == "-1",
            $"gefunden=[{string.Join(", ", found)}], gespeichert={stored}, Fokus={session.Js.LastFocus}");
        checks.That("P1-K4", "Nach der Korrektur bleibt die Suche stehen und zeigt den Leerzustand mit „Suche zurücksetzen“",
            session.Value("q") == "Karl" && Count(session) == $"0 von {total} Abholungen" && session.Tree().All(n => n.HasClass("ctm-empty")).Single().All(n => n.Name == "button" && n.Text().Trim() == "Suche zurücksetzen").Count() == 1
            && session.Errors.Count == 0, $"q='{session.Value("q")}' {Count(session)} {session.ErrorText}");
    }

    /// <summary>
    /// Löschen direkt aus der frisch geöffneten Liste: Die Sitzung hat zuvor weder einen Dialog geöffnet noch Straßen
    /// mit Änderungsverfolgung geladen. Die Rückmeldung muss zum Ergebnis passen.
    /// </summary>
    public static async Task DeleteFromFreshList(IServiceProvider services, Checks checks)
    {
        var leaId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Lea Probe").Select(r => r.Id).SingleAsync());
        var before = await Store.PickupCount(services);

        await using var session = await OpenList(services);
        await session.ClickWithoutWaiting(session.Tree().ById($"delete-{leaId}")!);
        await session.WaitFor(() => session.OpenedDialogs.Count == 1, "Rückfrage öffnet sich");
        await session.ClickWithoutWaiting(session.Tree().All(n => n.IsButton("Löschen")).Single());
        await session.WaitFor(() => session.ClosedResults.Count == 1 && !Names(session).Contains("Lea Probe"), "Rückfrage schließt nach Bestätigen");

        var stillStored = await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == leaId));
        checks.That("P1-K4", "Löschen aus der frisch geöffneten Liste, ohne vorherigen Dialog: Die Abholung ist gelöscht, Liste und Trefferzahl sind aktuell",
            session.OpenedDialogs.SequenceEqual(["Abholung löschen"]) && !stillStored && await Store.PickupCount(services) == before - 1
            && Names(session).SequenceEqual(["Erika Beispiel", "Karl Test"]) && Count(session) == "2 Abholungen",
            $"gespeichert={stillStored}, Abholungen={await Store.PickupCount(services)} [{string.Join(", ", Names(session))}] {Count(session)}");
        checks.That("P1-K4", "Löschen aus der frisch geöffneten Liste: Nach der erfolgreichen Löschung steht keine Fehlermeldung in der Statusausgabe",
            session.StatusLines().Count == 0 && session.Tree().ById("status")!.All(n => n.HasClass("ctm-flash")).Count() == 0 && session.Errors.Count == 0,
            $"[{string.Join(" | ", session.StatusLines())}] {session.ErrorText}");
        checks.That("P1-K8", "Nach dem Löschen geht der Fokus auf die Überschrift der Liste", session.Js.LastFocus == "page-title", session.Js.LastFocus);

        // Der Dienst allein, in einem Datenkontext, der nur diese Abholung kennt: Er liefert die gelöschte Abholung samt Straße und Annahmestelle.
        var karlId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Karl Test").Select(r => r.Id).SingleAsync());
        Registration? deleted = null;
        string? failure = null;
        await using (var scope = services.CreateAsyncScope())
        {
            try
            {
                deleted = await scope.ServiceProvider.GetRequiredService<ApplicationDbService>().DeleteRegistration(karlId);
            }
            catch (Exception ex)
            {
                failure = $"{ex.GetType().Name}: {ex.Message}";
            }
        }
        checks.That("P1-K4", "Der bestehende Löschdienst liefert in einem frischen Datenkontext die gelöschte Abholung mit Straße und Annahmestelle, ohne Ausnahme",
            failure is null && deleted is { Customer: "Karl Test", RegistrationPointName: Stock.PointName } && deleted.Street == "Birkenallee 1-30 | Musterstadt"
            && !await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == karlId)),
            failure ?? $"{deleted?.Customer} | {deleted?.Street} | {deleted?.RegistrationPointName}");
    }

    /// <summary>Auch die ID in der Adresse ist Eingabe.</summary>
    public static async Task SavedIdIsInput(IServiceProvider services, Checks checks)
    {
        foreach (var address in new[] { "registrations?saved=gibt-es-nicht", "registrations?saved=", "registrations?saved=%27%20or%201%20eq%201&text=Abholung%20gespeichert" })
        {
            await using var session = await OpenList(services, address);
            checks.That("P1-K4", $"Aufruf der Liste mit unbekannter ID ({address}) zeigt keine Statusmeldung, keine Markierung und keinen Fehler",
                session.StatusLines().Count == 0 && session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).Count() == 0 && Names(session).Count == 3 && session.Errors.Count == 0,
                $"[{string.Join(" | ", session.StatusLines())}] {session.ErrorText}");
        }
    }
}

/// <summary>Gemeinsamer Rahmen: P1-K1 und die Bedienregeln aus P1-K8.</summary>
static class Frame
{
    private static List<(string Label, string Path)> Links(UiSession session, Node container, Func<Node, bool> filter) =>
        container.All(n => n.Name == "a" && filter(n)).Select(a => (Regex.Replace(a.Text(), @"\s+", " ").Trim(), session.PathOf(a)!)).ToList();

    private static Node Nav(UiSession session, string label) => session.Tree().All(n => n.Name == "nav" && n.Attr("aria-label") == label).Single();

    private static string? Current(UiSession session, string navLabel) =>
        Nav(session, navLabel).All(n => n.Name == "a" && n.Attr("aria-current") == "page").Select(a => a.Text().Trim()).SingleOrDefault();

    public static async Task Menus(IServiceProvider services, Checks checks)
    {
        // Nicht angemeldet, auf der Abholungsliste.
        await using var session = await UiSession.Start<Registrations>(services, "registrations");
        var side = Nav(session, "Hauptmenü");
        var groups = side.All(n => n.HasClass("ctm-nav-group")).Select(g => (Title: g.All(n => n.HasClass("ctm-nav-title")).Single().Text().Trim(), Items: Links(session, g, _ => true))).ToList();
        checks.That("P1-K1", "Menü links: Gruppe „Arbeit“ mit Start, Abholungen, Sammlung, Zettelverteilung auf den heutigen Seiten",
            groups.Count == 2 && groups[0].Title == "Arbeit" && groups[0].Items.SequenceEqual([("Start", "/"), ("Abholungen", "/registrations"), ("Sammlung", "/collection-tours"), ("Zettelverteilung", "/distribution-tours")]),
            string.Join(" | ", groups.Select(g => $"{g.Title}: {string.Join(", ", g.Items)}")));
        checks.That("P1-K1", "Menü links: Gruppe „Stammdaten“ mit Straßen und Annahmestellen auf den heutigen Seiten",
            groups.Count == 2 && groups[1].Title == "Stammdaten" && groups[1].Items.SequenceEqual([("Straßen", "/streets"), ("Annahmestellen", "/registration-points")]),
            string.Join(" | ", groups.Select(g => $"{g.Title}: {string.Join(", ", g.Items)}")));
        var tabs = Links(session, Nav(session, "Hauptmenü unten"), _ => true);
        checks.That("P1-K1", "Menü unten am Smartphone: Start, Abholungen, Touren und Mehr",
            tabs.SequenceEqual([("Start", "/"), ("Abholungen", "/registrations"), ("Touren", "/collection-tours"), ("Mehr", "/more")]), string.Join(", ", tabs));
        checks.That("P1-K1", "Beide Navigationsbereiche sind beschriftet und der aktive Eintrag trägt aria-current",
            session.Tree().All(n => n.Name == "nav").All(n => !string.IsNullOrWhiteSpace(n.Attr("aria-label"))) && Current(session, "Hauptmenü") == "Abholungen" && Current(session, "Hauptmenü unten") == "Abholungen",
            $"links={Current(session, "Hauptmenü")}, unten={Current(session, "Hauptmenü unten")}");

        var frame = session.Tree().All(n => n.HasClass("ctm-shell")).Single();
        var cta = frame.All(n => n.Name == "a" && (n.HasClass("ctm-side-cta") || n.HasClass("ctm-top-cta"))).ToList();
        checks.That("P1-K1", "„Abholung erfassen“ steht im Rahmen jeder Seite, links im Menü und oben am Smartphone, und behält dort seinen Namen im Markup",
            cta.Count == 2 && cta.All(a => a.Text().Trim() == "Abholung erfassen" && session.PathOf(a) == "/registration/add") && cta.Single(a => a.HasClass("ctm-top-cta")).All(n => n.HasClass("ctm-cta-text")).Single().Text() == "Abholung erfassen",
            string.Join(" | ", cta.Select(a => $"{a.Text().Trim()} -> {a.Attr("href")}")));
        checks.That("P1-K1", "Nicht angemeldet: Profil, Benutzer, Rollen und Abmelden erscheinen nicht",
            session.Tree().ById("account-menu") is null && !frame.All(n => n.HasClass("ctm-topbar")).Single().Text().Contains("Abmelden"), "Konto-Menü sichtbar");
        checks.That("P1-K1", "Der Dialog-Host bleibt im Rahmen; der Schalter für die dunkle Darstellung ist entfallen",
            session.Tree().All(n => n.Component is RadzenDialog).Count() == 1 && session.Tree().All(n => n.Component is RadzenAppearanceToggle).Count() == 0, "Dialog-Host fehlt oder Schalter vorhanden");
        var status = session.Tree().ById("status");
        checks.That("P1-K8", "Die Statusausgabe des Rahmens hat die Statusrolle und steht vor dem Seiteninhalt",
            status?.Attr("role") == "status" && status.Attr("aria-live") == "polite" && frame.All(n => n.Name == "main").Single().Children.First(c => c.Name != "#text").Attr("id") == "status", $"role={status?.Attr("role")}");
        checks.That("P1-K1", "Menüs: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task Account(IServiceProvider services, Checks checks)
    {
        // Angemeldet, auf „Mehr“.
        await using var session = await UiSession.Start<More>(services, "more", signedIn: true);
        var toggle = session.Tree().ById("account-toggle");
        var menu = session.Tree().ById("account-menu");
        checks.That("P1-K1", "Angemeldet: Konto oben mit Profil, Benutzer, Rollen und Abmelden auf den heutigen Seiten",
            toggle?.Attr("aria-expanded") == "false" && toggle.Attr("aria-controls") == "account-menu" && toggle.Attr("aria-label") == "Konto Anonymous" && menu is not null && menu.Attributes.ContainsKey("hidden")
            && Links(session, menu, _ => true).SequenceEqual([("Profil", "/profile"), ("Benutzer", "/application-users"), ("Rollen", "/application-roles")])
            && menu.All(n => n.Name == "button").Single().Text().Trim() == "Abmelden", menu?.Text() ?? "kein Konto-Menü");

        await session.Click(toggle!);
        var opened = session.Tree().ById("account-toggle")?.Attr("aria-expanded") == "true" && !session.Tree().ById("account-menu")!.Attributes.ContainsKey("hidden");
        await session.Dispatch(session.Tree().All(n => n.HasClass("ctm-account")).Single(), "onkeydown", new KeyboardEventArgs { Key = "Escape" });
        checks.That("P1-K8", "Das Konto-Menü meldet seinen Zustand über aria-expanded, schließt mit Esc und gibt den Fokus zurück",
            opened && session.Tree().ById("account-toggle")?.Attr("aria-expanded") == "false" && session.Tree().ById("account-menu")!.Attributes.ContainsKey("hidden") && session.Js.LastFocus == "account-toggle",
            $"geöffnet={opened}, Fokus={session.Js.LastFocus}");

        var page = session.PageNode<More>();
        var sections = page.All(n => n.Name == "section").Select(s => (Title: s.All(n => n.Name == "h2").Single().Text().Trim(), Items: Links(session, s, _ => true))).ToList();
        checks.That("P1-K1", "„Mehr“ ist eine eigene Seite mit Zettelverteilung, Straßen, Annahmestellen, Profil, Benutzern, Rollen und Abmelden",
            sections.Count == 2 && sections[0].Title == "Touren und Stammdaten" && sections[0].Items.SequenceEqual([("Zettelverteilung", "/distribution-tours"), ("Straßen", "/streets"), ("Annahmestellen", "/registration-points")])
            && sections[1].Title == "Konto" && sections[1].Items.SequenceEqual([("Profil und Passwort", "/profile"), ("Benutzer", "/application-users"), ("Rollen", "/application-roles")])
            && page.All(n => n.Name == "button" && n.Text().Trim() == "Abmelden").Count() == 1 && Current(session, "Hauptmenü unten") == "Mehr",
            string.Join(" | ", sections.Select(s => $"{s.Title}: {string.Join(", ", s.Items)}")));

        await session.Click(page.All(n => n.Name == "button" && n.Text().Trim() == "Abmelden").Single());
        await session.Click(session.Tree().ById("account-menu")!.All(n => n.Name == "button").Single());
        checks.That("P1-K1", "Abmelden nutzt in „Mehr“ und im Konto-Menü den vorhandenen Abmeldevorgang",
            session.Nav.Navigations.SequenceEqual([("http://localhost/Account/Logout", true), ("http://localhost/Account/Logout", true)]), string.Join(", ", session.Nav.Navigations));
        checks.That("P1-K1", "Konto und „Mehr“: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task SubPages(IServiceProvider services, Checks checks)
    {
        // Der Rahmen liest nur die Adresse; als Inhalt genügt hier die Seite „Mehr“.
        var cases = new (string Address, string? Side, string? Tab, string? Back)[]
        {
            ("", "Start", "Start", null),
            ("registration/add", "Abholungen", "Abholungen", "Alle Abholungen -> /registrations"),
            ("collection-tours", "Sammlung", "Touren", null),
            ("registration/edit", "Abholungen", "Abholungen", "Alle Abholungen -> /registrations"),
            ($"collection-tours/{Stock.NordId}/registrations", "Sammlung", "Touren", "Alle Touren -> /collection-tours"),
            ("collection-tour/add", "Sammlung", "Touren", "Alle Touren -> /collection-tours"),
            ("distribution-tours/zettel-west/streets", "Zettelverteilung", "Touren", "Alle Zetteltouren -> /distribution-tours"),
            ("distribution-tour/add", "Zettelverteilung", "Touren", "Alle Zetteltouren -> /distribution-tours"),
            ("streets", "Straßen", "Mehr", null),
            ("street/add", "Straßen", "Mehr", "Alle Straßen -> /streets"),
            ("registration-points", "Annahmestellen", "Mehr", null),
            ("registration-point/add", "Annahmestellen", "Mehr", "Alle Annahmestellen -> /registration-points"),
            ("profile", null, "Mehr", null),
            ("application-users", null, "Mehr", null),
            ("application-user/add", null, "Mehr", "Alle Benutzer -> /application-users"),
            ("application-roles", null, "Mehr", null),
            ("application-role/add", null, "Mehr", "Alle Rollen -> /application-roles"),
            ("more", null, "Mehr", null)
        };
        foreach (var (address, side, tab, back) in cases)
        {
            await using var session = await UiSession.Start<More>(services, address);
            var backLink = session.Tree().All(n => n.Name == "a" && n.HasClass("ctm-back")).Select(a => $"{a.Text().Trim()} -> {session.PathOf(a)}").SingleOrDefault();
            checks.That("P1-K1", $"Adresse „/{address}“: aktiv links {side ?? "nichts"}, unten {tab ?? "nichts"}, Rückweg {back ?? "keiner"}",
                Current(session, "Hauptmenü") == side && Current(session, "Hauptmenü unten") == tab && backLink == back && session.Errors.Count == 0,
                $"links={Current(session, "Hauptmenü")}, unten={Current(session, "Hauptmenü unten")}, Rückweg={backLink} {session.ErrorText}");
        }

        // Jede Unterseite der App, auch die heutigen Seiten zum Anlegen und Bearbeiten: Der Rückweg führt zu einer Übersicht, die es gibt.
        var routes = typeof(MainLayout).Assembly.GetTypes().SelectMany(t => t.GetCustomAttributes<RouteAttribute>()).Select(r => r.Template).ToList();
        var subPages = routes.Where(r => r.Trim('/').Split('/').Length >= 2).Order(StringComparer.Ordinal).ToList();
        var withoutBack = new List<string>();
        foreach (var route in subPages)
        {
            await using var session = await UiSession.Start<More>(services, Regex.Replace(route.TrimStart('/'), @"\{[^}]+\}", "x1"));
            var target = session.Tree().All(n => n.Name == "a" && n.HasClass("ctm-back")).Select(a => session.PathOf(a)).SingleOrDefault();
            if (target is null || !routes.Contains(target) || target.Trim('/').Contains('/') || session.Errors.Count > 0) withoutBack.Add($"{route} -> {target ?? "kein Rückweg"}");
        }
        checks.That("P1-K1", $"Alle {subPages.Count} Unterseiten der App zeigen im Rahmen den Rückweg zu ihrer Übersicht", withoutBack.Count == 0 && subPages.Count >= 14, string.Join(" | ", withoutBack));
    }

    public static async Task Accessibility(IServiceProvider services, Checks checks)
    {
        var used = new HashSet<string>();
        var unstyled = new List<string>();
        var tabIndexes = new List<string>();
        var textButtons = new List<string>();
        foreach (var open in new Func<Task<UiSession>>[]
                 {
                     () => UiSession.Start<AddRegistration>(services, "registration/add", signedIn: true),
                     () => UiSession.Start<Registrations>(services, "registrations", signedIn: true),
                     () => UiSession.Start<More>(services, "more", signedIn: true)
                 })
        {
            await using var session = await open();
            // Die Textschaltflächen erscheinen erst mit einer Fehlerliste und über einer gefilterten Liste mit Treffern.
            if (session.PageShown<AddRegistration>()) await session.Save(Pilot.Trigger.SaveButton);
            if (session.PageShown<Registrations>())
            {
                await session.Type("q", "Ahornweg");
                await session.Submit("ctm-searchbar");
            }
            CollectControls(session, used, unstyled, tabIndexes, textButtons);
        }

        checks.That("P1-K8", "Jede Schaltfläche des Rahmens und der neuen Seiten nutzt eine Klasse mit Mindesthöhe (Konto-Einträge über die Regel des Konto-Menüs)", unstyled.Count == 0 && used.Count >= 7, string.Join(" | ", unstyled));
        var small = Rules.ButtonClassesBelow44(used);
        checks.That("P1-K8", $"Alle {used.Count} verwendeten Schaltflächen-Klassen (z. B. „ctm-btn danger small“) sind mindestens 44 Pixel hoch", small.Count == 0 && used.Contains("ctm-btn danger small"), string.Join(" | ", small));
        checks.That("P1-K8", "Auch die Textschaltflächen der Fehlerliste und „Suche zurücksetzen“ über den Treffern sind mindestens 44 Pixel hoch",
            used.Contains("ctm-link-btn") && Rules.ButtonClassesBelow44(["ctm-link-btn"]).Count == 0 && textButtons.Contains("Suche zurücksetzen") && textButtons.Any(t => t.StartsWith("Straße: ")),
            $"{string.Join(" | ", Rules.ButtonClassesBelow44(["ctm-link-btn"]))} [{string.Join(" | ", textButtons)}]");
        checks.That("P1-K8", "Kein positives tabindex im Rahmen und auf den neuen Seiten", tabIndexes.Count == 0, string.Join(", ", tabIndexes));
    }

    /// <summary>
    /// Sammelt aus Rahmen und Seite: die Klassen aller Schaltflächen und Links in Knopfform, Schaltflächen ohne solche
    /// Klasse, positive tabindex-Werte und die Texte der Textschaltflächen.
    /// </summary>
    public static void CollectControls(UiSession session, HashSet<string> used, List<string> unstyled, List<string> tabIndexes, List<string> textButtons)
    {
        var frame = session.Tree().All(n => n.HasClass("ctm-shell")).Single();
        textButtons.AddRange(frame.All(n => n.Name == "button" && n.HasClass("ctm-link-btn")).Select(n => n.Text().Trim()));
        tabIndexes.AddRange(Markup.PositiveTabIndexes(frame));
        foreach (var control in frame.All(n => n.Name is "button" or "a"))
        {
            var classes = (control.Attr("class") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray();
            if (classes.Contains("ctm-btn") || classes.Contains("ctm-link-btn")) used.Add(string.Join(" ", classes));
            else if (control.Name == "button" && !frame.All(n => n.HasClass("ctm-menu")).Any(m => m.All(n => n == control).Any()))
                unstyled.Add($"<button class=\"{control.Attr("class")}\">{control.Text().Trim()}</button>");
        }
    }

    /// <summary>Zugriffsschutz und Themenwechsel: per Reflexion und Quelltext, weil der Test Router und App.razor nicht rendert.</summary>
    public static void ProtectedRoutesAndSources(Checks checks)
    {
        var pages = typeof(MainLayout).Assembly.GetTypes()
            .Select(t => (Type: t, Routes: t.GetCustomAttributes<RouteAttribute>().Select(r => r.Template).ToList()))
            .Where(p => p.Routes.Count > 0).ToList();
        var open = pages.Where(p => !p.Type.GetCustomAttributes<AuthorizeAttribute>().Any()).SelectMany(p => p.Routes).Order(StringComparer.Ordinal).ToList();
        checks.That("P1-K1", "Jede Seite mit Route außer QR-Einstieg, Anmeldung, Registrierung, „Passwort vergessen“ und /unauthorized trägt das Authorize-Attribut, auch „Mehr“",
            open.SequenceEqual(AccountExamples.OpenAddresses) && typeof(More).GetCustomAttributes<AuthorizeAttribute>().Any(), string.Join(", ", open));
        var routes = pages.SelectMany(p => p.Routes).ToHashSet();
        var targets = new[] { "/", "/registrations", "/registration/add", "/collection-tours", "/collection-tours/{collectionTourId}/registrations", "/distribution-tours", "/streets", "/registration-points", "/profile", "/application-users", "/application-roles", "/more" };
        checks.That("P1-K1", "Alle Ziele der Menüs sind bestehende Routen der App", targets.All(routes.Contains), string.Join(", ", targets.Where(t => !routes.Contains(t))));

        var components = Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "Components");
        var app = File.ReadAllText(Path.Combine(components, "App.razor"));
        var layout = File.ReadAllText(Path.Combine(components, "Layout", "MainLayout.razor"));
        var program = File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "Program.cs"));
        checks.That("P1-K1", "Routes.razor verwendet weiter AuthorizeRouteView", File.ReadAllText(Path.Combine(components, "Routes.razor")).Contains("<AuthorizeRouteView"), "AuthorizeRouteView fehlt");
        checks.That("P1-K1", "App.razor nutzt das helle Grundthema, liest das Themen-Cookie nicht mehr und bindet den Fokushelfer ein",
            app.Contains("Theme=\"standard\"") && !app.Contains("Cookie") && !app.Contains("ThemeService") && !app.Contains("dark") && app.Contains("js/registration-form.js"), "App.razor weicht ab");
        checks.That("P1-K1", "Der Rahmen bindet weder den Themen-Cookie-Dienst noch den Schalter für die dunkle Darstellung ein",
            !layout.Contains("CookieThemeService") && !layout.Contains("RadzenAppearanceToggle") && !program.Contains("CookieThemeService"), "MainLayout.razor oder Program.cs weicht ab");
        checks.That("P1-K2", "Der Sitzungsdienst für Statusausgabe und Sitzungsliste ist in Program.cs registriert; der Fokushelfer liegt unter wwwroot/js",
            program.Contains("AddScoped<WorkspaceSession>()") && File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "wwwroot", "js", "registration-form.js")).Contains("ctmForm"), "Registrierung oder Skript fehlt");
    }
}

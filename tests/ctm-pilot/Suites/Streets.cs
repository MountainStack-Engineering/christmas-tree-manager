/// <summary>
/// Issue #41 (Teil von P3): Straße über ihre ID öffnen und Zetteltour mit Zettelzahl speichern. Die Seite
/// EditStreet steht unter /street/edit/{Id}; die Straßenliste führt über „Bearbeiten“ dorthin. Jede Prüfung läuft
/// auf einer frischen SQLite-Datenbank mit dem Testbestand des Entwurfs, der auch Zettel West und Zettel Ost anlegt.
/// Kennungen I41-AC1 bis I41-AC4.
/// </summary>
static class StreetPageExamples
{
    public const string Package = "#41";
    public static readonly string[] Ids = ["I41-AC1", "I41-AC2", "I41-AC3", "I41-AC4"];

    private const string ListAddress = "http://localhost/streets";
    private const string Linden = "Lindenstraße";
    private static readonly string LindenAddress = $"street/edit/{Stock.Lindenstrasse}";

    public static async Task Run(Checks checks, TestMailbox mailbox)
    {
        var mailsBefore = mailbox.Messages.Count;
        foreach (var (test, name) in new (Func<IServiceProvider, Checks, Task> Test, string Name)[]
        {
            (ListLinkAndDirectCall, "Liste und direkter Aufruf, AC1"), (SaveTourAndCount, "Zetteltour und Zettelzahl speichern, AC2"),
            (CancelKeepsStock, "Abbrechen, AC2"), (LinkOfTourDetail, "Bearbeiten im Zetteltourdetail, AC2"),
            (FieldRules, "Feldregeln, AC3"), (UnknownId, "unbekannte ID, AC3"), (FailedSaves, "gescheitertes Speichern, AC3")
        })
        {
            await Store.Run(checks, $"Straße bearbeiten (#41): {name}", async (services, databaseWasNew) =>
            {
                var empty = await Store.Query(services, async db => await db.Streets.CountAsync() + await db.DistributionTours.CountAsync());
                await Stock.SeedApprovedStock(services);
                var tours = await Store.Query(services, db => db.DistributionTours.AsNoTracking().OrderBy(tour => tour.Id).Select(tour => tour.Name).ToListAsync());
                checks.That("I41-AC4", $"{name}: Frische SQLite-Datenbank; der Test legt Straßen und die Zetteltouren „Zettel Ost“ und „Zettel West“ selbst an",
                    databaseWasNew && empty == 0 && tours.SequenceEqual([Stock.OstName, Stock.WestName]), $"neu={databaseWasNew}, vorher={empty}, Touren={Shown(tours)}");
                await test(services, checks);
            });
        }

        await AccountLab.Run(checks, "Straße bearbeiten (#41): Aufruf über den Router der App, als Gast und angemeldet", lab => ThroughRouter(lab, checks));
        Sources(checks);
        checks.That("I41-AC4", "G5: Kein Ablauf der Straßenseite hat eine E-Mail ausgelöst; das Test-Postfach ist unverändert",
            mailbox.Messages.Count == mailsBefore, $"vorher={mailsBefore}, nachher={mailbox.Messages.Count}");
    }

    // ---- Hilfen ----

    private static Task<UiSession> List(IServiceProvider services) => UiSession.Start<Streets>(services, "streets", signedIn: true);

    private static Task<UiSession> Edit(IServiceProvider services, string id) =>
        UiSession.Start<EditStreet>(services, $"street/edit/{Uri.EscapeDataString(id)}", signedIn: true);

    private static string? Heading(UiSession session) => session.Tree().ById("page-title")?.Text().Trim();

    private static string Shown(IEnumerable<string?> values) => $"[{string.Join(", ", values)}]";

    private static List<Node> EditLinks(UiSession session) =>
        session.PageNode<Streets>().All(node => node.Name == "a" && node.Text().Trim() == "Bearbeiten").ToList();

    private static Node EditLink(UiSession session, string id) =>
        EditLinks(session).Single(link => link.Attr("href") == $"street/edit/{Uri.EscapeDataString(id)}");

    private static Task<Dictionary<string, StreetEntity>> Stored(IServiceProvider services) =>
        Store.Query(services, db => db.Streets.AsNoTracking().ToDictionaryAsync(street => street.Id));

    /// <summary>Alle gespeicherten Angaben einer Straße, auch Audit-Felder.</summary>
    private static string Full(StreetEntity street) =>
        $"{Core(street)} | Zettel {street.DistributionTourId ?? "-"}:{street.DistributionTourFormCount} | {street.CreatedBy} {street.CreatedAt:O} | {street.UpdatedBy} {street.UpdatedAt:O}";

    /// <summary>Die Fachfelder außer Zetteltour und Zettelzahl.</summary>
    private static string Core(StreetEntity street) =>
        $"{street.Id}: {street.Name}, {street.ZipCode} {street.City}-{street.District}, {street.LowestHouseNumber}-{street.HighestHouseNumber}, Sammlung {street.CollectionTourId ?? "-"}:{street.CollectionTourOrderNumber}";

    /// <summary>Alle Straßen außer den genannten sind Zeichen für Zeichen unverändert.</summary>
    private static bool OthersUnchanged(Dictionary<string, StreetEntity> before, Dictionary<string, StreetEntity> after, params string[] except) =>
        before.Keys.Order(StringComparer.Ordinal).SequenceEqual(after.Keys.Order(StringComparer.Ordinal))
        && before.Where(pair => !except.Contains(pair.Key)).All(pair => Full(pair.Value) == Full(after[pair.Key]));

    /// <summary>Die Angaben, die das Formular gerade zeigt, in der Reihenfolge der Seite.</summary>
    private static string FormShows(UiSession session) =>
        $"{session.Value("Name")}, {session.Value("ZipCode")} {session.Value("City")}-{session.Value("District")}, {session.Value("LowestHouseNumber")}-{session.Value("HighestHouseNumber")}, "
        + $"Sammeltour {session.ChosenText("CollectionTourId")} Position {session.Value("CollectionTourOrderNumber")}, Zetteltour {session.ChosenText("DistributionTourId")} Zettel {session.Value("DistributionTourFormCount")}";

    private const string LindenShown = "Lindenstraße, 99999 Musterstadt-Mitte, 1-50, Sammeltour Keine Position 0, Zetteltour Keine Zettel 0";

    private static Task AddStreet(IServiceProvider services, string id, string name, string district) => Store.Query(services, async db =>
    {
        db.Streets.Add(new StreetEntity { Id = id, Name = name, ZipCode = "99999", City = Stock.City, District = district, LowestHouseNumber = 1, HighestHouseNumber = 9 });
        return await db.SaveChangesAsync();
    });

    // ---- AC1: Liste, Link, direkter Aufruf und Neuladen ----

    private static async Task ListLinkAndDirectCall(IServiceProvider services, Checks checks)
    {
        // Eine ID mit Leerzeichen und Umlaut zeigt, dass die ID kodiert in der Adresse steht und unverändert ankommt.
        const string specialId = "p41 straße ä";
        await AddStreet(services, specialId, "Ulmenweg", "Süd");
        var stored = await Stored(services);

        await using var session = await List(services);
        var links = EditLinks(session);
        var expected = stored.Values.Select(street => $"{street.Name} ({street.District}) bearbeiten -> street/edit/{Uri.EscapeDataString(street.Id)}").Order(StringComparer.Ordinal).ToList();
        var shown = links.Select(link => $"{link.Attr("aria-label")} -> {link.Attr("href")}").Order(StringComparer.Ordinal).ToList();
        checks.That("I41-AC1", "Jede Zeile der Straßenliste hat den sichtbaren Link „Bearbeiten“; sein zugänglicher Name nennt Straßenname und Ortsteil, sein Ziel ist /street/edit/ mit der kodierten ID",
            links.Count == stored.Count && shown.SequenceEqual(expected) && EditLink(session, specialId).Attr("href") == "street/edit/p41%20stra%C3%9Fe%20%C3%A4", Shown(shown));
        var grid = session.PageNode<Streets>().All(node => node.Component is RadzenDataGrid<Street>).Single().Component as RadzenDataGrid<Street>;
        checks.That("I41-AC1", "Der Link ist ein Link mit Ziel in Knopfform (ctm-btn) ohne tabindex und damit per Tastatur erreichbar; die Liste braucht keinen Doppelklick mehr",
            links.All(link => link.HasClass("ctm-btn") && link.Attr("tabindex") is null && link.Attr("href") is { Length: > 0 }) && grid is { RowDoubleClick.HasDelegate: false }
            && session.PageNode<Streets>().All(node => node.Events.ContainsKey("ondblclick")).Count() == 0, $"Doppelklick am Gitter={grid?.RowDoubleClick.HasDelegate}");

        await session.Follow<EditStreet>(EditLink(session, Stock.Lindenstrasse));
        var back = session.Tree().All(node => node.Name == "a" && node.HasClass("ctm-back")).Select(link => $"{link.Text().Trim()} -> {session.PathOf(link)}").SingleOrDefault();
        checks.That("I41-AC1", "„Bearbeiten“ der Lindenstraße öffnet ihre eigene Seite „Lindenstraße bearbeiten“ mit ihrer ID in der Adresse und ihren gespeicherten Angaben; kein Dialog",
            session.Nav.Uri == $"http://localhost/{LindenAddress}" && session.PageShown<EditStreet>() && Heading(session) == $"{Linden} bearbeiten" && FormShows(session) == LindenShown
            && session.OpenedDialogs.Count == 0 && back == "Alle Straßen -> /streets" && session.Errors.Count == 0,
            $"{session.Nav.Uri} | {Heading(session)} | {FormShows(session)} | Rückweg={back} {session.ErrorText}");

        // Direkter Aufruf in einer neuen Sitzung: nur die Adresse, keine Parameter eines Dialogs.
        await using var direct = await UiSession.Start<EditStreet>(services, LindenAddress, signedIn: true);
        checks.That("I41-AC1", "Direkter Aufruf von /street/edit/ex-st-lindenstrasse in einer neuen Sitzung zeigt dieselbe Straße mit denselben Angaben, ohne Dialog",
            Heading(direct) == $"{Linden} bearbeiten" && FormShows(direct) == FormShows(session) && direct.OpenedDialogs.Count == 0 && direct.Nav.Navigations.Count == 0 && direct.Errors.Count == 0,
            $"{Heading(direct)} | {FormShows(direct)} {direct.ErrorText}");

        // Neuladen: dieselbe Adresse noch einmal, nachdem im Formular etwas geändert, aber nicht gespeichert wurde.
        await direct.Type("DistributionTourFormCount", "77");
        await using var reloaded = await UiSession.Start<EditStreet>(services, new Uri(direct.Nav.Uri).PathAndQuery.TrimStart('/'), signedIn: true);
        checks.That("I41-AC1", "Neuladen derselben Adresse zeigt wieder die gespeicherte Lindenstraße; nicht gespeicherte Eingaben und Dialogzustand gehen nicht mit",
            Heading(reloaded) == $"{Linden} bearbeiten" && FormShows(reloaded) == LindenShown && reloaded.OpenedDialogs.Count == 0 && reloaded.Errors.Count == 0, FormShows(reloaded));

        await using var special = await List(services);
        await special.Follow<EditStreet>(EditLink(special, specialId));
        checks.That("I41-AC1", "Eine ID mit Leerzeichen und Umlaut kommt über den Link unverändert auf der Seite an: „Ulmenweg bearbeiten“",
            new Uri(special.Nav.Uri).AbsolutePath == "/street/edit/p41%20stra%C3%9Fe%20%C3%A4" && Heading(special) == "Ulmenweg bearbeiten" && special.Value("District") == "Süd" && special.Errors.Count == 0,
            $"{special.Nav.Uri} | {Heading(special)} {special.ErrorText}");
        checks.That("I41-AC1", "Liste und Seiten: Keine Renderfehler, nichts gespeichert",
            session.Errors.Count == 0 && OthersUnchanged(stored, await Stored(services)), session.ErrorText);
    }

    // ---- AC2: Anzeige, Speichern in einem Vorgang, Abbrechen, Dialog ----

    private static async Task SaveTourAndCount(IServiceProvider services, Checks checks)
    {
        var before = await Stored(services);
        await using var session = await Edit(services, Stock.Lindenstrasse);
        var page = session.PageNode<EditStreet>();
        string[] labels = ["Name", "ZipCode", "City", "District", "LowestHouseNumber", "HighestHouseNumber", "CollectionTourId", "CollectionTourOrderNumber", "DistributionTourId", "DistributionTourFormCount"];
        var labelTexts = labels.Select(field => session.LabelOf($"f-{field}")).ToList();
        checks.That("I41-AC2", "Die Seite beschriftet jedes Feld mit verknüpfter Beschriftung: Straßenname, Postleitzahl, Ort, Ortsteil, Hausnummer von und bis, Sammeltour, Position auf der Tour, Zetteltour, Anzahl Zettel",
            labelTexts.SequenceEqual(["Straßenname", "Postleitzahl", "Ort", "Ortsteil", "Hausnummer von", "Hausnummer bis", "Sammeltour", "Position auf der Tour", "Zetteltour", "Anzahl Zettel"])
            && Markup.FieldsWithoutLabel(page).Count == 0, Shown(labelTexts));
        checks.That("I41-AC2", "Die Seite zeigt die gespeicherte Lindenstraße: Adresse, Hausnummern, Sammeltour „Keine“ mit Position 0, Zetteltour „Keine“ mit 0 Zetteln",
            Heading(session) == $"{Linden} bearbeiten" && FormShows(session) == LindenShown, FormShows(session));
        var offered = session.Field("DistributionTourId").All(node => node.Name == "option").Select(option => $"{option.Text().Trim()}={option.Attr("value")}").ToList();
        var collection = session.Field("CollectionTourId").All(node => node.Name == "option").Select(option => $"{option.Text().Trim()}={option.Attr("value")}").ToList();
        checks.That("I41-AC2", "Zur Wahl stehen die vorhandenen Touren: Zetteltour „Keine“, Zettel Ost, Zettel West; Sammeltour „Keine“, Tour Nord, Tour Süd",
            offered.SequenceEqual(["Keine=", $"{Stock.OstName}={Stock.OstId}", $"{Stock.WestName}={Stock.WestId}"])
            && collection.SequenceEqual(["Keine=", $"{Stock.NordName}={Stock.NordId}", $"{Stock.SuedName}={Stock.SuedId}"]), $"{Shown(offered)} {Shown(collection)}");
        var buttons = page.All(node => node.Name is "button" or "a").Select(node => $"<{node.Name} class=\"{node.Attr("class")}\">{node.Text().Trim()}").ToList();
        var actions = page.All(node => node.HasClass("ctm-form-actions")).SingleOrDefault();
        checks.That("I41-AC2", "P3-Muster: „Speichern“ und „Abbrechen“ zur Liste stehen in der klebenden Aktionsleiste; jede Schaltfläche und jeder Link nutzt ctm-btn; kein positives tabindex",
            actions is not null && actions.HasClass("sticky") && actions.All(node => node.Name == "button" && node.Attr("type") == "submit" && node.Text().Trim() == "Speichern").Count() == 1
            && actions.All(node => node.Name == "a" && node.Text().Trim() == "Abbrechen" && session.PathOf(node) == "/streets").Count() == 1
            && page.All(node => node.Name is "button" or "a").All(node => node.HasClass("ctm-btn")) && Markup.PositiveTabIndexes(session.Tree()).Count == 0, Shown(buttons));

        // Das Beispiel aus #41: Zettel Ost wählen, 20 eintragen, speichern. Zweimal abgesendet ergibt einen Vorgang.
        await session.Choose("DistributionTourId", Stock.OstName);
        await session.Type("DistributionTourFormCount", "20");
        await session.Save(Pilot.Trigger.SaveButton);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("I41-AC2", "„Speichern“ wechselt genau einmal zur Liste „/streets“, ohne Fehlermeldung",
            session.Nav.Navigations.SequenceEqual([(ListAddress, false)]) && session.Tree().ById("form-error") is null && session.VisibleErrors().Count == 0,
            Shown(session.Nav.Navigations.Select(navigation => navigation.Uri)));
        await session.Show<Streets>();
        checks.That("I41-AC2", "Die Statusausgabe der Liste meldet „Straße gespeichert: Lindenstraße.“",
            session.Tree().ById("status")?.Attr("role") == "status" && session.StatusLines().SequenceEqual([$"Straße gespeichert: {Linden}."]), Shown(session.StatusLines()));

        // Frischer Datenkontext: Zuordnung und Anzahl stehen gemeinsam, alles andere ist unverändert.
        var after = await Stored(services);
        var linden = after[Stock.Lindenstrasse];
        var old = before[Stock.Lindenstrasse];
        checks.That("I41-AC2", "Neu gelesen: Die Lindenstraße steht auf Zettel Ost mit 20 Zetteln",
            linden.DistributionTourId == Stock.OstId && linden.DistributionTourFormCount == 20, Full(linden));
        checks.That("I41-AC2", "Unveränderte Felder bleiben: Name, Adresse, Hausnummern, Sammeltour und Position der Lindenstraße wie vorher; Ersteller und Erstelldatum bleiben, das Änderungsdatum ist neu",
            Core(linden) == Core(old) && linden.CreatedBy == old.CreatedBy && linden.CreatedAt == old.CreatedAt && linden.UpdatedAt > old.UpdatedAt && linden.UpdatedBy.Length > 0,
            $"vorher {Full(old)} | nachher {Full(linden)}");
        checks.That("I41-AC2", "Der Kastanienweg und alle anderen Straßen sind unverändert; es entsteht keine neue Straße",
            OthersUnchanged(before, after, Stock.Lindenstrasse) && Full(after[Stock.Kastanienweg]) == Full(before[Stock.Kastanienweg]), Full(after[Stock.Kastanienweg]));

        await using var again = await Edit(services, Stock.Lindenstrasse);
        checks.That("I41-AC2", "Erneuter Aufruf der Seite zeigt „Zettel Ost“ und 20, die übrigen Angaben wie vorher",
            FormShows(again) == "Lindenstraße, 99999 Musterstadt-Mitte, 1-50, Sammeltour Keine Position 0, Zetteltour Zettel Ost Zettel 20", FormShows(again));
        await using var kastanie = await Edit(services, Stock.Kastanienweg);
        checks.That("I41-AC2", "Die Seite des Kastanienwegs zeigt weiter Tour Süd an Position 2 und Zettel Ost mit 30 Zetteln",
            FormShows(kastanie) == "Kastanienweg, 99999 Musterstadt-Süd, 1-20, Sammeltour Tour Süd Position 2, Zetteltour Zettel Ost Zettel 30", FormShows(kastanie));
        checks.That("I41-AC2", "Speichern: Keine Renderfehler, kein Dialog", session.Errors.Count == 0 && again.Errors.Count == 0 && session.OpenedDialogs.Count == 0, session.ErrorText + again.ErrorText);

        // Gespeicherte Angaben mit Leerzeichen am Rand bleiben Zeichen für Zeichen erhalten, wenn nur die Zetteltour geändert wird.
        const string paddedId = "p41-leerzeichen";
        await Store.Query(services, async db =>
        {
            db.Streets.Add(new StreetEntity { Id = paddedId, Name = " Birkenweg ", ZipCode = "99999 ", City = $" {Stock.City}", District = "Mitte ", LowestHouseNumber = 1, HighestHouseNumber = 9 });
            return await db.SaveChangesAsync();
        });
        var paddedBefore = await Stored(services);
        await using var padded = await Edit(services, paddedId);
        await padded.Choose("DistributionTourId", Stock.WestName);
        await padded.Type("DistributionTourFormCount", "5");
        await padded.Save(Pilot.Trigger.SaveButton);
        var paddedAfter = await Stored(services);
        var birke = paddedAfter[paddedId];
        checks.That("I41-AC2", "Nur Zetteltour und Zettelzahl geändert: Straßenname, Postleitzahl, Ort und Ortsteil mit Leerzeichen am Rand stehen neu gelesen unverändert in SQLite",
            birke.DistributionTourId == Stock.WestId && birke.DistributionTourFormCount == 5 && Core(birke) == Core(paddedBefore[paddedId])
            && OthersUnchanged(paddedBefore, paddedAfter, paddedId) && padded.Errors.Count == 0,
            $"vorher „{Core(paddedBefore[paddedId])}“ | nachher „{Full(birke)}“ {padded.ErrorText}");
    }

    private static async Task CancelKeepsStock(IServiceProvider services, Checks checks)
    {
        var before = await Stored(services);
        await using var session = await List(services);
        await session.Follow<EditStreet>(EditLink(session, Stock.Kastanienweg));
        await session.Type("Name", "Kastanienallee");
        await session.Choose("CollectionTourId", Stock.NordName);
        await session.Choose("DistributionTourId", Stock.WestName);
        await session.Type("DistributionTourFormCount", "99");
        var cancel = session.PageNode<EditStreet>().All(node => node.Name == "a" && node.Text().Trim() == "Abbrechen").Single();
        await session.Follow<Streets>(cancel);

        checks.That("I41-AC2", "„Abbrechen“ führt ohne Speichern zur Liste; keine Meldung in der Statusausgabe",
            session.Nav.Uri == ListAddress && session.PageShown<Streets>() && session.StatusLines().Count == 0 && session.Errors.Count == 0, $"{session.Nav.Uri} {Shown(session.StatusLines())}");
        checks.That("I41-AC2", "Nach „Abbrechen“ ist der Bestand unverändert: Name, Touren und Zettelzahl des Kastanienwegs wie vorher, alle anderen Straßen ebenso",
            OthersUnchanged(before, await Stored(services)), Full((await Stored(services))[Stock.Kastanienweg]));
        await using var again = await Edit(services, Stock.Kastanienweg);
        checks.That("I41-AC2", "Neu geöffnet zeigt die Seite den Ausgangsstand des Kastanienwegs",
            FormShows(again) == "Kastanienweg, 99999 Musterstadt-Süd, 1-20, Sammeltour Tour Süd Position 2, Zetteltour Zettel Ost Zettel 30", FormShows(again));
    }

    /// <summary>Seit #19 öffnet „Bearbeiten“ in der Zeile des Zetteltourdetails dieselbe Seite über die ID der Straße; der Doppelklick-Dialog ist entfallen.</summary>
    private static async Task LinkOfTourDetail(IServiceProvider services, Checks checks)
    {
        var before = await Stored(services);
        await using var session = await UiSession.Start<StreetsForDistributionTour>(services, $"distribution-tours/{Stock.OstId}/streets", signedIn: true);
        var detail = session.PageNode<StreetsForDistributionTour>();
        var link = detail.All(node => node.Name == "a" && node.Text().Trim() == "Bearbeiten" && node.Attr("aria-label") == "Kastanienweg bearbeiten").SingleOrDefault();
        checks.That("I41-AC2", "Im Zetteltourdetail führt „Bearbeiten“ in der Zeile des Kastanienwegs auf /street/edit/ mit seiner ID; kein Doppelklick öffnet mehr einen Dialog",
            link is not null && session.PathOf(link) == $"/street/edit/{Stock.Kastanienweg}" && detail.All(node => node.Events.ContainsKey("ondblclick")).Count() == 0,
            link is null ? "kein Link" : session.PathOf(link)!);
        if (link is null) return;

        await session.Follow<EditStreet>(link);
        checks.That("I41-AC2", "Der Link öffnet die Seite „Kastanienweg bearbeiten“ mit den gespeicherten Angaben, ohne Dialog",
            session.PageShown<EditStreet>() && Heading(session) == "Kastanienweg bearbeiten" && session.OpenedDialogs.Count == 0
            && FormShows(session) == "Kastanienweg, 99999 Musterstadt-Süd, 1-20, Sammeltour Tour Süd Position 2, Zetteltour Zettel Ost Zettel 30", FormShows(session));
        session.Nav.Navigations.Clear();
        await session.Type("DistributionTourFormCount", "31");
        await session.Save(Pilot.Trigger.SaveButton);
        var after = await Stored(services);
        checks.That("I41-AC2", "„Speichern“ auf der Seite speichert 31 Zettel für den Kastanienweg und führt zur Straßenliste; die übrigen Straßen bleiben unverändert",
            after[Stock.Kastanienweg].DistributionTourFormCount == 31 && after[Stock.Kastanienweg].DistributionTourId == Stock.OstId && Core(after[Stock.Kastanienweg]) == Core(before[Stock.Kastanienweg])
            && OthersUnchanged(before, after, Stock.Kastanienweg) && session.Nav.Navigations.SequenceEqual([(ListAddress, false)]) && session.Errors.Count == 0,
            $"{Full(after[Stock.Kastanienweg])} {session.ErrorText}");
    }

    // ---- AC3: Validierung, unbekannte IDs, Speicherfehler ----

    private static async Task FieldRules(IServiceProvider services, Checks checks)
    {
        var before = await Stored(services);
        await using var session = await Edit(services, Stock.Lindenstrasse);
        foreach (var field in new[] { "Name", "ZipCode", "City", "District", "LowestHouseNumber", "HighestHouseNumber" })
            await session.Type(field, "  ");
        await session.Type("CollectionTourOrderNumber", "zwei");
        await session.Type("DistributionTourFormCount", "-1");
        await session.Save(Pilot.Trigger.SaveButton);

        (string Field, string Message)[] expected =
        [
            ("Name", "Bitte Straßennamen angeben."), ("ZipCode", "Bitte Postleitzahl angeben."), ("City", "Bitte Ort angeben."), ("District", "Bitte Ortsteil angeben."),
            ("LowestHouseNumber", "Bitte die erste Hausnummer angeben."), ("HighestHouseNumber", "Bitte die letzte Hausnummer angeben."),
            ("CollectionTourOrderNumber", "Bitte eine ganze Zahl angeben."), ("DistributionTourFormCount", "Bitte eine ganze Zahl angeben.")
        ];
        var shown = expected.Select(item => $"{item.Field}: {session.ErrorAt(item.Field) ?? "keine"}").ToList();
        checks.That("I41-AC3", "Wie bisher sind Straßenname, Postleitzahl, Ort, Ortsteil und beide Hausnummern Pflicht, Position und Zettelzahl ganze Zahlen ab 0; die Meldungen stehen deutsch am Feld, auch bei Eingaben nur aus Leerzeichen",
            expected.All(item => session.ErrorAt(item.Field) == item.Message), Shown(shown));
        bool Flagged(string field) => session.Field(field).Attr("aria-invalid") == "true" && (session.Field(field).Attr("aria-describedby") ?? string.Empty).Split(' ').Contains($"f-{field}-err")
            && session.Tree().ById($"f-{field}-err")?.Attr("role") == "alert";
        var summary = session.Tree().ById("err-summary");
        checks.That("I41-AC3", "Jedes fehlerhafte Feld ist als ungültig markiert und mit seiner Meldung verknüpft; die Fehlerliste ist ein Alarm, der Fokus geht in den Straßennamen",
            expected.All(item => Flagged(item.Field)) && summary?.Attr("role") == "alert" && summary.All(node => node.Name == "button").Count() == expected.Length
            && session.Js.LastFocus == "f-Name" && session.Field("DistributionTourId").Attr("aria-invalid") is null, $"{summary?.Text()} Fokus={session.Js.LastFocus}");
        checks.That("I41-AC3", "Bei ungültigen Eingaben bleibt die Seite stehen und speichert nichts; die Eingaben bleiben stehen",
            session.Nav.Navigations.Count == 0 && session.PageShown<EditStreet>() && session.Value("CollectionTourOrderNumber") == "zwei" && OthersUnchanged(before, await Stored(services)),
            Shown(session.Nav.Navigations.Select(navigation => navigation.Uri)));

        // Eine Zahl über dem Wertebereich ist keine gültige Zettelzahl.
        await session.Type("Name", Linden);
        await session.Type("ZipCode", "99999");
        await session.Type("City", Stock.City);
        await session.Type("District", "Mitte");
        await session.Type("LowestHouseNumber", "1");
        await session.Type("HighestHouseNumber", "50");
        await session.Type("CollectionTourOrderNumber", "0");
        await session.Type("DistributionTourFormCount", "4294967296");
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("I41-AC3", "Eine Zettelzahl über dem Wertebereich gilt als ungültig: nur diese Meldung, nichts gespeichert",
            session.VisibleErrors().SequenceEqual(["Bitte eine ganze Zahl angeben."]) && session.ErrorAt("DistributionTourFormCount") is not null && session.Nav.Navigations.Count == 0
            && OthersUnchanged(before, await Stored(services)), Shown(session.VisibleErrors()));

        // Touren sind frei: Der Kastanienweg verliert beide Touren, leere Position und Zettelzahl gelten als 0.
        await using var kastanie = await Edit(services, Stock.Kastanienweg);
        await kastanie.Choose("CollectionTourId", "Keine");
        await kastanie.Choose("DistributionTourId", "Keine");
        await kastanie.Type("CollectionTourOrderNumber", "");
        await kastanie.Type("DistributionTourFormCount", "");
        await kastanie.Save(Pilot.Trigger.SaveButton);
        var after = await Stored(services);
        var saved = after[Stock.Kastanienweg];
        checks.That("I41-AC3", "Sammeltour und Zetteltour bleiben freiwillig: „Keine“ mit leerer Position und Zettelzahl speichert ohne Tour mit 0, die übrigen Straßen bleiben",
            kastanie.Nav.Navigations.SequenceEqual([(ListAddress, false)]) && saved is { CollectionTourId: null, DistributionTourId: null, CollectionTourOrderNumber: 0, DistributionTourFormCount: 0, Name: "Kastanienweg", District: "Süd" }
            && OthersUnchanged(before, after, Stock.Kastanienweg), Full(saved));
        checks.That("I41-AC3", "Feldregeln: Keine Renderfehler", session.Errors.Count == 0 && kastanie.Errors.Count == 0, session.ErrorText + kastanie.ErrorText);
    }

    private static async Task UnknownId(IServiceProvider services, Checks checks)
    {
        var before = await Stored(services);
        foreach (var address in new[] { "street/edit/gibt-es-nicht", "street/edit", "street/edit/%20" })
        {
            await using var session = await UiSession.Start<EditStreet>(services, address, signedIn: true);
            var page = session.PageNode<EditStreet>();
            var links = page.All(node => node.Name == "a").ToList();
            var back = session.Tree().All(node => node.Name == "a" && node.HasClass("ctm-back")).Select(link => session.PathOf(link)).SingleOrDefault();
            checks.That("I41-AC3", $"Adresse „/{address}“ zeigt „Straße nicht gefunden“ mit dem Hinweis „Diese Straße gibt es nicht (mehr)“ und dem Rückweg „Alle Straßen“, ohne Formular, Feld oder Schaltfläche",
                Heading(session) == "Straße nicht gefunden" && page.All(node => node.Name == "h2").Select(node => node.Text().Trim()).SequenceEqual(["Diese Straße gibt es nicht (mehr)"])
                && links.Count == 1 && links[0].Text().Trim() == "Alle Straßen" && session.PathOf(links[0]) == "/streets" && back == "/streets"
                && page.All(node => node.Name is "form" or "input" or "select" or "button").Count() == 0 && session.Errors.Count == 0,
                $"{Heading(session)} | {page.Text().Trim()} {session.ErrorText}");
        }
        checks.That("I41-AC3", "Unbekannte IDs schreiben nichts: alle Straßen unverändert", OthersUnchanged(before, await Stored(services)), "Bestand geändert");
    }

    private static async Task FailedSaves(IServiceProvider services, Checks checks)
    {
        // Die Straße verschwindet in einem zweiten Datenkontext, während ihre Seite offen ist.
        await AddStreet(services, "p41-st-wegfall", "Wegfallgasse", "Mitte");
        var before = await Stored(services);
        await using (var gone = await Edit(services, "p41-st-wegfall"))
        {
            await gone.Type("DistributionTourFormCount", "12");
            await Store.Query(services, db => db.Streets.Where(street => street.Id == "p41-st-wegfall").ExecuteDeleteAsync());
            await gone.Save(Pilot.Trigger.SaveButton);
            var alert = gone.Tree().ById("form-error");
            var after = await Stored(services);
            checks.That("I41-AC3", "Wurde die Straße inzwischen gelöscht, meldet die Seite als Alarm „Die Straße konnte nicht gespeichert werden.“; keine Navigation, die Eingaben bleiben",
                alert?.Attr("role") == "alert" && alert.Text().Contains("Die Straße konnte nicht gespeichert werden.") && alert.Text().Contains("Ihre Eingaben stehen noch da.")
                && gone.Js.LastFocus == "form-error" && gone.Nav.Navigations.Count == 0 && gone.Value("DistributionTourFormCount") == "12" && gone.Errors.Count == 0, alert?.Text() ?? "kein Hinweis");
            checks.That("I41-AC3", "Kein Schreibzugriff auf eine andere Straße: Die gelöschte Straße entsteht nicht neu, alle anderen sind unverändert",
                !after.ContainsKey("p41-st-wegfall") && before.Where(pair => pair.Key != "p41-st-wegfall").All(pair => Full(pair.Value) == Full(after[pair.Key])), Shown(after.Keys));
        }

        // Die gewählte Zetteltour verschwindet, während die Seite offen ist: Zuordnung und Anzahl werden gemeinsam abgelehnt.
        await Store.Query(services, async db =>
        {
            db.DistributionTours.Add(new DistributionTourEntity { Id = "p41-zettel-weg", Name = "Zettel Wegfall", Staff = "Jugendgruppe C" });
            return await db.SaveChangesAsync();
        });
        before = await Stored(services);
        await using var session = await Edit(services, Stock.Lindenstrasse);
        await session.Choose("DistributionTourId", "Zettel Wegfall");
        await session.Type("DistributionTourFormCount", "21");
        await Store.Query(services, db => db.DistributionTours.Where(tour => tour.Id == "p41-zettel-weg").ExecuteDeleteAsync());
        await session.Save(Pilot.Trigger.SaveButton);
        var rejected = await Stored(services);
        checks.That("I41-AC3", "Lehnt die Datenbank die Zetteltour ab, speichert sie auch die Zettelzahl nicht: Die Lindenstraße bleibt ohne Zetteltour mit 0 Zetteln; die Seite meldet den Fehler und bleibt stehen",
            session.Tree().ById("form-error")?.Attr("role") == "alert" && session.Nav.Navigations.Count == 0 && OthersUnchanged(before, rejected)
            && rejected[Stock.Lindenstrasse] is { DistributionTourId: null, DistributionTourFormCount: 0 }, Full(rejected[Stock.Lindenstrasse]));

        // In derselben Sitzung danach eine andere Straße speichern: Die abgelehnte Änderung geht nicht mit.
        session.Nav.NavigateTo($"street/edit/{Stock.Kastanienweg}");
        await session.Show<EditStreet>();
        await session.Type("DistributionTourFormCount", "33");
        await session.Save(Pilot.Trigger.SaveButton);
        var after2 = await Stored(services);
        checks.That("I41-AC3", "Danach speichert dieselbe Sitzung den Kastanienweg mit 33 Zetteln; die abgelehnte Änderung der Lindenstraße wird nicht nachträglich geschrieben",
            session.Nav.Navigations.LastOrDefault() == (ListAddress, false) && after2[Stock.Kastanienweg].DistributionTourFormCount == 33
            && Full(after2[Stock.Lindenstrasse]) == Full(before[Stock.Lindenstrasse]) && OthersUnchanged(before, after2, Stock.Kastanienweg) && session.Errors.Count == 0,
            $"{Full(after2[Stock.Lindenstrasse])} | {Full(after2[Stock.Kastanienweg])} {session.ErrorText}");
    }

    // ---- AC1 und AC3 über den Router der App ----

    private static async Task ThroughRouter(AccountLab lab, Checks checks)
    {
        await Stock.SeedApprovedStock(lab.Ui);
        await lab.OnHost(async services =>
        {
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var created = await users.CreateAsync(new ApplicationUser { UserName = AccountExamples.Orga, Email = AccountExamples.Orga, EmailConfirmed = true }, AccountExamples.Tanne);
            if (!created.Succeeded) throw new InvalidOperationException(string.Join(", ", created.Errors.Select(error => error.Description)));
            return 0;
        });
        var before = await Stored(lab.Ui);

        await using var browser = new Browser(lab);
        var page = await browser.Load(LindenAddress);
        var text = Regex.Replace(page.Tree().Text(), @"\s+", " ");
        checks.That("I41-AC3", "Gast: Der Router der App leitet /street/edit/ex-st-lindenstrasse zur Anmeldung weiter, mit der Adresse als Ziel; die Seite zeigt keine Straße und kein Formular",
            page.PageShown<Login>() && !page.PageShown<EditStreet>() && browser.History.SequenceEqual([LindenAddress, $"Login?redirectUrl={Uri.EscapeDataString(LindenAddress)}"])
            && !text.Contains(Linden) && page.Tree().All(node => node.Name == "input" && node.Attr("name") == "DistributionTourFormCount").Count() == 0,
            Shown(browser.History));

        await page.Type("userName", AccountExamples.Orga);
        await page.Type("password", AccountExamples.Tanne);
        await page.SubmitForm("Anmelden");
        page = await browser.Follow();
        await page.WaitFor(() => Heading(page) == $"{Linden} bearbeiten" || page.Errors.Count > 0, "Die Seite der Lindenstraße hat gelesen");
        checks.That("I41-AC1", "Über den Router der App: Nach der Anmeldung öffnet die Adresse direkt die Seite „Lindenstraße bearbeiten“ mit den gespeicherten Angaben",
            page.PageShown<EditStreet>() && browser.History[^1] == LindenAddress && Heading(page) == $"{Linden} bearbeiten" && FormShows(page) == LindenShown && page.Errors.Count == 0,
            $"{Shown(browser.History)} | {Heading(page)} | {FormShows(page)} {page.ErrorText}");

        page = await browser.Load("street/edit/gibt-es-nicht");
        checks.That("I41-AC3", "Angemeldet über den Router: Eine unbekannte ID zeigt „Straße nicht gefunden“ ohne Formular; nichts wurde geschrieben",
            page.PageShown<EditStreet>() && Heading(page) == "Straße nicht gefunden" && page.Tree().All(node => node.Name == "form").Count() == 0
            && OthersUnchanged(before, await Stored(lab.Ui)), $"{Heading(page)} {page.ErrorText}");
    }

    // ---- AC4: Route, Link und Dokumentation passen zusammen ----

    private static void Sources(Checks checks)
    {
        var routes = typeof(EditStreet).GetCustomAttributes<RouteAttribute>().Select(route => route.Template).Order(StringComparer.Ordinal).ToList();
        checks.That("I41-AC4", "Die Seite hat die Routen /street/edit (sicherer Einstieg ohne ID) und /street/edit/{Id} und verlangt wie die Straßenliste die Anmeldung",
            routes.SequenceEqual(["/street/edit", "/street/edit/{Id}"]) && typeof(EditStreet).GetCustomAttributes<AuthorizeAttribute>().Any() && typeof(Streets).GetCustomAttributes<AuthorizeAttribute>().Any(),
            Shown(routes));

        var guide = File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "docs", "product", "ctm-pilot.md"));
        var section = Regex.Match(guide, @"### Straßen bearbeiten\n(?<body>.*?)\n### ", RegexOptions.Singleline).Groups["body"].Value;
        checks.That("I41-AC4", "Die Anleitung beschreibt im Abschnitt „Straßen bearbeiten“ den Einstieg für #19: Listenweg „Bearbeiten“, die Route /street/edit/{Id} der Seite, den Link mit kodierter ID, das Beispiel und den Rückweg",
            section.Contains("**Bearbeiten**") && section.Contains("`/street/edit/{Id}`") && routes.Contains("/street/edit/{Id}") && section.Contains("Uri.EscapeDataString")
            && section.Contains($"`/{LindenAddress}`") && section.Contains("**Alle Straßen**") && section.Contains("`/streets`") && section.Contains("#19"),
            section.Length == 0 ? "Abschnitt fehlt" : section[..Math.Min(section.Length, 200)]);
        checks.That("I41-AC4", "Die Anleitung schickt für die Straßenliste nicht mehr zum Doppelklick, sondern zu „Bearbeiten“",
            !guide.Contains("wie bisher per Doppelklick") && guide.Contains("Auf der Seite *Straßen* öffnet **Bearbeiten** in der Zeile die Seite der Straße"), "alter Doppelklick-Hinweis gefunden");
    }
}

/// <summary>P6-K4: die gemeinsamen Regeln für Bedienung (G1) an den vier Seiten des Pakets.</summary>
static class Operability
{
    public static async Task Pages(IServiceProvider services, AppBackend app, Checks checks)
    {
        var used = new HashSet<string>();
        var unstyled = new List<string>();
        var tabIndexes = new List<string>();
        var textButtons = new List<string>();
        var problems = new List<string>();
        var grids = 0;

        async Task Inspect<TPage>(string name, UiSession session, bool form)
        {
            Frame.CollectControls(session, used, unstyled, tabIndexes, textButtons);
            var page = session.PageNode<TPage>();
            problems.AddRange(Markup.FieldsWithoutLabel(page).Select(field => $"{name}: Feld {field} ohne Beschriftung"));
            grids += session.Tree().All(n => n.Component is not null && n.Component.GetType().Name.StartsWith("RadzenDataGrid", StringComparison.Ordinal)).Count();
            foreach (var row in page.All(n => n.Name == "tr").Where(tr => tr.Events.Count > 0)) problems.Add($"{name}: Zeile mit Ereignis {string.Join(", ", row.Events.Keys)}");
            if (page.All(n => n.Events.ContainsKey("ondblclick")).Any()) problems.Add($"{name}: Doppelklick");

            foreach (var table in page.All(n => n.Name == "table"))
            {
                var caption = table.All(n => n.Name == "caption").SingleOrDefault();
                if (!table.HasClass("ctm-table") || caption is null || !caption.HasClass("ctm-sr-only") || caption.Text().Trim().Length == 0) problems.Add($"{name}: Tabelle ohne unsichtbare Beschriftung");
                if (table.All(n => n.Name == "thead").Count() != 1 || table.All(n => n.Name == "th").Any(th => th.Attr("scope") != "col")) problems.Add($"{name}: Tabelle ohne Überschriftzeile");
                if (table.All(n => n.Name == "td" && !n.HasClass("title-cell") && !n.HasClass("action-cell")).Any(td => string.IsNullOrEmpty(td.Attr("data-label")))) problems.Add($"{name}: Zelle ohne data-label");
            }
            if (!form && page.All(n => n.Name == "table").Count() != 1) problems.Add($"{name}: keine Tabelle");

            if (form)
            {
                var group = page.All(n => n.Name == "fieldset" && n.All(c => c.Name == "legend" && c.Text().Trim() == "Rollen").Any()).SingleOrDefault();
                var boxes = page.All(n => n.Name == "input" && n.Attr("type") == "checkbox").ToList();
                if (group is null || boxes.Count != 2 || boxes.Any(box => !group.All(n => n == box).Any()) || group.All(n => n.HasClass("ctm-check-list")).Count() != 1) problems.Add($"{name}: Checkboxen nicht in der Gruppe „Rollen“");
                var bar = page.All(n => n.HasClass("ctm-form-actions") && n.HasClass("sticky")).SingleOrDefault();
                if (bar is null || bar.All(n => n.Name == "button" && n.Attr("type") == "submit" && n.Text().Trim() == "Speichern").Count() != 1) problems.Add($"{name}: keine klebende Speicherleiste");
            }
            if (session.Errors.Count > 0) problems.Add($"{name}: {session.ErrorText}");
        }

        await using (var list = await Users.OpenList(services)) await Inspect<ApplicationUsers>("Benutzerliste", list, form: false);
        await using (var add = await Users.OpenAdd(services))
        {
            // Mit Fehlerliste, damit auch ihre Textschaltflächen geprüft sind.
            await add.Save(Pilot.Trigger.SaveButton);
            await Inspect<AddApplicationUser>("Neuer Benutzer", add, form: true);
        }
        await using (var edit = await Users.OpenEdit(services, Accounts.Orga)) await Inspect<EditApplicationUser>("Benutzer bearbeiten", edit, form: true);
        await using (var roles = await RoleList.Open(services))
        {
            await roles.Type("RoleName", "Orga");
            await roles.Submit("ctm-form");
            await Inspect<ApplicationRoles>("Rollen", roles, form: false);
            var count = roles.Tree().All(n => n.Name == "td" && n.Attr("data-label") == "Benutzer").ToList();
            checks.That("P6-K4", "Rollenliste: Die Zahl der Benutzer steht in einer Zahlenspalte", count.Count == 2 && count.All(td => td.HasClass("num"))
                && roles.Tree().All(n => n.Name == "th" && n.Text().Trim() == "Benutzer").Single().HasClass("num"), $"Zellen={count.Count}");
        }

        checks.That("P6-K4", "Benutzerliste, beide Benutzerformulare und Rollenseite: Jede Schaltfläche nutzt eine Klasse mit Mindesthöhe, alle verwendeten Klassen sind mindestens 44 Pixel hoch",
            unstyled.Count == 0 && Rules.ButtonClassesBelow44(used).Count == 0 && used.IsSupersetOf(["ctm-btn primary", "ctm-btn small", "ctm-btn danger small", "ctm-btn danger", "ctm-btn ghost", "ctm-link-btn"])
            && textButtons.Contains("E-Mail: Bitte E-Mail angeben.") && textButtons.Contains("Neue Rolle: Diese Rolle gibt es schon."), $"{string.Join(" | ", unstyled)} {string.Join(" | ", Rules.ButtonClassesBelow44(used))} [{string.Join(", ", used)}]");
        checks.That("P6-K4", "Benutzerliste, beide Benutzerformulare und Rollenseite: kein positives tabindex, die Tab-Reihenfolge folgt der Seite", tabIndexes.Count == 0, string.Join(", ", tabIndexes));
        checks.That("P6-K4", "Jedes Feld und jede Rollen-Checkbox hat eine verknüpfte Beschriftung, die Checkboxen stehen in der benannten Gruppe „Rollen“, beide Listen sind Tabellen mit Überschriftzeile, unsichtbarer Beschriftung und data-label, die Formulare nutzen die klebende Speicherleiste",
            problems.Count == 0, string.Join(" | ", problems));
        checks.That("P6-K4", "Kein Radzen-Datengitter, kein Zeilenklick und kein Doppelklick mehr auf den Seiten für Benutzer und Rollen", grids == 0 && !problems.Any(p => p.Contains("Ereignis") || p.Contains("Doppelklick")), $"Datengitter={grids}");
    }
}

/// <summary>Regeln ohne Oberfläche: Listenauswahl, Formularmodell, Exportvertrag und Stylesheet.</summary>
static class Rules
{
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "ChristmasTreeManager.sln"))) return dir.FullName;
        }
        throw new InvalidOperationException("Bitte aus dem Repository-Wurzelverzeichnis aufrufen.");
    }

    private static PickupRow Row(string id, string customer, string street, uint number, string postfix = "", int day = 10, int minute = 0, string phone = "", string comment = "", string? tourId = "nord", string point = "p1") => new()
    {
        Id = id,
        Customer = customer,
        StreetName = street,
        Housenumber = number,
        HousenumberPostfix = postfix,
        Phone = phone,
        Comment = comment,
        RegistrationDate = new DateTime(2026, 12, day, 0, 0, 0, DateTimeKind.Utc),
        CreatedAt = new DateTime(2026, 12, 1, 8, minute, 0, DateTimeKind.Utc),
        RegistrationPointId = point,
        RegistrationPointName = point,
        CollectionTourId = tourId,
        CollectionTourName = tourId
    };

    /// <summary>Die Klasse der Listenauswahl direkt: Suchfelder, kombinierte Filter, drei Sortierungen.</summary>
    public static void Selection(Checks checks)
    {
        var rows = new List<PickupRow>
        {
            Row("a", "Lea Probe", "Ahornweg", 3, phone: "0151 0000 0003", day: 5, minute: 1),
            Row("b", "Erika Beispiel", "Ahornweg", 7, "b", day: 12, minute: 2),
            Row("c", "Karl Test", "Birkenallee", 21, phone: "0151 0000 0021", day: 10, minute: 3, tourId: "sued", point: "p2"),
            Row("d", "Otto Ohnetour", "Lindenstraße", 4, comment: "Baum liegt vor dem Gartentor", day: 10, minute: 4, tourId: null),
            Row("e", "Özlem Übung", "Ahornweg", 12, day: 10, minute: 5, point: "p2")
        };
        string Found(PickupListCriteria criteria) => string.Join(",", PickupListSelection.Apply(rows, criteria).Select(r => r.Id));

        checks.That("P1-K4", "Auswahl: Suche über Name, Straße mit Hausnummer und Zusatz, Telefon und Kommentar",
            Found(new() { SearchText = "karl" }) == "c" && Found(new() { SearchText = "Ahornweg 7b" }) == "b" && Found(new() { SearchText = "0003" }) == "a" && Found(new() { SearchText = "Gartentor" }) == "d",
            $"{Found(new() { SearchText = "karl" })} | {Found(new() { SearchText = "Ahornweg 7b" })} | {Found(new() { SearchText = "0003" })} | {Found(new() { SearchText = "Gartentor" })}");
        checks.That("P1-K4", "Auswahl: Jedes Wort muss vorkommen, ohne Unterschied zwischen Groß- und Kleinschreibung",
            Found(new() { SearchText = "  erika   AHORNWEG " }) == "b" && Found(new() { SearchText = "erika birkenallee" }) == "" && Found(new() { SearchText = "Ahornweg 3" }) == "a",
            $"{Found(new() { SearchText = "  erika   AHORNWEG " })} | {Found(new() { SearchText = "erika birkenallee" })} | {Found(new() { SearchText = "Ahornweg 3" })}");
        checks.That("P1-K4", "Auswahl: Ein Name mit Umlaut am Anfang wird kleingeschrieben gefunden", Found(new() { SearchText = "özlem übung" }) == "e", Found(new() { SearchText = "özlem übung" }));
        checks.That("P1-K4", "Auswahl: Suchtext ist Daten, auch mit Anführungszeichen, Klammern und or",
            Found(new() { SearchText = "\"Erika' (or) \"x\" or 1 eq 1" }) == "" && Found(new() { SearchText = "   " }) == Found(new()), Found(new() { SearchText = "\"Erika' (or)" }));
        checks.That("P1-K4", "Auswahl: Filter für Annahmestelle, Tour und „Ohne Tour“, kombinierbar mit der Suche",
            Found(new() { RegistrationPointId = "p2", Sort = PickupSort.NameAscending }) == "c,e" && Found(new() { CollectionTourId = "nord", Sort = PickupSort.NameAscending }) == "b,a,e"
            && Found(new() { WithoutTour = true }) == "d" && Found(new() { CollectionTourId = "nord", RegistrationPointId = "p2" }) == "e" && Found(new() { CollectionTourId = "nord", SearchText = "ahornweg 7" }) == "b",
            $"{Found(new() { RegistrationPointId = "p2", Sort = PickupSort.NameAscending })} | {Found(new() { CollectionTourId = "nord", Sort = PickupSort.NameAscending })} | {Found(new() { WithoutTour = true })}");
        checks.That("P1-K4", "Auswahl: „Neueste zuerst“ nach Kalendertag absteigend, bei gleichem Tag die zuletzt erfasste zuerst", Found(new()) == "b,e,d,c,a", Found(new()));
        checks.That("P1-K4", "Auswahl: „Name A–Z“ in deutscher Sortierung, Umlaute bei ihrem Grundbuchstaben", Found(new() { Sort = PickupSort.NameAscending }) == "b,c,a,d,e", Found(new() { Sort = PickupSort.NameAscending }));
        checks.That("P1-K4", "Auswahl: „Straße und Hausnummer“ mit Hausnummer als Zahl: 3, 7b, 12", Found(new() { Sort = PickupSort.StreetAndHousenumber }) == "a,b,e,c,d", Found(new() { Sort = PickupSort.StreetAndHousenumber }));

        var ties = new List<PickupRow>
        {
            Row("z", "Zora Zuletzt", "Ulmenweg", 7, "b", minute: 9), Row("y", "Ärmel Anton", "Ulmenweg", 7, "a", minute: 8), Row("x", "Anton Erst", "Ulmenweg", 7, minute: 7),
            Row("w", "Anton Erst", "Ulmenweg", 7, minute: 6), Row("v", "Anton Erst", "Ulmenweg", 7, minute: 6)
        };
        string Ordered(PickupSort sort) => string.Join(",", PickupListSelection.Apply(ties, new() { Sort = sort }).Select(r => r.Id));
        checks.That("P1-K4", "Auswahl: Die Reihenfolge ist bei Gleichstand vollständig bestimmt, der letzte Schlüssel ist die ID",
            Ordered(PickupSort.NewestFirst) == "z,y,x,v,w" && Ordered(PickupSort.NameAscending) == "v,w,x,y,z" && Ordered(PickupSort.StreetAndHousenumber) == "v,w,x,y,z",
            $"{Ordered(PickupSort.NewestFirst)} | {Ordered(PickupSort.NameAscending)} | {Ordered(PickupSort.StreetAndHousenumber)}");
        checks.That("P1-K4", "Auswahl: Die Kriterien kennen „gefiltert“ nur für Suche und Filter, nicht für die Sortierung",
            !new PickupListCriteria { Sort = PickupSort.NameAscending }.IsFiltered && new PickupListCriteria { WithoutTour = true }.IsFiltered && new PickupListCriteria { SearchText = "x" }.IsFiltered, "IsFiltered weicht ab");
    }

    /// <summary>Das Formularmodell: vollständiges Einlesen der Pflichtzahlen und das Anmeldedatum als UTC-Kalendertag.</summary>
    public static void FormModel(Checks checks)
    {
        PickupForm Valid() => new() { RegistrationDate = new DateTime(2026, 12, 12), RegistrationPointId = "p", Customer = " Erika Beispiel ", StreetId = "s", Housenumber = " 7 ", HousenumberPostfix = " b ", TreeCount = "2", Donation = "12,50" };
        string? Message(PickupForm form, string field)
        {
            var ok = form.TryCreateRegistration(out var registration, out var errors);
            return ok || registration is not null ? null : errors.SingleOrDefault(e => e.Field == field)?.Message;
        }
        PickupForm With(Action<PickupForm> change) { var form = Valid(); change(form); return form; }

        var problems = new List<string>();
        foreach (var text in new[] { "-1", "7b", "0", "4294967296", "99999999999999999999", "1,5", "１２" })
            if (Message(With(f => f.Housenumber = text), "Housenumber") != "Bitte nur die Zahl angeben. Buchstaben wie „b“ gehören in „Zusatz“.") problems.Add($"Hausnummer „{text}“");
        foreach (var text in new[] { "-1", "zwei", "4294967296", "1,5", "2 Stück" })
            if (Message(With(f => f.TreeCount = text), "TreeCount") != "Bitte die Anzahl der Bäume als ganze Zahl angeben.") problems.Add($"Bäume „{text}“");
        foreach (var text in new[] { "-5", "zwölf", "1.234,50", "12,505", "12,", "99999999999999999999", "1e5" })
            if (Message(With(f => f.Donation = text), "Donation") != "Bitte den Betrag als Zahl angeben, zum Beispiel 12,50.") problems.Add($"Betrag „{text}“");
        if (Message(With(f => f.Housenumber = "   "), "Housenumber") != "Bitte Hausnummer angeben.") problems.Add("Hausnummer nur Leerzeichen");
        if (Message(With(f => f.TreeCount = "   "), "TreeCount") != "Bitte Anzahl der Bäume angeben.") problems.Add("Bäume nur Leerzeichen");
        if (Message(With(f => f.Donation = "   "), "Donation") != "Bitte Betrag angeben.") problems.Add("Betrag nur Leerzeichen");
        if (Message(With(f => f.Customer = "   "), "Customer") != "Bitte Namen angeben.") problems.Add("Name nur Leerzeichen");
        checks.That("P1-K2", "Formularmodell: „-1“, „7b“, Zahlen über dem Wertebereich und Leerzeichen ergeben eine deutsche Feldmeldung, nie eine Ausnahme und nie eine Abholung", problems.Count == 0, string.Join(", ", problems));

        var created = Valid().TryCreateRegistration(out var pickup, out var none);
        checks.That("P1-K2", "Formularmodell: Gültige Eingaben ergeben die Abholung mit Betrag 12,5 und ohne Leerraum",
            created && none.Count == 0 && pickup!.Customer == "Erika Beispiel" && pickup.Housenumber == 7 && pickup.HousenumberPostfix == "b" && pickup.TreeCount == 2 && pickup.Donation == 12.5m && pickup.Id is null,
            pickup is null ? "keine Abholung" : $"{pickup.Customer} {pickup.Housenumber}{pickup.HousenumberPostfix} {pickup.TreeCount} {pickup.Donation}");
        var amounts = new[] { ("20", 20.0m), ("12.5", 12.5m), ("0,5", 0.5m), ("7,50 €", 7.5m), ("0", 0.0m) }.Where(a => !(PickupForm.TryParseAmount(a.Item1, out var value) && value == a.Item2)).Select(a => a.Item1).ToList();
        checks.That("P1-K2", "Formularmodell: Beträge mit Komma, Punkt oder Eurozeichen werden unabhängig von der Kultur des Rechners gelesen", amounts.Count == 0 && CultureInfo.CurrentCulture.Equals(CultureInfo.InvariantCulture), string.Join(", ", amounts));

        var day = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        var next = Valid().NextEntry();
        var initial = PickupForm.CreateDefault(new DateTime(2026, 12, 12, 23, 30, 0, DateTimeKind.Utc), "p");
        checks.That("P1-K2", "Formularmodell: Das Anmeldedatum wird als UTC-Kalendertag abgebildet, auch die Vorgabe und der nach „Speichern & neu“ übernommene Wert",
            pickup is not null && pickup.RegistrationDate == day && pickup.RegistrationDate.Kind == DateTimeKind.Utc && next.RegistrationDate == day && next.RegistrationDate!.Value.Kind == DateTimeKind.Utc
            && initial.RegistrationDate == day && initial.RegistrationDate!.Value.Kind == DateTimeKind.Utc,
            $"{pickup?.RegistrationDate:O} ({pickup?.RegistrationDate.Kind}) | {next.RegistrationDate:O} | {initial.RegistrationDate:O}");
        checks.That("P1-K2", "Formularmodell: Das Folgeformular behält Datum und Annahmestelle, Anzahl Bäume steht wieder auf 1 und Betrag auf 3, alles andere ist leer",
            next.RegistrationPointId == "p" && next.TreeCount == "1" && next.Donation == "3"
            && new[] { next.Customer, next.StreetId, next.Housenumber, next.HousenumberPostfix, next.Phone, next.Mail, next.Comment }.All(text => text == ""),
            $"Annahmestelle='{next.RegistrationPointId}' Bäume='{next.TreeCount}' Betrag='{next.Donation}' Name='{next.Customer}' Straße='{next.StreetId}' Hausnummer='{next.Housenumber}'");
        var initialComplete = initial.TryCreateRegistration(out _, out var initialMissing);
        checks.That("P1-K2", "Formularmodell: Das neue Formular ist mit 1 Baum und 3 Euro vorbelegt; es fehlen nur Name, Straße und Hausnummer",
            initial.RegistrationPointId == "p" && initial.TreeCount == "1" && initial.Donation == "3"
            && new[] { initial.Customer, initial.StreetId, initial.Housenumber, initial.HousenumberPostfix, initial.Phone, initial.Mail, initial.Comment }.All(text => text == "")
            && !initialComplete && initialMissing.Select(e => e.Field).SequenceEqual(["Customer", "StreetId", "Housenumber"]),
            $"Bäume='{initial.TreeCount}' Betrag='{initial.Donation}' fehlend=[{string.Join(", ", initialMissing.Select(e => e.Field))}]");

        var message = StatusMessage.ForSavedPickup(Row("a", "Erika Beispiel", "Ahornweg", 7, "b", tourId: "tour nord/1") with { CollectionTourName = "Tour Nord" });
        var warning = StatusMessage.ForSavedPickup(Row("a", "Otto Ohnetour", "Lindenstraße", 4, tourId: null) with { CollectionTourName = null });
        checks.That("P1-K3", "Statusmeldung: Text, Art und Linkziel für eine Straße mit und ohne Sammeltour",
            message == new StatusMessage(StatusKind.Ok, "Abholung gespeichert: Erika Beispiel, Ahornweg 7b. Sie steht auf Tour Nord.", "Tour Nord öffnen", "collection-tours/tour%20nord%2F1/registrations")
            && warning == new StatusMessage(StatusKind.Warning, "Abholung gespeichert: Otto Ohnetour, Lindenstraße 4. Achtung: Lindenstraße gehört noch zu keiner Sammeltour.", "Straße einer Tour zuordnen", "streets"),
            $"{message} | {warning}");
    }

    /// <summary>Das Modell Registration ist der Vertrag der CSV- und Excel-Exporte und bleibt unverändert.</summary>
    public static void ExportContract(Checks checks)
    {
        var columns = string.Join(",", ExportService.GetProperties(typeof(Registration)).Select(p => p.Key));
        checks.That("P1-K8", "Der Export der Abholungen behält genau die 20 Spalten in ihrer Reihenfolge",
            columns == "Id,RegistrationPointId,RegistrationPointName,RegistrationDate,Customer,StreetId,Street,Housenumber,HousenumberPostfix,DisplayHousenumber,Phone,Mail,TreeCount,Donation,Comment,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt,ContinueToNew",
            columns);
    }

    private static List<(string Selector, string Body)> StyleRules(string css) =>
        Regex.Matches(Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline), @"([^{}]+)\{([^{}]*)\}")
            .Select(m => (Regex.Replace(m.Groups[1].Value, @"\s+", " ").Trim(), Regex.Replace(m.Groups[2].Value, @"\s+", " ").Trim())).ToList();

    /// <summary>Die Regeln des Arbeitsrahmens und der neuen Seiten, ohne die übernommenen Grundregeln davor.</summary>
    private static string FrameStyles()
    {
        var css = File.ReadAllText(Path.Combine(RepositoryRoot, "src", "ChristmasTreeManager", "wwwroot", "css", "site.css"));
        return css[css.IndexOf("\n/* Eigenes Thema", css.IndexOf("Arbeitsrahmen und neue Seiten", StringComparison.Ordinal), StringComparison.Ordinal)..];
    }

    /// <summary>Jede Regel, die eine der verwendeten Klassen nennt, lässt die Schaltfläche mindestens 44 Pixel hoch.</summary>
    public static List<string> ButtonClassesBelow44(IEnumerable<string> usedClassCombinations)
    {
        var rules = StyleRules(FrameStyles());
        var small = new List<string>();
        foreach (var combination in usedClassCombinations)
        {
            var heights = combination.Split(' ')
                .SelectMany(c => rules.Where(r => Regex.IsMatch(r.Selector, $@"\.{Regex.Escape(c)}(?![\w-])")))
                .SelectMany(r => Regex.Matches(r.Body, @"(?<![\w-])min-height:\s*(\d+)px").Select(m => (r.Selector, Height: int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)))).ToList();
            if (heights.Count == 0) small.Add($"{combination}: keine Mindesthöhe");
            small.AddRange(heights.Where(h => h.Height < 44).Select(h => $"{combination}: {h.Selector} {h.Height}px"));
        }
        return small;
    }

    /// <summary>Die Regeln des Stylesheets für Benutzer und Rollen (Paket P6); die Begrenzung auf den Rahmen prüft <see cref="Stylesheet"/> für alle Regeln.</summary>
    public static void AccountStyles(Checks checks)
    {
        var rules = StyleRules(FrameStyles());
        string Body(string selector) => string.Join(" ", rules.Where(r => r.Selector == selector).Select(r => r.Body));
        checks.That("P6-K4", "Stylesheet: Die Zeile einer Rollen-Checkbox ist mindestens 44 Pixel hoch, die Checkbox selbst 20 Pixel; die Regel gilt nur im Rahmen",
            Regex.IsMatch(Body(".ctm-check-list label"), @"(?<![\w-])min-height:\s*44px") && Body(".ctm-check-list input").Contains("width: 20px") && Body(".ctm-check-list input").Contains("height: 20px")
            && rules.Where(r => r.Selector.Contains("check-list")).All(r => r.Selector.StartsWith(".ctm-", StringComparison.Ordinal)), Body(".ctm-check-list label"));
        checks.That("P6-K4", "Stylesheet: Das Benutzerformular steht ohne Seitenspalte, die Schaltflächen der Rückfrage stehen rechts",
            Body(".ctm-form-layout.single").Contains("grid-template-columns: minmax(0, 720px)") && Body(".ctm-confirm .ctm-form-actions").Contains("justify-content: flex-end"), Body(".ctm-form-layout.single"));
    }

    /// <summary>Text der Regel mit genau diesem Selektor im Stylesheet des Rahmens; mit <paramref name="phone"/> aus dem Abschnitt für das Smartphone.</summary>
    public static string StyleBody(string selector, bool phone = false)
    {
        var css = FrameStyles();
        var block = Regex.Match(css, @"@media \(max-width: 820px\) \{(.*?)\n\}", RegexOptions.Singleline);
        var rules = StyleRules(phone ? block.Groups[1].Value : css.Remove(block.Index, block.Length));
        return string.Join(" ", rules.Where(rule => rule.Selector == selector).Select(rule => rule.Body));
    }

    public static void Stylesheet(Checks checks)
    {
        var css = FrameStyles();
        var phone = Regex.Match(css, @"@media \(max-width: 820px\) \{(.*?)\n\}", RegexOptions.Singleline);
        // Regeln für alle Breiten und, getrennt davon, die Regeln für das Smartphone.
        var rules = StyleRules(css.Remove(phone.Index, phone.Length));
        var phoneRules = StyleRules(phone.Groups[1].Value);
        string Body(List<(string Selector, string Body)> list, string selector) => string.Join(" ", list.Where(r => r.Selector == selector).Select(r => r.Body));
        int MinHeight(string selector) => Regex.Match(Body(rules, selector), @"min-height:\s*(\d+)px") is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;

        checks.That("P1-K8", "Stylesheet: Ein blauer Fokusrahmen ist im ganzen Rahmen sichtbar", Regex.IsMatch(Body(rules, ".ctm-app :focus-visible"), @"outline:\s*3px solid var\(--ctm-focus\)") && Body(rules, ".ctm-app").Contains("--ctm-focus: #1d4ed8"), Body(rules, ".ctm-app :focus-visible"));
        var targets = new[] { ".ctm-btn", ".ctm-btn.small", ".ctm-link-btn", ".ctm-nav-link", ".ctm-field input, .ctm-field select, .ctm-field textarea", ".ctm-menu a, .ctm-menu button", ".ctm-more summary", ".ctm-task", ".ctm-brand" };
        var low = targets.Where(t => MinHeight(t) < 44).Select(t => $"{t}: {MinHeight(t)}px").ToList();
        if (!Regex.IsMatch(Body(phoneRules, ".ctm-tabbar a"), @"min-height:\s*56px")) low.Add(".ctm-tabbar a");
        checks.That("P1-K8", "Stylesheet: Schaltflächen, Menüeinträge und Felder sind mindestens 44 Pixel hoch", low.Count == 0, string.Join(" | ", low));
        // Das eigene Radzen-Thema gilt nur auf Seiten mit der Klasse des Rahmens; alle anderen Regeln beginnen mit einer Klasse des Rahmens.
        const string ThemeScope = ":root:has(.ctm-app)";
        var unscoped = rules.Concat(phoneRules).Where(r => r.Selector != ThemeScope && !r.Selector.Split(',').All(s => s.Trim().StartsWith(".ctm-"))).Select(r => r.Selector).ToList();
        checks.That("P1-K8", "Stylesheet: Die projektspezifischen Regeln beginnen mit einer Klasse des Rahmens; das eigene Thema gilt nur auf Seiten mit der Rahmenklasse, seit P5 auch auf der Anmeldung",
            phone.Success && unscoped.Count == 0 && Body(rules, ThemeScope).Contains("--rz-primary: #b91e12"), string.Join(" | ", unscoped));

        checks.That("P1-K1", "Stylesheet: Menü links am Desktop, am Smartphone ausgeblendet zugunsten der festen Navigation unten",
            Body(rules, ".ctm-shell").Contains("grid-template-columns: 248px minmax(0, 1fr)") && Body(rules, ".ctm-tabbar") == "display: none;" && Body(phoneRules, ".ctm-sidebar") == "display: none;"
            && Body(phoneRules, ".ctm-tabbar").Contains("position: fixed") && Body(phoneRules, ".ctm-tabbar").Contains("bottom: 0"), Body(phoneRules, ".ctm-tabbar"));
        checks.That("P1-K1", "Stylesheet: Am Smartphone zeigt „Abholung erfassen“ oben nur das Symbol", Body(rules, ".ctm-topbar .ctm-brand, .ctm-topbar .ctm-top-cta") == "display: none;"
            && Body(phoneRules, ".ctm-topbar .ctm-top-cta").Contains("display: inline-flex") && Body(phoneRules, ".ctm-topbar .ctm-cta-text").Contains("clip: rect(0 0 0 0)"), Body(phoneRules, ".ctm-topbar .ctm-cta-text"));
        checks.That("P1-K8", "Stylesheet: Der Inhalt hat am Smartphone unten Abstand für die feste Navigation samt Sicherheitsabstand des Geräts",
            Body(phoneRules, ".ctm-main").Contains("calc(88px + env(safe-area-inset-bottom))") && Body(phoneRules, ".ctm-tabbar").Contains("calc(4px + env(safe-area-inset-bottom))"), Body(phoneRules, ".ctm-main"));
        checks.That("P1-K8", "Stylesheet: Die Speicherleiste klebt über der unteren Navigation",
            Body(phoneRules, ".ctm-form-actions.sticky").Contains("position: sticky") && Body(phoneRules, ".ctm-form-actions.sticky").Contains("bottom: calc(65px + env(safe-area-inset-bottom))"), Body(phoneRules, ".ctm-form-actions.sticky"));
        var layers = Regex.Matches(css, @"(?<!-)z-index:\s*(\d+)").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        checks.That("P1-K8", "Stylesheet: Radzen-Dialoge und -Meldungen liegen über unterer Navigation und Speicherleiste",
            Body(rules, ":root:has(.ctm-app)").Contains("--rz-dialog-zindex: 1001") && Body(phoneRules, ".ctm-tabbar").Contains("z-index: 5") && Body(phoneRules, ".ctm-form-actions.sticky").Contains("z-index: 4") && layers.Count > 0 && layers.Max() < 1001,
            $"z-index: {string.Join(", ", layers)}");
        checks.That("P1-K8", "Stylesheet: Tabellen werden am Smartphone zu Karten, „Bearbeiten“ und „Löschen“ stehen getrennt untereinander",
            Body(phoneRules, ".ctm-table thead") == "display: none;" && Body(phoneRules, ".ctm-table td[data-label]::before").Contains("content: attr(data-label)")
            && Body(phoneRules, ".ctm-row-actions").Contains("flex-direction: column") && Body(phoneRules, ".ctm-row-actions").Contains("gap: 12px") && Body(phoneRules, ".ctm-row-actions .ctm-btn").Contains("width: 100%"),
            Body(phoneRules, ".ctm-row-actions"));
        checks.That("P1-K8", "Stylesheet: Aktionsschrift mit Systemschrift als Ersatz in 16 Pixel, gleich breite Ziffern in Zahlenspalten und Feldern",
            Body(rules, ".ctm-app").Contains("font-size: 16px") && Body(rules, ":root:has(.ctm-app)").Contains("--rz-text-font-family: \"Nunito Sans\", system-ui") && Body(rules, ".ctm-table .num").Contains("tabular-nums"), Body(rules, ".ctm-table .num"));
    }

    /// <summary>P5: Die Anmeldekarte erbt die Regeln des Rahmens; ihre Links sind hoch genug, und die Karte passt sich dem Smartphone an.</summary>
    public static void AccountStylesheet(Checks checks)
    {
        var css = FrameStyles();
        var phone = Regex.Match(css, @"@media \(max-width: 820px\) \{(.*?)\n\}", RegexOptions.Singleline);
        var rules = StyleRules(css.Remove(phone.Index, phone.Length));
        var phoneRules = StyleRules(phone.Groups[1].Value);
        string Body(List<(string Selector, string Body)> list, string selector) => string.Join(" ", list.Where(r => r.Selector == selector).Select(r => r.Body));
        var sizing = rules.Where(r => r.Body == "box-sizing: border-box;").Select(r => r.Selector).FirstOrDefault() ?? string.Empty;

        checks.That("P5-K5", "Stylesheet: Die Regel zur Größenberechnung gilt auch für die Anmeldekarte; Farben, Schriftgröße und Fokusrahmen kommen von der Klasse des Rahmens",
            sizing.Split(',').Select(x => x.Trim()).Intersect([".ctm-login", ".ctm-login [class*=\"ctm-\"]"]).Count() == 2 && Body(rules, ".ctm-app").Contains("font-size: 16px")
            && Regex.IsMatch(Body(rules, ".ctm-app :focus-visible"), @"outline:\s*3px solid var\(--ctm-focus\)"), sizing);
        checks.That("P5-K5", "Stylesheet: „Passwort vergessen?“, „Konto registrieren“ und „Zur Anmeldung“ sind mindestens 44 Pixel hoch",
            Regex.Match(Body(rules, ".ctm-login-links a, .ctm-login-back"), @"min-height:\s*(\d+)px") is { Success: true } height && int.Parse(height.Groups[1].Value, CultureInfo.InvariantCulture) >= 44, Body(rules, ".ctm-login-links a, .ctm-login-back"));
        checks.That("P5-K5", "Stylesheet: Die Anmeldekarte ist höchstens 440 Pixel breit und füllt schmale Flächen; am Smartphone rücken Rand und Innenabstand zusammen, das Profil zeigt E-Mail und Rollen untereinander",
            Body(rules, ".ctm-login-card").Contains("width: min(440px, 100%)") && Body(rules, ".ctm-login").Contains("min-height: 100vh") && Body(phoneRules, ".ctm-login").Contains("padding: 16px 12px")
            && Body(phoneRules, ".ctm-login-card").Contains("padding: 20px 16px") && Body(phoneRules, ".ctm-facts").Contains("grid-template-columns: minmax(0, 1fr)"), Body(phoneRules, ".ctm-login-card"));
    }
}

/// <summary>Testkonfiguration nach G5: ein Test-Postfach statt echtem E-Mail-Versand.</summary>
static class Mail
{
    private const string ProbeSubject = "CTM-Testnachricht";
    private const string ProbeRecipient = "orga@beispiel.de";

    /// <summary>Sendet eine Probenachricht mit den Einstellungen und dem Client, die auch die App verwendet (AccountController.SendEmailAsync).</summary>
    public static async Task MailboxReceivesWhatTheAppSettingsSend(IServiceProvider services, Checks checks, TestMailbox mailbox)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var host = configuration.GetValue<string>("Smtp:Host");
        var port = configuration.GetValue<int>("Smtp:Port");
        var ssl = configuration.GetValue<bool>("Smtp:Ssl");
        var user = configuration.GetValue<string>("Smtp:User");
        checks.That("P1-K8", "Testkonfiguration: Die Mail-Einstellungen des Stores zeigen auf das Test-Postfach an der Loopback-Adresse, nicht auf einen Mailserver",
            IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address) && port == mailbox.Port && !ssl && user == TestMailbox.Sender, $"Host={host}, Port={port}, Ssl={ssl}, User={user}");

        using var message = new MailMessage { From = new MailAddress(user!), Subject = ProbeSubject, Body = "<p>Probe</p>", IsBodyHtml = true, BodyEncoding = Encoding.UTF8, SubjectEncoding = Encoding.UTF8 };
        message.To.Add(ProbeRecipient);
        using (var client = new SmtpClient(host) { UseDefaultCredentials = false, EnableSsl = ssl, Port = port, Credentials = new NetworkCredential(user, configuration.GetValue<string>("Smtp:Password")) })
        {
            await client.SendMailAsync(message);
        }

        var received = mailbox.Messages;
        checks.That("P1-K8", "Testkonfiguration: Eine Nachricht mit den Mail-Einstellungen der App landet im Test-Postfach",
            received.Count == 1 && received[0].From == TestMailbox.Sender && received[0].To.SequenceEqual([ProbeRecipient]) && received[0].Data.Contains($"Subject: {ProbeSubject}"),
            $"Nachrichten={received.Count} {string.Join(" | ", received.Select(m => $"{m.From} -> {string.Join(", ", m.To)}"))}");
    }

    public static void NoFlowSentMail(Checks checks, TestMailbox mailbox)
    {
        var received = mailbox.Messages;
        checks.That("P1-K8", "Testkonfiguration: Kein Ablauf des Laufs hat eine E-Mail ausgelöst; im Test-Postfach liegt nur die Probenachricht",
            received.Count == 1 && received[0].Data.Contains($"Subject: {ProbeSubject}"), $"Nachrichten={received.Count}");
    }
}

/// <summary>
/// Das Test-Postfach: ein kleiner SMTP-Empfänger an der Loopback-Adresse mit freiem Port. Er nimmt jede Nachricht an,
/// behält sie im Speicher und leitet nichts weiter.
/// </summary>
sealed class TestMailbox : IAsyncDisposable
{
    public const string Sender = "ctm-test@beispiel.de";

    public sealed record Message(string From, IReadOnlyList<string> To, string Data)
    {
        public string Subject => Regex.Match(Data, @"(?im)^Subject:[ \t]*(.*?)\r?$").Groups[1].Value;

        /// <summary>Der Text der Nachricht, aus der Übertragungskodierung zurückgelesen.</summary>
        public string Body
        {
            get
            {
                var gap = Regex.Match(Data, @"\r?\n\r?\n");
                if (!gap.Success) return string.Empty;
                var body = Data[(gap.Index + gap.Length)..];
                var encoding = Regex.Match(Data[..gap.Index], @"(?im)^Content-Transfer-Encoding:[ \t]*(\S+)").Groups[1].Value.ToLowerInvariant();
                return (encoding switch
                {
                    "base64" => Encoding.UTF8.GetString(Convert.FromBase64String(Regex.Replace(body, @"\s+", string.Empty))),
                    "quoted-printable" => Encoding.UTF8.GetString(Regex.Replace(Regex.Replace(body, @"=\r?\n", string.Empty), "=([0-9A-Fa-f]{2})", m => ((char)Convert.ToByte(m.Groups[1].Value, 16)).ToString()).Select(c => (byte)c).ToArray()),
                    _ => body
                }).TrimEnd('\r', '\n');
            }
        }
    }

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Message> _messages = [];
    private readonly Task _accepting;

    public TestMailbox()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accepting = Accept();
    }

    public int Port { get; }

    public List<Message> Messages
    {
        get { lock (_messages) return [.. _messages]; }
    }

    /// <summary>Die Einstellungen des Abschnitts „Smtp“, wie die App sie liest.</summary>
    public Dictionary<string, string?> AppSettings() => new()
    {
        ["Smtp:Host"] = IPAddress.Loopback.ToString(),
        ["Smtp:Port"] = Port.ToString(CultureInfo.InvariantCulture),
        ["Smtp:Ssl"] = "false",
        ["Smtp:User"] = Sender
    };

    private async Task Accept()
    {
        try
        {
            while (true) _ = Serve(await _listener.AcceptTcpClientAsync(_stop.Token));
        }
        catch (OperationCanceledException) { /* Ende des Laufs */ }
    }

    private async Task Serve(TcpClient client)
    {
        try
        {
            using (client)
            {
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.Latin1);
                await using var writer = new StreamWriter(stream, Encoding.Latin1) { NewLine = "\r\n", AutoFlush = true };
                await writer.WriteLineAsync("220 ctm-test-postfach");
                string from = string.Empty;
                var to = new List<string>();
                while (await reader.ReadLineAsync(_stop.Token) is { } line)
                {
                    var command = line.ToUpperInvariant();
                    if (command.StartsWith("MAIL FROM:", StringComparison.Ordinal)) from = Address(line);
                    else if (command.StartsWith("RCPT TO:", StringComparison.Ordinal)) to.Add(Address(line));
                    else if (command.StartsWith("DATA", StringComparison.Ordinal))
                    {
                        await writer.WriteLineAsync("354 Ende mit einer Zeile, die nur einen Punkt enthaelt");
                        var data = new StringBuilder();
                        while (await reader.ReadLineAsync(_stop.Token) is { } content && content != ".") data.AppendLine(content.StartsWith("..", StringComparison.Ordinal) ? content[1..] : content);
                        lock (_messages) _messages.Add(new Message(from, [.. to], data.ToString()));
                        from = string.Empty;
                        to.Clear();
                    }
                    else if (command.StartsWith("QUIT", StringComparison.Ordinal))
                    {
                        await writer.WriteLineAsync("221 Ende");
                        return;
                    }
                    await writer.WriteLineAsync("250 OK");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException) { /* Verbindung beendet */ }
    }

    private static string Address(string line)
    {
        var start = line.IndexOf('<');
        var end = line.IndexOf('>');
        return start >= 0 && end > start ? line[(start + 1)..end] : line[(line.IndexOf(':') + 1)..].Trim();
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        try { await _accepting; } catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { /* beim Beenden */ }
        _stop.Dispose();
    }
}

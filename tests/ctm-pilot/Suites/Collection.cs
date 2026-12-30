static class CollectionExamples
{
    private const string Phone = "0151 0000 0003";
    private const string Mail = "jonas@beispiel.de";
    private const string Comment = "Baum steht links, \"hinter\" dem Zaun";
    private const string Gate = "Baum liegt vor dem Gartentor";
    private const string Staff = "Helfer Ben, Helferin Clara";
    private const string PrintedStaff = "Helfer, Ben; Helferin, Clara";
    private const string ListHeader = "Id,Name,Vehicle,Driver,TeamLeader,Staff,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt";
    private const string DetailHeader = "Id,Address,Customer,TreeCount,Comment,Phone,Mail";

    public static async Task Run(Checks checks)
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        await CustomerNames(checks);
        foreach (var (test, example) in new (Func<IServiceProvider, Checks, Task> Test, string Name)[]
        {
            (E1_CreateTour, nameof(E1_CreateTour)), (E2_EditDriver, nameof(E2_EditDriver)),
            (E3_GroupedRoute, nameof(E3_GroupedRoute)), (E4_EmptyRoute, nameof(E4_EmptyRoute)),
            (E5_CorrectPickup, nameof(E5_CorrectPickup)), (E6_BlockDeletion, nameof(E6_BlockDeletion)),
            (E7_ListCsv, nameof(E7_ListCsv)), (E8_ListExcel, nameof(E8_ListExcel)),
            (E9_DetailCsv, nameof(E9_DetailCsv)), (E10_DetailExcel, nameof(E10_DetailExcel)),
            (E11_DetailPdf, nameof(E11_DetailPdf)), (PrintedRoute, nameof(PrintedRoute)), (E12_EmptyCsv, nameof(E12_EmptyCsv)),
            (StartCards, nameof(StartCards)), (DeleteAndRecheck, nameof(DeleteAndRecheck)),
            (AccessibilityAndLinks, nameof(AccessibilityAndLinks)), (StableTourOrder, nameof(StableTourOrder)),
            (TourPositionAndIsolation, nameof(TourPositionAndIsolation)), (EmptyExcel, nameof(EmptyExcel)),
            (ExportAuthentication, nameof(ExportAuthentication)), (FindToursAndPickups, nameof(FindToursAndPickups))
        })
        {
            await Store.Run(checks, $"Sammlung: {example}", async (services, _) =>
            {
                await Seed(services);
                await test(services, checks);
            });
        }
    }

    private static async Task CustomerNames(Checks checks)
    {
        var examples = new (string Input, string Expected)[]
        {
            ("Müller Lea Marie", "Müller, Lea Marie"),
            ("Roth-Berg Anna-Lena", "Roth-Berg, Anna-Lena"),
            ("Dr. von der Au Theo", "von der Au, Dr. Theo"),
            ("O’Neill Sina", "O’Neill, Sina"),
            ("Müller, Max", "Müller, Max"),
            ("Huber", "Huber"),
            ("Firma Peter Holz", "Firma Peter Holz"),
            ("Beispiel Bau GmbH", "Beispiel Bau GmbH"),
            ("Anna Huber / Tom Schmidt", "Anna Huber / Tom Schmidt")
        };
        var service = new ExportService();
        var rows = examples.Select(e => new Registration { Customer = e.Input, Comment = "Max Mustermann" }).ToList();
        var (raw, csv) = await ReadCsv(service.ToCSV(rows.AsQueryable()));
        var excel = ReadExcel(service.ToExcel(rows.AsQueryable()));
        var name = Array.IndexOf(csv[0], "Customer");
        var comment = Array.IndexOf(csv[0], "Comment");
        checks.That("P2-K3", "Abholungen geben Nachnamen in CSV und Excel zuerst aus, ohne den gespeicherten Namen oder Hinweise zu ändern",
            csv.Skip(1).Select(r => r[name]).SequenceEqual(examples.Select(e => e.Expected)) &&
            excel.Skip(1).Select(r => r[name].Value).SequenceEqual(examples.Select(e => e.Expected)) &&
            raw.Contains("\"Müller, Lea Marie\"") && csv.Skip(1).All(r => r[comment] == "Max Mustermann") &&
            rows.Select(r => r.Customer).SequenceEqual(examples.Select(e => e.Input)), "");
        var crew = new[] { new DistributionTour { Name = "Tour Süd", Staff = "Müller Eva / Huber Leo" } }.AsQueryable();
        var (_, helpers) = await ReadCsv(service.ToCSV(crew));
        checks.That("P2-K3", "Helfer einer Zetteltour stehen einzeln mit Nachnamen zuerst, Gruppen bleiben unverändert",
            helpers[1][2] == "Müller, Eva; Huber, Leo" && ReadExcel(service.ToExcel(crew))[1][2].Value == helpers[1][2] &&
            ExportPersonName.Staff("Jugendgruppe A") == "Jugendgruppe A" && ExportPersonName.Staff("von der Au, Lea Marie") == "von der Au, Lea Marie", "");
        var restricted = new[] { new RegistrationExportWithoutMail { Customer = "Lea Marie Müller", PayPalName = true } }.AsQueryable();
        var (_, team) = await ReadCsv(service.ToCSV(restricted));
        checks.That("P2-K3", "Zugeordnete Touren behalten sechs Spalten ohne E-Mail und den Nachnamen zuerst",
            team[0].Length == 6 && !team[0].Contains("Mail") && team[1][2] == "Müller, Lea Marie" &&
            ReadExcel(service.ToExcel(restricted))[1][2].Value == "Müller, Lea Marie", "");
    }

    private static async Task Seed(IServiceProvider services)
    {
        await Stock.SeedMasterData(services);
        await Store.Query(services, async db =>
        {
            var nord = await db.CollectionTours.SingleAsync(tour => tour.Id == Stock.NordId);
            nord.Vehicle = "Transporter 1";
            nord.Driver = "Fahrer Paul";
            nord.TeamLeader = "Leitung Anna";
            nord.Staff = Staff;
            var sued = await db.CollectionTours.SingleAsync(tour => tour.Id == Stock.SuedId);
            sued.Vehicle = "Transporter 2";
            return await db.SaveChangesAsync();
        });
    }

    private static Task<UiSession> List(IServiceProvider services) =>
        UiSession.Start<CollectionTours>(services, "collection-tours", signedIn: true);

    private static Task<UiSession> Detail(IServiceProvider services, string id = Stock.NordId) =>
        UiSession.Start<RegistrationsForCollectionTour>(services, $"collection-tours/{id}/registrations", signedIn: true);

    private static Node Link(Node scope, string label) =>
        scope.All(node => node.Name == "a" && node.Text().Trim() == label).Single();

    private static IEnumerable<Node> Cards(UiSession session) =>
        session.Tree().All(node => node.HasClass("ctm-tour-card"));

    private static Node Card(UiSession session, string tourId) =>
        Cards(session).Single(node => node.Attr("data-tour-id") == tourId);

    private static string[] Counts(Node scope) =>
        scope.All(node => node.HasClass("ctm-tour-counts")).Single().Children.Where(node => node.Name == "span")
            .Select(node => node.Text().Trim()).ToArray();

    private static string Heading(Node scope, string tag) =>
        scope.All(node => node.Name == tag).Single().Text().Trim();

    private static string TeamValue(Node scope, string label) =>
        scope.All(node => node.Name == "div" && node.Children.Any(child => child.Name == "dt" && child.Text().Trim() == label))
            .Single().Children.Single(child => child.Name == "dd").Text().Trim();

    private static async Task SaveTour(UiSession session)
    {
        _ = session.NativeButton("Speichern");
        await session.Submit("ctm-tour-form");
        await session.Show<RegistrationsForCollectionTour>();
    }

    private static async Task E1_CreateTour(IServiceProvider services, Checks checks)
    {
        await using var session = await List(services);
        await session.Follow<AddCollectionTour>(Link(session.PageNode<CollectionTours>(), "Neue Sammeltour"));
        await session.Type("Name", "Tour West");
        await session.Type("TeamLeader", "Iris Leitung");
        await session.Type("Driver", "Uwe Fahrer");
        await session.Type("Vehicle", "Transporter 3");
        await session.Type("Staff", "Jan Helfer");
        CheckStickyActions(session.PageNode<AddCollectionTour>(), checks, "Neue Sammeltour");
        await SaveTour(session);
        var page = session.PageNode<RegistrationsForCollectionTour>();
        var status = session.StatusLines().Single();
        var id = await Store.Query(services, db => db.CollectionTours.Where(tour => tour.Name == "Tour West").Select(tour => tour.Id).SingleAsync());
        var correctDetail = Heading(page, "h1") == "Tour West" && TeamValue(page, "Teamleitung") == "Iris Leitung"
            && TeamValue(page, "Fahrer") == "Uwe Fahrer" && TeamValue(page, "Fahrzeug") == "Transporter 3"
            && TeamValue(page, "Mitarbeiter") == "Jan Helfer" && page.Text().Contains("Dieser Tour ist noch keine Straße zugeordnet");
        await using var list = await List(services);
        var rows = list.PageNode<CollectionTours>().All(node => node.Name == "tr" && node.Attr("data-tour-id") is not null).ToList();
        var west = rows.Single(row => row.Attr("data-tour-id") == id);
        checks.That("P2-E1", nameof(E1_CreateTour), status == "Tour gespeichert: Tour West." && correctDetail
            && rows.Select(row => row.Children.First(child => child.HasClass("title-cell")).Text().Trim()).SequenceEqual(["Tour Nord", "Tour Süd", "Tour West"])
            && Counts(west).SequenceEqual(["0 Bäume"]) && session.Errors.Count == 0 && list.Errors.Count == 0);
        checks.That("P2-K1", "Tour wird mit Team erstellt, in der Liste einsortiert und im Detail geöffnet",
            await Store.Query(services, db => db.CollectionTours.AnyAsync(tour => tour.Id == id && tour.CreatedBy == "Anonymous" && tour.CreatedAt > DateTime.UtcNow.AddMinutes(-10)))
            && list.PathOf(Link(west, "Tour öffnen")) == $"/collection-tours/{id}/registrations"
            && list.PathOf(Link(west, "Team bearbeiten")) == $"/collection-tour/edit/{id}");
    }

    private static async Task E2_EditDriver(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services);
        await session.Follow<EditCollectionTour>(Link(session.PageNode<RegistrationsForCollectionTour>(), "Team bearbeiten"));
        if (session.Value("Driver") != "Fahrer Paul") throw new InvalidOperationException("Der bisherige Fahrer fehlt im Formular.");
        CheckStickyActions(session.PageNode<EditCollectionTour>(), checks, "Team bearbeiten");
        await session.Type("Driver", "Lenker Mia");
        await SaveTour(session);
        var saved = session.StatusLines().Single() == "Tour gespeichert: Tour Nord."
            && TeamValue(session.PageNode<RegistrationsForCollectionTour>(), "Fahrer") == "Lenker Mia";
        var export = await Export(services, session, "PDF");
        await using var file = export.File.FileStream;
        var text = PdfText.Read(file);
        checks.That("P2-E2", nameof(E2_EditDriver), saved && text.Contains("Fahrer: Lenker, Mia"), text);
    }

    private static async Task E3_GroupedRoute(IServiceProvider services, Checks checks)
    {
        await Stock.AddPickup(services, "Jonas Muster", Stock.Eichenstrasse, 12, "", 10, 1, 3);
        await Stock.AddPickup(services, "Erika Beispiel", Stock.Ahornweg, 7, "b", 10, 2, 6);
        var leaId = await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 1, 3, phone: Phone, comment: Gate);
        await using var session = await Detail(services);
        var page = session.PageNode<RegistrationsForCollectionTour>();
        var groups = page.All(node => node.HasClass("ctm-tour-street")).ToList();
        string[] Addresses(Node group) => group.All(node => node.HasClass("ctm-tour-address")).Select(node => node.Text().Trim()).ToArray();
        checks.That("P2-E3", nameof(E3_GroupedRoute), groups.Select(group => Heading(group, "h2")).SequenceEqual(["Ahornweg", "Eichenstraße"])
            && Addresses(groups[0]).SequenceEqual(["Musterstadt | Ahornweg 3", "Musterstadt | Ahornweg 7b"])
            && Addresses(groups[1]).SequenceEqual(["Musterstadt | Eichenstraße 12"])
            && Counts(page).SequenceEqual(["4 Bäume"]));
        var lea = groups[0].All(node => node.Attr("data-pickup-id") == leaId).Single();
        checks.That("P2-K2", "Karte in der Straßengruppe zeigt Adresse, Name, Baumzahl, Telefon, Kommentar und die Aktion derselben Abholung",
            lea.Text().Contains("Ahornweg 3") && lea.Text().Contains("Lea Probe") && lea.Text().Contains("1 Baum") && lea.Text().Contains(Phone)
            && lea.Text().Contains(Gate) && session.PathOf(Link(lea, "Korrigieren")) == $"/registration/edit/{leaId}" && session.Errors.Count == 0);
    }

    private static async Task E4_EmptyRoute(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services, Stock.SuedId);
        var page = session.PageNode<RegistrationsForCollectionTour>();
        checks.That("P2-E4", nameof(E4_EmptyRoute), Counts(page).SequenceEqual(["0 Bäume"])
            && page.Text().Contains("Auf dieser Tour gibt es noch keine Abholungen")
            && session.PathOf(Link(page, "Abholung erfassen")) == "/registration/add");
    }

    private static async Task E5_CorrectPickup(IServiceProvider services, Checks checks)
    {
        var id = await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 1, 3);
        await using var session = await Detail(services);
        await session.Follow<EditRegistration>(Link(session.Tree().All(node => node.Attr("data-pickup-id") == id).Single(), "Korrigieren"));
        var page = session.PageNode<EditRegistration>();
        CheckStickyActions(page, checks, "Abholung bearbeiten");
        var street = page.All(node => node.Component is RadzenDropDown<string> select && select.Name == "StreetId").Single();
        checks.That("P2-E5", nameof(E5_CorrectPickup), Heading(page, "h1") == "Abholung bearbeiten"
            && session.Value("Customer") == "Lea Probe" && session.Value("Housenumber") == "3"
            && street.Text().Contains("Ahornweg") && session.PathOf(Link(page, "Tour Nord öffnen")) == $"/collection-tours/{Stock.NordId}/registrations");

        await session.SelectDropDownItem<EditRegistration>("StreetId", "Birkenallee 1-30 | Musterstadt");
        await session.Dispatch(session.PageNode<EditRegistration>().All(node => node.Name == "form").Single(), "onsubmit", EventArgs.Empty);
        await session.Show<RegistrationsForCollectionTour>();
        var north = await TourView.Rows(services, Stock.NordId);
        var south = await TourView.Rows(services, Stock.SuedId);
        checks.That("P2-K2", "Die Korrektur über eine andere Straße meldet den Tourwechsel und speichert über die Straßenzuordnung",
            session.StatusLines().Contains("Tour geändert: Tour Nord → Tour Süd.")
            && north.All(row => row.Id != id) && south.Single().Id == id && session.Errors.Count == 0,
            string.Join(" | ", session.StatusLines()) + " " + session.ErrorText);
    }

    private static async Task E6_BlockDeletion(IServiceProvider services, Checks checks)
    {
        await Stock.AddPickup(services, "Karl Test", Stock.Birkenallee, 21, "", 10, 1, 3);
        await Stock.AddPickup(services, "Vera Probe", Stock.Kastanienweg, 5, "a", 10, 1, 3);
        var before = await Snapshot(services);
        await using var session = await Detail(services, Stock.SuedId);
        await session.Follow<EditCollectionTour>(Link(session.PageNode<RegistrationsForCollectionTour>(), "Team bearbeiten"));
        if (Heading(session.PageNode<EditCollectionTour>(), "h1") != "Tour Süd bearbeiten")
            throw new InvalidOperationException("Die Bearbeitung von Tour Süd fehlt.");
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 1, "Sperrdialog");
        var dialog = session.Tree().All(node => node.Attr("role") == "dialog").Single();
        const string message = "„Tour Süd“ hat noch 2 Straßen: Birkenallee, Kastanienweg. Ordnen Sie diese Straßen zuerst einer anderen Tour oder keiner Tour zu. Danach lässt sich die Tour löschen.";
        var correctDialog = session.OpenedDialogs.Single() == "Tour kann nicht gelöscht werden"
            && dialog.All(node => node.Name == "p").Single().Text().Trim() == message
            && dialog.All(node => node.Name == "button").Select(node => node.Text().Trim()).SequenceEqual(["Schließen"]);
        await session.ClickWithoutWaiting(session.NativeButton("Schließen"));
        await session.WaitFor(() => session.Js.LastFocus == "delete-tour", "Fokus zurück auf Löschen");
        checks.That("P2-E6", nameof(E6_BlockDeletion), correctDialog && before == await Snapshot(services) && session.Errors.Count == 0);
    }

    private static Task<string> Snapshot(IServiceProvider services) => Store.Query(services, async db =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            Tour = await db.CollectionTours.AsNoTracking().SingleAsync(tour => tour.Id == Stock.SuedId),
            Streets = await db.Streets.AsNoTracking().Where(street => street.Id == Stock.Birkenallee || street.Id == Stock.Kastanienweg).OrderBy(street => street.Id).ToListAsync(),
            Pickups = await db.Registrations.AsNoTracking().Where(pickup => pickup.StreetId == Stock.Birkenallee || pickup.StreetId == Stock.Kastanienweg).OrderBy(pickup => pickup.Id).ToListAsync()
        }));

    private static async Task E7_ListCsv(IServiceProvider services, Checks checks)
    {
        await using var session = await List(services);
        var export = await Export(services, session, "CSV");
        var (raw, rows) = await ReadCsv(export.File);
        checks.That("P2-E7", nameof(E7_ListCsv), raw.Split('\n', 2)[0].TrimEnd('\r') == ListHeader
            && rows[0].SequenceEqual(ListHeader.Split(',')) && rows.Count == 3 && rows.Skip(1).All(row => row.Length == 10)
            && rows[1][1] == "Tour Nord" && rows[2][1] == "Tour Süd" && rows[1][3] == "Fahrer, Paul" && rows[1][4] == "Leitung, Anna"
            && rows[1][5] == PrintedStaff && raw.Contains($"\"{PrintedStaff}\""));
        checks.That("P2-K3", "Vorschau der Tourliste stimmt bei Dateiname, Gesamtzahl und ersten Zeilen mit der CSV-Datei überein",
            PreviewMatches(export, rows) && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltouren.csv");

        await using var scope = services.CreateAsyncScope();
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService(), scope.ServiceProvider.GetRequiredService<AccessService>())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        controller.Request.QueryString = QueryString.Create(new Dictionary<string, string?>
        {
            ["$orderBy"] = "Name desc",
            ["$top"] = "1"
        });
        var legacy = (FileStreamResult)await controller.ExportCollectionToursToCSV(fileName: "touren-probe");
        var (_, limitedRows) = await ReadCsv(legacy);
        checks.That("P2-K3", "Expliziter Dateiname, Sortierung und Zeilenlimit funktionieren weiterhin",
            legacy.FileDownloadName == "touren-probe.csv" && limitedRows.Count == 2 && limitedRows[1][1] == "Tour Süd");
    }

    private static async Task E8_ListExcel(IServiceProvider services, Checks checks)
    {
        await using var session = await List(services);
        var export = await Export(services, session, "Excel");
        var rows = ReadExcel(export.File);
        checks.That("P2-E8", nameof(E8_ListExcel), rows.Count == 3
            && rows[0].Select(cell => cell.Value).SequenceEqual(ListHeader.Split(','))
            && rows.Skip(1).All(row => row.Length == 10)
            && (rows[1][1].Value, rows[1][2].Value) == ("Tour Nord", "Transporter 1")
            && (rows[2][1].Value, rows[2][2].Value) == ("Tour Süd", "Transporter 2"));
        checks.That("P2-K3", "Vorschau der Tourliste entspricht der Excel-Datei",
            PreviewMatches(export, rows.Select(row => row.Select(cell => cell.Value).ToArray()).ToList())
            && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltouren.xlsx");
    }

    private static async Task E9_DetailCsv(IServiceProvider services, Checks checks)
    {
        await Stock.AddPickup(services, "Muster Jonas", Stock.Eichenstrasse, 12, "", 10, 1, 3);
        await Stock.AddPickup(services, "Beispiel Erika", Stock.Ahornweg, 7, "b", 10, 2, 6, comment: Comment);
        await Stock.AddPickup(services, "Probe Lea", Stock.Ahornweg, 3, "", 10, 1, 3);
        await using var session = await Detail(services);
        var export = await Export(services, session, "CSV");
        var (_, rows) = await ReadCsv(export.File);
        checks.That("P2-E9", nameof(E9_DetailCsv), string.Join(",", rows[0]) == DetailHeader && rows.Count == 4 && rows.All(row => row.Length == 7)
            && rows.Skip(1).Select(row => row[1]).SequenceEqual(["Musterstadt | Ahornweg 3", "Musterstadt | Ahornweg 7b", "Musterstadt | Eichenstraße 12"])
            && rows.Skip(1).Select(row => row[2]).SequenceEqual(["Probe, Lea", "Beispiel, Erika", "Muster, Jonas"])
            && rows[2][4] == Comment);
        checks.That("P2-K3", "Vorschau des Tourdetails entspricht der CSV-Datei",
            PreviewMatches(export, rows) && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltour_tour-nord.csv");
    }

    private static async Task SeedContactPickups(IServiceProvider services, bool addComment = false)
    {
        var jonas = await Stock.AddPickup(services, "Muster Jonas", Stock.Eichenstrasse, 12, "", 10, 1, 3, comment: addComment ? Gate : "");
        await Store.Query(services, db => db.Registrations.Where(row => row.Id == jonas).ExecuteUpdateAsync(set => set.SetProperty(row => row.Mail, Mail)));
        await Stock.AddPickup(services, "Probe Lea", Stock.Ahornweg, 3, "", 10, 1, 3, phone: Phone);
    }

    private static async Task E10_DetailExcel(IServiceProvider services, Checks checks)
    {
        await SeedContactPickups(services);
        await using var session = await Detail(services);
        var export = await Export(services, session, "Excel");
        using (var workbook = SpreadsheetDocument.Open(export.File.FileStream, false))
        {
            var sheet = workbook.WorkbookPart!.WorksheetParts.Single().Worksheet;
            var errors = new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(workbook).Take(3).ToArray();
            checks.That("P2-K3", "Excel hat eine fixierte Kopfzeile und Filter für die ganze Tour",
                errors.Length == 0 && sheet.Descendants<Pane>().Single().State?.Value == PaneStateValues.Frozen
                && sheet.Descendants<AutoFilter>().Single().Reference?.Value == "A1:G3",
                string.Join(", ", errors.Select(e => e.Description)));
        }
        export.File.FileStream.Position = 0;
        var rows = ReadExcel(export.File);
        checks.That("P2-E10", nameof(E10_DetailExcel), string.Join(",", rows[0].Select(cell => cell.Value)) == DetailHeader && rows.Count == 3
            && rows.All(row => row.Length == 7) && (rows[1][2].Value, rows[1][5].Value) == ("Probe, Lea", Phone)
            && (rows[2][2].Value, rows[2][6].Value) == ("Muster, Jonas", Mail)
            && rows.Skip(1).All(row => row[3] == ("1", true)));
        checks.That("P2-K3", "Vorschau des Tourdetails entspricht der Excel-Datei",
            PreviewMatches(export, rows.Select(row => row.Select(cell => cell.Value).ToArray()).ToList())
            && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltour_tour-nord.xlsx");
    }

    private static async Task E11_DetailPdf(IServiceProvider services, Checks checks)
    {
        await SeedContactPickups(services, addComment: true);
        await using var session = await Detail(services);
        var export = await Export(services, session, "PDF");
        await using var file = export.File.FileStream;
        var text = PdfText.Read(file);
        string[] lines = ["Sammeltour: Tour Nord", "Fahrzeug: Transporter 1", "Fahrer: Fahrer, Paul", "Teamleiter: Leitung, Anna",
            "Team: Helfer, Ben; Helferin, Clara", "Anzahl: 2", "Musterstadt | Ahornweg 3, Probe, Lea, 1",
            $"Musterstadt | Eichenstraße 12, Muster, Jonas, 1, {Gate}", "Summe Bäume: 2"];
        var document = text.Replace(", ", " ").Replace(',', ' ');
        checks.That("P2-E11", nameof(E11_DetailPdf), InOrder(document, lines.Select(line => line.Replace(", ", " ")))
            && !text.Contains(Phone) && !text.Contains(Mail), text);
        checks.That("P2-K3", "PDF-Vorschau zeigt Kopf, erste Abholungen, Baumzahl und Dateiname des Ausdrucks und enthält keine Kontaktdaten",
            InOrder(export.Preview, lines) && !export.Preview.Contains("2 Stopps") && export.Count == 2 && export.Rows.Length == 2 && export.Name == export.File.FileDownloadName
            && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltour_tour-nord.pdf" && !export.Preview.Contains(Phone) && !export.Preview.Contains(Mail), export.Preview);

        await session.Click(session.Tree().ById("cover-open")!);
        await session.Type("CoverNumber", "04");
        await session.Type("CoverNotes", "Treffpunkt an Tor 7");
        await session.Click(session.Tree().ById("cover-save")!);
        var saved = await Download(services, session);
        await using var savedFile = saved.FileStream;
        var savedPages = PdfText.Pages(savedFile);
        checks.That("P2-K3", "Eigene Nummer und Hinweise werden nur auf dem Sammeltour-Deckblatt gespeichert",
            savedPages.Count == 2 && savedPages[0].Any(run => run.Text == "04")
            && savedPages[0].Any(run => run.Text == "Treffpunkt an Tor 7")
            && savedPages[1].All(run => !run.Text.Contains("Treffpunkt an Tor 7")));
        await session.Click(session.Tree().ById("cover-open")!);
        await session.Click(session.Tree().ById("cover-reset")!);
        await session.Click(session.Tree().ById("cover-reset")!);
        var reset = await Download(services, session);
        await using var resetFile = reset.FileStream;
        checks.That("P2-K3", "Zurücksetzen entfernt den individuellen Sammeltour-Hinweis",
            !PdfText.Read(resetFile).Contains("Treffpunkt an Tor 7") && session.Errors.Count == 0);

        var tour = new CollectionTourExport
        {
            Name = "Druckprobe",
            Registrations = Enumerable.Range(1, 50).Select(n => new RegistrationExport
            {
                Address = $"Waldweg {n}", Customer = "Test", TreeCount = 2,
                Comment = n == 50 ? "Letzter Stopp" : ""
            }).ToList()
        };
        var link = new TourPrintLink("https://example.org/einsatz#TESTABCD", new DateOnly(2027, 1, 9), "TESTABCD", "012345");
        await using var multi = new ExportService().CollectionToursToPDF(tour, link: link).FileStream;
        var runs = PdfText.Pages(multi);
        var pages = runs.Select(PdfText.LineText).ToArray();
        checks.That("P2-K3", "50 Adressen mit je zwei Bäumen zeigen nur die Baumzahl auf Deckblatt und Liste",
            pages[0].Contains("100 Bäume") && pages[1].Contains("Anzahl: 100 Bäume") &&
            !pages.Any(page => page.Contains("50 Stopps")), string.Join(" / ", pages));
        var lastAddress = runs[^1].Single(run => run.Text == "Waldweg 50");
        var note = runs[^1].Single(run => run.Text == "Letzter Stopp");
        checks.That("P2-K3", "Der Hinweis steht in einer eigenen Zeile unter der Adresse",
            note.Top > lastAddress.Top + 8 && Math.Abs(note.X - lastAddress.X) < 12);
        checks.That("P2-K3", "Nur das Deckblatt hat den Zugang, die folgenden Listen haben Spaltenköpfe und enden mit der Summe",
            pages.Length > 2 && pages[0].Contains("SAMMELTOUR") && pages[0].Contains("Druckprobe") && pages[0].Contains("Sicherheit")
            && pages.Skip(1).All(page => page.Contains("Druckprobe") && page.Contains("Adresse") && page.Contains("Hinweise"))
            && pages[0].Contains("012345") && pages[0].Contains("TESTABCD")
            && pages.Skip(1).All(page => !page.Contains("012345") && !page.Contains("TESTABCD"))
            && pages[^1].Contains("Letzter Stopp") && pages[^1].Contains("Summe Bäume: 100"));
    }

    private static async Task PrintedRoute(IServiceProvider services, Checks checks)
    {
        await Store.Query(services, async db =>
        {
            var street = await db.Streets.SingleAsync(s => s.Id == Stock.Ahornweg);
            street.Name = "Bahnhofstraße";
            street.ZipCode = "83278";
            street.City = "Traunstein";
            street.LowestHouseNumber = 1;
            return await db.SaveChangesAsync();
        });
        await Stock.AddPickup(services, "Erste Person", Stock.Ahornweg, 1, "", 10, 1, 3);
        await Stock.AddPickup(services, "Zweite Person", Stock.Ahornweg, 18, "", 10, 1, 3);
        await Stock.AddPickup(services, "Ohne Treffer", Stock.Eichenstrasse, 22, "", 10, 1, 3);
        var pin = await Stock.AddPickup(services, "Markierter Baum", Stock.Eichenstrasse, 38, "", 10, 1, 3);
        await Store.Query(services, async db =>
        {
            var entry = await db.Registrations.SingleAsync(r => r.Id == pin);
            entry.PickupLatitude = 47.869479;
            entry.PickupLongitude = 12.644659;
            return await db.SaveChangesAsync();
        });
        await using var session = await Detail(services);
        var export = await Export(services, session, "PDF");
        await using var pdf = export.File.FileStream;
        var pages = PdfText.Pages(pdf).Select(PdfText.LineText).ToArray();
        checks.That("P2-K3", "Routenkarte zwischen Deckblatt und Liste mit Straßenverlauf, markiertem Baum und offenem Kartenpunkt",
            pages.Length == 3 && pages[0].Contains("SAMMELTOUR") && pages[1].Contains("Route · Tour Nord")
            && pages[1].Contains("OpenStreetMap") && pages[1].Contains("vorgeschlagene Route")
            && pages[1].Contains("1 2 4 ") && pages[1].Contains(" m N START")
            && pages[1].Contains("Ohne Kartenpunkt · Nr. 3 –") && pages[1].Contains("Eichenstraße 38")
            && !pages[1].Contains("Erste Person") && !pages[1].Contains("Erste, Person") && pages[2].Contains("Erste, Person") && pages[2].Contains("Summe Bäume: 4")
            && export.Preview.Contains("1 ohne Kartenpunkt"), string.Join(" / ", pages));
    }

    private static async Task E12_EmptyCsv(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services, Stock.SuedId);
        var export = await Export(services, session, "CSV");
        var (raw, rows) = await ReadCsv(export.File);
        checks.That("P2-E12", nameof(E12_EmptyCsv), session.DialogNode<CollectionTourExportDialog>().Text()
            .Contains("Keine Zeilen. Die Datei enthält nur die Spaltenköpfe.") && export.Count == 0
            && rows.Count == 1 && (raw == DetailHeader || raw == DetailHeader + Environment.NewLine));
        await session.Choose("TourExportFormat", "PDF");
        var previewName = session.DialogNode<CollectionTourExportDialog>().ById("tour-export-filename")!.Text().Trim();
        var emptyPdf = await Download(services, session);
        checks.That("P2-K3", "Vorschau und PDF verwenden den Dateinamen sammeltour-tour-sued.pdf",
            previewName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltour_tour-sued.pdf" && emptyPdf.FileDownloadName == previewName, previewName);
        await using var stream = emptyPdf.FileStream;
        var text = PdfText.Read(stream);
        checks.That("P2-K3", "Leerer Ausdruck zeigt Tourkopf, Team und Summe 0",
            text.Contains("Sammeltour: Tour Süd") && text.Contains("Fahrzeug: Transporter 2") && text.Contains("Summe Bäume: 0"), text);
    }

    private static async Task StartCards(IServiceProvider services, Checks checks)
    {
        var west = await Store.Query(services, async db =>
        {
            var tour = new CollectionTourEntity { Id = "ex-tour-west", Name = "Tour West", TeamLeader = "Iris Leitung", Vehicle = "Transporter 3" };
            db.CollectionTours.Add(tour);
            await db.SaveChangesAsync();
            return tour;
        });
        await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 2, 6);
        await Stock.AddPickup(services, "Jonas Muster", Stock.Eichenstrasse, 12, "", 10, 1, 3);
        await Stock.AddPickup(services, "Karl Test", Stock.Birkenallee, 21, "", 10, 1, 3);
        await using var session = await UiSession.Start<ChristmasTreeManager.Components.Pages.Index>(services, "", signedIn: true);
        var expected = new[]
        {
            (Stock.NordId, "Tour Nord", "Leitung Anna", "Transporter 1", new[] { "3 Bäume" }),
            (Stock.SuedId, "Tour Süd", "", "Transporter 2", new[] { "1 Baum" }),
            (west.Id, west.Name, west.TeamLeader, west.Vehicle, new[] { "0 Bäume" })
        };
        var matches = Cards(session).Select(card => card.Attr("data-tour-id")).SequenceEqual(expected.Select(row => row.Item1))
            && expected.All(row =>
            {
                var card = Card(session, row.Item1);
                return Heading(card, "h3") == row.Item2 && card.Text().Contains($"Teamleitung: {row.Item3}")
                    && card.Text().Contains($"Fahrzeug: {row.Item4}") && Counts(card).SequenceEqual(row.Item5)
                    && session.PathOf(Link(card, "Tour öffnen")) == $"/collection-tours/{row.Item1}/registrations";
            });
        await session.Follow<RegistrationsForCollectionTour>(Link(Card(session, west.Id), "Tour öffnen"));
        var detail = session.PageNode<RegistrationsForCollectionTour>();
        checks.That("P2-K4", "Start zeigt alle gespeicherten Touren mit Team, Kennzahlen und ihren Detailpfaden; Tour West öffnet den Leerzustand",
            matches && Heading(detail, "h1") == west.Name && detail.Text().Contains("Dieser Tour ist noch keine Straße zugeordnet") && session.Errors.Count == 0, string.Join(" | ", session.Errors));
    }

    private static async Task DeleteAndRecheck(IServiceProvider services, Checks checks)
    {
        const string freeId = "ex-tour-frei";
        await Store.Query(services, async db =>
        {
            db.CollectionTours.Add(new CollectionTourEntity { Id = freeId, Name = "Tour Frei" });
            return await db.SaveChangesAsync();
        });
        await using var scope = services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ApplicationDbService>();
        var blocked = false;
        try { await service.DeleteCollectionTour(Stock.SuedId); }
        catch (CollectionTourHasStreetsException ex) { blocked = ex.Streets.SequenceEqual(["Birkenallee", "Kastanienweg"]); }

        await using var session = await UiSession.Start<EditCollectionTour>(services, $"collection-tour/edit/{freeId}", signedIn: true);
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 1, "Bestätigung");
        await session.ClickWithoutWaiting(session.NativeButton("Abbrechen"));
        await session.WaitFor(() => session.Js.LastFocus == "delete-tour", "Fokus nach Abbruch");
        var retained = await Store.Query(services, db => db.CollectionTours.AnyAsync(tour => tour.Id == freeId));
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 2, "Bestätigung nach erneutem Öffnen");
        await Store.Query(services, db => db.Streets.Where(street => street.Id == Stock.Lindenstrasse)
            .ExecuteUpdateAsync(set => set.SetProperty(street => street.CollectionTourId, freeId)));
        await session.ClickWithoutWaiting(session.NativeButton("Tour löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 3, "Sperre nach geänderter Zuordnung");
        var rechecked = session.OpenedDialogs.Last() == "Tour kann nicht gelöscht werden"
            && session.Tree().All(node => node.Attr("role") == "dialog").Single().Text().Contains("Lindenstraße")
            && await Store.Query(services, db => db.Streets.AnyAsync(street => street.Id == Stock.Lindenstrasse && street.CollectionTourId == freeId));
        await session.ClickWithoutWaiting(session.NativeButton("Schließen"));
        await session.WaitFor(() => !session.Tree().All(node => node.Attr("role") == "dialog").Any(), "Sperre geschlossen");
        await Store.Query(services, db => db.Streets.Where(street => street.Id == Stock.Lindenstrasse)
            .ExecuteUpdateAsync(set => set.SetProperty(street => street.CollectionTourId, (string?)null)));
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 4, "Bestätigung der freien Tour");
        await session.ClickWithoutWaiting(session.NativeButton("Tour löschen"));
        await session.WaitFor(() => session.Nav.Uri.EndsWith("/collection-tours"), "Löschung öffnet die Tourliste");
        var gone = !await Store.Query(services, db => db.CollectionTours.AnyAsync(tour => tour.Id == freeId));
        checks.That("P2-K1", "Direkter Dienst schützt belegte Tour; Abbruch erhält freie Tour, neue Zuordnung sperrt sie, bestätigte freie Tour wird gelöscht",
            blocked && retained && rechecked && gone && session.Errors.Count == 0, session.ErrorText);
    }

    private static async Task AccessibilityAndLinks(IServiceProvider services, Checks checks)
    {
        await using var form = await UiSession.Start<AddCollectionTour>(services, "collection-tour/add", signedIn: true);
        await form.Submit("ctm-tour-form");
        var fields = form.PageNode<AddCollectionTour>().All(node => node.Name == "input").ToList();
        var missing = form.Tree().ById("tour-name-error");
        await using var session = await List(services);
        await session.ClickWithoutWaiting(session.NativeButton("Exportieren"));
        await session.WaitFor(session.DialogOpen<CollectionTourExportDialog>, "Exportdialog öffnet sich");
        var labelled = session.LabelOf("tour-export-format") == "Format";
        var esc = await session.EscapeRadzenDialog();
        await session.WaitFor(() => session.Js.LastFocus == "tour-export", "Fokus zurück auf Exportieren");
        var css = File.ReadAllText(Path.Combine("src", "ChristmasTreeManager", "wwwroot", "css", "site.css"));
        var methods = typeof(ExportController).GetMethods().Where(method => method.GetCustomAttributes<HttpGetAttribute>()
            .Any(attribute => attribute.Template?.TrimStart('/').StartsWith("export/collectiontours", StringComparison.Ordinal) == true)).ToList();
        checks.That("P2-K5", "Formularfelder beschriftet, Feldfehler als Alarm, Fokusaufrufe, Smartphone-Karten im CSS und weiterhin dieselben Downloadpfade",
            fields.Count == 5 && fields.All(input => form.LabelOf(input.Attr("id")!) is not null)
            && missing?.Attr("role") == "alert" && form.Js.LastFocus == "tour-name" && labelled && esc
            && session.Js.LastFocus == "tour-export" && css.Contains("min-height: 44px") && css.Contains("\"address trees\"")
            && methods.Count == 5 && methods.All(method => method.GetCustomAttributes<HttpGetAttribute>().Count() == 2)
            && new[] { typeof(CollectionTours), typeof(AddCollectionTour), typeof(EditCollectionTour), typeof(RegistrationsForCollectionTour), typeof(EditRegistration) }
                .All(page => page.IsDefined(typeof(AuthorizeAttribute))), form.ErrorText + session.ErrorText);

        await using var detail = await Detail(services, "unbekannt");
        var page = detail.PageNode<RegistrationsForCollectionTour>();
        checks.That("P2-K2", "Unbekannte Tour zeigt einen Rückweg zur Liste",
            Heading(page, "h1") == "Tour wurde nicht gefunden" && detail.PathOf(Link(page, "Alle Touren")) == "/collection-tours");

        await using var scope = services.CreateAsyncScope();
        await using var renderer = new PilotRenderer(scope.ServiceProvider);
        var component = await renderer.RenderRoot<RegistrationsForCollectionTour>(new() { ["collectionTourId"] = Stock.NordId });
        await renderer.SetParameters(component, new() { ["collectionTourId"] = Stock.SuedId });
        var south = await renderer.Tree(component);
        checks.That("P2-K2", "Das bereits geöffnete Detail lädt bei einer neuen Tour-ID den neuen Bestand",
            Heading(south, "h1") == "Tour Süd" && south.Text().Contains("Auf dieser Tour gibt es noch keine Abholungen") && renderer.Errors.Count == 0);
    }

    private static async Task StableTourOrder(IServiceProvider services, Checks checks)
    {
        const string otherStreet = "ex-st-ahornweg-west";
        await Store.Query(services, async db =>
        {
            db.Streets.Add(new StreetEntity
            {
                Id = otherStreet,
                Name = "Ahornweg",
                City = "Probedorf",
                ZipCode = "99999",
                District = "West",
                CollectionTourId = Stock.NordId,
                CollectionTourOrderNumber = 1
            });
            return await db.SaveChangesAsync();
        });
        var streetSecond = await Stock.AddPickup(services, "Nora Probe", otherStreet, 1, "", 10, 1, 3);
        var numberLater = await Stock.AddPickup(services, "Ben Probe", Stock.Ahornweg, 7, "b", 10, 1, 3);
        var firstSameNumber = await Stock.AddPickup(services, "Clara Probe", Stock.Ahornweg, 7, "a", 10, 1, 3);
        var secondSameNumber = await Stock.AddPickup(services, "Dora Probe", Stock.Ahornweg, 7, "a", 10, 1, 3);
        const string multilineComment = "Baum liegt am Tor.\nDie Einfahrt bleibt frei.";
        var numberFirst = await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 1, 3, comment: multilineComment);
        var expected = new[] { numberFirst }.Concat(new[] { firstSameNumber, secondSameNumber }.Order(StringComparer.Ordinal))
            .Concat([numberLater, streetSecond]);
        await using var session = await Detail(services);
        var groups = session.PageNode<RegistrationsForCollectionTour>().All(node => node.HasClass("ctm-tour-street")).ToList();
        var cardIds = groups.SelectMany(group => group.All(node => node.HasClass("ctm-tour-pickup"))).Select(card => card.Attr("data-pickup-id"));
        var export = await Export(services, session, "CSV");
        var (_, rows) = await ReadCsv(export.File);
        var commentCell = export.Rows[0].Children.Where(cell => cell.Name == "td").ElementAt(4);
        var css = File.ReadAllText("src/ChristmasTreeManager/wwwroot/css/site.css");
        checks.That("P2-K3", "Die Tabellenvorschau bewahrt den Zeilenumbruch des CSV-Kommentars",
            commentCell.Text() == multilineComment && PreviewMatches(export, rows)
            && Regex.IsMatch(css, @"\.ctm-tour-export-preview td\s*\{[^}]*white-space:\s*pre-wrap\s*;"));
        checks.That("P2-K2", "Gleichnamige Straßen bleiben getrennt; Zusatz und ID lösen Gleichstände in Karten und CSV gleich auf",
            groups.Select(group => Heading(group, "h2")).SequenceEqual(["Ahornweg", "Ahornweg"])
            && cardIds.SequenceEqual(expected) && rows.Skip(1).Select(row => row[0]).SequenceEqual(expected));
        checks.That("P2-K3", "Ein Kommentar mit Zeilenumbruch bleibt in CSV ein einziges Feld",
            rows[1].Length == 7 && rows[1][4] == multilineComment);
    }

    private static void CheckStickyActions(Node page, Checks checks, string title)
    {
        var css = File.ReadAllText("src/ChristmasTreeManager/wwwroot/css/site.css");
        checks.That("P2-K5", $"{title}: Speichern verwendet die mobile Leiste über der Navigation",
            page.All(node => node.HasClass("ctm-form-actions") && node.HasClass("sticky"))
                .Any(bar => bar.All(node => node.Name == "button" && node.Attr("type") == "submit")
                    .Any(button => (button.Text().Trim() == "Speichern" || button.IsButton("Speichern"))))
            && Regex.IsMatch(css, @"@media \(max-width: 820px\)\s*\{(?:(?!@media)[\s\S])*?\.ctm-form-actions\.sticky\s*\{[^}]*position:\s*sticky;\s*bottom:\s*calc\(65px \+ env\(safe-area-inset-bottom\)\)"));
    }

    private static async Task TourPositionAndIsolation(IServiceProvider services, Checks checks)
    {
        await Store.Query(services, db => db.Streets.Where(street => street.Id == Stock.Eichenstrasse)
            .ExecuteUpdateAsync(set => set.SetProperty(street => street.CollectionTourOrderNumber, 0u)));
        var ahorn = await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 1, 3);
        var eiche = await Stock.AddPickup(services, "Jonas Muster", Stock.Eichenstrasse, 12, "", 10, 1, 3);
        var south = await Stock.AddPickup(services, "Karl Test", Stock.Birkenallee, 21, "", 10, 2, 6);
        string[] ids = [eiche, ahorn];
        string[] addresses = ["Musterstadt | Eichenstraße 12", "Musterstadt | Ahornweg 3"];

        await using var session = await Detail(services);
        var page = session.PageNode<RegistrationsForCollectionTour>();
        var cards = page.All(node => node.HasClass("ctm-tour-pickup"));
        var actualIds = cards.Select(card => card.Attr("data-pickup-id"));
        checks.That("P2-K2", "Tourposition geht vor Straßenname; das Detail enthält nur Abholungen der eigenen Tour",
            actualIds.SequenceEqual(ids) && cards.Select(card => Heading(card, "h3")).SequenceEqual(addresses)
            && Counts(page).SequenceEqual(["2 Bäume"]));

        var csv = await Export(services, session, "CSV");
        var (_, csvRows) = await ReadCsv(csv.File);
        checks.That("P2-K3", "CSV und Vorschau folgen der Tourposition und schließen die Gegentour aus",
            PreviewMatches(csv, csvRows) && csvRows.Skip(1).Select(row => (row[0], row[1])).SequenceEqual(ids.Zip(addresses)));

        var excel = await Export(services, session, "Excel", openDialog: false);
        var excelRows = ReadExcel(excel.File).Select(row => row.Select(cell => cell.Value).ToArray()).ToList();
        checks.That("P2-K3", "Excel und Vorschau folgen der Tourposition und schließen die Gegentour aus",
            PreviewMatches(excel, excelRows) && excelRows.Skip(1).Select(row => (row[0], row[1])).SequenceEqual(ids.Zip(addresses)));

        var pdf = await Export(services, session, "PDF", openDialog: false);
        await using var stream = pdf.File.FileStream;
        var print = PdfText.Read(stream);
        checks.That("P2-K3", "PDF und Vorschau folgen der Tourposition und schließen die Gegentour aus",
            pdf.Count == 2 && pdf.Rows.Length == 2 && InOrder(pdf.Preview, addresses) && InOrder(print, addresses)
            && print.Contains("Summe Bäume: 2") && pdf.Preview.Contains("Summe Bäume: 2")
            && new[] { south, "Birkenallee", "Karl Test", "Test, Karl" }.All(other => !pdf.Preview.Contains(other) && !print.Contains(other)));
    }

    private static async Task EmptyExcel(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services, Stock.SuedId);
        var export = await Export(services, session, "Excel");
        var rows = ReadExcel(export.File);
        checks.That("P2-K3", "Leeres Tourdetail liefert eine gültige Excel-Datei mit genau sieben Kopfzellen",
            rows.Count == 1 && rows[0].Select(cell => cell.Value).SequenceEqual(DetailHeader.Split(','))
            && export.Count == 0 && export.Rows.Length == 0 && export.Name == export.File.FileDownloadName);
    }

    private static async Task ExportAuthentication(IServiceProvider services, Checks checks)
    {
        await SeedContactPickups(services);
        var connection = await Store.Query(services, db => Task.FromResult(db.Database.GetConnectionString()));
        var builder = WebApplication.CreateBuilder();
        var server = new PilotHttpServer();
        builder.Services.AddSingleton<IServer>(server);
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(ExportController).Assembly);
        // Wie in Program.cs: Die Dateiadressen antworten ohne Anmeldung mit 401 statt mit einer Weiterleitung.
        builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme, ProtectedAddresses.UseStatusCodes);
        builder.Services.AddAuthorization();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
        builder.Services.AddDbContext<IdentityDbContext>(options => options.UseSqlite(connection));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<AccessService>();
        builder.Services.AddScoped<ApplicationDbService>();
        builder.Services.AddScoped<ExportService>();
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<ProtectedAddresses>();
        app.MapControllers();
        await app.StartAsync();

        var options = app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "Pilot")], IdentityConstants.ApplicationScheme);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), IdentityConstants.ApplicationScheme);
        var cookie = options.TicketDataFormat.Protect(ticket);
        foreach (var endpoint in new[] { "/export/collectiontours/csv", "/export/collectiontours/excel",
            $"/export/collectiontours/{Stock.NordId}/registrations/csv", $"/export/collectiontours/{Stock.NordId}/registrations/excel",
            $"/export/collectiontours/{Stock.NordId}/registrations/pdf" })
        {
            foreach (var path in new[] { endpoint, $"{endpoint}(fileName='probe')" })
            {
                var anonymous = await server.Get(path);
                var signedIn = await server.Get(path, $"{options.Cookie.Name}={cookie}");
                checks.That("P2-K5", $"HTTP-Download verlangt Anmeldung: {path}",
                    anonymous.StatusCode == StatusCodes.Status401Unauthorized
                    && anonymous.Disposition.Length == 0 && anonymous.Size == 0 && signedIn.StatusCode == StatusCodes.Status200OK
                    && signedIn.Disposition.StartsWith("attachment;", StringComparison.Ordinal) && signedIn.Size > 0,
                    $"Ohne Anmeldung: {anonymous.StatusCode}, angemeldet: {signedIn.StatusCode}");
            }
        }
        await app.StopAsync();
    }

    private static async Task FindToursAndPickups(IServiceProvider services, Checks checks)
    {
        await Store.Query(services, async db =>
        {
            var nord = await db.CollectionTours.SingleAsync(tour => tour.Id == Stock.NordId);
            nord.CreatedBy = "Erika Erfasst";
            nord.UpdatedBy = "Arno Geändert";
            nord.CreatedAt = new DateTime(2026, 8, 2);
            nord.UpdatedAt = new DateTime(2026, 12, 8);
            for (var i = 0; i < 50; i++)
                db.CollectionTours.Add(new CollectionTourEntity { Id = $"ex-tour-west-{i}", Name = $"Tour West {i:D2}" });
            return await db.SaveChangesAsync();
        });
        await using var list = await List(services);
        IEnumerable<Node> TourRows() => list.PageNode<CollectionTours>().All(node => node.Attr("data-tour-id") is not null);
        var nord = TourRows().First();
        if (list.PageNode<CollectionTours>().ById("tour-search") is null)
        {
            checks.Fail("P2-K2", "Tourfilter fehlt");
        }
        else
        {
            var audit = await Store.Query(services, db => db.CollectionTours.Where(tour => tour.Id == Stock.NordId)
                .Select(tour => new { tour.CreatedAt, tour.UpdatedAt }).SingleAsync());
            var paged = TourRows().Count() == 50;
            await list.ClickWithoutWaiting(list.NativeButton("Weiter"));
            paged &= TourRows().Count() == 2 && TourRows().First().Text().Contains("Tour West 48");
            await list.Type("TourSearch", "arno geändert");
            checks.That("P2-K2", "Tourliste zeigt Auditdaten, blättert und filtert nach Änderungsangaben",
                paged && list.LabelOf("tour-search") == "Sammeltouren suchen"
                && TourRows().Single().Attr("data-tour-id") == Stock.NordId
                && new[] { "Erika Erfasst", "Arno Geändert", audit.CreatedAt.ToString(), audit.UpdatedAt.ToString() }.All(value => nord.Text().Contains(value)));
            var export = await Export(services, list, "CSV");
            var (_, rows) = await ReadCsv(export.File);
            checks.That("P2-K3", "Tourlistenexport umfasst trotz Suche und Seitenwechsel alle Touren",
                export.Count == 52 && PreviewMatches(export, rows));
        }

        await SeedContactPickups(services);
        await using var detail = await Detail(services);
        var page = detail.PageNode<RegistrationsForCollectionTour>();
        if (page.ById("tour-pickup-search") is null)
        {
            checks.Fail("P2-K2", "Abholfilter fehlt");
            return;
        }
        await detail.Type("TourPickupSearch", Mail.ToUpperInvariant());
        var shown = detail.PageNode<RegistrationsForCollectionTour>().All(node => node.HasClass("ctm-tour-pickup")).Single();
        checks.That("P2-K2", "Abholungen bleiben in Karten nach E-Mail auffindbar und zeigen die Adresse und E-Mail",
            detail.LabelOf("tour-pickup-search") == "Abholungen dieser Tour suchen"
            && shown.Text().Contains(Mail) && shown.Text().Contains("Eichenstraße 12"));
        await detail.Type("TourPickupSearch", "unbekannt");
        checks.That("P2-K2", "Tourdetail meldet eine Suche ohne Treffer", detail.PageNode<RegistrationsForCollectionTour>().Text()
            .Contains("Keine Abholung gefunden"));
        var unfiltered = await Export(services, detail, "CSV");
        var (_, downloads) = await ReadCsv(unfiltered.File);
        checks.That("P2-K3", "Tourdatei und Vorschau enthalten trotz Suche alle Abholungen in Fahrreihenfolge",
            PreviewMatches(unfiltered, downloads) && downloads.Skip(1).Select(row => row[2]).SequenceEqual(["Probe, Lea", "Muster, Jonas"]));
    }

    private sealed record ExportRun(FileStreamResult File, string Name, int Count, string Preview, Node[] Rows);

    private static async Task<ExportRun> Export(IServiceProvider services, UiSession session, string format, bool openDialog = true)
    {
        if (openDialog)
        {
            await session.ClickWithoutWaiting(session.NativeButton("Exportieren"));
            await session.WaitFor(session.DialogOpen<CollectionTourExportDialog>, "Exportdialog öffnet sich");
        }
        await session.Choose("TourExportFormat", format);
        var tree = session.DialogNode<CollectionTourExportDialog>();
        var name = tree.ById("tour-export-filename")!.Text().Trim();
        var count = int.Parse(tree.ById("tour-export-count")!.Text().Trim(), CultureInfo.InvariantCulture);
        var preview = tree.ById("tour-export-preview")!;
        return new(await Download(services, session), name, count, preview.Text().Trim(),
            preview.All(node => node.HasClass("ctm-tour-export-row")).ToArray());
    }

    private static async Task<FileStreamResult> Download(IServiceProvider services, UiSession session)
    {
        var path = session.PathOf(Link(session.DialogNode<CollectionTourExportDialog>(), "Datei herunterladen"))!;
        var endpoint = path.TrimStart('/');
        var candidates = typeof(ExportController).GetMethods()
            .SelectMany(method => method.GetCustomAttributes<HttpGetAttribute>().Select(route => (Method: method, Template: route.Template?.TrimStart('/'))))
            .Where(item => item.Template is not null
                && Regex.IsMatch(endpoint, "^" + Regex.Escape(item.Template).Replace(@"\{collectionTourId}", "([^/]+)") + "$"))
            .ToList();
        var (method, template) = candidates.Single();
        var parameters = template!.Contains("{collectionTourId}") ? new object?[] { endpoint.Split('/')[2], null } : [null];
        await using var scope = services.CreateAsyncScope();
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService(), scope.ServiceProvider.GetRequiredService<AccessService>())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        return (FileStreamResult)await (Task<IActionResult>)method.Invoke(controller, parameters)!;
    }

    private static bool PreviewMatches(ExportRun export, List<string[]> rows)
    {
        var previewRows = export.Rows.Select(row => row.Children.Where(cell => cell.Name == "td").Select(cell => cell.Text().Trim()).ToArray());
        var expected = rows.Skip(1).Take(3).ToList();
        return export.Name == export.File.FileDownloadName && export.Count == rows.Count - 1 && export.Rows.Length == expected.Count
            && previewRows.Zip(expected).All(pair => pair.First.SequenceEqual(pair.Second));
    }

    public static async Task<(string Raw, List<string[]> Rows)> ReadCsv(FileStreamResult file)
    {
        using var reader = new StreamReader(file.FileStream);
        var raw = await reader.ReadToEndAsync();
        using var parser = new Microsoft.VisualBasic.FileIO.TextFieldParser(new StringReader(raw));
        parser.SetDelimiters(",");
        parser.TrimWhiteSpace = false;
        var rows = new List<string[]>();
        while (!parser.EndOfData) rows.Add(parser.ReadFields()!);
        return (raw, rows);
    }

    public static List<(string Value, bool IsNumber)[]> ReadExcel(FileStreamResult file)
    {
        using var stream = file.FileStream;
        using var document = SpreadsheetDocument.Open(stream, false);
        return document.WorkbookPart!.WorksheetParts.Single().Worksheet.Descendants<DocumentFormat.OpenXml.Spreadsheet.Row>()
            .Select(row => row.Elements<DocumentFormat.OpenXml.Spreadsheet.Cell>()
                .Select(cell => (cell.CellValue!.Text, cell.DataType?.Value == CellValues.Number)).ToArray())
            .ToList();
    }

    private static bool InOrder(string text, IEnumerable<string> values)
    {
        var offset = 0;
        foreach (var value in values)
        {
            var position = text.IndexOf(value, offset, StringComparison.Ordinal);
            if (position < 0) return false;
            offset = position + value.Length;
        }
        return true;
    }
}

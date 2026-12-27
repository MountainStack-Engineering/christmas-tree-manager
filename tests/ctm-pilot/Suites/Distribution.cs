// Übergibt HTTP-Anfragen ohne Netzwerkverbindung an die echte ASP.NET-Core-Pipeline.
/// <summary>
/// Zettelverteilung aus Paket P4 (Issue #19): die Beispiele P4-E1 bis P4-E11 und die Kriterien P4-K1 bis P4-K4. Jeder Fall läuft
/// auf einer eigenen frischen SQLite-Datenbank mit dem freigegebenen Testbestand: Zettel West (Jugendgruppe A) mit Ahornweg
/// (40 Zettel), Eichenstraße (35) und Birkenallee (25), Zettel Ost (Jugendgruppe B) mit Kastanienweg (30), die Lindenstraße
/// ohne Zetteltour. Der Test bedient die gerenderten Seiten und lädt jede Datei über die Adresse, die der Exportdialog nennt.
/// </summary>
static class DistributionExamples
{
    private const string ListHeader = "Id,Name,Staff,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt";
    private const string StreetHeader = "Id,ZipCode,City,District,Name,DisplayName,LowestHouseNumber,HighestHouseNumber,DistributionTourId,DistributionTourFormCount,CollectionTourId,CollectionTourOrderNumber,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt";
    private const int StreetId = 0, StreetName = 4, StreetDisplayName = 5, StreetTourId = 8, StreetForms = 9, StreetCollectionTourId = 10;
    private const string SuedId = "p4-zettel-sued";
    private const string SuedName = "Zettel Süd";
    private const string EmptyDetail = "Dieser Tour ist noch keine Straße zugeordnet";
    private const string NameMessage = "Bitte Tournamen angeben.";
    private const string ListAddress = "http://localhost/distribution-tours";

    public static async Task Run(Checks checks, TestMailbox mailbox)
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var mailsBefore = mailbox.Messages.Count;
        foreach (var (test, name) in new (Func<IServiceProvider, Checks, Task> Test, string Name)[]
        {
            (FlyerFeedback, "Rückmeldungen"), (P4_E1_CreateTour, "P4-E1"), (P4_E2_EditStaff, "P4-E2"), (P4_E3_AssignStreetInStreetForm, "P4-E3"), (P4_E4_DetailTable, "P4-E4"),
            (P4_E5_BlockedDelete, "P4-E5"), (P4_E6_ListCsv, "P4-E6"), (P4_E7_ListExcel, "P4-E7"), (P4_E8_DetailPdf, "P4-E8"),
            (P4_E9_DetailCsv, "P4-E9"), (P4_E10_DetailExcel, "P4-E10"), (P4_E11_EmptyPdf, "P4-E11"),
            (ListDetailAndEmptyStates, "Liste, Detail und Leerzustände, P4-K1, P4-K2"), (FormMessagesAndGuards, "Formular, P4-K1"),
            (DeleteFreeTourAndRecheck, "Löschen, P4-K1"), (OneOrderEverywhere, "eine Reihenfolge für alle Ausgaben, P4-K2, P4-K3"),
            (ExportRules, "Exportregeln, P4-K3"), (DownloadsOverHttp, "Downloads über HTTP, P4-K3, P4-K4"), (SharedRules, "gemeinsame Regeln, P4-K4")
        })
        {
            await Store.Run(checks, $"Zettelverteilung: {name}", async (services, databaseWasNew) =>
            {
                if (!databaseWasNew) throw new InvalidOperationException("Der Abschnitt braucht eine frische Datenbank.");
                await Stock.SeedApprovedStock(services);
                await test(services, checks);
            });
        }

        // G5: Die Abschnitte liefen auf frischen SQLite-Datenbanken mit dem Test-Postfach; keiner hat eine E-Mail ausgelöst.
        foreach (var (test, name) in new (Func<IServiceProvider, Checks, Task> Test, string Name)[]
        {
            (CombinedPdfPreview, "Vorschau und Seiten des Sammeldrucks"),
            (CombinedPdfEmpty, "Sammeldruck ohne druckbare Tour"),
            (CombinedPdfReview, "Formatwechsel, Ladefehler und große Zettelsummen"),
            (CombinedPdfVolume, "Zeitprobe mit 28 Touren und 450 Straßen")
        })
        {
            var elapsed = Stopwatch.StartNew();
            await Store.Run(checks, $"Zettelverteilung: {name}", (services, _) => test(services, checks));
            Console.WriteLine($"Zetteltouren-PDF – {name}: {elapsed.Elapsed.TotalMilliseconds:F0} ms");
        }

        checks.That("P4-K4", "G5: Kein Ablauf der Zettelverteilung hat eine E-Mail ausgelöst; das Test-Postfach ist unverändert",
            mailbox.Messages.Count == mailsBefore, $"vorher={mailsBefore}, nachher={mailbox.Messages.Count}");
    }

    private const string CombinedPdfAddress = "/export/distributiontours/pdf";

    private static async Task<Node> OpenListExport(UiSession session)
    {
        await session.ClickWithoutWaiting(session.NativeButton("Exportieren"));
        await session.WaitFor(() => session.DialogOpen<DistributionTourExportDialog>()
            && session.Tree().ById("tour-export-format") is { } format && !format.Attributes.ContainsKey("disabled"), "Exportdialog öffnet sich");
        return session.DialogNode<DistributionTourExportDialog>();
    }

    private static async Task CombinedPdfPreview(IServiceProvider services, Checks checks)
    {
        await AddTour(services, "p4-skip", "Kein Austragen", "");
        await AddTour(services, "p4-pdf-z", "Beispiel A", "Beispielteam Z");
        await AddTour(services, "p4-pdf-a", "Beispiel A", "Beispielteam A");
        await AddTour(services, "p4-pdf-b", "Beispiel B", "Beispielteam B");
        await AddTour(services, "p4-pdf-empty", "Beispiel ohne Straßen", "Beispielteam ohne Straßen");
        await Store.Query(services, async db =>
        {
            db.Streets.AddRange(
                PdfStreet(1, "p4-pdf-z", 12),
                PdfStreet(2, "p4-pdf-a", 0),
                PdfStreet(3, "p4-pdf-b", 7),
                PdfStreet(4, null, 25), PdfStreet(5, "p4-skip", 0));
            return await db.SaveChangesAsync();
        });

        await using var list = await List(services);
        var dialog = await OpenListExport(list);
        var link = dialog.All(n => n.Name == "a").SingleOrDefault();
        string? href = link is null ? null : list.PathOf(link);
        checks.That("P4-K3", "Sammeldruck vorausgewählt: Vorschau nennt drei druckbare Touren, 19 Zettel und drei Hinweise auf Lücken",
            dialog.ById("tour-export-format")?.Attr("value") == "pdf"
            && dialog.ById("cover-open") == null && Part(dialog, "tour-export-count") == "3" && Part(dialog, "tour-export-sum") == "19"
            && Part(dialog, "tour-export-empty-tours")?.Contains("1 Tour ohne Straßen") == true
            && Part(dialog, "tour-export-zero-forms")?.Contains("1 Tour mit 0 Zetteln") == true
            && Part(dialog, "tour-export-unassigned-streets")?.Contains("1 Straße") == true
            && Part(dialog, "tour-export-preview")?.Contains("Beispiel A") == true
            && Part(dialog, "tour-export-preview")?.Contains("Beispiel B") == true
            && Part(dialog, "tour-export-filename") == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.pdf"
            && href == CombinedPdfAddress && list.Errors.Count == 0, Plain(dialog));
        if (href != CombinedPdfAddress) return;

        var file = await Download(services, href);
        using var stream = file.FileStream;
        var pages = PdfText.Pages(stream);
        var expected = new[] { "p4-pdf-a", "p4-pdf-z", "p4-pdf-b" };
        var singlePages = new List<List<PdfText.Run>>();
        foreach (var id in expected)
        {
            var single = await Download(services, $"/export/distributiontours/{id}/streets/pdf");
            using var singleStream = single.FileStream;
            singlePages.Add(PdfText.Pages(singleStream).Single());
        }
        checks.That("P4-K3", "Sammeldruck: genau eine Seite pro kurzer Tour nach Name und ID, einschließlich der Nulltour, mit denselben Texten und Positionen wie im Einzel-PDF",
            pages.Count == expected.Length && pages.Zip(singlePages).All(pair => pair.First.SequenceEqual(pair.Second))
            && pages[0].Count(run => run.Text == "Summe Zettel: 0") == 2 && file.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.pdf",
            Shown(pages.Select(page => string.Join(" ", page.Select(run => run.Text)))));
    }

    private static async Task CombinedPdfEmpty(IServiceProvider services, Checks checks)
    {
        await Store.Query(services, async db =>
        {
            db.Streets.Add(PdfStreet(1, null, 25));
            return await db.SaveChangesAsync();
        });
        foreach (var hasEmptyTour in new[] { false, true })
        {
            if (hasEmptyTour) await AddTour(services, "p4-pdf-empty", "Beispiel ohne Straßen", "");
            await using var list = await List(services);
            var dialog = await OpenListExport(list);
            checks.That("P4-K3", $"Kein Sammeldruck, wenn {(hasEmptyTour ? "alle Touren ohne Straßen sind" : "keine Tour vorhanden ist")}",
                Part(dialog, "tour-export-no-print")?.Contains("Keine druckbare Zetteltour") == true
                && Part(dialog, "tour-export-unassigned-streets")?.Contains("1 Straße") == true
                && !dialog.All(n => n.Name == "a").Any() && list.Errors.Count == 0, Plain(dialog));
        }
    }

    private static StreetEntity PdfStreet(int number, string? tourId, int forms) => new()
    {
        Id = $"p4-pdf-street-{number:D3}", Name = $"Beispielweg {number:D3}", City = "Musterort",
        District = "Mitte", ZipCode = "99999", DistributionTourId = tourId, DistributionTourFormCount = (uint)forms
    };

    private static async Task CombinedPdfReview(IServiceProvider services, Checks checks)
    {
        string[] ids = ["p4-summe-a", "p4-summe-b", "p4-summe-c", "p4-summe-d", "p4-summe-e"];
        for (var i = 0; i < ids.Length; i++) await AddTour(services, ids[i], $"Beispieltour {i + 1}", "Musterteam");
        await Store.Query(services, async db =>
        {
            db.Streets.AddRange(PdfStreet(1, ids[0], 1025), PdfStreet(2, ids[1], 2345),
                PdfStreet(3, ids[1], 5000), PdfStreet(4, ids[1], 5000),
                PdfStreet(5, ids[2], 1), PdfStreet(6, ids[3], 1), PdfStreet(7, ids[4], 1));
            return await db.SaveChangesAsync();
        });

        await using var list = await List(services);
        var (reached, release) = QueryPause.Instance.Arm(sql => sql.Contains("SUM(", StringComparison.OrdinalIgnoreCase),
            new InvalidOperationException("Synthetischer Ausfall der PDF-Vorschau"));
        try
        {
            var button = list.NativeButton("Exportieren");
            await list.ClickWithoutWaiting(button);
            await reached.WaitAsync(TimeSpan.FromSeconds(30));
            await list.ClickWithoutWaiting(button);
            checks.That("P4-K3", "Zwei Klicks während der PDF-Vorschau öffnen genau einen Dialog",
                list.OpenedDialogs.Count == 1, $"{list.OpenedDialogs.Count} Dialoge");
        }
        finally
        {
            release();
            QueryPause.Instance.Disarm();
        }

        await list.WaitFor(() => list.Tree().ById("tour-export-preview-error") is not null, "Fehlermeldung im Exportdialog");
        var failed = list.DialogNode<DistributionTourExportDialog>();
        checks.That("P4-K3", "Ein Ladefehler zeigt eine Meldung und lässt die Formatauswahl ohne PDF-Download bedienbar",
            failed.ById("tour-export-format") is { } format && !format.Attributes.ContainsKey("disabled")
            && !failed.All(node => node.Name == "a").Any() && list.Errors.Count == 0, Plain(failed));

        var csv = await Export(services, list, "CSV", openDialog: false);
        var (_, csvRows) = await Csv(csv);
        checks.That("P4-K3", "Nach dem Fehler der PDF-Vorschau liefert der Wechsel auf CSV alle fünf Touren",
            csv.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.csv" && csvRows.Skip(1).Select(row => row[0]).SequenceEqual(ids), csv.Name);

        var pdf = await Export(services, list, "PDF", openDialog: false);
        var dialog = list.DialogNode<DistributionTourExportDialog>();
        checks.That("P4-K3", "Beim Wechsel zurück auf PDF zeigt die Vorschau drei von fünf Touren und überspringt den Hinweis für 0 unzugeordnete Straßen",
            pdf.Href == CombinedPdfAddress && pdf.Count == 5 && pdf.Rows.Length == 3
            && Part(dialog, "tour-export-more") == "… und 2 weitere Touren."
            && dialog.ById("tour-export-preview-error") is null && dialog.ById("tour-export-unassigned-streets") is null,
            Plain(dialog));

        var switchedCsv = await Export(services, list, "CSV", openDialog: false);
        using (switchedCsv.File.FileStream)
            checks.That("P4-K3", "Nach erfolgreicher PDF-Vorschau wechselt die Liste wieder auf CSV",
                switchedCsv.Href == "/export/distributiontours/csv", switchedCsv.Href);
        var switchedPdf = await Export(services, list, "PDF", openDialog: false);
        using (switchedPdf.File.FileStream)
            checks.That("P4-K3", "PDF, CSV, PDF liefert erneut die PDF-Vorschau und den Sammeldruck",
                switchedPdf.Href == CombinedPdfAddress && switchedPdf.Count == 5 && list.Errors.Count == 0, switchedPdf.Href);

        using var stream = pdf.File.FileStream;
        var pages = PdfText.Pages(stream);
        foreach (var (index, total, street, streetCount) in new[] { (0, 1025, "Beispielweg 001", 1025), (1, 12345, "Beispielweg 002", 2345) })
        {
            var single = await Download(services, $"/export/distributiontours/{ids[index]}/streets/pdf");
            using var singleStream = single.FileStream;
            var singleLines = PdfText.Lines(singleStream);
            checks.That("P4-K3", $"Einzel- und Sammeldruck zeigen die Summe {total} und die vierstellige Straßenzahl {streetCount} vollständig auf gleicher Höhe in beiden Hälften",
                singleLines.Any(line => TwiceSideBySide(line, $"Summe Zettel: {total}"))
                && singleLines.Any(line => TwiceSideBySide(line, "Musterort", street, $"{streetCount}"))
                && singleLines.SelectMany(line => line).OrderBy(run => (run.Top, run.X))
                    .SequenceEqual(pages[index].OrderBy(run => (run.Top, run.X))), Shown(Texts(singleLines)));
        }
    }

    private static async Task CombinedPdfVolume(IServiceProvider services, Checks checks)
    {
        await Store.Query(services, async db =>
        {
            var number = 0;
            for (var i = 1; i <= 28; i++)
            {
                var id = $"p4-pdf-{i:D2}";
                db.DistributionTours.Add(new DistributionTourEntity { Id = id, Name = $"Beispieltour {i:D2}", Staff = $"Musterteam {i:D2}" });
                var streetCount = i == 1 ? 100 : i == 28 ? 12 : 13;
                for (var j = 0; j < streetCount; j++) db.Streets.Add(PdfStreet(++number, id, number == 1 ? 1025 : 1));
            }
            return await db.SaveChangesAsync();
        });
        var connection = await Store.Query(services, db => Task.FromResult(db.Database.GetConnectionString()));
        var commands = 0;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection)
            .LogTo(_ => commands++, [Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.CommandExecuted]).Options;
        await using (var scope = services.CreateAsyncScope())
        await using (var db = new ApplicationDbContext(options))
        {
            var service = new ApplicationDbService(db, scope.ServiceProvider.GetRequiredService<AccessService>());
            var tours = await service.GetDistributionTourExports();
            checks.That("P4-K3", "Der Sammeldruck liest 28 Touren mit 450 Straßen und Routen in zwei SQL-Befehlen",
                commands == 2 && tours.Count == 28 && tours.Sum(tour => tour.Streets.Count) == 450, $"{commands} SQL-Befehle");
        }
        var elapsed = Stopwatch.StartNew();
        var file = await Download(services, CombinedPdfAddress);
        using var stream = file.FileStream;
        var duration = elapsed.Elapsed.TotalMilliseconds;
        var pages = PdfText.Pages(stream);
        checks.That("P4-K3", "Zetteltouren starten direkt mit den beiden Listen, ohne Deckblatt und ohne Einsatzdaten",
            pages.All(page => page.Count(r => r.Text.StartsWith("Zetteltour:")) == 2 &&
                !page.Any(r => r.Text.Contains("Einsatzmodus") || r.Text.Contains("Tourcode") || r.Text.Contains("Kummernummer"))));
        var headings = pages.Select(page => page.First(run => run.Text.StartsWith("Zetteltour:")).Text).ToArray();
        var firstTour = pages.TakeWhile((_, i) => headings[i] == "Zetteltour: Beispieltour 01").ToList();
        var result = $"{pages.Count} Seiten, erste Tour {firstTour.Count} Seiten, {stream.Length} Bytes, Abruf und PDF-Erzeugung {duration:F0} ms";
        checks.That("P4-K3", "Zeitprobe: 28 Touren in Reihenfolge, jede beginnt auf einer neuen Seite; die erste läuft über mehrere Seiten und endet mit ihrer Summe",
            firstTour.Count > 1 && pages.Count == firstTour.Count + 27
            && headings.Distinct().SequenceEqual(Enumerable.Range(1, 28).Select(i => $"Zetteltour: Beispieltour {i:D2}"))
            && pages.All(page => page.Count(run => run.Text.StartsWith("Zetteltour:")) == 2 && page.Count(run => run.Text == "Straße") == 2)
            && firstTour[^1].Count(run => run.Text == "Summe Zettel: 1124") == 2
            && pages.SelectMany(page => page).Count(run => run.Text.StartsWith("Beispielweg ")) == 900,
            result);
        Console.WriteLine($"Zetteltouren-PDF – Ergebnis der Zeitprobe: {result}");
        if (Environment.GetEnvironmentVariable("CTM_FLYER_SAMPLE_PDF") is { Length: > 0 } path)
        {
            stream.Position = 0;
            await using var sample = File.Create(path);
            await stream.CopyToAsync(sample);
        }
    }

    // ---- Seiten und ihre Angaben ----

    private static Task<UiSession> List(IServiceProvider services) =>
        UiSession.Start<DistributionTours>(services, "distribution-tours", signedIn: true);

    private static Task<UiSession> Add(IServiceProvider services) =>
        UiSession.Start<AddDistributionTour>(services, "distribution-tour/add", signedIn: true);

    private static Task<UiSession> Edit(IServiceProvider services, string id) =>
        UiSession.Start<EditDistributionTour>(services, $"distribution-tour/edit/{Uri.EscapeDataString(id)}", signedIn: true);

    private static Task<UiSession> Detail(IServiceProvider services, string id = Stock.WestId) =>
        UiSession.Start<StreetsForDistributionTour>(services, $"distribution-tours/{Uri.EscapeDataString(id)}/streets", signedIn: true);

    private static string Shown(IEnumerable<string?> values) => $"[{string.Join(", ", values)}]";

    private static string Plain(Node node) => Regex.Replace(node.Text(), @"\s+", " ").Trim();

    private static Node Link(Node scope, string label) => scope.All(node => node.Name == "a" && Plain(node) == label).Single();

    private static string? Heading(UiSession session) => session.Tree().ById("page-title") is { } title ? Plain(title) : null;

    private static List<Node> Cards(UiSession session) =>
        session.PageNode<DistributionTours>().All(node => node.Name == "article" && node.Attr("data-tour-id") is not null).ToList();

    private static string CardName(Node card) => Plain(card.All(node => node.Name == "h2").Single());

    private static string[] Badges(Node card) => card.All(node => node.HasClass("ctm-badge")).Select(Plain).ToArray();

    /// <summary>Die Zeilen der Tabelle im Tourdetail: ID, Straßenname und Zettelzahl je Straße.</summary>
    private static List<(string? Id, string Name, string Forms)> StreetRows(Node page) =>
        page.All(node => node.Name == "tbody").SelectMany(body => body.All(node => node.Name == "tr"))
            .Select(row => (row.Attr("data-street-id"), Plain(row.All(node => node.HasClass("ctm-row-title")).Single()),
                Plain(row.All(node => node.Name == "td" && node.Attr("data-label") == "Zettel").Single()))).ToList();

    private static List<Node> FooterCells(Node page) =>
        page.All(node => node.Name == "tfoot").SelectMany(foot => foot.All(node => node.Name == "td")).ToList();

    private static string? Part(Node page, string id) => page.ById(id) is { } part ? Plain(part) : null;

    private static Node? Empty(Node page) => page.All(node => node.HasClass("ctm-empty")).SingleOrDefault();

    private static List<Node> Dialogs(UiSession session) => session.Tree().All(node => node.Attr("role") == "dialog").ToList();

    private static Task<List<string>> TourNames(IServiceProvider services) =>
        Store.Query(services, db => db.DistributionTours.AsNoTracking().OrderBy(tour => tour.Name).ThenBy(tour => tour.Id).Select(tour => tour.Name).ToListAsync());

    private static Task AddTour(IServiceProvider services, string id, string name, string staff) => Store.Query(services, async db =>
    {
        db.DistributionTours.Add(new DistributionTourEntity { Id = id, Name = name, Staff = staff });
        return await db.SaveChangesAsync();
    });

    private static Task Assign(IServiceProvider services, string streetId, string? tourId, uint forms) =>
        Store.Query(services, db => db.Streets.Where(street => street.Id == streetId).ExecuteUpdateAsync(set => set
            .SetProperty(street => street.DistributionTourId, tourId).SetProperty(street => street.DistributionTourFormCount, forms)));

    /// <summary>Tour und Straßen als Text, um „bleibt unverändert“ über einen neuen Datenkontext zu belegen.</summary>
    private static Task<string> Snapshot(IServiceProvider services) => Store.Query(services, async db =>
        JsonSerializer.Serialize(new
        {
            Tours = await db.DistributionTours.AsNoTracking().OrderBy(tour => tour.Id).ToListAsync(),
            Streets = await db.Streets.AsNoTracking().OrderBy(street => street.Id).ToListAsync()
        }));

    /// <summary>Die Links „Bearbeiten“ in den Zeilen der Tabelle des Tourdetails, je Straße einer.</summary>
    private static List<Node> RowEditLinks(Node page) =>
        page.All(node => node.Name == "tbody").SelectMany(body => body.All(node => node.Name == "a" && Plain(node) == "Bearbeiten")).ToList();

    private static async Task SaveTour(UiSession session)
    {
        await session.SubmitForm("Speichern");
        await session.Show<StreetsForDistributionTour>();
    }

    // ---- Exportdialog und Download ----

    private sealed record ExportRun(FileStreamResult File, string Href, string Name, int Count, string Scope, string Preview, Node[] Rows);

    /// <summary>Öffnet „Exportieren“, wählt das Format und lädt die Datei über die Adresse von „Datei herunterladen“.</summary>
    private static async Task<ExportRun> Export(IServiceProvider services, UiSession session, string format, bool openDialog = true)
    {
        if (openDialog)
        {
            await session.ClickWithoutWaiting(session.NativeButton("Exportieren"));
            await session.WaitFor(() => session.DialogOpen<DistributionTourExportDialog>()
                && session.Tree().ById("tour-export-format") is { } select && !select.Attributes.ContainsKey("disabled"), "Exportdialog öffnet sich");
        }
        await session.Choose("TourExportFormat", format);
        var dialog = session.DialogNode<DistributionTourExportDialog>();
        var preview = dialog.ById("tour-export-preview")!;
        var href = session.PathOf(Link(dialog, "Datei herunterladen"))!;
        return new(await Download(services, href), href, Plain(dialog.ById("tour-export-filename")!),
            int.Parse(Plain(dialog.ById("tour-export-count")!), CultureInfo.InvariantCulture), Plain(dialog.ById("tour-export-scope")!),
            Plain(preview), preview.All(node => node.HasClass("ctm-tour-export-row")).ToArray());
    }

    /// <summary>
    /// Ruft die Adresse des Links über den echten ExportController auf: Die Route bestimmt Aktion und Parameter,
    /// der Abfrageteil (Filter, Sortierung, geladene Beziehungen) geht wie im Browser an die Anfrage.
    /// </summary>
    private static async Task<FileStreamResult> Download(IServiceProvider services, string href)
    {
        var address = href.Split('?', 2);
        var path = Uri.UnescapeDataString(address[0]).TrimStart('/');
        var (method, match) = typeof(ExportController).GetMethods()
            .SelectMany(action => action.GetCustomAttributes<HttpGetAttribute>().Select(route => (Method: action,
                Match: Regex.Match(path, "^" + Regex.Replace(Regex.Escape(route.Template!.TrimStart('/')), @"\\\{(\w+)}", "(?<$1>[^/']+)") + "$"))))
            .Single(route => route.Match.Success);
        await using var scope = services.CreateAsyncScope();
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService(), scope.ServiceProvider.GetRequiredService<AccessService>())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        if (address.Length == 2) controller.Request.QueryString = new QueryString("?" + address[1]);
        var arguments = method.GetParameters().Select(parameter => match.Groups[parameter.Name!] is { Success: true } group ? (object?)group.Value : null).ToArray();
        return (FileStreamResult)await (Task<IActionResult>)method.Invoke(controller, arguments)!;
    }

    private static async Task<(string Raw, List<string[]> Rows)> Csv(ExportRun export) => await CollectionExamples.ReadCsv(export.File);

    private static List<string[]> Excel(ExportRun export, out List<(string Value, bool IsNumber)[]> cells)
    {
        cells = CollectionExamples.ReadExcel(export.File);
        return cells.Select(row => row.Select(cell => cell.Value).ToArray()).ToList();
    }

    private static List<List<PdfText.Run>> Pdf(ExportRun export)
    {
        using var stream = export.File.FileStream;
        return PdfText.Lines(stream);
    }

    private static List<string> Texts(List<List<PdfText.Run>> lines) => lines.Select(PdfText.LineText).ToList();

    /// <summary>Die Tabellenvorschau zeigt Dateiname, Zeilenzahl und die ersten drei Zeilen der Datei.</summary>
    private static bool PreviewMatches(ExportRun export, List<string[]> rows)
    {
        var previewRows = export.Rows.Select(row => row.Children.Where(cell => cell.Name == "td").Select(cell => cell.Text().Trim()).ToArray());
        var expected = rows.Skip(1).Take(3).ToList();
        return export.Name == export.File.FileDownloadName && export.Count == rows.Count - 1 && export.Rows.Length == expected.Count
            && previewRows.Zip(expected).All(pair => pair.First.SequenceEqual(pair.Second));
    }

    /// <summary>
    /// Eine Straßenzeile des Ausdrucks steht zweimal nebeneinander: Ort, Straße und Zettelzahl links, dieselben drei Angaben
    /// auf derselben Höhe rechts daneben, jede um denselben Abstand nach rechts versetzt.
    /// </summary>
    private static bool TwiceSideBySide(List<PdfText.Run> line, params string[] cells)
    {
        var half = cells.Length;
        if (!line.Select(run => run.Text).SequenceEqual(cells.Concat(cells))) return false;
        var shifts = Enumerable.Range(0, half).Select(index => line[index + half].X - line[index].X).ToList();
        return shifts.All(shift => shift > 100 && Math.Abs(shift - shifts[0]) < 1) && line.Take(half).Max(run => run.X) < line.Skip(half).Min(run => run.X);
    }

    // ---- Beispiele P4-E1 bis P4-E11 ----

    private static async Task FlyerFeedback(IServiceProvider services, Checks checks)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbService>();
        var year = ExportNames.Year(scope.ServiceProvider.GetService<Microsoft.Extensions.Configuration.IConfiguration>());
        var tour = (await db.GetDistributionTourExport(Stock.OstId))!;
        await Store.Query(services, async data =>
        {
            data.FlyerRoutes.Add(new FlyerRoute
            {
                TourId = Stock.OstId, Year = year, StreetKey = DistributionTourExport.StreetKey(tour.Streets),
                Summary = "Beispielroute", Directions = "Start am Platz",
                Map = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=")
            });
            return await data.SaveChangesAsync();
        });
        var single = await db.GetDistributionTourExport(Stock.OstId);
        var bulk = await db.GetDistributionTourExports();
        using var pdf = new MemoryStream(DistributionTourSheet.Render(bulk));
        checks.That("P4-K3", "Zetteltour mit passender Route im Einzel- und Sammeldruck auf beiden Hälften",
            single?.Route?.Summary == "Beispielroute" && bulk.Count(t => t.Route != null) == 1
            && PdfText.Pages(pdf).SelectMany(p => p).Count(r => r.Text == "Start am Platz") == 2);
        await Store.Query(services, async data =>
        {
            (await data.FlyerRoutes.SingleAsync()).StreetKey = "vor der Umteilung";
            return await data.SaveChangesAsync();
        });
        checks.That("P4-K3", "Veraltete Routen erscheinen in keinem PDF",
            (await db.GetDistributionTourExport(Stock.OstId)) is { Route: null }
            && (await db.GetDistributionTourExports()).All(t => t.Route is null));
        var first = await db.SaveFlyerResult(Stock.OstId, year, 30, 115, 3, null);
        var corrected = await db.SaveFlyerResult(Stock.OstId, year, 30, 121, 0, first.Revision);
        var rejected = 0;
        try { await db.SaveFlyerResult(Stock.OstId, year, 30, 9, 1, first.Revision); } catch (SeasonException) { rejected++; }
        try { await db.SaveFlyerResult(Stock.OstId, year, 30, 60, 31, corrected.Revision); } catch (ArgumentException) { rejected++; }
        try { await db.SaveFlyerResult(Stock.OstId, year, 30, 0, 0, corrected.Revision); } catch (ArgumentException) { rejected++; }
        try { await db.SaveFlyerResult(Stock.OstId, year, 29, 60, 0, corrected.Revision); } catch (SeasonException) { rejected++; }
        await using var detail = await Detail(services, Stock.OstId);
        await using var list = await List(services);
        checks.That("P4-K1", "Rückmeldung je Saison mit Korrektur, Mengenprüfung und Konfliktschutz",
            rejected == 4 && (await db.FlyerHistory()).Single() is { Minutes: 121, LeftOver: 0, Planned: 30 }
            && Plain(detail.PageNode<StreetsForDistributionTour>()).Contains("30 verteilt")
            && Plain(list.PageNode<DistributionTours>()).Contains("121 min"), $"abgelehnt={rejected}");
    }

    private static async Task P4_E1_CreateTour(IServiceProvider services, Checks checks)
    {
        var given = await TourNames(services);
        checks.That("P4-E1", "Gegeben: die Zetteltouren Zettel Ost und Zettel West", given.SequenceEqual([Stock.OstName, Stock.WestName]), Shown(given));

        await using var session = await List(services);
        await session.Follow<AddDistributionTour>(Link(session.PageNode<DistributionTours>(), "Neue Zetteltour"));
        var formTitle = Heading(session);
        await session.Type("Name", SuedName);
        await session.Type("Staff", "Jugendgruppe C");
        await session.SubmitForm("Speichern");
        var created = await Store.Query(services, db => db.DistributionTours.AsNoTracking().SingleOrDefaultAsync(tour => tour.Name == SuedName));
        checks.That("P4-E1", "Die Orga legt über „Neue Zetteltour“ die Tour „Zettel Süd“ mit Mitarbeiter „Jugendgruppe C“ an und klickt „Speichern“",
            formTitle == "Neue Zetteltour" && created is { Staff: "Jugendgruppe C" } && (await TourNames(services)).Count == 3 && session.OpenedDialogs.Count == 0,
            $"Seite={formTitle}, gespeichert={created?.Name}/{created?.Staff} {session.ErrorText}");

        await session.Show<StreetsForDistributionTour>();
        checks.That("P4-E1", "Die Statusausgabe zeigt „Tour gespeichert: Zettel Süd.“",
            session.StatusLines().SequenceEqual(["Tour gespeichert: Zettel Süd."]) && session.StatusKindShown() == "ok" && session.Tree().ById("status")?.Attr("role") == "status", Shown(session.StatusLines()));
        var page = session.PageNode<StreetsForDistributionTour>();
        var empty = Empty(page);
        checks.That("P4-E1", "Das Tourdetail zeigt „Dieser Tour ist noch keine Straße zugeordnet“ mit dem Link „Straßen öffnen“",
            Heading(session) == SuedName && session.Nav.Uri == $"{ListAddress}/{created?.Id}/streets" && empty is not null
            && Plain(empty.All(node => node.Name == "h2").Single()) == EmptyDetail
            && empty.All(node => node.Name == "a").Select(link => $"{Plain(link)} -> {session.PathOf(link)}").SequenceEqual(["Straßen öffnen -> /streets"])
            && page.All(node => node.Name == "table").Count() == 0, $"{Heading(session)} {session.Nav.Uri} {(empty is null ? "kein Leerzustand" : Plain(empty))}");

        await using var list = await List(services);
        var cards = Cards(list);
        checks.That("P4-E1", "Die Tourliste zeigt Zettel Ost, Zettel Süd, Zettel West in dieser Reihenfolge",
            cards.Select(CardName).SequenceEqual([Stock.OstName, SuedName, Stock.WestName]), Shown(cards.Select(CardName)));
        var sued = cards.SingleOrDefault(card => card.Attr("data-tour-id") == created?.Id);
        checks.That("P4-E1", "Zettel Süd steht in der Tourliste mit „0 Straßen“ und „0 Zettel“",
            sued is not null && Badges(sued).SequenceEqual(["0 Straßen", "0 Zettel"]), sued is null ? "keine Karte" : Shown(Badges(sued)));
        checks.That("P4-E1", "Keine Renderfehler", session.Errors.Count == 0 && list.Errors.Count == 0, session.ErrorText + list.ErrorText);

        checks.That("P4-K1", "Anlegen: Die neue Tour steht mit dem bisherigen Audit-Benutzer und ihrem Erstelldatum in der Datenbank; die Liste führt mit benannten Links zu Detail und Bearbeiten",
            created is { CreatedBy: "Anonymous" } && created.CreatedAt > DateTime.UtcNow.AddMinutes(-10) && sued is not null
            && list.PathOf(Link(sued, "Straßen öffnen")) == $"/distribution-tours/{created.Id}/streets" && Link(sued, "Straßen öffnen").Attr("aria-label") == "Straßen öffnen: Zettel Süd"
            && list.PathOf(Link(sued, "Bearbeiten")) == $"/distribution-tour/edit/{created.Id}" && Link(sued, "Bearbeiten").Attr("aria-label") == "Zettel Süd bearbeiten",
            $"Ersteller={created?.CreatedBy}");
    }

    private static async Task P4_E2_EditStaff(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services);
        var before = Part(session.PageNode<StreetsForDistributionTour>(), "tour-staff");
        await session.Follow<EditDistributionTour>(Link(session.PageNode<StreetsForDistributionTour>().All(node => node.HasClass("ctm-page-head")).Single(), "Bearbeiten"));
        checks.That("P4-E2", "Gegeben: Zettel West mit Mitarbeiter „Jugendgruppe A“; „Bearbeiten“ öffnet die Seite „Zettel West bearbeiten“ mit dem Mitarbeiter im Feld",
            before == "Mitarbeiter Jugendgruppe A" && Heading(session) == "Zettel West bearbeiten" && session.Nav.Uri == $"http://localhost/distribution-tour/edit/{Stock.WestId}"
            && session.Value("Name") == Stock.WestName && session.Value("Staff") == "Jugendgruppe A" && session.OpenedDialogs.Count == 0, $"{before} | {Heading(session)} | {session.Value("Staff")}");

        await session.Type("Staff", "Pfadfinder West");
        await SaveTour(session);
        var page = session.PageNode<StreetsForDistributionTour>();
        checks.That("P4-E2", "Nach dem Speichern zeigt das Tourdetail „Mitarbeiter Pfadfinder West“",
            Heading(session) == Stock.WestName && Part(page, "tour-staff") == "Mitarbeiter Pfadfinder West" && session.StatusLines().SequenceEqual(["Tour gespeichert: Zettel West."]),
            $"{Part(page, "tour-staff")} {Shown(session.StatusLines())}");

        var export = await Export(services, session, "PDF");
        var print = Texts(Pdf(export));
        checks.That("P4-E2", "Der PDF-Ausdruck von Zettel West enthält „Team: Pfadfinder West“",
            print.Contains("Team: Pfadfinder West Team: Pfadfinder West") && print.Contains("Zetteltour: Zettel West Zetteltour: Zettel West") && !print.Any(line => line.Contains("Jugendgruppe A")) && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-west.pdf",
            Shown(print));
        var stored = await Store.Query(services, db => db.DistributionTours.AsNoTracking().SingleAsync(tour => tour.Id == Stock.WestId));
        checks.That("P4-K1", "Team bearbeiten: Dieselbe Tour trägt den neuen Mitarbeiter und den Bearbeiter; Name und Straßen bleiben",
            stored is { Name: Stock.WestName, Staff: "Pfadfinder West", UpdatedBy: "Anonymous" } && (await TourNames(services)).Count == 2
            && StreetRows(page).Select(row => row.Name).SequenceEqual(["Ahornweg", "Birkenallee", "Eichenstraße"]) && session.Errors.Count == 0, $"{stored.Staff} {session.ErrorText}");
    }

    /// <summary>
    /// P4-E3 führt über das Straßenformular aus P3 (Seite „Straße bearbeiten“ unter /street/edit/{Id}): Die Orga öffnet die
    /// Lindenstraße über „Bearbeiten“ in der Straßenliste, wählt Zettel Ost, trägt 20 Zettel ein und speichert. Danach
    /// lädt der Test Tourdetail und Start in neuen Sitzungen.
    /// </summary>
    private static async Task P4_E3_AssignStreetInStreetForm(IServiceProvider services, Checks checks)
    {
        const string example = "Die Orga setzt im Formular der Lindenstraße die Zetteltour „Zettel Ost“ und 20 Zettel und speichert; das Tourdetail zeigt Kastanienweg mit 30 und Lindenstraße mit 20 Zetteln und die Summe 50, und der Start nennt keine Straße ohne Zetteltour mehr";
        var streets = await Store.Query(services, db => db.Streets.AsNoTracking().Where(street => street.Id == Stock.Kastanienweg || street.Id == Stock.Lindenstrasse).ToListAsync());
        var kastanie = streets.Single(street => street.Id == Stock.Kastanienweg);
        var linde = streets.Single(street => street.Id == Stock.Lindenstrasse);
        await using var startBefore = await UiSession.Start<ChristmasTreeManager.Components.Pages.Index>(services, "", signedIn: true);
        var hintBefore = startBefore.Tree().ById("streets-without-distribution-tour") is { } shownBefore ? Plain(shownBefore) : null;
        checks.That("P4-E3", "Gegeben: Zettel Ost mit Kastanienweg (30 Zettel) und die Lindenstraße ohne Zetteltour; der Start nennt sie als einzige Straße ohne Zetteltour",
            kastanie is { DistributionTourId: Stock.OstId, DistributionTourFormCount: 30 } && linde.DistributionTourId is null
            && await Store.Query(services, db => db.Streets.CountAsync(street => street.DistributionTourId == Stock.OstId)) == 1
            && await Store.Query(services, db => db.Streets.CountAsync(street => street.DistributionTourId == null)) == 1
            && hintBefore == "1 Straße ohne Zetteltour Straßen zuordnen",
            $"Kastanienweg={kastanie.DistributionTourId}/{kastanie.DistributionTourFormCount}, Lindenstraße={linde.DistributionTourId ?? "ohne"}, Start: {hintBefore ?? "kein Hinweis"}");

        // P4-K2: „Bearbeiten“ der Detailzeile führt über die ID der Straße zur Seite aus P3.
        await using var detail = await Detail(services, Stock.OstId);
        var links = RowEditLinks(detail.PageNode<StreetsForDistributionTour>());
        checks.That("P4-K2", "„Bearbeiten“ in der Zeile des Kastanienwegs führt zur Seite „Straße bearbeiten“ aus P3 unter /street/edit/ mit der ID dieser Straße und heißt für Vorleseprogramme „Kastanienweg bearbeiten“",
            links.Select(link => $"{link.Attr("aria-label")} -> {detail.PathOf(link)}").SequenceEqual([$"Kastanienweg bearbeiten -> /street/edit/{Stock.Kastanienweg}"])
            && links.All(link => link.HasClass("ctm-btn") && link.Attr("tabindex") is null),
            Shown(links.Select(link => $"{link.Attr("aria-label")} -> {detail.PathOf(link)}")));
        await detail.Follow<EditStreet>(links.Single());
        checks.That("P4-K2", "Der Link öffnet die Seite „Kastanienweg bearbeiten“ mit Zettel Ost und 30 Zetteln im Formular",
            detail.PageShown<EditStreet>() && Heading(detail) == "Kastanienweg bearbeiten" && detail.ChosenText("DistributionTourId") == Stock.OstName
            && detail.Value("DistributionTourFormCount") == "30" && detail.OpenedDialogs.Count == 0 && detail.Errors.Count == 0,
            $"{Heading(detail)} {detail.ChosenText("DistributionTourId")} {detail.Value("DistributionTourFormCount")} {detail.ErrorText}");

        // P4-E3: das Straßenformular aus P3 über die Straßenliste.
        await using var session = await UiSession.Start<Streets>(services, "streets", signedIn: true);
        var lindenLink = session.PageNode<Streets>().All(node => node.Name == "a" && Plain(node) == "Bearbeiten" && node.Attr("href") == $"street/edit/{Uri.EscapeDataString(Stock.Lindenstrasse)}").Single();
        await session.Follow<EditStreet>(lindenLink);
        session.Nav.Navigations.Clear();
        var opened = Heading(session);
        await session.Choose("DistributionTourId", Stock.OstName);
        await session.Type("DistributionTourFormCount", "20");
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P4-E3", "Im Formular der Lindenstraße („Lindenstraße bearbeiten“) Zetteltour „Zettel Ost“ und 20 Zettel eintragen und speichern: die Seite führt ohne Fehler zur Straßenliste",
            opened == "Lindenstraße bearbeiten" && session.Nav.Navigations.SequenceEqual([("http://localhost/streets", false)]) && session.VisibleErrors().Count == 0 && session.Errors.Count == 0,
            $"{opened} {Shown(session.Nav.Navigations.Select(navigation => navigation.Uri))} {session.ErrorText}");
        var saved = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(street => street.Id == Stock.Lindenstrasse));
        checks.That("P4-E3", "Neu gelesen: Die Lindenstraße steht auf Zettel Ost mit 20 Zetteln",
            saved is { DistributionTourId: Stock.OstId, DistributionTourFormCount: 20 }, $"{saved.DistributionTourId}/{saved.DistributionTourFormCount}");

        // Erneut geladen: Tourdetail und Start in neuen Sitzungen.
        await using var reloaded = await Detail(services, Stock.OstId);
        var page = reloaded.PageNode<StreetsForDistributionTour>();
        var rows = StreetRows(page);
        checks.That("P4-E3", "Das Tourdetail von Zettel Ost zeigt Kastanienweg mit 30 und Lindenstraße mit 20 Zetteln",
            Heading(reloaded) == Stock.OstName && rows.Select(row => (row.Name, row.Forms)).SequenceEqual([("Kastanienweg", "30"), ("Lindenstraße", "20")]),
            Shown(rows.Select(row => $"{row.Name} {row.Forms}")));
        checks.That("P4-E3", "Das Tourdetail von Zettel Ost zeigt die Summe 50",
            FooterCells(page).Select(Plain).SequenceEqual(["Summe", "50"]) && Part(page, "tour-form-count") == "50 Zettel" && Part(page, "tour-street-count") == "2 Straßen",
            $"{Shown(FooterCells(page).Select(Plain))} {Part(page, "tour-form-count")}");
        var reloadedLinks = RowEditLinks(page).Select(link => $"{link.Attr("aria-label")} -> {reloaded.PathOf(link)}").ToList();
        checks.That("P4-K2", "Nach dem Speichern hat auch die neue Zeile der Lindenstraße „Bearbeiten“ mit ihrer ID und ihrem Namen",
            reloadedLinks.SequenceEqual([$"Kastanienweg bearbeiten -> /street/edit/{Stock.Kastanienweg}", $"Lindenstraße bearbeiten -> /street/edit/{Stock.Lindenstrasse}"]), Shown(reloadedLinks));
        await using var start = await UiSession.Start<ChristmasTreeManager.Components.Pages.Index>(services, "", signedIn: true);
        checks.That("P4-E3", "Der Start nennt keine Straße ohne Zetteltour mehr",
            start.Tree().ById("streets-without-distribution-tour") is null && !start.Tree().Text().Contains("ohne Zetteltour") && start.Errors.Count == 0 && reloaded.Errors.Count == 0,
            start.ErrorText + reloaded.ErrorText);
    }

    private static async Task P4_E4_DetailTable(IServiceProvider services, Checks checks)
    {
        var given = await Store.Query(services, db => db.Streets.AsNoTracking().Where(street => street.DistributionTourId == Stock.WestId)
            .OrderBy(street => street.Id).Select(street => $"{street.Name} {street.DistributionTourFormCount}").ToListAsync());
        checks.That("P4-E4", "Gegeben: Zettel West mit Ahornweg (40 Zettel), Eichenstraße (35) und Birkenallee (25)",
            given.Order(StringComparer.Ordinal).SequenceEqual(["Ahornweg 40", "Birkenallee 25", "Eichenstraße 35"]), Shown(given));

        await using var session = await Detail(services);
        var page = session.PageNode<StreetsForDistributionTour>();
        var rows = StreetRows(page);
        checks.That("P4-E4", "Die Tabelle des Tourdetails zeigt Ahornweg, Birkenallee und Eichenstraße mit ihren Zettelzahlen 40, 25 und 35",
            Heading(session) == Stock.WestName && rows.Select(row => (row.Name, row.Forms)).SequenceEqual([("Ahornweg", "40"), ("Birkenallee", "25"), ("Eichenstraße", "35")]),
            Shown(rows.Select(row => $"{row.Name} {row.Forms}")));
        var footer = FooterCells(page);
        checks.That("P4-E4", "In der Fußzeile steht die Summe 100",
            footer.Select(Plain).SequenceEqual(["Summe", "100"]) && page.All(node => node.Name == "tfoot").Count() == 1, Shown(footer.Select(Plain)));
        checks.That("P4-E4", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
        checks.That("P4-K2", "Der Kopf des Tourdetails nennt Mitarbeiter, Straßenzahl und Zettelsumme; Kastanienweg der Gegentour fehlt",
            Part(page, "tour-staff") == "Mitarbeiter Jugendgruppe A" && Part(page, "tour-street-count") == "3 Straßen" && Part(page, "tour-form-count") == "100 Zettel"
            && rows.All(row => row.Name != "Kastanienweg") && rows.Select(row => row.Id).SequenceEqual([Stock.Ahornweg, Stock.Birkenallee, Stock.Eichenstrasse]),
            $"{Part(page, "tour-staff")} · {Part(page, "tour-street-count")} · {Part(page, "tour-form-count")}");
        var links = RowEditLinks(page).Select(link => $"{link.Attr("aria-label")} -> {session.PathOf(link)}").ToList();
        checks.That("P4-K2", "Jede Straßenzeile hat „Bearbeiten“ zur Seite „Straße bearbeiten“ aus P3: Ziel /street/edit/ mit der ID der Straße, zugänglicher Name „Straße bearbeiten“, in der Reihenfolge der Tabelle",
            links.SequenceEqual([$"Ahornweg bearbeiten -> /street/edit/{Stock.Ahornweg}", $"Birkenallee bearbeiten -> /street/edit/{Stock.Birkenallee}", $"Eichenstraße bearbeiten -> /street/edit/{Stock.Eichenstrasse}"])
            && typeof(EditStreet).GetCustomAttributes<RouteAttribute>().Any(route => route.Template == "/street/edit/{Id}"), Shown(links));
    }

    private static async Task P4_E5_BlockedDelete(IServiceProvider services, Checks checks)
    {
        var before = await Snapshot(services);
        var given = await Store.Query(services, db => db.Streets.AsNoTracking().Where(street => street.DistributionTourId == Stock.OstId).Select(street => street.Name).ToListAsync());
        await using var session = await Edit(services, Stock.OstId);
        checks.That("P4-E5", "Gegeben: Zettel Ost mit der Straße Kastanienweg; geöffnet ist „Zettel Ost bearbeiten“",
            given.SequenceEqual(["Kastanienweg"]) && Heading(session) == "Zettel Ost bearbeiten", $"{Shown(given)} {Heading(session)}");

        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 1, "Sperrdialog");
        var dialog = Dialogs(session).Single();
        const string message = "„Zettel Ost“ hat noch 1 Straße: Kastanienweg. Ordnen Sie diese Straße zuerst einer anderen Tour oder keiner Tour zu. Danach lässt sich die Tour löschen.";
        var text = dialog.All(node => node.Name == "p").Select(node => node.Text().Trim()).ToList();
        checks.That("P4-E5", "Der Dialog „Tour kann nicht gelöscht werden“ zeigt wörtlich den freigegebenen Text",
            session.OpenedDialogs.Single() == "Tour kann nicht gelöscht werden" && text.SequenceEqual([message]), $"{session.OpenedDialogs.Single()}: {Shown(text)}");
        var buttons = dialog.All(node => node.Name == "button").Select(Plain).ToList();
        checks.That("P4-E5", "Der Dialog bietet nur „Schließen“", buttons.SequenceEqual(["Schließen"]) && dialog.All(node => node.Name == "a").Count() == 0, Shown(buttons));

        await session.ClickWithoutWaiting(session.NativeButton("Schließen"));
        await session.WaitFor(() => session.Js.LastFocus == "delete-tour", "Fokus zurück auf Löschen");
        checks.That("P4-E5", "Zettel Ost und Kastanienweg bleiben unverändert",
            before == await Snapshot(services) && session.PageShown<EditDistributionTour>() && session.Nav.Navigations.Count == 0 && Dialogs(session).Count == 0, "Bestand weicht ab");
        checks.That("P4-E5", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
        checks.That("P4-K4", "Der Sperrdialog schließt mit Esc, hat keine Schließen-Ecke, und der Fokus geht zurück auf „Löschen“",
            session.LastDialogOptions is { CloseDialogOnEsc: true, ShowClose: false } && session.Js.LastFocus == "delete-tour"
            && !session.Tree().ById("delete-tour")!.Attributes.ContainsKey("disabled"), $"Fokus={session.Js.LastFocus}");
    }

    private static async Task P4_E6_ListCsv(IServiceProvider services, Checks checks)
    {
        var given = await Store.Query(services, db => db.DistributionTours.AsNoTracking().OrderBy(tour => tour.Name).Select(tour => $"{tour.Name} ({tour.Staff})").ToListAsync());
        checks.That("P4-E6", "Gegeben: Zettel Ost (Jugendgruppe B) und Zettel West (Jugendgruppe A)", given.SequenceEqual(["Zettel Ost (Jugendgruppe B)", "Zettel West (Jugendgruppe A)"]), Shown(given));

        await using var session = await List(services);
        var export = await Export(services, session, "CSV");
        var (raw, rows) = await Csv(export);
        checks.That("P4-E6", "Die Kopfzeile der CSV-Datei lautet „Id,Name,Staff,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt“",
            raw.Split('\n', 2)[0].TrimEnd('\r') == ListHeader, raw.Split('\n', 2)[0]);
        checks.That("P4-E6", "Danach folgen genau zwei Zeilen, zuerst Zettel Ost, dann Zettel West",
            rows.Count == 3 && rows.All(row => row.Length == 7) && rows.Skip(1).Select(row => row[1]).SequenceEqual([Stock.OstName, Stock.WestName])
            && rows.Skip(1).Select(row => row[0]).SequenceEqual([Stock.OstId, Stock.WestId]), Shown(rows.Select(row => string.Join("|", row))));
        checks.That("P4-K3", "Tourliste als CSV: Der Dialog nennt Umfang, Dateiname „zetteltouren.csv“ und Zeilenzahl; die Vorschau zeigt die Zeilen der Datei",
            PreviewMatches(export, rows) && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.csv" && export.Scope == "Alle 2 Zetteltouren, nach Namen sortiert"
            && export.Href == "/export/distributiontours/csv" && session.Errors.Count == 0, $"{export.Name} | {export.Scope} | {export.Href} {session.ErrorText}");
    }

    private static async Task P4_E7_ListExcel(IServiceProvider services, Checks checks)
    {
        await using var session = await List(services);
        var export = await Export(services, session, "Excel");
        var rows = Excel(export, out _);
        checks.That("P4-E7", "Die Excel-Datei hat die sieben Spalten der CSV-Datei",
            rows.Count > 0 && rows[0].SequenceEqual(ListHeader.Split(',')) && rows.All(row => row.Length == 7), rows.Count == 0 ? "leer" : string.Join(",", rows[0]));
        checks.That("P4-E7", "Sie hat genau zwei Datenzeilen: Zettel Ost mit Staff „Jugendgruppe B“ und Zettel West mit Staff „Jugendgruppe A“",
            rows.Count == 3 && rows.Skip(1).Select(row => (row[1], row[2])).SequenceEqual([(Stock.OstName, "Jugendgruppe B"), (Stock.WestName, "Jugendgruppe A")]),
            Shown(rows.Skip(1).Select(row => string.Join("|", row))));
        checks.That("P4-K3", "Tourliste als Excel: Dateiname „zetteltouren.xlsx“, gültige Excel-Datei, Vorschau wie die Datei",
            PreviewMatches(export, rows) && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.xlsx" && export.Href == "/export/distributiontours/excel"
            && export.File.ContentType == "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" && session.Errors.Count == 0, $"{export.Name} | {export.Href} {session.ErrorText}");
    }

    private static async Task P4_E8_DetailPdf(IServiceProvider services, Checks checks)
    {
        var given = await Store.Query(services, db => db.Streets.AsNoTracking().Where(street => street.DistributionTourId == Stock.WestId)
            .OrderBy(street => street.Name).Select(street => $"{street.City}, {street.Name}, {street.DistributionTourFormCount}").ToListAsync());
        await using var session = await Detail(services);
        checks.That("P4-E8", "Gegeben: Zettel West mit Team „Jugendgruppe A“ und den Straßen Ahornweg (40), Eichenstraße (35) und Birkenallee (25) in Musterstadt",
            given.SequenceEqual(["Musterstadt, Ahornweg, 40", "Musterstadt, Birkenallee, 25", "Musterstadt, Eichenstraße, 35"])
            && Part(session.PageNode<StreetsForDistributionTour>(), "tour-staff") == "Mitarbeiter Jugendgruppe A", Shown(given));

        var export = await Export(services, session, "PDF");
        var lines = Pdf(export);
        var print = Texts(lines);
        checks.That("P4-E8", "Der Ausdruck zeigt „Zetteltour: Zettel West“ und „Team: Jugendgruppe A“",
            lines.Count >= 4 && TwiceSideBySide(lines[0], "AKTION CHRISTBAUM")
            && TwiceSideBySide(lines[1], "Zetteltour: Zettel West") && print[2] == "Team: Jugendgruppe A Team: Jugendgruppe A"
            && TwiceSideBySide(lines[3], "Ort", "Straße", "Zettel", "OK"), Shown(print));
        checks.That("P4-E8", "Dann folgt je Straße eine Zeile „Musterstadt, Ahornweg ab 3, 40“, „Musterstadt, Birkenallee 1–30, 25“, „Musterstadt, Eichenstraße 1–60, 35“, die zweimal nebeneinander steht",
            lines.Count == 9 && TwiceSideBySide(lines[4], "Musterstadt", "Ahornweg ab 3", "40") && TwiceSideBySide(lines[5], "Musterstadt", "Birkenallee 1–30", "25")
            && TwiceSideBySide(lines[6], "Musterstadt", "Eichenstraße 1–60", "35"),
            Shown(lines.Select(line => string.Join(" ", line.Select(run => $"{run.Text}@{run.X:F0}/{run.Top:F0}")))));
        checks.That("P4-E8", "Am Ende steht zweimal „Summe Zettel: 100“",
            lines.Count == 9 && TwiceSideBySide(lines[^2], "Summe Zettel: 100") && print[^1].Contains("Seite 1 von 1"), Shown(print));
        checks.That("P4-K3", "Tourdetail als PDF: Dateiname „zetteltour-zettel-west.pdf“; die Vorschau zeigt Kopf, Team, die Zeilen doppelt und zweimal die Summe wie der Ausdruck",
            session.Tree().ById("cover-open") == null && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-west.pdf" && export.Name == export.File.FileDownloadName && export.Count == 3 && export.Rows.Length == 3
            && export.Href == $"/export/distributiontours/{Stock.WestId}/streets/pdf"
            && export.Preview.Contains("Zetteltour: Zettel West") && export.Preview.Contains("Team: Jugendgruppe A")
            && export.Rows.Select(Plain).SequenceEqual(new[] { "Musterstadt, Ahornweg ab 3, 40", "Musterstadt, Birkenallee 1–30, 25", "Musterstadt, Eichenstraße 1–60, 35" }
                .Select(row => $"{row} · {row}")) && export.Preview.Contains("Summe Zettel: 100 · Summe Zettel: 100")
            && export.Scope == "Zettel West: 3 Straßen, 100 Zettel insgesamt, nach Straßennamen sortiert" && session.Errors.Count == 0, $"{export.Name} | {export.Scope} | {export.Preview} {session.ErrorText}");
    }

    private static async Task P4_E9_DetailCsv(IServiceProvider services, Checks checks)
    {
        var ahorn = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(street => street.Id == Stock.Ahornweg));
        var kastanie = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(street => street.Id == Stock.Kastanienweg));
        checks.That("P4-E9", "Gegeben: Zettel West, der Ahornweg gilt ab Hausnummer 3 ohne Obergrenze; Kastanienweg gehört zu Zettel Ost",
            ahorn is { DistributionTourId: Stock.WestId, LowestHouseNumber: 3, HighestHouseNumber: uint.MaxValue } && kastanie.DistributionTourId == Stock.OstId,
            $"Ahornweg {ahorn.LowestHouseNumber}-{ahorn.HighestHouseNumber}, Kastanienweg {kastanie.DistributionTourId}");

        await using var session = await Detail(services);
        var export = await Export(services, session, "CSV");
        var (raw, rows) = await Csv(export);
        checks.That("P4-E9", "Die Datei hat die 16 Spalten des Straßenexports",
            raw.Split('\n', 2)[0].TrimEnd('\r') == StreetHeader && rows.Count > 0 && rows[0].Length == 16 && rows.All(row => row.Length == 16)
            && rows[0].SequenceEqual(ExportService.GetProperties(typeof(Street)).Select(column => column.Key)), raw.Split('\n', 2)[0]);
        checks.That("P4-E9", "Sie hat genau drei Zeilen Ahornweg, Birkenallee, Eichenstraße mit DistributionTourFormCount 40, 25 und 35",
            rows.Count == 4 && rows.Skip(1).Select(row => (row[StreetName], row[StreetForms])).SequenceEqual([("Ahornweg", "40"), ("Birkenallee", "25"), ("Eichenstraße", "35")]),
            Shown(rows.Skip(1).Select(row => $"{row[StreetName]} {row[StreetForms]}")));
        checks.That("P4-E9", "DisplayName lautet bei Ahornweg „Ahornweg 3-ꝏ | Musterstadt“", rows.Count > 1 && rows[1][StreetDisplayName] == "Ahornweg 3-ꝏ | Musterstadt", rows.Count > 1 ? rows[1][StreetDisplayName] : "keine Zeile");
        checks.That("P4-E9", "Kastanienweg fehlt", !raw.Contains("Kastanienweg") && rows.All(row => row[StreetId] != Stock.Kastanienweg), raw);
        checks.That("P4-K3", "Tourdetail als CSV: Dateiname „zetteltour-zettel-west.csv“, Vorschau wie die Datei; die Spalten der Tourzuordnung sind gefüllt, weil die Tourbeziehungen geladen sind",
            PreviewMatches(export, rows) && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-west.csv" && export.File.ContentType == "text/csv"
            && rows.Skip(1).All(row => row[StreetTourId] == Stock.WestId) && rows.Skip(1).Select(row => row[StreetCollectionTourId]).SequenceEqual([Stock.NordId, Stock.SuedId, Stock.NordId])
            && export.Href.StartsWith("/export/streets/csv(fileName='zetteltour-zettel-west')?", StringComparison.Ordinal) && session.Errors.Count == 0, $"{export.Name} | {export.Href} {session.ErrorText}");
    }

    private static async Task P4_E10_DetailExcel(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services);
        var export = await Export(services, session, "Excel");
        var rows = Excel(export, out var cells);
        checks.That("P4-E10", "Es entsteht eine Excel-Datei mit den 16 Spalten des Straßenexports",
            export.File.ContentType == "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-west.xlsx"
            && rows.Count > 0 && rows[0].SequenceEqual(StreetHeader.Split(',')) && rows.All(row => row.Length == 16), rows.Count == 0 ? "leer" : string.Join(",", rows[0]));
        checks.That("P4-E10", "Sie hat genau drei Datenzeilen Ahornweg, Birkenallee, Eichenstraße",
            rows.Count == 4 && rows.Skip(1).Select(row => row[StreetName]).SequenceEqual(["Ahornweg", "Birkenallee", "Eichenstraße"]), Shown(rows.Skip(1).Select(row => row[StreetName])));
        checks.That("P4-E10", "DistributionTourFormCount steht als Zahl 40, 25 und 35 darin",
            cells.Count == 4 && cells.Skip(1).Select(row => row[StreetForms]).SequenceEqual([("40", true), ("25", true), ("35", true)]),
            Shown(cells.Skip(1).Select(row => $"{row[StreetForms].Value} Zahl={row[StreetForms].IsNumber}")));
        checks.That("P4-K3", "Tourdetail als Excel: Die Aktion liefert eine Datei (bisher geschah nichts); Dateiname „zetteltour-zettel-west.xlsx“, Vorschau wie die Datei, Kastanienweg fehlt",
            PreviewMatches(export, rows) && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-west.xlsx" && rows.All(row => row[StreetName] != "Kastanienweg")
            && export.Href.StartsWith("/export/streets/excel(fileName='zetteltour-zettel-west')?", StringComparison.Ordinal) && session.Errors.Count == 0, $"{export.Name} | {export.Href} {session.ErrorText}");
    }

    private static async Task P4_E11_EmptyPdf(IServiceProvider services, Checks checks)
    {
        await AddTour(services, SuedId, SuedName, "Jugendgruppe C");
        await using var session = await Detail(services, SuedId);
        var page = session.PageNode<StreetsForDistributionTour>();
        checks.That("P4-E11", "Gegeben: die Zetteltour „Zettel Süd“ mit Mitarbeiter „Jugendgruppe C“ und ohne Straße",
            Heading(session) == SuedName && Part(page, "tour-staff") == "Mitarbeiter Jugendgruppe C" && Part(page, "tour-street-count") == "0 Straßen" && Empty(page) is not null,
            $"{Heading(session)} {Part(page, "tour-staff")} {Part(page, "tour-street-count")}");

        var export = await Export(services, session, "PDF");
        var print = Texts(Pdf(export));
        checks.That("P4-E11", "Der Ausdruck zeigt „Zetteltour: Zettel Süd“ und „Team: Jugendgruppe C“", print.Skip(1).Take(2).SequenceEqual(["Zetteltour: Zettel Süd Zetteltour: Zettel Süd", "Team: Jugendgruppe C Team: Jugendgruppe C"]), Shown(print));
        checks.That("P4-E11", "Er enthält keine Straßenzeile und zweimal „Summe Zettel: 0“", print.Count == 5 && print[3] == "Summe Zettel: 0 Summe Zettel: 0" && print[4].Contains("Seite 1 von 1"), Shown(print));
        checks.That("P4-K3", "Leerer Ausdruck: Dateiname „zetteltour-zettel-sued.pdf“; die Vorschau nennt 0 Zeilen, Kopf, Team und zweimal die Summe 0",
            export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-sued.pdf" && export.Name == export.File.FileDownloadName && export.Count == 0 && export.Rows.Length == 0
            && export.Preview.Contains("Zetteltour: Zettel Süd") && export.Preview.Contains("Team: Jugendgruppe C") && export.Preview.Contains("Summe Zettel: 0 · Summe Zettel: 0")
            && export.Preview.Contains("Keine Zeilen. Der Ausdruck enthält nur Kopf, Team und die Summe 0.") && session.Errors.Count == 0, $"{export.Name} | {export.Preview} {session.ErrorText}");
    }

    // ---- Kriterien P4-K1 bis P4-K4 über die Beispiele hinaus ----

    private static async Task ListDetailAndEmptyStates(IServiceProvider services, Checks checks)
    {
        await AddTour(services, SuedId, SuedName, "   ");
        await using var list = await List(services);
        var cards = Cards(list);
        string[] Line(Node card) => [CardName(card), Plain(card.All(node => node.HasClass("ctm-muted")).Single()), .. Badges(card)];
        checks.That("P4-K1", "Die Tourliste zeigt je Tour Name, Mitarbeiter, Straßenzahl und Zettelzahl nach Namen; ohne Mitarbeiter steht „Mitarbeiter offen“",
            cards.Select(card => string.Join(" | ", Line(card))).SequenceEqual(["Zettel Ost | Mitarbeiter Jugendgruppe B | 1 Straße | 30 Zettel | Rückmeldung offen", "Zettel Süd | Mitarbeiter offen | 0 Straßen | 0 Zettel",
                "Zettel West | Mitarbeiter Jugendgruppe A | 3 Straßen | 100 Zettel | Rückmeldung offen"]), Shown(cards.Select(card => string.Join(" | ", Line(card)))));
        var actions = cards.SelectMany(card => card.All(node => node.Name == "a").Select(link => $"{link.Attr("aria-label")} -> {list.PathOf(link)}")).ToList();
        checks.That("P4-K1", "Jede Tour hat die sichtbaren Aktionen „Straßen öffnen“ und „Bearbeiten“; gleichlautende Aktionen tragen den Namen ihrer Tour als zugänglichen Namen",
            actions.SequenceEqual(new[] { (Stock.OstId, Stock.OstName), (SuedId, SuedName), (Stock.WestId, Stock.WestName) }.SelectMany(tour => new[]
                { $"Straßen öffnen: {tour.Item2} -> /distribution-tours/{tour.Item1}/streets", $"{tour.Item2} bearbeiten -> /distribution-tour/edit/{tour.Item1}" }))
            && cards.All(card => card.All(node => node.Name == "a").Select(Plain).SequenceEqual(["Straßen öffnen", "Bearbeiten"])), Shown(actions));
        var head = list.PageNode<DistributionTours>().All(node => node.HasClass("ctm-page-head")).Single();
        checks.That("P4-K1", "Im Kopf der Liste stehen „Exportieren“ und „Neue Zetteltour“ zur eigenen Seite; die Liste öffnet keinen Dialog",
            Heading(list) == "Zetteltouren" && list.PathOf(Link(head, "Neue Zetteltour")) == "/distribution-tour/add" && head.All(node => node.Name == "button").Select(Plain).SequenceEqual(["Exportieren"])
            && list.OpenedDialogs.Count == 0 && list.Errors.Count == 0, list.ErrorText);

        await using var detail = await Detail(services, SuedId);
        var page = detail.PageNode<StreetsForDistributionTour>();
        var empty = Empty(page);
        checks.That("P4-K2", "Leeres Tourdetail: „Mitarbeiter offen“, 0 Straßen, 0 Zettel und der Leerzustand mit dem Link „Straßen öffnen“ zur Straßenliste",
            Part(page, "tour-staff") == "Mitarbeiter offen" && Part(page, "tour-street-count") == "0 Straßen" && Part(page, "tour-form-count") == "0 Zettel"
            && empty is not null && Plain(empty.All(node => node.Name == "h2").Single()) == EmptyDetail && detail.PathOf(Link(empty, "Straßen öffnen")) == "/streets"
            && page.All(node => node.Name == "table").Count() == 0, empty is null ? "kein Leerzustand" : Plain(empty));
        checks.That("P4-K2", "Der Kopf des Tourdetails bietet „Exportieren“ und „Bearbeiten“ der Tour mit dem zugänglichen Namen „Zettel Süd bearbeiten“",
            detail.PathOf(Link(page, "Bearbeiten")) == $"/distribution-tour/edit/{SuedId}" && Link(page, "Bearbeiten").Attr("aria-label") == "Zettel Süd bearbeiten"
            && page.All(node => node.Name == "button").Select(Plain).SequenceEqual(["Exportieren"]), Link(page, "Bearbeiten").Attr("aria-label"));

        // Eine Straße: Einzahl im Kopf, Hausnummernbereich wie im Entwurf.
        await using var ost = await Detail(services, Stock.OstId);
        await using var west = await Detail(services);
        string Ranges(UiSession session) => string.Join(", ", session.PageNode<StreetsForDistributionTour>().All(node => node.Name == "td" && node.Attr("data-label") == "Nummern").Select(Plain));
        checks.That("P4-K2", "Das Tourdetail zeigt je Straße Ortsteil und Hausnummernbereich („ab 3“, „1–30“) und zählt eine einzelne Straße in der Einzahl",
            Part(ost.PageNode<StreetsForDistributionTour>(), "tour-street-count") == "1 Straße" && Ranges(ost) == "1–20" && Ranges(west) == "ab 3, 1–30, 1–60"
            && west.PageNode<StreetsForDistributionTour>().All(node => node.Name == "td" && node.Attr("data-label") == "Ortsteil").Select(Plain).SequenceEqual(["Nord", "Süd", "Nord"]),
            $"{Ranges(ost)} | {Ranges(west)}");

        // Tour nicht (mehr) vorhanden: Detail und Bearbeiten zeigen den Rückweg.
        foreach (var (name, open) in new (string, Func<Task<UiSession>>)[]
        {
            ("Tourdetail mit unbekannter ID", () => Detail(services, "gibt-es-nicht")), ("Bearbeiten mit unbekannter ID", () => Edit(services, "gibt-es-nicht")),
            ("Bearbeiten ohne ID", () => UiSession.Start<EditDistributionTour>(services, "distribution-tour/edit", signedIn: true))
        })
        {
            await using var unknown = await open();
            var content = unknown.Tree().All(node => node.HasClass("ctm-page")).Single();
            var hint = Empty(content);
            checks.That(name.StartsWith("Tourdetail", StringComparison.Ordinal) ? "P4-K2" : "P4-K1", $"{name}: „Tour nicht gefunden“ mit dem Rückweg „Alle Zetteltouren“, ohne Tabelle und ohne Formular",
                Heading(unknown) == "Tour nicht gefunden" && hint is not null && Plain(hint.All(node => node.Name == "h2").Single()) == "Diese Tour gibt es nicht (mehr)"
                && hint.All(node => node.Name == "a").Select(link => $"{Plain(link)} -> {unknown.PathOf(link)}").SequenceEqual(["Alle Zetteltouren -> /distribution-tours"])
                && content.All(node => node.Name is "form" or "table").Count() == 0 && unknown.Errors.Count == 0, $"{Heading(unknown)} {unknown.ErrorText}");
        }

        // Dieselbe geöffnete Seite lädt bei einer anderen Tour-ID den neuen Bestand.
        await using var scope = services.CreateAsyncScope();
        await using var renderer = new PilotRenderer(scope.ServiceProvider);
        var component = await renderer.RenderRoot<StreetsForDistributionTour>(new() { ["distributionTourId"] = Stock.WestId });
        await renderer.SetParameters(component, new() { ["distributionTourId"] = Stock.OstId });
        var other = await renderer.Tree(component);
        checks.That("P4-K2", "Das bereits geöffnete Tourdetail zeigt bei einer neuen Tour-ID die Straßen der neuen Tour",
            Part(other, "page-title") == Stock.OstName && StreetRows(other).Select(row => row.Name).SequenceEqual(["Kastanienweg"]) && renderer.Errors.Count == 0,
            Shown(StreetRows(other).Select(row => row.Name)));

        // Leere Tourliste zuletzt: Die übrigen Ansichten sind schon gerendert.
        await Store.Query(services, db => db.Streets.ExecuteUpdateAsync(set => set.SetProperty(street => street.DistributionTourId, (string?)null)));
        await Store.Query(services, db => db.DistributionTours.ExecuteDeleteAsync());
        await using var none = await List(services);
        var noTours = Empty(none.PageNode<DistributionTours>());
        checks.That("P4-K1", "Ohne Zetteltouren zeigt die Liste „Noch keine Zetteltour“ mit „Neue Zetteltour“",
            noTours is not null && Plain(noTours.All(node => node.Name == "h2").Single()) == "Noch keine Zetteltour" && none.PathOf(Link(noTours, "Neue Zetteltour")) == "/distribution-tour/add"
            && Cards(none).Count == 0 && none.Errors.Count == 0, noTours is null ? "kein Leerzustand" : Plain(noTours));
    }

    private static async Task FormMessagesAndGuards(IServiceProvider services, Checks checks)
    {
        var before = await TourNames(services);
        await using var session = await Add(services);
        await session.Type("Staff", "Jugendgruppe C");
        await session.Save(Pilot.Trigger.SaveButton);
        var field = session.Field("Name");
        var summary = session.Tree().ById("err-summary");
        checks.That("P4-K1", "Ohne Namen steht unter „Name der Tour“ die Meldung „Bitte Tournamen angeben.“; die Seite bleibt, der Mitarbeiter bleibt stehen, und es entsteht keine Tour",
            session.ErrorAt("Name") == NameMessage && session.VisibleErrors().SequenceEqual([NameMessage]) && session.Value("Staff") == "Jugendgruppe C"
            && session.Nav.Navigations.Count == 0 && (await TourNames(services)).SequenceEqual(before), $"{session.ErrorAt("Name")} {Shown(session.VisibleErrors())}");
        checks.That("P4-K4", "Feldfehler: Das Feld ist als ungültig markiert und mit der Meldung verknüpft, die Meldung und die Fehlerliste sind ein Alarm, der Fokus geht ins Feld",
            field.Attr("aria-invalid") == "true" && field.Attr("aria-describedby") == "f-Name-err" && session.Tree().ById("f-Name-err")?.Attr("role") == "alert"
            && summary?.Attr("role") == "alert" && Plain(summary).Contains("Name der Tour: Bitte Tournamen angeben.") && session.Js.LastFocus == "f-Name", $"Fokus={session.Js.LastFocus}");
        await session.Click(summary!.All(node => node.Name == "button").Single());

        await session.Type("Name", "   ");
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P4-K1", "Ein Name nur aus Leerzeichen gilt als fehlend", session.ErrorAt("Name") == NameMessage && (await TourNames(services)).SequenceEqual(before) && session.Value("Name") == "   ", session.ErrorAt("Name"));

        // Leerraum fällt weg; zweimaliges Absenden ergibt eine Tour.
        await session.Type("Name", "  Zettel Süd ");
        await session.Type("Staff", "  Jugendgruppe C  ");
        await session.Save(Pilot.Trigger.SaveButton);
        await session.Save(Pilot.Trigger.SaveButton);
        var stored = await Store.Query(services, db => db.DistributionTours.AsNoTracking().Where(tour => tour.Name == SuedName).ToListAsync());
        checks.That("P4-K1", "Name und Mitarbeiter stehen ohne Leerraum in der Datenbank; zweimaliges Absenden erzeugt genau eine Tour und eine Navigation zum Tourdetail",
            stored is [{ Staff: "Jugendgruppe C" }] && session.Nav.Navigations.SequenceEqual([($"{ListAddress}/{stored[0].Id}/streets", false)]) && session.Errors.Count == 0,
            $"Touren={stored.Count}, Navigationen={session.Nav.Navigations.Count} {session.ErrorText}");

        // Wurde die Tour inzwischen gelöscht, bleiben Seite und Eingaben mit einem deutschen Hinweis stehen.
        await using var edit = await Edit(services, stored[0].Id);
        await Store.Query(services, db => db.DistributionTours.Where(tour => tour.Id == stored[0].Id).ExecuteDeleteAsync());
        await edit.Type("Staff", "Pfadfinder Süd");
        await edit.Save(Pilot.Trigger.SaveButton);
        var failure = edit.Tree().ById("form-error");
        checks.That("P4-K1", "Wurde die Tour inzwischen gelöscht, zeigt die Seite einen deutschen Hinweis als Alarm; die Eingaben bleiben, es entsteht keine Tour",
            failure?.Attr("role") == "alert" && Plain(failure).StartsWith("Die Tour konnte nicht gespeichert werden.", StringComparison.Ordinal) && edit.Value("Staff") == "Pfadfinder Süd"
            && edit.Nav.Navigations.Count == 0 && edit.Js.LastFocus == "form-error" && (await TourNames(services)).SequenceEqual(before) && edit.Errors.Count == 0,
            failure is null ? "kein Hinweis" : Plain(failure));

        // Abbrechen führt ohne Speichern zurück: aus „Neue Zetteltour“ zur Liste, aus „Bearbeiten“ zum Tourdetail.
        await using var add = await Add(services);
        await using var west = await Edit(services, Stock.WestId);
        checks.That("P4-K1", "„Abbrechen“ führt aus „Neue Zetteltour“ zur Liste und aus „Bearbeiten“ zum Tourdetail",
            add.PathOf(Link(add.PageNode<AddDistributionTour>(), "Abbrechen")) == "/distribution-tours"
            && west.PathOf(Link(west.PageNode<EditDistributionTour>(), "Abbrechen")) == $"/distribution-tours/{Stock.WestId}/streets", west.PathOf(Link(west.PageNode<EditDistributionTour>(), "Abbrechen")));

        // Der Dienst selbst nimmt keine Tour ohne Namen an.
        await using var scope = services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ApplicationDbService>();
        var rejected = 0;
        try { await service.CreateDistributionTour("test", new DistributionTour { Name = " " }); } catch (ArgumentException) { rejected++; }
        try { await service.UpdateDistributionTour("test", Stock.WestId, new DistributionTour { Name = "" }); } catch (ArgumentException) { rejected++; }
        checks.That("P4-K1", "Auch der Dienst lehnt eine Tour ohne Namen beim Anlegen und beim Ändern ab", rejected == 2 && (await TourNames(services)).SequenceEqual(before), $"abgelehnt={rejected}");
    }

    private static async Task DeleteFreeTourAndRecheck(IServiceProvider services, Checks checks)
    {
        const string freeId = "p4-zettel-frei";
        await AddTour(services, freeId, "Zettel Frei", "Jugendgruppe D");
        await using var scope = services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ApplicationDbService>();
        var blocked = false;
        try { await service.DeleteDistributionTour(Stock.WestId); }
        catch (DistributionTourHasStreetsException ex) { blocked = ex.Streets.SequenceEqual(["Ahornweg", "Birkenallee", "Eichenstraße"]); }
        checks.That("P4-K1", "Der Dienst löscht eine Tour mit Straßen nicht und nennt ihre Straßen nach Namen; Tour und Straßen bleiben",
            blocked && await Store.Query(services, db => db.Streets.CountAsync(street => street.DistributionTourId == Stock.WestId)) == 3
            && (await TourNames(services)).Contains(Stock.WestName), $"gesperrt={blocked}");

        // Zwei Straßen: Mehrzahl an beiden Stellen des Dialogs.
        await Assign(services, Stock.Lindenstrasse, Stock.OstId, 20);
        await using (var ost = await Edit(services, Stock.OstId))
        {
            await ost.ClickWithoutWaiting(ost.NativeButton("Löschen"));
            await ost.WaitFor(() => ost.OpenedDialogs.Count == 1, "Sperrdialog mit zwei Straßen");
            var text = Dialogs(ost).Single().All(node => node.Name == "p").Select(node => node.Text().Trim()).ToList();
            checks.That("P4-K1", "Mit zwei Straßen nennt der Sperrdialog beide nach Namen und steht an beiden Stellen in der Mehrzahl",
                text.SequenceEqual(["„Zettel Ost“ hat noch 2 Straßen: Kastanienweg, Lindenstraße. Ordnen Sie diese Straßen zuerst einer anderen Tour oder keiner Tour zu. Danach lässt sich die Tour löschen."])
                && Dialogs(ost).Single().All(node => node.Name == "button").Select(Plain).SequenceEqual(["Schließen"]), Shown(text));
            var escaped = await ost.EscapeRadzenDialog();
            await ost.WaitFor(() => ost.Js.LastFocus == "delete-tour" && Dialogs(ost).Count == 0, "Sperrdialog schließt mit Esc");
            checks.That("P4-K4", "Der Sperrdialog schließt mit Esc und gibt den Fokus an „Löschen“ zurück; die Tour bleibt",
                escaped && ost.Js.LastFocus == "delete-tour" && (await TourNames(services)).Contains(Stock.OstName) && ost.Errors.Count == 0, $"Esc={escaped} {ost.ErrorText}");
        }
        await Assign(services, Stock.Lindenstrasse, null, 0);

        // Freie Tour: Rückfrage, Abbrechen, Esc, erneute Belegungsprüfung beim Bestätigen, dann Löschen.
        await using var session = await Edit(services, freeId);
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 1, "Rückfrage");
        var question = Dialogs(session).Single();
        checks.That("P4-K1", "Eine Tour ohne Straßen braucht eine Bestätigung: Die Rückfrage „Tour löschen?“ nennt die Tour und bietet „Abbrechen“ und „Tour löschen“",
            session.OpenedDialogs.Single() == "Tour löschen?" && Plain(question).Contains("„Zettel Frei“ wird gelöscht. Ihr ist keine Straße zugeordnet, Abholungen sind nicht betroffen. Das lässt sich nicht rückgängig machen.")
            && question.All(node => node.Name == "button").Select(Plain).SequenceEqual(["Abbrechen", "Tour löschen"]) && session.LastDialogOptions is { CloseDialogOnEsc: true, ShowClose: false },
            $"{session.OpenedDialogs.Single()}: {Plain(question)}");
        Node Button(string text) => Dialogs(session).Single().All(node => node.Name == "button" && Plain(node) == text).Single();
        int FocusOnDelete() => session.Js.FocusCalls.Count(target => target == "delete-tour");
        await session.ClickWithoutWaiting(Button("Abbrechen"));
        await session.WaitFor(() => FocusOnDelete() == 1, "Fokus nach Abbrechen");
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 2, "Rückfrage nach erneutem Öffnen");
        var escapedQuestion = await session.EscapeRadzenDialog();
        await session.WaitFor(() => FocusOnDelete() == 2, "Fokus nach Esc");
        checks.That("P4-K1", "Abbrechen und Esc schließen die Rückfrage, lassen die Tour bestehen und geben den Fokus an „Löschen“ zurück",
            escapedQuestion && (await TourNames(services)).Contains("Zettel Frei") && Dialogs(session).Count == 0 && session.PageShown<EditDistributionTour>() && session.Nav.Navigations.Count == 0,
            $"Esc={escapedQuestion}, Touren={Shown(await TourNames(services))}");

        // Zwischen Rückfrage und Löschbefehl ordnet ein zweiter Datenkontext der Tour eine Straße zu.
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 3, "Rückfrage vor der Zuordnung");
        await Assign(services, Stock.Lindenstrasse, freeId, 20);
        await session.ClickWithoutWaiting(Button("Tour löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 4, "Sperre nach geänderter Zuordnung");
        var recheck = Dialogs(session).Single().All(node => node.Name == "p").Select(node => node.Text().Trim()).ToList();
        var kept = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(street => street.Id == Stock.Lindenstrasse));
        checks.That("P4-K1", "Der Dienst prüft die Belegung beim Löschen erneut: Eine Zuordnung zwischen Rückfrage und Löschbefehl sperrt die Tour, und die Straße bleibt mit Tour und Zettelzahl erhalten",
            session.OpenedDialogs.Last() == "Tour kann nicht gelöscht werden"
            && recheck.SequenceEqual(["„Zettel Frei“ hat noch 1 Straße: Lindenstraße. Ordnen Sie diese Straße zuerst einer anderen Tour oder keiner Tour zu. Danach lässt sich die Tour löschen."])
            && kept is { DistributionTourId: freeId, DistributionTourFormCount: 20 } && (await TourNames(services)).Contains("Zettel Frei"), Shown(recheck));
        await session.ClickWithoutWaiting(session.NativeButton("Schließen"));
        await session.WaitFor(() => Dialogs(session).Count == 0, "Sperre geschlossen");

        // Der Fremdschlüssel schützt auch den direkten Löschbefehl ohne Vorabprüfung.
        var foreignKey = false;
        try { await Store.Query(services, db => db.DistributionTours.Where(tour => tour.Id == freeId).ExecuteDeleteAsync()); }
        catch (System.Data.Common.DbException) { foreignKey = true; }
        checks.That("P4-K1", "Der bestehende Fremdschlüssel lässt den direkten Löschbefehl für eine belegte Tour nicht zu",
            foreignKey && (await TourNames(services)).Contains("Zettel Frei"), $"abgelehnt={foreignKey}");

        await Assign(services, Stock.Lindenstrasse, null, 0);
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 5, "Rückfrage der freien Tour");
        await session.ClickWithoutWaiting(Button("Tour löschen"));
        await session.WaitFor(() => session.Nav.Uri == ListAddress, "Löschen öffnet die Tourliste");
        await session.Show<DistributionTours>();
        checks.That("P4-K1", "Bestätigt löscht die freie Tour endgültig und führt zur Tourliste mit „Tour gelöscht: Zettel Frei.“; die übrigen Touren und alle Straßen bleiben",
            (await TourNames(services)).SequenceEqual([Stock.OstName, Stock.WestName]) && session.StatusLines().SequenceEqual(["Tour gelöscht: Zettel Frei."])
            && Cards(session).Select(CardName).SequenceEqual([Stock.OstName, Stock.WestName]) && await Store.Query(services, db => db.Streets.CountAsync()) == 5
            && session.Errors.Count == 0, $"{Shown(await TourNames(services))} {Shown(session.StatusLines())} {session.ErrorText}");

        // Ein Tourname mit Markup-Zeichen steht überall als Text da, auch in beiden Dialogen.
        const string markupId = "p4-zettel-markup";
        const string markupName = "<b>Fett</b> & Söhne";
        await AddTour(services, markupId, markupName, "Team");
        await using var literal = await Edit(services, markupId);
        await literal.ClickWithoutWaiting(literal.NativeButton("Löschen"));
        await literal.WaitFor(() => literal.OpenedDialogs.Count == 1, "Rückfrage mit Markup-Zeichen");
        var asked = Dialogs(literal).Single();
        var askedText = Plain(asked.ById("confirm-text")!);
        await literal.ClickWithoutWaiting(asked.ById("confirm-cancel")!);
        await Assign(services, Stock.Lindenstrasse, markupId, 1);
        await literal.ClickWithoutWaiting(literal.NativeButton("Löschen"));
        await literal.WaitFor(() => literal.OpenedDialogs.Count == 2, "Sperrdialog mit Markup-Zeichen");
        var locked = Dialogs(literal).Single();
        await using var cards = await List(services);
        checks.That("P4-K4", "Ein Tourname mit Markup-Zeichen erscheint in Überschrift, Tourliste, Rückfrage und Sperrdialog wörtlich als Text",
            Heading(literal) == $"{markupName} bearbeiten" && askedText.StartsWith($"„{markupName}“ wird gelöscht.", StringComparison.Ordinal) && asked.All(node => node.Name == "b").Count() == 0
            && Plain(locked.All(node => node.Name == "p").Single()).StartsWith($"„{markupName}“ hat noch 1 Straße: Lindenstraße.", StringComparison.Ordinal) && locked.All(node => node.Name == "b").Count() == 0
            && Cards(cards).Select(CardName).Contains(markupName) && cards.PageNode<DistributionTours>().All(node => node.Name == "b").Count() == 0 && literal.Errors.Count == 0,
            $"{Heading(literal)} | {askedText} {literal.ErrorText}");
    }

    /// <summary>
    /// Eine Regel für Liste, Detail, Vorschau, CSV, Excel und PDF: nach Namen, bei gleichem Namen nach ID. Der Bestand
    /// unterscheidet sie von der Reihenfolge des Anlegens und von einer Sortierung allein nach ID.
    /// </summary>
    private static async Task OneOrderEverywhere(IServiceProvider services, Checks checks)
    {
        // Zwei Touren „Zettel Nord“: Die später angelegte hat die kleinere ID. „Zettel Anfang“ hat die größte ID und steht nach Namen vorn.
        await AddTour(services, "p4-tour-b", "Zettel Nord", "Team B");
        await AddTour(services, "p4-tour-a", "Zettel Nord", "Team A");
        await AddTour(services, "p4-tour-z", "Zettel Anfang", "Team Z");
        string[] tourIds = ["p4-tour-z", "p4-tour-a", "p4-tour-b", Stock.OstId, Stock.WestId];
        // Zwei Straßen „Ahornweg“ in Zettel West: Die später angelegte hat die kleinere ID. Der Zedernweg hat die kleinste ID und steht nach Namen hinten.
        await Store.Query(services, async db =>
        {
            db.Streets.Add(new StreetEntity { Id = "ex-st-0-zedernweg", Name = "Zedernweg", City = Stock.City, ZipCode = "99999", District = "West", DistributionTourId = Stock.WestId, DistributionTourFormCount = 5 });
            db.Streets.Add(new StreetEntity { Id = "ex-st-a-ahornweg", Name = "Ahornweg", City = "Probedorf", ZipCode = "99998", District = "Dorf", DistributionTourId = Stock.WestId, DistributionTourFormCount = 7 });
            return await db.SaveChangesAsync();
        });
        string[] streetIds = ["ex-st-a-ahornweg", Stock.Ahornweg, Stock.Birkenallee, Stock.Eichenstrasse, "ex-st-0-zedernweg"];

        await using var list = await List(services);
        var cardIds = Cards(list).Select(card => card.Attr("data-tour-id")).ToList();
        var listCsv = await Export(services, list, "CSV");
        var (_, listCsvRows) = await Csv(listCsv);
        var listExcel = await Export(services, list, "Excel", openDialog: false);
        var listExcelRows = Excel(listExcel, out _);
        checks.That("P4-K1", "Tourliste: nach Namen, bei gleichem Namen nach ID, unabhängig von der Reihenfolge des Anlegens",
            cardIds.SequenceEqual(tourIds), Shown(cardIds));
        checks.That("P4-K3", "Tourliste: Vorschau, CSV und Excel stehen in derselben Reihenfolge wie die Liste",
            listCsvRows.Skip(1).Select(row => row[0]).SequenceEqual(tourIds) && listExcelRows.Skip(1).Select(row => row[0]).SequenceEqual(tourIds)
            && PreviewMatches(listCsv, listCsvRows) && PreviewMatches(listExcel, listExcelRows) && listCsv.Count == 5,
            $"CSV {Shown(listCsvRows.Skip(1).Select(row => row[0]))} Excel {Shown(listExcelRows.Skip(1).Select(row => row[0]))}");
        var more = list.DialogNode<DistributionTourExportDialog>().ById("tour-export-more");
        checks.That("P4-K3", "Die Vorschau zeigt die ersten drei Zeilen und nennt die übrigen: „… und 2 weitere Zeilen.“", more is not null && Plain(more) == "… und 2 weitere Zeilen.", more is null ? "kein Hinweis" : Plain(more));

        await using var detail = await Detail(services);
        var rowIds = StreetRows(detail.PageNode<StreetsForDistributionTour>()).Select(row => row.Id).ToList();
        var csv = await Export(services, detail, "CSV");
        var (_, csvRows) = await Csv(csv);
        var excel = await Export(services, detail, "Excel", openDialog: false);
        var excelRows = Excel(excel, out _);
        var pdf = await Export(services, detail, "PDF", openDialog: false);
        var print = Pdf(pdf).Skip(4).SkipLast(1).ToList();
        checks.That("P4-K2", "Tourdetail: nach Straßennamen, bei gleichem Namen nach ID; die Summe zählt alle fünf Straßen",
            rowIds.SequenceEqual(streetIds) && FooterCells(detail.PageNode<StreetsForDistributionTour>()).Select(Plain).SequenceEqual(["Summe", "112"]), Shown(rowIds));
        checks.That("P4-K3", "Tourdetail: CSV und Excel stehen samt Vorschau in der Reihenfolge der Tabelle",
            csvRows.Skip(1).Select(row => row[StreetId]).SequenceEqual(streetIds) && excelRows.Skip(1).Select(row => row[StreetId]).SequenceEqual(streetIds)
            && PreviewMatches(csv, csvRows) && PreviewMatches(excel, excelRows),
            $"CSV {Shown(csvRows.Skip(1).Select(row => row[StreetId]))} Excel {Shown(excelRows.Skip(1).Select(row => row[StreetId]))}");
        checks.That("P4-K3", "Tourdetail: Der Ausdruck und seine Vorschau stehen in derselben Reihenfolge und nennen zweimal die Summe 112",
            print.Count == 6 && TwiceSideBySide(print[0], "Probedorf", "Ahornweg", "7") && TwiceSideBySide(print[1], "Musterstadt", "Ahornweg ab 3", "40")
            && TwiceSideBySide(print[2], "Musterstadt", "Birkenallee 1–30", "25") && TwiceSideBySide(print[3], "Musterstadt", "Eichenstraße 1–60", "35")
            && TwiceSideBySide(print[4], "Musterstadt", "Zedernweg", "5") && TwiceSideBySide(print[5], "Summe Zettel: 112")
            && pdf.Rows.Select(Plain).SequenceEqual(["Probedorf, Ahornweg, 7 · Probedorf, Ahornweg, 7", "Musterstadt, Ahornweg ab 3, 40 · Musterstadt, Ahornweg ab 3, 40", "Musterstadt, Birkenallee 1–30, 25 · Musterstadt, Birkenallee 1–30, 25"])
            && pdf.Count == 5 && pdf.Preview.Contains("Summe Zettel: 112 · Summe Zettel: 112"), Shown(Texts(print)));
        checks.That("P4-K3", "Eine Reihenfolge für alle Ausgaben: Keine Renderfehler", list.Errors.Count == 0 && detail.Errors.Count == 0, list.ErrorText + detail.ErrorText);
    }

    private static async Task ExportRules(IServiceProvider services, Checks checks)
    {
        // CSV maskiert Komma, Anführungszeichen und Zeilenumbruch: Jede Angabe bleibt ein Feld.
        const string staff = "Jugendgruppe \"B\", Team 2\nund Eltern";
        await Store.Query(services, db => db.DistributionTours.Where(tour => tour.Id == Stock.OstId).ExecuteUpdateAsync(set => set.SetProperty(tour => tour.Staff, staff)));
        await using var list = await List(services);
        var listCsv = await Export(services, list, "CSV");
        var (raw, rows) = await Csv(listCsv);
        checks.That("P4-K3", "CSV setzt ein Feld mit Komma, Anführungszeichen und Zeilenumbruch in Anführungszeichen; die Zeile behält ihre sieben Spalten",
            rows.Count == 3 && rows.All(row => row.Length == 7) && rows[1][2] == staff && raw.Contains("\"Jugendgruppe \"\"B\"\", Team 2\nund Eltern\"") && PreviewMatches(listCsv, rows), raw);

        // Leere Auswahl: nur die Kopfzeile, als CSV und als Excel.
        await AddTour(services, SuedId, SuedName, "Jugendgruppe C");
        await using var sued = await Detail(services, SuedId);
        var emptyCsv = await Export(services, sued, "CSV");
        var (emptyRaw, emptyRows) = await Csv(emptyCsv);
        var hint = Plain(sued.DialogNode<DistributionTourExportDialog>());
        var emptyExcel = await Export(services, sued, "Excel", openDialog: false);
        var emptyExcelRows = Excel(emptyExcel, out _);
        checks.That("P4-K3", "Eine leere Auswahl ergibt nur die Kopfzeile: Das Tourdetail ohne Straßen liefert als CSV und als Excel genau die 16 Spaltenköpfe, und der Dialog sagt das vorher",
            emptyRows.Count == 1 && emptyRaw.TrimEnd('\r', '\n') == StreetHeader && emptyExcelRows.Count == 1 && emptyExcelRows[0].SequenceEqual(StreetHeader.Split(','))
            && hint.Contains("Keine Zeilen. Die Datei enthält nur die Spaltenköpfe.") && emptyCsv.Count == 0 && emptyCsv.Rows.Length == 0
            && emptyCsv.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-sued.csv" && emptyExcel.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-sued.xlsx" && emptyExcel.File.FileDownloadName == emptyExcel.Name,
            $"{emptyRaw} | {emptyCsv.Name} | {emptyExcel.Name}");

        // Beide Dialoge bieten PDF, CSV und Excel.
        string[] Formats(UiSession session) => session.Field("TourExportFormat").All(node => node.Name == "option").Select(Plain).ToArray();
        checks.That("P4-K3", "Formatwahl: Die Tourliste und das Tourdetail bieten PDF, CSV und Excel",
            Formats(list).SequenceEqual(["PDF zum Ausdrucken", "CSV", "Excel"]) && Formats(sued).SequenceEqual(["PDF zum Ausdrucken", "CSV", "Excel"])
            && list.OpenedDialogs.SequenceEqual(["Exportieren: Zetteltouren"]) && sued.OpenedDialogs.SequenceEqual(["Exportieren: Zettel Süd"]), $"{Shown(Formats(list))} {Shown(Formats(sued))}");

        // Der Export des Tourdetails folgt der Tour: Jede der drei Dateien von Zettel West enthält genau deren Straßen.
        await using var west = await Detail(services);
        var westCsv = await Export(services, west, "CSV");
        var (_, westRows) = await Csv(westCsv);
        var westExcel = await Export(services, west, "Excel", openDialog: false);
        var westExcelRows = Excel(westExcel, out _);
        var westPdf = Texts(Pdf(await Export(services, west, "PDF", openDialog: false)));
        checks.That("P4-K3", "Der Export des Tourdetails folgt der Tour: PDF, CSV und Excel von Zettel West enthalten Ahornweg, Birkenallee und Eichenstraße, nie Kastanienweg oder Lindenstraße",
            westRows.Skip(1).Select(row => row[StreetName]).SequenceEqual(["Ahornweg", "Birkenallee", "Eichenstraße"]) && westExcelRows.Skip(1).Select(row => row[StreetName]).SequenceEqual(["Ahornweg", "Birkenallee", "Eichenstraße"])
            && westPdf.Count == 9 && new[] { "Kastanienweg", "Lindenstraße" }.All(other => !westPdf.Any(line => line.Contains(other)) && westRows.All(row => row[StreetName] != other) && westExcelRows.All(row => row[StreetName] != other)),
            Shown(westPdf));

        // Die bisherigen Adressen behalten ihre Möglichkeiten: ausdrücklicher Dateiname, Sortierung, Zeilenlimit, alle Straßen ohne Angabe.
        await using var scope = services.CreateAsyncScope();
        ExportController Controller(string query) => new(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService(), scope.ServiceProvider.GetRequiredService<AccessService>())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { Request = { QueryString = new QueryString(query) } } }
        };
        var legacy = (FileStreamResult)await Controller("?$orderBy=Name%20desc&$top=1").ExportDistributionToursToCSV(fileName: "touren-probe");
        var (_, legacyRows) = await CollectionExamples.ReadCsv(legacy);
        var allStreets = (FileStreamResult)await Controller(string.Empty).ExportStreetsToCSV();
        var (_, allStreetRows) = await CollectionExamples.ReadCsv(allStreets);
        var plain = (FileStreamResult)await Controller(string.Empty).ExportDistributionToursToExcel();
        checks.That("P4-K3", "Die bisherigen Adressen behalten ihre Möglichkeiten: ausdrücklicher Dateiname, Sortierung und Zeilenlimit für Zetteltouren; der allgemeine Straßenexport liefert ohne Angabe weiter alle Straßen",
            legacy.FileDownloadName == "touren-probe.csv" && legacyRows.Count == 2 && legacyRows[1][1] == Stock.WestName
            && allStreets.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Strassen.csv" && allStreetRows.Count == 6 && allStreetRows[0].Length == 16 && plain.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.xlsx",
            $"{legacy.FileDownloadName} {legacyRows.Count} | {allStreets.FileDownloadName} {allStreetRows.Count} | {plain.FileDownloadName}");

        checks.That("P4-K3", "Dateinamen nach dem Entwurf: „zetteltouren“ und „zetteltour-“ mit dem Tournamen, Umlaute als ae, oe, ue und ß als ss",
            DistributionTourFiles.ListName == "zetteltouren" && DistributionTourFiles.DetailName("Zettel Süd") == "zetteltour-zettel-sued" && DistributionTourFiles.DetailName("Straße Ödland / Übersee") == "zetteltour-strasse-oedland-uebersee"
            && DistributionTourFiles.DetailName(" ") == "zetteltour" && CollectionTourFiles.DetailName("Tour Süd") == "sammeltour-tour-sued",
            DistributionTourFiles.DetailName("Straße Ödland / Übersee"));
        checks.That("P4-K3", "Exportregeln: Keine Renderfehler", list.Errors.Count == 0 && sued.Errors.Count == 0 && west.Errors.Count == 0, list.ErrorText + sued.ErrorText + west.ErrorText);
    }

    /// <summary>
    /// Die Adressen des Exportdialogs über die Anfragepipeline von ASP.NET Core: Routen mit Dateiname, Abfrageteil
    /// und Anhang. Alle Adressen verlangen die Anmeldung.
    /// </summary>
    private static async Task DownloadsOverHttp(IServiceProvider services, Checks checks)
    {
        await using var list = await List(services);
        await using var detail = await Detail(services);
        var links = new List<(string Name, string Href)>();
        foreach (var format in new[] { "CSV", "Excel" })
        {
            var export = await Export(services, list, format, openDialog: links.Count == 0);
            links.Add((export.Name, export.Href));
        }
        foreach (var format in new[] { "PDF", "CSV", "Excel" })
        {
            var export = await Export(services, detail, format, openDialog: links.Count == 2);
            links.Add((export.Name, export.Href));
        }
        links.Add(($"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.pdf", CombinedPdfAddress));
        links.Add(("beispiel.pdf", CombinedPdfAddress + "(fileName='beispiel')?$select=City,Name"));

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
        var cookie = options.TicketDataFormat.Protect(new AuthenticationTicket(new ClaimsPrincipal(identity), IdentityConstants.ApplicationScheme));
        foreach (var (name, href) in links)
        {
            var anonymous = await server.Get(href);
            checks.That("P4-K3", $"Ohne Anmeldung bleibt die Datei {name} geschützt",
                anonymous.StatusCode == StatusCodes.Status401Unauthorized && anonymous.Size == 0 && anonymous.Disposition.Length == 0,
                anonymous.StatusCode.ToString());
            var signedIn = await server.Get(href, $"{options.Cookie.Name}={cookie}");
            checks.That("P4-K3", $"HTTP-Download als angemeldete Orga liefert die Datei „{name}“ als Anhang: {href.Split('?')[0]}",
                signedIn.StatusCode == StatusCodes.Status200OK && signedIn.Size > 0 && signedIn.Disposition.StartsWith("attachment;", StringComparison.Ordinal)
                && signedIn.Disposition.Contains($"filename={name}", StringComparison.Ordinal), $"{signedIn.StatusCode} {signedIn.Disposition}");
        }
        await Store.Query(services, db => db.Streets.ExecuteUpdateAsync(update => update.SetProperty(street => street.DistributionTourId, (string?)null)));
        var emptyPdf = await server.Get(CombinedPdfAddress, $"{options.Cookie.Name}={cookie}");
        checks.That("P4-K3", "Der direkte Sammeldruck antwortet ohne druckbare Tour mit 204 ohne Datei",
            emptyPdf.StatusCode == StatusCodes.Status204NoContent && emptyPdf.Size == 0 && emptyPdf.Disposition.Length == 0,
            $"{emptyPdf.StatusCode} {emptyPdf.Disposition}");
        await app.StopAsync();

        // P4 behält die Adressen bei. Seit #36 gilt die Anmeldung für den gesamten Controller.
        string[] Templates(string name, params Type[] parameters) => typeof(ExportController).GetMethod(name, parameters)!.GetCustomAttributes<HttpGetAttribute>().Select(route => route.Template!).ToArray();
        (string Name, Type[] Parameters, string[] Routes)[] actions =
        [
            (nameof(ExportController.ExportDistributionToursToCSV), [typeof(string)], ["/export/distributiontours/csv", "/export/distributiontours/csv(fileName='{fileName}')"]),
            (nameof(ExportController.ExportDistributionToursToExcel), [typeof(string)], ["/export/distributiontours/excel", "/export/distributiontours/excel(fileName='{fileName}')"]),
            (nameof(ExportController.ExportDistributionToursToPDF), [typeof(string), typeof(string)], ["export/distributiontours/{distributionTourId}/streets/pdf", "export/distributiontours/{distributionTourId}/streets/pdf(fileName='{fileName}')"]),
            (nameof(ExportController.ExportStreetsToCSV), [typeof(string)], ["/export/streets/csv", "/export/streets/csv(fileName='{fileName}')"]),
            (nameof(ExportController.ExportStreetsToExcel), [typeof(string)], ["/export/streets/excel", "/export/streets/excel(fileName='{fileName}')"])
        ];
        var changed = actions.Where(action => !Templates(action.Name, action.Parameters).SequenceEqual(action.Routes)).Select(action => action.Name).ToList();
        checks.That("P4-K4", "G2: Die fünf Downloadadressen bleiben erhalten und der gesamte Exportcontroller verlangt die Anmeldung",
            changed.Count == 0 && typeof(ExportController).IsDefined(typeof(AuthorizeAttribute)), Shown(changed));
        checks.That("P4-K4", "Downloads über HTTP: Keine Renderfehler", list.Errors.Count == 0 && detail.Errors.Count == 0, list.ErrorText + detail.ErrorText);
    }

    private static async Task SharedRules(IServiceProvider services, Checks checks)
    {
        await AddTour(services, SuedId, SuedName, string.Empty);
        await using var list = await List(services);
        await using var add = await Add(services);
        await using var addInvalid = await Add(services);
        await addInvalid.Save(Pilot.Trigger.SaveButton);
        await using var edit = await Edit(services, Stock.WestId);
        await using var detail = await Detail(services);
        await using var emptyDetail = await Detail(services, SuedId);
        await using var unknownDetail = await Detail(services, "gibt-es-nicht");
        await using var unknownEdit = await Edit(services, "gibt-es-nicht");
        var configuration = services.GetRequiredService<IConfiguration>();

        var forms = new (string Name, UiSession Session, Node Page)[]
        {
            ("Neue Zetteltour", add, add.PageNode<AddDistributionTour>()), ("Neue Zetteltour mit Fehler", addInvalid, addInvalid.PageNode<AddDistributionTour>()),
            ("Bearbeiten", edit, edit.PageNode<EditDistributionTour>())
        };
        (string Name, UiSession Session, Node Page)[] views =
        [
            .. forms, ("Tourliste", list, list.PageNode<DistributionTours>()), ("Tourdetail", detail, detail.PageNode<StreetsForDistributionTour>()),
            ("leeres Tourdetail", emptyDetail, emptyDetail.PageNode<StreetsForDistributionTour>()), ("Tour nicht gefunden", unknownDetail, unknownDetail.PageNode<StreetsForDistributionTour>()),
            ("Bearbeiten ohne Tour", unknownEdit, unknownEdit.PageNode<EditDistributionTour>())
        ];

        // Exportdialoge beider Ansichten gehören zu den geprüften Flächen.
        await detail.ClickWithoutWaiting(detail.NativeButton("Exportieren"));
        await detail.WaitFor(detail.DialogOpen<DistributionTourExportDialog>, "Exportdialog des Tourdetails");
        var dialog = detail.DialogNode<DistributionTourExportDialog>();
        var dialogOptions = detail.LastDialogOptions;

        // G1: Schaltflächen und Links in Knopfform mit einer Klasse des Rahmens und mindestens 44 Pixeln.
        var used = new HashSet<string>();
        var unstyled = new List<string>();
        foreach (var (name, scope) in views.Select(view => (view.Name, view.Page)).Append(("Exportdialog", dialog)))
        {
            foreach (var control in scope.All(node => node.Name is "button" or "a"))
            {
                var classes = (control.Attr("class") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray();
                if (classes.Contains("ctm-btn") || classes.Contains("ctm-link-btn")) used.Add(string.Join(" ", classes));
                else unstyled.Add($"{name}: <{control.Name} class=\"{control.Attr("class")}\">{control.Text().Trim()}");
            }
        }
        var small = Rules.ButtonClassesBelow44(used);
        var css = File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "wwwroot", "css", "site.css"));
        checks.That("P4-K4", "Die Warnfarbe des privilegierten Rechts überschreibt keine normalen Tourenzähler",
            !Regex.IsMatch(css, @"(?m)^\.ctm-badge\s*\{[^}]*--ctm-warn-") && css.Contains(".ctm-badge.warn"), "Globale Warnfarbe");
        checks.That("P4-K4", "G1: Jede Schaltfläche und jeder Link in Knopfform der Zettelverteilung nutzt ctm-btn oder ctm-link-btn, auch im Exportdialog",
            unstyled.Count == 0 && new[] { "ctm-btn", "ctm-btn primary", "ctm-btn ghost", "ctm-btn danger", "ctm-link-btn" }.All(used.Contains), $"{Shown(unstyled)} verwendet={Shown(used)}");
        checks.That("P4-K4", $"G1: Keine der {used.Count} verwendeten Klassenkombinationen liegt unter 44 Pixeln; Felder, die Formatwahl und die Schaltflächen der Rückfrage sind ebenfalls mindestens 44 Pixel hoch",
            small.Count == 0 && Regex.IsMatch(Rules.StyleBody(".ctm-field input, .ctm-field select, .ctm-field textarea"), @"min-height:\s*44px")
            && Regex.IsMatch(css, @"\.ctm-app \.rz-dialog-confirm-buttons button\s*\{[^}]*min-height:\s*44px"), Shown(small));

        // G1: Tabelle des Tourdetails mit Beschriftungen für die Kartenansicht, Summenzeile mit Beschriftung je Zelle.
        var table = detail.PageNode<StreetsForDistributionTour>().All(node => node.Name == "table").Single();
        var cells = table.All(node => node.Name == "tbody").Single().All(node => node.Name == "tr").Select(row => row.Children.Where(child => child.Name == "td").ToList()).ToList();
        var footer = FooterCells(detail.PageNode<StreetsForDistributionTour>());
        checks.That("P4-K4", "G1: Die Tabelle des Tourdetails nutzt ctm-table mit unsichtbarer Beschriftung, Spaltenköpfen, title-cell, data-label „Ortsteil“, „Nummern“ und „Zettel“ und der Aktionszelle mit „Bearbeiten“ in jeder Zeile",
            table.HasClass("ctm-table") && table.All(node => node.Name == "caption").Single() is var caption && caption.HasClass("ctm-sr-only") && Plain(caption) == "Straßen der Tour"
            && table.All(node => node.Name == "th").Select(header => $"{Plain(header)}/{header.Attr("scope")}").SequenceEqual(["Straße/col", "Ortsteil/col", "Hausnummern/col", "Zettel/col", "Aktion/col"])
            && cells.Count == 3 && cells.All(row => row[0].HasClass("title-cell") && row[1].Attr("data-label") == "Ortsteil" && row[2].Attr("data-label") == "Nummern"
                && row[3].Attr("data-label") == "Zettel" && row[3].HasClass("num") && row.Count == 5 && row[4].HasClass("action-cell")), Shown(cells.SelectMany(row => row.Select(cell => $"{cell.Attr("class")}/{cell.Attr("data-label")}"))));
        checks.That("P4-K4", "G1: Die Summenzeile trägt eine Beschriftung je Zelle („Summe“, „Zettel“); am Smartphone wird sie zur letzten Karte ohne doppelte Beschriftung",
            footer.Select(cell => $"{cell.Attr("data-label")}={Plain(cell)}").SequenceEqual(["Summe=Summe", "Zettel=100"]) && footer[0].HasClass("title-cell") && footer[0].Attr("colspan") == "3" && footer[1].HasClass("num")
            && Rules.StyleBody(".ctm-table tfoot td").Contains("font-weight: 700") && Rules.StyleBody(".ctm-table tfoot", phone: true) == "display: block; width: 100%;"
            && Rules.StyleBody(".ctm-table td.title-cell::before", phone: true) == "content: none;" && Rules.StyleBody(".ctm-table td[data-label]::before", phone: true).Contains("content: attr(data-label)")
            && Rules.StyleBody(".ctm-table thead", phone: true) == "display: none;", $"{Shown(footer.Select(cell => $"{cell.Attr("data-label")}={Plain(cell)}"))} {Rules.StyleBody(".ctm-table tfoot", phone: true)}");
        checks.That("P4-K4", "G1: Keine Ansicht braucht einen Doppelklick oder ein Datengitter; die Aktionen sind sichtbare Links und Schaltflächen",
            views.All(view => !view.Page.All(node => node.Events.ContainsKey("ondblclick")).Any() && !view.Page.All(node => node.Component is RadzenDataGrid<Street> or RadzenDataGrid<DistributionTour> or RadzenSplitButton).Any()),
            Shown(views.Where(view => view.Page.All(node => node.Events.ContainsKey("ondblclick")).Any()).Select(view => view.Name)));

        // G1: Formulare mit Speicherleiste und verknüpften Beschriftungen.
        var bars = forms.Select(form => (form.Name, Bars: form.Page.All(node => node.HasClass("ctm-form-actions") && node.HasClass("sticky")).ToList())).ToList();
        checks.That("P4-K4", "G1: Die Aktionsleiste jedes Formulars trägt ctm-form-actions sticky mit „Speichern“ und „Abbrechen“; „Löschen“ steht nur beim Bearbeiten",
            bars.All(form => form.Bars.Count == 1 && form.Bars[0].All(node => node.Name == "button" && node.Attr("type") == "submit" && Plain(node) == "Speichern").Count() == 1
                && form.Bars[0].All(node => node.Name == "a" && Plain(node) == "Abbrechen").Count() == 1)
            && bars.Select(form => form.Bars[0].All(node => node.Name == "button" && Plain(node) == "Löschen").Count()).SequenceEqual([0, 0, 1])
            && Rules.StyleBody(".ctm-form-actions.sticky", phone: true).Contains("position: sticky") && forms.All(form => form.Page.All(node => node.HasClass("ctm-form-layout") && node.HasClass("single")).Count() == 1),
            Shown(bars.Select(form => $"{form.Name}: {form.Bars.Count}")));
        var unlabelled = forms.SelectMany(form => Markup.FieldsWithoutLabel(form.Page).Select(field => $"{form.Name}: {field}")).Concat(Markup.FieldsWithoutLabel(dialog).Select(field => $"Exportdialog: {field}")).ToList();
        checks.That("P4-K4", "G1: Jedes Feld hat eine verknüpfte Beschriftung: „Name der Tour“ als Pflichtfeld, „Mitarbeiter“ mit Hinweis, im Exportdialog „Format“",
            unlabelled.Count == 0 && forms.All(form => form.Page.All(node => node.Name is "input" or "select" or "textarea").Select(field => form.Session.LabelOf(field.Attr("id")!)).SequenceEqual(["Name der Tour", "Mitarbeiter"])
                && form.Session.Field("Name").Attr("aria-required") == "true" && form.Session.Field("Staff").Attr("aria-describedby") == "f-Staff-hint")
            && detail.LabelOf("tour-export-format") == "Format", Shown(unlabelled));

        // Eine Straße darf ohne Zetteltour bleiben (P4-E5: „einer anderen Tour oder keiner Tour“). Hinweis und Anleitung sagen das.
        const string streetHint = "Straßen ordnen Sie bei den Straßen zu. Dort heben Sie die Zuordnung auch wieder auf. Jede Straße gehört zu höchstens einer Zetteltour.";
        var streetHints = forms.Select(form => (form.Name, Texts: form.Page.All(node => node.Name == "p" && node.HasClass("ctm-hint") && node.Attr("id") is null).Select(Plain).ToList())).ToList();
        var guide = File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "docs", "product", "ctm-pilot.md"));
        var guideSection = Regex.Match(guide, @"^## Zettelverteilung planen und drucken\s*$(.*?)(?=^## |\z)", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        checks.That("P4-K4", "Der Hinweis unter den Feldern jedes Tourformulars und die Anleitung nennen das Aufheben der Zuordnung; keiner sagt, jede Straße sei genau einer Tour zugeordnet",
            streetHints.All(form => form.Texts.SequenceEqual([streetHint])) && guideSection.Contains("darf auch ohne Zetteltour bleiben") && guideSection.Contains("hebt die Zuordnung auf")
            && !guideSection.Contains("genau einer Tour"),
            $"{Shown(streetHints.Select(form => $"{form.Name}: {string.Join(" | ", form.Texts)}"))}; Anleitung nennt „genau einer Tour“: {guideSection.Contains("genau einer Tour")}");
        var tabIndexes = views.SelectMany(view => Markup.PositiveTabIndexes(view.Session.Tree())).ToList();
        checks.That("P4-K4", "G1: Kein positives tabindex im Rahmen, auf den Seiten der Zettelverteilung und im Exportdialog; der blaue Fokusrahmen gilt im ganzen Rahmen",
            tabIndexes.Count == 0 && Regex.IsMatch(Rules.StyleBody(".ctm-app :focus-visible"), @"outline:\s*3px solid var\(--ctm-focus\)"), Shown(tabIndexes));

        // G1: Der Exportdialog schließt mit Esc und gibt den Fokus an „Exportieren“ zurück.
        var escaped = await detail.EscapeRadzenDialog();
        await detail.WaitFor(() => detail.Js.LastFocus == "tour-export" && !detail.DialogOpen<DistributionTourExportDialog>(), "Fokus zurück auf Exportieren");
        await list.ClickWithoutWaiting(list.NativeButton("Exportieren"));
        await list.WaitFor(list.DialogOpen<DistributionTourExportDialog>, "Exportdialog der Tourliste");
        await list.ClickWithoutWaiting(list.NativeButton("Schließen"));
        await list.WaitFor(() => list.Js.LastFocus == "tour-export" && !list.DialogOpen<DistributionTourExportDialog>(), "Fokus zurück auf Exportieren der Liste");
        checks.That("P4-K4", "G1: Der Exportdialog schließt mit Esc und mit „Schließen“, hat keine Schließen-Ecke, und der Fokus geht zurück auf „Exportieren“",
            escaped && dialogOptions is { CloseDialogOnEsc: true, ShowClose: false } && detail.Js.LastFocus == "tour-export" && list.Js.LastFocus == "tour-export"
            && detail.Tree().ById("tour-export") is not null && list.Tree().ById("tour-export") is not null, $"Esc={escaped}, Fokus={detail.Js.LastFocus}/{list.Js.LastFocus}");

        // Rahmen: Statusausgabe, aktiver Menüeintrag, Rückweg, auch am Smartphone über „Mehr“.
        string? Back(UiSession session) => session.Tree().All(node => node.Name == "a" && node.HasClass("ctm-back")).Select(link => $"{Plain(link)} -> {session.PathOf(link)}").SingleOrDefault();
        string? Current(UiSession session, string menu) => session.Tree().All(node => node.Name == "nav" && node.Attr("aria-label") == menu).Single()
            .All(node => node.Name == "a" && node.Attr("aria-current") == "page").Select(Plain).SingleOrDefault();
        checks.That("P4-K4", "G1: Jede Ansicht steht im gemeinsamen Rahmen mit Statusausgabe; aktiv sind „Zettelverteilung“ links und „Touren“ unten",
            views.All(view => view.Session.Tree().Component is MainLayout && view.Session.Tree().ById("status")?.Attr("role") == "status"
                && Current(view.Session, "Hauptmenü") == "Zettelverteilung" && Current(view.Session, "Hauptmenü unten") == "Touren"),
            Shown(views.Select(view => $"{view.Name}: {Current(view.Session, "Hauptmenü")}/{Current(view.Session, "Hauptmenü unten")}")));
        checks.That("P4-K4", "G1: Die Unterseiten zeigen im Rahmen den Rückweg „Alle Zetteltouren“ zur Liste, die Liste selbst keinen",
            views.Where(view => view.Session != list).All(view => Back(view.Session) == "Alle Zetteltouren -> /distribution-tours") && Back(list) is null,
            Shown(views.Select(view => $"{view.Name}: {Back(view.Session) ?? "keiner"}")));
        await using var more = await UiSession.Start<More>(services, "more", signedIn: true);
        checks.That("P4-K4", "G1: Am Smartphone führt „Mehr“ weiter zur Zettelverteilung",
            more.PageNode<More>().All(node => node.Name == "a" && Plain(node) == "Zettelverteilung").Select(link => more.PathOf(link)).SequenceEqual(["/distribution-tours"]), "Eintrag fehlt");

        // G2: Adressen, Anmeldepflicht und Datenmodell bleiben.
        string[] Routes(Type page) => page.GetCustomAttributes<RouteAttribute>().Select(route => route.Template).Order(StringComparer.Ordinal).ToArray();
        checks.That("P4-K4", "G2: Die bisherigen Adressen bleiben und verlangen die Anmeldung; Bearbeiten nimmt die ID zusätzlich aus der Adresse",
            Routes(typeof(DistributionTours)).SequenceEqual(["/distribution-tours"]) && Routes(typeof(AddDistributionTour)).SequenceEqual(["/distribution-tour/add"])
            && Routes(typeof(EditDistributionTour)).SequenceEqual(["/distribution-tour/edit", "/distribution-tour/edit/{Id}"])
            && Routes(typeof(StreetsForDistributionTour)).SequenceEqual(["/distribution-tours/{distributionTourId}/streets"])
            && new[] { typeof(DistributionTours), typeof(AddDistributionTour), typeof(EditDistributionTour), typeof(StreetsForDistributionTour) }.All(page => page.IsDefined(typeof(AuthorizeAttribute))),
            Shown(Routes(typeof(EditDistributionTour))));
        var migrations = await Store.Query(services, db => Task.FromResult(db.Database.GetMigrations().ToList()));
        var columns = (string.Join(",", ExportService.GetProperties(typeof(DistributionTour)).Select(column => column.Key)), string.Join(",", ExportService.GetProperties(typeof(Street)).Select(column => column.Key)));
        checks.That("P4-K4", "G2: Einsatz und Deckblätter haben eigene Migrationen, die Zettel-Exporte behalten 7 und 16 Spalten",
            migrations.SequenceEqual(["20240104124449_Initial", "20240104225724_AddHousnumberPostfix", "20240106204445_AddTeamLeader", "20240107220741_AddFormCount", "20261225134520_CollectionProgress", "20261225141612_TourAccess", "20261225143037_TourPin", "20261225152420_TourCovers", "20261225154259_PayPalImports", "20261225161139_PayPalDonations", "20261225170101_SeasonReports", "20261225221942_PayPalDismissal", "20261226065420_SeasonOperations", "20261226125837_RunDispatch", "20261226160137_RegistrationParts", "20261227105029_FlyerResults", "20261227111735_FlyerRoutes", "20261227114522_CampaignTasks"])
            && columns == (ListHeader, StreetHeader), $"{Shown(migrations)} {columns.Item1}");

        // Die englischen Resttexte und alten Namen der bisherigen Seiten kommen nicht mehr vor.
        string[] leftovers = ["Add", "Export", "is required", "Cannot save", "Item no longer available", "Another user", "Reload", "Close", "Abbruch", "Error", "Verteiltour", "Sammlungstour", "Zetteltour Anzahl", "Id"];
        bool Has(Node scope, string word) => Regex.IsMatch(scope.Text() + " " + string.Join(" ", scope.All(node => node.Attr("aria-label") is not null).Select(node => node.Attr("aria-label"))) + " ",
            $@"(?<![\p{{L}}]){Regex.Escape(word)}(?![\p{{L}}])");
        // Im Exportdialog ist „Id“ ein Spaltenkopf der Datei und bleibt.
        var found = views.SelectMany(view => leftovers.Where(word => Has(view.Page, word)).Select(word => $"{view.Name}: {word}"))
            .Concat(leftovers.Where(word => word != "Id" && Has(dialog, word)).Select(word => $"Exportdialog: {word}")).ToList();
        checks.That("P4-K4", "Die englischen Resttexte und alten Bezeichnungen der bisherigen Seiten kommen auf keiner Ansicht mehr vor", found.Count == 0, Shown(found));

        // G5: echte Komponenten im echten Rahmen, frische SQLite-Datenbank mit dem freigegebenen Testbestand, Test-Postfach statt Mailserver.
        var stock = await Store.Query(services, async db => $"{await db.DistributionTours.CountAsync()} Zetteltouren, {await db.Streets.CountAsync()} Straßen, {await db.Registrations.CountAsync()} Abholungen, {await db.Registrations.SumAsync(pickup => (long)pickup.TreeCount)} Bäume");
        checks.That("P4-K4", "G5: Die Prüfungen rendern die echten Seiten im Rahmen gegen eine frische SQLite-Datenbank mit dem freigegebenen Testbestand; die Mail-Einstellungen zeigen auf das Test-Postfach",
            list.PageShown<DistributionTours>() && add.PageShown<AddDistributionTour>() && edit.PageShown<EditDistributionTour>() && detail.PageShown<StreetsForDistributionTour>()
            && await Store.Query(services, db => Task.FromResult(db.Database.ProviderName)) == "Microsoft.EntityFrameworkCore.Sqlite" && stock == "3 Zetteltouren, 5 Straßen, 4 Abholungen, 6 Bäume"
            && IPAddress.TryParse(configuration.GetValue<string>("Smtp:Host"), out var host) && IPAddress.IsLoopback(host) && configuration.GetValue<int>("Smtp:Port") == Store.Mailbox?.Port,
            $"{stock}, Smtp={configuration.GetValue<string>("Smtp:Host")}:{configuration.GetValue<int>("Smtp:Port")}");
        var errors = views.Where(view => view.Session.Errors.Count > 0).Select(view => $"{view.Name}: {view.Session.ErrorText}").ToList();
        checks.That("P4-K4", "Gemeinsame Regeln: Keine Renderfehler auf den acht Ansichten", errors.Count == 0 && views.Length == 8, Shown(errors));
    }
}

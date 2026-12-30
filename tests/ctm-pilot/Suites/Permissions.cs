/// <summary>
/// Durchsetzung in Fachdienst, Fachseiten und Dateien (Issue #36): die Beispiele E9 bis E12 und die übrigen Nachweise
/// zu AC2 (Entzug in offener Seite und mit altem Cookie), AC3 (Inventar der Seiten, Dateiadressen und Fachdienstmethoden)
/// und AC6 (jede Zelle der Startbelegung je Konto über Fachdienst und Adressen).
/// </summary>
static class Enforcement
{
    public const string Theke = "theke@beispiel.de";
    public const string Stamm = "stamm@beispiel.de";
    private const string AhornDenied = "Kein Zugriff. Ihrem Konto fehlt das Recht „Abholungen suchen und lesen“. Bitte wenden Sie sich an die Orga.";

    /// <summary>Der Bestand der Beispiele: Stammdaten, Tour Nord mit „Pritsche 1“, Zettel West mit dem Ahornweg und vier Abholungen mit 6 Bäumen und 58 Euro.</summary>
    public static async Task SeedStock(IServiceProvider services)
    {
        await Stock.SeedMasterData(services);
        await Store.Query(services, async db =>
        {
            (await db.CollectionTours.SingleAsync(t => t.Id == Stock.NordId)).Vehicle = "Pritsche 1";
            db.DistributionTours.Add(new DistributionTourEntity { Id = Stock.WestId, Name = Stock.WestName });
            var ahornweg = await db.Streets.SingleAsync(street => street.Id == Stock.Ahornweg);
            (ahornweg.DistributionTourId, ahornweg.DistributionTourFormCount) = (Stock.WestId, 40u);
            return await db.SaveChangesAsync();
        });
        await Stock.AddPickup(services, "Anna Ahorn", Stock.Ahornweg, 3, "", 5, 2, 20, phone: "0151 0000001", comment: "Baum liegt am Tor", mail: "anna@beispiel.de");
        await Stock.AddPickup(services, "Erik Eiche", Stock.Eichenstrasse, 12, "", 6, 1, 10);
        await Stock.AddPickup(services, "Karl Test", Stock.Birkenallee, 21, "", 7, 2, 18, phone: "0151 0000021");
        await Stock.AddPickup(services, "Mia Platzhalter", Stock.Kastanienweg, 5, "a", 8, 1, 10);
    }

    /// <summary>Abholungen, Bäume und Euro des Bestands, über einen neuen Datenkontext.</summary>
    private static Task<string> Totals(IServiceProvider services) => Store.Query(services, async db =>
        $"{await db.Registrations.CountAsync()} Abholungen, {await db.Registrations.SumAsync(r => (long)r.TreeCount)} Bäume, {await db.Registrations.SumAsync(r => r.DonationCents) / 100d} Euro");

    /// <summary>Öffnet eine Seite als dieses Konto: Die Sitzung trägt seine Anmeldung, Seite und Fachdienst prüfen seine Rechte.</summary>
    private static async Task<UiSession> Open<TPage>(IServiceProvider services, AppBackend app, string email, string address) where TPage : IComponent
    {
        await app.SignInUi(email, Accounts.EntryOf(email));
        return await UiSession.Start<TPage>(services, address, signedIn: true);
    }

    /// <summary>Ruft den Fachdienst direkt als dieses Konto auf, wie es eine Blazor-Seite tut.</summary>
    internal static async Task<T> AsAccount<T>(IServiceProvider services, string email, Func<ApplicationDbService, Task<T>> work)
    {
        await using var scope = services.CreateAsyncScope();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, email)], "Pilot"));
        await scope.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
        return await work(scope.ServiceProvider.GetRequiredService<ApplicationDbService>());
    }

    /// <summary>Wird die Aktion abgewiesen? Liefert die Meldung der Abweisung oder <c>null</c>, wenn der Fachdienst sie zulässt.</summary>
    private static async Task<string?> Refusal(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (AccessDeniedException ex)
        {
            return ex.Message;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is AccessDeniedException denied)
        {
            return denied.Message;
        }
        catch (Exception)
        {
            // Etwa eine unbekannte Id: Die Prüfung des Rechts war bestanden.
            return null;
        }
    }

    private static List<string> ListNames(UiSession session) => session.Tree().All(n => n.HasClass("ctm-row-title")).Select(n => n.Text().Trim()).ToList();

    private static string? DeniedText(UiSession session) => session.Tree().ById("denied")?.All(n => n.Name == "p").Select(n => n.Text().Trim()).SingleOrDefault();

    private static async Task Search(UiSession session, string text)
    {
        await session.Type("q", text);
        await session.Submit("ctm-searchbar");
    }

    private static string Text(UiSession session) => Regex.Replace(session.Tree().Text(), @"\s+", " ");

    private static async Task<(HttpStatusCode Status, string Body, bool File)> Get(HttpClient client, string path)
    {
        // Wie hinter dem Proxy des Betriebs: Die App ruft beim Vorrendern einer Seite ihre Anmeldung mit diesem Schema ab.
        // Die App wertet einen Proxy aus (ForwardLimit 1) und entfernt dessen Eintrag; zwei Einträge lassen ihr das
        // Schema „http“ des Testhosts für den Abruf der Anmeldung.
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Forwarded-Proto", "http, http");
        using var response = await client.SendAsync(request);
        var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        return (response.StatusCode, body, response.Content.Headers.ContentDisposition is not null);
    }

    // ---- E9: Entzug einer von zwei Rollen ----

    public static async Task E9_RoleRevokedWhilePageOpen(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.Account(app, Grants.Leitung, ["Orga", "Annahme"]);
        var (_, cookie, _) = await app.SignIn(Grants.Leitung, Accounts.EntryOf(Grants.Leitung));
        using var leitung = app.Client(cookie);
        await using var page = await Open<Registrations>(services, app, Grants.Leitung, "registrations");
        var before = await Get(leitung, "export/registrations/csv");
        checks.That("E9", "Gegeben: leitung@beispiel.de hat Orga und Annahme, bleibt angemeldet und hat „Abholungen“ offen; die Datei kommt mit diesem Cookie",
            ListNames(page).Contains("Anna Ahorn") && before.Status == HttpStatusCode.OK && before.File, $"{(int)before.Status} [{string.Join(", ", ListNames(page))}]");

        await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        await using (var form = await Users.OpenEdit(services, Grants.Leitung))
        {
            await form.Tick("Orga", false);
            await form.Save(Pilot.Trigger.SaveButton);
        }
        var roles = await Accounts.RolesOf(app, Grants.Leitung);

        await Search(page, "Ahorn");
        checks.That("E9", "orga@beispiel.de nimmt leitung@beispiel.de im Benutzerformular die Rolle Orga; die nächste Suche nach „Ahorn“ in der offenen Seite zeigt Anna Ahorn",
            roles.SequenceEqual(["Annahme"]) && ListNames(page).SequenceEqual(["Anna Ahorn"]) && DeniedText(page) is null, $"Rollen=[{string.Join(", ", roles)}] [{string.Join(", ", ListNames(page))}]");
        var after = await Get(leitung, "export/registrations/csv");
        checks.That("E9", "GET /export/registrations/csv mit dem bisherigen Cookie liefert 403 ohne Datei",
            after.Status == HttpStatusCode.Forbidden && !after.File && !after.Body.Contains("Anna", StringComparison.Ordinal), $"{(int)after.Status} {after.Body}");
        await using var start = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, Grants.Leitung, "");
        await start.WaitFor(() => start.Tree().All(n => n.Name == "h2").Any(), "Start ist geladen");
        checks.That("E9", "Start zeigt „Einnahmen“ und „Spenden“ nicht mehr",
            !Text(start).Contains("Einnahmen", StringComparison.Ordinal) && !Text(start).Contains("Spenden", StringComparison.Ordinal) && Text(start).Contains("Bäume", StringComparison.Ordinal), Text(start));
        checks.That("AC2", "E9: Entzug einer Rolle wirkt in der offenen Seite und mit dem bisherigen Cookie ab der nächsten Aktion; die weiter erlaubte Suche gelingt",
            page.Errors.Count == 0 && start.Errors.Count == 0, page.ErrorText + start.ErrorText);
    }

    // ---- E10: erster und letzter Entzug eines doppelt vergebenen Rechts ----

    public static async Task E10_DoubleGrantedRead(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        var erfassung = await Grants.Role(app, "Erfassung", Rights.PickupsCreate, Rights.PickupsRead);
        var kasse = await Grants.Role(app, "Kasse", Rights.PickupsRead, Rights.Money);
        await Grants.Account(app, Theke, ["Erfassung", "Kasse"]);
        var (_, cookie, _) = await app.SignIn(Theke, Accounts.EntryOf(Theke));
        using var theke = app.Client(cookie);
        await using var page = await Open<Registrations>(services, app, Theke, "registrations");
        checks.That("E10", "Gegeben: theke@beispiel.de mit Erfassung und Kasse hat die Seite „Abholungen“ offen", ListNames(page).Contains("Anna Ahorn"), string.Join(", ", ListNames(page)));

        async Task Revoke(string roleId)
        {
            await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
            await using var editor = await Editor.Open(services, roleId);
            await Editor.Tick(editor, Rights.PickupsRead, false);
            await Editor.Save(editor);
        }

        await Revoke(erfassung);
        await Search(page, "Ahorn");
        checks.That("E10", "Nach dem Entzug in Erfassung zeigt die erste Suche nach „Ahorn“ Anna Ahorn",
            ListNames(page).SequenceEqual(["Anna Ahorn"]) && DeniedText(page) is null, string.Join(", ", ListNames(page)));

        await Revoke(kasse);
        await Search(page, "Ahorn");
        // Der Seitenaufruf /registrations über den Router der App, mit Anmeldeprüfung aus dem bisherigen Cookie von theke@beispiel.de.
        app.UseUiCookie(Theke, cookie!);
        await using var routed = await UiSession.Open(services, "registrations", _ => { });
        await routed.WaitFor(() => routed.Tree().ById("denied") is not null || ListNames(routed).Count > 0 || routed.Nav.Navigations.Count > 0, "Der Seitenaufruf ist beantwortet");
        // Derselbe Aufruf direkt als HTTP-Anfrage an die App, mit dem bisherigen Cookie: Die Antwort ist die Seite mit der Meldung.
        var direct = await Get(theke, "registrations");
        checks.That("E10", "GET /registrations direkt mit dem bisherigen Cookie: Die Antwort zeigt „Kein Zugriff. Ihrem Konto fehlt das Recht „Abholungen suchen und lesen“. Bitte wenden Sie sich an die Orga.“ und keine Abholung",
            direct.Status == HttpStatusCode.OK && !direct.File && direct.Body.Contains(AhornDenied, StringComparison.Ordinal)
            && !direct.Body.Contains("Anna Ahorn", StringComparison.Ordinal) && !direct.Body.Contains("Erik Eiche", StringComparison.Ordinal) && !direct.Body.Contains("0151 0000001", StringComparison.Ordinal),
            $"{(int)direct.Status} {(direct.Body.Length > 400 ? direct.Body[..400] : direct.Body)}");
        checks.That("E10", "Nach dem Entzug in Kasse zeigen die zweite Suche und GET /registrations mit dem bisherigen Cookie „Kein Zugriff. Ihrem Konto fehlt das Recht „Abholungen suchen und lesen“. Bitte wenden Sie sich an die Orga.“ und keine Zeile",
            DeniedText(page) == AhornDenied && ListNames(page).Count == 0 && !Text(page).Contains("Anna Ahorn", StringComparison.Ordinal)
            && DeniedText(routed) == AhornDenied && ListNames(routed).Count == 0 && !Text(routed).Contains("Anna Ahorn", StringComparison.Ordinal) && routed.Nav.Navigations.Count == 0,
            $"Seite: {DeniedText(page)} [{string.Join(", ", ListNames(page))}]; Aufruf: {DeniedText(routed)} [{string.Join(", ", ListNames(routed))}] {string.Join(", ", routed.Nav.Navigations)}");

        await using var capture = await Open<AddRegistration>(services, app, Theke, "registration/add");
        await capture.Choose("RegistrationPointId", Stock.PointName);
        await capture.Type("Customer", "Clara Ceder");
        await capture.Choose("StreetId", "Ahornweg");
        await capture.Type("Housenumber", "7");
        await capture.Type("TreeCount", "1");
        await capture.Type("Donation", "10");
        await capture.Save(Pilot.Trigger.SaveButton);
        var status = capture.Tree().ById("status");
        checks.That("E10", "Danach bleibt „Abholung erfassen“ nach dem Speichern offen mit „Abholung gespeichert: Clara Ceder, Ahornweg 7. Sie steht auf Tour Nord.“ ohne Link zur Tour",
            capture.PageShown<AddRegistration>() && capture.Nav.Navigations.Count == 0 && capture.StatusLines().SequenceEqual(["Abholung gespeichert: Clara Ceder, Ahornweg 7. Sie steht auf Tour Nord."])
            && status?.All(n => n.Name == "a").Any() == false && capture.Value("Customer").Length == 0,
            $"[{string.Join(" | ", capture.StatusLines())}] Navigationen={capture.Nav.Navigations.Count}");
        await using var start = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, Theke, "");
        await start.WaitFor(() => start.Tree().All(n => n.Name == "h2").Any(), "Start ist geladen");
        checks.That("E10", "Start zeigt „Einnahmen“ und „Spenden“",
            Text(start).Contains("Einnahmen", StringComparison.Ordinal) && Text(start).Contains("Spenden", StringComparison.Ordinal), Text(start));
        checks.That("AC2", "E10: Ein doppelt vergebenes Recht gilt bis zum letzten Entzug; danach weist die offene Seite und GET mit dem bisherigen Cookie ab, Erfassen und Einnahmen gelingen weiter",
            page.Errors.Count == 0 && capture.Errors.Count == 0 && start.Errors.Count == 0 && (await Totals(services)).StartsWith("5 Abholungen", StringComparison.Ordinal),
            page.ErrorText + capture.ErrorText + start.ErrorText);
    }

    // ---- AC2: übrige Zeilen der Tabelle „Entzug wirkt ab der nächsten Fachaktion“ ----

    public static async Task AC2_OpenTourAndNewDeleteRight(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.AddRoles(app, Accounts.TeamNord, "Tourteam");
        await Accounts.Identity(app, async (users, _) => (await users.AddClaimAsync((await users.FindByNameAsync(Accounts.TeamNord))!, new Claim(Rights.TourClaimType, Stock.NordId))).Succeeded);
        await using var tour = await Open<RegistrationsForCollectionTour>(services, app, Accounts.TeamNord, $"collection-tours/{Stock.NordId}/registrations");
        await tour.WaitFor(() => tour.Tree().All(n => n.HasClass("ctm-tour-pickup")).Any(), "Tour Nord ist geladen");
        var before = tour.Tree().All(n => n.HasClass("ctm-tour-pickup")).Count();

        await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        await using (var editor = await Editor.Open(services, await Grants.RoleId(app, "Tourteam")))
        {
            await Editor.Tick(editor, Rights.ToursOperate, false);
            await Editor.Tick(editor, Rights.ToursPrint, false);
            await Editor.Tick(editor, Rights.ToursRead, false);
            await Editor.Save(editor);
        }
        await tour.Type("TourPickupSearch", "Ahorn");
        checks.That("AC2", "team-nord@beispiel.de mit offener Tour Nord: Nach dem Entzug von „Sammeltouren lesen“ zeigt die Suche in der Tour „Kein Zugriff“ und keine Zeilen",
            before == 2 && DeniedText(tour) == Rights.Denied(Rights.Missing(Rights.ToursRead)) && !tour.Tree().All(n => n.HasClass("ctm-tour-pickup")).Any(),
            $"vorher {before}; {DeniedText(tour)}");

        await using var list = await Open<Registrations>(services, app, Accounts.Annahme, "registrations");
        var buttonBefore = list.Tree().All(n => n.Name == "button" && n.Text().Trim() == "Löschen").Count();
        var annahme = await Grants.RoleId(app, "Annahme");
        await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        await using (var editor = await Editor.Open(services, annahme))
        {
            await Editor.Tick(editor, Rights.PickupsDelete, true);
            await Editor.Save(editor);
        }
        var annaId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Anna Ahorn").Select(r => r.Id).SingleAsync());
        var refused = await Refusal(() => AsAccount(services, Accounts.Annahme, service => service.DeleteRegistration(annaId)));
        await using var reloaded = await Open<Registrations>(services, app, Accounts.Annahme, "registrations");
        checks.That("AC2", "annahme@beispiel.de: Annahme bekommt „Abholungen löschen“; Löschen gelingt, der Knopf erscheint beim nächsten Laden",
            buttonBefore == 0 && refused is null && (await Totals(services)).StartsWith("3 Abholungen", StringComparison.Ordinal)
            && reloaded.Tree().All(n => n.Name == "button" && n.Text().Trim() == "Löschen").Count() == 3,
            $"Knöpfe vorher {buttonBefore}; {refused}; {await Totals(services)}");
    }

    // ---- E11: Tourteam öffnet und druckt die eigene Tour ----

    public static async Task E11_TourTeamPrintsOwnTour(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.AddRoles(app, Accounts.TeamNord, "Tourteam");
        await Accounts.Identity(app, async (users, _) => (await users.AddClaimAsync((await users.FindByNameAsync(Accounts.TeamNord))!, new Claim(Rights.TourClaimType, Stock.NordId))).Succeeded);
        using var team = await Grants.ClientOf(app, Accounts.TeamNord);

        await using var runScope = services.CreateAsyncScope();
        var runServices = runScope.ServiceProvider;
        async Task SignIn(string email) => await runServices.GetRequiredService<SecurityService>().InitializeAsync(
            new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, email)], "Pilot"))));
        await SignIn(Accounts.TeamNord);
        var run = new CollectionRunService(runServices.GetRequiredService<IServiceScopeFactory>(), runServices.GetRequiredService<AccessService>());
        var map = await run.LoadAsync(null);
        var firstStop = (await run.LoadAsync(Stock.NordId)).Stops.First();
        checks.That("AC3", "Tourenkarte zeigt nur zugeordnete Touren ohne Kontakte, im Einsatz bleibt die Fahrreihenfolge erhalten",
            map.Tours.Single().Id == Stock.NordId && map.Stops.Count == 2 && map.Stops.All(s => s.TourId == Stock.NordId && s.Customer == "" && s.Comment == "" && s.Phone == "")
            && firstStop.Address == "Ahornweg 3" && firstStop.Point is null && firstStop.Status == CollectionStatus.Open);
        checks.That("AC3", "Fremde Touren erlauben weder Karte noch Statusänderungen, eine fremde Abhol-ID passt nicht zur Tour",
            await Refusal(() => run.LoadAsync(Stock.SuedId)) != null &&
            await Refusal(() => run.SetStatusAsync(firstStop with { TourId = Stock.SuedId }, CollectionStatus.Missing)) != null &&
            !await run.SetStatusAsync(firstStop with { Id = "ungueltig" }, CollectionStatus.Missing));
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Aktion:BasisUrl"] = "https://ctm.example.org",
            ["Aktion:Abholtag"] = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd")
        }).Build();
        var passes = new TourPassService(runServices.GetRequiredService<IServiceScopeFactory>(),
            runServices.GetRequiredService<AccessService>(), settings, app.Services.GetRequiredService<IHostEnvironment>(),
            new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        var req = new DefaultHttpContext().Request;
        var regular = await passes.PrintAsync(Stock.NordId, req);
        checks.That("AC3", "Ein Teamdruck gibt keinen neuen Gastzugang weiter", regular?.LastDay == null && regular?.Url.Contains("/run") == true);
        await SignIn(Accounts.Orga);
        var invitation = await passes.PrintAsync(Stock.NordId, req);
        var token = new Uri(invitation!.Url).Fragment.TrimStart('#');
        var tourPin = invitation.Pin!;
        var wrong = tourPin == "000000" ? "000001" : "000000";
        checks.That("AC3", "Der QR-Link enthält nur den Tourcode, die separate PIN ist zwingend",
            token == invitation.Code && token.Length == 8 && tourPin.Length == 6 && tourPin.All(char.IsAsciiDigit)
            && await Refusal(() => passes.SignInAsync(token, "", "Nord 1")) != null
            && await Refusal(() => passes.SignInAsync(token, wrong, "Nord 1")) != null);
        var crew = await passes.SignInAsync(token, tourPin, "Nord 1");
        var radio = new DispatchService(runServices.GetRequiredService<IServiceScopeFactory>(),
            runServices.GetRequiredService<AccessService>(), run, new ConfigurationBuilder().Build(), new RunUpdates());
        checks.That("AC3", "Der Tourcode öffnet keine Nachrichten und keinen Funk anderer Fahrzeuge",
            await Refusal(() => radio.Radio(Stock.SuedId, crew)) != null &&
            await Refusal(() => radio.FromCrew(Stock.SuedId, crew, DispatchKind.Problem, "Test")) != null);
        var ticket = passes.Ticket(crew);
        var resumed = await passes.ResumeAsync(ticket);
        var manual = await passes.SignInAsync(token.ToLowerInvariant().Insert(4, " "), tourPin, "");
        checks.That("AC3", "Sitzung und manuelle Anmeldung bleiben auf Tour Nord beschränkt",
            resumed.TourId == Stock.NordId && resumed.Callsign == "Nord 1" && manual.TourId == Stock.NordId &&
            manual.Callsign == "Tourteam" && await Refusal(() => passes.ResumeAsync(token)) != null);
        // Ein Tourblatt prüft die Berechtigung des Ausstellers auch ohne dessen Browser-Cookie.
        var issuerConfig = runServices.GetRequiredService<IConfiguration>();
        var tenant = Guid.NewGuid().ToString("D");
        var key = $"{tenant}:{Guid.NewGuid():D}";
        var oldMode = issuerConfig["Entra:Mode"];
        var oldTenant = issuerConfig["Entra:TenantId"];
        try
        {
            issuerConfig["Entra:Mode"] = "Only";
            issuerConfig["Entra:TenantId"] = tenant;
            var noBinding = await Refusal(() => passes.ResumeAsync(ticket)) != null;
            var linked = await Accounts.Identity(app, async (manager, _) =>
                await manager.AddLoginAsync((await manager.FindByNameAsync(Accounts.Orga))!,
                    new Microsoft.AspNetCore.Identity.UserLoginInfo(MicrosoftLogin.Scheme, key, "Test")));
            var allowed = linked.Succeeded && (await passes.ResumeAsync(ticket)).TourId == Stock.NordId;
            var browser = await runServices.GetRequiredService<AccessService>().CurrentAsync();
            issuerConfig["Entra:TenantId"] = Guid.NewGuid().ToString("D");
            var foreign = await Refusal(() => passes.ResumeAsync(ticket)) != null;
            checks.That("AC3", "Microsoft-only prüft den Tourblatt-Aussteller im richtigen Mandanten und gewährt damit keine persönliche Sitzung",
                noBinding && allowed && foreign && !browser.Authenticated, "");
        }
        finally
        {
            issuerConfig["Entra:Mode"] = oldMode;
            issuerConfig["Entra:TenantId"] = oldTenant;
            await Accounts.Identity(app, async (manager, _) => await manager.RemoveLoginAsync(
                (await manager.FindByNameAsync(Accounts.Orga))!, MicrosoftLogin.Scheme, key));
        }
        var blocked = (await passes.PrintAsync(Stock.NordId, req))!;
        var badPin = blocked.Pin == "000000" ? "000001" : "000000";
        for (var i = 0; i < 5; i++)
            await Refusal(() => passes.SignInAsync(blocked.Code!, badPin, "Nord 1"));
        checks.That("AC3", "Nach fünf Fehlversuchen ist nur dieser Ausdruck vorübergehend gesperrt",
            await Refusal(() => passes.SignInAsync(blocked.Code!, blocked.Pin!, "Nord 1")) != null &&
            (await passes.SignInAsync(token, tourPin, "Nord 1")).TourId == Stock.NordId);
        var stop = (await run.LoadAsync(Stock.NordId, crew)).Stops.First();
        checks.That("AC3", "QR-Anmeldung erlaubt nur die gedruckte Tour, ohne Telefon, auch bei weitergehender Kontoanmeldung",
            invitation.LastDay != null && stop.Phone == "" && await Refusal(() => run.LoadAsync(null, crew)) != null &&
            await Refusal(() => run.LoadAsync(Stock.SuedId, crew)) != null &&
            await Refusal(() => passes.SignInAsync("x" + token, tourPin, "Nord 1")) != null);
        var pin = new MapPoint(47.865, 12.64);
        var changed = await run.SaveInfoAsync(stop, "Am Zaun", pin, crew);
        var reported = (await run.LoadAsync(Stock.NordId, crew)).Stops.First();
        checks.That("AC3", "Hinweis und markierter Ablageort erscheinen gemeinsam und schützen ältere Meldungen vor Überschreiben",
            changed && reported.Note == "Am Zaun" && reported.Point == pin && reported.ReportedBy == "Nord 1" &&
            !await run.SetStatusAsync(stop, CollectionStatus.Collected, crew));
        await passes.RevokeAsync(Stock.NordId);
        checks.That("AC3", "Die Sperre wirkt auf erneute Anmeldung, offene Ansicht und Schreibzugriff",
            await Refusal(() => passes.SignInAsync(token, tourPin, "Nord 1")) != null &&
            await Refusal(() => passes.ResumeAsync(ticket)) != null &&
            await Refusal(() => run.LoadAsync(Stock.NordId, crew)) != null &&
            await Refusal(() => run.SetStatusAsync(reported, CollectionStatus.Missing, crew)) != null);
        await SignIn(Accounts.TeamNord);
        firstStop = (await run.LoadAsync(Stock.NordId)).Stops.First();
        var collected = await run.SetStatusAsync(firstStop, CollectionStatus.Collected);
        var stale = await run.SetStatusAsync(firstStop, CollectionStatus.Missing);
        var saved = (await run.LoadAsync(Stock.NordId)).Stops.First();
        checks.That("AC3", "Der Einsatzstatus bleibt gespeichert und eine veraltete Meldung überschreibt ihn nicht",
            collected && !stale && saved.Status == CollectionStatus.Collected && saved.Revision == firstStop.Revision + 1 && saved.Note == "Am Zaun");
        await run.SetStatusAsync(saved, CollectionStatus.Missing);
        var missing = (await run.LoadAsync(Stock.NordId)).Stops.First();
        checks.That("AC3", "Baum fehlt kann wieder geöffnet werden", missing.Status == CollectionStatus.Missing &&
            await run.SetStatusAsync(missing, CollectionStatus.Open) && (await run.LoadAsync(Stock.NordId)).Stops.First().Status == CollectionStatus.Open);
        await Grants.Role(app, "Kartenleser", Rights.ClaimValue(Rights.ToursRead, Rights.AssignedTours));
        await Grants.Account(app, "leser@beispiel.de", ["Kartenleser"], [Stock.NordId]);
        await SignIn("leser@beispiel.de");
        var readOnly = await run.LoadAsync(Stock.NordId);
        checks.That("AC3", "Leserecht allein kann im Einsatz keinen Status setzen", !readOnly.Tours.Single().CanOperate &&
            await Refusal(() => run.SetStatusAsync(readOnly.Stops.First(), CollectionStatus.Collected)) != null);

        await using var nord = await Open<RegistrationsForCollectionTour>(services, app, Accounts.TeamNord, $"collection-tours/{Stock.NordId}/registrations");
        await nord.WaitFor(() => nord.Tree().All(n => n.HasClass("ctm-tour-pickup")).Any(), "Tour Nord ist geladen");
        var shown = Text(nord);
        checks.That("E11", "Tour Nord zeigt „Pritsche 1“ und Adresse, Name, Bäume, Kommentar, Telefon, ohne E-Mail, Betrag und „Team bearbeiten“",
            new[] { "Pritsche 1", "Musterstadt | Ahornweg 3", "Anna Ahorn", "2 Bäume", "Baum liegt am Tor", "Telefon: 0151 0000001", "Musterstadt | Eichenstraße 12", "Erik Eiche", "1 Baum" }.All(t => shown.Contains(t, StringComparison.Ordinal))
            && !shown.Contains("anna@beispiel.de", StringComparison.Ordinal) && !shown.Contains("E-Mail", StringComparison.Ordinal) && !shown.Contains("€", StringComparison.Ordinal)
            && !shown.Contains("20,00", StringComparison.Ordinal) && !shown.Contains("Team bearbeiten", StringComparison.Ordinal) && !shown.Contains("Korrigieren", StringComparison.Ordinal), shown);

        await nord.ClickWithoutWaiting(nord.Tree().ById("tour-export")!);
        await nord.WaitFor(() => nord.Tree().ById("tour-export-format") is not null, "Die Ausgabe ist offen");
        var formats = nord.Tree().ById("tour-export-format")!.All(n => n.Name == "option").Select(n => n.Text().Trim()).ToList();
        var preview = Regex.Replace(nord.Tree().ById("tour-export-preview")?.Text() ?? string.Empty, @"\s+", " ");
        var csv = await Get(team, $"export/collectiontours/{Stock.NordId}/registrations/csv");
        var excel = await Get(team, $"export/collectiontours/{Stock.NordId}/registrations/excel");
        checks.That("E11", "In der Ausgabe ist nur PDF wählbar; CSV und Excel der Tour antworten 403",
            formats.SequenceEqual(["PDF"]) && nord.Tree().ById("cover-template") == null && csv.Status == HttpStatusCode.Forbidden && !csv.File && excel.Status == HttpStatusCode.Forbidden && !excel.File,
            $"[{string.Join(", ", formats)}] CSV {(int)csv.Status}, Excel {(int)excel.Status}");

        using var pdfResponse = await team.GetAsync($"export/collectiontours/{Stock.NordId}/registrations/pdf");
        var pdf = pdfResponse.StatusCode == HttpStatusCode.OK ? Regex.Replace(PdfText.Read(await pdfResponse.Content.ReadAsStreamAsync()), @"\s+", " ") : string.Empty;
        string[] content = ["Sammeltour: Tour Nord", "Pritsche 1", "Ahornweg 3", "Anna, Ahorn", "Baum liegt am Tor", "Eichenstraße 12", "Erik, Eiche", "Summe Bäume:"];
        checks.That("E11", "Vorschau und PDF zeigen Kopf, Adresse, Name, Bäume, Kommentar und „Summe Bäume: 3“, ohne Telefon, E-Mail und Betrag",
            content.All(t => pdf.Contains(t, StringComparison.Ordinal) && preview.Contains(t, StringComparison.Ordinal)) && Regex.IsMatch(pdf, @"Summe Bäume: ?3") && preview.Contains("Summe Bäume: 3", StringComparison.Ordinal)
            && new[] { "0151", "anna@beispiel.de", "20,00", "€" }.All(t => !pdf.Contains(t, StringComparison.Ordinal) && !preview.Contains(t, StringComparison.Ordinal)),
            $"PDF: {pdf} | Vorschau: {preview}");

        var filters = new List<string>();
        foreach (var field in new[] { "Mail", "Phone", "Donation" })
        {
            using var filtered = await team.GetAsync($"export/collectiontours/{Stock.NordId}/registrations/pdf?$filter={Uri.EscapeDataString($"{field} ne null")}");
            filters.Add($"{field}={(int)filtered.StatusCode}");
        }
        checks.That("E11", "Filter auf Mail, Phone oder Donation antwortet 400", filters.SequenceEqual(["Mail=400", "Phone=400", "Donation=400"]), string.Join(", ", filters));

        await using var sued = await Open<RegistrationsForCollectionTour>(services, app, Accounts.TeamNord, $"collection-tours/{Stock.SuedId}/registrations");
        var suedPdf = await Get(team, $"export/collectiontours/{Stock.SuedId}/registrations/pdf");
        var registrations = await Get(team, "export/registrations/csv");
        checks.That("E11", "Tour Süd zeigt „Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet. Bitte wenden Sie sich an die Orga.“ ohne Abholung; ihr PDF und /export/registrations/csv: 403 ohne Datei",
            DeniedText(sued) == "Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet. Bitte wenden Sie sich an die Orga." && !sued.Tree().All(n => n.HasClass("ctm-tour-pickup")).Any()
            && !Text(sued).Contains("Karl Test", StringComparison.Ordinal) && suedPdf.Status == HttpStatusCode.Forbidden && !suedPdf.File && registrations.Status == HttpStatusCode.Forbidden && !registrations.File,
            $"{DeniedText(sued)}; PDF {(int)suedPdf.Status}; Abholungen {(int)registrations.Status}");
        await using var list = await Open<CollectionTours>(services, app, Accounts.TeamNord, "collection-tours");
        await list.WaitFor(() => list.Tree().All(n => n.Attr("data-tour-id") is not null).Any(), "Die Tourliste ist geladen");
        await using var start = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, Accounts.TeamNord, "");
        await start.WaitFor(() => start.Tree().All(n => n.HasClass("ctm-tour-card")).Any(), "Start ist geladen");
        var listed = list.Tree().All(n => n.Name == "tr" && n.Attr("data-tour-id") is not null).Select(n => n.Attr("data-tour-id")).ToList();
        var cards = start.Tree().All(n => n.HasClass("ctm-tour-card")).Select(n => n.Attr("data-tour-id")).ToList();
        checks.That("AC3", "E11: Tourliste und Tourkarten auf Start zeigen team-nord@beispiel.de nur Tour Nord, ohne „Team bearbeiten“, „Neue Sammeltour“ und Export der Liste",
            listed.SequenceEqual([Stock.NordId]) && cards.SequenceEqual([Stock.NordId]) && !Text(list).Contains("Team bearbeiten", StringComparison.Ordinal)
            && !Text(list).Contains("Neue Sammeltour", StringComparison.Ordinal) && list.Tree().ById("tour-export") is null && !Text(start).Contains("Einnahmen", StringComparison.Ordinal),
            $"Liste [{string.Join(", ", listed)}], Start [{string.Join(", ", cards)}]");
        checks.That("AC3", "E11: Tourdetail, Ausgabe und Dateien folgen dem Umfang „Zugeordnete Touren“; keine Renderfehler",
            nord.Errors.Count == 0 && sued.Errors.Count == 0 && list.Errors.Count == 0 && start.Errors.Count == 0, nord.ErrorText + sued.ErrorText + list.ErrorText + start.ErrorText);
    }

    // ---- E12: Abgewiesenes Löschen ändert nichts ----

    public static async Task E12_DeleteWithPickupsRefused(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.Role(app, "Stammdaten", Rights.StreetsRead, Rights.StreetsMaintain);
        await Grants.Account(app, Stamm, ["Stammdaten"]);
        var given = await Totals(services);
        const string Message = "Diese Straße hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht.";

        await using var streets = await Open<Streets>(services, app, Stamm, "streets");
        await streets.WaitFor(() => streets.Tree().All(n => n.Name == "button" && n.Attr("aria-label") == "Ahornweg löschen").Any(), "Die Straßenliste ist geladen");
        await streets.ClickWithoutWaiting(streets.Tree().All(n => n.Name == "button" && n.Attr("aria-label") == "Ahornweg löschen").Single());
        await streets.WaitFor(() => streets.Tree().All(n => n.Attr("role") == "alertdialog").Any(), "Der Dialog ist offen");
        var dialog = streets.Tree().All(n => n.Attr("role") == "alertdialog").Single();
        var dialogText = Regex.Replace(dialog.Text(), @"\s+", " ").Trim();
        var buttons = dialog.All(n => n.Name == "button").Select(n => n.Text().Trim()).ToList();
        checks.That("E12", "Der Dialog zeigt nur „Diese Straße hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht.“ und „Schließen“, ohne Namen",
            dialogText.Contains(Message, StringComparison.Ordinal) && buttons.SequenceEqual(["Schließen"]) && !dialogText.Contains("Anna", StringComparison.Ordinal)
            && dialogText.Replace(Message, string.Empty).Replace("Schließen", string.Empty).Replace("Straße löschen", string.Empty).Trim().Length == 0,
            $"{dialogText} [{string.Join(", ", buttons)}]");

        var direct = await Refusal(() => AsAccount(services, Stamm, service => service.DeleteStreet(Stock.Ahornweg)));
        checks.That("E12", "Derselbe Aufruf direkt im Fachdienst wird mit derselben Meldung abgelehnt", direct == Message, direct);
        var ahornweg = await Store.Query(services, db => db.Streets.AnyAsync(s => s.Id == Stock.Ahornweg));
        checks.That("E12", "Die Datenbank hat weiter den Ahornweg und vier Abholungen mit 6 Bäumen und 58 Euro",
            ahornweg && given == "4 Abholungen, 6 Bäume, 58 Euro" && await Totals(services) == given, await Totals(services));

        // Dasselbe für Annahmestellen und für Straßen ohne Abholungen.
        await Grants.Role(app, "Stellen", Rights.PointsRead, Rights.PointsMaintain);
        await Grants.Account(app, "stellen@beispiel.de", ["Stellen"]);
        var point = await Refusal(() => AsAccount(services, "stellen@beispiel.de", service => service.DeleteRegistrationPoint(Stock.PointId)));
        var lindenstrasse = await Refusal(() => AsAccount(services, Stamm, service => service.DeleteStreet(Stock.Lindenstrasse)));
        checks.That("AC3", "Löschen mit Abholungen braucht „Abholungen löschen“: Annahmestelle mit 4 Abholungen abgewiesen, Straße ohne Abholungen gelöscht, Bestand sonst unverändert",
            point == "Diese Annahmestelle hat 4 Abholungen. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht." && lindenstrasse is null
            && !await Store.Query(services, db => db.Streets.AnyAsync(s => s.Id == Stock.Lindenstrasse)) && await Totals(services) == given && streets.Errors.Count == 0,
            $"{point} | {lindenstrasse} | {await Totals(services)}");
    }

    // Anders als beim parallelen Verschieben ist die Änderung hier schon bestätigt.
    // Sitzung A kennt die vorherige Zuordnung noch aus der Erfassung.
    public static async Task AC3_DeleteAfterMove(IServiceProvider services, AppBackend app, Checks checks, bool street)
    {
        await SeedStock(services);
        await Store.Query(services, async db =>
        {
            db.RegistrationPoints.Add(new RegistrationPointEntity { Id = Stock.SecondPointId, Name = Stock.SecondPointName, Address = "Rathausplatz 1, 99999 Musterstadt" });
            return await db.SaveChangesAsync();
        });
        await Grants.SwitchOn(app);
        await Grants.Role(app, "Pflege", Rights.PickupsCreate,
            street ? Rights.StreetsRead : Rights.PointsRead, street ? Rights.StreetsMaintain : Rights.PointsMaintain);
        await Grants.Account(app, Stamm, ["Pflege"]);
        await AsAccount(services, Stamm, async service =>
        {
            var pickup = await service.CreateRegistration(Stamm, new Registration
            {
                Customer = "Mia Muster", Housenumber = 7, TreeCount = 2, Donation = 15,
                StreetId = street ? Stock.Lindenstrasse : Stock.Ahornweg,
                RegistrationPointId = street ? Stock.PointId : Stock.SecondPointId
            });
            async Task Delete(bool checkOnly)
            {
                if (street) await service.DeleteStreet(Stock.Lindenstrasse, checkOnly);
                else await service.DeleteRegistrationPoint(Stock.SecondPointId, checkOnly);
            }
            var refusal = await Refusal(() => Delete(false));
            var original = await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == pickup.Id &&
                r.StreetId == pickup.StreetId && r.RegistrationPointId == pickup.RegistrationPointId && r.TreeCount == 2 && r.DonationCents == 1500));
            var label = street ? "Straße" : "Annahmestelle";
            checks.That("AC3", $"{label} ist mit Abholung ohne Löschrecht geschützt",
                original && refusal?.Contains("Abholungen löschen", StringComparison.Ordinal) == true, refusal ?? "nicht abgewiesen");

            await using (var other = services.CreateAsyncScope())
            {
                var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, Accounts.Orga)], "Pilot"));
                await other.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
                var db = other.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await db.Streets.LoadAsync();
                await db.RegistrationPoints.LoadAsync();
                if (street) pickup.StreetId = Stock.Ahornweg;
                else pickup.RegistrationPointId = Stock.PointId;
                await other.ServiceProvider.GetRequiredService<ApplicationDbService>().UpdateRegistration(Accounts.Orga, pickup.Id!, pickup);
            }

            await Delete(true);
            await Delete(false);
            var preserved = await Store.Query(services, async db =>
            {
                var oldExists = street ? await db.Streets.AnyAsync(s => s.Id == Stock.Lindenstrasse)
                    : await db.RegistrationPoints.AnyAsync(p => p.Id == Stock.SecondPointId);
                var moved = await db.Registrations.SingleOrDefaultAsync(r => r.Id == pickup.Id);
                return !oldExists && moved is not null && moved.StreetId == Stock.Ahornweg
                    && moved.RegistrationPointId == Stock.PointId && moved.TreeCount == 2 && moved.Donation == 15
                    && await db.Registrations.CountAsync() == 5;
            });
            checks.That("AC3", $"Alte {label} löschen erhält die inzwischen verschobene Abholung am neuen Ort",
                preserved, await Totals(services));
            return preserved;
        });
    }

    /// <summary>
    /// Die Exportauswahl der offenen Annahmestellenliste: Text, Sortierung und Reihenfolge sind Fachaktionen. Mit zwei
    /// Rollen, die „Annahmestellen lesen“ gewähren, filtert die Seite nach dem ersten Entzug weiter; nach dem letzten
    /// zeigt die nächste Eingabe nur die Zugriffsmeldung, ohne Zeilen, Hinweis und Exportlinks. Auch der Zwischenrender
    /// während der Prüfung leitet keine neue Trefferzahl ab.
    /// </summary>
    public static async Task AC2_OpenPointsExportChoice(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Store.Query(services, async db =>
        {
            db.RegistrationPoints.Add(new RegistrationPointEntity { Id = Stock.SecondPointId, Name = Stock.SecondPointName, Address = "Rathausplatz 1, 99999 Musterstadt", CreatedBy = "berta.berg@beispiel.de" });
            (await db.RegistrationPoints.SingleAsync(p => p.Id == Stock.PointId)).CreatedBy = "carl.cedric@beispiel.de";
            return await db.SaveChangesAsync();
        });
        await Grants.SwitchOn(app);
        const string stellen = "stellen@beispiel.de";
        var first = await Grants.Role(app, "Stellen lesen A", Rights.PointsRead);
        var second = await Grants.Role(app, "Stellen lesen B", Rights.PointsRead);
        await Grants.Account(app, stellen, ["Stellen lesen A", "Stellen lesen B"]);
        var (_, cookie, _) = await app.SignIn(stellen, Accounts.EntryOf(stellen));
        using var client = app.Client(cookie);
        var denied = Rights.Denied(Rights.Missing(Rights.PointsRead));
        string? Hint(UiSession page) => page.Tree().ById("export-hint")?.Text().Trim();
        bool ExportLinks(UiSession page) => page.Tree().All(n => n.Name == "a" && n.Attr("href")?.StartsWith("export/", StringComparison.Ordinal) == true).Any();
        bool OnlyDenial(UiSession page) => DeniedText(page) == denied && ListNames(page).Count == 0 && Hint(page) is null && !ExportLinks(page)
            && !Text(page).Contains(Stock.SecondPointName, StringComparison.Ordinal) && !Text(page).Contains("berta", StringComparison.Ordinal);

        // Drei offene Seiten, damit Text, Sortierung und Reihenfolge je als erste Aktion nach dem letzten Entzug laufen.
        await using var text = await Open<RegistrationPoints>(services, app, stellen, "registration-points");
        await using var sort = await Open<RegistrationPoints>(services, app, stellen, "registration-points");
        await using var direction = await Open<RegistrationPoints>(services, app, stellen, "registration-points");
        await text.Type("ExportText", "ber");
        checks.That("AC2", "Offene Annahmestellen: Vor dem Entzug findet die Auswahl über den Ersteller eine von zwei Annahmestellen",
            Hint(text) == "Die Dateien enthalten 1 von 2 Annahmestellen, sortiert nach Name aufsteigend." && ListNames(sort).Count == 2 && ListNames(direction).Count == 2,
            $"{Hint(text)} [{string.Join(", ", ListNames(sort))}]");

        async Task Revoke(string roleId)
        {
            await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
            await using var editor = await Editor.Open(services, roleId);
            await Editor.Tick(editor, Rights.PointsRead, false);
            await Editor.Save(editor);
        }

        await Revoke(first);
        await text.Type("ExportText", "bert");
        checks.That("AC2", "Offene Annahmestellen: Nach dem ersten Entzug eines doppelt vergebenen Rechts filtert die Auswahl weiter",
            Hint(text) == "Die Dateien enthalten 1 von 2 Annahmestellen, sortiert nach Name aufsteigend." && text.Value("ExportText") == "bert" && DeniedText(text) is null && ExportLinks(text),
            $"{Hint(text)} {DeniedText(text)}");

        await Revoke(second);
        // Die Eingabe des nächsten Zeichens, während die Prüfung noch auf die Datenbank wartet: Der Zwischenrender zeigt
        // höchstens den bisherigen Hinweis, keinen zum neuen Text.
        var (reached, release) = QueryPause.Instance.Arm();
        string? during;
        bool held;
        try
        {
            var typing = text.Type("ExportText", "berta");
            held = await Task.WhenAny(reached, Task.Delay(TimeSpan.FromSeconds(30))) == reached;
            during = Hint(text);
            release();
            await typing;
        }
        finally
        {
            release();
            QueryPause.Instance.Disarm();
        }
        try { await text.WaitFor(() => DeniedText(text) is not null, "Die Zugriffsmeldung erscheint"); }
        catch (TimeoutException) { /* die folgende Prüfung meldet die fehlende Zugriffsmeldung */ }
        checks.That("AC2", "Offene Annahmestellen: Nach dem letzten Entzug zeigt das nächste Zeichen des Erstellernamens nur „Kein Zugriff …“; der Zwischenrender leitet keinen neuen Treffer ab",
            held && during == "Die Dateien enthalten 1 von 2 Annahmestellen, sortiert nach Name aufsteigend." && OnlyDenial(text) && text.Errors.Count == 0,
            $"angehalten {held}; während: {during}; danach {DeniedText(text)} [{string.Join(", ", ListNames(text))}] {Hint(text)} {text.ErrorText}");

        await sort.Choose("ExportSort", "Ersteller");
        await direction.Choose("ExportDirection", "Absteigend");
        checks.That("AC2", "Offene Annahmestellen: Nach dem letzten Entzug zeigen auch Sortierfeld und Reihenfolge als erste Aktion nur „Kein Zugriff …“",
            OnlyDenial(sort) && OnlyDenial(direction) && sort.Errors.Count == 0 && direction.Errors.Count == 0,
            $"{DeniedText(sort)} [{string.Join(", ", ListNames(sort))}]; {DeniedText(direction)} [{string.Join(", ", ListNames(direction))}]");

        var csv = await Get(client, "export/registrationpoints/csv(fileName='RegistrationPoints')");
        var excel = await Get(client, "export/registrationpoints/excel(fileName='RegistrationPoints')");
        checks.That("AC2", "Offene Annahmestellen: CSV und Excel mit dem bisherigen Cookie antworten 403 ohne Datei",
            csv.Status == HttpStatusCode.Forbidden && !csv.File && excel.Status == HttpStatusCode.Forbidden && !excel.File
            && !csv.Body.Contains(Stock.SecondPointName, StringComparison.Ordinal) && !excel.Body.Contains(Stock.SecondPointName, StringComparison.Ordinal),
            $"{(int)csv.Status} {(int)excel.Status}");
    }

    /// <summary>
    /// Die Tourauswahl der Straßenpflege und des Abholungsfilters ist eine reine Namensauswahl aller Touren. Eine
    /// zusätzliche Rolle Tourteam mit nur Tour Nord verkleinert sie nicht (größerer Umfang gewinnt); Tourliste, Detail,
    /// Vorschau und Dateien bleiben auf den Umfang des Tourteams begrenzt.
    /// </summary>
    public static async Task AC2_TourChoiceWithTourTeam(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Store.Query(services, async db =>
        {
            db.DistributionTours.Add(new DistributionTourEntity { Id = Stock.OstId, Name = Stock.OstName });
            return await db.SaveChangesAsync();
        });
        await Grants.SwitchOn(app);
        const string pflege = "strassenpflege@beispiel.de", leser = "abholungsleser@beispiel.de";
        await Grants.Role(app, "Straßenpflege", Rights.StreetsRead, Rights.StreetsMaintain);
        await Grants.Role(app, "Abholungen lesen", Rights.PickupsRead);
        await Grants.Account(app, pflege, ["Straßenpflege"]);
        await Grants.Account(app, leser, ["Abholungen lesen"]);
        string[] both = [$"{Stock.NordName}={Stock.NordId}", $"{Stock.SuedName}={Stock.SuedId}"];

        List<string> Options(UiSession session, string field) => session.Field(field).All(n => n.Name == "option" && (n.Attr("value") ?? "").Length > 0)
            .Select(o => $"{o.Text().Trim()}={o.Attr("value")}").ToList();
        List<string> AddChoices(UiSession session)
        {
            var grid = session.Tree().All(n => n.Component is RadzenDropDownDataGrid<string> g && g.Name == "CollectionTourId").Single().Component!;
            return ((System.Collections.IEnumerable)grid.GetType().GetProperty("Data")!.GetValue(grid)!).Cast<CollectionTour>()
                .Select(t => $"{t.Name}={t.Id}").Order(StringComparer.Ordinal).ToList();
        }

        async Task<(List<string> Add, List<string> Edit, string Chosen, List<string> Filter, List<string> South)> Choices()
        {
            await using var add = await Open<AddStreet>(services, app, pflege, "street/add");
            await add.WaitFor(() => add.Tree().All(n => n.Component is RadzenDropDownDataGrid<string>).Any(), "„Straße anlegen“ ist geladen");
            await using var edit = await Open<EditStreet>(services, app, pflege, $"street/edit/{Stock.Birkenallee}");
            await edit.WaitFor(() => edit.Tree().All(n => n.Attr("name") == "CollectionTourId").Any(), "Die Birkenallee ist geladen");
            await using var list = await Open<Registrations>(services, app, leser, "registrations");
            await list.WaitFor(() => ListNames(list).Count > 0, "Die Abholungen sind geladen");
            var filter = Options(list, "tour").Where(o => o.Contains("ex-tour", StringComparison.Ordinal)).ToList();
            // Fehlt Tour Süd in der Auswahl, meldet die folgende Prüfung die leere Trefferliste.
            var south = new List<string>();
            if (filter.Contains($"{Stock.SuedName}=tour:{Stock.SuedId}"))
            {
                await list.Choose("tour", Stock.SuedName);
                south = ListNames(list).Order(StringComparer.Ordinal).ToList();
            }
            return (AddChoices(add), Options(edit, "CollectionTourId"), edit.ChosenText("CollectionTourId"), filter, south);
        }

        var before = await Choices();
        await Grants.AddRoles(app, pflege, "Tourteam");
        await Grants.AddRoles(app, leser, "Tourteam");
        await Accounts.Identity(app, async (users, _) =>
        {
            foreach (var email in new[] { pflege, leser })
                if (!(await users.AddClaimAsync((await users.FindByNameAsync(email))!, new Claim(Rights.TourClaimType, Stock.NordId))).Succeeded) return false;
            return true;
        });
        var after = await Choices();
        string Describe((List<string> Add, List<string> Edit, string Chosen, List<string> Filter, List<string> South) c) =>
            $"Anlegen [{string.Join(", ", c.Add)}], Bearbeiten [{string.Join(", ", c.Edit)}] gewählt {c.Chosen}, Filter [{string.Join(", ", c.Filter)}], Süd [{string.Join(", ", c.South)}]";
        foreach (var (label, c) in new[] { ("ohne Tourteam", before), ("mit Tourteam nur für Tour Nord", after) })
        {
            checks.That("AC2", $"Tourauswahl {label}: „Straße anlegen“ und „Birkenallee bearbeiten“ bieten Tour Nord und Tour Süd, Tour Süd ist vorausgewählt; der Abholungsfilter bietet beide Touren und filtert Tour Süd",
                c.Add.SequenceEqual(both) && c.Edit.SequenceEqual(both) && c.Chosen == Stock.SuedName && c.Filter.SequenceEqual([$"{Stock.NordName}=tour:{Stock.NordId}", $"{Stock.SuedName}=tour:{Stock.SuedId}"])
                && c.South.SequenceEqual(["Karl Test", "Mia Platzhalter"]), Describe(c));
        }

        // Die Birkenallee bleibt auf Tour Süd speicherbar, mit Zetteltour und Zettelzahl aus #41.
        await using (var edit = await Open<EditStreet>(services, app, pflege, $"street/edit/{Stock.Birkenallee}"))
        {
            await edit.WaitFor(() => edit.Tree().All(n => n.Attr("name") == "CollectionTourId").Any(), "Die Birkenallee ist geladen");
            await edit.Choose("DistributionTourId", Stock.OstName);
            await edit.Type("DistributionTourFormCount", "25");
            await edit.Save(Pilot.Trigger.SaveButton);
            var stored = await Store.Query(services, db => db.Streets.AsNoTracking().Where(s => s.Id == Stock.Birkenallee)
                .Select(s => new { s.CollectionTourId, s.DistributionTourId, s.DistributionTourFormCount }).SingleAsync());
            checks.That("AC2", "Mit Tourteam nur für Tour Nord speichert die Straßenpflege die Birkenallee auf Tour Süd mit Zettel Ost und 25 Zetteln",
                stored.CollectionTourId == Stock.SuedId && stored.DistributionTourId == Stock.OstId && stored.DistributionTourFormCount == 25
                && edit.Tree().ById("form-error") is null && edit.Errors.Count == 0, $"{stored} {edit.ErrorText}");
        }

        // Der Auswahlzweck erteilt kein Recht: Ein reines Tourteam bekommt auch damit nur Tour Nord, ein Konto ohne Fachrecht nichts.
        await Grants.AddRoles(app, Accounts.TeamNord, "Tourteam");
        await Accounts.Identity(app, async (users, _) => (await users.AddClaimAsync((await users.FindByNameAsync(Accounts.TeamNord))!, new Claim(Rights.TourClaimType, Stock.NordId))).Succeeded);
        var teamOnly = await AsAccount(services, Accounts.TeamNord, async service => (await service.GetCollectionTours(forChoice: true)).Select(t => t.Id).ToList());
        var none = await AsAccount(services, Accounts.TeamSued, service => Refusal(() => service.GetCollectionTours(forChoice: true)));
        checks.That("AC2", "Der Auswahlzweck allein erteilt kein Recht: team-nord@beispiel.de nur mit Tourteam erhält Tour Nord, ein Konto ohne Fachrecht „Kein Zugriff …“",
            teamOnly.SequenceEqual([Stock.NordId]) && none == Rights.Denied(Rights.Missing(Rights.ToursRead)), $"[{string.Join(", ", teamOnly)}] {none}");

        // Tourliste, Detail, Ausgabe und Dateien bleiben im Umfang des Tourteams.
        foreach (var email in new[] { pflege, leser })
        {
            var (listed, chosen, detail, pdf, file) = await AsAccount(services, email, async service =>
                ((await service.GetCollectionTourSummaries()).Select(s => s.Tour.Id).ToList(),
                 (await service.GetCollectionTours(forChoice: true)).Select(t => t.Id).Order(StringComparer.Ordinal).ToList(),
                 await Refusal(() => service.GetCollectionTourDetail(Stock.SuedId)),
                 await Refusal(() => service.GetCollectionTourExport(Stock.SuedId, CollectionTourOutput.Pdf)),
                 await Refusal(() => service.GetCollectionTourExport(Stock.NordId, CollectionTourOutput.File))));
            var (_, cookie, _) = await app.SignIn(email, Accounts.EntryOf(email));
            using var client = app.Client(cookie);
            var southPdf = await Get(client, $"export/collectiontours/{Stock.SuedId}/registrations/pdf");
            var listCsv = await Get(client, "export/collectiontours/csv");
            await using var tours = await Open<CollectionTours>(services, app, email, "collection-tours");
            await tours.WaitFor(() => tours.Tree().All(n => n.Name == "tr").Count() > 1 || DeniedText(tours) is not null, "Die Tourliste ist geladen");
            checks.That("AC2", $"{email} mit Tourteam für Tour Nord: Die Auswahl nennt beide Touren, Tourliste nur Tour Nord, Detail, PDF und Vorschau von Tour Süd „Kein Zugriff …“ beziehungsweise 403, ohne Ausgaberecht keine Datei",
                chosen.SequenceEqual([Stock.NordId, Stock.SuedId]) && listed.SequenceEqual([Stock.NordId])
                && detail == Rights.Denied(Rights.TourNotAssigned) && pdf == Rights.Denied(Rights.TourNotAssigned)
                && file == Rights.Denied(Rights.Missing(Rights.ToursExport))
                && southPdf.Status == HttpStatusCode.Forbidden && !southPdf.File && listCsv.Status == HttpStatusCode.Forbidden && !listCsv.File
                && Text(tours).Contains(Stock.NordName, StringComparison.Ordinal) && !Text(tours).Contains(Stock.SuedName, StringComparison.Ordinal) && tours.Errors.Count == 0,
                $"Auswahl [{string.Join(", ", chosen)}] Liste [{string.Join(", ", listed)}] Detail {detail} PDF {pdf} Datei {file} HTTP {(int)southPdf.Status}/{(int)listCsv.Status} {tours.ErrorText}");
        }
    }

    /// <summary>
    /// Korrektur als Annahme in einer frischen Sitzung: Die Abholung hat eine andere Sitzung erfasst, Straßen und
    /// Annahmestellen hat diese Sitzung nie mit Änderungsverfolgung geladen. Die Rückgabe des Fachdienstes, der Dialog,
    /// die Liste und der Bestand zeigen den gespeicherten Stand.
    /// </summary>
    public static async Task AC3_CorrectAsAnnahme(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        var anna = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Anna Ahorn").Select(r => r.Id).SingleAsync());
        var erik = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Erik Eiche").Select(r => r.Id).SingleAsync());

        // Direkt im Fachdienst, in einem neuen Bereich ohne geladene Stammdaten.
        var direct = await AsAccount(services, Accounts.Annahme, async service =>
        {
            var loaded = (await service.GetRegistrationById(erik))!;
            loaded.Donation = 12;
            loaded.StreetId = Stock.Kastanienweg;
            loaded.Housenumber = 4;
            try { return (Result: await service.UpdateRegistration(Accounts.Annahme, erik, loaded), Error: (string?)null); }
            catch (Exception ex) { return (Result: (Registration?)null, Error: $"{ex.GetType().Name}: {ex.Message}"); }
        });
        checks.That("AC3", "Korrektur als Annahme im Fachdienst: Die Rückgabe trägt Straße, Annahmestelle und Betrag des gespeicherten Stands",
            direct.Error is null && direct.Result is { } r && r.Id == erik && r.StreetId == Stock.Kastanienweg && r.Street == "Kastanienweg 1-20 | Musterstadt"
            && r.RegistrationPointId == Stock.PointId && r.RegistrationPointName == Stock.PointName && r.Donation == 12 && r.Housenumber == 4 && r.UpdatedBy == Accounts.Annahme,
            direct.Error ?? $"{direct.Result?.Street} {direct.Result?.RegistrationPointName} {direct.Result?.Donation}");

        // Über die Liste „Abholungen“ und den Dialog „Abholung bearbeiten“.
        await using var page = await Open<Registrations>(services, app, Accounts.Annahme, "registrations");
        await page.WaitFor(() => page.Tree().ById($"edit-{anna}") is not null, "Liste ist geladen");
        await page.ClickWithoutWaiting(page.Tree().ById($"edit-{anna}")!);
        await page.WaitFor(() => page.DialogOpen<EditRegistration>(), "Bearbeitungsdialog öffnet sich");
        await page.ChangeInDialog<EditRegistration>("Donation", "25");
        await page.SelectDropDownItem<EditRegistration>("StreetId", "Birkenallee 1-30 | Musterstadt");
        await page.SubmitRadzenDialog<EditRegistration>("Speichern");
        await page.WaitFor(() => !page.DialogOpen<EditRegistration>() || Text(page).Contains("nicht gespeichert werden", StringComparison.Ordinal), "Dialog antwortet");
        var row = page.Tree().All(n => n.Name == "tr" && n.All(c => c.HasClass("ctm-row-title") && c.Text().Trim() == "Anna Ahorn").Any())
            .Select(n => Regex.Replace(n.Text(), @"\s+", " ")).SingleOrDefault() ?? "";
        checks.That("AC3", "Korrektur als Annahme im Dialog: Der Dialog schließt ohne Fehlermeldung, die Liste zeigt Anna Ahorn an der Birkenallee auf Tour Süd mit 25 Euro",
            !page.DialogOpen<EditRegistration>() && !Text(page).Contains("Die Abholung konnte nicht gespeichert werden.", StringComparison.Ordinal)
            && row.Contains("Birkenallee 3", StringComparison.Ordinal) && row.Contains("25,00", StringComparison.Ordinal) && row.Contains(Stock.SuedName, StringComparison.Ordinal) && page.Errors.Count == 0,
            $"Dialog offen={page.DialogOpen<EditRegistration>()} Zeile=[{row}] {page.ErrorText}");

        var stored = await Store.Query(services, async db => await db.Registrations.AsNoTracking().Where(x => x.Id == anna || x.Id == erik)
            .Select(x => new { x.Id, x.StreetId, x.RegistrationPointId, x.Donation, x.TreeCount }).ToListAsync());
        var a = stored.Single(x => x.Id == anna);
        var e = stored.Single(x => x.Id == erik);
        checks.That("AC3", "Korrektur als Annahme: Der Bestand aus einem frischen Datenkontext hat Betrag, Straße und Annahmestelle der Korrekturen",
            a.Donation == 25 && a.StreetId == Stock.Birkenallee && a.RegistrationPointId == Stock.PointId && a.TreeCount == 2
            && e.Donation == 12 && e.StreetId == Stock.Kastanienweg && e.RegistrationPointId == Stock.PointId && (await Totals(services)) == "4 Abholungen, 6 Bäume, 65 Euro",
            $"{a} {e} {await Totals(services)}");
    }

    /// <summary>
    /// Löschen einer Straße oder Annahmestelle, während eine zweite Sitzung eine Abholung dorthin verschiebt: Zählen und
    /// Löschen laufen in einer Transaktion mit Sperre. Ohne „Abholungen löschen“ geht keine gespeicherte Abholung verloren,
    /// egal welche Sitzung zuerst speichert. Beide Sitzungen haben je einen eigenen Datenkontext auf derselben SQLite-Datei.
    /// </summary>
    public static async Task AC3_DeleteWhileMovedKeepsPickup(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Store.Query(services, async db =>
        {
            db.RegistrationPoints.Add(new RegistrationPointEntity { Id = Stock.SecondPointId, Name = Stock.SecondPointName, Address = "Rathausplatz 1, 99999 Musterstadt" });
            return await db.SaveChangesAsync();
        });
        await Grants.SwitchOn(app);
        await Grants.Role(app, "Stammdaten", Rights.StreetsRead, Rights.StreetsMaintain);
        await Grants.Account(app, Stamm, ["Stammdaten"]);
        await Grants.Role(app, "Stellen", Rights.PointsRead, Rights.PointsMaintain);
        await Grants.Account(app, "stellen@beispiel.de", ["Stellen"]);
        var given = await Totals(services);
        Task<string> PickupOf(string customer) => Store.Query(services, db => db.Registrations.Where(r => r.Customer == customer).Select(r => r.Id).SingleAsync());
        var erik = await PickupOf("Erik Eiche");
        var karl = await PickupOf("Karl Test");
        Task<Registration> Moved(string id, Action<Registration> change) => Store.Query(services, async db =>
        {
            var row = Registration.FromEntity(await db.Registrations.Include(r => r.Street).Include(r => r.RegistrationPoint).SingleAsync(r => r.Id == id));
            change(row);
            return row;
        });
        // Die Sitzung der Orga, die die Abholung verschiebt. Wie im Korrekturformular kennt ihr Datenkontext Straßen und
        // Annahmestellen schon.
        async Task<AsyncServiceScope> OrgaSession()
        {
            var scope = services.CreateAsyncScope();
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, Accounts.Orga)], "Pilot"));
            await scope.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Streets.LoadAsync();
            await db.RegistrationPoints.LoadAsync();
            return scope;
        }
        static async Task<string> Outcome(Func<Task> action)
        {
            try
            {
                await action();
                return "gespeichert";
            }
            catch (AccessDeniedException ex)
            {
                return ex.Message;
            }
            catch (Exception ex)
            {
                return $"Fehler: {ex.GetType().Name}";
            }
        }

        // Fall 1: Die Straße ist gezählt (keine Abholung) und das Löschen steht unmittelbar bevor; jetzt speichert die
        // zweite Sitzung die Verschiebung. Sie muss warten und scheitert am gelöschten Satz, statt mitgelöscht zu werden.
        var toLinden = await Moved(erik, row => row.StreetId = Stock.Lindenstrasse);
        var (reached, release) = QueryPause.Instance.Arm(sql => sql.Contains("DELETE FROM \"Streets\"", StringComparison.Ordinal));
        Task<string> deleting, moving;
        bool movedDuringDelete;
        try
        {
            deleting = Task.Run(() => Outcome(() => AsAccount(services, Stamm, service => service.DeleteStreet(Stock.Lindenstrasse))));
            await Task.WhenAny(reached, Task.Delay(TimeSpan.FromSeconds(20)));
            moving = Task.Run(() => Outcome(async () =>
            {
                await using var scope = await OrgaSession();
                await scope.ServiceProvider.GetRequiredService<ApplicationDbService>().UpdateRegistration(Accounts.Orga, erik, toLinden);
            }));
            movedDuringDelete = await Task.WhenAny(moving, Task.Delay(TimeSpan.FromSeconds(1))) == moving;
        }
        finally
        {
            release();
            QueryPause.Instance.Disarm();
        }
        var (deleted, moved) = (await deleting, await moving);
        var erikStreet = await Store.Query(services, db => db.Registrations.Where(r => r.Id == erik).Select(r => r.StreetId).SingleOrDefaultAsync());
        var lindenLeft = await Store.Query(services, db => db.Streets.AnyAsync(s => s.Id == Stock.Lindenstrasse));
        checks.That("AC3", "Straße löschen, während eine zweite Sitzung eine Abholung dorthin verschiebt: Die Verschiebung wartet und scheitert, die Abholung bleibt an der Eichenstraße, der Bestand hat weiter vier Abholungen mit 6 Bäumen und 58 Euro",
            reached.IsCompleted && !movedDuringDelete && deleted == "gespeichert" && moved == "Fehler: DbUpdateException"
            && erikStreet == Stock.Eichenstrasse && !lindenLeft && await Totals(services) == given,
            $"Pause erreicht: {reached.IsCompleted}; Verschiebung während des Löschens fertig: {movedDuringDelete}; Löschen: {deleted}; Verschieben: {moved}; Straße der Abholung: {erikStreet}; Lindenstraße da: {lindenLeft}; {await Totals(services)}");

        // Fall 2: Die Verschiebung zur zweiten Annahmestelle ist geschrieben, aber noch nicht bestätigt, als das Löschen
        // beginnt. Das Löschen wartet, zählt danach die Abholung mit und wird abgewiesen.
        var toRathaus = await Moved(karl, row => row.RegistrationPointId = Stock.SecondPointId);
        string? movedFirst;
        Task<string> deletingPoint;
        bool deletedBeforeCommit;
        await using (var scope = await OrgaSession())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            movedFirst = await Outcome(() => scope.ServiceProvider.GetRequiredService<ApplicationDbService>().UpdateRegistration(Accounts.Orga, karl, toRathaus));
            deletingPoint = Task.Run(() => Outcome(() => AsAccount(services, "stellen@beispiel.de", service => service.DeleteRegistrationPoint(Stock.SecondPointId))));
            deletedBeforeCommit = await Task.WhenAny(deletingPoint, Task.Delay(TimeSpan.FromSeconds(1))) == deletingPoint;
            await transaction.CommitAsync();
        }
        var point = await deletingPoint;
        var karlPoint = await Store.Query(services, db => db.Registrations.Where(r => r.Id == karl).Select(r => r.RegistrationPointId).SingleOrDefaultAsync());
        var rathausLeft = await Store.Query(services, db => db.RegistrationPoints.AnyAsync(p => p.Id == Stock.SecondPointId));
        checks.That("AC3", "Annahmestelle löschen, während eine zweite Sitzung eine Abholung dorthin verschiebt: Das Löschen wartet, zählt die Abholung mit und wird abgewiesen, Annahmestelle und Abholung bleiben",
            movedFirst == "gespeichert" && !deletedBeforeCommit
            && point == "Diese Annahmestelle hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht."
            && karlPoint == Stock.SecondPointId && rathausLeft && await Totals(services) == given,
            $"Verschieben: {movedFirst}; Löschen vor dem Bestätigen fertig: {deletedBeforeCommit}; Löschen: {point}; Annahmestelle der Abholung: {karlPoint}; Rathaus da: {rathausLeft}; {await Totals(services)}");
    }

    // ---- AC3: Inventar der Fachdienstmethoden und Adressen ----

    private static string Design() => File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "openspec", "changes", "archive", "2026-12-14-issue-32-rechte-je-rolle", "mockup.html"));

    /// <summary>Das Fachdienst-Inventar des freigegebenen Entwurfs: Methode und die Rechte, von denen eines genügt.</summary>
    public static List<(string Name, string[] Rights)> ServiceInventory()
    {
        var block = Regex.Match(Design(), @"const SERVICE = \[(.*?)\]\.map", RegexOptions.Singleline).Groups[1].Value;
        return Regex.Matches(block, @"\['(\w+)', \[([^\]]*)\], '[^']*'\]")
            .Select(m => (m.Groups[1].Value, Regex.Matches(m.Groups[2].Value, "'([^']+)'").Select(r => r.Groups[1].Value).ToArray())).ToList();
    }

    /// <summary>Die Seiten und GET-Adressen des freigegebenen Entwurfs mit ihrem Modus.</summary>
    public static List<(string Method, string Path, string Mode)> RouteInventory()
    {
        var block = Regex.Match(Design(), @"const ROUTES = \[(.*?)\]\.map", RegexOptions.Singleline).Groups[1].Value;
        return Regex.Matches(block, @"\['(\w+)', (?:'([^']*)'|""([^""]*)""), (?:'([^']*)'|(ADMIN))")
            .Select(m => (m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value, m.Groups[5].Success ? Rights.Admin : m.Groups[4].Value)).ToList();
    }

    /// <summary>Ein Konto je Recht, mit genau diesem Recht und dem Leserecht, das der Editor mitsetzt; Umfang „Alle Touren“.</summary>
    private static async Task<Dictionary<string, string>> OneRightAccounts(AppBackend app)
    {
        var accounts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var right in Rights.Catalog)
        {
            var claims = right.Needs.Append(right.Id).Select(id => Rights.ClaimValue(id, Rights.AllTours)).ToArray();
            await Grants.Role(app, $"Nur {right.Id}", claims);
            var email = $"nur-{right.Id.Replace('.', '-')}@beispiel.de";
            await Grants.Account(app, email, [$"Nur {right.Id}"]);
            accounts[right.Id] = email;
        }

        return accounts;
    }

    /// <summary>Argumente für einen Aufruf, der nur die Prüfung erreicht: unbekannte Ids, leere Objekte, kein Löschen.</summary>
    private static object?[] ArgumentsFor(MethodInfo method, string? right) => method.GetParameters().Select(parameter =>
        parameter.ParameterType == typeof(string) ? "gibt-es-nicht"
        // Die Tourauswahl (GetCollectionTours) ist der Zweck der Rechte, die sie gewähren; „Sammeltouren lesen“ prüft die Liste.
        : parameter.ParameterType == typeof(bool) && parameter.Name == "forChoice" ? right is Rights.PickupsRead or Rights.StreetsMaintain
        : parameter.ParameterType == typeof(bool) ? true
        : parameter.ParameterType == typeof(CollectionTourOutput) ? (right == Rights.ToursExport ? CollectionTourOutput.File : CollectionTourOutput.Pdf)
        : parameter.ParameterType == typeof(CancellationToken) ? CancellationToken.None
        : (object?)null).ToArray();

    private static async Task Invoke(ApplicationDbService service, MethodInfo method, string? right)
    {
        var result = method.Invoke(service, ArgumentsFor(method, right));
        if (result is Task task) await task;
    }

    /// <summary>
    /// Ruft eine Datei ab wie die App im Betrieb: Das PDF einer Zetteltour liest sein Hintergrundbild aus „wwwroot“ im
    /// Arbeitsverzeichnis, das im Container das Verzeichnis der App ist. Der Lauf startet im Wurzelverzeichnis des Repositorys.
    /// </summary>
    private static async Task<(HttpStatusCode Status, string Body, bool File)> FileAsApp(HttpClient client, string path)
    {
        var appDirectory = Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager");
        var before = Environment.CurrentDirectory;
        Environment.CurrentDirectory = appDirectory;
        try
        {
            return await Get(client, path);
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }
    }

    public static async Task AC3_Inventory(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.Account(app, Grants.Neu, []);
        var single = await OneRightAccounts(app);
        var given = await Totals(services);

        var inventory = ServiceInventory();
        // Der Start liefert ein eigenes Lesemodell. Die Rechte der alten Abfrage gelten unverändert.
        var overviewIndex = inventory.FindIndex(entry => entry.Name == "GetRegistrationEntities");
        inventory[overviewIndex] = (nameof(ApplicationDbService.GetPickupOverview), inventory[overviewIndex].Rights);
        // P4 und der Sammeldruck ergänzen den ursprünglichen Entwurf.
        inventory.Add((nameof(ApplicationDbService.GetDistributionTourSummaries), [Rights.FlyersRead]));
        inventory.Add((nameof(ApplicationDbService.GetDistributionTourDetail), [Rights.FlyersRead]));
        inventory.Add((nameof(ApplicationDbService.GetDistributionTourStreetNames), [Rights.FlyersRead]));
        inventory.Add((nameof(ApplicationDbService.GetDistributionTourExports), [Rights.FlyersRead]));
        inventory.Add((nameof(ApplicationDbService.GetDistributionTourPrintPreview), [Rights.FlyersRead]));
        var methods = typeof(ApplicationDbService).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName).ToList();
        var names = methods.Select(m => m.Name).Distinct().Order(StringComparer.Ordinal).ToList();
        checks.That("AC3", "Jede öffentliche Methode des Fachdienstes steht im Inventar des Entwurfs und umgekehrt",
            inventory.Count > 30 && names.SequenceEqual(inventory.Select(i => i.Name).Order(StringComparer.Ordinal)), $"Quelltext: {string.Join(", ", names.Except(inventory.Select(i => i.Name)))}; Entwurf: {string.Join(", ", inventory.Select(i => i.Name).Except(names))}");

        var open = new List<string>();
        var closed = new List<string>();
        foreach (var (name, rights) in inventory.Where(i => !i.Rights.Contains("technisch")))
        {
            var method = methods.Single(m => m.Name == name);
            var refusal = await Refusal(() => AsAccount(services, Grants.Neu, service => Invoke(service, method, null).ContinueWith(t => t.IsFaulted ? throw t.Exception!.InnerException! : 0)));
            if (refusal is null) open.Add(name);
            foreach (var right in rights)
            {
                // Mit „Abholungen erfassen“ liest GetPickupRowById nur selbst Erfasstes; das belegt E10.
                if (name == nameof(ApplicationDbService.GetPickupRowById) && right == Rights.PickupsCreate) continue;
                var allowed = await Refusal(() => AsAccount(services, single[right], service => Invoke(service, method, right).ContinueWith(t => t.IsFaulted ? throw t.Exception!.InnerException! : 0)));
                if (allowed is not null) closed.Add($"{name} mit {right}: {allowed}");
            }
        }
        checks.That("AC3", "Jede Methode des Fachdienstes weist ein Konto ohne Fachrecht mit der Zugriffsmeldung ab und lässt jedes ihrer Inventar-Rechte zu",
            open.Count == 0 && closed.Count == 0, $"offen ohne Recht: {string.Join(", ", open)}; abgewiesen mit Recht: {string.Join(" | ", closed)}");
        checks.That("AC3", "Abgewiesene und geprüfte Aufrufe lassen den Bestand unverändert", await Totals(services) == given, await Totals(services));

        // Auswahllisten liefern nur, was das Formular braucht.
        var choices = await AsAccount(services, single[Rights.PickupsCreate], async service =>
            ((await service.GetRegistrationPoints()).ToList(), (await service.GetStreets()).ToList(), await Refusal(() => service.GetCollectionTours())));
        checks.That("AC3", "Mit „Abholungen erfassen“ liefern Annahmestellen nur Id und Name und Straßen nur Name, Ort, Bereich und Tour",
            choices.Item1.All(p => p.Name is not null && string.IsNullOrEmpty(p.Address) && string.IsNullOrEmpty(p.CreatedBy)) && choices.Item2.Count == 5
            && choices.Item2.All(s => string.IsNullOrEmpty(s.CreatedBy) && s.DistributionTourId is null && s.DistributionTourFormCount == 0)
            && choices.Item2.Single(s => s.Id == Stock.Ahornweg).CollectionTour?.Name == Stock.NordName && choices.Item3 is not null,
            $"{choices.Item1.Count} Stellen, {choices.Item2.Count} Straßen, Touren: {choices.Item3}");

        // Seiten: das Recht jeder Seite nach dem Inventar.
        var routes = RouteInventory();
        routes.Add(("GET", "/export/distributiontours/pdf", Rights.FlyersRead));
        var pages = routes.Where(r => r.Method == "SEITE").Select(r =>
        {
            var path = Regex.Replace(r.Path, @"\{[^}]+\}", "x1").TrimStart('/');
            var need = PageRights.For(path)?.Right;
            var expected = Rights.Find(r.Mode) is not null ? r.Mode : null;
            return need == expected ? null : $"{r.Path}: {need ?? "-"} statt {expected ?? "-"}";
        }).OfType<string>().ToList();
        checks.That("AC3", "Jede Seite des Inventars verlangt genau ihr Recht; Start, Mehr, Profil, Anmeldung und Registrieren nur die Anmeldung",
            routes.Count(r => r.Method == "SEITE") > 25 && pages.Count == 0, string.Join(", ", pages));

        // Nach dem Entwurf ergänzte Adressen und die für sie erforderlichen Rechte.
        var later = new Dictionary<string, string?> { ["/registration-point/edit/{Id}"] = Rights.PointsMaintain, ["/street/edit/{Id}"] = Rights.StreetsMaintain, ["/distribution-tour/edit/{Id}"] = Rights.FlyersMaintain, ["/forgot-password"] = null,
            ["/aufgaben"] = null, ["/jahresberichte"] = Rights.Money, ["/collection-tours/{TourId}/run"] = Rights.ToursRead, ["/collection-tours/map"] = Rights.ToursRead, ["/einsatzleitung"] = Rights.ToursOperate, ["/sammeltag"] = Rights.ToursRead, ["/einsatz"] = null };
        var listed = routes.Where(r => r.Method == "SEITE").Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sourcePages = typeof(App).Assembly.GetTypes().SelectMany(t => t.GetCustomAttributes<RouteAttribute>()).Select(a => a.Template).Distinct().ToList();
        var unlisted = sourcePages.Where(p => !listed.Contains(p)).Select(p =>
            !later.TryGetValue(p, out var right) ? $"{p}: nicht im Inventar"
            : PageRights.For(Regex.Replace(p, @"\{[^}]+\}", "x1").TrimStart('/'))?.Right == right ? null
            : $"{p}: {PageRights.For(p.TrimStart('/'))?.Right ?? "-"} statt {right ?? "-"}").OfType<string>().ToList();
        checks.That("AC3", "Jede Seite des Quelltexts steht im Inventar; /registration-point/edit/{Id} verlangt „Annahmestellen pflegen“, /forgot-password nur die Anmeldeseite",
            sourcePages.Count > 25 && unlisted.Count == 0 && later.Keys.All(sourcePages.Contains)
            && PageRights.For("collection-tours/x1/run")?.TourId == "x1"
            && PageRights.For("collection-tours/map")?.TourId == null, string.Join(", ", unlisted));

        // Dateiadressen: ohne ihr Recht 403 ohne Datei, mit ihrem Recht die Datei; Namens- und Parametervarianten gleich.
        var files = routes.Where(r => r.Method == "GET" && r.Path.StartsWith("/export/", StringComparison.Ordinal)).ToList();
        var wrong = new List<string>();
        using var neu = await Grants.ClientOf(app, Grants.Neu);
        foreach (var (_, path, mode) in files)
        {
            var address = path.TrimStart('/').Replace("{collectionTourId}", Stock.NordId).Replace("{distributionTourId}", Stock.WestId);
            using var owner = await Grants.ClientOf(app, single[mode]);
            foreach (var variant in new[] { address, $"{address}(fileName='Liste')", $"{address}?$top=1" })
            {
                var refused = await Get(neu, variant);
                var granted = await FileAsApp(owner, variant);
                // Ein PDF beginnt mit „%PDF“, auch das einer Zetteltour mit dem Hintergrundbild der App.
                var passed = granted.Status == HttpStatusCode.OK && granted.File
                    && (!path.EndsWith("/pdf", StringComparison.Ordinal) || granted.Body.StartsWith("%PDF", StringComparison.Ordinal));
                if (refused.Status != HttpStatusCode.Forbidden || refused.File || !passed)
                    wrong.Add($"{variant}: ohne {(int)refused.Status}, mit {(int)granted.Status}");
            }
        }
        checks.That("AC3", "Jede Dateiadresse des Inventars samt Dateinamen- und Parametervariante: ohne ihr Recht 403 ohne Datei, mit ihrem Recht die Datei (PDF beginnt mit „%PDF“, auch bei der Zetteltour)",
            files.Count == 15 && wrong.Count == 0, string.Join(" | ", wrong));
        using var orga = await Grants.ClientOf(app, Accounts.Orga);
        var badParameters = new List<string>();
        foreach (var variant in new[] { "export/registrations/csv?$filter=GibtEsNicht%20eq%201", "export/streets/excel?$orderby=GibtEsNicht", "export/collectiontours/csv?$filter=Donation%20gt%200",
                     $"export/collectiontours/{Stock.NordId}/registrations/csv?$filter=Donation%20gt%200", $"export/collectiontours/{Stock.NordId}/registrations/pdf?$orderby=Phone" })
        {
            var response = await Get(orga, variant);
            if (response.Status != HttpStatusCode.BadRequest || response.File) badParameters.Add($"{variant}: {(int)response.Status}");
        }
        checks.That("AC3", "Parameter auf Felder, die die Ausgabe nicht enthält, antworten 400 ohne Datei", badParameters.Count == 0, string.Join(" | ", badParameters));
    }

    // ---- AC2, AC3: offene Tourliste, Vorschau gleich Datei, Feldgrenzen der Dateien, Zettel- und Startseite ----

    private static List<string> TourRows(UiSession session) => session.Tree().All(n => n.Name == "tr" && n.Attr("data-tour-id") is not null).Select(n => n.Attr("data-tour-id")!).ToList();

    public static async Task AC2_OpenTourListSearch(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.AddRoles(app, Accounts.TeamNord, "Tourteam");
        var teamNord = (await Accounts.Find(app, Accounts.TeamNord))!.Id;
        await Accounts.Identity(app, async (users, _) => (await users.AddClaimsAsync((await users.FindByIdAsync(teamNord))!,
            [new Claim(Rights.TourClaimType, Stock.NordId), new Claim(Rights.TourClaimType, Stock.SuedId)])).Succeeded);
        await using var list = await Open<CollectionTours>(services, app, Accounts.TeamNord, "collection-tours");
        await list.WaitFor(() => TourRows(list).Count > 0, "Die Tourliste ist geladen");
        var before = TourRows(list);

        using var orga = await Grants.ClientOf(app, Accounts.Orga);
        using var unassign = await orga.PatchAsync($"odata/Identity/ApplicationUsers('{teamNord}')",
            Grants.Json(new { Roles = new[] { new { Name = "Tourteam" } }, CollectionTours = new[] { Stock.SuedId } }));
        await list.Type("TourSearch", "Tour");
        var afterUnassign = TourRows(list);
        var unassignText = Text(list);

        await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        await using (var editor = await Editor.Open(services, await Grants.RoleId(app, "Tourteam")))
        {
            await Editor.Tick(editor, Rights.ToursOperate, false);
            await Editor.Tick(editor, Rights.ToursPrint, false);
            await Editor.Tick(editor, Rights.ToursRead, false);
            await Editor.Save(editor);
        }
        await list.Type("TourSearch", "Süd");
        checks.That("AC2", "Offene Sammeltourenliste: Nach dem Entzug der Zuordnung zu Tour Nord zeigt die nächste Suche nur Tour Süd, nach dem Entzug von „Sammeltouren lesen“ „Kein Zugriff“ ohne Tour",
            before.SequenceEqual([Stock.NordId, Stock.SuedId]) && unassign.StatusCode == HttpStatusCode.NoContent && afterUnassign.SequenceEqual([Stock.SuedId]) && !unassignText.Contains("Pritsche 1", StringComparison.Ordinal)
            && DeniedText(list) == Rights.Denied(Rights.Missing(Rights.ToursRead)) && TourRows(list).Count == 0 && !Text(list).Contains(Stock.SuedName, StringComparison.Ordinal) && list.Errors.Count == 0,
            $"vorher [{string.Join(", ", before)}], ohne Zuordnung [{string.Join(", ", afterUnassign)}], danach {DeniedText(list)} {list.ErrorText}");
    }

    /// <summary>
    /// Blättern, Seitenlänge und Filter der offenen Sammeltourenliste und der allgemeinen Straßenliste sind Fachaktionen:
    /// Nach einem gespeicherten Entzug zeigen sie den neuen Stand, keine Zeile aus dem vorher geladenen Umfang.
    /// </summary>
    public static async Task AC2_OpenListsNextAction(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Store.Query(services, async db =>
        {
            for (var i = 0; i < 50; i++)
                db.CollectionTours.Add(new CollectionTourEntity { Id = $"ex-tour-west-{i}", Name = $"Tour West {i}" });
            return await db.SaveChangesAsync();
        });
        const string blaettern = "blaettern@beispiel.de", laenge = "seitenlaenge@beispiel.de", strassen = "strassen@beispiel.de";
        var all = Rights.ClaimValue(Rights.ToursRead, Rights.AllTours);
        await Grants.Role(app, "Touren blättern", all);
        await Grants.Role(app, "Touren Seitenlänge", all);
        await Grants.Role(app, "Straßen lesen", Rights.StreetsRead);
        await Grants.Account(app, blaettern, ["Touren blättern"]);
        await Grants.Account(app, laenge, ["Touren Seitenlänge"], [Stock.NordId]);
        await Grants.Account(app, strassen, ["Straßen lesen"]);
        Task<bool> Change(string role, string? remove, string? add) => Accounts.Identity(app, async (_, roles) =>
        {
            var found = (await roles.FindByNameAsync(role))!;
            if (remove is not null && !(await roles.RemoveClaimAsync(found, new Claim(Rights.ClaimType, remove))).Succeeded) return false;
            return add is null || (await roles.AddClaimAsync(found, new Claim(Rights.ClaimType, add))).Succeeded;
        });

        // Blättern nach dem Entzug von „Sammeltouren lesen“: die Zugriffsmeldung statt der zweiten Seite.
        await using (var list = await Open<CollectionTours>(services, app, blaettern, "collection-tours"))
        {
            await list.WaitFor(() => TourRows(list).Count == 50, "Die erste Seite der Tourliste ist geladen");
            var revoked = await Change("Touren blättern", all, null);
            await list.Click(list.NativeButton("Weiter"));
            checks.That("AC2", "Offene Sammeltourenliste: Nach dem Entzug von „Sammeltouren lesen“ zeigt „Weiter“ „Kein Zugriff …“ und keine Tour",
                revoked && DeniedText(list) == Rights.Denied(Rights.Missing(Rights.ToursRead)) && TourRows(list).Count == 0
                && !Text(list).Contains("Tour West", StringComparison.Ordinal) && list.Errors.Count == 0,
                $"{DeniedText(list)} [{string.Join(", ", TourRows(list))}] {list.ErrorText}");
        }

        // Größere Seitenlänge nach dem Wechsel auf „Zugeordnete Touren“: nur die zugeordnete Tour Nord.
        await using (var list = await Open<CollectionTours>(services, app, laenge, "collection-tours"))
        {
            await list.WaitFor(() => TourRows(list).Count == 50, "Die erste Seite der Tourliste ist geladen");
            var narrowed = await Change("Touren Seitenlänge", all, Rights.ClaimValue(Rights.ToursRead, Rights.AssignedTours));
            await list.Dispatch(list.Tree().ById("tour-page-size")!, "onchange", new ChangeEventArgs { Value = "100" });
            checks.That("AC2", "Offene Sammeltourenliste: Nach dem Wechsel auf „Zugeordnete Touren“ zeigt die größere Seitenlänge nur Tour Nord",
                narrowed && TourRows(list).SequenceEqual([Stock.NordId]) && !Text(list).Contains("Tour West", StringComparison.Ordinal) && list.Errors.Count == 0,
                $"[{string.Join(", ", TourRows(list))}] {list.ErrorText}");
        }

        // Zwischenrender (F22): Solange die frische Prüfung einer Aktion noch wartet, rendert die Liste schon einmal. Dieser
        // Render darf nach dem Entzug keine Tour zeigen, die vorher nicht schon zu sehen war: weder beim Blättern noch bei
        // größerer Seitenlänge oder einer neuen Suche. Die Abfrage wird dazu angehalten, wie es eine langsame Datenbank tut.
        const string zwischenWeiter = "zwischen-weiter@beispiel.de", zwischenLaenge = "zwischen-laenge@beispiel.de", zwischenSuche = "zwischen-suche@beispiel.de";
        await Grants.Role(app, "Touren Zwischenstand Weiter", all);
        await Grants.Role(app, "Touren Zwischenstand Länge", all);
        await Grants.Role(app, "Touren Zwischenstand Suche", all);
        await Grants.Account(app, zwischenWeiter, ["Touren Zwischenstand Weiter"]);
        await Grants.Account(app, zwischenLaenge, ["Touren Zwischenstand Länge"], [Stock.NordId]);
        await Grants.Account(app, zwischenSuche, ["Touren Zwischenstand Suche"]);
        async Task<(bool Held, List<string> During)> Held(UiSession list, Func<Task> action)
        {
            var (reached, release) = QueryPause.Instance.Arm();
            try
            {
                await action();
                var held = await Task.WhenAny(reached, Task.Delay(TimeSpan.FromSeconds(30))) == reached;
                return (held, TourRows(list));
            }
            finally
            {
                release();
                QueryPause.Instance.Disarm();
            }
        }

        await using (var list = await Open<CollectionTours>(services, app, zwischenWeiter, "collection-tours"))
        {
            await list.WaitFor(() => TourRows(list).Count == 50, "Die erste Seite der Tourliste ist geladen");
            var shown = TourRows(list);
            var revoked = await Change("Touren Zwischenstand Weiter", all, null);
            var (held, during) = await Held(list, () => list.ClickWithoutWaiting(list.NativeButton("Weiter")));
            await list.WaitFor(() => DeniedText(list) is not null, "Die Zugriffsmeldung erscheint nach dem Entzug");
            checks.That("AC2", "Offene Sammeltourenliste: Während „Weiter“ die Rechte noch prüft, zeigt die Liste keine neue Tour; danach „Kein Zugriff …“",
                revoked && held && during.All(shown.Contains) && DeniedText(list) == Rights.Denied(Rights.Missing(Rights.ToursRead)) && TourRows(list).Count == 0 && list.Errors.Count == 0,
                $"angehalten {held}; vorher [{string.Join(", ", shown)}], während [{string.Join(", ", during)}]; {DeniedText(list)} {list.ErrorText}");
        }

        await using (var list = await Open<CollectionTours>(services, app, zwischenLaenge, "collection-tours"))
        {
            await list.WaitFor(() => TourRows(list).Count == 50, "Die erste Seite der Tourliste ist geladen");
            var shown = TourRows(list);
            var narrowed = await Change("Touren Zwischenstand Länge", all, Rights.ClaimValue(Rights.ToursRead, Rights.AssignedTours));
            var (held, during) = await Held(list, async () =>
            {
                var select = list.Tree().ById("tour-page-size")!;
                _ = list.Dispatch(select, "onchange", new ChangeEventArgs { Value = "100" });
                await Task.Delay(100);
            });
            await list.WaitFor(() => TourRows(list).SequenceEqual([Stock.NordId]), "Nach der Prüfung zeigt die Liste nur Tour Nord");
            checks.That("AC2", "Offene Sammeltourenliste: Während die größere Seitenlänge die Rechte noch prüft, zeigt die Liste keine neue Tour; danach nur Tour Nord",
                narrowed && held && during.All(shown.Contains) && list.Errors.Count == 0,
                $"angehalten {held}; vorher [{string.Join(", ", shown)}], während [{string.Join(", ", during)}]; danach [{string.Join(", ", TourRows(list))}] {list.ErrorText}");
        }

        await using (var list = await Open<CollectionTours>(services, app, zwischenSuche, "collection-tours"))
        {
            await list.WaitFor(() => TourRows(list).Count == 50, "Die erste Seite der Tourliste ist geladen");
            var shown = TourRows(list);
            var hidden = Enumerable.Range(0, 50).Select(i => $"ex-tour-west-{i}").First(id => !shown.Contains(id));
            var name = $"Tour West {hidden["ex-tour-west-".Length..]}";
            var revoked = await Change("Touren Zwischenstand Suche", all, null);
            var (held, during) = await Held(list, async () =>
            {
                var input = list.Tree().ById("tour-search")!;
                _ = list.Dispatch(input, "oninput", new ChangeEventArgs { Value = name });
                await Task.Delay(100);
            });
            await list.WaitFor(() => DeniedText(list) is not null, "Die Zugriffsmeldung erscheint nach dem Entzug");
            checks.That("AC2", "Offene Sammeltourenliste: Während die Suche nach einer noch nicht gezeigten Tour die Rechte prüft, erscheint sie nicht; danach „Kein Zugriff …“",
                revoked && held && during.All(shown.Contains) && !during.Contains(hidden) && DeniedText(list) == Rights.Denied(Rights.Missing(Rights.ToursRead)) && TourRows(list).Count == 0 && list.Errors.Count == 0,
                $"angehalten {held}; gesucht {name}; während [{string.Join(", ", during)}]; {DeniedText(list)} {list.ErrorText}");
        }

        // Filter der allgemeinen Straßenliste: frisch gelesen, nach dem Entzug von „Straßen lesen und ausgeben“ keine Zeile.
        await using (var streets = await Open<ChristmasTreeManager.Components.Pages.Streets>(services, app, strassen, "streets"))
        {
            await streets.WaitFor(() => Text(streets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßenliste ist geladen");
            await FilterColumn<Street>(streets, "Name", "Eichen");
            var filtered = Text(streets);
            var revoked = await Change("Straßen lesen", Rights.StreetsRead, null);
            await FilterColumn<Street>(streets, "Name", "weg");
            checks.That("AC2", "Offene Straßenliste: Der Filter liest frisch (nur Eichenstraße); nach dem Entzug von „Straßen lesen und ausgeben“ zeigt der nächste Filter „Kein Zugriff …“ ohne Zeile",
                filtered.Contains("Eichenstraße", StringComparison.Ordinal) && !filtered.Contains("Ahornweg", StringComparison.Ordinal)
                && revoked && DeniedText(streets) == Rights.Denied(Rights.Missing(Rights.StreetsRead))
                && !Text(streets).Contains("Ahornweg", StringComparison.Ordinal) && !Text(streets).Contains("Eichenstraße", StringComparison.Ordinal) && streets.Errors.Count == 0,
                $"gefiltert: {filtered.Contains("Ahornweg", StringComparison.Ordinal)}; danach {DeniedText(streets)} {streets.ErrorText}");
        }

        foreach (var filter in new[] { "sammlung", "zettel" })
        {
            await using var missing = await Open<Streets>(services, app, Accounts.Orga, $"streets?ohne={filter}");
            await missing.WaitFor(() => Text(missing).Contains("Lindenstraße", StringComparison.Ordinal), "Straße ohne Tour ist sichtbar");
            var before = Text(missing);
            await FilterColumn<Street>(missing, "Name", "Eichen");
            var after = Text(missing);
            checks.That("AC2", $"Startfilter {filter} und Spaltenfilter wirken zusammen",
                !before.Contains("Ahornweg") && !after.Contains("Lindenstraße")
                && before.Contains("Eichenstraße") == (filter == "zettel")
                && after.Contains("Eichenstraße") == (filter == "zettel")
                && missing.Errors.Count == 0, $"{before} -> {after} {missing.ErrorText}");
        }

        // Der Filter auf die Spalte einer Verknüpfung wirkt weiter, auch für Straßen ohne Sammeltour (Lindenstraße).
        await using (var streets = await Open<ChristmasTreeManager.Components.Pages.Streets>(services, app, Accounts.Orga, "streets"))
        {
            await streets.WaitFor(() => Text(streets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßenliste der Orga ist geladen");
            await streets.Run(() =>
            {
                ((RadzenDataGrid<Street>)streets.Tree().All(n => n.Component is RadzenDataGrid<Street>).Single().Component!).OrderBy("CollectionTour.Name");
                return Task.CompletedTask;
            });
            var sorted = Text(streets);
            await FilterColumn<Street>(streets, "CollectionTour.Name", "Süd");
            var shown = Text(streets);
            checks.That("AC2", "Straßenliste: Sortieren nach „Sammlungstour“ und der Filter darauf zeigen ohne Fehler bei einer Straße ohne Tour nur die Straßen von Tour Süd",
                sorted.Contains("Lindenstraße", StringComparison.Ordinal) && shown.Contains("Birkenallee", StringComparison.Ordinal) && shown.Contains("Kastanienweg", StringComparison.Ordinal)
                && !shown.Contains("Ahornweg", StringComparison.Ordinal) && !shown.Contains("Lindenstraße", StringComparison.Ordinal) && streets.Errors.Count == 0,
                $"{shown} {streets.ErrorText}");
        }

        // Der Filter auf eine Datumsspalte wie bisher: Erstelldatum enthält die Jahreszahl.
        await using (var streets = await Open<ChristmasTreeManager.Components.Pages.Streets>(services, app, Accounts.Orga, "streets"))
        {
            await streets.WaitFor(() => Text(streets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßenliste der Orga ist geladen");
            var year = await Store.Query(services, db => db.Streets.Where(s => s.Id == Stock.Ahornweg).Select(s => s.CreatedAt.Year).SingleAsync());
            await FilterColumn<Street>(streets, "CreatedAt", year.ToString(CultureInfo.InvariantCulture));
            var shown = Text(streets);
            checks.That("AC2", "Straßenliste: Der Filter auf „Erstelldatum“ zeigt die Straßen weiter ohne Fehler",
                shown.Contains("Ahornweg", StringComparison.Ordinal) && shown.Contains("Lindenstraße", StringComparison.Ordinal) && streets.Errors.Count == 0,
                $"{shown} {streets.ErrorText}");
        }
    }

    private static async Task<Node> OpenExport(UiSession session)
    {
        await session.ClickWithoutWaiting(session.NativeButton("Exportieren"));
        await session.WaitFor(() => session.DialogOpen<CollectionTourExportDialog>()
            && (session.DialogNode<CollectionTourExportDialog>().ById("tour-export-count") is not null || session.DialogNode<CollectionTourExportDialog>().ById("tour-export-denied") is not null), "Der Exportdialog ist geladen");
        return session.DialogNode<CollectionTourExportDialog>();
    }

    public static async Task AC3_PreviewEqualsFile(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        const string mix = "mix@beispiel.de";
        await Grants.Role(app, "Touren lesen", Rights.ClaimValue(Rights.ToursRead, Rights.AllTours));
        await Grants.Role(app, "Touren ausgeben", Rights.ClaimValue(Rights.ToursRead, Rights.AssignedTours), Rights.ClaimValue(Rights.ToursExport, Rights.AssignedTours));
        await Grants.Account(app, mix, ["Touren lesen", "Touren ausgeben"], [Stock.SuedId]);
        using var client = await Grants.ClientOf(app, mix);

        await using var list = await Open<CollectionTours>(services, app, mix, "collection-tours");
        await list.WaitFor(() => TourRows(list).Count > 0, "Die Tourliste ist geladen");
        var listed = TourRows(list);
        var dialog = await OpenExport(list);
        var count = dialog.ById("tour-export-count")!.Text().Trim();
        var preview = Regex.Replace(dialog.ById("tour-export-preview")!.Text(), @"\s+", " ");
        var file = await Get(client, "export/collectiontours/csv");
        var paged = await Get(client, "export/collectiontours/csv?$top=1");
        checks.That("AC3", "Lesen für alle Touren, Datei nur für zugeordnete: Die Liste zeigt alle Touren, Vorschau und Datei nur Tour Süd, auch mit $top=1",
            listed.Count >= 2 && count == "1" && preview.Contains(Stock.SuedName, StringComparison.Ordinal) && !preview.Contains(Stock.NordName, StringComparison.Ordinal)
            && file.Status == HttpStatusCode.OK && file.Body.Contains(Stock.SuedName, StringComparison.Ordinal) && !file.Body.Contains(Stock.NordName, StringComparison.Ordinal)
            && file.Body.Trim().Split('\n').Length == 2 && paged.Body.Contains(Stock.SuedName, StringComparison.Ordinal) && paged.Body.Trim().Split('\n').Length == 2,
            $"Liste [{string.Join(", ", listed)}], Vorschau {count}: {preview}; Datei: {file.Body}; $top=1: {paged.Body}");
        await list.EscapeRadzenDialog();

        // Im Tourdetail erscheint „Exportieren“ nur, wenn ein Ausgaberecht die geöffnete Tour erreicht: bei Tour Süd, nicht bei Tour Nord.
        static bool ExportOffered(UiSession session) => session.Tree().All(n => n.Name == "button" && n.Text().Trim() == "Exportieren").Any();
        await using (var nord = await Open<RegistrationsForCollectionTour>(services, app, mix, $"collection-tours/{Stock.NordId}/registrations"))
        await using (var sued = await Open<RegistrationsForCollectionTour>(services, app, mix, $"collection-tours/{Stock.SuedId}/registrations"))
        {
            await nord.WaitFor(() => nord.Headings().Contains(Stock.NordName), "Tour Nord ist geladen");
            await sued.WaitFor(() => sued.Headings().Contains(Stock.SuedName), "Tour Süd ist geladen");
            checks.That("AC3", "Lesen für alle Touren, Ausgabe nur für zugeordnete: Das Tourdetail von Tour Nord zeigt die Tour ohne „Exportieren“, das von Tour Süd mit",
                !ExportOffered(nord) && ExportOffered(sued) && Text(nord).Contains("Anna Ahorn", StringComparison.Ordinal) && nord.Errors.Count == 0 && sued.Errors.Count == 0,
                $"Nord {ExportOffered(nord)}, Süd {ExportOffered(sued)} {nord.ErrorText} {sued.ErrorText}");
        }

        // Nach dem Entzug des Dateirechts zeigt der neu geöffnete Dialog der offenen Liste die Meldung und keine Tour.
        var mixId = (await Accounts.Find(app, mix))!.Id;
        using var orga = await Grants.ClientOf(app, Accounts.Orga);
        using var revoke = await orga.PatchAsync($"odata/Identity/ApplicationUsers('{mixId}')", Grants.Json(new { Roles = new[] { new { Name = "Touren lesen" } } }));
        dialog = await OpenExport(list);
        var deniedText = dialog.ById("tour-export-denied")?.Text().Trim();
        checks.That("AC3", "Nach dem Entzug von „Sammellisten als Datei ausgeben“ zeigt der neu geöffnete Exportdialog „Kein Zugriff …“ ohne Vorschau, Zeilen oder Tour; die Datei antwortet 403",
            revoke.StatusCode == HttpStatusCode.NoContent && deniedText == Rights.Denied(Rights.Missing(Rights.ToursExport)) && dialog.ById("tour-export-preview") is null
            && !Regex.Replace(dialog.Text(), @"\s+", " ").Contains("Tour ", StringComparison.Ordinal) && (await Get(client, "export/collectiontours/csv")).Status == HttpStatusCode.Forbidden && list.Errors.Count == 0,
            $"{(int)revoke.StatusCode} {deniedText} {list.ErrorText}");
    }

    public static async Task AC3_FileFieldsAndPages(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        using var orga = await Grants.ClientOf(app, Accounts.Orga);
        string Q(string value) => Uri.EscapeDataString(value);
        var given = await Totals(services);

        // Auswahl, Erweiterung, Filter und Sortierung auf Felder, die die Datei nicht enthält: 400 ohne Datei.
        var bad = new List<string>();
        foreach (var path in new[]
        {
            "export/registrations/csv?$select=GibtEsNicht", "export/registrations/excel?$select=Customer,SecurityStamp", "export/streets/csv?$expand=Registrations",
            $"export/registrationpoints/csv?$filter={Q("x => x.GibtEsNicht == \"a\"")}", "export/distributiontours/excel?$select=Streets",
            "export/collectiontours/csv?$select=Donation", $"export/collectiontours/{Stock.NordId}/registrations/csv?$select=Donation",
            $"export/distributiontours/{Stock.WestId}/streets/pdf?$filter={Q("Mail eq 'x'")}", $"export/distributiontours/{Stock.WestId}/streets/pdf?$orderby=Phone",
            $"export/distributiontours/{Stock.WestId}/streets/pdf?$select=CreatedBy",
            "export/distributiontours/pdf?$select=CreatedBy", "export/distributiontours/pdf?$expand=Streets",
            // Felder einer Verknüpfung, die nur so heißen wie eine Spalte der Datei: der Ersteller der Straße, nicht der Abholung.
            $"export/registrations/csv?$expand=Street&$filter={Q("x => x.Street.CreatedBy == \"orga@beispiel.de\"")}",
            $"export/registrations/excel?$filter={Q("it.Street.CreatedBy != null")}", "export/registrations/csv?$orderby=Street.CreatedBy",
            $"export/registrations/csv?$filter={Q("Street/CreatedBy eq 'x'")}", $"export/streets/csv?$filter={Q("x => x.CollectionTour.CreatedBy != null")}"
        })
        {
            var response = await Get(orga, path);
            if (response.Status != HttpStatusCode.BadRequest || response.File) bad.Add($"{path}: {(int)response.Status}");
        }

        // Die Abfragen der Seiten bleiben gültig.
        var good = new List<string>();
        foreach (var path in new[]
        {
            "export/registrations/csv(fileName='Registrations')?$expand=RegistrationPoint,Street",
            $"export/streets/csv?$filter={Q($"x => x.DistributionTourId == \"{Stock.WestId}\"")}&$expand=CollectionTour,DistributionTour&$select=Name,City",
            $"export/registrationpoints/csv?$filter={Q("x => x.Name.Contains(\"a\")")}&$orderby=Name,Id", "export/distributiontours/csv?$filter=true&$select=Name,Staff",
            $"export/streets/csv?$filter={Q("x => x.CollectionTour.Name.Contains(\"Nord\")")}&$orderby=DistributionTour.Name"
        })
        {
            var response = await Get(orga, path);
            if (response.Status != HttpStatusCode.OK || !response.File) good.Add($"{path}: {(int)response.Status}");
        }
        // Der Name der Straße steht in der Spalte „Street“ der Datei: Filter darauf wirken.
        var byStreet = await Get(orga, $"export/registrations/csv?$filter={Q("x => x.Street.Name.Contains(\"Ahorn\")")}");
        checks.That("AC3", "Jede Dateiadresse: $select, $expand, $filter und $orderby auf nicht enthaltene Felder antworten 400 ohne Datei, auch beim PDF einer Zetteltour und für ein gleichnamiges Feld einer Verknüpfung (Street.CreatedBy); die Abfragen der Seiten liefern die Datei",
            bad.Count == 0 && good.Count == 0 && await Totals(services) == given
            && byStreet.Status == HttpStatusCode.OK && byStreet.Body.Contains("Anna, Ahorn", StringComparison.Ordinal) && !byStreet.Body.Contains("Erik, Eiche", StringComparison.Ordinal),
            $"{string.Join(" | ", bad)} || {string.Join(" | ", good)} || Straße: {(int)byStreet.Status}");

        // Die Schreibweise der Pilotanleitung liefert die Datei: Filter als Ausdruck mit Parameter, Sortierung als Pfad mit
        // Punkt. Die OData-Schreibweise mit Schrägstrich werten die Dateiadressen nicht aus: 400 ohne Datei statt eines Fehlers.
        var documented = new List<string>();
        foreach (var (path, expect) in new[]
        {
            ($"export/registrations/csv?$filter={Q("x => x.Street.Name == \"Ahornweg\"")}", "Anna, Ahorn"),
            ($"export/registrations/excel?$orderby=RegistrationPoint.Name", ""),
            ($"export/registrations/csv?$filter={Q($"x => x.RegistrationPoint.Name == \"{Stock.PointName}\"")}&$orderby=Street.Name", "Anna, Ahorn"),
            ($"export/streets/csv?$filter={Q($"x => x.CollectionTour.Name == \"{Stock.NordName}\"")}", "Eichenstraße"),
            ($"export/streets/excel?$filter={Q($"x => x.DistributionTour.Name == \"{Stock.WestName}\"")}&$orderby=CollectionTour.Name", "")
        })
        {
            var response = await Get(orga, path);
            if (response.Status != HttpStatusCode.OK || !response.File || !response.Body.Contains(expect, StringComparison.Ordinal)) documented.Add($"{path}: {(int)response.Status}");
        }
        foreach (var path in new[]
        {
            $"export/registrations/csv?$filter={Q("Street/Name eq 'Ahornweg'")}", "export/registrations/excel?$orderby=RegistrationPoint/Name",
            $"export/streets/csv?$filter={Q($"CollectionTour/Name eq '{Stock.NordName}'")}", "export/streets/csv?$orderby=DistributionTour/Name"
        })
        {
            var response = await Get(orga, path);
            if (response.Status != HttpStatusCode.BadRequest || response.File) documented.Add($"{path}: {(int)response.Status}");
        }
        checks.That("AC3", "Filter und Sortierung über Straße, Annahmestelle und Touren in der Schreibweise der Pilotanleitung (x => x.Street.Name == …, $orderby=RegistrationPoint.Name, CollectionTour.Name, DistributionTour.Name) liefern die Datei; die OData-Schreibweise mit Schrägstrich antwortet 400 ohne Datei",
            documented.Count == 0, string.Join(" | ", documented));

        // Zettelverteilung nur lesen: keine Schreibaktionen und keine Straßendateien.
        await Grants.Role(app, "Zettel lesen", Rights.FlyersRead);
        const string zettel = "zettel@beispiel.de";
        await Grants.Account(app, zettel, ["Zettel lesen"]);
        static bool HasLink(UiSession session, string prefix) => session.Tree().All(n => n.Name == "a")
            .Any(n => n.Attr("href")?.StartsWith(prefix, StringComparison.Ordinal) == true);
        static async Task<string[]> Formats(UiSession session)
        {
            await session.ClickWithoutWaiting(session.Tree().ById("tour-export")!);
            await session.WaitFor(() => session.DialogOpen<DistributionTourExportDialog>(), "Exportdialog geöffnet");
            return session.Tree().ById("tour-export-format")!.All(n => n.Name == "option").Select(n => n.Text().Trim()).ToArray();
        }
        await using (var tours = await Open<DistributionTours>(services, app, zettel, "distribution-tours"))
        await using (var streets = await Open<StreetsForDistributionTour>(services, app, zettel, $"distribution-tours/{Stock.WestId}/streets"))
        {
            await tours.WaitFor(() => Text(tours).Contains(Stock.WestName, StringComparison.Ordinal), "Die Zetteltouren sind geladen");
            await streets.WaitFor(() => Text(streets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
            await using var orgaTours = await Open<DistributionTours>(services, app, Accounts.Orga, "distribution-tours");
            await orgaTours.WaitFor(() => Text(orgaTours).Contains(Stock.WestName, StringComparison.Ordinal), "Die Zetteltouren der Orga sind geladen");
            await using var orgaStreets = await Open<StreetsForDistributionTour>(services, app, Accounts.Orga, $"distribution-tours/{Stock.WestId}/streets");
            await orgaStreets.WaitFor(() => Text(orgaStreets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Orga sind geladen");
            var formats = await Formats(streets);
            var orgaFormats = await Formats(orgaStreets);
            checks.That("AC3", "Nur Zettelrecht zeigt PDF ohne Pflege, die Orga hat alle Formate und Bearbeitungslinks",
                !HasLink(tours, "distribution-tour/") && !HasLink(streets, "street/edit/") && !HasLink(streets, "distribution-tour/edit/")
                && formats.SequenceEqual(["PDF zum Ausdrucken"]) && orgaFormats.SequenceEqual(["PDF zum Ausdrucken", "CSV", "Excel"])
                && HasLink(orgaTours, "distribution-tour/add") && HasLink(orgaTours, "distribution-tour/edit/") && HasLink(orgaStreets, "street/edit/")
                && tours.Errors.Count == 0 && streets.Errors.Count == 0,
                $"{string.Join(", ", formats)} / {string.Join(", ", orgaFormats)} {tours.ErrorText} {streets.ErrorText}");
        }

        // Start: Das Geldrecht allein liefert nur Tag, Betrag und Bäume; das Leserecht zeigt zuletzt Erfasstes.
        await Grants.Role(app, "Nur Geld", Rights.Money);
        const string geld = "geld@beispiel.de";
        await Grants.Account(app, geld, ["Nur Geld"]);
        await using (var moneyStart = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, geld, ""))
        await using (var readStart = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, Accounts.Annahme, ""))
        {
            await moneyStart.WaitFor(() => moneyStart.Tree().All(n => n.Name == "h2").Any(), "Start mit Geldrecht ist geladen");
            await readStart.WaitFor(() => readStart.Tree().All(n => n.Name == "h2").Any(), "Start mit Leserecht ist geladen");
            var recent = readStart.Tree().ById("recent-pickups");
            var names = recent?.All(n => n.HasClass("ctm-recent-pickup")).Select(n => n.All(c => c.Name == "td").First().Text().Trim()).Order(StringComparer.Ordinal).ToList() ?? [];
            checks.That("AC3", "Start: Mit dem Leserecht steht „Zuletzt erfasst“ mit den zuletzt erfassten Abholungen samt Adresse, Bäumen und Tour; mit dem Geldrecht allein Einnahmen und Spenden ohne Abholung",
                names.SequenceEqual(["Anna Ahorn", "Erik Eiche", "Karl Test", "Mia Platzhalter"]) && Text(readStart).Contains("Zuletzt erfasst", StringComparison.Ordinal)
                && Regex.Replace(recent!.Text(), @"\s+", " ").Contains("Ahornweg 3", StringComparison.Ordinal) && Regex.Replace(recent.Text(), @"\s+", " ").Contains(Stock.NordName, StringComparison.Ordinal)
                && moneyStart.Tree().ById("share-stand") == null && readStart.Tree().ById("share-stand") == null
                && Text(moneyStart).Contains("Einnahmen", StringComparison.Ordinal) && !Text(moneyStart).Contains("Zuletzt erfasst", StringComparison.Ordinal)
                && !Text(moneyStart).Contains("Anna Ahorn", StringComparison.Ordinal) && moneyStart.Errors.Count == 0 && readStart.Errors.Count == 0,
                $"[{string.Join(", ", names)}] {moneyStart.ErrorText} {readStart.ErrorText}");
        }

        const string reader = "startleser@beispiel.de";
        await Grants.Role(app, "Start nur lesen", Rights.PickupsRead);
        await Grants.Account(app, reader, ["Start nur lesen"]);
        await using (var readOnly = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, reader, ""))
        await using (var orgaStart = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, Accounts.Orga, ""))
        {
            await readOnly.WaitFor(() => readOnly.Tree().ById("recent-pickups") != null, "Start mit reinem Leserecht");
            await orgaStart.WaitFor(() => orgaStart.Tree().ById("recent-pickups") != null, "Start mit Bearbeitungsrecht");
            var readTable = readOnly.Tree().ById("recent-pickups")!;
            var anna = orgaStart.Tree().ById("recent-pickups")!.All(n => n.HasClass("ctm-recent-pickup"))
                .Single(n => n.Text().Contains("Anna Ahorn", StringComparison.Ordinal));
            var id = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Anna Ahorn").Select(r => r.Id).SingleAsync());
            checks.That("AC3", "Zuletzt erfasst zeigt die Annahmestelle auch ohne Bearbeitungsrecht und verlinkt nur erlaubte Ziele",
                readTable.All(n => n.Attr("data-label") == "Annahmestelle" && n.Text().Trim() == Stock.PointName).Count() == 4
                && !readTable.All(n => n.Name == "a").Any()
                && anna.All(n => n.Attr("data-label") == "Annahmestelle" && n.Text().Trim() == Stock.PointName).Any()
                && anna.All(n => n.Name == "a" && n.Attr("href") == $"registration/edit/{id}?von=start" && n.Text().Trim() == "Anna Ahorn").Any()
                && anna.All(n => n.Attr("href") == $"collection-tours/{Stock.NordId}/registrations").Any()
                && readOnly.Errors.Count == 0 && orgaStart.Errors.Count == 0,
                $"{readTable.Text()} {anna.Text()} {readOnly.ErrorText} {orgaStart.ErrorText}");
            await orgaStart.Click(orgaStart.Tree().ById("share-stand")!);
            var image = orgaStart.Tree().All(n => n.Name == "ctm-share-stand").Single();
            checks.That("AC3", "Stand teilen braucht beide Leserechte und zeigt nur die Summen der laufenden Aktion",
                readOnly.Tree().ById("share-stand") == null
                && image.Attr("data-year") == "2027" && image.Attr("data-pickups") == "4" && image.Attr("data-trees") == "6"
                && image.Attr("data-revenue")?.StartsWith("58,00", StringComparison.Ordinal) == true
                && image.Attr("data-donations")?.StartsWith("40,00", StringComparison.Ordinal) == true
                && image.All(n => n.Name == "a").Single().Attr("download")?.EndsWith(".png", StringComparison.Ordinal) == true
                && !image.Text().Contains("Anna Ahorn", StringComparison.Ordinal) && orgaStart.Errors.Count == 0,
                orgaStart.ErrorText);
        }

        // Der Fachdienst selbst fasst mit dem Geldrecht allein je Tag zusammen: Eine zweite Abholung am 5. Dezember
        // erscheint nicht als eigener Eintrag, sondern nur in der Tagessumme.
        await Stock.AddPickup(services, "Zoe Zeder", Stock.Eichenstrasse, 14, "", 5, 3, 25, phone: "0151 0000099");
        var money = await AsAccount(services, geld, service => service.GetPickupOverview());
        var days = money.Days.Select(r => $"{r.Date:dd.MM.}: {r.Revenue} Euro, {r.Trees} Bäume").ToList();
        checks.That("AC3", "Start liefert mit dem Geldrecht allein ausschließlich Tageswerte ohne Abholungen oder Annahmestellen",
            days.SequenceEqual(["05.12.: 45 Euro, 5 Bäume", "06.12.: 10 Euro, 1 Bäume", "07.12.: 18 Euro, 2 Bäume", "08.12.: 10 Euro, 1 Bäume"])
            && money is { ShowMoney: true, ShowPickups: false, Recent.Count: 0, Points.Count: 0, Revenue: 83, Donations: 56 }
            && money.Days.All(r => r.Pickups is null && r.Date == r.Date.Date),
            string.Join(" | ", days));
    }

    // ---- AC2, AC3: offene Zetteltouren und die Straßen einer Zetteltour ----

    /// <summary>Setzt in der offenen Radzen-Tabelle der Seite den Filter einer Spalte und lädt sie neu, wie es der Filter der Spaltenüberschrift tut.</summary>
    private static Task FilterColumn<TItem>(UiSession session, string property, string value) where TItem : notnull => session.Run(async () =>
    {
        var grid = (RadzenDataGrid<TItem>)session.Tree().All(n => n.Component is RadzenDataGrid<TItem>).Single().Component!;
        var column = grid.ColumnsCollection.Single(c => c.Property == property);
        column.SetFilterOperator(FilterOperator.Contains);
        await column.SetFilterValueAsync(value);
        await grid.Reload();
    });

    public static async Task AC2_OpenFlyerTables(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Store.Query(services, async db =>
        {
            db.DistributionTours.Add(new DistributionTourEntity { Id = Stock.OstId, Name = Stock.OstName });
            return await db.SaveChangesAsync();
        });
        const string zettel = "zettel@beispiel.de";
        await Grants.Role(app, "Zettel lesen", Rights.FlyersRead);
        await Grants.Account(app, zettel, ["Zettel lesen"]);

        // Ein Konto mit Zettelrecht, das außerdem Abholungen erfasst: Das Zetteltourdetail zeigt nur die Straßen der Zetteltour mit Zettelzahl.
        const string erfassung = "zettel-erfassung@beispiel.de";
        await Grants.Role(app, "Zettel und Erfassung", Rights.FlyersRead, Rights.PickupsCreate);
        await Grants.Account(app, erfassung, ["Zettel und Erfassung"]);
        var others = await Store.Query(services, db => db.Streets.Where(street => street.DistributionTourId != Stock.WestId).Select(street => street.Name).ToListAsync());
        await using (var detail = await Open<StreetsForDistributionTour>(services, app, erfassung, $"distribution-tours/{Stock.WestId}/streets"))
        {
            await detail.WaitFor(() => Text(detail).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
            var cells = detail.Tree().All(n => n.Name == "td").Select(n => n.Text().Trim()).ToList();
            checks.That("AC3", "Zettelrecht und „Abholungen erfassen“ ohne Straßenrecht: Das Detail von Zettel West zeigt nur den Ahornweg mit 40 Zetteln, keine Straße einer anderen Tour",
                others.Count >= 4 && cells.Contains("Ahornweg") && cells.Contains("40") && others.All(name => !cells.Contains(name)) && detail.Errors.Count == 0,
                $"[{string.Join(", ", cells.Where(c => c.Length > 0))}] {detail.ErrorText}");
        }

        await using var tours = await Open<DistributionTours>(services, app, zettel, "distribution-tours");
        await using var streets = await Open<StreetsForDistributionTour>(services, app, zettel, $"distribution-tours/{Stock.WestId}/streets");
        await tours.WaitFor(() => Text(tours).Contains(Stock.OstName, StringComparison.Ordinal), "Die Zetteltouren sind geladen");
        await streets.WaitFor(() => Text(streets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
        // Entzug: Die Rolle verliert „Zettelverteilung lesen und ausgeben“; beide Seiten bleiben offen.
        await Accounts.Identity(app, async (_, roles) =>
        {
            var role = (await roles.FindByNameAsync("Zettel lesen"))!;
            return (await roles.RemoveClaimAsync(role, new Claim(Rights.ClaimType, Rights.FlyersRead))).Succeeded;
        });
        await tours.Click(tours.Tree().ById("tour-export")!);
        await streets.Click(streets.Tree().ById("tour-export")!);
        var expected = Rights.Denied(Rights.Missing(Rights.FlyersRead));
        checks.That("AC2", "Nach Rechteentzug verweigern Liste und Detail den Export und entfernen die Daten",
            !tours.DialogOpen<DistributionTourExportDialog>() && !streets.DialogOpen<DistributionTourExportDialog>()
            && DeniedText(tours) == expected && DeniedText(streets) == expected
            && !Text(tours).Contains(Stock.WestName, StringComparison.Ordinal) && !Text(streets).Contains("Ahornweg", StringComparison.Ordinal)
            && tours.Errors.Count == 0 && streets.Errors.Count == 0,
            $"{DeniedText(tours)} / {DeniedText(streets)} {tours.ErrorText} {streets.ErrorText}");
    }

    // ---- AC2: Formatwechsel im offenen Exportdialog einer Zetteltour nach Entzug des Straßenrechts (F41) ----

    private const string FlyerStreetEditor = "strassenpflege-marker@beispiel.de";

    private static string Plain(Node node) => Regex.Replace(node.Text(), @"\s+", " ").Trim();

    private static Node Link(Node scope, string label) => scope.All(node => node.Name == "a" && Plain(node) == label).Single();

    private static string Shown(IEnumerable<string?> values) => $"[{string.Join(", ", values)}]";

    /// <summary>
    /// Mit Zettel- und Straßenrecht öffnet das Konto die PDF-Vorschau von Zettel West. Mit Straßenrecht zeigt CSV die Zeilen
    /// der Straßendatei samt Bearbeiter. Nach gespeichertem Entzug von „Straßen lesen und ausgeben“ zeigt der Wechsel auf
    /// CSV oder Excel im offen gebliebenen Dialog nur die Zugriffsmeldung, ohne Vorschau, Bearbeiter und Link; auch der
    /// Zwischenrender während der Prüfung zeigt keine Tabelle. Die Datei mit dem bisherigen Cookie antwortet 403.
    /// </summary>
    public static async Task AC2_OpenFlyerExportFormatChange(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Store.Query(services, async db =>
        {
            var ahornweg = await db.Streets.SingleAsync(street => street.Id == Stock.Ahornweg);
            (ahornweg.CreatedBy, ahornweg.UpdatedBy) = (FlyerStreetEditor, FlyerStreetEditor);
            return await db.SaveChangesAsync();
        });
        const string role = "Zettel und Straßen";
        const string account = "zettel-strassen@beispiel.de";
        await Grants.Role(app, role, Rights.FlyersRead, Rights.StreetsRead);
        await Grants.Account(app, account, [role]);
        Task<bool> StreetsRight(bool granted) => Accounts.Identity(app, async (_, roles) =>
        {
            var stored = (await roles.FindByNameAsync(role))!;
            var claim = new Claim(Rights.ClaimType, Rights.StreetsRead);
            return (granted ? await roles.AddClaimAsync(stored, claim) : await roles.RemoveClaimAsync(stored, claim)).Succeeded;
        });
        static bool HasDownload(Node dialog) => dialog.All(n => n.Name == "a").Any(n => Plain(n) == "Datei herunterladen");

        // Vorher: Mit Straßenrecht zeigt CSV die Zeilen der Straßendatei samt Bearbeiter und den Link auf die Straßendatei.
        await using (var granted = await Open<StreetsForDistributionTour>(services, app, account, $"distribution-tours/{Stock.WestId}/streets"))
        {
            await granted.WaitFor(() => Text(granted).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
            await granted.ClickWithoutWaiting(granted.Tree().ById("tour-export")!);
            await granted.WaitFor(() => granted.DialogOpen<DistributionTourExportDialog>() && granted.Tree().ById("tour-export-format") is not null, "Die PDF-Vorschau ist offen");
            var pdf = Plain(granted.DialogNode<DistributionTourExportDialog>());
            await granted.Choose("TourExportFormat", "CSV");
            var dialog = granted.DialogNode<DistributionTourExportDialog>();
            var href = granted.PathOf(Link(dialog, "Datei herunterladen")) ?? string.Empty;
            checks.That("AC2", "Zetteltour-Export mit Zettel- und Straßenrecht: PDF-Vorschau ohne Bearbeiter, CSV zeigt die Straßendatei samt Bearbeiter und verlinkt sie",
                !pdf.Contains(FlyerStreetEditor, StringComparison.Ordinal) && pdf.Contains("Ahornweg", StringComparison.Ordinal)
                && Plain(dialog.ById("tour-export-preview")!).Contains(FlyerStreetEditor, StringComparison.Ordinal) && Plain(dialog.ById("tour-export-count")!) == "1"
                && href.StartsWith("/export/streets/csv", StringComparison.Ordinal) && granted.Errors.Count == 0,
                $"{href} {granted.ErrorText}");
        }

        var expected = Rights.Denied(Rights.Missing(Rights.StreetsRead));
        foreach (var (format, path) in new[] { ("CSV", "export/streets/csv"), ("Excel", "export/streets/excel") })
        {
            if (format != "CSV") await StreetsRight(true);
            await using var session = await Open<StreetsForDistributionTour>(services, app, account, $"distribution-tours/{Stock.WestId}/streets");
            using var client = await Grants.ClientOf(app, account);
            await session.WaitFor(() => Text(session).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
            await session.ClickWithoutWaiting(session.Tree().ById("tour-export")!);
            await session.WaitFor(() => session.DialogOpen<DistributionTourExportDialog>() && session.Tree().ById("tour-export-format") is not null, "Die PDF-Vorschau ist offen");
            var offered = session.Tree().ById("tour-export-format")!.All(n => n.Name == "option").Select(n => n.Text().Trim()).ToArray();

            // Entzug, während der Dialog offen bleibt; der Wechsel wartet in der Prüfung auf die Datenbank.
            await StreetsRight(false);
            var (reached, release) = QueryPause.Instance.Arm();
            string during;
            bool held, tableDuring;
            try
            {
                var choosing = session.Choose("TourExportFormat", format);
                held = await Task.WhenAny(reached, Task.Delay(TimeSpan.FromSeconds(30))) == reached;
                var open = session.DialogNode<DistributionTourExportDialog>();
                during = Plain(open);
                tableDuring = open.All(n => n.Name == "table").Any();
                release();
                await choosing;
            }
            finally
            {
                release();
                QueryPause.Instance.Disarm();
            }

            var after = session.DialogNode<DistributionTourExportDialog>();
            var denied = after.ById("tour-export-denied")?.All(n => n.Name == "p").Select(n => n.Text().Trim()).SingleOrDefault();
            var file = await Get(client, $"{path}?$filter={Uri.EscapeDataString($"x => x.DistributionTourId == \"{Stock.WestId}\"")}&$orderby=Name,Id");
            checks.That("AC2", $"Offener Zetteltour-Export: Nach Entzug des Straßenrechts zeigt der Wechsel von PDF auf {format} nur „Kein Zugriff …“, ohne Vorschau, Bearbeiter und Link; der Zwischenrender zeigt keine Tabelle; {path} mit dem bisherigen Cookie 403 ohne Datei",
                offered.SequenceEqual(["PDF zum Ausdrucken", "CSV", "Excel"]) && held && !tableDuring && !during.Contains(FlyerStreetEditor, StringComparison.Ordinal)
                && denied == expected && after.ById("tour-export-preview") is null && after.ById("tour-export-count") is null && !HasDownload(after)
                && !Plain(after).Contains(FlyerStreetEditor, StringComparison.Ordinal) && !Plain(after).Contains("Ahornweg", StringComparison.Ordinal)
                && file.Status == HttpStatusCode.Forbidden && !file.File && session.Errors.Count == 0,
                $"Formate [{string.Join(", ", offered)}]; angehalten {held}; Tabelle während {tableDuring}; Meldung {denied}; Datei {(int)file.Status}/{file.File}; {session.ErrorText}");
        }

        // Ohne Straßenrecht bleibt der Wechsel zurück auf PDF im neu geöffneten Dialog möglich, mit PDF als einzigem Format.
        await using (var pdfOnly = await Open<StreetsForDistributionTour>(services, app, account, $"distribution-tours/{Stock.WestId}/streets"))
        {
            await pdfOnly.WaitFor(() => Text(pdfOnly).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
            await pdfOnly.ClickWithoutWaiting(pdfOnly.Tree().ById("tour-export")!);
            await pdfOnly.WaitFor(() => pdfOnly.DialogOpen<DistributionTourExportDialog>() && pdfOnly.Tree().ById("tour-export-format") is not null, "Die PDF-Vorschau ist offen");
            var dialog = pdfOnly.DialogNode<DistributionTourExportDialog>();
            var formats = dialog.ById("tour-export-format")!.All(n => n.Name == "option").Select(n => n.Text().Trim()).ToArray();
            checks.That("AC2", "Ohne Straßenrecht bietet der neu geöffnete Zetteltour-Export nur PDF, mit Ahornweg und Link auf den Ausdruck",
                formats.SequenceEqual(["PDF zum Ausdrucken"]) && Plain(dialog.ById("tour-export-preview")!).Contains("Ahornweg", StringComparison.Ordinal)
                && pdfOnly.PathOf(Link(dialog, "Datei herunterladen")) == $"/export/distributiontours/{Stock.WestId}/streets/pdf" && pdfOnly.Errors.Count == 0,
                $"[{string.Join(", ", formats)}] {pdfOnly.ErrorText}");
        }
        await using var flyerList = await Open<DistributionTours>(services, app, account, "distribution-tours");
        await flyerList.WaitFor(() => Text(flyerList).Contains(Stock.WestName, StringComparison.Ordinal), "Die Zetteltouren sind geladen");
        await flyerList.ClickWithoutWaiting(flyerList.NativeButton("Exportieren"));
        await flyerList.WaitFor(() => flyerList.DialogOpen<DistributionTourExportDialog>() && flyerList.Tree().ById("tour-export-preview") is not null,
            "Die Sammelvorschau ist offen");
        var listDialog = flyerList.DialogNode<DistributionTourExportDialog>();
        using var flyerClient = await Grants.ClientOf(app, account);
        var listFile = await Get(flyerClient, "export/distributiontours/pdf");
        checks.That("AC2", "Sammeldruck mit Zettelrecht allein: Vorschau und Datei sind verfügbar, die Anzahl nicht zugeordneter Straßen fehlt",
            listDialog.ById("tour-export-preview") is not null && listDialog.ById("tour-export-unassigned-streets") is null
            && flyerList.PathOf(Link(listDialog, "Datei herunterladen")) == "/export/distributiontours/pdf"
            && listFile.Status == HttpStatusCode.OK && listFile.File && flyerList.Errors.Count == 0,
            $"{(int)listFile.Status}: {Plain(listDialog)} {flyerList.ErrorText}");

        await flyerList.Choose("TourExportFormat", "CSV");
        var removed = await Accounts.Identity(app, async (_, roles) =>
        {
            var stored = (await roles.FindByNameAsync(role))!;
            return (await roles.RemoveClaimAsync(stored, new Claim(Rights.ClaimType, Rights.FlyersRead))).Succeeded;
        });
        await flyerList.Choose("TourExportFormat", "PDF");
        var afterRemoval = flyerList.DialogNode<DistributionTourExportDialog>();
        var deniedFile = await Get(flyerClient, "export/distributiontours/pdf");
        checks.That("AC2", "Nach Entzug des Zettelrechts vor dem Rückwechsel auf PDF bleiben nur die Zugriffsmeldung und Schließen",
            removed && Plain(afterRemoval.ById("tour-export-denied")!) == Rights.Denied(Rights.Missing(Rights.FlyersRead))
            && afterRemoval.ById("tour-export-preview") is null && !HasDownload(afterRemoval)
            && deniedFile.Status == HttpStatusCode.Forbidden && !deniedFile.File && flyerList.Errors.Count == 0, Plain(afterRemoval));
    }

    // ---- AC3: Felder der Zettelverteilung im Fachdienst (F42) ----

    /// <summary>
    /// Der Ahornweg gehört zu Zettel West und zu Tour Nord mit Fahrzeug, Fahrer, Teamleitung und Team. Mit
    /// „Zettelverteilung lesen und ausgeben“ allein liefern Tourdetail, Ausdruck und die Straßen des Fachdienstes nur
    /// die Felder der Zettelverteilung: keine Sammeltour samt Besetzung, keine Position und keine Bearbeiter. Mit dem
    /// Straßenrecht bleibt die Straßenliste samt Sammeltour wie bisher.
    /// </summary>
    public static async Task AC3_FlyerServiceFields(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        string[] markers = ["Pritsche 1", "Paul Fahrer", "Anna Leitung", "Ben Helfer", Stock.NordName, Stock.NordId, FlyerStreetEditor];
        await Store.Query(services, async db =>
        {
            var nord = await db.CollectionTours.SingleAsync(tour => tour.Id == Stock.NordId);
            (nord.Driver, nord.TeamLeader, nord.Staff) = ("Paul Fahrer", "Anna Leitung", "Ben Helfer");
            var ahornweg = await db.Streets.SingleAsync(street => street.Id == Stock.Ahornweg);
            (ahornweg.CreatedBy, ahornweg.UpdatedBy) = (FlyerStreetEditor, FlyerStreetEditor);
            return await db.SaveChangesAsync();
        });
        const string reader = "strassen-leser@beispiel.de", south = "sued-pflege@beispiel.de";
        await Grants.Role(app, "Nur Straßen", Rights.StreetsRead);
        await Grants.Account(app, reader, ["Nur Straßen"]);
        await Grants.Role(app, "Straßenpflege", Rights.StreetsRead, Rights.StreetsMaintain, Rights.PickupsRead);
        await Grants.Account(app, south, ["Straßenpflege", "Tourteam"], [Stock.SuedId]);
        foreach (var email in new[] { Accounts.Annahme, south })
        {
            var overview = await AsAccount(services, email, service => service.GetPickupOverview());
            var reference = overview.Recent.Single(r => r.Customer == "Anna Ahorn");
            checks.That("AC3", $"Abholung für {email} hat nur den Tourverweis und keine Geldkennzahlen",
                reference.TourId == Stock.NordId && reference.TourName == Stock.NordName
                && overview.ShowPickups && !overview.ShowMoney && overview.Days.All(day => day.Revenue is null)
                && overview.Points.Sum(point => point.Trees) == overview.Trees, reference.TourName);
        }
        static bool ReferenceOnly(Street? street) => street?.CollectionTour is { Vehicle: "", Driver: "", TeamLeader: "", Staff: "" } tour
            && tour.Id == Stock.NordId && tour.Name == Stock.NordName && street.CollectionTourOrderNumber == 1
            && street.DistributionTour?.Name == Stock.WestName && street.DistributionTourFormCount == 40;
        foreach (var email in new[] { reader, south })
        {
            var row = await AsAccount(services, email, async service =>
                (await service.GetStreets(new Radzen.Query { Expand = "CollectionTour,DistributionTour" })).Single(street => street.Id == Stock.Ahornweg));
            checks.That("AC3", $"Straßenliste für {email} enthält nur den Verweis auf Nord", ReferenceOnly(row), row.Name);
        }
        var streetDetail = await AsAccount(services, south, service => service.GetStreetById(Stock.Ahornweg));
        var north = await AsAccount(services, Accounts.Orga, service => service.GetCollectionTourDetail(Stock.NordId));
        checks.That("AC3", "Straßenpflege liefert den Verweis, das berechtigte Tourdetail den vollständigen Kopf",
            ReferenceOnly(streetDetail) && north?.Tour is { Vehicle: "Pritsche 1", Driver: "Paul Fahrer", TeamLeader: "Anna Leitung", Staff: "Ben Helfer" }
            && await Refusal(() => AsAccount(services, reader, service => service.GetStreetById(Stock.Ahornweg))) is not null
            && await Refusal(() => AsAccount(services, south, service => service.GetCollectionTourDetail(Stock.NordId))) is not null, streetDetail?.Name);

        const string pickupReader = "liste@beispiel.de";
        var roleId = await Grants.Role(app, "Nur Abholungen", Rights.PickupsRead);
        await Grants.Account(app, pickupReader, ["Nur Abholungen"]);
        await using (var page = await Open<Registrations>(services, app, pickupReader, "registrations"))
        {
            foreach (var term in new[] { "0151 0000001", "anna@beispiel.de", "20,00", "Ahorn 20,00" })
            {
                await Search(page, term);
                var count = page.Tree().ById("result-count")?.Text().Trim();
                checks.That("AC3", $"Suche nach {term} zeigt genau Anna mit Telefon, E-Mail und Betrag",
                    ListNames(page).SequenceEqual(["Anna Ahorn"]) && count == "1 von 4 Abholungen"
                    && Text(page).Contains("0151 0000001") && Text(page).Contains("anna@beispiel.de") && Text(page).Contains("20,00"), count);
            }
            await Search(page, Stock.Ahornweg);
            checks.That("AC3", "Die interne Straßen-ID ist kein Suchfeld", ListNames(page).Count == 0
                && page.Tree().ById("result-count")?.Text().Trim() == "0 von 4 Abholungen", Text(page));
            await Search(page, "Ahorn");
            await Accounts.Identity(app, async (_, roles) => (await roles.RemoveClaimAsync((await roles.FindByIdAsync(roleId))!,
                new Claim(Rights.ClaimType, Rights.PickupsRead))).Succeeded);
            await Search(page, "Ahorn");
            checks.That("AC3", "Nach Entzug verschwinden Zeilen, Kontakte, Filter und Trefferzahl bei der nächsten Suche",
                DeniedText(page) == Rights.Denied(Rights.Missing(Rights.PickupsRead)) && ListNames(page).Count == 0
                && page.Tree().ById("f-q") is null && page.Tree().ById("f-stelle") is null && page.Tree().ById("f-tour") is null
                && !Text(page).Contains(Stock.NordName) && !Text(page).Contains(Stock.SuedName)
                && page.Tree().ById("result-count") is null && page.Tree().ById("result-tree-count") is null && !Text(page).Contains("0151 0000001")
                && !Text(page).Contains("anna@beispiel.de") && page.Errors.Count == 0, Text(page));
        }

        const string zettel = "zettel@beispiel.de";
        await Grants.Role(app, "Zettel lesen", Rights.FlyersRead);
        await Grants.Account(app, zettel, ["Zettel lesen"]);

        var flyerQuery = new Radzen.Query { Filter = $"x => x.DistributionTourId == \"{Stock.WestId}\"", OrderBy = "Name,Id", Expand = "CollectionTour,DistributionTour" };
        var (detail, export, streets) = await AsAccount(services, zettel, async service =>
            (await service.GetDistributionTourDetail(Stock.WestId), await service.GetDistributionTourExport(Stock.WestId), (await service.GetStreets(flyerQuery)).ToList()));
        static bool FlyerOnly(Street street) => street.CollectionTour is null && street.CollectionTourId is null && street.CollectionTourOrderNumber == 0
            && street.DistributionTour is null && street.CreatedBy is null && street.UpdatedBy is null && street.CreatedAt is null && street.UpdatedAt is null;
        static string Shape(Street street) => $"{street.Id}|{street.Name}|{street.City}|{street.District}|{street.LowestHouseNumber}|{street.DistributionTourId}|{street.DistributionTourFormCount}";
        var expected = $"{Stock.Ahornweg}|Ahornweg|{Stock.City}|Nord|3|{Stock.WestId}|40";
        var serialized = System.Text.Json.JsonSerializer.Serialize(new object?[] { detail, export, streets });
        var leaked = markers.Where(marker => serialized.Contains(marker, StringComparison.Ordinal)).ToList();
        checks.That("AC3", "Nur Zettelrecht: GetDistributionTourDetail, GetDistributionTourExport und GetStreets mit Tourfilter liefern den Ahornweg nur mit Name, Ort, Ortsteil, Hausnummern, Zetteltour und 40 Zetteln, ohne Sammeltour Nord samt Fahrzeug, Fahrer, Teamleitung und Team, ohne Position und Bearbeiter",
            detail is not null && export is not null && detail.Tour.Name == Stock.WestName && export.Name == Stock.WestName
            && detail.Streets.Select(Shape).SequenceEqual([expected]) && export.Streets.Select(Shape).SequenceEqual([expected]) && streets.Select(Shape).SequenceEqual([expected])
            && detail.Streets.Concat(export.Streets).Concat(streets).All(FlyerOnly) && leaked.Count == 0,
            $"durchgereicht: {Shown(leaked)}; {Shown(detail?.Streets.Select(Shape) ?? [])}");

        var full = await AsAccount(services, Accounts.Orga, async service => (await service.GetStreets(flyerQuery)).ToList());
        checks.That("AC3", "Mit Straßenrecht liefert GetStreets mit demselben Tourfilter weiter den Ahornweg samt Sammeltour Nord, Position und Bearbeiter",
            full.Count == 1 && full[0].CollectionTour?.Name == Stock.NordName && full[0].CollectionTourOrderNumber == 1 && full[0].CreatedBy == FlyerStreetEditor
            && full[0].DistributionTour?.Name == Stock.WestName, Shown(full.Select(Shape)));
    }

    // ---- AC6: jede Zelle der Startbelegung je Konto über Fachdienst und Adressen ----

    public static async Task SeasonClose(IServiceProvider services, Checks checks)
    {
        var date = new DateTime(2023, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        await Store.Query(services, async db =>
        {
            var r = await db.Registrations.SingleAsync(r => r.Customer == "Anna Ahorn");
            r.RegistrationDate = date;
            r.PickupLatitude = 48;
            r.CrewNote = "privater Hinweis";
            r.Assignment = new() { RegistrationId = r.Id, TourId = Stock.NordId };
            db.DispatchEntries.Add(new() { Year = 2024, TourId = Stock.NordId, AtUtc = date, Kind = DispatchKind.Message, Text = "Testmeldung" });
            r.CollectionStatus = CollectionStatus.Collected;
            var january = await db.Registrations.SingleAsync(r => r.Customer == "Erik Eiche");
            january.RegistrationDate = date.AddMonths(1);
            january.CollectionStatus = CollectionStatus.Missing;
            db.PayPalInquiries.AddRange(
                new PayPalInquiry { PaymentKey = "Test:Offen", StartedUtc = DateTime.UtcNow, Year = 2024 },
                new PayPalInquiry { PaymentKey = "Test:Später", StartedUtc = DateTime.UtcNow, Year = 2025 });
            db.PayPalImports.AddRange(
                new PayPalImportEntity { PaymentKey = "Test:DEZ", RegistrationId = r.Id, PaidAt = date, ImportedAt = date },
                new PayPalImportEntity { PaymentKey = "Test:Extra", RegistrationId = r.Id, PaidAt = date, ImportedAt = date, ExtraDonationCents = 525 },
                new PayPalImportEntity { PaymentKey = "Test:Weg", ImportedAt = date, ExtraDonationCents = 125 },
                new PayPalImportEntity { PaymentKey = "Test:Sommer", ImportedAt = new DateTime(2024, 6, 30, 22, 0, 0, DateTimeKind.Utc) });
            return await db.SaveChangesAsync();
        });
        static async Task<bool> Refused(Func<Task> work)
        {
            try { await work(); return false; }
            catch (Exception ex) when (ex is AccessDeniedException or SeasonException) { return true; }
        }
        async Task<SeasonReportService> Reports(IServiceProvider sp, string email)
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, email)], "Pilot"));
            await sp.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
            return new SeasonReportService(sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<AccessService>(),
                new ConfigurationBuilder().AddInMemoryCollection().Build());
        }

        await using var denied = services.CreateAsyncScope();
        var counter = await Reports(denied.ServiceProvider, Accounts.Annahme);
        await using var scope = services.CreateAsyncScope();
        var service = await Reports(scope.ServiceProvider, Accounts.Orga);
        var preview = await service.LoadAsync(2024);
        const string confirm = "ABSCHLUSS 2024";
        checks.That("AC6", "Die Vorschau zählt Dezember und Januar gemeinsam. Unzugeordnete Spenden bleiben in der Gesamtsumme",
            preview.Summary is { Registrations: 2, Collected: 1, CollectedTrees: 2, Missing: 1, Trees: 3, Revenue: 36.50m,
                Donations: 27.50m, WithoutRegistration: 1.25m, PayPalRegistrations: 1 }
            && preview.PaymentCount == 3 && preview.Summary.Points.Single().LaterDonations == 5.25m
            && (await service.YearsAsync()).SequenceEqual([2027, 2025, 2024]), preview.Summary.ToString());
        checks.That("AC6", "Die Annahme sieht keine Berichte und kann nicht abschließen. Falsche Bestätigung lässt die Daten stehen",
            await Refused(() => counter.YearsAsync()) && await Refused(() => counter.LoadAsync(2024))
            && await Refused(() => counter.CloseAsync(2024, preview.Fingerprint!, confirm))
            && await Refused(() => service.CloseAsync(2024, preview.Fingerprint!, "ABSCHLUSS 2023")), "");
        await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Anna Ahorn")
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.DonationCents, 2200L)));
        checks.That("AC6", "Veraltete Vorschau speichert und löscht nichts",
            await Refused(() => service.CloseAsync(2024, preview.Fingerprint!, confirm))
            && await Store.Query(services, async db => !await db.SeasonReports.AnyAsync() && await db.Registrations.CountAsync() == 4), "");
        var current = await service.LoadAsync(2024);
        await Store.Query(services, db => db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER AbortSeason BEFORE DELETE ON Registrations BEGIN SELECT RAISE(ABORT, 'Test'); END;"));
        var failed = false;
        try { await service.CloseAsync(2024, current.Fingerprint!, confirm); }
        catch (Microsoft.Data.Sqlite.SqliteException) { failed = true; }
        checks.That("AC6", "Fehler während der Löschung setzt auch Bericht und PayPal-Löschung zurück",
            failed && await Store.Query(services, async db => !await db.SeasonReports.AnyAsync() && await db.PayPalImports.CountAsync() == 4
                && await db.Registrations.CountAsync() == 4), "");
        await Store.Query(services, db => db.Database.ExecuteSqlRawAsync("DROP TRIGGER AbortSeason"));
        await service.CloseAsync(2024, current.Fingerprint!, confirm);
        var saved = await service.LoadAsync(2024);
        checks.That("AC6", "Saisonabschluss entfernt Protokoll und Zuteilungen",
            await Store.Query(services, async db => !await db.DispatchEntries.AnyAsync() && !await db.RunAssignments.AnyAsync()), "");
        checks.That("AC6", "Saisonabschluss entfernt nur Nachfragen der abgeschlossenen Saison",
            await Store.Query(services, async db => (await db.PayPalInquiries.SingleAsync()).Year == 2025), "");
        var json = await Store.Query(services, db => db.SeasonReports.Select(x => x.Summary).SingleAsync());
        checks.That("AC6", "Der Jahresbericht enthält nur Summen und Annahmestellen, im Folgejahr steht der Vergleich bereit",
            saved.ClosedAt != null && saved.Summary.Revenue == 38.50m && (await service.LoadAsync(2025)).Previous?.Donations == 29.50m
            && !new[] { "Anna Ahorn", "Ahornweg", "Erik Eiche", "Eichenstraße", "0151", "privater Hinweis", "Latitude", "Test:", "RegistrationId", "@", "Fingerprint" }
                .Any(value => json.Contains(value, StringComparison.OrdinalIgnoreCase))
            && await Store.Query(services, async db => await db.Registrations.CountAsync() == 2 && (await db.PayPalImports.SingleAsync()).PaymentKey == "Test:Sommer"
                && await db.Streets.AnyAsync() && await db.RegistrationPoints.AnyAsync()), "");
        using var gateway = new PayPalFixture();
        var paypal = new PayPalImporter(scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            scope.ServiceProvider.GetRequiredService<AccessService>(), gateway, new ConfigurationBuilder().AddInMemoryCollection().Build());
        checks.That("AC6", "PayPal ruft keine Daten eines abgeschlossenen Aktionsjahres ab",
            await Refused(() => paypal.PreviewAsync(new DateOnly(2024, 6, 30), new DateOnly(2024, 7, 1))) && gateway.Calls == 0, "");
        var writer = scope.ServiceProvider.GetRequiredService<ApplicationDbService>();
        var draft = new Registration { RegistrationDate = date, RegistrationPointId = Stock.PointId,
            StreetId = Stock.Ahornweg, Customer = "Probe", Housenumber = 9 };
        checks.That("AC6", "Geschlossenes Jahr bleibt gegen doppelten Abschluss und erneute Erfassung gesperrt",
            await Refused(() => service.CloseAsync(2024, current.Fingerprint!, confirm)) &&
            await Refused(() => writer.CreateRegistration(Accounts.Orga, draft)), "");
    }

    public static async Task<bool> CheckPayPal(IServiceProvider services, string email, Checks? checks = null)
    {
        await using var scope = services.CreateAsyncScope();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, email)], "Pilot"));
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PayPal:ClientId"] = "test", ["PayPal:ClientSecret"] = "fixture"
        }).Build();
        using var paypal = new PayPalFixture();
        var importer = new PayPalImporter(sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<AccessService>(), paypal, config);
        var day = new DateOnly(2026, 12, 21);
        PayPalPreview preview;
        try { preview = await importer.PreviewAsync(day, day); }
        catch (AccessDeniedException) when (paypal.Calls == 0) { return false; }
        if (checks is not null)
        {
            var calls = paypal.Calls;
            var outside = importer.SeasonStart.AddDays(-1);
            var rejected = false;
            try { await importer.PreviewAsync(outside, outside); }
            catch (SeasonException) { rejected = true; }
            checks.That("AC6", "PayPal ruft keine fremde Saison ab", rejected && calls == paypal.Calls, "");
        }
        if (checks == null) return preview.Rows.Count == 3;
        var rows = preview.Rows;
        checks.That("AC6", "PayPal prüft beide Seiten, filtert Fremdzahlungen, offene und erstattete Zahlungen und zeigt jede Transaktion einmal",
            paypal.Calls == 3 && preview.Scanned == 11 && rows.Count == 3 && rows.All(r => !r.Selected && !r.Imported), rows.Count.ToString());
        var first = rows[0];
        var second = rows[1];
        checks.That("AC6", "PayPal ordnet Lieferadresse und Menge zu, erkennt den Verwendungszweck und setzt fehlende Mengen auf einen Baum",
            first.Form is { Customer: "Lena Winter", Housenumber: "7", HousenumberPostfix: "b", TreeCount: "2", StreetId: Stock.Ahornweg }
            && second.Form is { Customer: "Max Sommer", TreeCount: "1", StreetId: Stock.Eichenstrasse }
            && rows[2].Problem(preview.Streets) != null, first.Form.StreetId);
        checks.That("AC6", "Nur die zwei Spenden desselben Kontos werden vorgeschlagen. Ohne aktive Auswahl entsteht keine Zuordnung",
            preview.Donations.Count == 2 && preview.Donations.All(d => !d.Selected && d.Matches.Single().Draft == first
                && d.Problem(preview.Targets) != null), "");
        paypal.WithoutAccount = true;
        var ambiguous = await importer.PreviewAsync(day, day);
        checks.That("AC6", "Mehrere passende Anmeldungen zur gleichen E-Mail bleiben ohne Vorauswahl",
            ambiguous.Donations.Count == 2 && ambiguous.Donations.All(d => d.TargetId == "" && d.Matches.Count == 3), "");
        paypal.WithoutAccount = false;
        preview.Donations[0].Selected = true;
        first.Selected = true;
        second.Selected = true;
        second.Form.TreeCount = "3";
        second.Form.Donation = "0";
        paypal.Reversed = true;
        static async Task<bool> Refused(Func<Task> work)
        {
            try { await work(); return false; }
            catch (PayPalImportException) { return true; }
        }
        checks.That("AC6", "PayPal lehnt zu lange Zeiträume vor dem Abruf ab",
            await Refused(() => importer.PreviewAsync(day.AddDays(-31), day)) && paypal.Calls == 6, "");
        rows[2].Selected = true;
        checks.That("AC6", "Eine unbekannte Straße verhindert die Übernahme vor dem erneuten Abruf",
            await Refused(() => importer.ImportAsync(preview, Stock.PointId)) && paypal.Calls == 6, "");
        rows[2].Selected = false;
        checks.That("AC6", "Eine zwischenzeitliche Stornierung verhindert den gesamten Import",
            await Refused(() => importer.ImportAsync(preview, Stock.PointId))
            && !await Store.Query(services, db => db.PayPalImports.AnyAsync()), "");
        checks.That("AC6", "Stornierte Zahlung lässt sich nicht mehr erledigen",
            await Refused(() => importer.SetDismissedAsync(preview, first, true)), "");
        paypal.Reversed = false;
        var marked = await importer.SetInquiryAsync(preview, first, true);
        var refreshed = await importer.PreviewAsync(day, day);
        var waiting = refreshed.Rows.Single(r => r.InquiryStartedUtc != null);
        checks.That("AC6", "Nachfrage bleibt nach dem Abruf offen, veraltete Vorschau darf sie nicht überschreiben",
            waiting.Source == first.Source && waiting.Open && !waiting.Selected &&
            await Refused(() => importer.SetInquiryAsync(preview, first, true)) &&
            await Refused(() => importer.SetDismissedAsync(preview, first, true)) &&
            await Refused(() => importer.ImportAsync(preview, Stock.PointId)) &&
            !await Store.Query(services, db => db.PayPalImports.AnyAsync()), "");
        var released = await importer.SetInquiryAsync(refreshed, waiting, false);
        checks.That("AC6", "Nachfrage kann beendet werden, ohne die Zahlung zu erledigen",
            released.Rows.All(r => r.Open && r.InquiryStartedUtc == null) &&
            await Refused(() => importer.SetInquiryAsync(marked, marked.Rows.Single(r => r.InquiryStartedUtc != null), false)), "");
        var waitingGift = await importer.SetInquiryAsync(preview, preview.Donations[1], true);
        var skippedGift = await importer.SetDismissedAsync(waitingGift, waitingGift.Donations.Single(d => d.InquiryStartedUtc != null), true);
        checks.That("AC6", "Erledigen einer Spende schließt die Nachfrage",
            !await Store.Query(services, db => db.PayPalInquiries.AnyAsync()), "");
        checks.That("AC6", "Spende ohne Zuordnung erledigen schreibt keinen Betrag gut",
            skippedGift.Donations.Count(d => d.Open) == 1 && skippedGift.DismissedCount == 1 &&
            await Store.Query(services, db => db.PayPalImports.SingleAsync()) is
                { RegistrationId: null, Dismissed: true, ExtraDonationCents: null }, "");
        await importer.SetDismissedAsync(skippedGift, skippedGift.Donations.Single(d => d.Dismissed), false);
        var skipped = await importer.SetDismissedAsync(preview, first, true);
        checks.That("AC6", "Erledigte Zahlung ist kein Spendenziel und auch mit alter Vorschau nicht mehr importierbar",
            skipped.Donations.Count == 2 && skipped.Donations.All(d => d.Open && d.Matches.Count == 0) &&
            await Refused(() => importer.ImportAsync(preview, Stock.PointId)), "");
        await importer.SetDismissedAsync(skipped, skipped.Rows.Single(r => r.Dismissed), false);
        var manual = await importer.SetInquiryAsync(preview, second, true);
        manual.KeepEdits(preview);
        var one = manual.Rows.Single(r => r.Source == first.Source);
        var other = manual.Rows.Single(r => r.Source == second.Source);
        var linkedGift = manual.Donations.Single(g => g.Selected);
        checks.That("AC6", "Einzelbearbeitung speichert keine offene Anmeldung als Nebeneffekt einer Spende",
            await Refused(() => importer.ImportOneAsync(manual, linkedGift, Stock.PointId)) &&
            !await Store.Query(services, db => db.PayPalImports.AnyAsync()), "");
        one.Selected = false;
        manual.Rows.Single(r => r.Source == rows[2].Source).Selected = true;
        var (afterOne, savedOne) = await importer.ImportOneAsync(manual, one, Stock.PointId);
        afterOne.KeepEdits(manual);
        checks.That("AC6", "Nur die angezeigte Anmeldung wird übernommen, fremde Auswahl und ungeklärte Adresse blockieren nicht",
            savedOne && afterOne.Rows.Single(r => r.Imported).Source == one.Source && afterOne.Donations.All(d => d.Open) &&
            afterOne.Rows.Single(r => r.Source == other.Source).Form.TreeCount == "3" &&
            await Store.Query(services, db => db.PayPalImports.CountAsync()) == 1 &&
            !(await importer.ImportOneAsync(manual, one, Stock.PointId)).Saved &&
            await Refused(() => importer.ImportOneAsync(afterOne, other, Stock.PointId)), "");
        var follow = afterOne.Donations.Single(d => d.Source == linkedGift.Source);
        var (afterGift, savedGift) = await importer.ImportOneAsync(afterOne, follow, "");
        afterGift.KeepEdits(afterOne);
        checks.That("AC6", "Frische Zuordnung zeigt auf die gespeicherte Anmeldung, nur eine Spende wird gebucht",
            savedGift && follow.Matches.Single().Draft == null && afterGift.Donations.Count(d => d.Imported) == 1 &&
            afterGift.Rows.Single(r => r.Imported).Source == one.Source, "");
        var duplicate = await importer.ImportOneAsync(afterOne, follow, "");
        checks.That("AC6", "Zwischenzeitlich bearbeitete Spende aktualisiert die Vorschau ohne erneute Buchung",
            !duplicate.Saved && duplicate.Preview.Donations.Single(d => d.Imported).Source == follow.Source
            && await Store.Query(services, db => db.PayPalImports.CountAsync()) == 2, "");
        var (afterTwo, _) = await importer.ImportOneAsync(afterGift, afterGift.Rows.Single(r => r.Source == other.Source), Stock.PointId);
        var count = afterTwo.Rows.Count(r => r.Imported);
        checks.That("AC6", "Manuelle Übernahme nach Klärung entfernt die Nachfrage und erhält die Eingaben",
            !await Store.Query(services, db => db.PayPalInquiries.AnyAsync()), "");
        var saved = await Store.Query(services, db => db.Registrations.SingleAsync(r => r.Customer == "Max Sommer"));
        checks.That("AC6", "Nur die Auswahl wird mit korrigierter Baumzahl, Berliner Zahlungstag und unverändertem Bruttobetrag gespeichert",
            count == 2 && saved.TreeCount == 3 && saved.Donation == 12.50m && saved.RegistrationDate.Day == 21 && saved.CreatedBy == email
            && saved.Comment == "" && saved.Mail == "test@example.org" && await Refused(() => importer.ImportAsync(preview, Stock.PointId)), "");
        var overview = await AsAccount(services, email, service => service.GetPickupOverview());
        checks.That("AC6", "Zusatzspende erhöht nur Spenden und Einnahmen der passenden Stelle, keine Extra-Bäume",
            overview is { Pickups: 6, Trees: 11, Revenue: 95.50m, Donations: 62.50m }
            && overview.Points.Single(p => p.Name == Stock.PointName).Extra == 12.50m
            && overview.Points.Sum(p => p.Donations) == overview.Donations, overview.ToString());
        var followUp = await importer.PreviewAsync(day, day);
        var later = followUp.Donations.Single(d => !d.Imported);
        later.Selected = true;
        checks.That("AC6", "Eine spätere Spende kann ohne neue Annahmestelle derselben gespeicherten Abholung zugeordnet werden",
            later.Matches.Single() is { Name: "Lena Winter", Draft: null }
            && followUp.Donations.Single(d => d.Imported).TargetId == later.TargetId
            && await importer.ImportAsync(followUp, "") == 0
            && await Refused(() => importer.ImportAsync(followUp, "")), "");
        var updated = await AsAccount(services, email, service => service.GetPickupOverview());
        checks.That("AC6", "Zwei Spenden an einer Abholung zählen genau einmal, der Anmeldebetrag bleibt erhalten",
            updated is { Pickups: 6, Trees: 11, Revenue: 108, Donations: 75 }
            && updated.Points.Sum(p => p.Extra) == 25, updated.ToString());
        await Store.Query(services, db => db.Registrations.Where(r => r.Id == saved.Id).ExecuteDeleteAsync());
        var again = await importer.PreviewAsync(day, day);
        checks.That("AC6", "PayPal erkennt auch nach Löschen der Abholung die bereits importierte Zahlung",
            again.Rows.Count(r => r.Imported) == 2 && await Store.Query(services, db => db.PayPalImports.CountAsync(i => i.RegistrationId == null)) == 1, "");
        var unknown = again.Rows.Single(r => r.Open);
        var cleared = await importer.SetDismissedAsync(again, unknown, true);
        var closedRow = cleared.Rows.Single(r => r.Dismissed);
        checks.That("AC6", "Unklare Zahlung nur einmal erledigen, gelöschte Anmeldung weiterhin gegen Doppelimport schützen",
            !closedRow.Open && !closedRow.Imported && cleared.DismissedCount == 1 &&
            await Refused(() => importer.SetDismissedAsync(again, unknown, true)) &&
            await Refused(() => importer.SetDismissedAsync(cleared, cleared.Rows.Single(r => r.Form.Customer == "Max Sommer"), false)) &&
            (await importer.PreviewAsync(day, day)).DismissedCount == 1, "");
        var restored = await importer.SetDismissedAsync(cleared, closedRow, false);
        checks.That("AC6", "Wieder öffnen gibt nur die erledigte Zahlung frei",
            restored.Rows.Single(r => r.Open).Form.Customer == "Eva Berg" && restored.DismissedCount == 0 &&
            restored.Rows.Count(r => r.Imported) == 2 && restored.Donations.All(d => d.Imported), "");
        return true;
    }

    public static async Task AC6_EveryCellPerAccount(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.AddRoles(app, Accounts.TeamNord, "Tourteam");
        await Accounts.Identity(app, async (users, _) => (await users.AddClaimAsync((await users.FindByNameAsync(Accounts.TeamNord))!, new Claim(Rights.TourClaimType, Stock.NordId))).Succeeded);
        await Grants.AddRoles(app, Accounts.TeamSued, "Tourteam");
        await Grants.Account(app, Grants.Neu, []);

        async Task<string> Cell(string email, HttpClient client, Right right)
        {
            if (right.Scoped)
            {
                async Task<string> Tour(string tourId) => right.Id switch
                {
                    Rights.ToursRead => await Act(email, async s => (await s.GetCollectionTourDetail(tourId))?.Tour.Id == tourId),
                    Rights.ToursPrint => await Download(client, $"export/collectiontours/{tourId}/registrations/pdf"),
                    _ => await Download(client, $"export/collectiontours/{tourId}/registrations/csv")
                };
                var (nord, sued) = (await Tour(Stock.NordId), await Tour(Stock.SuedId));
                if (nord.StartsWith("Fehler", StringComparison.Ordinal) || sued.StartsWith("Fehler", StringComparison.Ordinal)) return $"Nord {nord}, Süd {sued}";
                return nord == "Ja" && sued == "Ja" ? "Alle Touren" : nord == "Ja" || sued == "Ja" ? "Zugeordnete Touren" : "—";
            }

            // Ein „Ja“ verlangt die gelungene Fachaktion mit gültigen Daten und ihrem Ergebnis, nicht nur die bestandene Prüfung.
            var k = email.Split('@')[0];
            return right.Id switch
            {
                Rights.PickupsCreate => await Act(email, async s =>
                {
                    var created = await s.CreateRegistration(email, new Registration { Customer = $"Matrix {k}", StreetId = Stock.Ahornweg, Housenumber = 9, TreeCount = 1, Donation = 5, RegistrationPointId = Stock.PointId, RegistrationDate = DateTime.UtcNow.Date });
                    return created.Street == "Ahornweg 3-ꝏ | Musterstadt" && await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == created.Id && r.Customer == $"Matrix {k}"));
                }),
                Rights.PickupsRead => await Act(email, async s => (await s.GetPickupRows()).Any(r => r.Customer == "Anna Ahorn" && r.Phone == "0151 0000001")),
                Rights.PickupsEdit => await Act(email, async s =>
                {
                    var anna = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Anna Ahorn").Select(r => r.Id).SingleAsync());
                    var loaded = (await s.GetRegistrationById(anna))!;
                    loaded.Comment = $"geprüft von {k}";
                    var saved = await s.UpdateRegistration(email, anna, loaded);
                    return saved.Comment == $"geprüft von {k}" && await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == anna && r.Comment == $"geprüft von {k}"));
                }),
                Rights.PickupsDelete => await Act(email, async s =>
                {
                    var probe = await Stock.AddPickup(services, $"Löschprobe {k}", Stock.Eichenstrasse, 30, "", 9, 1, 1);
                    await s.DeleteRegistration(probe);
                    return !await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == probe));
                }),
                Rights.PickupsExport => await Download(client, "export/registrations/csv"),
                Rights.PayPalImport => await CheckPayPal(services, email) ? "Ja" : "—",
                Rights.Money => await StartShowsMoney(email) ? "Ja" : "—",
                Rights.ToursMaintain => await Act(email, async s =>
                {
                    var tour = await s.CreateCollectionTour(email, new CollectionTour { Name = $"Matrixtour {k}" });
                    var stored = await Store.Query(services, db => db.CollectionTours.AnyAsync(t => t.Id == tour.Id));
                    await s.DeleteCollectionTour(tour.Id!);
                    return stored && !await Store.Query(services, db => db.CollectionTours.AnyAsync(t => t.Id == tour.Id));
                }),
                Rights.FlyersRead => await Download(client, "export/distributiontours/csv"),
                Rights.FlyersMaintain => await Act(email, async s =>
                {
                    var tour = await s.CreateDistributionTour(email, new DistributionTour { Name = $"Matrixzettel {k}" });
                    var stored = await Store.Query(services, db => db.DistributionTours.AnyAsync(t => t.Id == tour.Id));
                    await s.DeleteDistributionTour(tour.Id!);
                    return stored && !await Store.Query(services, db => db.DistributionTours.AnyAsync(t => t.Id == tour.Id));
                }),
                Rights.StreetsRead => await Download(client, "export/streets/csv"),
                Rights.StreetsMaintain => await Act(email, async s =>
                {
                    var street = await s.CreateStreet(email, new Street { Name = $"Matrixweg {k}", ZipCode = "99999", City = Stock.City, District = "Mitte" });
                    var stored = await Store.Query(services, db => db.Streets.AnyAsync(x => x.Id == street.Id));
                    await s.DeleteStreet(street.Id!);
                    return stored && !await Store.Query(services, db => db.Streets.AnyAsync(x => x.Id == street.Id));
                }),
                Rights.PointsRead => await Download(client, "export/registrationpoints/csv"),
                Rights.PointsMaintain => await Act(email, async s =>
                {
                    var point = await s.CreateRegistrationPoint(email, new RegistrationPoint { Name = $"Matrixstelle {k}", Address = "Matrixweg 1, 99999 Musterstadt" });
                    var stored = await Store.Query(services, db => db.RegistrationPoints.AnyAsync(x => x.Id == point.Id));
                    await s.DeleteRegistrationPoint(point.Id!);
                    return stored && !await Store.Query(services, db => db.RegistrationPoints.AnyAsync(x => x.Id == point.Id));
                }),
                _ => await Admin(client)
            };
        }

        // „Ja“ nur mit gelungenem Ergebnis, „—“ bei der Zugriffsmeldung; jede andere Ausnahme oder ein falsches Ergebnis ist ein Fehler.
        async Task<string> Act(string email, Func<ApplicationDbService, Task<bool>> action)
        {
            try
            {
                return await AsAccount(services, email, action) ? "Ja" : "Fehler: falsches Ergebnis";
            }
            catch (AccessDeniedException)
            {
                return "—";
            }
            catch (Exception ex)
            {
                return $"Fehler: {ex.GetType().Name} {ex.Message}";
            }
        }

        async Task<string> Download(HttpClient client, string path)
        {
            var (status, body, file) = await Get(client, path);
            return status == HttpStatusCode.OK && file && body.Length > 0 ? "Ja" : status == HttpStatusCode.Forbidden && !file ? "—" : $"Fehler: {(int)status}";
        }

        async Task<string> Admin(HttpClient client)
        {
            var (status, body, _) = await Get(client, "odata/Identity/ApplicationUsers");
            return status == HttpStatusCode.OK && body.Contains(Accounts.Annahme, StringComparison.Ordinal) ? "Ja" : status == HttpStatusCode.Forbidden ? "—" : $"Fehler: {(int)status}";
        }

        async Task<bool> StartShowsMoney(string email)
        {
            await using var start = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, email, "");
            await start.WaitFor(() => start.Tree().All(n => n.Name == "h2" || n.Attr("id") == "no-rights").Any(), "Start ist geladen");
            return Text(start).Contains("Einnahmen", StringComparison.Ordinal);
        }

        var table = new Dictionary<string, Func<Right, string>>
        {
            [Accounts.Orga] = r => r.Scoped ? "Alle Touren" : "Ja",
            [Accounts.Annahme] = r => r.Id is Rights.PickupsCreate or Rights.PickupsRead or Rights.PickupsEdit ? "Ja" : "—",
            [Accounts.TeamNord] = r => r.Id is Rights.ToursRead or Rights.ToursPrint ? "Zugeordnete Touren" : "—",
            [Accounts.TeamSued] = _ => "—",
            [Grants.Neu] = _ => "—"
        };
        var wrong = new List<string>();
        foreach (var (email, expected) in table)
        {
            using var client = await Grants.ClientOf(app, email);
            foreach (var right in Rights.Catalog)
            {
                var cell = await Cell(email, client, right);
                if (cell != expected(right)) wrong.Add($"{email} {right.Id}: {cell} statt {expected(right)}");
            }
        }
        checks.That("AC6", "Jede Zelle der Startbelegung je Konto über Fachdienst und Adressen, ein „Ja“ nur mit gelungener Fachaktion samt Ergebnis (Erfassen, Korrigieren, Löschen, Anlegen und Löschen von Touren, Zetteltouren, Straßen und Annahmestellen, Dateien mit Inhalt): Orga alles, Annahme erfassen, lesen, korrigieren, Tourteam mit Tour Nord nur diese lesen und drucken, Tourteam ohne Tour und Konto ohne Rolle nichts",
            wrong.Count == 0, string.Join(" | ", wrong));
        var signIns = new List<string>();
        foreach (var email in table.Keys)
            if (!await Accounts.CanSignIn(app, email, Accounts.EntryOf(email))) signIns.Add(email);
        checks.That("AC6", "Jedes dieser Konten meldet sich mit seinem bisherigen Passwort an und behält seine Rollen",
            signIns.Count == 0 && (await Accounts.RolesOf(app, Accounts.Orga)).SequenceEqual(["Orga"]) && (await Accounts.RolesOf(app, Accounts.Annahme)).SequenceEqual(["Annahme"])
            && (await Accounts.RolesOf(app, Accounts.TeamSued)).SequenceEqual(["Tourteam"]), string.Join(", ", signIns));
    }
}

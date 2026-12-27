/// <summary>P5 (Issue #20): Anmeldung, Registrierung, „Passwort vergessen“, Profil und Abmelden. Beispiele P5-E1 bis P5-E9, P5-K1 bis P5-K5.</summary>
static class AccountExamples
{
    public const string Orga = "orga@beispiel.de";
    public const string Annahme = "annahme@beispiel.de";
    public const string Neu = "neu@beispiel.de";
    /// <summary>Bestätigtes Konto mit einem Benutzernamen ohne E-Mail-Form, wie das eingebaute Konto der App.</summary>
    public const string Leitung = "testleitung";

    // Synthetische Kennwörter des Testbestands. Bis auf das letzte erfüllen sie die Passwortregel der App.
    public const string Tanne = "Tanne-2026";
    public const string Fichte = "Fichte-2027";
    public const string Linde = "Linde-2028";
    /// <summary>Gehört zu keinem Konto: das „falsche Passwort“ der Beispiele.</summary>
    public const string Kiefer = "Kiefer-1999";
    public const string ZuEinfach = "tanne";

    /// <summary>Die Namen der vier Abholungen des freigegebenen Testbestands.</summary>
    private static readonly string[] StockNames = ["Lea Probe", "Jonas Muster", "Karl Test", "Mia Platzhalter"];

    /// <summary>Die vier Adressen der App ohne Anmeldung, sortiert.</summary>
    public static readonly string[] OpenAddresses = ["/application-user/register", "/einsatz", "/forgot-password", "/login", "/unauthorized"];

    private const string RegistrationSubject = "Confirm your registration";
    private const string ResetSubject = "Confirm your password reset";

    // Englische Texte des Servers, die auf keiner Seite stehen dürfen.
    private static readonly string[] ServerWords = ["Invalid", "invalid", "Username", "already taken", "Passwords must", "Incorrect", "Exception", "refused", "Unable to", "Failure", "not confirmed"];

    public static async Task RunAll(Checks checks)
    {
        await AccountLab.Run(checks, "P5 Anmeldung, Registrierung und Passwortanfrage: P5-E1 bis P5-E6, P5-K1, P5-K2", async lab =>
        {
            await Seed(lab);
            await TestSetup(lab, checks);
            await E1_SignInLeadsToRequestedPage(lab, checks);
            await E2_WrongPasswordKeepsEmail(lab, checks);
            await using (var browser = new Browser(lab))
            {
                await E3_RegistrationSendsConfirmation(lab, checks, browser);
                await E4_UnconfirmedAccountIsRejected(lab, checks, browser);
            }
            await E5_PasswordRequestSendsLink(lab, checks);
            await E6_PasswordRequestWithoutEmail(lab, checks);
            await SignInRules(lab, checks);
            await ReturnAddress(lab, checks);
            await NativeSignInReturnAddress(lab, checks);
            await ConfirmationLinks(lab, checks);
            await RegistrationRejections(lab, checks);
            await PasswordRequestForUnknownAddress(lab, checks);
            await PasswordResetLink(lab, checks);
        });

        await AccountLab.Run(checks, "P5 Profil, Abmelden und Zugriffsschutz: P5-E7 bis P5-E9, P5-K3, P5-K4, P5-K5", async lab =>
        {
            await Seed(lab);
            await E7_DifferentRepetitionKeepsPassword(lab, checks);
            await E8_PasswordChange(lab, checks);
            // Ab hier gilt für orga@beispiel.de das in P5-E8 gesetzte Kennwort.
            await E9_SignOutProtectsPages(lab, checks);
            await ProfileRejections(lab, checks);
            await SignOutFromMoreAndProfile(lab, checks);
            await ProtectedPages(lab, checks);
            await FormsAndOperation(lab, checks);
        });

        await AccountLab.Run(checks, "P5 Versandfehler: P5-K2", async lab =>
        {
            await Seed(lab);
            await MailFailure(lab, checks);
        }, mailAvailable: false);

        Sources(checks);
        Rules.AccountStylesheet(checks);
    }

    // ---- Testbestand und Hilfen ----

    /// <summary>
    /// Der vollständige Testbestand des freigegebenen Entwurfs: Stammdaten mit Teams und Zetteltouren, die vier Abholungen
    /// und die vier Konten mit den Rollen Orga und Annahme.
    /// </summary>
    private static async Task Seed(AccountLab lab)
    {
        await Stock.SeedApprovedStock(lab.Ui);
        await lab.OnHost(async services =>
        {
            var roles = services.GetRequiredService<RoleManager<ApplicationRole>>();
            Ensure(await roles.CreateAsync(new ApplicationRole { Name = "Orga" }));
            Ensure(await roles.CreateAsync(new ApplicationRole { Name = "Annahme" }));
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var name in new[] { Orga, Annahme, "team-nord@beispiel.de", "team-sued@beispiel.de" })
                Ensure(await users.CreateAsync(new ApplicationUser { UserName = name, Email = name, EmailConfirmed = true }, Tanne));
            Ensure(await users.AddToRoleAsync((await users.FindByNameAsync(Orga))!, "Orga"));
            Ensure(await users.AddToRoleAsync((await users.FindByNameAsync(Annahme))!, "Annahme"));
            return 0;
        });
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Description)));
    }

    private static string PageText(UiSession page) => Regex.Replace(page.Tree().Text(), @"\s+", " ");

    private static List<string> ServerWordsOn(UiSession page) => ServerWords.Where(PageText(page).Contains).ToList();

    private static string Show(IEnumerable<string> values) => $"[{string.Join(" | ", values)}]";

    private static List<TestMailbox.Message> MailSince(AccountLab lab, int before) => lab.Mailbox.Messages.Skip(before).ToList();

    private static bool IsMail(TestMailbox.Message mail, string to, string subject) => mail.To.SequenceEqual([to]) && mail.Subject == subject && mail.From == TestMailbox.Sender;

    private static string Link(TestMailbox.Message mail) => Regex.Match(mail.Body, "href=\"([^\"]+)\"").Groups[1].Value;

    private static async Task SubmitSignIn(UiSession page, string user, string kennwort)
    {
        await page.Type("userName", user);
        await page.Type("password", kennwort);
        await page.SubmitForm("Anmelden");
    }

    /// <summary>Meldet in diesem Browser über die Anmeldeseite an und liefert die Seite, die danach erscheint.</summary>
    private static async Task<UiSession> SignIn(Browser browser, string address, string user, string kennwort)
    {
        var page = await browser.Load(address);
        if (!page.PageShown<Login>()) throw new InvalidOperationException($"Erwartet war die Anmeldeseite, gezeigt wird {Show(page.Headings())}.");
        await SubmitSignIn(page, user, kennwort);
        if (!page.Nav.Navigations.Any(n => n.ForceLoad)) throw new InvalidOperationException($"Die Anmeldung von {user} ist gescheitert: {page.Alert()}");
        return await browser.Follow();
    }

    /// <summary>Frische Sitzung ohne Cookies: Gelingt die Anmeldung über die Anmeldeseite?</summary>
    private static async Task<(bool SignedIn, string? Error)> TrySignIn(AccountLab lab, string user, string kennwort)
    {
        await using var browser = new Browser(lab);
        var page = await browser.Load("login");
        await SubmitSignIn(page, user, kennwort);
        return (page.Nav.Navigations.Any(n => n.ForceLoad) && await browser.SignedInAs() == user, page.Alert());
    }

    /// <summary>G5: frische SQLite-Datenbank mit dem Testbestand, Test-Postfach statt echtem Versand, Testhost nur an der Loopback-Adresse.</summary>
    private static async Task TestSetup(AccountLab lab, Checks checks)
    {
        // Stammdaten wie im Entwurf: Testhof, Tour Nord und Süd mit Teams, Zettel West und Ost, fünf Straßen mit ihren Touren.
        var points = await Store.Query(lab.Ui, db => db.RegistrationPoints.AsNoTracking().OrderBy(p => p.Name).Select(p => p.Name).ToListAsync());
        var tours = (await Store.Query(lab.Ui, db => db.CollectionTours.AsNoTracking().OrderBy(t => t.Name).ToListAsync()))
            .Select(t => $"{t.Name}: {t.Vehicle}, {t.Driver}, {t.TeamLeader}, {t.Staff}").ToList();
        var leaflets = (await Store.Query(lab.Ui, db => db.DistributionTours.AsNoTracking().OrderByDescending(t => t.Name).ToListAsync())).Select(t => $"{t.Name}: {t.Staff}").ToList();
        var streets = (await Store.Query(lab.Ui, db => db.Streets.AsNoTracking().Include(s => s.CollectionTour).Include(s => s.DistributionTour).OrderBy(s => s.Name).ToListAsync()))
            .Select(s => $"{s.Name}: {s.CollectionTour?.Name ?? "ohne Tour"}, {s.DistributionTour?.Name ?? "ohne Zetteltour"}, {s.DistributionTourFormCount} Zettel").ToList();
        checks.That("P5-K5", "Testumgebung: frische SQLite-Datenbank mit den Stammdaten des freigegebenen Testbestands: Testhof, Tour Nord und Süd mit Teams, Zettel West und Ost, fünf Straßen",
            lab.DatabaseWasNew && points.SequenceEqual([Stock.PointName])
            && tours.SequenceEqual(["Tour Nord: Transporter 1, Paul Fahrer, Anna Leitung, Ben Helfer, Clara Helferin", "Tour Süd: Transporter 2, Tom Fahrer, Sara Leitung, David Helfer, Eva Helferin"])
            && leaflets.SequenceEqual(["Zettel West: Jugendgruppe A", "Zettel Ost: Jugendgruppe B"])
            && streets.SequenceEqual(["Ahornweg: Tour Nord, Zettel West, 40 Zettel", "Birkenallee: Tour Süd, Zettel West, 25 Zettel", "Eichenstraße: Tour Nord, Zettel West, 35 Zettel", "Kastanienweg: Tour Süd, Zettel Ost, 30 Zettel", "Lindenstraße: ohne Tour, ohne Zetteltour, 0 Zettel"]),
            $"neu={lab.DatabaseWasNew}, Annahmestellen={Show(points)}, Touren={Show(tours)}, Zetteltouren={Show(leaflets)}, Straßen={Show(streets)}");

        // Die Abholungen stehen so in der Datenbank, wie sie der Entwurf als Bestand führt.
        var approved = Stock.ApprovedPickupsOfDesign();
        var stored = await Stock.StoredPickups(lab.Ui);
        var sums = await Store.Query(lab.Ui, async db => (Trees: await db.Registrations.SumAsync(r => (long)r.TreeCount), Euro: await db.Registrations.SumAsync(r => r.DonationCents) / 100d));
        checks.That("P5-K5", "Testumgebung: Die Datenbank enthält genau die vier Abholungen des freigegebenen Entwurfs (Lea Probe, Jonas Muster, Karl Test, Mia Platzhalter) mit 6 Bäumen und 58 Euro",
            approved.Count == 4 && stored.SequenceEqual(approved) && sums.Trees == 6 && sums.Euro == 58.0
            && approved.Select(a => a.Split(": ")[1].Split(", ")[0]).SequenceEqual(StockNames),
            $"Bäume={sums.Trees}, Euro={sums.Euro.ToString(CultureInfo.InvariantCulture)}, Datenbank={Show(stored)}, Entwurf={Show(approved)}");

        var accounts = await lab.OnHost(async services =>
        {
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var lines = new List<string>();
            foreach (var user in await users.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync())
                lines.Add($"{user.UserName} ({(user.EmailConfirmed ? "bestätigt" : "nicht bestätigt")}; Rollen: {string.Join(", ", await users.GetRolesAsync(user))})");
            return lines;
        });
        checks.That("P5-K5", "Testumgebung: genau die vier bestätigten Konten des Testbestands, orga@beispiel.de mit der Rolle Orga und annahme@beispiel.de mit der Rolle Annahme",
            accounts.SequenceEqual([$"{Annahme} (bestätigt; Rollen: Annahme)", $"{Orga} (bestätigt; Rollen: Orga)", "team-nord@beispiel.de (bestätigt; Rollen: )", "team-sued@beispiel.de (bestätigt; Rollen: )"]),
            Show(accounts));
        checks.That("P5-K5", "Testumgebung: Der Testhost lauscht nur an der Loopback-Adresse, seine Mail-Einstellungen zeigen auf das eigene Test-Postfach",
            IPAddress.IsLoopback(IPAddress.Parse(lab.BaseAddress.Host)) && lab.MailSettings["Smtp:Host"] == IPAddress.Loopback.ToString()
            && lab.MailSettings["Smtp:Port"] == lab.Mailbox.Port.ToString(CultureInfo.InvariantCulture) && lab.Mailbox.Port != Store.Mailbox!.Port && lab.Mailbox.Messages.Count == 0,
            $"Host={lab.BaseAddress}, Smtp={lab.MailSettings["Smtp:Host"]}:{lab.MailSettings["Smtp:Port"]}");
        var password = await lab.OnHost(services => Task.FromResult(services.GetRequiredService<IOptions<IdentityOptions>>().Value.Password));
        checks.That("P5-K2", "Die Passwortregel der Anzeige entspricht den Regeln, die Identity anwendet: 6 Zeichen, Groß- und Kleinbuchstabe, Ziffer, Sonderzeichen",
            password is { RequiredLength: 6, RequireUppercase: true, RequireLowercase: true, RequireDigit: true, RequireNonAlphanumeric: true }
            && AccountFeedback.PasswordRule == "Das Passwort braucht mindestens 6 Zeichen, je einen Groß- und Kleinbuchstaben, eine Ziffer und ein Sonderzeichen."
            && !File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "Program.cs")).Contains("IdentityOptions"),
            $"Länge={password.RequiredLength}, Groß={password.RequireUppercase}, Klein={password.RequireLowercase}, Ziffer={password.RequireDigit}, Sonderzeichen={password.RequireNonAlphanumeric}");
    }

    // ---- Beispiele P5-E1 bis P5-E6 ----

    public static async Task E1_SignInLeadsToRequestedPage(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: Niemand ist angemeldet, das Konto orga@beispiel.de ist bestätigt.
        var account = await lab.Account(Orga);
        checks.That("P5-E1", "Gegeben: Niemand ist angemeldet, das Konto orga@beispiel.de ist bestätigt",
            account is { EmailConfirmed: true } && await browser.SignedInAs() is null, $"bestätigt={account?.EmailConfirmed}");

        // Wenn: Jemand ruft die Seite der Abholungen auf ...
        var page = await browser.Load("registrations");
        checks.That("P5-E1", "Zuerst erscheint die Anmeldeseite, nicht die Abholungen",
            page.PageShown<Login>() && !page.PageShown<Registrations>() && page.Headings().SequenceEqual(["Anmelden"]) && browser.History.SequenceEqual(["registrations", "Login?redirectUrl=registrations"]),
            $"Überschriften={Show(page.Headings())}, Seitenaufrufe={Show(browser.History)}");

        // ... und meldet sich dort mit orga@beispiel.de und dem richtigen Passwort an.
        await SubmitSignIn(page, Orga, Tanne);
        checks.That("P5-E1", "Die Anmeldung gelingt und führt mit einem vollständigen Seitenwechsel zur gewünschten Seite",
            page.Alert() is null && page.Nav.Navigations.SequenceEqual([(lab.Address("registrations"), true)]), $"Meldung={page.Alert()}, Navigationen={Show(page.Nav.Navigations.Select(n => n.ToString()))}");

        page = await browser.Follow();
        checks.That("P5-E1", "Nach der Anmeldung erscheint die Seite der Abholungen",
            page.PageShown<Registrations>() && !page.PageShown<Login>() && page.Headings().SequenceEqual(["Abholungen"]) && PageText(page).Contains("4 Abholungen") && StockNames.All(PageText(page).Contains),
            $"Überschriften={Show(page.Headings())}, Seitenaufrufe={Show(browser.History)}, gezeigte Namen des Testbestands={Show(StockNames.Where(PageText(page).Contains))}");
        checks.That("P5-K1", "P5-E1: Die Sitzung gehört dem angemeldeten Konto; im Rahmen steht sein Konto-Menü",
            await browser.SignedInAs() == Orga && page.Tree().ById("account-toggle")?.Attr("aria-label") == $"Konto {Orga}", $"Konto={page.Tree().ById("account-toggle")?.Attr("aria-label")}");
        checks.That("P5-K1", "P5-E1: Weder E-Mail noch Passwort stehen in einer Adresse",
            browser.History.All(a => !a.Contains("beispiel") && !a.Contains(Tanne)), Show(browser.History));
        checks.That("P5-E1", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E2_WrongPasswordKeepsEmail(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: die Anmeldeseite.
        var page = await browser.Load("login");
        checks.That("P5-E2", "Gegeben: die Anmeldeseite", page.PageShown<Login>() && page.Headings().SequenceEqual(["Anmelden"]) && page.Alert() is null, Show(page.Headings()));

        // Wenn: Jemand gibt orga@beispiel.de mit falschem Passwort ein und klickt „Anmelden“.
        await SubmitSignIn(page, Orga, Kiefer);

        checks.That("P5-E2", "Die Seite zeigt „E-Mail oder Passwort stimmt nicht.“", page.PageShown<Login>() && page.Alert() == "E-Mail oder Passwort stimmt nicht.", $"Meldung: {page.Alert() ?? "keine"}");
        checks.That("P5-E2", "Die E-Mail steht noch im Feld", page.Value("userName") == Orga, $"E-Mail-Feld: „{page.Value("userName")}“");
        checks.That("P5-K1", "P5-E2: Das Passwortfeld ist geleert, der Fokus steht darin, und die Seite bleibt ohne Navigation",
            page.Value("password") == "" && page.Js.LastFocus == "f-password" && page.Nav.Navigations.Count == 0, $"Fokus={page.Js.LastFocus}, Navigationen={page.Nav.Navigations.Count}");
        checks.That("P5-K1", "P5-E2: Niemand ist angemeldet, und die Seite zeigt keinen Text des Servers", await browser.SignedInAs() is null && ServerWordsOn(page).Count == 0, Show(ServerWordsOn(page)));
        checks.That("P5-E2", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E3_RegistrationSendsConfirmation(AccountLab lab, Checks checks, Browser browser)
    {
        // Gegeben: die Seite „Konto registrieren“, ein Test-Postfach statt echtem E-Mail-Versand, noch kein Konto neu@beispiel.de.
        var page = await browser.Load("application-user/register");
        var before = lab.Mailbox.Messages.Count;
        checks.That("P5-E3", "Gegeben: die Seite „Konto registrieren“, das Test-Postfach und noch kein Konto neu@beispiel.de",
            page.PageShown<RegisterApplicationUser>() && page.Headings().SequenceEqual(["Konto registrieren"]) && await lab.Account(Neu) is null, Show(page.Headings()));

        // Wenn: Jemand registriert neu@beispiel.de mit zweimal demselben Passwort.
        await page.Type("email", Neu);
        await page.Type("password", Tanne);
        await page.Type("confirm", Tanne);
        await page.SubmitForm("Registrieren");

        checks.That("P5-E3", "Die Anmeldeseite zeigt „Konto angelegt. Bitte bestätigen Sie es über den Link in der E-Mail, dann können Sie sich anmelden.“",
            page.PageShown<Login>() && !page.PageShown<RegisterApplicationUser>()
            && page.StatusLines().SequenceEqual(["Konto angelegt. Bitte bestätigen Sie es über den Link in der E-Mail, dann können Sie sich anmelden."]) && page.Tree().ById("status")?.Attr("role") == "status",
            $"Überschriften={Show(page.Headings())}, Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}");
        var sent = MailSince(lab, before);
        checks.That("P5-E3", "Das Test-Postfach enthält genau eine E-Mail an neu@beispiel.de mit dem Betreff „Confirm your registration“",
            sent.Count == 1 && IsMail(sent[0], Neu, RegistrationSubject), Show(sent.Select(m => $"{string.Join(", ", m.To)}: {m.Subject}")));
        var account = await lab.Account(Neu);
        checks.That("P5-E3", "Das Konto ist angelegt und noch nicht bestätigt", account is { EmailConfirmed: false, Email: Neu }, account is null ? "kein Konto" : $"bestätigt={account.EmailConfirmed}");
        checks.That("P5-K2", "P5-E3: Der Weg zur Anmeldeseite trägt nur den festen Hinweiswert in der Adresse, weder E-Mail noch Passwort",
            page.Nav.Navigations.SequenceEqual([(lab.Address("login?info=registered"), false)]), Show(page.Nav.Navigations.Select(n => n.ToString())));
        checks.That("P5-E3", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    /// <summary>Setzt P5-E3 in derselben Sitzung fort: Die Anmeldeseite steht nach der Registrierung offen.</summary>
    public static async Task E4_UnconfirmedAccountIsRejected(AccountLab lab, Checks checks, Browser browser)
    {
        // Gegeben: das eben registrierte, noch nicht bestätigte Konto neu@beispiel.de.
        var page = browser.Page;
        var account = await lab.Account(Neu);
        checks.That("P5-E4", "Gegeben: das eben registrierte, noch nicht bestätigte Konto neu@beispiel.de", account is { EmailConfirmed: false } && page.PageShown<Login>(), $"bestätigt={account?.EmailConfirmed}");

        // Wenn: Jemand meldet sich mit neu@beispiel.de und dem bei der Registrierung gewählten Passwort an.
        await SubmitSignIn(page, Neu, Tanne);

        checks.That("P5-E4", "Die Anmeldeseite zeigt „Ihr Konto ist noch nicht bestätigt. Bitte öffnen Sie zuerst den Link in der E-Mail.“",
            page.PageShown<Login>() && page.Alert() == "Ihr Konto ist noch nicht bestätigt. Bitte öffnen Sie zuerst den Link in der E-Mail.", $"Meldung: {page.Alert() ?? "keine"}");
        checks.That("P5-E4", "Die E-Mail steht noch im Feld", page.Value("userName") == Neu && page.Value("password") == "", $"E-Mail-Feld: „{page.Value("userName")}“");
        var noNavigation = !page.Nav.Navigations.Any(n => n.ForceLoad);
        var nobody = await browser.SignedInAs() is null;
        page = await browser.Load("registrations");
        checks.That("P5-E4", "Niemand ist angemeldet: Die Abholungen führen weiter zur Anmeldeseite",
            noNavigation && nobody && page.PageShown<Login>() && !page.PageShown<Registrations>(), $"Navigation={!noNavigation}, angemeldet={!nobody}, Überschriften={Show(page.Headings())}");
        checks.That("P5-E4", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E5_PasswordRequestSendsLink(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: die Seite „Passwort vergessen“, das bestätigte Konto orga@beispiel.de, ein Test-Postfach.
        var page = await browser.Load("forgot-password");
        var before = lab.Mailbox.Messages.Count;
        checks.That("P5-E5", "Gegeben: die Seite „Passwort vergessen“, das bestätigte Konto orga@beispiel.de und das Test-Postfach",
            page.PageShown<ResetPassword>() && page.Headings().SequenceEqual(["Passwort vergessen"]) && await lab.Account(Orga) is { EmailConfirmed: true }, Show(page.Headings()));

        // Wenn: Jemand gibt orga@beispiel.de ein und klickt „Neues Passwort anfordern“.
        await page.Type("email", Orga);
        await page.SubmitForm("Neues Passwort anfordern");

        checks.That("P5-E5", "Die Anmeldeseite zeigt den neutralen Hinweis auf die E-Mail mit dem Bestätigungslink",
            page.PageShown<Login>() && page.Tree().ById("status")?.Attr("role") == "status" && page.StatusLines().SequenceEqual(
                ["Wenn es zu dieser E-Mail ein Konto gibt, kommt gleich eine E-Mail mit einem Bestätigungslink. Nach der Bestätigung bekommen Sie ein neues Passwort per E-Mail."]),
            $"Überschriften={Show(page.Headings())}, Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}");
        var sent = MailSince(lab, before);
        checks.That("P5-E5", "Das Test-Postfach enthält genau eine E-Mail an orga@beispiel.de mit dem Betreff „Confirm your password reset“",
            sent.Count == 1 && IsMail(sent[0], Orga, ResetSubject), Show(sent.Select(m => $"{string.Join(", ", m.To)}: {m.Subject}")));
        var stillValid = await TrySignIn(lab, Orga, Tanne);
        checks.That("P5-E5", "Das bisherige Passwort gilt weiter", stillValid.SignedIn, $"Meldung: {stillValid.Error}");
        checks.That("P5-K2", "P5-E5: Der Weg zur Anmeldeseite trägt nur den festen Hinweiswert in der Adresse, nicht die E-Mail",
            page.Nav.Navigations.SequenceEqual([(lab.Address("login?info=reset-requested"), false)]), Show(page.Nav.Navigations.Select(n => n.ToString())));
        checks.That("P5-E5", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E6_PasswordRequestWithoutEmail(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: die Seite „Passwort vergessen“.
        var page = await browser.Load("forgot-password");
        var before = lab.Mailbox.Messages.Count;
        checks.That("P5-E6", "Gegeben: die Seite „Passwort vergessen“ mit leerem Feld", page.PageShown<ResetPassword>() && page.Value("email") == "", page.Value("email"));

        // Wenn: Jemand klickt „Neues Passwort anfordern“ ohne E-Mail.
        await page.SubmitForm("Neues Passwort anfordern");

        var field = page.Field("email");
        checks.That("P5-E6", "Am Feld steht „Bitte E-Mail angeben.“",
            page.ErrorAt("email") == "Bitte E-Mail angeben." && page.LabelOf("f-email") == "E-Mail" && field.Attr("aria-invalid") == "true"
            && (field.Attr("aria-describedby") ?? string.Empty).Split(' ').Contains("f-email-err"), $"Meldung: {page.ErrorAt("email") ?? "keine"}, Beschriftung: {page.LabelOf("f-email")}");
        checks.That("P5-E6", "Es wird keine E-Mail verschickt, und die Seite bleibt stehen",
            MailSince(lab, before).Count == 0 && page.PageShown<ResetPassword>() && page.Nav.Navigations.Count == 0, $"E-Mails={MailSince(lab, before).Count}, Navigationen={page.Nav.Navigations.Count}");
        checks.That("P5-K5", "P5-E6: Die Fehlerliste meldet sich als Alarm, und der Fokus geht ins fehlerhafte Feld",
            page.Alert() == "Bitte eine Angabe prüfen. E-Mail: Bitte E-Mail angeben." && page.Js.LastFocus == "f-email", $"Alarm={page.Alert()}, Fokus={page.Js.LastFocus}");
        checks.That("P5-E6", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    // ---- P5-K1: Regeln der Anmeldung ----

    private static async Task SignInRules(AccountLab lab, Checks checks)
    {
        // Ein Benutzername ohne E-Mail-Form meldet sich über denselben Weg an: Das Formular prüft nur „nicht leer“.
        // Gegeben: Zum Testbestand kommt für diesen Fall ein bestätigtes Konto ohne „@“ hinzu.
        await lab.OnHost(async services =>
        {
            Ensure(await services.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(new ApplicationUser { UserName = Leitung, Email = Leitung, EmailConfirmed = true }, Tanne));
            return 0;
        });
        await using (var browser = new Browser(lab))
        {
            var page = await browser.Load("login");
            var form = page.Tree().All(n => n.Name == "form").Single();
            checks.That("P5-K1", "Das Anmeldeformular trägt novalidate; das E-Mail-Feld hat autocomplete username, das Passwortfeld current-password",
                form.Attributes.ContainsKey("novalidate") && page.Field("userName").Attr("autocomplete") == "username" && page.Field("password").Attr("autocomplete") == "current-password",
                $"novalidate={form.Attributes.ContainsKey("novalidate")}, autocomplete={page.Field("userName").Attr("autocomplete")}/{page.Field("password").Attr("autocomplete")}");
            checks.That("P5-K5", "Beim Öffnen der Anmeldeseite geht der Fokus ins Feld E-Mail", page.Js.FocusCalls.SequenceEqual(["f-userName"]), Show(page.Js.FocusCalls));

            await SubmitSignIn(page, Leitung, Tanne);
            checks.That("P5-K1", "Ein bestätigtes Konto mit einem Benutzernamen ohne „@“ meldet sich über den echten Anmeldeweg an; ohne Rücksprungadresse führt die Anmeldung zum Start",
                page.Alert() is null && page.Nav.Navigations.SequenceEqual([(lab.BaseAddress.ToString(), true)]) && await browser.SignedInAs() == Leitung,
                $"Meldung={page.Alert()}, Navigationen={Show(page.Nav.Navigations.Select(n => n.ToString()))}");
        }

        await using (var browser = new Browser(lab))
        {
            // Leere Felder: Meldungen am Feld, keine Anfrage an den Server.
            var page = await browser.Load("login");
            await page.SubmitForm("Anmelden");
            checks.That("P5-K1", "Ohne Angaben stehen „Bitte E-Mail angeben.“ und „Bitte Passwort angeben.“ am Feld, und es geht keine Anmeldeanfrage hinaus",
                page.ErrorAt("userName") == "Bitte E-Mail angeben." && page.ErrorAt("password") == "Bitte Passwort angeben." && page.LabelOf("f-userName") == "E-Mail" && page.LabelOf("f-password") == "Passwort"
                && page.Js.SignInCalls == 0 && page.Js.LastFocus == "f-userName", $"{page.ErrorAt("userName")} | {page.ErrorAt("password")} | Anfragen={page.Js.SignInCalls}");

            await page.Type("userName", "ohne-at-und-ohne-konto");
            await page.Type("password", Kiefer);
            await page.SubmitForm("Anmelden");
            checks.That("P5-K1", "Ein unbekannter Name ohne „@“ wird nicht am Format abgewiesen, sondern vom Server: „E-Mail oder Passwort stimmt nicht.“",
                page.Js.SignInCalls == 1 && page.Alert() == AccountFeedback.WrongCredentials && page.ErrorAt("userName") is null, $"Anfragen={page.Js.SignInCalls}, Meldung={page.Alert()}");

            // Antwortet die Browserfunktion nicht, steht die allgemeine Meldung da; das Passwort bleibt nicht im Formular.
            page.Js.SignIn = null;
            await SubmitSignIn(page, Orga, Tanne);
            checks.That("P5-K1", "Ohne Antwort auf die Anmeldeanfrage steht „Die Anmeldung hat nicht geklappt. Bitte versuchen Sie es noch einmal.“; E-Mail bleibt, Passwort ist leer",
                page.Alert() == "Die Anmeldung hat nicht geklappt. Bitte versuchen Sie es noch einmal." && page.Value("userName") == Orga && page.Value("password") == "" && page.Nav.Navigations.Count == 0, $"Meldung={page.Alert()}");

            // Die Adresse ist Eingabe: bekannte Werte des Controllers werden deutsche Meldungen, alles andere erscheint nicht.
            page = await browser.Load("login?error=" + Uri.EscapeDataString("Invalid user or password") + "&redirectUrl=registrations");
            checks.That("P5-K1", "Die Rückmeldung des Controllers in der Adresse (Absenden ohne Verbindung) wird zur deutschen Meldung, die Rücksprungadresse bleibt",
                page.Alert() == AccountFeedback.WrongCredentials && page.Value("redirectUrl") == "registrations" && ServerWordsOn(page).Count == 0, $"Meldung={page.Alert()}, Ziel={page.Value("redirectUrl")}");
            page = await browser.Load("login?error=" + Uri.EscapeDataString("Frei gewählter Text 4711 <b>fett</b>"));
            checks.That("P5-K1", "Ein unbekannter Fehlerwert zeigt die allgemeine Meldung; der frei gewählte Text aus der Adresse erscheint nicht auf der Seite",
                page.Alert() == AccountFeedback.SignInFailed && !PageText(page).Contains("4711") && !PageText(page).Contains("fett"), $"Meldung={page.Alert()}");
            page = await browser.Load("login?info=" + Uri.EscapeDataString("Frei gewählter Hinweis 4712"));
            checks.That("P5-K1", "Ein unbekannter Hinweiswert zeigt nichts", page.Alert() is null && page.StatusLines().Count == 0 && !PageText(page).Contains("4712"), $"Statusausgabe={Show(page.StatusLines())}");
        }
    }

    /// <summary>Die Rücksprungadresse mit Querystring bleibt über Fehlversuch und Seitenwechsel erhalten; fremde Ziele führen zum Start.</summary>
    private static async Task ReturnAddress(AccountLab lab, Checks checks)
    {
        var pickupId = await Store.Query(lab.Ui, db => db.Registrations.Where(r => r.Customer == "Jonas Muster").Select(r => r.Id).SingleAsync());
        var target = $"registrations?saved={pickupId}";
        var escaped = Uri.EscapeDataString(target);

        await using (var browser = new Browser(lab))
        {
            var page = await browser.Load(target);
            var kept = new List<string> { page.Value("redirectUrl") };
            await SubmitSignIn(page, Orga, Kiefer);
            kept.Add(page.Value("redirectUrl"));
            var links = page.Tree().All(n => n.Name == "a").Select(a => a.Attr("href")).ToList();
            await page.FollowLink("Konto registrieren");
            var onRegistration = page.PageShown<RegisterApplicationUser>() && page.Tree().All(n => n.Name == "a" && n.HasClass("ctm-login-back")).Single().Attr("href") == $"login?redirectUrl={escaped}";
            await page.FollowLink("Zur Anmeldung");
            kept.Add(page.Value("redirectUrl"));
            await page.FollowLink("Passwort vergessen?");
            var onRequest = page.PageShown<ResetPassword>() && page.Tree().All(n => n.Name == "a" && n.HasClass("ctm-login-back")).Single().Attr("href") == $"login?redirectUrl={escaped}";
            await page.FollowLink("Zur Anmeldung");
            kept.Add(page.Value("redirectUrl"));
            checks.That("P5-K1", "Ein Ziel mit Querystring bleibt nach einem Fehlversuch und nach dem Wechsel zu Registrierung und Passwortanfrage und zurück erhalten",
                browser.History.SequenceEqual([target, $"Login?redirectUrl={escaped}"]) && kept.All(k => k == target) && onRegistration && onRequest && page.PageShown<Login>()
                && links.Contains($"application-user/register?redirectUrl={escaped}") && links.Contains($"forgot-password?redirectUrl={escaped}"),
                $"Seitenaufrufe={Show(browser.History)}, Ziel im Formular={Show(kept)}, Registrierung={onRegistration}, Passwortanfrage={onRequest}");

            await SubmitSignIn(page, Orga, Tanne);
            var navigations = page.Nav.Navigations.Where(n => n.ForceLoad).ToList();
            page = await browser.Follow();
            checks.That("P5-K1", "Nach der Anmeldung wird genau dieses Ziel angesteuert; die Liste liest ihren Querystring und meldet die Abholung",
                navigations.SequenceEqual([(lab.Address(target), true)]) && page.PageShown<Registrations>()
                && page.StatusLines().FirstOrDefault() == "Abholung gespeichert: Jonas Muster, Eichenstraße 12. Sie steht auf Tour Nord.",
                $"Navigationen={Show(navigations.Select(n => n.ToString()))}, Statusausgabe={Show(page.StatusLines())}");
        }

        await using (var browser = new Browser(lab))
        {
            var page = await browser.Load("login?redirectUrl=" + Uri.EscapeDataString("https://fremd.example/start"));
            var offered = page.Value("redirectUrl");
            await SubmitSignIn(page, Orga, Tanne);
            checks.That("P5-K1", "Ein fremdes, absolutes Ziel wird nicht übernommen und nicht angesteuert: Die Anmeldung führt zum Start",
                offered == "" && page.Nav.Navigations.SequenceEqual([(lab.BaseAddress.ToString(), true)]) && await browser.SignedInAs() == Orga
                && page.Tree().All(n => n.Name == "a").All(a => !(a.Attr("href") ?? string.Empty).Contains("fremd")),
                $"Ziel im Formular=„{offered}“, Navigationen={Show(page.Nav.Navigations.Select(n => n.ToString()))}");
        }

        var rejected = new[] { "https://fremd.example/start", "//fremd.example/start", "/\\fremd.example", "\\\\fremd.example", "javascript:alert(1)", "mailto:orga@beispiel.de", "/", "~/", "~//fremd.example", "~/\\fremd.example", "~/https://fremd.example/start", "", "  ", "registrations\r\nX: y" }
            .Where(value => AccountFeedback.LocalTarget(value) is not null).ToList();
        var accepted = new[] { ("registrations", "registrations"), ("/registrations", "registrations"), ("~/registrations?saved=a:b", "registrations?saved=a:b"), ("collection-tours/x1/registrations", "collection-tours/x1/registrations") }
            .Where(pair => AccountFeedback.LocalTarget(pair.Item1) != pair.Item2).Select(pair => pair.Item1).ToList();
        checks.That("P5-K1", "Rücksprungadresse: Nur Ziele innerhalb der App gelten; absolute Adressen, Schemata, Rückstriche und Steuerzeichen ergeben kein Ziel",
            rejected.Count == 0 && accepted.Count == 0, $"fälschlich angenommen={Show(rejected)}, fälschlich abgelehnt={Show(accepted)}");
    }

    private static async Task NativeSignInReturnAddress(AccountLab lab, Checks checks)
    {
        foreach (var (target, heading) in new[] { ("registrations?filter=nord&saved=1", "Abholungen"), ("profile", "Profil"), ("more", "Mehr") })
        {
            await using var browser = new Browser(lab);
            var page = await browser.Load(target);
            var form = page.Tree().All(n => n.Name == "form").Single();
            var action = form.Attr("action")!;

            var fields = new Dictionary<string, string>
            {
                ["userName"] = Orga,
                ["password"] = Kiefer,
                ["redirectUrl"] = page.Value("redirectUrl")
            };
            checks.That("P5-K4", $"Ohne Anmeldung führt {target} zur Anmeldung mit dem Ziel im Formular",
                page.PageShown<Login>() && fields["redirectUrl"] == target && await browser.SignedInAs() is null, Show(browser.History));

            // Nativer POST: Der Browser lädt nach der Antwort ein neues Dokument, ohne Blazor-Interop.
            var rejected = await browser.Request(HttpMethod.Post, action, fields);
            page = await browser.Load(rejected.FinalAddress);
            checks.That("P5-K1", $"Nach nativem Fehlversuch bleibt {target} im Anmeldeformular",
                page.PageShown<Login>() && page.Alert() == "E-Mail oder Passwort stimmt nicht." && page.Value("redirectUrl") == target
                && page.Value("password") == "" && await browser.SignedInAs() is null,
                $"Ziel im Formular=„{page.Value("redirectUrl")}“, Meldung={page.Alert()}");

            fields["password"] = Tanne;
            fields["redirectUrl"] = page.Value("redirectUrl");
            var signedIn = await browser.Request(HttpMethod.Post, action, fields);
            page = await browser.Load(signedIn.FinalAddress);
            checks.That("P5-K1", $"Nach richtigem Passwort öffnet der native Versand genau {target}",
                signedIn.FinalAddress == target && await browser.SignedInAs() == Orga && page.Headings().SequenceEqual([heading]),
                $"Ziel={signedIn.FinalAddress}, Überschriften={Show(page.Headings())}");
        }
    }

    /// <summary>Die Bestätigungslinks der E-Mails führen wie bisher über den AccountController zur Anmeldeseite, jetzt mit deutscher Anzeige.</summary>
    private static async Task ConfirmationLinks(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var mail = lab.Mailbox.Messages.Single(m => IsMail(m, Neu, RegistrationSubject));
        var account = (await lab.Account(Neu))!;
        var link = Link(mail);
        checks.That("P5-K2", "Die Bestätigungsmail der Registrierung ist unverändert: Absender, Text und Link auf Account/ConfirmEmail mit Konto und Code",
            mail.Body == $"<a href=\"{link}\">Please confirm your registration</a>" && link.StartsWith(lab.Address("Account/ConfirmEmail") + $"?userId={account.Id}&code=", StringComparison.Ordinal), mail.Body.Length > 200 ? mail.Body[..200] : mail.Body);

        var page = await browser.Load($"Account/ConfirmEmail?userId={account.Id}&code=falsch");
        checks.That("P5-K1", "Ein ungültiger Bestätigungslink zeigt auf der Anmeldeseite „Der Bestätigungslink ist ungültig oder wurde schon verwendet.“",
            page.PageShown<Login>() && page.Alert() == "Der Bestätigungslink ist ungültig oder wurde schon verwendet." && ServerWordsOn(page).Count == 0 && await lab.Account(Neu) is { EmailConfirmed: false },
            $"Meldung={page.Alert()}, Serverwörter={Show(ServerWordsOn(page))}");
        page = await browser.Load("Account/ConfirmPasswordReset?userId=unbekannt&code=falsch");
        checks.That("P5-K1", "Ein Link zum Zurücksetzen mit unbekanntem Konto zeigt dieselbe deutsche Meldung",
            page.PageShown<Login>() && page.Alert() == AccountFeedback.ConfirmationLinkInvalid && ServerWordsOn(page).Count == 0, $"Meldung={page.Alert()}");

        page = await browser.Load(link);
        checks.That("P5-K1", "Der Bestätigungslink aus der E-Mail bestätigt das Konto; die Anmeldeseite zeigt „Ihr Konto ist bestätigt. Sie können sich jetzt anmelden.“",
            page.PageShown<Login>() && page.StatusLines().SequenceEqual(["Ihr Konto ist bestätigt. Sie können sich jetzt anmelden."]) && page.Alert() is null
            && ServerWordsOn(page).Count == 0 && !PageText(page).Contains("registration") && await lab.Account(Neu) is { EmailConfirmed: true },
            $"Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}");
        await SubmitSignIn(page, Neu, Tanne);
        checks.That("P5-K1", "Nach der Bestätigung gelingt die Anmeldung mit dem bei der Registrierung gewählten Passwort",
            page.Alert() is null && page.Nav.Navigations.Any(n => n.ForceLoad) && await browser.SignedInAs() == Neu, $"Meldung={page.Alert()}");
    }

    /// <summary>Ablehnungen der Registrierung: deutsche Meldung am Feld, kein Text des Servers, E-Mail bleibt, Passwortfelder leer.</summary>
    private static async Task RegistrationRejections(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var before = lab.Mailbox.Messages.Count;

        async Task<UiSession> Register(string email, string kennwort, string wiederholung)
        {
            var page = await browser.Load("application-user/register");
            await page.Type("email", email);
            await page.Type("password", kennwort);
            await page.Type("confirm", wiederholung);
            await page.SubmitForm("Registrieren");
            return page;
        }

        bool Stays(UiSession page, string email) =>
            page.PageShown<RegisterApplicationUser>() && page.Nav.Navigations.Count == 0 && page.Value("email") == email && page.Value("password") == "" && page.Value("confirm") == "" && ServerWordsOn(page).Count == 0;

        var page = await Register(Orga, Tanne, Tanne);
        checks.That("P5-K2", "Registrierung mit vorhandenem Konto: am Feld E-Mail steht „Diese E-Mail hat schon ein Konto.“, kein Text des Servers, E-Mail bleibt, Passwortfelder leer",
            page.ErrorAt("email") == "Diese E-Mail hat schon ein Konto." && page.Field("email").Attr("aria-invalid") == "true" && Stays(page, Orga) && page.Js.LastFocus == "f-email",
            $"Meldung={page.ErrorAt("email")}, Serverwörter={Show(ServerWordsOn(page))}, Felder=„{page.Value("email")}“/„{page.Value("password")}“/„{page.Value("confirm")}“");

        page = await Register("schwach@beispiel.de", ZuEinfach, ZuEinfach);
        checks.That("P5-K2", "Registrierung mit zu einfachem Passwort: am Passwortfeld steht die Passwortregel, kein Text des Servers, kein Konto",
            page.ErrorAt("password") == AccountFeedback.PasswordRule && page.Field("password").Attr("aria-invalid") == "true" && Stays(page, "schwach@beispiel.de") && await lab.Account("schwach@beispiel.de") is null,
            $"Meldung={page.ErrorAt("password")}, Serverwörter={Show(ServerWordsOn(page))}");

        page = await Register("ohne-at", Tanne, Tanne);
        checks.That("P5-K2", "Registrierung ohne gültige E-Mail: am Feld steht „Bitte eine gültige E-Mail angeben.“, kein Konto",
            page.ErrorAt("email") == "Bitte eine gültige E-Mail angeben." && Stays(page, "ohne-at") && await lab.Account("ohne-at") is null, $"Meldung={page.ErrorAt("email")}");

        page = await Register("anders@beispiel.de", Tanne, Fichte);
        checks.That("P5-K2", "Registrierung mit abweichender Wiederholung: an „Passwort wiederholen“ steht „Die Passwörter stimmen nicht überein.“, kein Konto",
            page.ErrorAt("confirm") == "Die Passwörter stimmen nicht überein." && page.LabelOf("f-confirm") == "Passwort wiederholen" && Stays(page, "anders@beispiel.de") && await lab.Account("anders@beispiel.de") is null,
            $"Meldung={page.ErrorAt("confirm")}");

        page = await browser.Load("application-user/register");
        await page.SubmitForm("Registrieren");
        checks.That("P5-K2", "Registrierung ohne Angaben: drei Pflichtmeldungen am Feld, die Fehlerliste nennt sie als Alarm",
            page.ErrorAt("email") == "Bitte E-Mail angeben." && page.ErrorAt("password") == "Bitte Passwort angeben." && page.ErrorAt("confirm") == "Bitte Passwort wiederholen."
            && page.Alert() == "Bitte 3 Angaben prüfen. E-Mail: Bitte E-Mail angeben. Passwort: Bitte Passwort angeben. Passwort wiederholen: Bitte Passwort wiederholen.",
            $"{page.ErrorAt("email")} | {page.ErrorAt("password")} | {page.ErrorAt("confirm")} | {page.Alert()}");

        checks.That("P5-K2", "Keine abgelehnte Registrierung verschickt eine E-Mail", MailSince(lab, before).Count == 0, $"E-Mails={MailSince(lab, before).Count}");
    }

    private static async Task PasswordRequestForUnknownAddress(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var before = lab.Mailbox.Messages.Count;
        var page = await browser.Load("forgot-password");
        await page.Type("email", "niemand@beispiel.de");
        await page.SubmitForm("Neues Passwort anfordern");
        checks.That("P5-K2", "Passwortanfrage mit unbekannter Adresse: dieselbe neutrale Anzeige wie bei einem vorhandenen Konto, und das Postfach bleibt leer",
            page.PageShown<Login>() && page.StatusLines().SequenceEqual([AccountFeedback.ResetRequested]) && page.Alert() is null && ServerWordsOn(page).Count == 0
            && page.Nav.Navigations.SequenceEqual([(lab.Address("login?info=reset-requested"), false)]) && MailSince(lab, before).Count == 0,
            $"Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}, E-Mails={MailSince(lab, before).Count}");
    }

    /// <summary>Der Link der Passwortanfrage setzt wie bisher zurück und löst die Folge-E-Mail mit dem neuen Passwort aus.</summary>
    private static async Task PasswordResetLink(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var before = lab.Mailbox.Messages.Count;
        var page = await browser.Load("forgot-password");
        await page.Type("email", Annahme);
        await page.SubmitForm("Neues Passwort anfordern");
        var request = MailSince(lab, before).SingleOrDefault(m => IsMail(m, Annahme, ResetSubject));
        var link = request is null ? string.Empty : Link(request);
        var account = (await lab.Account(Annahme))!;
        checks.That("P5-K2", "Die E-Mail der Passwortanfrage ist unverändert: Text und Link auf Account/ConfirmPasswordReset mit Konto und Code",
            request is not null && request.Body == $"<a href=\"{link}\">Please confirm your password reset.</a>" && link.StartsWith(lab.Address("Account/ConfirmPasswordReset") + $"?userId={account.Id}&code=", StringComparison.Ordinal),
            request is null ? "keine E-Mail" : request.Body.Length > 200 ? request.Body[..200] : request.Body);
        if (request is null) return;

        before = lab.Mailbox.Messages.Count;
        page = await browser.Load(link);
        var followUp = MailSince(lab, before);
        var sentPassword = followUp.Count == 1 ? Regex.Match(followUp[0].Body, "^<p>Your new password is: (.+)</p><p>Please change it after login.</p>$").Groups[1].Value : string.Empty;
        checks.That("P5-K2", "Nach dem Bestätigungslink zeigt die Anmeldeseite „Ihr Passwort wurde zurückgesetzt. Sie bekommen gleich eine E-Mail mit dem neuen Passwort.“",
            page.PageShown<Login>() && page.StatusLines().SequenceEqual(["Ihr Passwort wurde zurückgesetzt. Sie bekommen gleich eine E-Mail mit dem neuen Passwort."]) && page.Alert() is null && ServerWordsOn(page).Count == 0 && !PageText(page).Contains("successful"),
            $"Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}");
        checks.That("P5-K2", "Die Folge-E-Mail „New password“ geht wie bisher an das Konto und nennt das neue Passwort",
            followUp.Count == 1 && IsMail(followUp[0], Annahme, "New password") && sentPassword.Length >= 8, Show(followUp.Select(m => $"{string.Join(", ", m.To)}: {m.Subject}")));
        var withNew = await TrySignIn(lab, Annahme, sentPassword);
        var withOld = await TrySignIn(lab, Annahme, Tanne);
        checks.That("P5-K2", "Danach gelingt die Anmeldung mit dem Passwort aus der E-Mail und nicht mehr mit dem bisherigen",
            withNew.SignedIn && !withOld.SignedIn && withOld.Error == AccountFeedback.WrongCredentials, $"neu={withNew.SignedIn} ({withNew.Error}), bisher={withOld.SignedIn} ({withOld.Error})");
    }

    /// <summary>Scheitert der Versand, steht die deutsche Meldung als Alarm da; der Text des Servers erscheint nicht.</summary>
    private static async Task MailFailure(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var page = await browser.Load("application-user/register");
        await page.Type("email", "versand@beispiel.de");
        await page.Type("password", Tanne);
        await page.Type("confirm", Tanne);
        await page.SubmitForm("Registrieren");
        checks.That("P5-K2", "Versandfehler bei der Registrierung: Alarm „Das hat nicht geklappt. Bitte versuchen Sie es später noch einmal oder wenden Sie sich an die Orga.“, kein Text des Servers, E-Mail bleibt, Passwortfelder leer",
            page.PageShown<RegisterApplicationUser>() && page.Alert() == "Das hat nicht geklappt. Bitte versuchen Sie es später noch einmal oder wenden Sie sich an die Orga." && ServerWordsOn(page).Count == 0
            && page.Value("email") == "versand@beispiel.de" && page.Value("password") == "" && page.Value("confirm") == "" && page.Nav.Navigations.Count == 0 && page.Js.LastFocus == "err-summary",
            $"Alarm={page.Alert()}, Serverwörter={Show(ServerWordsOn(page))}, Navigationen={page.Nav.Navigations.Count}");

        page = await browser.Load("forgot-password");
        await page.Type("email", Orga);
        await page.SubmitForm("Neues Passwort anfordern");
        checks.That("P5-K2", "Versandfehler bei der Passwortanfrage: derselbe Alarm, kein Text des Servers, die Seite bleibt mit der E-Mail stehen",
            page.PageShown<ResetPassword>() && page.Alert() == AccountFeedback.RequestFailed && ServerWordsOn(page).Count == 0 && page.Value("email") == Orga && page.Nav.Navigations.Count == 0,
            $"Alarm={page.Alert()}, Serverwörter={Show(ServerWordsOn(page))}");
        checks.That("P5-K2", "Versandfehler: Im Test-Postfach ist nichts angekommen", lab.Mailbox.Messages.Count == 0 && lab.MailSettings["Smtp:Port"] != lab.Mailbox.Port.ToString(CultureInfo.InvariantCulture), $"E-Mails={lab.Mailbox.Messages.Count}");
    }

    // ---- Beispiele P5-E7 bis P5-E9 ----

    public static async Task E7_DifferentRepetitionKeepsPassword(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: die Profilseite von orga@beispiel.de.
        var page = await SignIn(browser, "profile", Orga, Tanne);
        checks.That("P5-E7", "Gegeben: die Profilseite von orga@beispiel.de",
            page.PageShown<Profile>() && page.Headings().SequenceEqual(["Profil"]) && page.Tree().ById("profile-email")?.Text().Trim() == Orga, $"Überschriften={Show(page.Headings())}");

        // Wenn: Die Orga gibt ein neues Passwort und eine abweichende Wiederholung ein und klickt „Passwort ändern“.
        await page.Type("newPassword", Fichte);
        await page.Type("confirmPassword", Linde);
        await page.SubmitForm("Passwort ändern");

        var field = page.Field("confirmPassword");
        checks.That("P5-E7", "An „Neues Passwort wiederholen“ steht „Die Passwörter stimmen nicht überein.“",
            page.ErrorAt("confirmPassword") == "Die Passwörter stimmen nicht überein." && page.LabelOf("f-confirmPassword") == "Neues Passwort wiederholen" && field.Attr("aria-invalid") == "true"
            && (field.Attr("aria-describedby") ?? string.Empty).Split(' ').Contains("f-confirmPassword-err"), $"Meldung: {page.ErrorAt("confirmPassword") ?? "keine"}");
        var withOld = await TrySignIn(lab, Orga, Tanne);
        var withNew = await TrySignIn(lab, Orga, Fichte);
        checks.That("P5-E7", "Das Passwort ist unverändert: Die Anmeldung gelingt mit dem bisherigen und nicht mit dem eingegebenen neuen",
            withOld.SignedIn && !withNew.SignedIn && page.StatusLines().Count == 0, $"bisher={withOld.SignedIn}, neu={withNew.SignedIn}, Statusausgabe={Show(page.StatusLines())}");
        checks.That("P5-E7", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E8_PasswordChange(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: die Profilseite von orga@beispiel.de.
        var page = await SignIn(browser, "profile", Orga, Tanne);
        checks.That("P5-E8", "Gegeben: die Profilseite von orga@beispiel.de", page.PageShown<Profile>() && page.Tree().ById("profile-email")?.Text().Trim() == Orga, Show(page.Headings()));

        // Wenn: Die Orga gibt das richtige bisherige Passwort und zweimal dasselbe neue ein und klickt „Passwort ändern“.
        await page.Type("oldPassword", Tanne);
        await page.Type("newPassword", Fichte);
        await page.Type("confirmPassword", Fichte);
        await page.SubmitForm("Passwort ändern");

        var status = page.Tree().ById("status");
        checks.That("P5-E8", "Die Statusausgabe zeigt „Passwort geändert.“",
            page.StatusLines().SequenceEqual(["Passwort geändert."]) && status?.Attr("role") == "status" && page.Alert() is null && page.VisibleErrors().Count == 0,
            $"Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}, Feldmeldungen={Show(page.VisibleErrors())}");
        // Frische Sitzungen ohne Cookies: nur das neue Passwort meldet an.
        var withNew = await TrySignIn(lab, Orga, Fichte);
        var withOld = await TrySignIn(lab, Orga, Tanne);
        checks.That("P5-E8", "Die Anmeldung gelingt danach nur mit dem neuen Passwort",
            withNew.SignedIn && !withOld.SignedIn && withOld.Error == "E-Mail oder Passwort stimmt nicht.", $"neu={withNew.SignedIn} ({withNew.Error}), bisher={withOld.SignedIn} ({withOld.Error})");
        checks.That("P5-K3", "P5-E8: Nach der Änderung sind die drei Passwortfelder leer, und die Seite bleibt das Profil",
            page.PageShown<Profile>() && page.Value("oldPassword") == "" && page.Value("newPassword") == "" && page.Value("confirmPassword") == "" && page.Nav.Navigations.Count == 0, $"Navigationen={page.Nav.Navigations.Count}");
        checks.That("P5-E8", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E9_SignOutProtectsPages(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: orga@beispiel.de ist angemeldet.
        var page = await SignIn(browser, "registrations", Orga, Fichte);
        checks.That("P5-E9", "Gegeben: orga@beispiel.de ist angemeldet und sieht die Abholungen", page.PageShown<Registrations>() && await browser.SignedInAs() == Orga, Show(page.Headings()));

        // Wenn: Die Orga wählt im Konto-Menü „Abmelden“ ...
        await page.Click(page.Tree().ById("account-toggle")!);
        var signOut = page.Tree().ById("account-menu")!.All(n => n.Name == "button").Single();
        var menuOpen = !page.Tree().ById("account-menu")!.Attributes.ContainsKey("hidden");
        await page.Click(signOut);
        checks.That("P5-E9", "Im Konto-Menü steht „Abmelden“ und löst den vorhandenen Abmeldevorgang aus",
            menuOpen && signOut.Text().Trim() == "Abmelden" && page.Nav.Navigations.SequenceEqual([(lab.Address("Account/Logout"), true)]), Show(page.Nav.Navigations.Select(n => n.ToString())));
        page = await browser.Follow();
        var afterSignOut = (Login: page.PageShown<Login>(), Nobody: await browser.SignedInAs() is null);

        // ... und ruft danach die Seite der Abholungen auf.
        var calls = browser.History.Count;
        page = await browser.Load("registrations");
        checks.That("P5-E9", "Es erscheint die Anmeldeseite statt der Abholungen",
            afterSignOut.Login && afterSignOut.Nobody && page.PageShown<Login>() && !page.PageShown<Registrations>() && page.Headings().SequenceEqual(["Anmelden"])
            && browser.History.Skip(calls).SequenceEqual(["registrations", "Login?redirectUrl=registrations"]) && !StockNames.Any(PageText(page).Contains),
            $"nach dem Abmelden: Anmeldeseite={afterSignOut.Login}, niemand angemeldet={afterSignOut.Nobody}; Überschriften={Show(page.Headings())}, Seitenaufrufe={Show(browser.History.Skip(calls))}");
        checks.That("P5-E9", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    // ---- P5-K3: Profil und Abmelden ----

    private static async Task ProfileRejections(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var page = await SignIn(browser, "profile", Orga, Fichte);
        checks.That("P5-K3", "Das Profil zeigt über dem Formular E-Mail und Rollen des angemeldeten Kontos",
            page.Tree().ById("profile-email")?.Text().Trim() == Orga && page.Tree().ById("profile-roles")?.Text().Trim() == "Orga"
            && page.PageNode<Profile>().All(n => n.Name == "legend").Single().Text().Trim() == "Passwort ändern", $"{page.Tree().ById("profile-email")?.Text()} | {page.Tree().ById("profile-roles")?.Text()}");

        bool Cleared() => page.Value("oldPassword") == "" && page.Value("newPassword") == "" && page.Value("confirmPassword") == "";

        await page.SubmitForm("Passwort ändern");
        checks.That("P5-K3", "Profil ohne Angaben: drei Pflichtmeldungen am Feld, die Fehlerliste meldet sich als Alarm, der Fokus geht ins erste Feld",
            page.ErrorAt("oldPassword") == "Bitte bisheriges Passwort angeben." && page.ErrorAt("newPassword") == "Bitte neues Passwort angeben." && page.ErrorAt("confirmPassword") == "Bitte neues Passwort wiederholen."
            && page.Alert()?.StartsWith("Bitte 3 Angaben prüfen.", StringComparison.Ordinal) == true && page.Js.LastFocus == "f-oldPassword" && page.StatusLines().Count == 0,
            $"{page.ErrorAt("oldPassword")} | {page.ErrorAt("newPassword")} | {page.ErrorAt("confirmPassword")} | Fokus={page.Js.LastFocus}");

        await page.Type("oldPassword", Kiefer);
        await page.Type("newPassword", Linde);
        await page.Type("confirmPassword", Linde);
        await page.SubmitForm("Passwort ändern");
        checks.That("P5-K3", "Falsches bisheriges Passwort: am Feld „Bisheriges Passwort“ steht „Das bisherige Passwort stimmt nicht.“, kein Text des Servers, Passwortfelder leer",
            page.ErrorAt("oldPassword") == "Das bisherige Passwort stimmt nicht." && page.LabelOf("f-oldPassword") == "Bisheriges Passwort" && page.Field("oldPassword").Attr("aria-invalid") == "true"
            && ServerWordsOn(page).Count == 0 && Cleared() && page.StatusLines().Count == 0, $"Meldung={page.ErrorAt("oldPassword")}, Serverwörter={Show(ServerWordsOn(page))}");

        await page.Type("oldPassword", Fichte);
        await page.Type("newPassword", ZuEinfach);
        await page.Type("confirmPassword", ZuEinfach);
        await page.SubmitForm("Passwort ändern");
        checks.That("P5-K3", "Zu einfaches neues Passwort: am Feld „Neues Passwort“ steht die Passwortregel, kein Text des Servers, Passwortfelder leer",
            page.ErrorAt("newPassword") == AccountFeedback.PasswordRule && page.LabelOf("f-newPassword") == "Neues Passwort" && ServerWordsOn(page).Count == 0 && Cleared() && page.StatusLines().Count == 0,
            $"Meldung={page.ErrorAt("newPassword")}, Serverwörter={Show(ServerWordsOn(page))}");

        var unchanged = await TrySignIn(lab, Orga, Fichte);
        var rejected = new[] { await TrySignIn(lab, Orga, Linde), await TrySignIn(lab, Orga, ZuEinfach) };
        checks.That("P5-K3", "Nach den abgelehnten Änderungen gilt weiter das bisherige Passwort", unchanged.SignedIn && rejected.All(r => !r.SignedIn), $"bisher={unchanged.SignedIn}, abgelehnte={Show(rejected.Select(r => r.SignedIn.ToString()))}");
        checks.That("P5-K3", "Profil: Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    private static async Task SignOutFromMoreAndProfile(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var page = await SignIn(browser, "more", Orga, Fichte);
        var more = page.PageNode<More>();
        await page.Click(more.All(n => n.Name == "button" && n.Text().Trim() == "Abmelden").Single());
        var navigations = page.Nav.Navigations.ToList();
        page = await browser.Follow();
        checks.That("P5-K3", "„Abmelden“ unter „Mehr“ nutzt denselben Abmeldevorgang: Danach ist niemand angemeldet, und es erscheint die Anmeldeseite",
            navigations.SequenceEqual([(lab.Address("Account/Logout"), true)]) && page.PageShown<Login>() && await browser.SignedInAs() is null, Show(navigations.Select(n => n.ToString())));

        page = await SignIn(browser, "profile", Orga, Fichte);
        var button = page.PageNode<Profile>().All(n => n.Name == "button" && n.Text().Trim() == "Abmelden").Single();
        await page.Click(button);
        navigations = page.Nav.Navigations.ToList();
        page = await browser.Follow();
        var afterProfile = page.PageShown<Login>() && await browser.SignedInAs() is null;
        page = await browser.Load("profile");
        checks.That("P5-K3", "„Abmelden“ im Profil nutzt denselben Abmeldevorgang; das Profil verlangt danach wieder die Anmeldung",
            button.Attr("type") == "button" && navigations.SequenceEqual([(lab.Address("Account/Logout"), true)]) && afterProfile && page.PageShown<Login>() && !page.PageShown<Profile>(),
            Show(navigations.Select(n => n.ToString())));
    }

    // ---- P5-K4: Berechtigungen und Passwortfelder ----

    private static async Task ProtectedPages(AccountLab lab, Checks checks)
    {
        var pages = typeof(MainLayout).Assembly.GetTypes()
            .Select(t => (Type: t, Routes: t.GetCustomAttributes<RouteAttribute>().Select(r => r.Template).ToList()))
            .Where(p => p.Routes.Count > 0).ToList();
        var open = pages.Where(p => !p.Type.GetCustomAttributes<AuthorizeAttribute>().Any()).SelectMany(p => p.Routes).Order(StringComparer.Ordinal).ToList();
        checks.That("P5-K4", "Ohne Anmeldung erreichbar sind nur der QR-Einstieg, Anmeldung, Registrierung, „Passwort vergessen“ und /unauthorized; die Registrierung behält ihre Adresse",
            open.SequenceEqual(OpenAddresses) && typeof(RegisterApplicationUser).GetCustomAttributes<RouteAttribute>().Single().Template == "/application-user/register"
            && typeof(ResetPassword).GetCustomAttributes<RouteAttribute>().Single().Template == "/forgot-password" && typeof(Profile).GetCustomAttributes<AuthorizeAttribute>().Any(), Show(open));
        checks.That("P5-K4", "Anmeldung, Registrierung und „Passwort vergessen“ nutzen das Layout der Anmeldung, nicht den Arbeitsrahmen",
            new[] { typeof(Login), typeof(RegisterApplicationUser), typeof(ResetPassword) }.All(t => t.GetCustomAttribute<LayoutAttribute>()?.LayoutType == typeof(LoginLayout)), "LayoutAttribute weicht ab");

        // Jede geschützte Seite der App, ohne Anmeldung über den Router aufgerufen, führt zur Anmeldeseite.
        var protectedRoutes = pages.Where(p => p.Type.GetCustomAttributes<AuthorizeAttribute>().Any()).SelectMany(p => p.Routes).Order(StringComparer.Ordinal).ToList();
        var reachable = new List<string>();
        await using (var anonymous = new Browser(lab))
        {
            foreach (var route in protectedRoutes)
            {
                var address = Regex.Replace(route.TrimStart('/'), @"\{[^}]+\}", "x1");
                var page = await anonymous.Load(address);
                var last = anonymous.History[^1];
                if (!page.PageShown<Login>() || !last.StartsWith("Login", StringComparison.Ordinal) || page.Tree().ById("account-menu") is not null || page.Errors.Count > 0)
                    reachable.Add($"{route} -> {last} {Show(page.Headings())}");
            }
            checks.That("P5-K4", $"Alle {protectedRoutes.Count} geschützten Adressen der App führen ohne Anmeldung zur Anmeldeseite", reachable.Count == 0 && protectedRoutes.Count >= 24, Show(reachable));

            var users = await anonymous.Request(HttpMethod.Get, "odata/Identity/ApplicationUsers");
            var change = await anonymous.Request(HttpMethod.Post, "Account/ChangePassword", new() { ["oldPassword"] = Fichte, ["newPassword"] = Linde });
            var stillValid = await TrySignIn(lab, Orga, Fichte);
            checks.That("P5-K4", "Die Schnittstellen bleiben geschützt: Kontenliste und Passwortänderung leiten ohne Anmeldung zur Anmeldeseite und tun nichts",
                users.FinalAddress.StartsWith("Login?redirectUrl=", StringComparison.Ordinal) && !users.Body.Contains("beispiel.de") && change.FinalAddress.StartsWith("Login?redirectUrl=", StringComparison.Ordinal) && stillValid.SignedIn,
                $"Konten -> {users.FinalAddress}, Passwortänderung -> {change.FinalAddress}, Passwort unverändert={stillValid.SignedIn}");
        }

        await using var browser = new Browser(lab);
        var shown = new List<string>();
        var start = await SignIn(browser, "registrations", Orga, Fichte);
        if (start.PageShown<Registrations>()) shown.Add("registrations");
        if ((await browser.Load("registration/add")).PageShown<AddRegistration>()) shown.Add("registration/add");
        if ((await browser.Load("more")).PageShown<More>()) shown.Add("more");
        if ((await browser.Load("profile")).PageShown<Profile>()) shown.Add("profile");
        var list = await browser.Request(HttpMethod.Get, "odata/Identity/ApplicationUsers");
        checks.That("P5-K4", "Angemeldet öffnen sich die geschützten Seiten wie bisher, und die Kontenliste der Schnittstelle antwortet",
            shown.SequenceEqual(["registrations", "registration/add", "more", "profile"]) && browser.History.Count(a => a.StartsWith("Login", StringComparison.Ordinal)) == 1 && list.Status == 200 && list.Body.Contains(Orga),
            $"gezeigt={Show(shown)}, Seitenaufrufe={Show(browser.History)}, Kontenliste={list.Status}");

        var actions = typeof(AccountController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Select(m => (m.Name, Protected: m.GetCustomAttributes<AuthorizeAttribute>().Any(), Post: m.GetCustomAttributes<Microsoft.AspNetCore.Mvc.HttpPostAttribute>().Any())).ToList();
        checks.That("P5-K4", "Passwortänderung, Microsoft-Einladung und Postfachverbindung verlangen angemeldete POST-Anfragen",
            actions.Where(a => a.Protected).Select(a => a.Name).Order(StringComparer.Ordinal).SequenceEqual(["ChangePassword", "Invite", "TaskEmail"])
            && actions.Where(a => a.Protected).All(a => a.Post)
            && actions.Select(a => a.Name).Distinct().Order(StringComparer.Ordinal).SequenceEqual(["ChangePassword", "ConfirmEmail", "ConfirmPasswordReset", "CurrentUser", "Invite", "Login", "Logout", "Microsoft", "Register", "ResetPassword", "TaskEmail"])
            && typeof(AccountController).GetCustomAttribute<Microsoft.AspNetCore.Mvc.RouteAttribute>()?.Template == "Account/[action]",
            Show(actions.Select(a => $"{a.Name}{(a.Protected ? " [Authorize]" : string.Empty)}")));
    }

    // ---- P5-K4 und P5-K5: Formulare, Passwortfelder und Bedienung ----

    private static async Task FormsAndOperation(AccountLab lab, Checks checks)
    {
        var problems = new List<string>();
        var passwordFields = new List<string>();
        var used = new HashSet<string>();
        var titles = new List<string>();

        void Inspect(UiSession page, string name, Node scope, string[] expectedPasswords)
        {
            var form = scope.All(n => n.Name == "form").Single();
            if (form.Attr("method") != "post") problems.Add($"{name}: Formular ohne method post");
            if (!form.Attributes.ContainsKey("novalidate")) problems.Add($"{name}: Formular ohne novalidate");
            if (!form.Events.ContainsKey("onsubmit") || form.All(n => n.Name == "button" && n.Attr("type") == "submit").Count() != 1) problems.Add($"{name}: Absenden nicht über genau eine Submit-Schaltfläche");
            if (scope.All(n => n.Name == "h1").Count() != 1) problems.Add($"{name}: nicht genau eine Überschrift erster Ebene");
            titles.Add(scope.All(n => n.Name == "h1").Select(n => n.Text().Trim()).FirstOrDefault() ?? string.Empty);

            var visible = new Node("#scope");
            visible.Children.AddRange(scope.All(n => n.Name is "input" or "select" or "textarea" or "label").Where(n => n.Attr("type") != "hidden"));
            problems.AddRange(Markup.FieldsWithoutLabel(visible).Select(f => $"{name}: Feld {f} ohne Beschriftung"));
            problems.AddRange(Markup.PositiveTabIndexes(scope).Select(t => $"{name}: {t}"));
            // Alles Bedienbare ist ein natives Element: Schaltfläche, Link oder Formularfeld. Damit geht es per Tastatur.
            problems.AddRange(scope.All(n => n.Events.ContainsKey("onclick") && n.Name != "button").Select(n => $"{name}: Klick auf <{n.Name}>"));
            problems.AddRange(scope.All(n => n.Events.Keys.Any(e => e is "ondblclick")).Select(n => $"{name}: Doppelklick auf <{n.Name}>"));
            foreach (var input in scope.All(n => n.Name == "input" && n.Attr("type") != "hidden"))
            {
                var described = (input.Attr("aria-describedby") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (!described.Contains($"{input.Attr("id")}-err") || scope.ById($"{input.Attr("id")}-err") is null || described.Any(id => scope.ById(id) is null))
                    problems.Add($"{name}: Feld {input.Attr("name")} ist nicht mit seiner Meldung verknüpft");
                if (input.Attr("aria-required") != "true") problems.Add($"{name}: Feld {input.Attr("name")} ohne aria-required");
            }
            foreach (var control in scope.All(n => n.Name == "button"))
            {
                var classes = (control.Attr("class") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray();
                if (classes.Contains("ctm-btn") || classes.Contains("ctm-link-btn")) used.Add(string.Join(" ", classes));
                else problems.Add($"{name}: Schaltfläche „{control.Text().Trim()}“ ohne Klasse mit Mindesthöhe");
            }

            var passwords = scope.All(n => n.Name == "input" && n.Attr("type") == "password").ToList();
            passwordFields.AddRange(passwords.Select(p => $"{name}.{p.Attr("name")}={p.Attr("autocomplete")}"));
            if (!passwords.Select(p => $"{p.Attr("name")}={p.Attr("autocomplete")}").SequenceEqual(expectedPasswords)) problems.Add($"{name}: Passwortfelder {Show(passwords.Select(p => $"{p.Attr("name")}={p.Attr("autocomplete")}"))}");
            foreach (var password in passwords)
            {
                // Nichts sperrt Einfügen, Ziehen oder den Passwortmanager: keine Handler und Attribute für diese Ereignisse, kein readonly, kein autocomplete off.
                var blocked = password.Events.Keys.Concat(password.Attributes.Keys).Where(k => k is "onpaste" or "oncopy" or "oncut" or "ondrop" or "ondragover" or "oncontextmenu" or "onkeydown" or "onkeypress" or "onkeyup" or "onbeforeinput" or "readonly" or "disabled" or "maxlength" or "inputmode").ToList();
                if (blocked.Count > 0) problems.Add($"{name}: Passwortfeld {password.Attr("name")} mit {Show(blocked)}");
                if (page.LabelOf(password.Attr("id")!) is not { Length: > 0 }) problems.Add($"{name}: Passwortfeld {password.Attr("name")} ohne Beschriftung");
            }
        }

        await using var browser = new Browser(lab);
        var layoutProblems = new List<string>();
        Node? loginForm = null;
        foreach (var (address, name, expected) in new (string, string, string[])[]
                 {
                     ("login", "Anmeldung", ["password=current-password"]),
                     ("application-user/register", "Registrierung", ["password=new-password", "confirm=new-password"]),
                     ("forgot-password", "Passwort vergessen", [])
                 })
        {
            var page = await browser.Load(address);
            var layout = page.Tree().All(n => n.Component is LoginLayout).Single();
            Inspect(page, name, layout, expected);
            if (address == "login") loginForm = layout.All(n => n.Name == "form").Single();

            var root = layout.Children.First(c => c.Name == "div");
            var main = layout.All(n => n.Name == "main").Single();
            var elements = main.Children.Where(c => c.Name != "#text").ToList();
            var status = page.Tree().ById("status");
            var statusIndex = elements.FindIndex(e => e.Attr("id") == "status");
            var contentIndex = elements.FindIndex(e => e.All(n => n.Name == "h1").Any());
            if (!root.HasClass("ctm-app") || !root.HasClass("ctm-login")) layoutProblems.Add($"{name}: Klasse des Rahmens fehlt");
            if (!main.HasClass("ctm-login-card")) layoutProblems.Add($"{name}: Karte fehlt");
            if (status?.Attr("role") != "status" || status.Attr("aria-live") != "polite" || statusIndex < 0 || contentIndex <= statusIndex) layoutProblems.Add($"{name}: Statusausgabe steht nicht vor dem Inhalt");
            if (page.Tree().All(n => n.Component is MainLayout).Any() || page.Tree().All(n => n.Name == "nav").Any()) layoutProblems.Add($"{name}: Arbeitsrahmen oder Menü gerendert");
            if (PageText(page).Contains("Willkommen") || page.Tree().All(n => n.Name == "img").Any() || page.Tree().All(n => (n.Attr("style") ?? string.Empty).Contains("url(")).Any()) layoutProblems.Add($"{name}: altes Bild, Logo oder „Willkommen!“");
            if (address != "login" && (page.Field("email").Attr("autocomplete") != "email" || page.Tree().All(n => n.Name == "a" && n.HasClass("ctm-login-back") && n.Text().Trim() == "Zur Anmeldung").Count() != 1))
                layoutProblems.Add($"{name}: autocomplete email oder „Zur Anmeldung“ fehlt");
            if (page.Errors.Count > 0) layoutProblems.Add($"{name}: {page.ErrorText}");
        }

        var profile = await SignIn(browser, "profile", Orga, Fichte);
        Inspect(profile, "Profil", profile.PageNode<Profile>(), ["oldPassword=current-password", "newPassword=new-password", "confirmPassword=new-password"]);
        var frame = profile.Tree().All(n => n.Component is MainLayout).Any() && profile.Tree().ById("status")?.Attr("role") == "status";

        checks.That("P5-K4", "Passwortfelder: beschriftet, mit current-password beziehungsweise new-password, ohne Sperre für Einfügen und Passwortmanager",
            passwordFields.Count == 6 && !problems.Any(p => p.Contains("Passwortfeld")), Show(problems.Where(p => p.Contains("Passwortfeld")).Concat(passwordFields)));
        checks.That("P5-K4", "Jedes Formular mit Passwortfeld trägt method post; die Anmeldung behält die Zieladresse Account/Login mit den Feldnamen userName, password und redirectUrl",
            !problems.Any(p => p.Contains("method post")) && loginForm?.Attr("action") == "Account/Login"
            && loginForm.All(n => n.Name == "input").Select(n => n.Attr("name")).Order(StringComparer.Ordinal).SequenceEqual(["password", "redirectUrl", "userName"]), $"action={loginForm?.Attr("action")} {Show(problems.Where(p => p.Contains("method post")))}");
        checks.That("P5-K5", "Bedienung: je Seite eine Überschrift erster Ebene, verknüpfte Beschriftungen und Feldmeldungen, Absenden über Enter und Schaltfläche, nur native Bedienelemente, kein Doppelklick, kein positives tabindex",
            problems.Count == 0 && titles.SequenceEqual(["Anmelden", "Konto registrieren", "Passwort vergessen", "Profil"]), Show(problems.Concat(titles)));
        checks.That("P5-K5", "Anmeldung, Registrierung und „Passwort vergessen“ stehen als Karte mit der Klasse des Rahmens da; die Statusausgabe mit Statusrolle steht vor dem Inhalt; Bild, Logo und „Willkommen!“ sind entfallen",
            layoutProblems.Count == 0, Show(layoutProblems));
        checks.That("P5-K5", "Das Profil steht im Arbeitsrahmen mit dessen Statusausgabe", frame, "MainLayout oder Statusausgabe fehlt");
        var small = Rules.ButtonClassesBelow44(used);
        checks.That("P5-K5", $"Alle {used.Count} Schaltflächen-Klassen der vier Seiten sind mindestens 44 Pixel hoch", small.Count == 0 && used.Contains("block ctm-btn primary") && used.Contains("ctm-btn primary"), Show(small.Concat(used)));
    }

    // ---- Prüfungen an Quelltext und Regeln ----

    private static void Sources(Checks checks)
    {
        var app = Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager");
        var script = File.ReadAllText(Path.Combine(app, "wwwroot", "js", "account-form.js"));
        var code = Regex.Replace(script, @"(?m)^\s*//.*$", string.Empty);
        checks.That("P5-K4", "Die Browserfunktion der Anmeldung sendet per POST an Account/Login der eigenen App und nutzt weder Browserspeicher noch Protokollausgaben",
            code.Contains("new URL('Account/Login', document.baseURI)") && code.Contains("method: 'POST'") && code.Contains("mode: 'same-origin'") && code.Contains("credentials: 'same-origin'")
            && !Regex.IsMatch(code, @"localStorage|sessionStorage|indexedDB|document\.cookie|console\.|https?:|//|\bif\b|\?|switch|location"), "account-form.js weicht ab");
        checks.That("P5-K1", "Die Browserfunktion liefert nur Status und Endadresse zurück; App.razor bindet sie mit Build-Version ein",
            Regex.IsMatch(code, @"return \{ status: response\.status, url: response\.url \};") && Regex.Matches(code, @"\breturn\b").Count == 1
            && File.ReadAllText(Path.Combine(app, "Components", "App.razor")).Contains("<script src=\"js/account-form.js?v=@Version\"></script>"), "account-form.js oder App.razor weicht ab");

        var pages = Path.Combine(app, "Components", "Pages");
        var titles = new[] { ("Login.razor", "Anmelden"), ("RegisterApplicationUser.razor", "Konto registrieren"), ("ResetPassword.razor", "Passwort vergessen"), ("Profile.razor", "Profil") }
            .Where(p => !File.ReadAllText(Path.Combine(pages, p.Item1)).Contains($"<PageTitle>{p.Item2} – Christbaum Manager</PageTitle>")).Select(p => p.Item1).ToList();
        checks.That("P5-K1", "Die Seitentitel folgen dem Muster von „Mehr“, zum Beispiel „Anmelden – Christbaum Manager“", titles.Count == 0, Show(titles));

        string? Signed(int status, string url) => AccountFeedback.SignInError(new SignInResponse(status, url), "https://ctm.example/");
        checks.That("P5-K1", "Auswertung der Anmeldeantwort: angemeldet ist nur, wen der Server von der Anmeldeaktion weg auf eine andere Seite als die Anmeldung geleitet hat",
            Signed(200, "https://ctm.example/registrations?saved=1") is null && Signed(200, "https://ctm.example/") is null && Signed(404, "https://ctm.example/gibt-es-nicht") is null
            && Signed(200, "https://ctm.example/Login?error=Invalid%20user%20or%20password&redirectUrl=registrations") == AccountFeedback.WrongCredentials
            && Signed(200, "https://ctm.example/Login?error=User%20email%20not%20confirmed") == AccountFeedback.NotConfirmed
            && Signed(200, "https://ctm.example/Login?error=Etwas%20anderes") == AccountFeedback.SignInFailed && Signed(200, "https://ctm.example/login") == AccountFeedback.SignInFailed
            && Signed(500, "https://ctm.example/Account/Login") == AccountFeedback.SignInFailed && Signed(200, "https://fremd.example/registrations") == AccountFeedback.SignInFailed
            && Signed(0, "") == AccountFeedback.SignInFailed && AccountFeedback.SignInError(null, "https://ctm.example/") == AccountFeedback.SignInFailed
            && AccountFeedback.SignInError(new SignInResponse(200, "https://ctm.example/ctm/Login?error=Invalid%20user%20or%20password"), "https://ctm.example/ctm/") == AccountFeedback.WrongCredentials
            && AccountFeedback.SignInError(new SignInResponse(200, "https://ctm.example/ctm/registrations"), "https://ctm.example/ctm/") is null, "SignInError weicht ab");
        checks.That("P5-K2", "Einordnung der Antworttexte des Servers: vorhandenes Konto, ungültige E-Mail, Passwortregel, falsches bisheriges Passwort, unbekanntes Konto, alles Übrige",
            AccountFeedback.Classify("Username 'orga@beispiel.de' is already taken.") == AccountProblem.DuplicateAccount
            && AccountFeedback.Classify("Username 'a b' is invalid, can only contain letters or digits.") == AccountProblem.InvalidEmail
            && AccountFeedback.Classify("Passwords must be at least 6 characters., Passwords must have at least one digit ('0'-'9').") == AccountProblem.WeakPassword
            && AccountFeedback.Classify("Incorrect password.") == AccountProblem.WrongCurrentPassword && AccountFeedback.Classify("Invalid user name.") == AccountProblem.UnknownAccount
            && AccountFeedback.Classify("Failure sending mail.") == AccountProblem.Other && AccountFeedback.Classify(null) == AccountProblem.Other && AccountFeedback.Classify("") == AccountProblem.Other, "Classify weicht ab");
    }
}

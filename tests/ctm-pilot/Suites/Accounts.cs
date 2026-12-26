/// <summary>
/// Die echte App im selben Prozess (Paket P6): ihr eigener Programmstart mit Kestrel an der Loopback-Adresse, der
/// SQLite-Datei des Abschnitts und dem Test-Postfach. Damit laufen die Identity-Endpunkte mit ihren Schutzattributen,
/// der Anmeldeweg und der Identity-Speicher so, wie die App sie zusammensetzt.
/// </summary>
sealed class AppBackend : IAsyncDisposable
{
    // Erwartete Ablehnungen sollen das Protokoll nicht füllen. Zur Fehlersuche hier „Warning“ eintragen.
    private const string LogLevel = "Critical";

    private static bool _outputFiltered;

    private readonly IHost _host;
    private readonly Task _running;

    private AppBackend(IHost host, Task running, Uri url)
    {
        _host = host;
        _running = running;
        Url = url;
    }

    public Uri Url { get; }

    /// <summary>Dienste der App, zum Beispiel der Identity-Speicher für den Testbestand und für Blicke in den Bestand.</summary>
    public IServiceProvider Services => _host.Services;

    /// <summary>Anmelde-Cookie, mit dem die Sitzungen der Oberfläche die Endpunkte der App aufrufen.</summary>
    public string? UiCookie { get; private set; }

    /// <summary>Das Konto, dem dieses Cookie gehört.</summary>
    public string? UiUser { get; private set; }

    /// <summary>Die Logzeilen des Übergangs zu Rollenrechten, unabhängig von der Protokollstufe der App.</summary>
    public List<string> Log { get; private init; } = [];

    public static async Task<AppBackend> Start(string workDir, string connectionString, TestMailbox mailbox, IEnumerable<string>? settings = null)
    {
        if (!_outputFiltered)
        {
            _outputFiltered = true;
            Console.SetOut(new WithoutConnectionLines(Console.Out));
        }

        var appAssembly = typeof(MainLayout).Assembly;
        var args = new List<string>
        {
            // Der Prozess gehört dem Test; die App findet ihre Controller über ihren eigenen Namen.
            $"--applicationName={appAssembly.GetName().Name}", "--environment=Production", $"--contentRoot={workDir}", "--urls=http://127.0.0.1:0",
            "--DatabaseProvider=Sqlite", $"--ConnectionStrings:Application={connectionString}", $"--Logging:LogLevel:Default={LogLevel}",
            // Nur der Log-Sammler des Laufs bekommt die Meldungen des Übergangs; die Konsole bleibt bei „Critical“.
            $"--Logging:{typeof(LogCollector).FullName}:LogLevel:{typeof(RightsTransition).FullName}=Information"
        };
        args.AddRange(mailbox.AppSettings().Select(setting => $"--{setting.Key}={setting.Value}"));
        // Einträge der Konfiguration wie im Container, etwa Rechte:Verwaltungskonto.
        args.AddRange((settings ?? []).Select(setting => $"--{setting}"));
        var log = new List<string>();

        var entry = appAssembly.EntryPoint ?? throw new InvalidOperationException("Die App hat keinen Programmstart.");
        var main = entry.DeclaringType?.GetMethod("<Main>$", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) ?? entry;

        using var capture = new HostCapture(log);
        var running = Task.Run(async () =>
        {
            if (main.Invoke(null, [args.ToArray()]) is Task task) await task;
        });
        if (await Task.WhenAny(capture.Built.Task, running, Task.Delay(TimeSpan.FromSeconds(120))) != capture.Built.Task)
        {
            if (running.IsFaulted) await running;
            throw new TimeoutException("Die App ist nicht gestartet.");
        }

        var host = await capture.Built.Task;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted.Register(() => started.TrySetResult());
        if (await Task.WhenAny(started.Task, running, Task.Delay(TimeSpan.FromSeconds(120))) != started.Task)
        {
            if (running.IsFaulted) await running;
            throw new TimeoutException("Die App nimmt keine Anfragen an.");
        }

        var address = host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        return new AppBackend(host, running, new Uri(address.EndsWith('/') ? address : address + "/")) { Log = log };
    }

    /// <summary>Ein Client ohne Cookie-Speicher und ohne automatische Weiterleitung: Jede Antwort der App ist sichtbar.</summary>
    public HttpClient Client(string? cookie = null)
    {
        var client = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false, UseProxy = false }) { BaseAddress = Url };
        if (cookie is not null) client.DefaultRequestHeaders.Add("Cookie", cookie);
        return client;
    }

    /// <summary>Der bestehende Anmeldeweg der App: das Formular der Anmeldeseite an Account/Login.</summary>
    public async Task<(bool Ok, string? Cookie, string Target)> SignIn(string userName, string entry)
    {
        using var client = Client();
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["userName"] = userName, ["password"] = entry, ["redirectUrl"] = "/" });
        using var response = await client.PostAsync("Account/Login", form);
        var target = LocationOf(response);
        var cookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.Select(value => value.Split(';')[0]).FirstOrDefault(value => value.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal) && !value.EndsWith('='))
            : null;
        return (response.StatusCode == HttpStatusCode.Redirect && cookie is not null && target == "/", cookie, target);
    }

    /// <summary>Das Ziel einer Weiterleitung, so wie die App es sendet.</summary>
    public static string LocationOf(HttpResponseMessage response) => response.Headers.TryGetValues("Location", out var values) ? values.FirstOrDefault() ?? string.Empty : string.Empty;

    /// <summary>Die Sitzungen der Oberfläche tragen danach dieses schon ausgestellte Cookie, etwa das bisherige Cookie eines Kontos.</summary>
    public void UseUiCookie(string userName, string cookie)
    {
        UiCookie = cookie;
        UiUser = userName;
    }

    /// <summary>Meldet das Konto an, in der Regel die Orga; die Sitzungen der Oberfläche tragen danach sein Cookie.</summary>
    public async Task SignInUi(string userName, string entry)
    {
        var (ok, cookie, target) = await SignIn(userName, entry);
        if (!ok) throw new InvalidOperationException($"Die Anmeldung für die Oberfläche ist gescheitert: {target}");
        UiCookie = cookie;
        UiUser = userName;
    }

    public async ValueTask DisposeAsync()
    {
        // Wie ein Beenden von außen: Der Programmstart der App fährt den Host herunter und kehrt zurück.
        _host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();
        await _running;
    }

    /// <summary>
    /// Die App nennt bei jedem neuen Datenkontext Kontext und Anbieter auf der Konsole (Issue #50). Diese Zeilen bleiben
    /// aus dem Protokoll des Laufs; alles andere geht unverändert durch.
    /// </summary>
    private sealed class WithoutConnectionLines(TextWriter inner) : TextWriter
    {
        public override Encoding Encoding => inner.Encoding;

        public override void WriteLine(string? value)
        {
            if (value is null || !(value.StartsWith("[ApplicationDbContext] ", StringComparison.Ordinal) || value.StartsWith("[IdentityDbContext] ", StringComparison.Ordinal))) inner.WriteLine(value);
        }

        public override void Write(char value) => inner.Write(value);

        public override void Write(string? value) => inner.Write(value);

        public override void Flush() => inner.Flush();
    }

    /// <summary>Nimmt den Host entgegen, den der Programmstart der App baut (das Ereignis „HostBuilt“ der Hosting-Bibliothek).</summary>
    private sealed class HostCapture : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly List<IDisposable> _subscriptions = [];
        private readonly List<string> _log;

        public HostCapture(List<string> log)
        {
            _log = log;
            var all = DiagnosticListener.AllListeners.Subscribe(this);
            lock (_subscriptions) _subscriptions.Add(all);
        }

        public TaskCompletionSource<IHost> Built { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name != "Microsoft.Extensions.Hosting") return;
            var subscription = listener.Subscribe(this);
            lock (_subscriptions) _subscriptions.Add(subscription);
        }

        public void OnNext(KeyValuePair<string, object?> hostEvent)
        {
            if (hostEvent.Key == "HostBuilt" && hostEvent.Value is IHost host)
            {
                // Noch vor dem Start der App: Der Log-Sammler hört ab dem Übergang mit.
                host.Services.GetRequiredService<ILoggerFactory>().AddProvider(new LogCollector(_log));
                Built.TrySetResult(host);
            }
        }

        public void OnCompleted() { }

        public void OnError(Exception error) { }

        public void Dispose()
        {
            lock (_subscriptions)
            {
                foreach (var subscription in _subscriptions) subscription.Dispose();
                _subscriptions.Clear();
            }
        }
    }
}

/// <summary>
/// Die Konten des Testbestands der Spezifikation: orga (Rolle Orga), annahme (Rolle Annahme), team-nord und team-sued
/// ohne Rolle. Dazu kommt das Konto „SuperUser“, das die App beim Start selbst anlegt.
/// </summary>
static class Accounts
{
    public const string Orga = "orga@beispiel.de";
    public const string Annahme = "annahme@beispiel.de";
    public const string TeamNord = "team-nord@beispiel.de";
    public const string TeamSued = "team-sued@beispiel.de";
    public const string SuperUser = "SuperUser";

    private static readonly Dictionary<string, string> Entries = [];

    /// <summary>Synthetische Zugangsdaten, je Aufruf neu erzeugt; sie erfüllen die Passwortregel der App.</summary>
    public static string NewEntry() => $"Ctm-{Guid.NewGuid():N}-7!";

    /// <summary>Synthetische Zugangsdaten für ein Konto, das ein Fall über das Formular anlegt; spätere Fälle melden es damit an.</summary>
    public static string NewEntryFor(string email) => Entries[email] = NewEntry();

    /// <summary>Die Zugangsdaten, mit denen das Konto in den Testbestand kam.</summary>
    public static string EntryOf(string email) => Entries[email];

    /// <summary>Legt Rollen und Konten über den Identity-Speicher der App an und meldet die Orga für die Oberfläche an.</summary>
    public static async Task Seed(AppBackend app, bool withRoles = true)
    {
        await Identity(app, async (users, roles) =>
        {
            if (withRoles)
            {
                foreach (var name in new[] { "Orga", "Annahme" }) Require(await roles.CreateAsync(new ApplicationRole { Name = name }));
            }

            foreach (var (email, role) in new (string, string?)[] { (Orga, "Orga"), (Annahme, "Annahme"), (TeamNord, null), (TeamSued, null) })
            {
                Entries[email] = NewEntry();
                var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
                Require(await users.CreateAsync(user, Entries[email]));
                if (withRoles && role is not null) Require(await users.AddToRoleAsync(user, role));
            }

            return 0;
        });
        await app.SignInUi(Orga, EntryOf(Orga));
    }

    private static void Require(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException($"Testbestand: {string.Join(", ", result.Errors.Select(e => e.Code))}");
    }

    /// <summary>Ein eigener Dienstbereich der App und damit ein frischer Datenkontext des Identity-Speichers.</summary>
    public static async Task<T> Identity<T>(AppBackend app, Func<UserManager<ApplicationUser>, RoleManager<ApplicationRole>, Task<T>> work)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(), scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>());
    }

    public static Task<ApplicationUser?> Find(AppBackend app, string userName) => Identity(app, (users, _) => users.FindByNameAsync(userName));

    public static Task<int> Count(AppBackend app) => Identity(app, (users, _) => users.Users.CountAsync());

    public static Task<List<string>> RolesOf(AppBackend app, string userName) => Identity(app, async (users, _) =>
        await users.FindByNameAsync(userName) is { } user ? (await users.GetRolesAsync(user)).Order(StringComparer.Ordinal).ToList() : ["(kein Konto)"]);

    public static Task<List<string>> RoleNames(AppBackend app) => Identity(app, async (_, roles) => (await roles.Roles.Select(r => r.Name!).ToListAsync()).Order(StringComparer.Ordinal).ToList());

    public static async Task<bool> CanSignIn(AppBackend app, string userName, string entry) => (await app.SignIn(userName, entry)).Ok;
}

/// <summary>Benutzer: Beispiele E1 bis E3 und P6-K1.</summary>
static class Users
{
    public record Row(string Email, string Roles, Node Node);

    public static List<Row> Rows(UiSession session) =>
        session.Tree().All(n => n.Name == "tbody").SelectMany(body => body.All(n => n.Name == "tr")).Select(tr => new Row(
            tr.All(n => n.HasClass("ctm-row-title")).Single().Text().Trim(),
            Regex.Replace(tr.All(n => n.Name == "td" && n.Attr("data-label") == "Rollen").Single().Text(), @"\s+", " ").Trim(), tr)).ToList();

    public static async Task<UiSession> OpenList(IServiceProvider services) => await (await UiSession.Start<ApplicationUsers>(services, "application-users", signedIn: true)).Loaded();

    /// <summary>Eine neu geöffnete Benutzerliste: Was sie zeigt, kommt aus dem Bestand und nicht aus einem Formular.</summary>
    public static async Task<List<(string Email, string Roles)>> FreshRows(IServiceProvider services)
    {
        await using var session = await OpenList(services);
        return Rows(session).Select(row => (row.Email, row.Roles)).ToList();
    }

    public static async Task<UiSession> OpenAdd(IServiceProvider services)
    {
        var session = await OpenList(services);
        await session.FollowLoaded<AddApplicationUser>(session.Tree().All(n => n.Name == "a" && n.Text().Trim() == "Neuer Benutzer").Single());
        return session;
    }

    /// <summary>Öffnet ein Konto über „Bearbeiten“ in seiner Zeile; die Id kommt aus der Adresse des Links.</summary>
    public static async Task<UiSession> OpenEdit(IServiceProvider services, string email)
    {
        var session = await OpenList(services);
        var link = Rows(session).Single(row => row.Email == email).Node.All(n => n.Name == "a" && n.Text().Trim() == "Bearbeiten").Single();
        var id = Regex.Match(session.PathOf(link)!, "^/application-user/([^/]+)/edit$").Groups[1].Value;
        await session.FollowLoaded<EditApplicationUser>(link, new() { ["Id"] = Uri.UnescapeDataString(id) });
        return session;
    }

    public static bool WentToList(UiSession session) => session.Nav.Navigations.SequenceEqual([("http://localhost/application-users", false)]);

    private static string Shown(UiSession session) => $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}] ({session.StatusKindShown()}), Navigationen: [{string.Join(", ", session.Nav.Navigations)}] {session.ErrorText}";

    private static bool FrameStatus(UiSession session, string text, string kind = "ok") =>
        session.StatusLines().SequenceEqual([text]) && session.StatusKindShown() == kind && session.Tree().ById("status")?.Attr("role") == "status" && session.Tree().Component is MainLayout;

    public static async Task P6_E1_CreateUserWithRole(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Gegeben: die Rollen „Orga“ und „Annahme“.
        var given = await RoleList.FreshRows(services);
        checks.That("P6-E1", "Gegeben: Die Rollenliste zeigt die Rollen „Orga“ und „Annahme“", given.Select(r => r.Name).Order().SequenceEqual(["Annahme", "Orga"]), string.Join(", ", given));

        var entry = Accounts.NewEntryFor("team-west@beispiel.de");
        await using var session = await OpenAdd(services);
        checks.That("P6-K1", "E1: „Neuer Benutzer“ in der Benutzerliste führt auf die eigene Formularseite", session.Nav.Uri == "http://localhost/application-user/add" && session.PageShown<AddApplicationUser>()
            && session.Tree().ById("page-title")?.Text().Trim() == "Neuer Benutzer", session.Nav.Uri);
        await session.Type("Email", "team-west@beispiel.de");
        await session.Tick("Orga", true);
        await session.Type("Password", entry);
        await session.Type("ConfirmPassword", entry);
        await session.Save(Pilot.Trigger.SaveButton);

        checks.That("P6-K1", "E1: Nach „Speichern“ wechselt das Formular zur Benutzerliste; in der Adresse steht keine Kennung", WentToList(session), Shown(session));
        await session.ShowLoaded<ApplicationUsers>();
        checks.That("P6-E1", "Die Statusausgabe zeigt „Benutzer gespeichert: team-west@beispiel.de (Orga).“, mit Statusrolle im gemeinsamen Rahmen auf der Benutzerliste",
            FrameStatus(session, "Benutzer gespeichert: team-west@beispiel.de (Orga).") && session.PageShown<ApplicationUsers>(), Shown(session));
        checks.That("P6-K4", "E1: Die Benutzerliste mit der Meldung beginnt für die Tastatur an ihrer Überschrift", session.Js.LastFocus == "page-title", session.Js.LastFocus);

        var rows = await FreshRows(services);
        checks.That("P6-E1", "Die neu geöffnete Benutzerliste zeigt team-west@beispiel.de genau einmal, mit der Rolle „Orga“",
            rows.Count(r => r.Email == "team-west@beispiel.de") == 1 && rows.Single(r => r.Email == "team-west@beispiel.de").Roles == "Orga", string.Join(" | ", rows));
        var stored = await Accounts.Find(app, "team-west@beispiel.de");
        checks.That("P6-K1", "E1: Das Konto ist mit E-Mail als Anmeldename gespeichert, bestätigt, und die Anmeldung mit dem eingegebenen Passwort gelingt",
            stored is { Email: "team-west@beispiel.de", UserName: "team-west@beispiel.de", EmailConfirmed: true } && await Accounts.CanSignIn(app, "team-west@beispiel.de", entry)
            && (await Accounts.RolesOf(app, "team-west@beispiel.de")).SequenceEqual(["Orga"]), stored is null ? "kein Konto" : $"{stored.UserName} bestätigt={stored.EmailConfirmed}");
        checks.That("P6-E1", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P6_E2_EditRoles(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Gegeben: der Benutzer annahme@beispiel.de mit der Rolle „Annahme“.
        var given = await FreshRows(services);
        checks.That("P6-E2", "Gegeben: Die Benutzerliste zeigt annahme@beispiel.de mit der Rolle „Annahme“", given.Contains((Accounts.Annahme, "Annahme")), string.Join(" | ", given));

        await using var session = await OpenEdit(services, Accounts.Annahme);
        checks.That("P6-E2", "„Bearbeiten“ öffnet das Konto auf der eigenen Formularseite; der Haken steht bei „Annahme“",
            session.PageShown<EditApplicationUser>() && Regex.IsMatch(session.Nav.Uri, "^http://localhost/application-user/[^/@]+/edit$") && session.Tree().ById("page-title")?.Text().Trim() == Accounts.Annahme
            && session.Value("Email") == Accounts.Annahme && session.Ticked().SequenceEqual(["Annahme"]), $"{session.Nav.Uri} [{string.Join(", ", session.Ticked())}]");
        await session.Tick("Annahme", false);
        await session.Tick("Orga", true);
        await session.Save(Pilot.Trigger.SaveButton);

        checks.That("P6-K1", "E2: Nach „Speichern“ wechselt das Formular zur Benutzerliste; in der Adresse steht keine Kennung", WentToList(session), Shown(session));
        await session.ShowLoaded<ApplicationUsers>();
        checks.That("P6-E2", "Die Statusausgabe zeigt „Benutzer gespeichert: annahme@beispiel.de (Orga).“", FrameStatus(session, "Benutzer gespeichert: annahme@beispiel.de (Orga)."), Shown(session));
        var rows = await FreshRows(services);
        checks.That("P6-E2", "Die neu geöffnete Benutzerliste zeigt bei annahme@beispiel.de nur „Orga“", rows.Count(r => r.Email == Accounts.Annahme) == 1 && rows.Contains((Accounts.Annahme, "Orga")), string.Join(" | ", rows));
        var roles = await RoleList.FreshRows(services);
        checks.That("P6-E2", "Die neu geöffnete Rollenliste zählt bei „Annahme“ 0 Benutzer", roles.Contains(("Annahme", "0")), string.Join(" | ", roles));
        checks.That("P6-K1", "E2: Die Rollen sind so gespeichert, und das leere Passwortfeld hat das Passwort gelassen, wie es war",
            (await Accounts.RolesOf(app, Accounts.Annahme)).SequenceEqual(["Orga"]) && await Accounts.CanSignIn(app, Accounts.Annahme, Accounts.EntryOf(Accounts.Annahme)),
            string.Join(", ", await Accounts.RolesOf(app, Accounts.Annahme)));
        checks.That("P6-E2", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P6_E3_DeleteUser(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Gegeben: der Benutzer team-sued@beispiel.de. Er kann sich vor dem Löschen anmelden.
        var entry = Accounts.EntryOf(Accounts.TeamSued);
        checks.That("P6-E3", "Gegeben: Die Benutzerliste zeigt team-sued@beispiel.de, und die Anmeldung damit gelingt",
            (await FreshRows(services)).Any(r => r.Email == Accounts.TeamSued) && await Accounts.CanSignIn(app, Accounts.TeamSued, entry), "Konto fehlt oder Anmeldung gescheitert");

        await using var session = await OpenEdit(services, Accounts.TeamSued);
        var delete = session.Tree().ById("delete-user")!;
        checks.That("P6-K1", "E3: „Löschen“ steht im Bearbeitungsformular neben „Abbrechen“, ist mit Tab erreichbar und trägt den Namen des Kontos",
            delete.Name == "button" && delete.Text().Trim() == "Löschen" && delete.Attr("aria-label") == "team-sued@beispiel.de löschen" && delete.Attr("tabindex") is null && !delete.Attributes.ContainsKey("disabled")
            && session.Tree().All(n => n.HasClass("ctm-form-actions")).Single().All(n => n.Name == "a" && n.Text().Trim() == "Abbrechen").Count() == 1, delete.Attr("aria-label"));

        await session.AskDelete(delete);
        var question = session.Question()!;
        checks.That("P6-E3", "Die Rückfrage nennt team-sued@beispiel.de",
            session.OpenedDialogs.SequenceEqual(["Benutzer löschen?"])
            && question.ById("confirm-text")?.Text() == "Das Konto „team-sued@beispiel.de“ wird gelöscht. Es kann sich danach nicht mehr anmelden. Das lässt sich nicht rückgängig machen."
            && question.ById("confirm-ok")?.Text().Trim() == "Benutzer löschen" && question.ById("confirm-cancel")?.Text().Trim() == "Abbrechen",
            $"{string.Join(", ", session.OpenedDialogs)}: {question.ById("confirm-text")?.Text()}");
        checks.That("P6-E3", "Vor dem Bestätigen ist das Konto noch da", await Accounts.Find(app, Accounts.TeamSued) is not null, "Konto fehlt schon");

        await session.Answer("confirm-ok", () => session.Nav.Navigations.Count > 0);
        await session.ShowLoaded<ApplicationUsers>();
        checks.That("P6-K1", "E3: Nach dem Löschen steht die Benutzerliste da, die Statusausgabe meldet „Benutzer gelöscht: team-sued@beispiel.de.“, und der Fokus steht auf der Überschrift",
            WentToList(session) && FrameStatus(session, "Benutzer gelöscht: team-sued@beispiel.de.") && session.Js.LastFocus == "page-title", Shown(session));
        var rows = await FreshRows(services);
        checks.That("P6-E3", "Danach fehlt das Konto in der neu geöffneten Benutzerliste", rows.Count == 5 && rows.All(r => r.Email != Accounts.TeamSued) && await Accounts.Find(app, Accounts.TeamSued) is null, string.Join(" | ", rows));
        var signIn = await app.SignIn(Accounts.TeamSued, entry);
        checks.That("P6-E3", "Eine Anmeldung mit team-sued@beispiel.de und dem gespeicherten Passwort scheitert über den Anmeldeweg der App",
            !signIn.Ok && signIn.Cookie is null && signIn.Target.StartsWith("/Login?error=", StringComparison.Ordinal), signIn.Target);
        checks.That("P6-E3", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Aufbau von Liste und Formular nach dem Entwurf.</summary>
    public static async Task ListAndForm(IServiceProvider services, AppBackend app, Checks checks)
    {
        await using (var list = await OpenList(services))
        {
            var page = list.PageNode<ApplicationUsers>();
            var add = page.All(n => n.Name == "a" && n.Text().Trim() == "Neuer Benutzer").Single();
            checks.That("P6-K1", "Benutzerliste: Überschrift „Benutzer“ mit „Konten, die sich am Christbaum Manager anmelden können.“ und „Neuer Benutzer“",
                page.All(n => n.Name == "h1").Single().Text().Trim() == "Benutzer" && page.All(n => n.HasClass("ctm-lead")).Single().Text().Trim() == "Konten, die sich am Christbaum Manager anmelden können."
                && list.PathOf(add) == "/application-user/add" && add.HasClass("ctm-btn"), page.All(n => n.HasClass("ctm-page-head")).Single().Text());
            var rows = Rows(list);
            checks.That("P6-K1", "Benutzerliste: alle Konten nach E-Mail A–Z, je Konto seine Rollen oder „keine“",
                rows.Select(r => (r.Email, r.Roles)).SequenceEqual([(Accounts.Annahme, "Orga"), (Accounts.Orga, "Orga"), (Accounts.SuperUser, "keine"), (Accounts.TeamNord, "keine"), ("team-west@beispiel.de", "Orga")]),
                string.Join(" | ", rows.Select(r => $"{r.Email}: {r.Roles}")));
            var edits = rows.Select(r => r.Node.All(n => n.Name is "a" or "button").ToList()).ToList();
            checks.That("P6-K1", "Benutzerliste: je Zeile genau die sichtbare Aktion „Bearbeiten“ als Link zur Formularseite, mit eindeutigem Namen je Konto; in der Adresse steht die Id, nie die E-Mail",
                edits.All(e => e.Count == 1 && e[0].Name == "a" && e[0].Text().Trim() == "Bearbeiten" && Regex.IsMatch(list.PathOf(e[0])!, "^/application-user/[^/@]+/edit$"))
                && rows.Select((r, i) => edits[i][0].Attr("aria-label") == $"{r.Email} bearbeiten").All(ok => ok) && edits.Select(e => e[0].Attr("href")).Distinct().Count() == rows.Count,
                string.Join(" | ", edits.SelectMany(e => e).Select(e => $"{e.Attr("aria-label")} -> {e.Attr("href")}")));
        }

        await using var form = await OpenEdit(services, Accounts.Orga);
        var edit = form.PageNode<EditApplicationUser>();
        var legends = edit.All(n => n.Name == "legend").Select(n => n.Text().Trim()).ToList();
        // Seit Issue #36 steht zwischen „Rollen“ und dem Passwort die Gruppe „Sammeltouren“ (Spezifikation 32).
        checks.That("P6-K1", "Benutzer bearbeiten: Gruppen „Konto“, „Rollen“, „Sammeltouren“ und „Neues Passwort setzen (freiwillig)“ mit „E-Mail“, „Passwort“ und „Passwort wiederholen“",
            legends.SequenceEqual(["Konto", "Rollen", "Sammeltouren", "Neues Passwort setzen (freiwillig)"]) && form.LabelOf("f-Email") == "E-Mail" && form.LabelOf("f-Password") == "Passwort"
            && form.LabelOf("f-ConfirmPassword") == "Passwort wiederholen" && form.Field("Password").Attr("aria-required") is null, string.Join(", ", legends));
        checks.That("P6-K1", "Benutzer bearbeiten: Die Rollen stehen als Checkboxen nach Namen A–Z, angehakt sind die Rollen des Kontos",
            form.RoleChoices().SequenceEqual(["Annahme", "Orga"]) && form.Ticked().SequenceEqual(["Orga"]), $"[{string.Join(", ", form.RoleChoices())}] angehakt [{string.Join(", ", form.Ticked())}]");
        checks.That("P6-K1", "Benutzerformular: Der Browser trägt keine eigenen Zugangsdaten ein (autocomplete „off“ an der E-Mail, „new-password“ an beiden Passwortfeldern), und das Formular sendet nie per GET",
            form.Field("Email").Attr("autocomplete") == "off" && form.Field("Email").Attr("type") == "email" && form.Field("Password").Attr("autocomplete") == "new-password" && form.Field("Password").Attr("type") == "password"
            && form.Field("ConfirmPassword").Attr("autocomplete") == "new-password" && form.Field("ConfirmPassword").Attr("type") == "password" && edit.All(n => n.Name == "form").Single().Attr("method") == "post",
            $"{form.Field("Email").Attr("autocomplete")}, {form.Field("Password").Attr("autocomplete")}, {form.Field("ConfirmPassword").Attr("autocomplete")}");
        checks.That("P6-K1", "Benutzerformular: Unter dem Passwortfeld steht die geltende Regel als Hinweis und ist mit dem Feld verknüpft",
            form.Tree().ById("f-Password-hint")?.Text().Trim() == "Mindestens 6 Zeichen, mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen."
            && (form.Field("Password").Attr("aria-describedby") ?? "").Split(' ').Contains("f-Password-hint"), form.Tree().ById("f-Password-hint")?.Text());
        var options = await Accounts.Identity(app, (users, _) => Task.FromResult(users.Options.Password));
        checks.That("P6-K1", "Der Hinweis nennt die Passwortregel, die der Identity-Speicher der App anwendet",
            options is { RequiredLength: 6, RequireDigit: true, RequireLowercase: true, RequireUppercase: true, RequireNonAlphanumeric: true }, $"Länge={options.RequiredLength}");
        checks.That("P6-K1", "Liste und Formular: Keine Renderfehler", form.Errors.Count == 0, form.ErrorText);
    }

    /// <summary>Jede Meldung des Benutzerformulars einmal: am Feld, in der Fehlerliste, mit Fokus; nichts wird gespeichert.</summary>
    public static async Task FormMessages(IServiceProvider services, AppBackend app, Checks checks)
    {
        var before = await Accounts.Count(app);
        var entry = Accounts.NewEntry();
        await using var session = await OpenAdd(services);

        async Task<bool> Rejected(string field, string message, string focus)
        {
            var input = session.Field(field);
            var summary = session.Tree().ById("err-summary");
            return session.ErrorAt(field) == message && input.Attr("aria-invalid") == "true" && (input.Attr("aria-describedby") ?? "").Split(' ').Contains($"f-{field}-err")
                && summary?.Attr("role") == "alert" && summary.Text().Contains($"{session.LabelOf($"f-{field}")}: {message}") && session.Js.LastFocus == focus
                && session.Nav.Navigations.Count == 0 && session.StatusLines().Count == 0 && session.PageShown<AddApplicationUser>() && await Accounts.Count(app) == before;
        }
        string Seen() => $"[{string.Join(" | ", session.VisibleErrors())}] Fokus={session.Js.LastFocus} E-Mail='{session.Value("Email")}' Haken=[{string.Join(", ", session.Ticked())}] Konten={before} {session.ErrorText}";

        // Ohne E-Mail und ohne Passwort, mit einem Rollenhaken.
        await session.Tick("Annahme", true);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P6-K1", "Neuer Benutzer ohne E-Mail: „Bitte E-Mail angeben.“ am Feld, Fehlerliste als Alarm, Fokus im Feld, der Rollenhaken bleibt, nichts gespeichert",
            await Rejected("Email", "Bitte E-Mail angeben.", "f-Email") && session.Ticked().SequenceEqual(["Annahme"]) && session.Tree().ById("err-summary")!.Text().Contains("Bitte 2 Angaben ergänzen."), Seen());
        checks.That("P6-K1", "Neuer Benutzer ohne Passwort: „Bitte Passwort angeben.“ am Feld „Passwort“",
            session.ErrorAt("Password") == "Bitte Passwort angeben." && session.Field("Password").Attr("aria-invalid") == "true" && session.Field("Password").Attr("aria-required") == "true"
            && session.Tree().ById("err-summary")!.Text().Contains("Passwort: Bitte Passwort angeben.") && session.VisibleErrors().Count == 2, Seen());

        await session.Type("Email", "team-ost");
        await session.Type("Password", entry);
        await session.Type("ConfirmPassword", entry);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P6-K1", "E-Mail ohne @: „Bitte eine gültige E-Mail angeben.“ am Feld, E-Mail und Rollenhaken bleiben, nichts gespeichert",
            await Rejected("Email", "Bitte eine gültige E-Mail angeben.", "f-Email") && session.Value("Email") == "team-ost" && session.Ticked().SequenceEqual(["Annahme"]) && session.VisibleErrors().Count == 1, Seen());

        await session.Type("Email", "team-ost@beispiel.de");
        await session.Type("ConfirmPassword", entry + "x");
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P6-K1", "Zwei verschiedene Passwörter: „Die Passwörter stimmen nicht überein.“ am Feld „Passwort wiederholen“, E-Mail und Rollenhaken bleiben, nichts gespeichert",
            await Rejected("ConfirmPassword", "Die Passwörter stimmen nicht überein.", "f-ConfirmPassword") && session.Value("Email") == "team-ost@beispiel.de" && session.Ticked().SequenceEqual(["Annahme"])
            && session.VisibleErrors().Count == 1, Seen());

        // Die Passwortregel prüft der Identity-Speicher der App; seine Ablehnung steht deutsch am Feld.
        const string tooSimple = "abc";
        await session.Type("Password", tooSimple);
        await session.Type("ConfirmPassword", tooSimple);
        await session.Save(Pilot.Trigger.SaveButton);
        var pageText = session.PageNode<AddApplicationUser>().Text();
        checks.That("P6-K1", "Zu schwaches Passwort: Die Ablehnung des Servers steht deutsch am Feld „Passwort“ und nicht als englischer Identity-Text; E-Mail und Rollenhaken bleiben, nichts gespeichert",
            await Rejected("Password", "Das Passwort ist zu schwach. Mindestens 6 Zeichen, mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen.", "f-Password") && session.Value("Email") == "team-ost@beispiel.de"
            && session.Ticked().SequenceEqual(["Annahme"]) && session.VisibleErrors().Count == 1 && !pageText.Contains("Passwords must") && session.Tree().ById("save-error") is null, Seen());

        await session.Type("Email", Accounts.Orga);
        await session.Type("Password", entry);
        await session.Type("ConfirmPassword", entry);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P6-K1", "Schon vergebene E-Mail beim Anlegen: „Diese E-Mail hat schon ein Konto.“ am Feld, nichts gespeichert, kein englischer Identity-Text",
            await Rejected("Email", "Diese E-Mail hat schon ein Konto.", "f-Email") && session.Ticked().SequenceEqual(["Annahme"]) && session.VisibleErrors().Count == 1
            && !session.PageNode<AddApplicationUser>().Text().Contains("already taken") && await Accounts.CanSignIn(app, Accounts.Orga, Accounts.EntryOf(Accounts.Orga)), Seen());

        // Mit gültigen Angaben und ohne Rolle gelingt das Speichern aus demselben Formular.
        await session.Type("Email", "  team-ost@beispiel.de ");
        await session.Tick("Annahme", false);
        await session.Save(Pilot.Trigger.SaveButton);
        await session.ShowLoaded<ApplicationUsers>();
        checks.That("P6-K1", "Ohne gewählte Rolle lautet die Meldung „Benutzer gespeichert: team-ost@beispiel.de, ohne Rolle.“; die Liste zeigt bei dem Konto „keine“",
            session.StatusLines().SequenceEqual(["Benutzer gespeichert: team-ost@beispiel.de, ohne Rolle."]) && (await FreshRows(services)).Contains(("team-ost@beispiel.de", "keine"))
            && await Accounts.Count(app) == before + 1 && session.Errors.Count == 0, Shown(session));
    }

    /// <summary>Die E-Mail-Bearbeitung ist wirksam: Der Anmeldename folgt der E-Mail, das Konto bleibt bestätigt.</summary>
    public static async Task EmailFollowsLogin(IServiceProvider services, AppBackend app, Checks checks)
    {
        const string renamed = "team-nord-neu@beispiel.de";
        var entry = Accounts.EntryOf(Accounts.TeamNord);
        await using (var session = await OpenEdit(services, Accounts.TeamNord))
        {
            await session.Type("Email", renamed);
            await session.Save(Pilot.Trigger.SaveButton);
            await session.ShowLoaded<ApplicationUsers>();
            var stored = await Accounts.Find(app, renamed);
            checks.That("P6-K1", "E-Mail ändern: Der Anmeldename folgt der E-Mail, die Statusausgabe und die neu geöffnete Liste nennen die neue Adresse",
                WentToList(session) && session.StatusLines().SequenceEqual([$"Benutzer gespeichert: {renamed}, ohne Rolle."]) && stored is { Email: renamed, UserName: renamed }
                && await Accounts.Find(app, Accounts.TeamNord) is null && (await FreshRows(services)).Contains((renamed, "keine")), $"{Shown(session)} gespeichert={stored?.UserName}/{stored?.Email}");
            var old = await app.SignIn(Accounts.TeamNord, entry);
            checks.That("P6-K1", "E-Mail ändern: Das Konto bleibt bestätigt und meldet sich sofort mit der neuen Adresse an; mit der alten scheitert die Anmeldung",
                stored is { EmailConfirmed: true } && await Accounts.CanSignIn(app, renamed, entry) && !old.Ok && old.Target.StartsWith("/Login?error=", StringComparison.Ordinal), $"bestätigt={stored?.EmailConfirmed}, alt -> {old.Target}");
        }

        await using (var session = await OpenEdit(services, renamed))
        {
            await session.Tick("Annahme", true);
            await session.Type("Email", Accounts.Orga);
            await session.Save(Pilot.Trigger.SaveButton);
            var stored = await Accounts.Find(app, renamed);
            checks.That("P6-K1", "E-Mail ändern auf eine schon vergebene Adresse: „Diese E-Mail hat schon ein Konto.“ am Feld, E-Mail und Rollenhaken bleiben im Formular, nichts wird gespeichert",
                session.ErrorAt("Email") == "Diese E-Mail hat schon ein Konto." && session.Field("Email").Attr("aria-invalid") == "true" && session.Js.LastFocus == "f-Email" && session.Value("Email") == Accounts.Orga
                && session.Ticked().SequenceEqual(["Annahme"]) && session.Nav.Navigations.Count == 0 && session.StatusLines().Count == 0 && stored is { Email: renamed, UserName: renamed }
                && (await Accounts.RolesOf(app, renamed)).Count == 0 && await Accounts.CanSignIn(app, Accounts.Orga, Accounts.EntryOf(Accounts.Orga)) && session.Errors.Count == 0,
                $"[{string.Join(" | ", session.VisibleErrors())}] gespeichert={stored?.UserName} Rollen=[{string.Join(", ", await Accounts.RolesOf(app, renamed))}] {session.ErrorText}");
        }

        // Das von der App angelegte Konto „SuperUser“: Seine Kennung ist keine E-Mail-Adresse und bleibt, wie sie ist.
        var entryOfSuperUser = Accounts.NewEntry();
        await using (var session = await OpenEdit(services, Accounts.SuperUser))
        {
            var shown = session.Value("Email");
            await session.Tick("Annahme", true);
            await session.Type("Password", entryOfSuperUser);
            await session.Type("ConfirmPassword", entryOfSuperUser);
            await session.Save(Pilot.Trigger.SaveButton);
            await session.ShowLoaded<ApplicationUsers>();
            var stored = await Accounts.Find(app, Accounts.SuperUser);
            checks.That("P6-K1", "Konto „SuperUser“: Mit unveränderter Kennung lassen sich Rollen und Passwort speichern; die Kennung bleibt, wie sie gespeichert ist",
                shown == "SuperUser" && WentToList(session) && session.StatusLines().SequenceEqual(["Benutzer gespeichert: SuperUser (Annahme)."]) && stored is { UserName: "SuperUser", Email: "SuperUser", EmailConfirmed: true }
                && (await Accounts.RolesOf(app, Accounts.SuperUser)).SequenceEqual(["Annahme"]) && await Accounts.CanSignIn(app, Accounts.SuperUser, entryOfSuperUser) && session.Errors.Count == 0,
                $"{Shown(session)} gespeichert={stored?.UserName}/{stored?.Email}");
        }
    }

    public static async Task PasswordOnEdit(IServiceProvider services, AppBackend app, Checks checks)
    {
        var old = Accounts.EntryOf(Accounts.Annahme);
        var next = Accounts.NewEntry();
        await using var session = await OpenEdit(services, Accounts.Annahme);
        await session.Type("Password", next);
        await session.Type("ConfirmPassword", next);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P6-K1", "Ein beim Bearbeiten gesetztes Passwort gilt: Die Anmeldung gelingt mit dem neuen und scheitert mit dem bisherigen; die Rollen bleiben",
            WentToList(session) && await Accounts.CanSignIn(app, Accounts.Annahme, next) && !await Accounts.CanSignIn(app, Accounts.Annahme, old)
            && (await Accounts.RolesOf(app, Accounts.Annahme)).SequenceEqual(["Orga"]) && session.Errors.Count == 0, Shown(session));

        // Ein Konto mit zwei Rollen: Meldung und Liste nennen sie nach Namen A–Z, unabhängig von der Reihenfolge des Zuweisens.
        await using var both = await OpenEdit(services, Accounts.Annahme);
        await both.Tick("Annahme", true);
        await both.Save(Pilot.Trigger.SaveButton);
        await both.ShowLoaded<ApplicationUsers>();
        checks.That("P6-K1", "Ein Konto mit zwei Rollen: Statusausgabe und neu geöffnete Benutzerliste nennen die Rollen nach Namen A–Z („Annahme, Orga“)",
            both.StatusLines().SequenceEqual(["Benutzer gespeichert: annahme@beispiel.de (Annahme, Orga)."]) && (await FreshRows(services)).Contains((Accounts.Annahme, "Annahme, Orga")) && both.Errors.Count == 0, Shown(both));
    }

    /// <summary>Konto, Rollen und Passwort werden zusammen gespeichert oder gar nicht (Transaktion des Identity-Speichers).</summary>
    public static async Task SavedTogetherOrNotAtAll(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Bearbeiten: Der Rollenschritt gelingt, der Passwortschritt danach wird abgelehnt.
        const string account = "team-ost@beispiel.de";
        var hashBefore = (await Accounts.Find(app, account))?.PasswordHash;
        await using (var session = await OpenEdit(services, account))
        {
            const string tooSimple = "abc";
            await session.Tick("Orga", true);
            await session.Type("Password", tooSimple);
            await session.Type("ConfirmPassword", tooSimple);
            await session.Save(Pilot.Trigger.SaveButton);
            var stored = await Accounts.Find(app, account);
            checks.That("P6-K3", "Lehnt der Identity-Speicher beim Bearbeiten das Passwort ab, bleiben auch die im selben Schritt geänderten Rollen und das bisherige Passwort unverändert (eine Transaktion)",
                session.ErrorAt("Password") == "Das Passwort ist zu schwach. Mindestens 6 Zeichen, mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen." && session.Nav.Navigations.Count == 0
                && (await Accounts.RolesOf(app, account)).Count == 0 && hashBefore is not null && stored?.PasswordHash == hashBefore && session.Errors.Count == 0,
                $"[{string.Join(" | ", session.VisibleErrors())}] Rollen=[{string.Join(", ", await Accounts.RolesOf(app, account))}] Passwort unverändert={stored?.PasswordHash == hashBefore} {session.ErrorText}");
        }

        // Anlegen: Das Konto entsteht, die Rollenzuordnung danach scheitert, weil die Rolle inzwischen gelöscht ist.
        var before = await Accounts.Count(app);
        await Accounts.Identity(app, async (_, roles) => await roles.CreateAsync(new ApplicationRole { Name = "Kurzzeit" }));
        await using (var session = await OpenAdd(services))
        {
            var entry = Accounts.NewEntry();
            await session.Type("Email", "team-kurz@beispiel.de");
            await session.Tick("Kurzzeit", true);
            await session.Type("Password", entry);
            await session.Type("ConfirmPassword", entry);
            await Accounts.Identity(app, async (_, roles) => await roles.DeleteAsync((await roles.FindByNameAsync("Kurzzeit"))!));
            await session.Save(Pilot.Trigger.SaveButton);
            var alert = session.Tree().ById("save-error");
            checks.That("P6-K3", "Scheitert beim Anlegen die Rollenzuordnung, entsteht auch das Konto nicht (eine Transaktion); das Formular meldet es deutsch als Alarm und behält die Eingaben",
                alert?.Attr("role") == "alert" && alert.Text().Contains("Der Benutzer konnte nicht gespeichert werden.") && alert.Text().Contains("Es wurde nichts gespeichert.") && session.Js.LastFocus == "save-error"
                && session.Nav.Navigations.Count == 0 && session.StatusLines().Count == 0 && session.Value("Email") == "team-kurz@beispiel.de" && await Accounts.Count(app) == before
                && await Accounts.Find(app, "team-kurz@beispiel.de") is null && session.Errors.Count == 0, $"{alert?.Text() ?? "keine Meldung"} Konten={await Accounts.Count(app)} (vorher {before}) {session.ErrorText}");
        }
    }

    /// <summary>Die Rückfrage vor dem Löschen: Abbrechen, Esc und ein Konto, das es beim Bestätigen nicht mehr gibt.</summary>
    public static async Task DeleteQuestion(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Das Konto aus E1: Es hat die Rolle „Orga“ und meldet sich mit dem Passwort an, das E1 eingegeben hat.
        const string account = "team-west@beispiel.de";
        var entry = Accounts.EntryOf(account);
        var before = await Accounts.Count(app);
        var listedBefore = await FreshRows(services);
        var given = listedBefore.Contains((account, "Orga")) && await Accounts.CanSignIn(app, account, entry);

        // Was nach dem Schließen der Rückfrage gilt: die neu geöffnete Benutzerliste, die Anmeldung über den Anmeldeweg der App und der Bestand.
        async Task<string> Kept()
        {
            var listed = await FreshRows(services);
            var signIn = await app.SignIn(account, entry);
            return $"Liste unverändert={listed.SequenceEqual(listedBefore)}, {account} in der Liste mit „{string.Join(" | ", listed.Where(row => row.Email == account).Select(row => row.Roles))}“, "
                + $"Anmeldung={(signIn.Ok ? "gelingt" : $"scheitert ({signIn.Target})")}, Rollen im Bestand=[{string.Join(", ", await Accounts.RolesOf(app, account))}]";
        }
        const string kept = $"Liste unverändert=True, {account} in der Liste mit „Orga“, Anmeldung=gelingt, Rollen im Bestand=[Orga]";

        await using (var session = await OpenEdit(services, account))
        {
            await session.AskDelete(session.Tree().ById("delete-user")!);
            var esc = session.LastDialogOptions?.CloseDialogOnEsc == true;
            await session.Answer("confirm-cancel", () => session.Js.LastFocus == "delete-user");
            var afterCancel = session.Js.LastFocus == "delete-user" && session.Nav.Navigations.Count == 0 && session.StatusLines().Count == 0 && session.PageShown<EditApplicationUser>();
            var keptAfterCancel = await Kept();

            await session.AskDelete(session.Tree().ById("delete-user")!);
            session.Js.Calls.Clear();
            await session.CloseQuestionLikeEsc(() => session.Js.LastFocus == "delete-user");
            checks.That("P6-K1", "Benutzer löschen, „Abbrechen“ und Esc: Die Rückfrage schließt, nichts ändert sich, und der Fokus steht wieder auf „Löschen“",
                esc && afterCancel && session.Js.LastFocus == "delete-user" && session.Nav.Navigations.Count == 0 && session.OpenedDialogs.Count == 2 && await Accounts.Count(app) == before
                && await Accounts.Find(app, account) is not null && session.Errors.Count == 0, $"Esc={esc}, Abbrechen={afterCancel}, Fokus={session.Js.LastFocus}, Konten={await Accounts.Count(app)} {session.ErrorText}");
            var keptAfterEsc = await Kept();
            checks.That("P6-K1", "Benutzer löschen, „Abbrechen“: Die neu geöffnete Benutzerliste zeigt team-west@beispiel.de weiter mit der Rolle „Orga“ und alle Konten wie vorher, und die Anmeldung mit dem bisherigen Passwort gelingt über den Anmeldeweg der App; nach Esc ebenso",
                given && keptAfterCancel == kept && keptAfterEsc == kept, $"vorher: Rolle „Orga“ und Anmeldung={given}; nach Abbrechen: {keptAfterCancel}; nach Esc: {keptAfterEsc}");

            // Das Konto verschwindet in einem zweiten Datenkontext, während die Rückfrage offen ist.
            await session.AskDelete(session.Tree().ById("delete-user")!);
            await Accounts.Identity(app, async (users, _) => await users.DeleteAsync((await users.FindByNameAsync(account))!));
            await session.Answer("confirm-ok", () => session.Nav.Navigations.Count > 0);
            await session.ShowLoaded<ApplicationUsers>();
            checks.That("P6-K1", "Gibt es das Konto beim Bestätigen nicht mehr, zeigt die Statusausgabe den Fehler „Dieses Konto gibt es nicht mehr.“ und keinen Erfolg; die Liste ist neu geladen",
                WentToList(session) && FrameStatus(session, "Dieses Konto gibt es nicht mehr.", "error") && Rows(session).All(r => r.Email != account) && session.Errors.Count == 0, Shown(session));
        }

        // Dasselbe beim Speichern: Das Konto verschwindet, während sein Formular offen ist.
        const string gone = "team-ost@beispiel.de";
        await using (var session = await OpenEdit(services, gone))
        {
            await session.Tick("Orga", true);
            await Accounts.Identity(app, async (users, _) => await users.DeleteAsync((await users.FindByNameAsync(gone))!));
            await session.Save(Pilot.Trigger.SaveButton);
            var alert = session.Tree().ById("save-error");
            checks.That("P6-K1", "Gibt es das Konto beim Speichern nicht mehr, meldet das Formular „Dieses Konto gibt es nicht mehr.“ als Alarm; es entsteht kein Konto und keine Erfolgsmeldung",
                alert?.Attr("role") == "alert" && alert.Text().Contains("Dieses Konto gibt es nicht mehr.") && session.Nav.Navigations.Count == 0 && session.StatusLines().Count == 0
                && await Accounts.Find(app, gone) is null && session.Errors.Count == 0, $"{alert?.Text() ?? "keine Meldung"} {Shown(session)}");
        }
    }

    public static async Task UnknownAccount(IServiceProvider services, Checks checks)
    {
        await using var session = await UiSession.Start<EditApplicationUser>(services, "application-user/gibt-es-nicht/edit", signedIn: true, parameters: new() { ["Id"] = "gibt-es-nicht" });
        await session.Loaded();
        var page = session.PageNode<EditApplicationUser>();
        var empty = page.All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        var link = empty?.All(n => n.Name == "a").SingleOrDefault();
        checks.That("P6-K1", "Direktaufruf einer Bearbeitungsadresse mit unbekannter Id: „Benutzer nicht gefunden“ mit „Dieses Konto gibt es nicht (mehr)“ und dem Link „Alle Benutzer“, kein Fehler und kein Formular",
            page.All(n => n.Name == "h1").Single().Text().Trim() == "Benutzer nicht gefunden" && empty is not null && empty.All(n => n.Name == "h2").Single().Text().Trim() == "Dieses Konto gibt es nicht (mehr)"
            && link?.Text().Trim() == "Alle Benutzer" && session.PathOf(link) == "/application-users" && page.All(n => n.Name == "form").Count() == 0 && session.Errors.Count == 0, $"{page.Text()} {session.ErrorText}");
    }
}

/// <summary>Rollen: Beispiele E4 bis E6 und P6-K2.</summary>
static class RoleList
{
    // Die Abschnitte des Pakets P6 laufen ohne eingetragene Konfiguration: Rollenrechte sind dort nicht eingeschaltet (Issue #36).
    public const string Note = "Rollenrechte sind nicht eingeschaltet: Es ist kein Verwaltungskonto eingetragen. Für die Vorlage Orga ist keine Rolle eingetragen. "
        + "Für die Vorlage Annahme ist keine Rolle eingetragen. Für die Vorlage Tourteam ist keine Rolle eingetragen.";

    public static async Task<UiSession> Open(IServiceProvider services) => await (await UiSession.Start<ApplicationRoles>(services, "application-roles", signedIn: true)).Loaded();

    public static List<(string Name, string Users)> Rows(UiSession session) =>
        session.Tree().All(n => n.Name == "tbody").SelectMany(body => body.All(n => n.Name == "tr")).Select(tr =>
            (tr.All(n => n.HasClass("ctm-row-title")).Single().Text().Trim(), tr.All(n => n.Name == "td" && n.Attr("data-label") == "Benutzer").Single().Text().Trim())).ToList();

    /// <summary>Eine neu geöffnete Rollenliste: Namen und Zähler kommen aus dem Bestand.</summary>
    public static async Task<List<(string Name, string Users)>> FreshRows(IServiceProvider services)
    {
        await using var session = await Open(services);
        return Rows(session);
    }

    public static Node DeleteButton(UiSession session, string roleName) => session.Tree().All(n => n.Name == "button" && n.Attr("aria-label") == $"Rolle {roleName} löschen").Single();

    /// <summary>Trägt den Namen unter „Neue Rolle“ ein und klickt „Rolle anlegen“ (das Absenden des Formulars).</summary>
    public static async Task Create(UiSession session, string name)
    {
        await session.Type("RoleName", name);
        var form = session.Tree().All(n => n.Name == "form" && n.HasClass("ctm-form")).Single();
        _ = form.All(n => n.Name == "button" && n.Attr("type") == "submit" && n.Text().Trim() == "Rolle anlegen").Single();
        await session.Dispatch(form, "onsubmit", EventArgs.Empty);
    }

    private static string Shown(UiSession session) =>
        $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}] ({session.StatusKindShown()}), Meldungen: [{string.Join(" | ", session.VisibleErrors())}], Liste: [{string.Join(" | ", Rows(session))}] {session.ErrorText}";

    public static async Task P6_E4_CreateRole(IServiceProvider services, AppBackend app, Checks checks)
    {
        await using var session = await Open(services);
        // Gegeben: die Rollen „Orga“ und „Annahme“.
        checks.That("P6-E4", "Gegeben: Die Rollenliste zeigt die Rollen „Orga“ und „Annahme“", Rows(session).Select(r => r.Name).Order().SequenceEqual(["Annahme", "Orga"]), Shown(session));
        var page = session.PageNode<ApplicationRoles>();
        checks.That("P6-E4", "Unter „Neue Rolle“ steht das Feld „Name der Rolle“ mit der Schaltfläche „Rolle anlegen“",
            page.All(n => n.Name == "legend").Single().Text().Trim() == "Neue Rolle" && session.LabelOf("f-RoleName") == "Name der Rolle" && session.NativeButton("Rolle anlegen").Attr("type") == "submit", page.Text());

        await Create(session, "Fahrer");

        checks.That("P6-E4", "Die Statusausgabe zeigt „Rolle angelegt: Fahrer.“, mit Statusrolle im gemeinsamen Rahmen",
            session.StatusLines().SequenceEqual(["Rolle angelegt: Fahrer."]) && session.StatusKindShown() == "ok" && session.Tree().ById("status")?.Attr("role") == "status" && session.Tree().Component is MainLayout, Shown(session));
        checks.That("P6-K2", "E4: Nach „Rolle anlegen“ bleibt man auf der Rollenseite, das Feld ist leer, und die neue Zeile steht in der Liste",
            session.Nav.Navigations.Count == 0 && session.PageShown<ApplicationRoles>() && session.Value("RoleName") == "" && Rows(session).Contains(("Fahrer", "0")) && session.VisibleErrors().Count == 0, Shown(session));

        var rows = await FreshRows(services);
        checks.That("P6-E4", "Die neu geöffnete Rollenliste zeigt Orga, Annahme und Fahrer, „Fahrer“ genau einmal und mit 0 Benutzern",
            rows.Count == 3 && new[] { "Orga", "Annahme", "Fahrer" }.All(name => rows.Count(r => r.Name == name) == 1) && rows.Single(r => r.Name == "Fahrer").Users == "0", string.Join(" | ", rows));
        checks.That("P6-K2", "E4: Die Rollenliste steht nach Namen A–Z und zählt die tatsächlichen Zuordnungen", rows.SequenceEqual([("Annahme", "1"), ("Fahrer", "0"), ("Orga", "1")]), string.Join(" | ", rows));

        await using var form = await Users.OpenAdd(services);
        var box = form.RoleBox("Fahrer");
        await form.Tick("Fahrer", true);
        checks.That("P6-E4", "Im Benutzerformular ist „Fahrer“ wählbar", !box.Attributes.ContainsKey("disabled") && form.RoleChoices().SequenceEqual(["Annahme", "Fahrer", "Orga"]) && form.Ticked().SequenceEqual(["Fahrer"]),
            $"[{string.Join(", ", form.RoleChoices())}] angehakt [{string.Join(", ", form.Ticked())}]");
        checks.That("P6-E4", "Keine Renderfehler", session.Errors.Count == 0 && form.Errors.Count == 0, session.ErrorText + form.ErrorText);
    }

    public static async Task P6_E5_DuplicateRole(IServiceProvider services, AppBackend app, Checks checks)
    {
        await using var session = await Open(services);
        // Gegeben: die Rollen „Orga“, „Annahme“ und „Fahrer“.
        checks.That("P6-E5", "Gegeben: Die Rollenliste zeigt „Orga“, „Annahme“ und „Fahrer“", Rows(session).Select(r => r.Name).Order().SequenceEqual(["Annahme", "Fahrer", "Orga"]), Shown(session));

        await Create(session, "Fahrer");

        var field = session.Field("RoleName");
        checks.That("P6-E5", "Am Feld steht „Diese Rolle gibt es schon.“",
            session.ErrorAt("RoleName") == "Diese Rolle gibt es schon." && session.LabelOf("f-RoleName") == "Name der Rolle" && session.StatusLines().Count == 0, Shown(session));
        checks.That("P6-E5", "Der Name bleibt im Feld", session.Value("RoleName") == "Fahrer", session.Value("RoleName"));
        var rows = await FreshRows(services);
        checks.That("P6-E5", "Die neu geöffnete Rollenliste zeigt „Fahrer“ weiterhin genau einmal", rows.Count(r => r.Name == "Fahrer") == 1 && rows.Count == 3 && (await Accounts.RoleNames(app)).Count == 3, string.Join(" | ", rows));
        checks.That("P6-E5", "Feld und Meldung sind verknüpft (aria-invalid, aria-describedby), die Fehlerliste meldet sich als Alarm, der Fokus steht im Feld",
            field.Attr("aria-invalid") == "true" && (field.Attr("aria-describedby") ?? "").Split(' ').Contains("f-RoleName-err") && session.Tree().ById("f-RoleName-err")?.Text().Trim() == "Diese Rolle gibt es schon."
            && session.Tree().ById("err-summary")?.Attr("role") == "alert" && session.Tree().ById("err-summary")!.Text().Contains("Neue Rolle: Diese Rolle gibt es schon.") && session.Js.LastFocus == "f-RoleName",
            $"aria-invalid={field.Attr("aria-invalid")}, Fokus={session.Js.LastFocus}");

        var variants = new List<string>();
        foreach (var name in new[] { "fahrer", " Fahrer ", "FAHRER" })
        {
            await Create(session, name);
            if (session.ErrorAt("RoleName") != "Diese Rolle gibt es schon." || session.Value("RoleName") != name || (await Accounts.RoleNames(app)).Count != 3) variants.Add($"„{name}“: {session.ErrorAt("RoleName") ?? "keine Meldung"}");
        }
        checks.That("P6-E5", "Auch „fahrer“, „ Fahrer “ und „FAHRER“ werden am Feld abgewiesen; es bleibt bei drei Rollen", variants.Count == 0 && !session.PageNode<ApplicationRoles>().Text().Contains("already taken"), string.Join(" | ", variants));
        checks.That("P6-E5", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task FormAndOwnPage(IServiceProvider services, AppBackend app, Checks checks)
    {
        await using (var session = await Open(services))
        {
            var page = session.PageNode<ApplicationRoles>();
            checks.That("P6-K2", "Rollenseite: Überschrift „Rollen“ und vor dem Einschalten der Hinweis „Rollenrechte sind nicht eingeschaltet: …“ mit allen Gründen",
                page.All(n => n.Name == "h1").Single().Text().Trim() == "Rollen" && session.Tree().ById("role-note")?.Text().Trim() == Note, session.Tree().ById("role-note")?.Text());
            await Create(session, "   ");
            checks.That("P6-K2", "Leerer Name: „Bitte Namen der Rolle angeben.“ am Feld, nichts gespeichert",
                session.ErrorAt("RoleName") == "Bitte Namen der Rolle angeben." && session.Field("RoleName").Attr("aria-invalid") == "true" && session.Js.LastFocus == "f-RoleName" && session.StatusLines().Count == 0
                && (await Accounts.RoleNames(app)).Count == 3 && session.Errors.Count == 0, Shown(session));
        }

        // Die bestehende Formularadresse /application-role/add bietet dasselbe Formular als eigene Seite.
        await using var own = await (await UiSession.Start<AddApplicationRole>(services, "application-role/add", signedIn: true)).Loaded();
        var form = own.PageNode<AddApplicationRole>();
        checks.That("P6-K2", "Seite „Neue Rolle“ unter der bestehenden Adresse: dasselbe Feld „Name der Rolle“, „Rolle anlegen“, „Abbrechen“ zur Rollenliste und derselbe Hinweis",
            form.All(n => n.Name == "h1").Single().Text().Trim() == "Neue Rolle" && own.LabelOf("f-RoleName") == "Name der Rolle" && own.NativeButton("Rolle anlegen").Attr("type") == "submit"
            && own.PathOf(form.All(n => n.Name == "a" && n.Text().Trim() == "Abbrechen").Single()) == "/application-roles" && form.Text().Contains(Note), form.Text());
        await Create(own, "Fahrer");
        var rejected = own.ErrorAt("RoleName") == "Diese Rolle gibt es schon." && own.Nav.Navigations.Count == 0;
        await Create(own, "Helfer");
        var went = own.Nav.Navigations.SequenceEqual([("http://localhost/application-roles", false)]);
        await own.ShowLoaded<ApplicationRoles>();
        checks.That("P6-K2", "Seite „Neue Rolle“: Ein doppelter Name wird am Feld abgewiesen; das Anlegen führt zur Rollenliste mit derselben Meldung „Rolle angelegt: Helfer.“ und der neuen Zeile",
            rejected && went && own.StatusLines().SequenceEqual(["Rolle angelegt: Helfer."]) && own.Tree().ById("status")?.Attr("role") == "status" && Rows(own).Contains(("Helfer", "0")) && own.Js.LastFocus == "page-title"
            && (await FreshRows(services)).Select(r => r.Name).SequenceEqual(["Annahme", "Fahrer", "Helfer", "Orga"]) && own.Errors.Count == 0, $"abgewiesen={rejected}, Wechsel={went}, {Shown(own)}");
    }

    public static async Task P6_E6_DeleteRole(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Gegeben: die Rolle „Annahme“, die nur annahme@beispiel.de hat.
        var holders = await Accounts.Identity(app, async (users, _) => (await users.GetUsersInRoleAsync("Annahme")).Select(u => u.Email).ToList());
        await using var session = await Open(services);
        checks.That("P6-E6", "Gegeben: Die Rolle „Annahme“ hat nur annahme@beispiel.de; die Rollenliste zählt bei ihr 1 Benutzer",
            holders.SequenceEqual([Accounts.Annahme]) && Rows(session).SequenceEqual([("Annahme", "1"), ("Orga", "1")]), $"[{string.Join(", ", holders)}] {Shown(session)}");

        var delete = DeleteButton(session, "Annahme");
        await session.AskDelete(delete);
        var question = session.Question()!;
        checks.That("P6-E6", "Die Rückfrage lautet wörtlich wie im Beispiel und nennt annahme@beispiel.de",
            question.ById("confirm-text")?.Text() == "Die Rolle „Annahme“ wird gelöscht und 1 Konto entzogen: annahme@beispiel.de. Die Konten bleiben bestehen und können sich weiter anmelden. Das lässt sich nicht rückgängig machen.",
            question.ById("confirm-text")?.Text());
        checks.That("P6-K2", "E6: Die Rückfrage hat den Titel „Rolle löschen?“ und die Schaltflächen „Abbrechen“ und „Rolle löschen“; vor dem Bestätigen ist nichts gelöscht",
            session.OpenedDialogs.SequenceEqual(["Rolle löschen?"]) && question.ById("confirm-ok")?.Text().Trim() == "Rolle löschen" && question.ById("confirm-cancel")?.Text().Trim() == "Abbrechen"
            && delete.Text().Trim() == "Löschen" && (await Accounts.RoleNames(app)).SequenceEqual(["Annahme", "Orga"]), string.Join(", ", session.OpenedDialogs));

        await session.Answer("confirm-ok", () => session.StatusLines().Count > 0);
        checks.That("P6-K2", "E6: Nach dem Löschen meldet die Statusausgabe „Rolle gelöscht: Annahme.“, die Liste ist neu geladen und der Fokus steht auf der Seitenüberschrift",
            session.StatusLines().SequenceEqual(["Rolle gelöscht: Annahme."]) && session.StatusKindShown() == "ok" && session.Tree().ById("status")?.Attr("role") == "status" && Rows(session).SequenceEqual([("Orga", "1")])
            && session.Js.LastFocus == "page-title" && session.Nav.Navigations.Count == 0, Shown(session));
        var roles = await FreshRows(services);
        checks.That("P6-E6", "Danach zeigt die neu geöffnete Rollenliste nur „Orga“", roles.Select(r => r.Name).SequenceEqual(["Orga"]) && (await Accounts.RoleNames(app)).SequenceEqual(["Orga"]), string.Join(" | ", roles));
        var users = await Users.FreshRows(services);
        checks.That("P6-E6", "Die neu geöffnete Benutzerliste zeigt bei annahme@beispiel.de „keine“", users.Contains((Accounts.Annahme, "keine")) && users.Count == 5, string.Join(" | ", users));
        var signIn = await app.SignIn(Accounts.Annahme, Accounts.EntryOf(Accounts.Annahme));
        checks.That("P6-E6", "annahme@beispiel.de kann sich weiter anmelden, über den Anmeldeweg der App mit dem gespeicherten Passwort", signIn.Ok && await Accounts.Find(app, Accounts.Annahme) is not null, signIn.Target);
        checks.That("P6-E6", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task CancelAndRejectedDelete(IServiceProvider services, AppBackend app, Checks checks)
    {
        await using var session = await Open(services);
        var delete = DeleteButton(session, "Orga");
        var buttonId = delete.Attr("id")!;
        // Nach dem Öffnen der Seite bekommt ein zweites Konto die Rolle, in einem zweiten Datenkontext.
        var shownBefore = Rows(session);
        await Accounts.Identity(app, async (users, _) => await users.AddToRoleAsync((await users.FindByNameAsync(Accounts.TeamNord))!, "Orga"));
        await session.AskDelete(delete);
        var esc = session.LastDialogOptions?.CloseDialogOnEsc == true;
        checks.That("P6-K2", "Die Rückfrage liest die Konten beim Öffnen frisch und nicht aus der angezeigten Liste: Sie nennt auch das Konto, das die Rolle erst danach bekam",
            shownBefore.SequenceEqual([("Orga", "1")])
            && session.Question()!.ById("confirm-text")?.Text() == $"Die Rolle „Orga“ wird gelöscht und 2 Konten entzogen: {Accounts.Orga}, {Accounts.TeamNord}. Die Konten bleiben bestehen und können sich weiter anmelden. Das lässt sich nicht rückgängig machen.",
            session.Question()!.ById("confirm-text")?.Text());
        await session.Answer("confirm-cancel", () => session.Js.LastFocus == buttonId);
        var afterCancel = session.Js.LastFocus == buttonId && session.StatusLines().Count == 0;
        await session.AskDelete(DeleteButton(session, "Orga"));
        session.Js.Calls.Clear();
        await session.CloseQuestionLikeEsc(() => session.Js.LastFocus == buttonId);
        checks.That("P6-K2", "Rolle löschen, „Abbrechen“ und Esc: Die Rückfrage schließt, die Rolle und ihre Zuordnung bleiben, und der Fokus steht wieder auf „Löschen“ der Zeile",
            esc && afterCancel && session.Js.LastFocus == buttonId && Rows(session).SequenceEqual([("Orga", "2")]) && (await Accounts.RolesOf(app, Accounts.Orga)).SequenceEqual(["Orga"]) && session.StatusLines().Count == 0
            && session.Errors.Count == 0, $"Esc={esc}, Abbrechen={afterCancel}, Fokus={session.Js.LastFocus}, {Shown(session)}");

        // Die Rolle verschwindet in einem zweiten Datenkontext, während die Rückfrage offen ist.
        await session.AskDelete(DeleteButton(session, "Orga"));
        await Accounts.Identity(app, async (_, roles) => await roles.DeleteAsync((await roles.FindByNameAsync("Orga"))!));
        await session.Answer("confirm-ok", () => session.StatusLines().Count > 0);
        checks.That("P6-K2", "Gibt es die Rolle beim Bestätigen nicht mehr, zeigt die Statusausgabe den Fehler „Diese Rolle gibt es nicht mehr.“ und keinen Erfolg; die Liste ist neu geladen",
            session.StatusLines().SequenceEqual(["Diese Rolle gibt es nicht mehr."]) && session.StatusKindShown() == "error" && Rows(session).Count == 0 && session.Js.LastFocus == "page-title" && session.Errors.Count == 0, Shown(session));
    }

    public static async Task EmptyStates(IServiceProvider services, Checks checks)
    {
        await using var session = await Open(services);
        var empty = session.PageNode<ApplicationRoles>().All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        checks.That("P6-K2", "Ohne Rollen zeigt die Rollenliste „Noch keine Rollen“ mit „Legen Sie unten eine Rolle an.“ und darunter das Formular „Neue Rolle“",
            empty is not null && empty.All(n => n.Name == "h2").Single().Text().Trim() == "Noch keine Rollen" && empty.All(n => n.Name == "p").Single().Text().Trim() == "Legen Sie unten eine Rolle an."
            && session.Tree().All(n => n.Name == "table").Count() == 0 && session.LabelOf("f-RoleName") == "Name der Rolle" && session.Errors.Count == 0, $"{empty?.Text()} {session.ErrorText}");

        await using var form = await Users.OpenAdd(services);
        var group = form.PageNode<AddApplicationUser>().All(n => n.Name == "fieldset" && n.All(c => c.Name == "legend" && c.Text().Trim() == "Rollen").Any()).Single();
        checks.That("P6-K1", "Ohne Rollen zeigt das Benutzerformular in der Gruppe „Rollen“ den Hinweis „Noch keine Rollen angelegt.“",
            group.All(n => n.Name == "p").Single().Text().Trim() == "Noch keine Rollen angelegt." && form.RoleChoices().Count == 0 && form.Errors.Count == 0, group.Text());
    }

    /// <summary>Namen erscheinen immer als Text: Rolle „&lt;b&gt;Fahrer&lt;/b&gt;“ ohne Konto, „Müller &amp; Söhne“ mit zwei Konten.</summary>
    public static async Task NamesAreText(IServiceProvider services, AppBackend app, Checks checks)
    {
        const string bold = "<b>Fahrer</b>";
        const string firm = "Müller & Söhne";
        await using var session = await Open(services);
        await Create(session, bold);
        var created = session.StatusLines().SequenceEqual([$"Rolle angelegt: {bold}."]);
        await Create(session, firm);
        checks.That("P6-K2", "Rollen mit den Namen „<b>Fahrer</b>“ und „Müller & Söhne“ anlegen: Statusausgabe und Liste zeigen die Namen wörtlich, ohne zusätzliches Element",
            created && session.StatusLines().SequenceEqual([$"Rolle angelegt: {firm}."]) && Rows(session).SequenceEqual([(bold, "0"), (firm, "0")]) && session.Tree().All(n => n.Name == "b").Count() == 0
            && (await Accounts.RoleNames(app)).SequenceEqual([bold, firm]), Shown(session));

        // Zwei Konten bekommen „Müller & Söhne“ über das Benutzerformular.
        var saved = new List<string>();
        foreach (var account in new[] { Accounts.TeamNord, Accounts.Orga })
        {
            await using var form = await Users.OpenEdit(services, account);
            if (!form.RoleChoices().SequenceEqual([bold, firm]) || form.Tree().All(n => n.Name == "b").Any()) saved.Add($"Checkboxen: [{string.Join(", ", form.RoleChoices())}]");
            await form.Tick(firm, true);
            await form.Save(Pilot.Trigger.SaveButton);
            await form.ShowLoaded<ApplicationUsers>();
            saved.AddRange(form.StatusLines());
        }
        var users = await Users.FreshRows(services);
        checks.That("P6-K1", "Checkbox-Beschriftung, Statusausgabe und Benutzerliste zeigen „Müller & Söhne“ wörtlich",
            saved.SequenceEqual([$"Benutzer gespeichert: {Accounts.TeamNord} ({firm}).", $"Benutzer gespeichert: {Accounts.Orga} ({firm})."]) && users.Contains((Accounts.TeamNord, firm)) && users.Contains((Accounts.Orga, firm)),
            $"{string.Join(" | ", saved)} | {string.Join(" | ", users)}");

        await using var list = await Open(services);
        await list.AskDelete(DeleteButton(list, bold));
        var none = list.Question()!;
        var noneText = none.ById("confirm-text")?.Text();
        var noneClean = none.All(n => n.Name == "b").Count() == 0 && none.All(n => n.Name == "p").Count() == 1;
        await list.Answer("confirm-ok", () => list.StatusLines().Count > 0);
        checks.That("P6-K2", "Rückfrage für eine Rolle ohne Konto: „Die Rolle „<b>Fahrer</b>“ wird gelöscht. Kein Konto hat sie. Das lässt sich nicht rückgängig machen.“; der Name steht wörtlich da, im Dialog entsteht kein zusätzliches Element",
            noneText == $"Die Rolle „{bold}“ wird gelöscht. Kein Konto hat sie. Das lässt sich nicht rückgängig machen." && noneClean && list.StatusLines().SequenceEqual([$"Rolle gelöscht: {bold}."])
            && Rows(list).SequenceEqual([(firm, "2")]), $"{noneText} | {Shown(list)}");

        await list.AskDelete(DeleteButton(list, firm));
        var two = list.Question()!;
        var twoText = two.ById("confirm-text")?.Text();
        await list.Answer("confirm-ok", () => list.StatusLines().Count > 0);
        users = await Users.FreshRows(services);
        checks.That("P6-K2", "Rückfrage für eine Rolle mit zwei Konten: „… und 2 Konten entzogen: orga@beispiel.de, team-nord@beispiel.de. …“, Konten nach E-Mail A–Z; danach haben beide Konten „keine“ Rolle und bestehen weiter",
            twoText == $"Die Rolle „{firm}“ wird gelöscht und 2 Konten entzogen: {Accounts.Orga}, {Accounts.TeamNord}. Die Konten bleiben bestehen und können sich weiter anmelden. Das lässt sich nicht rückgängig machen."
            && list.StatusLines().SequenceEqual([$"Rolle gelöscht: {firm}."]) && Rows(list).Count == 0 && users.Contains((Accounts.Orga, "keine")) && users.Contains((Accounts.TeamNord, "keine")) && users.Count == 5
            && await Accounts.CanSignIn(app, Accounts.TeamNord, Accounts.EntryOf(Accounts.TeamNord)) && list.Errors.Count == 0, $"{twoText} | {Shown(list)}");
    }
}

/// <summary>P6-K3: Die Berechtigungen bleiben, wie sie sind. Die Endpunkte und die Seiten der App verlangen die Anmeldung und sonst nichts.</summary>
static class Access
{
    private const string UsersPath = "odata/Identity/ApplicationUsers";
    private const string RolesPath = "odata/Identity/ApplicationRoles";

    private static StringContent Json(object body) => new(System.Text.Json.JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    public static async Task Endpoints(AppBackend app, Checks checks)
    {
        var target = (await Accounts.Find(app, Accounts.Annahme))!;
        var accountsBefore = await Accounts.Count(app);
        var rolesBefore = await Accounts.RoleNames(app);

        // Gast: ohne Anmeldung, lesend und schreibend.
        using (var guest = app.Client())
        {
            var answers = new List<string>();
            async Task Try(string what, Task<HttpResponseMessage> request)
            {
                using var response = await request;
                var body = await response.Content.ReadAsStringAsync();
                // Seit Issue #36 antwortet eine Adresse ohne Anmeldung mit 401, ohne Weiterleitung und ohne Daten.
                var refusedWith401 = response.StatusCode == HttpStatusCode.Unauthorized && AppBackend.LocationOf(response).Length == 0;
                if (!refusedWith401 || body.Contains("beispiel.de") || body.Contains("Orga")) answers.Add($"{what}: {(int)response.StatusCode} {AppBackend.LocationOf(response)}");
            }
            await Try("Benutzer lesen", guest.GetAsync($"{UsersPath}?$expand=Roles"));
            await Try("Konto lesen", guest.GetAsync($"{UsersPath}('{target.Id}')?$expand=Roles"));
            await Try("Rollen lesen", guest.GetAsync(RolesPath));
            await Try("Benutzer anlegen", guest.PostAsync(UsersPath, Json(new { Email = "gast@beispiel.de", Password = Accounts.NewEntry() })));
            await Try("Benutzer ändern", guest.PatchAsync($"{UsersPath}('{target.Id}')", Json(new { Email = "gast@beispiel.de" })));
            await Try("Benutzer löschen", guest.DeleteAsync($"{UsersPath}('{target.Id}')"));
            await Try("Rolle anlegen", guest.PostAsync(RolesPath, Json(new { Name = "Gast" })));
            var orga = await Accounts.Identity(app, async (_, roles) => (await roles.FindByNameAsync("Orga"))!.Id);
            await Try("Rolle löschen", guest.DeleteAsync($"{RolesPath}('{orga}')"));
            var after = await Accounts.Find(app, Accounts.Annahme);
            checks.That("P6-K3", "Gast: Jeder Identity-Endpunkt für Benutzer und Rollen weist mit 401 ab, lesend wie schreibend; der Bestand bleibt unverändert",
                answers.Count == 0 && await Accounts.Count(app) == accountsBefore && (await Accounts.RoleNames(app)).SequenceEqual(rolesBefore) && after is { Email: Accounts.Annahme }
                && await Accounts.Find(app, "gast@beispiel.de") is null, string.Join(" | ", answers));
        }

        // Angemeldet ohne Rolle und angemeldet mit Rolle: beide gleich zugelassen.
        const string plain = "team-nord-neu@beispiel.de";
        var plainEntry = Accounts.EntryOf(Accounts.TeamNord);
        var results = new List<string>();
        foreach (var (who, entry, expectedRoles) in new[] { (plain, plainEntry, 0), (Accounts.Orga, Accounts.EntryOf(Accounts.Orga), 1) })
        {
            var roles = await Accounts.RolesOf(app, who);
            var signIn = await app.SignIn(who, entry);
            using var client = app.Client(signIn.Cookie);
            using var users = await client.GetAsync($"{UsersPath}?$expand=Roles");
            using var roleList = await client.GetAsync(RolesPath);
            var name = $"Zugriff {expectedRoles}";
            using var create = await client.PostAsync(RolesPath, Json(new { Name = name }));
            var createdId = await Accounts.Identity(app, async (_, manager) => (await manager.FindByNameAsync(name))?.Id);
            using var remove = await client.DeleteAsync($"{RolesPath}('{createdId}')");
            var usersBody = await users.Content.ReadAsStringAsync();

            // Kontoänderungen: Konto anlegen, sein Passwort ändern, Konto löschen.
            var account = $"zugriff-{expectedRoles}@beispiel.de";
            var changedEntry = Accounts.NewEntry();
            using var createAccount = await client.PostAsync(UsersPath, Json(new { Email = account, Password = Accounts.NewEntry() }));
            var accountId = (await Accounts.Find(app, account))?.Id;
            using var changeAccount = await client.PatchAsync($"{UsersPath}('{accountId}')", Json(new { Password = changedEntry }));
            var changed = await Accounts.CanSignIn(app, account, changedEntry);
            using var removeAccount = await client.DeleteAsync($"{UsersPath}('{accountId}')");
            var gone = accountId is not null && await Accounts.Find(app, account) is null;

            results.Add($"Rollen={roles.Count == expectedRoles}, angemeldet={signIn.Ok}, Benutzer={(int)users.StatusCode}/{usersBody.Contains(Accounts.Annahme)}, Rollenliste={(int)roleList.StatusCode}, anlegen={(int)create.StatusCode}, löschen={(int)remove.StatusCode}, "
                + $"Konto anlegen={(int)createAccount.StatusCode}, Konto ändern={(int)changeAccount.StatusCode}/{changed}, Konto löschen={(int)removeAccount.StatusCode}/{gone}");
        }
        checks.That("P6-K3", "Ein angemeldetes Konto ohne Rolle und eines mit Rolle sind an den Identity-Endpunkten gleich zugelassen: Benutzer und Rollen lesen, Rolle anlegen und löschen, Konto anlegen, ändern und löschen",
            results.Count == 2 && results.All(r => r == "Rollen=True, angemeldet=True, Benutzer=200/True, Rollenliste=200, anlegen=201, löschen=204, Konto anlegen=201, Konto ändern=204/True, Konto löschen=204/True")
            && (await Accounts.RoleNames(app)).SequenceEqual(rolesBefore) && await Accounts.Count(app) == accountsBefore, string.Join(" | ", results));

        // G5: Die App des Abschnitts arbeitet auf der frischen SQLite-Datei und kennt als Mailserver nur das Test-Postfach.
        var settings = app.Services.GetRequiredService<IConfiguration>();
        var mailbox = Store.Mailbox!;
        checks.That("P6-K4", "Die App des Abschnitts läuft wie im Betrieb (Umgebung Production, ohne Entwicklungszugang) auf der frischen SQLite-Datenbank, und ihre Mail-Einstellungen zeigen auf das Test-Postfach",
            app.Services.GetRequiredService<IHostEnvironment>().IsProduction() && settings["DatabaseProvider"] == "Sqlite" && settings["Smtp:Host"] == IPAddress.Loopback.ToString()
            && settings.GetValue<int>("Smtp:Port") == mailbox.Port && app.Url.IsLoopback && !(await app.SignIn("admin", "admin")).Ok,
            $"Umgebung={app.Services.GetRequiredService<IHostEnvironment>().EnvironmentName}, Datenbank={settings["DatabaseProvider"]}, Smtp={settings["Smtp:Host"]}:{settings["Smtp:Port"]}");

        // G2: keine Migration. Der Identity-Speicher der App arbeitet auf dem bestehenden Modell.
        await using var scope = app.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var defined = identity.Database.GetMigrations().ToList();
        var applied = (await identity.Database.GetAppliedMigrationsAsync()).ToList();
        var pending = identity.Database.HasPendingModelChanges();
        checks.That("P6-K3", "Das Datenmodell bleibt: Der Identity-Speicher hat weiter genau seine eine bestehende Migration, sie ist angewendet, und das Modell verlangt keine neue",
            defined.SequenceEqual(["20240104124532_Initial"]) && defined.All(applied.Contains) && !pending, $"Migrationen=[{string.Join(", ", defined)}], Modell weicht ab={pending}");
    }

    /// <summary>
    /// Ein Seitenaufruf wie vom Browser, über den Router der App (App.razor, Routes.razor mit AuthorizeRouteView).
    /// Außerhalb der Entwicklung baut die App die Adresse ihres eigenen Clients aus X-Forwarded-Proto und nimmt sonst
    /// https an. Der Lauf hat kein TLS; die Anfrage nennt „http“ deshalb so, wie es hinter zwei Proxys ankommt: Den
    /// letzten Eintrag verbraucht die App für das Schema der Anfrage, der verbleibende gilt für ihren Client.
    /// </summary>
    private static HttpClient Browser(AppBackend app, string? cookie = null)
    {
        var client = app.Client(cookie);
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "http, http");
        return client;
    }

    private static string Plain(string markup) => WebUtility.HtmlDecode(Regex.Replace(markup, "<[^>]+>", string.Empty)).Trim();

    /// <summary>Was die ausgelieferte Seite zeigt: Überschrift, Zeilen der Liste, Felder für E-Mail und Rollenname, Rollenhaken.</summary>
    private static string Seen(string html)
    {
        var title = Regex.Match(html, "<h1 id=\"page-title\"[^>]*>(.*?)</h1>", RegexOptions.Singleline) is { Success: true } h1 ? Plain(h1.Groups[1].Value) : "keine Seite";
        var rows = Regex.Matches(html, "<span class=\"ctm-row-title\">(.*?)</span>", RegexOptions.Singleline).Select(m => Plain(m.Groups[1].Value)).Order(StringComparer.Ordinal);
        var fields = Regex.Matches(html, "<input[^>]* name=\"(Email|RoleName)\"[^>]* value=\"([^\"]*)\"").Select(m => $"{m.Groups[1].Value}={WebUtility.HtmlDecode(m.Groups[2].Value)}");
        var boxes = Regex.Matches(html, "<input type=\"checkbox\"[^>]* name=\"Roles\" value=\"([^\"]*)\"( checked)?").Select(m => $"{WebUtility.HtmlDecode(m.Groups[1].Value)}{(m.Groups[2].Success ? " (gesetzt)" : string.Empty)}").Order(StringComparer.Ordinal);
        return $"„{title}“ Zeilen=[{string.Join(", ", rows)}] Felder=[{string.Join(", ", fields)}] Rollenhaken=[{string.Join(", ", boxes)}]";
    }

    /// <summary>
    /// Die fünf Verwaltungsseiten über den Router der App, in den drei Anmeldeständen: Gast, angemeldet ohne Rolle,
    /// angemeldet mit Rolle. Die App liefert jede Seite fertig aufgebaut aus; ihre Daten liest die Seite dabei über
    /// den SecurityService mit dem Cookie der Anfrage.
    /// </summary>
    public static async Task Pages(AppBackend app, Checks checks)
    {
        var target = (await Accounts.Find(app, Accounts.Annahme))!;
        var accounts = string.Join(", ", (await Accounts.Identity(app, async (users, _) => await users.Users.Select(u => u.UserName!).ToListAsync())).Order(StringComparer.Ordinal));
        var roleNames = await Accounts.RoleNames(app);
        var roles = string.Join(", ", roleNames);
        var ticked = await Accounts.RolesOf(app, Accounts.Annahme);
        var boxes = string.Join(", ", roleNames.Select(name => ticked.Contains(name) ? $"{name} (gesetzt)" : name));
        var pages = new (string Path, string Shows)[]
        {
            ("application-users", $"„Benutzer“ Zeilen=[{accounts}] Felder=[] Rollenhaken=[]"),
            ("application-user/add", $"„Neuer Benutzer“ Zeilen=[] Felder=[Email=] Rollenhaken=[{roles}]"),
            ($"application-user/{target.Id}/edit", $"„{Accounts.Annahme}“ Zeilen=[] Felder=[Email={Accounts.Annahme}] Rollenhaken=[{boxes}]"),
            ("application-roles", $"„Rollen“ Zeilen=[{roles}] Felder=[RoleName=] Rollenhaken=[]"),
            ("application-role/add", "„Neue Rolle“ Zeilen=[] Felder=[RoleName=] Rollenhaken=[]")
        };
        checks.That("P6-K3", "Gegeben für die Seitenaufrufe: Der Bestand hat Konten und Rollen, und annahme@beispiel.de hat mindestens eine Rolle",
            accounts.Contains(Accounts.Orga) && roleNames.Count >= 2 && ticked.Count >= 1, $"Konten=[{accounts}], Rollen=[{roles}], Rollen von {Accounts.Annahme}=[{string.Join(", ", ticked)}]");

        // Gast: Jede Verwaltungsadresse leitet zur Anmeldung und liefert nichts aus der Verwaltung.
        var refused = new List<string>();
        using (var guest = Browser(app))
        {
            foreach (var (path, _) in pages)
            {
                using var response = await guest.GetAsync(path);
                var body = await response.Content.ReadAsStringAsync();
                var location = AppBackend.LocationOf(response);
                var toLogin = response.StatusCode == HttpStatusCode.Redirect && location.EndsWith($"/Account/Login?ReturnUrl={Uri.EscapeDataString("/" + path)}", StringComparison.Ordinal);
                var way = $"{(int)response.StatusCode} {location}";
                var atLogin = false;
                var loginBody = string.Empty;
                if (toLogin)
                {
                    // Der Weg, auf den die App den Gast schickt, endet auf ihrer Anmeldeseite.
                    using var next = await guest.GetAsync(new Uri(location).PathAndQuery.TrimStart('/'));
                    var loginPath = AppBackend.LocationOf(next);
                    way += $" -> {(int)next.StatusCode} {loginPath}";
                    if (next.StatusCode == HttpStatusCode.Redirect && loginPath == $"/Login?redirectUrl={Uri.EscapeDataString("/" + path)}")
                    {
                        using var login = await guest.GetAsync(loginPath.TrimStart('/'));
                        loginBody = await login.Content.ReadAsStringAsync();
                        way += $" -> {(int)login.StatusCode}";
                        // Die Anmeldeseite aus Paket P5: Ihr Formular trägt die Feldnamen der Aktion Account/Login.
                        atLogin = login.StatusCode == HttpStatusCode.OK && loginBody.Contains("name=\"userName\"") && loginBody.Contains("name=\"password\"");
                    }
                }
                if (!atLogin || new[] { body, loginBody }.Any(text => text.Contains("page-title") || text.Contains("ctm-row-title") || text.Contains("beispiel.de")))
                    refused.Add($"/{path}: {way} {Seen(body)}");
            }
        }
        checks.That("P6-K3", "Gast: Der Router der App weist den Aufruf jeder der fünf Verwaltungsseiten ab und leitet zur Anmeldeseite; die Antwort enthält keine Seite, kein Konto und keine Rolle",
            refused.Count == 0, string.Join(" | ", refused));

        // Angemeldet ohne Rolle und angemeldet mit Rolle: Beide bekommen jede Seite, mit denselben Inhalten.
        const string plain = "team-nord-neu@beispiel.de";
        var expected = pages.Select(page => $"/{page.Path}: 200 {page.Shows}").ToList();
        var opened = new List<string>();
        foreach (var (who, entry, withRole) in new[] { (plain, Accounts.EntryOf(Accounts.TeamNord), false), (Accounts.Orga, Accounts.EntryOf(Accounts.Orga), true) })
        {
            var signIn = await app.SignIn(who, entry);
            var holdsRole = (await Accounts.RolesOf(app, who)).Count > 0;
            using var browser = Browser(app, signIn.Cookie);
            var shown = new List<string>();
            foreach (var (path, _) in pages)
            {
                using var response = await browser.GetAsync(path);
                shown.Add($"/{path}: {(int)response.StatusCode} {Seen(await response.Content.ReadAsStringAsync())}{AppBackend.LocationOf(response)}");
            }
            if (!signIn.Ok || holdsRole != withRole || !shown.SequenceEqual(expected)) opened.Add($"{who} (angemeldet={signIn.Ok}, hat Rolle={holdsRole}): {string.Join(" ; ", shown)}");
        }
        checks.That("P6-K3", "Ein angemeldetes Konto ohne Rolle und eines mit Rolle öffnen über den Router der App dieselben fünf Verwaltungsseiten: Benutzerliste mit allen Konten, beide Benutzerformulare mit Rollenhaken, Rollenliste und „Neue Rolle“",
            opened.Count == 0, $"{string.Join(" | ", opened)} -- erwartet: {string.Join(" ; ", expected)}");
    }

    /// <summary>
    /// Die Kontoänderungen mit beiden angemeldeten Konten: Jedes legt über die Seiten der Verwaltung eine Rolle und
    /// einen Benutzer an, ändert dessen Rollen und Passwort und löscht beide wieder. Die Sitzungen der Oberfläche
    /// tragen dabei das Anmelde-Cookie des jeweiligen Kontos; die Endpunkte der App entscheiden über den Zugriff.
    /// </summary>
    public static async Task Changes(IServiceProvider services, AppBackend app, Checks checks)
    {
        const string plain = "team-nord-neu@beispiel.de";
        var accountsBefore = await Accounts.Count(app);
        var rolesBefore = await Accounts.RoleNames(app);
        var done = new List<string>();
        try
        {
            foreach (var (who, entry, withRole, number) in new[] { (plain, Accounts.EntryOf(Accounts.TeamNord), false, 1), (Accounts.Orga, Accounts.EntryOf(Accounts.Orga), true, 2) })
            {
                var holdsRole = (await Accounts.RolesOf(app, who)).Count > 0;
                await app.SignInUi(who, entry);
                var steps = await Manage(services, app, $"verwaltung-{number}@beispiel.de", $"Verwaltung {number}");
                done.Add($"hat Rolle={holdsRole == withRole}; {string.Join(" ; ", steps)}");
            }
        }
        finally
        {
            // Die folgenden Fälle arbeiten wieder als Orga.
            await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        }

        const string expected = "hat Rolle=True; Rolle anlegen: [Rolle angelegt: <Rolle>.] im Bestand=True"
            + " ; Benutzer anlegen: [Benutzer gespeichert: <Konto> (<Rolle>).] zur Liste=True, Rollen=[<Rolle>], Anmeldung=True"
            + " ; Benutzer bearbeiten: [Benutzer gespeichert: <Konto> (Orga).] zur Liste=True, Rollen=[Orga], Anmeldung mit neuem Passwort=True, mit altem=False"
            + " ; Benutzer löschen: [Benutzer gelöscht: <Konto>.] zur Liste=True, Konto fehlt=True, Anmeldung=False"
            + " ; Rolle löschen: [Rolle gelöscht: <Rolle>.] Rolle fehlt=True"
            + " ; Renderfehler=0";
        checks.That("P6-K3", "Ein angemeldetes Konto ohne Rolle und eines mit Rolle nutzen dieselben Verwaltungswege mit demselben Ergebnis: Rolle anlegen, Benutzer mit Rolle anlegen, Rollen und Passwort ändern, Benutzer löschen, Rolle löschen",
            done.Count == 2 && done.All(result => result == expected) && await Accounts.Count(app) == accountsBefore && (await Accounts.RoleNames(app)).SequenceEqual(rolesBefore) && app.UiUser == Accounts.Orga,
            $"{string.Join(" | ", done)} -- erwartet je Konto: {expected}");
    }

    /// <summary>Ein Durchgang durch die Verwaltung über ihre Seiten, mit dem Konto, das gerade für die Oberfläche angemeldet ist.</summary>
    private static async Task<List<string>> Manage(IServiceProvider services, AppBackend app, string account, string role)
    {
        string Neutral(IEnumerable<string> lines) => $"[{string.Join(" | ", lines)}]".Replace(account, "<Konto>").Replace(role, "<Rolle>");
        var steps = new List<string>();
        var renderErrors = 0;

        await using (var session = await RoleList.Open(services))
        {
            await RoleList.Create(session, role);
            steps.Add($"Rolle anlegen: {Neutral(session.StatusLines())} im Bestand={(await Accounts.RoleNames(app)).Contains(role)}");
            renderErrors += session.Errors.Count;
        }

        var first = Accounts.NewEntry();
        await using (var session = await Users.OpenAdd(services))
        {
            await session.Type("Email", account);
            await session.Tick(role, true);
            await session.Type("Password", first);
            await session.Type("ConfirmPassword", first);
            await session.Save(Pilot.Trigger.SaveButton);
            var toList = Users.WentToList(session);
            if (toList) await session.ShowLoaded<ApplicationUsers>();
            steps.Add($"Benutzer anlegen: {Neutral(session.StatusLines())} zur Liste={toList}, Rollen={Neutral(await Accounts.RolesOf(app, account))}, Anmeldung={await Accounts.CanSignIn(app, account, first)}");
            renderErrors += session.Errors.Count;
        }

        var second = Accounts.NewEntry();
        await using (var session = await Users.OpenEdit(services, account))
        {
            await session.Tick(role, false);
            await session.Tick("Orga", true);
            await session.Type("Password", second);
            await session.Type("ConfirmPassword", second);
            await session.Save(Pilot.Trigger.SaveButton);
            var toList = Users.WentToList(session);
            if (toList) await session.ShowLoaded<ApplicationUsers>();
            steps.Add($"Benutzer bearbeiten: {Neutral(session.StatusLines())} zur Liste={toList}, Rollen={Neutral(await Accounts.RolesOf(app, account))}, "
                + $"Anmeldung mit neuem Passwort={await Accounts.CanSignIn(app, account, second)}, mit altem={await Accounts.CanSignIn(app, account, first)}");
            renderErrors += session.Errors.Count;
        }

        await using (var session = await Users.OpenEdit(services, account))
        {
            await session.AskDelete(session.Tree().ById("delete-user")!);
            await session.Answer("confirm-ok", () => session.Nav.Navigations.Count > 0);
            var toList = Users.WentToList(session);
            if (toList) await session.ShowLoaded<ApplicationUsers>();
            steps.Add($"Benutzer löschen: {Neutral(session.StatusLines())} zur Liste={toList}, Konto fehlt={await Accounts.Find(app, account) is null}, Anmeldung={await Accounts.CanSignIn(app, account, second)}");
            renderErrors += session.Errors.Count;
        }

        await using (var session = await RoleList.Open(services))
        {
            await session.AskDelete(RoleList.DeleteButton(session, role));
            await session.Answer("confirm-ok", () => session.StatusLines().Count > 0);
            steps.Add($"Rolle löschen: {Neutral(session.StatusLines())} Rolle fehlt={!(await Accounts.RoleNames(app)).Contains(role)}");
            renderErrors += session.Errors.Count;
        }

        steps.Add($"Renderfehler={renderErrors}");
        return steps;
    }

    /// <summary>Schutzattribute, Routen und Dienste per Reflexion und Quelltext.</summary>
    public static void Sources(Checks checks)
    {
        static bool PlainAuthorize(Type type) => type.GetCustomAttributes<AuthorizeAttribute>().ToList() is [{ Roles: null, Policy: null, AuthenticationSchemes: null }];

        var pages = new[] { typeof(ApplicationUsers), typeof(AddApplicationUser), typeof(EditApplicationUser), typeof(ApplicationRoles), typeof(AddApplicationRole) };
        var routes = pages.SelectMany(p => p.GetCustomAttributes<RouteAttribute>()).Select(r => r.Template).ToList();
        checks.That("P6-K3", "Die fünf Seiten für Benutzer und Rollen behalten ihre Adressen und verlangen die Anmeldung, keine Rolle",
            routes.SequenceEqual(["/application-users", "/application-user/add", "/application-user/{Id}/edit", "/application-roles", "/application-role/add"]) && pages.All(PlainAuthorize), string.Join(", ", routes));
        var controllers = new[] { typeof(ApplicationUsersController), typeof(ApplicationRolesController) };
        var actions = controllers.SelectMany(c => c.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)).ToList();
        checks.That("P6-K3", "Die Identity-Endpunkte behalten ihre Adressen und ihr Schutzattribut: Anmeldung verlangt, keine Rolle, keine Ausnahme an einer Aktion",
            controllers.All(PlainAuthorize) && controllers.Select(c => c.GetCustomAttributes<Microsoft.AspNetCore.Mvc.RouteAttribute>().Single().Template).SequenceEqual(["odata/Identity/ApplicationUsers", "odata/Identity/ApplicationRoles"])
            && actions.Count == 8 && actions.All(a => !a.GetCustomAttributes<AuthorizeAttribute>().Any() && !a.GetCustomAttributes<AllowAnonymousAttribute>().Any()), string.Join(", ", actions.Select(a => $"{a.DeclaringType!.Name}.{a.Name}")));

        var folder = Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "Components", "Pages");
        var sources = new[] { "ApplicationUsers.razor", "ApplicationUserForm.razor", "ApplicationRoles.razor", "NewRoleForm.razor" }.ToDictionary(file => file, file => File.ReadAllText(Path.Combine(folder, file)));
        var direct = sources.Where(s => !s.Value.Contains("SecurityService Security") || Regex.IsMatch(s.Value, @"UserManager|RoleManager|IdentityDbContext|IsInRole|AuthorizeView|Authorize\s*\(")).Select(s => s.Key).ToList();
        checks.That("P6-K3", "Die Seiten arbeiten weiter über den SecurityService und seine Endpunkte; sie greifen nicht selbst auf den Identity-Speicher zu und prüfen keine Rolle",
            direct.Count == 0 && typeof(SecurityService).GetMethods().Select(m => m.Name).Intersect(["GetUsers", "GetUserById", "CreateUser", "UpdateUser", "DeleteUser", "GetRoles", "CreateRole", "DeleteRole"]).Count() == 8,
            string.Join(", ", direct));
    }
}

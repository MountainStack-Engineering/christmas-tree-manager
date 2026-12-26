/// <summary>
/// Umgebung der P5-Suite: eine frische SQLite-Datei für App und Identity, ein Testhost an der Loopback-Adresse und
/// ein eigenes Test-Postfach. Der Testhost baut den Kontoteil von Program.cs nach (Controller, Identity mit
/// Cookie-Sitzungen, OData für Konten); die Seiten rendert weiter der Test, über den Router der App.
/// </summary>
sealed class AccountLab : IAsyncDisposable
{
    private readonly WebApplication _host;
    private readonly SocketsHttpHandler _connection = new() { UseCookies = false };

    public TestMailbox Mailbox { get; }
    public Uri BaseAddress { get; }
    public bool DatabaseWasNew { get; }
    public IReadOnlyDictionary<string, string?> MailSettings { get; }

    /// <summary>Dienste der gerenderten Seiten; jede Sitzung bekommt daraus einen eigenen Scope.</summary>
    public ServiceProvider Ui { get; }

    private AccountLab(WebApplication host, TestMailbox mailbox, Dictionary<string, string?> mailSettings, string connectionString, bool databaseWasNew)
    {
        _host = host;
        Mailbox = mailbox;
        MailSettings = mailSettings;
        DatabaseWasNew = databaseWasNew;
        BaseAddress = new Uri(host.Urls.Single().TrimEnd('/') + "/");
        Ui = BuildUiServices(connectionString, mailSettings, BaseAddress, _connection);
    }

    /// <param name="mailAvailable">Ohne Versand zeigen die Mail-Einstellungen auf einen Port, an dem niemand annimmt.</param>
    public static async Task Run(Checks checks, string title, Func<AccountLab, Task> body, bool mailAvailable = true)
    {
        Console.WriteLine($"--- {title} auf frischem Testhost mit eigenem Test-Postfach ---");
        var workDir = Path.Combine(Path.GetTempPath(), "ctm-pilot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        var databaseFile = Path.Combine(workDir, "ctm-pilot-p5.db");
        await using var mailbox = new TestMailbox();
        // Belegt einen Port, ohne Verbindungen anzunehmen: Der Versand dorthin scheitert sofort.
        using var closedPort = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        closedPort.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        try
        {
            var databaseWasNew = !File.Exists(databaseFile);
            var mailSettings = mailbox.AppSettings();
            if (!mailAvailable) mailSettings["Smtp:Port"] = ((IPEndPoint)closedPort.LocalEndPoint!).Port.ToString(CultureInfo.InvariantCulture);
            var connectionString = $"Data Source={databaseFile};Pooling=False";
            await using var lab = new AccountLab(await StartHost(connectionString, mailSettings), mailbox, mailSettings, connectionString, databaseWasNew);
            await body(lab);
        }
        catch (Exception ex)
        {
            checks.Fail("RUN", $"{title}: Unerwarteter Abbruch: {ex}");
        }
        finally
        {
            try { Directory.Delete(workDir, recursive: true); } catch { /* temporäre Dateien best effort */ }
        }
    }

    /// <summary>Der Kontoteil von Program.cs: dieselben Dienste und dieselbe Reihenfolge der Pipeline, ohne Seiten und statische Dateien.</summary>
    private static async Task<WebApplication> StartHost(string connectionString, Dictionary<string, string?> mailSettings)
    {
        // Umgebung „Production“: Der lokale Entwicklungszugang admin/admin des AccountControllers ist abgeschaltet.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection(mailSettings);
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole().SetMinimumLevel(LogLevel.Error);
        // Schlüssel der Anmelde-Cookies nur im Speicher; der Lauf legt nichts im Benutzerverzeichnis ab.
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();

        builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)));
        builder.Services.AddDbContext<IdentityDbContext>(options => options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)));
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        builder.Services.AddIdentity<ApplicationUser, ApplicationRole>()
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddDefaultTokenProviders();
        // Wie in Program.cs: der Entscheider der Rollenrechte und die Verwaltung der Konten.
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<AccessService>().AddScoped<AccountAdministration>();
        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(AccountController).Assembly)
            .AddOData(o =>
            {
                var oDataBuilder = new ODataConventionModelBuilder();
                oDataBuilder.EntitySet<ApplicationUser>("ApplicationUsers");
                var usersType = oDataBuilder.StructuralTypes.First(x => x.ClrType == typeof(ApplicationUser));
                usersType.AddProperty(typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.Password)));
                usersType.AddProperty(typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.ConfirmPassword)));
                usersType.AddCollectionProperty(typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.CollectionTours)));
                oDataBuilder.EntitySet<ApplicationRole>("ApplicationRoles");
                o.AddRouteComponents("odata/Identity", oDataBuilder.GetEdmModel()).Count().Filter().OrderBy().Expand().Select().SetMaxTop(null).TimeZone = TimeZoneInfo.Utc;
            });

        var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.MapControllers();
        app.UseAuthentication();
        app.UseAuthorization();
        // Steht für die Seiten der App: Der Testhost liefert keine Seiten aus, der Test rendert sie selbst.
        app.MapFallback(() => Results.Content("<!DOCTYPE html><title>CTM-Testhost</title>", "text/html"));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
        }
        await app.StartAsync();
        return app;
    }

    private static ServiceProvider BuildUiServices(string connectionString, Dictionary<string, string?> mailSettings, Uri baseAddress, HttpMessageHandler connection)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(mailSettings).Build());
        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)));
        services.AddScoped<ApplicationDbService>();
        services.AddScoped<WorkspaceSession>();
        services.AddRadzenComponents();
        services.AddHotKeys2();
        // Anmeldezustand wie in der App: SecurityService fragt den Testhost mit den Cookies des Seitenaufrufs.
        services.AddAuthorizationCore();
        services.AddScoped<BrowserTab>();
        services.AddScoped<IHttpClientFactory>(sp => new TabHttpClientFactory(sp.GetRequiredService<BrowserTab>(), baseAddress, connection));
        services.AddScoped<SecurityService>();
        services.AddScoped<AuthenticationStateProvider, ApplicationAuthenticationStateProvider>();
        // Der Entscheider der Rollenrechte liest wie in der App frisch aus dem Identity-Speicher.
        services.AddDbContext<IdentityDbContext>(options => options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)));
        services.AddScoped<AccessService>();
        // Browserdienste ersetzen.
        services.AddScoped<PilotJsRuntime>();
        services.AddScoped<IJSRuntime>(sp => sp.GetRequiredService<PilotJsRuntime>());
        services.AddScoped(_ => new PilotNavigationManager(baseAddress.AbsoluteUri) { ForceLoadLeavesPage = true });
        services.AddScoped<NavigationManager>(sp => sp.GetRequiredService<PilotNavigationManager>());
        services.AddSupplyValueFromQueryProvider();
        services.AddSingleton<INavigationInterception, NoNavigationInterception>();
        services.AddSingleton<IScrollToLocationHash, NoScrollToLocationHash>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    /// <summary>Absolute Adresse, wie die Navigation der Sitzung sie schreibt.</summary>
    public string Address(string relative) => new Uri(BaseAddress, relative).ToString();

    /// <summary>Arbeitet mit den Diensten des Testhosts, zum Beispiel für Testbestand und Nachlesen der Konten.</summary>
    public async Task<T> OnHost<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider);
    }

    public Task<ApplicationUser?> Account(string userName) =>
        OnHost(sp => sp.GetRequiredService<IdentityDbContext>().Users.AsNoTracking().SingleOrDefaultAsync(u => u.UserName == userName));

    public async ValueTask DisposeAsync()
    {
        await Ui.DisposeAsync();
        await _host.StopAsync();
        await _host.DisposeAsync();
        _connection.Dispose();
    }
}

/// <summary>Die Cookies, mit denen ein Seitenaufruf begann. Wie in der App gelten sie für die ganze Sitzung.</summary>
sealed class BrowserTab
{
    public string CookieHeader { get; set; } = string.Empty;
}

/// <summary>Ersetzt den HTTP-Client der App, der die Cookies der Browseranfrage weiterreicht (Program.cs, „ChristmasTreeManager“).</summary>
sealed class TabHttpClientFactory(BrowserTab tab, Uri baseAddress, HttpMessageHandler connection) : IHttpClientFactory
{
    public HttpClient CreateClient(string name)
    {
        var client = new HttpClient(connection, disposeHandler: false) { BaseAddress = baseAddress };
        if (tab.CookieHeader.Length > 0) client.DefaultRequestHeaders.Add("Cookie", tab.CookieHeader);
        return client;
    }
}

sealed class NoNavigationInterception : INavigationInterception
{
    public Task EnableNavigationInterceptionAsync() => Task.CompletedTask;
}

sealed class NoScrollToLocationHash : IScrollToLocationHash
{
    public Task RefreshScrollPositionForHash(string locationAbsolute) => Task.CompletedTask;
}

/// <summary>
/// Ein Browser der P5-Suite mit eigenen Cookies. Jeder Seitenaufruf ist eine neue Sitzung über den Router der App;
/// Adressen des Servers (Account/…) ruft er wirklich über HTTP ab und folgt den Weiterleitungen.
/// </summary>
sealed class Browser : IAsyncDisposable
{
    private readonly AccountLab _lab;
    private readonly CookieContainer _cookies = new();
    private readonly HttpClient _http;
    private UiSession? _page;

    public Browser(AccountLab lab)
    {
        _lab = lab;
        _http = new HttpClient(new SocketsHttpHandler { CookieContainer = _cookies, UseCookies = true }) { BaseAddress = lab.BaseAddress };
    }

    /// <summary>Adressen der Seitenaufrufe in ihrer Reihenfolge, relativ zur App.</summary>
    public List<string> History { get; } = [];

    /// <summary>Die Seite, die gerade offen ist.</summary>
    public UiSession Page => _page ?? throw new InvalidOperationException("Es ist noch keine Seite geladen.");

    private string Relative(string address)
    {
        var uri = new Uri(_lab.BaseAddress, address);
        if (uri.Authority != _lab.BaseAddress.Authority) throw new InvalidOperationException($"Die Adresse {uri} liegt außerhalb der App.");
        return uri.PathAndQuery.TrimStart('/');
    }

    private static bool IsServerAddress(string relative) =>
        relative.StartsWith("Account/", StringComparison.OrdinalIgnoreCase) || relative.StartsWith("odata/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ruft eine Adresse auf, wie es die Adresszeile oder ein vollständiger Seitenwechsel tut, und liefert die Seite, die am Ende steht.</summary>
    public async Task<UiSession> Load(string address)
    {
        if (_page is not null) await _page.DisposeAsync();
        _page = null;

        var relative = Relative(address);
        for (var hop = 0; hop < 6; hop++)
        {
            if (IsServerAddress(relative))
            {
                using var response = await _http.GetAsync(relative);
                relative = Relative(response.RequestMessage!.RequestUri!.AbsoluteUri);
                if (IsServerAddress(relative)) throw new InvalidOperationException($"Der Server hat von {address} nicht auf eine Seite geleitet: {relative} ({(int)response.StatusCode}).");
                continue;
            }

            History.Add(relative);
            var cookies = _cookies.GetCookieHeader(_lab.BaseAddress);
            var session = await UiSession.Open(_lab.Ui, relative, services => services.GetRequiredService<BrowserTab>().CookieHeader = cookies);
            session.Js.SignIn = PostSignIn;
            await session.WaitFor(() => session.Errors.Count > 0 || session.Nav.Navigations.Any(n => n.ForceLoad) || session.Headings().Count > 0, $"Seite „{relative}“ ist geladen");
            // Die Anmeldeprüfung des Routers schickt nicht angemeldete Besucher mit einem vollständigen Seitenwechsel weiter.
            if (session.Headings().Count == 0 && session.Nav.Navigations.LastOrDefault(n => n.ForceLoad) is { Uri: not null } redirect)
            {
                await session.DisposeAsync();
                relative = Relative(redirect.Uri);
                continue;
            }

            return _page = session;
        }

        throw new InvalidOperationException($"Zu viele Weiterleitungen ab {address}: {string.Join(" -> ", History)}");
    }

    /// <summary>Folgt dem vollständigen Seitenwechsel, den die Seite zuletzt ausgelöst hat (nach Anmelden und Abmelden).</summary>
    public Task<UiSession> Follow() => Load(Page.Nav.Navigations.Last(n => n.ForceLoad).Uri);

    // Was die Browserfunktion ctmAccount.signIn tut: POST der Felder an Account/Login, Weiterleitungen folgen, Cookies behalten.
    private async Task<object> PostSignIn(Dictionary<string, string> fields)
    {
        using var response = await _http.PostAsync("Account/Login", new FormUrlEncodedContent(fields));
        return new { status = (int)response.StatusCode, url = response.RequestMessage!.RequestUri!.AbsoluteUri };
    }

    /// <summary>Fragt den Testhost mit den Cookies des Browsers, wer angemeldet ist; <c>null</c> heißt niemand.</summary>
    public async Task<string?> SignedInAs()
    {
        using var response = await _http.PostAsync("Account/CurrentUser", null);
        var state = JsonSerializer.Deserialize<ApplicationAuthenticationState>(await response.Content.ReadAsStringAsync(), JsonSerializerOptions.Web);
        return state is { IsAuthenticated: true } ? state.Name : null;
    }

    /// <summary>Eine Anfrage an den Server ohne Seite, zum Beispiel an eine geschützte Schnittstelle.</summary>
    public async Task<(int Status, string FinalAddress, string Body)> Request(HttpMethod method, string relative, Dictionary<string, string>? form = null)
    {
        using var request = new HttpRequestMessage(method, relative) { Content = form is null ? null : new FormUrlEncodedContent(form) };
        using var response = await _http.SendAsync(request);
        return ((int)response.StatusCode, Relative(response.RequestMessage!.RequestUri!.AbsoluteUri), await response.Content.ReadAsStringAsync());
    }

    public async ValueTask DisposeAsync()
    {
        if (_page is not null) await _page.DisposeAsync();
        _http.Dispose();
    }
}

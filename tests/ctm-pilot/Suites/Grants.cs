/// <summary>
/// Testbestand und Hilfen für Rollenrechte (Issue #36): Rollen mit Rechten als Rollen-Claims, Konten mit Rollen und
/// Sammeltouren als Konto-Claims, alles synthetisch im Identity-Speicher der App.
/// </summary>
static class Grants
{
    public const string Leitung = "leitung@beispiel.de";
    public const string Springer = "springer@beispiel.de";
    public const string Neu = "neu@beispiel.de";
    public const string Verwalter = "verwalter@beispiel.de";
    public const string Helfer = "helfer@beispiel.de";
    public const string Alt = "alt@beispiel.de";
    public const string Kontenpflege = "Kontenpflege";

    /// <summary>Die Konfiguration des Übergangs wie im Container: Verwaltungskonto und je Vorlage die Rolle.</summary>
    public static string[] Settings(string? admin = Accounts.Orga, string? orga = "Orga", string? annahme = "Annahme", string? tourteam = "Tourteam") =>
        new[] { ("Rechte:Verwaltungskonto", admin), ("Rechte:Rollen:Orga", orga), ("Rechte:Rollen:Annahme", annahme), ("Rechte:Rollen:Tourteam", tourteam) }
            .Where(s => s.Item2 is not null).Select(s => $"{s.Item1}={s.Item2}").ToArray();

    public static RightsSettings SettingsOf(string? admin = Accounts.Orga, string? orga = "Orga", string? annahme = "Annahme", string? tourteam = "Tourteam") =>
        new(admin, new Dictionary<string, string?> { ["Orga"] = orga, ["Annahme"] = annahme, ["Tourteam"] = tourteam });

    /// <summary>Schaltet Rollenrechte am Bestand über den Übergang der App ein: Verwaltungskonto orga, Rollen Orga, Annahme, Tourteam.</summary>
    public static async Task<string> SwitchOn(AppBackend app) =>
        await RightsTransition.RunAsync(app.Services, SettingsOf(), app.Services.GetRequiredService<ILogger<RightsTransition>>());

    public static Task<string> RoleId(AppBackend app, string name) => Accounts.Identity(app, async (_, roles) => (await roles.FindByNameAsync(name))!.Id);

    /// <summary>Legt eine Rolle mit genau diesen Rechten an (Kennung, bei Sammlungsrechten mit „:alle“ oder „:zugeordnet“).</summary>
    public static Task<string> Role(AppBackend app, string name, params string[] claims) => Accounts.Identity(app, async (_, roles) =>
    {
        var role = new ApplicationRole { Name = name };
        Require(await roles.CreateAsync(role));
        foreach (var claim in claims) Require(await roles.AddClaimAsync(role, new Claim(Rights.ClaimType, claim)));
        return role.Id;
    });

    /// <summary>Legt ein bestätigtes Konto mit Passwort, Rollen und Sammeltouren an.</summary>
    public static Task<string> Account(AppBackend app, string email, string[] roles, string[]? tours = null) => Accounts.Identity(app, async (users, _) =>
    {
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
        Require(await users.CreateAsync(user, Accounts.NewEntryFor(email)));
        if (roles.Length > 0) Require(await users.AddToRolesAsync(user, roles));
        foreach (var tour in tours ?? []) Require(await users.AddClaimAsync(user, new Claim(Rights.TourClaimType, tour)));
        return user.Id;
    });

    public static Task AddRoles(AppBackend app, string email, params string[] roles) => Accounts.Identity(app, async (users, _) =>
    {
        Require(await users.AddToRolesAsync((await users.FindByNameAsync(email))!, roles));
        return 0;
    });

    public static Task Lock(AppBackend app, string email) => Accounts.Identity(app, async (users, _) =>
    {
        var user = (await users.FindByNameAsync(email))!;
        Require(await users.SetLockoutEnabledAsync(user, true));
        Require(await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(10)));
        return 0;
    });

    /// <summary>Die gespeicherten Rechte je Rolle, nach Rollennamen; je Rolle die Claim-Werte A–Z.</summary>
    public static Task<SortedDictionary<string, List<string>>> Claims(AppBackend app) => Accounts.Identity(app, async (_, roles) =>
    {
        var result = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var role in await roles.Roles.ToListAsync())
            result[role.Name!] = (await roles.GetClaimsAsync(role)).Where(c => c.Type == Rights.ClaimType).Select(c => c.Value).Order(StringComparer.Ordinal).ToList();
        return result;
    });

    public static async Task<int> RightCount(AppBackend app, string role) => (await Claims(app)).GetValueOrDefault(role)?.Count ?? -1;

    public static Task<List<string>> ToursOf(AppBackend app, string email) => Accounts.Identity(app, async (users, _) =>
        (await users.GetClaimsAsync((await users.FindByNameAsync(email))!)).Where(c => c.Type == Rights.TourClaimType).Select(c => c.Value).Order(StringComparer.Ordinal).ToList());

    /// <summary>Der Bestand der Konten, Rollen und Zuordnungen samt Passwort-Hash, Sperre und Claims: für den Vergleich vorher/nachher.</summary>
    public static Task<string> Snapshot(AppBackend app) => Accounts.Identity(app, async (users, roles) =>
    {
        var lines = new List<string>();
        foreach (var user in (await users.Users.ToListAsync()).OrderBy(u => u.UserName, StringComparer.Ordinal))
        {
            var claims = (await users.GetClaimsAsync(user)).Select(c => $"{c.Type}={c.Value}").Order(StringComparer.Ordinal);
            lines.Add($"{user.UserName}: Rollen=[{string.Join(",", (await users.GetRolesAsync(user)).Order(StringComparer.Ordinal))}] Hash={user.PasswordHash?.GetHashCode()} "
                + $"Sperre={(user.LockoutEnd is null ? "-" : "gesetzt")} Bestätigt={user.EmailConfirmed} Claims=[{string.Join(",", claims)}]");
        }
        foreach (var role in (await roles.Roles.ToListAsync()).OrderBy(r => r.Name, StringComparer.Ordinal))
            lines.Add($"Rolle {role.Name}: [{string.Join(",", (await roles.GetClaimsAsync(role)).Select(c => c.Value).Order(StringComparer.Ordinal))}]");
        return string.Join(" | ", lines);
    });

    /// <summary>Was der Entscheider für ein Konto liest, ohne Cookie: Konto-Id als angemeldeter Principal.</summary>
    public static async Task<ChristmasTreeManager.Services.Access> AccessOf(AppBackend app, string userName)
    {
        var user = await Accounts.Find(app, userName);
        await using var scope = app.Services.CreateAsyncScope();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user!.Id), new Claim(ClaimTypes.Name, userName)], "Pilot"));
        return await scope.ServiceProvider.GetRequiredService<AccessService>().ForAsync(principal);
    }

    public static async Task<HttpClient> ClientOf(AppBackend app, string email)
    {
        var signIn = await app.SignIn(email, Accounts.EntryOf(email));
        if (!signIn.Ok) throw new InvalidOperationException($"Anmeldung gescheitert: {email}");
        return app.Client(signIn.Cookie);
    }

    public static StringContent Json(object body) => new(System.Text.Json.JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    /// <summary>Die Meldung einer Ablehnung der Identity-Adressen: {"error":{"message":…}}.</summary>
    public static async Task<string> MessageOf(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        try { return System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("error").GetProperty("message").GetString() ?? string.Empty; }
        catch (Exception) { return body; }
    }

    /// <summary>Die Feldnamen eines Kontos in einer Antwort, A–Z.</summary>
    public static List<string> FieldsOf(System.Text.Json.JsonElement account) => account.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToList();

    private static void Require(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException($"Testbestand: {string.Join(", ", result.Errors.Select(e => e.Code))}");
    }
}

/// <summary>Die Rechteseite einer Rolle in der Oberfläche.</summary>
static class Editor
{
    public static async Task<UiSession> Open(IServiceProvider services, string roleId)
    {
        var session = await UiSession.Start<ApplicationRoleRights>(services, $"application-role/{roleId}/rights", signedIn: true);
        await session.WaitFor(() => session.Tree().ById("rights-form") is not null || session.Tree().ById("denied") is not null, "Die Rechteseite ist geladen");
        return session;
    }

    public static Node Box(UiSession session, string right) => session.Tree().ById($"r-{right}")!;

    public static Task Tick(UiSession session, string right, bool on) => session.Dispatch(Box(session, right), "onchange", new ChangeEventArgs { Value = on });

    public static List<string> Checked(UiSession session) =>
        session.Tree().All(n => n.Name == "input" && n.Attr("name") == "Rights" && n.Attributes.ContainsKey("checked")).Select(n => n.Attr("value")!).ToList();

    public static bool Locked(UiSession session, string right) => Box(session, right).Attributes.ContainsKey("disabled");

    public static string? Hint(UiSession session, string right) => Box(session, right).Attr("aria-describedby") is { } id ? session.Tree().ById(id)?.Text().Trim() : null;

    public static async Task Save(UiSession session)
    {
        await session.Dispatch(session.Tree().ById("rights-form")!, "onsubmit", EventArgs.Empty);
        await session.WaitFor(() => session.Nav.Navigations.Count > 0 || session.Tree().ById("editor-errors") is not null, "Speichern endet");
    }
}

using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace ChristmasTreeManager.Services;

/// <summary>
/// Was ein Konto in diesem Augenblick darf. Vor dem Einschalten der Rollenrechte gilt für angemeldete Konten die
/// Gleichbehandlung von heute; die technischen Adressen und der Rechte-Editor brauchen dagegen eingeschaltete Rechte.
/// </summary>
public sealed class Access
{
    private static readonly IReadOnlyDictionary<string, string> NoGrants = new Dictionary<string, string>();

    private Access(bool active, bool authenticated, bool developer, string? userId, string? userName, IReadOnlyDictionary<string, string> grants, IReadOnlySet<string> tours)
    {
        Active = active;
        Authenticated = authenticated;
        Developer = developer;
        UserId = userId;
        UserName = userName;
        Grants = grants;
        Tours = tours;
    }

    /// <summary>Rollenrechte sind eingeschaltet: Mindestens ein Rollenrecht ist gespeichert.</summary>
    public bool Active { get; }

    public bool Authenticated { get; }

    /// <summary>Die Entwickleranmeldung „admin“, nur in der Entwicklungsumgebung: alle Rechte.</summary>
    public bool Developer { get; }

    public string? UserId { get; }

    public string? UserName { get; }

    /// <summary>Die Summe der Rechte aller Rollen des Kontos, je Recht der größere Umfang.</summary>
    public IReadOnlyDictionary<string, string> Grants { get; }

    /// <summary>Die Sammeltouren, die dem Konto zugeordnet sind.</summary>
    public IReadOnlySet<string> Tours { get; }

    public static Access Guest(bool active) => new(active, false, false, null, null, NoGrants, new HashSet<string>());

    public static Access Of(bool active, bool developer, string? userId, string? userName, IReadOnlyDictionary<string, string> grants, IReadOnlySet<string> tours) =>
        new(active, true, developer, userId, userName, grants, tours);

    /// <summary>Darf das Konto die Fachaktion dieses Rechts ausführen?</summary>
    public bool Has(string right) => Authenticated && (Developer || !Active || Grants.ContainsKey(right));

    /// <summary>Umfang eines Sammlungsrechts: „alle“ oder „zugeordnet“; leer ohne das Recht.</summary>
    public string ScopeOf(string right) => !Has(right) ? string.Empty : Developer || !Active ? Rights.AllTours : Grants[right];

    public bool MayDispatch => MayViewFleet && ScopeOf(Rights.ToursOperate) == Rights.AllTours;
    public bool MayViewFleet => Active && UserId != null && ScopeOf(Rights.ToursRead) == Rights.AllTours;

    /// <summary>Erreicht das Konto mit diesem Recht diese Sammeltour?</summary>
    public bool CoversTour(string right, string? tourId) =>
        Has(right) && (ScopeOf(right) == Rights.AllTours || (tourId is not null && Tours.Contains(tourId)));

    /// <summary>Hat das Konto überhaupt ein Fachrecht? Ohne sieht es nur sein Profil.</summary>
    public bool HasAnyRight => Authenticated && (Developer || !Active || Grants.Count > 0);

    /// <summary>
    /// Die technischen Adressen für Berichte und Uploads: nur mit Verwaltungsrecht, vor dem Einschalten und nach einem
    /// Abbruch für niemanden, auch nicht für die Entwickleranmeldung.
    /// </summary>
    public bool MayUseTechnical => Authenticated && Active && (Developer || Grants.ContainsKey(Rights.Admin));

    /// <summary>Der Rechte-Editor: nur mit eingeschalteten Rechten und dem Verwaltungsrecht.</summary>
    public bool MayEditRights => Authenticated && Active && (Developer || Grants.ContainsKey(Rights.Admin));

    public bool MayViewSeasons => (Active || Developer) && Has(Rights.PickupsRead) && Has(Rights.Money);
    public bool MayCloseSeason => MayViewSeasons && Has(Rights.Admin) && Has(Rights.PickupsDelete);

    public bool MayImportPayPal => (Active || Developer) && Has(Rights.PayPalImport) && Has(Rights.PickupsCreate) && Has(Rights.PickupsRead);

    /// <summary>Die Meldung einer Seite ohne das Recht.</summary>
    public string DeniedText(string right) => Rights.Denied(Rights.Missing(right));
}

/// <summary>
/// Der gemeinsame Entscheider: Seiten, Fachdienst, Exporte und Identity-Adressen fragen ihn vor jedem Zugriff. Er nimmt
/// die Konto-Id aus der Anmeldung und liest Rollen, Rechte und Tourzuordnungen jedes Mal frisch aus dem Identity-Speicher,
/// nicht aus dem Cookie.
/// </summary>
public sealed class AccessService(IServiceScopeFactory scopes, IServiceProvider services)
{
    /// <summary>
    /// Die Anmeldung der laufenden Aktion: in einer Blazor-Sitzung der Principal des SecurityService, in einer
    /// HTTP-Anfrage der Principal der Anfrage.
    /// </summary>
    public ClaimsPrincipal? CurrentPrincipal
    {
        get
        {
            try
            {
                if (services.GetService<SecurityService>()?.Principal is { Identity.IsAuthenticated: true } principal) return principal;
            }
            catch (InvalidOperationException)
            {
                // Ohne Blazor-Sitzung lässt sich der SecurityService nicht immer bauen; dann gilt die Anfrage.
            }

            return services.GetService<IHttpContextAccessor>()?.HttpContext?.User;
        }
    }

    internal event Action? SessionEnded;

    public async Task<Access> CurrentAsync(CancellationToken cancellationToken = default)
    {
        var principal = CurrentPrincipal;
        var current = await ForAsync(principal, cancellationToken);
        // An open circuit may still hold the principal from before the session expired.
        if (!current.Authenticated && principal?.Identity?.IsAuthenticated == true)
            SessionEnded?.Invoke();
        return current;
    }

    public async Task<Access> ForAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var active = await IsActiveAsync(db, cancellationToken);
        if (principal?.Identity?.IsAuthenticated != true) return Access.Guest(active);

        if (!active && principal.HasClaim(c => c.Type == MicrosoftLogin.Binding)) return Access.Guest(false);
        if (services.GetService<IConfiguration>() is { } config &&
            !await MicrosoftLogin.IsCurrentAsync(db, principal, config, cancellationToken)) return Access.Guest(active);

        var empty = new Dictionary<string, string>();
        if (principal.HasClaim(claim => claim.Type == Rights.DeveloperClaimType))
        {
            var development = services.GetService<IHostEnvironment>()?.IsDevelopment() == true;
            return Access.Of(active, development, null, principal.Identity.Name, empty, new HashSet<string>());
        }

        var id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var name = principal.Identity.Name;
        var users = db.Users.AsNoTracking();
        var user = id is not null
            ? await users.Where(u => u.Id == id).Select(u => new { u.Id, u.UserName }).FirstOrDefaultAsync(cancellationToken)
            : name is null ? null
            : await users.Where(u => u.NormalizedUserName == Normalize(name)).Select(u => new { u.Id, u.UserName }).FirstOrDefaultAsync(cancellationToken);
        if (user is null) return Access.Of(active, false, id, name, empty, new HashSet<string>());

        return await AccountRightsAsync(db, active, user.Id, user.UserName, cancellationToken);
    }

    // Der Aussteller eines Tourblatts ist kein angemeldeter Browser. Dieser Weg liefert
    // ausschließlich die Gültigkeit seiner Freigabe und stellt keine Sitzung aus.
    internal async Task<bool> CanStillIssueAsync(string userId, string tourId)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        if (!await IsActiveAsync(db)) return false;
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId);
        if (user == null || !MicrosoftLogin.Usable(user)) return false;
        if (services.GetService<IConfiguration>() is { } config && MicrosoftLogin.Only(config))
        {
            if (!Guid.TryParse(config["Entra:TenantId"], out var tenant) || tenant == Guid.Empty) return false;
            var keys = await db.UserLogins.AsNoTracking()
                .Where(l => l.UserId == userId && l.LoginProvider == MicrosoftLogin.Scheme)
                .Select(l => l.ProviderKey).ToListAsync();
            var prefix = $"{tenant:D}:";
            if (!keys.Any(key => key.StartsWith(prefix, StringComparison.Ordinal) &&
                Guid.TryParseExact(key[prefix.Length..], "D", out var oid) && oid != Guid.Empty)) return false;
        }
        var issuer = await AccountRightsAsync(db, true, user.Id, user.UserName, CancellationToken.None);
        return TourPassService.CanIssue(issuer, tourId);
    }

    internal static async Task<Access> AccountRightsAsync(IdentityDbContext db, bool active, string id, string? name,
        CancellationToken cancellationToken)
    {
        var grants = await GrantsOfAsync(db, id, name, cancellationToken);
        var tours = (await db.UserClaims.AsNoTracking().Where(c => c.UserId == id && c.ClaimType == Rights.TourClaimType)
            .Select(c => c.ClaimValue!).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        return Access.Of(active, false, id, name, grants, tours);
    }

    public static string Normalize(string name) => name.Normalize().ToUpperInvariant();

    /// <summary>Eingeschaltet ist, sobald ein Rollenrecht gespeichert ist.</summary>
    public static Task<bool> IsActiveAsync(IdentityDbContext db, CancellationToken cancellationToken = default) =>
        db.RoleClaims.AsNoTracking().AnyAsync(c => c.ClaimType == Rights.ClaimType, cancellationToken);

    /// <summary>Die Summe der Rechte aller Rollen eines Kontos; „Alle Touren“ schlägt „Zugeordnete Touren“. „SuperUser“ hat nie ein Recht.</summary>
    private static async Task<Dictionary<string, string>> GrantsOfAsync(IdentityDbContext db, string userId, string? userName, CancellationToken cancellationToken)
    {
        var grants = new Dictionary<string, string>(StringComparer.Ordinal);
        if (userName == Rights.SuperUser) return grants;

        var values = await (from userRole in db.UserRoles.AsNoTracking()
                            join claim in db.RoleClaims.AsNoTracking() on userRole.RoleId equals claim.RoleId
                            where userRole.UserId == userId && claim.ClaimType == Rights.ClaimType
                            select claim.ClaimValue).ToListAsync(cancellationToken);
        foreach (var value in values)
        {
            if (Rights.Parse(value) is not { } grant) continue;
            if (!grants.TryGetValue(grant.Right, out var scope) || scope != Rights.AllTours) grants[grant.Right] = grant.Scope;
        }

        return grants;
    }
}

using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

/// <summary>
/// Der Stand aller Konten, Rollen, Rechte und Tourzuordnungen für die Verwaltungsregeln. Eine Änderung wird auf einer
/// Kopie durchgespielt; erst wenn die Kopie die Regeln 3 und 5 erfüllt, wird gespeichert.
/// </summary>
public sealed class RightsWorld
{
    public sealed record AccountInfo(string Id, string UserName, bool Usable);

    public Dictionary<string, AccountInfo> Accounts { get; private init; } = [];
    public Dictionary<string, HashSet<string>> UserRoles { get; private init; } = [];
    public Dictionary<string, string> RoleNames { get; private init; } = [];
    public Dictionary<string, Dictionary<string, string>> RoleGrants { get; private init; } = [];
    public Dictionary<string, HashSet<string>> UserTours { get; private init; } = [];

    /// <summary>Die vorhandenen Sammeltouren mit Namen; Zuordnungen zu gelöschten Touren wirken nicht.</summary>
    public Dictionary<string, string> TourNames { get; private init; } = [];

    public static async Task<RightsWorld> LoadAsync(IdentityDbContext identity, ApplicationDbContext application, CancellationToken cancellationToken = default, IConfiguration? config = null)
    {
        var now = DateTimeOffset.UtcNow;
        var users = await identity.Users.AsNoTracking()
            .Select(u => new { u.Id, u.UserName, u.EmailConfirmed, HasPassword = u.PasswordHash != null, u.LockoutEnabled, u.LockoutEnd })
            .ToListAsync(cancellationToken);
        var only = config != null && MicrosoftLogin.Only(config);
        var prefix = Guid.TryParse(config?["Entra:TenantId"], out var tenant) ? $"{tenant:D}:" : "";
        var linked = await identity.UserLogins.AsNoTracking().Where(l => l.LoginProvider == MicrosoftLogin.Scheme && l.ProviderKey.StartsWith(prefix))
            .Select(l => l.UserId).ToListAsync(cancellationToken);
        var roles = await identity.Roles.AsNoTracking().Select(r => new { r.Id, r.Name }).ToListAsync(cancellationToken);
        var userRoles = await identity.UserRoles.AsNoTracking().Select(ur => new { ur.UserId, ur.RoleId }).ToListAsync(cancellationToken);
        var claims = await identity.RoleClaims.AsNoTracking().Where(c => c.ClaimType == Rights.ClaimType)
            .Select(c => new { c.RoleId, c.ClaimValue }).ToListAsync(cancellationToken);
        var tours = await identity.UserClaims.AsNoTracking().Where(c => c.ClaimType == Rights.TourClaimType)
            .Select(c => new { c.UserId, c.ClaimValue }).ToListAsync(cancellationToken);
        var tourNames = await application.CollectionTours.AsNoTracking().Select(t => new { t.Id, t.Name }).ToListAsync(cancellationToken);

        var world = new RightsWorld
        {
            Accounts = users.ToDictionary(u => u.Id, u => new AccountInfo(u.Id, u.UserName ?? string.Empty,
                u.EmailConfirmed && (linked.Contains(u.Id) || !only && u.HasPassword) && !(u.LockoutEnabled && u.LockoutEnd > now) && u.UserName != Rights.SuperUser)),
            RoleNames = roles.ToDictionary(r => r.Id, r => r.Name ?? string.Empty),
            TourNames = tourNames.ToDictionary(t => t.Id, t => t.Name)
        };
        foreach (var role in roles) world.RoleGrants[role.Id] = new(StringComparer.Ordinal);
        foreach (var claim in claims)
        {
            if (Rights.Parse(claim.ClaimValue) is { } grant && world.RoleGrants.TryGetValue(claim.RoleId, out var grants)) grants[grant.Right] = grant.Scope;
        }
        foreach (var user in users)
        {
            world.UserRoles[user.Id] = userRoles.Where(ur => ur.UserId == user.Id).Select(ur => ur.RoleId).ToHashSet(StringComparer.Ordinal);
            world.UserTours[user.Id] = tours.Where(t => t.UserId == user.Id).Select(t => t.ClaimValue!).ToHashSet(StringComparer.Ordinal);
        }

        return world;
    }

    public RightsWorld Clone() => new()
    {
        Accounts = new(Accounts),
        UserRoles = UserRoles.ToDictionary(e => e.Key, e => new HashSet<string>(e.Value, StringComparer.Ordinal)),
        RoleNames = new(RoleNames),
        RoleGrants = RoleGrants.ToDictionary(e => e.Key, e => new Dictionary<string, string>(e.Value, StringComparer.Ordinal)),
        UserTours = UserTours.ToDictionary(e => e.Key, e => new HashSet<string>(e.Value, StringComparer.Ordinal)),
        TourNames = new(TourNames)
    };

    public bool Active => RoleGrants.Values.Any(grants => grants.Count > 0);

    /// <summary>Die Summe der Rechte aller Rollen eines Kontos; „Alle Touren“ schlägt „Zugeordnete Touren“. „SuperUser“ hat nie ein Recht.</summary>
    public Dictionary<string, string> Effective(string userId)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Accounts.TryGetValue(userId, out var account) || account.UserName == Rights.SuperUser) return result;
        foreach (var roleId in UserRoles.GetValueOrDefault(userId) ?? [])
        {
            foreach (var (right, scope) in RoleGrants.GetValueOrDefault(roleId) ?? [])
            {
                if (!result.TryGetValue(right, out var current) || current != Rights.AllTours) result[right] = scope;
            }
        }

        return result;
    }

    /// <summary>
    /// Was ein Konto tatsächlich erreicht: je Recht ohne Umfang die Kennung, bei Sammlungsrechten „recht@*“ für alle
    /// Touren oder „recht@&lt;Tour&gt;“ je zugeordneter, vorhandener Tour.
    /// </summary>
    public HashSet<string> Reach(string userId)
    {
        var items = new HashSet<string>(StringComparer.Ordinal);
        var effective = Effective(userId);
        foreach (var right in Rights.Catalog)
        {
            if (!effective.TryGetValue(right.Id, out var scope)) continue;
            if (!right.Scoped) items.Add(right.Id);
            else if (scope == Rights.AllTours) items.Add(right.Id + "@*");
            else
            {
                foreach (var tour in UserTours.GetValueOrDefault(userId) ?? []) if (TourNames.ContainsKey(tour)) items.Add($"{right.Id}@{tour}");
            }
        }

        return items;
    }

    /// <summary>Die Reichweite aller Rechte: für die Entwickleranmeldung.</summary>
    public static HashSet<string> Everything() => Rights.Catalog.Select(r => r.Scoped ? r.Id + "@*" : r.Id).ToHashSet(StringComparer.Ordinal);

    public static bool Covers(IReadOnlySet<string> items, string item)
    {
        if (items.Contains(item)) return true;
        var at = item.IndexOf('@');
        return at > 0 && item[(at + 1)..] != "*" && items.Contains(item[..at] + "@*");
    }

    /// <summary>Regel 3: Was die Änderung Konten neu verschafft, das die handelnde Person selbst nicht erreicht. Leer heißt erlaubt.</summary>
    public List<string> BeyondOwn(RightsWorld after, IReadOnlySet<string> own)
    {
        var missing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var userId in after.Accounts.Keys)
        {
            var old = Accounts.ContainsKey(userId) ? Reach(userId) : [];
            foreach (var item in after.Reach(userId))
                if (!Covers(old, item) && !Covers(own, item)) missing.Add(item);
        }

        var labels = new List<string>();
        foreach (var right in Rights.Catalog)
        {
            foreach (var item in missing.Where(i => i.Split('@')[0] == right.Id).Order(StringComparer.Ordinal))
            {
                var tour = item.Contains('@') ? item.Split('@')[1] : null;
                var text = tour is null ? right.Label
                    : tour == "*" ? $"{right.Label} für alle Touren"
                    : $"Sammeltour {after.TourNames.GetValueOrDefault(tour) ?? TourNames.GetValueOrDefault(tour) ?? tour}";
                if (!labels.Contains(text)) labels.Add(text);
            }
        }

        return labels;
    }

    /// <summary>Regel 5: Mindestens ein nutzbares Konto hat das Verwaltungsrecht.</summary>
    public bool AdminLeft() => Accounts.Values.Any(a => a.Usable && Effective(a.Id).ContainsKey(Rights.Admin));

    /// <summary>Regeln 3 und 5 für eine durchgespielte Änderung; <c>null</c>, wenn sie erlaubt ist.</summary>
    public string? Check(RightsWorld after, Access actor)
    {
        // Die Entwickleranmeldung hat keine eigene Reichweite, aber Regel 5 gilt auch für sie: Eine Änderung, nach der kein
        // nutzbares Konto das Verwaltungsrecht hat, scheitert auch dann, wenn danach gar kein Rollenrecht mehr gespeichert
        // wäre. Sonst schaltete das Leeren des letzten Rechts die Prüfung für alle Konten ab.
        if (actor.Developer) return after.AdminLeft() || !Active ? null : Rights.LastAdmin;
        var own = actor.UserId is null ? [] : Reach(actor.UserId);
        var beyond = BeyondOwn(after, own);
        if (beyond.Count > 0) return Rights.BeyondOwn(beyond);
        return after.AdminLeft() ? null : Rights.LastAdmin;
    }

    /// <summary>Regel 1 am Stand in der Transaktion: Hat die handelnde Person das Verwaltungsrecht?</summary>
    public bool IsAdmin(Access actor) => actor.Developer || (actor.UserId is not null && Effective(actor.UserId).ContainsKey(Rights.Admin));

    /// <summary>Regel 4: Hat die handelnde Person jedes Recht des fremden Kontos selbst?</summary>
    public bool ActorCovers(Access actor, string targetId)
    {
        if (actor.Developer) return true;
        var own = actor.UserId is null ? [] : Reach(actor.UserId);
        return Reach(targetId).All(item => Covers(own, item));
    }
}

using ChristmasTreeManager.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

/// <summary>Ergebnis einer Verwaltungsänderung: erlaubt oder abgelehnt mit Status und Meldung.</summary>
public sealed record AdminOutcome(bool Ok, int Status, string Message)
{
    public static AdminOutcome Done(string message) => new(true, 200, message);
    public static AdminOutcome Refused(string message, int status = StatusCodes.Status403Forbidden) => new(false, status, message);
}

/// <summary>Die Rechte einer Rolle, wie die Rechteseite sie zeigt.</summary>
public sealed record RoleRightsView(string Id, string Name, List<string> Members, Dictionary<string, string> Grants);

/// <summary>
/// Rechte der Rollen und die Verwaltungsregeln im Prozess: Die Rechteseite liest und speichert hier, die
/// Identity-Adressen prüfen hier. Jede Änderung läuft in einer Transaktion unter <see cref="Gate"/>, damit parallele
/// Änderungen die Prüfung des letzten Verwaltungszugangs nicht unterlaufen.
/// </summary>
public sealed class AccountAdministration(IServiceScopeFactory scopes, AccessService access, IConfiguration configuration)
{
    /// <summary>Eine Verwaltungsänderung zur Zeit, von der Prüfung bis zum Commit (ein Container, wie im Betrieb).</summary>
    public static SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>Der Hinweis der Rollenseite: eingeschaltet der Hinweis zu Rollen, sonst „Rollenrechte sind nicht eingeschaltet: …“.</summary>
    public async Task<(bool Active, string Note)> NoteAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        if (await AccessService.IsActiveAsync(db, cancellationToken)) return (true, Rights.RoleNote);
        return (false, RightsTransition.NotActive(await RightsTransition.ReasonsAsync(db, RightsSettings.From(configuration), cancellationToken)));
    }

    /// <summary>Zahl der Rechte je Rolle.</summary>
    public async Task<Dictionary<string, int>> RightCountsAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var values = await db.RoleClaims.AsNoTracking().Where(c => c.ClaimType == Rights.ClaimType).Select(c => new { c.RoleId, c.ClaimValue }).ToListAsync(cancellationToken);
        return values.Where(v => Rights.Parse(v.ClaimValue) is not null).GroupBy(v => v.RoleId)
            .ToDictionary(g => g.Key, g => g.Select(v => Rights.Parse(v.ClaimValue)!.Value.Right).Distinct().Count());
    }

    /// <summary>Die Sammeltouren als Auswahl im Benutzerformular: nur Id und Name, nur mit Verwaltungsrecht.</summary>
    public async Task<List<(string Id, string Name)>> TourChoicesAsync(CancellationToken cancellationToken = default)
    {
        if (!(await access.CurrentAsync(cancellationToken)).Has(Rights.Admin)) return [];
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tours = await db.CollectionTours.AsNoTracking().Select(t => new { t.Id, t.Name }).ToListAsync(cancellationToken);
        return tours.Select(t => (t.Id, t.Name)).OrderBy(t => t.Name, AccountTexts.GermanOrder).ThenBy(t => t.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>Die gespeicherten Rechte einer Rolle; <c>null</c>, wenn es sie nicht gibt oder die Rechteseite gesperrt ist.</summary>
    public async Task<RoleRightsView?> RoleRightsAsync(string roleId, CancellationToken cancellationToken = default)
    {
        if (!(await access.CurrentAsync(cancellationToken)).MayEditRights) return null;
        await using var scope = scopes.CreateAsyncScope();
        var world = await LoadAsync(scope.ServiceProvider, cancellationToken);
        if (!world.RoleNames.TryGetValue(roleId, out var name)) return null;
        var members = world.UserRoles.Where(e => e.Value.Contains(roleId)).Select(e => world.Accounts[e.Key].UserName).Order(AccountTexts.GermanOrder).ToList();
        return new(roleId, name, members, new(world.RoleGrants[roleId]));
    }

    /// <summary>Speichert die ganze Auswahl einer Rolle nach den Regeln 1, 3 und 5, ganz oder gar nicht.</summary>
    public async Task<AdminOutcome> SaveRoleRightsAsync(string roleId, IReadOnlyDictionary<string, string> chosen, CancellationToken cancellationToken = default)
    {
        var actor = await access.CurrentAsync(cancellationToken);
        if (!actor.Active)
        {
            // Vor dem Einschalten und nach einem Abbruch schreibt kein Weg ein Rollenrecht: Das Einschalten gehört dem Übergang.
            var (_, note) = await NoteAsync(cancellationToken);
            return AdminOutcome.Refused(note);
        }

        if (!actor.Authenticated) return AdminOutcome.Refused(Rights.Missing(Rights.Admin), StatusCodes.Status401Unauthorized);

        if (!actor.Has(Rights.Admin)) return AdminOutcome.Refused(Rights.Missing(Rights.Admin));

        // Ein Haken vergibt sein Recht und das Leserecht, das es braucht; die Sammlungsrechte haben einen gemeinsamen Umfang.
        var grants = new Dictionary<string, string>(StringComparer.Ordinal);
        var scopeOfTours = chosen.Where(c => Rights.Find(c.Key)?.Scoped == true).Any(c => c.Value == Rights.AssignedTours) ? Rights.AssignedTours : Rights.AllTours;
        foreach (var right in chosen.Keys)
        {
            if (Rights.Find(right) is not { } known) return AdminOutcome.Refused($"Unbekanntes Recht: {right}.", StatusCodes.Status400BadRequest);
            foreach (var id in known.Needs.Append(known.Id)) grants[id] = Rights.Find(id)!.Scoped ? scopeOfTours : Rights.AllTours;
        }

        if (grants.ContainsKey(Rights.ToursMaintain) && scopeOfTours == Rights.AssignedTours) return AdminOutcome.Refused(Rights.OnlyAllTours, StatusCodes.Status400BadRequest);

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await Gate.WaitAsync(cancellationToken);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var before = await RightsWorld.LoadAsync(db, scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(), cancellationToken, configuration);
            if (!before.IsAdmin(actor)) return AdminOutcome.Refused(Rights.Missing(Rights.Admin));
            if (!before.RoleNames.TryGetValue(roleId, out var roleName)) return AdminOutcome.Refused(AccountTexts.RoleGone, StatusCodes.Status404NotFound);

            var after = before.Clone();
            after.RoleGrants[roleId] = grants;
            if (before.Check(after, actor) is { } refusal) return AdminOutcome.Refused(refusal);

            var old = await db.RoleClaims.Where(c => c.RoleId == roleId && c.ClaimType == Rights.ClaimType).ToListAsync(cancellationToken);
            db.RoleClaims.RemoveRange(old);
            foreach (var (right, scopeOfRight) in grants)
                db.RoleClaims.Add(new IdentityRoleClaim<string> { RoleId = roleId, ClaimType = Rights.ClaimType, ClaimValue = Rights.ClaimValue(right, scopeOfRight) });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return AdminOutcome.Done(Rights.Saved(roleName, grants.Count));
        }
        finally
        {
            Gate.Release();
        }
    }

    public static Task<RightsWorld> LoadAsync(IServiceProvider services, CancellationToken cancellationToken = default) =>
        RightsWorld.LoadAsync(services.GetRequiredService<IdentityDbContext>(), services.GetRequiredService<ApplicationDbContext>(), cancellationToken, services.GetService<IConfiguration>());
}

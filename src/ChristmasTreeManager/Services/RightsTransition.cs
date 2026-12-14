using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

/// <summary>
/// Die Einträge für den Übergang aus der Konfiguration des Containers: <c>Rechte__Verwaltungskonto</c> und je Vorlage
/// <c>Rechte__Rollen__Orga</c>, <c>Rechte__Rollen__Annahme</c>, <c>Rechte__Rollen__Tourteam</c>.
/// </summary>
public sealed record RightsSettings(string? AdminAccount, IReadOnlyDictionary<string, string?> Roles)
{
    public static RightsSettings From(IConfiguration configuration) => new(
        Trimmed(configuration["Rechte:Verwaltungskonto"]),
        Rights.Templates.ToDictionary(t => t.Template, t => Trimmed(configuration[$"Rechte:Rollen:{t.Template}"])));

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// Der Übergang beim Start: Ist noch kein Rollenrecht gespeichert und ist alles eingetragen, schreibt er die
/// Startbelegung in einer Transaktion. Sonst schreibt er nichts und nennt alle Gründe.
/// </summary>
public sealed class RightsTransition
{
    /// <summary>Alle Gründe, aus denen der Übergang abbrechen muss; leer, wenn er schreiben darf.</summary>
    public static async Task<List<string>> ReasonsAsync(IdentityDbContext db, RightsSettings settings, CancellationToken cancellationToken = default)
    {
        var reasons = new List<string>();
        var email = settings.AdminAccount;
        var orga = settings.Roles.GetValueOrDefault("Orga");
        if (email is null)
        {
            reasons.Add("Es ist kein Verwaltungskonto eingetragen.");
        }
        else
        {
            var normalized = AccessService.Normalize(email);
            var account = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedUserName == normalized, cancellationToken)
                ?? await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);
            if (account is null)
            {
                reasons.Add($"Das Verwaltungskonto {email} gibt es nicht.");
            }
            else if (account.UserName == Rights.SuperUser)
            {
                reasons.Add("Das Konto „SuperUser“ kann nicht Verwaltungskonto sein.");
            }
            else
            {
                if (!account.EmailConfirmed) reasons.Add($"Das Verwaltungskonto {email} hat keine bestätigte E-Mail.");
                if (account.PasswordHash is null) reasons.Add($"Das Verwaltungskonto {email} hat kein Passwort.");
                if (account.LockoutEnabled && account.LockoutEnd > DateTimeOffset.UtcNow) reasons.Add($"Das Verwaltungskonto {email} ist gesperrt.");
                if (orga is not null)
                {
                    var orgaName = AccessService.Normalize(orga);
                    var hasOrga = await (from userRole in db.UserRoles
                                         join role in db.Roles on userRole.RoleId equals role.Id
                                         where userRole.UserId == account.Id && role.NormalizedName == orgaName
                                         select role.Id).AnyAsync(cancellationToken);
                    if (!hasOrga) reasons.Add($"Das Verwaltungskonto {email} hat die Rolle „{orga}“ nicht.");
                }
            }
        }

        foreach (var (template, _) in Rights.Templates)
        {
            if (settings.Roles.GetValueOrDefault(template) is null) reasons.Add($"Für die Vorlage {template} ist keine Rolle eingetragen.");
        }

        var names = settings.Roles.Values.OfType<string>().Select(AccessService.Normalize).ToList();
        if (names.Distinct(StringComparer.Ordinal).Count() != names.Count) reasons.Add("Eine Rolle ist mehreren Vorlagen zugeordnet.");
        return reasons;
    }

    public static string NotActive(IEnumerable<string> reasons) =>
        reasons.Any() ? $"{Rights.NotActivePrefix}: {string.Join(" ", reasons)}" : $"{Rights.NotActivePrefix}.";

    /// <summary>Prüft und schreibt bei Erfolg die Startbelegung. Gibt die Meldung zurück, die auch im Log steht.</summary>
    public static async Task<string> RunAsync(IServiceProvider services, RightsSettings settings, ILogger logger, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        await AccountAdministration.Gate.WaitAsync(cancellationToken);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (await AccessService.IsActiveAsync(db, cancellationToken))
            {
                logger.LogInformation("{Message}", Rights.AlreadyActive);
                return Rights.AlreadyActive;
            }

            var reasons = await ReasonsAsync(db, settings, cancellationToken);
            if (reasons.Count > 0)
            {
                var message = NotActive(reasons);
                logger.LogWarning("{Message}", message);
                return message;
            }

            var parts = new List<string>();
            foreach (var (template, grants) in Rights.Templates)
            {
                var name = settings.Roles[template]!;
                var normalized = AccessService.Normalize(name);
                var role = await db.Roles.FirstOrDefaultAsync(r => r.NormalizedName == normalized, cancellationToken);
                if (role is null)
                {
                    // Eine eingetragene Rolle, die es noch nicht gibt, entsteht ohne Konten.
                    role = new ApplicationRole { Name = name, NormalizedName = normalized, ConcurrencyStamp = Guid.NewGuid().ToString() };
                    db.Roles.Add(role);
                }

                foreach (var (right, scopeOfRight) in grants)
                {
                    db.RoleClaims.Add(new IdentityRoleClaim<string> { RoleId = role.Id, ClaimType = Rights.ClaimType, ClaimValue = Rights.ClaimValue(right, scopeOfRight) });
                }

                parts.Add($"{role.Name} {grants.Count} Rechte");
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            var done = $"Rollenrechte eingeschaltet: {string.Join(", ", parts)}.";
            logger.LogInformation("{Message}", done);
            return done;
        }
        finally
        {
            AccountAdministration.Gate.Release();
        }
    }
}

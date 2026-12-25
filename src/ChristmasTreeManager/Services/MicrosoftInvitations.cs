using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

public sealed class MicrosoftInvitations(IdentityDbContext db, UserManager<ApplicationUser> users,
    AccessService access, IHttpClientFactory clients, IConfiguration config, ILogger<MicrosoftInvitations> log)
{
    public static string? ResultCode(Uri page) =>
        Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(page.Query).TryGetValue("invite", out var value)
            && value.Count == 1 ? value[0] : null;

    public static bool Allowed(string? mail) => mail is { Length: > 0 and <= 254 } &&
        Regex.IsMatch(mail, @"\A[A-Za-z0-9_+-]+(?:\.[A-Za-z0-9_+-]+)*@feuerwehr-traunstein\.de\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public async Task<HashSet<string>> LinkedAsync()
    {
        if (!(await access.CurrentAsync()).MayEditRights) return [];
        var tenant = Guid.Parse(config["Entra:TenantId"]!).ToString("D") + ":";
        return (await db.UserLogins.AsNoTracking().Where(l => l.LoginProvider == MicrosoftLogin.Scheme &&
            l.ProviderKey.StartsWith(tenant)).Select(l => l.UserId).ToListAsync()).ToHashSet();
    }

    // Only the callback has a delegated access token. Never store that token or the redemption link.
    internal async Task<string> SendAsync(string mail, string bearer, CancellationToken token)
    {
        if (!Allowed(mail)) return "denied";
        await AccountAdministration.Gate.WaitAsync(token);
        try
        {
            var actor = await access.ForAsync(access.CurrentPrincipal, token);
            if (!actor.MayEditRights || actor.Developer) return "denied";
            var normal = users.NormalizeEmail(mail);
            if (await db.Users.AnyAsync(u => u.NormalizedEmail == normal || u.NormalizedUserName == normal, token))
                return "exists";

            using var request = new HttpRequestMessage(HttpMethod.Post, "https://graph.microsoft.com/v1.0/invitations")
            {
                Content = JsonContent.Create(new
                {
                    invitedUserEmailAddress = mail,
                    inviteRedirectUrl = "https://ctm.mountainstack.dev/login",
                    sendInvitationMessage = true,
                    invitedUserMessageInfo = new
                    {
                        customizedMessageBody = "Für die Aktion Christbaum laden wir dich als Gast bei MountainStack ein. Bitte nimm die Einladung mit deiner Feuerwehr-Adresse an und melde dich danach im Christmas Tree Manager an."
                    }
                })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            using var reply = await clients.CreateClient(MicrosoftLogin.Scheme).SendAsync(request, token);
            if (!reply.IsSuccessStatusCode)
            {
                log.LogWarning("Microsoft-Einladung abgewiesen ({Status}).", (int)reply.StatusCode);
                return (int)reply.StatusCode is 403 or 401 ? "denied" : "failed";
            }
            using var body = await JsonDocument.ParseAsync(await reply.Content.ReadAsStreamAsync(token), cancellationToken: token);
            var root = body.RootElement;
            if (!string.Equals(root.GetProperty("invitedUserEmailAddress").GetString(), mail, StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParse(root.GetProperty("invitedUser").GetProperty("id").GetString(), out var oid) || oid == Guid.Empty)
                return "check";
            var key = $"{Guid.Parse(config["Entra:TenantId"]!):D}:{oid:D}";
            if (await users.FindByLoginAsync(MicrosoftLogin.Scheme, key) != null) return "check";

            await using var tx = await db.Database.BeginTransactionAsync(token);
            var user = new ApplicationUser { UserName = mail, Email = mail, EmailConfirmed = true };
            if (!(await users.CreateAsync(user)).Succeeded ||
                !(await users.AddLoginAsync(user, new UserLoginInfo(MicrosoftLogin.Scheme, key, "Microsoft 365"))).Succeeded)
                return "check";
            await tx.CommitAsync(token);
            log.LogInformation("CTM-Gast ohne Rollen angelegt. Verwaltung {Actor}, Konto {User}.", actor.UserId, user.Id);
            return "sent";
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or
            InvalidOperationException or KeyNotFoundException or DbUpdateException)
        {
            log.LogWarning("Einladung prüfen ({ErrorType}).", ex.GetType().Name);
            return "check";
        }
        finally { AccountAdministration.Gate.Release(); }
    }
}

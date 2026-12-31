using System.Net.Http.Headers;
using System.Text.Json;
using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

internal enum MailResult { Accepted, Retry, Failed, Disconnected }

// Single CTM host. Keep the delegated credential outside the checklist and the SQLite backups.
internal sealed class TaskMailbox(IDataProtectionProvider protection, IConfiguration config, IHttpClientFactory clients)
{
    internal const string Target = "ctm:aufgaben-mail";
    internal const string Scope = "https://graph.microsoft.com/Mail.Send";
    private sealed record Grant(string UserId, string Binding, string Refresh);
    private readonly IDataProtector protector = protection.CreateProtector("CTM.Tasks.Mail.v1",
        config["Entra:TenantId"] ?? "", config["Entra:ClientId"] ?? "");
    internal string GrantPath { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        ".ctm", "tasks.protected");
    private readonly SemaphoreSlim gate = new(1, 1);
    internal bool Connected => MicrosoftLogin.Enabled(config) && File.Exists(GrantPath);
    internal bool Reconnect { get; private set; }

    internal static bool MayConnect(Access actor) => actor.MayEditRights && !actor.Developer &&
        actor.UserId != null;

    private void Store(Grant grant)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(GrantPath)!);
        File.WriteAllText(GrantPath + ".tmp", protector.Protect(JsonSerializer.Serialize(grant)));
        File.Move(GrantPath + ".tmp", GrantPath, true);
        Reconnect = false;
    }

    internal async Task Connect(string id, string binding, string refresh)
    {
        await gate.WaitAsync();
        try { Store(new(id, binding, refresh)); }
        finally { gate.Release(); }
    }

    internal async Task Disconnect()
    {
        await gate.WaitAsync();
        try { File.Delete(GrantPath); Reconnect = false; }
        finally { gate.Release(); }
    }

    internal async Task<MailResult> Send(IdentityDbContext identity, CampaignTask item, string recipient, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (!Connected || Reconnect) return MailResult.Disconnected;
            var grant = JsonSerializer.Deserialize<Grant>(protector.Unprotect(File.ReadAllText(GrantPath)))!;
            var user = await identity.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == grant.UserId, ct);
            if (!MicrosoftLogin.Usable(user) ||
                !await identity.UserLogins.AnyAsync(l => l.UserId == grant.UserId &&
                    l.LoginProvider == MicrosoftLogin.Scheme && l.ProviderKey == grant.Binding, ct) ||
                !MayConnect(await AccessService.AccountRightsAsync(identity, true, grant.UserId, user!.UserName, ct)))
                return NeedsConnection();

            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = config["Entra:ClientId"]!, ["client_secret"] = config["Entra:ClientSecret"]!,
                ["grant_type"] = "refresh_token", ["refresh_token"] = grant.Refresh, ["scope"] = Scope + " offline_access"
            });
            var tenant = Guid.Parse(config["Entra:TenantId"]!);
            using var response = await clients.CreateClient(Target).PostAsync(
                $"https://login.microsoftonline.com/{tenant:D}/oauth2/v2.0/token", form, ct);
            if (!response.IsSuccessStatusCode)
                return (int)response.StatusCode is 400 or 401 or 403 ? NeedsConnection() : MailResult.Retry;
            using var tokens = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (tokens.RootElement.TryGetProperty("refresh_token", out var next) && next.GetString() is { Length: > 0 } refresh)
                Store(grant with { Refresh = refresh });
            using var request = Message(item, recipient);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.RootElement.GetProperty("access_token").GetString());
            using var sent = await clients.CreateClient(MicrosoftLogin.Scheme).SendAsync(request, ct);
            return (int)sent.StatusCode switch
            {
                202 => MailResult.Accepted,
                401 or 403 => NeedsConnection(),
                429 or >= 500 => MailResult.Retry,
                _ => MailResult.Failed
            };
        }
        catch (System.Security.Cryptography.CryptographicException) { return NeedsConnection(); }
        finally { gate.Release(); }
    }

    private MailResult NeedsConnection()
    {
        Reconnect = true;
        return MailResult.Disconnected;
    }

    // External helpers receive the title and due date only. Notes stay in CTM.
    internal static HttpRequestMessage Message(CampaignTask item, string recipient)
    {
        var subject = item.AssignmentPending ? "Neue Aufgabe" : "Erinnerung an deine Aufgabe";
        var due = $"Fällig am {CampaignBoard.Local(item.DueUtc):dd.MM.yyyy 'um' HH:mm} Uhr (Ortszeit Traunstein).";
        var body = TaskRecipient.IsDirect(item.AssigneeId)
            ? $"Aktion Christbaum {item.Year}\n\n{subject}\n{item.Title}\n\n{due}"
            : $"Aktion Christbaum {item.Year}\n\n{subject} im CTM. {due}\n\nAufgabe öffnen\nhttps://ctm.mountainstack.dev/aufgaben?id={item.Id:D}";
        return new(HttpMethod.Post, "https://graph.microsoft.com/v1.0/me/sendMail")
        {
            Content = JsonContent.Create(new
            {
                message = new
                {
                    subject = $"Aktion Christbaum {item.Year} – {subject}",
                    body = new { contentType = "Text", content = body },
                    toRecipients = new[] { new { emailAddress = new { address = recipient } } }
                }
            })
        };
    }
}

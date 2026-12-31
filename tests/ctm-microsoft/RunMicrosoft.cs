#:property TargetFramework=net10.0
#:property PublishAot=false
#:property AssemblyName=CtmPilot
#:project ../../src/ChristmasTreeManager/ChristmasTreeManager.csproj
#:package Microsoft.AspNetCore.TestHost@10.0.16

// Real Identity cookies and OIDC middleware, isolated provider and Graph. No network or guest mail.
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using ChristmasTreeManager.Controllers;
using ChristmasTreeManager.Data.Application;
using Microsoft.AspNetCore.DataProtection;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Infrastructure.Identity;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

static void Check(bool success, string name)
{
    if (!success) throw new Exception(name);
    Console.WriteLine($"PASS {name}");
}

var tenant = Guid.NewGuid();
var client = Guid.NewGuid();
var oid = Guid.NewGuid();
using var key = RSA.Create(2048);
var issuer = $"https://login.microsoftonline.com/{tenant}/v2.0";
var signing = new RsaSecurityKey(key) { KeyId = "test" };
var discovery = new OpenIdConnectConfiguration
{
    Issuer = issuer, AuthorizationEndpoint = issuer + "/authorize", TokenEndpoint = issuer + "/token"
};
discovery.SigningKeys.Add(signing);
var provider = new Provider();
var builder = WebApplication.CreateBuilder();
builder.WebHost.UseTestServer();
builder.Logging.ClearProviders();
builder.Configuration["Entra:Mode"] = "Only";
builder.Configuration["Entra:TenantId"] = tenant.ToString();
builder.Configuration["Entra:ClientId"] = client.ToString();
builder.Configuration["Entra:ClientSecret"] = Guid.NewGuid().ToString();
await using var db = new SqliteConnection("Data Source=:memory:");
await db.OpenAsync();
var services = builder.Services;
services.AddDbContext<IdentityDbContext>(o => o.UseSqlite(db));
services.AddScoped<AccessService>();
services.AddScoped<MicrosoftInvitations>();
services.AddControllers().AddApplicationPart(typeof(AccountController).Assembly);
services.AddAntiforgery();
services.AddIdentity<ApplicationUser, ApplicationRole>().AddEntityFrameworkStores<IdentityDbContext>();
services.AddMicrosoftLogin(builder.Configuration);
var grantFile = Path.Combine(Path.GetTempPath(), $"ctm-mail-{Guid.NewGuid():N}.protected");
services.AddSingleton(sp => new TaskMailbox(new EphemeralDataProtectionProvider(), builder.Configuration,
    sp.GetRequiredService<IHttpClientFactory>()) { GrantPath = grantFile });
services.AddHttpClient(TaskMailbox.Target).ConfigurePrimaryHttpMessageHandler(() => provider);
services.Configure<OpenIdConnectOptions>(MicrosoftLogin.Scheme, o =>
{
    o.Configuration = discovery;
    o.Backchannel = new HttpClient(provider);
});
services.AddHttpClient(MicrosoftLogin.Scheme).ConfigurePrimaryHttpMessageHandler(() => provider);
await using var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/csrf", (HttpContext http, IAntiforgery anti) => anti.GetAndStoreTokens(http).RequestToken);
app.MapGet("/access", async (AccessService access) => (await access.CurrentAsync()).MayEditRights);
await app.StartAsync();

await using var scope = app.Services.CreateAsyncScope();
var store = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
await store.Database.EnsureCreatedAsync();
var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
var admin = new ApplicationUser { UserName = "organizer", EmailConfirmed = true };
var role = new ApplicationRole { Name = "Orga", NormalizedName = "ORGA" };
Check((await manager.CreateAsync(admin)).Succeeded, "create synthetic account");
store.Roles.Add(role);
store.UserRoles.Add(new() { UserId = admin.Id, RoleId = role.Id });
store.RoleClaims.Add(new() { RoleId = role.Id, ClaimType = Rights.ClaimType, ClaimValue = Rights.Admin });
await store.SaveChangesAsync();
Check((await manager.AddLoginAsync(admin, new(MicrosoftLogin.Scheme, $"{tenant}:{oid}", "Microsoft"))).Succeeded, "bind by stable id");

var browser = app.GetTestClient();
browser.BaseAddress = new Uri("https://fixture.invalid");
var jar = new CookieContainer();
async Task<HttpResponseMessage> Send(string path, Dictionary<string,string>? fields = null)
{
    var uri = new Uri(browser.BaseAddress, path);
    var request = new HttpRequestMessage(fields == null ? HttpMethod.Get : HttpMethod.Post, uri);
    if (fields != null) request.Content = new FormUrlEncodedContent(fields);
    request.Headers.TryAddWithoutValidation("Cookie", jar.GetCookieHeader(uri));
    var response = await browser.SendAsync(request);
    if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
        foreach (var cookie in cookies) jar.SetCookies(uri, cookie);
    return response;
}
async Task<HttpResponseMessage> MailAction(string mode) => await Send("/Account/TaskEmail", new()
{
    ["mode"] = mode, ["__RequestVerificationToken"] = await (await Send("/csrf")).Content.ReadAsStringAsync()
});
async Task<string> SignIn(Guid tid, Guid account, string? mail = null, bool connect = false,
    string username = "organizer@mountainstack.dev", bool cancel = false)
{
    var start = connect ? await MailAction("connect") : mail == null ? await Send("/Account/Microsoft?redirectUrl=//outside.invalid") :
        await Send("/Account/Invite", new() { ["email"] = mail,
            ["__RequestVerificationToken"] = await (await Send("/csrf")).Content.ReadAsStringAsync() });
    Check(start.StatusCode == HttpStatusCode.Redirect, "OIDC challenge");
    var parameters = QueryHelpers.ParseQuery(start.Headers.Location!.Query);
    Check(parameters["code_challenge_method"] == "S256" && parameters["scope"].ToString().Contains("User.Invite.All") == (mail != null),
        "PKCE and delegated scope only for invites");
    Check(parameters["scope"].ToString().Contains("Mail.Send") == connect, "mail permission only for mailbox setup");
    if (connect)
    {
        Check(parameters["prompt"] == "consent" && parameters["scope"].ToString().Contains("offline_access") &&
            parameters["login_hint"] == "organizer@mountainstack.dev", "consent suggests the signed-in MountainStack account");
        if (cancel)
        {
            var denied = await Send("/signin-oidc?error=access_denied&state=" + Uri.EscapeDataString(parameters["state"].ToString()));
            return denied.Headers.Location?.OriginalString ?? "missing";
        }
    }
    else if (mail == null) Check(parameters["prompt"] == "select_account", "choose work or guest account");
    provider.IdToken = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = issuer, Audience = client.ToString(),
        Subject = new ClaimsIdentity([new("sub","test"), new("tid",tid.ToString()), new("oid",account.ToString()),
            new("preferred_username",username), new("nonce",parameters["nonce"].ToString()), new("roles","spoofed")]),
        SigningCredentials = new SigningCredentials(signing, SecurityAlgorithms.RsaSha256)
    });
    var response = await Send("/signin-oidc?code=fixture&state=" + Uri.EscapeDataString(parameters["state"].ToString()));
    return response.Headers.Location?.OriginalString ?? "missing";
}
Check((await Send("/Account/Login", new())).StatusCode == HttpStatusCode.NotFound, "local login disabled");
Check(await SignIn(Guid.NewGuid(),oid) == "/login?error=microsoft", "wrong tenant");
Check(await SignIn(tenant,Guid.NewGuid()) == "/login?error=microsoft", "unlinked account");
Check(await SignIn(tenant,oid) == "/", "linked user and safe return");
Check(await (await Send("/access")).Content.ReadAsStringAsync() == "true", "local role active");
Check((await Send("/Account/Invite",new())).StatusCode == HttpStatusCode.BadRequest, "invite needs antiforgery");
var list = new Uri(browser.BaseAddress, "/application-users");
Check(MicrosoftInvitations.ResultCode(list) == null && MicrosoftInvitations.ResultCode(new(list, "?other=1")) == null,
    "user list opens without invite parameter");
Check(MicrosoftInvitations.ResultCode(new(list, "?invite=sent")) == "sent" &&
    MicrosoftInvitations.ResultCode(new(list, "?invite=sent&invite=failed")) == null, "unambiguous invitation result");
Check(!MicrosoftInvitations.Allowed("test@external.invalid"), "unapproved guest domain");
const string mail = "fixture@feuerwehr-traunstein.de";
Check(await SignIn(tenant,oid,mail) == "/application-users?invite=sent", "guest invitation");
var guest = await manager.FindByLoginAsync(MicrosoftLogin.Scheme, $"{tenant}:{provider.Guest}");
Check(guest?.Email == mail && guest.PasswordHash == null && (await manager.GetRolesAsync(guest)).Count == 0, "guest without rights or local password");
Check(await SignIn(tenant,oid,mail) == "/application-users?invite=exists" && provider.Count == 1, "duplicate prevented");
var mailbox = app.Services.GetRequiredService<TaskMailbox>();
Check((await Send("/Account/TaskEmail", new())).StatusCode == HttpStatusCode.BadRequest, "mail setup needs antiforgery");
Check(await SignIn(tenant,oid,username:mail) == "/" &&
    (await MailAction("connect")).Headers.Location?.OriginalString == "/aufgaben?mail=setup" && !mailbox.Connected,
    "guest username requires MountainStack sign-in before consent");
Check(await SignIn(tenant,oid) == "/", "sign in again for mailbox");
Check(await SignIn(tenant,oid,connect:true,cancel:true) == "/aufgaben?mail=cancelled" && !mailbox.Connected,
    "cancelled consent returns to tasks");
Check(await SignIn(tenant,provider.Guest,connect:true) == "/aufgaben?mail=denied" && !mailbox.Connected,
    "a different Microsoft object cannot connect");
Check(await SignIn(tenant,oid,connect:true,username:mail) == "/aufgaben?mail=denied" && !mailbox.Connected,
    "guest address cannot become the team sender");
Check(await SignIn(tenant,oid,connect:true) == "/aufgaben?mail=missing" && !mailbox.Connected,
    "no offline access gives a distinct result");
provider.Refresh = "synthetic-offline-grant";
try
{
    Check(await SignIn(tenant,oid,connect:true) == "/aufgaben?mail=ok" && mailbox.Connected &&
        !File.ReadAllText(grantFile).Contains(provider.Refresh), "same account connects with protected storage");
    var item = new CampaignTask { Title = "Test", Year = 2027, DueUtc = new DateTime(2027,1,9), AssignmentPending = true };
    Check(await mailbox.Send(store,item,"helper@example.invalid",CancellationToken.None) == MailResult.Accepted &&
        provider.Sent == 1, "mock Graph accepts one queued assignment");
    Check((await MailAction("disconnect")).Headers.Location?.OriginalString == "/aufgaben?mail=off" && !mailbox.Connected,
        "disconnect removes the grant");
}
finally { await mailbox.Disconnect(); }
var adminCookies = jar;
jar = new CookieContainer();
Check(await SignIn(tenant,provider.Guest) == "/" && await (await Send("/access")).Content.ReadAsStringAsync() == "false",
    "guest signs in without administrative rights");
jar = adminCookies;
await manager.RemoveLoginAsync(admin,MicrosoftLogin.Scheme,$"{tenant}:{oid}");
Check(await (await Send("/access")).Content.ReadAsStringAsync() == "false", "unlink revokes existing session");

sealed class Provider : HttpMessageHandler
{
    public string IdToken = "";
    public Guid Guest = Guid.NewGuid();
    public int Count;
    public string? Refresh;
    public int Sent;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith("/token"))
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { token_type = "Bearer", id_token = IdToken,
                access_token = "fixture", refresh_token = Refresh }) };
        if (request.RequestUri.AbsoluteUri == "https://graph.microsoft.com/v1.0/me/sendMail" &&
            request.Method == HttpMethod.Post && request.Headers.Authorization?.Parameter == "fixture")
        {
            Sent++;
            return new(HttpStatusCode.Accepted);
        }
        if (request.RequestUri.AbsoluteUri != "https://graph.microsoft.com/v1.0/invitations" ||
            request.Headers.Authorization?.Parameter != "fixture") throw new Exception("unexpected network request");
        Count++;
        var input = await request.Content!.ReadFromJsonAsync<JsonElement>(token);
        if (!input.GetProperty("sendInvitationMessage").GetBoolean()) throw new Exception("no invitation requested");
        return new(HttpStatusCode.Created) { Content = JsonContent.Create(new {
            invitedUserEmailAddress = input.GetProperty("invitedUserEmailAddress").GetString(), invitedUser = new { id = Guest }
        }) };
    }
}

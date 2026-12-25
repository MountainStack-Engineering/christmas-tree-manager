using System.Net.Sockets;
using System.Security.Claims;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace ChristmasTreeManager.Services;

public static class MicrosoftLogin
{
    public const string Scheme = "CTM-Entra";
    public const string Binding = "ctm:entra";
    public const string Deadline = "ctm:entra-until";
    public const string InviteTarget = "ctm:invite";
    public const string InviteScope = "https://graph.microsoft.com/User.Invite.All";
    private static readonly object Token = new();

    public static bool Enabled(IConfiguration config) => config["Entra:Mode"] is "Pilot" or "Only";
    public static bool Only(IConfiguration config) => config["Entra:Mode"] == "Only";

    public static void AddMicrosoftLogin(this IServiceCollection services, IConfiguration config)
    {
        if (config["Entra:Mode"] is null or "Off") return;
        if (!Enabled(config) || !Guid.TryParse(config["Entra:TenantId"], out var tenant) || tenant == Guid.Empty ||
            !Guid.TryParse(config["Entra:ClientId"], out var app) || app == Guid.Empty ||
            string.IsNullOrWhiteSpace(config["Entra:ClientSecret"]))
            throw new InvalidOperationException("Microsoft-Anmeldung unvollständig konfiguriert.");

        var gateway = config.GetValue<bool>("Entra:Gateway");
        services.AddHttpClient(Scheme, client => client.Timeout = TimeSpan.FromSeconds(20))
            .ConfigurePrimaryHttpMessageHandler(() => Handler("graph.microsoft.com", 8444, gateway));
        services.AddAuthentication().AddOpenIdConnect(Scheme, o =>
        {
            o.SignInScheme = IdentityConstants.ApplicationScheme;
            o.SignOutScheme = IdentityConstants.ApplicationScheme;
            o.Authority = $"https://login.microsoftonline.com/{tenant:D}/v2.0";
            o.ClientId = app.ToString("D");
            o.ClientSecret = config["Entra:ClientSecret"];
            o.CallbackPath = "/signin-oidc";
            o.ResponseType = OpenIdConnectResponseType.Code;
            o.ResponseMode = OpenIdConnectResponseMode.Query;
            o.UsePkce = true;
            o.MapInboundClaims = false;
            o.SaveTokens = false;
            o.GetClaimsFromUserInfoEndpoint = false;
            o.Scope.Clear();
            o.Scope.Add("openid");
            o.Scope.Add("profile");
            o.BackchannelHttpHandler = Handler("login.microsoftonline.com", 8443, gateway);
            o.BackchannelTimeout = TimeSpan.FromSeconds(20);
            o.Events.OnRedirectToIdentityProvider = context =>
            {
                if (context.Properties.Items.ContainsKey(InviteTarget))
                    context.ProtocolMessage.Scope += " " + InviteScope;
                else
                    context.ProtocolMessage.Prompt = "select_account";
                return Task.CompletedTask;
            };
            o.Events.OnTokenResponseReceived = context =>
            {
                if (context.Properties?.Items.ContainsKey(InviteTarget) == true)
                    context.HttpContext.Items[Token] = context.TokenEndpointResponse?.AccessToken;
                return Task.CompletedTask;
            };
            // Only after protocol, token and nonce validation. Never use Entra roles as local rights.
            o.Events.OnTicketReceived = context => CompleteAsync(context, tenant);
            o.Events.OnRemoteFailure = context =>
            {
                context.HandleResponse();
                context.Response.Redirect("/login?error=microsoft");
                return Task.CompletedTask;
            };
            o.Events.OnAccessDenied = context =>
            {
                context.HandleResponse();
                context.Response.Redirect("/login?error=microsoft");
                return Task.CompletedTask;
            };
        });

        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.OnRefreshingPrincipal = context =>
            {
                if (context.NewPrincipal?.Identity is ClaimsIdentity identity && context.CurrentPrincipal != null)
                    identity.AddClaims(context.CurrentPrincipal.Claims.Where(c => c.Type is Binding or Deadline));
                return Task.CompletedTask;
            };
        });
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.SlidingExpiration = false;
            var validate = options.Events.OnValidatePrincipal;
            options.Events.OnValidatePrincipal = async context =>
            {
                await validate(context);
                if (context.Principal is not { } principal) return;
                var db = context.HttpContext.RequestServices.GetRequiredService<IdentityDbContext>();
                if (!await IsCurrentAsync(db, principal, config, context.HttpContext.RequestAborted))
                    context.RejectPrincipal();
            };
        });
    }

    private static SocketsHttpHandler Handler(string host, int port, bool gateway)
    {
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false };
        if (gateway) handler.ConnectCallback = async (context, token) =>
        {
            if (context.DnsEndPoint.Port != 443 || !string.Equals(context.DnsEndPoint.Host, host, StringComparison.OrdinalIgnoreCase))
                throw new HttpRequestException("Ziel für Microsoft-Anmeldung nicht freigegeben.");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync("microsoft", port, token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch { socket.Dispose(); throw; }
        };
        return handler;
    }

    internal static async Task<bool> IsCurrentAsync(IdentityDbContext db, ClaimsPrincipal principal,
        IConfiguration config, CancellationToken token)
    {
        var key = principal.FindFirstValue(Binding);
        if (key == null) return !Only(config);
        if (!Enabled(config) || !long.TryParse(principal.FindFirstValue(Deadline), out var end) ||
            end <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ||
            !Guid.TryParse(config["Entra:TenantId"], out var tenant) || !key.StartsWith($"{tenant:D}:", StringComparison.Ordinal)) return false;
        var id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, token);
        return Usable(user) && await db.UserLogins.AnyAsync(l => l.UserId == id &&
            l.LoginProvider == Scheme && l.ProviderKey == key, token);
    }

    internal static bool Usable(ApplicationUser? user) => user is { EmailConfirmed: true } &&
        user.NormalizedUserName != "SUPERUSER" && (!user.LockoutEnabled || !(user.LockoutEnd > DateTimeOffset.UtcNow));

    private static async Task CompleteAsync(TicketReceivedContext context, Guid tenant)
    {
        var http = context.HttpContext;
        var services = http.RequestServices;
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var access = services.GetRequiredService<AccessService>();
        var remote = context.Principal;
        if (!Guid.TryParse(remote?.FindFirstValue("tid"), out var tid) || tid != tenant ||
            !Guid.TryParse(remote?.FindFirstValue("oid"), out var oid) || oid == Guid.Empty)
        {
            context.HandleResponse();
            http.Response.Redirect("/login?error=microsoft");
            return;
        }
        var key = $"{tid:D}:{oid:D}";
        var user = await users.FindByLoginAsync(Scheme, key);
        if (!Usable(user) || !(await AccessService.IsActiveAsync(services.GetRequiredService<IdentityDbContext>(), http.RequestAborted)))
        {
            context.HandleResponse();
            http.Response.Redirect("/login?error=microsoft");
            return;
        }
        if (context.Properties!.Items.TryGetValue(InviteTarget, out var target))
        {
            context.HandleResponse();
            var session = await http.AuthenticateAsync(IdentityConstants.ApplicationScheme);
            if (session.Principal is not null) http.User = session.Principal;
            var actor = await access.ForAsync(http.User, http.RequestAborted);
            var outcome = "denied";
            if (actor.MayEditRights && actor.UserId == user!.Id && http.User.FindFirstValue(Binding) == key &&
                http.Items[Token] is string bearer && target != null)
                outcome = await services.GetRequiredService<MicrosoftInvitations>().SendAsync(target, bearer, http.RequestAborted);
            http.Response.Redirect("/application-users?invite=" + outcome);
            return;
        }

        var manager = services.GetRequiredService<SignInManager<ApplicationUser>>();
        var local = await manager.CreateUserPrincipalAsync(user!);
        var end = DateTimeOffset.UtcNow.AddHours(8);
        var identity = (ClaimsIdentity)local.Identity!;
        identity.AddClaim(new Claim(Binding, key));
        identity.AddClaim(new Claim(Deadline, end.ToUnixTimeSeconds().ToString()));
        context.Principal = local;
        context.Properties.IsPersistent = false;
        context.Properties.ExpiresUtc = end;
        context.Properties.AllowRefresh = false;
        context.ReturnUri = "/" + AccountFeedback.LocalTarget(context.ReturnUri);
    }
}

using ChristmasTreeManager.Infrastructure.Identity;
using ChristmasTreeManager.Models;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Security.Claims;

namespace ChristmasTreeManager.Controllers;

[Route("Account/[action]")]
public partial class AccountController : Controller
{
    private readonly SignInManager<ApplicationUser> signInManager;
    private readonly UserManager<ApplicationUser> userManager;
    private readonly RoleManager<ApplicationRole> roleManager;
    private readonly IWebHostEnvironment env;
    private readonly IConfiguration configuration;
    private readonly IOptions<IdentityOptions> identityOptions;

    public AccountController(IWebHostEnvironment env, SignInManager<ApplicationUser> signInManager, UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager, IConfiguration configuration, IOptions<IdentityOptions> identityOptions)
    {
        this.signInManager = signInManager;
        this.userManager = userManager;
        this.roleManager = roleManager;
        this.env = env;
        this.configuration = configuration;
        this.identityOptions = identityOptions;
    }

    private IActionResult RedirectWithError(string error, string? redirectUrl = null)
    {
        if (!string.IsNullOrEmpty(redirectUrl))
        {
            return Redirect($"~/Login?error={error}&redirectUrl={Uri.EscapeDataString(redirectUrl)}");
        }
        else
        {
            return Redirect($"~/Login?error={error}");
        }
    }

    [HttpGet]
    public async Task<IActionResult> Login(string returnUrl)
    {
        if (returnUrl != "/" && !string.IsNullOrEmpty(returnUrl))
        {
            return Redirect($"~/Login?redirectUrl={Uri.EscapeDataString(returnUrl)}");
        }

        return Redirect("~/Login");
    }

    [HttpGet]
    public IActionResult Microsoft(string? redirectUrl)
    {
        if (!MicrosoftLogin.Enabled(configuration)) return NotFound();
        return Challenge(new AuthenticationProperties { RedirectUri = "/" + AccountFeedback.LocalTarget(redirectUrl) }, MicrosoftLogin.Scheme);
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> TaskEmail([FromForm] string mode, [FromServices] AccessService access,
        [FromServices] global::Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery)
    {
        if (!await antiforgery.IsRequestValidAsync(HttpContext)) return BadRequest();
        var actor = await access.ForAsync(User);
        if (!MicrosoftLogin.Enabled(configuration) || !User.HasClaim(c => c.Type == MicrosoftLogin.Binding) ||
            !TaskMailbox.MayConnect(actor)) return Forbid();
        if (mode == "disconnect")
        {
            await HttpContext.RequestServices.GetRequiredService<TaskMailbox>().Disconnect();
            return LocalRedirect("/aufgaben?mail=off");
        }
        if (mode != "connect") return BadRequest();
        if (MicrosoftLogin.MailAccount(User) == null) return LocalRedirect("/aufgaben?mail=setup");
        var properties = new AuthenticationProperties { RedirectUri = "/aufgaben" };
        properties.Items[TaskMailbox.Target] = actor.UserId;
        return Challenge(properties, MicrosoftLogin.Scheme);
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Invite([FromForm] string? email, [FromServices] AccessService access,
        [FromServices] global::Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery)
    {
        if (!await antiforgery.IsRequestValidAsync(HttpContext)) return BadRequest();
        if (!MicrosoftLogin.Enabled(configuration) || !User.HasClaim(c => c.Type == MicrosoftLogin.Binding) ||
            !(await access.ForAsync(User)).MayEditRights) return Forbid();
        var address = email?.Trim().ToLowerInvariant();
        if (!MicrosoftInvitations.Allowed(address)) return LocalRedirect("/application-users?invite=invalid");
        var properties = new AuthenticationProperties { RedirectUri = "/application-users" };
        properties.Items[MicrosoftLogin.InviteTarget] = address;
        return Challenge(properties, MicrosoftLogin.Scheme);
    }

    [HttpPost]
    public async Task<IActionResult> Login(string userName, string password, string redirectUrl)
    {
        if (MicrosoftLogin.Only(configuration)) return NotFound();
        redirectUrl = string.IsNullOrEmpty(redirectUrl) ? "~/" : redirectUrl.StartsWith("/") ? $"~{redirectUrl}" : $"~/{redirectUrl}";

        if (env.EnvironmentName == "Development" && userName == "admin" && password == "admin")
        {
            var claims = new List<Claim>()
            {
                new Claim(ClaimTypes.Name, "admin"),
                new Claim(ClaimTypes.Email, "admin"),
                // Eindeutiges Kennzeichen der Entwickleranmeldung: Der Entscheider gibt ihr nur in der Entwicklungsumgebung alle Rechte.
                new Claim(ChristmasTreeManager.Services.Rights.DeveloperClaimType, "admin")
            };

            roleManager.Roles.ToList().ForEach(r => claims.Add(new Claim(ClaimTypes.Role, r.Name)));
            await signInManager.SignInWithClaimsAsync(new ApplicationUser { UserName = userName, Email = userName }, isPersistent: false, claims);

            return Redirect(redirectUrl);
        }

        if (!string.IsNullOrEmpty(userName) && !string.IsNullOrEmpty(password))
        {

            var user = await userManager.FindByNameAsync(userName);


            if (user == null)
            {
                return RedirectWithError("Invalid user or password", redirectUrl);
            }

            if (!user.EmailConfirmed)
            {
                return RedirectWithError("User email not confirmed", redirectUrl);
            }
            var result = await signInManager.PasswordSignInAsync(userName, password, false, false);

            if (result.Succeeded)
            {
                return Redirect(redirectUrl);
            }
        }

        return RedirectWithError("Invalid user or password", redirectUrl);
    }

    [HttpPost]
    [Authorize]
    public async Task<IActionResult> ChangePassword(string oldPassword, string newPassword)
    {
        if (MicrosoftLogin.Only(configuration)) return NotFound();
        if (string.IsNullOrEmpty(oldPassword) || string.IsNullOrEmpty(newPassword))
        {
            return BadRequest("Invalid password");
        }

        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);

        var user = await userManager.FindByIdAsync(id);

        var result = await userManager.ChangePasswordAsync(user, oldPassword, newPassword);

        if (result.Succeeded)
        {
            return Ok();
        }

        var message = string.Join(", ", result.Errors.Select(error => error.Description));

        return BadRequest(message);
    }

    [HttpPost]
    public ApplicationAuthenticationState CurrentUser()
    {
        // Der Sicherheitsstempel gehört zur Prüfung des Cookies auf dem Server; keine Adresse liefert ihn aus.
        var stamp = identityOptions.Value.ClaimsIdentity.SecurityStampClaimType;
        return new ApplicationAuthenticationState
        {
            IsAuthenticated = User?.Identity?.IsAuthenticated ?? false,
            Name = User.Identity.Name,
            Claims = User.Claims.Where(c => c.Type != stamp).Select(c => new ApplicationClaim { Type = c.Type, Value = c.Value })
        };
    }

    public async Task<IActionResult> Logout()
    {
        var microsoft = User.HasClaim(c => c.Type == MicrosoftLogin.Binding);
        await signInManager.SignOutAsync();
        if (microsoft && MicrosoftLogin.Enabled(configuration))
            return SignOut(new AuthenticationProperties { RedirectUri = "/login" }, MicrosoftLogin.Scheme);
        return Redirect("~/");
    }

    [HttpPost]
    public async Task<IActionResult> Register(string userName, string password)
    {
        if (string.IsNullOrEmpty(userName) || string.IsNullOrEmpty(password))
        {
            return BadRequest("Invalid user name or password.");
        }

        var user = new ApplicationUser { UserName = userName, Email = userName };
        var result = await userManager.CreateAsync(user, password);

        if (result.Succeeded)
        {
            try
            {
                var code = await userManager.GenerateEmailConfirmationTokenAsync(user);

                var callbackUrl = Url.Action("ConfirmEmail", "Account", new { userId = user.Id, code }, protocol: Request.Scheme);

                var body = string.Format(@"<a href=""{0}"">{1}</a>", callbackUrl, "Please confirm your registration");

                await SendEmailAsync(user.Email, "Confirm your registration", body);


                return Ok();
            }
            catch (Exception ex)
            {
                return BadRequest(ex.Message);
            }
        }

        var message = string.Join(", ", result.Errors.Select(error => error.Description));

        return BadRequest(message);
    }

    public async Task<IActionResult> ConfirmEmail(string userId, string code)
    {
        var user = await userManager.FindByIdAsync(userId);

        var result = await userManager.ConfirmEmailAsync(user, code);
        if (result.Succeeded)
        {
            return Redirect("~/Login?info=Your registration has been confirmed");
        }

        return RedirectWithError("Invalid user or confirmation code");
    }

    public async Task<IActionResult> ResetPassword(string userName)
    {
        var user = await userManager.FindByNameAsync(userName);

        if (user == null)
        {
            return BadRequest("Invalid user name.");
        }

        try
        {
            var code = await userManager.GeneratePasswordResetTokenAsync(user);

            var callbackUrl = Url.Action("ConfirmPasswordReset", "Account", new { userId = user.Id, code }, protocol: Request.Scheme);

            var body = string.Format(@"<a href=""{0}"">{1}</a>", callbackUrl, "Please confirm your password reset.");

            await SendEmailAsync(user.Email, "Confirm your password reset", body);

            return Ok();
        }
        catch (Exception ex)
        {
            return BadRequest(ex.Message);
        }
    }

    public async Task<IActionResult> ConfirmPasswordReset(string userId, string code)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user == null)
        {
            return Redirect("~/Login?error=Invalid user");
        }

        var password = GenerateRandomPassword();

        var result = await userManager.ResetPasswordAsync(user, code, password);

        if (result.Succeeded)
        {
            await SendEmailAsync(user.Email, "New password", $"<p>Your new password is: {password}</p><p>Please change it after login.</p>");

            return Redirect("~/Login?info=Password reset successful. You will receive an email with your new password.");
        }

        return Redirect("~/Login?error=Invalid user or confirmation code");
    }

    private static string GenerateRandomPassword()
    {
        var options = new PasswordOptions
        {
            RequiredLength = 8,
            RequiredUniqueChars = 4,
            RequireDigit = true,
            RequireLowercase = true,
            RequireNonAlphanumeric = true,
            RequireUppercase = true
        };

        var randomChars = new[] {
            "ABCDEFGHJKLMNOPQRSTUVWXYZ",
            "abcdefghijkmnopqrstuvwxyz",
            "0123456789",
            "!@$?_-"
        };

        var rand = new Random(Environment.TickCount);
        var chars = new List<char>();

        if (options.RequireUppercase)
        {
            chars.Insert(rand.Next(0, chars.Count), randomChars[0][rand.Next(0, randomChars[0].Length)]);
        }

        if (options.RequireLowercase)
        {
            chars.Insert(rand.Next(0, chars.Count), randomChars[1][rand.Next(0, randomChars[1].Length)]);
        }

        if (options.RequireDigit)
        {
            chars.Insert(rand.Next(0, chars.Count), randomChars[2][rand.Next(0, randomChars[2].Length)]);
        }

        if (options.RequireNonAlphanumeric)
        {
            chars.Insert(rand.Next(0, chars.Count), randomChars[3][rand.Next(0, randomChars[3].Length)]);
        }

        for (int i = chars.Count; i < options.RequiredLength || chars.Distinct().Count() < options.RequiredUniqueChars; i++)
        {
            string rcs = randomChars[rand.Next(0, randomChars.Length)];
            chars.Insert(rand.Next(0, chars.Count), rcs[rand.Next(0, rcs.Length)]);
        }

        return new string(chars.ToArray());
    }

    private async Task SendEmailAsync(string to, string subject, string body)
    {

        var mailMessage = new System.Net.Mail.MailMessage();
        mailMessage.From = new System.Net.Mail.MailAddress(configuration.GetValue<string>("Smtp:User"));
        mailMessage.Body = body;
        mailMessage.Subject = subject;
        mailMessage.BodyEncoding = System.Text.Encoding.UTF8;
        mailMessage.SubjectEncoding = System.Text.Encoding.UTF8;
        mailMessage.IsBodyHtml = true;
        mailMessage.To.Add(to);

        var client = new System.Net.Mail.SmtpClient(configuration.GetValue<string>("Smtp:Host"))
        {
            UseDefaultCredentials = false,
            EnableSsl = configuration.GetValue<bool>("Smtp:Ssl"),
            Port = configuration.GetValue<int>("Smtp:Port"),
            Credentials = new System.Net.NetworkCredential(configuration.GetValue<string>("Smtp:User"), configuration.GetValue<string>("Smtp:Password"))
        };

        await client.SendMailAsync(mailMessage);
    }
}
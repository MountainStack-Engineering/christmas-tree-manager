using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Infrastructure.Identity;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Routing.Controllers;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace ChristmasTreeManager.Controllers;

/// <summary>
/// Konten über die Identity-Adressen, in der Schreibweise mit Klammern und mit Schrägstrich gleich. Das eigene Konto
/// liest jedes Konto, fremde Konten und die Liste nur die Verwaltung, jeweils nur mit den festgelegten Feldern.
/// Änderungen prüfen die Verwaltungsregeln in einer Transaktion.
/// </summary>
[Authorize]
[Route("odata/Identity/ApplicationUsers")]
public partial class ApplicationUsersController : ODataController
{
    /// <summary>Felder des eigenen Kontos.</summary>
    public static readonly string[] OwnFields = ["Id", "UserName", "Email", "EmailConfirmed", "Roles"];

    /// <summary>Felder, die die Verwaltung je Konto sieht.</summary>
    public static readonly string[] AdminFields = [.. OwnFields, "LockoutEnd", "CollectionTours"];

    private static readonly Dictionary<string, Func<ApplicationUser, IComparable?>> SortFields = new(StringComparer.Ordinal)
    {
        ["Id"] = row => row.Id,
        ["Email"] = row => row.Email,
        ["UserName"] = row => row.UserName,
        ["EmailConfirmed"] = row => row.EmailConfirmed,
        ["LockoutEnd"] = row => row.LockoutEnd,
    };

    private static readonly JsonSerializerOptions Output = new() { PropertyNamingPolicy = null };

    private readonly IdentityDbContext _context;
    private readonly ApplicationDbContext _application;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly AccessService _access;

    public ApplicationUsersController(IdentityDbContext context, ApplicationDbContext application, UserManager<ApplicationUser> userManager, AccessService access)
    {
        _context = context;
        _application = application;
        _userManager = userManager;
        _access = access;
    }

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var actor = await _access.ForAsync(User, HttpContext.RequestAborted);
        if (!actor.Has(Rights.Admin)) return Refuse(Rights.Missing(Rights.Admin));
        var page = IdentityListQuery<ApplicationUser>.Parse(Request.Query, SortFields);
        if (page is null) return Refuse(Rights.FieldNotAllowed, StatusCodes.Status400BadRequest);
        if (ReadQuery(AdminFields, list: true) is not { } query) return Refuse(Rights.FieldNotAllowed, StatusCodes.Status400BadRequest);

        var world = await RightsWorld.LoadAsync(_context, _application, HttpContext.RequestAborted, HttpContext.RequestServices.GetService<IConfiguration>());
        var users = await _context.Users.AsNoTracking().ToListAsync(HttpContext.RequestAborted);
        return new JsonResult(new { value = page.Apply(users).Select(user => Project(user, world, admin: true, query)).ToList() }, Output);
    }

    [HttpGet("{Id}")]
    public async Task<IActionResult> GetApplicationUser(string key)
    {
        key = KeyOf(key);
        var actor = await _access.ForAsync(User, HttpContext.RequestAborted);
        var own = actor.UserId is not null && actor.UserId == key;
        if (!own && !actor.Has(Rights.Admin)) return Refuse(Rights.Missing(Rights.Admin));
        if (ReadQuery(own ? OwnFields : AdminFields) is not { } query) return Refuse(Rights.FieldNotAllowed, StatusCodes.Status400BadRequest);

        var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == key, HttpContext.RequestAborted);
        if (user is null) return NotFound();
        var world = await RightsWorld.LoadAsync(_context, _application, HttpContext.RequestAborted, HttpContext.RequestServices.GetService<IConfiguration>());
        return new JsonResult(Project(user, world, admin: !own, query), Output);
    }

    [HttpDelete("{Id}")]
    public async Task<IActionResult> Delete(string key)
    {
        key = KeyOf(key);
        var actor = await _access.ForAsync(User, HttpContext.RequestAborted);
        if (!actor.Has(Rights.Admin)) return Refuse(Rights.Missing(Rights.Admin));

        await AccountAdministration.Gate.WaitAsync(HttpContext.RequestAborted);
        try
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(HttpContext.RequestAborted);
            var user = await _userManager.FindByIdAsync(key);
            if (user == null) return NotFound();

            if (actor.Active)
            {
                var before = await RightsWorld.LoadAsync(_context, _application, HttpContext.RequestAborted, HttpContext.RequestServices.GetService<IConfiguration>());
                if (!before.IsAdmin(actor)) return Refuse(Rights.Missing(Rights.Admin));
                if (user.Id == actor.UserId) return Refuse(Rights.OwnAccount);
                if (!before.ActorCovers(actor, user.Id)) return Refuse(Rights.ForeignAccountCover);
                var after = before.Clone();
                after.Accounts.Remove(user.Id);
                after.UserRoles.Remove(user.Id);
                after.UserTours.Remove(user.Id);
                if (!after.AdminLeft()) return Refuse(Rights.LastAdmin);
            }

            var result = await _userManager.DeleteAsync(user);
            if (!result.Succeeded) return IdentityError(result);

            await transaction.CommitAsync(HttpContext.RequestAborted);
            return new NoContentResult();
        }
        finally
        {
            AccountAdministration.Gate.Release();
        }
    }

    [HttpPatch("{Id}")]
    public async Task<IActionResult> Patch(string key, [FromBody] ApplicationUser data)
    {
        key = KeyOf(key);
        if (data == null)
        {
            return BadRequest();
        }

        var actor = await _access.ForAsync(User, HttpContext.RequestAborted);
        if (!actor.Has(Rights.Admin)) return Refuse(Rights.Missing(Rights.Admin));

        await AccountAdministration.Gate.WaitAsync(HttpContext.RequestAborted);
        try
        {
            // Konto, Rollen, Touren und Passwort werden zusammen gespeichert oder gar nicht: Lehnt eine Regel oder der
            // Identity-Speicher einen Schritt ab, endet die Transaktion ohne Commit und nimmt die Schritte davor zurück.
            await using var transaction = await _context.Database.BeginTransactionAsync(HttpContext.RequestAborted);

            var user = await _userManager.FindByIdAsync(key);
            if (user == null)
            {
                return NotFound();
            }

            // Der Anmeldename folgt der E-Mail, wie beim Anlegen. Eine unveränderte Kennung bleibt, wie sie gespeichert ist.
            // Das eingebaute Konto behält seinen Anmeldenamen „SuperUser“: Daran hängt, dass es nie ein Fachrecht hat.
            var email = data.Email?.Trim();
            var emailChanges = !string.IsNullOrEmpty(email) && !string.Equals(email, user.Email, StringComparison.Ordinal);
            var userName = emailChanges && user.UserName != Rights.SuperUser ? email! : user.UserName ?? string.Empty;
            var passwordChanges = !string.IsNullOrEmpty(data.Password);
            if ((passwordChanges || emailChanges) && await _context.UserLogins.AnyAsync(l => l.UserId == key && l.LoginProvider == MicrosoftLogin.Scheme))
                return Refuse("Bei Microsoft-Konten werden Anmeldedaten im Verzeichnis verwaltet.");
            var roleIds = data.Roles is null ? null : await RoleIdsAsync(data.Roles);
            var tours = data.CollectionTours?.Where(t => !string.IsNullOrEmpty(t)).Distinct(StringComparer.Ordinal).ToList();

            if (actor.Active)
            {
                var before = await RightsWorld.LoadAsync(_context, _application, HttpContext.RequestAborted, HttpContext.RequestServices.GetService<IConfiguration>());
                if (!before.IsAdmin(actor)) return Refuse(Rights.Missing(Rights.Admin));
                if (user.Id == actor.UserId) return Refuse(Rights.OwnAccount);
                if (emailChanges || passwordChanges)
                {
                    if (before.Effective(user.Id).ContainsKey(Rights.Admin)) return Refuse(Rights.AdminAccountSecret);
                    if (!before.ActorCovers(actor, user.Id)) return Refuse(Rights.ForeignAccountCover);
                }

                // Die Prüfung sieht das Konto so, wie es gespeichert würde, mit dem neuen Anmeldenamen.
                var after = before.Clone();
                if (after.Accounts.TryGetValue(user.Id, out var account))
                    after.Accounts[user.Id] = account with { UserName = userName, Usable = account.Usable && userName != Rights.SuperUser };
                if (roleIds is not null) after.UserRoles[user.Id] = roleIds.ToHashSet(StringComparer.Ordinal);
                if (tours is not null) after.UserTours[user.Id] = tours.ToHashSet(StringComparer.Ordinal);
                if (before.Check(after, actor) is { } refusal) return Refuse(refusal);
            }

            var result = IdentityResult.Success;

            if (emailChanges)
            {
                user.Email = email;
                user.UserName = userName;
                result = await _userManager.UpdateAsync(user);
            }

            if (result.Succeeded && data.Roles != null)
            {
                result = await _userManager.RemoveFromRolesAsync(user, await _userManager.GetRolesAsync(user));

                if (result.Succeeded)
                {
                    result = await _userManager.AddToRolesAsync(user, RoleNames(data.Roles));
                }
            }

            if (result.Succeeded && passwordChanges)
            {
                result = await _userManager.RemovePasswordAsync(user);

                if (result.Succeeded)
                {
                    result = await _userManager.AddPasswordAsync(user, data.Password!);
                }
            }

            if (result.Succeeded && tours is not null)
            {
                await SetToursAsync(user.Id, tours);
            }

            if (!result.Succeeded)
            {
                return IdentityError(result);
            }

            await transaction.CommitAsync(HttpContext.RequestAborted);

            return new NoContentResult();
        }
        finally
        {
            AccountAdministration.Gate.Release();
        }
    }

    [HttpPost]
    public async Task<IActionResult> Post([FromBody] ApplicationUser user)
    {
        if (user == null)
        {
            return BadRequest();
        }

        var actor = await _access.ForAsync(User, HttpContext.RequestAborted);
        if (!actor.Has(Rights.Admin)) return Refuse(Rights.Missing(Rights.Admin));

        if (HttpContext.RequestServices.GetService<IConfiguration>() is { } config && MicrosoftLogin.Only(config))
            return Refuse("Neue Gäste bitte über die Microsoft-Einladung anlegen.");
        var password = user.Password;

        if (string.IsNullOrEmpty(password))
        {
            return BadRequest(new { error = new { message = AccountTexts.PasswordRequired } });
        }

        user.Email = user.Email?.Trim();
        user.UserName = user.Email;
        user.EmailConfirmed = true;
        var roles = user.Roles;
        var tours = user.CollectionTours?.Where(t => !string.IsNullOrEmpty(t)).Distinct(StringComparer.Ordinal).ToList();
        user.Roles = null!;
        user.CollectionTours = null;

        await AccountAdministration.Gate.WaitAsync(HttpContext.RequestAborted);
        try
        {
            // Konto, Rollen und Touren entstehen zusammen oder gar nicht.
            await using var transaction = await _context.Database.BeginTransactionAsync(HttpContext.RequestAborted);

            if (actor.Active)
            {
                var before = await RightsWorld.LoadAsync(_context, _application, HttpContext.RequestAborted, HttpContext.RequestServices.GetService<IConfiguration>());
                if (!before.IsAdmin(actor)) return Refuse(Rights.Missing(Rights.Admin));
                var after = before.Clone();
                const string newAccount = "(neues Konto)";
                after.Accounts[newAccount] = new RightsWorld.AccountInfo(newAccount, user.UserName ?? string.Empty, true);
                after.UserRoles[newAccount] = (roles is null ? [] : await RoleIdsAsync(roles)).ToHashSet(StringComparer.Ordinal);
                after.UserTours[newAccount] = (tours ?? []).ToHashSet(StringComparer.Ordinal);
                if (before.Check(after, actor) is { } refusal) return Refuse(refusal);
            }

            IdentityResult result = await _userManager.CreateAsync(user, password);

            if (result.Succeeded && roles != null)
            {
                result = await _userManager.AddToRolesAsync(user, RoleNames(roles));
            }

            if (result.Succeeded && tours is { Count: > 0 })
            {
                await SetToursAsync(user.Id, tours);
            }

            user.Roles = roles!;
            user.CollectionTours = tours;

            if (result.Succeeded)
            {
                await transaction.CommitAsync(HttpContext.RequestAborted);

                Response.Headers.Location = $"{Request.PathBase}/odata/Identity/ApplicationUsers('{Uri.EscapeDataString(user.Id.Replace("'", "''"))}')";
                return new JsonResult(new { user.Id, user.UserName, user.Email, user.EmailConfirmed }, Output) { StatusCode = StatusCodes.Status201Created };
            }
            else
            {
                return IdentityError(result);
            }
        }
        finally
        {
            AccountAdministration.Gate.Release();
        }
    }

    /// <summary>Die Id aus der Adresse, in der Schreibweise mit Klammern wie mit Schrägstrich.</summary>
    private string KeyOf(string? key) => key ?? RouteData.Values["Id"] as string ?? RouteData.Values["key"] as string ?? string.Empty;

    private async Task<List<string>> RoleIdsAsync(IEnumerable<ApplicationRole> roles)
    {
        var names = RoleNames(roles).Select(AccessService.Normalize).ToList();
        return await _context.Roles.AsNoTracking().Where(r => names.Contains(r.NormalizedName!)).Select(r => r.Id).ToListAsync(HttpContext.RequestAborted);
    }

    /// <summary>Ersetzt die Tourzuordnungen eines Kontos; nur vorhandene Sammeltouren werden gespeichert.</summary>
    private async Task SetToursAsync(string userId, IReadOnlyCollection<string> tours)
    {
        var existing = await _application.CollectionTours.AsNoTracking().Where(t => tours.Contains(t.Id)).Select(t => t.Id).ToListAsync(HttpContext.RequestAborted);
        var old = await _context.UserClaims.Where(c => c.UserId == userId && c.ClaimType == Rights.TourClaimType).ToListAsync(HttpContext.RequestAborted);
        _context.UserClaims.RemoveRange(old);
        foreach (var tour in existing) _context.UserClaims.Add(new IdentityUserClaim<string> { UserId = userId, ClaimType = Rights.TourClaimType, ClaimValue = tour });
        await _context.SaveChangesAsync(HttpContext.RequestAborted);
    }

    /// <summary>
    /// Liest $expand und $select. Erlaubt sind nur die Rollen als Erweiterung und die festgelegten Felder; jede andere
    /// Abfrageoption, Erweiterung oder jedes andere Feld ergibt <c>null</c> und damit 400.
    /// </summary>
    private (bool ExpandRoles, HashSet<string>? Select)? ReadQuery(string[] allowed, bool list = false)
    {
        var expand = false;
        HashSet<string>? select = null;
        foreach (var (name, values) in Request.Query)
        {
            if (!name.StartsWith('$') || (list && IdentityListQuery<ApplicationUser>.IsListOption(name))) continue;
            var parts = string.Join(",", values.ToArray()).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            switch (name)
            {
                case "$expand":
                    if (parts.Any(part => part != "Roles" || !allowed.Contains("Roles"))) return null;
                    expand = true;
                    break;
                case "$select":
                    if (parts.Any(part => !allowed.Contains(part, StringComparer.Ordinal))) return null;
                    select = parts.ToHashSet(StringComparer.Ordinal);
                    break;
                default:
                    return null;
            }
        }

        return (expand, select);
    }

    private static Dictionary<string, object?> Project(ApplicationUser user, RightsWorld world, bool admin, (bool ExpandRoles, HashSet<string>? Select) query)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        void Add(string name, object? value)
        {
            if (query.Select is null || query.Select.Contains(name)) fields[name] = value;
        }

        Add("Id", user.Id);
        Add("UserName", user.UserName);
        Add("Email", user.Email);
        Add("EmailConfirmed", user.EmailConfirmed);
        if (admin)
        {
            Add("LockoutEnd", user.LockoutEnd);
            Add("CollectionTours", (world.UserTours.GetValueOrDefault(user.Id) ?? []).Where(world.TourNames.ContainsKey).Order(StringComparer.Ordinal).ToList());
        }

        if (query.ExpandRoles)
        {
            fields["Roles"] = (world.UserRoles.GetValueOrDefault(user.Id) ?? []).Where(world.RoleNames.ContainsKey)
                .Select(id => new { Id = id, Name = world.RoleNames[id] }).OrderBy(r => r.Name, StringComparer.Ordinal).ToList();
        }

        return fields;
    }

    private static List<string> RoleNames(IEnumerable<ApplicationRole> roles) =>
        roles.Select(role => role.Name).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static ObjectResult Refuse(string message, int status = StatusCodes.Status403Forbidden) =>
        new(new { error = new { message } }) { StatusCode = status };

    private IActionResult IdentityError(IdentityResult result)
    {
        // Deutsche Meldung für das Formular statt des englischen Identity-Texts.
        var message = AccountTexts.ForRejection(result);

        return BadRequest(new { error = new { message } });
    }
}

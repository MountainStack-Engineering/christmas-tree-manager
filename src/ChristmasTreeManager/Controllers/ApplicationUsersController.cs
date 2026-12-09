using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Infrastructure.Identity;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Results;
using Microsoft.AspNetCore.OData.Routing.Controllers;

namespace ChristmasTreeManager.Controllers;

[Authorize]
[Route("odata/Identity/ApplicationUsers")]
public partial class ApplicationUsersController : ODataController
{
    private readonly IdentityDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;

    public ApplicationUsersController(IdentityDbContext context, UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    partial void OnUsersRead(ref IQueryable<ApplicationUser> users);

    [EnableQuery]
    [HttpGet]
    public IEnumerable<ApplicationUser> Get()
    {
        var users = _userManager.Users;
        OnUsersRead(ref users);

        return users;
    }

    [EnableQuery]
    [HttpGet("{Id}")]
    public SingleResult<ApplicationUser> GetApplicationUser(string key)
    {
        var user = _context.Users.Where(i => i.Id == key);

        return SingleResult.Create(user);
    }

    partial void OnUserDeleted(ApplicationUser user);

    [HttpDelete("{Id}")]
    public async Task<IActionResult> Delete(string key)
    {
        var user = await _userManager.FindByIdAsync(key);

        if (user == null)
        {
            return NotFound();
        }

        OnUserDeleted(user);

        var result = await _userManager.DeleteAsync(user);

        if (!result.Succeeded)
        {
            return IdentityError(result);
        }

        return new NoContentResult();
    }

    partial void OnUserUpdated(ApplicationUser user);

    [HttpPatch("{Id}")]
    public async Task<IActionResult> Patch(string key, [FromBody] ApplicationUser data)
    {
        if (data == null)
        {
            return BadRequest();
        }

        // Konto, Rollen und Passwort werden zusammen gespeichert oder gar nicht: Lehnt der Identity-Speicher
        // einen Schritt ab, endet die Transaktion ohne Commit und nimmt die Schritte davor zurück.
        await using var transaction = await _context.Database.BeginTransactionAsync(HttpContext.RequestAborted);

        var user = await _userManager.FindByIdAsync(key);

        if (user == null)
        {
            return NotFound();
        }

        OnUserUpdated(data);

        var result = IdentityResult.Success;

        // Der Anmeldename folgt der E-Mail, wie beim Anlegen. Eine unveränderte Kennung bleibt, wie sie gespeichert ist.
        var email = data.Email?.Trim();

        if (!string.IsNullOrEmpty(email) && !string.Equals(email, user.Email, StringComparison.Ordinal))
        {
            user.Email = email;
            user.UserName = email;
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

        if (result.Succeeded && !string.IsNullOrEmpty(data.Password))
        {
            result = await _userManager.RemovePasswordAsync(user);

            if (result.Succeeded)
            {
                result = await _userManager.AddPasswordAsync(user, data.Password);
            }
        }

        if (!result.Succeeded)
        {
            return IdentityError(result);
        }

        await transaction.CommitAsync(HttpContext.RequestAborted);

        return new NoContentResult();
    }

    partial void OnUserCreated(ApplicationUser user);

    [HttpPost]
    public async Task<IActionResult> Post([FromBody] ApplicationUser user)
    {
        if (user == null)
        {
            return BadRequest();
        }

        var password = user.Password;

        if (string.IsNullOrEmpty(password))
        {
            return BadRequest(new { error = new { message = AccountTexts.PasswordRequired } });
        }

        user.Email = user.Email?.Trim();
        user.UserName = user.Email;
        user.EmailConfirmed = true;
        var roles = user.Roles;
        user.Roles = null;

        // Konto und Rollen entstehen zusammen oder gar nicht.
        await using var transaction = await _context.Database.BeginTransactionAsync(HttpContext.RequestAborted);

        IdentityResult result = await _userManager.CreateAsync(user, password);

        if (result.Succeeded && roles != null)
        {
            result = await _userManager.AddToRolesAsync(user, RoleNames(roles));
        }

        user.Roles = roles;

        if (result.Succeeded)
        {
            await transaction.CommitAsync(HttpContext.RequestAborted);

            OnUserCreated(user);

            return Created($"odata/Identity/Users('{user.Id}')", user);
        }
        else
        {
            return IdentityError(result);
        }
    }

    private static List<string> RoleNames(IEnumerable<ApplicationRole> roles) =>
        roles.Select(role => role.Name).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private IActionResult IdentityError(IdentityResult result)
    {
        // Deutsche Meldung für das Formular statt des englischen Identity-Texts.
        var message = AccountTexts.ForRejection(result);

        return BadRequest(new { error = new { message } });
    }
}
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

/// <summary>Rollen über die Identity-Adressen: nur mit Verwaltungsrecht, je Rolle nur Id und Name.</summary>
[Authorize]
[Route("odata/Identity/ApplicationRoles")]
public partial class ApplicationRolesController : ODataController
{
    private static readonly string[] Fields = ["Id", "Name"];
    private static readonly JsonSerializerOptions Output = new() { PropertyNamingPolicy = null };

    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly IdentityDbContext _context;
    private readonly ApplicationDbContext _application;
    private readonly AccessService _access;

    public ApplicationRolesController(RoleManager<ApplicationRole> roleManager, IdentityDbContext context, ApplicationDbContext application, AccessService access)
    {
        _roleManager = roleManager;
        _context = context;
        _application = application;
        _access = access;
    }

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var actor = await _access.ForAsync(User, HttpContext.RequestAborted);
        if (!actor.Has(Rights.Admin)) return Refuse(Rights.Missing(Rights.Admin));

        HashSet<string>? select = null;
        foreach (var (name, values) in Request.Query)
        {
            if (!name.StartsWith('$')) continue;
            var parts = string.Join(",", values.ToArray()).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (name != "$select" || parts.Any(part => !Fields.Contains(part, StringComparer.Ordinal))) return Refuse(Rights.FieldNotAllowed, StatusCodes.Status400BadRequest);
            select = parts.ToHashSet(StringComparer.Ordinal);
        }

        var roles = await _roleManager.Roles.AsNoTracking().Select(r => new { r.Id, r.Name }).ToListAsync(HttpContext.RequestAborted);
        var value = roles.Select(role =>
        {
            var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (select is null || select.Contains("Id")) fields["Id"] = role.Id;
            if (select is null || select.Contains("Name")) fields["Name"] = role.Name;
            return fields;
        }).ToList();
        return new JsonResult(new { value }, Output);
    }

    [HttpPost]
    public async Task<IActionResult> Post([FromBody] ApplicationRole role)
    {
        if (role == null)
        {
            return BadRequest();
        }

        var actor = await _access.ForAsync(User, HttpContext.RequestAborted);
        if (!actor.Has(Rights.Admin)) return Refuse(Rights.Missing(Rights.Admin));

        // Eine neue Rolle hat kein Recht und keine Konten.
        var created = new ApplicationRole { Name = role.Name?.Trim() };

        // Wie jede Verwaltungsänderung: Prüfung am Stand in der Transaktion und Speichern unter der gemeinsamen Sperre.
        await AccountAdministration.Gate.WaitAsync(HttpContext.RequestAborted);
        try
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(HttpContext.RequestAborted);
            if (actor.Active)
            {
                var before = await RightsWorld.LoadAsync(_context, _application, HttpContext.RequestAborted);
                if (!before.IsAdmin(actor)) return Refuse(Rights.Missing(Rights.Admin));
                var after = before.Clone();
                const string newRole = "(neue Rolle)";
                after.RoleNames[newRole] = created.Name ?? string.Empty;
                after.RoleGrants[newRole] = new(StringComparer.Ordinal);
                if (before.Check(after, actor) is { } refusal) return Refuse(refusal);
            }

            var result = await _roleManager.CreateAsync(created);

            if (!result.Succeeded)
            {
                // Deutsche Meldung für das Formular statt des englischen Identity-Texts, etwa bei einem doppelten Namen.
                var message = AccountTexts.ForRejection(result);

                return BadRequest(new { error = new { message } });
            }

            await transaction.CommitAsync(HttpContext.RequestAborted);
            return new JsonResult(new { created.Id, created.Name }, Output) { StatusCode = StatusCodes.Status201Created };
        }
        finally
        {
            AccountAdministration.Gate.Release();
        }
    }

    [HttpDelete("{Id}")]
    public async Task<IActionResult> Delete(string key)
    {
        key ??= RouteData.Values["Id"] as string ?? RouteData.Values["key"] as string ?? string.Empty;
        var actor = await _access.ForAsync(User, HttpContext.RequestAborted);
        if (!actor.Has(Rights.Admin)) return Refuse(Rights.Missing(Rights.Admin));

        await AccountAdministration.Gate.WaitAsync(HttpContext.RequestAborted);
        try
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(HttpContext.RequestAborted);
            var role = await _roleManager.FindByIdAsync(key);

            if (role == null)
            {
                return NotFound();
            }

            if (actor.Active)
            {
                var before = await RightsWorld.LoadAsync(_context, _application, HttpContext.RequestAborted);
                if (!before.IsAdmin(actor)) return Refuse(Rights.Missing(Rights.Admin));
                var after = before.Clone();
                after.RoleNames.Remove(role.Id);
                after.RoleGrants.Remove(role.Id);
                foreach (var roles in after.UserRoles.Values) roles.Remove(role.Id);
                if (!after.AdminLeft()) return Refuse(Rights.LastAdmin);
            }

            var result = await _roleManager.DeleteAsync(role);

            if (!result.Succeeded)
            {
                var message = string.Join(", ", result.Errors.Select(error => error.Description));

                return BadRequest(new { error = new { message } });
            }

            await transaction.CommitAsync(HttpContext.RequestAborted);
            return new NoContentResult();
        }
        finally
        {
            AccountAdministration.Gate.Release();
        }
    }

    private static ObjectResult Refuse(string message, int status = StatusCodes.Status403Forbidden) =>
        new(new { error = new { message } }) { StatusCode = status };
}

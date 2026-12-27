using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Controllers;

[Authorize]
public sealed class TaskAttachmentsController(ApplicationDbContext db, AccessService access, IConfiguration config) : ControllerBase
{
    [HttpGet("/export/aufgaben/{taskId:guid}/anhang/{id:guid}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Download(Guid taskId, Guid id, CancellationToken ct)
    {
        var actor = await access.ForAsync(User, ct);
        if (!actor.Authenticated || (!actor.Developer && string.IsNullOrEmpty(actor.UserId))) return Unauthorized();
        var year = ExportNames.Year(config);
        var file = await db.TaskAttachments.AsNoTracking().SingleOrDefaultAsync(f =>
            f.Id == id && f.TaskId == taskId && db.CampaignTasks.Any(t => t.Id == f.TaskId && t.Year == year), ct);
        if (file == null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(file.Content, "application/octet-stream", file.Name);
    }
}

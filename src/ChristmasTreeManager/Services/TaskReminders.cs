using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

internal sealed class TaskReminders(IServiceScopeFactory scopes, TaskMailbox mail, IConfiguration config,
    ILogger<TaskReminders> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!mail.Connected || mail.Reconnect) continue;
            try { await Run(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Aufgabenerinnerungen konnten nicht abgerufen werden ({Type}).", ex.GetType().Name);
            }
        }
    }

    internal static void Record(CampaignTask item, MailResult result, DateTime now)
    {
        if (result == MailResult.Accepted)
        {
            // A late assignment notification covers a reminder that is already due.
            var reminder = item.LeadMinutes is int lead ? item.DueUtc.AddMinutes(-lead) : (DateTime?)null;
            item.NotifyUtc = item.AssignmentPending && reminder > now ? reminder : null;
            item.AssignmentPending = false;
            item.RetryUtc = null;
            item.Attempts = 0;
            item.MailFailed = false;
        }
        else if (result == MailResult.Disconnected) item.RetryUtc = null;
        else if (result == MailResult.Retry && ++item.Attempts < 5)
            item.RetryUtc = now.AddMinutes(1 << item.Attempts);
        else item.MailFailed = true;
    }

    private async Task Run(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var year = ExportNames.Year(config);
        var now = DateTime.UtcNow;
        var due = db.CampaignTasks.Where(t => t.Year == year && t.CompletedUtc == null &&
            t.AssigneeId != null && !t.MailFailed && t.NotifyUtc <= now && (t.RetryUtc == null || t.RetryUtc <= now)
            && !db.SeasonReports.Any(s => s.Year == t.Year));
        var ids = await due.OrderBy(t => t.NotifyUtc).Select(t => t.Id).Take(20).ToListAsync(ct);
        foreach (var id in ids)
        {
            if (year != ExportNames.Year(config)) break;
            var task = await due.SingleOrDefaultAsync(t => t.Id == id, ct);
            if (task == null) continue;
            Dictionary<string, string> people = TaskRecipient.IsDirect(task.AssigneeId) ? [] : await CampaignBoard.People(users, config);
            var address = TaskRecipient.Address(task.AssigneeId, people);
            var lease = DateTime.UtcNow.AddMinutes(5);
            if (await due.Where(t => t.Id == id && t.Revision == task.Revision)
                .ExecuteUpdateAsync(set => set.SetProperty(t => t.RetryUtc, lease), ct) != 1) continue;
            db.Entry(task).Property(t => t.RetryUtc).OriginalValue = lease;
            MailResult result;
            try
            {
                result = address != null
                    ? await mail.Send(users, task, address, ct) : MailResult.Failed;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("Versand der Aufgabenerinnerung fehlgeschlagen ({Type}).", ex.GetType().Name);
                result = MailResult.Retry;
            }
            Record(task, result, DateTime.UtcNow);
            db.Entry(task).Property(t => t.RetryUtc).IsModified = true;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); }
            if (result is MailResult.Disconnected or MailResult.Retry) break;
        }
    }
}

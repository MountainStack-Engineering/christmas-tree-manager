using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

internal sealed record TaskList(int Year, string? UserId, List<CampaignTask> Items,
    Dictionary<string, string> People, bool Closed)
{
    internal ILookup<Guid, TaskFileInfo> Files { get; init; } = Enumerable.Empty<TaskFileInfo>().ToLookup(f => Guid.Empty);
    internal string Responsible(CampaignTask item) => item.AssigneeId == null
        ? item.Owner : TaskRecipient.Address(item.AssigneeId, People) ?? "Konto nicht verfügbar";
}

internal sealed class CampaignBoard(IServiceScopeFactory scopes, AccessService access, IConfiguration config)
{
    internal static DateTime Local(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), PayPalApi.Berlin);
    internal static DateTime Utc(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (PayPalApi.Berlin.IsInvalidTime(local) || PayPalApi.Berlin.IsAmbiguousTime(local))
            throw new SeasonException("Diese Uhrzeit ist wegen der Zeitumstellung nicht eindeutig.");
        return TimeZoneInfo.ConvertTimeToUtc(local, PayPalApi.Berlin);
    }

    internal static bool Alert(CampaignTask t, DateTime now) =>
        t.CompletedUtc == null && (t.DueUtc <= now || t.LeadMinutes is int lead && t.DueUtc.AddMinutes(-lead) <= now);

    internal static async Task<Dictionary<string, string>> People(IdentityDbContext db, IConfiguration config)
    {
        var query = db.Users.AsNoTracking().Where(u => u.EmailConfirmed && u.Email != null);
        if (MicrosoftLogin.Only(config))
        {
            var prefix = Guid.Parse(config["Entra:TenantId"]!).ToString("D") + ":";
            query = query.Where(u => db.UserLogins.Any(l => l.UserId == u.Id &&
                l.LoginProvider == MicrosoftLogin.Scheme && l.ProviderKey.StartsWith(prefix)));
        }
        var users = await query.OrderBy(u => u.UserName).ToListAsync();
        return users.Where(u => MicrosoftLogin.Usable(u) && System.Net.Mail.MailAddress.TryCreate(u.Email, out var mail)
            && mail.Address == u.Email).ToDictionary(u => u.Id, u => u.Email!);
    }

    private async Task<Access> User()
    {
        var actor = await access.CurrentAsync();
        if (!actor.Authenticated || (!actor.Developer && string.IsNullOrEmpty(actor.UserId)))
            throw new AccessDeniedException("Bitte erneut anmelden.");
        return actor;
    }

    internal async Task<TaskList> Load(bool includePeople = true)
    {
        var actor = await User();
        var year = ExportNames.Year(config);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rows = await db.CampaignTasks.AsNoTracking().Where(t => t.Year == year)
            .OrderBy(t => t.Position).ThenBy(t => t.Id).ToListAsync();
        var closed = await db.SeasonReports.AnyAsync(r => r.Year == year);
        var needPeople = includePeople || rows.Any(t => t.AssigneeId != null && !TaskRecipient.IsDirect(t.AssigneeId));
        var list = new TaskList(year, actor.UserId, rows,
            needPeople ? await People(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), config) : [], closed);
        if (!includePeople) return list;
        var files = await (from f in db.TaskAttachments
                           join t in db.CampaignTasks on f.TaskId equals t.Id
                           where t.Year == year
                           orderby f.Name, f.Id
                           select new { f.TaskId, Info = new TaskFileInfo(f.Id, f.Name, f.Size) }).ToListAsync();
        return list with { Files = files.ToLookup(f => f.TaskId, f => f.Info) };
    }

    private static void Schedule(CampaignTask t, bool assignment)
    {
        t.RetryUtc = null;
        t.Attempts = 0;
        t.MailFailed = false;
        t.AssignmentPending = assignment && t.AssigneeId != null && t.CompletedUtc == null;
        t.NotifyUtc = t.AssignmentPending ? DateTime.UtcNow :
            t.AssigneeId != null && t.CompletedUtc == null && t.LeadMinutes is int minutes
                ? t.DueUtc.AddMinutes(-minutes) : null;
    }

    // A null input leaves the stored assignment untouched, including legacy names and account links.
    internal Task Save(CampaignTask draft, string? responsible, TaskFiles? files = null) => Write(draft, async (db, identity, actor, row) =>
    {
        if (draft.Title.Trim().Length is < 1 or > 160 || draft.Notes.Length > 4000)
            throw new SeasonException("Bitte einen Titel und kürzere Angaben verwenden.");
        if (ActionSeason.Year(Local(draft.DueUtc)) != draft.Year ||
            draft.LeadMinutes is not (null or 0 or 15 or 30 or 60 or 120 or 1440 or 2880 or 10080))
            throw new SeasonException("Bitte Termin in dieser Saison und einen gültigen Vorlauf wählen.");
        var person = row?.AssigneeId;
        var owner = row?.Owner ?? "";
        if (responsible != null)
        {
            var input = responsible.Trim();
            if (input.Contains('@'))
            {
                person = TaskRecipient.Bind(input, await People(identity, config));
                owner = "";
            }
            else
            {
                if (input.Length > 120) throw new SeasonException("Der Name darf höchstens 120 Zeichen lang sein.");
                owner = input;
                person = null;
            }
        }
        if (row == null)
        {
            var last = await db.CampaignTasks.Where(t => t.Year == draft.Year).MaxAsync(t => (int?)t.Position);
            row = new() { Id = Guid.NewGuid(), Year = draft.Year, Position = (last ?? 0) + 1 };
            db.CampaignTasks.Add(row);
        }
        bool assigned = !string.Equals(row.AssigneeId, person, StringComparison.OrdinalIgnoreCase);
        bool changed = assigned || row.DueUtc != draft.DueUtc || row.LeadMinutes != draft.LeadMinutes;
        row.Title = draft.Title.Trim();
        row.Notes = draft.Notes.Trim();
        row.Owner = owner;
        row.AssigneeId = person;
        row.DueUtc = DateTime.SpecifyKind(draft.DueUtc, DateTimeKind.Utc);
        row.LeadMinutes = draft.LeadMinutes;
        if (files != null) await files.Apply(db, row.Id);
        if (changed || (row.MailFailed && (files == null || files.Added.Count + files.Removed.Count == 0)))
            Schedule(row, assigned || row.AssignmentPending);
        row.Revision = Guid.NewGuid();
    }, create: draft.Id == Guid.Empty);

    internal Task Toggle(CampaignTask task) => Write(task, (db, identity, actor, row) =>
    {
        var t = row!;
        t.CompletedUtc = t.CompletedUtc == null ? DateTime.UtcNow : null;
        t.CompletedBy = t.CompletedUtc != null ? actor.UserName : null;
        Schedule(t, false);
        t.Revision = Guid.NewGuid();
        return Task.CompletedTask;
    });

    internal Task Delete(CampaignTask task) => Write(task, (db, identity, actor, row) =>
    {
        db.CampaignTasks.Remove(row!);
        return Task.CompletedTask;
    });

    internal Task Move(CampaignTask task, CampaignTask target) => Write(task, async (db, identity, actor, row) =>
    {
        var items = await db.CampaignTasks.Where(t => t.Year == task.Year).OrderBy(t => t.Position).ThenBy(t => t.Id).ToListAsync();
        int at = items.FindIndex(t => t.Id == target.Id && t.Revision == target.Revision);
        if (at < 0) throw Conflict();
        items.Remove(row!);
        items.Insert(at, row!);
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Position == i + 1) continue;
            items[i].Position = i + 1;
            items[i].Revision = Guid.NewGuid();
        }
    });

    private static SeasonException Conflict() => new("Die Aufgabe wurde inzwischen geändert. Bitte neu laden.");

    private async Task Write(CampaignTask task,
        Func<ApplicationDbContext, IdentityDbContext, Access, CampaignTask?, Task> work, bool create = false)
    {
        var actor = await User();
        if (task.Year != ExportNames.Year(config)) throw Conflict();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        await ActionSeason.RequireOpen(db, [task.Year]);
        var row = create ? null : await db.CampaignTasks.SingleOrDefaultAsync(t => t.Id == task.Id && t.Year == task.Year);
        if (!create && (row == null || row.Revision != task.Revision)) throw Conflict();
        await work(db, scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), actor, row);
        try
        {
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateConcurrencyException) { throw Conflict(); }
    }
}

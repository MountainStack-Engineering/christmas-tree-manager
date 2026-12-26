using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

internal static class SeasonPlanning
{
    internal static async Task RestoreAsync(ApplicationDbContext db, IConfiguration config)
    {
        var latest = await db.SeasonPlans.AsNoTracking().OrderByDescending(p => p.Year).FirstOrDefaultAsync();
        if (latest != null && latest.Year >= ExportNames.Year(config)) Activate(config, latest);
    }

    private static void Activate(IConfiguration config, SeasonPlan plan)
    {
        config["PayPal:Marker"] = plan.Marker;
        config["PayPal:AutoFrom"] = plan.ImportFrom.ToString("yyyy-MM-dd");
        config["Aktion:Abholtag"] = plan.Pickup.ToString("yyyy-MM-dd");
    }

    internal static async Task StartAsync(IServiceScopeFactory scopes, AccessService access, IConfiguration config,
        int previous, DateOnly pickup, DateOnly start, string marker, string confirmation)
    {
        var current = await access.CurrentAsync();
        if (!current.MayCloseSeason || !current.MayImportPayPal)
            throw new AccessDeniedException("Für den Saisonwechsel fehlen Orga- oder PayPal-Rechte.");
        var year = previous + 1;
        if (previous != ExportNames.Year(config) || confirmation != $"START {year}" || pickup.Year != year
            || pickup.Month > 6 || pickup <= PayPalImporter.Today || start > pickup
            || start < new DateOnly(previous,7,1) || marker.Trim().Length is < 4 or > 160)
            throw new SeasonException("Bitte Abholtag, Importbeginn, Artikel und Bestätigung prüfen.");
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync();
        if (!await db.SeasonReports.AnyAsync(r => r.Year == previous) ||
            await db.SeasonReports.AnyAsync(r => r.Year >= year) || await db.SeasonPlans.AnyAsync(s => s.Year >= year))
            throw new SeasonException("Zuerst die aktuelle Aktion abschließen oder den Stand neu laden.");
        var plan = new SeasonPlan { Year = year, Pickup = pickup, ImportFrom = start, Marker = marker.Trim() };
        db.SeasonPlans.Add(plan);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Activate(config, plan);
        scope.ServiceProvider.GetService<PayPalAutoSync>()?.Refresh();
        scope.ServiceProvider.GetService<RunUpdates>()?.Publish();
    }
}

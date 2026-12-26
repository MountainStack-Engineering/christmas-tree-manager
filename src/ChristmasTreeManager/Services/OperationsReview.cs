using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

internal sealed record ReviewLine(string Id, string Subject, string Summary, string? Actor = null, DateTime? At = null);
internal sealed record ReviewPage(int Count, List<ReviewLine> Items);

internal sealed class OperationsReview(IServiceScopeFactory scopes, AccessService access, IConfiguration configuration)
{
    internal const int Size = 12;
    internal async Task<ReviewPage> Read(bool history, int page)
    {
        var user = await access.CurrentAsync();
        if (!user.MayViewSeasons || history && !user.Has(Rights.Admin))
            throw new AccessDeniedException("Keine Berechtigung für diese Ansicht.");
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rows = db.Active(configuration).AsNoTracking();
        var year = ExportNames.Year(configuration);
        if (history)
        {
            var events = db.PickupChanges.AsNoTracking().Where(e => e.Year == year);
            var result = await (from e in events
                join r in rows on e.PickupId equals r.Id into linked
                from pickup in linked.DefaultIfEmpty()
                orderby e.AtUtc descending, e.Id descending
                select new ReviewLine(pickup == null ? "" : pickup.Id, pickup == null ? "Gelöschte Anmeldung" : pickup.Customer,
                    e.Action, e.Actor, e.AtUtc)).Skip(page * Size).Take(Size).ToListAsync();
            return new(await events.CountAsync(), result);
        }

        const long price = (long)(PickupOverview.PricePerTree * 100);
        var duplicateKeys = rows.GroupBy(r => new { r.StreetId, r.Housenumber, Suffix = r.HousenumberPostfix.Trim().ToUpper() })
            .Where(g => g.Count() > 1).Select(g => g.Key);
        var issues = from row in rows
            let duplicate = duplicateKeys.Any(k => k.StreetId == row.StreetId && k.Housenumber == row.Housenumber
                && k.Suffix == row.HousenumberPostfix.Trim().ToUpper())
            let missing = (row.Assignment != null ? row.Assignment.TourId : row.Street.CollectionTourId) == null
            let low = row.DonationCents < price * (long)row.TreeCount
            let high = row.DonationCents - price * (long)row.TreeCount >= 10000
            where duplicate || missing || low || high || row.TreeCount == 0
            orderby row.Street.Name, row.Housenumber, row.Id
            select new { row.Id, row.Customer, row.Street.Name, row.Housenumber, row.HousenumberPostfix,
                row.TreeCount, duplicate, missing, low, high };
        var hits = await issues.Skip(page * Size).Take(Size).ToListAsync();
        return new(await issues.CountAsync(), hits.Select(r => new ReviewLine(r.Id,
            $"{r.Customer} · {r.Name} {r.Housenumber}{r.HousenumberPostfix}",
            string.Join(" · ", new[] { r.duplicate ? "Adresse mehrfach" : null, r.missing ? "Ohne Sammeltour" : null,
                r.low ? "Unter Grundbetrag" : null, r.high ? "Ab 100 € Zusatzbetrag" : null,
                r.TreeCount == 0 ? "Keine Bäume" : null }.OfType<string>()))).ToList());
    }
}

using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using Radzen;

namespace ChristmasTreeManager.Services;

internal sealed class DashboardService(ApplicationDbContext context, AccessService access, IConfiguration? configuration) : DataService(context, access)
{
    /// <summary>Start liest Tageswerte und nur die fünf angezeigten Adressen. Mit dem Geldrecht
    /// allein verlassen ausschließlich Tageswerte für Bäume und Beträge die Datenbank.</summary>
    public async Task<PickupOverview> GetPickupOverview(CancellationToken cancellationToken = default, bool totalsOnly = false)
    {
        var current = await Require(Rights.PickupsRead, Rights.Money);
        if (totalsOnly && !current.MayViewSeasons)
            throw new AccessDeniedException("Für das Bild sind Leserechte für Abholungen und Geldbeträge erforderlich.");
        var read = current.Has(Rights.PickupsRead);
        var money = current.Has(Rights.Money);
        var year = ExportNames.Year(configuration);
        var start = ActionSeason.LocalStartUtc(year);
        var end = ActionSeason.LocalStartUtc(year + 1);
        var rows = _context.Active(configuration).AsNoTracking();
        // Überzahlungen je Anmeldung zählen einzeln. Eine Unterzahlung schmälert keine andere Spende.
        // Separate Zahlungen werden zuerst gruppiert, damit Bäume und Grundbetrag nur einmal zählen.
        var extras = _context.PayPalImports.AsNoTracking().Where(p => p.ExtraDonationCents != null &&
            (p.RegistrationId != null ? rows.Any(r => r.Id == p.RegistrationId) :
                (p.PaidAt ?? p.ImportedAt) >= start && (p.PaidAt ?? p.ImportedAt) < end));
        var unassigned = money ? await extras.Where(p => p.RegistrationId == null)
            .SumAsync(p => p.ExtraDonationCents!.Value, cancellationToken) / 100m : 0;
        const long price = (long)(PickupOverview.PricePerTree * 100);
        var gifts = extras.Where(p => p.RegistrationId != null)
            .GroupBy(p => p.OriginId ?? p.RegistrationId)
            .Select(g => new { Id = g.Key, Total = g.Sum(p => p.ExtraDonationCents!.Value) });
        var amounts = from b in RegistrationAccounting.Bookings(_context, rows)
            join gift in gifts on b.Id equals gift.Id into matches
            from gift in matches.DefaultIfEmpty()
            select new
            {
                b.Day, b.PointId, b.Point, b.Trees, b.RegistrationId,
                First = b.Id == b.RegistrationId ? 1 : 0,
                b.Cents, Tips = b.Cents > b.Trees * price ? b.Cents - b.Trees * price : 0,
                Extra = (long?)gift.Total ?? 0
            };
        var summaries = await amounts.GroupBy(i => i.Day.Date).OrderBy(g => g.Key)
            .Select(g => new { Day = g.Key, Trees = g.Sum(i => i.Trees), Count = read ? g.Sum(i => i.First) : (int?)null,
                Revenue = money ? g.Sum(i => i.Cents + i.Extra) : (long?)null,
                Tips = money ? g.Sum(i => i.Tips + i.Extra) : (long?)null })
            .ToListAsync(cancellationToken);
        var days = summaries.Select(d => new PickupDay(d.Day, d.Trees, d.Count, d.Revenue / 100m, d.Tips / 100m)).ToList();
        if (!read || totalsOnly) return new(days, [], [], read, money, unassigned);

        var groups = await amounts.GroupBy(i => new { i.PointId, i.Point })
            .OrderByDescending(g => g.Sum(i => i.Trees)).ThenBy(g => g.Key.Point)
            .Select(g => new { g.Key, Trees = g.Sum(i => i.Trees), Count = g.Select(i => i.RegistrationId).Distinct().Count(),
                Revenue = money ? g.Sum(i => i.Cents + i.Extra) : (long?)null,
                Tips = money ? g.Sum(i => i.Tips) : (long?)null,
                Extra = money ? g.Sum(i => i.Extra) : (long?)null })
            .ToListAsync(cancellationToken);
        var points = groups.Select(g => new PointTotal(g.Key.Point, g.Trees, g.Count,
            g.Revenue / 100m, g.Tips / 100m, g.Extra / 100m)).ToList();
        var recent = await rows.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .Take(5)
            .Select(item => new OverviewPickup(item.Id, item.Customer, item.RegistrationPoint.Name,
                item.Street.Name, item.Housenumber, item.HousenumberPostfix, item.TreeCount,
                item.Assignment != null ? item.Assignment.TourId : item.Street.CollectionTourId,
                item.Assignment != null ? item.Assignment.Tour.Name : item.Street.CollectionTour == null ? null : item.Street.CollectionTour.Name))
            .ToListAsync(cancellationToken);
        var recentIds = recent.Select(r => r.Id).ToArray();
        var sources = await _context.RegistrationParts.Where(p => recentIds.Contains(p.RegistrationId))
            .OrderBy(p => p.RegistrationDate).ThenBy(p => p.Id)
            .Select(p => new { p.RegistrationId, p.RegistrationPoint.Name }).ToListAsync(cancellationToken);
        var names = sources.ToLookup(p => p.RegistrationId, p => p.Name);
        return new(days, points, recent.Select(r => r with
        {
            RegistrationPointName = string.Join(" · ", names[r.Id].Prepend(r.RegistrationPointName).Distinct())
        }).ToList(), read, money, unassigned);
    }
}

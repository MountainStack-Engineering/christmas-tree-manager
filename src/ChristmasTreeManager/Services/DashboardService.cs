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
    public async Task<PickupOverview> GetPickupOverview(CancellationToken cancellationToken = default)
    {
        var current = await Require(Rights.PickupsRead, Rights.Money);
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
        var extraDays = money ? await extras.Where(p => p.RegistrationId != null)
            .GroupBy(p => p.Registration!.RegistrationDate.Date)
            .Select(g => new { Day = g.Key, Amount = g.Sum(p => p.ExtraDonationCents!.Value) })
            .ToDictionaryAsync(g => g.Day, g => g.Amount, cancellationToken) : new Dictionary<DateTime, long>();
        var unassigned = money ? await extras.Where(p => p.RegistrationId == null)
            .SumAsync(p => p.ExtraDonationCents!.Value, cancellationToken) / 100m : 0;
        const long price = (long)(PickupOverview.PricePerTree * 100);
        var amounts = rows.Select(r => new
        {
            r.RegistrationDate, r.RegistrationPointId, Point = r.RegistrationPoint.Name,
            Trees = (long)r.TreeCount, Donation = r.DonationCents,
            Extra = r.DonationCents > (long)r.TreeCount * price
                ? r.DonationCents - (long)r.TreeCount * price : 0
        });
        var summaries = await amounts.GroupBy(item => item.RegistrationDate.Date).OrderBy(g => g.Key)
            .Select(g => new { Day = g.Key, Trees = g.Sum(i => i.Trees), Count = read ? g.Count() : (int?)null,
                Revenue = money ? g.Sum(i => i.Donation) : (long?)null, Tips = money ? g.Sum(i => i.Extra) : (long?)null })
            .ToListAsync(cancellationToken);
        var days = summaries.Select(d => new PickupDay(d.Day, d.Trees, d.Count,
            (d.Revenue + extraDays.GetValueOrDefault(d.Day)) / 100m,
            (d.Tips + extraDays.GetValueOrDefault(d.Day)) / 100m)).ToList();
        if (!read) return new(days, [], [], read, money, unassigned);

        var extraPoints = money ? await extras.Where(p => p.RegistrationId != null)
            .GroupBy(p => p.Registration!.RegistrationPointId)
            .Select(g => new { Id = g.Key, Amount = g.Sum(p => p.ExtraDonationCents!.Value) })
            .ToDictionaryAsync(g => g.Id, g => g.Amount, cancellationToken) : new Dictionary<string, long>();
        var groups = await amounts.GroupBy(i => new { i.RegistrationPointId, i.Point })
            .OrderByDescending(g => g.Sum(i => i.Trees)).ThenBy(g => g.Key.Point)
            .Select(g => new { g.Key, Trees = g.Sum(i => i.Trees), Count = g.Count(),
                Revenue = money ? g.Sum(i => i.Donation) : (long?)null,
                Tips = money ? g.Sum(i => i.Extra) : (long?)null })
            .ToListAsync(cancellationToken);
        var points = groups.Select(g =>
        {
            long? extra = money ? extraPoints.GetValueOrDefault(g.Key.RegistrationPointId) : null;
            return new PointTotal(g.Key.Point, g.Trees, g.Count, (g.Revenue + extra) / 100m, g.Tips / 100m, extra / 100m);
        }).ToList();
        var recent = await rows.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .Take(5)
            .Select(item => new OverviewPickup(item.Id, item.Customer, item.RegistrationPoint.Name,
                item.Street.Name, item.Housenumber, item.HousenumberPostfix, item.TreeCount,
                item.Assignment != null ? item.Assignment.TourId : item.Street.CollectionTourId,
                item.Assignment != null ? item.Assignment.Tour.Name : item.Street.CollectionTour == null ? null : item.Street.CollectionTour.Name))
            .ToListAsync(cancellationToken);
        return new(days, points, recent, read, money, unassigned);
    }
}

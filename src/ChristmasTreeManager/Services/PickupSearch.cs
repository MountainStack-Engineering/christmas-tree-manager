using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace ChristmasTreeManager.Services;

public sealed record PickupPage(List<PickupRow> Items, int Total, int Matches, long Trees, int Index)
{
    public const int Size = 50;
    public int Pages => (Matches + Size - 1) / Size;
}

internal static class PickupSearch
{
    internal static async Task<PickupPage> Load(ApplicationDbContext db, IConfiguration? config, PickupListCriteria criteria, int page)
    {
        var query = db.Active(config).AsNoTracking();
        var total = await query.CountAsync();
        if (!string.IsNullOrEmpty(criteria.RegistrationPointId))
            query = query.Where(r => r.RegistrationPointId == criteria.RegistrationPointId);
        if (criteria.WithoutTour) query = query.Where(r => (r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId) == null);
        else if (!string.IsNullOrEmpty(criteria.CollectionTourId))
            query = query.Where(r => (r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId) == criteria.CollectionTourId);

        var text = criteria.SearchText.Trim();
        var sqlite = db.Database.GetDbConnection() as SqliteConnection;
        if (sqlite != null)
        {
            var german = CultureInfo.GetCultureInfo("de-DE");
            sqlite.CreateCollation("CTM_DE", (a,b) => german.CompareInfo.Compare(a, b, CompareOptions.IgnoreCase));
            if (text.Length != 0)
            {
                sqlite.CreateFunction<string,long,string,bool>("ctm_match", (value, cents, search) =>
                {
                    var all = value + " " + (cents / 100m).ToString("C", german);
                    return search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                        .All(word => german.CompareInfo.IndexOf(all, word, CompareOptions.IgnoreCase) >= 0);
                }, isDeterministic: true);
                var matched = db.Database.SqlQuery<string>($"""
                    SELECT r.Id AS Value FROM Registrations r JOIN Streets s ON s.Id = r.StreetId
                    WHERE ctm_match(r.Customer || ' ' || s.Name || ' ' || r.Housenumber || r.HousenumberPostfix ||
                      ' ' || COALESCE(r.Phone,'') || ' ' || COALESCE(r.Mail,'') || ' ' || COALESCE(r.Comment,''),
                      r.DonationCents, {text})
                    """);
                query = query.Where(r => matched.Contains(r.Id));
            }
        }
        else
        {
            foreach (var part in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = part.ToLowerInvariant();
                var matched = db.Database.SqlQuery<string>($"""
                    SELECT r."Id" AS "Value" FROM "Registrations" r JOIN "Streets" s ON s."Id" = r."StreetId"
                    WHERE strpos(lower(concat_ws(' ', r."Customer", s."Name", r."Housenumber" || r."HousenumberPostfix",
                      r."Phone", r."Mail", r."Comment", replace(to_char(r."DonationCents"/100.0,'FM999999999990.00'),'.',','), '€')), {word}) > 0
                    """);
                query = query.Where(r => matched.Contains(r.Id));
            }
        }
        var stats = await query.GroupBy(r => 1).Select(g => new { Count = g.Count(), Trees = g.Sum(r => (long)r.TreeCount) }).SingleOrDefaultAsync();
        var count = stats?.Count ?? 0;
        page = Math.Clamp(page, 0, Math.Max(0, (count - 1) / PickupPage.Size));
        var order = criteria.Sort switch
        {
            PickupSort.NameAscending when sqlite != null => query.OrderBy(r => EF.Functions.Collate(r.Customer, "CTM_DE")).ThenBy(r => r.CreatedAt),
            PickupSort.NameAscending => query.OrderBy(r => r.Customer.ToLower()).ThenBy(r => r.CreatedAt),
            PickupSort.StreetAndHousenumber when sqlite != null => query.OrderBy(r => EF.Functions.Collate(r.Street.Name, "CTM_DE"))
                .ThenBy(r => r.Housenumber).ThenBy(r => EF.Functions.Collate(r.HousenumberPostfix, "CTM_DE")),
            PickupSort.StreetAndHousenumber => query.OrderBy(r => r.Street.Name.ToLower()).ThenBy(r => r.Housenumber).ThenBy(r => r.HousenumberPostfix.ToLower()),
            _ => query.OrderByDescending(r => r.RegistrationDate).ThenByDescending(r => r.CreatedAt)
        };
        var rows = await order.ThenBy(r => r.Id).Skip(page * PickupPage.Size).Take(PickupPage.Size)
            .Include(r => r.Assignment).ThenInclude(a => a!.Tour)
            .Include(r => r.Street).ThenInclude(s => s.CollectionTour).Include(r => r.RegistrationPoint).ToListAsync();
        return new(rows.Select(PickupRow.FromEntity).ToList(), total, count, stats?.Trees ?? 0, page);
    }
}

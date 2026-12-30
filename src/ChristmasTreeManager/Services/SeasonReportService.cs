using System.Security.Cryptography;
using System.Text.Json;
using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

public sealed record SeasonPoint(string Name, int Registrations, long Trees, decimal Revenue, decimal SignupDonations,
    decimal LaterDonations)
{
    public decimal Donations => SignupDonations + LaterDonations;
}

public sealed record SeasonSummary(int Year, int Registrations, long Trees, int Collected, long CollectedTrees,
    int Missing, int Open, int WithoutTour, int TourCount, int StreetCount, int PayPalRegistrations,
    int AdditionalPayments, decimal SignupAmount, decimal SignupDonations, decimal LaterDonations,
    decimal WithoutRegistration, decimal PricePerTree, List<SeasonPoint> Points,
    bool Historical = false, List<PickupDay>? Days = null, int WithoutTrees = 0)
{
    public decimal Revenue => SignupAmount + LaterDonations;
    public decimal Donations => SignupDonations + LaterDonations;
    public decimal Average => Registrations == 0 ? 0 : Donations / Registrations;
}

public sealed record SeasonView(SeasonSummary Summary, SeasonSummary? Previous, DateTime? ClosedAt,
    string? Fingerprint, int PaymentCount, string? LockedReason);

public sealed class SeasonReportService(IServiceScopeFactory scopes, AccessService access, IConfiguration configuration)
{
    private static readonly JsonSerializerOptions Json = new() { IgnoreReadOnlyProperties = true };
    private static readonly TimeZoneInfo Berlin = PayPalApi.Berlin;

    private async Task<Access> Authorize(bool closing, CancellationToken token)
    {
        var current = await access.CurrentAsync(token);
        if (!current.MayViewSeasons || closing && !current.MayCloseSeason)
            throw new AccessDeniedException("Keine Berechtigung für diesen Jahresbericht oder Abschluss.");
        return current;
    }

    private static int BookingYear(DateTime time) => ActionSeason.Year(TimeZoneInfo.ConvertTimeFromUtc(time, Berlin));

    public async Task<int[]> YearsAsync(CancellationToken token = default)
    {
        await Authorize(false, token);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var years = await db.SeasonReports.Select(r => r.Year).ToListAsync(token);
        years.AddRange(await db.Registrations.Select(r => r.RegistrationDate.Month >= 7
            ? r.RegistrationDate.Year + 1 : r.RegistrationDate.Year).Distinct().ToListAsync(token));
        var orphanDates = await db.PayPalImports.Where(p => p.RegistrationId == null)
            .Select(p => p.PaidAt ?? p.ImportedAt).ToListAsync(token);
        years.AddRange(orphanDates.Select(BookingYear));
        return years.Where(y => y is > 1 and < 9999).Distinct().OrderDescending().ToArray();
    }

    private static async Task<SeasonReportEntity?> Saved(ApplicationDbContext db, int year, CancellationToken token) =>
        await db.SeasonReports.AsNoTracking().SingleOrDefaultAsync(r => r.Year == year, token);

    private static SeasonSummary Read(SeasonReportEntity report) =>
        JsonSerializer.Deserialize<SeasonSummary>(report.Summary, Json) ?? throw new SeasonException("Bericht nicht lesbar.");

    internal async Task<SeasonSummary?> ArchiveAsync(int year, CancellationToken token = default)
    {
        await Authorize(false, token);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var report = await Saved(db, year, token);
        return report == null ? null : Read(report);
    }

    public async Task<SeasonView> LoadAsync(int year, CancellationToken token = default)
    {
        var current = await Authorize(false, token);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        CheckYear(year);
        var previous = await Saved(db, year - 1, token);
        var prior = previous == null ? null : Read(previous);
        var stored = await Saved(db, year, token);
        if (stored != null) return new(Read(stored), prior, stored.ClosedAtUtc, null, 0, null);
        var view = await Build(db, year, token);
        return view with { Previous = prior, LockedReason = current.MayCloseSeason ? Blocked(year) :
            "Zum Abschließen sind Verwaltung und das Recht „Abholungen löschen“ erforderlich." };
    }

    private static void CheckYear(int year)
    {
        if (year is <= 1 or >= 9999) throw new SeasonException("Ungültiges Aktionsjahr.");
    }

    private string? Blocked(int year)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Berlin));
        var lastDay = new DateOnly(year, 6, 30);
        if (DateOnly.TryParseExact(configuration["Aktion:Abholtag"], "yyyy-MM-dd", out var pickup)
            && ActionSeason.Year(pickup.ToDateTime(TimeOnly.MinValue)) == year) lastDay = pickup;
        return today <= lastDay ? $"Abschluss ab {lastDay.AddDays(1):dd.MM.yyyy} möglich." : null;
    }

    private static IQueryable<RegistrationEntity> Rows(ApplicationDbContext db, int year)
    {
        var start = ActionSeason.Start(year);
        var end = start.AddYears(1);
        return db.Registrations.Where(r => r.RegistrationDate >= start && r.RegistrationDate < end);
    }

    private static IQueryable<PayPalImportEntity> Payments(ApplicationDbContext db, int year)
    {
        var start = ActionSeason.LocalStartUtc(year);
        var end = ActionSeason.LocalStartUtc(year + 1);
        var ids = Rows(db, year).Select(r => r.Id);
        return db.PayPalImports.Where(p => p.RegistrationId != null ? ids.Contains(p.RegistrationId) :
            (p.PaidAt ?? p.ImportedAt) >= start && (p.PaidAt ?? p.ImportedAt) < end);
    }

    private static async Task<SeasonView> Build(ApplicationDbContext db, int year, CancellationToken token)
    {
        // Nur für die Prüfung im Arbeitsspeicher. In den Bericht gelangen ausschließlich die Summen.
        var rows = await Rows(db, year).AsNoTracking().OrderBy(r => r.Id).Select(r => new
        {
            r.Id, r.RegistrationPointId, Point = r.RegistrationPoint.Name, r.StreetId,
            CollectionTourId = r.Assignment != null ? r.Assignment.TourId : r.Street.CollectionTourId,
            r.TreeCount, r.DonationCents, r.CollectionStatus, r.CollectionRevision, r.RegistrationDate, r.UpdatedAt
        }).ToListAsync(token);
        var payments = await Payments(db, year).AsNoTracking().OrderBy(p => p.PaymentKey)
            .Select(p => new { p.PaymentKey, p.RegistrationId, p.OriginId, p.ExtraDonationCents }).ToListAsync(token);
        if (rows.Count == 0 && payments.Count == 0) throw new SeasonException("Für diesen Zeitraum liegen keine Daten vor.");
        var later = payments.Where(p => p.ExtraDonationCents.HasValue);
        var bookings = await RegistrationAccounting.Bookings(db, Rows(db, year)).OrderBy(b => b.Id).ToListAsync(token);
        var perBooking = later.Where(p => p.RegistrationId != null).GroupBy(p => p.OriginId ?? p.RegistrationId!)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.ExtraDonationCents!.Value) / 100m);
        const decimal price = (decimal)PickupOverview.PricePerTree;
        var points = bookings.GroupBy(r => new { r.PointId, r.Point }).Select(g =>
        {
            var extra = g.Sum(r => perBooking.GetValueOrDefault(r.Id));
            return new SeasonPoint(g.Key.Point, g.Select(r => r.RegistrationId).Distinct().Count(), g.Sum(r => r.Trees),
                g.Sum(r => r.Cents / 100m) + extra,
                g.Sum(r => Math.Max(0m, r.Cents / 100m - price * r.Trees)), extra);
        }).OrderByDescending(p => p.Donations).ThenBy(p => p.Name, StringComparer.Ordinal).ToList();
        var collected = rows.Where(r => r.CollectionStatus == CollectionStatus.Collected);
        var summary = new SeasonSummary(year, rows.Count, rows.Sum(r => (long)r.TreeCount), collected.Count(),
            collected.Sum(r => (long)r.TreeCount), rows.Count(r => r.CollectionStatus == CollectionStatus.Missing),
            rows.Count(r => r.CollectionStatus == CollectionStatus.Open), rows.Count(r => r.CollectionTourId == null),
            rows.Where(r => r.CollectionTourId != null).Select(r => r.CollectionTourId).Distinct().Count(),
            rows.Select(r => r.StreetId).Distinct().Count(),
            payments.Count(p => p.RegistrationId != null && !p.ExtraDonationCents.HasValue), later.Count(),
            rows.Sum(r => r.DonationCents / 100m), points.Sum(p => p.SignupDonations), later.Sum(p => p.ExtraDonationCents!.Value) / 100m,
            later.Where(p => p.RegistrationId == null).Sum(p => p.ExtraDonationCents!.Value) / 100m, price, points);
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { year, rows, bookings, payments })));
        return new(summary, null, null, fingerprint, payments.Count, null);
    }

    public async Task CloseAsync(int year, string fingerprint, string confirmation, CancellationToken token = default)
    {
        var actor = await Authorize(true, token);
        CheckYear(year);
        if (confirmation != $"ABSCHLUSS {year}") throw new SeasonException("Bestätigung stimmt nicht überein.");
        if (Blocked(year) is { } reason) throw new SeasonException(reason);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlRawAsync(
                "LOCK TABLE \"Registrations\", \"PayPalImports\", \"Streets\", \"RegistrationPoints\" IN SHARE ROW EXCLUSIVE MODE", token);
        if (await Saved(db, year, token) != null) throw new SeasonException("Diese Aktion ist bereits abgeschlossen.");
        var view = await Build(db, year, token);
        if (view.Fingerprint != fingerprint)
            throw new SeasonException("Der Datenbestand hat sich geändert. Bitte die Vorschau neu laden und prüfen.");
        var current = await Authorize(true, token);
        if (actor.UserId != current.UserId) throw new SeasonException("Das Konto hat gewechselt. Bitte neu laden.");

        db.SeasonReports.Add(new SeasonReportEntity
        {
            Year = year, ClosedAtUtc = DateTime.UtcNow, Summary = JsonSerializer.Serialize(view.Summary, Json)
        });
        await db.SaveChangesAsync(token);
        await db.DispatchEntries.Where(e => e.Year == year).ExecuteDeleteAsync(token);
        await db.PickupChanges.Where(c => c.Year == year).ExecuteDeleteAsync(token);
        await db.PayPalInquiries.Where(i => i.Year == year).ExecuteDeleteAsync(token);
        var payments = await Payments(db, year).ExecuteDeleteAsync(token);
        var registrations = await Rows(db, year).ExecuteDeleteAsync(token);
        if (registrations != view.Summary.Registrations || payments != view.PaymentCount)
            throw new SeasonException("Bestand geändert. Der Abschluss wurde abgebrochen.");
        var start = ActionSeason.LocalStartUtc(year);
        var end = ActionSeason.LocalStartUtc(year + 1);
        await db.TourPasses.Where(p => p.ExpiresUtc > start && p.ExpiresUtc <= end && p.ExpiresUtc <= DateTime.UtcNow)
            .ExecuteDeleteAsync(token);
        await tx.CommitAsync(token);
        scope.ServiceProvider.GetService<PayPalAutoSync>()?.Refresh();
        scope.ServiceProvider.GetService<RunUpdates>()?.Publish();
    }
}

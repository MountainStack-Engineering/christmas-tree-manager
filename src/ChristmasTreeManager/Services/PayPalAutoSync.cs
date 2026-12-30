using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

// Only aggregates and fixed messages survive a run. Rebuild the review list from PayPal on demand.
public sealed record PayPalSyncStatus(DateOnly From, DateOnly To, int Pickups, int Donations,
    string[] PickupIssues, string[] DonationIssues, DateTime? CheckedAt, string? Error = null, DateTime? RefreshedAt = null);

public sealed class PayPalAutoSync(IServiceScopeFactory scopes, IHttpClientFactory clients,
    IConfiguration config, ILogger<PayPalAutoSync> logger) : BackgroundService
{
    private readonly PayPalApi api = new(clients, config);
    private readonly SemaphoreSlim wake = new(0, 1);
    private volatile PayPalSyncStatus? status;
    public PayPalSyncStatus? Status => status;
    public bool Enabled => api.Live && !string.IsNullOrWhiteSpace(config["PayPal:AutoFrom"]);
    public event Action? Changed;

    internal void Refresh()
    {
        if (!Enabled) return;
        try { wake.Release(); }
        catch (SemaphoreFullException) { } // A new check is already queued.
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            var today = PayPalImporter.Today;
            try
            {
                status = await RunAsync(today, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogWarning("PayPal-Abruf fehlgeschlagen ({Type}).", ex.GetType().Name);
                var message = ex is PayPalImportException ? ex.Message :
                    "Abruf oder Speicherung fehlgeschlagen. CTM versucht es automatisch erneut.";
                status = (status ?? new PayPalSyncStatus(today, today, 0, 0, [], [], null)) with { Error = message };
            }
            foreach (Action notify in Changed?.GetInvocationList() ?? [])
            {
                try { notify(); }
                catch (Exception ex) { logger.LogDebug("Startseite nicht erreichbar ({Type}).", ex.GetType().Name); }
            }
            await wake.WaitAsync(TimeSpan.FromMinutes(15), stoppingToken);
        }
    }

    private async Task<PayPalSyncStatus?> RunAsync(DateOnly today, CancellationToken token)
    {
        if (!DateOnly.TryParseExact(config["PayPal:AutoFrom"], "yyyy-MM-dd", out var from) ||
            !DateOnly.TryParseExact(config["Aktion:Abholtag"], "yyyy-MM-dd", out var pickup) ||
            from > pickup || ActionSeason.Year(from.ToDateTime(TimeOnly.MinValue)) != pickup.Year)
            throw new PayPalImportException("Zeitraum für den automatischen PayPal-Import prüfen.");
        if (today < from || ActionSeason.Year(today.ToDateTime(TimeOnly.MinValue)) != pickup.Year) return null;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (await db.SeasonReports.AnyAsync(s => s.Year == pickup.Year, token)) return null;

        // Never hold a database lock during a network call. The approval is based exclusively
        // on this fresh report and the database state inside the transaction, not a cached preview.
        var report = await api.ReadSeason(from, today, token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await RegistrationMerge.LockAsync(db, token);
        await ActionSeason.RequireOpen(db, [pickup.Year], token);
        var preview = await PayPalImporter.BuildAsync(db, report, from, today, true, token);
        await AssessAsync(db, preview, config, token);

        var selected = new List<(PayPalPayment Source, RegistrationEntity Entry)>();
        var newIds = new Dictionary<string, string>();
        foreach (var row in preview.Rows.Where(r => r.Open && r.ReviewReason == null))
        {
            try
            {
                var entry = row.Prepare(preview.PayPalPointId!, preview.Streets);
                newIds.Add(row.Source.Key, entry.Id);
                selected.Add((row.Source, entry));
            }
            catch (PayPalImportException) { row.ReviewReason = "Angaben zur Anmeldung prüfen"; }
        }
        var gifts = new List<(PayPalPayment Source, string RegistrationId, string OriginId)>();
        foreach (var gift in preview.Donations.Where(g => g.Open && g.ReviewReason == null))
        {
            var target = gift.Matches.Single();
            if (target.Draft == null) gifts.Add((gift.Source, target.RegistrationId, target.Id));
            else if (newIds.TryGetValue(target.Id, out var id)) gifts.Add((gift.Source, id, id));
            else gift.ReviewReason = "Zuerst die zugehörige Anmeldung prüfen";
        }
        if (selected.Count + gifts.Count > 0)
            await PayPalImporter.SaveAsync(db, selected, gifts, "PayPal-Automatik", token);
        await tx.CommitAsync(token);

        if (selected.Count > 0) scope.ServiceProvider.GetService<RunUpdates>()?.Publish();
        return new(from, today, preview.Rows.Count(r => r.Imported) + selected.Count,
            preview.Donations.Count(d => d.Imported) + gifts.Count,
            preview.Rows.Select(r => r.ReviewReason).OfType<string>()
                .Concat(preview.Reversals.Where(r => !r.Gift).Select(_ => "Rückzahlung oder Storno nach Übernahme")).ToArray(),
            preview.Donations.Select(d => d.ReviewReason).OfType<string>()
                .Concat(preview.Reversals.Where(r => r.Gift).Select(_ => "Rückzahlung einer zugeordneten Spende")).ToArray(),
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, PayPalApi.Berlin), RefreshedAt: report.RefreshedAt);
    }

    internal static async Task AssessAsync(ApplicationDbContext db, PayPalPreview preview, IConfiguration config, CancellationToken token)
    {
        var year = ActionSeason.Year(preview.From.ToDateTime(TimeOnly.MinValue));
        var start = ActionSeason.Start(year);
        var end = start.AddYears(1);
        var finished = await db.Registrations.AsNoTracking().Where(r => r.RegistrationDate >= start && r.RegistrationDate < end
                && r.CollectionStatus != CollectionStatus.Open)
            .Select(r => new { r.StreetId, r.Housenumber, r.HousenumberPostfix, r.Customer }).ToListAsync(token);
        var checkedPickups = finished.Select(r => (r.StreetId, r.Housenumber,
            RegistrationMerge.Normalize(r.HousenumberPostfix), RegistrationMerge.Normalize(r.Customer))).ToHashSet();
        var pending = preview.Rows.Where(r => r.Open).ToList();
        var point = preview.PayPalPointId;
        DateOnly.TryParseExact(config["Aktion:Abholtag"], "yyyy-MM-dd", out var pickup);
        foreach (var row in pending)
        {
            row.ReviewReason = row.InquiryStartedUtc != null ? "Nachfrage läuft" : row.AutomaticProblem(preview.Streets);
            if (row.Form.StreetId is { } street && uint.TryParse(row.Form.Housenumber, out var number)
                && checkedPickups.Contains((street, number, RegistrationMerge.Normalize(row.Form.HousenumberPostfix),
                    RegistrationMerge.Normalize(row.Form.Customer))))
                row.ReviewReason ??= "Die Abholung wurde im Einsatz bereits geprüft";
            if (point == null) row.ReviewReason ??= "Annahmestelle PayPal fehlt oder ist mehrfach vorhanden";
            if (DateOnly.FromDateTime(row.Source.Day) > pickup) row.ReviewReason ??= "Zahlung nach dem Abholtag";
        }

        foreach (var gift in preview.Donations.Where(d => d.Open))
        {
            if (gift.InquiryStartedUtc != null)
                gift.ReviewReason = "Nachfrage läuft";
            else if (gift.RelatedDismissal)
                gift.ReviewReason = "Anmeldezahlung ohne Anmeldung erledigt · Spende prüfen";
            else if (gift.Matches.Count != 1)
                gift.ReviewReason = gift.Matches.Count == 0 ? "Spende ohne passende Anmeldung" : "Mehrere passende Anmeldungen zur Spende";
            else if (gift.Source.Account == "" || gift.Matches[0].Account != gift.Source.Account)
                gift.ReviewReason = "Spende ohne eindeutiges PayPal-Konto";
            else if (gift.Matches[0].Draft?.ReviewReason != null)
                gift.ReviewReason = "Zuerst die zugehörige Anmeldung prüfen";
        }
    }
}

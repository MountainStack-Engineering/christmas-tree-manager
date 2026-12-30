using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ChristmasTreeManager.Services;

public sealed record PayPalStreet(string Id, string Name, string Zip, string City, string District, uint First, uint Last)
{
    public bool Covers(uint number) => First <= number && number <= Last;
    public string Label => Name + (First <= 1 && Last == uint.MaxValue ? "" : $" {First}–{(Last == uint.MaxValue ? "∞" : Last)}")
        + $" · {Zip} {City} {District}".TrimEnd();
}

public sealed record PayPalPoint(string Id, string Name);

public abstract class PayPalItem
{
    internal PayPalPayment Source { get; }
    public bool Imported { get; }
    public bool Dismissed { get; }
    public bool Open => !Imported && !Dismissed;
    public bool Selected { get; set; }
    public DateTime? InquiryStartedUtc { get; internal set; }
    public string? ReviewReason { get; internal set; }

    internal PayPalItem(PayPalPayment source, PayPalImportEntity? saved)
    {
        Source = source;
        Imported = saved is { Dismissed: false };
        Dismissed = saved is { Dismissed: true };
    }
}

public sealed partial class PayPalDraft : PayPalItem
{
    public PickupForm Form { get; internal set; }
    internal bool AddressNeedsReview { get; } = true;
    public string Address => string.Join(", ", new[] { Source.Address, Source.Extra,
        $"{Source.PostalCode} {Source.City}".Trim(), Source.Country is "DE" ? "" : Source.Country }.Where(s => s.Length > 0));

    [GeneratedRegex(@"^(.+?)\s*([0-9]+)\s*([a-zA-Z]?)$", RegexOptions.NonBacktracking)]
    private static partial Regex StreetNumber();

    internal PayPalDraft(PayPalPayment source, PayPalImportEntity? saved, List<PayPalStreet> streets) : base(source, saved)
    {
        Form = PickupForm.CreateDefault(source.Day);
        Form.Customer = source.Customer;
        Form.Mail = source.Email;
        Form.TreeCount = (source.Quantity ?? 1).ToString(CultureInfo.InvariantCulture);
        var parts = StreetNumber().Match(source.Address);
        if (!parts.Success && source.Extra != "") parts = StreetNumber().Match($"{source.Address} {source.Extra}");
        if (!parts.Success || !uint.TryParse(parts.Groups[2].Value, out var number)) return;
        Form.Housenumber = parts.Groups[2].Value;
        Form.HousenumberPostfix = parts.Groups[3].Value;
        if (source.Country is not ("" or "DE") || source.PostalCode == "" && source.City == "") return;

        static string Place(string text) => text.Trim().ToLowerInvariant().Replace("ß", "ss");
        var name = StreetNames.Key(parts.Groups[1].Value);
        var city = Place(source.City);
        var possible = streets.Where(s => s.Covers(number)
            && (source.PostalCode == "" || s.Zip.Trim() == source.PostalCode)
            && StreetNames.Key(s.Name) == name
            && (source.City == "" || Place(s.City) == city || Place(s.District) == city))
            .Take(2).ToList();
        if (possible.Count != 1) return;
        Form.StreetId = possible[0].Id;
        AddressNeedsReview = number == 0 || source.PayerAddress || HasAddressNote;
    }

    private bool HasAddressNote => Source.Extra != "" && StreetNumber().IsMatch(Source.Address);

    public string? Problem(IReadOnlyList<PayPalStreet> streets)
    {
        if (string.IsNullOrWhiteSpace(Form.Customer)) return "Name ergänzen";
        var street = streets.FirstOrDefault(s => s.Id == Form.StreetId);
        if (street == null) return "Straße zuordnen";
        if (!PickupForm.TryParseCount(Form.Housenumber, out var house) || house == 0 || !street.Covers(house))
            return "Hausnummer prüfen";
        if (!PickupForm.TryParseCount(Form.TreeCount, out var trees) || trees == 0) return "Baumzahl prüfen";
        return null;
    }

    internal string? AutomaticProblem(List<PayPalStreet> streets)
    {
        if (Problem(streets) is { } problem) return problem;
        if (Source.PayerAddress) return "Nur Zahleradresse vorhanden · Abholort bestätigen";
        if (Source.MixedCart) return "Gemischter Warenkorb · Betrag und Baumzahl prüfen";
        if (Source.Quantity is not { } trees) return "Baumzahl fehlt oder ist unklar";
        if (Source.Amount < trees * (decimal)PickupOverview.PricePerTree) return "Betrag zu niedrig für die Baumzahl";
        if (HasAddressNote)
            return "Adresszusatz prüfen und ggf. als Hinweis übernehmen";
        return null;
    }

    internal RegistrationEntity Prepare(string pointId, List<PayPalStreet> streets)
    {
        if (Problem(streets) is { } problem) throw new PayPalImportException($"{Form.Customer} · {problem}");
        Form.RegistrationPointId = pointId;
        Form.RegistrationDate = Source.Day;
        Form.Donation = Source.Amount.ToString("F2", CultureInfo.InvariantCulture);
        if (!Form.TryCreateRegistration(out var registration, out var errors))
            throw new PayPalImportException(errors[0].Message);
        return registration!.ToEntity();
    }
}

public sealed record Reversal(string Transaction, string? Registration, string? Customer, bool Gift);
public sealed record PayPalPreview(DateOnly From, DateOnly To, int Scanned, List<PayPalDraft> Rows,
    List<PayPalStreet> Streets, List<PayPalPoint> Points, List<PayPalDonation> Donations, List<DonationTarget> Targets)
{
    public List<Reversal> Reversals { get; init; } = [];
    internal bool SeasonRange { get; init; }
    public int DismissedCount => Rows.Count(r => r.Dismissed) + Donations.Count(d => d.Dismissed);

    internal void KeepEdits(PayPalPreview previous)
    {
        var rows = previous.Rows.Where(r => r.Open).ToDictionary(r => r.Source);
        foreach (var row in Rows.Where(r => r.Open))
        {
            if (!rows.TryGetValue(row.Source, out var old)) continue;
            row.Form = old.Form;
            row.Selected = old.Selected;
        }
        var gifts = previous.Donations.Where(d => d.Open).ToDictionary(d => d.Source);
        foreach (var gift in Donations.Where(d => d.Open))
        {
            if (!gifts.TryGetValue(gift.Source, out var old)) continue;
            gift.Search = old.Search;
            // Do not carry an old selection over to a different or newly suggested target.
            if (Targets.Any(t => t.Id == old.TargetId))
            {
                gift.TargetId = old.TargetId;
                gift.Selected = old.Selected;
            }
        }
    }
    internal string? PayPalPointId
    {
        get
        {
            var points = Points.Where(p => p.Name.Trim().Equals("PayPal", StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            return points.Count == 1 ? points[0].Id : null;
        }
    }
}

public sealed class PayPalImporter(IServiceScopeFactory scopes, AccessService access, IHttpClientFactory clients, IConfiguration config)
{
    private readonly PayPalApi api = new(clients, config);
    public bool Live => api.Live;
    public bool Ready => api.Ready;
    public string Marker => api.Marker;
    public DateOnly SeasonStart => DateOnly.FromDateTime(ActionSeason.Start(ExportNames.Year(config)));
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, PayPalApi.Berlin));

    private async Task<Access> Authorize(CancellationToken token)
    {
        var current = await access.CurrentAsync(token);
        if (!current.MayImportPayPal) throw new AccessDeniedException(current.DeniedText(Rights.PayPalImport));
        if (Live && current.Developer) throw new AccessDeniedException("Für Live-Zahlungen bitte mit dem berechtigten Orga-Konto anmelden.");
        return current;
    }

    private async Task<PayPalReport> Fetch(DateOnly from, DateOnly to, CancellationToken token, bool season)
    {
        var firstYear = ActionSeason.Year(from.ToDateTime(TimeOnly.MinValue));
        var lastYear = ActionSeason.Year(to.ToDateTime(TimeOnly.MinValue));
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (await db.SeasonReports.AnyAsync(s => s.Year >= firstYear && s.Year <= lastYear, token))
            throw new SeasonException("Im Zeitraum liegt eine abgeschlossene Aktion. Bitte nur offene Tage auswählen.");
        if (from < SeasonStart || to >= SeasonStart.AddYears(1))
            throw new SeasonException($"Bitte nur Tage der Aktion {ExportNames.Year(config)} auswählen.");
        try { return season ? await api.ReadSeason(from, to, token) : await api.Read(from, to, Marker, token); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { throw new PayPalImportException("PayPal antwortet zu langsam. Bitte erneut abrufen."); }
        catch (HttpRequestException) { throw new PayPalImportException("PayPal ist gerade nicht erreichbar. Bitte erneut versuchen."); }
        catch (JsonException) { throw new PayPalImportException("Die PayPal-Antwort konnte nicht gelesen werden."); }
    }

    private static IQueryable<PayPalStreet> Streets(ApplicationDbContext db) =>
        db.Streets.AsNoTracking().OrderBy(s => s.Name).ThenBy(s => s.LowestHouseNumber)
            .Select(s => new PayPalStreet(s.Id, s.Name, s.ZipCode, s.City, s.District, s.LowestHouseNumber, s.HighestHouseNumber));

    public Task<PayPalPreview> PreviewAsync(DateOnly from, DateOnly to, CancellationToken token = default) =>
        PreviewAsync(from, to, false, token);

    internal async Task<PayPalPreview> PreviewAsync(DateOnly from, DateOnly to, bool season, CancellationToken token)
    {
        await Authorize(token);
        var report = await Fetch(from, to, token, season);
        var current = await Authorize(token);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await ReviewAsync(db, report, from, to, current.Has(Rights.Money), season, token);
    }

    private async Task<PayPalPreview> ReviewAsync(ApplicationDbContext db, PayPalReport report, DateOnly from, DateOnly to,
        bool money, bool season, CancellationToken token)
    {
        var preview = await BuildAsync(db, report, from, to, money, token);
        if (season)
        {
            await PayPalAutoSync.AssessAsync(db, preview, config, token);
            // The dialog validates editable fields again on every change.
            foreach (var row in preview.Rows.Where(r => r.Problem(preview.Streets) != null))
                row.ReviewReason = null;
        }
        return preview with { SeasonRange = season };
    }

    internal static async Task<PayPalPreview> BuildAsync(ApplicationDbContext db, PayPalReport report, DateOnly from,
        DateOnly to, bool includeDonations, CancellationToken token)
    {
        var closed = await db.SeasonReports.Select(x => x.Year).ToListAsync(token);
        report.Payments.RemoveAll(p => closed.Contains(ActionSeason.Year(p.Day)));
        var keys = report.Payments.Select(p => p.Key).ToList();
        var existing = await db.PayPalImports.AsNoTracking().Where(i => keys.Contains(i.PaymentKey))
            .ToDictionaryAsync(i => i.PaymentKey, token);
        var streets = await Streets(db).ToListAsync(token);
        var points = await db.RegistrationPoints.OrderBy(p => p.Name).Select(p => new PayPalPoint(p.Id, p.Name)).ToListAsync(token);
        var proposals = report.Payments.Where(p => !p.IsDonation).Select(p => new PayPalDraft(p, existing.GetValueOrDefault(p.Key), streets))
            .OrderByDescending(r => r.Open).ThenBy(r => r.Imported).ToList();
        List<DonationTarget> targets = [];
        List<PayPalDonation> donations = [];
        if (includeDonations && report.Payments.Any(p => p.IsDonation))
        {
            targets = await PayPalDonations.Existing(db, from, to, report.Payments, token);
            static DonationTarget Candidate(PayPalDraft r) => new(r.Source.Key, r.Source.Customer, r.Source.Email,
                r.Address, "", r.Source.Day, r.Source.PaidAt, r.Source.Account, r);
            targets.AddRange(proposals.Where(r => r.Open).Select(Candidate));
            var dismissed = proposals.Where(r => r.Dismissed).Select(Candidate).ToList();
            donations = report.Payments.Where(p => p.IsDonation)
                .Select(p => new PayPalDonation(p, existing.GetValueOrDefault(p.Key), targets, dismissed))
                .Where(d => d.Source.Match == "Spendenzweck" || d.Matches.Count > 0 || d.RelatedDismissal || !d.Open)
                .OrderByDescending(d => d.Open).ThenBy(d => d.Imported).ToList();
        }
        var inquiries = await db.PayPalInquiries.AsNoTracking().Where(i => keys.Contains(i.PaymentKey))
            .ToDictionaryAsync(i => i.PaymentKey, token);
        foreach (var item in proposals.Cast<PayPalItem>().Concat(donations).Where(i => i.Open))
            item.InquiryStartedUtc = inquiries.GetValueOrDefault(item.Source.Key)?.StartedUtc;

        // A later reversal is a review case, never an instruction to delete a pickup.
        var reversed = new List<Reversal>();
        if (report.Reversed.Length != 0)
        {
            var start = ActionSeason.Start(ActionSeason.Year(from.ToDateTime(TimeOnly.MinValue)));
            var end = ActionSeason.Start(ActionSeason.Year(to.ToDateTime(TimeOnly.MinValue)) + 1);
            var prior = await db.PayPalImports.AsNoTracking().Where(p => report.Reversed.Contains(p.PaymentKey)
                && !p.Dismissed && (p.ExtraDonationCents == null || includeDonations)
                && (p.RegistrationId != null && p.Registration!.RegistrationDate >= start && p.Registration.RegistrationDate < end
                    || p.RegistrationId == null && p.ExtraDonationCents != null))
                .Select(p => new { p.PaymentKey, p.RegistrationId, Name = p.Registration == null ? null : p.Registration.Customer,
                    Gift = p.ExtraDonationCents != null }).ToListAsync(token);
            reversed = prior.Select(p => new Reversal(p.PaymentKey.Split(':').Last(), p.RegistrationId, p.Name, p.Gift)).ToList();
        }
        return new(from, to, report.Scanned, proposals, streets, points, donations, targets) { Reversals = reversed };
    }

    private static async Task RequireUnchangedInquiries(ApplicationDbContext db, IEnumerable<PayPalItem> items, CancellationToken token)
    {
        var expected = items.ToDictionary(i => i.Source.Key, i => i.InquiryStartedUtc);
        var keys = expected.Keys.ToList();
        var current = await db.PayPalInquiries.AsNoTracking().Where(i => keys.Contains(i.PaymentKey))
            .ToDictionaryAsync(i => i.PaymentKey, token);
        if (expected.Any(i => i.Value != current.GetValueOrDefault(i.Key)?.StartedUtc))
            throw new PayPalImportException("Die Nachfrage wurde inzwischen geändert. Bitte erneut abrufen.");
    }

    private enum Change { Dismiss, Reopen, StartInquiry, EndInquiry }

    public Task<PayPalPreview> SetDismissedAsync(PayPalPreview preview, PayPalItem item, bool dismiss,
        CancellationToken token = default) =>
        ChangeAsync(preview, item, dismiss ? Change.Dismiss : Change.Reopen, token);

    public Task<PayPalPreview> SetInquiryAsync(PayPalPreview preview, PayPalItem item, bool pending,
        CancellationToken token = default) =>
        ChangeAsync(preview, item, pending ? Change.StartInquiry : Change.EndInquiry, token);

    private async Task<PayPalPreview> ChangeAsync(PayPalPreview preview, PayPalItem item, Change change, CancellationToken token)
    {
        var actor = await Authorize(token);
        var source = item.Source;
        if (source.IsDonation && !actor.Has(Rights.Money))
            throw new AccessDeniedException(actor.DeniedText(Rights.Money));
        if (item.Imported || item.Dismissed != (change == Change.Reopen) ||
            change == Change.StartInquiry && item.InquiryStartedUtc != null ||
            change == Change.EndInquiry && item.InquiryStartedUtc == null ||
            !(item is PayPalDraft row && preview.Rows.Contains(row) ||
              item is PayPalDonation gift && preview.Donations.Contains(gift)))
            throw new PayPalImportException("Diese Zahlung kann nicht geändert werden. Bitte erneut abrufen.");

        var report = await Fetch(preview.From, preview.To, token, preview.SeasonRange);
        if (!report.Payments.Contains(source))
            throw new PayPalImportException("Die Zahlung hat sich geändert. Bitte erneut abrufen.");

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await RegistrationMerge.LockAsync(db, token);
        await ActionSeason.RequireOpen(db, [ActionSeason.Year(source.Day)], token);
        var current = await Authorize(token);
        if (current.UserId != actor.UserId) throw new PayPalImportException("Konto gewechselt. Bitte neu abrufen.");
        if (source.IsDonation && !current.Has(Rights.Money))
            throw new AccessDeniedException(current.DeniedText(Rights.Money));

        // A deleted registration has a null RegistrationId too. Only undo an explicit dismissal.
        var existing = db.PayPalImports.Where(p => p.PaymentKey == source.Key);
        const string changed = "Die Zahlung wurde inzwischen bearbeitet. Bitte erneut abrufen.";
        if (change != Change.Reopen && await existing.AnyAsync(token)) throw new PayPalImportException(changed);
        await RequireUnchangedInquiries(db, [item], token);
        var inquiry = db.PayPalInquiries.Where(i => i.PaymentKey == source.Key);
        if (change == Change.StartInquiry)
        {
            db.PayPalInquiries.Add(new PayPalInquiry
            {
                PaymentKey = source.Key, Year = ActionSeason.Year(source.Day), StartedUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync(token);
        }
        else if (change == Change.EndInquiry)
        {
            if (await inquiry.Where(i => i.StartedUtc == item.InquiryStartedUtc).ExecuteDeleteAsync(token) != 1)
                throw new PayPalImportException(changed);
        }
        else if (change == Change.Dismiss)
        {
            await inquiry.ExecuteDeleteAsync(token);
            db.PayPalImports.Add(new PayPalImportEntity
            {
                PaymentKey = source.Key, PaidAt = source.PaidAt, ImportedAt = DateTime.UtcNow, Dismissed = true
            });
            try { await db.SaveChangesAsync(token); }
            catch (DbUpdateException) { throw new PayPalImportException(changed); }
        }
        else if (await existing.Where(p => p.Dismissed && p.RegistrationId == null && p.ExtraDonationCents == null)
            .ExecuteDeleteAsync(token) != 1)
            throw new PayPalImportException(changed);

        var updated = await ReviewAsync(db, report, preview.From, preview.To, current.Has(Rights.Money), preview.SeasonRange, token);
        await tx.CommitAsync(token);
        scope.ServiceProvider.GetService<PayPalAutoSync>()?.Refresh();
        return updated;
    }

    public async Task<(PayPalPreview Preview, bool Saved)> ImportOneAsync(PayPalPreview preview, PayPalItem item, string pointId,
        CancellationToken token = default)
    {
        if (!item.Open || !(item is PayPalDraft row && preview.Rows.Contains(row) ||
            item is PayPalDonation gift && preview.Donations.Contains(gift)))
            throw new PayPalImportException("Diese Zahlung ist nicht mehr offen. Bitte erneut abrufen.");
        if (item is PayPalDonation donation && preview.Targets.Any(t => t.Id == donation.TargetId && t.Draft != null))
            throw new PayPalImportException("Zuerst die Anmeldung übernehmen.");
        var result = await ImportCoreAsync(preview, pointId, item, token);
        return (result.Updated!, result.Count == 1);
    }

    internal async Task<int> ImportAsync(PayPalPreview preview, string pointId, CancellationToken token = default) =>
        (await ImportCoreAsync(preview, pointId, null, token)).Count;

    private async Task<(int Count, PayPalPreview? Updated)> ImportCoreAsync(PayPalPreview preview, string pointId,
        PayPalItem? item, CancellationToken token)
    {
        bool Include(PayPalItem candidate) => candidate.Open && (item == null ? candidate.Selected : candidate == item);
        var actor = await Authorize(token);
        var selected = preview.Rows.Where(Include)
            .Select(r => (r.Source, Entry: r.Prepare(pointId, preview.Streets))).ToList();
        var gifts = preview.Donations.Where(Include).Select(d =>
        {
            if (d.Problem(preview.Targets) is { } problem) throw new PayPalImportException(problem);
            var target = preview.Targets.Single(t => t.Id == d.TargetId);
            var registrationId = target.Draft == null ? target.RegistrationId :
                selected.Single(x => x.Source.Key == target.Id).Entry.Id;
            return (d.Source, Target: target, RegistrationId: registrationId);
        }).ToList();
        if (gifts.Count > 0 && !actor.Has(Rights.Money)) throw new AccessDeniedException(actor.DeniedText(Rights.Money));
        var sources = selected.Select(r => r.Source).Concat(gifts.Select(g => g.Source)).ToList();
        if (sources.Count == 0) throw new PayPalImportException("Bitte Zahlungen auswählen.");
        var keys = sources.Select(p => p.Key).ToHashSet();
        var latest = await Fetch(preview.From, preview.To, token, preview.SeasonRange);
        var valid = latest.Payments.ToHashSet();
        if (sources.Any(p => !valid.Contains(p)))
            throw new PayPalImportException("Zahlungen haben sich geändert. Bitte erneut abrufen.");

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        foreach (var source in sources) ActionSeason.RequireCurrent(config, source.Day);
        await RegistrationMerge.LockAsync(db, token);
        await ActionSeason.RequireOpen(db, sources.Select(p => ActionSeason.Year(p.Day)), token);
        if (gifts.Any(g => ActionSeason.Year(g.Target.Date) != ActionSeason.Year(g.Source.Day)))
            throw new PayPalImportException("Spende und Anmeldung müssen zur selben Aktion gehören.");
        if (keys.Count != sources.Count || await db.PayPalImports.AnyAsync(i => keys.Contains(i.PaymentKey), token))
        {
            if (item == null)
                throw new PayPalImportException("Eine Zahlung wurde inzwischen bearbeitet. Bitte erneut abrufen.");
            // The automatic import may already have linked a gift after the preceding registration.
            var viewer = await Authorize(token);
            if (viewer.UserId != actor.UserId) throw new PayPalImportException("Konto gewechselt. Bitte neu abrufen.");
            return (0, await ReviewAsync(db, latest, preview.From, preview.To, viewer.Has(Rights.Money), preview.SeasonRange, token));
        }
        await RequireUnchangedInquiries(db, preview.Rows.Cast<PayPalItem>().Concat(preview.Donations)
            .Where(Include), token);
        var streets = await Streets(db).ToListAsync(token);
        if (selected.Count > 0 && !await db.RegistrationPoints.AnyAsync(p => p.Id == pointId, token) ||
            selected.Any(r => !streets.Any(s => s.Id == r.Entry.StreetId && s.Covers(r.Entry.Housenumber)
                && preview.Streets.Contains(s))))
            throw new PayPalImportException("Annahmestelle oder Straße hat sich geändert. Bitte erneut abrufen.");
        if (gifts.Any(g => g.Target.Draft == null))
        {
            var fresh = await PayPalDonations.Existing(db, preview.From, preview.To, latest.Payments, token);
            if (gifts.Any(g => g.Target.Draft == null && !fresh.Contains(g.Target)))
                throw new PayPalImportException("Die gewählte Anmeldung hat sich geändert. Bitte erneut abrufen.");
        }
        var current = await Authorize(token);
        if (gifts.Count > 0 && !current.Has(Rights.Money)) throw new AccessDeniedException(current.DeniedText(Rights.Money));
        if (current.UserId != actor.UserId) throw new PayPalImportException("Konto gewechselt. Bitte neu abrufen.");
        await SaveAsync(db, selected, gifts.Select(g => (g.Source, g.RegistrationId, g.Target.Draft == null ? g.Target.Id : g.RegistrationId)), current.UserName ?? current.UserId ?? "", token);
        // Reuse the verified report, including fresh donation targets, in the same transaction.
        var updated = item == null ? null : await ReviewAsync(db, latest, preview.From, preview.To,
            current.Has(Rights.Money), preview.SeasonRange, token);
        await tx.CommitAsync(token);
        if (selected.Count > 0) scope.ServiceProvider.GetService<RunUpdates>()?.Publish();
        scope.ServiceProvider.GetService<PayPalAutoSync>()?.Refresh();
        return (item == null ? selected.Count : sources.Count, updated);
    }

    internal static async Task SaveAsync(ApplicationDbContext db, IEnumerable<(PayPalPayment Source, RegistrationEntity Entry)> selected,
        IEnumerable<(PayPalPayment Source, string RegistrationId, string OriginId)> gifts, string author, CancellationToken token)
    {
        var now = DateTime.UtcNow;
        var destinations = new Dictionary<string, string>();
        try
        {
            var keys = selected.Select(r => r.Source.Key).Concat(gifts.Select(g => g.Source.Key)).ToList();
            await db.PayPalInquiries.Where(i => keys.Contains(i.PaymentKey)).ExecuteDeleteAsync(token);
            foreach (var (source, entry) in selected.OrderBy(x => x.Source.PaidAt).ThenBy(x => x.Source.Key))
            {
                entry.CreatedBy = author;
                entry.UpdatedBy = "";
                entry.CreatedAt = entry.UpdatedAt = now;
                var target = await RegistrationMerge.TryMergeAsync(db, entry, author, token);
                if (target == null) db.Registrations.Add(entry);
                var id = target ?? entry.Id;
                destinations.Add(entry.Id, id);
                db.Record(entry, author, target == null ? "Über PayPal angemeldet" : "PayPal-Anmeldung zusammengeführt").PickupId = id;
                db.PayPalImports.Add(new PayPalImportEntity { PaymentKey = source.Key, RegistrationId = id,
                    OriginId = entry.Id, ImportedAt = now, PaidAt = source.PaidAt });
                // Weitere Zahlungen desselben Abrufs müssen die neue Anmeldung bereits finden.
                // Die umgebende Transaktion bestätigt alle Einträge gemeinsam.
                await db.SaveChangesAsync(token);
            }
            foreach (var gift in gifts)
            {
                var id = destinations.GetValueOrDefault(gift.RegistrationId, gift.RegistrationId);
                db.PickupChanges.Add(new PickupChange { Actor = author, Action = "PayPal-Spende zugeordnet",
                    PickupId = id, Year = ActionSeason.Year(gift.Source.Day), AtUtc = now });
                db.PayPalImports.Add(new PayPalImportEntity
                {
                    PaymentKey = gift.Source.Key, RegistrationId = id, OriginId = gift.OriginId,
                    ImportedAt = now, PaidAt = gift.Source.PaidAt,
                    ExtraDonationCents = checked((long)(gift.Source.Amount * 100m))
                });
            }
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException)
        { throw new PayPalImportException("Die Auswahl konnte nicht gespeichert werden. Bitte erneut abrufen und auf doppelte Zahlungen prüfen."); }
    }
}

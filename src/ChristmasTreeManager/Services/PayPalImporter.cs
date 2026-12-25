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

public sealed partial class PayPalDraft
{
    internal PayPalPayment Source { get; }
    public bool Imported { get; }
    public bool Selected { get; set; }
    public PickupForm Form { get; }
    public string Address => string.Join(", ", new[] { Source.Address, Source.Extra,
        $"{Source.PostalCode} {Source.City}".Trim(), Source.Country is "DE" ? "" : Source.Country }.Where(s => s.Length > 0));

    [GeneratedRegex(@"^(.+?)\s*([0-9]+)\s*([a-zA-Z]?)$", RegexOptions.NonBacktracking)]
    private static partial Regex StreetNumber();

    internal PayPalDraft(PayPalPayment source, bool imported, List<PayPalStreet> streets)
    {
        Source = source;
        Imported = imported;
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

        static string Normal(string text) => text.Trim().ToLowerInvariant().Replace("ß", "ss").Replace("str.", "strasse");
        var name = Normal(parts.Groups[1].Value);
        var possible = streets.Where(s => Normal(s.Name) == name && s.Covers(number)
            && (source.PostalCode == "" || s.Zip.Trim() == source.PostalCode)
            && (source.City == "" || Normal(s.City) == Normal(source.City) || Normal(s.District) == Normal(source.City)))
            .Take(2).ToList();
        if (possible.Count == 1) Form.StreetId = possible[0].Id;
    }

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

public sealed record PayPalPreview(DateOnly From, DateOnly To, int Scanned, List<PayPalDraft> Rows,
    List<PayPalStreet> Streets, List<PayPalPoint> Points, List<PayPalDonation> Donations, List<DonationTarget> Targets);

public sealed class PayPalImporter(IServiceScopeFactory scopes, AccessService access, IHttpClientFactory clients, IConfiguration config)
{
    private readonly PayPalApi api = new(clients, config);
    public bool Live => api.Live;
    public bool Ready => api.Ready;
    public string Marker => api.Marker;
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, PayPalApi.Berlin));

    private async Task<Access> Authorize(CancellationToken token)
    {
        var current = await access.CurrentAsync(token);
        if (!current.MayImportPayPal) throw new AccessDeniedException(current.DeniedText(Rights.PayPalImport));
        if (Live && current.Developer) throw new AccessDeniedException("Für Live-Zahlungen bitte mit dem berechtigten Orga-Konto anmelden.");
        return current;
    }

    private async Task<PayPalReport> Fetch(DateOnly from, DateOnly to, CancellationToken token)
    {
        var firstYear = ActionSeason.Year(from.ToDateTime(TimeOnly.MinValue));
        var lastYear = ActionSeason.Year(to.ToDateTime(TimeOnly.MinValue));
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (await db.SeasonReports.AnyAsync(s => s.Year >= firstYear && s.Year <= lastYear, token))
            throw new SeasonException("Im Zeitraum liegt eine abgeschlossene Aktion. Bitte nur offene Tage auswählen.");
        try { return await api.Read(from, to, Marker, token); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { throw new PayPalImportException("PayPal antwortet zu langsam. Bitte erneut abrufen."); }
        catch (HttpRequestException) { throw new PayPalImportException("PayPal ist gerade nicht erreichbar. Bitte erneut versuchen."); }
        catch (JsonException) { throw new PayPalImportException("Die PayPal-Antwort konnte nicht gelesen werden."); }
    }

    private static IQueryable<PayPalStreet> Streets(ApplicationDbContext db) =>
        db.Streets.AsNoTracking().OrderBy(s => s.Name).ThenBy(s => s.LowestHouseNumber)
            .Select(s => new PayPalStreet(s.Id, s.Name, s.ZipCode, s.City, s.District, s.LowestHouseNumber, s.HighestHouseNumber));

    public async Task<PayPalPreview> PreviewAsync(DateOnly from, DateOnly to, CancellationToken token = default)
    {
        await Authorize(token);
        var report = await Fetch(from, to, token);
        var current = await Authorize(token);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var keys = report.Payments.Select(p => p.Key).ToList();
        var closed = await db.SeasonReports.Select(x => x.Year).ToListAsync(token);
        report.Payments.RemoveAll(p => closed.Contains(ActionSeason.Year(p.Day)));
        var existing = await db.PayPalImports.Where(i => keys.Contains(i.PaymentKey))
            .ToDictionaryAsync(i => i.PaymentKey, i => i.RegistrationId, token);
        var streets = await Streets(db).ToListAsync(token);
        var points = await db.RegistrationPoints.OrderBy(p => p.Name).Select(p => new PayPalPoint(p.Id, p.Name)).ToListAsync(token);
        var proposals = report.Payments.Where(p => !p.IsDonation).Select(p => new PayPalDraft(p, existing.ContainsKey(p.Key), streets)).OrderBy(r => r.Imported).ToList();
        List<DonationTarget> targets = [];
        List<PayPalDonation> donations = [];
        if (current.Has(Rights.Money) && report.Payments.Any(p => p.IsDonation))
        {
            targets = await PayPalDonations.Existing(db, from, to, report.Payments, token);
            targets.AddRange(proposals.Where(r => !r.Imported).Select(r => new DonationTarget(r.Source.Key,
                r.Source.Customer, r.Source.Email, r.Address, "", r.Source.Day, r.Source.PaidAt, r.Source.Account, r)));
            donations = report.Payments.Where(p => p.IsDonation)
                .Select(p => new PayPalDonation(p, existing.ContainsKey(p.Key), existing.GetValueOrDefault(p.Key), targets))
                .Where(d => d.Source.Match == "Spendenzweck" || d.Matches.Count > 0 || d.Imported)
                .OrderBy(d => d.Imported).ToList();
        }
        return new(from, to, report.Scanned, proposals, streets, points, donations, targets);
    }

    public async Task<int> ImportAsync(PayPalPreview preview, string pointId, CancellationToken token = default)
    {
        var actor = await Authorize(token);
        var selected = preview.Rows.Where(r => r.Selected && !r.Imported)
            .Select(r => (r.Source, Entry: r.Prepare(pointId, preview.Streets))).ToList();
        var gifts = preview.Donations.Where(d => d.Selected && !d.Imported).Select(d =>
        {
            if (d.Problem(preview.Targets) is { } problem) throw new PayPalImportException(problem);
            var target = preview.Targets.Single(t => t.Id == d.TargetId);
            var registrationId = target.Draft == null ? target.Id :
                selected.Single(x => x.Source.Key == target.Id).Entry.Id;
            return (d.Source, Target: target, RegistrationId: registrationId);
        }).ToList();
        if (gifts.Count > 0 && !actor.Has(Rights.Money)) throw new AccessDeniedException(actor.DeniedText(Rights.Money));
        var sources = selected.Select(r => r.Source).Concat(gifts.Select(g => g.Source)).ToList();
        if (sources.Count == 0) throw new PayPalImportException("Bitte Zahlungen auswählen.");
        var keys = sources.Select(p => p.Key).ToHashSet();
        var latest = await Fetch(preview.From, preview.To, token);
        var valid = latest.Payments.ToHashSet();
        if (sources.Any(p => !valid.Contains(p)))
            throw new PayPalImportException("Zahlungen haben sich geändert. Bitte erneut abrufen.");

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await ActionSeason.RequireOpen(db, sources.Select(p => ActionSeason.Year(p.Day)), token);
        if (gifts.Any(g => ActionSeason.Year(g.Target.Date) != ActionSeason.Year(g.Source.Day)))
            throw new PayPalImportException("Spende und Anmeldung müssen zur selben Aktion gehören.");
        if (keys.Count != sources.Count || await db.PayPalImports.AnyAsync(i => keys.Contains(i.PaymentKey), token))
            throw new PayPalImportException("Eine Zahlung wurde inzwischen übernommen. Bitte erneut abrufen.");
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
        var now = DateTime.UtcNow;
        foreach (var (source, entry) in selected)
        {
            entry.CreatedBy = current.UserName ?? current.UserId ?? "";
            entry.UpdatedBy = "";
            entry.CreatedAt = entry.UpdatedAt = now;
            db.PayPalImports.Add(new PayPalImportEntity { PaymentKey = source.Key, Registration = entry, ImportedAt = now, PaidAt = source.PaidAt });
        }
        foreach (var gift in gifts)
        {
            db.PayPalImports.Add(new PayPalImportEntity
            {
                PaymentKey = gift.Source.Key, RegistrationId = gift.RegistrationId,
                ImportedAt = now, PaidAt = gift.Source.PaidAt,
                ExtraDonationCents = checked((long)(gift.Source.Amount * 100m))
            });
        }
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException)
        { throw new PayPalImportException("Die Auswahl konnte nicht gespeichert werden. Bitte erneut abrufen und auf doppelte Zahlungen prüfen."); }
        await tx.CommitAsync(token);
        return selected.Count;
    }
}

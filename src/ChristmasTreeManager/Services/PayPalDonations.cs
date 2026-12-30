using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

// Die PayPal-Kontonummer wird nur innerhalb des aktuellen Abrufs verglichen.
public sealed record DonationTarget(string Id, string Name, string Mail, string Address, string Point,
    DateTime Date, DateTime? PaidAt, string Account, PayPalDraft? Draft)
{
    internal string RegistrationId { get; init; } = Id;
    public string Label => Draft == null
        ? $"{Date:dd.MM.} · {Name} · {Address} · {Point}"
        : $"Neu · {Draft.Form.Customer} · {Draft.Address} · {Draft.Source.TransactionId}";
}

public sealed class PayPalDonation : PayPalItem
{
    internal bool RelatedDismissal { get; }
    public string Search { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string Hint { get; }
    public IReadOnlyList<DonationTarget> Matches { get; }

    internal PayPalDonation(PayPalPayment source, PayPalImportEntity? saved, List<DonationTarget> targets,
        List<DonationTarget> dismissed) : base(source, saved)
    {
        if (saved != null)
        {
            Matches = [];
            TargetId = saved.RegistrationId == null ? "" : saved.OriginId ?? saved.RegistrationId;
            Hint = Dismissed ? "Ohne Zuordnung erledigt" : saved.RegistrationId == null ? "Anmeldung gelöscht" : "Bereits zugeordnet";
            return;
        }

        int Score(DonationTarget target)
        {
            if (ActionSeason.Year(target.Date) != ActionSeason.Year(source.Day)) return 0;
            // The donation can finish first. Only two actual PayPal timestamps and an
            // identical account permit this exception, including across midnight.
            if (target.PaidAt is DateTime paid && paid > source.PaidAt)
                return paid - source.PaidAt <= TimeSpan.FromMinutes(5) &&
                    source.Account != "" && source.Account == target.Account ? 3 : 0;
            if (target.Date.Date > source.Day || source.Day - target.Date.Date > TimeSpan.FromDays(7)) return 0;
            if (source.Account != "" && target.Account != "") return source.Account == target.Account ? 3 : 0;
            if (source.Email != "" && string.Equals(source.Email, target.Mail.Trim(), StringComparison.OrdinalIgnoreCase)) return 2;
            if (source.Customer != "" && string.Equals(source.Customer, target.Name.Trim(), StringComparison.OrdinalIgnoreCase)) return 1;
            return 0;
        }
        var best = targets.GroupBy(Score).Where(g => g.Key > 0).OrderByDescending(g => g.Key).FirstOrDefault();
        // A separate gift must not disappear or silently move to another booking on dismissal.
        RelatedDismissal = dismissed.Any(t => Score(t) >= (best?.Key ?? 1));
        Matches = best?.OrderByDescending(t => t.PaidAt ?? t.Date).DistinctBy(t => t.RegistrationId).ToList() ?? [];
        Hint = best?.Key switch
        {
            3 => "Gleiches PayPal-Konto",
            2 => "Gleiche E-Mail-Adresse",
            1 => "Gleicher Name · bitte prüfen",
            _ => "Kein eindeutiger Treffer"
        };
        if (!RelatedDismissal && Matches.Count == 1) TargetId = Matches[0].Id;
    }

    public IEnumerable<DonationTarget> Options(List<DonationTarget> targets)
    {
        var query = Search.Trim();
        if (query == "") return Matches;
        return targets.Where(t => t.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            t.Mail.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(25);
    }

    public string? Problem(List<DonationTarget> targets) => targets.Find(t => t.Id == TargetId) switch
    {
        null => "Anmeldung auswählen",
        { Draft.Selected: false } => "Zuerst die Anmeldung übernehmen",
        _ => null
    };
}

internal static class PayPalDonations
{
    public static async Task<List<DonationTarget>> Existing(ApplicationDbContext db, DateOnly from, DateOnly to,
        List<PayPalPayment> payments, CancellationToken token)
    {
        var seasonStart = ActionSeason.Start(ActionSeason.Year(from.ToDateTime(TimeOnly.MinValue)));
        var earliest = from.AddDays(-90).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var start = earliest > seasonStart ? earliest : seasonStart;
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var accounts = payments.Where(p => !p.IsDonation).ToDictionary(p => p.Key, p => p.Account);
        var candidates = await (
            from b in RegistrationAccounting.Bookings(db, db.Registrations.AsNoTracking())
            join r in db.Registrations on b.RegistrationId equals r.Id
            where b.Day >= start && b.Day < end
            join p in db.PayPalImports.Where(i => i.ExtraDonationCents == null && i.RegistrationId != null)
                on b.Id equals (p.OriginId ?? p.RegistrationId) into imports
            from payment in imports.DefaultIfEmpty()
            orderby b.Day descending, r.Customer
            select new { b.Id, b.RegistrationId, r.Customer, r.Mail, r.Street.Name, r.Housenumber, r.HousenumberPostfix,
                b.Point, RegistrationDate = b.Day, Key = payment == null ? null : payment.PaymentKey,
                PaidAt = payment == null ? null : payment.PaidAt }).ToListAsync(token);
        return candidates.Select(r => new DonationTarget(r.Id, r.Customer, r.Mail,
            $"{r.Name} {r.Housenumber}{r.HousenumberPostfix}", r.Point, r.RegistrationDate, r.PaidAt,
            accounts.GetValueOrDefault(r.Key ?? "", ""), null) { RegistrationId = r.RegistrationId }).ToList();
    }
}

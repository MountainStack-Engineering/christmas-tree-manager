using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

internal static class RegistrationMerge
{
    internal static string Normalize(string value) =>
        string.Join(' ', value.Normalize().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    // SQLite reserviert den Schreibzugriff bereits beim Transaktionsbeginn. Unter PostgreSQL
    // müssen auch zwei gleichzeitige Erstanmeldungen nacheinander nach Treffern suchen.
    internal static async Task LockAsync(ApplicationDbContext db, CancellationToken token = default)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE \"Registrations\" IN SHARE ROW EXCLUSIVE MODE", token);
    }

    private static string Combine(string first, string second, string separator) =>
        string.Join(separator, new[] { first, second }.SelectMany(s => s.Split(separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase));

    // Innerhalb der Schreibtransaktion aufrufen. Die bestehende ID bleibt auch für
    // Zahlungszuordnungen, Korrekturen und die Einsatzplanung stabil.
    internal static async Task<string?> TryMergeAsync(ApplicationDbContext db, RegistrationEntity incoming,
        string actor, CancellationToken token = default, bool editing = false)
    {
        var parts = editing
            ? await db.RegistrationParts.AsNoTracking().Where(p => p.RegistrationId == incoming.Id).ToListAsync(token)
            : [];
        var remainingTrees = (long)incoming.TreeCount - parts.Sum(p => (long)p.TreeCount);
        var remainingCents = incoming.DonationCents - parts.Sum(p => p.DonationCents);
        if (remainingTrees < 0 || remainingCents < 0)
            throw new SeasonException("Die Gesamtsumme darf die weiteren Buchungen nicht unterschreiten. Bitte Baumzahl und Betrag prüfen.");

        var name = Normalize(incoming.Customer);
        if (name.Length == 0) return null;
        var suffix = Normalize(incoming.HousenumberPostfix);
        var start = ActionSeason.Start(ActionSeason.Year(incoming.RegistrationDate));
        var end = start.AddYears(1);
        var candidates = await db.Registrations.AsNoTracking()
            .Where(r => r.Id != incoming.Id && r.StreetId == incoming.StreetId && r.Housenumber == incoming.Housenumber
                && r.RegistrationDate >= start && r.RegistrationDate < end)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).ToListAsync(token);
        var existing = candidates.FirstOrDefault(r => Normalize(r.HousenumberPostfix) == suffix && Normalize(r.Customer) == name);
        if (existing == null) return null;
        if (editing && (incoming.CollectionRevision != 0 || await db.RunAssignments.AnyAsync(a => a.RegistrationId == incoming.Id, token)))
            throw new SeasonException("Die Anmeldung hat bereits Einsatzdaten. Bitte die Zuordnung vor dem Zusammenführen prüfen.");
        if (existing.CollectionStatus != CollectionStatus.Open || incoming.CollectionStatus != CollectionStatus.Open)
            throw new SeasonException("Die Abholung wurde bereits geprüft. Bitte vor dem Zusammenführen im Einsatz wieder öffnen.");

        var trees = checked(existing.TreeCount + incoming.TreeCount);
        var cents = RegistrationEntity.ToCents(existing.Donation + incoming.Donation);
        var phone = Combine(existing.Phone, incoming.Phone, " / ");
        var mail = Combine(existing.Mail, incoming.Mail, "; ");
        var comment = Combine(existing.Comment, incoming.Comment, "\n");
        var version = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var count = await db.Registrations.Where(r => r.Id == existing.Id && r.EditVersion == existing.EditVersion
                && r.CollectionRevision == existing.CollectionRevision)
            .ExecuteUpdateAsync(set => set
                .SetProperty(r => r.TreeCount, trees)
                .SetProperty(r => r.DonationCents, cents)
                .SetProperty(r => r.Phone, phone)
                .SetProperty(r => r.Mail, mail)
                .SetProperty(r => r.Comment, comment)
                .SetProperty(r => r.EditVersion, version)
                .SetProperty(r => r.UpdatedAt, now)
                .SetProperty(r => r.UpdatedBy, actor), token);
        if (count != 1) throw new DbUpdateConcurrencyException("Diese Abholung wurde inzwischen geändert.");
        if (parts.Count > 0)
            await db.RegistrationParts.Where(p => p.RegistrationId == incoming.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.RegistrationId, existing.Id), token);
        db.RegistrationParts.Add(new RegistrationPart
        {
            Id = incoming.Id, RegistrationId = existing.Id, RegistrationPointId = incoming.RegistrationPointId,
            RegistrationDate = incoming.RegistrationDate, TreeCount = (uint)remainingTrees, DonationCents = remainingCents
        });
        return existing.Id;
    }
}

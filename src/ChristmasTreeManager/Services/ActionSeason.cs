using ChristmasTreeManager.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChristmasTreeManager.Services;

public sealed class SeasonException(string message) : Exception(message);

public static class ActionSeason
{
    // Maßgebend ist das Abholjahr. Anmeldedaten sind Kalendertage, Zahlungen echte Zeitstempel.
    public static int Year(DateTime date) => date.Month >= 7 ? date.Year + 1 : date.Year;
    public static DateTime Start(int year) => new(year - 1, 7, 1, 0, 0, 0, DateTimeKind.Utc);
    internal static DateTime LocalStartUtc(int year) => TimeZoneInfo.ConvertTimeToUtc(
        DateTime.SpecifyKind(Start(year), DateTimeKind.Unspecified), PayPalApi.Berlin);

    // PostgreSQL nimmt die Schreibsperre bereits vor der Prüfung. SQLite reserviert beim
    // Transaktionsbeginn den Schreibzugriff. So kann kein paralleler Abschluss überholt werden.
    internal static async Task RequireOpen(ApplicationDbContext db, IEnumerable<int> years, CancellationToken token = default)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE \"Registrations\" IN ROW EXCLUSIVE MODE", token);
        var requested = years.Distinct().ToArray();
        var closed = await db.SeasonReports.Where(x => requested.Contains(x.Year)).Select(x => (int?)x.Year).FirstOrDefaultAsync(token);
        if (closed != null) throw new SeasonException($"Die Aktion {closed} ist abgeschlossen. Bitte das Datum prüfen.");
    }
}

using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;

namespace ChristmasTreeManager.Services;

internal sealed class RegistrationBookingRow
{
    public required string Id { get; init; }
    public required string RegistrationId { get; init; }
    public required string PointId { get; init; }
    public required string Point { get; init; }
    public DateTime Day { get; init; }
    public long Trees { get; init; }
    public long Cents { get; init; }
}

internal static class RegistrationAccounting
{
    // Für die erste Buchung nur den Rest ansetzen. Jede weitere Buchung behält
    // ihre eigene Annahmestelle, ihren Tag und ihren eigenen Spendenanteil.
    internal static IQueryable<RegistrationBookingRow> Bookings(ApplicationDbContext db, IQueryable<RegistrationEntity> rows)
    {
        var ids = rows.Select(r => r.Id);
        var first = rows.Select(r => new RegistrationBookingRow
        {
            Id = r.Id, RegistrationId = r.Id, Day = r.RegistrationDate,
            PointId = r.RegistrationPointId, Point = r.RegistrationPoint.Name,
            Trees = (long)r.TreeCount - db.RegistrationParts.Where(p => p.RegistrationId == r.Id).Sum(p => (long)p.TreeCount),
            Cents = r.DonationCents - db.RegistrationParts.Where(p => p.RegistrationId == r.Id).Sum(p => p.DonationCents)
        });
        return first.Concat(db.RegistrationParts.Where(p => ids.Contains(p.RegistrationId)).Select(p => new RegistrationBookingRow
        {
            Id = p.Id, RegistrationId = p.RegistrationId, Day = p.RegistrationDate,
            PointId = p.RegistrationPointId, Point = p.RegistrationPoint.Name, Trees = (long)p.TreeCount, Cents = p.DonationCents
        }));
    }
}

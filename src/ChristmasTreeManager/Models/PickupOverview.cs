namespace ChristmasTreeManager.Models;

public sealed record PickupDay(DateTime Date, long Trees, int? Pickups, decimal? Revenue, decimal? Donations);
public sealed record PointTotal(string Name, long Trees, int Pickups, decimal? Revenue, decimal? AtSignup, decimal? Extra)
{
    public decimal? Donations => AtSignup + Extra;
    public decimal? Average => Pickups > 0 ? Donations / Pickups : null;
}
public sealed record OverviewPickup(string Id, string Customer, string RegistrationPointName,
    string Street, uint Number, string Postfix, uint Trees, string? TourId, string? TourName)
{
    public string Address => $"{Street} {Number}{Postfix}";
}

public sealed record PickupOverview(IReadOnlyList<PickupDay> Days, IReadOnlyList<PointTotal> Points,
    IReadOnlyList<OverviewPickup> Recent, bool ShowPickups, bool ShowMoney, decimal Unassigned = 0)
{
    public const decimal PricePerTree = 3;
    public long Trees { get; } = Days.Sum(day => day.Trees);
    public long Pickups { get; } = Days.Sum(day => (long)(day.Pickups ?? 0));
    public decimal Revenue { get; } = (decimal)(Days.Sum(day => (decimal)(day.Revenue ?? 0)) + (decimal)Unassigned);
    public decimal Donations => (decimal)(Days.Sum(day => (decimal)(day.Donations ?? 0)) + (decimal)Unassigned);
}

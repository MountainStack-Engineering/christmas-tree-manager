namespace ChristmasTreeManager.Models;

public sealed record PickupDay(DateTime Date, long Trees, int? Pickups, double? Revenue, double? Donations);
public sealed record PointTotal(string Name, long Trees, int Pickups, double? Revenue, double? AtSignup, double? Extra)
{
    public double? Donations => (double?)((decimal?)AtSignup + (decimal?)Extra);
    public double? Average => Pickups > 0 ? Donations / Pickups : null;
}
public sealed record OverviewPickup(string Customer, string Street, uint Number, string Postfix,
    uint Trees, string? TourId, string? TourName)
{
    public string Address => $"{Street} {Number}{Postfix}";
}

public sealed record PickupOverview(IReadOnlyList<PickupDay> Days, IReadOnlyList<PointTotal> Points,
    IReadOnlyList<OverviewPickup> Recent, bool ShowPickups, bool ShowMoney, double Unassigned = 0)
{
    public const double PricePerTree = 3;
    public long Trees { get; } = Days.Sum(day => day.Trees);
    public long Pickups { get; } = Days.Sum(day => (long)(day.Pickups ?? 0));
    public double Revenue { get; } = (double)(Days.Sum(day => (decimal)(day.Revenue ?? 0)) + (decimal)Unassigned);
    public double Donations => (double)(Days.Sum(day => (decimal)(day.Donations ?? 0)) + (decimal)Unassigned);
}

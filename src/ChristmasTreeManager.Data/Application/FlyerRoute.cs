namespace ChristmasTreeManager.Data.Application;

// Saisongebundener Druckplan, ohne Personen- oder Abholdaten.
public sealed class FlyerRoute
{
    public int Year { get; set; }
    public required string TourId { get; set; }
    public required string StreetKey { get; set; }
    public required string Summary { get; set; }
    public required string Directions { get; set; }
    public required byte[] Map { get; set; }
}

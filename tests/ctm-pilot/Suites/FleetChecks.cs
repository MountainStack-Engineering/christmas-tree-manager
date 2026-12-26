static class FleetChecks
{
    internal static void Check(Checks checks)
    {
        ChristmasTreeManager.Services.Access Reader(string scope) => ChristmasTreeManager.Services.Access.Of(true, false, "test", "Test",
            new Dictionary<string, string> { [Rights.ToursRead] = scope }, new HashSet<string> { "nord" });
        checks.That("AC6", "Die Einsatzübersicht erfordert das Leserecht für sämtliche Touren, auch per Direktlink",
            PageRights.DeniedText(Reader(Rights.AllTours), "sammeltag") == null &&
            PageRights.DeniedText(Reader(Rights.AssignedTours), "/Sammeltag/?x=1") != null &&
            PageRights.DeniedText(ChristmasTreeManager.Services.Access.Guest(false), "sammeltag") != null &&
            PageRights.DeniedText(Reader(Rights.AssignedTours), "collection-tours/nord/run") == null, "");

        var now = new DateTime(2027, 1, 9, 10, 0, 0, DateTimeKind.Utc);
        CompletedPickup Ago(int minutes, uint trees = 1) => new(now.AddMinutes(-minutes), trees);
        DateTime? Eta(params CompletedPickup[] done) => CollectionForecast.Estimate(done, 8, now);

        checks.That("AC6", "Prognose nutzt die Baumzahl zwischen den Meldungen einschließlich der laufenden Zeit",
            Eta(Ago(12, 8), Ago(7, 3), Ago(1)) == now.AddMinutes(24), "");
        checks.That("AC6", "Wenige, gebündelte oder veraltete Meldungen erzeugen keine Endzeit",
            Eta(Ago(12), Ago(1)) == null && Eta(Ago(2), Ago(1), Ago(0)) == null &&
            Eta(Ago(35), Ago(27), Ago(21)) == null && Eta(Ago(10), Ago(10), Ago(0)) == null, "");
        checks.That("AC6", "Alte, künftige und leere Rückmeldungen bestimmen die Geschwindigkeit nicht",
            Eta(Ago(61), Ago(15, 0), Ago(10), Ago(1), Ago(-1)) == null, "");
        checks.That("AC6", "Abgeschlossene Tour und unrealistische Hochrechnung haben keine Restzeit",
            CollectionForecast.Estimate([Ago(15), Ago(10), Ago(0)], 0, now) == null &&
            CollectionForecast.Estimate([Ago(45), Ago(10), Ago(0)], 10000, now) == null, "");
    }
}

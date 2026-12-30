static class RegistrationMergeChecks
{
    internal static async Task Run(IServiceProvider services, Checks checks)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, Accounts.Orga)], "Pilot"));
        await sp.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
        var service = sp.GetRequiredService<ApplicationDbService>();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PayPal:ClientId"] = "test", ["PayPal:ClientSecret"] = "fixture", ["Aktion:Abholtag"] = "2027-01-09"
        }).Build();
        var scopes = sp.GetRequiredService<IServiceScopeFactory>();
        var access = sp.GetRequiredService<AccessService>();
        var review = new OperationsReview(scopes, access, config);
        var reports = new SeasonReportService(scopes, access, config);
        await Store.Query(services, async db =>
        {
            db.RegistrationPoints.Add(new RegistrationPointEntity { Id = Stock.SecondPointId, Name = "PayPal", Address = "Online" });
            return await db.SaveChangesAsync();
        });
        Task<Registration> Add(string customer, string suffix = "B") => service.CreateRegistration(Accounts.Orga, new Registration
        {
            RegistrationDate = new DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc), Customer = customer,
            RegistrationPointId = Stock.PointId, StreetId = Stock.Ahornweg, Housenumber = 7,
            HousenumberPostfix = suffix, Donation = 4.25m, TreeCount = 1, Comment = "Am Tor"
        });
        var previous = await Stock.AddPickup(services, "Lena Winter", Stock.Ahornweg, 7, "B", 15, 2, 10m);
        await Store.Query(services, db => db.Registrations.Where(r => r.Id == previous).ExecuteUpdateAsync(s =>
            s.SetProperty(r => r.RegistrationDate, new DateTime(2025, 12, 15, 0, 0, 0, DateTimeKind.Utc))));
        var lena = await Add("Lena Winter");
        checks.That("AC6", "Identische Anmeldung der Vorsaison bleibt unverändert", lena.Id != previous &&
            await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == previous && r.TreeCount == 2)), "");
        var stale = await service.GetRegistrationById(lena.Id!);
        var neighbor = await Add("Leni Winter");
        var suffix = await Add("Lena Winter", "");
        checks.That("AC6", "Gleiche Hausnummer mit anderem Namen oder Zusatz bleibt getrennt und ohne Hinweis",
            (await review.Read(false, 0)).Count == 0 && (await service.GetPickupOverview()).Pickups == 3, "");
        await service.DeleteRegistration(neighbor.Id!);
        await service.DeleteRegistration(suffix.Id!);

        using var paypal = new PayPalFixture();
        var importer = new PayPalImporter(scopes, access, paypal, config);
        var date = new DateOnly(2026, 12, 21);
        var preview = await importer.PreviewAsync(date, date);
        var payment = preview.Rows.Single(r => r.Form.Customer == "Lena Winter");
        payment.Selected = true;
        preview.Donations.Single(d => d.Source.TransactionId == "GIFT1").Selected = true;
        await importer.ImportAsync(preview, Stock.SecondPointId);
        var next = await importer.PreviewAsync(date, date);
        var gift = next.Donations.Single(d => d.Open && d.Source.TransactionId == "GIFT2");
        gift.Selected = true;
        await importer.ImportAsync(next, "");
        var updated = await service.GetRegistrationById(lena.Id!);
        var originalNames = await Store.Query(services, db => ExportPersonName.PayPalIds(db, [lena.Id!]));
        checks.That("AC6", "Zusammengeführte PayPal-Zahlungen und Zusatzspenden ändern die Namensreihenfolge der Erstanmeldung nicht",
            !originalNames.Contains(lena.Id!), "");
        var dashboard = await service.GetPickupOverview();
        var report = (await reports.LoadAsync(2027)).Summary;
        checks.That("AC6", "Eine Abholung, zwei Annahmestellen, zwei Zusatzspenden und centgenaue Summen in Start und Jahresbericht",
            updated is { TreeCount: 3, Donation: 16.75m, Comment: "Am Tor" }
            && dashboard is { Pickups: 1, Revenue: 41.75m, Donations: 32.75m, Trees: 3 }
            && dashboard.Points.Single(p => p.Name == Stock.PointName) is { Revenue: 4.25m, Trees: 1, Donations: 1.25m }
            && dashboard.Points.Single(p => p.Name == "PayPal") is { Revenue: 37.50m, Trees: 2, Extra: 25m }
            && dashboard.Recent.Single().RegistrationPointName == $"{Stock.PointName} · PayPal"
            && dashboard.Days.Single(d => d.Date.Day == 21).Revenue == 37.50m
            && report is { Registrations: 1, Trees: 3, Revenue: 41.75m, Donations: 32.75m }
            && report.Points.Single(p => p.Name == "PayPal") is { Trees: 2, Revenue: 37.50m, LaterDonations: 25m },
            $"{dashboard} {report}");
        var conflict = false;
        try { await service.UpdateRegistration(Accounts.Orga, lena.Id!, stale!); }
        catch (DbUpdateConcurrencyException) { conflict = true; }
        checks.That("AC6", "Offenes Formular kann die inzwischen addierte Zahlung nicht überschreiben", conflict, "");

        var other = await Add("LENA   winter", " b ");
        checks.That("AC6", "Erneute manuelle Anmeldung addiert Bäume und Betrag ohne doppelte Hinweise",
            other.Id == lena.Id && other.TreeCount == 4 && other.Donation == 21m && other.Comment == "Am Tor", "");
        var smaller = await service.GetRegistrationById(lena.Id!);
        smaller!.Donation = 1m;
        var rejected = false;
        try { await service.UpdateRegistration(Accounts.Orga, lena.Id!, smaller); }
        catch (SeasonException) { rejected = true; }
        checks.That("AC6", "Die Korrektur des Gesamtbetrags kann keine andere Buchung aufzehren",
            rejected && (await service.GetPickupOverview()).Revenue == 46m, "");
        var corrected = await Add("Lena Winterr");
        other.Customer = corrected.Customer;
        var moved = await service.UpdateRegistration(Accounts.Orga, lena.Id!, other);
        var totals = await service.GetPickupOverview();
        checks.That("AC6", "Korrektur auf identischen Namen übernimmt auch Teilbuchungen und alle PayPal-Verweise",
            moved.Id == corrected.Id && moved.TreeCount == 5 && totals.Pickups == 1 && totals.Revenue == 50.25m
            && totals.Points.Single(p => p.Name == "PayPal").Revenue == 37.50m
            && await Store.Query(services, db => db.PayPalImports.CountAsync(p => p.RegistrationId == moved.Id)) == 3, "");
        await Store.Query(services, db => db.Registrations.Where(r => r.Id == moved.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.CollectionStatus, CollectionStatus.Collected)));
        var locked = false;
        try { await Add("Lena Winterr"); }
        catch (SeasonException) { locked = true; }
        checks.That("AC6", "Abgeschlossene Abholung erhält keine unbestätigten Bäume",
            locked && (await service.GetPickupOverview()).Trees == 5, "");
        await service.DeleteRegistration(moved.Id!);
        checks.That("AC6", "Nach Löschen bleiben keine Teilbuchungen zurück, die Zahlungen bleiben gegen Doppelimport geschützt",
            await Store.Query(services, async db => !await db.RegistrationParts.AnyAsync()
                && await db.PayPalImports.CountAsync(p => p.RegistrationId == null) == 3), "");
    }
}

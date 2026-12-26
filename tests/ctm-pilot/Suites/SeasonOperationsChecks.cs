static class SeasonOperationsChecks
{
    internal static async Task Check(IServiceProvider services, AppBackend app, Checks checks)
    {
        VoiceChecks.Check(checks);
        FleetChecks.Check(checks);
        await Accounts.Seed(app);
        await Enforcement.SeedStock(services);
        await Grants.SwitchOn(app);
        await VoiceAssistantChecks.Run(services, checks);
        await ExpiredSession(services, app, checks);
        var email = Accounts.Orga;
        var id = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Anna Ahorn").Select(r => r.Id).SingleAsync());
        var a = (await Enforcement.AsAccount(services, email, svc => svc.GetRegistrationById(id)))!;
        var b = (await Enforcement.AsAccount(services, email, svc => svc.GetRegistrationById(id)))!;
        var stale = (await Enforcement.AsAccount(services, email, svc => svc.GetPickupRowById(id)))!;
        checks.That("AC6", "Eurobeträge summieren sich centgenau",
            PickupForm.TryParseAmount("0,10", out var ten) && PickupForm.TryParseAmount("0,20", out var twenty)
            && ten + twenty == 0.30m && !PickupForm.TryParseAmount("3,001", out _), "");
        a.Comment = "Korrektur A";
        a.Donation = 23.41m;
        await Enforcement.AsAccount(services, email, svc => svc.UpdateRegistration(email, id, a));
        b.TreeCount = 3;
        var rejected = false;
        try { await Enforcement.AsAccount(services, email, svc => svc.UpdateRegistration(email, id, b)); }
        catch (DbUpdateConcurrencyException) { rejected = true; }
        checks.That("AC6", "Gleichzeitige Änderungen verlieren keine Daten und schreiben nur einen Verlaufseintrag",
            rejected && await Store.Query(services, async db =>
                await db.Registrations.AnyAsync(r => r.Id == id && r.Comment == "Korrektur A" && r.TreeCount == 2 && r.DonationCents == 2341) &&
                await db.PickupChanges.CountAsync(c => c.PickupId == id && !c.Action.Contains("Korrektur A")) == 1), "");

        async Task<bool> DeleteRejected(PickupRow seen)
        {
            try { await Enforcement.AsAccount(services, email, svc => svc.DeleteRegistration(id, seen)); }
            catch (DbUpdateConcurrencyException) { return true; }
            return false;
        }
        checks.That("AC6", "Alte Listen löschen keine korrigierten Anmeldungen", await DeleteRejected(stale), "");
        var fresh = (await Enforcement.AsAccount(services, email, svc => svc.GetPickupRowById(id)))!;
        await Store.Query(services, db => db.Registrations.Where(r => r.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.CollectionRevision, r => r.CollectionRevision + 1)));
        checks.That("AC6", "Fahrzeugmeldung verhindert Löschen aus einem älteren Stand", await DeleteRejected(fresh), "");

        await DispatchChecks(services, checks);
        var before = await Enforcement.AsAccount(services, email, async svc => (await svc.GetRegistrationsForCollectionTour(Stock.NordId)).Count());
        await Store.Query(services, db => db.Registrations.Where(r => r.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.RegistrationDate, new DateTime(2025,12,10,0,0,0,DateTimeKind.Utc))));
        var board = await Enforcement.AsAccount(services, email, svc => svc.GetPickupOverview());
        var stops = await Enforcement.AsAccount(services, email, async svc => (await svc.GetRegistrationsForCollectionTour(Stock.NordId)).Count());
        checks.That("AC6", "Fremdes Aktionsjahr fehlt in Übersicht, Export und Abholungsliste", board.Pickups == 3 && stops == before - 1 &&
            (await Enforcement.AsAccount(services, email, svc => svc.GetPickupRows())).All(r => r.Id != id), "");
    }

    private static async Task ExpiredSession(IServiceProvider services, AppBackend app, Checks checks)
    {
        await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        await using var page = await UiSession.Start<More>(services, "more", signedIn: true);
        var config = services.GetRequiredService<IConfiguration>();
        var previous = config["Entra:Mode"];
        try
        {
            // Der zuvor angemeldete Principal ist im bestehenden Circuit nicht mehr gültig.
            config["Entra:Mode"] = "Only";
            page.Nav.Place("registrations?seite=2");
            await page.Show<Registrations>();
            var redirect = page.Nav.Navigations.Single();
            checks.That("AC6", "Ungültige Sitzung öffnet die Anmeldung mit lokalem Rücksprung und ohne Rechtefehler",
                redirect.ForceLoad && redirect.Uri.EndsWith("/login?info=expired&redirectUrl=registrations%3Fseite%3D2")
                && !page.PageShown<Registrations>() && page.Errors.Count == 0, page.ErrorText);
        }
        finally { config["Entra:Mode"] = previous; }
    }

    private static async Task DispatchChecks(IServiceProvider services, Checks checks)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        await provider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, Accounts.Orga)], "Pilot"))));
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        var access = provider.GetRequiredService<AccessService>();
        var config = provider.GetRequiredService<IConfiguration>();
        var runs = new CollectionRunService(factory, access, config);
        var command = new DispatchService(factory, access, runs, config, new RunUpdates());
        const string north = Stock.NordId, south = Stock.SuedId;
        await command.Send(north, "Bitte melden");
        var message = (await command.Radio(north, null)).Inbox.Single();
        checks.That("AC6", "Fahrzeugnachrichten landen nur bei der gewählten Tour",
            (await command.Radio(south, null)).Inbox.Count == 0, "");
        await command.FromCrew(north, null, DispatchKind.Received, reply: message.Id);
        await command.FromCrew(north, null, DispatchKind.Problem, "Zufahrt");
        var problem = (await command.Read(0)).Pending.Single();
        await command.Send(north, "Gelöst", problem.Id);
        checks.That("AC6", "Bestätigte Nachrichten und gelöste Probleme bleiben nur im Protokoll",
            (await command.Read(0)).Pending.Count == 0 && (await command.Read(0)).Total == 4, "");
        var first = (await runs.LoadAsync(north)).Stops.First();
        await runs.SetStatusAsync(first, CollectionStatus.Missing);
        var missing = (await runs.LoadAsync(north)).Stops.First(s => s.Id == first.Id);
        await command.Assign(south, [missing], true);
        var moved = (await runs.LoadAsync(south)).Stops.Single(s => s.Id == first.Id);
        checks.That("AC6", "Nachsammlung öffnet genau eine Abholung und sperrt die alte Tour",
            moved.Status == CollectionStatus.Open && !(await runs.LoadAsync(north)).Stops.Any(s => s.Id == first.Id)
            && !await runs.SetStatusAsync(missing, CollectionStatus.Collected), "");
        var stale = false;
        try { await command.Assign(north, [moved, missing], true); }
        catch (SeasonException) { stale = true; }
        checks.That("AC6", "Fehlerhafte Sammelzuteilungen bleiben ohne Teiländerungen",
            stale && (await runs.LoadAsync(south)).Stops.Contains(moved), "");
        await command.Assign(north, [moved], false);
        checks.That("AC6", "Unterstützung behält die ursprüngliche Baumzahl",
            (await runs.LoadAsync(north)).Stops.Single(s => s.Id == moved.Id).Trees == first.Trees, "");
    }
}

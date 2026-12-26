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

        var before = await Enforcement.AsAccount(services, email, async svc => (await svc.GetRegistrationsForCollectionTour(Stock.NordId)).Count());
        await Store.Query(services, db => db.Registrations.Where(r => r.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.RegistrationDate, new DateTime(2025,12,10,0,0,0,DateTimeKind.Utc))));
        var board = await Enforcement.AsAccount(services, email, svc => svc.GetPickupOverview());
        var stops = await Enforcement.AsAccount(services, email, async svc => (await svc.GetRegistrationsForCollectionTour(Stock.NordId)).Count());
        checks.That("AC6", "Fremdes Aktionsjahr fehlt in Übersicht, Export und Abholungsliste", board.Pickups == 3 && stops == before - 1 &&
            (await Enforcement.AsAccount(services, email, svc => svc.GetPickupRows())).All(r => r.Id != id), "");
    }
}

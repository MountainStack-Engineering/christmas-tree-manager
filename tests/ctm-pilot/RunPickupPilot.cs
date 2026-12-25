#:property TargetFramework=net10.0
#:property PublishAot=false
#:property NoWarn=$(NoWarn);BL0006;CS1998
#:project ../../src/ChristmasTreeManager/ChristmasTreeManager.csproj

// CTM: Abholpilot, Arbeitsoberfläche, Sammlung und Annahmestellen (Issues #9, #16, #17 und #18),
// Benutzer und Rollen (Issue #21, Paket P6 der Spezifikation 14), Anmeldung und Profil (Issue #20, Paket P5),
// die Seite zum Bearbeiten einer Straße über ihre ID (Issue #41, Teil von P3) und die Zettelverteilung (Issue #19, Paket P4).
//
// Browserloser Durchlauftest gegen das App-Projekt. Er rendert die echten Blazor-Komponenten im
// gemeinsamen Rahmen (MainLayout mit der Seite „Abholung erfassen“, der Abholungsliste und „Mehr“,
// dazu RegistrationsForCollectionTour, die Seiten der Annahmestellen: Liste, „Neue Annahmestelle“
// und Bearbeiten, und die Seiten der Zettelverteilung: Tourliste, „Neue Zetteltour“, Bearbeiten und
// Tourdetail samt Exportdialog) serverseitig, löst die Formularereignisse wie der Browser aus
// und nutzt die echte EF-Core-Speicherung in frischen, temporären SQLite-Datenbanken mit
// synthetischen Daten. Nur die Browserdienste (JavaScript-Interop, Navigation) sind ersetzt.
//
// Für Benutzer und Rollen läuft zusätzlich die echte App im selben Prozess an der Loopback-Adresse: Die Seiten
// sprechen über den SecurityService mit ihren Identity-Endpunkten, angemeldet wird über den Anmeldeweg der App.
// Die Zugriffstests rufen die Verwaltungsseiten dort außerdem über den Router der App auf, als Gast und angemeldet.
//
// Rollenrechte (Issue #36, Paket P1 der Spezifikation 32): Rechteseite, Entscheider, Verwaltungsregeln, Übergang
// mit Startbelegung und die Durchsetzung in Fachdienst, Fachseiten, Exporten und Technikadressen, gegen die echte
// App im selben Prozess und gegen gerenderte Seiten.
//
// Die P5-Suite rendert die App über ihren Router (Routes.razor) und spricht für Anmeldung, Registrierung,
// Passwortanfrage und Passwortänderung über HTTP mit einem Testhost an der Loopback-Adresse. Der Testhost
// baut den Kontoteil von Program.cs nach: AccountController, Identity und Cookie-Sitzungen der App auf
// SQLite, mit einem eigenen Test-Postfach.
//
// Die P4-Suite (Issue #19) bedient Tourliste, Formular, Tourdetail und Exportdialog der Zettelverteilung und lädt
// jede Datei über die Adresse des Dialogs durch den echten ExportController: CSV und Excel werden gelesen, im PDF
// der Text samt seiner Position auf der Seite.
//
// Kennzeichen: Die Beispiele des Pakets P1 heißen P1-E1 bis P1-E7, die des Pakets P2 P2-E1 bis P2-E12, das des
// Pakets P3 P3-E6, die des Pakets P6 (Issue #21) P6-E1 bis P6-E6, die des Pakets P5 (Issue #20) P5-E1 bis P5-E9
// neben P5-K1 bis P5-K5, die Kriterien des Pilots aus Issue #9 Pilot-AC1 bis Pilot-AC3. Die bloßen IDs E1 bis E12 und
// AC1 bis AC6 gehören Issue #36, I50-AC1 und I50-AC2 dem Startprotokoll ohne Verbindungsdaten (Issue #50).
//
// Aufruf aus dem Repository-Wurzelverzeichnis:
//   dotnet run --file tests/ctm-pilot/RunPickupPilot.cs
// Exitcode 0 = alle Prüfungen grün und jede Kriteriums-ID der sechs Suiten geprüft, 1 = mindestens eine Abweichung.
//
// Derselbe Lauf gehört zum Release-Build der Projektmappe (tests/ctm-pilot-build/CtmPilot.csproj) und
// damit zur Prüfung „verify“ der CI: Eine Abweichung lässt den Build scheitern.

using ChristmasTreeManager.Components;
using ChristmasTreeManager.Components.Layout;
using ChristmasTreeManager.Components.Pages;
using ChristmasTreeManager.Configuration;
using ChristmasTreeManager.Controllers;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using RouteAttribute = Microsoft.AspNetCore.Components.RouteAttribute;
using System.IO.Compression;
using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Infrastructure.Identity;
using ChristmasTreeManager.Models;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;
using Microsoft.OData.ModelBuilder;
using Radzen;
using Radzen.Blazor;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Toolbelt.Blazor.Extensions.DependencyInjection;
using Toolbelt.Blazor.HotKeys2;

// Die App legt keine Kultur fest. Der Lauf nimmt die invariante Kultur, damit jede deutsche
// Schreibweise (Betrag, Datum, Sortierung) aus dem Code kommt und nicht vom Testrechner.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

var checks = new Checks();
var pickupIds = new List<string>();
Console.WriteLine($"Radzen.Blazor {typeof(RadzenDialog).Assembly.GetName().Version}");

// G5: Der ganze Lauf hat ein Test-Postfach statt echtem E-Mail-Versand. Jeder Store bekommt dessen Einstellungen.
await using var mailbox = new TestMailbox();
Store.Mailbox = mailbox;
await Store.Run(checks, "Testkonfiguration: Test-Postfach, P1-K8", (services, _) => Mail.MailboxReceivesWhatTheAppSettingsSend(services, checks, mailbox));

// Pilot-AC3: Der Pilotdurchlauf läuft zweimal, jedes Mal auf einem neuen, frischen synthetischen Store.
foreach (var run in new[] { 1, 2 })
{
    await Store.Run(checks, $"Pilot-Durchlauf {run} von 2", async (services, databaseWasNew) =>
    {
        checks.That("Pilot-AC3", $"Durchlauf {run}: Store ist neu", databaseWasNew, "Datenbankdatei existiert bereits");
        await Pilot.CreateDatabaseWithSyntheticData(services, checks, run);
        // Straßen wie in der Anleitung über Straßen -> Neue Straße mit gewählter Sammlungstour anlegen.
        await Pilot.CreateStreetThroughForm(services, checks, Synthetic.TargetStreetName, Synthetic.TargetTourName, Synthetic.TargetTourId);
        await Pilot.CreateStreetThroughForm(services, checks, Synthetic.OtherStreetName, Synthetic.OtherTourName, Synthetic.OtherTourId);

        // Pilot-AC2: fehlende Straße über „Speichern“, fehlende Hausnummer über „Speichern & neu“, beide über Strg+Enter.
        await Pilot.MissingAddressScenario(services, checks, Pilot.MissingField.Street, Pilot.Trigger.SaveButton);
        await Pilot.MissingAddressScenario(services, checks, Pilot.MissingField.Housenumber, Pilot.Trigger.SaveAndNewButton);
        await Pilot.MissingAddressScenario(services, checks, Pilot.MissingField.Street, Pilot.Trigger.CtrlEnterHotKey);
        await Pilot.MissingAddressScenario(services, checks, Pilot.MissingField.Housenumber, Pilot.Trigger.CtrlEnterHotKey);

        // Pilot-AC1 + Pilot-AC3: gültige Abholung mit zwei Bäumen, danach Solltour und Gegentour über neuen Kontext.
        var pickupId = await Pilot.ValidPickupScenario(services, checks);
        if (pickupId is not null) pickupIds.Add(pickupId);
    });
}

checks.That("Pilot-AC3", "Beide Durchläufe haben je eine eigene Abholung erzeugt", pickupIds.Count == 2 && pickupIds.Distinct().Count() == 2,
    $"Abhol-IDs: [{string.Join(", ", pickupIds)}]");

// Beispiele P1-E1 bis P1-E5 und die Regeln der Erfassung, auf einem eigenen frischen Bestand.
await Store.Run(checks, "Erfassung: P1-E1 bis P1-E5, P1-K2, P1-K3", async (services, _) =>
{
    await Stock.SeedMasterData(services);
    await Capture.P1_E2_MissingStreetOnSave(services, checks);
    await Capture.P1_E3_MissingHousenumberOnCtrlEnter(services, checks);
    await Capture.P1_E1_SaveReportsTour(services, checks);
    await Capture.P1_E5_SaveWarnsWithoutTour(services, checks);
    await Capture.P1_E4_SaveAndNewKeepsDateAndPoint(services, checks);
    await Capture.PrefillOnOpen(services, checks);
    await Capture.CtrlEnterSavesWithUntouchedAmount(services, checks);
    await Capture.FormRules(services, checks);
    await Capture.SaveGuards(services, checks);
    await Capture.SessionList(services, checks);
    await Capture.TourAssignedWhileFormIsOpen(services, checks);
});

// Beispiele P1-E6 und P1-E7 und die Regeln der Liste, auf einem eigenen frischen Bestand.
await Store.Run(checks, "Liste: P1-E6, P1-E7, P1-K4", async (services, _) =>
{
    await Stock.SeedMasterData(services);
    await Listing.SeasonStart(services, checks);
    await Stock.SeedThreePickups(services);
    await Listing.P1_E6_SearchFindsOneRow(services, checks);
    await Listing.P1_E7_SearchWithoutHit(services, checks);
    await Listing.RenderedSelection(services, checks);
    await Listing.RowActionsAndExport(services, checks);
    await Listing.SavedIdIsInput(services, checks);
    await Listing.EditedRowLeavesSearch(services, checks);
});

// Löschen direkt aus der frisch geöffneten Liste, auf einem eigenen Bestand, den vorher keine Sitzung berührt hat.
await Store.Run(checks, "Liste: Löschen ohne vorherigen Dialog, P1-K4", async (services, _) =>
{
    await Stock.SeedMasterData(services);
    await Stock.SeedThreePickups(services);
    await Listing.DeleteFromFreshList(services, checks);
});

// Suche und beide Filter zusammen an der gerenderten Liste, auf einem Bestand mit zwei Annahmestellen.
await Store.Run(checks, "Liste: kombinierte Auswahl, P1-K4", async (services, _) =>
{
    await Stock.SeedMasterData(services);
    await Stock.SeedTwoPointsPickups(services);
    await Listing.RenderedCombination(services, checks);
});

// Gemeinsamer Rahmen: Menüs, Konto, Unterseiten, Zugriffsschutz.
await Store.Run(checks, "Rahmen: P1-K1, P1-K8", async (services, _) =>
{
    await Stock.SeedMasterData(services);
    await Stock.SeedThreePickups(services);
    await Frame.Menus(services, checks);
    await Frame.Account(services, checks);
    await Frame.SubPages(services, checks);
    await Frame.Accessibility(services, checks);
});

// ---- Paket P6: Benutzer und Rollen (Issue #21). Jeder Abschnitt hat einen frischen Bestand mit den Konten des
// Testbestands und die echte App im selben Prozess; die Beispiele laufen als P6-E1 bis P6-E6. ----
checks.Package = "P6";
var mailsBeforeP6 = mailbox.Messages.Count;

await Store.RunWithApp(checks, "Benutzer: P6-E1 bis P6-E3, P6-K1, P6-K3, P6-K4", async (services, app) =>
{
    await Accounts.Seed(app);
    await Users.P6_E1_CreateUserWithRole(services, app, checks);
    await Users.P6_E2_EditRoles(services, app, checks);
    await Users.P6_E3_DeleteUser(services, app, checks);
    await Users.ListAndForm(services, app, checks);
    await Users.FormMessages(services, app, checks);
    await Users.EmailFollowsLogin(services, app, checks);
    await Users.PasswordOnEdit(services, app, checks);
    await Users.SavedTogetherOrNotAtAll(services, app, checks);
    await Users.DeleteQuestion(services, app, checks);
    await Users.UnknownAccount(services, checks);
    await Access.Endpoints(app, checks);
    await Access.Pages(app, checks);
    await Access.Changes(services, app, checks);
    await Operability.Pages(services, app, checks);
});

await Store.RunWithApp(checks, "Rollen anlegen: P6-E4, P6-E5, P6-K2", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleList.P6_E4_CreateRole(services, app, checks);
    await RoleList.P6_E5_DuplicateRole(services, app, checks);
    await RoleList.FormAndOwnPage(services, app, checks);
});

await Store.RunWithApp(checks, "Rollen löschen: P6-E6, P6-K2", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleList.P6_E6_DeleteRole(services, app, checks);
    await RoleList.CancelAndRejectedDelete(services, app, checks);
});

await Store.RunWithApp(checks, "Rollen: Leerzustand, Namen als Text, Rückfrage ohne und mit zwei Konten, P6-K2", async (services, app) =>
{
    await Accounts.Seed(app, withRoles: false);
    await RoleList.EmptyStates(services, checks);
    await RoleList.NamesAreText(services, app, checks);
});

Access.Sources(checks);
Rules.AccountStyles(checks);
checks.That("P6-K4", "Kein Ablauf der Benutzer- und Rollenverwaltung hat eine E-Mail ausgelöst; das Test-Postfach ist unverändert",
    mailbox.Messages.Count == mailsBeforeP6, $"vorher={mailsBeforeP6}, nachher={mailbox.Messages.Count}");
checks.Package = "P1";

Frame.ProtectedRoutesAndSources(checks);
Rules.Selection(checks);
Rules.FormModel(checks);
Rules.ExportContract(checks);
Rules.Stylesheet(checks);
checks.Package = "P2";
await CollectionExamples.Run(checks);
checks.Package = "P3";
await RegistrationPointExamples.Run(checks, mailbox);
// Issue #41: Straße über ihre ID öffnen und Zetteltour mit Zettelzahl speichern. Kennungen I41-AC1 bis I41-AC4.
checks.Package = StreetPageExamples.Package;
await StreetPageExamples.Run(checks, mailbox);
// P4 (Issue #19): Zettelverteilung. P4-E1 bis P4-E11.
checks.Package = "P4";
await DistributionExamples.Run(checks, mailbox);
checks.Package = "P1";
Mail.NoFlowSentMail(checks, mailbox);

// P5 (Issue #20): Anmeldung und Profil. Eigene Testhosts mit eigenem Test-Postfach; das Postfach oben bleibt unberührt.
// Seine Beispiele laufen als P5-E1 bis P5-E9.
checks.Package = "P5";
await AccountExamples.RunAll(checks);

// ---- Issue #36: Rollenrechte. Die bloßen IDs AC1 bis AC6 und E1 bis E12 gehören ab hier diesem Issue. ----
checks.Package = "P36";
RoleRights.Catalog(checks);
await Store.RunWithApp(checks, "Rollenrechte vor dem Einschalten: AC4", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleRights.BeforeSwitchOn(services, app, checks);
});
await Store.RunWithApp(checks, "Rechteseite: E1, AC1", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleRights.E1_CancelDiscardsSaveKeeps(services, app, checks);
});
await Store.RunWithApp(checks, "Konto ohne Fachrecht: E2, AC5", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleRights.E2_AccountWithoutRights(services, app, checks);
});
await Store.RunWithApp(checks, "Vergabegrenze: E3, AC4", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleRights.E3_NoGrantBeyondOwn(services, app, checks);
});
await Store.RunWithApp(checks, "Eigenes Konto: E4, AC4, AC5", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleRights.E4_OwnAccountRefused(services, app, checks);
});
await Store.RunWithApp(checks, "Letzter Verwaltungszugang: E5, AC4", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleRights.E5_LastAdminStays(services, app, checks);
});
await Store.RunWithApp(checks, "Entzug wirkt sofort: AC2", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleRights.AC2_RevokeOnNextAction(services, app, checks);
});
await Store.RunWithApp(checks, "Datei- und Technikadressen: AC3", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleRights.AC3_FileAndTechnicalAddresses(app, checks);
});
await Store.RunWithApp(checks, "Eingebautes Konto, Rollenanlage, Rollenseite und Anmeldestatus: AC3, AC4, AC5", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleRights.AC4_BuiltInAccountAndRoleWrites(services, app, checks);
});
await RoleRights.E6_SwitchOnWritesStart(checks);
await RoleRights.E7_IncompleteSetupAborts(checks);
await RoleRights.E8_SecondStartChangesNothing(checks);
await Store.RunWithApp(checks, "Entzug einer von zwei Rollen: E9, AC2", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.E9_RoleRevokedWhilePageOpen(services, app, checks);
});
await Store.RunWithApp(checks, "Doppelt vergebenes Recht: E10, AC2", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.E10_DoubleGrantedRead(services, app, checks);
});
await Store.RunWithApp(checks, "Offene Tour und neues Löschrecht: AC2", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC2_OpenTourAndNewDeleteRight(services, app, checks);
});
await Store.RunWithApp(checks, "Offene Tourliste: AC2", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC2_OpenTourListSearch(services, app, checks);
});
await Store.RunWithApp(checks, "Offene Tour- und Straßenlisten, nächste Tabellenaktion: AC2", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC2_OpenListsNextAction(services, app, checks);
});
await Store.RunWithApp(checks, "Vorschau gleich Datei: AC3", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC3_PreviewEqualsFile(services, app, checks);
});
await Store.RunWithApp(checks, "Feldgrenzen der Dateien, Zetteltouren und Start: AC3", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC3_FileFieldsAndPages(services, app, checks);
});
await Store.RunWithApp(checks, "Offene Zetteltouren und Straßen einer Zetteltour: AC2, AC3", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC2_OpenFlyerTables(services, app, checks);
});
await Store.RunWithApp(checks, "Formatwechsel im offenen Zetteltour-Export nach Entzug des Straßenrechts: AC2", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC2_OpenFlyerExportFormatChange(services, app, checks);
});
await Store.RunWithApp(checks, "Felder der Zettelverteilung im Fachdienst: AC3", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC3_FlyerServiceFields(services, app, checks);
});
await Store.RunWithApp(checks, "Tourteam druckt die eigene Tour: E11, AC3", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.E11_TourTeamPrintsOwnTour(services, app, checks);
});
await Store.RunWithApp(checks, "Abgewiesenes Löschen: E12, AC3", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.E12_DeleteWithPickupsRefused(services, app, checks);
});
await Store.RunWithApp(checks, "Löschen bei gleichzeitiger Zuordnung, zwei Datenkontexte: AC3", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC3_DeleteWhileMovedKeepsPickup(services, app, checks);
});
await Store.RunWithApp(checks, "Offene Exportauswahl der Annahmestellen nach Entzug: AC2", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC2_OpenPointsExportChoice(services, app, checks);
});
await Store.RunWithApp(checks, "Regel 5 mit der Entwickleranmeldung und dem letzten gespeicherten Recht: AC4", async (services, app) =>
{
    await Accounts.Seed(app);
    await RoleRights.AC4_DeveloperKeepsLastRight(services, app, checks);
});
await Store.RunWithApp(checks, "Tourauswahl der Straßenpflege und des Abholungsfilters mit Tourteam: AC2", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC2_TourChoiceWithTourTeam(services, app, checks);
});
await Store.RunWithApp(checks, "Korrektur als Annahme ohne geladene Stammdaten: AC3", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC3_CorrectAsAnnahme(services, app, checks);
});
foreach (var street in new[] { true, false })
{
    await Store.RunWithApp(checks, street ? "Alte Straße nach Umzug löschen" : "Alte Annahmestelle nach Umzug löschen", async (services, app) =>
    {
        await Accounts.Seed(app);
        await Enforcement.AC3_DeleteAfterMove(services, app, checks, street);
    });
}
await Store.RunWithApp(checks, "Inventar der Seiten, Dateien und Fachdienstmethoden: AC3", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC3_Inventory(services, app, checks);
});
await Store.RunWithApp(checks, "Jahresabschluss mit Vorschau, Sperre und Löschprüfung", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.SeedStock(services);
    await Grants.SwitchOn(app);
    await Enforcement.SeasonClose(services, checks);
});
await Store.RunWithApp(checks, "PayPal-Import mit simuliertem Konto", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.SeedStock(services);
    await Grants.SwitchOn(app);
    checks.That("AC6", "PayPal ist für die Annahme vor dem ersten HTTP-Aufruf gesperrt",
        !await Enforcement.CheckPayPal(services, Accounts.Annahme), "");
    checks.That("AC6", "Die Orga kann PayPal-Zahlungen übernehmen",
        await Enforcement.CheckPayPal(services, Accounts.Orga, checks), "");
});
await Store.RunWithApp(checks, "Automatischer PayPal-Import mit simuliertem Konto", async (services, app) =>
{
    await Stock.SeedMasterData(services);
    await Store.Query(services, async db =>
    {
        (await db.RegistrationPoints.SingleAsync(p => p.Id == Stock.PointId)).Name = "PayPal";
        return await db.SaveChangesAsync();
    });
    using var paypal = new PayPalFixture { Live = true, WithoutAccount = true };
    var day = PayPalImporter.Today;
    var year = ActionSeason.Year(day.ToDateTime(TimeOnly.MinValue));
    var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["PayPal:Mode"] = "Live", ["PayPal:ClientId"] = "test", ["PayPal:ClientSecret"] = "fixture",
        ["PayPal:AutoFrom"] = day.ToString("yyyy-MM-dd"), ["Aktion:Abholtag"] = $"{year}-06-30"
    }).Build();

    async Task<PayPalSyncStatus?> CheckOnce()
    {
        using var sync = new PayPalAutoSync(services.GetRequiredService<IServiceScopeFactory>(), paypal, config,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PayPalAutoSync>.Instance);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sync.Changed += () => done.TrySetResult();
        await sync.StartAsync(default);
        await done.Task.WaitAsync(TimeSpan.FromSeconds(15));
        await sync.StopAsync(default);
        return sync.Status;
    }

    await Store.Query(services, db =>
    {
        db.PayPalImports.Add(new PayPalImportEntity
        {
            PaymentKey = "Live:TEST001", PaidAt = DateTime.UtcNow, ImportedAt = DateTime.UtcNow, Dismissed = true
        });
        return db.SaveChangesAsync();
    });
    paypal.WithoutAccount = false;
    var muted = await CheckOnce();
    checks.That("AC6", "Erledigte Zahlung bleibt ohne Warnung und ohne Abholung, zugehörige Spenden bleiben offen",
        muted is { Error: null, Pickups: 0, Donations: 0, PickupIssues.Length: 2, DonationIssues.Length: 2 } &&
        !await Store.Query(services, db => db.Registrations.AnyAsync()), muted?.Error ?? "");
    await Store.Query(services, db => db.PayPalImports.Where(i => i.Dismissed).ExecuteDeleteAsync());
    paypal.WithoutAccount = true;
    var first = await CheckOnce();
    checks.That("AC6", "Nur klare Anmeldung, keine automatische Spende bei bloßem Namens- oder E-Mail-Treffer",
        first is { Error: null, Pickups: 1, Donations: 0, DonationIssues.Length: 2, PickupIssues.Length: 2 } &&
        first.PickupIssues.Contains("Straße zuordnen") && first.PickupIssues.Contains("Baumzahl fehlt oder ist unklar"), first?.Error ?? "");
    paypal.WithoutAccount = false;
    var next = await CheckOnce();
    var again = await CheckOnce();
    checks.That("AC6", "Zwei Spenden desselben Kontos werden auch nach erneutem Start genau einmal zugeordnet",
        next is { Error: null, Donations: 2, DonationIssues.Length: 0 } && again is { Error: null, Pickups: 1, Donations: 2 } &&
        await Store.Query(services, async db =>
        {
            var entry = await db.Registrations.SingleAsync();
            return entry.TreeCount == 2 && entry.CreatedBy == "PayPal-Automatik" &&
                await db.PayPalImports.CountAsync() == 3 &&
                await db.PayPalImports.CountAsync(i => i.RegistrationId == entry.Id && i.ExtraDonationCents == 1250) == 2;
        }), next?.Error ?? again?.Error ?? "");
    paypal.SecondPayment = true;
    var duplicate = await CheckOnce();
    checks.That("AC6", "Weitere Zahlung an derselben Adresse bleibt offen",
        duplicate is { Error: null, Pickups: 1 } && duplicate.PickupIssues.Contains("Mögliche Doppelanmeldung an dieser Adresse"), "");
    paypal.Fail = true;
    checks.That("AC6", "Abruffehler wird ohne Zahlungsdaten gemeldet", (await CheckOnce())?.Error != null, "");
    await Store.Query(services, async db =>
    {
        db.SeasonReports.Add(new SeasonReportEntity { Year = year, ClosedAtUtc = DateTime.UtcNow, Summary = "{}" });
        return await db.SaveChangesAsync();
    });
    var calls = paypal.Calls;
    checks.That("AC6", "Nach Abschluss erfolgt kein Kontoabruf", await CheckOnce() == null && paypal.Calls == calls, "");
});
await Store.RunWithApp(checks, "Startbelegung je Konto über Fachdienst und Adressen: AC6", async (services, app) =>
{
    await Accounts.Seed(app);
    await Enforcement.AC6_EveryCellPerAccount(services, app, checks);
});

// Issue #50: Startprotokoll der Datenkontexte ohne Verbindungsdaten. Kennungen I50-AC1 und I50-AC2.
checks.Package = ConnectionLogExamples.Package;
await ConnectionLogExamples.Run(checks);
checks.Package = "P36";

// Die Zuordnung im Nachweis prüft der Lauf erst, wenn alle Pakete gelaufen sind.
checks.EvidenceKeepsExamplesApart();

return checks.Report();

/// <summary>Synthetische Stammdaten des Pilots aus Issue #9.</summary>
static class Synthetic
{
    public const string City = "Musterstadt";
    public const string RegistrationPointId = "pilot-rp-testhof";
    public const string RegistrationPointName = "Pilot-Annahmestelle Testhof";
    public const string TargetTourId = "pilot-tour-nord";
    public const string TargetTourName = "Pilot-Tour Nord";
    public const string OtherTourId = "pilot-tour-sued";
    public const string OtherTourName = "Pilot-Tour Süd";
    public const string TargetStreetName = "Ahornweg";
    public const string OtherStreetName = "Birkenallee";
    public const string Customer = "Erika Pilot";
    public const uint Housenumber = 7;
    public const string HousenumberPostfix = "b";
    public const uint TreeCount = 2;
    public const string Donation = "6";

    public static string ExpectedAddress => $"{City} | {TargetStreetName} {Housenumber}{HousenumberPostfix}";
}

/// <summary>Ein frischer SQLite-Store je Abschnitt, mit eigenen Diensten und anschließendem Aufräumen.</summary>
static class Store
{
    /// <summary>Das Test-Postfach des Laufs; seine Einstellungen stehen in der Konfiguration jedes Stores.</summary>
    public static TestMailbox? Mailbox { get; set; }

    /// <summary>Die App des laufenden Abschnitts; die Seiten erreichen ihre Identity-Endpunkte über den SecurityService.</summary>
    public static AppBackend? Backend { get; private set; }

    /// <summary>
    /// Das Konto, als das der Fachdienst handelt, wenn eine Sitzung nicht ausdrücklich angemeldet ist, wie die Anfrage
    /// eines angemeldeten Kontos in der App. Ohne Rollenrechte gilt für jedes angemeldete Konto die Gleichbehandlung.
    /// </summary>
    public static string? Acting { get; set; } = "pilot@beispiel.de";

    public static Task Run(Checks checks, string title, Func<IServiceProvider, bool, Task> body) => Run(checks, title, withApp: false, (services, databaseWasNew, _) => body(services, databaseWasNew));

    /// <summary>Wie <see cref="Run(Checks, string, Func{IServiceProvider, bool, Task})"/>, dazu die echte App auf derselben frischen Datenbank.</summary>
    public static Task RunWithApp(Checks checks, string title, Func<IServiceProvider, AppBackend, Task> body) => Run(checks, title, withApp: true, (services, _, app) => body(services, app!));

    private static async Task Run(Checks checks, string title, bool withApp, Func<IServiceProvider, bool, AppBackend?, Task> body)
    {
        Console.WriteLine($"--- {title} auf frischem synthetischem Store ---");
        var workDir = Path.Combine(Path.GetTempPath(), "ctm-pilot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        var databaseFile = Path.Combine(workDir, "ctm-pilot.db");
        try
        {
            var databaseWasNew = !File.Exists(databaseFile);
            await using var services = BuildServices($"Data Source={databaseFile};Pooling=False");
            await using (var scope = services.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
                // Der Identity-Speicher liegt wie in der App in derselben Datei; der Entscheider liest Rollen und Rechte dort.
                await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
            }
            if (withApp) Backend = await AppBackend.Start(workDir, $"Data Source={databaseFile};Pooling=False", Mailbox!);
            await body(services, databaseWasNew, Backend);
        }
        catch (Exception ex)
        {
            checks.Fail("RUN", $"{title}: Unerwarteter Abbruch: {ex}");
        }
        finally
        {
            if (Backend is { } backend)
            {
                Backend = null;
                try { await backend.DisposeAsync(); } catch (Exception ex) { checks.Fail("RUN", $"{title}: Die App ließ sich nicht beenden: {ex.Message}"); }
            }
            try { Directory.Delete(workDir, recursive: true); } catch { /* temporäre Dateien best effort */ }
        }
    }

    private static ServiceProvider BuildServices(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // Testkonfiguration nach G5: Die Mail-Einstellungen der App (Abschnitt „Smtp“) zeigen auf das Test-Postfach.
        var mailbox = Mailbox ?? throw new InvalidOperationException("Das Test-Postfach fehlt.");
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(mailbox.AppSettings()).Build());
        // QueryPause: Ein Test kann die nächste Abfrage der Oberfläche anhalten und den Zwischenrender einer Aktion prüfen.
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)).AddInterceptors(QueryPause.Instance));
        services.AddDbContext<IdentityDbContext>(options =>
            options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)).AddInterceptors(QueryPause.Instance));
        services.AddScoped<ApplicationDbService>();
        services.AddScoped<WorkspaceSession>();
        // Der gemeinsame Entscheider und die Verwaltung der Rollenrechte wie in Program.cs.
        services.AddScoped<AccessService>();
        services.AddScoped<AccountAdministration>();
        services.AddSingleton<IHttpContextAccessor, PilotHttpContextAccessor>();
        services.AddRadzenComponents();
        services.AddHotKeys2();
        // Der Client des SecurityService wie in Program.cs. Läuft im Abschnitt die App, zeigt er auf sie und trägt das
        // Anmelde-Cookie des für die Oberfläche angemeldeten Kontos (in der Regel der Orga), das im Betrieb die
        // Weitergabe des Cookie-Headers liefert.
        services.AddHttpClient("ChristmasTreeManager", client =>
            {
                if (Backend is not { } backend) return;
                client.BaseAddress = backend.Url;
                if (backend.UiCookie is { } cookie) client.DefaultRequestHeaders.Add("Cookie", cookie);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, UseProxy = false });
        services.AddScoped<SecurityService>();
        // Für Seitenaufrufe über den Router der App: der Anmeldezustand wie in der App, aus Account/CurrentUser mit dem Cookie der Sitzung.
        services.AddAuthorizationCore();
        services.AddScoped<AuthenticationStateProvider, ApplicationAuthenticationStateProvider>();
        services.AddSingleton<INavigationInterception, NoNavigationInterception>();
        services.AddSingleton<IScrollToLocationHash, NoScrollToLocationHash>();
        // Browserdienste ersetzen.
        services.AddScoped<PilotJsRuntime>();
        services.AddScoped<IJSRuntime>(sp => sp.GetRequiredService<PilotJsRuntime>());
        services.AddScoped<PilotNavigationManager>();
        services.AddScoped<NavigationManager>(sp => sp.GetRequiredService<PilotNavigationManager>());
        services.AddSupplyValueFromQueryProvider();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    public static async Task<T> Query<T>(IServiceProvider services, Func<ApplicationDbContext, Task<T>> query)
    {
        await using var scope = services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    public static Task<int> PickupCount(IServiceProvider services) => Query(services, db => db.Registrations.CountAsync());
}

/// <summary>Der Pilot aus Issue #9, umgestellt vom Dialog auf die Seite „Abholung erfassen“.</summary>
static class Pilot
{
    public enum MissingField { Street, Housenumber }
    public enum Trigger { SaveButton, SaveAndNewButton, CtrlEnterHotKey }

    public const string StreetMessage = "Bitte Straße auswählen.";
    public const string HousenumberMessage = "Bitte Hausnummer angeben.";

    public static async Task CreateDatabaseWithSyntheticData(IServiceProvider services, Checks checks, int run)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var existing = await db.Registrations.CountAsync() + await db.Streets.CountAsync() + await db.CollectionTours.CountAsync() + await db.RegistrationPoints.CountAsync();
        checks.That("Pilot-AC3", $"Durchlauf {run}: Store startet ohne Abholungen, Straßen, Touren und Annahmestellen", existing == 0, $"vorhandene Einträge={existing}");

        db.RegistrationPoints.Add(new RegistrationPointEntity { Id = Synthetic.RegistrationPointId, Name = Synthetic.RegistrationPointName, Address = "Testweg 1" });
        db.CollectionTours.Add(new CollectionTourEntity { Id = Synthetic.TargetTourId, Name = Synthetic.TargetTourName });
        db.CollectionTours.Add(new CollectionTourEntity { Id = Synthetic.OtherTourId, Name = Synthetic.OtherTourName });
        await db.SaveChangesAsync();
    }

    /// <summary>Legt eine Straße über Straßen -> Neue Straße (AddStreet) an und prüft die gespeicherte Tourzuordnung.</summary>
    public static async Task CreateStreetThroughForm(IServiceProvider services, Checks checks, string streetName, string tourName, string tourId)
    {
        var name = $"Einrichtung Straße {streetName} mit Sammlungstour {tourName}";
        await using (var session = await UiSession.Start<Streets>(services, "streets"))
        {
            await session.OpenRadzenDialog<AddStreet>("Neue Straße");
            await session.ChangeInDialog<AddStreet>("ZipCode", "99999");
            await session.ChangeInDialog<AddStreet>("City", Synthetic.City);
            await session.ChangeInDialog<AddStreet>("District", "Pilot");
            await session.ChangeInDialog<AddStreet>("Name", streetName);
            await session.SelectDropDownItem<AddStreet>("CollectionTourId", tourName);
            await session.SubmitRadzenDialog<AddStreet>("Speichern");

            checks.That("Pilot-AC3", $"{name}: Dialog schließt nach dem Speichern", !session.DialogOpen<AddStreet>() && session.ClosedResults.Count == 1 && session.ClosedResults[0] is Street,
                $"offen={session.DialogOpen<AddStreet>()}, Ergebnisse={session.ClosedResults.Count}");
            checks.That("Pilot-AC3", $"{name}: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
        }

        var street = await Store.Query(services, db => db.Streets.AsNoTracking().SingleOrDefaultAsync(s => s.Name == streetName));
        checks.That("Pilot-AC3", $"{name}: Gespeicherte Straße ist der gewählten Sammlungstour zugeordnet", street?.CollectionTourId == tourId,
            street is null ? "keine Straße" : $"CollectionTourId={street.CollectionTourId ?? "null"}");
    }

    public static async Task MissingAddressScenario(IServiceProvider services, Checks checks, MissingField missing, Trigger trigger)
    {
        var name = $"fehlende {(missing == MissingField.Street ? "Straße" : "Hausnummer")} über {trigger}";
        await using var session = await UiSession.Start<AddRegistration>(services, "registration/add");

        await session.Choose("RegistrationPointId", Synthetic.RegistrationPointName);
        await session.Type("Customer", Synthetic.Customer);
        if (missing != MissingField.Street) await session.Choose("StreetId", Synthetic.TargetStreetName);
        if (missing != MissingField.Housenumber) await session.Type("Housenumber", Synthetic.Housenumber.ToString());
        await session.Type("HousenumberPostfix", Synthetic.HousenumberPostfix);
        await session.Type("TreeCount", Synthetic.TreeCount.ToString());
        await session.Type("Donation", Synthetic.Donation);

        await session.Save(trigger);

        var (field, label, message) = missing == MissingField.Street ? ("StreetId", "Straße", StreetMessage) : ("Housenumber", "Hausnummer", HousenumberMessage);
        var otherField = missing == MissingField.Street ? "Housenumber" : "StreetId";

        checks.That("Pilot-AC2", $"{name}: Feldmeldung nennt die fehlende Angabe", session.ErrorAt(field) == message, $"Meldung an {field}: {session.ErrorAt(field) ?? "keine"}");
        checks.That("Pilot-AC2", $"{name}: Keine Meldung an der ausgefüllten Adressangabe", session.ErrorAt(otherField) is null, $"Meldung an {otherField}: {session.ErrorAt(otherField)}");
        checks.That("Pilot-AC2", $"{name}: Beschriftung gehört zum leeren Adressfeld", session.LabelOf($"f-{field}") == label, $"Beschriftung von f-{field}: {session.LabelOf($"f-{field}") ?? "keine"}");
        checks.That("Pilot-AC2", $"{name}: Alle Pflichtfeldmeldungen auf Deutsch", session.VisibleErrors().Count > 0 && session.VisibleErrors().All(t => t.StartsWith("Bitte ")),
            $"[{string.Join(", ", session.VisibleErrors())}]");
        checks.That("Pilot-AC2", $"{name}: Keine Fehlermeldung zur Erstellung", session.Tree().ById("save-error") is null, "Fehlerhinweis sichtbar");
        // Früher „Dialog bleibt offen“: Die Seite bleibt stehen und navigiert nicht.
        checks.That("Pilot-AC2", $"{name}: Seite bleibt, keine Navigation", session.PageShown<AddRegistration>() && session.Nav.Navigations.Count == 0,
            $"Seite offen={session.PageShown<AddRegistration>()}, Navigationen=[{string.Join(", ", session.Nav.Navigations.Select(n => n.Uri))}]");
        // Früher „Kein weiterer Dialog öffnet sich“: Die Seite öffnet gar keinen Dialog.
        checks.That("Pilot-AC2", $"{name}: Kein Dialog öffnet sich", session.OpenedDialogs.Count == 0, $"geöffnete Dialoge={session.OpenedDialogs.Count}");

        // Übrige Eingaben bleiben erhalten (an der Formulargrenze, also in den gerenderten Feldern).
        checks.That("Pilot-AC2", $"{name}: Annahmestelle bleibt erhalten", session.ChosenText("RegistrationPointId") == Synthetic.RegistrationPointName, session.ChosenText("RegistrationPointId"));
        checks.That("Pilot-AC2", $"{name}: Name bleibt erhalten", session.Value("Customer") == Synthetic.Customer, session.Value("Customer"));
        checks.That("Pilot-AC2", $"{name}: Zusatz bleibt erhalten", session.Value("HousenumberPostfix") == Synthetic.HousenumberPostfix, session.Value("HousenumberPostfix"));
        checks.That("Pilot-AC2", $"{name}: Baumanzahl bleibt erhalten", session.Value("TreeCount") == Synthetic.TreeCount.ToString(), session.Value("TreeCount"));
        checks.That("Pilot-AC2", $"{name}: Betrag bleibt erhalten", session.Value("Donation") == Synthetic.Donation, session.Value("Donation"));
        if (missing == MissingField.Street)
            checks.That("Pilot-AC2", $"{name}: Hausnummer bleibt erhalten", session.Value("Housenumber") == Synthetic.Housenumber.ToString(), session.Value("Housenumber"));
        else
            checks.That("Pilot-AC2", $"{name}: Straße bleibt erhalten", session.ChosenText("StreetId").StartsWith(Synthetic.TargetStreetName), session.ChosenText("StreetId"));

        // Neuer Datenkontext: Datenbank und beide Touren bleiben leer.
        var count = await Store.PickupCount(services);
        checks.That("Pilot-AC2", $"{name}: Keine Abholung gespeichert", count == 0, $"Abholungen={count}");
        foreach (var tourId in new[] { Synthetic.TargetTourId, Synthetic.OtherTourId })
        {
            var rows = await TourView.Rows(services, tourId);
            checks.That("Pilot-AC2", $"{name}: Tour {tourId} bleibt leer", rows.Count == 0, $"Zeilen={rows.Count}");
        }

        checks.That("Pilot-AC2", $"{name}: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Erfasst die gültige Abholung und liefert ihre gespeicherte ID.</summary>
    public static async Task<string?> ValidPickupScenario(IServiceProvider services, Checks checks)
    {
        const string name = "gültige Abholung mit zwei Bäumen";
        await using (var session = await UiSession.Start<AddRegistration>(services, "registration/add"))
        {
            await session.Choose("RegistrationPointId", Synthetic.RegistrationPointName);
            await session.Type("Customer", Synthetic.Customer);
            await session.Choose("StreetId", Synthetic.TargetStreetName);
            await session.Type("Housenumber", Synthetic.Housenumber.ToString());
            await session.Type("HousenumberPostfix", Synthetic.HousenumberPostfix);
            await session.Type("TreeCount", Synthetic.TreeCount.ToString());
            await session.Type("Donation", Synthetic.Donation);

            await session.Save(Trigger.SaveButton);
            var savedId = (await Store.Query(services, db => db.Registrations.AsNoTracking().Select(r => r.Id).ToListAsync())).FirstOrDefault();

            checks.That("Pilot-AC1", $"{name}: Keine Fehlermeldung zur Erstellung", session.Tree().ById("save-error") is null && session.VisibleErrors().Count == 0, "Fehlerhinweis sichtbar");
            // Früher „Dialog schließt mit Ergebnis“: Die Seite wechselt zur Liste und übergibt nur die ID.
            checks.That("Pilot-AC1", $"{name}: Wechsel zur Liste", session.Nav.Navigations.Count == 1 && session.Nav.Navigations[0] == ($"http://localhost/registrations?saved={savedId}", false),
                $"Navigationen=[{string.Join(", ", session.Nav.Navigations)}]");
            await session.Show<Registrations>();
            checks.That("Pilot-AC1", $"{name}: Erfolgsmeldung", session.StatusLines().FirstOrDefault() == $"Abholung gespeichert: {Synthetic.Customer}, {Synthetic.TargetStreetName} {Synthetic.Housenumber}{Synthetic.HousenumberPostfix}. Sie steht auf {Synthetic.TargetTourName}.",
                $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
            checks.That("Pilot-AC1", $"{name}: Kein Dialog öffnet sich", session.OpenedDialogs.Count == 0, $"geöffnete Dialoge={session.OpenedDialogs.Count}");
            checks.That("Pilot-AC1", $"{name}: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
        }

        // Erneut laden über einen neuen Kontext.
        var targetStreetId = await Store.Query(services, db => db.Streets.Where(s => s.Name == Synthetic.TargetStreetName).Select(s => s.Id).SingleAsync());
        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().ToListAsync());
        checks.That("Pilot-AC1", $"{name}: Genau eine Abholung gespeichert", stored.Count == 1, $"Abholungen={stored.Count}");
        var row = stored.FirstOrDefault();
        var pickupId = row?.Id;
        checks.That("Pilot-AC1", $"{name}: Gespeicherte Adresse samt Zusatz und Baumanzahl",
            row is not null && row.StreetId == targetStreetId && row.Housenumber == Synthetic.Housenumber
            && row.HousenumberPostfix == Synthetic.HousenumberPostfix && row.TreeCount == Synthetic.TreeCount
            && row.RegistrationPointId == Synthetic.RegistrationPointId && row.Customer == Synthetic.Customer,
            row is null ? "keine Zeile" : $"{row.StreetId} {row.Housenumber}{row.HousenumberPostfix} Bäume={row.TreeCount}");

        // Beide Touren unabhängig über ihre IDs öffnen (je eigener Scope und Datenkontext).
        var target = await TourView.Rows(services, Synthetic.TargetTourId);
        checks.That("Pilot-AC1", $"Solltour {Synthetic.TargetTourId} zeigt genau eine Abholung", target.Count == 1, $"Zeilen={target.Count}");
        checks.That("Pilot-AC1", "Adresse und Anzahl in der Solltour",
            target.Count == 1 && target[0].Address == Synthetic.ExpectedAddress && target[0].Count == Synthetic.TreeCount.ToString(),
            string.Join("; ", target.Select(r => $"Adresse='{r.Address}' Anzahl='{r.Count}'")));
        checks.That("Pilot-AC3", $"Abhol-ID genau einmal in Solltour {Synthetic.TargetTourId}",
            pickupId is not null && target.Count(r => r.Id == pickupId) == 1, $"Abhol-ID={pickupId ?? "keine"}, IDs=[{string.Join(", ", target.Select(r => r.Id))}]");

        var other = await TourView.Rows(services, Synthetic.OtherTourId);
        checks.That("Pilot-AC3", $"Gegentour {Synthetic.OtherTourId} zeigt die Abholung nicht",
            other.Count == 0 && other.All(r => r.Address != Synthetic.ExpectedAddress), $"Zeilen={other.Count}");
        checks.That("Pilot-AC3", $"Abhol-ID keinmal in Gegentour {Synthetic.OtherTourId}",
            pickupId is not null && other.All(r => r.Id != pickupId), $"Abhol-ID={pickupId ?? "keine"}, IDs=[{string.Join(", ", other.Select(r => r.Id))}]");

        return pickupId;
    }
}

/// <summary>Synthetischer Testbestand der Spezifikation: Testhof, Tour Nord und Süd, fünf Straßen.</summary>
static class Stock
{
    public const string City = "Musterstadt";
    public const string PointId = "ex-rp-testhof";
    public const string PointName = "Annahmestelle Testhof";
    public const string SecondPointId = "ex-rp-rathaus";
    public const string SecondPointName = "Annahmestelle Rathaus";
    public const string NordId = "ex-tour-nord";
    public const string NordName = "Tour Nord";
    public const string SuedId = "ex-tour-sued";
    public const string SuedName = "Tour Süd";
    public const string Ahornweg = "ex-st-ahornweg";
    public const string Eichenstrasse = "ex-st-eichenstrasse";
    public const string Birkenallee = "ex-st-birkenallee";
    public const string Kastanienweg = "ex-st-kastanienweg";
    public const string Lindenstrasse = "ex-st-lindenstrasse";
    public const string WestId = "ex-zettel-west";
    public const string WestName = "Zettel West";
    public const string OstId = "ex-zettel-ost";
    public const string OstName = "Zettel Ost";

    public static Task SeedMasterData(IServiceProvider services) => Store.Query(services, async db =>
    {
        db.RegistrationPoints.Add(new RegistrationPointEntity { Id = PointId, Name = PointName, Address = "Testweg 1, 99999 Musterstadt" });
        db.CollectionTours.Add(new CollectionTourEntity { Id = NordId, Name = NordName });
        db.CollectionTours.Add(new CollectionTourEntity { Id = SuedId, Name = SuedName });
        // Der Ahornweg gilt ab Hausnummer 3: Sein Anzeigename „Ahornweg 3-ꝏ | Musterstadt“ darf weder in der Suche noch in der Meldung auftauchen.
        db.Streets.Add(Street(Ahornweg, "Ahornweg", "Nord", 3, uint.MaxValue, NordId, 1));
        db.Streets.Add(Street(Eichenstrasse, "Eichenstraße", "Nord", 1, 60, NordId, 2));
        db.Streets.Add(Street(Birkenallee, "Birkenallee", "Süd", 1, 30, SuedId, 1));
        db.Streets.Add(Street(Kastanienweg, "Kastanienweg", "Süd", 1, 20, SuedId, 2));
        db.Streets.Add(Street(Lindenstrasse, "Lindenstraße", "Mitte", 1, 50, null, 0));
        await db.SaveChangesAsync();
        return 0;
    });

    private static StreetEntity Street(string id, string name, string district, uint low, uint high, string? tourId, uint order) => new()
    {
        Id = id,
        Name = name,
        ZipCode = "99999",
        City = City,
        District = district,
        LowestHouseNumber = low,
        HighestHouseNumber = high,
        CollectionTourId = tourId,
        CollectionTourOrderNumber = order
    };

    /// <summary>Schreibt eine Abholung direkt in den Bestand und liefert ihre ID.</summary>
    public static Task<string> AddPickup(IServiceProvider services, string customer, string streetId, uint housenumber, string postfix, int day, uint trees, double amount, string phone = "", string comment = "", string pointId = PointId, string mail = "") =>
        Store.Query(services, async db =>
        {
            var id = Guid.NewGuid().ToString();
            var created = new DateTime(2026, 12, day, 9, 0, 0, DateTimeKind.Utc).AddMinutes(await db.Registrations.CountAsync());
            db.Registrations.Add(new RegistrationEntity
            {
                Id = id,
                RegistrationPointId = pointId,
                RegistrationDate = new DateTime(2026, 12, day, 0, 0, 0, DateTimeKind.Utc),
                Customer = customer,
                StreetId = streetId,
                Housenumber = housenumber,
                HousenumberPostfix = postfix,
                TreeCount = trees,
                Donation = amount,
                Phone = phone,
                Mail = mail,
                Comment = comment,
                CreatedBy = "orga@beispiel.de",
                CreatedAt = created,
                UpdatedAt = created
            });
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Der Bestand der Beispiele P1-E6 und P1-E7.</summary>
    public static async Task SeedThreePickups(IServiceProvider services)
    {
        await AddPickup(services, "Lea Probe", Ahornweg, 3, "", 5, 1, 8, phone: "0151 0000 0003");
        await AddPickup(services, "Erika Beispiel", Ahornweg, 7, "b", 12, 2, 20);
        await AddPickup(services, "Karl Test", Birkenallee, 21, "", 10, 3, 30, phone: "0151 0000 0021");
    }

    /// <summary>
    /// Der vollständige Testbestand des freigegebenen Entwurfs (openspec/changes/archive/2026-12-09-issue-14-neugestaltung/mockup.html, Bestand „laufend“): die Stammdaten,
    /// dazu die Teams der Touren, Zettel West und Zettel Ost mit ihren Straßen und die vier Abholungen mit 6 Bäumen und 58 Euro.
    /// </summary>
    public static async Task SeedApprovedStock(IServiceProvider services)
    {
        await SeedMasterData(services);
        await Store.Query(services, async db =>
        {
            var nord = await db.CollectionTours.SingleAsync(t => t.Id == NordId);
            (nord.Vehicle, nord.Driver, nord.TeamLeader, nord.Staff) = ("Transporter 1", "Paul Fahrer", "Anna Leitung", "Ben Helfer, Clara Helferin");
            var sued = await db.CollectionTours.SingleAsync(t => t.Id == SuedId);
            (sued.Vehicle, sued.Driver, sued.TeamLeader, sued.Staff) = ("Transporter 2", "Tom Fahrer", "Sara Leitung", "David Helfer, Eva Helferin");
            db.DistributionTours.Add(new DistributionTourEntity { Id = WestId, Name = WestName, Staff = "Jugendgruppe A" });
            db.DistributionTours.Add(new DistributionTourEntity { Id = OstId, Name = OstName, Staff = "Jugendgruppe B" });
            foreach (var (streetId, tourId, forms) in new[] { (Ahornweg, WestId, 40u), (Eichenstrasse, WestId, 35u), (Birkenallee, WestId, 25u), (Kastanienweg, OstId, 30u) })
            {
                var street = await db.Streets.SingleAsync(s => s.Id == streetId);
                (street.DistributionTourId, street.DistributionTourFormCount) = (tourId, forms);
            }
            return await db.SaveChangesAsync();
        });
        await AddPickup(services, "Lea Probe", Ahornweg, 3, "", 5, 1, 8, phone: "0151 0000 0003");
        await AddPickup(services, "Jonas Muster", Eichenstrasse, 12, "", 8, 1, 10, comment: "Baum liegt vor dem Gartentor", mail: "jonas@beispiel.de");
        await AddPickup(services, "Karl Test", Birkenallee, 21, "", 10, 3, 30, phone: "0151 0000 0021");
        await AddPickup(services, "Mia Platzhalter", Kastanienweg, 5, "a", 11, 1, 10, comment: "Hinterhaus, bitte klingeln");
    }

    /// <summary>
    /// Die Abholungen des Bestands „laufend“, gelesen aus dem freigegebenen Entwurf: eine Zeile je Abholung mit Datum, Annahmestelle, Name,
    /// Straße, Hausnummer, Bäumen, Betrag, Telefon, E-Mail und Kommentar. So belegt der Vergleich mit der Datenbank den Entwurf selbst, nicht eine Abschrift.
    /// </summary>
    public static List<string> ApprovedPickupsOfDesign()
    {
        var design = File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "openspec", "changes", "archive", "2026-12-09-issue-14-neugestaltung", "mockup.html"));
        var point = Regex.Match(design, @"\{ id: 'p1', name: '([^']*)'").Groups[1].Value;
        var streets = Regex.Matches(design, @"\{ id: '(s\d+)', zip: '[^']*', city: '[^']*', district: '[^']*', name: '([^']*)'").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        return Regex.Matches(design, @"\{ id: 'a\d+', date: '([^']*)', pointId: 'p1', name: '([^']*)', streetId: '(s\d+)', housenumber: (\d+), postfix: '([^']*)', trees: (\d+), amount: (\d+), phone: '([^']*)', mail: '([^']*)', comment: '([^']*)' \}")
            .Select(m => PickupLine(m.Groups[1].Value, point, m.Groups[2].Value, streets[m.Groups[3].Value], m.Groups[4].Value + m.Groups[5].Value, m.Groups[6].Value, m.Groups[7].Value, m.Groups[8].Value, m.Groups[9].Value, m.Groups[10].Value))
            .ToList();
    }

    /// <summary>Die Abholungen der Datenbank in derselben Schreibweise wie <see cref="ApprovedPickupsOfDesign"/>, in der Reihenfolge des Anmeldedatums.</summary>
    public static async Task<List<string>> StoredPickups(IServiceProvider services)
    {
        var rows = await Store.Query(services, db => db.Registrations.AsNoTracking().Include(r => r.Street).Include(r => r.RegistrationPoint).OrderBy(r => r.RegistrationDate).ToListAsync());
        return rows
            .Select(r => PickupLine(r.RegistrationDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.RegistrationPoint.Name, r.Customer, r.Street.Name, r.DisplayHousenumber,
                r.TreeCount.ToString(CultureInfo.InvariantCulture), r.Donation.ToString(CultureInfo.InvariantCulture), r.Phone, r.Mail, r.Comment))
            .ToList();
    }

    private static string PickupLine(string date, string point, string name, string street, string housenumber, string trees, string amount, string phone, string mail, string comment) =>
        $"{date} {point}: {name}, {street} {housenumber}, {trees} Bäume, {amount} Euro, Telefon „{phone}“, E-Mail „{mail}“, Kommentar „{comment}“";

    /// <summary>
    /// Sechs Abholungen an zwei Annahmestellen, damit jeder Filter allein etwas anderes zeigt als beide zusammen:
    /// drei Hausnummern im Ahornweg (3, 7b, 12), drei Abholungen am selben Tag und zwei Kommentare mit „Gartentor“.
    /// </summary>
    public static async Task SeedTwoPointsPickups(IServiceProvider services)
    {
        await Store.Query(services, async db =>
        {
            db.RegistrationPoints.Add(new RegistrationPointEntity { Id = SecondPointId, Name = SecondPointName, Address = "Marktplatz 1, 99999 Musterstadt" });
            return await db.SaveChangesAsync();
        });
        await AddPickup(services, "Lea Probe", Ahornweg, 3, "", 5, 1, 8, phone: "0151 0000 0003");
        await AddPickup(services, "Erika Beispiel", Ahornweg, 7, "b", 12, 2, 20);
        await AddPickup(services, "Karl Test", Birkenallee, 21, "", 10, 3, 30, phone: "0151 0000 0021", pointId: SecondPointId);
        await AddPickup(services, "Jonas Muster", Eichenstrasse, 12, "", 10, 1, 10, comment: "Baum liegt vor dem Gartentor", pointId: SecondPointId);
        await AddPickup(services, "Nora Nachbar", Ahornweg, 12, "", 10, 1, 5, pointId: SecondPointId);
        await AddPickup(services, "Otto Ohnetour", Lindenstrasse, 4, "", 11, 1, 10, comment: "Gartentor klemmt");
    }
}

/// <summary>Erfassung auf der Seite „Abholung erfassen“: Beispiele P1-E1 bis P1-E5, P1-K2 und P1-K3.</summary>
static class Capture
{
    private static async Task<UiSession> OpenForm(IServiceProvider services) => await UiSession.Start<AddRegistration>(services, "registration/add");

    private static async Task Fill(UiSession session, string? date, string customer, string? street, string housenumber, string postfix, string trees, string amount)
    {
        if (date is not null) await session.Type("RegistrationDate", date);
        await session.Choose("RegistrationPointId", Stock.PointName);
        await session.Type("Customer", customer);
        if (street is not null) await session.Choose("StreetId", street);
        await session.Type("Housenumber", housenumber);
        await session.Type("HousenumberPostfix", postfix);
        await session.Type("TreeCount", trees);
        await session.Type("Donation", amount);
    }

    public static async Task P1_E1_SaveReportsTour(IServiceProvider services, Checks checks)
    {
        // Gegeben: Testhof, Ahornweg auf Tour Nord, Birkenallee auf Tour Süd, noch keine Abholung.
        var before = await Store.PickupCount(services);
        checks.That("P1-E1", "Gegeben: noch keine Abholung im Bestand", before == 0, $"Abholungen={before}");

        await using var session = await OpenForm(services);
        await Fill(session, "2026-12-12", "Erika Beispiel", "Ahornweg", "7", "b", "2", "20");
        checks.That("P1-K3", "P1-E1: Unter der Straße steht vorab die Tour", session.Tree().ById("tour-hint")?.Text().Trim() == "Kommt auf Tour Nord", session.Tree().ById("tour-hint")?.Text());
        await session.Save(Pilot.Trigger.SaveButton);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().ToListAsync());
        var row = stored.FirstOrDefault();
        checks.That("P1-E1", "Die Datenbank enthält genau diese eine Abholung",
            stored.Count == 1 && row!.Customer == "Erika Beispiel" && row.StreetId == Stock.Ahornweg && row.Housenumber == 7 && row.HousenumberPostfix == "b"
            && row.TreeCount == 2 && row.Donation == 20.0 && row.RegistrationPointId == Stock.PointId && row.RegistrationDate.Date == new DateTime(2026, 12, 12),
            stored.Count != 1 ? $"Abholungen={stored.Count}" : $"{row!.Customer}, {row.StreetId} {row.Housenumber}{row.HousenumberPostfix}, Bäume={row.TreeCount}, Betrag={row.Donation}, Datum={row.RegistrationDate:O}");
        checks.That("P1-K8", "P1-E1: Auditfelder der gespeicherten Abholung sind gesetzt", row is not null && row.CreatedBy == "Anonymous" && row.CreatedAt > DateTime.UtcNow.AddMinutes(-10),
            row is null ? "keine Zeile" : $"CreatedBy={row.CreatedBy}, CreatedAt={row.CreatedAt:O}");

        // Die Seite wechselt zur Liste; in der Adresse steht nur die ID der gespeicherten Abholung.
        checks.That("P1-K3", "P1-E1: Wechsel zur Liste ohne Neuladen, Adresse enthält nur die ID",
            session.Nav.Navigations.Count == 1 && session.Nav.Navigations[0] == ($"http://localhost/registrations?saved={row?.Id}", false),
            $"Navigationen=[{string.Join(", ", session.Nav.Navigations)}]");
        await session.Show<Registrations>();

        var status = session.Tree().ById("status");
        checks.That("P1-E1", "Statusausgabe zeigt die gespeicherte Abholung und ihre Tour",
            session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Erika Beispiel, Ahornweg 7b. Sie steht auf Tour Nord.", $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
        var link = status?.All(n => n.Name == "a").SingleOrDefault();
        checks.That("P1-E1", "Statusausgabe hat den Link „Tour Nord öffnen“ zur heutigen Touransicht",
            link?.Text().Trim() == "Tour Nord öffnen" && session.PathOf(link) == $"/collection-tours/{Stock.NordId}/registrations", $"Link: {link?.Text()} -> {link?.Attr("href")}");
        checks.That("P1-E1", "Statusausgabe steht mit Statusrolle im gemeinsamen Rahmen auf der Liste",
            status?.Attr("role") == "status" && session.PageShown<Registrations>() && session.Tree().Component is MainLayout, $"role={status?.Attr("role")}");
        var highlighted = session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).ToList();
        checks.That("P1-E1", "Die gespeicherte Zeile ist in der Liste markiert",
            highlighted.Count == 1 && highlighted[0].All(n => n.Attr("id") == $"edit-{row?.Id}").Any() && highlighted[0].Text().Contains("Erika Beispiel"), $"markierte Zeilen={highlighted.Count}");
        // Die Touransicht der Sammlung zeigt die Abholung auf Tour Nord und nicht auf Tour Süd.
        var nord = await TourView.Rows(services, Stock.NordId);
        var sued = await TourView.Rows(services, Stock.SuedId);
        checks.That("P1-K3", "P1-E1: Die Abholung steht in der Touransicht von Tour Nord und nicht von Tour Süd",
            nord.Count(r => r.Id == row?.Id) == 1 && sued.All(r => r.Id != row?.Id), $"Nord={nord.Count}, Süd={sued.Count}");
        checks.That("P1-E1", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P1_E2_MissingStreetOnSave(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Gegeben: Name, Hausnummer 7, Zusatz b, 2 Bäume, Betrag 20 und leere Straße.
        await Fill(session, "2026-12-12", "Erika Beispiel", street: null, "7", "b", "2", "20");
        await session.Save(Pilot.Trigger.SaveButton);

        var street = session.Field("StreetId");
        var described = (street.Attr("aria-describedby") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        checks.That("P1-E2", "Unter „Straße“ steht „Bitte Straße auswählen.“", session.ErrorAt("StreetId") == "Bitte Straße auswählen." && session.LabelOf("f-StreetId") == "Straße",
            $"Meldung: {session.ErrorAt("StreetId") ?? "keine"}, Beschriftung: {session.LabelOf("f-StreetId")}");
        checks.That("P1-E2", "Das Feld ist als ungültig markiert und mit der Meldung verknüpft",
            street.Attr("aria-invalid") == "true" && described.Contains("f-StreetId-err") && session.Tree().ById("f-StreetId-err")?.Text().Trim() == "Bitte Straße auswählen.",
            $"aria-invalid={street.Attr("aria-invalid")}, aria-describedby={street.Attr("aria-describedby")}");
        checks.That("P1-E2", "Alle anderen Eingaben stehen noch da",
            session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName && session.Value("Customer") == "Erika Beispiel"
            && session.Value("Housenumber") == "7" && session.Value("HousenumberPostfix") == "b" && session.Value("TreeCount") == "2" && session.Value("Donation") == "20",
            $"{session.Value("RegistrationDate")} | {session.ChosenText("RegistrationPointId")} | {session.Value("Customer")} | {session.Value("Housenumber")}{session.Value("HousenumberPostfix")} | {session.Value("TreeCount")} | {session.Value("Donation")}");
        var after = await Store.PickupCount(services);
        checks.That("P1-E2", "Es gibt keine neue Abholung und keine Navigation", after == before && session.Nav.Navigations.Count == 0, $"vorher={before}, nachher={after}");

        var summary = session.Tree().ById("err-summary");
        checks.That("P1-K8", "P1-E2: Die Fehlerliste hat die Alarmrolle und nennt Feld und Meldung", summary?.Attr("role") == "alert" && summary.Text().Contains("Straße: Bitte Straße auswählen."), summary?.Text());
        checks.That("P1-K2", "P1-E2: Der Fokus geht nach dem Rendern ins erste fehlerhafte Feld", session.Js.LastFocus == "f-StreetId", $"Fokusziel: {session.Js.LastFocus ?? "keins"}");
        checks.That("P1-K2", "P1-E2: Nur das fehlende Feld ist ungültig markiert", session.Tree().All(n => n.Attr("aria-invalid") == "true").Count() == 1 && session.VisibleErrors().Count == 1,
            $"[{string.Join(", ", session.VisibleErrors())}]");
        checks.That("P1-E2", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P1_E3_MissingHousenumberOnCtrlEnter(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Gegeben: Straße Ahornweg, leere Hausnummer, sonst gültige Angaben. Nach dem Öffnen steht der Fokus im Feld Name.
        await Fill(session, "2026-12-12", "Erika Beispiel", "Ahornweg", "", "b", "2", "20");
        checks.That("P1-E3", "Gegeben: Der Fokus steht nach dem Öffnen im Feld Name", session.Js.FocusCalls.FirstOrDefault() == "f-Customer", $"Fokusziele: [{string.Join(", ", session.Js.FocusCalls)}]");

        await session.Save(Pilot.Trigger.CtrlEnterHotKey);

        checks.That("P1-E3", "Unter „Hausnummer“ steht „Bitte Hausnummer angeben.“",
            session.ErrorAt("Housenumber") == "Bitte Hausnummer angeben." && session.LabelOf("f-Housenumber") == "Hausnummer" && session.Field("Housenumber").Attr("aria-invalid") == "true",
            $"Meldung: {session.ErrorAt("Housenumber") ?? "keine"}");
        checks.That("P1-E3", "Die Eingaben bleiben",
            session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName && session.Value("Customer") == "Erika Beispiel"
            && session.ChosenText("StreetId").StartsWith("Ahornweg") && session.Value("HousenumberPostfix") == "b" && session.Value("TreeCount") == "2" && session.Value("Donation") == "20",
            $"{session.Value("Customer")} | {session.ChosenText("StreetId")} | {session.Value("HousenumberPostfix")} | {session.Value("TreeCount")} | {session.Value("Donation")}");
        var after = await Store.PickupCount(services);
        checks.That("P1-E3", "Es gibt keine neue Abholung und keine Navigation", after == before && session.Nav.Navigations.Count == 0, $"vorher={before}, nachher={after}");

        var entry = session.CtrlEnterEntry();
        checks.That("P1-K2", "P1-E3: Strg+Enter wirkt in jedem Feld, auch in Zahlen-, Datums- und mehrzeiligen Feldern (keine Ausschlussregel)", entry.Exclude == Exclude.None, $"Exclude={entry.Exclude}");
        checks.That("P1-E3", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P1_E4_SaveAndNewKeepsDateAndPoint(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Gegeben: gültige Abholung „Jonas Muster, Eichenstraße 12“, Anmeldedatum 12.12.2026, Annahmestelle Testhof.
        // 2 Bäume und Betrag 10 sind eingegeben und unterscheiden sich von der Vorbelegung 1 Baum und 3 Euro.
        await Fill(session, "2026-12-12", "Jonas Muster", "Eichenstraße", "12", "", "2", "10");
        checks.That("P1-E4", "Gegeben: Im Formular stehen die eingegebenen Werte 2 Bäume und Betrag 10",
            session.Value("TreeCount") == "2" && session.Value("Donation") == "10", $"Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}'");
        await session.Save(Pilot.Trigger.SaveAndNewButton);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().Where(r => r.Customer == "Jonas Muster").ToListAsync());
        var after = await Store.PickupCount(services);
        checks.That("P1-E4", "Die Abholung ist gespeichert, mit den eingegebenen 2 Bäumen und Betrag 10",
            after == before + 1 && stored.Count == 1 && stored[0].StreetId == Stock.Eichenstrasse && stored[0].Housenumber == 12 && stored[0].TreeCount == 2 && stored[0].Donation == 10.0
            && stored[0].RegistrationDate.Date == new DateTime(2026, 12, 12),
            $"vorher={before}, nachher={after}, Jonas Muster={stored.Count}, Bäume={stored.FirstOrDefault()?.TreeCount}, Betrag={stored.FirstOrDefault()?.Donation}");
        checks.That("P1-E4", "Das Formular bleibt offen mit Anmeldedatum 12.12.2026 und Annahmestelle Testhof",
            session.PageShown<AddRegistration>() && session.Nav.Navigations.Count == 0 && session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName,
            $"Datum={session.Value("RegistrationDate")}, Annahmestelle={session.ChosenText("RegistrationPointId")}, Navigationen={session.Nav.Navigations.Count}");
        checks.That("P1-E4", "Name, Straße und Hausnummer sind leer",
            session.Value("Customer") == "" && session.Value("StreetId") == "" && session.Value("Housenumber") == "",
            $"Name='{session.Value("Customer")}' Straße='{session.Value("StreetId")}' Hausnummer='{session.Value("Housenumber")}'");
        checks.That("P1-E4", "Anzahl Bäume steht auf 1 und Betrag auf 3",
            session.Value("TreeCount") == "1" && session.Value("Donation") == "3", $"Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}'");
        checks.That("P1-E4", "Die Statusausgabe auf dem offenen Formular nennt die gespeicherte Abholung",
            session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Jonas Muster, Eichenstraße 12. Sie steht auf Tour Nord." && session.Tree().ById("status")?.Attr("role") == "status",
            $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
        checks.That("P1-K3", "P1-E4: Der Fokus steht nach „Speichern & neu“ im Namen, Zusatz und Kontaktfelder sind leer",
            session.Js.LastFocus == "f-Customer" && session.Value("HousenumberPostfix") == "" && session.Value("Phone") == "" && session.Value("Mail") == "" && session.Value("Comment") == "",
            $"Fokusziel: {session.Js.LastFocus ?? "keins"}");
        checks.That("P1-E4", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P1_E5_SaveWarnsWithoutTour(IServiceProvider services, Checks checks)
    {
        // Gegeben: Lindenstraße ohne Sammeltour; das Paket für Straßen ist noch nicht umgesetzt.
        var linden = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(s => s.Id == Stock.Lindenstrasse));
        checks.That("P1-E5", "Gegeben: Die Lindenstraße hat keine Sammeltour", linden.CollectionTourId is null, $"CollectionTourId={linden.CollectionTourId}");

        await using var session = await OpenForm(services);
        await Fill(session, "2026-12-12", "Otto Ohnetour", "Lindenstraße", "4", "", "1", "10");
        checks.That("P1-K3", "P1-E5: Unter der Straße warnt die Vorschau vor der fehlenden Tour",
            session.Tree().ById("tour-hint")?.Text().Trim() == "Lindenstraße gehört noch zu keiner Sammeltour. Speichern geht trotzdem.", session.Tree().ById("tour-hint")?.Text());
        await session.Save(Pilot.Trigger.SaveButton);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().Where(r => r.Customer == "Otto Ohnetour").ToListAsync());
        checks.That("P1-E5", "Die Abholung ist gespeichert",
            stored.Count == 1 && stored[0].StreetId == Stock.Lindenstrasse && stored[0].Housenumber == 4 && stored[0].TreeCount == 1 && stored[0].Donation == 10.0, $"Otto Ohnetour={stored.Count}");
        var id = stored.FirstOrDefault()?.Id;

        await session.Show<Registrations>();
        var status = session.Tree().ById("status");
        checks.That("P1-E5", "Statusausgabe warnt vor der fehlenden Sammeltour",
            session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Otto Ohnetour, Lindenstraße 4. Achtung: Lindenstraße gehört noch zu keiner Sammeltour." && status?.Attr("role") == "status",
            $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
        var link = status?.All(n => n.Name == "a").SingleOrDefault();
        checks.That("P1-E5", "Der Link „Straße einer Tour zuordnen“ führt zur heutigen Straßenseite „/streets“",
            link?.Text().Trim() == "Straße einer Tour zuordnen" && session.PathOf(link) == "/streets", $"Link: {link?.Text()} -> {link?.Attr("href")}");
        var highlighted = session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).ToList();
        checks.That("P1-K3", "P1-E5: Die gespeicherte Zeile ist markiert und zeigt „keine Tour“", highlighted.Count == 1 && highlighted[0].Text().Contains("Otto Ohnetour") && highlighted[0].Text().Contains("keine Tour"),
            $"markierte Zeilen={highlighted.Count}");

        var nord = await TourView.Rows(services, Stock.NordId);
        var sued = await TourView.Rows(services, Stock.SuedId);
        checks.That("P1-E5", "Weder Tour Nord noch Tour Süd zeigt die Abholung", id is not null && nord.All(r => r.Id != id) && sued.All(r => r.Id != id),
            $"Nord=[{string.Join(", ", nord.Select(r => r.Address))}], Süd=[{string.Join(", ", sued.Select(r => r.Address))}]");
        checks.That("P1-E5", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>
    /// Vorbelegung beim Öffnen der Erfassung: 1 Baum und 3 Euro. Beide Felder lassen sich leeren. Dann steht auf
    /// jedem der drei Speicherwege die Pflichtmeldung am Feld, die Eingaben bleiben, und es entsteht keine Abholung.
    /// </summary>
    public static async Task PrefillOnOpen(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);

        checks.That("P1-K2", "Beim Öffnen der Erfassung stehen Anzahl Bäume auf 1 und Betrag auf 3",
            session.Value("TreeCount") == "1" && session.Value("Donation") == "3", $"Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}'");
        var others = new[] { "Customer", "StreetId", "Housenumber", "HousenumberPostfix", "Phone", "Mail", "Comment" };
        checks.That("P1-K2", "Beim Öffnen sind Name, Straße, Hausnummer, Zusatz, Telefon, E-Mail und Kommentar leer; vorbelegt sind nur Bäume und Betrag",
            others.All(name => session.Value(name) == ""), string.Join(", ", others.Where(name => session.Value(name) != "").Select(name => $"{name}='{session.Value(name)}'")));

        // Sonst gültige Angaben. Nur die beiden vorbelegten Felder werden ausdrücklich geleert.
        await session.Type("RegistrationDate", "2026-12-12");
        await session.Choose("RegistrationPointId", Stock.PointName);
        await session.Type("Customer", "Lars Leerfeld");
        await session.Choose("StreetId", "Birkenallee");
        await session.Type("Housenumber", "6");
        await session.Type("TreeCount", "");
        await session.Type("Donation", "");

        var ways = new[] { (Pilot.Trigger.SaveButton, "„Speichern“"), (Pilot.Trigger.SaveAndNewButton, "„Speichern & neu“"), (Pilot.Trigger.CtrlEnterHotKey, "Strg+Enter") };
        foreach (var (trigger, way) in ways)
        {
            await session.Save(trigger);

            var shown = session.VisibleErrors();
            checks.That("P1-K2", $"Geleerte Vorbelegung, {way}: Am Feld stehen „Bitte Anzahl der Bäume angeben.“ und „Bitte Betrag angeben.“, sonst keine Meldung",
                session.ErrorAt("TreeCount") == "Bitte Anzahl der Bäume angeben." && session.ErrorAt("Donation") == "Bitte Betrag angeben." && shown.Count == 2
                && session.Field("TreeCount").Attr("aria-invalid") == "true" && session.Field("Donation").Attr("aria-invalid") == "true",
                $"[{string.Join(" | ", shown)}]");
            var after = await Store.PickupCount(services);
            checks.That("P1-K2", $"Geleerte Vorbelegung, {way}: keine neue Abholung, das Formular bleibt offen, die geleerten Felder bleiben leer und die übrigen Eingaben stehen noch da",
                after == before && session.Nav.Navigations.Count == 0 && session.PageShown<AddRegistration>() && session.Value("TreeCount") == "" && session.Value("Donation") == ""
                && session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName && session.Value("Customer") == "Lars Leerfeld"
                && session.ChosenText("StreetId").StartsWith("Birkenallee") && session.Value("Housenumber") == "6",
                $"vorher={before}, nachher={after}, Navigationen={session.Nav.Navigations.Count}, Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}' Name='{session.Value("Customer")}'");
        }
        checks.That("P1-K2", "Vorbelegung beim Öffnen: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>
    /// Gültige Erfassung, in der nur die Anzahl der Bäume geändert wird; der vorbelegte Betrag bleibt unberührt.
    /// Strg+Enter ist die erste Speicheraktion: genau eine Abholung, Wechsel zur Liste, kein Folgeformular.
    /// </summary>
    public static async Task CtrlEnterSavesWithUntouchedAmount(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Baumzahl 4 statt der vorbelegten 1. Das Feld Betrag bekommt keine Eingabe.
        await session.Type("RegistrationDate", "2026-12-12");
        await session.Choose("RegistrationPointId", Stock.PointName);
        await session.Type("Customer", "Tina Tastatur");
        await session.Choose("StreetId", "Birkenallee");
        await session.Type("Housenumber", "5");
        await session.Type("TreeCount", "4");
        checks.That("P1-K2", "Der Betrag rechnet nicht mit der Anzahl der Bäume mit: Bei 4 Bäumen steht er weiter auf 3",
            session.Value("TreeCount") == "4" && session.Value("Donation") == "3", $"Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}'");
        var focusCalls = session.Js.FocusCalls.Count;

        // Die erste Speicheraktion dieser Erfassung ist das Tastenkürzel.
        await session.Save(Pilot.Trigger.CtrlEnterHotKey);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().Where(r => r.Customer == "Tina Tastatur").ToListAsync());
        var after = await Store.PickupCount(services);
        var row = stored.FirstOrDefault();
        checks.That("P1-K2", "Strg+Enter als erste Speicheraktion einer gültigen Erfassung speichert genau eine neue Abholung",
            after == before + 1 && stored.Count == 1 && row!.StreetId == Stock.Birkenallee && row.Housenumber == 5 && row.RegistrationPointId == Stock.PointId
            && row.RegistrationDate.Date == new DateTime(2026, 12, 12) && session.VisibleErrors().Count == 0 && session.Tree().ById("save-error") is null,
            $"vorher={before}, nachher={after}, Tina Tastatur={stored.Count}, Meldungen=[{string.Join(" | ", session.VisibleErrors())}]");
        checks.That("P1-K2", "Die Abholung hat die eingegebene Baumzahl 4 und den unberührten vorbelegten Betrag 3",
            stored.Count == 1 && row!.TreeCount == 4 && row.Donation == 3.0, row is null ? "keine Abholung" : $"Bäume={row.TreeCount}, Betrag={row.Donation}");
        checks.That("P1-K2", "Strg+Enter wechselt nach dem Speichern zur Abholungsliste; die Adresse enthält nur die ID",
            session.Nav.Navigations.Count == 1 && session.Nav.Navigations[0] == ($"http://localhost/registrations?saved={row?.Id}", false),
            $"Navigationen=[{string.Join(", ", session.Nav.Navigations)}]");
        // Ein Folgeformular hätte geleerte Felder, eine Statusmeldung am Formular und den Fokus erneut im Namen.
        checks.That("P1-K2", "Strg+Enter öffnet kein Folgeformular: Die Eingaben stehen unverändert da, das Formular zeigt keine Statusmeldung und setzt den Fokus nicht neu",
            session.Value("Customer") == "Tina Tastatur" && session.Value("Housenumber") == "5" && session.Value("TreeCount") == "4" && session.Value("Donation") == "3"
            && session.StatusLines().Count == 0 && session.Js.FocusCalls.Count == focusCalls,
            $"Name='{session.Value("Customer")}' Bäume='{session.Value("TreeCount")}', Statusausgabe=[{string.Join(" | ", session.StatusLines())}], Fokusziele=[{string.Join(", ", session.Js.FocusCalls)}]");

        await session.Show<Registrations>();
        var marked = session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).ToList();
        string Cell(string label) => marked.Count == 1 ? Regex.Replace(marked[0].All(n => n.Name == "td" && n.Attr("data-label") == label).Single().Text(), @"\s+", " ").Trim() : "";
        checks.That("P1-K2", "Nach Strg+Enter zeigt die Liste die Meldung zur Tour und die markierte Zeile mit 4 Bäumen und 3,00 €",
            session.PageShown<Registrations>() && !session.PageShown<AddRegistration>()
            && session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Tina Tastatur, Birkenallee 5. Sie steht auf Tour Süd."
            && marked.Count == 1 && marked[0].Text().Contains("Tina Tastatur") && Cell("Bäume") == "4" && Cell("Betrag") == "3,00 €",
            $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}], markierte Zeilen={marked.Count}, Bäume='{Cell("Bäume")}', Betrag='{Cell("Betrag")}'");
        checks.That("P1-K2", "Strg+Enter im Erfolgsfall: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Formularregeln aus P1-K2 und P1-K8, die kein Beispiel abdeckt.</summary>
    public static async Task FormRules(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenForm(services);
        var page = session.PageNode<AddRegistration>();

        checks.That("P1-K2", "Die einzige Annahmestelle ist vorgewählt, das Anmeldedatum ist heute",
            session.ChosenText("RegistrationPointId") == Stock.PointName && session.Value("RegistrationDate") == DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            $"{session.ChosenText("RegistrationPointId")} | {session.Value("RegistrationDate")}");
        checks.That("P1-K2", "Kein positives tabindex: Die Tab-Reihenfolge folgt dem Formular", Markup.PositiveTabIndexes(page).Count == 0, string.Join(", ", Markup.PositiveTabIndexes(page)));
        var order = page.All(n => n.Name is "input" or "select" or "textarea").Select(n => n.Attr("name")).ToList();
        checks.That("P1-K2", "Feldreihenfolge wie im Entwurf",
            order.SequenceEqual(["RegistrationDate", "RegistrationPointId", "Customer", "StreetId", "Housenumber", "HousenumberPostfix", "TreeCount", "Donation", "Phone", "Mail", "Comment"]), string.Join(", ", order));
        var unlabeled = Markup.FieldsWithoutLabel(page);
        checks.That("P1-K8", "Jedes Eingabefeld des Formulars hat eine verknüpfte Beschriftung, auch „Zusatz“", unlabeled.Count == 0 && session.LabelOf("f-HousenumberPostfix") == "Zusatz" && session.LabelOf("f-RegistrationPointId") == "Annahmestelle",
            $"ohne Beschriftung: [{string.Join(", ", unlabeled)}]");
        checks.That("P1-K2", "Am Formular steht der Hinweis „Strg + Enter speichert.“", Regex.Replace(page.Text(), @"\s+", " ").Contains("Strg + Enter speichert."), "Hinweis fehlt");
        var contact = page.All(n => n.Name == "details").SingleOrDefault();
        checks.That("P1-K2", "Telefon, E-Mail und Kommentar sind freiwillig und aufklappbar",
            contact is not null && contact.All(n => n.Name == "summary").Single().Text().Trim() == "Telefon, E-Mail und Kommentar (freiwillig)"
            && contact.All(n => n.Name is "input" or "textarea").Select(n => n.Attr("name")).SequenceEqual(["Phone", "Mail", "Comment"]), contact?.Text());
        checks.That("P1-K2", "Kein Link führt auf /registration/edit", session.Tree().All(n => n.Name == "a" && (n.Attr("href") ?? "").Contains("registration/edit")).Count() == 0, "Link gefunden");
        checks.That("P1-K3", "Ohne gewählte Straße erklärt die Vorschau, woher die Tour kommt", session.Tree().ById("tour-hint")?.Text().Trim() == "Die Tour ergibt sich aus der Straße.", session.Tree().ById("tour-hint")?.Text());
        checks.That("P1-K3", "Ohne erfasste Abholung zeigt „In dieser Sitzung erfasst“ einen kurzen Hinweis",
            page.All(n => n.Name == "aside").Single().Text().Contains("In dieser Sitzung erfasst") && page.All(n => n.Name == "aside").Single().Text().Contains("Noch nichts."), page.All(n => n.Name == "aside").Single().Text());

        // Alle Pflichtfelder leer, die vorbelegten ausdrücklich geleert: jede deutsche Meldung des Pilots steht am Feld.
        await session.Type("RegistrationDate", "");
        await session.Choose("RegistrationPointId", "Bitte wählen");
        await session.Type("TreeCount", "");
        await session.Type("Donation", "");
        await session.Save(Pilot.Trigger.SaveButton);
        var expected = new Dictionary<string, string>
        {
            ["RegistrationDate"] = "Bitte Anmeldedatum angeben.",
            ["RegistrationPointId"] = "Bitte Annahmestelle auswählen.",
            ["Customer"] = "Bitte Namen angeben.",
            ["StreetId"] = "Bitte Straße auswählen.",
            ["Housenumber"] = "Bitte Hausnummer angeben.",
            ["TreeCount"] = "Bitte Anzahl der Bäume angeben.",
            ["Donation"] = "Bitte Betrag angeben."
        };
        var wrong = expected.Where(e => session.ErrorAt(e.Key) != e.Value).Select(e => $"{e.Key}: {session.ErrorAt(e.Key) ?? "keine"}").ToList();
        checks.That("P1-K2", "Leeres Formular: alle sieben deutschen Pflichtfeldmeldungen stehen am Feld", wrong.Count == 0 && session.VisibleErrors().Count == 7, string.Join(" | ", wrong));
        checks.That("P1-K2", "Leeres Formular: Fehlerzusammenfassung nennt die Zahl der fehlenden Angaben, Fokus im ersten Feld",
            (session.Tree().ById("err-summary")?.Text().Contains("Bitte 7 Angaben ergänzen.") ?? false) && session.Js.LastFocus == "f-RegistrationDate", $"Fokusziel: {session.Js.LastFocus}");

        // Eingaben, die keine Zahl sind, ergeben eine Feldmeldung und nie eine Ausnahme.
        var before = await Store.PickupCount(services);
        await Fill(session, "2026-12-12", "Ines Eingabe", "Birkenallee", "7b", "", "zwei", "12 Euro");
        await session.Save(Pilot.Trigger.SaveAndNewButton);
        checks.That("P1-K2", "„7b“ als Hausnummer, „zwei“ als Baumanzahl und „12 Euro“ als Betrag: Feldmeldungen, nichts gespeichert",
            session.ErrorAt("Housenumber") == "Bitte nur die Zahl angeben. Buchstaben wie „b“ gehören in „Zusatz“." && session.ErrorAt("TreeCount") == "Bitte die Anzahl der Bäume als ganze Zahl angeben."
            && session.ErrorAt("Donation") == "Bitte den Betrag als Zahl angeben, zum Beispiel 12,50." && await Store.PickupCount(services) == before && session.Value("Housenumber") == "7b" && session.Errors.Count == 0,
            $"[{string.Join(" | ", session.VisibleErrors())}] {session.ErrorText}");

        // Betrag mit Dezimalkomma, bei invarianter Kultur des Testrechners.
        await Fill(session, "2026-12-12", "Ines Eingabe", "Birkenallee", "9", "", "1", "12,50");
        await session.Type("Phone", "0151 0000 0009");
        await session.Type("Comment", "Baum liegt im Hof");
        await session.Save(Pilot.Trigger.SaveButton);
        var ines = await Store.Query(services, db => db.Registrations.AsNoTracking().SingleOrDefaultAsync(r => r.Customer == "Ines Eingabe"));
        checks.That("P1-K2", "Betrag „12,50“ wird als 12,5 gespeichert, Telefon und Kommentar ebenfalls",
            ines is not null && ines.Donation == 12.5 && ines.Phone == "0151 0000 0009" && ines.Comment == "Baum liegt im Hof" && ines.Housenumber == 9, ines is null ? "nicht gespeichert" : $"Betrag={ines.Donation}");
        await session.Show<Registrations>();
        var inesRow = session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).SingleOrDefault();
        checks.That("P1-K4", "Die Liste zeigt Betrag und Datum in deutscher Schreibweise", inesRow is not null && inesRow.Text().Contains("12,50 €") && inesRow.Text().Contains("12.12.2026"), inesRow?.Text());
        checks.That("P1-K2", "Formularregeln: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Sperre gegen doppeltes Speichern und der Fall, dass die Datenbank das Speichern ablehnt.</summary>
    public static async Task SaveGuards(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using (var session = await OpenForm(services))
        {
            await Fill(session, "2026-12-12", "Dora Doppelt", "Birkenallee", "2", "", "1", "5");
            await session.Save(Pilot.Trigger.SaveButton);
            await session.Save(Pilot.Trigger.SaveButton);
            await session.Save(Pilot.Trigger.CtrlEnterHotKey);
            await session.Save(Pilot.Trigger.SaveAndNewButton);
            var after = await Store.PickupCount(services);
            checks.That("P1-K2", "Zweimal „Speichern“, danach Strg+Enter und „Speichern & neu“ ergeben genau einen Datensatz und eine Navigation",
                after == before + 1 && session.Nav.Navigations.Count == 1 && session.Errors.Count == 0, $"vorher={before}, nachher={after}, Navigationen={session.Nav.Navigations.Count} {session.ErrorText}");
        }

        // Die Straße verschwindet in einem zweiten Datenkontext, während das Formular offen ist.
        await Store.Query(services, async db =>
        {
            db.Streets.Add(new StreetEntity { Id = "ex-st-weg", Name = "Wegfallgasse", ZipCode = "99999", City = Stock.City, District = "Mitte" });
            return await db.SaveChangesAsync();
        });
        before = await Store.PickupCount(services);
        await using (var session = await OpenForm(services))
        {
            await Fill(session, "2026-12-12", "Frieda Fehler", "Wegfallgasse", "1", "a", "2", "7,50");
            await Store.Query(services, db => db.Streets.Where(s => s.Id == "ex-st-weg").ExecuteDeleteAsync());
            await session.Save(Pilot.Trigger.SaveButton);

            var alert = session.Tree().ById("save-error");
            checks.That("P1-K2", "Scheitert das Speichern in der Datenbank, zeigt die Seite eine deutsche Meldung mit Alarmrolle",
                alert?.Attr("role") == "alert" && alert.Text().Contains("Die Abholung konnte nicht gespeichert werden."), alert?.Text() ?? "keine Meldung");
            checks.That("P1-K2", "Gescheitertes Speichern: keine Navigation, kein Datensatz, alle Eingaben bleiben",
                session.Nav.Navigations.Count == 0 && await Store.PickupCount(services) == before && session.Value("Customer") == "Frieda Fehler" && session.Value("Housenumber") == "1"
                && session.Value("HousenumberPostfix") == "a" && session.Value("TreeCount") == "2" && session.Value("Donation") == "7,50" && session.Errors.Count == 0,
                $"Navigationen={session.Nav.Navigations.Count}, Abholungen={await Store.PickupCount(services)} {session.ErrorText}");

            await session.Choose("StreetId", "Kastanienweg");
            await session.Save(Pilot.Trigger.SaveButton);
            checks.That("P1-K2", "Nach gescheitertem Speichern gelingt ein neuer Versuch mit derselben Seite",
                await Store.PickupCount(services) == before + 1 && session.Nav.Navigations.Count == 1 && session.Errors.Count == 0, $"Abholungen={await Store.PickupCount(services)} {session.ErrorText}");
        }
    }

    /// <summary>„In dieser Sitzung erfasst“: höchstens fünf, auch per „Speichern“ erfasste, bleibt beim Seitenwechsel.</summary>
    public static async Task SessionList(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenForm(services);
        for (var i = 1; i <= 5; i++)
        {
            await Fill(session, null, $"Serie {i}", i % 2 == 0 ? "Lindenstraße" : "Ahornweg", (10 + i).ToString(), "", "1", "5");
            await session.Save(Pilot.Trigger.SaveAndNewButton);
        }
        checks.That("P1-K3", "Nach „Speichern & neu“ nennt die Statusausgabe die Abholung und dass Datum und Annahmestelle übernommen sind",
            session.StatusLines().SequenceEqual(["Abholung gespeichert: Serie 5, Ahornweg 15. Sie steht auf Tour Nord.", "Datum und Annahmestelle sind übernommen.", "Tour Nord öffnen"]),
            $"[{string.Join(" | ", session.StatusLines())}]");

        await Fill(session, null, "Serie 6", "Birkenallee", "16", "", "1", "5");
        await session.Save(Pilot.Trigger.SaveButton);
        await session.Show<Registrations>();
        session.Nav.Place("registration/add");
        await session.Show<AddRegistration>();

        var items = session.PageNode<AddRegistration>().All(n => n.Name == "aside").Single().All(n => n.Name == "li").Select(li => Regex.Replace(li.Text(), @"\s+", " ").Trim()).ToList();
        checks.That("P1-K3", "„In dieser Sitzung erfasst“ zeigt die letzten fünf mit Tour oder „keine Tour“, die per „Speichern“ erfasste zuerst, auch nach dem Wechsel zur Liste und zurück",
            items.SequenceEqual(["Serie 6, Birkenallee 16Tour Süd", "Serie 5, Ahornweg 15Tour Nord", "Serie 4, Lindenstraße 14keine Tour", "Serie 3, Ahornweg 13Tour Nord", "Serie 2, Lindenstraße 12keine Tour"]),
            $"[{string.Join(" | ", items)}]");
        checks.That("P1-K3", "Die Meldung der Liste steht nach dem Wechsel zum Formular nicht mehr da", session.StatusLines().Count == 0, $"[{string.Join(" | ", session.StatusLines())}]");
        checks.That("P1-K3", "Sitzungsliste: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Die Statusmeldung liest die Tour frisch: Eine Zuordnung in einem zweiten Datenkontext zählt.</summary>
    public static async Task TourAssignedWhileFormIsOpen(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenForm(services);
        await Fill(session, "2026-12-12", "Nora Nachtrag", "Lindenstraße", "8", "", "1", "5");
        var hintBefore = session.Tree().ById("tour-hint")?.Text().Trim();
        await Store.Query(services, db => db.Streets.Where(s => s.Id == Stock.Lindenstrasse).ExecuteUpdateAsync(s => s.SetProperty(x => x.CollectionTourId, Stock.SuedId)));

        await session.Save(Pilot.Trigger.SaveButton);
        await session.Show<Registrations>();
        checks.That("P1-K3", "Wird die Lindenstraße bei offenem Formular in einem zweiten Datenkontext einer Tour zugeordnet, meldet die Statusausgabe die Tour statt der Warnung",
            hintBefore == "Lindenstraße gehört noch zu keiner Sammeltour. Speichern geht trotzdem."
            && session.StatusLines().SequenceEqual(["Abholung gespeichert: Nora Nachtrag, Lindenstraße 8. Sie steht auf Tour Süd.", "Tour Süd öffnen"]) && session.Errors.Count == 0,
            $"vorher: {hintBefore} | [{string.Join(" | ", session.StatusLines())}] {session.ErrorText}");
    }
}

/// <summary>Abholungsliste: Beispiele P1-E6 und P1-E7 und P1-K4.</summary>
static class Listing
{
    private static async Task<UiSession> OpenList(IServiceProvider services, string address = "registrations") => await UiSession.Start<Registrations>(services, address);

    private static List<string> Names(UiSession session) =>
        session.Tree().All(n => n.Name == "tbody").SelectMany(b => b.All(n => n.HasClass("ctm-row-title"))).Select(n => n.Text().Trim()).ToList();

    private static string? Count(UiSession session) => session.Tree().ById("result-count")?.Text().Trim();

    private static async Task Search(UiSession session, string text)
    {
        await session.Type("q", text);
        // Enter im Suchfeld löst im Browser das Absenden der Suchleiste aus.
        await session.Submit("ctm-searchbar");
    }

    public static async Task SeasonStart(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);
        var empty = session.Tree().All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        var action = empty?.All(n => n.Name == "a").SingleOrDefault();
        checks.That("P1-K4", "Saisonstart: Ohne Abholungen erklärt die Liste den nächsten Schritt mit „Abholung erfassen“",
            empty is not null && empty.Text().Contains("Noch keine Abholungen erfasst") && action?.Text().Trim() == "Abholung erfassen" && session.PathOf(action) == "/registration/add"
            && session.Tree().All(n => n.Name == "table").Count() == 0 && Count(session) is null
            && session.Tree().ById("result-tree-count") is null && session.Errors.Count == 0, $"{empty?.Text()} {session.ErrorText}");
    }

    public static async Task P1_E6_SearchFindsOneRow(IServiceProvider services, Checks checks)
    {
        // Gegeben: „Lea Probe, Ahornweg 3“, „Erika Beispiel, Ahornweg 7b“ und „Karl Test, Birkenallee 21“.
        await using var session = await OpenList(services);
        var given = Names(session);
        checks.That("P1-E6", "Gegeben: drei Abholungen, ohne Suche steht „3 Abholungen“ über der Liste",
            given.Order().SequenceEqual(["Erika Beispiel", "Karl Test", "Lea Probe"]) && Count(session) == "3 Abholungen", $"[{string.Join(", ", given)}] {Count(session)}");

        await Search(session, "Ahornweg 7");

        var rows = session.Tree().All(n => n.Name == "tbody").SelectMany(b => b.All(n => n.Name == "tr")).ToList();
        var edit = rows.FirstOrDefault()?.All(n => n.Name == "button" && n.Text().Trim() == "Bearbeiten").SingleOrDefault();
        checks.That("P1-E6", "Die Liste zeigt genau eine Zeile „Erika Beispiel“ mit „Bearbeiten“",
            rows.Count == 1 && Names(session).SequenceEqual(["Erika Beispiel"]) && rows[0].Text().Contains("Ahornweg 7b") && edit is not null && edit.Events.ContainsKey("onclick"),
            $"Zeilen=[{string.Join(", ", Names(session))}]");
        checks.That("P1-E6", "Darüber steht „1 von 3 Abholungen“", Count(session) == "1 von 3 Abholungen", Count(session));
        checks.That("P1-K4", "P1-E6: Suchtext steht nicht in der Adresse der Seite", session.Nav.Navigations.Count == 0 && !session.Nav.Uri.Contains("Ahornweg"), session.Nav.Uri);
        checks.That("P1-E6", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P1_E7_SearchWithoutHit(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);
        await Search(session, "Zypressenhain");

        var tree = session.Tree();
        var empty = tree.All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        var reset = tree.All(n => n.Name == "button" && n.Text().Trim() == "Suche zurücksetzen").ToList();
        checks.That("P1-E7", "Statt der Tabelle steht „Keine Abholung gefunden“",
            tree.All(n => n.Name == "table").Count() == 0 && empty is not null && empty.All(n => n.Name == "h2").Single().Text().Trim() == "Keine Abholung gefunden" && empty.Text().Contains("„Zypressenhain“"),
            empty?.Text() ?? "kein Leerzustand");
        checks.That("P1-E7", "Die Schaltfläche „Suche zurücksetzen“ steht im Leerzustand", reset.Count == 1 && empty is not null && empty.All(n => n == reset[0]).Any() && reset[0].HasClass("ctm-btn"),
            $"Schaltflächen={reset.Count}");
        checks.That("P1-K4", "P1-E7: Über dem Leerzustand steht „0 von 3 Abholungen“", Count(session) == "0 von 3 Abholungen", Count(session));

        string? TreeCount() => session.Tree().ById("result-tree-count")?.Text().Trim();
        checks.That("P1-K4", "Ohne Treffer steht „0 Bäume“ neben der Trefferzahl", TreeCount() == "0 Bäume", TreeCount());

        await session.Click(reset[0]);
        checks.That("P1-E7", "Nach „Suche zurücksetzen“ zeigt die Liste wieder alle drei Abholungen",
            Names(session).Count == 3 && Count(session) == "3 Abholungen" && session.Value("q") == "" && session.Tree().All(n => n.HasClass("ctm-empty")).Count() == 0,
            $"[{string.Join(", ", Names(session))}] {Count(session)}");
        checks.That("P1-K4", "Nach dem Zurücksetzen zählen wieder alle sechs Bäume", TreeCount() == "6 Bäume", TreeCount());

        await session.Choose("tour", Stock.NordName);
        checks.That("P1-K4", "Der Tourfilter zählt nur die drei Bäume der beiden sichtbaren Abholungen",
            Count(session) == "2 von 3 Abholungen" && TreeCount() == "3 Bäume", $"{Count(session)} | {TreeCount()}");
        await session.Choose("sort", "Straße und Hausnummer");
        checks.That("P1-K4", "Die Sortierung ändert die Baumzahl nicht", TreeCount() == "3 Bäume", TreeCount());
        await Search(session, "Lea Probe");
        checks.That("P1-K4", "Bleibt in der Suche ein einzelner Baum sichtbar, steht dort „1 Baum“",
            Count(session) == "1 von 3 Abholungen" && TreeCount() == "1 Baum", $"{Count(session)} | {TreeCount()}");
        checks.That("P1-E7", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Suche, kombinierte Filter und die drei Sortierungen einmal über die gerenderte Liste.</summary>
    public static async Task RenderedSelection(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);

        await Search(session, "Ahornweg 3");
        checks.That("P1-K4", "Im Bestand mit Ahornweg ab Hausnummer 3 findet „Ahornweg 3“ nur Lea Probe", Names(session).SequenceEqual(["Lea Probe"]), string.Join(", ", Names(session)));
        await Search(session, "erika AHORNWEG");
        checks.That("P1-K4", "„erika AHORNWEG“ findet Erika Beispiel", Names(session).SequenceEqual(["Erika Beispiel"]), string.Join(", ", Names(session)));
        await Search(session, "0021");
        checks.That("P1-K4", "Die Suche findet über das Telefon", Names(session).SequenceEqual(["Karl Test"]), string.Join(", ", Names(session)));
        await Search(session, "\"Erika' (or) \"x\" or 1 eq 1");
        checks.That("P1-K4", "Eine Suche mit Anführungszeichen, Klammern und dem Wort or liefert ohne Fehler den Leerzustand",
            session.Tree().All(n => n.HasClass("ctm-empty")).Count() == 1 && Names(session).Count == 0 && session.Errors.Count == 0, session.ErrorText);

        await session.Click(session.NativeButton("Suche zurücksetzen"));
        await session.Choose("tour", "Ohne Tour");
        var noHit = session.Tree().All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        checks.That("P1-K4", "Ein Filter ohne Treffer zeigt den Leerzustand", noHit is not null && noHit.Text().Contains("Keine Abholung gefunden") && noHit.Text().Contains("„dieser Auswahl“") && Count(session) == "0 von 3 Abholungen",
            noHit?.Text() ?? "kein Leerzustand");

        var ottoId = await Stock.AddPickup(services, "Otto Ohnetour", Stock.Lindenstrasse, 4, "", 11, 1, 10, comment: "Baum liegt vor dem Gartentor");
        await using var list = await OpenList(services);
        checks.That("P1-K4", "Sortierung „Neueste zuerst“ ist die Vorgabe", list.ChosenText("sort") == "Neueste zuerst" && Names(list).SequenceEqual(["Erika Beispiel", "Otto Ohnetour", "Karl Test", "Lea Probe"]),
            string.Join(", ", Names(list)));
        await list.Choose("sort", "Name A–Z");
        checks.That("P1-K4", "Sortierung „Name A–Z“", Names(list).SequenceEqual(["Erika Beispiel", "Karl Test", "Lea Probe", "Otto Ohnetour"]) && Count(list) == "4 Abholungen", string.Join(", ", Names(list)));
        await list.Choose("sort", "Straße und Hausnummer");
        checks.That("P1-K4", "Sortierung „Straße und Hausnummer“", Names(list).SequenceEqual(["Lea Probe", "Erika Beispiel", "Karl Test", "Otto Ohnetour"]), string.Join(", ", Names(list)));

        await list.Choose("tour", "Ohne Tour");
        checks.That("P1-K4", "Der Filter „Ohne Tour“ zeigt genau die Abholung der Lindenstraße", Names(list).SequenceEqual(["Otto Ohnetour"]) && Count(list) == "1 von 4 Abholungen", $"{string.Join(", ", Names(list))} | {Count(list)}");
        await list.Choose("tour", Stock.NordName);
        await list.Choose("stelle", Stock.PointName);
        await Search(list, "probe");
        checks.That("P1-K4", "Suche, Annahmestelle und Tour lassen sich kombinieren", Names(list).SequenceEqual(["Lea Probe"]) && Count(list) == "1 von 4 Abholungen", $"{string.Join(", ", Names(list))} | {Count(list)}");
        await Search(list, "gartentor");
        checks.That("P1-K4", "Der Tourfilter gilt bei der Suche über den Kommentar weiter: Tour Nord blendet den Treffer der Lindenstraße aus",
            Names(list).Count == 0 && list.ChosenText("tour") == Stock.NordName && Count(list) == "0 von 4 Abholungen", $"{string.Join(", ", Names(list))} | {Count(list)}");
        await list.Choose("tour", "Ohne Tour");
        checks.That("P1-K4", "Die Suche findet über den Kommentar: „gartentor“ zeigt Otto Ohnetour mit seinem Kommentar",
            Names(list).SequenceEqual(["Otto Ohnetour"]) && Count(list) == "1 von 4 Abholungen" && list.Tree().All(n => n.HasClass("ctm-cell-sub")).Any(n => n.Text().Trim() == "Baum liegt vor dem Gartentor"),
            $"{string.Join(", ", Names(list))} | {Count(list)}");

        await list.Click(list.NativeButton("Suche zurücksetzen"));
        checks.That("P1-K4", "„Suche zurücksetzen“ leert Suchtext und beide Filter, die Sortierung bleibt",
            list.Value("q") == "" && list.ChosenText("stelle") == "Alle" && list.ChosenText("tour") == "Alle" && list.ChosenText("sort") == "Straße und Hausnummer" && Names(list).Count == 4,
            $"q='{list.Value("q")}' stelle={list.ChosenText("stelle")} tour={list.ChosenText("tour")} sort={list.ChosenText("sort")}");

        var tourOptions = list.Field("tour").All(n => n.Name == "option").Select(n => n.Text().Trim()).ToList();
        var otto = list.Tree().All(n => n.Name == "tr").Single(tr => tr.All(n => n.Attr("id") == $"edit-{ottoId}").Any());
        var nordLink = list.Tree().All(n => n.Name == "tbody").Single().All(n => n.Name == "a" && n.Text().Trim() == Stock.NordName).First();
        checks.That("P1-K4", "Tourfilter bietet Alle, die Sammeltouren und „Ohne Tour“; die Tourspalte führt zur heutigen Touransicht oder zeigt „keine Tour“",
            tourOptions.SequenceEqual(["Alle", Stock.NordName, Stock.SuedName, "Ohne Tour"]) && otto.Text().Contains("keine Tour") && list.PathOf(nordLink) == $"/collection-tours/{Stock.NordId}/registrations",
            $"[{string.Join(", ", tourOptions)}] {nordLink.Attr("href")}");
        var unlabeled = Markup.FieldsWithoutLabel(list.PageNode<Registrations>());
        checks.That("P1-K8", "Jedes Eingabefeld der Suchleiste hat eine verknüpfte Beschriftung", unlabeled.Count == 0 && list.LabelOf("f-q") == "Suchen" && list.LabelOf("f-sort") == "Sortieren",
            $"ohne Beschriftung: [{string.Join(", ", unlabeled)}]");
        var cells = otto.All(n => n.Name == "td").Select(n => n.Attr("data-label")).Where(l => l is not null).ToList();
        checks.That("P1-K8", "Die Zeilen tragen die Beschriftungen für die mobile Kartenansicht", cells.SequenceEqual(["Adresse", "Bäume", "Betrag", "Tour", "Annahme"]), string.Join(", ", cells));
        checks.That("P1-K4", "Gerenderte Auswahl: Keine Renderfehler", session.Errors.Count == 0 && list.Errors.Count == 0, session.ErrorText + list.ErrorText);
    }

    /// <summary>Vorläufige Übergänge zu Bearbeiten, Löschen und Export, bis die Folgetickets sie ablösen.</summary>
    public static async Task RowActionsAndExport(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);
        var erikaId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Erika Beispiel").Select(r => r.Id).SingleAsync());
        var leaId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Lea Probe").Select(r => r.Id).SingleAsync());

        var buttons = session.Tree().All(n => n.Name == "tbody").Single().All(n => n.Name == "button").ToList();
        var labels = buttons.Select(b => b.Attr("aria-label")).ToList();
        checks.That("P1-K4", "„Bearbeiten“ und „Löschen“ haben je Zeile einen eindeutigen zugänglichen Namen",
            labels.Count == 8 && labels.Distinct().Count() == 8 && labels.Contains("Erika Beispiel bearbeiten") && labels.Contains("Erika Beispiel löschen") && buttons.All(b => b.HasClass("ctm-btn") && b.Events.ContainsKey("onclick")),
            string.Join(", ", labels));
        checks.That("P1-K8", "Kein Doppelklick nötig: Die Zeilen haben keinen Doppelklick-Handler, die Aktionen sind Schaltflächen",
            session.Tree().All(n => n.Events.ContainsKey("ondblclick")).Count() == 0 && session.Tree().All(n => n.Component is RadzenDataGrid<Registration>).Count() == 0, "Doppelklick-Handler gefunden");

        // Bearbeiten: Suche und Sortierung setzen, Dialog öffnen, im zweiten Datenkontext ändern, schließen.
        await Search(session, "Ahornweg");
        await session.Choose("sort", "Name A–Z");
        await session.ClickWithoutWaiting(session.Tree().ById($"edit-{erikaId}")!);
        await session.WaitFor(() => session.DialogOpen<EditRegistration>(), "Bearbeitungsdialog öffnet sich");
        checks.That("P1-K4", "„Bearbeiten“ öffnet den bestehenden Dialog mit dem Titel „Abholung bearbeiten“",
            session.DialogOpen<EditRegistration>() && session.OpenedDialogs.SequenceEqual(["Abholung bearbeiten"]), string.Join(", ", session.OpenedDialogs));
        await Store.Query(services, db => db.Registrations.Where(r => r.Id == leaId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Customer, "Lea Geändert")));
        await session.ClickWithoutWaiting(session.DialogNode<EditRegistration>().All(n => n.IsButton("Abbruch")).Single());
        await session.WaitFor(() => !session.DialogOpen<EditRegistration>(), "Bearbeitungsdialog schließt");
        checks.That("P1-K4", "Nach dem Schließen des Dialogs bleiben Suche und Sortierung erhalten, Liste und Trefferzahl sind aktuell",
            session.Value("q") == "Ahornweg" && session.ChosenText("sort") == "Name A–Z" && Names(session).SequenceEqual(["Erika Beispiel", "Lea Geändert"]) && Count(session) == "2 von 4 Abholungen",
            $"q='{session.Value("q")}' sort={session.ChosenText("sort")} [{string.Join(", ", Names(session))}] {Count(session)}");
        checks.That("P1-K8", "Nach dem Schließen des Dialogs geht der Fokus zurück auf „Bearbeiten“ der Zeile", session.Js.LastFocus == $"edit-{erikaId}", session.Js.LastFocus);

        // Löschen behält die Rückfrage: Abbrechen erhält die Abholung, Bestätigen löscht über den bestehenden Dienst.
        var before = await Store.PickupCount(services);
        await session.ClickWithoutWaiting(session.Tree().ById($"delete-{leaId}")!);
        await session.WaitFor(() => session.OpenedDialogs.Count == 2, "Rückfrage öffnet sich");
        var question = session.Tree().All(n => n.HasClass("rz-dialog-confirm-message") || n.HasClass("rz-dialog-alert-message")).Select(n => n.Text().Trim()).FirstOrDefault()
            ?? string.Concat(session.Tree().All(n => n.HasClass("rz-dialog-content")).Select(n => n.Text()));
        checks.That("P1-K4", "„Löschen“ fragt nach und spricht von der Abholung", session.OpenedDialogs[^1] == "Abholung löschen" && question.Contains("diese Abholung löschen"), $"{session.OpenedDialogs[^1]}: {question}");
        await session.ClickWithoutWaiting(session.Tree().All(n => n.IsButton("Abbrechen")).Single());
        await session.WaitFor(() => session.ClosedResults.Count == 2, "Rückfrage schließt nach Abbrechen");
        checks.That("P1-K4", "Abbrechen der Rückfrage erhält die Abholung und gibt den Fokus an „Löschen“ zurück",
            await Store.PickupCount(services) == before && Names(session).Contains("Lea Geändert") && session.Js.LastFocus == $"delete-{leaId}", $"Abholungen={await Store.PickupCount(services)}, Fokus={session.Js.LastFocus}");

        await session.ClickWithoutWaiting(session.Tree().ById($"delete-{leaId}")!);
        await session.WaitFor(() => session.OpenedDialogs.Count == 3, "Rückfrage öffnet sich erneut");
        await session.ClickWithoutWaiting(session.Tree().All(n => n.IsButton("Löschen")).Single());
        await session.WaitFor(() => session.ClosedResults.Count == 3 && !Names(session).Contains("Lea Geändert"), "Rückfrage schließt nach Bestätigen");
        checks.That("P1-K4", "Bestätigen löscht die Abholung; Suche bleibt, Liste und Trefferzahl sind aktuell",
            await Store.PickupCount(services) == before - 1 && Names(session).SequenceEqual(["Erika Beispiel"]) && Count(session) == "1 von 3 Abholungen" && session.Value("q") == "Ahornweg",
            $"Abholungen={await Store.PickupCount(services)} [{string.Join(", ", Names(session))}] {Count(session)}");

        // Export, vorläufig: Die Aktion sagt, was sie liefert, und ruft die bestehende Adresse ohne Suchparameter auf.
        await Search(session, "Geheimsuche");
        var export = session.Tree().All(n => n.HasClass("ctm-export")).Single();
        var exportButtons = export.All(n => n.Name == "button").ToList();
        checks.That("P1-K4", "Die Exportaktion sagt, was sie liefert: „Alle Abholungen exportieren“ als CSV und Excel, mit Hinweis zu Suche und Filter",
            export.Attr("role") == "group" && session.Tree().ById(export.Attr("aria-labelledby") ?? "")?.Text().Trim() == "Alle Abholungen exportieren"
            && exportButtons.Select(b => b.Text().Trim()).SequenceEqual(["CSV", "Excel"]) && exportButtons.Select(b => b.Attr("aria-label")).SequenceEqual(["Alle Abholungen exportieren als CSV", "Alle Abholungen exportieren als Excel"])
            && export.Text().Contains("Suche und Filter werden noch nicht in die Datei übernommen."), export.Text());
        await session.Click(exportButtons[0]);
        await session.Click(exportButtons[1]);
        var targets = session.Nav.Navigations.Select(n => (Uri: Uri.UnescapeDataString(n.Uri), n.ForceLoad)).ToList();
        checks.That("P1-K4", "Der Export steuert die bestehenden Adressen an; sie enthalten weder Suchtext noch Filter- oder Sortierparameter",
            targets.SequenceEqual([("http://localhost/export/registrations/csv(fileName='Registrations')?$expand=RegistrationPoint,Street", true), ("http://localhost/export/registrations/excel(fileName='Registrations')?$expand=RegistrationPoint,Street", true)]),
            string.Join(" | ", targets));
        checks.That("P1-K4", "Zeilenaktionen und Export: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Suche, Annahmestelle und Tour zusammen an der gerenderten Liste; jeder Filter allein zeigt etwas anderes.</summary>
    public static async Task RenderedCombination(IServiceProvider services, Checks checks)
    {
        await using var list = await OpenList(services);
        string Shown() => $"{string.Join(", ", Names(list))} | {Count(list)}";

        checks.That("P1-K4", "Gerenderte Liste: „Neueste zuerst“ stellt bei gleichem Anmeldedatum die zuletzt erfasste Abholung nach oben",
            Names(list).SequenceEqual(["Erika Beispiel", "Otto Ohnetour", "Nora Nachbar", "Jonas Muster", "Karl Test", "Lea Probe"]) && Count(list) == "6 Abholungen", Shown());

        await Search(list, "gartentor");
        var comments = list.Tree().All(n => n.HasClass("ctm-cell-sub")).Select(n => n.Text().Trim()).ToList();
        checks.That("P1-K4", "Gerenderte Liste: Die Suche nach „gartentor“ findet beide Abholungen mit diesem Wort im Kommentar",
            Names(list).SequenceEqual(["Otto Ohnetour", "Jonas Muster"]) && Count(list) == "2 von 6 Abholungen" && comments.Contains("Baum liegt vor dem Gartentor") && comments.Contains("Gartentor klemmt"), Shown());
        await list.Choose("tour", Stock.NordName);
        checks.That("P1-K4", "Gerenderte Liste: Kommentarsuche und Tour Nord zusammen zeigen nur Jonas Muster", Names(list).SequenceEqual(["Jonas Muster"]) && Count(list) == "1 von 6 Abholungen", Shown());
        await list.Choose("stelle", Stock.PointName);
        checks.That("P1-K4", "Gerenderte Liste: Kommt die Annahmestelle Testhof dazu, bleibt kein Treffer",
            Names(list).Count == 0 && Count(list) == "0 von 6 Abholungen" && list.Tree().All(n => n.HasClass("ctm-empty")).Count() == 1, Shown());
        await list.Choose("stelle", Stock.SecondPointName);
        checks.That("P1-K4", "Gerenderte Liste: Mit der Annahmestelle Rathaus steht Jonas Muster wieder da", Names(list).SequenceEqual(["Jonas Muster"]) && Count(list) == "1 von 6 Abholungen", Shown());

        await Search(list, "");
        await list.Choose("sort", "Name A–Z");
        var both = Names(list);
        await list.Choose("stelle", "Alle");
        var tourOnly = Names(list);
        await list.Choose("tour", "Alle");
        await list.Choose("stelle", Stock.SecondPointName);
        var pointOnly = Names(list);
        checks.That("P1-K4", "Gerenderte Liste: Tour Nord und Annahmestelle Rathaus zusammen zeigen weniger als jeder Filter allein",
            both.SequenceEqual(["Jonas Muster", "Nora Nachbar"]) && tourOnly.SequenceEqual(["Erika Beispiel", "Jonas Muster", "Lea Probe", "Nora Nachbar"]) && pointOnly.SequenceEqual(["Jonas Muster", "Karl Test", "Nora Nachbar"])
            && Count(list) == "3 von 6 Abholungen",
            $"beide=[{string.Join(", ", both)}] Tour=[{string.Join(", ", tourOnly)}] Annahmestelle=[{string.Join(", ", pointOnly)}] {Count(list)}");

        await list.Choose("stelle", "Alle");
        await list.Choose("tour", Stock.NordName);
        await list.Choose("sort", "Straße und Hausnummer");
        var addresses = list.Tree().All(n => n.Name == "td" && n.Attr("data-label") == "Adresse").Select(td => td.Children.First().Text().Trim()).ToList();
        checks.That("P1-K4", "Gerenderte Liste: „Straße und Hausnummer“ ordnet die Hausnummern einer Straße als Zahl: Ahornweg 3, 7b, 12, danach die Eichenstraße",
            Names(list).SequenceEqual(["Lea Probe", "Erika Beispiel", "Nora Nachbar", "Jonas Muster"]) && addresses.SequenceEqual(["Ahornweg 3", "Ahornweg 7b", "Ahornweg 12", "Eichenstraße 12"]),
            $"{Shown()} [{string.Join(", ", addresses)}]");
        checks.That("P1-K4", "Kombinierte Auswahl: Keine Renderfehler", list.Errors.Count == 0, list.ErrorText);
    }

    /// <summary>Fällt die korrigierte Abholung aus den Suchtreffern, bleibt der Tastaturfokus an einer erreichbaren Stelle der Liste.</summary>
    public static async Task EditedRowLeavesSearch(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);
        var karlId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Karl Test").Select(r => r.Id).SingleAsync());
        var total = await Store.PickupCount(services);

        await Search(session, "Karl");
        var found = Names(session);
        await session.ClickWithoutWaiting(session.Tree().ById($"edit-{karlId}")!);
        await session.WaitFor(() => session.DialogOpen<EditRegistration>(), "Bearbeitungsdialog öffnet sich");
        // Die Korrektur im bestehenden Dialog ändert das einzige Merkmal, das zur Suche passt.
        await session.ChangeInDialog<EditRegistration>("Customer", "Carl Test");
        await session.SubmitRadzenDialog<EditRegistration>("Speichern");

        var stored = await Store.Query(services, db => db.Registrations.Where(r => r.Id == karlId).Select(r => r.Customer).SingleAsync());
        var title = session.Tree().ById("page-title");
        checks.That("P1-K8", "Fällt die bearbeitete Abholung aus den Suchtreffern, geht der Fokus nach dem Dialog auf die Überschrift der Liste",
            found.SequenceEqual(["Karl Test"]) && stored == "Carl Test" && !session.DialogOpen<EditRegistration>() && session.Tree().ById($"edit-{karlId}") is null
            && session.Js.LastFocus == "page-title" && title?.Name == "h1" && title.Attr("tabindex") == "-1",
            $"gefunden=[{string.Join(", ", found)}], gespeichert={stored}, Fokus={session.Js.LastFocus}");
        checks.That("P1-K4", "Nach der Korrektur bleibt die Suche stehen und zeigt den Leerzustand mit „Suche zurücksetzen“",
            session.Value("q") == "Karl" && Count(session) == $"0 von {total} Abholungen" && session.Tree().All(n => n.HasClass("ctm-empty")).Single().All(n => n.Name == "button" && n.Text().Trim() == "Suche zurücksetzen").Count() == 1
            && session.Errors.Count == 0, $"q='{session.Value("q")}' {Count(session)} {session.ErrorText}");
    }

    /// <summary>
    /// Löschen direkt aus der frisch geöffneten Liste: Die Sitzung hat zuvor weder einen Dialog geöffnet noch Straßen
    /// mit Änderungsverfolgung geladen. Die Rückmeldung muss zum Ergebnis passen.
    /// </summary>
    public static async Task DeleteFromFreshList(IServiceProvider services, Checks checks)
    {
        var leaId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Lea Probe").Select(r => r.Id).SingleAsync());
        var before = await Store.PickupCount(services);

        await using var session = await OpenList(services);
        await session.ClickWithoutWaiting(session.Tree().ById($"delete-{leaId}")!);
        await session.WaitFor(() => session.OpenedDialogs.Count == 1, "Rückfrage öffnet sich");
        await session.ClickWithoutWaiting(session.Tree().All(n => n.IsButton("Löschen")).Single());
        await session.WaitFor(() => session.ClosedResults.Count == 1 && !Names(session).Contains("Lea Probe"), "Rückfrage schließt nach Bestätigen");

        var stillStored = await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == leaId));
        checks.That("P1-K4", "Löschen aus der frisch geöffneten Liste, ohne vorherigen Dialog: Die Abholung ist gelöscht, Liste und Trefferzahl sind aktuell",
            session.OpenedDialogs.SequenceEqual(["Abholung löschen"]) && !stillStored && await Store.PickupCount(services) == before - 1
            && Names(session).SequenceEqual(["Erika Beispiel", "Karl Test"]) && Count(session) == "2 Abholungen",
            $"gespeichert={stillStored}, Abholungen={await Store.PickupCount(services)} [{string.Join(", ", Names(session))}] {Count(session)}");
        checks.That("P1-K4", "Löschen aus der frisch geöffneten Liste: Nach der erfolgreichen Löschung steht keine Fehlermeldung in der Statusausgabe",
            session.StatusLines().Count == 0 && session.Tree().ById("status")!.All(n => n.HasClass("ctm-flash")).Count() == 0 && session.Errors.Count == 0,
            $"[{string.Join(" | ", session.StatusLines())}] {session.ErrorText}");
        checks.That("P1-K8", "Nach dem Löschen geht der Fokus auf die Überschrift der Liste", session.Js.LastFocus == "page-title", session.Js.LastFocus);

        // Der Dienst allein, in einem Datenkontext, der nur diese Abholung kennt: Er liefert die gelöschte Abholung samt Straße und Annahmestelle.
        var karlId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Karl Test").Select(r => r.Id).SingleAsync());
        Registration? deleted = null;
        string? failure = null;
        await using (var scope = services.CreateAsyncScope())
        {
            try
            {
                deleted = await scope.ServiceProvider.GetRequiredService<ApplicationDbService>().DeleteRegistration(karlId);
            }
            catch (Exception ex)
            {
                failure = $"{ex.GetType().Name}: {ex.Message}";
            }
        }
        checks.That("P1-K4", "Der bestehende Löschdienst liefert in einem frischen Datenkontext die gelöschte Abholung mit Straße und Annahmestelle, ohne Ausnahme",
            failure is null && deleted is { Customer: "Karl Test", RegistrationPointName: Stock.PointName } && deleted.Street == "Birkenallee 1-30 | Musterstadt"
            && !await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == karlId)),
            failure ?? $"{deleted?.Customer} | {deleted?.Street} | {deleted?.RegistrationPointName}");
    }

    /// <summary>Auch die ID in der Adresse ist Eingabe.</summary>
    public static async Task SavedIdIsInput(IServiceProvider services, Checks checks)
    {
        foreach (var address in new[] { "registrations?saved=gibt-es-nicht", "registrations?saved=", "registrations?saved=%27%20or%201%20eq%201&text=Abholung%20gespeichert" })
        {
            await using var session = await OpenList(services, address);
            checks.That("P1-K4", $"Aufruf der Liste mit unbekannter ID ({address}) zeigt keine Statusmeldung, keine Markierung und keinen Fehler",
                session.StatusLines().Count == 0 && session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).Count() == 0 && Names(session).Count == 3 && session.Errors.Count == 0,
                $"[{string.Join(" | ", session.StatusLines())}] {session.ErrorText}");
        }
    }
}

/// <summary>Gemeinsamer Rahmen: P1-K1 und die Bedienregeln aus P1-K8.</summary>
static class Frame
{
    private static List<(string Label, string Path)> Links(UiSession session, Node container, Func<Node, bool> filter) =>
        container.All(n => n.Name == "a" && filter(n)).Select(a => (Regex.Replace(a.Text(), @"\s+", " ").Trim(), session.PathOf(a)!)).ToList();

    private static Node Nav(UiSession session, string label) => session.Tree().All(n => n.Name == "nav" && n.Attr("aria-label") == label).Single();

    private static string? Current(UiSession session, string navLabel) =>
        Nav(session, navLabel).All(n => n.Name == "a" && n.Attr("aria-current") == "page").Select(a => a.Text().Trim()).SingleOrDefault();

    public static async Task Menus(IServiceProvider services, Checks checks)
    {
        // Nicht angemeldet, auf der Abholungsliste.
        await using var session = await UiSession.Start<Registrations>(services, "registrations");
        var side = Nav(session, "Hauptmenü");
        var groups = side.All(n => n.HasClass("ctm-nav-group")).Select(g => (Title: g.All(n => n.HasClass("ctm-nav-title")).Single().Text().Trim(), Items: Links(session, g, _ => true))).ToList();
        checks.That("P1-K1", "Menü links: Gruppe „Arbeit“ mit Start, Abholungen, Sammlung, Zettelverteilung auf den heutigen Seiten",
            groups.Count == 2 && groups[0].Title == "Arbeit" && groups[0].Items.SequenceEqual([("Start", "/"), ("Abholungen", "/registrations"), ("Sammlung", "/collection-tours"), ("Zettelverteilung", "/distribution-tours")]),
            string.Join(" | ", groups.Select(g => $"{g.Title}: {string.Join(", ", g.Items)}")));
        checks.That("P1-K1", "Menü links: Gruppe „Stammdaten“ mit Straßen und Annahmestellen auf den heutigen Seiten",
            groups.Count == 2 && groups[1].Title == "Stammdaten" && groups[1].Items.SequenceEqual([("Straßen", "/streets"), ("Annahmestellen", "/registration-points")]),
            string.Join(" | ", groups.Select(g => $"{g.Title}: {string.Join(", ", g.Items)}")));
        var tabs = Links(session, Nav(session, "Hauptmenü unten"), _ => true);
        checks.That("P1-K1", "Menü unten am Smartphone: Start, Abholungen, Touren und Mehr",
            tabs.SequenceEqual([("Start", "/"), ("Abholungen", "/registrations"), ("Touren", "/collection-tours"), ("Mehr", "/more")]), string.Join(", ", tabs));
        checks.That("P1-K1", "Beide Navigationsbereiche sind beschriftet und der aktive Eintrag trägt aria-current",
            session.Tree().All(n => n.Name == "nav").All(n => !string.IsNullOrWhiteSpace(n.Attr("aria-label"))) && Current(session, "Hauptmenü") == "Abholungen" && Current(session, "Hauptmenü unten") == "Abholungen",
            $"links={Current(session, "Hauptmenü")}, unten={Current(session, "Hauptmenü unten")}");

        var frame = session.Tree().All(n => n.HasClass("ctm-shell")).Single();
        var cta = frame.All(n => n.Name == "a" && (n.HasClass("ctm-side-cta") || n.HasClass("ctm-top-cta"))).ToList();
        checks.That("P1-K1", "„Abholung erfassen“ steht im Rahmen jeder Seite, links im Menü und oben am Smartphone, und behält dort seinen Namen im Markup",
            cta.Count == 2 && cta.All(a => a.Text().Trim() == "Abholung erfassen" && session.PathOf(a) == "/registration/add") && cta.Single(a => a.HasClass("ctm-top-cta")).All(n => n.HasClass("ctm-cta-text")).Single().Text() == "Abholung erfassen",
            string.Join(" | ", cta.Select(a => $"{a.Text().Trim()} -> {a.Attr("href")}")));
        checks.That("P1-K1", "Nicht angemeldet: Profil, Benutzer, Rollen und Abmelden erscheinen nicht",
            session.Tree().ById("account-menu") is null && !frame.All(n => n.HasClass("ctm-topbar")).Single().Text().Contains("Abmelden"), "Konto-Menü sichtbar");
        checks.That("P1-K1", "Der Dialog-Host bleibt im Rahmen; der Schalter für die dunkle Darstellung ist entfallen",
            session.Tree().All(n => n.Component is RadzenDialog).Count() == 1 && session.Tree().All(n => n.Component is RadzenAppearanceToggle).Count() == 0, "Dialog-Host fehlt oder Schalter vorhanden");
        var status = session.Tree().ById("status");
        checks.That("P1-K8", "Die Statusausgabe des Rahmens hat die Statusrolle und steht vor dem Seiteninhalt",
            status?.Attr("role") == "status" && status.Attr("aria-live") == "polite" && frame.All(n => n.Name == "main").Single().Children.First(c => c.Name != "#text").Attr("id") == "status", $"role={status?.Attr("role")}");
        checks.That("P1-K1", "Menüs: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task Account(IServiceProvider services, Checks checks)
    {
        // Angemeldet, auf „Mehr“.
        await using var session = await UiSession.Start<More>(services, "more", signedIn: true);
        var toggle = session.Tree().ById("account-toggle");
        var menu = session.Tree().ById("account-menu");
        checks.That("P1-K1", "Angemeldet: Konto oben mit Profil, Benutzer, Rollen und Abmelden auf den heutigen Seiten",
            toggle?.Attr("aria-expanded") == "false" && toggle.Attr("aria-controls") == "account-menu" && toggle.Attr("aria-label") == "Konto Anonymous" && menu is not null && menu.Attributes.ContainsKey("hidden")
            && Links(session, menu, _ => true).SequenceEqual([("Profil", "/profile"), ("Benutzer", "/application-users"), ("Rollen", "/application-roles")])
            && menu.All(n => n.Name == "button").Single().Text().Trim() == "Abmelden", menu?.Text() ?? "kein Konto-Menü");

        await session.Click(toggle!);
        var opened = session.Tree().ById("account-toggle")?.Attr("aria-expanded") == "true" && !session.Tree().ById("account-menu")!.Attributes.ContainsKey("hidden");
        await session.Dispatch(session.Tree().All(n => n.HasClass("ctm-account")).Single(), "onkeydown", new KeyboardEventArgs { Key = "Escape" });
        checks.That("P1-K8", "Das Konto-Menü meldet seinen Zustand über aria-expanded, schließt mit Esc und gibt den Fokus zurück",
            opened && session.Tree().ById("account-toggle")?.Attr("aria-expanded") == "false" && session.Tree().ById("account-menu")!.Attributes.ContainsKey("hidden") && session.Js.LastFocus == "account-toggle",
            $"geöffnet={opened}, Fokus={session.Js.LastFocus}");

        var page = session.PageNode<More>();
        var sections = page.All(n => n.Name == "section").Select(s => (Title: s.All(n => n.Name == "h2").Single().Text().Trim(), Items: Links(session, s, _ => true))).ToList();
        checks.That("P1-K1", "„Mehr“ ist eine eigene Seite mit Zettelverteilung, Straßen, Annahmestellen, Profil, Benutzern, Rollen und Abmelden",
            sections.Count == 2 && sections[0].Title == "Touren und Stammdaten" && sections[0].Items.SequenceEqual([("Zettelverteilung", "/distribution-tours"), ("Straßen", "/streets"), ("Annahmestellen", "/registration-points")])
            && sections[1].Title == "Konto" && sections[1].Items.SequenceEqual([("Profil und Passwort", "/profile"), ("Benutzer", "/application-users"), ("Rollen", "/application-roles")])
            && page.All(n => n.Name == "button" && n.Text().Trim() == "Abmelden").Count() == 1 && Current(session, "Hauptmenü unten") == "Mehr",
            string.Join(" | ", sections.Select(s => $"{s.Title}: {string.Join(", ", s.Items)}")));

        await session.Click(page.All(n => n.Name == "button" && n.Text().Trim() == "Abmelden").Single());
        await session.Click(session.Tree().ById("account-menu")!.All(n => n.Name == "button").Single());
        checks.That("P1-K1", "Abmelden nutzt in „Mehr“ und im Konto-Menü den vorhandenen Abmeldevorgang",
            session.Nav.Navigations.SequenceEqual([("http://localhost/Account/Logout", true), ("http://localhost/Account/Logout", true)]), string.Join(", ", session.Nav.Navigations));
        checks.That("P1-K1", "Konto und „Mehr“: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task SubPages(IServiceProvider services, Checks checks)
    {
        // Der Rahmen liest nur die Adresse; als Inhalt genügt hier die Seite „Mehr“.
        var cases = new (string Address, string? Side, string? Tab, string? Back)[]
        {
            ("", "Start", "Start", null),
            ("registration/add", "Abholungen", "Abholungen", "Alle Abholungen -> /registrations"),
            ("collection-tours", "Sammlung", "Touren", null),
            ("registration/edit", "Abholungen", "Abholungen", "Alle Abholungen -> /registrations"),
            ($"collection-tours/{Stock.NordId}/registrations", "Sammlung", "Touren", "Alle Touren -> /collection-tours"),
            ("collection-tour/add", "Sammlung", "Touren", "Alle Touren -> /collection-tours"),
            ("distribution-tours/zettel-west/streets", "Zettelverteilung", "Touren", "Alle Zetteltouren -> /distribution-tours"),
            ("distribution-tour/add", "Zettelverteilung", "Touren", "Alle Zetteltouren -> /distribution-tours"),
            ("streets", "Straßen", "Mehr", null),
            ("street/add", "Straßen", "Mehr", "Alle Straßen -> /streets"),
            ("registration-points", "Annahmestellen", "Mehr", null),
            ("registration-point/add", "Annahmestellen", "Mehr", "Alle Annahmestellen -> /registration-points"),
            ("profile", null, "Mehr", null),
            ("application-users", null, "Mehr", null),
            ("application-user/add", null, "Mehr", "Alle Benutzer -> /application-users"),
            ("application-roles", null, "Mehr", null),
            ("application-role/add", null, "Mehr", "Alle Rollen -> /application-roles"),
            ("more", null, "Mehr", null)
        };
        foreach (var (address, side, tab, back) in cases)
        {
            await using var session = await UiSession.Start<More>(services, address);
            var backLink = session.Tree().All(n => n.Name == "a" && n.HasClass("ctm-back")).Select(a => $"{a.Text().Trim()} -> {session.PathOf(a)}").SingleOrDefault();
            checks.That("P1-K1", $"Adresse „/{address}“: aktiv links {side ?? "nichts"}, unten {tab ?? "nichts"}, Rückweg {back ?? "keiner"}",
                Current(session, "Hauptmenü") == side && Current(session, "Hauptmenü unten") == tab && backLink == back && session.Errors.Count == 0,
                $"links={Current(session, "Hauptmenü")}, unten={Current(session, "Hauptmenü unten")}, Rückweg={backLink} {session.ErrorText}");
        }

        // Jede Unterseite der App, auch die heutigen Seiten zum Anlegen und Bearbeiten: Der Rückweg führt zu einer Übersicht, die es gibt.
        var routes = typeof(MainLayout).Assembly.GetTypes().SelectMany(t => t.GetCustomAttributes<RouteAttribute>()).Select(r => r.Template).ToList();
        var subPages = routes.Where(r => r.Trim('/').Split('/').Length >= 2).Order(StringComparer.Ordinal).ToList();
        var withoutBack = new List<string>();
        foreach (var route in subPages)
        {
            await using var session = await UiSession.Start<More>(services, Regex.Replace(route.TrimStart('/'), @"\{[^}]+\}", "x1"));
            var target = session.Tree().All(n => n.Name == "a" && n.HasClass("ctm-back")).Select(a => session.PathOf(a)).SingleOrDefault();
            if (target is null || !routes.Contains(target) || target.Trim('/').Contains('/') || session.Errors.Count > 0) withoutBack.Add($"{route} -> {target ?? "kein Rückweg"}");
        }
        checks.That("P1-K1", $"Alle {subPages.Count} Unterseiten der App zeigen im Rahmen den Rückweg zu ihrer Übersicht", withoutBack.Count == 0 && subPages.Count >= 14, string.Join(" | ", withoutBack));
    }

    public static async Task Accessibility(IServiceProvider services, Checks checks)
    {
        var used = new HashSet<string>();
        var unstyled = new List<string>();
        var tabIndexes = new List<string>();
        var textButtons = new List<string>();
        foreach (var open in new Func<Task<UiSession>>[]
                 {
                     () => UiSession.Start<AddRegistration>(services, "registration/add", signedIn: true),
                     () => UiSession.Start<Registrations>(services, "registrations", signedIn: true),
                     () => UiSession.Start<More>(services, "more", signedIn: true)
                 })
        {
            await using var session = await open();
            // Die Textschaltflächen erscheinen erst mit einer Fehlerliste und über einer gefilterten Liste mit Treffern.
            if (session.PageShown<AddRegistration>()) await session.Save(Pilot.Trigger.SaveButton);
            if (session.PageShown<Registrations>())
            {
                await session.Type("q", "Ahornweg");
                await session.Submit("ctm-searchbar");
            }
            CollectControls(session, used, unstyled, tabIndexes, textButtons);
        }

        checks.That("P1-K8", "Jede Schaltfläche des Rahmens und der neuen Seiten nutzt eine Klasse mit Mindesthöhe (Konto-Einträge über die Regel des Konto-Menüs)", unstyled.Count == 0 && used.Count >= 7, string.Join(" | ", unstyled));
        var small = Rules.ButtonClassesBelow44(used);
        checks.That("P1-K8", $"Alle {used.Count} verwendeten Schaltflächen-Klassen (z. B. „ctm-btn danger small“) sind mindestens 44 Pixel hoch", small.Count == 0 && used.Contains("ctm-btn danger small"), string.Join(" | ", small));
        checks.That("P1-K8", "Auch die Textschaltflächen der Fehlerliste und „Suche zurücksetzen“ über den Treffern sind mindestens 44 Pixel hoch",
            used.Contains("ctm-link-btn") && Rules.ButtonClassesBelow44(["ctm-link-btn"]).Count == 0 && textButtons.Contains("Suche zurücksetzen") && textButtons.Any(t => t.StartsWith("Straße: ")),
            $"{string.Join(" | ", Rules.ButtonClassesBelow44(["ctm-link-btn"]))} [{string.Join(" | ", textButtons)}]");
        checks.That("P1-K8", "Kein positives tabindex im Rahmen und auf den neuen Seiten", tabIndexes.Count == 0, string.Join(", ", tabIndexes));
    }

    /// <summary>
    /// Sammelt aus Rahmen und Seite: die Klassen aller Schaltflächen und Links in Knopfform, Schaltflächen ohne solche
    /// Klasse, positive tabindex-Werte und die Texte der Textschaltflächen.
    /// </summary>
    public static void CollectControls(UiSession session, HashSet<string> used, List<string> unstyled, List<string> tabIndexes, List<string> textButtons)
    {
        var frame = session.Tree().All(n => n.HasClass("ctm-shell")).Single();
        textButtons.AddRange(frame.All(n => n.Name == "button" && n.HasClass("ctm-link-btn")).Select(n => n.Text().Trim()));
        tabIndexes.AddRange(Markup.PositiveTabIndexes(frame));
        foreach (var control in frame.All(n => n.Name is "button" or "a"))
        {
            var classes = (control.Attr("class") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray();
            if (classes.Contains("ctm-btn") || classes.Contains("ctm-link-btn")) used.Add(string.Join(" ", classes));
            else if (control.Name == "button" && !frame.All(n => n.HasClass("ctm-menu")).Any(m => m.All(n => n == control).Any()))
                unstyled.Add($"<button class=\"{control.Attr("class")}\">{control.Text().Trim()}</button>");
        }
    }

    /// <summary>Zugriffsschutz und Themenwechsel: per Reflexion und Quelltext, weil der Test Router und App.razor nicht rendert.</summary>
    public static void ProtectedRoutesAndSources(Checks checks)
    {
        var pages = typeof(MainLayout).Assembly.GetTypes()
            .Select(t => (Type: t, Routes: t.GetCustomAttributes<RouteAttribute>().Select(r => r.Template).ToList()))
            .Where(p => p.Routes.Count > 0).ToList();
        var open = pages.Where(p => !p.Type.GetCustomAttributes<AuthorizeAttribute>().Any()).SelectMany(p => p.Routes).Order(StringComparer.Ordinal).ToList();
        checks.That("P1-K1", "Jede Seite mit Route außer QR-Einstieg, Anmeldung, Registrierung, „Passwort vergessen“ und /unauthorized trägt das Authorize-Attribut, auch „Mehr“",
            open.SequenceEqual(AccountExamples.OpenAddresses) && typeof(More).GetCustomAttributes<AuthorizeAttribute>().Any(), string.Join(", ", open));
        var routes = pages.SelectMany(p => p.Routes).ToHashSet();
        var targets = new[] { "/", "/registrations", "/registration/add", "/collection-tours", "/collection-tours/{collectionTourId}/registrations", "/distribution-tours", "/streets", "/registration-points", "/profile", "/application-users", "/application-roles", "/more" };
        checks.That("P1-K1", "Alle Ziele der Menüs sind bestehende Routen der App", targets.All(routes.Contains), string.Join(", ", targets.Where(t => !routes.Contains(t))));

        var components = Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "Components");
        var app = File.ReadAllText(Path.Combine(components, "App.razor"));
        var layout = File.ReadAllText(Path.Combine(components, "Layout", "MainLayout.razor"));
        var program = File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "Program.cs"));
        checks.That("P1-K1", "Routes.razor verwendet weiter AuthorizeRouteView", File.ReadAllText(Path.Combine(components, "Routes.razor")).Contains("<AuthorizeRouteView"), "AuthorizeRouteView fehlt");
        checks.That("P1-K1", "App.razor nutzt das helle Grundthema, liest das Themen-Cookie nicht mehr und bindet den Fokushelfer ein",
            app.Contains("Theme=\"standard\"") && !app.Contains("Cookie") && !app.Contains("ThemeService") && !app.Contains("dark") && app.Contains("js/registration-form.js"), "App.razor weicht ab");
        checks.That("P1-K1", "Der Rahmen bindet weder den Themen-Cookie-Dienst noch den Schalter für die dunkle Darstellung ein",
            !layout.Contains("CookieThemeService") && !layout.Contains("RadzenAppearanceToggle") && !program.Contains("CookieThemeService"), "MainLayout.razor oder Program.cs weicht ab");
        checks.That("P1-K2", "Der Sitzungsdienst für Statusausgabe und Sitzungsliste ist in Program.cs registriert; der Fokushelfer liegt unter wwwroot/js",
            program.Contains("AddScoped<WorkspaceSession>()") && File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "wwwroot", "js", "registration-form.js")).Contains("ctmForm"), "Registrierung oder Skript fehlt");
    }
}

/// <summary>
/// Die echte App im selben Prozess (Paket P6): ihr eigener Programmstart mit Kestrel an der Loopback-Adresse, der
/// SQLite-Datei des Abschnitts und dem Test-Postfach. Damit laufen die Identity-Endpunkte mit ihren Schutzattributen,
/// der Anmeldeweg und der Identity-Speicher so, wie die App sie zusammensetzt.
/// </summary>
sealed class AppBackend : IAsyncDisposable
{
    // Erwartete Ablehnungen sollen das Protokoll nicht füllen. Zur Fehlersuche hier „Warning“ eintragen.
    private const string LogLevel = "Critical";

    private static bool _outputFiltered;

    private readonly IHost _host;
    private readonly Task _running;

    private AppBackend(IHost host, Task running, Uri url)
    {
        _host = host;
        _running = running;
        Url = url;
    }

    public Uri Url { get; }

    /// <summary>Dienste der App, zum Beispiel der Identity-Speicher für den Testbestand und für Blicke in den Bestand.</summary>
    public IServiceProvider Services => _host.Services;

    /// <summary>Anmelde-Cookie, mit dem die Sitzungen der Oberfläche die Endpunkte der App aufrufen.</summary>
    public string? UiCookie { get; private set; }

    /// <summary>Das Konto, dem dieses Cookie gehört.</summary>
    public string? UiUser { get; private set; }

    /// <summary>Die Logzeilen des Übergangs zu Rollenrechten, unabhängig von der Protokollstufe der App.</summary>
    public List<string> Log { get; private init; } = [];

    public static async Task<AppBackend> Start(string workDir, string connectionString, TestMailbox mailbox, IEnumerable<string>? settings = null)
    {
        if (!_outputFiltered)
        {
            _outputFiltered = true;
            Console.SetOut(new WithoutConnectionLines(Console.Out));
        }

        var appAssembly = typeof(MainLayout).Assembly;
        var args = new List<string>
        {
            // Der Prozess gehört dem Test; die App findet ihre Controller über ihren eigenen Namen.
            $"--applicationName={appAssembly.GetName().Name}", "--environment=Production", $"--contentRoot={workDir}", "--urls=http://127.0.0.1:0",
            "--DatabaseProvider=Sqlite", $"--ConnectionStrings:Application={connectionString}", $"--Logging:LogLevel:Default={LogLevel}",
            // Nur der Log-Sammler des Laufs bekommt die Meldungen des Übergangs; die Konsole bleibt bei „Critical“.
            $"--Logging:{typeof(LogCollector).FullName}:LogLevel:{typeof(RightsTransition).FullName}=Information"
        };
        args.AddRange(mailbox.AppSettings().Select(setting => $"--{setting.Key}={setting.Value}"));
        // Einträge der Konfiguration wie im Container, etwa Rechte:Verwaltungskonto.
        args.AddRange((settings ?? []).Select(setting => $"--{setting}"));
        var log = new List<string>();

        var entry = appAssembly.EntryPoint ?? throw new InvalidOperationException("Die App hat keinen Programmstart.");
        var main = entry.DeclaringType?.GetMethod("<Main>$", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) ?? entry;

        using var capture = new HostCapture(log);
        var running = Task.Run(async () =>
        {
            if (main.Invoke(null, [args.ToArray()]) is Task task) await task;
        });
        if (await Task.WhenAny(capture.Built.Task, running, Task.Delay(TimeSpan.FromSeconds(120))) != capture.Built.Task)
        {
            if (running.IsFaulted) await running;
            throw new TimeoutException("Die App ist nicht gestartet.");
        }

        var host = await capture.Built.Task;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted.Register(() => started.TrySetResult());
        if (await Task.WhenAny(started.Task, running, Task.Delay(TimeSpan.FromSeconds(120))) != started.Task)
        {
            if (running.IsFaulted) await running;
            throw new TimeoutException("Die App nimmt keine Anfragen an.");
        }

        var address = host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        return new AppBackend(host, running, new Uri(address.EndsWith('/') ? address : address + "/")) { Log = log };
    }

    /// <summary>Ein Client ohne Cookie-Speicher und ohne automatische Weiterleitung: Jede Antwort der App ist sichtbar.</summary>
    public HttpClient Client(string? cookie = null)
    {
        var client = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false, UseProxy = false }) { BaseAddress = Url };
        if (cookie is not null) client.DefaultRequestHeaders.Add("Cookie", cookie);
        return client;
    }

    /// <summary>Der bestehende Anmeldeweg der App: das Formular der Anmeldeseite an Account/Login.</summary>
    public async Task<(bool Ok, string? Cookie, string Target)> SignIn(string userName, string entry)
    {
        using var client = Client();
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["userName"] = userName, ["password"] = entry, ["redirectUrl"] = "/" });
        using var response = await client.PostAsync("Account/Login", form);
        var target = LocationOf(response);
        var cookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.Select(value => value.Split(';')[0]).FirstOrDefault(value => value.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal) && !value.EndsWith('='))
            : null;
        return (response.StatusCode == HttpStatusCode.Redirect && cookie is not null && target == "/", cookie, target);
    }

    /// <summary>Das Ziel einer Weiterleitung, so wie die App es sendet.</summary>
    public static string LocationOf(HttpResponseMessage response) => response.Headers.TryGetValues("Location", out var values) ? values.FirstOrDefault() ?? string.Empty : string.Empty;

    /// <summary>Die Sitzungen der Oberfläche tragen danach dieses schon ausgestellte Cookie, etwa das bisherige Cookie eines Kontos.</summary>
    public void UseUiCookie(string userName, string cookie)
    {
        UiCookie = cookie;
        UiUser = userName;
    }

    /// <summary>Meldet das Konto an, in der Regel die Orga; die Sitzungen der Oberfläche tragen danach sein Cookie.</summary>
    public async Task SignInUi(string userName, string entry)
    {
        var (ok, cookie, target) = await SignIn(userName, entry);
        if (!ok) throw new InvalidOperationException($"Die Anmeldung für die Oberfläche ist gescheitert: {target}");
        UiCookie = cookie;
        UiUser = userName;
    }

    public async ValueTask DisposeAsync()
    {
        // Wie ein Beenden von außen: Der Programmstart der App fährt den Host herunter und kehrt zurück.
        _host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();
        await _running;
    }

    /// <summary>
    /// Die App nennt bei jedem neuen Datenkontext Kontext und Anbieter auf der Konsole (Issue #50). Diese Zeilen bleiben
    /// aus dem Protokoll des Laufs; alles andere geht unverändert durch.
    /// </summary>
    private sealed class WithoutConnectionLines(TextWriter inner) : TextWriter
    {
        public override Encoding Encoding => inner.Encoding;

        public override void WriteLine(string? value)
        {
            if (value is null || !(value.StartsWith("[ApplicationDbContext] ", StringComparison.Ordinal) || value.StartsWith("[IdentityDbContext] ", StringComparison.Ordinal))) inner.WriteLine(value);
        }

        public override void Write(char value) => inner.Write(value);

        public override void Write(string? value) => inner.Write(value);

        public override void Flush() => inner.Flush();
    }

    /// <summary>Nimmt den Host entgegen, den der Programmstart der App baut (das Ereignis „HostBuilt“ der Hosting-Bibliothek).</summary>
    private sealed class HostCapture : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private readonly List<IDisposable> _subscriptions = [];
        private readonly List<string> _log;

        public HostCapture(List<string> log)
        {
            _log = log;
            var all = DiagnosticListener.AllListeners.Subscribe(this);
            lock (_subscriptions) _subscriptions.Add(all);
        }

        public TaskCompletionSource<IHost> Built { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name != "Microsoft.Extensions.Hosting") return;
            var subscription = listener.Subscribe(this);
            lock (_subscriptions) _subscriptions.Add(subscription);
        }

        public void OnNext(KeyValuePair<string, object?> hostEvent)
        {
            if (hostEvent.Key == "HostBuilt" && hostEvent.Value is IHost host)
            {
                // Noch vor dem Start der App: Der Log-Sammler hört ab dem Übergang mit.
                host.Services.GetRequiredService<ILoggerFactory>().AddProvider(new LogCollector(_log));
                Built.TrySetResult(host);
            }
        }

        public void OnCompleted() { }

        public void OnError(Exception error) { }

        public void Dispose()
        {
            lock (_subscriptions)
            {
                foreach (var subscription in _subscriptions) subscription.Dispose();
                _subscriptions.Clear();
            }
        }
    }
}

/// <summary>
/// Die Konten des Testbestands der Spezifikation: orga (Rolle Orga), annahme (Rolle Annahme), team-nord und team-sued
/// ohne Rolle. Dazu kommt das Konto „SuperUser“, das die App beim Start selbst anlegt.
/// </summary>
static class Accounts
{
    public const string Orga = "orga@beispiel.de";
    public const string Annahme = "annahme@beispiel.de";
    public const string TeamNord = "team-nord@beispiel.de";
    public const string TeamSued = "team-sued@beispiel.de";
    public const string SuperUser = "SuperUser";

    private static readonly Dictionary<string, string> Entries = [];

    /// <summary>Synthetische Zugangsdaten, je Aufruf neu erzeugt; sie erfüllen die Passwortregel der App.</summary>
    public static string NewEntry() => $"Ctm-{Guid.NewGuid():N}-7!";

    /// <summary>Synthetische Zugangsdaten für ein Konto, das ein Fall über das Formular anlegt; spätere Fälle melden es damit an.</summary>
    public static string NewEntryFor(string email) => Entries[email] = NewEntry();

    /// <summary>Die Zugangsdaten, mit denen das Konto in den Testbestand kam.</summary>
    public static string EntryOf(string email) => Entries[email];

    /// <summary>Legt Rollen und Konten über den Identity-Speicher der App an und meldet die Orga für die Oberfläche an.</summary>
    public static async Task Seed(AppBackend app, bool withRoles = true)
    {
        await Identity(app, async (users, roles) =>
        {
            if (withRoles)
            {
                foreach (var name in new[] { "Orga", "Annahme" }) Require(await roles.CreateAsync(new ApplicationRole { Name = name }));
            }

            foreach (var (email, role) in new (string, string?)[] { (Orga, "Orga"), (Annahme, "Annahme"), (TeamNord, null), (TeamSued, null) })
            {
                Entries[email] = NewEntry();
                var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
                Require(await users.CreateAsync(user, Entries[email]));
                if (withRoles && role is not null) Require(await users.AddToRoleAsync(user, role));
            }

            return 0;
        });
        await app.SignInUi(Orga, EntryOf(Orga));
    }

    private static void Require(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException($"Testbestand: {string.Join(", ", result.Errors.Select(e => e.Code))}");
    }

    /// <summary>Ein eigener Dienstbereich der App und damit ein frischer Datenkontext des Identity-Speichers.</summary>
    public static async Task<T> Identity<T>(AppBackend app, Func<UserManager<ApplicationUser>, RoleManager<ApplicationRole>, Task<T>> work)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(), scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>());
    }

    public static Task<ApplicationUser?> Find(AppBackend app, string userName) => Identity(app, (users, _) => users.FindByNameAsync(userName));

    public static Task<int> Count(AppBackend app) => Identity(app, (users, _) => users.Users.CountAsync());

    public static Task<List<string>> RolesOf(AppBackend app, string userName) => Identity(app, async (users, _) =>
        await users.FindByNameAsync(userName) is { } user ? (await users.GetRolesAsync(user)).Order(StringComparer.Ordinal).ToList() : ["(kein Konto)"]);

    public static Task<List<string>> RoleNames(AppBackend app) => Identity(app, async (_, roles) => (await roles.Roles.Select(r => r.Name!).ToListAsync()).Order(StringComparer.Ordinal).ToList());

    public static async Task<bool> CanSignIn(AppBackend app, string userName, string entry) => (await app.SignIn(userName, entry)).Ok;
}

/// <summary>Benutzer: Beispiele E1 bis E3 und P6-K1.</summary>
static class Users
{
    public record Row(string Email, string Roles, Node Node);

    public static List<Row> Rows(UiSession session) =>
        session.Tree().All(n => n.Name == "tbody").SelectMany(body => body.All(n => n.Name == "tr")).Select(tr => new Row(
            tr.All(n => n.HasClass("ctm-row-title")).Single().Text().Trim(),
            Regex.Replace(tr.All(n => n.Name == "td" && n.Attr("data-label") == "Rollen").Single().Text(), @"\s+", " ").Trim(), tr)).ToList();

    public static async Task<UiSession> OpenList(IServiceProvider services) => await (await UiSession.Start<ApplicationUsers>(services, "application-users", signedIn: true)).Loaded();

    /// <summary>Eine neu geöffnete Benutzerliste: Was sie zeigt, kommt aus dem Bestand und nicht aus einem Formular.</summary>
    public static async Task<List<(string Email, string Roles)>> FreshRows(IServiceProvider services)
    {
        await using var session = await OpenList(services);
        return Rows(session).Select(row => (row.Email, row.Roles)).ToList();
    }

    public static async Task<UiSession> OpenAdd(IServiceProvider services)
    {
        var session = await OpenList(services);
        await session.FollowLoaded<AddApplicationUser>(session.Tree().All(n => n.Name == "a" && n.Text().Trim() == "Neuer Benutzer").Single());
        return session;
    }

    /// <summary>Öffnet ein Konto über „Bearbeiten“ in seiner Zeile; die Id kommt aus der Adresse des Links.</summary>
    public static async Task<UiSession> OpenEdit(IServiceProvider services, string email)
    {
        var session = await OpenList(services);
        var link = Rows(session).Single(row => row.Email == email).Node.All(n => n.Name == "a" && n.Text().Trim() == "Bearbeiten").Single();
        var id = Regex.Match(session.PathOf(link)!, "^/application-user/([^/]+)/edit$").Groups[1].Value;
        await session.FollowLoaded<EditApplicationUser>(link, new() { ["Id"] = Uri.UnescapeDataString(id) });
        return session;
    }

    public static bool WentToList(UiSession session) => session.Nav.Navigations.SequenceEqual([("http://localhost/application-users", false)]);

    private static string Shown(UiSession session) => $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}] ({session.StatusKindShown()}), Navigationen: [{string.Join(", ", session.Nav.Navigations)}] {session.ErrorText}";

    private static bool FrameStatus(UiSession session, string text, string kind = "ok") =>
        session.StatusLines().SequenceEqual([text]) && session.StatusKindShown() == kind && session.Tree().ById("status")?.Attr("role") == "status" && session.Tree().Component is MainLayout;

    public static async Task P6_E1_CreateUserWithRole(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Gegeben: die Rollen „Orga“ und „Annahme“.
        var given = await RoleList.FreshRows(services);
        checks.That("P6-E1", "Gegeben: Die Rollenliste zeigt die Rollen „Orga“ und „Annahme“", given.Select(r => r.Name).Order().SequenceEqual(["Annahme", "Orga"]), string.Join(", ", given));

        var entry = Accounts.NewEntryFor("team-west@beispiel.de");
        await using var session = await OpenAdd(services);
        checks.That("P6-K1", "E1: „Neuer Benutzer“ in der Benutzerliste führt auf die eigene Formularseite", session.Nav.Uri == "http://localhost/application-user/add" && session.PageShown<AddApplicationUser>()
            && session.Tree().ById("page-title")?.Text().Trim() == "Neuer Benutzer", session.Nav.Uri);
        await session.Type("Email", "team-west@beispiel.de");
        await session.Tick("Orga", true);
        await session.Type("Password", entry);
        await session.Type("ConfirmPassword", entry);
        await session.Save(Pilot.Trigger.SaveButton);

        checks.That("P6-K1", "E1: Nach „Speichern“ wechselt das Formular zur Benutzerliste; in der Adresse steht keine Kennung", WentToList(session), Shown(session));
        await session.ShowLoaded<ApplicationUsers>();
        checks.That("P6-E1", "Die Statusausgabe zeigt „Benutzer gespeichert: team-west@beispiel.de (Orga).“, mit Statusrolle im gemeinsamen Rahmen auf der Benutzerliste",
            FrameStatus(session, "Benutzer gespeichert: team-west@beispiel.de (Orga).") && session.PageShown<ApplicationUsers>(), Shown(session));
        checks.That("P6-K4", "E1: Die Benutzerliste mit der Meldung beginnt für die Tastatur an ihrer Überschrift", session.Js.LastFocus == "page-title", session.Js.LastFocus);

        var rows = await FreshRows(services);
        checks.That("P6-E1", "Die neu geöffnete Benutzerliste zeigt team-west@beispiel.de genau einmal, mit der Rolle „Orga“",
            rows.Count(r => r.Email == "team-west@beispiel.de") == 1 && rows.Single(r => r.Email == "team-west@beispiel.de").Roles == "Orga", string.Join(" | ", rows));
        var stored = await Accounts.Find(app, "team-west@beispiel.de");
        checks.That("P6-K1", "E1: Das Konto ist mit E-Mail als Anmeldename gespeichert, bestätigt, und die Anmeldung mit dem eingegebenen Passwort gelingt",
            stored is { Email: "team-west@beispiel.de", UserName: "team-west@beispiel.de", EmailConfirmed: true } && await Accounts.CanSignIn(app, "team-west@beispiel.de", entry)
            && (await Accounts.RolesOf(app, "team-west@beispiel.de")).SequenceEqual(["Orga"]), stored is null ? "kein Konto" : $"{stored.UserName} bestätigt={stored.EmailConfirmed}");
        checks.That("P6-E1", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P6_E2_EditRoles(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Gegeben: der Benutzer annahme@beispiel.de mit der Rolle „Annahme“.
        var given = await FreshRows(services);
        checks.That("P6-E2", "Gegeben: Die Benutzerliste zeigt annahme@beispiel.de mit der Rolle „Annahme“", given.Contains((Accounts.Annahme, "Annahme")), string.Join(" | ", given));

        await using var session = await OpenEdit(services, Accounts.Annahme);
        checks.That("P6-E2", "„Bearbeiten“ öffnet das Konto auf der eigenen Formularseite; der Haken steht bei „Annahme“",
            session.PageShown<EditApplicationUser>() && Regex.IsMatch(session.Nav.Uri, "^http://localhost/application-user/[^/@]+/edit$") && session.Tree().ById("page-title")?.Text().Trim() == Accounts.Annahme
            && session.Value("Email") == Accounts.Annahme && session.Ticked().SequenceEqual(["Annahme"]), $"{session.Nav.Uri} [{string.Join(", ", session.Ticked())}]");
        await session.Tick("Annahme", false);
        await session.Tick("Orga", true);
        await session.Save(Pilot.Trigger.SaveButton);

        checks.That("P6-K1", "E2: Nach „Speichern“ wechselt das Formular zur Benutzerliste; in der Adresse steht keine Kennung", WentToList(session), Shown(session));
        await session.ShowLoaded<ApplicationUsers>();
        checks.That("P6-E2", "Die Statusausgabe zeigt „Benutzer gespeichert: annahme@beispiel.de (Orga).“", FrameStatus(session, "Benutzer gespeichert: annahme@beispiel.de (Orga)."), Shown(session));
        var rows = await FreshRows(services);
        checks.That("P6-E2", "Die neu geöffnete Benutzerliste zeigt bei annahme@beispiel.de nur „Orga“", rows.Count(r => r.Email == Accounts.Annahme) == 1 && rows.Contains((Accounts.Annahme, "Orga")), string.Join(" | ", rows));
        var roles = await RoleList.FreshRows(services);
        checks.That("P6-E2", "Die neu geöffnete Rollenliste zählt bei „Annahme“ 0 Benutzer", roles.Contains(("Annahme", "0")), string.Join(" | ", roles));
        checks.That("P6-K1", "E2: Die Rollen sind so gespeichert, und das leere Passwortfeld hat das Passwort gelassen, wie es war",
            (await Accounts.RolesOf(app, Accounts.Annahme)).SequenceEqual(["Orga"]) && await Accounts.CanSignIn(app, Accounts.Annahme, Accounts.EntryOf(Accounts.Annahme)),
            string.Join(", ", await Accounts.RolesOf(app, Accounts.Annahme)));
        checks.That("P6-E2", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task P6_E3_DeleteUser(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Gegeben: der Benutzer team-sued@beispiel.de. Er kann sich vor dem Löschen anmelden.
        var entry = Accounts.EntryOf(Accounts.TeamSued);
        checks.That("P6-E3", "Gegeben: Die Benutzerliste zeigt team-sued@beispiel.de, und die Anmeldung damit gelingt",
            (await FreshRows(services)).Any(r => r.Email == Accounts.TeamSued) && await Accounts.CanSignIn(app, Accounts.TeamSued, entry), "Konto fehlt oder Anmeldung gescheitert");

        await using var session = await OpenEdit(services, Accounts.TeamSued);
        var delete = session.Tree().ById("delete-user")!;
        checks.That("P6-K1", "E3: „Löschen“ steht im Bearbeitungsformular neben „Abbrechen“, ist mit Tab erreichbar und trägt den Namen des Kontos",
            delete.Name == "button" && delete.Text().Trim() == "Löschen" && delete.Attr("aria-label") == "team-sued@beispiel.de löschen" && delete.Attr("tabindex") is null && !delete.Attributes.ContainsKey("disabled")
            && session.Tree().All(n => n.HasClass("ctm-form-actions")).Single().All(n => n.Name == "a" && n.Text().Trim() == "Abbrechen").Count() == 1, delete.Attr("aria-label"));

        await session.AskDelete(delete);
        var question = session.Question()!;
        checks.That("P6-E3", "Die Rückfrage nennt team-sued@beispiel.de",
            session.OpenedDialogs.SequenceEqual(["Benutzer löschen?"])
            && question.ById("confirm-text")?.Text() == "Das Konto „team-sued@beispiel.de“ wird gelöscht. Es kann sich danach nicht mehr anmelden. Das lässt sich nicht rückgängig machen."
            && question.ById("confirm-ok")?.Text().Trim() == "Benutzer löschen" && question.ById("confirm-cancel")?.Text().Trim() == "Abbrechen",
            $"{string.Join(", ", session.OpenedDialogs)}: {question.ById("confirm-text")?.Text()}");
        checks.That("P6-E3", "Vor dem Bestätigen ist das Konto noch da", await Accounts.Find(app, Accounts.TeamSued) is not null, "Konto fehlt schon");

        await session.Answer("confirm-ok", () => session.Nav.Navigations.Count > 0);
        await session.ShowLoaded<ApplicationUsers>();
        checks.That("P6-K1", "E3: Nach dem Löschen steht die Benutzerliste da, die Statusausgabe meldet „Benutzer gelöscht: team-sued@beispiel.de.“, und der Fokus steht auf der Überschrift",
            WentToList(session) && FrameStatus(session, "Benutzer gelöscht: team-sued@beispiel.de.") && session.Js.LastFocus == "page-title", Shown(session));
        var rows = await FreshRows(services);
        checks.That("P6-E3", "Danach fehlt das Konto in der neu geöffneten Benutzerliste", rows.Count == 5 && rows.All(r => r.Email != Accounts.TeamSued) && await Accounts.Find(app, Accounts.TeamSued) is null, string.Join(" | ", rows));
        var signIn = await app.SignIn(Accounts.TeamSued, entry);
        checks.That("P6-E3", "Eine Anmeldung mit team-sued@beispiel.de und dem gespeicherten Passwort scheitert über den Anmeldeweg der App",
            !signIn.Ok && signIn.Cookie is null && signIn.Target.StartsWith("/Login?error=", StringComparison.Ordinal), signIn.Target);
        checks.That("P6-E3", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Aufbau von Liste und Formular nach dem Entwurf.</summary>
    public static async Task ListAndForm(IServiceProvider services, AppBackend app, Checks checks)
    {
        await using (var list = await OpenList(services))
        {
            var page = list.PageNode<ApplicationUsers>();
            var add = page.All(n => n.Name == "a" && n.Text().Trim() == "Neuer Benutzer").Single();
            checks.That("P6-K1", "Benutzerliste: Überschrift „Benutzer“ mit „Konten, die sich am Christbaum Manager anmelden können.“ und „Neuer Benutzer“",
                page.All(n => n.Name == "h1").Single().Text().Trim() == "Benutzer" && page.All(n => n.HasClass("ctm-lead")).Single().Text().Trim() == "Konten, die sich am Christbaum Manager anmelden können."
                && list.PathOf(add) == "/application-user/add" && add.HasClass("ctm-btn"), page.All(n => n.HasClass("ctm-page-head")).Single().Text());
            var rows = Rows(list);
            checks.That("P6-K1", "Benutzerliste: alle Konten nach E-Mail A–Z, je Konto seine Rollen oder „keine“",
                rows.Select(r => (r.Email, r.Roles)).SequenceEqual([(Accounts.Annahme, "Orga"), (Accounts.Orga, "Orga"), (Accounts.SuperUser, "keine"), (Accounts.TeamNord, "keine"), ("team-west@beispiel.de", "Orga")]),
                string.Join(" | ", rows.Select(r => $"{r.Email}: {r.Roles}")));
            var edits = rows.Select(r => r.Node.All(n => n.Name is "a" or "button").ToList()).ToList();
            checks.That("P6-K1", "Benutzerliste: je Zeile genau die sichtbare Aktion „Bearbeiten“ als Link zur Formularseite, mit eindeutigem Namen je Konto; in der Adresse steht die Id, nie die E-Mail",
                edits.All(e => e.Count == 1 && e[0].Name == "a" && e[0].Text().Trim() == "Bearbeiten" && Regex.IsMatch(list.PathOf(e[0])!, "^/application-user/[^/@]+/edit$"))
                && rows.Select((r, i) => edits[i][0].Attr("aria-label") == $"{r.Email} bearbeiten").All(ok => ok) && edits.Select(e => e[0].Attr("href")).Distinct().Count() == rows.Count,
                string.Join(" | ", edits.SelectMany(e => e).Select(e => $"{e.Attr("aria-label")} -> {e.Attr("href")}")));
        }

        await using var form = await OpenEdit(services, Accounts.Orga);
        var edit = form.PageNode<EditApplicationUser>();
        var legends = edit.All(n => n.Name == "legend").Select(n => n.Text().Trim()).ToList();
        // Seit Issue #36 steht zwischen „Rollen“ und dem Passwort die Gruppe „Sammeltouren“ (Spezifikation 32).
        checks.That("P6-K1", "Benutzer bearbeiten: Gruppen „Konto“, „Rollen“, „Sammeltouren“ und „Neues Passwort setzen (freiwillig)“ mit „E-Mail“, „Passwort“ und „Passwort wiederholen“",
            legends.SequenceEqual(["Konto", "Rollen", "Sammeltouren", "Neues Passwort setzen (freiwillig)"]) && form.LabelOf("f-Email") == "E-Mail" && form.LabelOf("f-Password") == "Passwort"
            && form.LabelOf("f-ConfirmPassword") == "Passwort wiederholen" && form.Field("Password").Attr("aria-required") is null, string.Join(", ", legends));
        checks.That("P6-K1", "Benutzer bearbeiten: Die Rollen stehen als Checkboxen nach Namen A–Z, angehakt sind die Rollen des Kontos",
            form.RoleChoices().SequenceEqual(["Annahme", "Orga"]) && form.Ticked().SequenceEqual(["Orga"]), $"[{string.Join(", ", form.RoleChoices())}] angehakt [{string.Join(", ", form.Ticked())}]");
        checks.That("P6-K1", "Benutzerformular: Der Browser trägt keine eigenen Zugangsdaten ein (autocomplete „off“ an der E-Mail, „new-password“ an beiden Passwortfeldern), und das Formular sendet nie per GET",
            form.Field("Email").Attr("autocomplete") == "off" && form.Field("Email").Attr("type") == "email" && form.Field("Password").Attr("autocomplete") == "new-password" && form.Field("Password").Attr("type") == "password"
            && form.Field("ConfirmPassword").Attr("autocomplete") == "new-password" && form.Field("ConfirmPassword").Attr("type") == "password" && edit.All(n => n.Name == "form").Single().Attr("method") == "post",
            $"{form.Field("Email").Attr("autocomplete")}, {form.Field("Password").Attr("autocomplete")}, {form.Field("ConfirmPassword").Attr("autocomplete")}");
        checks.That("P6-K1", "Benutzerformular: Unter dem Passwortfeld steht die geltende Regel als Hinweis und ist mit dem Feld verknüpft",
            form.Tree().ById("f-Password-hint")?.Text().Trim() == "Mindestens 6 Zeichen, mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen."
            && (form.Field("Password").Attr("aria-describedby") ?? "").Split(' ').Contains("f-Password-hint"), form.Tree().ById("f-Password-hint")?.Text());
        var options = await Accounts.Identity(app, (users, _) => Task.FromResult(users.Options.Password));
        checks.That("P6-K1", "Der Hinweis nennt die Passwortregel, die der Identity-Speicher der App anwendet",
            options is { RequiredLength: 6, RequireDigit: true, RequireLowercase: true, RequireUppercase: true, RequireNonAlphanumeric: true }, $"Länge={options.RequiredLength}");
        checks.That("P6-K1", "Liste und Formular: Keine Renderfehler", form.Errors.Count == 0, form.ErrorText);
    }

    /// <summary>Jede Meldung des Benutzerformulars einmal: am Feld, in der Fehlerliste, mit Fokus; nichts wird gespeichert.</summary>
    public static async Task FormMessages(IServiceProvider services, AppBackend app, Checks checks)
    {
        var before = await Accounts.Count(app);
        var entry = Accounts.NewEntry();
        await using var session = await OpenAdd(services);

        async Task<bool> Rejected(string field, string message, string focus)
        {
            var input = session.Field(field);
            var summary = session.Tree().ById("err-summary");
            return session.ErrorAt(field) == message && input.Attr("aria-invalid") == "true" && (input.Attr("aria-describedby") ?? "").Split(' ').Contains($"f-{field}-err")
                && summary?.Attr("role") == "alert" && summary.Text().Contains($"{session.LabelOf($"f-{field}")}: {message}") && session.Js.LastFocus == focus
                && session.Nav.Navigations.Count == 0 && session.StatusLines().Count == 0 && session.PageShown<AddApplicationUser>() && await Accounts.Count(app) == before;
        }
        string Seen() => $"[{string.Join(" | ", session.VisibleErrors())}] Fokus={session.Js.LastFocus} E-Mail='{session.Value("Email")}' Haken=[{string.Join(", ", session.Ticked())}] Konten={before} {session.ErrorText}";

        // Ohne E-Mail und ohne Passwort, mit einem Rollenhaken.
        await session.Tick("Annahme", true);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P6-K1", "Neuer Benutzer ohne E-Mail: „Bitte E-Mail angeben.“ am Feld, Fehlerliste als Alarm, Fokus im Feld, der Rollenhaken bleibt, nichts gespeichert",
            await Rejected("Email", "Bitte E-Mail angeben.", "f-Email") && session.Ticked().SequenceEqual(["Annahme"]) && session.Tree().ById("err-summary")!.Text().Contains("Bitte 2 Angaben ergänzen."), Seen());
        checks.That("P6-K1", "Neuer Benutzer ohne Passwort: „Bitte Passwort angeben.“ am Feld „Passwort“",
            session.ErrorAt("Password") == "Bitte Passwort angeben." && session.Field("Password").Attr("aria-invalid") == "true" && session.Field("Password").Attr("aria-required") == "true"
            && session.Tree().ById("err-summary")!.Text().Contains("Passwort: Bitte Passwort angeben.") && session.VisibleErrors().Count == 2, Seen());

        await session.Type("Email", "team-ost");
        await session.Type("Password", entry);
        await session.Type("ConfirmPassword", entry);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P6-K1", "E-Mail ohne @: „Bitte eine gültige E-Mail angeben.“ am Feld, E-Mail und Rollenhaken bleiben, nichts gespeichert",
            await Rejected("Email", "Bitte eine gültige E-Mail angeben.", "f-Email") && session.Value("Email") == "team-ost" && session.Ticked().SequenceEqual(["Annahme"]) && session.VisibleErrors().Count == 1, Seen());

        await session.Type("Email", "team-ost@beispiel.de");
        await session.Type("ConfirmPassword", entry + "x");
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P6-K1", "Zwei verschiedene Passwörter: „Die Passwörter stimmen nicht überein.“ am Feld „Passwort wiederholen“, E-Mail und Rollenhaken bleiben, nichts gespeichert",
            await Rejected("ConfirmPassword", "Die Passwörter stimmen nicht überein.", "f-ConfirmPassword") && session.Value("Email") == "team-ost@beispiel.de" && session.Ticked().SequenceEqual(["Annahme"])
            && session.VisibleErrors().Count == 1, Seen());

        // Die Passwortregel prüft der Identity-Speicher der App; seine Ablehnung steht deutsch am Feld.
        const string tooSimple = "abc";
        await session.Type("Password", tooSimple);
        await session.Type("ConfirmPassword", tooSimple);
        await session.Save(Pilot.Trigger.SaveButton);
        var pageText = session.PageNode<AddApplicationUser>().Text();
        checks.That("P6-K1", "Zu schwaches Passwort: Die Ablehnung des Servers steht deutsch am Feld „Passwort“ und nicht als englischer Identity-Text; E-Mail und Rollenhaken bleiben, nichts gespeichert",
            await Rejected("Password", "Das Passwort ist zu schwach. Mindestens 6 Zeichen, mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen.", "f-Password") && session.Value("Email") == "team-ost@beispiel.de"
            && session.Ticked().SequenceEqual(["Annahme"]) && session.VisibleErrors().Count == 1 && !pageText.Contains("Passwords must") && session.Tree().ById("save-error") is null, Seen());

        await session.Type("Email", Accounts.Orga);
        await session.Type("Password", entry);
        await session.Type("ConfirmPassword", entry);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P6-K1", "Schon vergebene E-Mail beim Anlegen: „Diese E-Mail hat schon ein Konto.“ am Feld, nichts gespeichert, kein englischer Identity-Text",
            await Rejected("Email", "Diese E-Mail hat schon ein Konto.", "f-Email") && session.Ticked().SequenceEqual(["Annahme"]) && session.VisibleErrors().Count == 1
            && !session.PageNode<AddApplicationUser>().Text().Contains("already taken") && await Accounts.CanSignIn(app, Accounts.Orga, Accounts.EntryOf(Accounts.Orga)), Seen());

        // Mit gültigen Angaben und ohne Rolle gelingt das Speichern aus demselben Formular.
        await session.Type("Email", "  team-ost@beispiel.de ");
        await session.Tick("Annahme", false);
        await session.Save(Pilot.Trigger.SaveButton);
        await session.ShowLoaded<ApplicationUsers>();
        checks.That("P6-K1", "Ohne gewählte Rolle lautet die Meldung „Benutzer gespeichert: team-ost@beispiel.de, ohne Rolle.“; die Liste zeigt bei dem Konto „keine“",
            session.StatusLines().SequenceEqual(["Benutzer gespeichert: team-ost@beispiel.de, ohne Rolle."]) && (await FreshRows(services)).Contains(("team-ost@beispiel.de", "keine"))
            && await Accounts.Count(app) == before + 1 && session.Errors.Count == 0, Shown(session));
    }

    /// <summary>Die E-Mail-Bearbeitung ist wirksam: Der Anmeldename folgt der E-Mail, das Konto bleibt bestätigt.</summary>
    public static async Task EmailFollowsLogin(IServiceProvider services, AppBackend app, Checks checks)
    {
        const string renamed = "team-nord-neu@beispiel.de";
        var entry = Accounts.EntryOf(Accounts.TeamNord);
        await using (var session = await OpenEdit(services, Accounts.TeamNord))
        {
            await session.Type("Email", renamed);
            await session.Save(Pilot.Trigger.SaveButton);
            await session.ShowLoaded<ApplicationUsers>();
            var stored = await Accounts.Find(app, renamed);
            checks.That("P6-K1", "E-Mail ändern: Der Anmeldename folgt der E-Mail, die Statusausgabe und die neu geöffnete Liste nennen die neue Adresse",
                WentToList(session) && session.StatusLines().SequenceEqual([$"Benutzer gespeichert: {renamed}, ohne Rolle."]) && stored is { Email: renamed, UserName: renamed }
                && await Accounts.Find(app, Accounts.TeamNord) is null && (await FreshRows(services)).Contains((renamed, "keine")), $"{Shown(session)} gespeichert={stored?.UserName}/{stored?.Email}");
            var old = await app.SignIn(Accounts.TeamNord, entry);
            checks.That("P6-K1", "E-Mail ändern: Das Konto bleibt bestätigt und meldet sich sofort mit der neuen Adresse an; mit der alten scheitert die Anmeldung",
                stored is { EmailConfirmed: true } && await Accounts.CanSignIn(app, renamed, entry) && !old.Ok && old.Target.StartsWith("/Login?error=", StringComparison.Ordinal), $"bestätigt={stored?.EmailConfirmed}, alt -> {old.Target}");
        }

        await using (var session = await OpenEdit(services, renamed))
        {
            await session.Tick("Annahme", true);
            await session.Type("Email", Accounts.Orga);
            await session.Save(Pilot.Trigger.SaveButton);
            var stored = await Accounts.Find(app, renamed);
            checks.That("P6-K1", "E-Mail ändern auf eine schon vergebene Adresse: „Diese E-Mail hat schon ein Konto.“ am Feld, E-Mail und Rollenhaken bleiben im Formular, nichts wird gespeichert",
                session.ErrorAt("Email") == "Diese E-Mail hat schon ein Konto." && session.Field("Email").Attr("aria-invalid") == "true" && session.Js.LastFocus == "f-Email" && session.Value("Email") == Accounts.Orga
                && session.Ticked().SequenceEqual(["Annahme"]) && session.Nav.Navigations.Count == 0 && session.StatusLines().Count == 0 && stored is { Email: renamed, UserName: renamed }
                && (await Accounts.RolesOf(app, renamed)).Count == 0 && await Accounts.CanSignIn(app, Accounts.Orga, Accounts.EntryOf(Accounts.Orga)) && session.Errors.Count == 0,
                $"[{string.Join(" | ", session.VisibleErrors())}] gespeichert={stored?.UserName} Rollen=[{string.Join(", ", await Accounts.RolesOf(app, renamed))}] {session.ErrorText}");
        }

        // Das von der App angelegte Konto „SuperUser“: Seine Kennung ist keine E-Mail-Adresse und bleibt, wie sie ist.
        var entryOfSuperUser = Accounts.NewEntry();
        await using (var session = await OpenEdit(services, Accounts.SuperUser))
        {
            var shown = session.Value("Email");
            await session.Tick("Annahme", true);
            await session.Type("Password", entryOfSuperUser);
            await session.Type("ConfirmPassword", entryOfSuperUser);
            await session.Save(Pilot.Trigger.SaveButton);
            await session.ShowLoaded<ApplicationUsers>();
            var stored = await Accounts.Find(app, Accounts.SuperUser);
            checks.That("P6-K1", "Konto „SuperUser“: Mit unveränderter Kennung lassen sich Rollen und Passwort speichern; die Kennung bleibt, wie sie gespeichert ist",
                shown == "SuperUser" && WentToList(session) && session.StatusLines().SequenceEqual(["Benutzer gespeichert: SuperUser (Annahme)."]) && stored is { UserName: "SuperUser", Email: "SuperUser", EmailConfirmed: true }
                && (await Accounts.RolesOf(app, Accounts.SuperUser)).SequenceEqual(["Annahme"]) && await Accounts.CanSignIn(app, Accounts.SuperUser, entryOfSuperUser) && session.Errors.Count == 0,
                $"{Shown(session)} gespeichert={stored?.UserName}/{stored?.Email}");
        }
    }

    public static async Task PasswordOnEdit(IServiceProvider services, AppBackend app, Checks checks)
    {
        var old = Accounts.EntryOf(Accounts.Annahme);
        var next = Accounts.NewEntry();
        await using var session = await OpenEdit(services, Accounts.Annahme);
        await session.Type("Password", next);
        await session.Type("ConfirmPassword", next);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P6-K1", "Ein beim Bearbeiten gesetztes Passwort gilt: Die Anmeldung gelingt mit dem neuen und scheitert mit dem bisherigen; die Rollen bleiben",
            WentToList(session) && await Accounts.CanSignIn(app, Accounts.Annahme, next) && !await Accounts.CanSignIn(app, Accounts.Annahme, old)
            && (await Accounts.RolesOf(app, Accounts.Annahme)).SequenceEqual(["Orga"]) && session.Errors.Count == 0, Shown(session));

        // Ein Konto mit zwei Rollen: Meldung und Liste nennen sie nach Namen A–Z, unabhängig von der Reihenfolge des Zuweisens.
        await using var both = await OpenEdit(services, Accounts.Annahme);
        await both.Tick("Annahme", true);
        await both.Save(Pilot.Trigger.SaveButton);
        await both.ShowLoaded<ApplicationUsers>();
        checks.That("P6-K1", "Ein Konto mit zwei Rollen: Statusausgabe und neu geöffnete Benutzerliste nennen die Rollen nach Namen A–Z („Annahme, Orga“)",
            both.StatusLines().SequenceEqual(["Benutzer gespeichert: annahme@beispiel.de (Annahme, Orga)."]) && (await FreshRows(services)).Contains((Accounts.Annahme, "Annahme, Orga")) && both.Errors.Count == 0, Shown(both));
    }

    /// <summary>Konto, Rollen und Passwort werden zusammen gespeichert oder gar nicht (Transaktion des Identity-Speichers).</summary>
    public static async Task SavedTogetherOrNotAtAll(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Bearbeiten: Der Rollenschritt gelingt, der Passwortschritt danach wird abgelehnt.
        const string account = "team-ost@beispiel.de";
        var hashBefore = (await Accounts.Find(app, account))?.PasswordHash;
        await using (var session = await OpenEdit(services, account))
        {
            const string tooSimple = "abc";
            await session.Tick("Orga", true);
            await session.Type("Password", tooSimple);
            await session.Type("ConfirmPassword", tooSimple);
            await session.Save(Pilot.Trigger.SaveButton);
            var stored = await Accounts.Find(app, account);
            checks.That("P6-K3", "Lehnt der Identity-Speicher beim Bearbeiten das Passwort ab, bleiben auch die im selben Schritt geänderten Rollen und das bisherige Passwort unverändert (eine Transaktion)",
                session.ErrorAt("Password") == "Das Passwort ist zu schwach. Mindestens 6 Zeichen, mit Groß- und Kleinbuchstaben, Ziffer und Sonderzeichen." && session.Nav.Navigations.Count == 0
                && (await Accounts.RolesOf(app, account)).Count == 0 && hashBefore is not null && stored?.PasswordHash == hashBefore && session.Errors.Count == 0,
                $"[{string.Join(" | ", session.VisibleErrors())}] Rollen=[{string.Join(", ", await Accounts.RolesOf(app, account))}] Passwort unverändert={stored?.PasswordHash == hashBefore} {session.ErrorText}");
        }

        // Anlegen: Das Konto entsteht, die Rollenzuordnung danach scheitert, weil die Rolle inzwischen gelöscht ist.
        var before = await Accounts.Count(app);
        await Accounts.Identity(app, async (_, roles) => await roles.CreateAsync(new ApplicationRole { Name = "Kurzzeit" }));
        await using (var session = await OpenAdd(services))
        {
            var entry = Accounts.NewEntry();
            await session.Type("Email", "team-kurz@beispiel.de");
            await session.Tick("Kurzzeit", true);
            await session.Type("Password", entry);
            await session.Type("ConfirmPassword", entry);
            await Accounts.Identity(app, async (_, roles) => await roles.DeleteAsync((await roles.FindByNameAsync("Kurzzeit"))!));
            await session.Save(Pilot.Trigger.SaveButton);
            var alert = session.Tree().ById("save-error");
            checks.That("P6-K3", "Scheitert beim Anlegen die Rollenzuordnung, entsteht auch das Konto nicht (eine Transaktion); das Formular meldet es deutsch als Alarm und behält die Eingaben",
                alert?.Attr("role") == "alert" && alert.Text().Contains("Der Benutzer konnte nicht gespeichert werden.") && alert.Text().Contains("Es wurde nichts gespeichert.") && session.Js.LastFocus == "save-error"
                && session.Nav.Navigations.Count == 0 && session.StatusLines().Count == 0 && session.Value("Email") == "team-kurz@beispiel.de" && await Accounts.Count(app) == before
                && await Accounts.Find(app, "team-kurz@beispiel.de") is null && session.Errors.Count == 0, $"{alert?.Text() ?? "keine Meldung"} Konten={await Accounts.Count(app)} (vorher {before}) {session.ErrorText}");
        }
    }

    /// <summary>Die Rückfrage vor dem Löschen: Abbrechen, Esc und ein Konto, das es beim Bestätigen nicht mehr gibt.</summary>
    public static async Task DeleteQuestion(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Das Konto aus E1: Es hat die Rolle „Orga“ und meldet sich mit dem Passwort an, das E1 eingegeben hat.
        const string account = "team-west@beispiel.de";
        var entry = Accounts.EntryOf(account);
        var before = await Accounts.Count(app);
        var listedBefore = await FreshRows(services);
        var given = listedBefore.Contains((account, "Orga")) && await Accounts.CanSignIn(app, account, entry);

        // Was nach dem Schließen der Rückfrage gilt: die neu geöffnete Benutzerliste, die Anmeldung über den Anmeldeweg der App und der Bestand.
        async Task<string> Kept()
        {
            var listed = await FreshRows(services);
            var signIn = await app.SignIn(account, entry);
            return $"Liste unverändert={listed.SequenceEqual(listedBefore)}, {account} in der Liste mit „{string.Join(" | ", listed.Where(row => row.Email == account).Select(row => row.Roles))}“, "
                + $"Anmeldung={(signIn.Ok ? "gelingt" : $"scheitert ({signIn.Target})")}, Rollen im Bestand=[{string.Join(", ", await Accounts.RolesOf(app, account))}]";
        }
        const string kept = $"Liste unverändert=True, {account} in der Liste mit „Orga“, Anmeldung=gelingt, Rollen im Bestand=[Orga]";

        await using (var session = await OpenEdit(services, account))
        {
            await session.AskDelete(session.Tree().ById("delete-user")!);
            var esc = session.LastDialogOptions?.CloseDialogOnEsc == true;
            await session.Answer("confirm-cancel", () => session.Js.LastFocus == "delete-user");
            var afterCancel = session.Js.LastFocus == "delete-user" && session.Nav.Navigations.Count == 0 && session.StatusLines().Count == 0 && session.PageShown<EditApplicationUser>();
            var keptAfterCancel = await Kept();

            await session.AskDelete(session.Tree().ById("delete-user")!);
            session.Js.Calls.Clear();
            await session.CloseQuestionLikeEsc(() => session.Js.LastFocus == "delete-user");
            checks.That("P6-K1", "Benutzer löschen, „Abbrechen“ und Esc: Die Rückfrage schließt, nichts ändert sich, und der Fokus steht wieder auf „Löschen“",
                esc && afterCancel && session.Js.LastFocus == "delete-user" && session.Nav.Navigations.Count == 0 && session.OpenedDialogs.Count == 2 && await Accounts.Count(app) == before
                && await Accounts.Find(app, account) is not null && session.Errors.Count == 0, $"Esc={esc}, Abbrechen={afterCancel}, Fokus={session.Js.LastFocus}, Konten={await Accounts.Count(app)} {session.ErrorText}");
            var keptAfterEsc = await Kept();
            checks.That("P6-K1", "Benutzer löschen, „Abbrechen“: Die neu geöffnete Benutzerliste zeigt team-west@beispiel.de weiter mit der Rolle „Orga“ und alle Konten wie vorher, und die Anmeldung mit dem bisherigen Passwort gelingt über den Anmeldeweg der App; nach Esc ebenso",
                given && keptAfterCancel == kept && keptAfterEsc == kept, $"vorher: Rolle „Orga“ und Anmeldung={given}; nach Abbrechen: {keptAfterCancel}; nach Esc: {keptAfterEsc}");

            // Das Konto verschwindet in einem zweiten Datenkontext, während die Rückfrage offen ist.
            await session.AskDelete(session.Tree().ById("delete-user")!);
            await Accounts.Identity(app, async (users, _) => await users.DeleteAsync((await users.FindByNameAsync(account))!));
            await session.Answer("confirm-ok", () => session.Nav.Navigations.Count > 0);
            await session.ShowLoaded<ApplicationUsers>();
            checks.That("P6-K1", "Gibt es das Konto beim Bestätigen nicht mehr, zeigt die Statusausgabe den Fehler „Dieses Konto gibt es nicht mehr.“ und keinen Erfolg; die Liste ist neu geladen",
                WentToList(session) && FrameStatus(session, "Dieses Konto gibt es nicht mehr.", "error") && Rows(session).All(r => r.Email != account) && session.Errors.Count == 0, Shown(session));
        }

        // Dasselbe beim Speichern: Das Konto verschwindet, während sein Formular offen ist.
        const string gone = "team-ost@beispiel.de";
        await using (var session = await OpenEdit(services, gone))
        {
            await session.Tick("Orga", true);
            await Accounts.Identity(app, async (users, _) => await users.DeleteAsync((await users.FindByNameAsync(gone))!));
            await session.Save(Pilot.Trigger.SaveButton);
            var alert = session.Tree().ById("save-error");
            checks.That("P6-K1", "Gibt es das Konto beim Speichern nicht mehr, meldet das Formular „Dieses Konto gibt es nicht mehr.“ als Alarm; es entsteht kein Konto und keine Erfolgsmeldung",
                alert?.Attr("role") == "alert" && alert.Text().Contains("Dieses Konto gibt es nicht mehr.") && session.Nav.Navigations.Count == 0 && session.StatusLines().Count == 0
                && await Accounts.Find(app, gone) is null && session.Errors.Count == 0, $"{alert?.Text() ?? "keine Meldung"} {Shown(session)}");
        }
    }

    public static async Task UnknownAccount(IServiceProvider services, Checks checks)
    {
        await using var session = await UiSession.Start<EditApplicationUser>(services, "application-user/gibt-es-nicht/edit", signedIn: true, parameters: new() { ["Id"] = "gibt-es-nicht" });
        await session.Loaded();
        var page = session.PageNode<EditApplicationUser>();
        var empty = page.All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        var link = empty?.All(n => n.Name == "a").SingleOrDefault();
        checks.That("P6-K1", "Direktaufruf einer Bearbeitungsadresse mit unbekannter Id: „Benutzer nicht gefunden“ mit „Dieses Konto gibt es nicht (mehr)“ und dem Link „Alle Benutzer“, kein Fehler und kein Formular",
            page.All(n => n.Name == "h1").Single().Text().Trim() == "Benutzer nicht gefunden" && empty is not null && empty.All(n => n.Name == "h2").Single().Text().Trim() == "Dieses Konto gibt es nicht (mehr)"
            && link?.Text().Trim() == "Alle Benutzer" && session.PathOf(link) == "/application-users" && page.All(n => n.Name == "form").Count() == 0 && session.Errors.Count == 0, $"{page.Text()} {session.ErrorText}");
    }
}

/// <summary>Rollen: Beispiele E4 bis E6 und P6-K2.</summary>
static class RoleList
{
    // Die Abschnitte des Pakets P6 laufen ohne eingetragene Konfiguration: Rollenrechte sind dort nicht eingeschaltet (Issue #36).
    public const string Note = "Rollenrechte sind nicht eingeschaltet: Es ist kein Verwaltungskonto eingetragen. Für die Vorlage Orga ist keine Rolle eingetragen. "
        + "Für die Vorlage Annahme ist keine Rolle eingetragen. Für die Vorlage Tourteam ist keine Rolle eingetragen.";

    public static async Task<UiSession> Open(IServiceProvider services) => await (await UiSession.Start<ApplicationRoles>(services, "application-roles", signedIn: true)).Loaded();

    public static List<(string Name, string Users)> Rows(UiSession session) =>
        session.Tree().All(n => n.Name == "tbody").SelectMany(body => body.All(n => n.Name == "tr")).Select(tr =>
            (tr.All(n => n.HasClass("ctm-row-title")).Single().Text().Trim(), tr.All(n => n.Name == "td" && n.Attr("data-label") == "Benutzer").Single().Text().Trim())).ToList();

    /// <summary>Eine neu geöffnete Rollenliste: Namen und Zähler kommen aus dem Bestand.</summary>
    public static async Task<List<(string Name, string Users)>> FreshRows(IServiceProvider services)
    {
        await using var session = await Open(services);
        return Rows(session);
    }

    public static Node DeleteButton(UiSession session, string roleName) => session.Tree().All(n => n.Name == "button" && n.Attr("aria-label") == $"Rolle {roleName} löschen").Single();

    /// <summary>Trägt den Namen unter „Neue Rolle“ ein und klickt „Rolle anlegen“ (das Absenden des Formulars).</summary>
    public static async Task Create(UiSession session, string name)
    {
        await session.Type("RoleName", name);
        var form = session.Tree().All(n => n.Name == "form" && n.HasClass("ctm-form")).Single();
        _ = form.All(n => n.Name == "button" && n.Attr("type") == "submit" && n.Text().Trim() == "Rolle anlegen").Single();
        await session.Dispatch(form, "onsubmit", EventArgs.Empty);
    }

    private static string Shown(UiSession session) =>
        $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}] ({session.StatusKindShown()}), Meldungen: [{string.Join(" | ", session.VisibleErrors())}], Liste: [{string.Join(" | ", Rows(session))}] {session.ErrorText}";

    public static async Task P6_E4_CreateRole(IServiceProvider services, AppBackend app, Checks checks)
    {
        await using var session = await Open(services);
        // Gegeben: die Rollen „Orga“ und „Annahme“.
        checks.That("P6-E4", "Gegeben: Die Rollenliste zeigt die Rollen „Orga“ und „Annahme“", Rows(session).Select(r => r.Name).Order().SequenceEqual(["Annahme", "Orga"]), Shown(session));
        var page = session.PageNode<ApplicationRoles>();
        checks.That("P6-E4", "Unter „Neue Rolle“ steht das Feld „Name der Rolle“ mit der Schaltfläche „Rolle anlegen“",
            page.All(n => n.Name == "legend").Single().Text().Trim() == "Neue Rolle" && session.LabelOf("f-RoleName") == "Name der Rolle" && session.NativeButton("Rolle anlegen").Attr("type") == "submit", page.Text());

        await Create(session, "Fahrer");

        checks.That("P6-E4", "Die Statusausgabe zeigt „Rolle angelegt: Fahrer.“, mit Statusrolle im gemeinsamen Rahmen",
            session.StatusLines().SequenceEqual(["Rolle angelegt: Fahrer."]) && session.StatusKindShown() == "ok" && session.Tree().ById("status")?.Attr("role") == "status" && session.Tree().Component is MainLayout, Shown(session));
        checks.That("P6-K2", "E4: Nach „Rolle anlegen“ bleibt man auf der Rollenseite, das Feld ist leer, und die neue Zeile steht in der Liste",
            session.Nav.Navigations.Count == 0 && session.PageShown<ApplicationRoles>() && session.Value("RoleName") == "" && Rows(session).Contains(("Fahrer", "0")) && session.VisibleErrors().Count == 0, Shown(session));

        var rows = await FreshRows(services);
        checks.That("P6-E4", "Die neu geöffnete Rollenliste zeigt Orga, Annahme und Fahrer, „Fahrer“ genau einmal und mit 0 Benutzern",
            rows.Count == 3 && new[] { "Orga", "Annahme", "Fahrer" }.All(name => rows.Count(r => r.Name == name) == 1) && rows.Single(r => r.Name == "Fahrer").Users == "0", string.Join(" | ", rows));
        checks.That("P6-K2", "E4: Die Rollenliste steht nach Namen A–Z und zählt die tatsächlichen Zuordnungen", rows.SequenceEqual([("Annahme", "1"), ("Fahrer", "0"), ("Orga", "1")]), string.Join(" | ", rows));

        await using var form = await Users.OpenAdd(services);
        var box = form.RoleBox("Fahrer");
        await form.Tick("Fahrer", true);
        checks.That("P6-E4", "Im Benutzerformular ist „Fahrer“ wählbar", !box.Attributes.ContainsKey("disabled") && form.RoleChoices().SequenceEqual(["Annahme", "Fahrer", "Orga"]) && form.Ticked().SequenceEqual(["Fahrer"]),
            $"[{string.Join(", ", form.RoleChoices())}] angehakt [{string.Join(", ", form.Ticked())}]");
        checks.That("P6-E4", "Keine Renderfehler", session.Errors.Count == 0 && form.Errors.Count == 0, session.ErrorText + form.ErrorText);
    }

    public static async Task P6_E5_DuplicateRole(IServiceProvider services, AppBackend app, Checks checks)
    {
        await using var session = await Open(services);
        // Gegeben: die Rollen „Orga“, „Annahme“ und „Fahrer“.
        checks.That("P6-E5", "Gegeben: Die Rollenliste zeigt „Orga“, „Annahme“ und „Fahrer“", Rows(session).Select(r => r.Name).Order().SequenceEqual(["Annahme", "Fahrer", "Orga"]), Shown(session));

        await Create(session, "Fahrer");

        var field = session.Field("RoleName");
        checks.That("P6-E5", "Am Feld steht „Diese Rolle gibt es schon.“",
            session.ErrorAt("RoleName") == "Diese Rolle gibt es schon." && session.LabelOf("f-RoleName") == "Name der Rolle" && session.StatusLines().Count == 0, Shown(session));
        checks.That("P6-E5", "Der Name bleibt im Feld", session.Value("RoleName") == "Fahrer", session.Value("RoleName"));
        var rows = await FreshRows(services);
        checks.That("P6-E5", "Die neu geöffnete Rollenliste zeigt „Fahrer“ weiterhin genau einmal", rows.Count(r => r.Name == "Fahrer") == 1 && rows.Count == 3 && (await Accounts.RoleNames(app)).Count == 3, string.Join(" | ", rows));
        checks.That("P6-E5", "Feld und Meldung sind verknüpft (aria-invalid, aria-describedby), die Fehlerliste meldet sich als Alarm, der Fokus steht im Feld",
            field.Attr("aria-invalid") == "true" && (field.Attr("aria-describedby") ?? "").Split(' ').Contains("f-RoleName-err") && session.Tree().ById("f-RoleName-err")?.Text().Trim() == "Diese Rolle gibt es schon."
            && session.Tree().ById("err-summary")?.Attr("role") == "alert" && session.Tree().ById("err-summary")!.Text().Contains("Neue Rolle: Diese Rolle gibt es schon.") && session.Js.LastFocus == "f-RoleName",
            $"aria-invalid={field.Attr("aria-invalid")}, Fokus={session.Js.LastFocus}");

        var variants = new List<string>();
        foreach (var name in new[] { "fahrer", " Fahrer ", "FAHRER" })
        {
            await Create(session, name);
            if (session.ErrorAt("RoleName") != "Diese Rolle gibt es schon." || session.Value("RoleName") != name || (await Accounts.RoleNames(app)).Count != 3) variants.Add($"„{name}“: {session.ErrorAt("RoleName") ?? "keine Meldung"}");
        }
        checks.That("P6-E5", "Auch „fahrer“, „ Fahrer “ und „FAHRER“ werden am Feld abgewiesen; es bleibt bei drei Rollen", variants.Count == 0 && !session.PageNode<ApplicationRoles>().Text().Contains("already taken"), string.Join(" | ", variants));
        checks.That("P6-E5", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task FormAndOwnPage(IServiceProvider services, AppBackend app, Checks checks)
    {
        await using (var session = await Open(services))
        {
            var page = session.PageNode<ApplicationRoles>();
            checks.That("P6-K2", "Rollenseite: Überschrift „Rollen“ und vor dem Einschalten der Hinweis „Rollenrechte sind nicht eingeschaltet: …“ mit allen Gründen",
                page.All(n => n.Name == "h1").Single().Text().Trim() == "Rollen" && session.Tree().ById("role-note")?.Text().Trim() == Note, session.Tree().ById("role-note")?.Text());
            await Create(session, "   ");
            checks.That("P6-K2", "Leerer Name: „Bitte Namen der Rolle angeben.“ am Feld, nichts gespeichert",
                session.ErrorAt("RoleName") == "Bitte Namen der Rolle angeben." && session.Field("RoleName").Attr("aria-invalid") == "true" && session.Js.LastFocus == "f-RoleName" && session.StatusLines().Count == 0
                && (await Accounts.RoleNames(app)).Count == 3 && session.Errors.Count == 0, Shown(session));
        }

        // Die bestehende Formularadresse /application-role/add bietet dasselbe Formular als eigene Seite.
        await using var own = await (await UiSession.Start<AddApplicationRole>(services, "application-role/add", signedIn: true)).Loaded();
        var form = own.PageNode<AddApplicationRole>();
        checks.That("P6-K2", "Seite „Neue Rolle“ unter der bestehenden Adresse: dasselbe Feld „Name der Rolle“, „Rolle anlegen“, „Abbrechen“ zur Rollenliste und derselbe Hinweis",
            form.All(n => n.Name == "h1").Single().Text().Trim() == "Neue Rolle" && own.LabelOf("f-RoleName") == "Name der Rolle" && own.NativeButton("Rolle anlegen").Attr("type") == "submit"
            && own.PathOf(form.All(n => n.Name == "a" && n.Text().Trim() == "Abbrechen").Single()) == "/application-roles" && form.Text().Contains(Note), form.Text());
        await Create(own, "Fahrer");
        var rejected = own.ErrorAt("RoleName") == "Diese Rolle gibt es schon." && own.Nav.Navigations.Count == 0;
        await Create(own, "Helfer");
        var went = own.Nav.Navigations.SequenceEqual([("http://localhost/application-roles", false)]);
        await own.ShowLoaded<ApplicationRoles>();
        checks.That("P6-K2", "Seite „Neue Rolle“: Ein doppelter Name wird am Feld abgewiesen; das Anlegen führt zur Rollenliste mit derselben Meldung „Rolle angelegt: Helfer.“ und der neuen Zeile",
            rejected && went && own.StatusLines().SequenceEqual(["Rolle angelegt: Helfer."]) && own.Tree().ById("status")?.Attr("role") == "status" && Rows(own).Contains(("Helfer", "0")) && own.Js.LastFocus == "page-title"
            && (await FreshRows(services)).Select(r => r.Name).SequenceEqual(["Annahme", "Fahrer", "Helfer", "Orga"]) && own.Errors.Count == 0, $"abgewiesen={rejected}, Wechsel={went}, {Shown(own)}");
    }

    public static async Task P6_E6_DeleteRole(IServiceProvider services, AppBackend app, Checks checks)
    {
        // Gegeben: die Rolle „Annahme“, die nur annahme@beispiel.de hat.
        var holders = await Accounts.Identity(app, async (users, _) => (await users.GetUsersInRoleAsync("Annahme")).Select(u => u.Email).ToList());
        await using var session = await Open(services);
        checks.That("P6-E6", "Gegeben: Die Rolle „Annahme“ hat nur annahme@beispiel.de; die Rollenliste zählt bei ihr 1 Benutzer",
            holders.SequenceEqual([Accounts.Annahme]) && Rows(session).SequenceEqual([("Annahme", "1"), ("Orga", "1")]), $"[{string.Join(", ", holders)}] {Shown(session)}");

        var delete = DeleteButton(session, "Annahme");
        await session.AskDelete(delete);
        var question = session.Question()!;
        checks.That("P6-E6", "Die Rückfrage lautet wörtlich wie im Beispiel und nennt annahme@beispiel.de",
            question.ById("confirm-text")?.Text() == "Die Rolle „Annahme“ wird gelöscht und 1 Konto entzogen: annahme@beispiel.de. Die Konten bleiben bestehen und können sich weiter anmelden. Das lässt sich nicht rückgängig machen.",
            question.ById("confirm-text")?.Text());
        checks.That("P6-K2", "E6: Die Rückfrage hat den Titel „Rolle löschen?“ und die Schaltflächen „Abbrechen“ und „Rolle löschen“; vor dem Bestätigen ist nichts gelöscht",
            session.OpenedDialogs.SequenceEqual(["Rolle löschen?"]) && question.ById("confirm-ok")?.Text().Trim() == "Rolle löschen" && question.ById("confirm-cancel")?.Text().Trim() == "Abbrechen"
            && delete.Text().Trim() == "Löschen" && (await Accounts.RoleNames(app)).SequenceEqual(["Annahme", "Orga"]), string.Join(", ", session.OpenedDialogs));

        await session.Answer("confirm-ok", () => session.StatusLines().Count > 0);
        checks.That("P6-K2", "E6: Nach dem Löschen meldet die Statusausgabe „Rolle gelöscht: Annahme.“, die Liste ist neu geladen und der Fokus steht auf der Seitenüberschrift",
            session.StatusLines().SequenceEqual(["Rolle gelöscht: Annahme."]) && session.StatusKindShown() == "ok" && session.Tree().ById("status")?.Attr("role") == "status" && Rows(session).SequenceEqual([("Orga", "1")])
            && session.Js.LastFocus == "page-title" && session.Nav.Navigations.Count == 0, Shown(session));
        var roles = await FreshRows(services);
        checks.That("P6-E6", "Danach zeigt die neu geöffnete Rollenliste nur „Orga“", roles.Select(r => r.Name).SequenceEqual(["Orga"]) && (await Accounts.RoleNames(app)).SequenceEqual(["Orga"]), string.Join(" | ", roles));
        var users = await Users.FreshRows(services);
        checks.That("P6-E6", "Die neu geöffnete Benutzerliste zeigt bei annahme@beispiel.de „keine“", users.Contains((Accounts.Annahme, "keine")) && users.Count == 5, string.Join(" | ", users));
        var signIn = await app.SignIn(Accounts.Annahme, Accounts.EntryOf(Accounts.Annahme));
        checks.That("P6-E6", "annahme@beispiel.de kann sich weiter anmelden, über den Anmeldeweg der App mit dem gespeicherten Passwort", signIn.Ok && await Accounts.Find(app, Accounts.Annahme) is not null, signIn.Target);
        checks.That("P6-E6", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task CancelAndRejectedDelete(IServiceProvider services, AppBackend app, Checks checks)
    {
        await using var session = await Open(services);
        var delete = DeleteButton(session, "Orga");
        var buttonId = delete.Attr("id")!;
        // Nach dem Öffnen der Seite bekommt ein zweites Konto die Rolle, in einem zweiten Datenkontext.
        var shownBefore = Rows(session);
        await Accounts.Identity(app, async (users, _) => await users.AddToRoleAsync((await users.FindByNameAsync(Accounts.TeamNord))!, "Orga"));
        await session.AskDelete(delete);
        var esc = session.LastDialogOptions?.CloseDialogOnEsc == true;
        checks.That("P6-K2", "Die Rückfrage liest die Konten beim Öffnen frisch und nicht aus der angezeigten Liste: Sie nennt auch das Konto, das die Rolle erst danach bekam",
            shownBefore.SequenceEqual([("Orga", "1")])
            && session.Question()!.ById("confirm-text")?.Text() == $"Die Rolle „Orga“ wird gelöscht und 2 Konten entzogen: {Accounts.Orga}, {Accounts.TeamNord}. Die Konten bleiben bestehen und können sich weiter anmelden. Das lässt sich nicht rückgängig machen.",
            session.Question()!.ById("confirm-text")?.Text());
        await session.Answer("confirm-cancel", () => session.Js.LastFocus == buttonId);
        var afterCancel = session.Js.LastFocus == buttonId && session.StatusLines().Count == 0;
        await session.AskDelete(DeleteButton(session, "Orga"));
        session.Js.Calls.Clear();
        await session.CloseQuestionLikeEsc(() => session.Js.LastFocus == buttonId);
        checks.That("P6-K2", "Rolle löschen, „Abbrechen“ und Esc: Die Rückfrage schließt, die Rolle und ihre Zuordnung bleiben, und der Fokus steht wieder auf „Löschen“ der Zeile",
            esc && afterCancel && session.Js.LastFocus == buttonId && Rows(session).SequenceEqual([("Orga", "2")]) && (await Accounts.RolesOf(app, Accounts.Orga)).SequenceEqual(["Orga"]) && session.StatusLines().Count == 0
            && session.Errors.Count == 0, $"Esc={esc}, Abbrechen={afterCancel}, Fokus={session.Js.LastFocus}, {Shown(session)}");

        // Die Rolle verschwindet in einem zweiten Datenkontext, während die Rückfrage offen ist.
        await session.AskDelete(DeleteButton(session, "Orga"));
        await Accounts.Identity(app, async (_, roles) => await roles.DeleteAsync((await roles.FindByNameAsync("Orga"))!));
        await session.Answer("confirm-ok", () => session.StatusLines().Count > 0);
        checks.That("P6-K2", "Gibt es die Rolle beim Bestätigen nicht mehr, zeigt die Statusausgabe den Fehler „Diese Rolle gibt es nicht mehr.“ und keinen Erfolg; die Liste ist neu geladen",
            session.StatusLines().SequenceEqual(["Diese Rolle gibt es nicht mehr."]) && session.StatusKindShown() == "error" && Rows(session).Count == 0 && session.Js.LastFocus == "page-title" && session.Errors.Count == 0, Shown(session));
    }

    public static async Task EmptyStates(IServiceProvider services, Checks checks)
    {
        await using var session = await Open(services);
        var empty = session.PageNode<ApplicationRoles>().All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        checks.That("P6-K2", "Ohne Rollen zeigt die Rollenliste „Noch keine Rollen“ mit „Legen Sie unten eine Rolle an.“ und darunter das Formular „Neue Rolle“",
            empty is not null && empty.All(n => n.Name == "h2").Single().Text().Trim() == "Noch keine Rollen" && empty.All(n => n.Name == "p").Single().Text().Trim() == "Legen Sie unten eine Rolle an."
            && session.Tree().All(n => n.Name == "table").Count() == 0 && session.LabelOf("f-RoleName") == "Name der Rolle" && session.Errors.Count == 0, $"{empty?.Text()} {session.ErrorText}");

        await using var form = await Users.OpenAdd(services);
        var group = form.PageNode<AddApplicationUser>().All(n => n.Name == "fieldset" && n.All(c => c.Name == "legend" && c.Text().Trim() == "Rollen").Any()).Single();
        checks.That("P6-K1", "Ohne Rollen zeigt das Benutzerformular in der Gruppe „Rollen“ den Hinweis „Noch keine Rollen angelegt.“",
            group.All(n => n.Name == "p").Single().Text().Trim() == "Noch keine Rollen angelegt." && form.RoleChoices().Count == 0 && form.Errors.Count == 0, group.Text());
    }

    /// <summary>Namen erscheinen immer als Text: Rolle „&lt;b&gt;Fahrer&lt;/b&gt;“ ohne Konto, „Müller &amp; Söhne“ mit zwei Konten.</summary>
    public static async Task NamesAreText(IServiceProvider services, AppBackend app, Checks checks)
    {
        const string bold = "<b>Fahrer</b>";
        const string firm = "Müller & Söhne";
        await using var session = await Open(services);
        await Create(session, bold);
        var created = session.StatusLines().SequenceEqual([$"Rolle angelegt: {bold}."]);
        await Create(session, firm);
        checks.That("P6-K2", "Rollen mit den Namen „<b>Fahrer</b>“ und „Müller & Söhne“ anlegen: Statusausgabe und Liste zeigen die Namen wörtlich, ohne zusätzliches Element",
            created && session.StatusLines().SequenceEqual([$"Rolle angelegt: {firm}."]) && Rows(session).SequenceEqual([(bold, "0"), (firm, "0")]) && session.Tree().All(n => n.Name == "b").Count() == 0
            && (await Accounts.RoleNames(app)).SequenceEqual([bold, firm]), Shown(session));

        // Zwei Konten bekommen „Müller & Söhne“ über das Benutzerformular.
        var saved = new List<string>();
        foreach (var account in new[] { Accounts.TeamNord, Accounts.Orga })
        {
            await using var form = await Users.OpenEdit(services, account);
            if (!form.RoleChoices().SequenceEqual([bold, firm]) || form.Tree().All(n => n.Name == "b").Any()) saved.Add($"Checkboxen: [{string.Join(", ", form.RoleChoices())}]");
            await form.Tick(firm, true);
            await form.Save(Pilot.Trigger.SaveButton);
            await form.ShowLoaded<ApplicationUsers>();
            saved.AddRange(form.StatusLines());
        }
        var users = await Users.FreshRows(services);
        checks.That("P6-K1", "Checkbox-Beschriftung, Statusausgabe und Benutzerliste zeigen „Müller & Söhne“ wörtlich",
            saved.SequenceEqual([$"Benutzer gespeichert: {Accounts.TeamNord} ({firm}).", $"Benutzer gespeichert: {Accounts.Orga} ({firm})."]) && users.Contains((Accounts.TeamNord, firm)) && users.Contains((Accounts.Orga, firm)),
            $"{string.Join(" | ", saved)} | {string.Join(" | ", users)}");

        await using var list = await Open(services);
        await list.AskDelete(DeleteButton(list, bold));
        var none = list.Question()!;
        var noneText = none.ById("confirm-text")?.Text();
        var noneClean = none.All(n => n.Name == "b").Count() == 0 && none.All(n => n.Name == "p").Count() == 1;
        await list.Answer("confirm-ok", () => list.StatusLines().Count > 0);
        checks.That("P6-K2", "Rückfrage für eine Rolle ohne Konto: „Die Rolle „<b>Fahrer</b>“ wird gelöscht. Kein Konto hat sie. Das lässt sich nicht rückgängig machen.“; der Name steht wörtlich da, im Dialog entsteht kein zusätzliches Element",
            noneText == $"Die Rolle „{bold}“ wird gelöscht. Kein Konto hat sie. Das lässt sich nicht rückgängig machen." && noneClean && list.StatusLines().SequenceEqual([$"Rolle gelöscht: {bold}."])
            && Rows(list).SequenceEqual([(firm, "2")]), $"{noneText} | {Shown(list)}");

        await list.AskDelete(DeleteButton(list, firm));
        var two = list.Question()!;
        var twoText = two.ById("confirm-text")?.Text();
        await list.Answer("confirm-ok", () => list.StatusLines().Count > 0);
        users = await Users.FreshRows(services);
        checks.That("P6-K2", "Rückfrage für eine Rolle mit zwei Konten: „… und 2 Konten entzogen: orga@beispiel.de, team-nord@beispiel.de. …“, Konten nach E-Mail A–Z; danach haben beide Konten „keine“ Rolle und bestehen weiter",
            twoText == $"Die Rolle „{firm}“ wird gelöscht und 2 Konten entzogen: {Accounts.Orga}, {Accounts.TeamNord}. Die Konten bleiben bestehen und können sich weiter anmelden. Das lässt sich nicht rückgängig machen."
            && list.StatusLines().SequenceEqual([$"Rolle gelöscht: {firm}."]) && Rows(list).Count == 0 && users.Contains((Accounts.Orga, "keine")) && users.Contains((Accounts.TeamNord, "keine")) && users.Count == 5
            && await Accounts.CanSignIn(app, Accounts.TeamNord, Accounts.EntryOf(Accounts.TeamNord)) && list.Errors.Count == 0, $"{twoText} | {Shown(list)}");
    }
}

/// <summary>P6-K3: Die Berechtigungen bleiben, wie sie sind. Die Endpunkte und die Seiten der App verlangen die Anmeldung und sonst nichts.</summary>
static class Access
{
    private const string UsersPath = "odata/Identity/ApplicationUsers";
    private const string RolesPath = "odata/Identity/ApplicationRoles";

    private static StringContent Json(object body) => new(System.Text.Json.JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    public static async Task Endpoints(AppBackend app, Checks checks)
    {
        var target = (await Accounts.Find(app, Accounts.Annahme))!;
        var accountsBefore = await Accounts.Count(app);
        var rolesBefore = await Accounts.RoleNames(app);

        // Gast: ohne Anmeldung, lesend und schreibend.
        using (var guest = app.Client())
        {
            var answers = new List<string>();
            async Task Try(string what, Task<HttpResponseMessage> request)
            {
                using var response = await request;
                var body = await response.Content.ReadAsStringAsync();
                // Seit Issue #36 antwortet eine Adresse ohne Anmeldung mit 401, ohne Weiterleitung und ohne Daten.
                var refusedWith401 = response.StatusCode == HttpStatusCode.Unauthorized && AppBackend.LocationOf(response).Length == 0;
                if (!refusedWith401 || body.Contains("beispiel.de") || body.Contains("Orga")) answers.Add($"{what}: {(int)response.StatusCode} {AppBackend.LocationOf(response)}");
            }
            await Try("Benutzer lesen", guest.GetAsync($"{UsersPath}?$expand=Roles"));
            await Try("Konto lesen", guest.GetAsync($"{UsersPath}('{target.Id}')?$expand=Roles"));
            await Try("Rollen lesen", guest.GetAsync(RolesPath));
            await Try("Benutzer anlegen", guest.PostAsync(UsersPath, Json(new { Email = "gast@beispiel.de", Password = Accounts.NewEntry() })));
            await Try("Benutzer ändern", guest.PatchAsync($"{UsersPath}('{target.Id}')", Json(new { Email = "gast@beispiel.de" })));
            await Try("Benutzer löschen", guest.DeleteAsync($"{UsersPath}('{target.Id}')"));
            await Try("Rolle anlegen", guest.PostAsync(RolesPath, Json(new { Name = "Gast" })));
            var orga = await Accounts.Identity(app, async (_, roles) => (await roles.FindByNameAsync("Orga"))!.Id);
            await Try("Rolle löschen", guest.DeleteAsync($"{RolesPath}('{orga}')"));
            var after = await Accounts.Find(app, Accounts.Annahme);
            checks.That("P6-K3", "Gast: Jeder Identity-Endpunkt für Benutzer und Rollen weist mit 401 ab, lesend wie schreibend; der Bestand bleibt unverändert",
                answers.Count == 0 && await Accounts.Count(app) == accountsBefore && (await Accounts.RoleNames(app)).SequenceEqual(rolesBefore) && after is { Email: Accounts.Annahme }
                && await Accounts.Find(app, "gast@beispiel.de") is null, string.Join(" | ", answers));
        }

        // Angemeldet ohne Rolle und angemeldet mit Rolle: beide gleich zugelassen.
        const string plain = "team-nord-neu@beispiel.de";
        var plainEntry = Accounts.EntryOf(Accounts.TeamNord);
        var results = new List<string>();
        foreach (var (who, entry, expectedRoles) in new[] { (plain, plainEntry, 0), (Accounts.Orga, Accounts.EntryOf(Accounts.Orga), 1) })
        {
            var roles = await Accounts.RolesOf(app, who);
            var signIn = await app.SignIn(who, entry);
            using var client = app.Client(signIn.Cookie);
            using var users = await client.GetAsync($"{UsersPath}?$expand=Roles");
            using var roleList = await client.GetAsync(RolesPath);
            var name = $"Zugriff {expectedRoles}";
            using var create = await client.PostAsync(RolesPath, Json(new { Name = name }));
            var createdId = await Accounts.Identity(app, async (_, manager) => (await manager.FindByNameAsync(name))?.Id);
            using var remove = await client.DeleteAsync($"{RolesPath}('{createdId}')");
            var usersBody = await users.Content.ReadAsStringAsync();

            // Kontoänderungen: Konto anlegen, sein Passwort ändern, Konto löschen.
            var account = $"zugriff-{expectedRoles}@beispiel.de";
            var changedEntry = Accounts.NewEntry();
            using var createAccount = await client.PostAsync(UsersPath, Json(new { Email = account, Password = Accounts.NewEntry() }));
            var accountId = (await Accounts.Find(app, account))?.Id;
            using var changeAccount = await client.PatchAsync($"{UsersPath}('{accountId}')", Json(new { Password = changedEntry }));
            var changed = await Accounts.CanSignIn(app, account, changedEntry);
            using var removeAccount = await client.DeleteAsync($"{UsersPath}('{accountId}')");
            var gone = accountId is not null && await Accounts.Find(app, account) is null;

            results.Add($"Rollen={roles.Count == expectedRoles}, angemeldet={signIn.Ok}, Benutzer={(int)users.StatusCode}/{usersBody.Contains(Accounts.Annahme)}, Rollenliste={(int)roleList.StatusCode}, anlegen={(int)create.StatusCode}, löschen={(int)remove.StatusCode}, "
                + $"Konto anlegen={(int)createAccount.StatusCode}, Konto ändern={(int)changeAccount.StatusCode}/{changed}, Konto löschen={(int)removeAccount.StatusCode}/{gone}");
        }
        checks.That("P6-K3", "Ein angemeldetes Konto ohne Rolle und eines mit Rolle sind an den Identity-Endpunkten gleich zugelassen: Benutzer und Rollen lesen, Rolle anlegen und löschen, Konto anlegen, ändern und löschen",
            results.Count == 2 && results.All(r => r == "Rollen=True, angemeldet=True, Benutzer=200/True, Rollenliste=200, anlegen=201, löschen=204, Konto anlegen=201, Konto ändern=204/True, Konto löschen=204/True")
            && (await Accounts.RoleNames(app)).SequenceEqual(rolesBefore) && await Accounts.Count(app) == accountsBefore, string.Join(" | ", results));

        // G5: Die App des Abschnitts arbeitet auf der frischen SQLite-Datei und kennt als Mailserver nur das Test-Postfach.
        var settings = app.Services.GetRequiredService<IConfiguration>();
        var mailbox = Store.Mailbox!;
        checks.That("P6-K4", "Die App des Abschnitts läuft wie im Betrieb (Umgebung Production, ohne Entwicklungszugang) auf der frischen SQLite-Datenbank, und ihre Mail-Einstellungen zeigen auf das Test-Postfach",
            app.Services.GetRequiredService<IHostEnvironment>().IsProduction() && settings["DatabaseProvider"] == "Sqlite" && settings["Smtp:Host"] == IPAddress.Loopback.ToString()
            && settings.GetValue<int>("Smtp:Port") == mailbox.Port && app.Url.IsLoopback && !(await app.SignIn("admin", "admin")).Ok,
            $"Umgebung={app.Services.GetRequiredService<IHostEnvironment>().EnvironmentName}, Datenbank={settings["DatabaseProvider"]}, Smtp={settings["Smtp:Host"]}:{settings["Smtp:Port"]}");

        // G2: keine Migration. Der Identity-Speicher der App arbeitet auf dem bestehenden Modell.
        await using var scope = app.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var defined = identity.Database.GetMigrations().ToList();
        var applied = (await identity.Database.GetAppliedMigrationsAsync()).ToList();
        var pending = identity.Database.HasPendingModelChanges();
        checks.That("P6-K3", "Das Datenmodell bleibt: Der Identity-Speicher hat weiter genau seine eine bestehende Migration, sie ist angewendet, und das Modell verlangt keine neue",
            defined.SequenceEqual(["20240104124532_Initial"]) && defined.All(applied.Contains) && !pending, $"Migrationen=[{string.Join(", ", defined)}], Modell weicht ab={pending}");
    }

    /// <summary>
    /// Ein Seitenaufruf wie vom Browser, über den Router der App (App.razor, Routes.razor mit AuthorizeRouteView).
    /// Außerhalb der Entwicklung baut die App die Adresse ihres eigenen Clients aus X-Forwarded-Proto und nimmt sonst
    /// https an. Der Lauf hat kein TLS; die Anfrage nennt „http“ deshalb so, wie es hinter zwei Proxys ankommt: Den
    /// letzten Eintrag verbraucht die App für das Schema der Anfrage, der verbleibende gilt für ihren Client.
    /// </summary>
    private static HttpClient Browser(AppBackend app, string? cookie = null)
    {
        var client = app.Client(cookie);
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "http, http");
        return client;
    }

    private static string Plain(string markup) => WebUtility.HtmlDecode(Regex.Replace(markup, "<[^>]+>", string.Empty)).Trim();

    /// <summary>Was die ausgelieferte Seite zeigt: Überschrift, Zeilen der Liste, Felder für E-Mail und Rollenname, Rollenhaken.</summary>
    private static string Seen(string html)
    {
        var title = Regex.Match(html, "<h1 id=\"page-title\"[^>]*>(.*?)</h1>", RegexOptions.Singleline) is { Success: true } h1 ? Plain(h1.Groups[1].Value) : "keine Seite";
        var rows = Regex.Matches(html, "<span class=\"ctm-row-title\">(.*?)</span>", RegexOptions.Singleline).Select(m => Plain(m.Groups[1].Value)).Order(StringComparer.Ordinal);
        var fields = Regex.Matches(html, "<input[^>]* name=\"(Email|RoleName)\"[^>]* value=\"([^\"]*)\"").Select(m => $"{m.Groups[1].Value}={WebUtility.HtmlDecode(m.Groups[2].Value)}");
        var boxes = Regex.Matches(html, "<input type=\"checkbox\"[^>]* name=\"Roles\" value=\"([^\"]*)\"( checked)?").Select(m => $"{WebUtility.HtmlDecode(m.Groups[1].Value)}{(m.Groups[2].Success ? " (gesetzt)" : string.Empty)}").Order(StringComparer.Ordinal);
        return $"„{title}“ Zeilen=[{string.Join(", ", rows)}] Felder=[{string.Join(", ", fields)}] Rollenhaken=[{string.Join(", ", boxes)}]";
    }

    /// <summary>
    /// Die fünf Verwaltungsseiten über den Router der App, in den drei Anmeldeständen: Gast, angemeldet ohne Rolle,
    /// angemeldet mit Rolle. Die App liefert jede Seite fertig aufgebaut aus; ihre Daten liest die Seite dabei über
    /// den SecurityService mit dem Cookie der Anfrage.
    /// </summary>
    public static async Task Pages(AppBackend app, Checks checks)
    {
        var target = (await Accounts.Find(app, Accounts.Annahme))!;
        var accounts = string.Join(", ", (await Accounts.Identity(app, async (users, _) => await users.Users.Select(u => u.UserName!).ToListAsync())).Order(StringComparer.Ordinal));
        var roleNames = await Accounts.RoleNames(app);
        var roles = string.Join(", ", roleNames);
        var ticked = await Accounts.RolesOf(app, Accounts.Annahme);
        var boxes = string.Join(", ", roleNames.Select(name => ticked.Contains(name) ? $"{name} (gesetzt)" : name));
        var pages = new (string Path, string Shows)[]
        {
            ("application-users", $"„Benutzer“ Zeilen=[{accounts}] Felder=[] Rollenhaken=[]"),
            ("application-user/add", $"„Neuer Benutzer“ Zeilen=[] Felder=[Email=] Rollenhaken=[{roles}]"),
            ($"application-user/{target.Id}/edit", $"„{Accounts.Annahme}“ Zeilen=[] Felder=[Email={Accounts.Annahme}] Rollenhaken=[{boxes}]"),
            ("application-roles", $"„Rollen“ Zeilen=[{roles}] Felder=[RoleName=] Rollenhaken=[]"),
            ("application-role/add", "„Neue Rolle“ Zeilen=[] Felder=[RoleName=] Rollenhaken=[]")
        };
        checks.That("P6-K3", "Gegeben für die Seitenaufrufe: Der Bestand hat Konten und Rollen, und annahme@beispiel.de hat mindestens eine Rolle",
            accounts.Contains(Accounts.Orga) && roleNames.Count >= 2 && ticked.Count >= 1, $"Konten=[{accounts}], Rollen=[{roles}], Rollen von {Accounts.Annahme}=[{string.Join(", ", ticked)}]");

        // Gast: Jede Verwaltungsadresse leitet zur Anmeldung und liefert nichts aus der Verwaltung.
        var refused = new List<string>();
        using (var guest = Browser(app))
        {
            foreach (var (path, _) in pages)
            {
                using var response = await guest.GetAsync(path);
                var body = await response.Content.ReadAsStringAsync();
                var location = AppBackend.LocationOf(response);
                var toLogin = response.StatusCode == HttpStatusCode.Redirect && location.EndsWith($"/Account/Login?ReturnUrl={Uri.EscapeDataString("/" + path)}", StringComparison.Ordinal);
                var way = $"{(int)response.StatusCode} {location}";
                var atLogin = false;
                var loginBody = string.Empty;
                if (toLogin)
                {
                    // Der Weg, auf den die App den Gast schickt, endet auf ihrer Anmeldeseite.
                    using var next = await guest.GetAsync(new Uri(location).PathAndQuery.TrimStart('/'));
                    var loginPath = AppBackend.LocationOf(next);
                    way += $" -> {(int)next.StatusCode} {loginPath}";
                    if (next.StatusCode == HttpStatusCode.Redirect && loginPath == $"/Login?redirectUrl={Uri.EscapeDataString("/" + path)}")
                    {
                        using var login = await guest.GetAsync(loginPath.TrimStart('/'));
                        loginBody = await login.Content.ReadAsStringAsync();
                        way += $" -> {(int)login.StatusCode}";
                        // Die Anmeldeseite aus Paket P5: Ihr Formular trägt die Feldnamen der Aktion Account/Login.
                        atLogin = login.StatusCode == HttpStatusCode.OK && loginBody.Contains("name=\"userName\"") && loginBody.Contains("name=\"password\"");
                    }
                }
                if (!atLogin || new[] { body, loginBody }.Any(text => text.Contains("page-title") || text.Contains("ctm-row-title") || text.Contains("beispiel.de")))
                    refused.Add($"/{path}: {way} {Seen(body)}");
            }
        }
        checks.That("P6-K3", "Gast: Der Router der App weist den Aufruf jeder der fünf Verwaltungsseiten ab und leitet zur Anmeldeseite; die Antwort enthält keine Seite, kein Konto und keine Rolle",
            refused.Count == 0, string.Join(" | ", refused));

        // Angemeldet ohne Rolle und angemeldet mit Rolle: Beide bekommen jede Seite, mit denselben Inhalten.
        const string plain = "team-nord-neu@beispiel.de";
        var expected = pages.Select(page => $"/{page.Path}: 200 {page.Shows}").ToList();
        var opened = new List<string>();
        foreach (var (who, entry, withRole) in new[] { (plain, Accounts.EntryOf(Accounts.TeamNord), false), (Accounts.Orga, Accounts.EntryOf(Accounts.Orga), true) })
        {
            var signIn = await app.SignIn(who, entry);
            var holdsRole = (await Accounts.RolesOf(app, who)).Count > 0;
            using var browser = Browser(app, signIn.Cookie);
            var shown = new List<string>();
            foreach (var (path, _) in pages)
            {
                using var response = await browser.GetAsync(path);
                shown.Add($"/{path}: {(int)response.StatusCode} {Seen(await response.Content.ReadAsStringAsync())}{AppBackend.LocationOf(response)}");
            }
            if (!signIn.Ok || holdsRole != withRole || !shown.SequenceEqual(expected)) opened.Add($"{who} (angemeldet={signIn.Ok}, hat Rolle={holdsRole}): {string.Join(" ; ", shown)}");
        }
        checks.That("P6-K3", "Ein angemeldetes Konto ohne Rolle und eines mit Rolle öffnen über den Router der App dieselben fünf Verwaltungsseiten: Benutzerliste mit allen Konten, beide Benutzerformulare mit Rollenhaken, Rollenliste und „Neue Rolle“",
            opened.Count == 0, $"{string.Join(" | ", opened)} -- erwartet: {string.Join(" ; ", expected)}");
    }

    /// <summary>
    /// Die Kontoänderungen mit beiden angemeldeten Konten: Jedes legt über die Seiten der Verwaltung eine Rolle und
    /// einen Benutzer an, ändert dessen Rollen und Passwort und löscht beide wieder. Die Sitzungen der Oberfläche
    /// tragen dabei das Anmelde-Cookie des jeweiligen Kontos; die Endpunkte der App entscheiden über den Zugriff.
    /// </summary>
    public static async Task Changes(IServiceProvider services, AppBackend app, Checks checks)
    {
        const string plain = "team-nord-neu@beispiel.de";
        var accountsBefore = await Accounts.Count(app);
        var rolesBefore = await Accounts.RoleNames(app);
        var done = new List<string>();
        try
        {
            foreach (var (who, entry, withRole, number) in new[] { (plain, Accounts.EntryOf(Accounts.TeamNord), false, 1), (Accounts.Orga, Accounts.EntryOf(Accounts.Orga), true, 2) })
            {
                var holdsRole = (await Accounts.RolesOf(app, who)).Count > 0;
                await app.SignInUi(who, entry);
                var steps = await Manage(services, app, $"verwaltung-{number}@beispiel.de", $"Verwaltung {number}");
                done.Add($"hat Rolle={holdsRole == withRole}; {string.Join(" ; ", steps)}");
            }
        }
        finally
        {
            // Die folgenden Fälle arbeiten wieder als Orga.
            await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        }

        const string expected = "hat Rolle=True; Rolle anlegen: [Rolle angelegt: <Rolle>.] im Bestand=True"
            + " ; Benutzer anlegen: [Benutzer gespeichert: <Konto> (<Rolle>).] zur Liste=True, Rollen=[<Rolle>], Anmeldung=True"
            + " ; Benutzer bearbeiten: [Benutzer gespeichert: <Konto> (Orga).] zur Liste=True, Rollen=[Orga], Anmeldung mit neuem Passwort=True, mit altem=False"
            + " ; Benutzer löschen: [Benutzer gelöscht: <Konto>.] zur Liste=True, Konto fehlt=True, Anmeldung=False"
            + " ; Rolle löschen: [Rolle gelöscht: <Rolle>.] Rolle fehlt=True"
            + " ; Renderfehler=0";
        checks.That("P6-K3", "Ein angemeldetes Konto ohne Rolle und eines mit Rolle nutzen dieselben Verwaltungswege mit demselben Ergebnis: Rolle anlegen, Benutzer mit Rolle anlegen, Rollen und Passwort ändern, Benutzer löschen, Rolle löschen",
            done.Count == 2 && done.All(result => result == expected) && await Accounts.Count(app) == accountsBefore && (await Accounts.RoleNames(app)).SequenceEqual(rolesBefore) && app.UiUser == Accounts.Orga,
            $"{string.Join(" | ", done)} -- erwartet je Konto: {expected}");
    }

    /// <summary>Ein Durchgang durch die Verwaltung über ihre Seiten, mit dem Konto, das gerade für die Oberfläche angemeldet ist.</summary>
    private static async Task<List<string>> Manage(IServiceProvider services, AppBackend app, string account, string role)
    {
        string Neutral(IEnumerable<string> lines) => $"[{string.Join(" | ", lines)}]".Replace(account, "<Konto>").Replace(role, "<Rolle>");
        var steps = new List<string>();
        var renderErrors = 0;

        await using (var session = await RoleList.Open(services))
        {
            await RoleList.Create(session, role);
            steps.Add($"Rolle anlegen: {Neutral(session.StatusLines())} im Bestand={(await Accounts.RoleNames(app)).Contains(role)}");
            renderErrors += session.Errors.Count;
        }

        var first = Accounts.NewEntry();
        await using (var session = await Users.OpenAdd(services))
        {
            await session.Type("Email", account);
            await session.Tick(role, true);
            await session.Type("Password", first);
            await session.Type("ConfirmPassword", first);
            await session.Save(Pilot.Trigger.SaveButton);
            var toList = Users.WentToList(session);
            if (toList) await session.ShowLoaded<ApplicationUsers>();
            steps.Add($"Benutzer anlegen: {Neutral(session.StatusLines())} zur Liste={toList}, Rollen={Neutral(await Accounts.RolesOf(app, account))}, Anmeldung={await Accounts.CanSignIn(app, account, first)}");
            renderErrors += session.Errors.Count;
        }

        var second = Accounts.NewEntry();
        await using (var session = await Users.OpenEdit(services, account))
        {
            await session.Tick(role, false);
            await session.Tick("Orga", true);
            await session.Type("Password", second);
            await session.Type("ConfirmPassword", second);
            await session.Save(Pilot.Trigger.SaveButton);
            var toList = Users.WentToList(session);
            if (toList) await session.ShowLoaded<ApplicationUsers>();
            steps.Add($"Benutzer bearbeiten: {Neutral(session.StatusLines())} zur Liste={toList}, Rollen={Neutral(await Accounts.RolesOf(app, account))}, "
                + $"Anmeldung mit neuem Passwort={await Accounts.CanSignIn(app, account, second)}, mit altem={await Accounts.CanSignIn(app, account, first)}");
            renderErrors += session.Errors.Count;
        }

        await using (var session = await Users.OpenEdit(services, account))
        {
            await session.AskDelete(session.Tree().ById("delete-user")!);
            await session.Answer("confirm-ok", () => session.Nav.Navigations.Count > 0);
            var toList = Users.WentToList(session);
            if (toList) await session.ShowLoaded<ApplicationUsers>();
            steps.Add($"Benutzer löschen: {Neutral(session.StatusLines())} zur Liste={toList}, Konto fehlt={await Accounts.Find(app, account) is null}, Anmeldung={await Accounts.CanSignIn(app, account, second)}");
            renderErrors += session.Errors.Count;
        }

        await using (var session = await RoleList.Open(services))
        {
            await session.AskDelete(RoleList.DeleteButton(session, role));
            await session.Answer("confirm-ok", () => session.StatusLines().Count > 0);
            steps.Add($"Rolle löschen: {Neutral(session.StatusLines())} Rolle fehlt={!(await Accounts.RoleNames(app)).Contains(role)}");
            renderErrors += session.Errors.Count;
        }

        steps.Add($"Renderfehler={renderErrors}");
        return steps;
    }

    /// <summary>Schutzattribute, Routen und Dienste per Reflexion und Quelltext.</summary>
    public static void Sources(Checks checks)
    {
        static bool PlainAuthorize(Type type) => type.GetCustomAttributes<AuthorizeAttribute>().ToList() is [{ Roles: null, Policy: null, AuthenticationSchemes: null }];

        var pages = new[] { typeof(ApplicationUsers), typeof(AddApplicationUser), typeof(EditApplicationUser), typeof(ApplicationRoles), typeof(AddApplicationRole) };
        var routes = pages.SelectMany(p => p.GetCustomAttributes<RouteAttribute>()).Select(r => r.Template).ToList();
        checks.That("P6-K3", "Die fünf Seiten für Benutzer und Rollen behalten ihre Adressen und verlangen die Anmeldung, keine Rolle",
            routes.SequenceEqual(["/application-users", "/application-user/add", "/application-user/{Id}/edit", "/application-roles", "/application-role/add"]) && pages.All(PlainAuthorize), string.Join(", ", routes));
        var controllers = new[] { typeof(ApplicationUsersController), typeof(ApplicationRolesController) };
        var actions = controllers.SelectMany(c => c.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)).ToList();
        checks.That("P6-K3", "Die Identity-Endpunkte behalten ihre Adressen und ihr Schutzattribut: Anmeldung verlangt, keine Rolle, keine Ausnahme an einer Aktion",
            controllers.All(PlainAuthorize) && controllers.Select(c => c.GetCustomAttributes<Microsoft.AspNetCore.Mvc.RouteAttribute>().Single().Template).SequenceEqual(["odata/Identity/ApplicationUsers", "odata/Identity/ApplicationRoles"])
            && actions.Count == 8 && actions.All(a => !a.GetCustomAttributes<AuthorizeAttribute>().Any() && !a.GetCustomAttributes<AllowAnonymousAttribute>().Any()), string.Join(", ", actions.Select(a => $"{a.DeclaringType!.Name}.{a.Name}")));

        var folder = Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "Components", "Pages");
        var sources = new[] { "ApplicationUsers.razor", "ApplicationUserForm.razor", "ApplicationRoles.razor", "NewRoleForm.razor" }.ToDictionary(file => file, file => File.ReadAllText(Path.Combine(folder, file)));
        var direct = sources.Where(s => !s.Value.Contains("SecurityService Security") || Regex.IsMatch(s.Value, @"UserManager|RoleManager|IdentityDbContext|IsInRole|AuthorizeView|Authorize\s*\(")).Select(s => s.Key).ToList();
        checks.That("P6-K3", "Die Seiten arbeiten weiter über den SecurityService und seine Endpunkte; sie greifen nicht selbst auf den Identity-Speicher zu und prüfen keine Rolle",
            direct.Count == 0 && typeof(SecurityService).GetMethods().Select(m => m.Name).Intersect(["GetUsers", "GetUserById", "CreateUser", "UpdateUser", "DeleteUser", "GetRoles", "CreateRole", "DeleteRole"]).Count() == 8,
            string.Join(", ", direct));
    }
}

/// <summary>P6-K4: die gemeinsamen Regeln für Bedienung (G1) an den vier Seiten des Pakets.</summary>
static class Operability
{
    public static async Task Pages(IServiceProvider services, AppBackend app, Checks checks)
    {
        var used = new HashSet<string>();
        var unstyled = new List<string>();
        var tabIndexes = new List<string>();
        var textButtons = new List<string>();
        var problems = new List<string>();
        var grids = 0;

        async Task Inspect<TPage>(string name, UiSession session, bool form)
        {
            Frame.CollectControls(session, used, unstyled, tabIndexes, textButtons);
            var page = session.PageNode<TPage>();
            problems.AddRange(Markup.FieldsWithoutLabel(page).Select(field => $"{name}: Feld {field} ohne Beschriftung"));
            grids += session.Tree().All(n => n.Component is not null && n.Component.GetType().Name.StartsWith("RadzenDataGrid", StringComparison.Ordinal)).Count();
            foreach (var row in page.All(n => n.Name == "tr").Where(tr => tr.Events.Count > 0)) problems.Add($"{name}: Zeile mit Ereignis {string.Join(", ", row.Events.Keys)}");
            if (page.All(n => n.Events.ContainsKey("ondblclick")).Any()) problems.Add($"{name}: Doppelklick");

            foreach (var table in page.All(n => n.Name == "table"))
            {
                var caption = table.All(n => n.Name == "caption").SingleOrDefault();
                if (!table.HasClass("ctm-table") || caption is null || !caption.HasClass("ctm-sr-only") || caption.Text().Trim().Length == 0) problems.Add($"{name}: Tabelle ohne unsichtbare Beschriftung");
                if (table.All(n => n.Name == "thead").Count() != 1 || table.All(n => n.Name == "th").Any(th => th.Attr("scope") != "col")) problems.Add($"{name}: Tabelle ohne Überschriftzeile");
                if (table.All(n => n.Name == "td" && !n.HasClass("title-cell") && !n.HasClass("action-cell")).Any(td => string.IsNullOrEmpty(td.Attr("data-label")))) problems.Add($"{name}: Zelle ohne data-label");
            }
            if (!form && page.All(n => n.Name == "table").Count() != 1) problems.Add($"{name}: keine Tabelle");

            if (form)
            {
                var group = page.All(n => n.Name == "fieldset" && n.All(c => c.Name == "legend" && c.Text().Trim() == "Rollen").Any()).SingleOrDefault();
                var boxes = page.All(n => n.Name == "input" && n.Attr("type") == "checkbox").ToList();
                if (group is null || boxes.Count != 2 || boxes.Any(box => !group.All(n => n == box).Any()) || group.All(n => n.HasClass("ctm-check-list")).Count() != 1) problems.Add($"{name}: Checkboxen nicht in der Gruppe „Rollen“");
                var bar = page.All(n => n.HasClass("ctm-form-actions") && n.HasClass("sticky")).SingleOrDefault();
                if (bar is null || bar.All(n => n.Name == "button" && n.Attr("type") == "submit" && n.Text().Trim() == "Speichern").Count() != 1) problems.Add($"{name}: keine klebende Speicherleiste");
            }
            if (session.Errors.Count > 0) problems.Add($"{name}: {session.ErrorText}");
        }

        await using (var list = await Users.OpenList(services)) await Inspect<ApplicationUsers>("Benutzerliste", list, form: false);
        await using (var add = await Users.OpenAdd(services))
        {
            // Mit Fehlerliste, damit auch ihre Textschaltflächen geprüft sind.
            await add.Save(Pilot.Trigger.SaveButton);
            await Inspect<AddApplicationUser>("Neuer Benutzer", add, form: true);
        }
        await using (var edit = await Users.OpenEdit(services, Accounts.Orga)) await Inspect<EditApplicationUser>("Benutzer bearbeiten", edit, form: true);
        await using (var roles = await RoleList.Open(services))
        {
            await roles.Type("RoleName", "Orga");
            await roles.Submit("ctm-form");
            await Inspect<ApplicationRoles>("Rollen", roles, form: false);
            var count = roles.Tree().All(n => n.Name == "td" && n.Attr("data-label") == "Benutzer").ToList();
            checks.That("P6-K4", "Rollenliste: Die Zahl der Benutzer steht in einer Zahlenspalte", count.Count == 2 && count.All(td => td.HasClass("num"))
                && roles.Tree().All(n => n.Name == "th" && n.Text().Trim() == "Benutzer").Single().HasClass("num"), $"Zellen={count.Count}");
        }

        checks.That("P6-K4", "Benutzerliste, beide Benutzerformulare und Rollenseite: Jede Schaltfläche nutzt eine Klasse mit Mindesthöhe, alle verwendeten Klassen sind mindestens 44 Pixel hoch",
            unstyled.Count == 0 && Rules.ButtonClassesBelow44(used).Count == 0 && used.IsSupersetOf(["ctm-btn primary", "ctm-btn small", "ctm-btn danger small", "ctm-btn danger", "ctm-btn ghost", "ctm-link-btn"])
            && textButtons.Contains("E-Mail: Bitte E-Mail angeben.") && textButtons.Contains("Neue Rolle: Diese Rolle gibt es schon."), $"{string.Join(" | ", unstyled)} {string.Join(" | ", Rules.ButtonClassesBelow44(used))} [{string.Join(", ", used)}]");
        checks.That("P6-K4", "Benutzerliste, beide Benutzerformulare und Rollenseite: kein positives tabindex, die Tab-Reihenfolge folgt der Seite", tabIndexes.Count == 0, string.Join(", ", tabIndexes));
        checks.That("P6-K4", "Jedes Feld und jede Rollen-Checkbox hat eine verknüpfte Beschriftung, die Checkboxen stehen in der benannten Gruppe „Rollen“, beide Listen sind Tabellen mit Überschriftzeile, unsichtbarer Beschriftung und data-label, die Formulare nutzen die klebende Speicherleiste",
            problems.Count == 0, string.Join(" | ", problems));
        checks.That("P6-K4", "Kein Radzen-Datengitter, kein Zeilenklick und kein Doppelklick mehr auf den Seiten für Benutzer und Rollen", grids == 0 && !problems.Any(p => p.Contains("Ereignis") || p.Contains("Doppelklick")), $"Datengitter={grids}");
    }
}

/// <summary>Regeln ohne Oberfläche: Listenauswahl, Formularmodell, Exportvertrag und Stylesheet.</summary>
static class Rules
{
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "ChristmasTreeManager.sln"))) return dir.FullName;
        }
        throw new InvalidOperationException("Bitte aus dem Repository-Wurzelverzeichnis aufrufen.");
    }

    private static PickupRow Row(string id, string customer, string street, uint number, string postfix = "", int day = 10, int minute = 0, string phone = "", string comment = "", string? tourId = "nord", string point = "p1") => new()
    {
        Id = id,
        Customer = customer,
        StreetName = street,
        Housenumber = number,
        HousenumberPostfix = postfix,
        Phone = phone,
        Comment = comment,
        RegistrationDate = new DateTime(2026, 12, day, 0, 0, 0, DateTimeKind.Utc),
        CreatedAt = new DateTime(2026, 12, 1, 8, minute, 0, DateTimeKind.Utc),
        RegistrationPointId = point,
        RegistrationPointName = point,
        CollectionTourId = tourId,
        CollectionTourName = tourId
    };

    /// <summary>Die Klasse der Listenauswahl direkt: Suchfelder, kombinierte Filter, drei Sortierungen.</summary>
    public static void Selection(Checks checks)
    {
        var rows = new List<PickupRow>
        {
            Row("a", "Lea Probe", "Ahornweg", 3, phone: "0151 0000 0003", day: 5, minute: 1),
            Row("b", "Erika Beispiel", "Ahornweg", 7, "b", day: 12, minute: 2),
            Row("c", "Karl Test", "Birkenallee", 21, phone: "0151 0000 0021", day: 10, minute: 3, tourId: "sued", point: "p2"),
            Row("d", "Otto Ohnetour", "Lindenstraße", 4, comment: "Baum liegt vor dem Gartentor", day: 10, minute: 4, tourId: null),
            Row("e", "Özlem Übung", "Ahornweg", 12, day: 10, minute: 5, point: "p2")
        };
        string Found(PickupListCriteria criteria) => string.Join(",", PickupListSelection.Apply(rows, criteria).Select(r => r.Id));

        checks.That("P1-K4", "Auswahl: Suche über Name, Straße mit Hausnummer und Zusatz, Telefon und Kommentar",
            Found(new() { SearchText = "karl" }) == "c" && Found(new() { SearchText = "Ahornweg 7b" }) == "b" && Found(new() { SearchText = "0003" }) == "a" && Found(new() { SearchText = "Gartentor" }) == "d",
            $"{Found(new() { SearchText = "karl" })} | {Found(new() { SearchText = "Ahornweg 7b" })} | {Found(new() { SearchText = "0003" })} | {Found(new() { SearchText = "Gartentor" })}");
        checks.That("P1-K4", "Auswahl: Jedes Wort muss vorkommen, ohne Unterschied zwischen Groß- und Kleinschreibung",
            Found(new() { SearchText = "  erika   AHORNWEG " }) == "b" && Found(new() { SearchText = "erika birkenallee" }) == "" && Found(new() { SearchText = "Ahornweg 3" }) == "a",
            $"{Found(new() { SearchText = "  erika   AHORNWEG " })} | {Found(new() { SearchText = "erika birkenallee" })} | {Found(new() { SearchText = "Ahornweg 3" })}");
        checks.That("P1-K4", "Auswahl: Ein Name mit Umlaut am Anfang wird kleingeschrieben gefunden", Found(new() { SearchText = "özlem übung" }) == "e", Found(new() { SearchText = "özlem übung" }));
        checks.That("P1-K4", "Auswahl: Suchtext ist Daten, auch mit Anführungszeichen, Klammern und or",
            Found(new() { SearchText = "\"Erika' (or) \"x\" or 1 eq 1" }) == "" && Found(new() { SearchText = "   " }) == Found(new()), Found(new() { SearchText = "\"Erika' (or)" }));
        checks.That("P1-K4", "Auswahl: Filter für Annahmestelle, Tour und „Ohne Tour“, kombinierbar mit der Suche",
            Found(new() { RegistrationPointId = "p2", Sort = PickupSort.NameAscending }) == "c,e" && Found(new() { CollectionTourId = "nord", Sort = PickupSort.NameAscending }) == "b,a,e"
            && Found(new() { WithoutTour = true }) == "d" && Found(new() { CollectionTourId = "nord", RegistrationPointId = "p2" }) == "e" && Found(new() { CollectionTourId = "nord", SearchText = "ahornweg 7" }) == "b",
            $"{Found(new() { RegistrationPointId = "p2", Sort = PickupSort.NameAscending })} | {Found(new() { CollectionTourId = "nord", Sort = PickupSort.NameAscending })} | {Found(new() { WithoutTour = true })}");
        checks.That("P1-K4", "Auswahl: „Neueste zuerst“ nach Kalendertag absteigend, bei gleichem Tag die zuletzt erfasste zuerst", Found(new()) == "b,e,d,c,a", Found(new()));
        checks.That("P1-K4", "Auswahl: „Name A–Z“ in deutscher Sortierung, Umlaute bei ihrem Grundbuchstaben", Found(new() { Sort = PickupSort.NameAscending }) == "b,c,a,d,e", Found(new() { Sort = PickupSort.NameAscending }));
        checks.That("P1-K4", "Auswahl: „Straße und Hausnummer“ mit Hausnummer als Zahl: 3, 7b, 12", Found(new() { Sort = PickupSort.StreetAndHousenumber }) == "a,b,e,c,d", Found(new() { Sort = PickupSort.StreetAndHousenumber }));

        var ties = new List<PickupRow>
        {
            Row("z", "Zora Zuletzt", "Ulmenweg", 7, "b", minute: 9), Row("y", "Ärmel Anton", "Ulmenweg", 7, "a", minute: 8), Row("x", "Anton Erst", "Ulmenweg", 7, minute: 7),
            Row("w", "Anton Erst", "Ulmenweg", 7, minute: 6), Row("v", "Anton Erst", "Ulmenweg", 7, minute: 6)
        };
        string Ordered(PickupSort sort) => string.Join(",", PickupListSelection.Apply(ties, new() { Sort = sort }).Select(r => r.Id));
        checks.That("P1-K4", "Auswahl: Die Reihenfolge ist bei Gleichstand vollständig bestimmt, der letzte Schlüssel ist die ID",
            Ordered(PickupSort.NewestFirst) == "z,y,x,v,w" && Ordered(PickupSort.NameAscending) == "v,w,x,y,z" && Ordered(PickupSort.StreetAndHousenumber) == "v,w,x,y,z",
            $"{Ordered(PickupSort.NewestFirst)} | {Ordered(PickupSort.NameAscending)} | {Ordered(PickupSort.StreetAndHousenumber)}");
        checks.That("P1-K4", "Auswahl: Die Kriterien kennen „gefiltert“ nur für Suche und Filter, nicht für die Sortierung",
            !new PickupListCriteria { Sort = PickupSort.NameAscending }.IsFiltered && new PickupListCriteria { WithoutTour = true }.IsFiltered && new PickupListCriteria { SearchText = "x" }.IsFiltered, "IsFiltered weicht ab");
    }

    /// <summary>Das Formularmodell: vollständiges Einlesen der Pflichtzahlen und das Anmeldedatum als UTC-Kalendertag.</summary>
    public static void FormModel(Checks checks)
    {
        PickupForm Valid() => new() { RegistrationDate = new DateTime(2026, 12, 12), RegistrationPointId = "p", Customer = " Erika Beispiel ", StreetId = "s", Housenumber = " 7 ", HousenumberPostfix = " b ", TreeCount = "2", Donation = "12,50" };
        string? Message(PickupForm form, string field)
        {
            var ok = form.TryCreateRegistration(out var registration, out var errors);
            return ok || registration is not null ? null : errors.SingleOrDefault(e => e.Field == field)?.Message;
        }
        PickupForm With(Action<PickupForm> change) { var form = Valid(); change(form); return form; }

        var problems = new List<string>();
        foreach (var text in new[] { "-1", "7b", "0", "4294967296", "99999999999999999999", "1,5", "１２" })
            if (Message(With(f => f.Housenumber = text), "Housenumber") != "Bitte nur die Zahl angeben. Buchstaben wie „b“ gehören in „Zusatz“.") problems.Add($"Hausnummer „{text}“");
        foreach (var text in new[] { "-1", "zwei", "4294967296", "1,5", "2 Stück" })
            if (Message(With(f => f.TreeCount = text), "TreeCount") != "Bitte die Anzahl der Bäume als ganze Zahl angeben.") problems.Add($"Bäume „{text}“");
        foreach (var text in new[] { "-5", "zwölf", "1.234,50", "12,505", "12,", "99999999999999999999", "1e5" })
            if (Message(With(f => f.Donation = text), "Donation") != "Bitte den Betrag als Zahl angeben, zum Beispiel 12,50.") problems.Add($"Betrag „{text}“");
        if (Message(With(f => f.Housenumber = "   "), "Housenumber") != "Bitte Hausnummer angeben.") problems.Add("Hausnummer nur Leerzeichen");
        if (Message(With(f => f.TreeCount = "   "), "TreeCount") != "Bitte Anzahl der Bäume angeben.") problems.Add("Bäume nur Leerzeichen");
        if (Message(With(f => f.Donation = "   "), "Donation") != "Bitte Betrag angeben.") problems.Add("Betrag nur Leerzeichen");
        if (Message(With(f => f.Customer = "   "), "Customer") != "Bitte Namen angeben.") problems.Add("Name nur Leerzeichen");
        checks.That("P1-K2", "Formularmodell: „-1“, „7b“, Zahlen über dem Wertebereich und Leerzeichen ergeben eine deutsche Feldmeldung, nie eine Ausnahme und nie eine Abholung", problems.Count == 0, string.Join(", ", problems));

        var created = Valid().TryCreateRegistration(out var pickup, out var none);
        checks.That("P1-K2", "Formularmodell: Gültige Eingaben ergeben die Abholung mit Betrag 12,5 und ohne Leerraum",
            created && none.Count == 0 && pickup!.Customer == "Erika Beispiel" && pickup.Housenumber == 7 && pickup.HousenumberPostfix == "b" && pickup.TreeCount == 2 && pickup.Donation == 12.5 && pickup.Id is null,
            pickup is null ? "keine Abholung" : $"{pickup.Customer} {pickup.Housenumber}{pickup.HousenumberPostfix} {pickup.TreeCount} {pickup.Donation}");
        var amounts = new[] { ("20", 20.0), ("12.5", 12.5), ("0,5", 0.5), ("7,50 €", 7.5), ("0", 0.0) }.Where(a => !(PickupForm.TryParseAmount(a.Item1, out var value) && value == a.Item2)).Select(a => a.Item1).ToList();
        checks.That("P1-K2", "Formularmodell: Beträge mit Komma, Punkt oder Eurozeichen werden unabhängig von der Kultur des Rechners gelesen", amounts.Count == 0 && CultureInfo.CurrentCulture.Equals(CultureInfo.InvariantCulture), string.Join(", ", amounts));

        var day = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        var next = Valid().NextEntry();
        var initial = PickupForm.CreateDefault(new DateTime(2026, 12, 12, 23, 30, 0, DateTimeKind.Utc), "p");
        checks.That("P1-K2", "Formularmodell: Das Anmeldedatum wird als UTC-Kalendertag abgebildet, auch die Vorgabe und der nach „Speichern & neu“ übernommene Wert",
            pickup is not null && pickup.RegistrationDate == day && pickup.RegistrationDate.Kind == DateTimeKind.Utc && next.RegistrationDate == day && next.RegistrationDate!.Value.Kind == DateTimeKind.Utc
            && initial.RegistrationDate == day && initial.RegistrationDate!.Value.Kind == DateTimeKind.Utc,
            $"{pickup?.RegistrationDate:O} ({pickup?.RegistrationDate.Kind}) | {next.RegistrationDate:O} | {initial.RegistrationDate:O}");
        checks.That("P1-K2", "Formularmodell: Das Folgeformular behält Datum und Annahmestelle, Anzahl Bäume steht wieder auf 1 und Betrag auf 3, alles andere ist leer",
            next.RegistrationPointId == "p" && next.TreeCount == "1" && next.Donation == "3"
            && new[] { next.Customer, next.StreetId, next.Housenumber, next.HousenumberPostfix, next.Phone, next.Mail, next.Comment }.All(text => text == ""),
            $"Annahmestelle='{next.RegistrationPointId}' Bäume='{next.TreeCount}' Betrag='{next.Donation}' Name='{next.Customer}' Straße='{next.StreetId}' Hausnummer='{next.Housenumber}'");
        var initialComplete = initial.TryCreateRegistration(out _, out var initialMissing);
        checks.That("P1-K2", "Formularmodell: Das neue Formular ist mit 1 Baum und 3 Euro vorbelegt; es fehlen nur Name, Straße und Hausnummer",
            initial.RegistrationPointId == "p" && initial.TreeCount == "1" && initial.Donation == "3"
            && new[] { initial.Customer, initial.StreetId, initial.Housenumber, initial.HousenumberPostfix, initial.Phone, initial.Mail, initial.Comment }.All(text => text == "")
            && !initialComplete && initialMissing.Select(e => e.Field).SequenceEqual(["Customer", "StreetId", "Housenumber"]),
            $"Bäume='{initial.TreeCount}' Betrag='{initial.Donation}' fehlend=[{string.Join(", ", initialMissing.Select(e => e.Field))}]");

        var message = StatusMessage.ForSavedPickup(Row("a", "Erika Beispiel", "Ahornweg", 7, "b", tourId: "tour nord/1") with { CollectionTourName = "Tour Nord" });
        var warning = StatusMessage.ForSavedPickup(Row("a", "Otto Ohnetour", "Lindenstraße", 4, tourId: null) with { CollectionTourName = null });
        checks.That("P1-K3", "Statusmeldung: Text, Art und Linkziel für eine Straße mit und ohne Sammeltour",
            message == new StatusMessage(StatusKind.Ok, "Abholung gespeichert: Erika Beispiel, Ahornweg 7b. Sie steht auf Tour Nord.", "Tour Nord öffnen", "collection-tours/tour%20nord%2F1/registrations")
            && warning == new StatusMessage(StatusKind.Warning, "Abholung gespeichert: Otto Ohnetour, Lindenstraße 4. Achtung: Lindenstraße gehört noch zu keiner Sammeltour.", "Straße einer Tour zuordnen", "streets"),
            $"{message} | {warning}");
    }

    /// <summary>Das Modell Registration ist der Vertrag der CSV- und Excel-Exporte und bleibt unverändert.</summary>
    public static void ExportContract(Checks checks)
    {
        var columns = string.Join(",", ExportService.GetProperties(typeof(Registration)).Select(p => p.Key));
        checks.That("P1-K8", "Der Export der Abholungen behält genau die 20 Spalten in ihrer Reihenfolge",
            columns == "Id,RegistrationPointId,RegistrationPointName,RegistrationDate,Customer,StreetId,Street,Housenumber,HousenumberPostfix,DisplayHousenumber,Phone,Mail,TreeCount,Donation,Comment,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt,ContinueToNew",
            columns);
    }

    private static List<(string Selector, string Body)> StyleRules(string css) =>
        Regex.Matches(Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline), @"([^{}]+)\{([^{}]*)\}")
            .Select(m => (Regex.Replace(m.Groups[1].Value, @"\s+", " ").Trim(), Regex.Replace(m.Groups[2].Value, @"\s+", " ").Trim())).ToList();

    /// <summary>Die Regeln des Arbeitsrahmens und der neuen Seiten, ohne die übernommenen Grundregeln davor.</summary>
    private static string FrameStyles()
    {
        var css = File.ReadAllText(Path.Combine(RepositoryRoot, "src", "ChristmasTreeManager", "wwwroot", "css", "site.css"));
        return css[css.IndexOf("\n/* Eigenes Thema", css.IndexOf("Arbeitsrahmen und neue Seiten", StringComparison.Ordinal), StringComparison.Ordinal)..];
    }

    /// <summary>Jede Regel, die eine der verwendeten Klassen nennt, lässt die Schaltfläche mindestens 44 Pixel hoch.</summary>
    public static List<string> ButtonClassesBelow44(IEnumerable<string> usedClassCombinations)
    {
        var rules = StyleRules(FrameStyles());
        var small = new List<string>();
        foreach (var combination in usedClassCombinations)
        {
            var heights = combination.Split(' ')
                .SelectMany(c => rules.Where(r => Regex.IsMatch(r.Selector, $@"\.{Regex.Escape(c)}(?![\w-])")))
                .SelectMany(r => Regex.Matches(r.Body, @"(?<![\w-])min-height:\s*(\d+)px").Select(m => (r.Selector, Height: int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)))).ToList();
            if (heights.Count == 0) small.Add($"{combination}: keine Mindesthöhe");
            small.AddRange(heights.Where(h => h.Height < 44).Select(h => $"{combination}: {h.Selector} {h.Height}px"));
        }
        return small;
    }

    /// <summary>Die Regeln des Stylesheets für Benutzer und Rollen (Paket P6); die Begrenzung auf den Rahmen prüft <see cref="Stylesheet"/> für alle Regeln.</summary>
    public static void AccountStyles(Checks checks)
    {
        var rules = StyleRules(FrameStyles());
        string Body(string selector) => string.Join(" ", rules.Where(r => r.Selector == selector).Select(r => r.Body));
        checks.That("P6-K4", "Stylesheet: Die Zeile einer Rollen-Checkbox ist mindestens 44 Pixel hoch, die Checkbox selbst 20 Pixel; die Regel gilt nur im Rahmen",
            Regex.IsMatch(Body(".ctm-check-list label"), @"(?<![\w-])min-height:\s*44px") && Body(".ctm-check-list input").Contains("width: 20px") && Body(".ctm-check-list input").Contains("height: 20px")
            && rules.Where(r => r.Selector.Contains("check-list")).All(r => r.Selector.StartsWith(".ctm-", StringComparison.Ordinal)), Body(".ctm-check-list label"));
        checks.That("P6-K4", "Stylesheet: Das Benutzerformular steht ohne Seitenspalte, die Schaltflächen der Rückfrage stehen rechts",
            Body(".ctm-form-layout.single").Contains("grid-template-columns: minmax(0, 720px)") && Body(".ctm-confirm .ctm-form-actions").Contains("justify-content: flex-end"), Body(".ctm-form-layout.single"));
    }

    /// <summary>Text der Regel mit genau diesem Selektor im Stylesheet des Rahmens; mit <paramref name="phone"/> aus dem Abschnitt für das Smartphone.</summary>
    public static string StyleBody(string selector, bool phone = false)
    {
        var css = FrameStyles();
        var block = Regex.Match(css, @"@media \(max-width: 820px\) \{(.*?)\n\}", RegexOptions.Singleline);
        var rules = StyleRules(phone ? block.Groups[1].Value : css.Remove(block.Index, block.Length));
        return string.Join(" ", rules.Where(rule => rule.Selector == selector).Select(rule => rule.Body));
    }

    public static void Stylesheet(Checks checks)
    {
        var css = FrameStyles();
        var phone = Regex.Match(css, @"@media \(max-width: 820px\) \{(.*?)\n\}", RegexOptions.Singleline);
        // Regeln für alle Breiten und, getrennt davon, die Regeln für das Smartphone.
        var rules = StyleRules(css.Remove(phone.Index, phone.Length));
        var phoneRules = StyleRules(phone.Groups[1].Value);
        string Body(List<(string Selector, string Body)> list, string selector) => string.Join(" ", list.Where(r => r.Selector == selector).Select(r => r.Body));
        int MinHeight(string selector) => Regex.Match(Body(rules, selector), @"min-height:\s*(\d+)px") is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;

        checks.That("P1-K8", "Stylesheet: Ein blauer Fokusrahmen ist im ganzen Rahmen sichtbar", Regex.IsMatch(Body(rules, ".ctm-app :focus-visible"), @"outline:\s*3px solid var\(--ctm-focus\)") && Body(rules, ".ctm-app").Contains("--ctm-focus: #1d4ed8"), Body(rules, ".ctm-app :focus-visible"));
        var targets = new[] { ".ctm-btn", ".ctm-btn.small", ".ctm-link-btn", ".ctm-nav-link", ".ctm-field input, .ctm-field select, .ctm-field textarea", ".ctm-menu a, .ctm-menu button", ".ctm-more summary", ".ctm-task", ".ctm-brand" };
        var low = targets.Where(t => MinHeight(t) < 44).Select(t => $"{t}: {MinHeight(t)}px").ToList();
        if (!Regex.IsMatch(Body(phoneRules, ".ctm-tabbar a"), @"min-height:\s*56px")) low.Add(".ctm-tabbar a");
        checks.That("P1-K8", "Stylesheet: Schaltflächen, Menüeinträge und Felder sind mindestens 44 Pixel hoch", low.Count == 0, string.Join(" | ", low));
        // Das eigene Radzen-Thema gilt nur auf Seiten mit der Klasse des Rahmens; alle anderen Regeln beginnen mit einer Klasse des Rahmens.
        const string ThemeScope = ":root:has(.ctm-app)";
        var unscoped = rules.Concat(phoneRules).Where(r => r.Selector != ThemeScope && !r.Selector.Split(',').All(s => s.Trim().StartsWith(".ctm-"))).Select(r => r.Selector).ToList();
        checks.That("P1-K8", "Stylesheet: Die projektspezifischen Regeln beginnen mit einer Klasse des Rahmens; das eigene Thema gilt nur auf Seiten mit der Rahmenklasse, seit P5 auch auf der Anmeldung",
            phone.Success && unscoped.Count == 0 && Body(rules, ThemeScope).Contains("--rz-primary: #b91e12"), string.Join(" | ", unscoped));

        checks.That("P1-K1", "Stylesheet: Menü links am Desktop, am Smartphone ausgeblendet zugunsten der festen Navigation unten",
            Body(rules, ".ctm-shell").Contains("grid-template-columns: 248px minmax(0, 1fr)") && Body(rules, ".ctm-tabbar") == "display: none;" && Body(phoneRules, ".ctm-sidebar") == "display: none;"
            && Body(phoneRules, ".ctm-tabbar").Contains("position: fixed") && Body(phoneRules, ".ctm-tabbar").Contains("bottom: 0"), Body(phoneRules, ".ctm-tabbar"));
        checks.That("P1-K1", "Stylesheet: Am Smartphone zeigt „Abholung erfassen“ oben nur das Symbol", Body(rules, ".ctm-topbar .ctm-brand, .ctm-topbar .ctm-top-cta") == "display: none;"
            && Body(phoneRules, ".ctm-topbar .ctm-top-cta").Contains("display: inline-flex") && Body(phoneRules, ".ctm-topbar .ctm-cta-text").Contains("clip: rect(0 0 0 0)"), Body(phoneRules, ".ctm-topbar .ctm-cta-text"));
        checks.That("P1-K8", "Stylesheet: Der Inhalt hat am Smartphone unten Abstand für die feste Navigation samt Sicherheitsabstand des Geräts",
            Body(phoneRules, ".ctm-main").Contains("calc(88px + env(safe-area-inset-bottom))") && Body(phoneRules, ".ctm-tabbar").Contains("calc(4px + env(safe-area-inset-bottom))"), Body(phoneRules, ".ctm-main"));
        checks.That("P1-K8", "Stylesheet: Die Speicherleiste klebt über der unteren Navigation",
            Body(phoneRules, ".ctm-form-actions.sticky").Contains("position: sticky") && Body(phoneRules, ".ctm-form-actions.sticky").Contains("bottom: calc(65px + env(safe-area-inset-bottom))"), Body(phoneRules, ".ctm-form-actions.sticky"));
        var layers = Regex.Matches(css, @"(?<!-)z-index:\s*(\d+)").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        checks.That("P1-K8", "Stylesheet: Radzen-Dialoge und -Meldungen liegen über unterer Navigation und Speicherleiste",
            Body(rules, ":root:has(.ctm-app)").Contains("--rz-dialog-zindex: 1001") && Body(phoneRules, ".ctm-tabbar").Contains("z-index: 5") && Body(phoneRules, ".ctm-form-actions.sticky").Contains("z-index: 4") && layers.Count > 0 && layers.Max() < 1001,
            $"z-index: {string.Join(", ", layers)}");
        checks.That("P1-K8", "Stylesheet: Tabellen werden am Smartphone zu Karten, „Bearbeiten“ und „Löschen“ stehen getrennt untereinander",
            Body(phoneRules, ".ctm-table thead") == "display: none;" && Body(phoneRules, ".ctm-table td[data-label]::before").Contains("content: attr(data-label)")
            && Body(phoneRules, ".ctm-row-actions").Contains("flex-direction: column") && Body(phoneRules, ".ctm-row-actions").Contains("gap: 12px") && Body(phoneRules, ".ctm-row-actions .ctm-btn").Contains("width: 100%"),
            Body(phoneRules, ".ctm-row-actions"));
        checks.That("P1-K8", "Stylesheet: Aktionsschrift mit Systemschrift als Ersatz in 16 Pixel, gleich breite Ziffern in Zahlenspalten und Feldern",
            Body(rules, ".ctm-app").Contains("font-size: 16px") && Body(rules, ":root:has(.ctm-app)").Contains("--rz-text-font-family: \"Nunito Sans\", system-ui") && Body(rules, ".ctm-table .num").Contains("tabular-nums"), Body(rules, ".ctm-table .num"));
    }

    /// <summary>P5: Die Anmeldekarte erbt die Regeln des Rahmens; ihre Links sind hoch genug, und die Karte passt sich dem Smartphone an.</summary>
    public static void AccountStylesheet(Checks checks)
    {
        var css = FrameStyles();
        var phone = Regex.Match(css, @"@media \(max-width: 820px\) \{(.*?)\n\}", RegexOptions.Singleline);
        var rules = StyleRules(css.Remove(phone.Index, phone.Length));
        var phoneRules = StyleRules(phone.Groups[1].Value);
        string Body(List<(string Selector, string Body)> list, string selector) => string.Join(" ", list.Where(r => r.Selector == selector).Select(r => r.Body));
        var sizing = rules.Where(r => r.Body == "box-sizing: border-box;").Select(r => r.Selector).FirstOrDefault() ?? string.Empty;

        checks.That("P5-K5", "Stylesheet: Die Regel zur Größenberechnung gilt auch für die Anmeldekarte; Farben, Schriftgröße und Fokusrahmen kommen von der Klasse des Rahmens",
            sizing.Split(',').Select(x => x.Trim()).Intersect([".ctm-login", ".ctm-login [class*=\"ctm-\"]"]).Count() == 2 && Body(rules, ".ctm-app").Contains("font-size: 16px")
            && Regex.IsMatch(Body(rules, ".ctm-app :focus-visible"), @"outline:\s*3px solid var\(--ctm-focus\)"), sizing);
        checks.That("P5-K5", "Stylesheet: „Passwort vergessen?“, „Konto registrieren“ und „Zur Anmeldung“ sind mindestens 44 Pixel hoch",
            Regex.Match(Body(rules, ".ctm-login-links a, .ctm-login-back"), @"min-height:\s*(\d+)px") is { Success: true } height && int.Parse(height.Groups[1].Value, CultureInfo.InvariantCulture) >= 44, Body(rules, ".ctm-login-links a, .ctm-login-back"));
        checks.That("P5-K5", "Stylesheet: Die Anmeldekarte ist höchstens 440 Pixel breit und füllt schmale Flächen; am Smartphone rücken Rand und Innenabstand zusammen, das Profil zeigt E-Mail und Rollen untereinander",
            Body(rules, ".ctm-login-card").Contains("width: min(440px, 100%)") && Body(rules, ".ctm-login").Contains("min-height: 100vh") && Body(phoneRules, ".ctm-login").Contains("padding: 16px 12px")
            && Body(phoneRules, ".ctm-login-card").Contains("padding: 20px 16px") && Body(phoneRules, ".ctm-facts").Contains("grid-template-columns: minmax(0, 1fr)"), Body(phoneRules, ".ctm-login-card"));
    }
}

/// <summary>Testkonfiguration nach G5: ein Test-Postfach statt echtem E-Mail-Versand.</summary>
static class Mail
{
    private const string ProbeSubject = "CTM-Testnachricht";
    private const string ProbeRecipient = "orga@beispiel.de";

    /// <summary>Sendet eine Probenachricht mit den Einstellungen und dem Client, die auch die App verwendet (AccountController.SendEmailAsync).</summary>
    public static async Task MailboxReceivesWhatTheAppSettingsSend(IServiceProvider services, Checks checks, TestMailbox mailbox)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var host = configuration.GetValue<string>("Smtp:Host");
        var port = configuration.GetValue<int>("Smtp:Port");
        var ssl = configuration.GetValue<bool>("Smtp:Ssl");
        var user = configuration.GetValue<string>("Smtp:User");
        checks.That("P1-K8", "Testkonfiguration: Die Mail-Einstellungen des Stores zeigen auf das Test-Postfach an der Loopback-Adresse, nicht auf einen Mailserver",
            IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address) && port == mailbox.Port && !ssl && user == TestMailbox.Sender, $"Host={host}, Port={port}, Ssl={ssl}, User={user}");

        using var message = new MailMessage { From = new MailAddress(user!), Subject = ProbeSubject, Body = "<p>Probe</p>", IsBodyHtml = true, BodyEncoding = Encoding.UTF8, SubjectEncoding = Encoding.UTF8 };
        message.To.Add(ProbeRecipient);
        using (var client = new SmtpClient(host) { UseDefaultCredentials = false, EnableSsl = ssl, Port = port, Credentials = new NetworkCredential(user, configuration.GetValue<string>("Smtp:Password")) })
        {
            await client.SendMailAsync(message);
        }

        var received = mailbox.Messages;
        checks.That("P1-K8", "Testkonfiguration: Eine Nachricht mit den Mail-Einstellungen der App landet im Test-Postfach",
            received.Count == 1 && received[0].From == TestMailbox.Sender && received[0].To.SequenceEqual([ProbeRecipient]) && received[0].Data.Contains($"Subject: {ProbeSubject}"),
            $"Nachrichten={received.Count} {string.Join(" | ", received.Select(m => $"{m.From} -> {string.Join(", ", m.To)}"))}");
    }

    public static void NoFlowSentMail(Checks checks, TestMailbox mailbox)
    {
        var received = mailbox.Messages;
        checks.That("P1-K8", "Testkonfiguration: Kein Ablauf des Laufs hat eine E-Mail ausgelöst; im Test-Postfach liegt nur die Probenachricht",
            received.Count == 1 && received[0].Data.Contains($"Subject: {ProbeSubject}"), $"Nachrichten={received.Count}");
    }
}

/// <summary>
/// Das Test-Postfach: ein kleiner SMTP-Empfänger an der Loopback-Adresse mit freiem Port. Er nimmt jede Nachricht an,
/// behält sie im Speicher und leitet nichts weiter.
/// </summary>
sealed class TestMailbox : IAsyncDisposable
{
    public const string Sender = "ctm-test@beispiel.de";

    public sealed record Message(string From, IReadOnlyList<string> To, string Data)
    {
        public string Subject => Regex.Match(Data, @"(?im)^Subject:[ \t]*(.*?)\r?$").Groups[1].Value;

        /// <summary>Der Text der Nachricht, aus der Übertragungskodierung zurückgelesen.</summary>
        public string Body
        {
            get
            {
                var gap = Regex.Match(Data, @"\r?\n\r?\n");
                if (!gap.Success) return string.Empty;
                var body = Data[(gap.Index + gap.Length)..];
                var encoding = Regex.Match(Data[..gap.Index], @"(?im)^Content-Transfer-Encoding:[ \t]*(\S+)").Groups[1].Value.ToLowerInvariant();
                return (encoding switch
                {
                    "base64" => Encoding.UTF8.GetString(Convert.FromBase64String(Regex.Replace(body, @"\s+", string.Empty))),
                    "quoted-printable" => Encoding.UTF8.GetString(Regex.Replace(Regex.Replace(body, @"=\r?\n", string.Empty), "=([0-9A-Fa-f]{2})", m => ((char)Convert.ToByte(m.Groups[1].Value, 16)).ToString()).Select(c => (byte)c).ToArray()),
                    _ => body
                }).TrimEnd('\r', '\n');
            }
        }
    }

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Message> _messages = [];
    private readonly Task _accepting;

    public TestMailbox()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accepting = Accept();
    }

    public int Port { get; }

    public List<Message> Messages
    {
        get { lock (_messages) return [.. _messages]; }
    }

    /// <summary>Die Einstellungen des Abschnitts „Smtp“, wie die App sie liest.</summary>
    public Dictionary<string, string?> AppSettings() => new()
    {
        ["Smtp:Host"] = IPAddress.Loopback.ToString(),
        ["Smtp:Port"] = Port.ToString(CultureInfo.InvariantCulture),
        ["Smtp:Ssl"] = "false",
        ["Smtp:User"] = Sender
    };

    private async Task Accept()
    {
        try
        {
            while (true) _ = Serve(await _listener.AcceptTcpClientAsync(_stop.Token));
        }
        catch (OperationCanceledException) { /* Ende des Laufs */ }
    }

    private async Task Serve(TcpClient client)
    {
        try
        {
            using (client)
            {
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.Latin1);
                await using var writer = new StreamWriter(stream, Encoding.Latin1) { NewLine = "\r\n", AutoFlush = true };
                await writer.WriteLineAsync("220 ctm-test-postfach");
                string from = string.Empty;
                var to = new List<string>();
                while (await reader.ReadLineAsync(_stop.Token) is { } line)
                {
                    var command = line.ToUpperInvariant();
                    if (command.StartsWith("MAIL FROM:", StringComparison.Ordinal)) from = Address(line);
                    else if (command.StartsWith("RCPT TO:", StringComparison.Ordinal)) to.Add(Address(line));
                    else if (command.StartsWith("DATA", StringComparison.Ordinal))
                    {
                        await writer.WriteLineAsync("354 Ende mit einer Zeile, die nur einen Punkt enthaelt");
                        var data = new StringBuilder();
                        while (await reader.ReadLineAsync(_stop.Token) is { } content && content != ".") data.AppendLine(content.StartsWith("..", StringComparison.Ordinal) ? content[1..] : content);
                        lock (_messages) _messages.Add(new Message(from, [.. to], data.ToString()));
                        from = string.Empty;
                        to.Clear();
                    }
                    else if (command.StartsWith("QUIT", StringComparison.Ordinal))
                    {
                        await writer.WriteLineAsync("221 Ende");
                        return;
                    }
                    await writer.WriteLineAsync("250 OK");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException) { /* Verbindung beendet */ }
    }

    private static string Address(string line)
    {
        var start = line.IndexOf('<');
        var end = line.IndexOf('>');
        return start >= 0 && end > start ? line[(start + 1)..end] : line[(line.IndexOf(':') + 1)..].Trim();
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        try { await _accepting; } catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { /* beim Beenden */ }
        _stop.Dispose();
    }
}

static class CollectionExamples
{
    private const string Phone = "0151 0000 0003";
    private const string Mail = "jonas@beispiel.de";
    private const string Comment = "Baum steht links, \"hinter\" dem Zaun";
    private const string Gate = "Baum liegt vor dem Gartentor";
    private const string Staff = "Ben Helfer, Clara Helferin";
    private const string ListHeader = "Id,Name,Vehicle,Driver,TeamLeader,Staff,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt";
    private const string DetailHeader = "Id,Address,Customer,TreeCount,Comment,Phone,Mail";

    public static async Task Run(Checks checks)
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        foreach (var (test, example) in new (Func<IServiceProvider, Checks, Task> Test, string Name)[]
        {
            (E1_CreateTour, nameof(E1_CreateTour)), (E2_EditDriver, nameof(E2_EditDriver)),
            (E3_GroupedRoute, nameof(E3_GroupedRoute)), (E4_EmptyRoute, nameof(E4_EmptyRoute)),
            (E5_CorrectPickup, nameof(E5_CorrectPickup)), (E6_BlockDeletion, nameof(E6_BlockDeletion)),
            (E7_ListCsv, nameof(E7_ListCsv)), (E8_ListExcel, nameof(E8_ListExcel)),
            (E9_DetailCsv, nameof(E9_DetailCsv)), (E10_DetailExcel, nameof(E10_DetailExcel)),
            (E11_DetailPdf, nameof(E11_DetailPdf)), (PrintedRoute, nameof(PrintedRoute)), (E12_EmptyCsv, nameof(E12_EmptyCsv)),
            (StartCards, nameof(StartCards)), (DeleteAndRecheck, nameof(DeleteAndRecheck)),
            (AccessibilityAndLinks, nameof(AccessibilityAndLinks)), (StableTourOrder, nameof(StableTourOrder)),
            (TourPositionAndIsolation, nameof(TourPositionAndIsolation)), (EmptyExcel, nameof(EmptyExcel)),
            (ExportAuthentication, nameof(ExportAuthentication)), (FindToursAndPickups, nameof(FindToursAndPickups))
        })
        {
            await Store.Run(checks, $"Sammlung: {example}", async (services, _) =>
            {
                await Seed(services);
                await test(services, checks);
            });
        }
    }

    private static async Task Seed(IServiceProvider services)
    {
        await Stock.SeedMasterData(services);
        await Store.Query(services, async db =>
        {
            var nord = await db.CollectionTours.SingleAsync(tour => tour.Id == Stock.NordId);
            nord.Vehicle = "Transporter 1";
            nord.Driver = "Paul Fahrer";
            nord.TeamLeader = "Anna Leitung";
            nord.Staff = Staff;
            var sued = await db.CollectionTours.SingleAsync(tour => tour.Id == Stock.SuedId);
            sued.Vehicle = "Transporter 2";
            return await db.SaveChangesAsync();
        });
    }

    private static Task<UiSession> List(IServiceProvider services) =>
        UiSession.Start<CollectionTours>(services, "collection-tours", signedIn: true);

    private static Task<UiSession> Detail(IServiceProvider services, string id = Stock.NordId) =>
        UiSession.Start<RegistrationsForCollectionTour>(services, $"collection-tours/{id}/registrations", signedIn: true);

    private static Node Link(Node scope, string label) =>
        scope.All(node => node.Name == "a" && node.Text().Trim() == label).Single();

    private static IEnumerable<Node> Cards(UiSession session) =>
        session.Tree().All(node => node.HasClass("ctm-tour-card"));

    private static Node Card(UiSession session, string tourId) =>
        Cards(session).Single(node => node.Attr("data-tour-id") == tourId);

    private static string[] Counts(Node scope) =>
        scope.All(node => node.HasClass("ctm-tour-counts")).Single().Children.Where(node => node.Name == "span")
            .Select(node => node.Text().Trim()).ToArray();

    private static string Heading(Node scope, string tag) =>
        scope.All(node => node.Name == tag).Single().Text().Trim();

    private static string TeamValue(Node scope, string label) =>
        scope.All(node => node.Name == "div" && node.Children.Any(child => child.Name == "dt" && child.Text().Trim() == label))
            .Single().Children.Single(child => child.Name == "dd").Text().Trim();

    private static async Task SaveTour(UiSession session)
    {
        _ = session.NativeButton("Speichern");
        await session.Submit("ctm-tour-form");
        await session.Show<RegistrationsForCollectionTour>();
    }

    private static async Task E1_CreateTour(IServiceProvider services, Checks checks)
    {
        await using var session = await List(services);
        await session.Follow<AddCollectionTour>(Link(session.PageNode<CollectionTours>(), "Neue Sammeltour"));
        await session.Type("Name", "Tour West");
        await session.Type("TeamLeader", "Iris Leitung");
        await session.Type("Driver", "Uwe Fahrer");
        await session.Type("Vehicle", "Transporter 3");
        await session.Type("Staff", "Jan Helfer");
        CheckStickyActions(session.PageNode<AddCollectionTour>(), checks, "Neue Sammeltour");
        await SaveTour(session);
        var page = session.PageNode<RegistrationsForCollectionTour>();
        var status = session.StatusLines().Single();
        var id = await Store.Query(services, db => db.CollectionTours.Where(tour => tour.Name == "Tour West").Select(tour => tour.Id).SingleAsync());
        var correctDetail = Heading(page, "h1") == "Tour West" && TeamValue(page, "Teamleitung") == "Iris Leitung"
            && TeamValue(page, "Fahrer") == "Uwe Fahrer" && TeamValue(page, "Fahrzeug") == "Transporter 3"
            && TeamValue(page, "Mitarbeiter") == "Jan Helfer" && page.Text().Contains("Dieser Tour ist noch keine Straße zugeordnet");
        await using var list = await List(services);
        var rows = list.PageNode<CollectionTours>().All(node => node.Name == "tr" && node.Attr("data-tour-id") is not null).ToList();
        var west = rows.Single(row => row.Attr("data-tour-id") == id);
        checks.That("P2-E1", nameof(E1_CreateTour), status == "Tour gespeichert: Tour West." && correctDetail
            && rows.Select(row => row.Children.First(child => child.HasClass("title-cell")).Text().Trim()).SequenceEqual(["Tour Nord", "Tour Süd", "Tour West"])
            && Counts(west).Contains("0 Straßen") && session.Errors.Count == 0 && list.Errors.Count == 0);
        checks.That("P2-K1", "Tour wird mit Team erstellt, in der Liste einsortiert und im Detail geöffnet",
            await Store.Query(services, db => db.CollectionTours.AnyAsync(tour => tour.Id == id && tour.CreatedBy == "Anonymous" && tour.CreatedAt > DateTime.UtcNow.AddMinutes(-10)))
            && list.PathOf(Link(west, "Tour öffnen")) == $"/collection-tours/{id}/registrations"
            && list.PathOf(Link(west, "Team bearbeiten")) == $"/collection-tour/edit/{id}");
    }

    private static async Task E2_EditDriver(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services);
        await session.Follow<EditCollectionTour>(Link(session.PageNode<RegistrationsForCollectionTour>(), "Team bearbeiten"));
        if (session.Value("Driver") != "Paul Fahrer") throw new InvalidOperationException("Der bisherige Fahrer fehlt im Formular.");
        CheckStickyActions(session.PageNode<EditCollectionTour>(), checks, "Team bearbeiten");
        await session.Type("Driver", "Mia Lenker");
        await SaveTour(session);
        var saved = session.StatusLines().Single() == "Tour gespeichert: Tour Nord."
            && TeamValue(session.PageNode<RegistrationsForCollectionTour>(), "Fahrer") == "Mia Lenker";
        var export = await Export(services, session, "PDF");
        await using var file = export.File.FileStream;
        var text = PdfText.Read(file);
        checks.That("P2-E2", nameof(E2_EditDriver), saved && text.Contains("Fahrer: Mia Lenker"), text);
    }

    private static async Task E3_GroupedRoute(IServiceProvider services, Checks checks)
    {
        await Stock.AddPickup(services, "Jonas Muster", Stock.Eichenstrasse, 12, "", 10, 1, 3);
        await Stock.AddPickup(services, "Erika Beispiel", Stock.Ahornweg, 7, "b", 10, 2, 6);
        var leaId = await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 1, 3, phone: Phone, comment: Gate);
        await using var session = await Detail(services);
        var page = session.PageNode<RegistrationsForCollectionTour>();
        var groups = page.All(node => node.HasClass("ctm-tour-street")).ToList();
        string[] Addresses(Node group) => group.All(node => node.HasClass("ctm-tour-address")).Select(node => node.Text().Trim()).ToArray();
        checks.That("P2-E3", nameof(E3_GroupedRoute), groups.Select(group => Heading(group, "h2")).SequenceEqual(["Ahornweg", "Eichenstraße"])
            && Addresses(groups[0]).SequenceEqual(["Musterstadt | Ahornweg 3", "Musterstadt | Ahornweg 7b"])
            && Addresses(groups[1]).SequenceEqual(["Musterstadt | Eichenstraße 12"])
            && Counts(page).SequenceEqual(["2 Straßen", "3 Abholungen", "4 Bäume"]));
        var lea = groups[0].All(node => node.Attr("data-pickup-id") == leaId).Single();
        checks.That("P2-K2", "Karte in der Straßengruppe zeigt Adresse, Name, Baumzahl, Telefon, Kommentar und die Aktion derselben Abholung",
            lea.Text().Contains("Ahornweg 3") && lea.Text().Contains("Lea Probe") && lea.Text().Contains("1 Baum") && lea.Text().Contains(Phone)
            && lea.Text().Contains(Gate) && session.PathOf(Link(lea, "Korrigieren")) == $"/registration/edit/{leaId}" && session.Errors.Count == 0);
    }

    private static async Task E4_EmptyRoute(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services, Stock.SuedId);
        var page = session.PageNode<RegistrationsForCollectionTour>();
        checks.That("P2-E4", nameof(E4_EmptyRoute), Counts(page).SequenceEqual(["2 Straßen", "0 Abholungen", "0 Bäume"])
            && page.Text().Contains("Auf dieser Tour gibt es noch keine Abholungen")
            && session.PathOf(Link(page, "Abholung erfassen")) == "/registration/add");
    }

    private static async Task E5_CorrectPickup(IServiceProvider services, Checks checks)
    {
        var id = await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 1, 3);
        await using var session = await Detail(services);
        await session.Follow<EditRegistration>(Link(session.Tree().All(node => node.Attr("data-pickup-id") == id).Single(), "Korrigieren"));
        var page = session.PageNode<EditRegistration>();
        CheckStickyActions(page, checks, "Abholung bearbeiten");
        var street = page.All(node => node.Component is RadzenDropDown<string> select && select.Name == "StreetId").Single();
        checks.That("P2-E5", nameof(E5_CorrectPickup), Heading(page, "h1") == "Abholung bearbeiten"
            && session.Value("Customer") == "Lea Probe" && session.Value("Housenumber") == "3"
            && street.Text().Contains("Ahornweg") && session.PathOf(Link(page, "Tour Nord öffnen")) == $"/collection-tours/{Stock.NordId}/registrations");

        await session.SelectDropDownItem<EditRegistration>("StreetId", "Birkenallee 1-30 | Musterstadt");
        await session.Dispatch(session.PageNode<EditRegistration>().All(node => node.Name == "form").Single(), "onsubmit", EventArgs.Empty);
        await session.Show<RegistrationsForCollectionTour>();
        var north = await TourView.Rows(services, Stock.NordId);
        var south = await TourView.Rows(services, Stock.SuedId);
        checks.That("P2-K2", "Die Korrektur über eine andere Straße meldet den Tourwechsel und speichert über die Straßenzuordnung",
            session.StatusLines().Contains("Tour geändert: Tour Nord → Tour Süd.")
            && north.All(row => row.Id != id) && south.Single().Id == id && session.Errors.Count == 0,
            string.Join(" | ", session.StatusLines()) + " " + session.ErrorText);
    }

    private static async Task E6_BlockDeletion(IServiceProvider services, Checks checks)
    {
        await Stock.AddPickup(services, "Karl Test", Stock.Birkenallee, 21, "", 10, 1, 3);
        await Stock.AddPickup(services, "Vera Probe", Stock.Kastanienweg, 5, "a", 10, 1, 3);
        var before = await Snapshot(services);
        await using var session = await Detail(services, Stock.SuedId);
        await session.Follow<EditCollectionTour>(Link(session.PageNode<RegistrationsForCollectionTour>(), "Team bearbeiten"));
        if (Heading(session.PageNode<EditCollectionTour>(), "h1") != "Tour Süd bearbeiten")
            throw new InvalidOperationException("Die Bearbeitung von Tour Süd fehlt.");
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 1, "Sperrdialog");
        var dialog = session.Tree().All(node => node.Attr("role") == "dialog").Single();
        const string message = "„Tour Süd“ hat noch 2 Straßen: Birkenallee, Kastanienweg. Ordnen Sie diese Straßen zuerst einer anderen Tour oder keiner Tour zu. Danach lässt sich die Tour löschen.";
        var correctDialog = session.OpenedDialogs.Single() == "Tour kann nicht gelöscht werden"
            && dialog.All(node => node.Name == "p").Single().Text().Trim() == message
            && dialog.All(node => node.Name == "button").Select(node => node.Text().Trim()).SequenceEqual(["Schließen"]);
        await session.ClickWithoutWaiting(session.NativeButton("Schließen"));
        await session.WaitFor(() => session.Js.LastFocus == "delete-tour", "Fokus zurück auf Löschen");
        checks.That("P2-E6", nameof(E6_BlockDeletion), correctDialog && before == await Snapshot(services) && session.Errors.Count == 0);
    }

    private static Task<string> Snapshot(IServiceProvider services) => Store.Query(services, async db =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            Tour = await db.CollectionTours.AsNoTracking().SingleAsync(tour => tour.Id == Stock.SuedId),
            Streets = await db.Streets.AsNoTracking().Where(street => street.Id == Stock.Birkenallee || street.Id == Stock.Kastanienweg).OrderBy(street => street.Id).ToListAsync(),
            Pickups = await db.Registrations.AsNoTracking().Where(pickup => pickup.StreetId == Stock.Birkenallee || pickup.StreetId == Stock.Kastanienweg).OrderBy(pickup => pickup.Id).ToListAsync()
        }));

    private static async Task E7_ListCsv(IServiceProvider services, Checks checks)
    {
        await using var session = await List(services);
        var export = await Export(services, session, "CSV");
        var (raw, rows) = await ReadCsv(export.File);
        checks.That("P2-E7", nameof(E7_ListCsv), raw.Split('\n', 2)[0].TrimEnd('\r') == ListHeader
            && rows[0].SequenceEqual(ListHeader.Split(',')) && rows.Count == 3 && rows.Skip(1).All(row => row.Length == 10)
            && rows[1][1] == "Tour Nord" && rows[2][1] == "Tour Süd" && rows[1][5] == Staff && raw.Contains($"\"{Staff}\""));
        checks.That("P2-K3", "Vorschau der Tourliste stimmt bei Dateiname, Gesamtzahl und ersten Zeilen mit der CSV-Datei überein",
            PreviewMatches(export, rows) && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltouren.csv");

        await using var scope = services.CreateAsyncScope();
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService(), scope.ServiceProvider.GetRequiredService<AccessService>())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        controller.Request.QueryString = QueryString.Create(new Dictionary<string, string?>
        {
            ["$orderBy"] = "Name desc",
            ["$top"] = "1"
        });
        var legacy = (FileStreamResult)await controller.ExportCollectionToursToCSV(fileName: "touren-probe");
        var (_, limitedRows) = await ReadCsv(legacy);
        checks.That("P2-K3", "Expliziter Dateiname, Sortierung und Zeilenlimit funktionieren weiterhin",
            legacy.FileDownloadName == "touren-probe.csv" && limitedRows.Count == 2 && limitedRows[1][1] == "Tour Süd");
    }

    private static async Task E8_ListExcel(IServiceProvider services, Checks checks)
    {
        await using var session = await List(services);
        var export = await Export(services, session, "Excel");
        var rows = ReadExcel(export.File);
        checks.That("P2-E8", nameof(E8_ListExcel), rows.Count == 3
            && rows[0].Select(cell => cell.Value).SequenceEqual(ListHeader.Split(','))
            && rows.Skip(1).All(row => row.Length == 10)
            && (rows[1][1].Value, rows[1][2].Value) == ("Tour Nord", "Transporter 1")
            && (rows[2][1].Value, rows[2][2].Value) == ("Tour Süd", "Transporter 2"));
        checks.That("P2-K3", "Vorschau der Tourliste entspricht der Excel-Datei",
            PreviewMatches(export, rows.Select(row => row.Select(cell => cell.Value).ToArray()).ToList())
            && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltouren.xlsx");
    }

    private static async Task E9_DetailCsv(IServiceProvider services, Checks checks)
    {
        await Stock.AddPickup(services, "Jonas Muster", Stock.Eichenstrasse, 12, "", 10, 1, 3);
        await Stock.AddPickup(services, "Erika Beispiel", Stock.Ahornweg, 7, "b", 10, 2, 6, comment: Comment);
        await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 1, 3);
        await using var session = await Detail(services);
        var export = await Export(services, session, "CSV");
        var (_, rows) = await ReadCsv(export.File);
        checks.That("P2-E9", nameof(E9_DetailCsv), string.Join(",", rows[0]) == DetailHeader && rows.Count == 4 && rows.All(row => row.Length == 7)
            && rows.Skip(1).Select(row => row[1]).SequenceEqual(["Musterstadt | Ahornweg 3", "Musterstadt | Ahornweg 7b", "Musterstadt | Eichenstraße 12"])
            && rows[2][4] == Comment);
        checks.That("P2-K3", "Vorschau des Tourdetails entspricht der CSV-Datei",
            PreviewMatches(export, rows) && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltour_tour-nord.csv");
    }

    private static async Task SeedContactPickups(IServiceProvider services, bool addComment = false)
    {
        var jonas = await Stock.AddPickup(services, "Jonas Muster", Stock.Eichenstrasse, 12, "", 10, 1, 3, comment: addComment ? Gate : "");
        await Store.Query(services, db => db.Registrations.Where(row => row.Id == jonas).ExecuteUpdateAsync(set => set.SetProperty(row => row.Mail, Mail)));
        await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 1, 3, phone: Phone);
    }

    private static async Task E10_DetailExcel(IServiceProvider services, Checks checks)
    {
        await SeedContactPickups(services);
        await using var session = await Detail(services);
        var export = await Export(services, session, "Excel");
        using (var workbook = SpreadsheetDocument.Open(export.File.FileStream, false))
        {
            var sheet = workbook.WorkbookPart!.WorksheetParts.Single().Worksheet;
            var errors = new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(workbook).Take(3).ToArray();
            checks.That("P2-K3", "Excel hat eine fixierte Kopfzeile und Filter für die ganze Tour",
                errors.Length == 0 && sheet.Descendants<Pane>().Single().State?.Value == PaneStateValues.Frozen
                && sheet.Descendants<AutoFilter>().Single().Reference?.Value == "A1:G3",
                string.Join(", ", errors.Select(e => e.Description)));
        }
        export.File.FileStream.Position = 0;
        var rows = ReadExcel(export.File);
        checks.That("P2-E10", nameof(E10_DetailExcel), string.Join(",", rows[0].Select(cell => cell.Value)) == DetailHeader && rows.Count == 3
            && rows.All(row => row.Length == 7) && (rows[1][2].Value, rows[1][5].Value) == ("Lea Probe", Phone)
            && (rows[2][2].Value, rows[2][6].Value) == ("Jonas Muster", Mail)
            && rows.Skip(1).All(row => row[3] == ("1", true)));
        checks.That("P2-K3", "Vorschau des Tourdetails entspricht der Excel-Datei",
            PreviewMatches(export, rows.Select(row => row.Select(cell => cell.Value).ToArray()).ToList())
            && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltour_tour-nord.xlsx");
    }

    private static async Task E11_DetailPdf(IServiceProvider services, Checks checks)
    {
        await SeedContactPickups(services, addComment: true);
        await using var session = await Detail(services);
        var export = await Export(services, session, "PDF");
        await using var file = export.File.FileStream;
        var text = PdfText.Read(file);
        string[] lines = ["Sammeltour: Tour Nord", "Fahrzeug: Transporter 1", "Fahrer: Paul Fahrer", "Teamleiter: Anna Leitung",
            "Team: Ben Helfer, Clara Helferin", "Anzahl: 2", "Musterstadt | Ahornweg 3, Lea Probe, 1",
            $"Musterstadt | Eichenstraße 12, Jonas Muster, 1, {Gate}", "Summe Bäume: 2"];
        var document = text.Replace(", ", " ").Replace(',', ' ');
        checks.That("P2-E11", nameof(E11_DetailPdf), InOrder(document, lines.Select(line => line.Replace(", ", " ")))
            && !text.Contains(Phone) && !text.Contains(Mail), text);
        checks.That("P2-K3", "PDF-Vorschau zeigt Kopf, erste Abholungen, Zeilenzahl und Dateiname des Ausdrucks und enthält keine Kontaktdaten",
            InOrder(export.Preview, lines) && export.Count == 2 && export.Rows.Length == 2 && export.Name == export.File.FileDownloadName
            && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltour_tour-nord.pdf" && !export.Preview.Contains(Phone) && !export.Preview.Contains(Mail), export.Preview);

        await session.Click(session.Tree().ById("cover-open")!);
        await session.Type("CoverNumber", "04");
        await session.Type("CoverNotes", "Treffpunkt an Tor 7");
        await session.Click(session.Tree().ById("cover-save")!);
        var saved = await Download(services, session);
        await using var savedFile = saved.FileStream;
        var savedPages = PdfText.Pages(savedFile);
        checks.That("P2-K3", "Eigene Nummer und Hinweise werden nur auf dem Sammeltour-Deckblatt gespeichert",
            savedPages.Count == 2 && savedPages[0].Any(run => run.Text == "04")
            && savedPages[0].Any(run => run.Text == "Treffpunkt an Tor 7")
            && savedPages[1].All(run => !run.Text.Contains("Treffpunkt an Tor 7")));
        await session.Click(session.Tree().ById("cover-open")!);
        await session.Click(session.Tree().ById("cover-reset")!);
        await session.Click(session.Tree().ById("cover-reset")!);
        var reset = await Download(services, session);
        await using var resetFile = reset.FileStream;
        checks.That("P2-K3", "Zurücksetzen entfernt den individuellen Sammeltour-Hinweis",
            !PdfText.Read(resetFile).Contains("Treffpunkt an Tor 7") && session.Errors.Count == 0);

        var tour = new CollectionTourExport
        {
            Name = "Druckprobe",
            Registrations = Enumerable.Range(1, 50).Select(n => new RegistrationExport
            {
                Address = $"Waldweg {n}", Customer = "Test", TreeCount = 2,
                Comment = n == 50 ? "Letzter Stopp" : ""
            }).ToList()
        };
        var link = new TourPrintLink("https://example.org/einsatz#TESTABCD", new DateOnly(2027, 1, 9), "TESTABCD", "012345");
        await using var multi = new ExportService().CollectionToursToPDF(tour, link: link).FileStream;
        var runs = PdfText.Pages(multi);
        var pages = runs.Select(PdfText.LineText).ToArray();
        var lastAddress = runs[^1].Single(run => run.Text == "Waldweg 50");
        var note = runs[^1].Single(run => run.Text == "Letzter Stopp");
        checks.That("P2-K3", "Der Hinweis steht in einer eigenen Zeile unter der Adresse",
            note.Top > lastAddress.Top + 8 && Math.Abs(note.X - lastAddress.X) < 12);
        checks.That("P2-K3", "Nur das Deckblatt hat den Zugang, die folgenden Listen haben Spaltenköpfe und enden mit der Summe",
            pages.Length > 2 && pages[0].Contains("SAMMELTOUR") && pages[0].Contains("Druckprobe") && pages[0].Contains("Sicherheit")
            && pages.Skip(1).All(page => page.Contains("Druckprobe") && page.Contains("Adresse") && page.Contains("Hinweise"))
            && pages[0].Contains("012345") && pages[0].Contains("TESTABCD")
            && pages.Skip(1).All(page => !page.Contains("012345") && !page.Contains("TESTABCD"))
            && pages[^1].Contains("Letzter Stopp") && pages[^1].Contains("Summe Bäume: 100"));
    }

    private static async Task PrintedRoute(IServiceProvider services, Checks checks)
    {
        await Store.Query(services, async db =>
        {
            var street = await db.Streets.SingleAsync(s => s.Id == Stock.Ahornweg);
            street.Name = "Bahnhofstraße";
            street.ZipCode = "83278";
            street.City = "Traunstein";
            street.LowestHouseNumber = 1;
            return await db.SaveChangesAsync();
        });
        await Stock.AddPickup(services, "Erste Person", Stock.Ahornweg, 1, "", 10, 1, 3);
        await Stock.AddPickup(services, "Zweite Person", Stock.Ahornweg, 18, "", 10, 1, 3);
        await Stock.AddPickup(services, "Ohne Treffer", Stock.Eichenstrasse, 22, "", 10, 1, 3);
        var pin = await Stock.AddPickup(services, "Markierter Baum", Stock.Eichenstrasse, 38, "", 10, 1, 3);
        await Store.Query(services, async db =>
        {
            var entry = await db.Registrations.SingleAsync(r => r.Id == pin);
            entry.PickupLatitude = 47.869479;
            entry.PickupLongitude = 12.644659;
            return await db.SaveChangesAsync();
        });
        await using var session = await Detail(services);
        var export = await Export(services, session, "PDF");
        await using var pdf = export.File.FileStream;
        var pages = PdfText.Pages(pdf).Select(PdfText.LineText).ToArray();
        checks.That("P2-K3", "Routenkarte zwischen Deckblatt und Liste mit Straßenverlauf, markiertem Baum und offenem Kartenpunkt",
            pages.Length == 3 && pages[0].Contains("SAMMELTOUR") && pages[1].Contains("Route · Tour Nord")
            && pages[1].Contains("OpenStreetMap") && pages[1].Contains("vorgeschlagene Route")
            && pages[1].Contains("1 2 4 ") && pages[1].Contains(" m N START")
            && pages[1].Contains("Ohne Kartenpunkt · Nr. 3 –") && pages[1].Contains("Eichenstraße 38")
            && !pages[1].Contains("Erste Person") && pages[2].Contains("Erste Person") && pages[2].Contains("Summe Bäume: 4")
            && export.Preview.Contains("3 von 4 Stopps mit Kartenpunkt"), string.Join(" / ", pages));
    }

    private static async Task E12_EmptyCsv(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services, Stock.SuedId);
        var export = await Export(services, session, "CSV");
        var (raw, rows) = await ReadCsv(export.File);
        checks.That("P2-E12", nameof(E12_EmptyCsv), session.DialogNode<CollectionTourExportDialog>().Text()
            .Contains("Keine Zeilen. Die Datei enthält nur die Spaltenköpfe.") && export.Count == 0
            && rows.Count == 1 && (raw == DetailHeader || raw == DetailHeader + Environment.NewLine));
        await session.Choose("TourExportFormat", "PDF");
        var previewName = session.DialogNode<CollectionTourExportDialog>().ById("tour-export-filename")!.Text().Trim();
        var emptyPdf = await Download(services, session);
        checks.That("P2-K3", "Vorschau und PDF verwenden den Dateinamen sammeltour-tour-sued.pdf",
            previewName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Sammeltour_tour-sued.pdf" && emptyPdf.FileDownloadName == previewName, previewName);
        await using var stream = emptyPdf.FileStream;
        var text = PdfText.Read(stream);
        checks.That("P2-K3", "Leerer Ausdruck zeigt Tourkopf, Team und Summe 0",
            text.Contains("Sammeltour: Tour Süd") && text.Contains("Fahrzeug: Transporter 2") && text.Contains("Summe Bäume: 0"), text);
    }

    private static async Task StartCards(IServiceProvider services, Checks checks)
    {
        var west = await Store.Query(services, async db =>
        {
            var tour = new CollectionTourEntity { Id = "ex-tour-west", Name = "Tour West", TeamLeader = "Iris Leitung", Vehicle = "Transporter 3" };
            db.CollectionTours.Add(tour);
            await db.SaveChangesAsync();
            return tour;
        });
        await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 2, 6);
        await Stock.AddPickup(services, "Jonas Muster", Stock.Eichenstrasse, 12, "", 10, 1, 3);
        await Stock.AddPickup(services, "Karl Test", Stock.Birkenallee, 21, "", 10, 1, 3);
        await using var session = await UiSession.Start<ChristmasTreeManager.Components.Pages.Index>(services, "", signedIn: true);
        var expected = new[]
        {
            (Stock.NordId, "Tour Nord", "Anna Leitung", "Transporter 1", new[] { "2 Straßen", "2 Abholungen", "3 Bäume" }),
            (Stock.SuedId, "Tour Süd", "", "Transporter 2", new[] { "2 Straßen", "1 Abholung", "1 Baum" }),
            (west.Id, west.Name, west.TeamLeader, west.Vehicle, new[] { "0 Straßen", "0 Abholungen", "0 Bäume" })
        };
        var matches = Cards(session).Select(card => card.Attr("data-tour-id")).SequenceEqual(expected.Select(row => row.Item1))
            && expected.All(row =>
            {
                var card = Card(session, row.Item1);
                return Heading(card, "h3") == row.Item2 && card.Text().Contains($"Teamleitung: {row.Item3}")
                    && card.Text().Contains($"Fahrzeug: {row.Item4}") && Counts(card).SequenceEqual(row.Item5)
                    && session.PathOf(Link(card, "Tour öffnen")) == $"/collection-tours/{row.Item1}/registrations";
            });
        await session.Follow<RegistrationsForCollectionTour>(Link(Card(session, west.Id), "Tour öffnen"));
        var detail = session.PageNode<RegistrationsForCollectionTour>();
        checks.That("P2-K4", "Start zeigt alle gespeicherten Touren mit Team, Kennzahlen und ihren Detailpfaden; Tour West öffnet den Leerzustand",
            matches && Heading(detail, "h1") == west.Name && detail.Text().Contains("Dieser Tour ist noch keine Straße zugeordnet") && session.Errors.Count == 0, string.Join(" | ", session.Errors));
    }

    private static async Task DeleteAndRecheck(IServiceProvider services, Checks checks)
    {
        const string freeId = "ex-tour-frei";
        await Store.Query(services, async db =>
        {
            db.CollectionTours.Add(new CollectionTourEntity { Id = freeId, Name = "Tour Frei" });
            return await db.SaveChangesAsync();
        });
        await using var scope = services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ApplicationDbService>();
        var blocked = false;
        try { await service.DeleteCollectionTour(Stock.SuedId); }
        catch (CollectionTourHasStreetsException ex) { blocked = ex.Streets.SequenceEqual(["Birkenallee", "Kastanienweg"]); }

        await using var session = await UiSession.Start<EditCollectionTour>(services, $"collection-tour/edit/{freeId}", signedIn: true);
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 1, "Bestätigung");
        await session.ClickWithoutWaiting(session.NativeButton("Abbrechen"));
        await session.WaitFor(() => session.Js.LastFocus == "delete-tour", "Fokus nach Abbruch");
        var retained = await Store.Query(services, db => db.CollectionTours.AnyAsync(tour => tour.Id == freeId));
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 2, "Bestätigung nach erneutem Öffnen");
        await Store.Query(services, db => db.Streets.Where(street => street.Id == Stock.Lindenstrasse)
            .ExecuteUpdateAsync(set => set.SetProperty(street => street.CollectionTourId, freeId)));
        await session.ClickWithoutWaiting(session.NativeButton("Tour löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 3, "Sperre nach geänderter Zuordnung");
        var rechecked = session.OpenedDialogs.Last() == "Tour kann nicht gelöscht werden"
            && session.Tree().All(node => node.Attr("role") == "dialog").Single().Text().Contains("Lindenstraße")
            && await Store.Query(services, db => db.Streets.AnyAsync(street => street.Id == Stock.Lindenstrasse && street.CollectionTourId == freeId));
        await session.ClickWithoutWaiting(session.NativeButton("Schließen"));
        await session.WaitFor(() => !session.Tree().All(node => node.Attr("role") == "dialog").Any(), "Sperre geschlossen");
        await Store.Query(services, db => db.Streets.Where(street => street.Id == Stock.Lindenstrasse)
            .ExecuteUpdateAsync(set => set.SetProperty(street => street.CollectionTourId, (string?)null)));
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 4, "Bestätigung der freien Tour");
        await session.ClickWithoutWaiting(session.NativeButton("Tour löschen"));
        await session.WaitFor(() => session.Nav.Uri.EndsWith("/collection-tours"), "Löschung öffnet die Tourliste");
        var gone = !await Store.Query(services, db => db.CollectionTours.AnyAsync(tour => tour.Id == freeId));
        checks.That("P2-K1", "Direkter Dienst schützt belegte Tour; Abbruch erhält freie Tour, neue Zuordnung sperrt sie, bestätigte freie Tour wird gelöscht",
            blocked && retained && rechecked && gone && session.Errors.Count == 0, session.ErrorText);
    }

    private static async Task AccessibilityAndLinks(IServiceProvider services, Checks checks)
    {
        await using var form = await UiSession.Start<AddCollectionTour>(services, "collection-tour/add", signedIn: true);
        await form.Submit("ctm-tour-form");
        var fields = form.PageNode<AddCollectionTour>().All(node => node.Name == "input").ToList();
        var missing = form.Tree().ById("tour-name-error");
        await using var session = await List(services);
        await session.ClickWithoutWaiting(session.NativeButton("Exportieren"));
        await session.WaitFor(session.DialogOpen<CollectionTourExportDialog>, "Exportdialog öffnet sich");
        var labelled = session.LabelOf("tour-export-format") == "Format";
        var esc = await session.EscapeRadzenDialog();
        await session.WaitFor(() => session.Js.LastFocus == "tour-export", "Fokus zurück auf Exportieren");
        var css = File.ReadAllText(Path.Combine("src", "ChristmasTreeManager", "wwwroot", "css", "site.css"));
        var methods = typeof(ExportController).GetMethods().Where(method => method.GetCustomAttributes<HttpGetAttribute>()
            .Any(attribute => attribute.Template?.TrimStart('/').StartsWith("export/collectiontours", StringComparison.Ordinal) == true)).ToList();
        checks.That("P2-K5", "Formularfelder beschriftet, Feldfehler als Alarm, Fokusaufrufe, Smartphone-Karten im CSS und weiterhin dieselben Downloadpfade",
            fields.Count == 5 && fields.All(input => form.LabelOf(input.Attr("id")!) is not null)
            && missing?.Attr("role") == "alert" && form.Js.LastFocus == "tour-name" && labelled && esc
            && session.Js.LastFocus == "tour-export" && css.Contains("min-height: 44px") && css.Contains("\"address trees\"")
            && methods.Count == 5 && methods.All(method => method.GetCustomAttributes<HttpGetAttribute>().Count() == 2)
            && new[] { typeof(CollectionTours), typeof(AddCollectionTour), typeof(EditCollectionTour), typeof(RegistrationsForCollectionTour), typeof(EditRegistration) }
                .All(page => page.IsDefined(typeof(AuthorizeAttribute))), form.ErrorText + session.ErrorText);

        await using var detail = await Detail(services, "unbekannt");
        var page = detail.PageNode<RegistrationsForCollectionTour>();
        checks.That("P2-K2", "Unbekannte Tour zeigt einen Rückweg zur Liste",
            Heading(page, "h1") == "Tour wurde nicht gefunden" && detail.PathOf(Link(page, "Alle Touren")) == "/collection-tours");

        await using var scope = services.CreateAsyncScope();
        await using var renderer = new PilotRenderer(scope.ServiceProvider);
        var component = await renderer.RenderRoot<RegistrationsForCollectionTour>(new() { ["collectionTourId"] = Stock.NordId });
        await renderer.SetParameters(component, new() { ["collectionTourId"] = Stock.SuedId });
        var south = await renderer.Tree(component);
        checks.That("P2-K2", "Das bereits geöffnete Detail lädt bei einer neuen Tour-ID den neuen Bestand",
            Heading(south, "h1") == "Tour Süd" && south.Text().Contains("Auf dieser Tour gibt es noch keine Abholungen") && renderer.Errors.Count == 0);
    }

    private static async Task StableTourOrder(IServiceProvider services, Checks checks)
    {
        const string otherStreet = "ex-st-ahornweg-west";
        await Store.Query(services, async db =>
        {
            db.Streets.Add(new StreetEntity
            {
                Id = otherStreet,
                Name = "Ahornweg",
                City = "Probedorf",
                ZipCode = "99999",
                District = "West",
                CollectionTourId = Stock.NordId,
                CollectionTourOrderNumber = 1
            });
            return await db.SaveChangesAsync();
        });
        var streetSecond = await Stock.AddPickup(services, "Nora Probe", otherStreet, 1, "", 10, 1, 3);
        var numberLater = await Stock.AddPickup(services, "Ben Probe", Stock.Ahornweg, 7, "b", 10, 1, 3);
        var firstSameNumber = await Stock.AddPickup(services, "Clara Probe", Stock.Ahornweg, 7, "a", 10, 1, 3);
        var secondSameNumber = await Stock.AddPickup(services, "Dora Probe", Stock.Ahornweg, 7, "a", 10, 1, 3);
        const string multilineComment = "Baum liegt am Tor.\nDie Einfahrt bleibt frei.";
        var numberFirst = await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 1, 3, comment: multilineComment);
        var expected = new[] { numberFirst }.Concat(new[] { firstSameNumber, secondSameNumber }.Order(StringComparer.Ordinal))
            .Concat([numberLater, streetSecond]);
        await using var session = await Detail(services);
        var groups = session.PageNode<RegistrationsForCollectionTour>().All(node => node.HasClass("ctm-tour-street")).ToList();
        var cardIds = groups.SelectMany(group => group.All(node => node.HasClass("ctm-tour-pickup"))).Select(card => card.Attr("data-pickup-id"));
        var export = await Export(services, session, "CSV");
        var (_, rows) = await ReadCsv(export.File);
        var commentCell = export.Rows[0].Children.Where(cell => cell.Name == "td").ElementAt(4);
        var css = File.ReadAllText("src/ChristmasTreeManager/wwwroot/css/site.css");
        checks.That("P2-K3", "Die Tabellenvorschau bewahrt den Zeilenumbruch des CSV-Kommentars",
            commentCell.Text() == multilineComment && PreviewMatches(export, rows)
            && Regex.IsMatch(css, @"\.ctm-tour-export-preview td\s*\{[^}]*white-space:\s*pre-wrap\s*;"));
        checks.That("P2-K2", "Gleichnamige Straßen bleiben getrennt; Zusatz und ID lösen Gleichstände in Karten und CSV gleich auf",
            groups.Select(group => Heading(group, "h2")).SequenceEqual(["Ahornweg", "Ahornweg"])
            && cardIds.SequenceEqual(expected) && rows.Skip(1).Select(row => row[0]).SequenceEqual(expected));
        checks.That("P2-K3", "Ein Kommentar mit Zeilenumbruch bleibt in CSV ein einziges Feld",
            rows[1].Length == 7 && rows[1][4] == multilineComment);
    }

    private static void CheckStickyActions(Node page, Checks checks, string title)
    {
        var css = File.ReadAllText("src/ChristmasTreeManager/wwwroot/css/site.css");
        checks.That("P2-K5", $"{title}: Speichern verwendet die mobile Leiste über der Navigation",
            page.All(node => node.HasClass("ctm-form-actions") && node.HasClass("sticky"))
                .Any(bar => bar.All(node => node.Name == "button" && node.Attr("type") == "submit")
                    .Any(button => (button.Text().Trim() == "Speichern" || button.IsButton("Speichern"))))
            && Regex.IsMatch(css, @"@media \(max-width: 820px\)\s*\{(?:(?!@media)[\s\S])*?\.ctm-form-actions\.sticky\s*\{[^}]*position:\s*sticky;\s*bottom:\s*calc\(65px \+ env\(safe-area-inset-bottom\)\)"));
    }

    private static async Task TourPositionAndIsolation(IServiceProvider services, Checks checks)
    {
        await Store.Query(services, db => db.Streets.Where(street => street.Id == Stock.Eichenstrasse)
            .ExecuteUpdateAsync(set => set.SetProperty(street => street.CollectionTourOrderNumber, 0u)));
        var ahorn = await Stock.AddPickup(services, "Lea Probe", Stock.Ahornweg, 3, "", 10, 1, 3);
        var eiche = await Stock.AddPickup(services, "Jonas Muster", Stock.Eichenstrasse, 12, "", 10, 1, 3);
        var south = await Stock.AddPickup(services, "Karl Test", Stock.Birkenallee, 21, "", 10, 2, 6);
        string[] ids = [eiche, ahorn];
        string[] addresses = ["Musterstadt | Eichenstraße 12", "Musterstadt | Ahornweg 3"];

        await using var session = await Detail(services);
        var page = session.PageNode<RegistrationsForCollectionTour>();
        var cards = page.All(node => node.HasClass("ctm-tour-pickup"));
        var actualIds = cards.Select(card => card.Attr("data-pickup-id"));
        checks.That("P2-K2", "Tourposition geht vor Straßenname; das Detail enthält nur Abholungen der eigenen Tour",
            actualIds.SequenceEqual(ids) && cards.Select(card => Heading(card, "h3")).SequenceEqual(addresses)
            && Counts(page).SequenceEqual(["2 Straßen", "2 Abholungen", "2 Bäume"]));

        var csv = await Export(services, session, "CSV");
        var (_, csvRows) = await ReadCsv(csv.File);
        checks.That("P2-K3", "CSV und Vorschau folgen der Tourposition und schließen die Gegentour aus",
            PreviewMatches(csv, csvRows) && csvRows.Skip(1).Select(row => (row[0], row[1])).SequenceEqual(ids.Zip(addresses)));

        var excel = await Export(services, session, "Excel", openDialog: false);
        var excelRows = ReadExcel(excel.File).Select(row => row.Select(cell => cell.Value).ToArray()).ToList();
        checks.That("P2-K3", "Excel und Vorschau folgen der Tourposition und schließen die Gegentour aus",
            PreviewMatches(excel, excelRows) && excelRows.Skip(1).Select(row => (row[0], row[1])).SequenceEqual(ids.Zip(addresses)));

        var pdf = await Export(services, session, "PDF", openDialog: false);
        await using var stream = pdf.File.FileStream;
        var print = PdfText.Read(stream);
        checks.That("P2-K3", "PDF und Vorschau folgen der Tourposition und schließen die Gegentour aus",
            pdf.Count == 2 && pdf.Rows.Length == 2 && InOrder(pdf.Preview, addresses) && InOrder(print, addresses)
            && print.Contains("Summe Bäume: 2") && pdf.Preview.Contains("Summe Bäume: 2")
            && new[] { south, "Birkenallee", "Karl Test" }.All(other => !pdf.Preview.Contains(other) && !print.Contains(other)));
    }

    private static async Task EmptyExcel(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services, Stock.SuedId);
        var export = await Export(services, session, "Excel");
        var rows = ReadExcel(export.File);
        checks.That("P2-K3", "Leeres Tourdetail liefert eine gültige Excel-Datei mit genau sieben Kopfzellen",
            rows.Count == 1 && rows[0].Select(cell => cell.Value).SequenceEqual(DetailHeader.Split(','))
            && export.Count == 0 && export.Rows.Length == 0 && export.Name == export.File.FileDownloadName);
    }

    private static async Task ExportAuthentication(IServiceProvider services, Checks checks)
    {
        await SeedContactPickups(services);
        var connection = await Store.Query(services, db => Task.FromResult(db.Database.GetConnectionString()));
        var builder = WebApplication.CreateBuilder();
        var server = new PilotHttpServer();
        builder.Services.AddSingleton<IServer>(server);
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(ExportController).Assembly);
        // Wie in Program.cs: Die Dateiadressen antworten ohne Anmeldung mit 401 statt mit einer Weiterleitung.
        builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme, ProtectedAddresses.UseStatusCodes);
        builder.Services.AddAuthorization();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
        builder.Services.AddDbContext<IdentityDbContext>(options => options.UseSqlite(connection));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<AccessService>();
        builder.Services.AddScoped<ApplicationDbService>();
        builder.Services.AddScoped<ExportService>();
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<ProtectedAddresses>();
        app.MapControllers();
        await app.StartAsync();

        var options = app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "Pilot")], IdentityConstants.ApplicationScheme);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), IdentityConstants.ApplicationScheme);
        var cookie = options.TicketDataFormat.Protect(ticket);
        foreach (var endpoint in new[] { "/export/collectiontours/csv", "/export/collectiontours/excel",
            $"/export/collectiontours/{Stock.NordId}/registrations/csv", $"/export/collectiontours/{Stock.NordId}/registrations/excel",
            $"/export/collectiontours/{Stock.NordId}/registrations/pdf" })
        {
            foreach (var path in new[] { endpoint, $"{endpoint}(fileName='probe')" })
            {
                var anonymous = await server.Get(path);
                var signedIn = await server.Get(path, $"{options.Cookie.Name}={cookie}");
                checks.That("P2-K5", $"HTTP-Download verlangt Anmeldung: {path}",
                    anonymous.StatusCode == StatusCodes.Status401Unauthorized
                    && anonymous.Disposition.Length == 0 && anonymous.Size == 0 && signedIn.StatusCode == StatusCodes.Status200OK
                    && signedIn.Disposition.StartsWith("attachment;", StringComparison.Ordinal) && signedIn.Size > 0,
                    $"Ohne Anmeldung: {anonymous.StatusCode}, angemeldet: {signedIn.StatusCode}");
            }
        }
        await app.StopAsync();
    }

    private static async Task FindToursAndPickups(IServiceProvider services, Checks checks)
    {
        await Store.Query(services, async db =>
        {
            var nord = await db.CollectionTours.SingleAsync(tour => tour.Id == Stock.NordId);
            nord.CreatedBy = "Erika Erfasst";
            nord.UpdatedBy = "Arno Geändert";
            nord.CreatedAt = new DateTime(2026, 8, 2);
            nord.UpdatedAt = new DateTime(2026, 12, 8);
            for (var i = 0; i < 10; i++)
                db.CollectionTours.Add(new CollectionTourEntity { Id = $"ex-tour-west-{i}", Name = $"Tour West {i}" });
            return await db.SaveChangesAsync();
        });
        await using var list = await List(services);
        IEnumerable<Node> TourRows() => list.PageNode<CollectionTours>().All(node => node.Attr("data-tour-id") is not null);
        var nord = TourRows().First();
        if (list.PageNode<CollectionTours>().ById("tour-search") is null)
        {
            checks.Fail("P2-K2", "Tourfilter fehlt");
        }
        else
        {
            var audit = await Store.Query(services, db => db.CollectionTours.Where(tour => tour.Id == Stock.NordId)
                .Select(tour => new { tour.CreatedAt, tour.UpdatedAt }).SingleAsync());
            var paged = TourRows().Count() == 10;
            await list.ClickWithoutWaiting(list.NativeButton("Weiter"));
            paged &= TourRows().Count() == 2 && TourRows().First().Text().Contains("Tour West 8");
            await list.Type("TourSearch", "arno geändert");
            checks.That("P2-K2", "Tourliste zeigt Auditdaten, blättert und filtert nach Änderungsangaben",
                paged && list.LabelOf("tour-search") == "Sammeltouren suchen"
                && TourRows().Single().Attr("data-tour-id") == Stock.NordId
                && new[] { "Erika Erfasst", "Arno Geändert", audit.CreatedAt.ToString(), audit.UpdatedAt.ToString() }.All(value => nord.Text().Contains(value)));
            var export = await Export(services, list, "CSV");
            var (_, rows) = await ReadCsv(export.File);
            checks.That("P2-K3", "Tourlistenexport umfasst trotz Suche und Seitenwechsel alle Touren",
                export.Count == 12 && PreviewMatches(export, rows));
        }

        await SeedContactPickups(services);
        await using var detail = await Detail(services);
        var page = detail.PageNode<RegistrationsForCollectionTour>();
        if (page.ById("tour-pickup-search") is null)
        {
            checks.Fail("P2-K2", "Abholfilter fehlt");
            return;
        }
        await detail.Type("TourPickupSearch", Mail.ToUpperInvariant());
        var shown = detail.PageNode<RegistrationsForCollectionTour>().All(node => node.HasClass("ctm-tour-pickup")).Single();
        checks.That("P2-K2", "Abholungen bleiben in Karten nach E-Mail auffindbar und zeigen die Adresse und E-Mail",
            detail.LabelOf("tour-pickup-search") == "Abholungen dieser Tour suchen"
            && shown.Text().Contains(Mail) && shown.Text().Contains("Eichenstraße 12"));
        await detail.Type("TourPickupSearch", "unbekannt");
        checks.That("P2-K2", "Tourdetail meldet eine Suche ohne Treffer", detail.PageNode<RegistrationsForCollectionTour>().Text()
            .Contains("Keine Abholung gefunden"));
        var unfiltered = await Export(services, detail, "CSV");
        var (_, downloads) = await ReadCsv(unfiltered.File);
        checks.That("P2-K3", "Tourdatei und Vorschau enthalten trotz Suche alle Abholungen in Fahrreihenfolge",
            PreviewMatches(unfiltered, downloads) && downloads.Skip(1).Select(row => row[2]).SequenceEqual(["Lea Probe", "Jonas Muster"]));
    }

    private sealed record ExportRun(FileStreamResult File, string Name, int Count, string Preview, Node[] Rows);

    private static async Task<ExportRun> Export(IServiceProvider services, UiSession session, string format, bool openDialog = true)
    {
        if (openDialog)
        {
            await session.ClickWithoutWaiting(session.NativeButton("Exportieren"));
            await session.WaitFor(session.DialogOpen<CollectionTourExportDialog>, "Exportdialog öffnet sich");
        }
        await session.Choose("TourExportFormat", format);
        var tree = session.DialogNode<CollectionTourExportDialog>();
        var name = tree.ById("tour-export-filename")!.Text().Trim();
        var count = int.Parse(tree.ById("tour-export-count")!.Text().Trim(), CultureInfo.InvariantCulture);
        var preview = tree.ById("tour-export-preview")!;
        return new(await Download(services, session), name, count, preview.Text().Trim(),
            preview.All(node => node.HasClass("ctm-tour-export-row")).ToArray());
    }

    private static async Task<FileStreamResult> Download(IServiceProvider services, UiSession session)
    {
        var path = session.PathOf(Link(session.DialogNode<CollectionTourExportDialog>(), "Datei herunterladen"))!;
        var endpoint = path.TrimStart('/');
        var candidates = typeof(ExportController).GetMethods()
            .SelectMany(method => method.GetCustomAttributes<HttpGetAttribute>().Select(route => (Method: method, Template: route.Template?.TrimStart('/'))))
            .Where(item => item.Template is not null
                && Regex.IsMatch(endpoint, "^" + Regex.Escape(item.Template).Replace(@"\{collectionTourId}", "([^/]+)") + "$"))
            .ToList();
        var (method, template) = candidates.Single();
        var parameters = template!.Contains("{collectionTourId}") ? new object?[] { endpoint.Split('/')[2], null } : [null];
        await using var scope = services.CreateAsyncScope();
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService(), scope.ServiceProvider.GetRequiredService<AccessService>())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        return (FileStreamResult)await (Task<IActionResult>)method.Invoke(controller, parameters)!;
    }

    private static bool PreviewMatches(ExportRun export, List<string[]> rows)
    {
        var previewRows = export.Rows.Select(row => row.Children.Where(cell => cell.Name == "td").Select(cell => cell.Text().Trim()).ToArray());
        var expected = rows.Skip(1).Take(3).ToList();
        return export.Name == export.File.FileDownloadName && export.Count == rows.Count - 1 && export.Rows.Length == expected.Count
            && previewRows.Zip(expected).All(pair => pair.First.SequenceEqual(pair.Second));
    }

    public static async Task<(string Raw, List<string[]> Rows)> ReadCsv(FileStreamResult file)
    {
        using var reader = new StreamReader(file.FileStream);
        var raw = await reader.ReadToEndAsync();
        using var parser = new Microsoft.VisualBasic.FileIO.TextFieldParser(new StringReader(raw));
        parser.SetDelimiters(",");
        parser.TrimWhiteSpace = false;
        var rows = new List<string[]>();
        while (!parser.EndOfData) rows.Add(parser.ReadFields()!);
        return (raw, rows);
    }

    public static List<(string Value, bool IsNumber)[]> ReadExcel(FileStreamResult file)
    {
        using var stream = file.FileStream;
        using var document = SpreadsheetDocument.Open(stream, false);
        return document.WorkbookPart!.WorksheetParts.Single().Worksheet.Descendants<DocumentFormat.OpenXml.Spreadsheet.Row>()
            .Select(row => row.Elements<DocumentFormat.OpenXml.Spreadsheet.Cell>()
                .Select(cell => (cell.CellValue!.Text, cell.DataType?.Value == CellValues.Number)).ToArray())
            .ToList();
    }

    private static bool InOrder(string text, IEnumerable<string> values)
    {
        var offset = 0;
        foreach (var value in values)
        {
            var position = text.IndexOf(value, offset, StringComparison.Ordinal);
            if (position < 0) return false;
            offset = position + value.Length;
        }
        return true;
    }
}

/// <summary>
/// Annahmestellen aus Paket P3 (Issue #18): P3-K3, P3-K6 und das Beispiel E6 der Spezifikation. Die Prüfungen laufen
/// unter den Kennungen P3-K3, P3-K6 und P3-E6, im Lauf wie im Nachweis der CI.
/// </summary>
static class RegistrationPointExamples
{
    private const string Bahnhof = "Annahme Bahnhof";
    private const string BahnhofAddress = "Bahnhofstraße 2, 99999 Musterstadt";
    private const string BahnhofId = "p3-rp-bahnhof";
    private const string TesthofAddress = "Testweg 1, 99999 Musterstadt";
    private const string NameMessage = "Bitte Namen angeben.";
    private const string AddressMessage = "Bitte Adresse angeben.";
    private const string ExportHeader = "Id,Name,Address,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt";
    private const string ListAddress = "http://localhost/registration-points";

    public static async Task Run(Checks checks, TestMailbox mailbox)
    {
        var mailsBefore = mailbox.Messages.Count;
        foreach (var (test, name) in new (Func<IServiceProvider, Checks, Task> Test, string Name)[]
        {
            (E6_NewPointIsOfferedInCapture, "P3-E6"), (ListShowsPointsInGermanOrder, "Liste, P3-K3"),
            (CreateAndEditThroughLinks, "Anlegen und Bearbeiten, P3-K3"), (FieldMessages, "Feldmeldungen, P3-K3"),
            (SaveGuards, "doppeltes Absenden und Speicherfehler, P3-K3"), (EmptyListAndUnknownId, "Leerzustand und unbekannte ID, P3-K3"),
            (SharedRulesOnEveryView, "gemeinsame Regeln, P3-K6"), (ExportLinksKeepTheirAddresses, "Exportlinks, P3-K6"),
            (ExportKeepsSelectionAndOrder, "Exportauswahl, P3-K6"), (DeleteStaysReachable, "Löschen, P3-K6")
        })
        {
            await Store.Run(checks, $"Annahmestellen: {name}", async (services, databaseWasNew) =>
            {
                if (!databaseWasNew) throw new InvalidOperationException("Der Abschnitt braucht eine frische Datenbank.");
                await Stock.SeedMasterData(services);
                await test(services, checks);
            });
        }

        // G5: Die Abschnitte liefen auf frischen SQLite-Datenbanken mit dem Test-Postfach; keiner hat eine E-Mail ausgelöst.
        checks.That("P3-K6", "G5: Kein Ablauf der Annahmestellen hat eine E-Mail ausgelöst; das Test-Postfach ist unverändert",
            mailbox.Messages.Count == mailsBefore, $"vorher={mailsBefore}, nachher={mailbox.Messages.Count}");
    }

    private static Task<UiSession> List(IServiceProvider services) =>
        UiSession.Start<RegistrationPoints>(services, "registration-points", signedIn: true);

    private static Task<UiSession> Add(IServiceProvider services) =>
        UiSession.Start<AddRegistrationPoint>(services, "registration-point/add", signedIn: true);

    private static Task<UiSession> Edit(IServiceProvider services, string id) =>
        UiSession.Start<EditRegistrationPoint>(services, $"registration-point/edit/{Uri.EscapeDataString(id)}", signedIn: true);

    private static Node Link(Node scope, string label) =>
        scope.All(node => node.Name == "a" && node.Text().Trim() == label).First();

    private static List<Node> Rows(UiSession session) =>
        session.PageNode<RegistrationPoints>().All(node => node.Name == "tbody").SelectMany(body => body.All(node => node.Name == "tr")).ToList();

    private static List<string> Names(UiSession session) =>
        Rows(session).Select(row => row.All(node => node.HasClass("ctm-row-title")).Single().Text().Trim()).ToList();

    private static Node Row(UiSession session, string id) => Rows(session).Single(row => row.Attr("data-point-id") == id);

    private static string Cell(Node row, string label) =>
        row.All(node => node.Name == "td" && node.Attr("data-label") == label).Single().Text().Trim();

    private static string? Heading(UiSession session) => session.Tree().ById("page-title")?.Text().Trim();

    private static string Saved(string name) => $"Annahmestelle gespeichert: {name}. Sie steht jetzt in der Erfassung zur Auswahl.";

    private static string Shown(IEnumerable<string> values) => $"[{string.Join(", ", values)}]";

    private static Task<List<RegistrationPointEntity>> Stored(IServiceProvider services) =>
        Store.Query(services, db => db.RegistrationPoints.AsNoTracking().OrderBy(point => point.Name).ThenBy(point => point.Id).ToListAsync());

    private static Task AddPoint(IServiceProvider services, string id, string name, string address) => Store.Query(services, async db =>
    {
        db.RegistrationPoints.Add(new RegistrationPointEntity { Id = id, Name = name, Address = address });
        return await db.SaveChangesAsync();
    });

    /// <summary>Die Annahmestellen in der Auswahl „Annahmestelle“ der Erfassung: Text und Wert je Eintrag.</summary>
    private static List<(string Text, string Value)> Offered(UiSession capture) =>
        capture.Field("RegistrationPointId").All(node => node.Name == "option").Select(option => (option.Text().Trim(), option.Attr("value") ?? string.Empty)).ToList();

    private static async Task E6_NewPointIsOfferedInCapture(IServiceProvider services, Checks checks)
    {
        // Gegeben: nur die Annahmestelle „Annahmestelle Testhof“.
        var given = await Stored(services);
        checks.That("P3-E6", "Gegeben: nur die Annahmestelle „Annahmestelle Testhof“", given.Select(point => point.Name).SequenceEqual([Stock.PointName]), Shown(given.Select(point => point.Name)));

        // Wenn: Die Orga legt „Annahme Bahnhof“ mit der Adresse „Bahnhofstraße 2, 99999 Musterstadt“ an ...
        await using var session = await List(services);
        await session.Follow<AddRegistrationPoint>(Link(session.PageNode<RegistrationPoints>(), "Neue Annahmestelle"));
        checks.That("P3-E6", "Der Link „Neue Annahmestelle“ der Liste öffnet die eigene Seite „Neue Annahmestelle“, keinen Dialog",
            session.Nav.Uri == "http://localhost/registration-point/add" && session.PageShown<AddRegistrationPoint>() && Heading(session) == "Neue Annahmestelle" && session.OpenedDialogs.Count == 0,
            $"{session.Nav.Uri} | {Heading(session)} | Dialoge={session.OpenedDialogs.Count}");
        await session.Type("Name", Bahnhof);
        await session.Type("Address", BahnhofAddress);
        await session.Save(Pilot.Trigger.SaveButton);

        var stored = await Stored(services);
        var saved = stored.SingleOrDefault(point => point.Name == Bahnhof);
        checks.That("P3-E6", "„Speichern“ legt „Annahme Bahnhof“ mit der Adresse „Bahnhofstraße 2, 99999 Musterstadt“ an und wechselt zur Liste",
            stored.Count == 2 && saved?.Address == BahnhofAddress && session.Nav.Navigations.LastOrDefault() == (ListAddress, false),
            $"{Shown(stored.Select(point => $"{point.Name}: {point.Address}"))} {Shown(session.Nav.Navigations.Select(navigation => navigation.Uri))}");
        await session.Show<RegistrationPoints>();
        checks.That("P3-E6", "Die Statusausgabe der Liste meldet „Annahmestelle gespeichert: Annahme Bahnhof. Sie steht jetzt in der Erfassung zur Auswahl.“",
            session.Tree().ById("status")?.Attr("role") == "status" && session.StatusLines().SequenceEqual([Saved(Bahnhof)]), Shown(session.StatusLines()));

        // Dann: Die Liste der Annahmestellen zeigt „Annahme Bahnhof“ vor „Annahmestelle Testhof“ ...
        checks.That("P3-E6", "Die Liste der Annahmestellen zeigt „Annahme Bahnhof“ vor „Annahmestelle Testhof“",
            Names(session).SequenceEqual([Bahnhof, Stock.PointName]) && Cell(Row(session, saved?.Id ?? string.Empty), "Adresse") == BahnhofAddress, Shown(Names(session)));

        // ... und öffnet danach „Abholung erfassen“: einmal über die Aktion im Rahmen, einmal in einer neuen Sitzung mit frischem Lesekontext.
        List<(string Text, string Value)> expected = [("Bitte wählen", string.Empty), (Bahnhof, saved?.Id ?? string.Empty), (Stock.PointName, Stock.PointId)];
        await session.Follow<AddRegistration>(session.Tree().All(node => node.Name == "a" && node.HasClass("ctm-side-cta")).Single());
        checks.That("P3-E6", "„Abholung erfassen“ im Rahmen öffnet die Erfassung; die Auswahl „Annahmestelle“ bietet „Annahme Bahnhof“ unter der gespeicherten ID an",
            session.Nav.Uri == "http://localhost/registration/add" && session.LabelOf("f-RegistrationPointId") == "Annahmestelle" && Offered(session).SequenceEqual(expected),
            Shown(Offered(session).Select(option => $"{option.Text}={option.Value}")));

        await using var capture = await UiSession.Start<AddRegistration>(services, "registration/add", signedIn: true);
        var offered = Offered(capture);
        await capture.Choose("RegistrationPointId", Bahnhof);
        checks.That("P3-E6", "Die frisch geöffnete Erfassung bietet „Annahme Bahnhof“ in derselben deutschen Reihenfolge vor „Annahmestelle Testhof“ an, und die Stelle lässt sich wählen",
            offered.SequenceEqual(expected) && saved is not null && capture.Value("RegistrationPointId") == saved.Id && capture.ChosenText("RegistrationPointId") == Bahnhof,
            $"{Shown(offered.Select(option => $"{option.Text}={option.Value}"))} gewählt={capture.Value("RegistrationPointId")}");
        checks.That("P3-E6", "Keine Renderfehler", session.Errors.Count == 0 && capture.Errors.Count == 0, session.ErrorText + capture.ErrorText);
    }

    private static async Task ListShowsPointsInGermanOrder(IServiceProvider services, Checks checks)
    {
        // Zwei Stellen unterscheiden sich nur in der Großschreibung; die später sortierte ID steht zuerst in der Datenbank.
        await Stock.SeedThreePickups(services);
        await AddPoint(services, "p3-rp-zentrale", "Zentrale", "Zentralplatz 9, 99999 Musterstadt");
        await AddPoint(services, "p3-rp-doppel-b", "Doppelhof", "Hofweg 2, 99999 Musterstadt");
        await AddPoint(services, "p3-rp-doppel-a", "doppelhof", "Hofweg 1, 99999 Musterstadt");
        await AddPoint(services, "p3-rp-aerzte", "Ärztehaus", "Arztweg 3, 99999 Musterstadt");

        await using var session = await List(services);
        var page = session.PageNode<RegistrationPoints>();
        var rows = Rows(session);
        checks.That("P3-K3", "Die Liste steht nach deutschen Namensregeln: „Ärztehaus“ bei A, bei gleichem Namen entscheidet die ID",
            Names(session).SequenceEqual([Stock.PointName, "Ärztehaus", "doppelhof", "Doppelhof", "Zentrale"])
            && rows.Select(row => row.Attr("data-point-id")).SequenceEqual([Stock.PointId, "p3-rp-aerzte", "p3-rp-doppel-a", "p3-rp-doppel-b", "p3-rp-zentrale"]),
            Shown(rows.Select(row => row.Attr("data-point-id") ?? "?")));
        var testhof = Row(session, Stock.PointId);
        checks.That("P3-K3", "Jede Zeile zeigt Name, Adresse und die Zahl der Abholungen der Stelle",
            Heading(session) == "Annahmestellen" && Cell(testhof, "Adresse") == TesthofAddress && Cell(testhof, "Abholungen") == "3"
            && rows.Where(row => row.Attr("data-point-id") != Stock.PointId).All(row => Cell(row, "Abholungen") == "0") && Cell(Row(session, "p3-rp-aerzte"), "Adresse") == "Arztweg 3, 99999 Musterstadt",
            Shown(rows.Select(row => $"{Cell(row, "Adresse")}: {Cell(row, "Abholungen")}")));
        var edits = rows.Select(row => row.All(node => node.Name == "a").Single()).ToList();
        checks.That("P3-K3", "Jede Zeile hat den sichtbaren Link „Bearbeiten“ mit dem zugänglichen Namen „{Name} bearbeiten“ zur Seite dieser Stelle",
            edits.All(edit => edit.Text().Trim() == "Bearbeiten") && edits.Select(edit => edit.Attr("aria-label")).SequenceEqual(Names(session).Select(name => $"{name} bearbeiten"))
            && edits.Select(session.PathOf).SequenceEqual(rows.Select(row => $"/registration-point/edit/{row.Attr("data-point-id")}")),
            Shown(edits.Select(edit => $"{edit.Attr("aria-label")} -> {edit.Attr("href")}")));
        var create = page.All(node => node.HasClass("ctm-page-head")).Single().All(node => node.Name == "a" && node.Text().Trim() == "Neue Annahmestelle").SingleOrDefault();
        checks.That("P3-K3", "Im Kopf der Liste steht „Neue Annahmestelle“ zur eigenen Seite; kein Dialog, keine Renderfehler",
            session.PathOf(create) == "/registration-point/add" && session.OpenedDialogs.Count == 0 && session.Errors.Count == 0, $"{create?.Attr("href")} {session.ErrorText}");
    }

    private static async Task CreateAndEditThroughLinks(IServiceProvider services, Checks checks)
    {
        await using var session = await List(services);
        await session.Follow<AddRegistrationPoint>(Link(session.PageNode<RegistrationPoints>(), "Neue Annahmestelle"));
        // Leerraum um die Eingaben wird nicht gespeichert.
        await session.Type("Name", $"  {Bahnhof} ");
        await session.Type("Address", $" {BahnhofAddress}  ");
        await session.Save(Pilot.Trigger.SaveButton);
        await session.Show<RegistrationPoints>();

        // Frischer Lesekontext: Name, Adresse und der bisherige Audit-Benutzer.
        var created = (await Stored(services)).SingleOrDefault(point => point.Id != Stock.PointId);
        checks.That("P3-K3", "Anlegen über „Neue Annahmestelle“: Name und Adresse stehen ohne Leerraum in der Datenbank, erstellt vom bisherigen Audit-Benutzer",
            created is { Name: Bahnhof, Address: BahnhofAddress, CreatedBy: "Anonymous" } && created.CreatedAt > DateTime.UtcNow.AddMinutes(-10),
            created is null ? "keine neue Stelle" : $"'{created.Name}' | '{created.Address}' | {created.CreatedBy} | {created.CreatedAt:O}");
        checks.That("P3-K3", "Anlegen: Die Liste meldet die gespeicherte Stelle in der Statusausgabe und sortiert sie ein",
            session.StatusLines().SequenceEqual([Saved(Bahnhof)]) && Names(session).SequenceEqual([Bahnhof, Stock.PointName]), $"{Shown(session.StatusLines())} {Shown(Names(session))}");

        var id = created?.Id ?? string.Empty;
        await session.Follow<EditRegistrationPoint>(Link(Row(session, id), "Bearbeiten"));
        checks.That("P3-K3", "„Bearbeiten“ öffnet die eigene Seite „Annahme Bahnhof bearbeiten“ mit der ID in der Adresse und den gespeicherten Angaben; die Meldung der Liste ist weg",
            session.Nav.Uri == $"http://localhost/registration-point/edit/{id}" && Heading(session) == $"{Bahnhof} bearbeiten" && session.Value("Name") == Bahnhof
            && session.Value("Address") == BahnhofAddress && session.StatusLines().Count == 0 && session.OpenedDialogs.Count == 0,
            $"{session.Nav.Uri} | {Heading(session)} | {session.Value("Name")} | {session.Value("Address")} | {Shown(session.StatusLines())}");

        await session.Type("Name", "Zentrale Annahme");
        await session.Type("Address", "Marktplatz 5, 99999 Musterstadt");
        await session.Save(Pilot.Trigger.SaveButton);
        var navigated = session.Nav.Navigations.LastOrDefault() == (ListAddress, false);
        await session.Show<RegistrationPoints>();

        var stored = await Stored(services);
        var changed = stored.SingleOrDefault(point => point.Id == id);
        checks.That("P3-K3", "Ändern: Dieselbe Stelle trägt in der Datenbank den neuen Namen und die neue Adresse, geändert vom bisherigen Audit-Benutzer; es entsteht keine zweite",
            stored.Count == 2 && changed is { Name: "Zentrale Annahme", Address: "Marktplatz 5, 99999 Musterstadt", UpdatedBy: "Anonymous", CreatedBy: "Anonymous" } && changed.CreatedAt == created?.CreatedAt,
            Shown(stored.Select(point => $"{point.Id}: {point.Name} | {point.Address} | {point.UpdatedBy}")));
        checks.That("P3-K3", "Ändern: Die Seite wechselt zur Liste, die Statusausgabe nennt den neuen Namen, und die Liste zeigt die neue Reihenfolge",
            navigated && session.StatusLines().SequenceEqual([Saved("Zentrale Annahme")]) && Names(session).SequenceEqual([Stock.PointName, "Zentrale Annahme"])
            && Cell(Row(session, id), "Adresse") == "Marktplatz 5, 99999 Musterstadt", $"{Shown(session.StatusLines())} {Shown(Names(session))}");

        await using var capture = await UiSession.Start<AddRegistration>(services, "registration/add", signedIn: true);
        checks.That("P3-K3", "Die Erfassung bietet die geänderte Stelle sofort unter derselben ID an",
            Offered(capture).SequenceEqual([("Bitte wählen", string.Empty), (Stock.PointName, Stock.PointId), ("Zentrale Annahme", id)]), Shown(Offered(capture).Select(option => $"{option.Text}={option.Value}")));
        checks.That("P3-K3", "Anlegen und Ändern: Keine Renderfehler", session.Errors.Count == 0 && capture.Errors.Count == 0, session.ErrorText + capture.ErrorText);
    }

    private static async Task FieldMessages(IServiceProvider services, Checks checks)
    {
        var before = (await Stored(services)).Count;
        await using var session = await Add(services);
        string[] Described(string field) => (session.Field(field).Attr("aria-describedby") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Flagged(string field) => session.Field(field).Attr("aria-invalid") == "true" && Described(field).Contains($"f-{field}-err")
            && session.Tree().ById($"f-{field}-err") is { } message && message.Attr("role") == "alert" && !message.Attributes.ContainsKey("hidden");

        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P3-K3", "Ohne Angaben steht unter „Name“ „Bitte Namen angeben.“ und unter „Adresse“ „Bitte Adresse angeben.“",
            session.ErrorAt("Name") == NameMessage && session.ErrorAt("Address") == AddressMessage && session.LabelOf("f-Name") == "Name" && session.LabelOf("f-Address") == "Adresse",
            $"{session.ErrorAt("Name") ?? "keine"} | {session.ErrorAt("Address") ?? "keine"}");
        checks.That("P3-K3", "Jedes fehlerhafte Feld trägt aria-invalid und ist über aria-describedby mit seiner Meldung verknüpft; die Meldung ist ein Alarm",
            Flagged("Name") && Flagged("Address"), $"Name: {session.Field("Name").Attr("aria-invalid")} {Shown(Described("Name"))}, Adresse: {session.Field("Address").Attr("aria-invalid")} {Shown(Described("Address"))}");
        var summary = session.Tree().ById("err-summary");
        checks.That("P3-K3", "Die Fehlerliste nennt als Alarm beide Felder mit ihrer Meldung, und der Fokusaufruf geht ins erste fehlerhafte Feld",
            summary?.Attr("role") == "alert" && summary.All(node => node.Name == "button").Select(node => node.Text().Trim()).SequenceEqual([$"Name: {NameMessage}", $"Adresse: {AddressMessage}"])
            && session.Js.FocusCalls.SequenceEqual(["f-Name"]), $"{summary?.Text()} Fokus={Shown(session.Js.FocusCalls)}");
        await session.Click(summary!.All(node => node.Name == "button").Last());
        checks.That("P3-K3", "Ein Eintrag der Fehlerliste setzt den Fokus in sein Feld", session.Js.LastFocus == "f-Address", session.Js.LastFocus);

        // Nur Leerzeichen gelten als fehlend; die andere Eingabe bleibt stehen.
        await session.Type("Name", "   ");
        await session.Type("Address", BahnhofAddress);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P3-K3", "Ein Name nur aus Leerzeichen gilt als fehlend: Meldung am Namen, keine an der Adresse, die Adresse bleibt stehen, Fokus im Namen",
            session.ErrorAt("Name") == NameMessage && session.ErrorAt("Address") is null && Flagged("Name") && session.Field("Address").Attr("aria-invalid") is null
            && session.Value("Address") == BahnhofAddress && session.Js.LastFocus == "f-Name", $"{session.ErrorAt("Name")} | {session.ErrorAt("Address")} | {session.Value("Address")} | {session.Js.LastFocus}");

        await session.Type("Name", Bahnhof);
        await session.Type("Address", "  ");
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P3-K3", "Eine Adresse nur aus Leerzeichen gilt als fehlend: Meldung an der Adresse, keine am Namen, der Name bleibt stehen, Fokus in der Adresse",
            session.ErrorAt("Address") == AddressMessage && session.ErrorAt("Name") is null && Flagged("Address") && session.Field("Name").Attr("aria-invalid") is null
            && session.Value("Name") == Bahnhof && session.Js.LastFocus == "f-Address" && session.VisibleErrors().SequenceEqual([AddressMessage]),
            $"{session.ErrorAt("Name")} | {session.ErrorAt("Address")} | {session.Value("Name")} | {session.Js.LastFocus}");
        var after = (await Stored(services)).Count;
        checks.That("P3-K3", "Bei jedem Feldfehler bleibt die Seite stehen, und es entsteht keine Annahmestelle",
            after == before && session.Nav.Navigations.Count == 0 && session.PageShown<AddRegistrationPoint>() && session.Tree().ById("form-error") is null && session.OpenedDialogs.Count == 0,
            $"vorher={before}, nachher={after}, Navigationen={session.Nav.Navigations.Count}");

        await session.Type("Address", BahnhofAddress);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P3-K3", "Mit ergänzter Adresse speichert dieselbe Seite genau eine Annahmestelle",
            (await Stored(services)).Count == before + 1 && session.Nav.Navigations.SequenceEqual([(ListAddress, false)]), Shown(session.Nav.Navigations.Select(navigation => navigation.Uri)));

        // Bearbeiten: Ein geleerter Name ändert nichts an der gespeicherten Stelle.
        await using var edit = await Edit(services, Stock.PointId);
        await edit.Type("Name", string.Empty);
        await edit.Save(Pilot.Trigger.SaveButton);
        var testhof = (await Stored(services)).Single(point => point.Id == Stock.PointId);
        checks.That("P3-K3", "Bearbeiten mit geleertem Namen: Meldung am Namen, Adresse bleibt stehen, die gespeicherte Stelle bleibt unverändert",
            edit.ErrorAt("Name") == NameMessage && edit.Value("Address") == TesthofAddress && Heading(edit) == $"{Stock.PointName} bearbeiten" && edit.Js.LastFocus == "f-Name"
            && testhof is { Name: Stock.PointName, Address: TesthofAddress } && edit.Nav.Navigations.Count == 0, $"{edit.ErrorAt("Name")} | {testhof.Name} | {testhof.Address}");
        checks.That("P3-K3", "Feldmeldungen: Keine Renderfehler", session.Errors.Count == 0 && edit.Errors.Count == 0, session.ErrorText + edit.ErrorText);
    }

    private static async Task SaveGuards(IServiceProvider services, Checks checks)
    {
        var before = (await Stored(services)).Count;
        await using (var session = await Add(services))
        {
            await session.Type("Name", Bahnhof);
            await session.Type("Address", BahnhofAddress);
            await session.Save(Pilot.Trigger.SaveButton);
            await session.Save(Pilot.Trigger.SaveButton);
            var stored = await Stored(services);
            checks.That("P3-K3", "Zweimaliges Absenden erzeugt genau eine Annahmestelle und eine Navigation",
                stored.Count == before + 1 && stored.Count(point => point.Name == Bahnhof) == 1 && session.Nav.Navigations.Count == 1 && session.Errors.Count == 0,
                $"vorher={before}, nachher={stored.Count}, Navigationen={session.Nav.Navigations.Count} {session.ErrorText}");
        }

        // Die Stelle verschwindet in einem zweiten Datenkontext, während ihre Seite offen ist.
        await AddPoint(services, "p3-rp-weg", "Annahme Wegfall", "Wegfallgasse 1, 99999 Musterstadt");
        await using var edit = await Edit(services, "p3-rp-weg");
        await edit.Type("Name", "Annahme Neu");
        await edit.Type("Address", "Neuweg 2, 99999 Musterstadt");
        await Store.Query(services, db => db.RegistrationPoints.Where(point => point.Id == "p3-rp-weg").ExecuteDeleteAsync());
        await edit.Save(Pilot.Trigger.SaveButton);

        var alert = edit.Tree().ById("form-error");
        checks.That("P3-K3", "Wurde die Stelle inzwischen gelöscht, zeigt die Seite einen deutschen Hinweis mit Alarmrolle",
            alert?.Attr("role") == "alert" && alert.Text().Contains("Die Annahmestelle konnte nicht gespeichert werden.") && alert.Text().Contains("Ihre Eingaben stehen noch da.")
            && !alert.Text().Contains("Item no longer available"), alert?.Text() ?? "kein Hinweis");
        var remaining = await Stored(services);
        checks.That("P3-K3", "Gescheitertes Speichern: keine Navigation, keine neue oder geänderte Stelle, die Eingaben bleiben stehen",
            edit.Nav.Navigations.Count == 0 && edit.PageShown<EditRegistrationPoint>() && edit.Value("Name") == "Annahme Neu" && edit.Value("Address") == "Neuweg 2, 99999 Musterstadt"
            && remaining.Count == before + 1 && remaining.All(point => point.Name != "Annahme Neu") && edit.StatusLines().Count == 0 && edit.Errors.Count == 0,
            $"Navigationen={edit.Nav.Navigations.Count} {Shown(remaining.Select(point => point.Name))} {edit.ErrorText}");
    }

    private static async Task EmptyListAndUnknownId(IServiceProvider services, Checks checks)
    {
        foreach (var address in new[] { "registration-point/edit/gibt-es-nicht", "registration-point/edit" })
        {
            await using var unknown = await UiSession.Start<EditRegistrationPoint>(services, address, signedIn: true);
            var page = unknown.PageNode<EditRegistrationPoint>();
            var back = page.All(node => node.Name == "a").ToList();
            checks.That("P3-K3", $"Adresse „/{address}“ zeigt „Annahmestelle nicht gefunden“ mit dem Rückweg „Alle Annahmestellen“ und kein Formular",
                Heading(unknown) == "Annahmestelle nicht gefunden" && back.Count == 1 && back[0].Text().Trim() == "Alle Annahmestellen" && unknown.PathOf(back[0]) == "/registration-points"
                && page.All(node => node.Name is "form" or "input" or "button").Count() == 0 && unknown.Errors.Count == 0, $"{Heading(unknown)} {unknown.ErrorText}");
        }

        await Store.Query(services, db => db.RegistrationPoints.ExecuteDeleteAsync());
        await using var session = await List(services);
        var empty = session.PageNode<RegistrationPoints>().All(node => node.HasClass("ctm-empty")).SingleOrDefault();
        var action = empty?.All(node => node.Name == "a").SingleOrDefault();
        checks.That("P3-K3", "Ohne Annahmestellen zeigt die Liste „Noch keine Annahmestelle“ mit „Neue Annahmestelle“ statt einer Tabelle",
            empty?.All(node => node.Name == "h2").Single().Text().Trim() == "Noch keine Annahmestelle" && action?.Text().Trim() == "Neue Annahmestelle" && session.PathOf(action) == "/registration-point/add"
            && session.PageNode<RegistrationPoints>().All(node => node.Name == "table").Count() == 0 && session.Errors.Count == 0, $"{empty?.Text()} {session.ErrorText}");

        await session.Follow<AddRegistrationPoint>(action!);
        await session.Type("Name", Stock.PointName);
        await session.Type("Address", TesthofAddress);
        await session.Save(Pilot.Trigger.SaveButton);
        await session.Show<RegistrationPoints>();
        checks.That("P3-K3", "Aus dem Leerzustand angelegt, steht die erste Annahmestelle in der Liste", Names(session).SequenceEqual([Stock.PointName]) && session.Errors.Count == 0, Shown(Names(session)));
    }

    /// <summary>Die gemeinsamen Regeln am Markup jeder Ansicht: Liste mit Zeilen und leer, „Neue Annahmestelle“, Bearbeiten, beide auch im Fehlerzustand, und die Seite ohne Treffer.</summary>
    private static async Task SharedRulesOnEveryView(IServiceProvider services, Checks checks)
    {
        await Stock.SeedThreePickups(services);
        await AddPoint(services, BahnhofId, Bahnhof, BahnhofAddress);

        await using var list = await List(services);
        await using var add = await Add(services);
        await using var addInvalid = await Add(services);
        await addInvalid.Save(Pilot.Trigger.SaveButton);
        await using var edit = await Edit(services, Stock.PointId);
        await using var editInvalid = await Edit(services, Stock.PointId);
        await editInvalid.Type("Name", " ");
        await editInvalid.Type("Address", string.Empty);
        await editInvalid.Save(Pilot.Trigger.SaveButton);
        await using var unknown = await Edit(services, "gibt-es-nicht");
        var listRows = Rows(list);
        var configuration = services.GetRequiredService<IConfiguration>();

        // Die leere Liste zuletzt: Die übrigen Ansichten sind schon gerendert.
        await Store.Query(services, db => db.RegistrationPoints.ExecuteDeleteAsync());
        await using var emptyList = await List(services);

        var forms = new (string Name, UiSession Session, Node Page)[]
        {
            ("Neue Annahmestelle", add, add.PageNode<AddRegistrationPoint>()), ("Neue Annahmestelle mit Fehlern", addInvalid, addInvalid.PageNode<AddRegistrationPoint>()),
            ("Bearbeiten", edit, edit.PageNode<EditRegistrationPoint>()), ("Bearbeiten mit Fehlern", editInvalid, editInvalid.PageNode<EditRegistrationPoint>())
        };
        (string Name, UiSession Session, Node Page)[] views =
        [
            .. forms, ("Liste", list, list.PageNode<RegistrationPoints>()), ("leere Liste", emptyList, emptyList.PageNode<RegistrationPoints>()),
            ("Annahmestelle nicht gefunden", unknown, unknown.PageNode<EditRegistrationPoint>())
        ];

        // Schaltflächen und Links in Knopfform: Klasse des Rahmens und mindestens 44 Pixel.
        var used = new HashSet<string>();
        var unstyled = new List<string>();
        foreach (var (name, _, page) in views)
        {
            foreach (var control in page.All(node => node.Name is "button" or "a"))
            {
                var classes = (control.Attr("class") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray();
                if (classes.Contains("ctm-btn") || classes.Contains("ctm-link-btn")) used.Add(string.Join(" ", classes));
                else unstyled.Add($"{name}: <{control.Name} class=\"{control.Attr("class")}\">{control.Text().Trim()}");
            }
        }
        var small = Rules.ButtonClassesBelow44(used);
        checks.That("P3-K6", "Jede Schaltfläche und jeder Link in Knopfform der Annahmestellen-Seiten nutzt ctm-btn oder ctm-link-btn",
            unstyled.Count == 0 && new[] { "ctm-btn", "ctm-btn primary", "ctm-btn small", "ctm-btn ghost", "ctm-btn danger", "ctm-link-btn" }.All(used.Contains), $"{Shown(unstyled)} verwendet={Shown(used)}");
        checks.That("P3-K6", $"Keine der {used.Count} verwendeten Klassenkombinationen liegt unter 44 Pixeln; Felder sind ebenfalls mindestens 44 Pixel hoch",
            small.Count == 0 && Regex.IsMatch(Rules.StyleBody(".ctm-field input, .ctm-field select, .ctm-field textarea"), @"min-height:\s*44px"), Shown(small));

        // Tabelle mit den Klassen und Beschriftungen, an denen die Kartenregeln für das Smartphone greifen.
        var table = list.PageNode<RegistrationPoints>().All(node => node.Name == "table").Single();
        var cells = listRows.Select(row => row.Children.Where(child => child.Name == "td").ToList()).ToList();
        checks.That("P3-K6", "Die Tabelle nutzt ctm-table mit title-cell, data-label „Adresse“ und „Abholungen“ sowie action-cell in jeder Zeile",
            table.HasClass("ctm-table") && cells.Count == 2 && cells.All(row => row.Count == 4 && row[0].HasClass("title-cell") && row[1].Attr("data-label") == "Adresse"
                && row[2].Attr("data-label") == "Abholungen" && row[2].HasClass("num") && row[3].HasClass("action-cell") && row[3].All(node => node.Name == "a").Count() == 1)
            && table.All(node => node.Name == "th").All(header => header.Attr("scope") == "col") && table.All(node => node.Name == "caption").Single().Text().Trim() == "Annahmestellen",
            Shown(cells.SelectMany(row => row.Select(cell => $"{cell.Attr("class")}/{cell.Attr("data-label")}"))));
        checks.That("P3-K6", "Stylesheet: Am Smartphone werden die Zeilen zu Karten mit Beschriftung je Angabe, „Bearbeiten“ steht in voller Breite darunter",
            Rules.StyleBody(".ctm-table thead", phone: true) == "display: none;" && Rules.StyleBody(".ctm-table td[data-label]::before", phone: true).Contains("content: attr(data-label)")
            && Rules.StyleBody(".ctm-table td.title-cell", phone: true).Contains("display: block") && Rules.StyleBody(".ctm-table td.action-cell", phone: true).Contains("display: block")
            && Rules.StyleBody(".ctm-row-actions .ctm-btn", phone: true).Contains("width: 100%") && listRows.All(row => row.All(node => node.HasClass("ctm-row-actions")).Count() == 1),
            Rules.StyleBody(".ctm-table td.action-cell", phone: true));
        checks.That("P3-K6", "Die Zeilenaktion ist ein sichtbarer Link; keine Zeile braucht einen Doppelklick, und keine Ansicht öffnet einen Dialog",
            listRows.All(row => !row.Events.ContainsKey("ondblclick") && row.All(node => node.Name == "a" && node.Text().Trim() == "Bearbeiten" && node.Attr("href") is not null).Count() == 1)
            && views.All(view => view.Session.OpenedDialogs.Count == 0), Shown(listRows.Select(row => string.Join("/", row.Events.Keys))));

        // Formulare: Speicherleiste, Beschriftungen, einspaltiges Layout.
        var bars = forms.Select(form => (form.Name, Bars: form.Page.All(node => node.HasClass("ctm-form-actions") && node.HasClass("sticky")).ToList())).ToList();
        checks.That("P3-K6", "Die Aktionsleiste jedes Formulars trägt ctm-form-actions sticky und enthält „Speichern“ und „Abbrechen“ zur Liste",
            bars.All(form => form.Bars.Count == 1 && form.Bars[0].All(node => node.Name == "button" && node.Attr("type") == "submit" && node.Text().Trim() == "Speichern").Count() == 1
                && form.Bars[0].All(node => node.Name == "a" && node.Text().Trim() == "Abbrechen" && node.Attr("href") == "registration-points").Count() == 1),
            Shown(bars.Select(form => $"{form.Name}: {form.Bars.Count}")));
        checks.That("P3-K6", "Stylesheet: Die Speicherleiste klebt am Smartphone über der unteren Navigation; das einspaltige Formular ist auf den Rahmen begrenzt",
            Rules.StyleBody(".ctm-form-actions.sticky", phone: true).Contains("position: sticky") && Rules.StyleBody(".ctm-form-actions.sticky", phone: true).Contains("bottom: calc(65px + env(safe-area-inset-bottom))")
            && Rules.StyleBody(".ctm-form-layout.single") == "grid-template-columns: minmax(0, 720px);" && Rules.StyleBody(".ctm-form-actions .ctm-spacer") == "flex: 1;"
            && forms.All(form => form.Page.All(node => node.HasClass("ctm-form-layout") && node.HasClass("single")).Count() == 1),
            $"{Rules.StyleBody(".ctm-form-actions.sticky", phone: true)} | {Rules.StyleBody(".ctm-form-layout.single")}");
        var unlabelled = forms.SelectMany(form => Markup.FieldsWithoutLabel(form.Page).Select(field => $"{form.Name}: {field}")).ToList();
        checks.That("P3-K6", "Jedes Feld hat eine verknüpfte Beschriftung: „Name“ und „Adresse“, beide als Pflichtfeld gekennzeichnet",
            unlabelled.Count == 0 && forms.All(form => form.Page.All(node => node.Name is "input" or "select" or "textarea").Select(field => form.Session.LabelOf(field.Attr("id")!)).SequenceEqual(["Name", "Adresse"])
                && form.Page.All(node => node.Name == "input").All(field => field.Attr("aria-required") == "true")), Shown(unlabelled));
        var tabIndexes = views.SelectMany(view => Markup.PositiveTabIndexes(view.Session.Tree())).ToList();
        checks.That("P3-K6", "Kein positives tabindex im Rahmen und auf den Annahmestellen-Seiten", tabIndexes.Count == 0, Shown(tabIndexes));
        checks.That("P3-K6", "Stylesheet: Der blaue Fokusrahmen gilt im ganzen Rahmen und damit für Links, Schaltflächen und Felder dieser Seiten",
            Regex.IsMatch(Rules.StyleBody(".ctm-app :focus-visible"), @"outline:\s*3px solid var\(--ctm-focus\)"), Rules.StyleBody(".ctm-app :focus-visible"));

        // Fehlerzustand: deutsche Meldungen, Alarmrolle, Fokusaufruf, Eingaben bleiben.
        checks.That("P3-K6", "Im Fehlerzustand stehen deutsche Meldungen am Feld, die Fehlerliste ist ein Alarm, der Fokusaufruf geht ins erste fehlerhafte Feld, und die Seite bleibt",
            new[] { addInvalid, editInvalid }.All(form => form.VisibleErrors().SequenceEqual([NameMessage, AddressMessage]) && form.Tree().ById("err-summary")?.Attr("role") == "alert"
                && form.Js.LastFocus == "f-Name" && form.Nav.Navigations.Count == 0) && editInvalid.Value("Name") == " " && Heading(editInvalid) == $"{Stock.PointName} bearbeiten",
            $"{Shown(addInvalid.VisibleErrors())} {Shown(editInvalid.VisibleErrors())}");

        // Rahmen: Statusausgabe, aktiver Menüeintrag, Rückweg.
        string? Back(UiSession session) => session.Tree().All(node => node.Name == "a" && node.HasClass("ctm-back")).Select(link => $"{link.Text().Trim()} -> {session.PathOf(link)}").SingleOrDefault();
        string? Current(UiSession session, string menu) => session.Tree().All(node => node.Name == "nav" && node.Attr("aria-label") == menu).Single()
            .All(node => node.Name == "a" && node.Attr("aria-current") == "page").Select(link => link.Text().Trim()).SingleOrDefault();
        checks.That("P3-K6", "Jede Ansicht steht im gemeinsamen Rahmen mit Statusausgabe; aktiv sind „Annahmestellen“ links und „Mehr“ unten",
            views.All(view => view.Session.Tree().Component is MainLayout && view.Session.Tree().ById("status")?.Attr("role") == "status"
                && Current(view.Session, "Hauptmenü") == "Annahmestellen" && Current(view.Session, "Hauptmenü unten") == "Mehr"),
            Shown(views.Select(view => $"{view.Name}: {Current(view.Session, "Hauptmenü")}/{Current(view.Session, "Hauptmenü unten")}")));
        checks.That("P3-K6", "Rückweg: Die Unterseiten zeigen im Rahmen „Alle Annahmestellen“ zur Liste, die Liste selbst keinen Rückweg",
            new[] { add, addInvalid, edit, editInvalid, unknown }.All(session => Back(session) == "Alle Annahmestellen -> /registration-points") && Back(list) is null && Back(emptyList) is null,
            Shown(views.Select(view => $"{view.Name}: {Back(view.Session) ?? "keiner"}")));

        // Adressen und Zugriffsschutz bleiben.
        string[] Routes(Type page) => page.GetCustomAttributes<RouteAttribute>().Select(route => route.Template).Order(StringComparer.Ordinal).ToArray();
        checks.That("P3-K6", "Die bisherigen Adressen bleiben und verlangen die Anmeldung; Bearbeiten nimmt die ID aus der Adresse",
            Routes(typeof(RegistrationPoints)).SequenceEqual(["/registration-points"]) && Routes(typeof(AddRegistrationPoint)).SequenceEqual(["/registration-point/add"])
            && Routes(typeof(EditRegistrationPoint)).SequenceEqual(["/registration-point/edit", "/registration-point/edit/{Id}"])
            && new[] { typeof(RegistrationPoints), typeof(AddRegistrationPoint), typeof(EditRegistrationPoint) }.All(page => page.IsDefined(typeof(AuthorizeAttribute))),
            Shown(Routes(typeof(EditRegistrationPoint))));

        // Die englischen Resttexte und der alte Name der heutigen Seiten kommen nicht mehr vor.
        string[] leftovers = ["Add", "Address", "Addresse", "is required", "Cannot save", "Item no longer available", "Another user", "Reload", "Close", "Anmeldestelle", "Abbruch", "Error", "Export "];
        var found = views.SelectMany(view => leftovers.Where(word => Regex.IsMatch(view.Page.Text() + " " + string.Join(" ", view.Page.All(node => node.Attr("aria-label") is not null).Select(node => node.Attr("aria-label"))) + " ",
            $@"(?<![\p{{L}}]){Regex.Escape(word.Trim())}(?![\p{{L}}])")).Select(word => $"{view.Name}: {word}")).ToList();
        checks.That("P3-K3", "Die englischen Resttexte und „Anmeldestelle“ der heutigen Seiten kommen auf keiner Ansicht mehr vor", found.Count == 0, Shown(found));

        // G5: echte Komponenten im echten Rahmen, frische SQLite-Datenbank, Test-Postfach statt Mailserver.
        checks.That("P3-K6", "G5: Die Prüfungen rendern die echten Seiten im Rahmen gegen eine frische SQLite-Datenbank; die Mail-Einstellungen zeigen auf das Test-Postfach",
            list.PageShown<RegistrationPoints>() && add.PageShown<AddRegistrationPoint>() && edit.PageShown<EditRegistrationPoint>()
            && await Store.Query(services, db => Task.FromResult(db.Database.ProviderName)) == "Microsoft.EntityFrameworkCore.Sqlite"
            && IPAddress.TryParse(configuration.GetValue<string>("Smtp:Host"), out var host) && IPAddress.IsLoopback(host) && configuration.GetValue<int>("Smtp:Port") == Store.Mailbox?.Port,
            $"Smtp={configuration.GetValue<string>("Smtp:Host")}:{configuration.GetValue<int>("Smtp:Port")}");
        var errors = views.Where(view => view.Session.Errors.Count > 0).Select(view => $"{view.Name}: {view.Session.ErrorText}").ToList();
        checks.That("P3-K6", "Gemeinsame Regeln: Keine Renderfehler auf den sieben Ansichten", errors.Count == 0 && views.Length == 7, Shown(errors));
    }

    /// <summary>Übergang bis zum Export-Paket: beschriftete Links auf die bisherigen Adressen, ohne Auswahl für alle Annahmestellen.</summary>
    private static async Task ExportLinksKeepTheirAddresses(IServiceProvider services, Checks checks)
    {
        // „Annahme Bahnhof“ steht in der Datenbank hinter dem Testhof und in der Datei davor.
        await AddPoint(services, BahnhofId, Bahnhof, BahnhofAddress);
        await using var session = await List(services);
        var head = session.PageNode<RegistrationPoints>().All(node => node.HasClass("ctm-page-head")).Single();
        var group = head.All(node => node.HasClass("ctm-export")).Single();
        var links = group.All(node => node.Name == "a").ToList();
        var targets = links.Select(link => Uri.UnescapeDataString(session.PathOf(link) ?? string.Empty)).ToList();
        checks.That("P3-K6", "Im Kopf der Liste steht die Aktion „Exportieren“ mit den Links „CSV“ und „Excel“ in Knopfform",
            group.Attr("role") == "group" && session.Tree().ById(group.Attr("aria-labelledby") ?? string.Empty)?.Text().Trim() == "Exportieren"
            && links.Select(link => link.Text().Trim()).SequenceEqual(["CSV", "Excel"]) && links.All(link => link.HasClass("ctm-btn") && link.HasClass("small") && link.Attributes.ContainsKey("download"))
            && links.Select(link => link.Attr("aria-label")).SequenceEqual(["Annahmestellen exportieren als CSV", "Annahmestellen exportieren als Excel"]), group.Text());
        checks.That("P3-K6", "Die Links führen ohne Skript auf die bisherigen Adressen export/registrationpoints/csv und export/registrationpoints/excel und sind per Tastatur erreichbar",
            targets.SequenceEqual(["/export/registrationpoints/csv(fileName='RegistrationPoints')?$orderby=Name,Id", "/export/registrationpoints/excel(fileName='RegistrationPoints')?$orderby=Name,Id"])
            && links.All(link => link.Events.Count == 0 && link.Attr("tabindex") is null), Shown(targets));

        var csv = await Download(services, targets[0]);
        var (_, csvRows) = await CollectionExamples.ReadCsv(csv);
        checks.That("P3-K6", "Die CSV-Datei hinter dem Link enthält alle Annahmestellen mit den sieben bisherigen Spalten, nach Namen",
            csv.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Annahmestellen.csv" && string.Join(",", csvRows[0]) == ExportHeader && csvRows.Count == 3 && csvRows.All(row => row.Length == 7)
            && csvRows.Skip(1).Select(row => (row[0], row[1], row[2])).SequenceEqual([(BahnhofId, Bahnhof, BahnhofAddress), (Stock.PointId, Stock.PointName, TesthofAddress)]),
            Shown(csvRows.Select(row => string.Join(";", row))));
        var excel = await Download(services, targets[1]);
        var excelRows = CollectionExamples.ReadExcel(excel).Select(row => row.Select(cell => cell.Value).ToArray()).ToList();
        checks.That("P3-K6", "Die Excel-Datei hinter dem Link enthält dieselben Spalten und Zeilen in derselben Reihenfolge",
            excel.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Annahmestellen.xlsx" && string.Join(",", excelRows[0]) == ExportHeader && excelRows.Count == 3
            && excelRows.Skip(1).Select(row => (row[0], row[1], row[2])).SequenceEqual([(BahnhofId, Bahnhof, BahnhofAddress), (Stock.PointId, Stock.PointName, TesthofAddress)]),
            Shown(excelRows.Select(row => string.Join(";", row))));
        checks.That("P3-K6", "Exportlinks: Keine Navigation durch die Seite selbst, keine Renderfehler", session.Nav.Navigations.Count == 0 && session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>
    /// Übergang bis zum Export-Paket: Wie bisher lässt sich eine Auswahl in eigener Reihenfolge exportieren. Die Liste selbst
    /// hat keine Suche; „Auswahl exportieren“ gibt Filter und Sortierung an die bisherigen Adressen weiter.
    /// </summary>
    private static async Task ExportKeepsSelectionAndOrder(IServiceProvider services, Checks checks)
    {
        const string lindeId = "p3-rp-linde";
        const string linde = "Hof \"Zur Linde\" \\ O'Neil & Söhne +1 #2 100%";
        const string orga = "orga@beispiel.de";
        const string annahme = "annahme@beispiel.de";
        await AddPoint(services, BahnhofId, Bahnhof, BahnhofAddress);
        await AddPoint(services, lindeId, linde, "Lindenweg 5, 99999 Musterstadt");
        await Store.Query(services, async db =>
        {
            foreach (var point in await db.RegistrationPoints.ToListAsync())
            {
                (point.CreatedBy, point.UpdatedBy, var created, var updated) = point.Id switch
                {
                    BahnhofId => (annahme, orga, 2, 5),
                    lindeId => (annahme, string.Empty, 3, 3),
                    _ => (orga, string.Empty, 1, 1)
                };
                point.CreatedAt = new DateTime(2026, 1, created, 8, 0, 0, DateTimeKind.Utc);
                point.UpdatedAt = new DateTime(2026, 1, updated, 8, 0, 0, DateTimeKind.Utc);
            }
            return await db.SaveChangesAsync();
        });
        var stored = await Stored(services);
        string[] allByName = [BahnhofId, Stock.PointId, lindeId];

        await using var session = await List(services);
        Node Page() => session.PageNode<RegistrationPoints>();
        Node Group() => Page().All(node => node.HasClass("ctm-export")).Single();
        // Der Pfad lesbar, die Abfrage so kodiert, wie der Browser sie sendet.
        List<string> Targets() => Group().All(node => node.Name == "a").Select(link => session.PathOf(link)!.Split('?', 2)).Select(parts => $"{Uri.UnescapeDataString(parts[0])}?{parts[1]}").ToList();
        string? Hint() => session.Tree().ById("export-hint")?.Text().Trim();
        bool HintDescribesGroup() => Group().Attr("aria-describedby") == "export-hint" && Group().All(node => node.Attr("id") == "export-hint" && node.HasClass("ctm-hint")).Count() == 1;
        async Task<List<string>> CsvIds()
        {
            var file = await Download(services, Targets()[0]);
            var (_, rows) = await CollectionExamples.ReadCsv(file);
            return file.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Annahmestellen.csv" && string.Join(",", rows[0]) == ExportHeader ? rows.Skip(1).Select(row => row[0]).ToList() : ["unerwartete Datei"];
        }
        async Task<List<string>> ExcelIds()
        {
            var file = await Download(services, Targets()[1]);
            var rows = CollectionExamples.ReadExcel(file).Select(row => row.Select(cell => cell.Value).ToArray()).ToList();
            return file.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Annahmestellen.xlsx" && string.Join(",", rows[0]) == ExportHeader ? rows.Skip(1).Select(row => row[0]).ToList() : ["unerwartete Datei"];
        }
        async Task Choose(string text, string sort, string direction)
        {
            await session.Type("ExportText", text);
            await session.Choose("ExportSort", sort);
            await session.Choose("ExportDirection", direction);
        }
        const string defaultQuery = "?$orderby=Name,Id";
        string[] defaultTargets = [$"/export/registrationpoints/csv(fileName='RegistrationPoints'){defaultQuery}", $"/export/registrationpoints/excel(fileName='RegistrationPoints'){defaultQuery}"];
        var listNames = Names(session);

        // Aufbau: aufklappbar unter dem Kopf, beschriftete Felder; ohne Auswahl bleibt alles wie im Entwurf.
        var choice = Page().All(node => node.Name == "details").Single();
        var fields = choice.All(node => node.Name is "input" or "select").ToList();
        string[] sorts = ["Name", "Adresse", "Erstelldatum", "Ersteller", "Änderungsdatum", "Bearbeiter"];
        checks.That("P3-K6", "Unter dem Kopf der Liste steht aufklappbar „Auswahl exportieren“ mit den beschrifteten Feldern „Enthält“, „Sortieren nach“ und „Reihenfolge“",
            choice.HasClass("ctm-more") && choice.Attr("open") is null && choice.All(node => node.Name == "summary").Single().Text().Trim() == "Auswahl exportieren"
            && Markup.FieldsWithoutLabel(Page()).Count == 0 && fields.Select(field => session.LabelOf(field.Attr("id")!)).SequenceEqual(["Enthält", "Sortieren nach", "Reihenfolge"])
            && choice.All(node => node.HasClass("ctm-field")).Select(wrap => wrap.All(node => node.Name is "input" or "select").Count()).SequenceEqual([1, 1, 1]) && fields.All(field => !field.Attributes.ContainsKey("disabled")) && Regex.IsMatch(Rules.StyleBody(".ctm-more summary"), @"min-height:\s*44px")
            && session.Tree().ById(session.Field("ExportText").Attr("aria-describedby") ?? string.Empty)?.Text().Trim() == "Name, Adresse, Ersteller oder Bearbeiter. Groß- und Kleinschreibung zählt."
            && session.Field("ExportSort").All(node => node.Name == "option").Select(option => option.Text().Trim()).SequenceEqual(sorts)
            && session.Field("ExportDirection").All(node => node.Name == "option").Select(option => option.Text().Trim()).SequenceEqual(["Aufsteigend", "Absteigend"]),
            $"{choice.Text().Trim()} | ohne Beschriftung: {Shown(Markup.FieldsWithoutLabel(Page()))}");
        checks.That("P3-K6", "Ohne Auswahl bleiben die Links bei allen Annahmestellen nach Namen, und im Kopf steht kein Hinweis",
            Targets().SequenceEqual(defaultTargets) && Hint() is null && Group().Attr("aria-describedby") is null && session.ChosenText("ExportSort") == "Name" && session.ChosenText("ExportDirection") == "Aufsteigend"
            && (await CsvIds()).SequenceEqual(allByName), $"{Shown(Targets())} | {Hint()}");

        // Auswahl über den Text: nur die passende Annahmestelle steht in beiden Dateien.
        await session.Type("ExportText", "Bahnhof");
        const string bahnhofFilter = "x => x.Name.Contains(\"Bahnhof\") || x.Address.Contains(\"Bahnhof\") || x.CreatedBy.Contains(\"Bahnhof\") || x.UpdatedBy.Contains(\"Bahnhof\")";
        checks.That("P3-K6", "„Enthält: Bahnhof“ gibt Filter und Sortierung an die bisherigen Adressen weiter; der Hinweis im Kopf nennt „1 von 3 Annahmestellen“",
            Targets().Select(target => Uri.UnescapeDataString(target)).SequenceEqual(defaultTargets.Select(target => target.Replace(defaultQuery, $"?$filter={bahnhofFilter}&$orderby=Name,Id")))
            && Hint() == "Die Dateien enthalten 1 von 3 Annahmestellen, sortiert nach Name aufsteigend." && HintDescribesGroup(), $"{Shown(Targets())} | {Hint()}");
        var bahnhofCsv = await CsvIds();
        var bahnhofExcel = await ExcelIds();
        checks.That("P3-K6", "Die CSV- und die Excel-Datei hinter den Links enthalten dann nur „Annahme Bahnhof“, mit den sieben bisherigen Spalten",
            bahnhofCsv.SequenceEqual([BahnhofId]) && bahnhofExcel.SequenceEqual([BahnhofId]), $"CSV={Shown(bahnhofCsv)} Excel={Shown(bahnhofExcel)}");

        // Der Text wird in Name, Adresse, Ersteller und Bearbeiter gesucht; Groß- und Kleinschreibung zählt.
        var found = new List<string>();
        foreach (var (text, expected, count) in new (string Text, string[] Expected, int Count)[]
        {
            ("Testhof", [Stock.PointId], 1), ("Lindenweg", [lindeId], 1), (orga, [BahnhofId, Stock.PointId], 2), ("annahme@", [BahnhofId, lindeId], 2),
            ("  Bahnhof  ", [BahnhofId], 1), ("bahnhof", [], 0), ("Musterstadt", allByName, 3)
        })
        {
            await session.Type("ExportText", text);
            var ids = await CsvIds();
            if (!ids.SequenceEqual(expected) || !(await ExcelIds()).SequenceEqual(expected) || Hint() != $"Die Dateien enthalten {count} von 3 Annahmestellen, sortiert nach Name aufsteigend.")
                found.Add($"{text}: {Shown(ids)} | {Hint()}");
        }
        checks.That("P3-K6", "Der Text wird in Name, Adresse, Ersteller und Bearbeiter gesucht, ohne Leerraum am Rand; Groß- und Kleinschreibung zählt; die Zahl im Hinweis stimmt mit der Datei überein",
            found.Count == 0, Shown(found));

        // Sonderzeichen bleiben Suchtext: Sie verändern weder die Adresse noch den Filter.
        await session.Type("ExportText", linde);
        var lindeIds = await CsvIds();
        var lindeHint = Hint();
        await session.Type("ExportText", "\") || true || x.Name.Contains(\"");
        var breakOut = await CsvIds();
        checks.That("P3-K6", "Anführungszeichen, Rückstrich, &, +, # und % im Text bleiben Suchtext: Die Datei enthält genau die passende Stelle, ein Ausbruch aus dem Filter findet nichts",
            lindeIds.SequenceEqual([lindeId]) && lindeHint == "Die Dateien enthalten 1 von 3 Annahmestellen, sortiert nach Name aufsteigend."
            && breakOut.Count == 0 && Hint() == "Die Dateien enthalten 0 von 3 Annahmestellen, sortiert nach Name aufsteigend.", $"{Shown(lindeIds)} | {lindeHint} | {Shown(breakOut)} | {Hint()}");

        // Eigene Reihenfolge: jede Spalte der bisherigen Liste, auf- und absteigend, bei Gleichstand nach ID.
        await Choose(string.Empty, "Änderungsdatum", "Absteigend");
        var newestCsv = await CsvIds();
        var newestExcel = await ExcelIds();
        checks.That("P3-K6", "„Sortieren nach Änderungsdatum, absteigend“ ohne Text liefert alle Annahmestellen in dieser Reihenfolge, in CSV und Excel",
            Targets().Select(target => Uri.UnescapeDataString(target)).SequenceEqual(defaultTargets.Select(target => target.Replace(defaultQuery, "?$orderby=UpdatedAt desc,Id")))
            && Hint() == "Die Dateien enthalten alle Annahmestellen, sortiert nach Änderungsdatum absteigend." && HintDescribesGroup()
            && newestCsv.SequenceEqual([BahnhofId, lindeId, Stock.PointId]) && newestExcel.SequenceEqual(newestCsv), $"{Shown(Targets())} | {Hint()} | {Shown(newestCsv)}");
        var keys = new Func<RegistrationPointEntity, string>[]
        {
            point => point.Name, point => point.Address, point => point.CreatedAt.ToString("O", CultureInfo.InvariantCulture), point => point.CreatedBy,
            point => point.UpdatedAt.ToString("O", CultureInfo.InvariantCulture), point => point.UpdatedBy
        };
        var wrongOrder = new List<string>();
        for (var index = 0; index < sorts.Length; index++)
        {
            foreach (var descending in new[] { false, true })
            {
                await Choose(string.Empty, sorts[index], descending ? "Absteigend" : "Aufsteigend");
                var expected = (descending ? stored.OrderByDescending(keys[index], StringComparer.Ordinal) : stored.OrderBy(keys[index], StringComparer.Ordinal))
                    .ThenBy(point => point.Id, StringComparer.Ordinal).Select(point => point.Id).ToList();
                var ids = await CsvIds();
                if (!ids.SequenceEqual(expected)) wrongOrder.Add($"{sorts[index]} {(descending ? "absteigend" : "aufsteigend")}: {Shown(ids)} statt {Shown(expected)}");
            }
        }
        checks.That("P3-K6", "Jede der sechs Spalten sortiert die Datei auf- und absteigend, bei Gleichstand nach ID", wrongOrder.Count == 0 && stored.Count == 3, Shown(wrongOrder));

        // Auswahl und Reihenfolge zusammen.
        await Choose("annahme@", "Name", "Absteigend");
        var combinedCsv = await CsvIds();
        var combinedExcel = await ExcelIds();
        checks.That("P3-K6", "Auswahl und Reihenfolge wirken zusammen: „annahme@“ nach Name absteigend liefert die Linde vor dem Bahnhof",
            combinedCsv.SequenceEqual([lindeId, BahnhofId]) && combinedExcel.SequenceEqual(combinedCsv)
            && Hint() == "Die Dateien enthalten 2 von 3 Annahmestellen, sortiert nach Name absteigend.", $"{Shown(combinedCsv)} | {Hint()}");

        // Die Liste selbst bleibt ohne Suche, und das Zurücksetzen führt zum Gesamtexport.
        var namesWithSelection = Names(session);
        await Choose(" ", "Name", "Aufsteigend");
        checks.That("P3-K6", "Die Auswahl gilt nur für die Dateien: Die Liste zeigt weiter alle Annahmestellen nach Namen und hat keine Suche; ohne Auswahl gelten wieder die Links für alle",
            listNames.SequenceEqual([Bahnhof, Stock.PointName, linde]) && namesWithSelection.SequenceEqual(listNames) && Names(session).SequenceEqual(listNames)
            && !Page().All(node => node.Name == "form" || node.Attr("role") == "search").Any() && Targets().SequenceEqual(defaultTargets) && Hint() is null,
            $"{Shown(namesWithSelection)} | {Shown(Targets())} | {Hint()}");
        checks.That("P3-K6", "Exportauswahl: Keine Navigation durch die Seite selbst, kein Dialog, keine Renderfehler",
            session.Nav.Navigations.Count == 0 && session.OpenedDialogs.Count == 0 && session.Errors.Count == 0, session.ErrorText);
    }

    /// <summary>Ruft die Aktion des echten Controllers auf, zu deren Route die Adresse des Links gehört, samt Dateiname und Abfrage.</summary>
    private static async Task<FileStreamResult> Download(IServiceProvider services, string pathAndQuery)
    {
        var parts = pathAndQuery.Split('?', 2);
        var address = Regex.Match(parts[0], @"^/export/registrationpoints/(csv|excel)\(fileName='([^']*)'\)$");
        if (!address.Success) throw new InvalidOperationException($"Unerwartete Exportadresse: {pathAndQuery}");
        var template = $"/export/registrationpoints/{address.Groups[1].Value}(fileName='{{fileName}}')";
        var method = typeof(ExportController).GetMethods().Single(candidate => candidate.GetCustomAttributes<HttpGetAttribute>().Any(route => route.Template == template));
        await using var scope = services.CreateAsyncScope();
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService(), scope.ServiceProvider.GetRequiredService<AccessService>())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        controller.Request.QueryString = new QueryString(parts.Length > 1 ? $"?{parts[1]}" : string.Empty);
        return (FileStreamResult)await (Task<IActionResult>)method.Invoke(controller, [address.Groups[2].Value])!;
    }

    /// <summary>Übergang bis zum Paket für das Löschen: die einfache Rückfrage, erreichbar über „Löschen“ in der Aktionsleiste.</summary>
    private static async Task DeleteStaysReachable(IServiceProvider services, Checks checks)
    {
        await Stock.SeedThreePickups(services);
        await AddPoint(services, BahnhofId, Bahnhof, BahnhofAddress);
        await using var session = await List(services);
        await session.Follow<EditRegistrationPoint>(Link(Row(session, BahnhofId), "Bearbeiten"));

        // Die Rückfrage von Radzen meldet sich als „alertdialog“.
        static List<Node> Dialogs(UiSession owner) => owner.Tree().All(node => node.Attr("role") is "dialog" or "alertdialog").ToList();
        Node Dialog() => Dialogs(session).Single();
        Node DialogButton(string text) => Dialog().All(node => node.Name == "button" && node.Text().Trim() == text).Single();
        int FocusOnTrigger() => session.Js.FocusCalls.Count(target => target == "delete-point");
        async Task OpenQuestion(int number)
        {
            await session.ClickWithoutWaiting(session.Tree().ById("delete-point")!);
            await session.WaitFor(() => session.OpenedDialogs.Count == number, $"Rückfrage {number} öffnet sich");
        }

        var bar = session.PageNode<EditRegistrationPoint>().All(node => node.HasClass("ctm-form-actions")).Single();
        var delete = bar.All(node => node.Name == "button" && node.Attr("id") == "delete-point").SingleOrDefault();
        checks.That("P3-K6", "„Löschen“ steht als beschriftete Schaltfläche mit ctm-btn danger in der Aktionsleiste der Bearbeiten-Seite",
            delete is not null && delete.Text().Trim() == "Löschen" && delete.Attr("class") == "ctm-btn danger" && delete.Attr("type") == "button" && delete.Attr("aria-label") is null
            && !delete.Attributes.ContainsKey("disabled"), delete is null ? "keine Schaltfläche" : $"{delete.Text().Trim()} class={delete.Attr("class")}");
        await using (var add = await Add(services))
        {
            checks.That("P3-K6", "„Neue Annahmestelle“ bietet kein „Löschen“ an", add.Tree().ById("delete-point") is null && add.PageNode<AddRegistrationPoint>().All(node => node.Name == "button").Count() == 1, "Löschen sichtbar");
        }

        // Abbrechen und Esc lassen den Bestand unverändert und geben den Fokus an den Auslöser zurück.
        var before = await Stored(services);
        await OpenQuestion(1);
        var question = Dialog().Text();
        checks.That("P3-K6", "„Löschen“ öffnet die einfache Rückfrage „Annahmestelle löschen“; sie spricht von der Annahmestelle, nicht von der Anmeldestelle",
            session.OpenedDialogs[^1] == "Annahmestelle löschen" && Dialog().All(node => node.HasClass("rz-dialog-title")).Single().Text().Trim() == "Annahmestelle löschen"
            && question.Contains("Sind Sie sicher, dass Sie diese Annahmestelle löschen wollen?") && !question.Contains("Anmeldestelle")
            && Dialog().All(node => node.Name == "button").Select(node => node.Text().Trim()).SequenceEqual(["Löschen", "Abbrechen"]), $"{session.OpenedDialogs[^1]}: {question}");
        await session.ClickWithoutWaiting(DialogButton("Abbrechen"));
        await session.WaitFor(() => FocusOnTrigger() == 1, "Fokus nach Abbrechen");
        var afterCancel = await Stored(services);
        await OpenQuestion(2);
        var escaped = await session.EscapeRadzenDialog();
        await session.WaitFor(() => FocusOnTrigger() == 2, "Fokus nach Esc");
        var afterEscape = await Stored(services);
        checks.That("P3-K6", "Abbrechen und Esc schließen die Rückfrage, lassen den Bestand unverändert und geben den Fokus an „Löschen“ zurück",
            escaped && afterCancel.Select(point => point.Id).SequenceEqual(before.Select(point => point.Id)) && afterEscape.Select(point => point.Id).SequenceEqual(before.Select(point => point.Id))
            && await Store.PickupCount(services) == 3 && Dialogs(session).Count == 0 && session.Js.LastFocus == "delete-point"
            && session.PageShown<EditRegistrationPoint>() && !session.Tree().ById("delete-point")!.Attributes.ContainsKey("disabled") && session.Tree().ById("form-error") is null,
            $"Esc={escaped}, Stellen={afterEscape.Count}, Fokus={session.Js.LastFocus}");

        // Bestätigen löscht über den bisherigen Dienst und führt zur Liste.
        await OpenQuestion(3);
        await session.ClickWithoutWaiting(DialogButton("Löschen"));
        await session.WaitFor(() => session.Nav.Uri == ListAddress, "Löschen öffnet die Liste");
        await session.Show<RegistrationPoints>();
        var afterDelete = await Stored(services);
        checks.That("P3-K6", "Bestätigen löscht die Annahmestelle über den bisherigen Dienst und führt zur Liste mit einer Meldung in der Statusausgabe",
            afterDelete.Select(point => point.Id).SequenceEqual([Stock.PointId]) && session.StatusLines().SequenceEqual([$"Annahmestelle gelöscht: {Bahnhof}."]) && Names(session).SequenceEqual([Stock.PointName])
            && await Store.PickupCount(services) == 3 && session.Errors.Count == 0, $"{Shown(afterDelete.Select(point => point.Id))} {Shown(session.StatusLines())} {session.ErrorText}");

        // Wie bisher nimmt die Annahmestelle ihre Abholungen mit; die Rückfrage dazu folgt im Paket für das Löschen.
        await session.Follow<EditRegistrationPoint>(Link(Row(session, Stock.PointId), "Bearbeiten"));
        await OpenQuestion(4);
        await session.ClickWithoutWaiting(DialogButton("Löschen"));
        await session.WaitFor(() => session.Nav.Uri == ListAddress, "Löschen öffnet die Liste erneut");
        await session.Show<RegistrationPoints>();
        checks.That("P3-K6", "Der bisherige Dienst löscht wie heute die Abholungen der Stelle mit; die Liste zeigt danach den Leerzustand",
            (await Stored(services)).Count == 0 && await Store.PickupCount(services) == 0 && session.PageNode<RegistrationPoints>().All(node => node.HasClass("ctm-empty")).Count() == 1
            && session.Errors.Count == 0, $"Stellen={(await Stored(services)).Count}, Abholungen={await Store.PickupCount(services)} {session.ErrorText}");

        // Scheitert das Löschen, steht ein deutscher Hinweis als Alarm auf der Seite, keine Meldung „Error“.
        await AddPoint(services, "p3-rp-weg", "Annahme Wegfall", "Wegfallgasse 1, 99999 Musterstadt");
        await using var failing = await Edit(services, "p3-rp-weg");
        await failing.ClickWithoutWaiting(failing.Tree().ById("delete-point")!);
        await failing.WaitFor(() => failing.OpenedDialogs.Count == 1, "Rückfrage öffnet sich");
        await Store.Query(services, db => db.RegistrationPoints.Where(point => point.Id == "p3-rp-weg").ExecuteDeleteAsync());
        await failing.ClickWithoutWaiting(Dialogs(failing).Single().All(node => node.Name == "button" && node.Text().Trim() == "Löschen").Single());
        await failing.WaitFor(() => failing.Tree().ById("form-error") is not null, "Hinweis nach gescheitertem Löschen");
        var alert = failing.Tree().ById("form-error")!;
        checks.That("P3-K6", "Scheitert das Löschen, erscheint ein deutscher Hinweis als Alarm statt der Meldung „Error“; die Seite bleibt, der Fokus geht zurück auf „Löschen“",
            alert.Attr("role") == "alert" && alert.Text().Contains("Die Annahmestelle konnte nicht gelöscht werden.") && !failing.Tree().Text().Contains("Error")
            && failing.Nav.Navigations.Count == 0 && failing.Js.LastFocus == "delete-point" && failing.StatusLines().Count == 0 && failing.Errors.Count == 0,
            $"{alert.Text().Trim()} Fokus={failing.Js.LastFocus} {failing.ErrorText}");
    }
}

// Übergibt HTTP-Anfragen ohne Netzwerkverbindung an die echte ASP.NET-Core-Pipeline.
/// <summary>
/// Zettelverteilung aus Paket P4 (Issue #19): die Beispiele P4-E1 bis P4-E11 und die Kriterien P4-K1 bis P4-K4. Jeder Fall läuft
/// auf einer eigenen frischen SQLite-Datenbank mit dem freigegebenen Testbestand: Zettel West (Jugendgruppe A) mit Ahornweg
/// (40 Zettel), Eichenstraße (35) und Birkenallee (25), Zettel Ost (Jugendgruppe B) mit Kastanienweg (30), die Lindenstraße
/// ohne Zetteltour. Der Test bedient die gerenderten Seiten und lädt jede Datei über die Adresse, die der Exportdialog nennt.
/// </summary>
static class DistributionExamples
{
    private const string ListHeader = "Id,Name,Staff,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt";
    private const string StreetHeader = "Id,ZipCode,City,District,Name,DisplayName,LowestHouseNumber,HighestHouseNumber,DistributionTourId,DistributionTourFormCount,CollectionTourId,CollectionTourOrderNumber,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt";
    private const int StreetId = 0, StreetName = 4, StreetDisplayName = 5, StreetTourId = 8, StreetForms = 9, StreetCollectionTourId = 10;
    private const string SuedId = "p4-zettel-sued";
    private const string SuedName = "Zettel Süd";
    private const string EmptyDetail = "Dieser Tour ist noch keine Straße zugeordnet";
    private const string NameMessage = "Bitte Tournamen angeben.";
    private const string ListAddress = "http://localhost/distribution-tours";

    public static async Task Run(Checks checks, TestMailbox mailbox)
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var mailsBefore = mailbox.Messages.Count;
        foreach (var (test, name) in new (Func<IServiceProvider, Checks, Task> Test, string Name)[]
        {
            (P4_E1_CreateTour, "P4-E1"), (P4_E2_EditStaff, "P4-E2"), (P4_E3_AssignStreetInStreetForm, "P4-E3"), (P4_E4_DetailTable, "P4-E4"),
            (P4_E5_BlockedDelete, "P4-E5"), (P4_E6_ListCsv, "P4-E6"), (P4_E7_ListExcel, "P4-E7"), (P4_E8_DetailPdf, "P4-E8"),
            (P4_E9_DetailCsv, "P4-E9"), (P4_E10_DetailExcel, "P4-E10"), (P4_E11_EmptyPdf, "P4-E11"),
            (ListDetailAndEmptyStates, "Liste, Detail und Leerzustände, P4-K1, P4-K2"), (FormMessagesAndGuards, "Formular, P4-K1"),
            (DeleteFreeTourAndRecheck, "Löschen, P4-K1"), (OneOrderEverywhere, "eine Reihenfolge für alle Ausgaben, P4-K2, P4-K3"),
            (ExportRules, "Exportregeln, P4-K3"), (DownloadsOverHttp, "Downloads über HTTP, P4-K3, P4-K4"), (SharedRules, "gemeinsame Regeln, P4-K4")
        })
        {
            await Store.Run(checks, $"Zettelverteilung: {name}", async (services, databaseWasNew) =>
            {
                if (!databaseWasNew) throw new InvalidOperationException("Der Abschnitt braucht eine frische Datenbank.");
                await Stock.SeedApprovedStock(services);
                await test(services, checks);
            });
        }

        // G5: Die Abschnitte liefen auf frischen SQLite-Datenbanken mit dem Test-Postfach; keiner hat eine E-Mail ausgelöst.
        foreach (var (test, name) in new (Func<IServiceProvider, Checks, Task> Test, string Name)[]
        {
            (CombinedPdfPreview, "Vorschau und Seiten des Sammeldrucks"),
            (CombinedPdfEmpty, "Sammeldruck ohne druckbare Tour"),
            (CombinedPdfReview, "Formatwechsel, Ladefehler und große Zettelsummen"),
            (CombinedPdfVolume, "Zeitprobe mit 28 Touren und 450 Straßen")
        })
        {
            var elapsed = Stopwatch.StartNew();
            await Store.Run(checks, $"Zettelverteilung: {name}", (services, _) => test(services, checks));
            Console.WriteLine($"Zetteltouren-PDF – {name}: {elapsed.Elapsed.TotalMilliseconds:F0} ms");
        }

        checks.That("P4-K4", "G5: Kein Ablauf der Zettelverteilung hat eine E-Mail ausgelöst; das Test-Postfach ist unverändert",
            mailbox.Messages.Count == mailsBefore, $"vorher={mailsBefore}, nachher={mailbox.Messages.Count}");
    }

    private const string CombinedPdfAddress = "/export/distributiontours/pdf";

    private static async Task<Node> OpenListExport(UiSession session)
    {
        await session.ClickWithoutWaiting(session.NativeButton("Exportieren"));
        await session.WaitFor(() => session.DialogOpen<DistributionTourExportDialog>()
            && session.Tree().ById("tour-export-format") is { } format && !format.Attributes.ContainsKey("disabled"), "Exportdialog öffnet sich");
        return session.DialogNode<DistributionTourExportDialog>();
    }

    private static async Task CombinedPdfPreview(IServiceProvider services, Checks checks)
    {
        await AddTour(services, "p4-pdf-z", "Beispiel A", "Beispielteam Z");
        await AddTour(services, "p4-pdf-a", "Beispiel A", "Beispielteam A");
        await AddTour(services, "p4-pdf-b", "Beispiel B", "Beispielteam B");
        await AddTour(services, "p4-pdf-empty", "Beispiel ohne Straßen", "Beispielteam ohne Straßen");
        await Store.Query(services, async db =>
        {
            db.Streets.AddRange(
                PdfStreet(1, "p4-pdf-z", 12),
                PdfStreet(2, "p4-pdf-a", 0),
                PdfStreet(3, "p4-pdf-b", 7),
                PdfStreet(4, null, 25));
            return await db.SaveChangesAsync();
        });

        await using var list = await List(services);
        var dialog = await OpenListExport(list);
        var link = dialog.All(n => n.Name == "a").SingleOrDefault();
        string? href = link is null ? null : list.PathOf(link);
        checks.That("P4-K3", "Sammeldruck vorausgewählt: Vorschau nennt drei druckbare Touren, 19 Zettel und drei Hinweise auf Lücken",
            dialog.ById("tour-export-format")?.Attr("value") == "pdf"
            && dialog.ById("cover-open") == null && Part(dialog, "tour-export-count") == "3" && Part(dialog, "tour-export-sum") == "19"
            && Part(dialog, "tour-export-empty-tours")?.Contains("1 Tour ohne Straßen") == true
            && Part(dialog, "tour-export-zero-forms")?.Contains("1 Tour mit 0 Zetteln") == true
            && Part(dialog, "tour-export-unassigned-streets")?.Contains("1 Straße") == true
            && Part(dialog, "tour-export-preview")?.Contains("Beispiel A") == true
            && Part(dialog, "tour-export-preview")?.Contains("Beispiel B") == true
            && Part(dialog, "tour-export-filename") == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.pdf"
            && href == CombinedPdfAddress && list.Errors.Count == 0, Plain(dialog));
        if (href != CombinedPdfAddress) return;

        var file = await Download(services, href);
        using var stream = file.FileStream;
        var pages = PdfText.Pages(stream);
        var expected = new[] { "p4-pdf-a", "p4-pdf-z", "p4-pdf-b" };
        var singlePages = new List<List<PdfText.Run>>();
        foreach (var id in expected)
        {
            var single = await Download(services, $"/export/distributiontours/{id}/streets/pdf");
            using var singleStream = single.FileStream;
            singlePages.Add(PdfText.Pages(singleStream).Single());
        }
        checks.That("P4-K3", "Sammeldruck: genau eine Seite pro kurzer Tour nach Name und ID, einschließlich der Nulltour, mit denselben Texten und Positionen wie im Einzel-PDF",
            pages.Count == expected.Length && pages.Zip(singlePages).All(pair => pair.First.SequenceEqual(pair.Second))
            && pages[0].Count(run => run.Text == "Summe Zettel: 0") == 2 && file.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.pdf",
            Shown(pages.Select(page => string.Join(" ", page.Select(run => run.Text)))));
    }

    private static async Task CombinedPdfEmpty(IServiceProvider services, Checks checks)
    {
        await Store.Query(services, async db =>
        {
            db.Streets.Add(PdfStreet(1, null, 25));
            return await db.SaveChangesAsync();
        });
        foreach (var hasEmptyTour in new[] { false, true })
        {
            if (hasEmptyTour) await AddTour(services, "p4-pdf-empty", "Beispiel ohne Straßen", "");
            await using var list = await List(services);
            var dialog = await OpenListExport(list);
            checks.That("P4-K3", $"Kein Sammeldruck, wenn {(hasEmptyTour ? "alle Touren ohne Straßen sind" : "keine Tour vorhanden ist")}",
                Part(dialog, "tour-export-no-print")?.Contains("Keine druckbare Zetteltour") == true
                && Part(dialog, "tour-export-unassigned-streets")?.Contains("1 Straße") == true
                && !dialog.All(n => n.Name == "a").Any() && list.Errors.Count == 0, Plain(dialog));
        }
    }

    private static StreetEntity PdfStreet(int number, string? tourId, int forms) => new()
    {
        Id = $"p4-pdf-street-{number:D3}", Name = $"Beispielweg {number:D3}", City = "Musterort",
        District = "Mitte", ZipCode = "99999", DistributionTourId = tourId, DistributionTourFormCount = (uint)forms
    };

    private static async Task CombinedPdfReview(IServiceProvider services, Checks checks)
    {
        string[] ids = ["p4-summe-a", "p4-summe-b", "p4-summe-c", "p4-summe-d", "p4-summe-e"];
        for (var i = 0; i < ids.Length; i++) await AddTour(services, ids[i], $"Beispieltour {i + 1}", "Musterteam");
        await Store.Query(services, async db =>
        {
            db.Streets.AddRange(PdfStreet(1, ids[0], 1025), PdfStreet(2, ids[1], 2345),
                PdfStreet(3, ids[1], 5000), PdfStreet(4, ids[1], 5000),
                PdfStreet(5, ids[2], 1), PdfStreet(6, ids[3], 1), PdfStreet(7, ids[4], 1));
            return await db.SaveChangesAsync();
        });

        await using var list = await List(services);
        var (reached, release) = QueryPause.Instance.Arm(sql => sql.Contains("SUM(", StringComparison.OrdinalIgnoreCase),
            new InvalidOperationException("Synthetischer Ausfall der PDF-Vorschau"));
        try
        {
            var button = list.NativeButton("Exportieren");
            await list.ClickWithoutWaiting(button);
            await reached.WaitAsync(TimeSpan.FromSeconds(30));
            await list.ClickWithoutWaiting(button);
            checks.That("P4-K3", "Zwei Klicks während der PDF-Vorschau öffnen genau einen Dialog",
                list.OpenedDialogs.Count == 1, $"{list.OpenedDialogs.Count} Dialoge");
        }
        finally
        {
            release();
            QueryPause.Instance.Disarm();
        }

        await list.WaitFor(() => list.Tree().ById("tour-export-preview-error") is not null, "Fehlermeldung im Exportdialog");
        var failed = list.DialogNode<DistributionTourExportDialog>();
        checks.That("P4-K3", "Ein Ladefehler zeigt eine Meldung und lässt die Formatauswahl ohne PDF-Download bedienbar",
            failed.ById("tour-export-format") is { } format && !format.Attributes.ContainsKey("disabled")
            && !failed.All(node => node.Name == "a").Any() && list.Errors.Count == 0, Plain(failed));

        var csv = await Export(services, list, "CSV", openDialog: false);
        var (_, csvRows) = await Csv(csv);
        checks.That("P4-K3", "Nach dem Fehler der PDF-Vorschau liefert der Wechsel auf CSV alle fünf Touren",
            csv.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.csv" && csvRows.Skip(1).Select(row => row[0]).SequenceEqual(ids), csv.Name);

        var pdf = await Export(services, list, "PDF", openDialog: false);
        var dialog = list.DialogNode<DistributionTourExportDialog>();
        checks.That("P4-K3", "Beim Wechsel zurück auf PDF zeigt die Vorschau drei von fünf Touren und überspringt den Hinweis für 0 unzugeordnete Straßen",
            pdf.Href == CombinedPdfAddress && pdf.Count == 5 && pdf.Rows.Length == 3
            && Part(dialog, "tour-export-more") == "… und 2 weitere Touren."
            && dialog.ById("tour-export-preview-error") is null && dialog.ById("tour-export-unassigned-streets") is null,
            Plain(dialog));

        var switchedCsv = await Export(services, list, "CSV", openDialog: false);
        using (switchedCsv.File.FileStream)
            checks.That("P4-K3", "Nach erfolgreicher PDF-Vorschau wechselt die Liste wieder auf CSV",
                switchedCsv.Href == "/export/distributiontours/csv", switchedCsv.Href);
        var switchedPdf = await Export(services, list, "PDF", openDialog: false);
        using (switchedPdf.File.FileStream)
            checks.That("P4-K3", "PDF, CSV, PDF liefert erneut die PDF-Vorschau und den Sammeldruck",
                switchedPdf.Href == CombinedPdfAddress && switchedPdf.Count == 5 && list.Errors.Count == 0, switchedPdf.Href);

        using var stream = pdf.File.FileStream;
        var pages = PdfText.Pages(stream);
        foreach (var (index, total, street, streetCount) in new[] { (0, 1025, "Beispielweg 001", 1025), (1, 12345, "Beispielweg 002", 2345) })
        {
            var single = await Download(services, $"/export/distributiontours/{ids[index]}/streets/pdf");
            using var singleStream = single.FileStream;
            var singleLines = PdfText.Lines(singleStream);
            checks.That("P4-K3", $"Einzel- und Sammeldruck zeigen die Summe {total} und die vierstellige Straßenzahl {streetCount} vollständig auf gleicher Höhe in beiden Hälften",
                singleLines.Any(line => TwiceSideBySide(line, $"Summe Zettel: {total}"))
                && singleLines.Any(line => TwiceSideBySide(line, "Musterort", street, $"{streetCount}"))
                && singleLines.SelectMany(line => line).OrderBy(run => (run.Top, run.X))
                    .SequenceEqual(pages[index].OrderBy(run => (run.Top, run.X))), Shown(Texts(singleLines)));
        }
    }

    private static async Task CombinedPdfVolume(IServiceProvider services, Checks checks)
    {
        await Store.Query(services, async db =>
        {
            var number = 0;
            for (var i = 1; i <= 28; i++)
            {
                var id = $"p4-pdf-{i:D2}";
                db.DistributionTours.Add(new DistributionTourEntity { Id = id, Name = $"Beispieltour {i:D2}", Staff = $"Musterteam {i:D2}" });
                var streetCount = i == 1 ? 100 : i == 28 ? 12 : 13;
                for (var j = 0; j < streetCount; j++) db.Streets.Add(PdfStreet(++number, id, number == 1 ? 1025 : 1));
            }
            return await db.SaveChangesAsync();
        });
        var connection = await Store.Query(services, db => Task.FromResult(db.Database.GetConnectionString()));
        var commands = 0;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection)
            .LogTo(_ => commands++, [Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.CommandExecuted]).Options;
        await using (var scope = services.CreateAsyncScope())
        await using (var db = new ApplicationDbContext(options))
        {
            var service = new ApplicationDbService(db, scope.ServiceProvider.GetRequiredService<AccessService>());
            var tours = await service.GetDistributionTourExports();
            checks.That("P4-K3", "Der Sammeldruck liest 28 Touren mit 450 Straßen in genau einem SQL-Befehl",
                commands == 1 && tours.Count == 28 && tours.Sum(tour => tour.Streets.Count) == 450, $"{commands} SQL-Befehle");
        }
        var elapsed = Stopwatch.StartNew();
        var file = await Download(services, CombinedPdfAddress);
        using var stream = file.FileStream;
        var duration = elapsed.Elapsed.TotalMilliseconds;
        var pages = PdfText.Pages(stream);
        checks.That("P4-K3", "Zetteltouren starten direkt mit den beiden Listen, ohne Deckblatt und ohne Einsatzdaten",
            pages.All(page => page.Count(r => r.Text.StartsWith("Zetteltour:")) == 2 &&
                !page.Any(r => r.Text.Contains("Einsatzmodus") || r.Text.Contains("Tourcode") || r.Text.Contains("Kummernummer"))));
        var headings = pages.Select(page => page.First(run => run.Text.StartsWith("Zetteltour:")).Text).ToArray();
        var firstTour = pages.TakeWhile((_, i) => headings[i] == "Zetteltour: Beispieltour 01").ToList();
        var result = $"{pages.Count} Seiten, erste Tour {firstTour.Count} Seiten, {stream.Length} Bytes, Abruf und PDF-Erzeugung {duration:F0} ms";
        checks.That("P4-K3", "Zeitprobe: 28 Touren in Reihenfolge, jede beginnt auf einer neuen Seite; die erste läuft über mehrere Seiten und endet mit ihrer Summe",
            firstTour.Count > 1 && pages.Count == firstTour.Count + 27
            && headings.Distinct().SequenceEqual(Enumerable.Range(1, 28).Select(i => $"Zetteltour: Beispieltour {i:D2}"))
            && pages.All(page => page.Count(run => run.Text.StartsWith("Zetteltour:")) == 2 && page.Count(run => run.Text == "Straße") == 2)
            && firstTour[^1].Count(run => run.Text == "Summe Zettel: 1124") == 2
            && pages.SelectMany(page => page).Count(run => run.Text.StartsWith("Beispielweg ")) == 900,
            result);
        Console.WriteLine($"Zetteltouren-PDF – Ergebnis der Zeitprobe: {result}");
        if (Environment.GetEnvironmentVariable("CTM_FLYER_SAMPLE_PDF") is { Length: > 0 } path)
        {
            stream.Position = 0;
            await using var sample = File.Create(path);
            await stream.CopyToAsync(sample);
        }
    }

    // ---- Seiten und ihre Angaben ----

    private static Task<UiSession> List(IServiceProvider services) =>
        UiSession.Start<DistributionTours>(services, "distribution-tours", signedIn: true);

    private static Task<UiSession> Add(IServiceProvider services) =>
        UiSession.Start<AddDistributionTour>(services, "distribution-tour/add", signedIn: true);

    private static Task<UiSession> Edit(IServiceProvider services, string id) =>
        UiSession.Start<EditDistributionTour>(services, $"distribution-tour/edit/{Uri.EscapeDataString(id)}", signedIn: true);

    private static Task<UiSession> Detail(IServiceProvider services, string id = Stock.WestId) =>
        UiSession.Start<StreetsForDistributionTour>(services, $"distribution-tours/{Uri.EscapeDataString(id)}/streets", signedIn: true);

    private static string Shown(IEnumerable<string?> values) => $"[{string.Join(", ", values)}]";

    private static string Plain(Node node) => Regex.Replace(node.Text(), @"\s+", " ").Trim();

    private static Node Link(Node scope, string label) => scope.All(node => node.Name == "a" && Plain(node) == label).Single();

    private static string? Heading(UiSession session) => session.Tree().ById("page-title") is { } title ? Plain(title) : null;

    private static List<Node> Cards(UiSession session) =>
        session.PageNode<DistributionTours>().All(node => node.Name == "article" && node.Attr("data-tour-id") is not null).ToList();

    private static string CardName(Node card) => Plain(card.All(node => node.Name == "h2").Single());

    private static string[] Badges(Node card) => card.All(node => node.HasClass("ctm-badge")).Select(Plain).ToArray();

    /// <summary>Die Zeilen der Tabelle im Tourdetail: ID, Straßenname und Zettelzahl je Straße.</summary>
    private static List<(string? Id, string Name, string Forms)> StreetRows(Node page) =>
        page.All(node => node.Name == "tbody").SelectMany(body => body.All(node => node.Name == "tr"))
            .Select(row => (row.Attr("data-street-id"), Plain(row.All(node => node.HasClass("ctm-row-title")).Single()),
                Plain(row.All(node => node.Name == "td" && node.Attr("data-label") == "Zettel").Single()))).ToList();

    private static List<Node> FooterCells(Node page) =>
        page.All(node => node.Name == "tfoot").SelectMany(foot => foot.All(node => node.Name == "td")).ToList();

    private static string? Part(Node page, string id) => page.ById(id) is { } part ? Plain(part) : null;

    private static Node? Empty(Node page) => page.All(node => node.HasClass("ctm-empty")).SingleOrDefault();

    private static List<Node> Dialogs(UiSession session) => session.Tree().All(node => node.Attr("role") == "dialog").ToList();

    private static Task<List<string>> TourNames(IServiceProvider services) =>
        Store.Query(services, db => db.DistributionTours.AsNoTracking().OrderBy(tour => tour.Name).ThenBy(tour => tour.Id).Select(tour => tour.Name).ToListAsync());

    private static Task AddTour(IServiceProvider services, string id, string name, string staff) => Store.Query(services, async db =>
    {
        db.DistributionTours.Add(new DistributionTourEntity { Id = id, Name = name, Staff = staff });
        return await db.SaveChangesAsync();
    });

    private static Task Assign(IServiceProvider services, string streetId, string? tourId, uint forms) =>
        Store.Query(services, db => db.Streets.Where(street => street.Id == streetId).ExecuteUpdateAsync(set => set
            .SetProperty(street => street.DistributionTourId, tourId).SetProperty(street => street.DistributionTourFormCount, forms)));

    /// <summary>Tour und Straßen als Text, um „bleibt unverändert“ über einen neuen Datenkontext zu belegen.</summary>
    private static Task<string> Snapshot(IServiceProvider services) => Store.Query(services, async db =>
        JsonSerializer.Serialize(new
        {
            Tours = await db.DistributionTours.AsNoTracking().OrderBy(tour => tour.Id).ToListAsync(),
            Streets = await db.Streets.AsNoTracking().OrderBy(street => street.Id).ToListAsync()
        }));

    /// <summary>Die Links „Bearbeiten“ in den Zeilen der Tabelle des Tourdetails, je Straße einer.</summary>
    private static List<Node> RowEditLinks(Node page) =>
        page.All(node => node.Name == "tbody").SelectMany(body => body.All(node => node.Name == "a" && Plain(node) == "Bearbeiten")).ToList();

    private static async Task SaveTour(UiSession session)
    {
        await session.SubmitForm("Speichern");
        await session.Show<StreetsForDistributionTour>();
    }

    // ---- Exportdialog und Download ----

    private sealed record ExportRun(FileStreamResult File, string Href, string Name, int Count, string Scope, string Preview, Node[] Rows);

    /// <summary>Öffnet „Exportieren“, wählt das Format und lädt die Datei über die Adresse von „Datei herunterladen“.</summary>
    private static async Task<ExportRun> Export(IServiceProvider services, UiSession session, string format, bool openDialog = true)
    {
        if (openDialog)
        {
            await session.ClickWithoutWaiting(session.NativeButton("Exportieren"));
            await session.WaitFor(() => session.DialogOpen<DistributionTourExportDialog>()
                && session.Tree().ById("tour-export-format") is { } select && !select.Attributes.ContainsKey("disabled"), "Exportdialog öffnet sich");
        }
        await session.Choose("TourExportFormat", format);
        var dialog = session.DialogNode<DistributionTourExportDialog>();
        var preview = dialog.ById("tour-export-preview")!;
        var href = session.PathOf(Link(dialog, "Datei herunterladen"))!;
        return new(await Download(services, href), href, Plain(dialog.ById("tour-export-filename")!),
            int.Parse(Plain(dialog.ById("tour-export-count")!), CultureInfo.InvariantCulture), Plain(dialog.ById("tour-export-scope")!),
            Plain(preview), preview.All(node => node.HasClass("ctm-tour-export-row")).ToArray());
    }

    /// <summary>
    /// Ruft die Adresse des Links über den echten ExportController auf: Die Route bestimmt Aktion und Parameter,
    /// der Abfrageteil (Filter, Sortierung, geladene Beziehungen) geht wie im Browser an die Anfrage.
    /// </summary>
    private static async Task<FileStreamResult> Download(IServiceProvider services, string href)
    {
        var address = href.Split('?', 2);
        var path = Uri.UnescapeDataString(address[0]).TrimStart('/');
        var (method, match) = typeof(ExportController).GetMethods()
            .SelectMany(action => action.GetCustomAttributes<HttpGetAttribute>().Select(route => (Method: action,
                Match: Regex.Match(path, "^" + Regex.Replace(Regex.Escape(route.Template!.TrimStart('/')), @"\\\{(\w+)}", "(?<$1>[^/']+)") + "$"))))
            .Single(route => route.Match.Success);
        await using var scope = services.CreateAsyncScope();
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService(), scope.ServiceProvider.GetRequiredService<AccessService>())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        if (address.Length == 2) controller.Request.QueryString = new QueryString("?" + address[1]);
        var arguments = method.GetParameters().Select(parameter => match.Groups[parameter.Name!] is { Success: true } group ? (object?)group.Value : null).ToArray();
        return (FileStreamResult)await (Task<IActionResult>)method.Invoke(controller, arguments)!;
    }

    private static async Task<(string Raw, List<string[]> Rows)> Csv(ExportRun export) => await CollectionExamples.ReadCsv(export.File);

    private static List<string[]> Excel(ExportRun export, out List<(string Value, bool IsNumber)[]> cells)
    {
        cells = CollectionExamples.ReadExcel(export.File);
        return cells.Select(row => row.Select(cell => cell.Value).ToArray()).ToList();
    }

    private static List<List<PdfText.Run>> Pdf(ExportRun export)
    {
        using var stream = export.File.FileStream;
        return PdfText.Lines(stream);
    }

    private static List<string> Texts(List<List<PdfText.Run>> lines) => lines.Select(PdfText.LineText).ToList();

    /// <summary>Die Tabellenvorschau zeigt Dateiname, Zeilenzahl und die ersten drei Zeilen der Datei.</summary>
    private static bool PreviewMatches(ExportRun export, List<string[]> rows)
    {
        var previewRows = export.Rows.Select(row => row.Children.Where(cell => cell.Name == "td").Select(cell => cell.Text().Trim()).ToArray());
        var expected = rows.Skip(1).Take(3).ToList();
        return export.Name == export.File.FileDownloadName && export.Count == rows.Count - 1 && export.Rows.Length == expected.Count
            && previewRows.Zip(expected).All(pair => pair.First.SequenceEqual(pair.Second));
    }

    /// <summary>
    /// Eine Straßenzeile des Ausdrucks steht zweimal nebeneinander: Ort, Straße und Zettelzahl links, dieselben drei Angaben
    /// auf derselben Höhe rechts daneben, jede um denselben Abstand nach rechts versetzt.
    /// </summary>
    private static bool TwiceSideBySide(List<PdfText.Run> line, params string[] cells)
    {
        var half = cells.Length;
        if (!line.Select(run => run.Text).SequenceEqual(cells.Concat(cells))) return false;
        var shifts = Enumerable.Range(0, half).Select(index => line[index + half].X - line[index].X).ToList();
        return shifts.All(shift => shift > 100 && Math.Abs(shift - shifts[0]) < 1) && line.Take(half).Max(run => run.X) < line.Skip(half).Min(run => run.X);
    }

    // ---- Beispiele P4-E1 bis P4-E11 ----

    private static async Task P4_E1_CreateTour(IServiceProvider services, Checks checks)
    {
        var given = await TourNames(services);
        checks.That("P4-E1", "Gegeben: die Zetteltouren Zettel Ost und Zettel West", given.SequenceEqual([Stock.OstName, Stock.WestName]), Shown(given));

        await using var session = await List(services);
        await session.Follow<AddDistributionTour>(Link(session.PageNode<DistributionTours>(), "Neue Zetteltour"));
        var formTitle = Heading(session);
        await session.Type("Name", SuedName);
        await session.Type("Staff", "Jugendgruppe C");
        await session.SubmitForm("Speichern");
        var created = await Store.Query(services, db => db.DistributionTours.AsNoTracking().SingleOrDefaultAsync(tour => tour.Name == SuedName));
        checks.That("P4-E1", "Die Orga legt über „Neue Zetteltour“ die Tour „Zettel Süd“ mit Mitarbeiter „Jugendgruppe C“ an und klickt „Speichern“",
            formTitle == "Neue Zetteltour" && created is { Staff: "Jugendgruppe C" } && (await TourNames(services)).Count == 3 && session.OpenedDialogs.Count == 0,
            $"Seite={formTitle}, gespeichert={created?.Name}/{created?.Staff} {session.ErrorText}");

        await session.Show<StreetsForDistributionTour>();
        checks.That("P4-E1", "Die Statusausgabe zeigt „Tour gespeichert: Zettel Süd.“",
            session.StatusLines().SequenceEqual(["Tour gespeichert: Zettel Süd."]) && session.StatusKindShown() == "ok" && session.Tree().ById("status")?.Attr("role") == "status", Shown(session.StatusLines()));
        var page = session.PageNode<StreetsForDistributionTour>();
        var empty = Empty(page);
        checks.That("P4-E1", "Das Tourdetail zeigt „Dieser Tour ist noch keine Straße zugeordnet“ mit dem Link „Straßen öffnen“",
            Heading(session) == SuedName && session.Nav.Uri == $"{ListAddress}/{created?.Id}/streets" && empty is not null
            && Plain(empty.All(node => node.Name == "h2").Single()) == EmptyDetail
            && empty.All(node => node.Name == "a").Select(link => $"{Plain(link)} -> {session.PathOf(link)}").SequenceEqual(["Straßen öffnen -> /streets"])
            && page.All(node => node.Name == "table").Count() == 0, $"{Heading(session)} {session.Nav.Uri} {(empty is null ? "kein Leerzustand" : Plain(empty))}");

        await using var list = await List(services);
        var cards = Cards(list);
        checks.That("P4-E1", "Die Tourliste zeigt Zettel Ost, Zettel Süd, Zettel West in dieser Reihenfolge",
            cards.Select(CardName).SequenceEqual([Stock.OstName, SuedName, Stock.WestName]), Shown(cards.Select(CardName)));
        var sued = cards.SingleOrDefault(card => card.Attr("data-tour-id") == created?.Id);
        checks.That("P4-E1", "Zettel Süd steht in der Tourliste mit „0 Straßen“ und „0 Zettel“",
            sued is not null && Badges(sued).SequenceEqual(["0 Straßen", "0 Zettel"]), sued is null ? "keine Karte" : Shown(Badges(sued)));
        checks.That("P4-E1", "Keine Renderfehler", session.Errors.Count == 0 && list.Errors.Count == 0, session.ErrorText + list.ErrorText);

        checks.That("P4-K1", "Anlegen: Die neue Tour steht mit dem bisherigen Audit-Benutzer und ihrem Erstelldatum in der Datenbank; die Liste führt mit benannten Links zu Detail und Bearbeiten",
            created is { CreatedBy: "Anonymous" } && created.CreatedAt > DateTime.UtcNow.AddMinutes(-10) && sued is not null
            && list.PathOf(Link(sued, "Straßen öffnen")) == $"/distribution-tours/{created.Id}/streets" && Link(sued, "Straßen öffnen").Attr("aria-label") == "Straßen öffnen: Zettel Süd"
            && list.PathOf(Link(sued, "Bearbeiten")) == $"/distribution-tour/edit/{created.Id}" && Link(sued, "Bearbeiten").Attr("aria-label") == "Zettel Süd bearbeiten",
            $"Ersteller={created?.CreatedBy}");
    }

    private static async Task P4_E2_EditStaff(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services);
        var before = Part(session.PageNode<StreetsForDistributionTour>(), "tour-staff");
        await session.Follow<EditDistributionTour>(Link(session.PageNode<StreetsForDistributionTour>().All(node => node.HasClass("ctm-page-head")).Single(), "Bearbeiten"));
        checks.That("P4-E2", "Gegeben: Zettel West mit Mitarbeiter „Jugendgruppe A“; „Bearbeiten“ öffnet die Seite „Zettel West bearbeiten“ mit dem Mitarbeiter im Feld",
            before == "Mitarbeiter Jugendgruppe A" && Heading(session) == "Zettel West bearbeiten" && session.Nav.Uri == $"http://localhost/distribution-tour/edit/{Stock.WestId}"
            && session.Value("Name") == Stock.WestName && session.Value("Staff") == "Jugendgruppe A" && session.OpenedDialogs.Count == 0, $"{before} | {Heading(session)} | {session.Value("Staff")}");

        await session.Type("Staff", "Pfadfinder West");
        await SaveTour(session);
        var page = session.PageNode<StreetsForDistributionTour>();
        checks.That("P4-E2", "Nach dem Speichern zeigt das Tourdetail „Mitarbeiter Pfadfinder West“",
            Heading(session) == Stock.WestName && Part(page, "tour-staff") == "Mitarbeiter Pfadfinder West" && session.StatusLines().SequenceEqual(["Tour gespeichert: Zettel West."]),
            $"{Part(page, "tour-staff")} {Shown(session.StatusLines())}");

        var export = await Export(services, session, "PDF");
        var print = Texts(Pdf(export));
        checks.That("P4-E2", "Der PDF-Ausdruck von Zettel West enthält „Team: Pfadfinder West“",
            print.Contains("Team: Pfadfinder West Team: Pfadfinder West") && print.Contains("Zetteltour: Zettel West Zetteltour: Zettel West") && !print.Any(line => line.Contains("Jugendgruppe A")) && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-west.pdf",
            Shown(print));
        var stored = await Store.Query(services, db => db.DistributionTours.AsNoTracking().SingleAsync(tour => tour.Id == Stock.WestId));
        checks.That("P4-K1", "Team bearbeiten: Dieselbe Tour trägt den neuen Mitarbeiter und den Bearbeiter; Name und Straßen bleiben",
            stored is { Name: Stock.WestName, Staff: "Pfadfinder West", UpdatedBy: "Anonymous" } && (await TourNames(services)).Count == 2
            && StreetRows(page).Select(row => row.Name).SequenceEqual(["Ahornweg", "Birkenallee", "Eichenstraße"]) && session.Errors.Count == 0, $"{stored.Staff} {session.ErrorText}");
    }

    /// <summary>
    /// P4-E3 führt über das Straßenformular aus P3 (Seite „Straße bearbeiten“ unter /street/edit/{Id}): Die Orga öffnet die
    /// Lindenstraße über „Bearbeiten“ in der Straßenliste, wählt Zettel Ost, trägt 20 Zettel ein und speichert. Danach
    /// lädt der Test Tourdetail und Start in neuen Sitzungen.
    /// </summary>
    private static async Task P4_E3_AssignStreetInStreetForm(IServiceProvider services, Checks checks)
    {
        const string example = "Die Orga setzt im Formular der Lindenstraße die Zetteltour „Zettel Ost“ und 20 Zettel und speichert; das Tourdetail zeigt Kastanienweg mit 30 und Lindenstraße mit 20 Zetteln und die Summe 50, und der Start nennt keine Straße ohne Zetteltour mehr";
        var streets = await Store.Query(services, db => db.Streets.AsNoTracking().Where(street => street.Id == Stock.Kastanienweg || street.Id == Stock.Lindenstrasse).ToListAsync());
        var kastanie = streets.Single(street => street.Id == Stock.Kastanienweg);
        var linde = streets.Single(street => street.Id == Stock.Lindenstrasse);
        await using var startBefore = await UiSession.Start<ChristmasTreeManager.Components.Pages.Index>(services, "", signedIn: true);
        var hintBefore = startBefore.Tree().ById("streets-without-distribution-tour") is { } shownBefore ? Plain(shownBefore) : null;
        checks.That("P4-E3", "Gegeben: Zettel Ost mit Kastanienweg (30 Zettel) und die Lindenstraße ohne Zetteltour; der Start nennt sie als einzige Straße ohne Zetteltour",
            kastanie is { DistributionTourId: Stock.OstId, DistributionTourFormCount: 30 } && linde.DistributionTourId is null
            && await Store.Query(services, db => db.Streets.CountAsync(street => street.DistributionTourId == Stock.OstId)) == 1
            && await Store.Query(services, db => db.Streets.CountAsync(street => street.DistributionTourId == null)) == 1
            && hintBefore == "1 Straße ohne Zetteltour Straßen zuordnen",
            $"Kastanienweg={kastanie.DistributionTourId}/{kastanie.DistributionTourFormCount}, Lindenstraße={linde.DistributionTourId ?? "ohne"}, Start: {hintBefore ?? "kein Hinweis"}");

        // P4-K2: „Bearbeiten“ der Detailzeile führt über die ID der Straße zur Seite aus P3.
        await using var detail = await Detail(services, Stock.OstId);
        var links = RowEditLinks(detail.PageNode<StreetsForDistributionTour>());
        checks.That("P4-K2", "„Bearbeiten“ in der Zeile des Kastanienwegs führt zur Seite „Straße bearbeiten“ aus P3 unter /street/edit/ mit der ID dieser Straße und heißt für Vorleseprogramme „Kastanienweg bearbeiten“",
            links.Select(link => $"{link.Attr("aria-label")} -> {detail.PathOf(link)}").SequenceEqual([$"Kastanienweg bearbeiten -> /street/edit/{Stock.Kastanienweg}"])
            && links.All(link => link.HasClass("ctm-btn") && link.Attr("tabindex") is null),
            Shown(links.Select(link => $"{link.Attr("aria-label")} -> {detail.PathOf(link)}")));
        await detail.Follow<EditStreet>(links.Single());
        checks.That("P4-K2", "Der Link öffnet die Seite „Kastanienweg bearbeiten“ mit Zettel Ost und 30 Zetteln im Formular",
            detail.PageShown<EditStreet>() && Heading(detail) == "Kastanienweg bearbeiten" && detail.ChosenText("DistributionTourId") == Stock.OstName
            && detail.Value("DistributionTourFormCount") == "30" && detail.OpenedDialogs.Count == 0 && detail.Errors.Count == 0,
            $"{Heading(detail)} {detail.ChosenText("DistributionTourId")} {detail.Value("DistributionTourFormCount")} {detail.ErrorText}");

        // P4-E3: das Straßenformular aus P3 über die Straßenliste.
        await using var session = await UiSession.Start<Streets>(services, "streets", signedIn: true);
        var lindenLink = session.PageNode<Streets>().All(node => node.Name == "a" && Plain(node) == "Bearbeiten" && node.Attr("href") == $"street/edit/{Uri.EscapeDataString(Stock.Lindenstrasse)}").Single();
        await session.Follow<EditStreet>(lindenLink);
        session.Nav.Navigations.Clear();
        var opened = Heading(session);
        await session.Choose("DistributionTourId", Stock.OstName);
        await session.Type("DistributionTourFormCount", "20");
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P4-E3", "Im Formular der Lindenstraße („Lindenstraße bearbeiten“) Zetteltour „Zettel Ost“ und 20 Zettel eintragen und speichern: die Seite führt ohne Fehler zur Straßenliste",
            opened == "Lindenstraße bearbeiten" && session.Nav.Navigations.SequenceEqual([("http://localhost/streets", false)]) && session.VisibleErrors().Count == 0 && session.Errors.Count == 0,
            $"{opened} {Shown(session.Nav.Navigations.Select(navigation => navigation.Uri))} {session.ErrorText}");
        var saved = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(street => street.Id == Stock.Lindenstrasse));
        checks.That("P4-E3", "Neu gelesen: Die Lindenstraße steht auf Zettel Ost mit 20 Zetteln",
            saved is { DistributionTourId: Stock.OstId, DistributionTourFormCount: 20 }, $"{saved.DistributionTourId}/{saved.DistributionTourFormCount}");

        // Erneut geladen: Tourdetail und Start in neuen Sitzungen.
        await using var reloaded = await Detail(services, Stock.OstId);
        var page = reloaded.PageNode<StreetsForDistributionTour>();
        var rows = StreetRows(page);
        checks.That("P4-E3", "Das Tourdetail von Zettel Ost zeigt Kastanienweg mit 30 und Lindenstraße mit 20 Zetteln",
            Heading(reloaded) == Stock.OstName && rows.Select(row => (row.Name, row.Forms)).SequenceEqual([("Kastanienweg", "30"), ("Lindenstraße", "20")]),
            Shown(rows.Select(row => $"{row.Name} {row.Forms}")));
        checks.That("P4-E3", "Das Tourdetail von Zettel Ost zeigt die Summe 50",
            FooterCells(page).Select(Plain).SequenceEqual(["Summe", "50"]) && Part(page, "tour-form-count") == "50 Zettel" && Part(page, "tour-street-count") == "2 Straßen",
            $"{Shown(FooterCells(page).Select(Plain))} {Part(page, "tour-form-count")}");
        var reloadedLinks = RowEditLinks(page).Select(link => $"{link.Attr("aria-label")} -> {reloaded.PathOf(link)}").ToList();
        checks.That("P4-K2", "Nach dem Speichern hat auch die neue Zeile der Lindenstraße „Bearbeiten“ mit ihrer ID und ihrem Namen",
            reloadedLinks.SequenceEqual([$"Kastanienweg bearbeiten -> /street/edit/{Stock.Kastanienweg}", $"Lindenstraße bearbeiten -> /street/edit/{Stock.Lindenstrasse}"]), Shown(reloadedLinks));
        await using var start = await UiSession.Start<ChristmasTreeManager.Components.Pages.Index>(services, "", signedIn: true);
        checks.That("P4-E3", "Der Start nennt keine Straße ohne Zetteltour mehr",
            start.Tree().ById("streets-without-distribution-tour") is null && !start.Tree().Text().Contains("ohne Zetteltour") && start.Errors.Count == 0 && reloaded.Errors.Count == 0,
            start.ErrorText + reloaded.ErrorText);
    }

    private static async Task P4_E4_DetailTable(IServiceProvider services, Checks checks)
    {
        var given = await Store.Query(services, db => db.Streets.AsNoTracking().Where(street => street.DistributionTourId == Stock.WestId)
            .OrderBy(street => street.Id).Select(street => $"{street.Name} {street.DistributionTourFormCount}").ToListAsync());
        checks.That("P4-E4", "Gegeben: Zettel West mit Ahornweg (40 Zettel), Eichenstraße (35) und Birkenallee (25)",
            given.Order(StringComparer.Ordinal).SequenceEqual(["Ahornweg 40", "Birkenallee 25", "Eichenstraße 35"]), Shown(given));

        await using var session = await Detail(services);
        var page = session.PageNode<StreetsForDistributionTour>();
        var rows = StreetRows(page);
        checks.That("P4-E4", "Die Tabelle des Tourdetails zeigt Ahornweg, Birkenallee und Eichenstraße mit ihren Zettelzahlen 40, 25 und 35",
            Heading(session) == Stock.WestName && rows.Select(row => (row.Name, row.Forms)).SequenceEqual([("Ahornweg", "40"), ("Birkenallee", "25"), ("Eichenstraße", "35")]),
            Shown(rows.Select(row => $"{row.Name} {row.Forms}")));
        var footer = FooterCells(page);
        checks.That("P4-E4", "In der Fußzeile steht die Summe 100",
            footer.Select(Plain).SequenceEqual(["Summe", "100"]) && page.All(node => node.Name == "tfoot").Count() == 1, Shown(footer.Select(Plain)));
        checks.That("P4-E4", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
        checks.That("P4-K2", "Der Kopf des Tourdetails nennt Mitarbeiter, Straßenzahl und Zettelsumme; Kastanienweg der Gegentour fehlt",
            Part(page, "tour-staff") == "Mitarbeiter Jugendgruppe A" && Part(page, "tour-street-count") == "3 Straßen" && Part(page, "tour-form-count") == "100 Zettel"
            && rows.All(row => row.Name != "Kastanienweg") && rows.Select(row => row.Id).SequenceEqual([Stock.Ahornweg, Stock.Birkenallee, Stock.Eichenstrasse]),
            $"{Part(page, "tour-staff")} · {Part(page, "tour-street-count")} · {Part(page, "tour-form-count")}");
        var links = RowEditLinks(page).Select(link => $"{link.Attr("aria-label")} -> {session.PathOf(link)}").ToList();
        checks.That("P4-K2", "Jede Straßenzeile hat „Bearbeiten“ zur Seite „Straße bearbeiten“ aus P3: Ziel /street/edit/ mit der ID der Straße, zugänglicher Name „Straße bearbeiten“, in der Reihenfolge der Tabelle",
            links.SequenceEqual([$"Ahornweg bearbeiten -> /street/edit/{Stock.Ahornweg}", $"Birkenallee bearbeiten -> /street/edit/{Stock.Birkenallee}", $"Eichenstraße bearbeiten -> /street/edit/{Stock.Eichenstrasse}"])
            && typeof(EditStreet).GetCustomAttributes<RouteAttribute>().Any(route => route.Template == "/street/edit/{Id}"), Shown(links));
    }

    private static async Task P4_E5_BlockedDelete(IServiceProvider services, Checks checks)
    {
        var before = await Snapshot(services);
        var given = await Store.Query(services, db => db.Streets.AsNoTracking().Where(street => street.DistributionTourId == Stock.OstId).Select(street => street.Name).ToListAsync());
        await using var session = await Edit(services, Stock.OstId);
        checks.That("P4-E5", "Gegeben: Zettel Ost mit der Straße Kastanienweg; geöffnet ist „Zettel Ost bearbeiten“",
            given.SequenceEqual(["Kastanienweg"]) && Heading(session) == "Zettel Ost bearbeiten", $"{Shown(given)} {Heading(session)}");

        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 1, "Sperrdialog");
        var dialog = Dialogs(session).Single();
        const string message = "„Zettel Ost“ hat noch 1 Straße: Kastanienweg. Ordnen Sie diese Straße zuerst einer anderen Tour oder keiner Tour zu. Danach lässt sich die Tour löschen.";
        var text = dialog.All(node => node.Name == "p").Select(node => node.Text().Trim()).ToList();
        checks.That("P4-E5", "Der Dialog „Tour kann nicht gelöscht werden“ zeigt wörtlich den freigegebenen Text",
            session.OpenedDialogs.Single() == "Tour kann nicht gelöscht werden" && text.SequenceEqual([message]), $"{session.OpenedDialogs.Single()}: {Shown(text)}");
        var buttons = dialog.All(node => node.Name == "button").Select(Plain).ToList();
        checks.That("P4-E5", "Der Dialog bietet nur „Schließen“", buttons.SequenceEqual(["Schließen"]) && dialog.All(node => node.Name == "a").Count() == 0, Shown(buttons));

        await session.ClickWithoutWaiting(session.NativeButton("Schließen"));
        await session.WaitFor(() => session.Js.LastFocus == "delete-tour", "Fokus zurück auf Löschen");
        checks.That("P4-E5", "Zettel Ost und Kastanienweg bleiben unverändert",
            before == await Snapshot(services) && session.PageShown<EditDistributionTour>() && session.Nav.Navigations.Count == 0 && Dialogs(session).Count == 0, "Bestand weicht ab");
        checks.That("P4-E5", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
        checks.That("P4-K4", "Der Sperrdialog schließt mit Esc, hat keine Schließen-Ecke, und der Fokus geht zurück auf „Löschen“",
            session.LastDialogOptions is { CloseDialogOnEsc: true, ShowClose: false } && session.Js.LastFocus == "delete-tour"
            && !session.Tree().ById("delete-tour")!.Attributes.ContainsKey("disabled"), $"Fokus={session.Js.LastFocus}");
    }

    private static async Task P4_E6_ListCsv(IServiceProvider services, Checks checks)
    {
        var given = await Store.Query(services, db => db.DistributionTours.AsNoTracking().OrderBy(tour => tour.Name).Select(tour => $"{tour.Name} ({tour.Staff})").ToListAsync());
        checks.That("P4-E6", "Gegeben: Zettel Ost (Jugendgruppe B) und Zettel West (Jugendgruppe A)", given.SequenceEqual(["Zettel Ost (Jugendgruppe B)", "Zettel West (Jugendgruppe A)"]), Shown(given));

        await using var session = await List(services);
        var export = await Export(services, session, "CSV");
        var (raw, rows) = await Csv(export);
        checks.That("P4-E6", "Die Kopfzeile der CSV-Datei lautet „Id,Name,Staff,CreatedBy,UpdatedBy,UpdatedAt,CreatedAt“",
            raw.Split('\n', 2)[0].TrimEnd('\r') == ListHeader, raw.Split('\n', 2)[0]);
        checks.That("P4-E6", "Danach folgen genau zwei Zeilen, zuerst Zettel Ost, dann Zettel West",
            rows.Count == 3 && rows.All(row => row.Length == 7) && rows.Skip(1).Select(row => row[1]).SequenceEqual([Stock.OstName, Stock.WestName])
            && rows.Skip(1).Select(row => row[0]).SequenceEqual([Stock.OstId, Stock.WestId]), Shown(rows.Select(row => string.Join("|", row))));
        checks.That("P4-K3", "Tourliste als CSV: Der Dialog nennt Umfang, Dateiname „zetteltouren.csv“ und Zeilenzahl; die Vorschau zeigt die Zeilen der Datei",
            PreviewMatches(export, rows) && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.csv" && export.Scope == "Alle 2 Zetteltouren, nach Namen sortiert"
            && export.Href == "/export/distributiontours/csv" && session.Errors.Count == 0, $"{export.Name} | {export.Scope} | {export.Href} {session.ErrorText}");
    }

    private static async Task P4_E7_ListExcel(IServiceProvider services, Checks checks)
    {
        await using var session = await List(services);
        var export = await Export(services, session, "Excel");
        var rows = Excel(export, out _);
        checks.That("P4-E7", "Die Excel-Datei hat die sieben Spalten der CSV-Datei",
            rows.Count > 0 && rows[0].SequenceEqual(ListHeader.Split(',')) && rows.All(row => row.Length == 7), rows.Count == 0 ? "leer" : string.Join(",", rows[0]));
        checks.That("P4-E7", "Sie hat genau zwei Datenzeilen: Zettel Ost mit Staff „Jugendgruppe B“ und Zettel West mit Staff „Jugendgruppe A“",
            rows.Count == 3 && rows.Skip(1).Select(row => (row[1], row[2])).SequenceEqual([(Stock.OstName, "Jugendgruppe B"), (Stock.WestName, "Jugendgruppe A")]),
            Shown(rows.Skip(1).Select(row => string.Join("|", row))));
        checks.That("P4-K3", "Tourliste als Excel: Dateiname „zetteltouren.xlsx“, gültige Excel-Datei, Vorschau wie die Datei",
            PreviewMatches(export, rows) && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.xlsx" && export.Href == "/export/distributiontours/excel"
            && export.File.ContentType == "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" && session.Errors.Count == 0, $"{export.Name} | {export.Href} {session.ErrorText}");
    }

    private static async Task P4_E8_DetailPdf(IServiceProvider services, Checks checks)
    {
        var given = await Store.Query(services, db => db.Streets.AsNoTracking().Where(street => street.DistributionTourId == Stock.WestId)
            .OrderBy(street => street.Name).Select(street => $"{street.City}, {street.Name}, {street.DistributionTourFormCount}").ToListAsync());
        await using var session = await Detail(services);
        checks.That("P4-E8", "Gegeben: Zettel West mit Team „Jugendgruppe A“ und den Straßen Ahornweg (40), Eichenstraße (35) und Birkenallee (25) in Musterstadt",
            given.SequenceEqual(["Musterstadt, Ahornweg, 40", "Musterstadt, Birkenallee, 25", "Musterstadt, Eichenstraße, 35"])
            && Part(session.PageNode<StreetsForDistributionTour>(), "tour-staff") == "Mitarbeiter Jugendgruppe A", Shown(given));

        var export = await Export(services, session, "PDF");
        var lines = Pdf(export);
        var print = Texts(lines);
        checks.That("P4-E8", "Der Ausdruck zeigt „Zetteltour: Zettel West“ und „Team: Jugendgruppe A“",
            lines.Count >= 4 && TwiceSideBySide(lines[0], "AKTION CHRISTBAUM")
            && TwiceSideBySide(lines[1], "Zetteltour: Zettel West") && print[2] == "Team: Jugendgruppe A Team: Jugendgruppe A"
            && TwiceSideBySide(lines[3], "Ort", "Straße", "Zettel", "OK"), Shown(print));
        checks.That("P4-E8", "Dann folgt je Straße eine Zeile „Musterstadt, Ahornweg, 40“, „Musterstadt, Birkenallee, 25“, „Musterstadt, Eichenstraße, 35“, die zweimal nebeneinander steht",
            lines.Count == 9 && TwiceSideBySide(lines[4], "Musterstadt", "Ahornweg", "40") && TwiceSideBySide(lines[5], "Musterstadt", "Birkenallee", "25")
            && TwiceSideBySide(lines[6], "Musterstadt", "Eichenstraße", "35"),
            Shown(lines.Select(line => string.Join(" ", line.Select(run => $"{run.Text}@{run.X:F0}/{run.Top:F0}")))));
        checks.That("P4-E8", "Am Ende steht zweimal „Summe Zettel: 100“",
            lines.Count == 9 && TwiceSideBySide(lines[^2], "Summe Zettel: 100") && print[^1].Contains("Seite 1 von 1"), Shown(print));
        checks.That("P4-K3", "Tourdetail als PDF: Dateiname „zetteltour-zettel-west.pdf“; die Vorschau zeigt Kopf, Team, die Zeilen doppelt und zweimal die Summe wie der Ausdruck",
            session.Tree().ById("cover-open") == null && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-west.pdf" && export.Name == export.File.FileDownloadName && export.Count == 3 && export.Rows.Length == 3
            && export.Href == $"/export/distributiontours/{Stock.WestId}/streets/pdf"
            && export.Preview.Contains("Zetteltour: Zettel West") && export.Preview.Contains("Team: Jugendgruppe A")
            && export.Rows.Select(Plain).SequenceEqual(given.Select(row => $"{row} · {row}")) && export.Preview.Contains("Summe Zettel: 100 · Summe Zettel: 100")
            && export.Scope == "Zettel West: 3 Straßen, 100 Zettel insgesamt, nach Straßennamen sortiert" && session.Errors.Count == 0, $"{export.Name} | {export.Scope} | {export.Preview} {session.ErrorText}");
    }

    private static async Task P4_E9_DetailCsv(IServiceProvider services, Checks checks)
    {
        var ahorn = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(street => street.Id == Stock.Ahornweg));
        var kastanie = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(street => street.Id == Stock.Kastanienweg));
        checks.That("P4-E9", "Gegeben: Zettel West, der Ahornweg gilt ab Hausnummer 3 ohne Obergrenze; Kastanienweg gehört zu Zettel Ost",
            ahorn is { DistributionTourId: Stock.WestId, LowestHouseNumber: 3, HighestHouseNumber: uint.MaxValue } && kastanie.DistributionTourId == Stock.OstId,
            $"Ahornweg {ahorn.LowestHouseNumber}-{ahorn.HighestHouseNumber}, Kastanienweg {kastanie.DistributionTourId}");

        await using var session = await Detail(services);
        var export = await Export(services, session, "CSV");
        var (raw, rows) = await Csv(export);
        checks.That("P4-E9", "Die Datei hat die 16 Spalten des Straßenexports",
            raw.Split('\n', 2)[0].TrimEnd('\r') == StreetHeader && rows.Count > 0 && rows[0].Length == 16 && rows.All(row => row.Length == 16)
            && rows[0].SequenceEqual(ExportService.GetProperties(typeof(Street)).Select(column => column.Key)), raw.Split('\n', 2)[0]);
        checks.That("P4-E9", "Sie hat genau drei Zeilen Ahornweg, Birkenallee, Eichenstraße mit DistributionTourFormCount 40, 25 und 35",
            rows.Count == 4 && rows.Skip(1).Select(row => (row[StreetName], row[StreetForms])).SequenceEqual([("Ahornweg", "40"), ("Birkenallee", "25"), ("Eichenstraße", "35")]),
            Shown(rows.Skip(1).Select(row => $"{row[StreetName]} {row[StreetForms]}")));
        checks.That("P4-E9", "DisplayName lautet bei Ahornweg „Ahornweg 3-ꝏ | Musterstadt“", rows.Count > 1 && rows[1][StreetDisplayName] == "Ahornweg 3-ꝏ | Musterstadt", rows.Count > 1 ? rows[1][StreetDisplayName] : "keine Zeile");
        checks.That("P4-E9", "Kastanienweg fehlt", !raw.Contains("Kastanienweg") && rows.All(row => row[StreetId] != Stock.Kastanienweg), raw);
        checks.That("P4-K3", "Tourdetail als CSV: Dateiname „zetteltour-zettel-west.csv“, Vorschau wie die Datei; die Spalten der Tourzuordnung sind gefüllt, weil die Tourbeziehungen geladen sind",
            PreviewMatches(export, rows) && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-west.csv" && export.File.ContentType == "text/csv"
            && rows.Skip(1).All(row => row[StreetTourId] == Stock.WestId) && rows.Skip(1).Select(row => row[StreetCollectionTourId]).SequenceEqual([Stock.NordId, Stock.SuedId, Stock.NordId])
            && export.Href.StartsWith("/export/streets/csv(fileName='zetteltour-zettel-west')?", StringComparison.Ordinal) && session.Errors.Count == 0, $"{export.Name} | {export.Href} {session.ErrorText}");
    }

    private static async Task P4_E10_DetailExcel(IServiceProvider services, Checks checks)
    {
        await using var session = await Detail(services);
        var export = await Export(services, session, "Excel");
        var rows = Excel(export, out var cells);
        checks.That("P4-E10", "Es entsteht eine Excel-Datei mit den 16 Spalten des Straßenexports",
            export.File.ContentType == "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" && export.File.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-west.xlsx"
            && rows.Count > 0 && rows[0].SequenceEqual(StreetHeader.Split(',')) && rows.All(row => row.Length == 16), rows.Count == 0 ? "leer" : string.Join(",", rows[0]));
        checks.That("P4-E10", "Sie hat genau drei Datenzeilen Ahornweg, Birkenallee, Eichenstraße",
            rows.Count == 4 && rows.Skip(1).Select(row => row[StreetName]).SequenceEqual(["Ahornweg", "Birkenallee", "Eichenstraße"]), Shown(rows.Skip(1).Select(row => row[StreetName])));
        checks.That("P4-E10", "DistributionTourFormCount steht als Zahl 40, 25 und 35 darin",
            cells.Count == 4 && cells.Skip(1).Select(row => row[StreetForms]).SequenceEqual([("40", true), ("25", true), ("35", true)]),
            Shown(cells.Skip(1).Select(row => $"{row[StreetForms].Value} Zahl={row[StreetForms].IsNumber}")));
        checks.That("P4-K3", "Tourdetail als Excel: Die Aktion liefert eine Datei (bisher geschah nichts); Dateiname „zetteltour-zettel-west.xlsx“, Vorschau wie die Datei, Kastanienweg fehlt",
            PreviewMatches(export, rows) && export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-west.xlsx" && rows.All(row => row[StreetName] != "Kastanienweg")
            && export.Href.StartsWith("/export/streets/excel(fileName='zetteltour-zettel-west')?", StringComparison.Ordinal) && session.Errors.Count == 0, $"{export.Name} | {export.Href} {session.ErrorText}");
    }

    private static async Task P4_E11_EmptyPdf(IServiceProvider services, Checks checks)
    {
        await AddTour(services, SuedId, SuedName, "Jugendgruppe C");
        await using var session = await Detail(services, SuedId);
        var page = session.PageNode<StreetsForDistributionTour>();
        checks.That("P4-E11", "Gegeben: die Zetteltour „Zettel Süd“ mit Mitarbeiter „Jugendgruppe C“ und ohne Straße",
            Heading(session) == SuedName && Part(page, "tour-staff") == "Mitarbeiter Jugendgruppe C" && Part(page, "tour-street-count") == "0 Straßen" && Empty(page) is not null,
            $"{Heading(session)} {Part(page, "tour-staff")} {Part(page, "tour-street-count")}");

        var export = await Export(services, session, "PDF");
        var print = Texts(Pdf(export));
        checks.That("P4-E11", "Der Ausdruck zeigt „Zetteltour: Zettel Süd“ und „Team: Jugendgruppe C“", print.Skip(1).Take(2).SequenceEqual(["Zetteltour: Zettel Süd Zetteltour: Zettel Süd", "Team: Jugendgruppe C Team: Jugendgruppe C"]), Shown(print));
        checks.That("P4-E11", "Er enthält keine Straßenzeile und zweimal „Summe Zettel: 0“", print.Count == 5 && print[3] == "Summe Zettel: 0 Summe Zettel: 0" && print[4].Contains("Seite 1 von 1"), Shown(print));
        checks.That("P4-K3", "Leerer Ausdruck: Dateiname „zetteltour-zettel-sued.pdf“; die Vorschau nennt 0 Zeilen, Kopf, Team und zweimal die Summe 0",
            export.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-sued.pdf" && export.Name == export.File.FileDownloadName && export.Count == 0 && export.Rows.Length == 0
            && export.Preview.Contains("Zetteltour: Zettel Süd") && export.Preview.Contains("Team: Jugendgruppe C") && export.Preview.Contains("Summe Zettel: 0 · Summe Zettel: 0")
            && export.Preview.Contains("Keine Zeilen. Der Ausdruck enthält nur Kopf, Team und die Summe 0.") && session.Errors.Count == 0, $"{export.Name} | {export.Preview} {session.ErrorText}");
    }

    // ---- Kriterien P4-K1 bis P4-K4 über die Beispiele hinaus ----

    private static async Task ListDetailAndEmptyStates(IServiceProvider services, Checks checks)
    {
        await AddTour(services, SuedId, SuedName, "   ");
        await using var list = await List(services);
        var cards = Cards(list);
        string[] Line(Node card) => [CardName(card), Plain(card.All(node => node.HasClass("ctm-muted")).Single()), .. Badges(card)];
        checks.That("P4-K1", "Die Tourliste zeigt je Tour Name, Mitarbeiter, Straßenzahl und Zettelzahl nach Namen; ohne Mitarbeiter steht „Mitarbeiter offen“",
            cards.Select(card => string.Join(" | ", Line(card))).SequenceEqual(["Zettel Ost | Mitarbeiter Jugendgruppe B | 1 Straße | 30 Zettel", "Zettel Süd | Mitarbeiter offen | 0 Straßen | 0 Zettel",
                "Zettel West | Mitarbeiter Jugendgruppe A | 3 Straßen | 100 Zettel"]), Shown(cards.Select(card => string.Join(" | ", Line(card)))));
        var actions = cards.SelectMany(card => card.All(node => node.Name == "a").Select(link => $"{link.Attr("aria-label")} -> {list.PathOf(link)}")).ToList();
        checks.That("P4-K1", "Jede Tour hat die sichtbaren Aktionen „Straßen öffnen“ und „Bearbeiten“; gleichlautende Aktionen tragen den Namen ihrer Tour als zugänglichen Namen",
            actions.SequenceEqual(new[] { (Stock.OstId, Stock.OstName), (SuedId, SuedName), (Stock.WestId, Stock.WestName) }.SelectMany(tour => new[]
                { $"Straßen öffnen: {tour.Item2} -> /distribution-tours/{tour.Item1}/streets", $"{tour.Item2} bearbeiten -> /distribution-tour/edit/{tour.Item1}" }))
            && cards.All(card => card.All(node => node.Name == "a").Select(Plain).SequenceEqual(["Straßen öffnen", "Bearbeiten"])), Shown(actions));
        var head = list.PageNode<DistributionTours>().All(node => node.HasClass("ctm-page-head")).Single();
        checks.That("P4-K1", "Im Kopf der Liste stehen „Exportieren“ und „Neue Zetteltour“ zur eigenen Seite; die Liste öffnet keinen Dialog",
            Heading(list) == "Zetteltouren" && list.PathOf(Link(head, "Neue Zetteltour")) == "/distribution-tour/add" && head.All(node => node.Name == "button").Select(Plain).SequenceEqual(["Exportieren"])
            && list.OpenedDialogs.Count == 0 && list.Errors.Count == 0, list.ErrorText);

        await using var detail = await Detail(services, SuedId);
        var page = detail.PageNode<StreetsForDistributionTour>();
        var empty = Empty(page);
        checks.That("P4-K2", "Leeres Tourdetail: „Mitarbeiter offen“, 0 Straßen, 0 Zettel und der Leerzustand mit dem Link „Straßen öffnen“ zur Straßenliste",
            Part(page, "tour-staff") == "Mitarbeiter offen" && Part(page, "tour-street-count") == "0 Straßen" && Part(page, "tour-form-count") == "0 Zettel"
            && empty is not null && Plain(empty.All(node => node.Name == "h2").Single()) == EmptyDetail && detail.PathOf(Link(empty, "Straßen öffnen")) == "/streets"
            && page.All(node => node.Name == "table").Count() == 0, empty is null ? "kein Leerzustand" : Plain(empty));
        checks.That("P4-K2", "Der Kopf des Tourdetails bietet „Exportieren“ und „Bearbeiten“ der Tour mit dem zugänglichen Namen „Zettel Süd bearbeiten“",
            detail.PathOf(Link(page, "Bearbeiten")) == $"/distribution-tour/edit/{SuedId}" && Link(page, "Bearbeiten").Attr("aria-label") == "Zettel Süd bearbeiten"
            && page.All(node => node.Name == "button").Select(Plain).SequenceEqual(["Exportieren"]), Link(page, "Bearbeiten").Attr("aria-label"));

        // Eine Straße: Einzahl im Kopf, Hausnummernbereich wie im Entwurf.
        await using var ost = await Detail(services, Stock.OstId);
        await using var west = await Detail(services);
        string Ranges(UiSession session) => string.Join(", ", session.PageNode<StreetsForDistributionTour>().All(node => node.Name == "td" && node.Attr("data-label") == "Nummern").Select(Plain));
        checks.That("P4-K2", "Das Tourdetail zeigt je Straße Ortsteil und Hausnummernbereich („ab 3“, „1–30“) und zählt eine einzelne Straße in der Einzahl",
            Part(ost.PageNode<StreetsForDistributionTour>(), "tour-street-count") == "1 Straße" && Ranges(ost) == "1–20" && Ranges(west) == "ab 3, 1–30, 1–60"
            && west.PageNode<StreetsForDistributionTour>().All(node => node.Name == "td" && node.Attr("data-label") == "Ortsteil").Select(Plain).SequenceEqual(["Nord", "Süd", "Nord"]),
            $"{Ranges(ost)} | {Ranges(west)}");

        // Tour nicht (mehr) vorhanden: Detail und Bearbeiten zeigen den Rückweg.
        foreach (var (name, open) in new (string, Func<Task<UiSession>>)[]
        {
            ("Tourdetail mit unbekannter ID", () => Detail(services, "gibt-es-nicht")), ("Bearbeiten mit unbekannter ID", () => Edit(services, "gibt-es-nicht")),
            ("Bearbeiten ohne ID", () => UiSession.Start<EditDistributionTour>(services, "distribution-tour/edit", signedIn: true))
        })
        {
            await using var unknown = await open();
            var content = unknown.Tree().All(node => node.HasClass("ctm-page")).Single();
            var hint = Empty(content);
            checks.That(name.StartsWith("Tourdetail", StringComparison.Ordinal) ? "P4-K2" : "P4-K1", $"{name}: „Tour nicht gefunden“ mit dem Rückweg „Alle Zetteltouren“, ohne Tabelle und ohne Formular",
                Heading(unknown) == "Tour nicht gefunden" && hint is not null && Plain(hint.All(node => node.Name == "h2").Single()) == "Diese Tour gibt es nicht (mehr)"
                && hint.All(node => node.Name == "a").Select(link => $"{Plain(link)} -> {unknown.PathOf(link)}").SequenceEqual(["Alle Zetteltouren -> /distribution-tours"])
                && content.All(node => node.Name is "form" or "table").Count() == 0 && unknown.Errors.Count == 0, $"{Heading(unknown)} {unknown.ErrorText}");
        }

        // Dieselbe geöffnete Seite lädt bei einer anderen Tour-ID den neuen Bestand.
        await using var scope = services.CreateAsyncScope();
        await using var renderer = new PilotRenderer(scope.ServiceProvider);
        var component = await renderer.RenderRoot<StreetsForDistributionTour>(new() { ["distributionTourId"] = Stock.WestId });
        await renderer.SetParameters(component, new() { ["distributionTourId"] = Stock.OstId });
        var other = await renderer.Tree(component);
        checks.That("P4-K2", "Das bereits geöffnete Tourdetail zeigt bei einer neuen Tour-ID die Straßen der neuen Tour",
            Part(other, "page-title") == Stock.OstName && StreetRows(other).Select(row => row.Name).SequenceEqual(["Kastanienweg"]) && renderer.Errors.Count == 0,
            Shown(StreetRows(other).Select(row => row.Name)));

        // Leere Tourliste zuletzt: Die übrigen Ansichten sind schon gerendert.
        await Store.Query(services, db => db.Streets.ExecuteUpdateAsync(set => set.SetProperty(street => street.DistributionTourId, (string?)null)));
        await Store.Query(services, db => db.DistributionTours.ExecuteDeleteAsync());
        await using var none = await List(services);
        var noTours = Empty(none.PageNode<DistributionTours>());
        checks.That("P4-K1", "Ohne Zetteltouren zeigt die Liste „Noch keine Zetteltour“ mit „Neue Zetteltour“",
            noTours is not null && Plain(noTours.All(node => node.Name == "h2").Single()) == "Noch keine Zetteltour" && none.PathOf(Link(noTours, "Neue Zetteltour")) == "/distribution-tour/add"
            && Cards(none).Count == 0 && none.Errors.Count == 0, noTours is null ? "kein Leerzustand" : Plain(noTours));
    }

    private static async Task FormMessagesAndGuards(IServiceProvider services, Checks checks)
    {
        var before = await TourNames(services);
        await using var session = await Add(services);
        await session.Type("Staff", "Jugendgruppe C");
        await session.Save(Pilot.Trigger.SaveButton);
        var field = session.Field("Name");
        var summary = session.Tree().ById("err-summary");
        checks.That("P4-K1", "Ohne Namen steht unter „Name der Tour“ die Meldung „Bitte Tournamen angeben.“; die Seite bleibt, der Mitarbeiter bleibt stehen, und es entsteht keine Tour",
            session.ErrorAt("Name") == NameMessage && session.VisibleErrors().SequenceEqual([NameMessage]) && session.Value("Staff") == "Jugendgruppe C"
            && session.Nav.Navigations.Count == 0 && (await TourNames(services)).SequenceEqual(before), $"{session.ErrorAt("Name")} {Shown(session.VisibleErrors())}");
        checks.That("P4-K4", "Feldfehler: Das Feld ist als ungültig markiert und mit der Meldung verknüpft, die Meldung und die Fehlerliste sind ein Alarm, der Fokus geht ins Feld",
            field.Attr("aria-invalid") == "true" && field.Attr("aria-describedby") == "f-Name-err" && session.Tree().ById("f-Name-err")?.Attr("role") == "alert"
            && summary?.Attr("role") == "alert" && Plain(summary).Contains("Name der Tour: Bitte Tournamen angeben.") && session.Js.LastFocus == "f-Name", $"Fokus={session.Js.LastFocus}");
        await session.Click(summary!.All(node => node.Name == "button").Single());

        await session.Type("Name", "   ");
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("P4-K1", "Ein Name nur aus Leerzeichen gilt als fehlend", session.ErrorAt("Name") == NameMessage && (await TourNames(services)).SequenceEqual(before) && session.Value("Name") == "   ", session.ErrorAt("Name"));

        // Leerraum fällt weg; zweimaliges Absenden ergibt eine Tour.
        await session.Type("Name", "  Zettel Süd ");
        await session.Type("Staff", "  Jugendgruppe C  ");
        await session.Save(Pilot.Trigger.SaveButton);
        await session.Save(Pilot.Trigger.SaveButton);
        var stored = await Store.Query(services, db => db.DistributionTours.AsNoTracking().Where(tour => tour.Name == SuedName).ToListAsync());
        checks.That("P4-K1", "Name und Mitarbeiter stehen ohne Leerraum in der Datenbank; zweimaliges Absenden erzeugt genau eine Tour und eine Navigation zum Tourdetail",
            stored is [{ Staff: "Jugendgruppe C" }] && session.Nav.Navigations.SequenceEqual([($"{ListAddress}/{stored[0].Id}/streets", false)]) && session.Errors.Count == 0,
            $"Touren={stored.Count}, Navigationen={session.Nav.Navigations.Count} {session.ErrorText}");

        // Wurde die Tour inzwischen gelöscht, bleiben Seite und Eingaben mit einem deutschen Hinweis stehen.
        await using var edit = await Edit(services, stored[0].Id);
        await Store.Query(services, db => db.DistributionTours.Where(tour => tour.Id == stored[0].Id).ExecuteDeleteAsync());
        await edit.Type("Staff", "Pfadfinder Süd");
        await edit.Save(Pilot.Trigger.SaveButton);
        var failure = edit.Tree().ById("form-error");
        checks.That("P4-K1", "Wurde die Tour inzwischen gelöscht, zeigt die Seite einen deutschen Hinweis als Alarm; die Eingaben bleiben, es entsteht keine Tour",
            failure?.Attr("role") == "alert" && Plain(failure).StartsWith("Die Tour konnte nicht gespeichert werden.", StringComparison.Ordinal) && edit.Value("Staff") == "Pfadfinder Süd"
            && edit.Nav.Navigations.Count == 0 && edit.Js.LastFocus == "form-error" && (await TourNames(services)).SequenceEqual(before) && edit.Errors.Count == 0,
            failure is null ? "kein Hinweis" : Plain(failure));

        // Abbrechen führt ohne Speichern zurück: aus „Neue Zetteltour“ zur Liste, aus „Bearbeiten“ zum Tourdetail.
        await using var add = await Add(services);
        await using var west = await Edit(services, Stock.WestId);
        checks.That("P4-K1", "„Abbrechen“ führt aus „Neue Zetteltour“ zur Liste und aus „Bearbeiten“ zum Tourdetail",
            add.PathOf(Link(add.PageNode<AddDistributionTour>(), "Abbrechen")) == "/distribution-tours"
            && west.PathOf(Link(west.PageNode<EditDistributionTour>(), "Abbrechen")) == $"/distribution-tours/{Stock.WestId}/streets", west.PathOf(Link(west.PageNode<EditDistributionTour>(), "Abbrechen")));

        // Der Dienst selbst nimmt keine Tour ohne Namen an.
        await using var scope = services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ApplicationDbService>();
        var rejected = 0;
        try { await service.CreateDistributionTour("test", new DistributionTour { Name = " " }); } catch (ArgumentException) { rejected++; }
        try { await service.UpdateDistributionTour("test", Stock.WestId, new DistributionTour { Name = "" }); } catch (ArgumentException) { rejected++; }
        checks.That("P4-K1", "Auch der Dienst lehnt eine Tour ohne Namen beim Anlegen und beim Ändern ab", rejected == 2 && (await TourNames(services)).SequenceEqual(before), $"abgelehnt={rejected}");
    }

    private static async Task DeleteFreeTourAndRecheck(IServiceProvider services, Checks checks)
    {
        const string freeId = "p4-zettel-frei";
        await AddTour(services, freeId, "Zettel Frei", "Jugendgruppe D");
        await using var scope = services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ApplicationDbService>();
        var blocked = false;
        try { await service.DeleteDistributionTour(Stock.WestId); }
        catch (DistributionTourHasStreetsException ex) { blocked = ex.Streets.SequenceEqual(["Ahornweg", "Birkenallee", "Eichenstraße"]); }
        checks.That("P4-K1", "Der Dienst löscht eine Tour mit Straßen nicht und nennt ihre Straßen nach Namen; Tour und Straßen bleiben",
            blocked && await Store.Query(services, db => db.Streets.CountAsync(street => street.DistributionTourId == Stock.WestId)) == 3
            && (await TourNames(services)).Contains(Stock.WestName), $"gesperrt={blocked}");

        // Zwei Straßen: Mehrzahl an beiden Stellen des Dialogs.
        await Assign(services, Stock.Lindenstrasse, Stock.OstId, 20);
        await using (var ost = await Edit(services, Stock.OstId))
        {
            await ost.ClickWithoutWaiting(ost.NativeButton("Löschen"));
            await ost.WaitFor(() => ost.OpenedDialogs.Count == 1, "Sperrdialog mit zwei Straßen");
            var text = Dialogs(ost).Single().All(node => node.Name == "p").Select(node => node.Text().Trim()).ToList();
            checks.That("P4-K1", "Mit zwei Straßen nennt der Sperrdialog beide nach Namen und steht an beiden Stellen in der Mehrzahl",
                text.SequenceEqual(["„Zettel Ost“ hat noch 2 Straßen: Kastanienweg, Lindenstraße. Ordnen Sie diese Straßen zuerst einer anderen Tour oder keiner Tour zu. Danach lässt sich die Tour löschen."])
                && Dialogs(ost).Single().All(node => node.Name == "button").Select(Plain).SequenceEqual(["Schließen"]), Shown(text));
            var escaped = await ost.EscapeRadzenDialog();
            await ost.WaitFor(() => ost.Js.LastFocus == "delete-tour" && Dialogs(ost).Count == 0, "Sperrdialog schließt mit Esc");
            checks.That("P4-K4", "Der Sperrdialog schließt mit Esc und gibt den Fokus an „Löschen“ zurück; die Tour bleibt",
                escaped && ost.Js.LastFocus == "delete-tour" && (await TourNames(services)).Contains(Stock.OstName) && ost.Errors.Count == 0, $"Esc={escaped} {ost.ErrorText}");
        }
        await Assign(services, Stock.Lindenstrasse, null, 0);

        // Freie Tour: Rückfrage, Abbrechen, Esc, erneute Belegungsprüfung beim Bestätigen, dann Löschen.
        await using var session = await Edit(services, freeId);
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 1, "Rückfrage");
        var question = Dialogs(session).Single();
        checks.That("P4-K1", "Eine Tour ohne Straßen braucht eine Bestätigung: Die Rückfrage „Tour löschen?“ nennt die Tour und bietet „Abbrechen“ und „Tour löschen“",
            session.OpenedDialogs.Single() == "Tour löschen?" && Plain(question).Contains("„Zettel Frei“ wird gelöscht. Ihr ist keine Straße zugeordnet, Abholungen sind nicht betroffen. Das lässt sich nicht rückgängig machen.")
            && question.All(node => node.Name == "button").Select(Plain).SequenceEqual(["Abbrechen", "Tour löschen"]) && session.LastDialogOptions is { CloseDialogOnEsc: true, ShowClose: false },
            $"{session.OpenedDialogs.Single()}: {Plain(question)}");
        Node Button(string text) => Dialogs(session).Single().All(node => node.Name == "button" && Plain(node) == text).Single();
        int FocusOnDelete() => session.Js.FocusCalls.Count(target => target == "delete-tour");
        await session.ClickWithoutWaiting(Button("Abbrechen"));
        await session.WaitFor(() => FocusOnDelete() == 1, "Fokus nach Abbrechen");
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 2, "Rückfrage nach erneutem Öffnen");
        var escapedQuestion = await session.EscapeRadzenDialog();
        await session.WaitFor(() => FocusOnDelete() == 2, "Fokus nach Esc");
        checks.That("P4-K1", "Abbrechen und Esc schließen die Rückfrage, lassen die Tour bestehen und geben den Fokus an „Löschen“ zurück",
            escapedQuestion && (await TourNames(services)).Contains("Zettel Frei") && Dialogs(session).Count == 0 && session.PageShown<EditDistributionTour>() && session.Nav.Navigations.Count == 0,
            $"Esc={escapedQuestion}, Touren={Shown(await TourNames(services))}");

        // Zwischen Rückfrage und Löschbefehl ordnet ein zweiter Datenkontext der Tour eine Straße zu.
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 3, "Rückfrage vor der Zuordnung");
        await Assign(services, Stock.Lindenstrasse, freeId, 20);
        await session.ClickWithoutWaiting(Button("Tour löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 4, "Sperre nach geänderter Zuordnung");
        var recheck = Dialogs(session).Single().All(node => node.Name == "p").Select(node => node.Text().Trim()).ToList();
        var kept = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(street => street.Id == Stock.Lindenstrasse));
        checks.That("P4-K1", "Der Dienst prüft die Belegung beim Löschen erneut: Eine Zuordnung zwischen Rückfrage und Löschbefehl sperrt die Tour, und die Straße bleibt mit Tour und Zettelzahl erhalten",
            session.OpenedDialogs.Last() == "Tour kann nicht gelöscht werden"
            && recheck.SequenceEqual(["„Zettel Frei“ hat noch 1 Straße: Lindenstraße. Ordnen Sie diese Straße zuerst einer anderen Tour oder keiner Tour zu. Danach lässt sich die Tour löschen."])
            && kept is { DistributionTourId: freeId, DistributionTourFormCount: 20 } && (await TourNames(services)).Contains("Zettel Frei"), Shown(recheck));
        await session.ClickWithoutWaiting(session.NativeButton("Schließen"));
        await session.WaitFor(() => Dialogs(session).Count == 0, "Sperre geschlossen");

        // Der Fremdschlüssel schützt auch den direkten Löschbefehl ohne Vorabprüfung.
        var foreignKey = false;
        try { await Store.Query(services, db => db.DistributionTours.Where(tour => tour.Id == freeId).ExecuteDeleteAsync()); }
        catch (System.Data.Common.DbException) { foreignKey = true; }
        checks.That("P4-K1", "Der bestehende Fremdschlüssel lässt den direkten Löschbefehl für eine belegte Tour nicht zu",
            foreignKey && (await TourNames(services)).Contains("Zettel Frei"), $"abgelehnt={foreignKey}");

        await Assign(services, Stock.Lindenstrasse, null, 0);
        await session.ClickWithoutWaiting(session.NativeButton("Löschen"));
        await session.WaitFor(() => session.OpenedDialogs.Count == 5, "Rückfrage der freien Tour");
        await session.ClickWithoutWaiting(Button("Tour löschen"));
        await session.WaitFor(() => session.Nav.Uri == ListAddress, "Löschen öffnet die Tourliste");
        await session.Show<DistributionTours>();
        checks.That("P4-K1", "Bestätigt löscht die freie Tour endgültig und führt zur Tourliste mit „Tour gelöscht: Zettel Frei.“; die übrigen Touren und alle Straßen bleiben",
            (await TourNames(services)).SequenceEqual([Stock.OstName, Stock.WestName]) && session.StatusLines().SequenceEqual(["Tour gelöscht: Zettel Frei."])
            && Cards(session).Select(CardName).SequenceEqual([Stock.OstName, Stock.WestName]) && await Store.Query(services, db => db.Streets.CountAsync()) == 5
            && session.Errors.Count == 0, $"{Shown(await TourNames(services))} {Shown(session.StatusLines())} {session.ErrorText}");

        // Ein Tourname mit Markup-Zeichen steht überall als Text da, auch in beiden Dialogen.
        const string markupId = "p4-zettel-markup";
        const string markupName = "<b>Fett</b> & Söhne";
        await AddTour(services, markupId, markupName, "Team");
        await using var literal = await Edit(services, markupId);
        await literal.ClickWithoutWaiting(literal.NativeButton("Löschen"));
        await literal.WaitFor(() => literal.OpenedDialogs.Count == 1, "Rückfrage mit Markup-Zeichen");
        var asked = Dialogs(literal).Single();
        var askedText = Plain(asked.ById("confirm-text")!);
        await literal.ClickWithoutWaiting(asked.ById("confirm-cancel")!);
        await Assign(services, Stock.Lindenstrasse, markupId, 1);
        await literal.ClickWithoutWaiting(literal.NativeButton("Löschen"));
        await literal.WaitFor(() => literal.OpenedDialogs.Count == 2, "Sperrdialog mit Markup-Zeichen");
        var locked = Dialogs(literal).Single();
        await using var cards = await List(services);
        checks.That("P4-K4", "Ein Tourname mit Markup-Zeichen erscheint in Überschrift, Tourliste, Rückfrage und Sperrdialog wörtlich als Text",
            Heading(literal) == $"{markupName} bearbeiten" && askedText.StartsWith($"„{markupName}“ wird gelöscht.", StringComparison.Ordinal) && asked.All(node => node.Name == "b").Count() == 0
            && Plain(locked.All(node => node.Name == "p").Single()).StartsWith($"„{markupName}“ hat noch 1 Straße: Lindenstraße.", StringComparison.Ordinal) && locked.All(node => node.Name == "b").Count() == 0
            && Cards(cards).Select(CardName).Contains(markupName) && cards.PageNode<DistributionTours>().All(node => node.Name == "b").Count() == 0 && literal.Errors.Count == 0,
            $"{Heading(literal)} | {askedText} {literal.ErrorText}");
    }

    /// <summary>
    /// Eine Regel für Liste, Detail, Vorschau, CSV, Excel und PDF: nach Namen, bei gleichem Namen nach ID. Der Bestand
    /// unterscheidet sie von der Reihenfolge des Anlegens und von einer Sortierung allein nach ID.
    /// </summary>
    private static async Task OneOrderEverywhere(IServiceProvider services, Checks checks)
    {
        // Zwei Touren „Zettel Nord“: Die später angelegte hat die kleinere ID. „Zettel Anfang“ hat die größte ID und steht nach Namen vorn.
        await AddTour(services, "p4-tour-b", "Zettel Nord", "Team B");
        await AddTour(services, "p4-tour-a", "Zettel Nord", "Team A");
        await AddTour(services, "p4-tour-z", "Zettel Anfang", "Team Z");
        string[] tourIds = ["p4-tour-z", "p4-tour-a", "p4-tour-b", Stock.OstId, Stock.WestId];
        // Zwei Straßen „Ahornweg“ in Zettel West: Die später angelegte hat die kleinere ID. Der Zedernweg hat die kleinste ID und steht nach Namen hinten.
        await Store.Query(services, async db =>
        {
            db.Streets.Add(new StreetEntity { Id = "ex-st-0-zedernweg", Name = "Zedernweg", City = Stock.City, ZipCode = "99999", District = "West", DistributionTourId = Stock.WestId, DistributionTourFormCount = 5 });
            db.Streets.Add(new StreetEntity { Id = "ex-st-a-ahornweg", Name = "Ahornweg", City = "Probedorf", ZipCode = "99998", District = "Dorf", DistributionTourId = Stock.WestId, DistributionTourFormCount = 7 });
            return await db.SaveChangesAsync();
        });
        string[] streetIds = ["ex-st-a-ahornweg", Stock.Ahornweg, Stock.Birkenallee, Stock.Eichenstrasse, "ex-st-0-zedernweg"];

        await using var list = await List(services);
        var cardIds = Cards(list).Select(card => card.Attr("data-tour-id")).ToList();
        var listCsv = await Export(services, list, "CSV");
        var (_, listCsvRows) = await Csv(listCsv);
        var listExcel = await Export(services, list, "Excel", openDialog: false);
        var listExcelRows = Excel(listExcel, out _);
        checks.That("P4-K1", "Tourliste: nach Namen, bei gleichem Namen nach ID, unabhängig von der Reihenfolge des Anlegens",
            cardIds.SequenceEqual(tourIds), Shown(cardIds));
        checks.That("P4-K3", "Tourliste: Vorschau, CSV und Excel stehen in derselben Reihenfolge wie die Liste",
            listCsvRows.Skip(1).Select(row => row[0]).SequenceEqual(tourIds) && listExcelRows.Skip(1).Select(row => row[0]).SequenceEqual(tourIds)
            && PreviewMatches(listCsv, listCsvRows) && PreviewMatches(listExcel, listExcelRows) && listCsv.Count == 5,
            $"CSV {Shown(listCsvRows.Skip(1).Select(row => row[0]))} Excel {Shown(listExcelRows.Skip(1).Select(row => row[0]))}");
        var more = list.DialogNode<DistributionTourExportDialog>().ById("tour-export-more");
        checks.That("P4-K3", "Die Vorschau zeigt die ersten drei Zeilen und nennt die übrigen: „… und 2 weitere Zeilen.“", more is not null && Plain(more) == "… und 2 weitere Zeilen.", more is null ? "kein Hinweis" : Plain(more));

        await using var detail = await Detail(services);
        var rowIds = StreetRows(detail.PageNode<StreetsForDistributionTour>()).Select(row => row.Id).ToList();
        var csv = await Export(services, detail, "CSV");
        var (_, csvRows) = await Csv(csv);
        var excel = await Export(services, detail, "Excel", openDialog: false);
        var excelRows = Excel(excel, out _);
        var pdf = await Export(services, detail, "PDF", openDialog: false);
        var print = Pdf(pdf).Skip(4).SkipLast(1).ToList();
        checks.That("P4-K2", "Tourdetail: nach Straßennamen, bei gleichem Namen nach ID; die Summe zählt alle fünf Straßen",
            rowIds.SequenceEqual(streetIds) && FooterCells(detail.PageNode<StreetsForDistributionTour>()).Select(Plain).SequenceEqual(["Summe", "112"]), Shown(rowIds));
        checks.That("P4-K3", "Tourdetail: CSV und Excel stehen samt Vorschau in der Reihenfolge der Tabelle",
            csvRows.Skip(1).Select(row => row[StreetId]).SequenceEqual(streetIds) && excelRows.Skip(1).Select(row => row[StreetId]).SequenceEqual(streetIds)
            && PreviewMatches(csv, csvRows) && PreviewMatches(excel, excelRows),
            $"CSV {Shown(csvRows.Skip(1).Select(row => row[StreetId]))} Excel {Shown(excelRows.Skip(1).Select(row => row[StreetId]))}");
        checks.That("P4-K3", "Tourdetail: Der Ausdruck und seine Vorschau stehen in derselben Reihenfolge und nennen zweimal die Summe 112",
            print.Count == 6 && TwiceSideBySide(print[0], "Probedorf", "Ahornweg", "7") && TwiceSideBySide(print[1], "Musterstadt", "Ahornweg", "40")
            && TwiceSideBySide(print[2], "Musterstadt", "Birkenallee", "25") && TwiceSideBySide(print[3], "Musterstadt", "Eichenstraße", "35")
            && TwiceSideBySide(print[4], "Musterstadt", "Zedernweg", "5") && TwiceSideBySide(print[5], "Summe Zettel: 112")
            && pdf.Rows.Select(Plain).SequenceEqual(["Probedorf, Ahornweg, 7 · Probedorf, Ahornweg, 7", "Musterstadt, Ahornweg, 40 · Musterstadt, Ahornweg, 40", "Musterstadt, Birkenallee, 25 · Musterstadt, Birkenallee, 25"])
            && pdf.Count == 5 && pdf.Preview.Contains("Summe Zettel: 112 · Summe Zettel: 112"), Shown(Texts(print)));
        checks.That("P4-K3", "Eine Reihenfolge für alle Ausgaben: Keine Renderfehler", list.Errors.Count == 0 && detail.Errors.Count == 0, list.ErrorText + detail.ErrorText);
    }

    private static async Task ExportRules(IServiceProvider services, Checks checks)
    {
        // CSV maskiert Komma, Anführungszeichen und Zeilenumbruch: Jede Angabe bleibt ein Feld.
        const string staff = "Jugendgruppe \"B\", Team 2\nund Eltern";
        await Store.Query(services, db => db.DistributionTours.Where(tour => tour.Id == Stock.OstId).ExecuteUpdateAsync(set => set.SetProperty(tour => tour.Staff, staff)));
        await using var list = await List(services);
        var listCsv = await Export(services, list, "CSV");
        var (raw, rows) = await Csv(listCsv);
        checks.That("P4-K3", "CSV setzt ein Feld mit Komma, Anführungszeichen und Zeilenumbruch in Anführungszeichen; die Zeile behält ihre sieben Spalten",
            rows.Count == 3 && rows.All(row => row.Length == 7) && rows[1][2] == staff && raw.Contains("\"Jugendgruppe \"\"B\"\", Team 2\nund Eltern\"") && PreviewMatches(listCsv, rows), raw);

        // Leere Auswahl: nur die Kopfzeile, als CSV und als Excel.
        await AddTour(services, SuedId, SuedName, "Jugendgruppe C");
        await using var sued = await Detail(services, SuedId);
        var emptyCsv = await Export(services, sued, "CSV");
        var (emptyRaw, emptyRows) = await Csv(emptyCsv);
        var hint = Plain(sued.DialogNode<DistributionTourExportDialog>());
        var emptyExcel = await Export(services, sued, "Excel", openDialog: false);
        var emptyExcelRows = Excel(emptyExcel, out _);
        checks.That("P4-K3", "Eine leere Auswahl ergibt nur die Kopfzeile: Das Tourdetail ohne Straßen liefert als CSV und als Excel genau die 16 Spaltenköpfe, und der Dialog sagt das vorher",
            emptyRows.Count == 1 && emptyRaw.TrimEnd('\r', '\n') == StreetHeader && emptyExcelRows.Count == 1 && emptyExcelRows[0].SequenceEqual(StreetHeader.Split(','))
            && hint.Contains("Keine Zeilen. Die Datei enthält nur die Spaltenköpfe.") && emptyCsv.Count == 0 && emptyCsv.Rows.Length == 0
            && emptyCsv.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-sued.csv" && emptyExcel.Name == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltour_zettel-sued.xlsx" && emptyExcel.File.FileDownloadName == emptyExcel.Name,
            $"{emptyRaw} | {emptyCsv.Name} | {emptyExcel.Name}");

        // Beide Dialoge bieten PDF, CSV und Excel.
        string[] Formats(UiSession session) => session.Field("TourExportFormat").All(node => node.Name == "option").Select(Plain).ToArray();
        checks.That("P4-K3", "Formatwahl: Die Tourliste und das Tourdetail bieten PDF, CSV und Excel",
            Formats(list).SequenceEqual(["PDF zum Ausdrucken", "CSV", "Excel"]) && Formats(sued).SequenceEqual(["PDF zum Ausdrucken", "CSV", "Excel"])
            && list.OpenedDialogs.SequenceEqual(["Exportieren: Zetteltouren"]) && sued.OpenedDialogs.SequenceEqual(["Exportieren: Zettel Süd"]), $"{Shown(Formats(list))} {Shown(Formats(sued))}");

        // Der Export des Tourdetails folgt der Tour: Jede der drei Dateien von Zettel West enthält genau deren Straßen.
        await using var west = await Detail(services);
        var westCsv = await Export(services, west, "CSV");
        var (_, westRows) = await Csv(westCsv);
        var westExcel = await Export(services, west, "Excel", openDialog: false);
        var westExcelRows = Excel(westExcel, out _);
        var westPdf = Texts(Pdf(await Export(services, west, "PDF", openDialog: false)));
        checks.That("P4-K3", "Der Export des Tourdetails folgt der Tour: PDF, CSV und Excel von Zettel West enthalten Ahornweg, Birkenallee und Eichenstraße, nie Kastanienweg oder Lindenstraße",
            westRows.Skip(1).Select(row => row[StreetName]).SequenceEqual(["Ahornweg", "Birkenallee", "Eichenstraße"]) && westExcelRows.Skip(1).Select(row => row[StreetName]).SequenceEqual(["Ahornweg", "Birkenallee", "Eichenstraße"])
            && westPdf.Count == 9 && new[] { "Kastanienweg", "Lindenstraße" }.All(other => !westPdf.Any(line => line.Contains(other)) && westRows.All(row => row[StreetName] != other) && westExcelRows.All(row => row[StreetName] != other)),
            Shown(westPdf));

        // Die bisherigen Adressen behalten ihre Möglichkeiten: ausdrücklicher Dateiname, Sortierung, Zeilenlimit, alle Straßen ohne Angabe.
        await using var scope = services.CreateAsyncScope();
        ExportController Controller(string query) => new(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService(), scope.ServiceProvider.GetRequiredService<AccessService>())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { Request = { QueryString = new QueryString(query) } } }
        };
        var legacy = (FileStreamResult)await Controller("?$orderBy=Name%20desc&$top=1").ExportDistributionToursToCSV(fileName: "touren-probe");
        var (_, legacyRows) = await CollectionExamples.ReadCsv(legacy);
        var allStreets = (FileStreamResult)await Controller(string.Empty).ExportStreetsToCSV();
        var (_, allStreetRows) = await CollectionExamples.ReadCsv(allStreets);
        var plain = (FileStreamResult)await Controller(string.Empty).ExportDistributionToursToExcel();
        checks.That("P4-K3", "Die bisherigen Adressen behalten ihre Möglichkeiten: ausdrücklicher Dateiname, Sortierung und Zeilenlimit für Zetteltouren; der allgemeine Straßenexport liefert ohne Angabe weiter alle Straßen",
            legacy.FileDownloadName == "touren-probe.csv" && legacyRows.Count == 2 && legacyRows[1][1] == Stock.WestName
            && allStreets.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Strassen.csv" && allStreetRows.Count == 6 && allStreetRows[0].Length == 16 && plain.FileDownloadName == $"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.xlsx",
            $"{legacy.FileDownloadName} {legacyRows.Count} | {allStreets.FileDownloadName} {allStreetRows.Count} | {plain.FileDownloadName}");

        checks.That("P4-K3", "Dateinamen nach dem Entwurf: „zetteltouren“ und „zetteltour-“ mit dem Tournamen, Umlaute als ae, oe, ue und ß als ss",
            DistributionTourFiles.ListName == "zetteltouren" && DistributionTourFiles.DetailName("Zettel Süd") == "zetteltour-zettel-sued" && DistributionTourFiles.DetailName("Straße Ödland / Übersee") == "zetteltour-strasse-oedland-uebersee"
            && DistributionTourFiles.DetailName(" ") == "zetteltour" && CollectionTourFiles.DetailName("Tour Süd") == "sammeltour-tour-sued",
            DistributionTourFiles.DetailName("Straße Ödland / Übersee"));
        checks.That("P4-K3", "Exportregeln: Keine Renderfehler", list.Errors.Count == 0 && sued.Errors.Count == 0 && west.Errors.Count == 0, list.ErrorText + sued.ErrorText + west.ErrorText);
    }

    /// <summary>
    /// Die Adressen des Exportdialogs über die Anfragepipeline von ASP.NET Core: Routen mit Dateiname, Abfrageteil
    /// und Anhang. Alle Adressen verlangen die Anmeldung.
    /// </summary>
    private static async Task DownloadsOverHttp(IServiceProvider services, Checks checks)
    {
        await using var list = await List(services);
        await using var detail = await Detail(services);
        var links = new List<(string Name, string Href)>();
        foreach (var format in new[] { "CSV", "Excel" })
        {
            var export = await Export(services, list, format, openDialog: links.Count == 0);
            links.Add((export.Name, export.Href));
        }
        foreach (var format in new[] { "PDF", "CSV", "Excel" })
        {
            var export = await Export(services, detail, format, openDialog: links.Count == 2);
            links.Add((export.Name, export.Href));
        }
        links.Add(($"Aktion-Christbaum-{ExportNames.Year(null)}_Zetteltouren.pdf", CombinedPdfAddress));
        links.Add(("beispiel.pdf", CombinedPdfAddress + "(fileName='beispiel')?$select=City,Name"));

        var connection = await Store.Query(services, db => Task.FromResult(db.Database.GetConnectionString()));
        var builder = WebApplication.CreateBuilder();
        var server = new PilotHttpServer();
        builder.Services.AddSingleton<IServer>(server);
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(ExportController).Assembly);
        // Wie in Program.cs: Die Dateiadressen antworten ohne Anmeldung mit 401 statt mit einer Weiterleitung.
        builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme, ProtectedAddresses.UseStatusCodes);
        builder.Services.AddAuthorization();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
        builder.Services.AddDbContext<IdentityDbContext>(options => options.UseSqlite(connection));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<AccessService>();
        builder.Services.AddScoped<ApplicationDbService>();
        builder.Services.AddScoped<ExportService>();
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<ProtectedAddresses>();
        app.MapControllers();
        await app.StartAsync();

        var options = app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "Pilot")], IdentityConstants.ApplicationScheme);
        var cookie = options.TicketDataFormat.Protect(new AuthenticationTicket(new ClaimsPrincipal(identity), IdentityConstants.ApplicationScheme));
        foreach (var (name, href) in links)
        {
            var anonymous = await server.Get(href);
            checks.That("P4-K3", $"Ohne Anmeldung bleibt die Datei {name} geschützt",
                anonymous.StatusCode == StatusCodes.Status401Unauthorized && anonymous.Size == 0 && anonymous.Disposition.Length == 0,
                anonymous.StatusCode.ToString());
            var signedIn = await server.Get(href, $"{options.Cookie.Name}={cookie}");
            checks.That("P4-K3", $"HTTP-Download als angemeldete Orga liefert die Datei „{name}“ als Anhang: {href.Split('?')[0]}",
                signedIn.StatusCode == StatusCodes.Status200OK && signedIn.Size > 0 && signedIn.Disposition.StartsWith("attachment;", StringComparison.Ordinal)
                && signedIn.Disposition.Contains($"filename={name}", StringComparison.Ordinal), $"{signedIn.StatusCode} {signedIn.Disposition}");
        }
        await Store.Query(services, db => db.Streets.ExecuteUpdateAsync(update => update.SetProperty(street => street.DistributionTourId, (string?)null)));
        var emptyPdf = await server.Get(CombinedPdfAddress, $"{options.Cookie.Name}={cookie}");
        checks.That("P4-K3", "Der direkte Sammeldruck antwortet ohne druckbare Tour mit 204 ohne Datei",
            emptyPdf.StatusCode == StatusCodes.Status204NoContent && emptyPdf.Size == 0 && emptyPdf.Disposition.Length == 0,
            $"{emptyPdf.StatusCode} {emptyPdf.Disposition}");
        await app.StopAsync();

        // P4 behält die Adressen bei. Seit #36 gilt die Anmeldung für den gesamten Controller.
        string[] Templates(string name, params Type[] parameters) => typeof(ExportController).GetMethod(name, parameters)!.GetCustomAttributes<HttpGetAttribute>().Select(route => route.Template!).ToArray();
        (string Name, Type[] Parameters, string[] Routes)[] actions =
        [
            (nameof(ExportController.ExportDistributionToursToCSV), [typeof(string)], ["/export/distributiontours/csv", "/export/distributiontours/csv(fileName='{fileName}')"]),
            (nameof(ExportController.ExportDistributionToursToExcel), [typeof(string)], ["/export/distributiontours/excel", "/export/distributiontours/excel(fileName='{fileName}')"]),
            (nameof(ExportController.ExportDistributionToursToPDF), [typeof(string), typeof(string)], ["export/distributiontours/{distributionTourId}/streets/pdf", "export/distributiontours/{distributionTourId}/streets/pdf(fileName='{fileName}')"]),
            (nameof(ExportController.ExportStreetsToCSV), [typeof(string)], ["/export/streets/csv", "/export/streets/csv(fileName='{fileName}')"]),
            (nameof(ExportController.ExportStreetsToExcel), [typeof(string)], ["/export/streets/excel", "/export/streets/excel(fileName='{fileName}')"])
        ];
        var changed = actions.Where(action => !Templates(action.Name, action.Parameters).SequenceEqual(action.Routes)).Select(action => action.Name).ToList();
        checks.That("P4-K4", "G2: Die fünf Downloadadressen bleiben erhalten und der gesamte Exportcontroller verlangt die Anmeldung",
            changed.Count == 0 && typeof(ExportController).IsDefined(typeof(AuthorizeAttribute)), Shown(changed));
        checks.That("P4-K4", "Downloads über HTTP: Keine Renderfehler", list.Errors.Count == 0 && detail.Errors.Count == 0, list.ErrorText + detail.ErrorText);
    }

    private static async Task SharedRules(IServiceProvider services, Checks checks)
    {
        await AddTour(services, SuedId, SuedName, string.Empty);
        await using var list = await List(services);
        await using var add = await Add(services);
        await using var addInvalid = await Add(services);
        await addInvalid.Save(Pilot.Trigger.SaveButton);
        await using var edit = await Edit(services, Stock.WestId);
        await using var detail = await Detail(services);
        await using var emptyDetail = await Detail(services, SuedId);
        await using var unknownDetail = await Detail(services, "gibt-es-nicht");
        await using var unknownEdit = await Edit(services, "gibt-es-nicht");
        var configuration = services.GetRequiredService<IConfiguration>();

        var forms = new (string Name, UiSession Session, Node Page)[]
        {
            ("Neue Zetteltour", add, add.PageNode<AddDistributionTour>()), ("Neue Zetteltour mit Fehler", addInvalid, addInvalid.PageNode<AddDistributionTour>()),
            ("Bearbeiten", edit, edit.PageNode<EditDistributionTour>())
        };
        (string Name, UiSession Session, Node Page)[] views =
        [
            .. forms, ("Tourliste", list, list.PageNode<DistributionTours>()), ("Tourdetail", detail, detail.PageNode<StreetsForDistributionTour>()),
            ("leeres Tourdetail", emptyDetail, emptyDetail.PageNode<StreetsForDistributionTour>()), ("Tour nicht gefunden", unknownDetail, unknownDetail.PageNode<StreetsForDistributionTour>()),
            ("Bearbeiten ohne Tour", unknownEdit, unknownEdit.PageNode<EditDistributionTour>())
        ];

        // Exportdialoge beider Ansichten gehören zu den geprüften Flächen.
        await detail.ClickWithoutWaiting(detail.NativeButton("Exportieren"));
        await detail.WaitFor(detail.DialogOpen<DistributionTourExportDialog>, "Exportdialog des Tourdetails");
        var dialog = detail.DialogNode<DistributionTourExportDialog>();
        var dialogOptions = detail.LastDialogOptions;

        // G1: Schaltflächen und Links in Knopfform mit einer Klasse des Rahmens und mindestens 44 Pixeln.
        var used = new HashSet<string>();
        var unstyled = new List<string>();
        foreach (var (name, scope) in views.Select(view => (view.Name, view.Page)).Append(("Exportdialog", dialog)))
        {
            foreach (var control in scope.All(node => node.Name is "button" or "a"))
            {
                var classes = (control.Attr("class") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray();
                if (classes.Contains("ctm-btn") || classes.Contains("ctm-link-btn")) used.Add(string.Join(" ", classes));
                else unstyled.Add($"{name}: <{control.Name} class=\"{control.Attr("class")}\">{control.Text().Trim()}");
            }
        }
        var small = Rules.ButtonClassesBelow44(used);
        var css = File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "wwwroot", "css", "site.css"));
        checks.That("P4-K4", "Die Warnfarbe des privilegierten Rechts überschreibt keine normalen Tourenzähler",
            !Regex.IsMatch(css, @"(?m)^\.ctm-badge\s*\{[^}]*--ctm-warn-") && css.Contains(".ctm-badge.warn"), "Globale Warnfarbe");
        checks.That("P4-K4", "G1: Jede Schaltfläche und jeder Link in Knopfform der Zettelverteilung nutzt ctm-btn oder ctm-link-btn, auch im Exportdialog",
            unstyled.Count == 0 && new[] { "ctm-btn", "ctm-btn primary", "ctm-btn ghost", "ctm-btn danger", "ctm-link-btn" }.All(used.Contains), $"{Shown(unstyled)} verwendet={Shown(used)}");
        checks.That("P4-K4", $"G1: Keine der {used.Count} verwendeten Klassenkombinationen liegt unter 44 Pixeln; Felder, die Formatwahl und die Schaltflächen der Rückfrage sind ebenfalls mindestens 44 Pixel hoch",
            small.Count == 0 && Regex.IsMatch(Rules.StyleBody(".ctm-field input, .ctm-field select, .ctm-field textarea"), @"min-height:\s*44px")
            && Regex.IsMatch(css, @"\.ctm-app \.rz-dialog-confirm-buttons button\s*\{[^}]*min-height:\s*44px"), Shown(small));

        // G1: Tabelle des Tourdetails mit Beschriftungen für die Kartenansicht, Summenzeile mit Beschriftung je Zelle.
        var table = detail.PageNode<StreetsForDistributionTour>().All(node => node.Name == "table").Single();
        var cells = table.All(node => node.Name == "tbody").Single().All(node => node.Name == "tr").Select(row => row.Children.Where(child => child.Name == "td").ToList()).ToList();
        var footer = FooterCells(detail.PageNode<StreetsForDistributionTour>());
        checks.That("P4-K4", "G1: Die Tabelle des Tourdetails nutzt ctm-table mit unsichtbarer Beschriftung, Spaltenköpfen, title-cell, data-label „Ortsteil“, „Nummern“ und „Zettel“ und der Aktionszelle mit „Bearbeiten“ in jeder Zeile",
            table.HasClass("ctm-table") && table.All(node => node.Name == "caption").Single() is var caption && caption.HasClass("ctm-sr-only") && Plain(caption) == "Straßen der Tour"
            && table.All(node => node.Name == "th").Select(header => $"{Plain(header)}/{header.Attr("scope")}").SequenceEqual(["Straße/col", "Ortsteil/col", "Hausnummern/col", "Zettel/col", "Aktion/col"])
            && cells.Count == 3 && cells.All(row => row[0].HasClass("title-cell") && row[1].Attr("data-label") == "Ortsteil" && row[2].Attr("data-label") == "Nummern"
                && row[3].Attr("data-label") == "Zettel" && row[3].HasClass("num") && row.Count == 5 && row[4].HasClass("action-cell")), Shown(cells.SelectMany(row => row.Select(cell => $"{cell.Attr("class")}/{cell.Attr("data-label")}"))));
        checks.That("P4-K4", "G1: Die Summenzeile trägt eine Beschriftung je Zelle („Summe“, „Zettel“); am Smartphone wird sie zur letzten Karte ohne doppelte Beschriftung",
            footer.Select(cell => $"{cell.Attr("data-label")}={Plain(cell)}").SequenceEqual(["Summe=Summe", "Zettel=100"]) && footer[0].HasClass("title-cell") && footer[0].Attr("colspan") == "3" && footer[1].HasClass("num")
            && Rules.StyleBody(".ctm-table tfoot td").Contains("font-weight: 700") && Rules.StyleBody(".ctm-table tfoot", phone: true) == "display: block; width: 100%;"
            && Rules.StyleBody(".ctm-table td.title-cell::before", phone: true) == "content: none;" && Rules.StyleBody(".ctm-table td[data-label]::before", phone: true).Contains("content: attr(data-label)")
            && Rules.StyleBody(".ctm-table thead", phone: true) == "display: none;", $"{Shown(footer.Select(cell => $"{cell.Attr("data-label")}={Plain(cell)}"))} {Rules.StyleBody(".ctm-table tfoot", phone: true)}");
        checks.That("P4-K4", "G1: Keine Ansicht braucht einen Doppelklick oder ein Datengitter; die Aktionen sind sichtbare Links und Schaltflächen",
            views.All(view => !view.Page.All(node => node.Events.ContainsKey("ondblclick")).Any() && !view.Page.All(node => node.Component is RadzenDataGrid<Street> or RadzenDataGrid<DistributionTour> or RadzenSplitButton).Any()),
            Shown(views.Where(view => view.Page.All(node => node.Events.ContainsKey("ondblclick")).Any()).Select(view => view.Name)));

        // G1: Formulare mit Speicherleiste und verknüpften Beschriftungen.
        var bars = forms.Select(form => (form.Name, Bars: form.Page.All(node => node.HasClass("ctm-form-actions") && node.HasClass("sticky")).ToList())).ToList();
        checks.That("P4-K4", "G1: Die Aktionsleiste jedes Formulars trägt ctm-form-actions sticky mit „Speichern“ und „Abbrechen“; „Löschen“ steht nur beim Bearbeiten",
            bars.All(form => form.Bars.Count == 1 && form.Bars[0].All(node => node.Name == "button" && node.Attr("type") == "submit" && Plain(node) == "Speichern").Count() == 1
                && form.Bars[0].All(node => node.Name == "a" && Plain(node) == "Abbrechen").Count() == 1)
            && bars.Select(form => form.Bars[0].All(node => node.Name == "button" && Plain(node) == "Löschen").Count()).SequenceEqual([0, 0, 1])
            && Rules.StyleBody(".ctm-form-actions.sticky", phone: true).Contains("position: sticky") && forms.All(form => form.Page.All(node => node.HasClass("ctm-form-layout") && node.HasClass("single")).Count() == 1),
            Shown(bars.Select(form => $"{form.Name}: {form.Bars.Count}")));
        var unlabelled = forms.SelectMany(form => Markup.FieldsWithoutLabel(form.Page).Select(field => $"{form.Name}: {field}")).Concat(Markup.FieldsWithoutLabel(dialog).Select(field => $"Exportdialog: {field}")).ToList();
        checks.That("P4-K4", "G1: Jedes Feld hat eine verknüpfte Beschriftung: „Name der Tour“ als Pflichtfeld, „Mitarbeiter“ mit Hinweis, im Exportdialog „Format“",
            unlabelled.Count == 0 && forms.All(form => form.Page.All(node => node.Name is "input" or "select" or "textarea").Select(field => form.Session.LabelOf(field.Attr("id")!)).SequenceEqual(["Name der Tour", "Mitarbeiter"])
                && form.Session.Field("Name").Attr("aria-required") == "true" && form.Session.Field("Staff").Attr("aria-describedby") == "f-Staff-hint")
            && detail.LabelOf("tour-export-format") == "Format", Shown(unlabelled));

        // Eine Straße darf ohne Zetteltour bleiben (P4-E5: „einer anderen Tour oder keiner Tour“). Hinweis und Anleitung sagen das.
        const string streetHint = "Straßen ordnen Sie bei den Straßen zu. Dort heben Sie die Zuordnung auch wieder auf. Jede Straße gehört zu höchstens einer Zetteltour.";
        var streetHints = forms.Select(form => (form.Name, Texts: form.Page.All(node => node.Name == "p" && node.HasClass("ctm-hint") && node.Attr("id") is null).Select(Plain).ToList())).ToList();
        var guide = File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "docs", "product", "ctm-pilot.md"));
        var guideSection = Regex.Match(guide, @"^## Zettelverteilung planen und drucken\s*$(.*?)(?=^## |\z)", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        checks.That("P4-K4", "Der Hinweis unter den Feldern jedes Tourformulars und die Anleitung nennen das Aufheben der Zuordnung; keiner sagt, jede Straße sei genau einer Tour zugeordnet",
            streetHints.All(form => form.Texts.SequenceEqual([streetHint])) && guideSection.Contains("darf auch ohne Zetteltour bleiben") && guideSection.Contains("hebt die Zuordnung auf")
            && !guideSection.Contains("genau einer Tour"),
            $"{Shown(streetHints.Select(form => $"{form.Name}: {string.Join(" | ", form.Texts)}"))}; Anleitung nennt „genau einer Tour“: {guideSection.Contains("genau einer Tour")}");
        var tabIndexes = views.SelectMany(view => Markup.PositiveTabIndexes(view.Session.Tree())).ToList();
        checks.That("P4-K4", "G1: Kein positives tabindex im Rahmen, auf den Seiten der Zettelverteilung und im Exportdialog; der blaue Fokusrahmen gilt im ganzen Rahmen",
            tabIndexes.Count == 0 && Regex.IsMatch(Rules.StyleBody(".ctm-app :focus-visible"), @"outline:\s*3px solid var\(--ctm-focus\)"), Shown(tabIndexes));

        // G1: Der Exportdialog schließt mit Esc und gibt den Fokus an „Exportieren“ zurück.
        var escaped = await detail.EscapeRadzenDialog();
        await detail.WaitFor(() => detail.Js.LastFocus == "tour-export" && !detail.DialogOpen<DistributionTourExportDialog>(), "Fokus zurück auf Exportieren");
        await list.ClickWithoutWaiting(list.NativeButton("Exportieren"));
        await list.WaitFor(list.DialogOpen<DistributionTourExportDialog>, "Exportdialog der Tourliste");
        await list.ClickWithoutWaiting(list.NativeButton("Schließen"));
        await list.WaitFor(() => list.Js.LastFocus == "tour-export" && !list.DialogOpen<DistributionTourExportDialog>(), "Fokus zurück auf Exportieren der Liste");
        checks.That("P4-K4", "G1: Der Exportdialog schließt mit Esc und mit „Schließen“, hat keine Schließen-Ecke, und der Fokus geht zurück auf „Exportieren“",
            escaped && dialogOptions is { CloseDialogOnEsc: true, ShowClose: false } && detail.Js.LastFocus == "tour-export" && list.Js.LastFocus == "tour-export"
            && detail.Tree().ById("tour-export") is not null && list.Tree().ById("tour-export") is not null, $"Esc={escaped}, Fokus={detail.Js.LastFocus}/{list.Js.LastFocus}");

        // Rahmen: Statusausgabe, aktiver Menüeintrag, Rückweg, auch am Smartphone über „Mehr“.
        string? Back(UiSession session) => session.Tree().All(node => node.Name == "a" && node.HasClass("ctm-back")).Select(link => $"{Plain(link)} -> {session.PathOf(link)}").SingleOrDefault();
        string? Current(UiSession session, string menu) => session.Tree().All(node => node.Name == "nav" && node.Attr("aria-label") == menu).Single()
            .All(node => node.Name == "a" && node.Attr("aria-current") == "page").Select(Plain).SingleOrDefault();
        checks.That("P4-K4", "G1: Jede Ansicht steht im gemeinsamen Rahmen mit Statusausgabe; aktiv sind „Zettelverteilung“ links und „Touren“ unten",
            views.All(view => view.Session.Tree().Component is MainLayout && view.Session.Tree().ById("status")?.Attr("role") == "status"
                && Current(view.Session, "Hauptmenü") == "Zettelverteilung" && Current(view.Session, "Hauptmenü unten") == "Touren"),
            Shown(views.Select(view => $"{view.Name}: {Current(view.Session, "Hauptmenü")}/{Current(view.Session, "Hauptmenü unten")}")));
        checks.That("P4-K4", "G1: Die Unterseiten zeigen im Rahmen den Rückweg „Alle Zetteltouren“ zur Liste, die Liste selbst keinen",
            views.Where(view => view.Session != list).All(view => Back(view.Session) == "Alle Zetteltouren -> /distribution-tours") && Back(list) is null,
            Shown(views.Select(view => $"{view.Name}: {Back(view.Session) ?? "keiner"}")));
        await using var more = await UiSession.Start<More>(services, "more", signedIn: true);
        checks.That("P4-K4", "G1: Am Smartphone führt „Mehr“ weiter zur Zettelverteilung",
            more.PageNode<More>().All(node => node.Name == "a" && Plain(node) == "Zettelverteilung").Select(link => more.PathOf(link)).SequenceEqual(["/distribution-tours"]), "Eintrag fehlt");

        // G2: Adressen, Anmeldepflicht und Datenmodell bleiben.
        string[] Routes(Type page) => page.GetCustomAttributes<RouteAttribute>().Select(route => route.Template).Order(StringComparer.Ordinal).ToArray();
        checks.That("P4-K4", "G2: Die bisherigen Adressen bleiben und verlangen die Anmeldung; Bearbeiten nimmt die ID zusätzlich aus der Adresse",
            Routes(typeof(DistributionTours)).SequenceEqual(["/distribution-tours"]) && Routes(typeof(AddDistributionTour)).SequenceEqual(["/distribution-tour/add"])
            && Routes(typeof(EditDistributionTour)).SequenceEqual(["/distribution-tour/edit", "/distribution-tour/edit/{Id}"])
            && Routes(typeof(StreetsForDistributionTour)).SequenceEqual(["/distribution-tours/{distributionTourId}/streets"])
            && new[] { typeof(DistributionTours), typeof(AddDistributionTour), typeof(EditDistributionTour), typeof(StreetsForDistributionTour) }.All(page => page.IsDefined(typeof(AuthorizeAttribute))),
            Shown(Routes(typeof(EditDistributionTour))));
        var migrations = await Store.Query(services, db => Task.FromResult(db.Database.GetMigrations().ToList()));
        var columns = (string.Join(",", ExportService.GetProperties(typeof(DistributionTour)).Select(column => column.Key)), string.Join(",", ExportService.GetProperties(typeof(Street)).Select(column => column.Key)));
        checks.That("P4-K4", "G2: Einsatz und Deckblätter haben eigene Migrationen, die Zettel-Exporte behalten 7 und 16 Spalten",
            migrations.SequenceEqual(["20240104124449_Initial", "20240104225724_AddHousnumberPostfix", "20240106204445_AddTeamLeader", "20240107220741_AddFormCount", "20261225134520_CollectionProgress", "20261225141612_TourAccess", "20261225143037_TourPin", "20261225152420_TourCovers", "20261225154259_PayPalImports", "20261225161139_PayPalDonations", "20261225170101_SeasonReports", "20261225221942_PayPalDismissal"])
            && columns == (ListHeader, StreetHeader), $"{Shown(migrations)} {columns.Item1}");

        // Die englischen Resttexte und alten Namen der bisherigen Seiten kommen nicht mehr vor.
        string[] leftovers = ["Add", "Export", "is required", "Cannot save", "Item no longer available", "Another user", "Reload", "Close", "Abbruch", "Error", "Verteiltour", "Sammlungstour", "Zetteltour Anzahl", "Id"];
        bool Has(Node scope, string word) => Regex.IsMatch(scope.Text() + " " + string.Join(" ", scope.All(node => node.Attr("aria-label") is not null).Select(node => node.Attr("aria-label"))) + " ",
            $@"(?<![\p{{L}}]){Regex.Escape(word)}(?![\p{{L}}])");
        // Im Exportdialog ist „Id“ ein Spaltenkopf der Datei und bleibt.
        var found = views.SelectMany(view => leftovers.Where(word => Has(view.Page, word)).Select(word => $"{view.Name}: {word}"))
            .Concat(leftovers.Where(word => word != "Id" && Has(dialog, word)).Select(word => $"Exportdialog: {word}")).ToList();
        checks.That("P4-K4", "Die englischen Resttexte und alten Bezeichnungen der bisherigen Seiten kommen auf keiner Ansicht mehr vor", found.Count == 0, Shown(found));

        // G5: echte Komponenten im echten Rahmen, frische SQLite-Datenbank mit dem freigegebenen Testbestand, Test-Postfach statt Mailserver.
        var stock = await Store.Query(services, async db => $"{await db.DistributionTours.CountAsync()} Zetteltouren, {await db.Streets.CountAsync()} Straßen, {await db.Registrations.CountAsync()} Abholungen, {await db.Registrations.SumAsync(pickup => (long)pickup.TreeCount)} Bäume");
        checks.That("P4-K4", "G5: Die Prüfungen rendern die echten Seiten im Rahmen gegen eine frische SQLite-Datenbank mit dem freigegebenen Testbestand; die Mail-Einstellungen zeigen auf das Test-Postfach",
            list.PageShown<DistributionTours>() && add.PageShown<AddDistributionTour>() && edit.PageShown<EditDistributionTour>() && detail.PageShown<StreetsForDistributionTour>()
            && await Store.Query(services, db => Task.FromResult(db.Database.ProviderName)) == "Microsoft.EntityFrameworkCore.Sqlite" && stock == "3 Zetteltouren, 5 Straßen, 4 Abholungen, 6 Bäume"
            && IPAddress.TryParse(configuration.GetValue<string>("Smtp:Host"), out var host) && IPAddress.IsLoopback(host) && configuration.GetValue<int>("Smtp:Port") == Store.Mailbox?.Port,
            $"{stock}, Smtp={configuration.GetValue<string>("Smtp:Host")}:{configuration.GetValue<int>("Smtp:Port")}");
        var errors = views.Where(view => view.Session.Errors.Count > 0).Select(view => $"{view.Name}: {view.Session.ErrorText}").ToList();
        checks.That("P4-K4", "Gemeinsame Regeln: Keine Renderfehler auf den acht Ansichten", errors.Count == 0 && views.Length == 8, Shown(errors));
    }
}

sealed class PilotHttpServer : IServer
{
    private Func<IFeatureCollection, Task> process = null!;

    public IFeatureCollection Features { get; } = new FeatureCollection();

    public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull
    {
        process = async features =>
        {
            var context = application.CreateContext(features);
            Exception? error = null;
            try { await application.ProcessRequestAsync(context); }
            catch (Exception ex) { error = ex; throw; }
            finally { application.DisposeContext(context, error); }
        };
        return Task.CompletedTask;
    }

    public async Task<(int StatusCode, string Disposition, long Size)> Get(string path, string? cookie = null)
    {
        using var body = new MemoryStream();
        // Eine Adresse mit Abfrageteil kommt wie vom Browser: Pfad entschlüsselt, der Abfrageteil so, wie er im Link steht.
        var address = path.Split('?', 2);
        var request = new HttpRequestFeature { Method = "GET", Scheme = "https", Path = Uri.UnescapeDataString(address[0]), QueryString = address.Length == 2 ? "?" + address[1] : string.Empty };
        request.Headers.Host = "ctm.test";
        if (cookie is not null) request.Headers.Cookie = cookie;
        var response = new HttpResponseFeature();
        var features = new FeatureCollection();
        features.Set<IHttpRequestFeature>(request);
        features.Set<IHttpResponseFeature>(response);
        features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(body));
        await process(features);
        return (response.StatusCode, response.Headers.ContentDisposition.ToString(), body.Length);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public void Dispose() { }
}

/// <summary>Liest die sichtbaren Textoperatoren der QuestPDF-Testausgaben des Piloten.</summary>
static class PdfText
{
    public static string Read(Stream file)
    {
        using var buffer = new MemoryStream();
        file.CopyTo(buffer);
        var pdf = Encoding.Latin1.GetString(buffer.ToArray());
        if (!pdf.StartsWith("%PDF-", StringComparison.Ordinal)) throw new InvalidDataException("PDF-Kopf fehlt.");

        var objects = Regex.Matches(pdf, @"(?m)^(\d+) 0 obj\r?\n(.*?)\r?\nendobj", RegexOptions.Singleline)
            .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);
        var fonts = new Dictionary<string, Dictionary<string, string>>();
        foreach (Match reference in Regex.Matches(pdf, @"/(F\d+)\s+(\d+) 0 R"))
        {
            var font = reference.Groups[1].Value;
            if (fonts.ContainsKey(font)) continue;
            var mapId = Regex.Match(objects[reference.Groups[2].Value], @"/ToUnicode\s+(\d+) 0 R");
            if (mapId.Success) fonts.Add(font, ReadMap(DecodeStream(objects[mapId.Groups[1].Value])));
        }

        var text = new StringBuilder();
        foreach (Match content in Regex.Matches(pdf, @"/Contents\s+(\d+) 0 R"))
        {
            var stream = DecodeStream(objects[content.Groups[1].Value]);
            Dictionary<string, string>? map = null;
            foreach (Match op in Regex.Matches(stream, @"/(F\d+)\s+[\d.]+\s+Tf|(?:<([0-9A-Fa-f]+)>\s*Tj|\[([^\]]*)\]\s*TJ)|(\bET\b)"))
            {
                if (op.Groups[1].Success)
                {
                    map = fonts.GetValueOrDefault(op.Groups[1].Value);
                }
                else if (op.Groups[4].Success)
                {
                    text.Append(' ');
                }
                else if (map is not null)
                {
                    var glyphs = op.Groups[2].Success ? new[] { op.Groups[2].Value }
                        : Regex.Matches(op.Groups[3].Value, @"<([0-9A-Fa-f]+)>").Select(match => match.Groups[1].Value);
                    foreach (var glyph in glyphs)
                    {
                        foreach (var code in Regex.Matches(glyph.ToUpperInvariant(), ".{4}").Select(match => match.Value))
                            text.Append(map.GetValueOrDefault(code, "\uFFFD"));
                    }
                }
            }
        }
        return Regex.Replace(text.ToString(), @"\s+", " ").Trim();
    }

    /// <summary>Ein zusammenhängendes Textstück des Ausdrucks mit seinem Anfang auf der Seite, in Punkt von links und von oben.</summary>
    public sealed record Run(string Text, double X, double Top);

    /// <summary>
    /// Die Zeilen des Ausdrucks von oben nach unten, je Zeile die Textstücke von links nach rechts. Textstücke gehören zur
    /// selben Zeile, wenn ihre Grundlinien höchstens <paramref name="tolerance"/> Punkt auseinanderliegen.
    /// </summary>
    public static List<List<Run>> Lines(Stream file, double tolerance = 4)
    {
        var lines = new List<List<Run>>();
        foreach (var run in Pages(file).SelectMany(page => page).OrderBy(run => run.Top).ThenBy(run => run.X))
        {
            if (lines.Count > 0 && Math.Abs(lines[^1][0].Top - run.Top) <= tolerance) lines[^1].Add(run);
            else lines.Add([run]);
        }
        return lines.Select(line => line.OrderBy(run => run.X).ToList()).ToList();
    }

    public static string LineText(IEnumerable<Run> line) => string.Join(" ", line.Select(run => run.Text));

    /// <summary>
    /// Liest die Textstücke samt Position: verfolgt die Transformationsmatrix (q, Q, cm) und die Textmatrix (Tm) des
    /// Inhaltsstroms. Ein Textstück reicht von BT bis ET; seine Position ist der Anfang der Grundlinie.
    /// </summary>
    public static List<Run> Runs(Stream file) => Pages(file).SelectMany(page => page).ToList();

    public static List<List<Run>> Pages(Stream file)
    {
        using var buffer = new MemoryStream();
        file.CopyTo(buffer);
        var pdf = Encoding.Latin1.GetString(buffer.ToArray());
        if (!pdf.StartsWith("%PDF-", StringComparison.Ordinal)) throw new InvalidDataException("PDF-Kopf fehlt.");

        var objects = Regex.Matches(pdf, @"(?m)^(\d+) 0 obj\r?\n(.*?)\r?\nendobj", RegexOptions.Singleline)
            .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);
        var fonts = new Dictionary<string, Dictionary<string, string>>();
        foreach (Match reference in Regex.Matches(pdf, @"/(F\d+)\s+(\d+) 0 R"))
        {
            var font = reference.Groups[1].Value;
            if (fonts.ContainsKey(font)) continue;
            var mapId = Regex.Match(objects[reference.Groups[2].Value], @"/ToUnicode\s+(\d+) 0 R");
            if (mapId.Success) fonts.Add(font, ReadMap(DecodeStream(objects[mapId.Groups[1].Value])));
        }
        var height = Regex.Match(pdf, @"/MediaBox\s*\[\s*[\d.]+\s+[\d.]+\s+[\d.]+\s+([\d.]+)\s*\]") is { Success: true } box
            ? double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture) : throw new InvalidDataException("Seitengröße fehlt.");

        const string Number = @"(-?(?:\d+\.?\d*|\.\d+))";
        var matrix = string.Join(@"\s+", Enumerable.Repeat(Number, 6));
        var operators = new Regex($@"(?<save>(?<![\w/<])q(?![\w>]))|(?<restore>(?<![\w/<])Q(?![\w>]))|{matrix}\s+(?<kind>cm|Tm)(?![\w>])|/(?<font>F\d+)\s+[\d.]+\s+Tf|<(?<glyph>[0-9A-Fa-f]+)>\s*Tj|\[(?<glyphs>[^\]]*)\]\s*TJ|(?<begin>(?<![\w/<])BT(?![\w>]))|(?<end>(?<![\w/<])ET(?![\w>]))");
        var pages = new List<List<Run>>();
        foreach (Match content in Regex.Matches(pdf, @"/Contents\s+(\d+) 0 R"))
        {
            var runs = new List<Run>();
            pages.Add(runs);
            // Matrizen als (a, b, c, d, e, f); ein Punkt (x, y) liegt bei (a·x + c·y + e, b·x + d·y + f).
            double[] page = [1, 0, 0, 1, 0, 0];
            var saved = new Stack<double[]>();
            double[]? start = null;
            Dictionary<string, string>? map = null;
            StringBuilder? text = null;
            foreach (Match op in operators.Matches(DecodeStream(objects[content.Groups[1].Value])))
            {
                if (op.Groups["save"].Success) saved.Push(page);
                else if (op.Groups["restore"].Success) page = saved.Count > 0 ? saved.Pop() : page;
                else if (op.Groups["kind"].Success)
                {
                    var m = Enumerable.Range(1, 6).Select(index => double.Parse(op.Groups[index].Value, CultureInfo.InvariantCulture)).ToArray();
                    if (op.Groups["kind"].Value == "cm")
                        page = [m[0] * page[0] + m[1] * page[2], m[0] * page[1] + m[1] * page[3], m[2] * page[0] + m[3] * page[2], m[2] * page[1] + m[3] * page[3],
                            m[4] * page[0] + m[5] * page[2] + page[4], m[4] * page[1] + m[5] * page[3] + page[5]];
                    else if (text is not null && start is null)
                        start = [page[0] * m[4] + page[2] * m[5] + page[4], page[1] * m[4] + page[3] * m[5] + page[5]];
                }
                else if (op.Groups["font"].Success) map = fonts.GetValueOrDefault(op.Groups["font"].Value);
                else if (op.Groups["begin"].Success) (text, start) = (new StringBuilder(), null);
                else if (op.Groups["end"].Success)
                {
                    if (text is not null && text.ToString().Trim() is { Length: > 0 } shown)
                        runs.Add(new Run(shown, start?[0] ?? page[4], height - (start?[1] ?? page[5])));
                    text = null;
                }
                else if (map is not null && text is not null)
                {
                    var glyphs = op.Groups["glyph"].Success ? new[] { op.Groups["glyph"].Value }
                        : Regex.Matches(op.Groups["glyphs"].Value, @"<([0-9A-Fa-f]+)>").Select(match => match.Groups[1].Value);
                    foreach (var glyph in glyphs)
                    {
                        foreach (var code in Regex.Matches(glyph.ToUpperInvariant(), ".{4}").Select(match => match.Value))
                            text.Append(map.GetValueOrDefault(code, "\uFFFD"));
                    }
                }
            }
        }
        return pages;
    }

    private static string DecodeStream(string obj)
    {
        var marker = Regex.Match(obj, @"\bstream\r?\n");
        if (!marker.Success) throw new InvalidDataException("PDF-Stream fehlt.");
        var length = Regex.Match(obj[..marker.Index], @"/Length\s+(\d+)");
        if (!length.Success) throw new InvalidDataException("PDF-Stream ohne Längenangabe.");

        var data = obj.Substring(marker.Index + marker.Length, int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture));
        if (!obj[..marker.Index].Contains("/FlateDecode")) return data;

        using var bytes = new MemoryStream(Encoding.Latin1.GetBytes(data));
        using var inflater = new ZLibStream(bytes, CompressionMode.Decompress);
        using var decoded = new StreamReader(inflater, Encoding.Latin1);
        return decoded.ReadToEnd();
    }

    private static Dictionary<string, string> ReadMap(string cmap)
    {
        var map = new Dictionary<string, string>();
        foreach (Match block in Regex.Matches(cmap, "beginbfchar(.*?)endbfchar", RegexOptions.Singleline))
        {
            foreach (Match entry in Regex.Matches(block.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
                map[entry.Groups[1].Value.ToUpperInvariant()] = Encoding.BigEndianUnicode.GetString(Convert.FromHexString(entry.Groups[2].Value));
        }
        foreach (Match block in Regex.Matches(cmap, "beginbfrange(.*?)endbfrange", RegexOptions.Singleline))
        {
            foreach (Match entry in Regex.Matches(block.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
            {
                var low = Convert.ToInt32(entry.Groups[1].Value, 16);
                var high = Convert.ToInt32(entry.Groups[2].Value, 16);
                var first = Convert.ToInt32(entry.Groups[3].Value, 16);
                for (var code = low; code <= high; code++)
                    map[code.ToString("X4", CultureInfo.InvariantCulture)] = char.ConvertFromUtf32(first + code - low);
            }
        }
        return map;
    }
}

/// <summary>Rendert die Touransicht für eine Tour in einem eigenen Scope (neuer Datenkontext).</summary>
static class TourView
{
    public record Row(string Id, string Address, string Count);

    public static async Task<List<Row>> Rows(IServiceProvider services, string collectionTourId)
    {
        await using var scope = services.CreateAsyncScope();
        await using var renderer = new PilotRenderer(scope.ServiceProvider);
        var id = await renderer.RenderRoot<RegistrationsForCollectionTour>(new() { ["collectionTourId"] = collectionTourId });
        var tree = await renderer.Tree(id);

        return tree.All(node => node.HasClass("ctm-tour-street"))
            .SelectMany(street => street.All(node => node.HasClass("ctm-tour-pickup")))
            .Select(card => new Row(card.Attr("data-pickup-id")!,
                card.All(node => node.HasClass("ctm-tour-address")).Single().Text().Trim(),
                card.All(node => node.HasClass("ctm-tour-trees")).Single().Text().Trim().Split(' ')[0]))
            .ToList();
    }
}

/// <summary>Eine Bediensitzung: der gemeinsame Rahmen (MainLayout mit Dialog-Host) und darin eine Seite.</summary>
sealed class UiSession : IAsyncDisposable
{
    private readonly AsyncServiceScope _scope;
    private readonly PilotRenderer _renderer;
    private int _rootId;
    private int _generation;

    public List<object?> ClosedResults { get; } = [];
    public List<string> OpenedDialogs { get; } = [];
    /// <summary>Optionen des zuletzt geöffneten Dialogs, zum Beispiel ob er mit Esc schließt.</summary>
    public DialogOptions? LastDialogOptions { get; private set; }
    public PilotNavigationManager Nav { get; }
    public PilotJsRuntime Js { get; }
    public IReadOnlyList<Exception> Errors => _renderer.Errors;
    public string ErrorText => string.Join(" | ", Errors.Select(e => e.Message));

    private UiSession(AsyncServiceScope scope)
    {
        _scope = scope;
        _renderer = new PilotRenderer(scope.ServiceProvider);
        Nav = scope.ServiceProvider.GetRequiredService<PilotNavigationManager>();
        Js = scope.ServiceProvider.GetRequiredService<PilotJsRuntime>();
        var dialogs = scope.ServiceProvider.GetRequiredService<DialogService>();
        dialogs.OnOpen += (title, _, _, options) =>
        {
            OpenedDialogs.Add(title ?? string.Empty);
            LastDialogOptions = options;
        };
        dialogs.OnClose += result => ClosedResults.Add(result);
    }

    public static async Task<UiSession> Start<TPage>(IServiceProvider services, string address, bool signedIn = false, Dictionary<string, object?>? parameters = null) where TPage : IComponent
    {
        var session = new UiSession(services.CreateAsyncScope());
        session.Nav.Place(address);
        session.Nav.Navigations.Clear();
        if (signedIn)
        {
            // Angemeldeter Principal ohne NameIdentifier: Der Dienst ruft dann kein Benutzerkonto über HTTP ab.
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, Store.Backend?.UiUser ?? "orga@beispiel.de")], "Pilot"));
            await session._scope.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
        }
        session._rootId = await session._renderer.RenderRoot<MainLayout>(session.BodyOf(typeof(TPage), parameters));
        return session;
    }

    /// <summary>
    /// Ein Seitenaufruf der P5-Suite: rendert die App über ihren Router (Routes.razor) samt Anmeldeprüfung und Layout
    /// der Seite. <paramref name="prepare"/> richtet die Dienste der neuen Sitzung ein, bevor etwas rendert.
    /// </summary>
    public static async Task<UiSession> Open(IServiceProvider services, string address, Action<IServiceProvider> prepare)
    {
        var session = new UiSession(services.CreateAsyncScope());
        prepare(session._scope.ServiceProvider);
        session.Nav.Place(address);
        session.Nav.Navigations.Clear();
        session._rootId = await session._renderer.RenderRoot<Routes>([]);
        return session;
    }

    /// <summary>Zeigt nach einer Navigation die Zielseite in derselben Sitzung, wie es sonst der Router tut.</summary>
    public async Task Show<TPage>(Dictionary<string, object?>? parameters = null) where TPage : IComponent
    {
        await _renderer.SetParameters(_rootId, BodyOf(typeof(TPage), parameters));
    }

    /// <summary>Die Seite als Inhalt des Rahmens; Routenparameter wie die Id eines Kontos übergibt sonst der Router.</summary>
    private Dictionary<string, object?> BodyOf(Type page, Dictionary<string, object?>? parameters)
    {
        var key = ++_generation;
        var path = Nav.ToBaseRelativePath(Nav.Uri).Split('?', '#')[0].Trim('/');
        var segments = path.Split('/');
        var route = page.GetCustomAttributes<RouteAttribute>().Select(attribute => attribute.Template.Trim('/').Split('/'))
            .FirstOrDefault(parts => parts.Length == segments.Length
                && parts.Zip(segments).All(pair => pair.First.StartsWith('{') || pair.First.Equals(pair.Second, StringComparison.OrdinalIgnoreCase)));
        return new()
        {
            ["Body"] = (RenderFragment)(builder =>
            {
                builder.OpenComponent(0, page);
                builder.SetKey(key);
                // Routenparameter aus der Adresse, wie sie der Router übergibt; ausdrücklich genannte Parameter gehen vor.
                var values = new Dictionary<string, object?>();
                if (route is not null)
                {
                    foreach (var (part, segment) in route.Zip(segments))
                        if (part.StartsWith('{')) values[part.Trim('{', '}')] = Uri.UnescapeDataString(segment);
                }
                foreach (var (name, value) in parameters ?? []) values[name] = value;
                foreach (var (name, value) in values) builder.AddAttribute(1, name, value);
                builder.CloseComponent();
            })
        };
    }

    /// <summary>Folgt einem Link der Seite wie der Router: navigiert zu seinem Ziel und zeigt die Zielseite.</summary>
    public async Task Follow<TPage>(Node link) where TPage : IComponent
    {
        Nav.NavigateTo(link.Attr("href") ?? throw new InvalidOperationException("Linkziel fehlt."));
        await Show<TPage>();
    }

    /// <summary>Folgt einem Link der Benutzer- und Rollenverwaltung: setzt die Adresse und zeigt die Zielseite, sobald sie über die Endpunkte der App gelesen hat.</summary>
    public async Task FollowLoaded<TPage>(Node link, Dictionary<string, object?>? parameters = null) where TPage : IComponent
    {
        Nav.Place(PathOf(link)!.TrimStart('/'));
        Nav.Navigations.Clear();
        await ShowLoaded<TPage>(parameters);
    }

    public async Task ShowLoaded<TPage>(Dictionary<string, object?>? parameters = null) where TPage : IComponent
    {
        await Show<TPage>(parameters);
        await Loaded();
    }

    /// <summary>Wartet, bis die Seite über die Endpunkte der App gelesen hat: Tabelle, Formular, Leerzustand oder Ladefehler stehen da.</summary>
    public async Task<UiSession> Loaded()
    {
        await WaitFor(() => Tree().All(n => n.HasClass("ctm-page")).Any(page => page.All(n => n.Name is "table" or "form" || n.HasClass("ctm-empty") || n.Attr("id") == "load-error").Any()), "Die Seite hat ihre Daten gelesen");
        return this;
    }

    // ---- Rollen-Checkboxen des Benutzerformulars ----

    public Node RoleBox(string roleName) => Tree().All(n => n.Name == "label" && n.Text().Trim() == roleName).SelectMany(label => label.All(n => n.Name == "input" && n.Attr("type") == "checkbox")).Single();

    public Task Tick(string roleName, bool on) => _renderer.Dispatch(RoleBox(roleName), "onchange", new ChangeEventArgs { Value = on });

    public List<string> RoleChoices() => Tree().All(n => n.Name == "label" && n.All(c => c.Name == "input" && c.Attr("type") == "checkbox").Any()).Select(label => label.Text().Trim()).ToList();

    public List<string> Ticked() => Tree().All(n => n.Name == "label" && n.All(c => c.Name == "input" && c.Attr("type") == "checkbox" && c.Attributes.ContainsKey("checked")).Any()).Select(label => label.Text().Trim()).ToList();

    /// <summary>Art der Meldung in der Statusausgabe: „ok“, „warn“ oder „error“.</summary>
    public string? StatusKindShown() => Tree().ById("status")?.All(n => n.HasClass("ctm-flash")).Select(n => n.HasClass("error") ? "error" : n.HasClass("warn") ? "warn" : "ok").SingleOrDefault();

    // ---- Löschrückfrage der Benutzer- und Rollenverwaltung ----

    public Node? Question() => Tree().All(n => n.Component is ConfirmDelete).SingleOrDefault();

    /// <summary>Klickt „Löschen“ und wartet, bis die Rückfrage offen ist. Die Seite liest davor frisch.</summary>
    public async Task AskDelete(Node deleteButton)
    {
        var opened = OpenedDialogs.Count;
        await ClickWithoutWaiting(deleteButton);
        await WaitFor(() => OpenedDialogs.Count > opened && Question() is not null, "Löschrückfrage öffnet sich");
    }

    /// <summary>Beantwortet die offene Rückfrage über eine ihrer Schaltflächen und wartet auf das Ende der Aktion.</summary>
    public async Task Answer(string buttonId, Func<bool> finished)
    {
        await ClickWithoutWaiting(Question()!.ById(buttonId)!);
        await WaitFor(() => Question() is null && finished(), "Rückfrage schließt und die Aktion endet");
    }

    /// <summary>Schließt die offene Rückfrage ohne Ergebnis, wie es der Dialog des Rahmens bei Esc tut.</summary>
    public async Task CloseQuestionLikeEsc(Func<bool> finished)
    {
        var dialogs = _scope.ServiceProvider.GetRequiredService<DialogService>();
        await _renderer.Dispatcher.InvokeAsync(() => dialogs.Close(null));
        await _renderer.Settle();
        await WaitFor(() => Question() is null && finished(), "Rückfrage schließt mit Esc");
    }

    public Node Tree() => _renderer.Tree(_rootId).GetAwaiter().GetResult();
    public Node PageNode<T>() => Tree().All(n => n.Component is T).Single();
    public bool PageShown<T>() => Tree().All(n => n.Component is T).Any();
    public Task WaitFor(Func<bool> condition, string what) => _renderer.WaitFor(condition, what);
    public Task Dispatch(Node node, string eventName, EventArgs args) => _renderer.Dispatch(node, eventName, args);

    /// <summary>Führt eine Aktion an einer Komponente auf dem Dispatcher aus, etwa einen Spaltenfilter der Radzen-Tabelle, und wartet, bis alles gerendert ist.</summary>
    public async Task Run(Func<Task> action)
    {
        await _renderer.Dispatcher.InvokeAsync(action);
        await _renderer.Settle();
    }

    public Task Click(Node node) => _renderer.Dispatch(node, "onclick", new MouseEventArgs());

    /// <summary>Für Klicks, deren Handler auf einen Dialog wartet und erst nach dessen Schließen zurückkehrt.</summary>
    public async Task ClickWithoutWaiting(Node node)
    {
        _ = _renderer.Dispatch(node, "onclick", new MouseEventArgs());
        await _renderer.Settle();
    }

    public string? PathOf(Node? link) => link?.Attr("href") is { } href ? Nav.ToAbsoluteUri(href).PathAndQuery : null;

    // ---- Felder der neuen Seiten (native Eingabefelder) ----

    public Node Field(string name) => Tree().All(n => n.Name is "input" or "select" or "textarea" && n.Attr("name") == name).Single();
    public string Value(string name) => Field(name).Attr("value") ?? string.Empty;

    public async Task Type(string name, string value)
    {
        var field = Field(name);
        // Die Felder binden bei jeder Eingabe, damit Strg+Enter auch den Wert des aktiven Felds sieht.
        await _renderer.Dispatch(field, field.Events.ContainsKey("oninput") ? "oninput" : "onchange", new ChangeEventArgs { Value = value });
    }

    public async Task Choose(string name, string optionText)
    {
        var select = Field(name);
        var option = select.All(n => n.Name == "option" && n.Text().Trim().StartsWith(optionText, StringComparison.Ordinal)).First();
        await _renderer.Dispatch(select, "onchange", new ChangeEventArgs { Value = option.Attr("value") });
    }

    public string ChosenText(string name)
    {
        var select = Field(name);
        var value = select.Attr("value") ?? string.Empty;
        return select.All(n => n.Name == "option" && (n.Attr("value") ?? string.Empty) == value).Select(n => n.Text().Trim()).FirstOrDefault() ?? string.Empty;
    }

    public string? ErrorAt(string field) => Tree().ById($"f-{field}-err") is { } error && !error.Attributes.ContainsKey("hidden") ? error.Text().Trim() : null;

    public List<string> VisibleErrors() => Tree().All(n => n.HasClass("ctm-err") && !n.Attributes.ContainsKey("hidden")).Select(n => n.Text().Trim()).ToList();

    public string? LabelOf(string fieldId) => Tree().All(n => n.Name == "label" && n.Attr("for") == fieldId).Select(Markup.LabelText).SingleOrDefault();

    public List<string> StatusLines() => Tree().ById("status")?.All(n => n.Name == "p").Select(n => n.Text().Trim()).ToList() ?? [];

    public Node NativeButton(string text) => Tree().All(n => n.Name == "button" && n.Text().Trim() == text).Single();

    public async Task Submit(string formClass)
    {
        var form = Tree().All(n => n.Name == "form" && n.HasClass(formClass)).Single();
        await _renderer.Dispatch(form, "onsubmit", EventArgs.Empty);
    }

    public List<string> Headings() => Tree().All(n => n.Name == "h1").Select(n => n.Text().Trim()).ToList();

    /// <summary>Die Fehlerliste, wenn sie sich als Alarm meldet: ihre Absätze und Einträge, mit Leerzeichen verbunden.</summary>
    public string? Alert() => Tree().ById("err-summary") is { } alert && alert.Attr("role") == "alert"
        ? string.Join(" ", alert.All(n => n.Name is "p" or "button").Select(n => Regex.Replace(n.Text(), @"\s+", " ").Trim()))
        : null;

    /// <summary>
    /// Klick auf die Submit-Schaltfläche des einzigen Formulars der Seite: Im Browser löst er das Absenden aus.
    /// Eine gesperrte oder anders beschriftete Schaltfläche ist ein Fehler des Tests.
    /// </summary>
    public async Task SubmitForm(string buttonText)
    {
        var form = Tree().All(n => n.Name == "form").Single();
        var button = form.All(n => n.Name == "button" && n.Attr("type") == "submit").Single();
        if (button.Text().Trim() != buttonText || button.Attributes.ContainsKey("disabled"))
            throw new InvalidOperationException($"Submit-Schaltfläche „{buttonText}“ fehlt oder ist gesperrt: „{button.Text().Trim()}“.");
        await _renderer.Dispatch(form, "onsubmit", EventArgs.Empty);
    }

    /// <summary>Klick auf einen Link innerhalb der App: Die Sitzung bleibt, der Router zeigt die Zielseite.</summary>
    public async Task FollowLink(string text)
    {
        var link = Tree().All(n => n.Name == "a" && Regex.Replace(n.Text(), @"\s+", " ").Trim() == text).SingleOrDefault()
            ?? throw new InvalidOperationException($"Der Link „{text}“ fehlt auf {Nav.Uri}: [{string.Join(" | ", Tree().All(n => n.Name == "a").Select(a => $"{a.Text().Trim()} -> {a.Attr("href")}"))}] {ErrorText}");
        await _renderer.Dispatcher.InvokeAsync(() => Nav.Place(link.Attr("href")!));
        await _renderer.Settle();
    }

    public HotKeyEntry CtrlEnterEntry()
    {
        // Stabiler Einstieg der Seite statt eines privaten Felds: das Tastenkürzel, wie es das Browser-Skript aufruft.
        var page = (AddRegistration)PageNode<AddRegistration>().Component!;
        return page.Shortcuts!.HotKeyEntries.OfType<HotKeyEntryByCode>().Single(e => e.Code == Code.Enter && e.Modifiers == ModCode.Ctrl);
    }

    public async Task Save(Pilot.Trigger trigger)
    {
        switch (trigger)
        {
            case Pilot.Trigger.CtrlEnterHotKey:
                var entry = (HotKeyEntryByCode)CtrlEnterEntry();
                await _renderer.Dispatcher.InvokeAsync(entry.InvokeAction);
                await _renderer.Settle();
                break;
            case Pilot.Trigger.SaveAndNewButton:
                await Click(NativeButton("Speichern & neu"));
                break;
            default:
                // Im Browser löst der Klick auf die Submit-Schaltfläche „Speichern“ das Absenden des Formulars aus.
                var form = Tree().All(n => n.Name == "form" && n.HasClass("ctm-form")).Single();
                _ = form.All(n => n.Name == "button" && n.Attr("type") == "submit" && n.Text().Trim() == "Speichern").Single();
                await _renderer.Dispatch(form, "onsubmit", EventArgs.Empty);
                break;
        }
    }

    // ---- Dialoge der heutigen Seiten (Radzen) ----

    public bool DialogOpen<TDialog>() => Tree().All(n => n.Component is TDialog).Any();
    public Node DialogNode<TDialog>() => Tree().All(n => n.Component is TDialog).SingleOrDefault() ?? throw new InvalidOperationException($"Dialog {typeof(TDialog).Name} ist nicht geöffnet.");

    public async Task OpenRadzenDialog<TDialog>(string buttonText)
    {
        await ClickWithoutWaiting(Tree().All(n => n.IsButton(buttonText)).Single());
        await _renderer.WaitFor(DialogOpen<TDialog>, $"Dialog {typeof(TDialog).Name} öffnet sich");
    }

    public async Task<bool> EscapeRadzenDialog()
    {
        if (LastDialogOptions?.CloseDialogOnEsc != true) return false;
        var dialogs = _scope.ServiceProvider.GetRequiredService<DialogService>();
        return await _renderer.Dispatcher.InvokeAsync(() => dialogs.TryCloseFromJs(null));
    }

    public async Task ChangeInDialog<TDialog>(string fieldName, string value)
    {
        var input = DialogNode<TDialog>().All(n => n.Name == "input" && n.Attr("name") == fieldName).Single();
        await _renderer.Dispatch(input, "onchange", new ChangeEventArgs { Value = value });
    }

    public async Task SelectDropDownItem<TDialog>(string fieldName, string itemText)
    {
        var component = DialogNode<TDialog>().All(n => n.Component is not null && n.Component.GetType().GetProperty("Name")?.GetValue(n.Component) is string name && name == fieldName
            && n.Component.GetType().IsGenericType
            && (n.Component.GetType().GetGenericTypeDefinition() == typeof(RadzenDropDown<>)
                || n.Component.GetType().GetGenericTypeDefinition() == typeof(RadzenDropDownDataGrid<>))).Single().Component!;
        var data = ((System.Collections.IEnumerable)component.GetType().GetProperty("Data")!.GetValue(component)!).Cast<object>().ToList();
        var textProperty = (string)component.GetType().GetProperty("TextProperty")!.GetValue(component)!;
        var item = data.Single(d => d.GetType().GetProperty(textProperty)!.GetValue(d)?.ToString() == itemText);
        // Die Auswahl ist virtualisiert; gleiche Methode, die ein Klick auf den Listeneintrag im Browser auslöst.
        var select = component.GetType().GetMethod("SelectItem", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [typeof(object), typeof(bool)])!;
        await _renderer.Dispatcher.InvokeAsync(() => (Task)select.Invoke(component, [item, true])!);
        await _renderer.Settle();
    }

    public async Task SubmitRadzenDialog<TDialog>(string buttonText)
    {
        var dialog = DialogNode<TDialog>();
        // Im Browser löst der Klick auf eine Submit-Schaltfläche erst click, dann submit aus.
        var button = dialog.All(n => n.IsButton(buttonText)).Single();
        if (button.Events.ContainsKey("onclick")) await _renderer.Dispatch(button, "onclick", new MouseEventArgs());
        _ = _renderer.Dispatch(dialog.All(n => n.Name == "form").Single(), "onsubmit", EventArgs.Empty);
        await _renderer.Settle();
        try { await _renderer.WaitFor(() => !DialogOpen<TDialog>(), $"Dialog {typeof(TDialog).Name} schließt nach dem Speichern"); }
        catch (TimeoutException) { /* die folgenden Prüfungen melden den offenen Dialog */ }
    }

    public async ValueTask DisposeAsync()
    {
        await _renderer.DisposeAsync();
        await _scope.DisposeAsync();
    }
}

/// <summary>Minimaler serverseitiger Renderer ohne Browser: hält die Render-Bäume und dispatcht Ereignisse.</summary>
/// <summary>
/// Hält auf Wunsch die nächste Datenbankabfrage der Oberfläche an, bis der Test sie freigibt. So sieht ein Test den
/// Zwischenrender einer Aktion, deren frische Prüfung noch wartet, wie bei einer langsamen Datenbank im Betrieb.
/// </summary>
sealed class QueryPause : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
{
    public static readonly QueryPause Instance = new();
    private readonly object _lock = new();
    private TaskCompletionSource? _reached;
    private TaskCompletionSource? _release;
    private Func<string, bool>? _when;

    /// <summary>
    /// Hält die nächste Abfrage an, mit <paramref name="when"/> die nächste, deren Befehlstext passt. Liefert, wann sie
    /// erreicht ist, und die Freigabe.
    /// </summary>
    public (Task Reached, Action Release) Arm(Func<string, bool>? when = null, Exception? failure = null)
    {
        lock (_lock)
        {
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            (_reached, _release, _when) = (reached, release, when);
            return (reached.Task, () =>
            {
                if (failure is null) release.TrySetResult();
                else release.TrySetException(failure);
            });
        }
    }

    public void Disarm()
    {
        lock (_lock) (_reached, _release, _when) = (null, null, null);
    }

    private async Task PauseIfArmed(System.Data.Common.DbCommand command)
    {
        TaskCompletionSource? reached, release;
        lock (_lock)
        {
            if (_when is { } when && !when(command.CommandText)) return;
            (reached, release) = (_reached, _release);
            (_reached, _release, _when) = (null, null, null);
        }
        if (reached is not null && release is not null)
        {
            reached.TrySetResult();
            await release.Task;
        }
    }

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await PauseIfArmed(command);
        return result;
    }

    // Synchrone Befehle hält nur eine Pause mit Befehlsfilter an. Sie blockiert den Thread des Aufrufers, deshalb gilt sie
    // nicht für die ungefilterte Pause der Oberfläche, deren Abfragen auf dem Dispatcher laufen.
    private void PauseIfFiltered(System.Data.Common.DbCommand command)
    {
        bool filtered;
        lock (_lock) filtered = _when is not null;
        if (filtered) PauseIfArmed(command).GetAwaiter().GetResult();
    }

    public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> ReaderExecuting(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result)
    {
        PauseIfFiltered(command);
        return result;
    }

    public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> NonQueryExecuting(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result)
    {
        PauseIfFiltered(command);
        return result;
    }

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> NonQueryExecutingAsync(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await PauseIfArmed(command);
        return result;
    }
}

sealed class PilotRenderer(IServiceProvider services) : Renderer(services, services.GetRequiredService<ILoggerFactory>())
{
    private readonly Dispatcher _dispatcher = Dispatcher.CreateDefault();
    public List<Exception> Errors { get; } = [];

    public override Dispatcher Dispatcher => _dispatcher;

    protected override void HandleException(Exception exception) => Errors.Add(exception);

    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

    // Der Test steht für die laufende Sitzung nach dem Vorrendern: Die Komponenten sind bedienbar.
    protected override RendererInfo RendererInfo { get; } = new("Pilot", isInteractive: true);

    public async Task<int> RenderRoot<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        var id = await Dispatcher.InvokeAsync(async () =>
        {
            var component = InstantiateComponent(typeof(T));
            var componentId = AssignRootComponentId(component);
            await RenderRootComponentAsync(componentId, ParameterView.FromDictionary(parameters));
            return componentId;
        });
        await Settle();
        return id;
    }

    /// <summary>Übergibt der Wurzelkomponente neue Parameter, zum Beispiel eine andere Seite als Inhalt des Rahmens.</summary>
    public async Task SetParameters(int componentId, Dictionary<string, object?> parameters)
    {
        await Dispatcher.InvokeAsync(() => RenderRootComponentAsync(componentId, ParameterView.FromDictionary(parameters)));
        await Settle();
    }

    public Task<Node> Tree(int componentId) => Dispatcher.InvokeAsync(() =>
    {
        var root = new Node("#component") { Component = GetComponentState(componentId).Component };
        var frames = GetCurrentRenderTreeFrames(componentId);
        Walk(frames.Array, 0, frames.Count, root);
        return root;
    });

    private void Walk(RenderTreeFrame[] frames, int start, int end, Node parent)
    {
        for (var i = start; i < end; i++)
        {
            ref var frame = ref frames[i];
            switch (frame.FrameType)
            {
                case RenderTreeFrameType.Element:
                    {
                        var node = new Node(frame.ElementName);
                        var last = i + frame.ElementSubtreeLength;
                        var j = i + 1;
                        for (; j < last && frames[j].FrameType == RenderTreeFrameType.Attribute; j++)
                        {
                            if (frames[j].AttributeEventHandlerId != 0) node.Events[frames[j].AttributeName] = frames[j].AttributeEventHandlerId;
                            // Ein Attribut ohne Wert (hidden, value="") steht im Render-Baum als true und im Browser als leere Zeichenkette.
                            else node.Attributes[frames[j].AttributeName] = frames[j].AttributeValue is true ? string.Empty : frames[j].AttributeValue?.ToString();
                        }
                        Walk(frames, j, last, node);
                        parent.Children.Add(node);
                        i = last - 1;
                        break;
                    }
                case RenderTreeFrameType.Region:
                    Walk(frames, i + 1, i + frame.RegionSubtreeLength, parent);
                    i += frame.RegionSubtreeLength - 1;
                    break;
                case RenderTreeFrameType.Component:
                    {
                        var node = new Node("#component") { Component = GetComponentState(frame.ComponentId).Component };
                        var childFrames = GetCurrentRenderTreeFrames(frame.ComponentId);
                        Walk(childFrames.Array, 0, childFrames.Count, node);
                        parent.Children.Add(node);
                        i += frame.ComponentSubtreeLength - 1;
                        break;
                    }
                case RenderTreeFrameType.Text:
                    parent.Children.Add(new Node("#text") { Content = frame.TextContent });
                    break;
                case RenderTreeFrameType.Markup:
                    // Statisches Markup einer Razor-Datei (Beschriftungen, Hinweise) wird zu Knoten wie jedes andere Element.
                    Markup.Parse(frame.MarkupContent, parent);
                    break;
            }
        }
    }

    public async Task Dispatch(Node node, string eventName, EventArgs args)
    {
        if (!node.Events.TryGetValue(eventName, out var handlerId))
            throw new InvalidOperationException($"<{node.Name}> hat kein {eventName}-Ereignis.");
        await Dispatcher.InvokeAsync(() => DispatchEventAsync(handlerId, null, args));
        await Settle();
    }

    /// <summary>Lässt ausstehende Renderzyklen und Folgeaufgaben durchlaufen.</summary>
    public async Task Settle()
    {
        for (var i = 0; i < 5; i++)
        {
            await Task.Delay(20);
            await Dispatcher.InvokeAsync(() => { });
        }
    }

    public async Task WaitFor(Func<bool> condition, string what)
    {
        for (var i = 0; i < 200; i++)
        {
            if (condition()) return;
            await Settle();
        }
        throw new TimeoutException($"Zeitüberschreitung: {what}");
    }
}

sealed class Node(string name)
{
    public string Name { get; } = name;
    public string? Content { get; init; }
    public IComponent? Component { get; init; }
    public Dictionary<string, string?> Attributes { get; } = [];
    public Dictionary<string, ulong> Events { get; } = [];
    public List<Node> Children { get; } = [];

    public string? Attr(string name) => Attributes.TryGetValue(name, out var v) ? v : null;
    public bool HasClass(string cls) => (Attr("class") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(cls);
    public string Text() => Content ?? string.Concat(Children.Select(c => c.Text()));
    public bool IsButton(string text) => Name == "button" && All(c => c.HasClass("rz-button-text")).Any(c => c.Text().Trim() == text);
    public Node? ById(string id) => All(n => n.Attr("id") == id).FirstOrDefault();

    public IEnumerable<Node> All(Func<Node, bool> predicate)
    {
        foreach (var child in Children)
        {
            if (predicate(child)) yield return child;
            foreach (var match in child.All(predicate)) yield return match;
        }
    }
}

/// <summary>Liest statisches Markup in Knoten und prüft Regeln, die für jedes Markup gelten.</summary>
static partial class Markup
{
    private static readonly HashSet<string> VoidElements = ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr"];

    public static void Parse(string html, Node parent)
    {
        var open = new Stack<Node>();
        var current = parent;
        var position = 0;
        foreach (Match tag in Tag().Matches(html))
        {
            if (tag.Index > position) current.Children.Add(new Node("#text") { Content = WebUtility.HtmlDecode(html[position..tag.Index]) });
            position = tag.Index + tag.Length;
            if (!tag.Groups["name"].Success) continue; // Kommentar

            var name = tag.Groups["name"].Value.ToLowerInvariant();
            if (tag.Groups["close"].Success)
            {
                while (open.Count > 0 && open.Pop().Name != name) { }
                current = open.Count > 0 ? open.Peek() : parent;
                continue;
            }

            var node = new Node(name);
            foreach (Match attribute in Attribute().Matches(tag.Groups["attrs"].Value))
                node.Attributes[attribute.Groups["n"].Value] = attribute.Groups["v"].Success ? WebUtility.HtmlDecode(attribute.Groups["v"].Value) : string.Empty;
            current.Children.Add(node);
            if (!tag.Groups["self"].Success && !VoidElements.Contains(name))
            {
                open.Push(node);
                current = node;
            }
        }
        if (position < html.Length) current.Children.Add(new Node("#text") { Content = WebUtility.HtmlDecode(html[position..]) });
    }

    /// <summary>Text einer Beschriftung ohne das Pflichtfeld-Sternchen.</summary>
    public static string LabelText(Node label) => Regex.Replace(label.Text(), @"\s+", " ").Replace("*", string.Empty).Trim();

    /// <summary>Eingabefelder ohne <c>label for</c> mit Text.</summary>
    public static List<string> FieldsWithoutLabel(Node scope)
    {
        var labels = scope.All(n => n.Name == "label" && LabelText(n).Length > 0).Select(n => n.Attr("for")).ToHashSet();
        return scope.All(n => n.Name is "input" or "select" or "textarea").Where(n => n.Attr("id") is null || !labels.Contains(n.Attr("id"))).Select(n => n.Attr("name") ?? n.Name).ToList();
    }

    public static List<string> PositiveTabIndexes(Node scope) =>
        scope.All(n => int.TryParse(n.Attr("tabindex"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index > 0).Select(n => $"<{n.Name} tabindex={n.Attr("tabindex")}>").ToList();

    [GeneratedRegex("""<!--.*?-->|<(?<close>/)?(?<name>[A-Za-z][A-Za-z0-9-]*)(?<attrs>(?:\s+[^\s=<>/]+(?:\s*=\s*(?:"[^"]*"|'[^']*'|[^\s"'>]+))?)*)\s*(?<self>/)?>""", RegexOptions.Singleline)]
    private static partial Regex Tag();

    [GeneratedRegex("""(?<n>[^\s=<>/]+)(?:\s*=\s*(?:"(?<v>[^"]*)"|'(?<v>[^']*)'|(?<v>[^\s"'>]+)))?""", RegexOptions.Singleline)]
    private static partial Regex Attribute();
}

sealed class Checks
{
    // Jede Suite hat ihre eigene Pflichtliste: Jede dieser IDs braucht mindestens eine Prüfung, sonst endet der Lauf mit Fehler.
    // Die Beispiele der Pakete P1, P2, P3, P4, P5 und P6 tragen ihr Paketkennzeichen; die bloßen IDs gehören Issue #36 (Paket „P36“).
    public static readonly string[] P36Ids = ["AC1", "AC2", "AC3", "AC4", "AC5", "AC6", "E1", "E2", "E3", "E4", "E5", "E6", "E7", "E8", "E9", "E10", "E11", "E12"];
    private static readonly string[] P6Ids = ["P6-E1", "P6-E2", "P6-E3", "P6-E4", "P6-E5", "P6-E6", "P6-K1", "P6-K2", "P6-K3", "P6-K4"];
    private static readonly string[] P5Ids = ["P5-E1", "P5-E2", "P5-E3", "P5-E4", "P5-E5", "P5-E6", "P5-E7", "P5-E8", "P5-E9", "P5-K1", "P5-K2", "P5-K3", "P5-K4", "P5-K5"];
    private static readonly string[] P4Examples = ["P4-E1", "P4-E2", "P4-E3", "P4-E4", "P4-E5", "P4-E6", "P4-E7", "P4-E8", "P4-E9", "P4-E10", "P4-E11"];
    private static readonly string[] P4Ids = [.. P4Examples, "P4-K1", "P4-K2", "P4-K3", "P4-K4"];
    private static readonly (string Name, string[] Ids)[] Suites =
    [
        ("P1 und Pilot", ["P1-E1", "P1-E2", "P1-E3", "P1-E4", "P1-E5", "P1-E6", "P1-E7", "P1-K1", "P1-K2", "P1-K3", "P1-K4", "P1-K8", "Pilot-AC1", "Pilot-AC2", "Pilot-AC3"]),
        ("P2", ["P2-K1", "P2-K2", "P2-K3", "P2-K4", "P2-K5",
            "P2-E1", "P2-E2", "P2-E3", "P2-E4", "P2-E5", "P2-E6", "P2-E7", "P2-E8", "P2-E9", "P2-E10", "P2-E11", "P2-E12"]),
        ("P3", ["P3-K3", "P3-K6", "P3-E6"]),
        ("P4", P4Ids),
        ("P6", P6Ids),
        ("P5", P5Ids),
        ("P36", P36Ids),
        ("#41", StreetPageExamples.Ids),
        ("#50", ConnectionLogExamples.Ids)
    ];

    // Unerwarteter Abbruch eines Abschnitts; gehört zu keiner Suite und ist immer ein Fehler.
    private const string AbortId = "RUN";

    private readonly List<(string Id, string Check, bool Ok, string Detail, string Package)> _results = [];

    /// <summary>Das Paket, dessen Fälle gerade laufen. Jede Prüfung merkt es sich.</summary>
    public string Package { get; set; } = "P1";

    public void That(string id, string check, bool ok, string? detail = null)
    {
        _results.Add((id, check, ok, detail ?? string.Empty, Package));
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} [{id}] {check}{(ok ? string.Empty : $" -- {detail}")}");
    }

    public void Fail(string id, string detail) => That(id, "Durchlauf", false, detail);

    public int Report()
    {
        foreach (var id in Suites.SelectMany(s => s.Ids).Where(id => _results.All(r => r.Id != id)).ToList())
            That(id, "Mindestens eine Prüfung für diese ID", false, "keine Prüfung gelaufen");
        foreach (var id in _results.Select(r => r.Id).Distinct().Where(id => id != AbortId && Suites.All(s => !s.Ids.Contains(id))).ToList())
            That(id, "Die ID gehört zu einer Suite", false, "unbekannte ID");

        // Die IDs der Pakete P6, P5 und P4 sind nur mit ihren Fällen belegt, und kein Fall eines anderen Pakets läuft unter ihnen.
        (List<string> Foreign, List<string> Unused) Own(string[] ids, string package) =>
            (_results.Where(r => r.Id != AbortId && ids.Contains(r.Id) != (r.Package == package)).Select(r => $"[{r.Id}] {r.Check} ({r.Package})").ToList(),
            ids.Where(id => !_results.Any(r => r.Id == id && r.Package == package)).ToList());
        var p6 = Own(P6Ids, "P6");
        var p5 = Own(P5Ids, "P5");
        var issue41 = Own(StreetPageExamples.Ids, StreetPageExamples.Package);
        var p4 = Own(P4Ids, "P4");
        Package = "P6";
        That("P6-K4", "Jede der zehn IDs des Pakets P6 (P6-E1 bis P6-E6, P6-K1 bis P6-K4) ist mindestens einmal und nur mit Fällen des Pakets P6 belegt; die Beispiele des Pakets P1 laufen als P1-E1 bis P1-E7",
            p6.Foreign.Count == 0 && p6.Unused.Count == 0 && P6Ids.Length == 10, $"fremd: {string.Join(" | ", p6.Foreign)}; ohne Prüfung: {string.Join(", ", p6.Unused)}");
        Package = "P5";
        That("P5-K5", "Jede der vierzehn IDs des Pakets P5 (P5-E1 bis P5-E9, P5-K1 bis P5-K5) ist mindestens einmal und nur mit Fällen des Pakets P5 belegt; die gleichnamigen Beispiele der anderen Pakete laufen mit Paketkennzeichen",
            p5.Foreign.Count == 0 && p5.Unused.Count == 0 && P5Ids.Length == 14, $"fremd: {string.Join(" | ", p5.Foreign)}; ohne Prüfung: {string.Join(", ", p5.Unused)}");
        var p36 = Own(P36Ids, "P36");
        Package = "P36";
        That("AC5", "Kennzeichen: Die bloßen IDs AC1 bis AC6 und E1 bis E12 sind jede mindestens einmal und nur mit Fällen von Issue #36 belegt",
            p36.Foreign.Count == 0 && p36.Unused.Count == 0 && P36Ids.Length == 18, $"fremd: {string.Join(" | ", p36.Foreign)}; ohne Prüfung: {string.Join(", ", p36.Unused)}");
        Package = StreetPageExamples.Package;
        That("I41-AC4", "Jede der vier IDs von Issue #41 (I41-AC1 bis I41-AC4) ist mindestens einmal und nur mit den Straßenprüfungen von #41 belegt; die Prüfungen des Pilots aus Issue #9 laufen als Pilot-AC1 bis Pilot-AC3",
            issue41.Foreign.Count == 0 && issue41.Unused.Count == 0 && StreetPageExamples.Ids.Length == 4, $"fremd: {string.Join(" | ", issue41.Foreign)}; ohne Prüfung: {string.Join(", ", issue41.Unused)}");
        Package = "P4";
        That("P4-K4", "Jede der fünfzehn IDs des Pakets P4 (P4-E1 bis P4-E11, P4-K1 bis P4-K4) ist mindestens einmal und nur mit Fällen des Pakets P4 belegt; die Beispiele der anderen Pakete laufen mit Paketkennzeichen",
            p4.Foreign.Count == 0 && p4.Unused.Count == 0 && P4Ids.Length == 15, $"fremd: {string.Join(" | ", p4.Foreign)}; ohne Prüfung: {string.Join(", ", p4.Unused)}");

        var failed = _results.Count(r => !r.Ok);
        foreach (var suite in Suites)
            Console.WriteLine($"Prüfungen je ID ({suite.Name}): {string.Join(", ", suite.Ids.Select(id => $"{id}: {_results.Count(r => r.Id == id)}"))}");
        var perSuite = string.Join(", ", Suites.Select(s => $"{s.Name}: {_results.Count(r => s.Ids.Contains(r.Id))}"));
        Console.WriteLine(failed == 0
            ? $"CTM-Durchlauf grün: {_results.Count} Prüfungen ({perSuite})."
            : $"CTM-Durchlauf rot: {failed} von {_results.Count} Prüfungen abweichend ({perSuite}).");
        if (failed != 0 || _results.Count == 0) return 1;
        if (Environment.GetEnvironmentVariable("CTM_EVIDENCE_DIRECTORY") is { Length: > 0 } directory)
            WriteEvidence(directory);
        return 0;
    }

    private void WriteEvidence(string directory)
    {
        var head = Environment.GetEnvironmentVariable("CTM_EVIDENCE_HEAD");
        if (head is null || !Regex.IsMatch(head, "^[a-f0-9]{40}$"))
            throw new InvalidOperationException("Evidence requires the tested commit.");

        Directory.CreateDirectory(directory);
        var items = EvidenceItems().Select(item =>
        {
            File.WriteAllLines(Path.Combine(directory, item.File), item.Lines);
            return new { id = item.Id, criterion = item.Criterion, kind = "log", file = item.File };
        }).ToArray();
        File.WriteAllText(Path.Combine(directory, "evidence.json"),
            System.Text.Json.JsonSerializer.Serialize(new { schema = 1, head, items }));
    }

    /// <summary>
    /// Die Einträge des Nachweises: je Kennung des Laufs ein Kriterium mit eigener Datei und den Zeilen seiner Prüfungen.
    /// Die Beispiele heißen in jedem Paket E1, E2, …: Jede Kennung steht im Nachweis so wie im Lauf. Die Beispiele der
    /// Pakete P1, P2, P3, P4, P5 und P6 tragen die Kennung ihres Pakets, die bloßen E1 bis E12 gehören Issue #36.
    /// </summary>
    private List<(string Id, string Criterion, string File, List<string> Lines)> EvidenceItems() =>
        _results.GroupBy(result => result.Id).Select(group =>
        {
            var criterion = group.Key;
            var id = criterion.ToLowerInvariant();
            return (id, criterion, id + ".log", group.Select(result => $"PASS [{criterion}] {result.Check}").ToList());
        }).ToList();

    /// <summary>
    /// Belegt im Lauf selbst, auch ohne die Umgebungsvariablen der CI, was der Nachweis welchem Kriterium zuordnet:
    /// „E6“ weist allein den Test von Issue #36 aus, die gleichnamigen Beispiele aus P1, P2, P3, P4, P5 und P6 bleiben getrennt.
    /// </summary>
    public void EvidenceKeepsExamplesApart()
    {
        var items = EvidenceItems();
        bool Holds(string criterion, string package) =>
            items.Where(item => item.Criterion == criterion).ToList() is [var entry] && entry.Lines.Count > 0
            && _results.Where(result => result.Id == criterion).All(result => result.Package == package)
            && entry.Lines.SequenceEqual(_results.Where(result => result.Id == criterion).Select(result => $"PASS [{criterion}] {result.Check}"))
            && entry.Id == criterion.ToLowerInvariant() && entry.File == criterion.ToLowerInvariant() + ".log";

        // Die Prüfungen der Zuordnung laufen unter P3-K6, damit unter „P3-E6“ nur die Zeilen des Beispiels selbst stehen.
        var package = Package;
        Package = "P3";
        var e6 = Holds("E6", "P36") && Holds("P5-E6", "P5") && Holds("P6-E6", "P6");
        var packages = Holds("P1-E6", "P1") && Holds("P2-E6", "P2") && Holds("P3-E6", "P3") && Holds("P4-E6", "P4");
        var bare = items.Where(item => Regex.IsMatch(item.Criterion, @"^E\d+$")).Select(item => item.Criterion).Order(StringComparer.Ordinal).ToList();
        var unique = items.Select(item => item.Id).Distinct().Count() == items.Count
            && items.Select(item => item.File).Distinct(StringComparer.OrdinalIgnoreCase).Count() == items.Count
            && items.Select(item => item.Criterion).Distinct().Count() == items.Count;
        That("P3-K6", "Nachweis: „E6“ enthält ausschließlich die Zeilen von Issue #36 (e6.log), „P5-E6“ nur die des P5-Tests, „P6-E6“ nur die des P6-Tests; das Beispiel des Pakets P3 steht unter keinem davon", e6,
            string.Join(" | ", items.Where(item => item.Criterion is "E6" or "P5-E6" or "P6-E6").SelectMany(item => item.Lines)));
        That("P3-K6", "Nachweis: Die gleichnamigen Beispiele aus P1, P2, P3, P4, P5 und P6 stehen mit ihren eigenen Zeilen unter ihrem Paketkennzeichen; ohne Paket stehen allein E1 bis E12 von Issue #36",
            packages && bare.SequenceEqual(P36Ids.Where(id => id.StartsWith('E')).Order(StringComparer.Ordinal)), string.Join(", ", bare));
        That("P3-K6", "Nachweis: Kennung, Kriterium und Dateiname sind je Eintrag eindeutig", unique, string.Join(", ", items.Select(item => $"{item.Id}={item.File}")));

        // Issue #41: I41-AC1 bis I41-AC4 weisen allein die Straßenprüfungen aus, der Pilot aus Issue #9 steht unter Pilot-AC1 bis Pilot-AC3.
        var streets = StreetPageExamples.Ids.All(id => Holds(id, StreetPageExamples.Package));
        var pilot = new[] { "Pilot-AC1", "Pilot-AC2", "Pilot-AC3" }.All(id => Holds(id, "P1"));
        var acs = items.Where(item => Regex.IsMatch(item.Criterion, @"^AC\d+$")).Select(item => item.Criterion).Order(StringComparer.Ordinal).ToList();
        Package = StreetPageExamples.Package;
        That("I41-AC4", "Nachweis: I41-AC1 bis I41-AC4 enthalten ausschließlich die Zeilen der Straßenprüfungen von #41, je in i41-ac1.log bis i41-ac4.log; die Prüfungen des Pilots aus Issue #9 stehen unter Pilot-AC1 bis Pilot-AC3",
            streets && pilot && acs.SequenceEqual(P36Ids.Where(id => id.StartsWith('A'))), string.Join(", ", acs));

        Package = "P4";
        var notP4 = P4Examples.Where(example => !Holds(example, "P4")).ToList();
        That("P4-K4", "Nachweis: P4-E1 bis P4-E11 enthalten nur die zugehörigen Prüfungen der Zettelverteilung",
            notP4.Count == 0, string.Join(", ", notP4));
        Package = package;
    }
}

/// <summary>Ersetzt den Browser: JavaScript-Aufrufe liefern Standardwerte und werden mitgeschrieben.</summary>
sealed class PilotJsRuntime : IJSRuntime
{
    public List<(string Identifier, object?[] Arguments)> Calls { get; } = [];

    /// <summary>Ziele des Fokushelfers in der Reihenfolge der Aufrufe.</summary>
    public List<string> FocusCalls => Calls.Where(c => c.Identifier == "ctmForm.focus").Select(c => c.Arguments.FirstOrDefault()?.ToString() ?? string.Empty).ToList();
    public string? LastFocus => FocusCalls.LastOrDefault();

    /// <summary>
    /// Steht in der P5-Suite für die Browserfunktion <c>ctmAccount.signIn</c>: bekommt die Formularfelder und liefert
    /// Status und Endadresse der echten HTTP-Anfrage an den Testhost.
    /// </summary>
    public Func<Dictionary<string, string>, Task<object>>? SignIn { get; set; }

    public int SignInCalls => Calls.Count(c => c.Identifier == "ctmAccount.signIn");

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => Record<TValue>(identifier, args);
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => Record<TValue>(identifier, args);

    private ValueTask<TValue> Record<TValue>(string identifier, object?[]? args)
    {
        Calls.Add((identifier, args ?? []));
        if (identifier == "ctmAccount.signIn" && SignIn is not null) return new(Bridge<TValue>(SignIn, args![0]));
        // Radzen fragt bei der ersten Darstellung die Größe des Diagramms über JavaScript ab.
        if (identifier == "Radzen.createChart")
            return new(JsonSerializer.Deserialize<TValue>("""{"width": 420, "height": 240}""", JsonSerializerOptions.Web)!);
        return new(Result<TValue>());
    }

    // Wie an der echten Grenze zum Browser gehen Argument und Ergebnis als JSON hinüber.
    private static async Task<TValue> Bridge<TValue>(Func<Dictionary<string, string>, Task<object>> signIn, object? fields)
    {
        var result = await signIn(JsonSerializer.Deserialize<Dictionary<string, string>>(JsonSerializer.Serialize(fields, JsonSerializerOptions.Web), JsonSerializerOptions.Web)!);
        return JsonSerializer.Deserialize<TValue>(JsonSerializer.Serialize(result, JsonSerializerOptions.Web), JsonSerializerOptions.Web)!;
    }

    internal static TValue Result<TValue>() =>
        typeof(TValue) == typeof(IJSObjectReference) ? (TValue)(object)new PilotJsObject() : default!;
}

sealed class PilotJsObject : IJSObjectReference
{
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => new(PilotJsRuntime.Result<TValue>());
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => new(PilotJsRuntime.Result<TValue>());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Ersetzt die Navigation des Browsers: merkt sich jede Navigation und meldet den Ortswechsel.</summary>
sealed class PilotNavigationManager : NavigationManager
{
    public List<(string Uri, bool ForceLoad)> Navigations { get; } = [];

    public PilotNavigationManager() : this("http://localhost/") { }

    public PilotNavigationManager(string baseUri) => Initialize(baseUri, baseUri);

    /// <summary>
    /// P5-Suite: Eine Navigation mit Neuladen verlässt die Seite. Die Sitzung merkt sie sich nur; der Test folgt ihr
    /// mit einem neuen Seitenaufruf, wie es der Browser tut.
    /// </summary>
    public bool ForceLoadLeavesPage { get; init; }

    /// <summary>Setzt die Adresse, als hätte der Nutzer einen Menüpunkt gewählt.</summary>
    public void Place(string relativeAddress)
    {
        Uri = ToAbsoluteUri(relativeAddress).ToString();
        NotifyLocationChanged(isInterceptedLink: true);
    }

    protected override void NavigateToCore(string uri, NavigationOptions options)
    {
        if (options.ForceLoad && ForceLoadLeavesPage)
        {
            Navigations.Add((ToAbsoluteUri(uri).ToString(), true));
            return;
        }

        Uri = ToAbsoluteUri(uri).ToString();
        Navigations.Add((Uri, options.ForceLoad));
        NotifyLocationChanged(isInterceptedLink: false);
    }
}

/// <summary>Die Anfrage, in der der Fachdienst ohne angemeldete Blazor-Sitzung handelt: angemeldet als <see cref="Store.Acting"/>.</summary>
sealed class PilotHttpContextAccessor : IHttpContextAccessor
{
    public HttpContext? HttpContext
    {
        get => Store.Acting is { } name ? new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "Pilot")) } : null;
        set { }
    }
}

/// <summary>Sammelt Logzeilen der App im Speicher, unabhängig von der Protokollstufe der Konsole.</summary>
sealed class LogCollector(List<string> lines) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Collector(lines);

    public void Dispose() { }

    private sealed class Collector(List<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (lines) lines.Add(formatter(state, exception));
        }
    }
}

/// <summary>
/// Testbestand und Hilfen für Rollenrechte (Issue #36): Rollen mit Rechten als Rollen-Claims, Konten mit Rollen und
/// Sammeltouren als Konto-Claims, alles synthetisch im Identity-Speicher der App.
/// </summary>
static class Grants
{
    public const string Leitung = "leitung@beispiel.de";
    public const string Springer = "springer@beispiel.de";
    public const string Neu = "neu@beispiel.de";
    public const string Verwalter = "verwalter@beispiel.de";
    public const string Helfer = "helfer@beispiel.de";
    public const string Alt = "alt@beispiel.de";
    public const string Kontenpflege = "Kontenpflege";

    /// <summary>Die Konfiguration des Übergangs wie im Container: Verwaltungskonto und je Vorlage die Rolle.</summary>
    public static string[] Settings(string? admin = Accounts.Orga, string? orga = "Orga", string? annahme = "Annahme", string? tourteam = "Tourteam") =>
        new[] { ("Rechte:Verwaltungskonto", admin), ("Rechte:Rollen:Orga", orga), ("Rechte:Rollen:Annahme", annahme), ("Rechte:Rollen:Tourteam", tourteam) }
            .Where(s => s.Item2 is not null).Select(s => $"{s.Item1}={s.Item2}").ToArray();

    public static RightsSettings SettingsOf(string? admin = Accounts.Orga, string? orga = "Orga", string? annahme = "Annahme", string? tourteam = "Tourteam") =>
        new(admin, new Dictionary<string, string?> { ["Orga"] = orga, ["Annahme"] = annahme, ["Tourteam"] = tourteam });

    /// <summary>Schaltet Rollenrechte am Bestand über den Übergang der App ein: Verwaltungskonto orga, Rollen Orga, Annahme, Tourteam.</summary>
    public static async Task<string> SwitchOn(AppBackend app) =>
        await RightsTransition.RunAsync(app.Services, SettingsOf(), app.Services.GetRequiredService<ILogger<RightsTransition>>());

    public static Task<string> RoleId(AppBackend app, string name) => Accounts.Identity(app, async (_, roles) => (await roles.FindByNameAsync(name))!.Id);

    /// <summary>Legt eine Rolle mit genau diesen Rechten an (Kennung, bei Sammlungsrechten mit „:alle“ oder „:zugeordnet“).</summary>
    public static Task<string> Role(AppBackend app, string name, params string[] claims) => Accounts.Identity(app, async (_, roles) =>
    {
        var role = new ApplicationRole { Name = name };
        Require(await roles.CreateAsync(role));
        foreach (var claim in claims) Require(await roles.AddClaimAsync(role, new Claim(Rights.ClaimType, claim)));
        return role.Id;
    });

    /// <summary>Legt ein bestätigtes Konto mit Passwort, Rollen und Sammeltouren an.</summary>
    public static Task<string> Account(AppBackend app, string email, string[] roles, string[]? tours = null) => Accounts.Identity(app, async (users, _) =>
    {
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
        Require(await users.CreateAsync(user, Accounts.NewEntryFor(email)));
        if (roles.Length > 0) Require(await users.AddToRolesAsync(user, roles));
        foreach (var tour in tours ?? []) Require(await users.AddClaimAsync(user, new Claim(Rights.TourClaimType, tour)));
        return user.Id;
    });

    public static Task AddRoles(AppBackend app, string email, params string[] roles) => Accounts.Identity(app, async (users, _) =>
    {
        Require(await users.AddToRolesAsync((await users.FindByNameAsync(email))!, roles));
        return 0;
    });

    public static Task Lock(AppBackend app, string email) => Accounts.Identity(app, async (users, _) =>
    {
        var user = (await users.FindByNameAsync(email))!;
        Require(await users.SetLockoutEnabledAsync(user, true));
        Require(await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(10)));
        return 0;
    });

    /// <summary>Die gespeicherten Rechte je Rolle, nach Rollennamen; je Rolle die Claim-Werte A–Z.</summary>
    public static Task<SortedDictionary<string, List<string>>> Claims(AppBackend app) => Accounts.Identity(app, async (_, roles) =>
    {
        var result = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var role in await roles.Roles.ToListAsync())
            result[role.Name!] = (await roles.GetClaimsAsync(role)).Where(c => c.Type == Rights.ClaimType).Select(c => c.Value).Order(StringComparer.Ordinal).ToList();
        return result;
    });

    public static async Task<int> RightCount(AppBackend app, string role) => (await Claims(app)).GetValueOrDefault(role)?.Count ?? -1;

    public static Task<List<string>> ToursOf(AppBackend app, string email) => Accounts.Identity(app, async (users, _) =>
        (await users.GetClaimsAsync((await users.FindByNameAsync(email))!)).Where(c => c.Type == Rights.TourClaimType).Select(c => c.Value).Order(StringComparer.Ordinal).ToList());

    /// <summary>Der Bestand der Konten, Rollen und Zuordnungen samt Passwort-Hash, Sperre und Claims: für den Vergleich vorher/nachher.</summary>
    public static Task<string> Snapshot(AppBackend app) => Accounts.Identity(app, async (users, roles) =>
    {
        var lines = new List<string>();
        foreach (var user in (await users.Users.ToListAsync()).OrderBy(u => u.UserName, StringComparer.Ordinal))
        {
            var claims = (await users.GetClaimsAsync(user)).Select(c => $"{c.Type}={c.Value}").Order(StringComparer.Ordinal);
            lines.Add($"{user.UserName}: Rollen=[{string.Join(",", (await users.GetRolesAsync(user)).Order(StringComparer.Ordinal))}] Hash={user.PasswordHash?.GetHashCode()} "
                + $"Sperre={(user.LockoutEnd is null ? "-" : "gesetzt")} Bestätigt={user.EmailConfirmed} Claims=[{string.Join(",", claims)}]");
        }
        foreach (var role in (await roles.Roles.ToListAsync()).OrderBy(r => r.Name, StringComparer.Ordinal))
            lines.Add($"Rolle {role.Name}: [{string.Join(",", (await roles.GetClaimsAsync(role)).Select(c => c.Value).Order(StringComparer.Ordinal))}]");
        return string.Join(" | ", lines);
    });

    /// <summary>Was der Entscheider für ein Konto liest, ohne Cookie: Konto-Id als angemeldeter Principal.</summary>
    public static async Task<ChristmasTreeManager.Services.Access> AccessOf(AppBackend app, string userName)
    {
        var user = await Accounts.Find(app, userName);
        await using var scope = app.Services.CreateAsyncScope();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user!.Id), new Claim(ClaimTypes.Name, userName)], "Pilot"));
        return await scope.ServiceProvider.GetRequiredService<AccessService>().ForAsync(principal);
    }

    public static async Task<HttpClient> ClientOf(AppBackend app, string email)
    {
        var signIn = await app.SignIn(email, Accounts.EntryOf(email));
        if (!signIn.Ok) throw new InvalidOperationException($"Anmeldung gescheitert: {email}");
        return app.Client(signIn.Cookie);
    }

    public static StringContent Json(object body) => new(System.Text.Json.JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    /// <summary>Die Meldung einer Ablehnung der Identity-Adressen: {"error":{"message":…}}.</summary>
    public static async Task<string> MessageOf(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        try { return System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("error").GetProperty("message").GetString() ?? string.Empty; }
        catch (Exception) { return body; }
    }

    /// <summary>Die Feldnamen eines Kontos in einer Antwort, A–Z.</summary>
    public static List<string> FieldsOf(System.Text.Json.JsonElement account) => account.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToList();

    private static void Require(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException($"Testbestand: {string.Join(", ", result.Errors.Select(e => e.Code))}");
    }
}

/// <summary>Die Rechteseite einer Rolle in der Oberfläche.</summary>
static class Editor
{
    public static async Task<UiSession> Open(IServiceProvider services, string roleId)
    {
        var session = await UiSession.Start<ApplicationRoleRights>(services, $"application-role/{roleId}/rights", signedIn: true);
        await session.WaitFor(() => session.Tree().ById("rights-form") is not null || session.Tree().ById("denied") is not null, "Die Rechteseite ist geladen");
        return session;
    }

    public static Node Box(UiSession session, string right) => session.Tree().ById($"r-{right}")!;

    public static Task Tick(UiSession session, string right, bool on) => session.Dispatch(Box(session, right), "onchange", new ChangeEventArgs { Value = on });

    public static List<string> Checked(UiSession session) =>
        session.Tree().All(n => n.Name == "input" && n.Attr("name") == "Rights" && n.Attributes.ContainsKey("checked")).Select(n => n.Attr("value")!).ToList();

    public static bool Locked(UiSession session, string right) => Box(session, right).Attributes.ContainsKey("disabled");

    public static string? Hint(UiSession session, string right) => Box(session, right).Attr("aria-describedby") is { } id ? session.Tree().ById(id)?.Text().Trim() : null;

    public static async Task Save(UiSession session)
    {
        await session.Dispatch(session.Tree().ById("rights-form")!, "onsubmit", EventArgs.Empty);
        await session.WaitFor(() => session.Nav.Navigations.Count > 0 || session.Tree().ById("editor-errors") is not null, "Speichern endet");
    }
}

/// <summary>Rollenrechte: Rechteseite, Verwaltungsregeln, Kontenschnittstelle und Übergang (Issue #36).</summary>
static class RoleRights
{
    private const string UsersPath = "odata/Identity/ApplicationUsers";
    private const string RolesPath = "odata/Identity/ApplicationRoles";

    // ---- E1, AC1: Rechteseite ----

    public static async Task E1_CancelDiscardsSaveKeeps(IServiceProvider services, AppBackend app, Checks checks)
    {
        await Stock.SeedMasterData(services);
        await Grants.SwitchOn(app);
        await Grants.Account(app, Grants.Leitung, ["Annahme"]);
        await Grants.Account(app, Grants.Springer, ["Annahme"]);
        var annahme = await Grants.RoleId(app, "Annahme");
        var given = (await Grants.Claims(app))["Annahme"];
        checks.That("E1", "Gegeben: Die Rolle Annahme hat „Abholungen erfassen“, „Abholungen suchen und lesen“ und „Abholungen korrigieren“; drei Konten haben sie",
            given.SequenceEqual(["abholungen.aendern", "abholungen.erfassen", "abholungen.lesen"]), string.Join(", ", given));

        await using (var session = await Editor.Open(services, annahme))
        {
            await Editor.Tick(session, Rights.PickupsDelete, true);
            var tickedBeforeCancel = Editor.Checked(session).Contains(Rights.PickupsDelete);
            await session.Click(session.Tree().ById("cancel-rights")!);
            checks.That("E1", "„Abholungen löschen“ angehakt, dann „Abbrechen“: zurück zur Rollenliste, gespeichert bleiben drei Rechte",
                tickedBeforeCancel && session.Nav.Navigations.SequenceEqual([("http://localhost/application-roles", false)]) && await Grants.RightCount(app, "Annahme") == 3,
                $"{string.Join(", ", session.Nav.Navigations)}; Rechte={await Grants.RightCount(app, "Annahme")}");
        }

        await using (var session = await Editor.Open(services, annahme))
        {
            var afterCancel = Editor.Checked(session);
            await Editor.Tick(session, Rights.ToursPrint, true);
            await Editor.Save(session);
            var toList = session.Nav.Navigations.SequenceEqual([("http://localhost/application-roles", false)]);
            if (toList) await session.ShowLoaded<ApplicationRoles>();
            checks.That("E1", "Erneut geöffnet ohne „Abholungen löschen“; nach „Tour als PDF ausdrucken“ und „Speichern“ zeigt die Rollenliste „Rechte gespeichert: Annahme, 5 Rechte.“",
                !afterCancel.Contains(Rights.PickupsDelete) && afterCancel.Count == 3 && toList && session.StatusLines().SequenceEqual(["Rechte gespeichert: Annahme, 5 Rechte."]) && session.Errors.Count == 0,
                $"{string.Join(", ", session.StatusLines())} {session.ErrorText}");
            var row = session.Tree().All(n => n.Name == "tr" && n.All(c => c.HasClass("ctm-row-title") && c.Text().Trim() == "Annahme").Any()).SingleOrDefault();
            checks.That("AC1", "Die Rollenliste zeigt je Rolle Benutzer und Rechte und den Knopf „Rechte“; bei Annahme 3 Benutzer und 5 Rechte",
                row is not null && row.All(n => n.Attr("data-label") == "Benutzer").Single().Text().Trim() == "3" && row.All(n => n.Attr("data-label") == "Rechte").Single().Text().Trim() == "5"
                && row.All(n => n.Name == "a" && n.Text().Trim() == "Rechte" && n.Attr("aria-label") == "Rechte der Rolle Annahme").Count() == 1
                && session.Tree().ById("role-note")?.Text().Trim() == Rights.RoleNote, row?.Text());
        }

        await using (var session = await Editor.Open(services, annahme))
        {
            var boxes = session.Tree().All(n => n.Name == "input" && n.Attr("name") == "Rights").ToList();
            var groups = session.Tree().All(n => n.Name == "fieldset" && n.Attr("data-group") is not null).Select(n => n.All(c => c.Name == "legend").First().Text().Trim()).ToList();
            var ticked = Editor.Checked(session);
            checks.That("E1", "Neu geöffnet: „Konten mit dieser Rolle: annahme@beispiel.de, leitung@beispiel.de, springer@beispiel.de.“, alle 19 Rechte in sieben Gruppen, genau fünf Haken, keiner bei „Abholungen löschen“",
                session.Tree().ById("members")?.Text().Trim() == "Konten mit dieser Rolle: annahme@beispiel.de, leitung@beispiel.de, springer@beispiel.de."
                && boxes.Count == 19 && groups.SequenceEqual(["Abholungen", "Geld", "Sammlung", "Zettelverteilung", "Straßen", "Annahmestellen", "Verwaltung"])
                && ticked.Count == 5 && !ticked.Contains(Rights.PickupsDelete),
                $"{session.Tree().ById("members")?.Text()} Haken=[{string.Join(", ", ticked)}] Gruppen=[{string.Join(", ", groups)}] Rechte={boxes.Count}");
            var admin = session.Tree().All(n => n.Name == "fieldset" && n.Attr("data-group") == "verwaltung").Single();
            checks.That("E1", "„Sammeltouren lesen“ ist angehakt und gesperrt mit „Wird für „Tour als PDF ausdrucken“ gebraucht.“; die Verwaltung trägt „privilegiert“",
                ticked.Contains(Rights.ToursRead) && Editor.Locked(session, Rights.ToursRead) && Editor.Hint(session, Rights.ToursRead) == "Wird für „Tour als PDF ausdrucken“ gebraucht."
                && admin.All(n => n.HasClass("ctm-badge")).Single().Text().Trim() == "privilegiert", $"Hinweis={Editor.Hint(session, Rights.ToursRead)}");

            // AC1: Bezeichnung, Wirkung und Kennung wie im Katalog; Umfang der Sammlungsrechte; Zusammenfassung.
            var shown = Rights.Catalog.Select(right =>
            {
                var label = session.Tree().All(n => n.Name == "label" && n.Attr("for") == $"r-{right.Id}").Single();
                return label.All(n => n.Name == "strong").First().Text().Trim() == right.Label && label.All(n => n.HasClass("ctm-effect")).Single().Text().Trim() == right.Effect
                    && label.All(n => n.Name == "code").Single().Text().Trim() == right.Id;
            }).ToList();
            var radios = session.Tree().All(n => n.Attr("role") == "radiogroup" && n.Attr("aria-label") == "Umfang der Sammlungsrechte").Single().All(n => n.Name == "input" && n.Attr("type") == "radio").ToList();
            var granted = session.Tree().ById("summary-granted")!.All(n => n.Name == "li").Select(n => n.Text().Trim()).ToList();
            checks.That("AC1", "Jedes Recht steht mit Bezeichnung, Wirkung und Kennung wie im Katalog; der Umfang der Sammlungsrechte steht als Auswahl „Alle Touren“/„Zugeordnete Touren“; rechts „Was Konten mit dieser Rolle können“ mit „Erlaubt“ und „Gesperrt“",
                shown.All(ok => ok) && radios.Select(r => r.Attr("value")).SequenceEqual([Rights.AllTours, Rights.AssignedTours]) && radios[0].Attributes.ContainsKey("checked")
                && granted.Count == 5 && granted.Contains("Tour als PDF ausdrucken (Alle Touren)") && session.Tree().ById("summary-blocked")!.All(n => n.Name == "li").Count() == Rights.Catalog.Count - granted.Count
                && session.Tree().ById("summary-title")?.Text().Trim() == "Was Konten mit dieser Rolle können", string.Join(" | ", granted));

            // Abhängige Haken: „Sammeltouren pflegen“ sperrt „Zugeordnete Touren“; mit „Zugeordnete Touren“ ist „Sammeltouren pflegen“ gesperrt.
            await Editor.Tick(session, Rights.ToursMaintain, true);
            var assignedOff = session.Tree().All(n => n.Name == "input" && n.Attr("type") == "radio" && n.Attr("value") == Rights.AssignedTours).Single().Attributes.ContainsKey("disabled");
            await Editor.Tick(session, Rights.ToursMaintain, false);
            await session.Dispatch(session.Tree().All(n => n.Name == "input" && n.Attr("type") == "radio" && n.Attr("value") == Rights.AssignedTours).Single(), "onchange", new ChangeEventArgs { Value = Rights.AssignedTours });
            var maintainLocked = Editor.Locked(session, Rights.ToursMaintain) && Editor.Hint(session, Rights.ToursMaintain) == "Nur mit dem Umfang „Alle Touren“.";
            await Editor.Tick(session, Rights.PickupsEdit, false);
            var readStillOn = Editor.Checked(session).Contains(Rights.PickupsRead) && !Editor.Locked(session, Rights.PickupsRead);
            checks.That("AC1", "„Sammeltouren pflegen“ sperrt „Zugeordnete Touren“, „Zugeordnete Touren“ sperrt „Sammeltouren pflegen“; ein entfernter Haken entzieht nur sein Recht und gibt das Leserecht frei",
                assignedOff && maintainLocked && readStillOn, $"Zugeordnet gesperrt={assignedOff}, Pflegen gesperrt={maintainLocked}, Lesen bleibt={readStillOn}");
            await session.Click(session.Tree().ById("cancel-rights")!);
            checks.That("AC1", "Abbrechen verwirft die geänderten Haken: gespeichert bleiben die fünf Rechte mit „Alle Touren“", await Grants.RightCount(app, "Annahme") == 5
                && (await Grants.Claims(app))["Annahme"].Contains("sammlung.ausdruck:alle"), string.Join(", ", (await Grants.Claims(app))["Annahme"]));
        }

        // Neue Rolle ohne Recht; Tourteam mit „Zugeordnete Touren“.
        await using (var list = await RoleList.Open(services))
        {
            await RoleList.Create(list, "Fahrdienst");
        }
        await using (var session = await Editor.Open(services, await Grants.RoleId(app, "Fahrdienst")))
        {
            checks.That("AC1", "Eine neue Rolle hat kein Recht: Ihre Rechteseite hat keinen Haken und sagt „Noch kein Fachrecht. Konten sehen nur ihr Profil.“",
                Editor.Checked(session).Count == 0 && session.Tree().ById("summary-granted")?.Text().Trim() == Rights.NoRightYet && await Grants.RightCount(app, "Fahrdienst") == 0,
                session.Tree().ById("summary-granted")?.Text());
        }
        await using (var session = await Editor.Open(services, await Grants.RoleId(app, "Tourteam")))
        {
            var assigned = session.Tree().All(n => n.Name == "input" && n.Attr("type") == "radio" && n.Attr("value") == Rights.AssignedTours).Single();
            checks.That("AC1", "Die Rechteseite von Tourteam zeigt „Sammeltouren lesen“, Einsatz und „Tour als PDF ausdrucken“ mit „Zugeordnete Touren“",
                Editor.Checked(session).Order().SequenceEqual([Rights.ToursPrint, Rights.ToursOperate, Rights.ToursRead]) && assigned.Attributes.ContainsKey("checked"), string.Join(", ", Editor.Checked(session)));
        }

        // Benutzerformular: Gruppe „Sammeltouren“; die Zuordnung steht als Konto-Claim; eine gelöschte Tour erscheint nicht mehr.
        await using (var form = await Users.OpenEdit(services, Accounts.TeamNord))
        {
            var tours = form.Tree().All(n => n.Name == "fieldset" && n.Attr("data-group") == "sammeltouren").Single();
            var choices = tours.All(n => n.Name == "label").Select(n => n.Text().Trim()).ToList();
            await form.Tick("Tourteam", true);
            tours = form.Tree().All(n => n.Name == "fieldset" && n.Attr("data-group") == "sammeltouren").Single();
            await form.Dispatch(tours.All(n => n.Name == "label" && n.Text().Trim() == Stock.NordName).Single().All(n => n.Name == "input").Single(), "onchange", new ChangeEventArgs { Value = true });
            await form.Save(Pilot.Trigger.SaveButton);
            var toList = Users.WentToList(form);
            if (toList) await form.ShowLoaded<ApplicationUsers>();
            var row = form.Tree().All(n => n.Name == "tr" && n.All(c => c.HasClass("ctm-row-title") && c.Text().Trim() == Accounts.TeamNord).Any()).Single();
            checks.That("AC1", "Das Benutzerformular hat die Gruppe „Sammeltouren“ mit einem Haken je Tour; die Zuordnung zu Tour Nord wird gespeichert und steht in der Benutzerliste",
                choices.SequenceEqual([Stock.NordName, Stock.SuedName]) && toList && (await Grants.ToursOf(app, Accounts.TeamNord)).SequenceEqual([Stock.NordId])
                && row.All(n => n.Attr("data-label") == "Sammeltouren").Single().Text().Trim() == Stock.NordName, $"{string.Join(", ", choices)}; {row.Text()}");
        }
        await Store.Query(services, async db =>
        {
            db.Streets.RemoveRange(db.Streets.Where(s => s.CollectionTourId == Stock.SuedId));
            db.CollectionTours.Remove(await db.CollectionTours.SingleAsync(t => t.Id == Stock.SuedId));
            return await db.SaveChangesAsync();
        });
        await Grants.Account(app, "team-sued-alt@beispiel.de", ["Tourteam"], [Stock.SuedId]);
        await using (var form = await Users.OpenEdit(services, "team-sued-alt@beispiel.de"))
        {
            var tours = form.Tree().All(n => n.Name == "fieldset" && n.Attr("data-group") == "sammeltouren").Single();
            var list = await Users.OpenList(services);
            var row = list.Tree().All(n => n.Name == "tr" && n.All(c => c.HasClass("ctm-row-title") && c.Text().Trim() == "team-sued-alt@beispiel.de").Any()).Single();
            var access = await Grants.AccessOf(app, "team-sued-alt@beispiel.de");
            checks.That("AC1", "Nach dem Löschen von Tour Süd zeigen Formular und Benutzerliste keine verwaiste Zuordnung, und der Entscheider erreicht die Tour nicht",
                tours.All(n => n.Name == "input" && n.Attributes.ContainsKey("checked")).Count() == 0 && row.All(n => n.Attr("data-label") == "Sammeltouren").Single().Text().Trim() == "keine"
                && !access.CoversTour(Rights.ToursRead, Stock.NordId), row.Text());
            await list.DisposeAsync();
        }

        // Dieselbe Tour vor und nach ihrer Löschung über den Fachdienst: Erst wirkt die Zuordnung, danach entfällt sie im
        // Entscheider, im Benutzerformular und in der Kontoantwort.
        const string leer = "ex-tour-leer", teamLeer = "team-leer@beispiel.de";
        await Store.Query(services, async db =>
        {
            db.CollectionTours.Add(new CollectionTourEntity { Id = leer, Name = "Tour Leer" });
            return await db.SaveChangesAsync();
        });
        var leerId = await Grants.Account(app, teamLeer, ["Tourteam"], [leer]);
        async Task<(List<string> Summaries, bool Detail, bool Covers, List<string> Effective)> Reach()
        {
            var existing = await Store.Query(services, db => db.CollectionTours.Select(t => t.Id).ToListAsync());
            var decided = await Grants.AccessOf(app, teamLeer);
            var (summaries, detail) = await Enforcement.AsAccount(services, teamLeer, async service =>
                ((await service.GetCollectionTourSummaries()).Select(s => s.Tour.Id!).ToList(), await service.GetCollectionTourDetail(leer) is not null));
            return (summaries, detail, decided.CoversTour(Rights.ToursRead, leer), decided.Tours.Where(existing.Contains).ToList());
        }
        var reachBefore = await Reach();
        checks.That("AC1", "Vor dem Löschen: Das Konto mit Tourteam und der leeren Tour Leer erreicht genau diese Tour in Liste und Detail",
            reachBefore.Summaries.SequenceEqual([leer]) && reachBefore.Detail && reachBefore.Covers && reachBefore.Effective.SequenceEqual([leer]),
            $"[{string.Join(", ", reachBefore.Summaries)}] Detail {reachBefore.Detail}");
        var deleted = await Enforcement.AsAccount(services, Accounts.Orga, async service => (await service.DeleteCollectionTour(leer)).Id);
        var reachAfter = await Reach();
        await using (var form = await Users.OpenEdit(services, teamLeer))
        {
            var tours = form.Tree().All(n => n.Name == "fieldset" && n.Attr("data-group") == "sammeltouren").Single();
            using var orga = await Grants.ClientOf(app, Accounts.Orga);
            using var response = await orga.GetAsync($"{UsersPath}('{leerId}')?$expand=Roles");
            var account = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            var assigned = account.TryGetProperty("CollectionTours", out var list) ? list.EnumerateArray().Select(t => t.GetString()).ToList() : null;
            checks.That("AC1", "Nach dem Löschen der Tour Leer über den Fachdienst: Der Entscheider gibt keine bestehende Tour, Liste und Detail erreichen nichts, das Formular hat keinen Haken und die Kontoantwort keine Sammeltour",
                deleted == leer && reachAfter.Summaries.Count == 0 && !reachAfter.Detail && reachAfter.Effective.Count == 0
                && !tours.All(n => n.Name == "label").Any(n => n.Text().Trim() == "Tour Leer") && !tours.All(n => n.Name == "input" && n.Attributes.ContainsKey("checked")).Any()
                && response.StatusCode == HttpStatusCode.OK && assigned is { Count: 0 },
                $"Liste [{string.Join(", ", reachAfter.Summaries)}] Detail {reachAfter.Detail} Entscheider [{string.Join(", ", reachAfter.Effective)}] Antwort {(int)response.StatusCode} [{string.Join(", ", assigned ?? [])}]");
        }
    }

    // ---- E5: letzter nutzbarer Verwaltungszugang ----

    public static async Task E5_LastAdminStays(IServiceProvider services, AppBackend app, Checks checks)
    {
        await Grants.SwitchOn(app);
        await Grants.Role(app, Grants.Kontenpflege, Rights.Admin);
        await Grants.Account(app, Grants.Alt, [Grants.Kontenpflege]);
        await Grants.Lock(app, Grants.Alt);
        await Grants.AddRoles(app, Accounts.SuperUser, "Orga");
        var admins = new List<string>();
        foreach (var user in await Accounts.Identity(app, async (users, _) => await users.Users.Select(u => u.UserName!).ToListAsync()))
            if ((await Grants.AccessOf(app, user)).Grants.ContainsKey(Rights.Admin)) admins.Add(user);
        checks.That("E5", "Gegeben: Verwaltungsrecht haben nur orga@beispiel.de (Orga) und das gesperrte alt@beispiel.de (Kontenpflege); SuperUser hat die Rolle Orga, aber kein Fachrecht",
            admins.Order(StringComparer.Ordinal).SequenceEqual([Grants.Alt, Accounts.Orga]) && (await Accounts.RolesOf(app, Accounts.SuperUser)).SequenceEqual(["Orga"]), string.Join(", ", admins));

        var orga = await Grants.RoleId(app, "Orga");
        var before = await Grants.Snapshot(app);
        await using (var session = await Editor.Open(services, orga))
        {
            await Editor.Tick(session, Rights.Admin, false);
            await Editor.Save(session);
            var errors = session.Tree().ById("editor-errors")?.Text().Trim();
            checks.That("E5", "Oben steht „Danach hätte kein nutzbares Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert.“, die Haken bleiben, keine Navigation",
                errors == Rights.LastAdmin && Editor.Checked(session).Count == Rights.Catalog.Count - 1 && !Editor.Checked(session).Contains(Rights.Admin) && session.Nav.Navigations.Count == 0
                && session.Tree().ById("editor-errors")?.Attr("role") == "alert", $"{errors}; Haken={Editor.Checked(session).Count}");
        }
        await using (var session = await Editor.Open(services, orga))
        {
            checks.That("E5", "Die neu geöffnete Rechteseite von Orga zeigt alle 19 Rechte; der Bestand ist unverändert",
                Editor.Checked(session).Count == 19 && await Grants.Snapshot(app) == before, string.Join(", ", Editor.Checked(session)));
        }

        // AC4: Regel 5 auch beim Löschen der Rolle und des letzten Kontos, über beide Schreibweisen.
        using var client = await Grants.ClientOf(app, Accounts.Orga);
        using var deleteRole = await client.DeleteAsync($"{RolesPath}('{orga}')");
        await Grants.Account(app, "zweite-orga@beispiel.de", ["Annahme"]);
        using var deleteRoleSlash = await client.DeleteAsync($"{RolesPath}/{orga}");
        checks.That("AC4", "Regel 5: Das Löschen der letzten Verwaltungsrolle scheitert in beiden Schreibweisen mit 403 und der Meldung; nichts wurde gelöscht",
            deleteRole.StatusCode == HttpStatusCode.Forbidden && await Grants.MessageOf(deleteRole) == Rights.LastAdmin
            && deleteRoleSlash.StatusCode == HttpStatusCode.Forbidden && await Grants.MessageOf(deleteRoleSlash) == Rights.LastAdmin
            && (await Accounts.RoleNames(app)).Contains("Orga"), $"{(int)deleteRole.StatusCode} {await Grants.MessageOf(deleteRole)} / {(int)deleteRoleSlash.StatusCode}");

        // Parallele Entzüge: zwei Verwaltungskonten nehmen sich gleichzeitig gegenseitig die Rolle Orga.
        await Grants.AddRoles(app, "zweite-orga@beispiel.de", "Orga");
        using var other = await Grants.ClientOf(app, "zweite-orga@beispiel.de");
        var orgaId = (await Accounts.Find(app, Accounts.Orga))!.Id;
        var otherId = (await Accounts.Find(app, "zweite-orga@beispiel.de"))!.Id;
        var answers = await Task.WhenAll(
            client.PatchAsync($"{UsersPath}('{otherId}')", Grants.Json(new { Roles = new[] { new { Name = "Annahme" } } })),
            other.PatchAsync($"{UsersPath}('{orgaId}')", Grants.Json(new { Roles = new[] { new { Name = "Annahme" } } })));
        var adminsLeft = 0;
        foreach (var user in new[] { Accounts.Orga, "zweite-orga@beispiel.de" }) if ((await Grants.AccessOf(app, user)).Grants.ContainsKey(Rights.Admin)) adminsLeft++;
        checks.That("AC4", "Parallele Änderungen: Nehmen sich zwei Verwaltungskonten gleichzeitig die Verwaltungsrolle, gelingt nur eine; danach hat ein nutzbares Konto weiter das Verwaltungsrecht",
            answers.Count(a => a.StatusCode == HttpStatusCode.NoContent) == 1 && answers.Count(a => a.StatusCode == HttpStatusCode.Forbidden) == 1 && adminsLeft == 1,
            string.Join(", ", answers.Select(a => (int)a.StatusCode)) + $"; Verwaltung={adminsLeft}");
        foreach (var answer in answers) answer.Dispose();
    }

    // ---- AC2: Entzug wirkt ab der nächsten Aktion, auch mit gültigem Cookie (Verwaltung und Identity-Adressen) ----

    public static async Task AC2_RevokeOnNextAction(IServiceProvider services, AppBackend app, Checks checks)
    {
        await Grants.SwitchOn(app);
        var first = await Grants.Role(app, "Konten A", Rights.Admin);
        var second = await Grants.Role(app, "Konten B", Rights.Admin);
        const string doppelt = "doppelt@beispiel.de";
        await Grants.Account(app, doppelt, ["Konten A", "Konten B", "Annahme"]);
        using var client = await Grants.ClientOf(app, doppelt);
        async Task<HttpStatusCode> ListStatus()
        {
            using var response = await client.GetAsync($"{UsersPath}?$expand=Roles");
            return response.StatusCode;
        }

        var before = await ListStatus();
        await using (var session = await Editor.Open(services, first))
        {
            await Editor.Tick(session, Rights.Admin, false);
            await Editor.Save(session);
        }
        var afterFirst = await ListStatus();
        var accessAfterFirst = await Grants.AccessOf(app, doppelt);
        await using (var session = await Editor.Open(services, second))
        {
            await Editor.Tick(session, Rights.Admin, false);
            await Editor.Save(session);
        }
        using var lastResponse = await client.GetAsync($"{UsersPath}?$expand=Roles");
        var lastBody = await lastResponse.Content.ReadAsStringAsync();
        var accessAfterLast = await Grants.AccessOf(app, doppelt);
        checks.That("AC2", "Ein doppelt vergebenes Recht gilt, solange eine Rolle es gewährt: Nach dem ersten Entzug liefert die Benutzerliste mit demselben Cookie weiter 200, nach dem letzten 403 ohne Konten",
            before == HttpStatusCode.OK && afterFirst == HttpStatusCode.OK && accessAfterFirst.Has(Rights.Admin)
            && lastResponse.StatusCode == HttpStatusCode.Forbidden && !lastBody.Contains(Accounts.Orga, StringComparison.Ordinal) && !accessAfterLast.Has(Rights.Admin)
            && accessAfterLast.Has(Rights.PickupsRead), $"{(int)before} {(int)afterFirst} {(int)lastResponse.StatusCode}");

        // Entzug einer Rolle: Die Orga nimmt dem Konto die Rolle Orga; die nächste Anfrage mit dem bisherigen Cookie wird abgewiesen.
        await Grants.AddRoles(app, doppelt, "Orga");
        var withOrga = await ListStatus();
        using var orga = await Grants.ClientOf(app, Accounts.Orga);
        var id = (await Accounts.Find(app, doppelt))!.Id;
        using var patch = await orga.PatchAsync($"{UsersPath}('{id}')", Grants.Json(new { Roles = new[] { new { Name = "Konten A" }, new { Name = "Konten B" }, new { Name = "Annahme" } } }));
        var withoutOrga = await ListStatus();
        checks.That("AC2", "Entzug einer Rolle: Mit der Rolle Orga liefert die Benutzerliste 200; nach dem gespeicherten Entzug antwortet dieselbe Anfrage mit dem bisherigen Cookie 403",
            withOrga == HttpStatusCode.OK && patch.StatusCode == HttpStatusCode.NoContent && withoutOrga == HttpStatusCode.Forbidden
            && (await Accounts.RolesOf(app, doppelt)).Order(StringComparer.Ordinal).SequenceEqual(["Annahme", "Konten A", "Konten B"]),
            $"{(int)withOrga} {(int)patch.StatusCode} {(int)withoutOrga}");
    }

    // ---- AC3: Dateiadressen verlangen immer Anmeldung, technische Adressen das Verwaltungsrecht ----

    public static async Task AC3_FileAndTechnicalAddresses(AppBackend app, Checks checks)
    {
        await Grants.SwitchOn(app);
        var files = new List<string>();
        foreach (var area in new[] { "registrations", "collectiontours", "distributiontours", "streets", "registrationpoints" })
            foreach (var format in new[] { "csv", "excel" })
                files.AddRange([$"export/{area}/{format}", $"export/{area}/{format}(fileName='Liste')", $"export/{area}/{format}?$filter=Id%20ne%20null"]);
        files.AddRange(["export/collectiontours/t1/registrations/csv", "export/collectiontours/t1/registrations/excel(fileName='Tour')",
            "export/collectiontours/t1/registrations/pdf", "export/collectiontours/t1/registrations/pdf(fileName='Tour')", "export/distributiontours/d1/streets/pdf",
            "export/distributiontours/pdf", "export/distributiontours/pdf(fileName='Liste')", "export/distributiontours/pdf?$select=City"]);
        using var guest = app.Client();
        var open = new List<string>();
        foreach (var file in files)
        {
            using var response = await guest.GetAsync(file);
            if (response.StatusCode != HttpStatusCode.Unauthorized || (await response.Content.ReadAsByteArrayAsync()).Length != 0) open.Add($"{file}: {(int)response.StatusCode}");
        }

        using var annahme = await Grants.ClientOf(app, Accounts.Annahme);
        using var orga = await Grants.ClientOf(app, Accounts.Orga);
        foreach (var path in new[] { "export/distributiontours/pdf", "export/distributiontours/pdf(fileName='Liste')?$select=CreatedBy" })
        {
            using var deniedPdf = await annahme.GetAsync(path);
            checks.That("AC3", "Sammeldruck ohne Zettelrecht liefert 403 vor der Parameterprüfung und ohne Datei",
                deniedPdf.StatusCode == HttpStatusCode.Forbidden && deniedPdf.Content.Headers.ContentDisposition is null
                && deniedPdf.Content.Headers.ContentType?.MediaType == "text/plain", $"{path}: {(int)deniedPdf.StatusCode}");
        }
        var technical = new List<string>();
        foreach (var (method, path) in new[] { (HttpMethod.Get, "__ssrsreport"), (HttpMethod.Get, "ssrsproxy/http/127.0.0.1/1/ReportServer"), (HttpMethod.Post, "upload/single"),
                     (HttpMethod.Post, "upload/multiple"), (HttpMethod.Post, "upload/abc"), (HttpMethod.Post, "upload/image") })
        {
            using var request = new HttpRequestMessage(method, path) { Content = method == HttpMethod.Post ? new StringContent("x") : null };
            using var response = await annahme.SendAsync(request);
            if (response.StatusCode != HttpStatusCode.Forbidden || await response.Content.ReadAsStringAsync() != Rights.Missing(Rights.Admin)) technical.Add($"{path}: {(int)response.StatusCode}");
        }
        using var report = await orga.GetAsync("__ssrsreport");
        checks.That("AC3", "Ohne Anmeldung antwortet jede Dateiadresse samt Dateinamen- und Parametervariante 401 ohne Datei; Berichte und Uploads antworten einem Konto ohne Verwaltungsrecht 403, mit Verwaltungsrecht gehen sie weiter",
            open.Count == 0 && technical.Count == 0 && report.StatusCode == HttpStatusCode.OK, $"{string.Join(", ", open)} | {string.Join(", ", technical)} | Orga {(int)report.StatusCode}");
    }

    // ---- E3, E4, AC4, AC5: Identity-Adressen ----

    public static async Task E3_NoGrantBeyondOwn(IServiceProvider services, AppBackend app, Checks checks)
    {
        await Stock.SeedMasterData(services);
        await Grants.SwitchOn(app);
        await Grants.Role(app, Grants.Kontenpflege, Rights.Admin);
        await Grants.Account(app, Grants.Verwalter, [Grants.Kontenpflege, "Tourteam"], [Stock.NordId]);
        var helfer = await Grants.Account(app, Grants.Helfer, ["Tourteam"]);
        var before = await Grants.Snapshot(app);

        using var client = await Grants.ClientOf(app, Grants.Verwalter);
        var body = new { Roles = new[] { new { Name = "Tourteam" }, new { Name = "Annahme" } }, CollectionTours = new[] { Stock.SuedId } };
        using var response = await client.PatchAsync($"{UsersPath}('{helfer}')", Grants.Json(body));
        var message = await Grants.MessageOf(response);
        checks.That("E3", "Die Antwort lehnt ab mit „Sie können nur Rechte vergeben, die Sie selbst haben: Abholungen erfassen, Abholungen suchen und lesen, Abholungen korrigieren, Sammeltour Tour Süd.“",
            response.StatusCode == HttpStatusCode.Forbidden && message == "Sie können nur Rechte vergeben, die Sie selbst haben: Abholungen erfassen, Abholungen suchen und lesen, Abholungen korrigieren, Sammeltour Tour Süd.",
            $"{(int)response.StatusCode} {message}");
        checks.That("E3", "helfer@beispiel.de hat weiter nur die Rolle Tourteam und keine Tour; der Bestand ist unverändert",
            (await Accounts.RolesOf(app, Grants.Helfer)).SequenceEqual(["Tourteam"]) && (await Grants.ToursOf(app, Grants.Helfer)).Count == 0 && await Grants.Snapshot(app) == before,
            string.Join(", ", await Accounts.RolesOf(app, Grants.Helfer)));

        await app.SignInUi(Grants.Helfer, Accounts.EntryOf(Grants.Helfer));
        try
        {
            await using var session = await UiSession.Start<RegistrationsForCollectionTour>(services, $"collection-tours/{Stock.SuedId}/registrations", signedIn: true);
            await session.WaitFor(() => session.Tree().ById("denied") is not null || session.PageShown<RegistrationsForCollectionTour>(), "Das Tourdetail antwortet");
            checks.That("E3", "Sein Tourdetail von Tour Süd zeigt „Kein Zugriff“ ohne Abholung",
                session.Tree().ById("denied")?.Text().Contains("Kein Zugriff", StringComparison.Ordinal) == true && !session.PageShown<RegistrationsForCollectionTour>(),
                session.Tree().ById("denied")?.Text());
        }
        finally
        {
            await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        }

        // Regel 3 auch in der Schreibweise mit Schrägstrich und beim Anlegen; Entziehen geht ohne Grenze; Tour Nord darf er vergeben.
        using var slash = await client.PatchAsync($"{UsersPath}/{helfer}", Grants.Json(body));
        using var create = await client.PostAsync(UsersPath, Grants.Json(new { Email = "neu-annahme@beispiel.de", Password = Accounts.NewEntry(), Roles = new[] { new { Name = "Annahme" } } }));
        using var own = await client.PatchAsync($"{UsersPath}('{helfer}')", Grants.Json(new { Roles = new[] { new { Name = "Tourteam" } }, CollectionTours = new[] { Stock.NordId } }));
        var nord = await Grants.ToursOf(app, Grants.Helfer);
        using var revoke = await client.PatchAsync($"{UsersPath}('{helfer}')", Grants.Json(new { Roles = Array.Empty<object>(), CollectionTours = Array.Empty<string>() }));
        checks.That("AC4", "Regel 3: Schrägstrich-Schreibweise und Anlegen mit fremden Rechten 403; Tour Nord, die er selbst erreicht, vergibt er; Entziehen geht ohne Grenze",
            slash.StatusCode == HttpStatusCode.Forbidden && await Grants.MessageOf(slash) == message && create.StatusCode == HttpStatusCode.Forbidden
            && await Accounts.Find(app, "neu-annahme@beispiel.de") is null && own.StatusCode == HttpStatusCode.NoContent && nord.SequenceEqual([Stock.NordId])
            && revoke.StatusCode == HttpStatusCode.NoContent && (await Accounts.RolesOf(app, Grants.Helfer)).Count == 0 && (await Grants.ToursOf(app, Grants.Helfer)).Count == 0,
            $"Schrägstrich={(int)slash.StatusCode}, anlegen={(int)create.StatusCode} {await Grants.MessageOf(create)}, Nord={(int)own.StatusCode}, entziehen={(int)revoke.StatusCode}");

        // Regel 1: ohne Verwaltungsrecht; Regel 4: Passwort eines Kontos mit Rechten, die der Handelnde nicht hat, und eines Verwaltungskontos.
        using var annahme = await Grants.ClientOf(app, Accounts.Annahme);
        using var noAdmin = await annahme.PatchAsync($"{UsersPath}('{helfer}')", Grants.Json(new { Roles = new[] { new { Name = "Annahme" } } }));
        var annahmeId = (await Accounts.Find(app, Accounts.Annahme))!.Id;
        var orgaId = (await Accounts.Find(app, Accounts.Orga))!.Id;
        using var foreignPassword = await client.PatchAsync($"{UsersPath}('{annahmeId}')", Grants.Json(new { Password = Accounts.NewEntry() }));
        using var adminPassword = await client.PatchAsync($"{UsersPath}('{orgaId}')", Grants.Json(new { Email = "orga-neu@beispiel.de" }));
        using var deleteForeign = await client.DeleteAsync($"{UsersPath}('{annahmeId}')");
        checks.That("AC4", "Regeln 1 und 4: ohne Verwaltungsrecht 403 „Ihrem Konto fehlt das Recht …“; Passwort, E-Mail und Löschen eines Kontos mit fremden Rechten oder mit Verwaltungsrecht 403; nichts geändert",
            noAdmin.StatusCode == HttpStatusCode.Forbidden && await Grants.MessageOf(noAdmin) == Rights.Missing(Rights.Admin)
            && foreignPassword.StatusCode == HttpStatusCode.Forbidden && await Grants.MessageOf(foreignPassword) == Rights.ForeignAccountCover
            && adminPassword.StatusCode == HttpStatusCode.Forbidden && await Grants.MessageOf(adminPassword) == Rights.AdminAccountSecret
            && deleteForeign.StatusCode == HttpStatusCode.Forbidden && await Accounts.CanSignIn(app, Accounts.Annahme, Accounts.EntryOf(Accounts.Annahme))
            && await Accounts.Find(app, Accounts.Orga) is not null,
            $"{(int)noAdmin.StatusCode} {await Grants.MessageOf(noAdmin)} | {(int)foreignPassword.StatusCode} | {(int)adminPassword.StatusCode} | {(int)deleteForeign.StatusCode}");
    }

    public static async Task E4_OwnAccountRefused(IServiceProvider services, AppBackend app, Checks checks)
    {
        await Grants.SwitchOn(app);
        await Grants.Role(app, Grants.Kontenpflege, Rights.Admin);
        var verwalter = await Grants.Account(app, Grants.Verwalter, [Grants.Kontenpflege]);
        var before = await Grants.Snapshot(app);
        using var client = await Grants.ClientOf(app, Grants.Verwalter);
        var body = Grants.Json(new { Roles = new[] { new { Name = Grants.Kontenpflege }, new { Name = "Orga" } } });
        using var response = await client.PatchAsync($"{UsersPath}('{verwalter}')", body);
        checks.That("E4", "Die Antwort ist 403 mit „Ihr eigenes Konto ändert ein anderes Konto mit Verwaltungsrecht.“; der Bestand ist unverändert",
            response.StatusCode == HttpStatusCode.Forbidden && await Grants.MessageOf(response) == Rights.OwnAccount && await Grants.Snapshot(app) == before,
            $"{(int)response.StatusCode} {await Grants.MessageOf(response)}");

        using var list = await client.GetAsync($"{UsersPath}?$expand=Roles");
        var accounts = System.Text.Json.JsonDocument.Parse(await list.Content.ReadAsStringAsync()).RootElement.GetProperty("value").EnumerateArray().ToList();
        var mine = accounts.Single(a => a.GetProperty("UserName").GetString() == Grants.Verwalter);
        var expected = new[] { "CollectionTours", "Email", "EmailConfirmed", "Id", "LockoutEnd", "Roles", "UserName" };
        checks.That("E4", "GET /odata/Identity/ApplicationUsers?$expand=Roles zeigt verwalter@beispiel.de weiter nur mit Kontenpflege, je Konto nur Id, UserName, Email, EmailConfirmed, LockoutEnd, Rollen und Sammeltouren",
            list.StatusCode == HttpStatusCode.OK && mine.GetProperty("Roles").EnumerateArray().Select(r => r.GetProperty("Name").GetString()).SequenceEqual([Grants.Kontenpflege])
            && accounts.Count >= 5 && accounts.All(a => Grants.FieldsOf(a).SequenceEqual(expected))
            && accounts.All(a => a.GetProperty("Roles").EnumerateArray().All(r => Grants.FieldsOf(r).SequenceEqual(["Id", "Name"]))),
            string.Join(" | ", accounts.Select(a => string.Join(",", Grants.FieldsOf(a)))));
        using var stamp = await client.GetAsync($"{UsersPath}?$expand=Roles&$select=SecurityStamp");
        checks.That("E4", "Dieselbe Liste mit $select=SecurityStamp antwortet 400", stamp.StatusCode == HttpStatusCode.BadRequest && !(await stamp.Content.ReadAsStringAsync()).Contains("beispiel.de"), $"{(int)stamp.StatusCode}");

        // AC4: auch Löschen und E-Mail des eigenen Kontos in beiden Schreibweisen 403.
        using var ownDelete = await client.DeleteAsync($"{UsersPath}/{verwalter}");
        using var ownEmail = await client.PatchAsync($"{UsersPath}/{verwalter}", Grants.Json(new { Email = "verwalter-neu@beispiel.de" }));
        checks.That("AC4", "Regel 2: Auch Löschen und E-Mail des eigenen Kontos über die Schrägstrich-Schreibweise antworten 403 mit derselben Meldung; der Bestand ist unverändert",
            ownDelete.StatusCode == HttpStatusCode.Forbidden && await Grants.MessageOf(ownDelete) == Rights.OwnAccount && ownEmail.StatusCode == HttpStatusCode.Forbidden
            && await Grants.Snapshot(app) == before, $"{(int)ownDelete.StatusCode} {(int)ownEmail.StatusCode}");

        // AC5: andere Erweiterungen und Felder antworten 400, auch an den Rollen; Rollen nur mit Id und Name.
        var probes = new List<string>();
        foreach (var (path, status) in new (string, HttpStatusCode)[]
        {
            ($"{UsersPath}?$orderby=SecurityStamp", HttpStatusCode.BadRequest), ($"{RolesPath}?$orderby=ConcurrencyStamp desc", HttpStatusCode.BadRequest),
            ($"{UsersPath}?$skip=-1", HttpStatusCode.BadRequest), ($"{RolesPath}?$top=1&$top=2", HttpStatusCode.BadRequest),
            ($"{UsersPath}?$select=PasswordHash", HttpStatusCode.BadRequest), ($"{UsersPath}?$expand=Claims", HttpStatusCode.BadRequest),
            ($"{UsersPath}?$filter=SecurityStamp ne null", HttpStatusCode.BadRequest), ($"{UsersPath}('{verwalter}')?$select=SecurityStamp", HttpStatusCode.BadRequest),
            ($"{UsersPath}/{verwalter}?$select=ConcurrencyStamp", HttpStatusCode.BadRequest), ($"{RolesPath}?$expand=Users", HttpStatusCode.BadRequest),
            ($"{RolesPath}?$select=ConcurrencyStamp", HttpStatusCode.BadRequest), ($"{UsersPath}?$select=Email,LockoutEnd", HttpStatusCode.OK), (RolesPath, HttpStatusCode.OK)
        })
        {
            using var probe = await client.GetAsync(path);
            var text = await probe.Content.ReadAsStringAsync();
            if (probe.StatusCode != status || text.Contains("SecurityStamp") || text.Contains("PasswordHash") || text.Contains("ConcurrencyStamp") || text.Contains("NormalizedName"))
                probes.Add($"{path}: {(int)probe.StatusCode}");
        }
        foreach (var (path, field) in new[] { (UsersPath, "Email"), (RolesPath, "Name") })
        {
            async Task<string?[]> ReadValues(string url)
            {
                using var response = await client.GetAsync(url);
                if (!response.IsSuccessStatusCode) return [];
                using var doc = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return doc.RootElement.GetProperty("value").EnumerateArray().Select(row => row.GetProperty(field).GetString()).ToArray();
            }

            var all = await ReadValues(path);
            var page = await ReadValues($"{path}?$select={field}&$orderby={field} desc,Id&$skip=1&$top=2");
            checks.That("AC5", $"Sortierung und Seitenabruf für {path} mit erlaubten Feldern",
                page.Length == 2 && page.SequenceEqual(all.OrderDescending().Skip(1).Take(2)), string.Join(", ", page));
        }
        using var roles = await client.GetAsync(RolesPath);
        var roleFields = System.Text.Json.JsonDocument.Parse(await roles.Content.ReadAsStringAsync()).RootElement.GetProperty("value").EnumerateArray().Select(Grants.FieldsOf).ToList();
        checks.That("AC5", "Andere Erweiterungen oder Felder in $expand, $select oder $filter antworten 400, an Konten und Rollen; die Rollenliste liefert je Rolle nur Id und Name",
            probes.Count == 0 && roleFields.Count >= 4 && roleFields.All(f => f.SequenceEqual(["Id", "Name"])), string.Join(" | ", probes));

        await app.SignInUi(Grants.Verwalter, Accounts.EntryOf(Grants.Verwalter));
        await using (var edit = await Users.OpenEdit(services, Grants.Verwalter))
        {
            var initial = await Grants.Snapshot(app);
            await edit.AskDelete(edit.Tree().ById("delete-user")!);
            await edit.Answer("confirm-ok", () => edit.StatusLines().Count > 0);
            checks.That("AC4", "Regel 2 im Formular: Nach Bestätigung bleibt das eigene Konto unverändert und die genaue Ablehnung erscheint",
                edit.StatusLines().SequenceEqual([Rights.OwnAccount]) && await Grants.Snapshot(app) == initial
                && edit.Errors.Count == 0, string.Join(" | ", edit.StatusLines()) + edit.ErrorText);
        }

        await using var roleList = await RoleList.Open(services);
        var revoked = await Accounts.Identity(app, async (_, manager) =>
        {
            var role = await manager.FindByNameAsync(Grants.Kontenpflege);
            return (await manager.RemoveClaimAsync(role!, new Claim(Rights.ClaimType, Rights.Admin))).Succeeded;
        });
        const string proposed = "Tourassistenz";
        await RoleList.Create(roleList, proposed);
        var alert = roleList.Tree().ById("save-error");
        checks.That("AC4", "Regel 1 im offenen Rollenformular: Nach Entzug steht der fehlende Zugriff am Formular, der Name bleibt erhalten und keine Rolle entsteht",
            revoked && alert?.Text().Trim() == Rights.Missing(Rights.Admin) && alert.Attr("role") == "alert"
            && roleList.Value("RoleName") == proposed && !(await Accounts.RoleNames(app)).Contains(proposed)
            && roleList.Js.LastFocus == "save-error" && roleList.Errors.Count == 0, $"{alert?.Text()} {roleList.ErrorText}");
    }

    public static async Task E2_AccountWithoutRights(IServiceProvider services, AppBackend app, Checks checks)
    {
        await Grants.SwitchOn(app);

        // Gegeben: neu@beispiel.de registriert sich selbst über „Konto registrieren“ und bestätigt über den Link der E-Mail.
        var entry = Accounts.NewEntryFor(Grants.Neu);
        var mailsBefore = Store.Mailbox!.Messages.Count;
        await using (var register = await UiSession.Start<RegisterApplicationUser>(services, "application-user/register"))
        {
            await register.Type("email", Grants.Neu);
            await register.Type("password", entry);
            await register.Type("confirm", entry);
            await register.SubmitForm("Registrieren");
            await register.WaitFor(() => register.Nav.Navigations.Count > 0 || register.Alert() is not null, "Die Registrierung endet");
            checks.That("E2", "Gegeben: neu@beispiel.de registriert sich selbst über die Seite „Konto registrieren“; das Konto entsteht ohne Rolle und noch unbestätigt",
                register.Alert() is null && await Accounts.Find(app, Grants.Neu) is { EmailConfirmed: false } && (await Accounts.RolesOf(app, Grants.Neu)).Count == 0 && register.Errors.Count == 0,
                $"Meldung={register.Alert()} {register.ErrorText}");
        }
        var mail = Store.Mailbox.Messages.Skip(mailsBefore).Single(m => m.To.SequenceEqual([Grants.Neu]));
        var link = WebUtility.HtmlDecode(Regex.Match(mail.Body, "href=\"([^\"]+)\"").Groups[1].Value);
        using (var guest = app.Client())
        using (var confirmed = await guest.GetAsync(link))
        {
            checks.That("E2", "Der Bestätigungslink aus der E-Mail bestätigt das selbst registrierte Konto",
                confirmed.StatusCode == HttpStatusCode.Redirect && await Accounts.Find(app, Grants.Neu) is { EmailConfirmed: true }, $"{(int)confirmed.StatusCode} {AppBackend.LocationOf(confirmed)}");
        }

        var neu = (await Accounts.Find(app, Grants.Neu))!.Id;
        var access = await Grants.AccessOf(app, Grants.Neu);
        checks.That("E2", "Gegeben: Rollenrechte sind eingeschaltet; neu@beispiel.de hat keine Rolle und kein Fachrecht; orga@beispiel.de hat Orga",
            access is { Active: true, HasAnyRight: false } && (await Accounts.RolesOf(app, Grants.Neu)).Count == 0 && (await Accounts.RolesOf(app, Accounts.Orga)).SequenceEqual(["Orga"]), $"{access.Grants.Count}");

        await app.SignInUi(Grants.Neu, Accounts.EntryOf(Grants.Neu));
        try
        {
            await using var session = await UiSession.Start<ChristmasTreeManager.Components.Pages.Index>(services, string.Empty, signedIn: true);
            await session.WaitFor(() => session.Tree().ById("no-rights") is not null, "Start zeigt den Hinweis");
            var start = session.PageNode<ChristmasTreeManager.Components.Pages.Index>();
            var menu = session.Tree().ById("account-menu")!.All(n => n.Name is "a" or "button").Select(n => n.Text().Trim()).ToList();
            var nav = session.Tree().All(n => n.HasClass("ctm-nav-link") || n.HasClass("ctm-side-cta") || n.HasClass("ctm-top-cta")).Select(n => n.Text().Trim()).ToList();
            var tabs = session.Tree().All(n => n.Name == "nav" && n.HasClass("ctm-tabbar")).Single().All(n => n.Name == "a").Select(n => n.Text().Trim()).ToList();
            checks.That("E2", "Start bestätigt die Anmeldung ohne Fachrechte, das Menü zeigt nur „Profil“ und „Abmelden“",
                session.Tree().ById("no-rights")?.Text().Trim() == Rights.NoRights && Regex.Replace(start.Text(), @"\s+", string.Empty) == Regex.Replace($"Anmeldung erfolgreich{Rights.NoRights}", @"\s+", string.Empty)
                && start.All(n => n.Name is "a" or "button" or "table").Count() == 0 && menu.SequenceEqual(["Profil", "Abmelden"]) && nav.Count == 0 && tabs.Count == 0 && session.Errors.Count == 0,
                $"Start=„{Regex.Replace(start.Text(), @"\s+", " ").Trim()}“ Menü=[{string.Join(", ", menu)}] Navigation=[{string.Join(", ", nav)}] unten=[{string.Join(", ", tabs)}] {session.ErrorText}");

            // Das Profil ändert das Passwort wie heute: das Formular der Profilseite, mit dem Cookie des Kontos.
            var changed = Accounts.NewEntry();
            await using (var profile = await UiSession.Start<Profile>(services, "profile", signedIn: true))
            {
                await profile.WaitFor(() => profile.Tree().All(n => n.Name == "form").Any(), "Die Profilseite ist geladen");
                await profile.Type("oldPassword", Accounts.EntryOf(Grants.Neu));
                await profile.Type("newPassword", changed);
                await profile.Type("confirmPassword", changed);
                await profile.SubmitForm("Passwort ändern");
                await profile.WaitFor(() => profile.StatusLines().Count > 0 || profile.Alert() is not null, "Der Passwortwechsel endet");
                checks.That("E2", "Das Profil ändert das Passwort wie heute: „Passwort geändert.“; Anmeldung mit dem neuen gelingt, mit dem alten nicht",
                    profile.StatusLines().SequenceEqual(["Passwort geändert."]) && profile.Alert() is null && profile.Errors.Count == 0
                    && await Accounts.CanSignIn(app, Grants.Neu, changed) && !await Accounts.CanSignIn(app, Grants.Neu, Accounts.EntryOf(Grants.Neu)),
                    $"Status=[{string.Join(" | ", profile.StatusLines())}] Meldung={profile.Alert()} {profile.ErrorText}");
            }
            using var client = app.Client((await app.SignIn(Grants.Neu, changed)).Cookie);
            using var self = await client.GetAsync($"{UsersPath}('{neu}')?$expand=Roles");
            var account = System.Text.Json.JsonDocument.Parse(await self.Content.ReadAsStringAsync()).RootElement;
            checks.That("E2", "GET /odata/Identity/ApplicationUsers('<Id von neu@beispiel.de>')?$expand=Roles liefert 200 nur mit Id, UserName, Email, EmailConfirmed und einer leeren Rollenliste",
                self.StatusCode == HttpStatusCode.OK && Grants.FieldsOf(account).SequenceEqual(["Email", "EmailConfirmed", "Id", "Roles", "UserName"]) && account.GetProperty("Roles").GetArrayLength() == 0
                && account.GetProperty("Id").GetString() == neu && account.GetProperty("UserName").GetString() == Grants.Neu, string.Join(",", Grants.FieldsOf(account)));
            var orga = (await Accounts.Find(app, Accounts.Orga))!.Id;
            using var foreign = await client.GetAsync($"{UsersPath}('{orga}')?$expand=Roles");
            using var stamp = await client.GetAsync($"{UsersPath}('{neu}')?$select=SecurityStamp");
            checks.That("E2", "Für orga@beispiel.de liefert die Adresse 403, für das eigene Konto mit $select=SecurityStamp 400",
                foreign.StatusCode == HttpStatusCode.Forbidden && !(await foreign.Content.ReadAsStringAsync()).Contains(Accounts.Orga) && stamp.StatusCode == HttpStatusCode.BadRequest,
                $"{(int)foreign.StatusCode} {(int)stamp.StatusCode}");

            // AC5: dieselben Grenzen in der Schrägstrich-Schreibweise, an der Liste und an den Rollen.
            using var selfSlash = await client.GetAsync($"{UsersPath}/{neu}?$expand=Roles");
            using var foreignSlash = await client.GetAsync($"{UsersPath}/{orga}");
            using var all = await client.GetAsync(UsersPath);
            using var roles = await client.GetAsync(RolesPath);
            using var upload = await client.PostAsync("upload/image", new StringContent("x"));
            checks.That("AC5", "Eigenes Konto auch mit Schrägstrich 200 mit denselben Feldern; fremdes Konto, Benutzerliste und Rollenliste ohne Verwaltungsrecht 403; Upload 403",
                selfSlash.StatusCode == HttpStatusCode.OK && Grants.FieldsOf(System.Text.Json.JsonDocument.Parse(await selfSlash.Content.ReadAsStringAsync()).RootElement).SequenceEqual(["Email", "EmailConfirmed", "Id", "Roles", "UserName"])
                && foreignSlash.StatusCode == HttpStatusCode.Forbidden && all.StatusCode == HttpStatusCode.Forbidden && roles.StatusCode == HttpStatusCode.Forbidden && upload.StatusCode == HttpStatusCode.Forbidden,
                $"{(int)selfSlash.StatusCode} {(int)foreignSlash.StatusCode} {(int)all.StatusCode} {(int)roles.StatusCode} {(int)upload.StatusCode}");

            // Verwaltungsseiten zeigen „Kein Zugriff“ statt der Liste.
            await using var users = await UiSession.Start<ApplicationUsers>(services, "application-users", signedIn: true);
            await users.WaitFor(() => users.Tree().ById("denied") is not null, "Kein Zugriff");
            checks.That("AC5", "Die Benutzerliste zeigt ohne Verwaltungsrecht „Kein Zugriff. Ihrem Konto fehlt das Recht „Benutzer, Rollen und Rechte verwalten“. Bitte wenden Sie sich an die Orga.“ und kein Konto",
                users.Tree().ById("denied")!.All(n => n.Name == "p").Single().Text().Trim() == Rights.Denied(Rights.Missing(Rights.Admin)) && !users.PageShown<ApplicationUsers>(), users.Tree().ById("denied")!.Text());
        }
        finally
        {
            await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        }
    }

    // ---- AC3, AC4, AC5: eingebautes Konto, Rollenanlage, Rollenseite, Anmeldestatus und Entwickleranmeldung ----

    public static async Task AC4_BuiltInAccountAndRoleWrites(IServiceProvider services, AppBackend app, Checks checks)
    {
        await Grants.SwitchOn(app);
        await Grants.AddRoles(app, Accounts.SuperUser, "Orga");
        using var orga = await Grants.ClientOf(app, Accounts.Orga);

        // Rollenanlage: ohne Verwaltungsrecht 403 ohne Rolle; mit Recht wartet sie auf die gemeinsame Sperre der Verwaltungsänderungen.
        using var annahme = await Grants.ClientOf(app, Accounts.Annahme);
        using var refused = await annahme.PostAsync(RolesPath, Grants.Json(new { Name = "Ohne Recht angelegt" }));
        await AccountAdministration.Gate.WaitAsync();
        Task<HttpResponseMessage> pending;
        bool waited;
        try
        {
            pending = orga.PostAsync(RolesPath, Grants.Json(new { Id = "kasse-pilot", Name = "Kasse" }));
            waited = await Task.WhenAny(pending, Task.Delay(TimeSpan.FromMilliseconds(500))) != pending && !(await Accounts.RoleNames(app)).Contains("Kasse");
        }
        finally
        {
            AccountAdministration.Gate.Release();
        }
        using var created = await pending;
        using var duplicate = await orga.PostAsync(RolesPath, Grants.Json(new { Id = "kasse-pilot", Name = "Andere Kasse" }));
        checks.That("AC4", "Rollenanlage übernimmt eine freie ID, liefert Location und weist die doppelte ID ab",
            created.Headers.Location?.OriginalString == $"/{RolesPath}('kasse-pilot')" && duplicate.StatusCode == HttpStatusCode.BadRequest
            && !(await Accounts.RoleNames(app)).Contains("Andere Kasse"), $"{created.Headers.Location} / {duplicate.StatusCode}");
        checks.That("AC4", "Rollenanlage: ohne Verwaltungsrecht 403 und keine Rolle; mit Verwaltungsrecht unter derselben Sperre und Transaktion wie jede Verwaltungsänderung, die neue Rolle ohne Recht",
            refused.StatusCode == HttpStatusCode.Forbidden && await Grants.MessageOf(refused) == Rights.Missing(Rights.Admin) && !(await Accounts.RoleNames(app)).Contains("Ohne Recht angelegt")
            && waited && created.StatusCode == HttpStatusCode.Created && (await Grants.Claims(app))["Kasse"].Count == 0,
            $"ohne Recht {(int)refused.StatusCode}; gewartet={waited}; angelegt {(int)created.StatusCode}");

        const string address = "location-test@beispiel.de";
        using var added = await orga.PostAsync(UsersPath, Grants.Json(new { Email = address, Password = Accounts.NewEntry() }));
        var addedId = (await Accounts.Find(app, address))?.Id;
        checks.That("AC4", "Kontoanlage liefert die Adresse des gespeicherten Kontos",
            added.StatusCode == HttpStatusCode.Created && addedId is not null && added.Headers.Location?.OriginalString == $"/{UsersPath}('{addedId}')",
            $"{added.StatusCode} / {added.Headers.Location}");

        // Die Rollenseite nennt den Grund, wenn das Löschen der letzten Verwaltungsrolle abgelehnt wird.
        var before = await Grants.Snapshot(app);
        await using (var list = await RoleList.Open(services))
        {
            await list.AskDelete(RoleList.DeleteButton(list, "Orga"));
            await list.Answer("confirm-ok", () => list.StatusLines().Count > 0);
            checks.That("AC4", "Rollenseite: Das Löschen der Rolle Orga zeigt „Danach hätte kein nutzbares Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert.“; die Rolle bleibt",
                list.StatusLines().SequenceEqual([Rights.LastAdmin]) && list.StatusKindShown() == "error" && (await Accounts.RoleNames(app)).Contains("Orga")
                && await Grants.Snapshot(app) == before && list.Errors.Count == 0, $"[{string.Join(" | ", list.StatusLines())}] {list.ErrorText}");
        }

        // Der Anmeldestatus nennt Name und Rollen, aber nie den Sicherheitsstempel.
        var stamp = await Accounts.Identity(app, async (users, _) => await users.GetSecurityStampAsync((await users.FindByNameAsync(Accounts.Orga))!));
        using var state = await orga.PostAsync("Account/CurrentUser", null);
        var stateBody = await state.Content.ReadAsStringAsync();
        checks.That("AC5", "Account/CurrentUser liefert Anmeldung, Name und Konto-Id, aber weder den Claim noch den Wert des Sicherheitsstempels",
            state.StatusCode == HttpStatusCode.OK && stateBody.Contains(Accounts.Orga, StringComparison.Ordinal) && stateBody.Contains(ClaimTypes.NameIdentifier, StringComparison.Ordinal)
            && !stateBody.Contains("SecurityStamp", StringComparison.OrdinalIgnoreCase) && !stateBody.Contains(stamp!, StringComparison.Ordinal), stateBody);

        // Die Entwickleranmeldung erreicht die technischen Adressen nur bei eingeschalteten Rollenrechten.
        var none = new Dictionary<string, string>();
        var tours = new HashSet<string>();
        checks.That("AC3", "Entwickleranmeldung: technische Adressen vor dem Einschalten und nach einem Abbruch gesperrt, danach erlaubt",
            !ChristmasTreeManager.Services.Access.Of(false, true, null, "admin", none, tours).MayUseTechnical
            && ChristmasTreeManager.Services.Access.Of(true, true, null, "admin", none, tours).MayUseTechnical, "MayUseTechnical");

        // Das eingebaute Konto behält seinen Anmeldenamen, auch wenn seine E-Mail geändert wird, und bekommt so kein Fachrecht.
        var superUserId = (await Accounts.Find(app, Accounts.SuperUser))!.Id;
        using var email = await orga.PatchAsync($"{UsersPath}('{superUserId}')", Grants.Json(new { Email = "super@beispiel.de", Roles = new[] { new { Name = "Orga" } } }));
        var stored = await Accounts.Identity(app, async (users, _) => await users.FindByIdAsync(superUserId));
        var superRoles = await Accounts.Identity(app, async (users, _) => (await users.GetRolesAsync((await users.FindByIdAsync(superUserId))!)).ToList());
        await using var accessScope = app.Services.CreateAsyncScope();
        var superAccess = await accessScope.ServiceProvider.GetRequiredService<AccessService>().ForAsync(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, superUserId), new Claim(ClaimTypes.Name, stored?.UserName ?? string.Empty)], "Pilot")));
        checks.That("AC4", "SuperUser ohne Fachrecht auch nach einer Änderung seiner E-Mail: Der Anmeldename bleibt „SuperUser“, die Rolle Orga bleibt, kein Recht wirkt",
            email.StatusCode == HttpStatusCode.NoContent && stored is { UserName: Accounts.SuperUser, Email: "super@beispiel.de" }
            && superRoles.SequenceEqual(["Orga"]) && superAccess is { Active: true, HasAnyRight: false },
            $"{(int)email.StatusCode} {await Grants.MessageOf(email)} Name={stored?.UserName} Rechte={superAccess.Grants.Count}");
    }

    /// <summary>
    /// Regel 5 auch für die Entwickleranmeldung: Ist nur noch ein Rollenrecht gespeichert, das Verwaltungsrecht, weist der
    /// Dienst die leere Auswahl ab. Sonst wäre danach kein Rollenrecht mehr gespeichert und die Prüfung aus.
    /// </summary>
    public static async Task AC4_DeveloperKeepsLastRight(IServiceProvider services, AppBackend app, Checks checks)
    {
        await Grants.SwitchOn(app);
        var kontenpflege = await Grants.Role(app, Grants.Kontenpflege, Rights.Admin);
        await Grants.Account(app, Grants.Verwalter, [Grants.Kontenpflege]);
        // Alle übrigen Rollenrechte entfernen: Das Verwaltungsrecht der Kontenpflege ist das letzte gespeicherte.
        await Accounts.Identity(app, async (_, roles) =>
        {
            foreach (var role in roles.Roles.ToList())
            {
                if (role.Id == kontenpflege) continue;
                foreach (var claim in (await roles.GetClaimsAsync(role)).Where(c => c.Type == Rights.ClaimType)) await roles.RemoveClaimAsync(role, claim);
            }
            return 0;
        });
        var before = await Grants.Snapshot(app);

        var developer = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin"), new Claim(Rights.DeveloperClaimType, "admin")], "Pilot"));
        var decider = new AccessService(app.Services.GetRequiredService<IServiceScopeFactory>(), new DeveloperServices(developer));
        var acting = await decider.CurrentAsync();
        var administration = new AccountAdministration(app.Services.GetRequiredService<IServiceScopeFactory>(), decider, app.Services.GetRequiredService<IConfiguration>());
        var outcome = await administration.SaveRoleRightsAsync(kontenpflege, new Dictionary<string, string>());
        var after = await Grants.Snapshot(app);
        var annahme = await Grants.AccessOf(app, Accounts.Annahme);
        checks.That("AC4", "Entwickleranmeldung, nur noch „Benutzer, Rollen und Rechte verwalten“ gespeichert: Die leere Auswahl wird mit der Meldung von Regel 5 abgewiesen, nichts ändert sich, die Prüfung bleibt eingeschaltet",
            acting is { Developer: true, Active: true } && !outcome.Ok && outcome.Message == Rights.LastAdmin && after == before
            && await Grants.RightCount(app, Grants.Kontenpflege) == 1 && annahme.Active && !annahme.Has(Rights.PickupsRead),
            $"{outcome.Status} {outcome.Message}; gleich={after == before}; Annahme aktiv={annahme.Active}");
    }

    /// <summary>Die Dienste einer Anfrage mit der Entwickleranmeldung in der Entwicklungsumgebung, für den Entscheider.</summary>
    private sealed class DeveloperServices(ClaimsPrincipal principal) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IHttpContextAccessor) ? new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = principal } }
            : serviceType == typeof(IHostEnvironment) ? new DevelopmentEnvironment()
            : null;
    }

    private sealed class DevelopmentEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "ChristmasTreeManager";
        public string ContentRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    /// <summary>AC5: der Katalog genau wie spezifiziert.</summary>
    public static void Catalog(Checks checks)
    {
        var expected = new (string Id, string Label, string Group)[]
        {
            ("abholungen.erfassen", "Abholungen erfassen", "abholungen"), ("abholungen.lesen", "Abholungen suchen und lesen", "abholungen"),
            ("abholungen.aendern", "Abholungen korrigieren", "abholungen"), ("abholungen.loeschen", "Abholungen löschen", "abholungen"),
            ("abholungen.exportieren", "Abholungen als Datei ausgeben", "abholungen"), ("geld.paypal", "PayPal-Zahlungen importieren", "geld"), ("geld.kennzahlen", "Einnahmen und Spenden sehen", "geld"),
            ("sammlung.lesen", "Sammeltouren lesen", "sammlung"), ("sammlung.ausdruck", "Tour als PDF ausdrucken", "sammlung"),
            ("sammlung.exportieren", "Sammellisten als Datei ausgeben", "sammlung"), ("sammlung.einsatz", "Abholstatus im Einsatz ändern", "sammlung"), ("sammlung.pflegen", "Sammeltouren pflegen", "sammlung"),
            ("zettel.lesen", "Zettelverteilung lesen und ausgeben", "zettel"), ("zettel.pflegen", "Zettelverteilung pflegen", "zettel"),
            ("strassen.lesen", "Straßen lesen und ausgeben", "strassen"), ("strassen.pflegen", "Straßen pflegen", "strassen"),
            ("annahmestellen.lesen", "Annahmestellen lesen und ausgeben", "annahmestellen"), ("annahmestellen.pflegen", "Annahmestellen pflegen", "annahmestellen"),
            ("verwaltung.konten", "Benutzer, Rollen und Rechte verwalten", "verwaltung")
        };
        checks.That("AC5", "Der Katalog hat genau die 19 Rechte mit Kennung, Bezeichnung und Bereich; nur die Sammlungsrechte lesen, PDF, Dateien und Einsatz haben einen Umfang; nur die Verwaltung ist privilegiert",
            Rights.Catalog.Select(r => (r.Id, r.Label, r.Group)).SequenceEqual(expected)
            && Rights.Catalog.Where(r => r.Scoped).Select(r => r.Id).SequenceEqual(["sammlung.lesen", "sammlung.ausdruck", "sammlung.exportieren", "sammlung.einsatz"])
            && Rights.Catalog.Where(r => r.Privileged).Select(r => r.Id).SequenceEqual(["verwaltung.konten"]),
            string.Join(", ", Rights.Catalog.Select(r => r.Id)));
        checks.That("AC5", "Die drei Profilaktionen „Eigenes Profil lesen“, „Eigenes Passwort ändern“ und „Abmelden“ hat jedes Konto; sie stehen nicht im Editor",
            Rights.ProfileActions.Select(a => (a.Id, a.Label)).SequenceEqual([("konto.profil", "Eigenes Profil lesen"), ("konto.passwort", "Eigenes Passwort ändern"), ("konto.abmelden", "Abmelden")])
            && Rights.ProfileActions.All(a => Rights.Find(a.Id) is null), string.Join(", ", Rights.ProfileActions.Select(a => a.Id)));
        checks.That("AC6", "Die Startbelegung: Orga alle 19 Rechte mit „Alle Touren“, Annahme erfassen, lesen und korrigieren, Tourteam Sammeltouren lesen, Einsatz und PDF mit „Zugeordnete Touren“",
            Rights.Templates.Select(t => t.Template).SequenceEqual(["Orga", "Annahme", "Tourteam"])
            && Rights.Templates[0].Grants.Count == 19 && Rights.Templates[0].Grants.Values.All(v => v == Rights.AllTours)
            && Rights.Templates[1].Grants.Keys.Order().SequenceEqual(["abholungen.aendern", "abholungen.erfassen", "abholungen.lesen"])
            && Rights.Templates[2].Grants.OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Value}").SequenceEqual(["sammlung.ausdruck:zugeordnet", "sammlung.einsatz:zugeordnet", "sammlung.lesen:zugeordnet"]), "Startbelegung");
    }

    // ---- Vor dem Einschalten: Gleichbehandlung, kein Editor, Technik gesperrt; alle Abbruchgründe ----

    public static async Task BeforeSwitchOn(IServiceProvider services, AppBackend app, Checks checks)
    {
        var before = await Grants.Snapshot(app);
        var orga = await Grants.RoleId(app, "Orga");
        await using (var list = await RoleList.Open(services))
        {
            checks.That("AC4", "Vor dem Einschalten: Die Rollenliste nennt „Rollenrechte sind nicht eingeschaltet: …“ mit allen Gründen und hat weder Spalte noch Knopf „Rechte“",
                list.Tree().ById("role-note")?.Text().Trim() == RoleList.Note && !list.Tree().All(n => n.Name == "th" && n.Text().Trim() == "Rechte").Any()
                && !list.Tree().All(n => n.Name == "a" && n.Text().Trim() == "Rechte").Any(), list.Tree().ById("role-note")?.Text());
        }
        await using (var session = await Editor.Open(services, orga))
        {
            await using var scope = services.CreateAsyncScope();
            var saved = await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SaveRoleRightsAsync(orga, new Dictionary<string, string> { [Rights.Admin] = Rights.AllTours });
            checks.That("AC4", "Vor dem Einschalten zeigt /application-role/{Id}/rights keinen Editor; Speichern im Dienst wird abgelehnt, und kein Rollenrecht entsteht",
                session.Tree().ById("rights-form") is null && session.Tree().ById("denied")!.Text().Contains(Rights.NotActivePrefix, StringComparison.Ordinal)
                && !saved.Ok && saved.Message.StartsWith(Rights.NotActivePrefix, StringComparison.Ordinal) && await Grants.Snapshot(app) == before, $"{saved.Message}");
        }
        using var annahme = await Grants.ClientOf(app, Accounts.Annahme);
        using var guest = app.Client();
        using var report = await annahme.GetAsync("__ssrsreport?url=http://127.0.0.1:1/");
        using var proxy = await annahme.GetAsync("ssrsproxy/http/127.0.0.1/1/ReportServer");
        using var guestUpload = await guest.PostAsync("upload/single", new StringContent("x"));
        using var users = await annahme.GetAsync($"{UsersPath}?$expand=Roles");
        checks.That("AC4", "Vor dem Einschalten: Berichte und Uploads antworten jedem angemeldeten Konto 403 mit dem Hinweis, ohne Anmeldung 401; die Benutzerverwaltung gilt wie heute für jedes Konto",
            report.StatusCode == HttpStatusCode.Forbidden && await report.Content.ReadAsStringAsync() == Rights.TechnicalLocked && proxy.StatusCode == HttpStatusCode.Forbidden
            && guestUpload.StatusCode == HttpStatusCode.Unauthorized && users.StatusCode == HttpStatusCode.OK, $"{(int)report.StatusCode} {(int)proxy.StatusCode} {(int)guestUpload.StatusCode} {(int)users.StatusCode}");

        // Jeder Abbruchgrund einzeln und alle zusammen: Meldung, Log, nichts geschrieben.
        await Grants.Account(app, "unbestaetigt@beispiel.de", ["Orga"]);
        await Accounts.Identity(app, async (users, _) => { var u = (await users.FindByNameAsync("unbestaetigt@beispiel.de"))!; u.EmailConfirmed = false; await users.UpdateAsync(u); return 0; });
        await Accounts.Identity(app, async (users, _) => { var u = new ApplicationUser { UserName = "ohne-passwort@beispiel.de", Email = "ohne-passwort@beispiel.de", EmailConfirmed = true }; await users.CreateAsync(u); await users.AddToRoleAsync(u, "Orga"); return 0; });
        await Grants.Account(app, "gesperrt@beispiel.de", ["Orga"]);
        await Grants.Lock(app, "gesperrt@beispiel.de");
        before = await Grants.Snapshot(app);
        var cases = new (string Name, RightsSettings Settings, string Expected)[]
        {
            ("ohne Verwaltungskonto", Grants.SettingsOf(admin: null), "Es ist kein Verwaltungskonto eingetragen."),
            ("Konto fehlt", Grants.SettingsOf(admin: "fehlt@beispiel.de"), "Das Verwaltungskonto fehlt@beispiel.de gibt es nicht."),
            ("SuperUser", Grants.SettingsOf(admin: Accounts.SuperUser), "Das Konto „SuperUser“ kann nicht Verwaltungskonto sein."),
            ("unbestätigt", Grants.SettingsOf(admin: "unbestaetigt@beispiel.de"), "Das Verwaltungskonto unbestaetigt@beispiel.de hat keine bestätigte E-Mail."),
            ("ohne Passwort", Grants.SettingsOf(admin: "ohne-passwort@beispiel.de"), "Das Verwaltungskonto ohne-passwort@beispiel.de hat kein Passwort."),
            ("gesperrt", Grants.SettingsOf(admin: "gesperrt@beispiel.de"), "Das Verwaltungskonto gesperrt@beispiel.de ist gesperrt."),
            ("ohne Orga-Rolle", Grants.SettingsOf(admin: Accounts.Annahme), "Das Verwaltungskonto annahme@beispiel.de hat die Rolle „Orga“ nicht."),
            ("Vorlage Orga fehlt", Grants.SettingsOf(orga: null), "Für die Vorlage Orga ist keine Rolle eingetragen."),
            ("Vorlage Annahme fehlt", Grants.SettingsOf(annahme: null), "Für die Vorlage Annahme ist keine Rolle eingetragen."),
            ("Vorlage Tourteam fehlt", Grants.SettingsOf(tourteam: null), "Für die Vorlage Tourteam ist keine Rolle eingetragen."),
            ("Rolle doppelt", Grants.SettingsOf(tourteam: "Annahme"), "Eine Rolle ist mehreren Vorlagen zugeordnet."),
            ("alle zusammen", Grants.SettingsOf(admin: "gesperrt@beispiel.de", annahme: "Orga", tourteam: null),
                "Das Verwaltungskonto gesperrt@beispiel.de ist gesperrt. Für die Vorlage Tourteam ist keine Rolle eingetragen. Eine Rolle ist mehreren Vorlagen zugeordnet.")
        };
        var wrong = new List<string>();
        foreach (var (name, settings, expected) in cases)
        {
            var log = new List<string>();
            using var factory = LoggerFactory.Create(b => b.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Information).AddProvider(new LogCollector(log)));
            var message = await RightsTransition.RunAsync(app.Services, settings, factory.CreateLogger<RightsTransition>());
            if (message != $"Rollenrechte sind nicht eingeschaltet: {expected}" || !log.SequenceEqual([message]) || await Grants.Snapshot(app) != before) wrong.Add($"{name}: {message} / Log=[{string.Join(" | ", log)}]");
        }
        checks.That("AC4", "Übergang: Jeder Abbruchgrund einzeln und mehrere zusammen ergeben „Rollenrechte sind nicht eingeschaltet: <Gründe>“ im Log; nichts wird geschrieben, keine Rolle angelegt",
            wrong.Count == 0 && !(await Accounts.RoleNames(app)).Contains("Tourteam"), string.Join(" | ", wrong));
    }

    // ---- E6 bis E8: Übergang beim Start der App ----

    /// <summary>Ein eigener Bestand für Starts der App: frische SQLite-Datei, mehrere Starts nacheinander auf derselben Datei.</summary>
    private static async Task WithStore(Checks checks, string title, Func<Func<string[], Task<AppBackend>>, Task> body)
    {
        Console.WriteLine($"--- {title} auf frischem synthetischem Store ---");
        var workDir = Path.Combine(Path.GetTempPath(), "ctm-pilot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        var connection = $"Data Source={Path.Combine(workDir, "ctm-pilot.db")};Pooling=False";
        var started = new List<AppBackend>();
        try
        {
            await body(async settings =>
            {
                foreach (var running in started) await running.DisposeAsync();
                started.Clear();
                var app = await AppBackend.Start(workDir, connection, Store.Mailbox!, settings);
                started.Add(app);
                return app;
            });
        }
        catch (Exception ex)
        {
            checks.Fail("RUN", $"{title}: Unerwarteter Abbruch: {ex}");
        }
        finally
        {
            foreach (var running in started) { try { await running.DisposeAsync(); } catch (Exception ex) { checks.Fail("RUN", $"{title}: {ex.Message}"); } }
            try { Directory.Delete(workDir, recursive: true); } catch { /* temporäre Dateien best effort */ }
        }
    }

    /// <summary>Der Bestand vor der neuen Version: Rollen ohne Rechte, wie ihn Issue #21 hinterlässt.</summary>
    private static async Task SeedLegacy(AppBackend app, bool superUserInOrga, bool teamNord)
    {
        foreach (var name in new[] { "Orga", "Annahme" }) await Accounts.Identity(app, async (_, roles) => (await roles.CreateAsync(new ApplicationRole { Name = name })).Succeeded);
        await Grants.Account(app, Accounts.Orga, ["Orga"]);
        await Grants.Account(app, Accounts.Annahme, ["Annahme"]);
        if (teamNord) await Grants.Account(app, Accounts.TeamNord, []);
        if (superUserInOrga)
        {
            await Grants.AddRoles(app, Accounts.SuperUser, "Orga");
            // Das bisherige Passwort des eingebauten Kontos ist für den Lauf ein bekanntes, damit es sich danach anmelden kann.
            var entry = Accounts.NewEntryFor(Accounts.SuperUser);
            await Accounts.Identity(app, async (users, _) =>
            {
                var superUser = (await users.FindByNameAsync(Accounts.SuperUser))!;
                return (await users.RemovePasswordAsync(superUser)).Succeeded && (await users.AddPasswordAsync(superUser, entry)).Succeeded;
            });
        }
    }

    public static Task E6_SwitchOnWritesStart(Checks checks) => WithStore(checks, "Übergang: E6", async start =>
    {
        var legacy = await start([]);
        await SeedLegacy(legacy, superUserInOrga: true, teamNord: true);
        var before = await Grants.Snapshot(legacy);
        var hashes = await Accounts.Identity(legacy, async (users, _) => await users.Users.ToDictionaryAsync(u => u.UserName!, u => u.PasswordHash));
        checks.That("E6", "Gegeben: bestehende Datenbank ohne Rollenrechte; Orga mit orga@beispiel.de und SuperUser, Annahme mit annahme@beispiel.de, team-nord@beispiel.de ohne Rolle",
            (await Grants.Claims(legacy)).Values.All(c => c.Count == 0) && (await Accounts.RolesOf(legacy, Accounts.SuperUser)).SequenceEqual(["Orga"])
            && (await Accounts.RolesOf(legacy, Accounts.TeamNord)).Count == 0 && legacy.Log.Any(l => l.StartsWith(Rights.NotActivePrefix, StringComparison.Ordinal)), before);

        var app = await start(Grants.Settings());
        checks.That("E6", "Das Log zeigt „Rollenrechte eingeschaltet: Orga 19 Rechte, Annahme 3 Rechte, Tourteam 3 Rechte.“",
            app.Log.SequenceEqual(["Rollenrechte eingeschaltet: Orga 19 Rechte, Annahme 3 Rechte, Tourteam 3 Rechte."]), string.Join(" | ", app.Log));
        var claims = await Grants.Claims(app);
        var tourteamUsers = await Accounts.Identity(app, async (users, _) => (await users.GetUsersInRoleAsync("Tourteam")).Count);
        checks.That("E6", "Die Rolle Tourteam ist neu, hat 0 Benutzer und „Sammeltouren lesen“, Einsatz und „Tour als PDF ausdrucken“ mit „Zugeordnete Touren“",
            !before.Contains("Rolle Tourteam") && tourteamUsers == 0 && claims["Tourteam"].SequenceEqual(["sammlung.ausdruck:zugeordnet", "sammlung.einsatz:zugeordnet", "sammlung.lesen:zugeordnet"])
            && claims["Orga"].Count == 19 && claims["Annahme"].SequenceEqual(["abholungen.aendern", "abholungen.erfassen", "abholungen.lesen"]),
            string.Join(" | ", claims.Select(c => $"{c.Key}: {string.Join(",", c.Value)}")));
        var signIns = new List<string>();
        foreach (var email in new[] { Accounts.Orga, Accounts.Annahme, Accounts.TeamNord, Accounts.SuperUser })
            if (!await Accounts.CanSignIn(app, email, Accounts.EntryOf(email))) signIns.Add(email);
        var hashesAfter = await Accounts.Identity(app, async (users, _) => await users.Users.ToDictionaryAsync(u => u.UserName!, u => u.PasswordHash));
        var roles = $"{string.Join(",", await Accounts.RolesOf(app, Accounts.Orga))}/{string.Join(",", await Accounts.RolesOf(app, Accounts.Annahme))}/{string.Join(",", await Accounts.RolesOf(app, Accounts.TeamNord))}";
        checks.That("E6", "Alle Konten haben ihre bisherigen Rollen und melden sich mit dem bisherigen Passwort an, auch SuperUser; kein Passwort-Hash hat sich geändert",
            signIns.Count == 0 && roles == "Orga/Annahme/" && hashes.Count == hashesAfter.Count && hashes.All(h => hashesAfter[h.Key] == h.Value), $"{roles}; ohne Anmeldung: {string.Join(", ", signIns)}");
        var superUser = await Grants.AccessOf(app, Accounts.SuperUser);
        var orga = await Grants.AccessOf(app, Accounts.Orga);
        checks.That("E6", "SuperUser bleibt der Rolle Orga zugeordnet, hat aber kein Fachrecht; orga@beispiel.de hat alle 19",
            (await Accounts.RolesOf(app, Accounts.SuperUser)).SequenceEqual(["Orga"]) && superUser is { Active: true, HasAnyRight: false } && !superUser.Has(Rights.Admin) && orga.Grants.Count == 19,
            $"SuperUser: {superUser.Grants.Count} Rechte");

        // AC6: Startbelegung je Konto des Testbestands.
        var annahme = await Grants.AccessOf(app, Accounts.Annahme);
        var teamNord = await Grants.AccessOf(app, Accounts.TeamNord);
        var cells = Rights.Catalog.Select(r => $"{r.Id}: {Cell(orga, r)}/{Cell(annahme, r)}/{Cell(teamNord, r)}").ToList();
        var expected = Rights.Catalog.Select(r => $"{r.Id}: {(r.Scoped ? "Alle Touren" : "Ja")}/{(r.Id is Rights.PickupsCreate or Rights.PickupsRead or Rights.PickupsEdit ? "Ja" : "—")}/—").ToList();
        checks.That("AC6", "Jede Zelle der Startbelegung je Konto: orga alles mit „Alle Touren“, annahme nur erfassen, lesen, korrigieren, team-nord ohne Rolle nichts",
            cells.SequenceEqual(expected), string.Join(" | ", cells.Except(expected)));
    });

    private static string Cell(ChristmasTreeManager.Services.Access access, Right right) => !access.Grants.TryGetValue(right.Id, out var scope) ? "—" : right.Scoped ? Rights.ScopeLabel(scope) : "Ja";

    public static Task E7_IncompleteSetupAborts(Checks checks) => WithStore(checks, "Übergang: E7", async start =>
    {
        var legacy = await start([]);
        await SeedLegacy(legacy, superUserInOrga: false, teamNord: false);
        var given = await Grants.Snapshot(legacy);

        var first = await start(Grants.Settings(annahme: null));
        var firstLog = first.Log.ToList();
        var afterFirst = await Grants.Snapshot(first);
        await Grants.Lock(first, Accounts.Orga);
        var locked = await Grants.Snapshot(first);

        var second = await start(Grants.Settings());
        checks.That("E7", "Start 1 meldet „Rollenrechte sind nicht eingeschaltet: Für die Vorlage Annahme ist keine Rolle eingetragen.“, Start 2 nur „Rollenrechte sind nicht eingeschaltet: Das Verwaltungskonto orga@beispiel.de ist gesperrt.“",
            firstLog.SequenceEqual(["Rollenrechte sind nicht eingeschaltet: Für die Vorlage Annahme ist keine Rolle eingetragen."])
            && second.Log.SequenceEqual(["Rollenrechte sind nicht eingeschaltet: Das Verwaltungskonto orga@beispiel.de ist gesperrt."]),
            $"Start 1: {string.Join(" | ", firstLog)}; Start 2: {string.Join(" | ", second.Log)}");
        var claims = await Grants.Claims(second);
        checks.That("E7", "Keine Rolle hat ein Recht, Tourteam fehlt, sonst ist bis auf die Sperre nichts geändert",
            claims.Values.All(c => c.Count == 0) && !claims.ContainsKey("Tourteam") && afterFirst == given && await Grants.Snapshot(second) == locked
            && locked == Regex.Replace(given, $@"({Regex.Escape(Accounts.Orga)}: [^|]*?)Sperre=-", "$1Sperre=gesetzt"),
            await Grants.Snapshot(second));

        using var annahme = await Grants.ClientOf(second, Accounts.Annahme);
        using var csv = await annahme.GetAsync("export/registrations/csv");
        using var upload = await annahme.PostAsync("upload/image", new StringContent("x"));
        using var guest = second.Client();
        using var anonymous = await guest.GetAsync("export/registrations/csv");
        var anonymousBody = await anonymous.Content.ReadAsByteArrayAsync();
        checks.That("E7", "annahme@beispiel.de lädt die Abholungsliste als CSV und bekommt für POST /upload/image 403; ohne Anmeldung liefert /export/registrations/csv 401",
            csv.StatusCode == HttpStatusCode.OK && csv.Content.Headers.ContentType?.MediaType == "text/csv" && upload.StatusCode == HttpStatusCode.Forbidden
            && anonymous.StatusCode == HttpStatusCode.Unauthorized && anonymousBody.Length == 0 && AppBackend.LocationOf(anonymous).Length == 0,
            $"CSV={(int)csv.StatusCode} {csv.Content.Headers.ContentType}, Upload={(int)upload.StatusCode}, Gast={(int)anonymous.StatusCode}");
    });

    public static Task E8_SecondStartChangesNothing(Checks checks) => WithStore(checks, "Übergang: E8", async start =>
    {
        var legacy = await start([]);
        await SeedLegacy(legacy, superUserInOrga: false, teamNord: false);
        var first = await start(Grants.Settings());
        await Accounts.Identity(first, async (_, roles) => (await roles.AddClaimAsync((await roles.FindByNameAsync("Annahme"))!, new Claim(Rights.ClaimType, Rights.PickupsDelete))).Succeeded);
        var given = await Grants.Snapshot(first);
        checks.That("E8", "Gegeben: Rollenrechte sind eingeschaltet, Annahme hat danach „Abholungen löschen“ bekommen (4 Rechte)",
            first.Log.SequenceEqual(["Rollenrechte eingeschaltet: Orga 19 Rechte, Annahme 3 Rechte, Tourteam 3 Rechte."]) && await Grants.RightCount(first, "Annahme") == 4, string.Join(" | ", first.Log));

        var second = await start(Grants.Settings(orga: "Annahme", annahme: "Orga"));
        checks.That("E8", "Annahme hat weiter 4 Rechte und Orga 19 Rechte; das Log zeigt „Rollenrechte sind schon eingeschaltet. Nichts wurde geändert.“",
            await Grants.RightCount(second, "Annahme") == 4 && await Grants.RightCount(second, "Orga") == 19 && await Grants.Snapshot(second) == given
            && second.Log.SequenceEqual(["Rollenrechte sind schon eingeschaltet. Nichts wurde geändert."]), string.Join(" | ", second.Log));
    });
}

/// <summary>
/// Durchsetzung in Fachdienst, Fachseiten und Dateien (Issue #36): die Beispiele E9 bis E12 und die übrigen Nachweise
/// zu AC2 (Entzug in offener Seite und mit altem Cookie), AC3 (Inventar der Seiten, Dateiadressen und Fachdienstmethoden)
/// und AC6 (jede Zelle der Startbelegung je Konto über Fachdienst und Adressen).
/// </summary>
static class Enforcement
{
    public const string Theke = "theke@beispiel.de";
    public const string Stamm = "stamm@beispiel.de";
    private const string AhornDenied = "Kein Zugriff. Ihrem Konto fehlt das Recht „Abholungen suchen und lesen“. Bitte wenden Sie sich an die Orga.";

    /// <summary>Der Bestand der Beispiele: Stammdaten, Tour Nord mit „Pritsche 1“, Zettel West mit dem Ahornweg und vier Abholungen mit 6 Bäumen und 58 Euro.</summary>
    public static async Task SeedStock(IServiceProvider services)
    {
        await Stock.SeedMasterData(services);
        await Store.Query(services, async db =>
        {
            (await db.CollectionTours.SingleAsync(t => t.Id == Stock.NordId)).Vehicle = "Pritsche 1";
            db.DistributionTours.Add(new DistributionTourEntity { Id = Stock.WestId, Name = Stock.WestName });
            var ahornweg = await db.Streets.SingleAsync(street => street.Id == Stock.Ahornweg);
            (ahornweg.DistributionTourId, ahornweg.DistributionTourFormCount) = (Stock.WestId, 40u);
            return await db.SaveChangesAsync();
        });
        await Stock.AddPickup(services, "Anna Ahorn", Stock.Ahornweg, 3, "", 5, 2, 20, phone: "0151 0000001", comment: "Baum liegt am Tor", mail: "anna@beispiel.de");
        await Stock.AddPickup(services, "Erik Eiche", Stock.Eichenstrasse, 12, "", 6, 1, 10);
        await Stock.AddPickup(services, "Karl Test", Stock.Birkenallee, 21, "", 7, 2, 18, phone: "0151 0000021");
        await Stock.AddPickup(services, "Mia Platzhalter", Stock.Kastanienweg, 5, "a", 8, 1, 10);
    }

    /// <summary>Abholungen, Bäume und Euro des Bestands, über einen neuen Datenkontext.</summary>
    private static Task<string> Totals(IServiceProvider services) => Store.Query(services, async db =>
        $"{await db.Registrations.CountAsync()} Abholungen, {await db.Registrations.SumAsync(r => (long)r.TreeCount)} Bäume, {await db.Registrations.SumAsync(r => r.Donation)} Euro");

    /// <summary>Öffnet eine Seite als dieses Konto: Die Sitzung trägt seine Anmeldung, Seite und Fachdienst prüfen seine Rechte.</summary>
    private static async Task<UiSession> Open<TPage>(IServiceProvider services, AppBackend app, string email, string address) where TPage : IComponent
    {
        await app.SignInUi(email, Accounts.EntryOf(email));
        return await UiSession.Start<TPage>(services, address, signedIn: true);
    }

    /// <summary>Ruft den Fachdienst direkt als dieses Konto auf, wie es eine Blazor-Seite tut.</summary>
    internal static async Task<T> AsAccount<T>(IServiceProvider services, string email, Func<ApplicationDbService, Task<T>> work)
    {
        await using var scope = services.CreateAsyncScope();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, email)], "Pilot"));
        await scope.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
        return await work(scope.ServiceProvider.GetRequiredService<ApplicationDbService>());
    }

    /// <summary>Wird die Aktion abgewiesen? Liefert die Meldung der Abweisung oder <c>null</c>, wenn der Fachdienst sie zulässt.</summary>
    private static async Task<string?> Refusal(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (AccessDeniedException ex)
        {
            return ex.Message;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is AccessDeniedException denied)
        {
            return denied.Message;
        }
        catch (Exception)
        {
            // Etwa eine unbekannte Id: Die Prüfung des Rechts war bestanden.
            return null;
        }
    }

    private static List<string> ListNames(UiSession session) => session.Tree().All(n => n.HasClass("ctm-row-title")).Select(n => n.Text().Trim()).ToList();

    private static string? DeniedText(UiSession session) => session.Tree().ById("denied")?.All(n => n.Name == "p").Select(n => n.Text().Trim()).SingleOrDefault();

    private static async Task Search(UiSession session, string text)
    {
        await session.Type("q", text);
        await session.Submit("ctm-searchbar");
    }

    private static string Text(UiSession session) => Regex.Replace(session.Tree().Text(), @"\s+", " ");

    private static async Task<(HttpStatusCode Status, string Body, bool File)> Get(HttpClient client, string path)
    {
        // Wie hinter dem Proxy des Betriebs: Die App ruft beim Vorrendern einer Seite ihre Anmeldung mit diesem Schema ab.
        // Die App wertet einen Proxy aus (ForwardLimit 1) und entfernt dessen Eintrag; zwei Einträge lassen ihr das
        // Schema „http“ des Testhosts für den Abruf der Anmeldung.
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Forwarded-Proto", "http, http");
        using var response = await client.SendAsync(request);
        var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        return (response.StatusCode, body, response.Content.Headers.ContentDisposition is not null);
    }

    // ---- E9: Entzug einer von zwei Rollen ----

    public static async Task E9_RoleRevokedWhilePageOpen(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.Account(app, Grants.Leitung, ["Orga", "Annahme"]);
        var (_, cookie, _) = await app.SignIn(Grants.Leitung, Accounts.EntryOf(Grants.Leitung));
        using var leitung = app.Client(cookie);
        await using var page = await Open<Registrations>(services, app, Grants.Leitung, "registrations");
        var before = await Get(leitung, "export/registrations/csv");
        checks.That("E9", "Gegeben: leitung@beispiel.de hat Orga und Annahme, bleibt angemeldet und hat „Abholungen“ offen; die Datei kommt mit diesem Cookie",
            ListNames(page).Contains("Anna Ahorn") && before.Status == HttpStatusCode.OK && before.File, $"{(int)before.Status} [{string.Join(", ", ListNames(page))}]");

        await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        await using (var form = await Users.OpenEdit(services, Grants.Leitung))
        {
            await form.Tick("Orga", false);
            await form.Save(Pilot.Trigger.SaveButton);
        }
        var roles = await Accounts.RolesOf(app, Grants.Leitung);

        await Search(page, "Ahorn");
        checks.That("E9", "orga@beispiel.de nimmt leitung@beispiel.de im Benutzerformular die Rolle Orga; die nächste Suche nach „Ahorn“ in der offenen Seite zeigt Anna Ahorn",
            roles.SequenceEqual(["Annahme"]) && ListNames(page).SequenceEqual(["Anna Ahorn"]) && DeniedText(page) is null, $"Rollen=[{string.Join(", ", roles)}] [{string.Join(", ", ListNames(page))}]");
        var after = await Get(leitung, "export/registrations/csv");
        checks.That("E9", "GET /export/registrations/csv mit dem bisherigen Cookie liefert 403 ohne Datei",
            after.Status == HttpStatusCode.Forbidden && !after.File && !after.Body.Contains("Anna", StringComparison.Ordinal), $"{(int)after.Status} {after.Body}");
        await using var start = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, Grants.Leitung, "");
        await start.WaitFor(() => start.Tree().All(n => n.Name == "h2").Any(), "Start ist geladen");
        checks.That("E9", "Start zeigt „Einnahmen“ und „Spenden“ nicht mehr",
            !Text(start).Contains("Einnahmen", StringComparison.Ordinal) && !Text(start).Contains("Spenden", StringComparison.Ordinal) && Text(start).Contains("Bäume", StringComparison.Ordinal), Text(start));
        checks.That("AC2", "E9: Entzug einer Rolle wirkt in der offenen Seite und mit dem bisherigen Cookie ab der nächsten Aktion; die weiter erlaubte Suche gelingt",
            page.Errors.Count == 0 && start.Errors.Count == 0, page.ErrorText + start.ErrorText);
    }

    // ---- E10: erster und letzter Entzug eines doppelt vergebenen Rechts ----

    public static async Task E10_DoubleGrantedRead(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        var erfassung = await Grants.Role(app, "Erfassung", Rights.PickupsCreate, Rights.PickupsRead);
        var kasse = await Grants.Role(app, "Kasse", Rights.PickupsRead, Rights.Money);
        await Grants.Account(app, Theke, ["Erfassung", "Kasse"]);
        var (_, cookie, _) = await app.SignIn(Theke, Accounts.EntryOf(Theke));
        using var theke = app.Client(cookie);
        await using var page = await Open<Registrations>(services, app, Theke, "registrations");
        checks.That("E10", "Gegeben: theke@beispiel.de mit Erfassung und Kasse hat die Seite „Abholungen“ offen", ListNames(page).Contains("Anna Ahorn"), string.Join(", ", ListNames(page)));

        async Task Revoke(string roleId)
        {
            await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
            await using var editor = await Editor.Open(services, roleId);
            await Editor.Tick(editor, Rights.PickupsRead, false);
            await Editor.Save(editor);
        }

        await Revoke(erfassung);
        await Search(page, "Ahorn");
        checks.That("E10", "Nach dem Entzug in Erfassung zeigt die erste Suche nach „Ahorn“ Anna Ahorn",
            ListNames(page).SequenceEqual(["Anna Ahorn"]) && DeniedText(page) is null, string.Join(", ", ListNames(page)));

        await Revoke(kasse);
        await Search(page, "Ahorn");
        // Der Seitenaufruf /registrations über den Router der App, mit Anmeldeprüfung aus dem bisherigen Cookie von theke@beispiel.de.
        app.UseUiCookie(Theke, cookie!);
        await using var routed = await UiSession.Open(services, "registrations", _ => { });
        await routed.WaitFor(() => routed.Tree().ById("denied") is not null || ListNames(routed).Count > 0 || routed.Nav.Navigations.Count > 0, "Der Seitenaufruf ist beantwortet");
        // Derselbe Aufruf direkt als HTTP-Anfrage an die App, mit dem bisherigen Cookie: Die Antwort ist die Seite mit der Meldung.
        var direct = await Get(theke, "registrations");
        checks.That("E10", "GET /registrations direkt mit dem bisherigen Cookie: Die Antwort zeigt „Kein Zugriff. Ihrem Konto fehlt das Recht „Abholungen suchen und lesen“. Bitte wenden Sie sich an die Orga.“ und keine Abholung",
            direct.Status == HttpStatusCode.OK && !direct.File && direct.Body.Contains(AhornDenied, StringComparison.Ordinal)
            && !direct.Body.Contains("Anna Ahorn", StringComparison.Ordinal) && !direct.Body.Contains("Erik Eiche", StringComparison.Ordinal) && !direct.Body.Contains("0151 0000001", StringComparison.Ordinal),
            $"{(int)direct.Status} {(direct.Body.Length > 400 ? direct.Body[..400] : direct.Body)}");
        checks.That("E10", "Nach dem Entzug in Kasse zeigen die zweite Suche und GET /registrations mit dem bisherigen Cookie „Kein Zugriff. Ihrem Konto fehlt das Recht „Abholungen suchen und lesen“. Bitte wenden Sie sich an die Orga.“ und keine Zeile",
            DeniedText(page) == AhornDenied && ListNames(page).Count == 0 && !Text(page).Contains("Anna Ahorn", StringComparison.Ordinal)
            && DeniedText(routed) == AhornDenied && ListNames(routed).Count == 0 && !Text(routed).Contains("Anna Ahorn", StringComparison.Ordinal) && routed.Nav.Navigations.Count == 0,
            $"Seite: {DeniedText(page)} [{string.Join(", ", ListNames(page))}]; Aufruf: {DeniedText(routed)} [{string.Join(", ", ListNames(routed))}] {string.Join(", ", routed.Nav.Navigations)}");

        await using var capture = await Open<AddRegistration>(services, app, Theke, "registration/add");
        await capture.Choose("RegistrationPointId", Stock.PointName);
        await capture.Type("Customer", "Clara Ceder");
        await capture.Choose("StreetId", "Ahornweg");
        await capture.Type("Housenumber", "7");
        await capture.Type("TreeCount", "1");
        await capture.Type("Donation", "10");
        await capture.Save(Pilot.Trigger.SaveButton);
        var status = capture.Tree().ById("status");
        checks.That("E10", "Danach bleibt „Abholung erfassen“ nach dem Speichern offen mit „Abholung gespeichert: Clara Ceder, Ahornweg 7. Sie steht auf Tour Nord.“ ohne Link zur Tour",
            capture.PageShown<AddRegistration>() && capture.Nav.Navigations.Count == 0 && capture.StatusLines().SequenceEqual(["Abholung gespeichert: Clara Ceder, Ahornweg 7. Sie steht auf Tour Nord."])
            && status?.All(n => n.Name == "a").Any() == false && capture.Value("Customer").Length == 0,
            $"[{string.Join(" | ", capture.StatusLines())}] Navigationen={capture.Nav.Navigations.Count}");
        await using var start = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, Theke, "");
        await start.WaitFor(() => start.Tree().All(n => n.Name == "h2").Any(), "Start ist geladen");
        checks.That("E10", "Start zeigt „Einnahmen“ und „Spenden“",
            Text(start).Contains("Einnahmen", StringComparison.Ordinal) && Text(start).Contains("Spenden", StringComparison.Ordinal), Text(start));
        checks.That("AC2", "E10: Ein doppelt vergebenes Recht gilt bis zum letzten Entzug; danach weist die offene Seite und GET mit dem bisherigen Cookie ab, Erfassen und Einnahmen gelingen weiter",
            page.Errors.Count == 0 && capture.Errors.Count == 0 && start.Errors.Count == 0 && (await Totals(services)).StartsWith("5 Abholungen", StringComparison.Ordinal),
            page.ErrorText + capture.ErrorText + start.ErrorText);
    }

    // ---- AC2: übrige Zeilen der Tabelle „Entzug wirkt ab der nächsten Fachaktion“ ----

    public static async Task AC2_OpenTourAndNewDeleteRight(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.AddRoles(app, Accounts.TeamNord, "Tourteam");
        await Accounts.Identity(app, async (users, _) => (await users.AddClaimAsync((await users.FindByNameAsync(Accounts.TeamNord))!, new Claim(Rights.TourClaimType, Stock.NordId))).Succeeded);
        await using var tour = await Open<RegistrationsForCollectionTour>(services, app, Accounts.TeamNord, $"collection-tours/{Stock.NordId}/registrations");
        await tour.WaitFor(() => tour.Tree().All(n => n.HasClass("ctm-tour-pickup")).Any(), "Tour Nord ist geladen");
        var before = tour.Tree().All(n => n.HasClass("ctm-tour-pickup")).Count();

        await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        await using (var editor = await Editor.Open(services, await Grants.RoleId(app, "Tourteam")))
        {
            await Editor.Tick(editor, Rights.ToursOperate, false);
            await Editor.Tick(editor, Rights.ToursPrint, false);
            await Editor.Tick(editor, Rights.ToursRead, false);
            await Editor.Save(editor);
        }
        await tour.Type("TourPickupSearch", "Ahorn");
        checks.That("AC2", "team-nord@beispiel.de mit offener Tour Nord: Nach dem Entzug von „Sammeltouren lesen“ zeigt die Suche in der Tour „Kein Zugriff“ und keine Zeilen",
            before == 2 && DeniedText(tour) == Rights.Denied(Rights.Missing(Rights.ToursRead)) && !tour.Tree().All(n => n.HasClass("ctm-tour-pickup")).Any(),
            $"vorher {before}; {DeniedText(tour)}");

        await using var list = await Open<Registrations>(services, app, Accounts.Annahme, "registrations");
        var buttonBefore = list.Tree().All(n => n.Name == "button" && n.Text().Trim() == "Löschen").Count();
        var annahme = await Grants.RoleId(app, "Annahme");
        await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        await using (var editor = await Editor.Open(services, annahme))
        {
            await Editor.Tick(editor, Rights.PickupsDelete, true);
            await Editor.Save(editor);
        }
        var annaId = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Anna Ahorn").Select(r => r.Id).SingleAsync());
        var refused = await Refusal(() => AsAccount(services, Accounts.Annahme, service => service.DeleteRegistration(annaId)));
        await using var reloaded = await Open<Registrations>(services, app, Accounts.Annahme, "registrations");
        checks.That("AC2", "annahme@beispiel.de: Annahme bekommt „Abholungen löschen“; Löschen gelingt, der Knopf erscheint beim nächsten Laden",
            buttonBefore == 0 && refused is null && (await Totals(services)).StartsWith("3 Abholungen", StringComparison.Ordinal)
            && reloaded.Tree().All(n => n.Name == "button" && n.Text().Trim() == "Löschen").Count() == 3,
            $"Knöpfe vorher {buttonBefore}; {refused}; {await Totals(services)}");
    }

    // ---- E11: Tourteam öffnet und druckt die eigene Tour ----

    public static async Task E11_TourTeamPrintsOwnTour(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.AddRoles(app, Accounts.TeamNord, "Tourteam");
        await Accounts.Identity(app, async (users, _) => (await users.AddClaimAsync((await users.FindByNameAsync(Accounts.TeamNord))!, new Claim(Rights.TourClaimType, Stock.NordId))).Succeeded);
        using var team = await Grants.ClientOf(app, Accounts.TeamNord);

        await using var runScope = services.CreateAsyncScope();
        var runServices = runScope.ServiceProvider;
        async Task SignIn(string email) => await runServices.GetRequiredService<SecurityService>().InitializeAsync(
            new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, email)], "Pilot"))));
        await SignIn(Accounts.TeamNord);
        var run = new CollectionRunService(runServices.GetRequiredService<IServiceScopeFactory>(), runServices.GetRequiredService<AccessService>());
        var map = await run.LoadAsync(null);
        var firstStop = (await run.LoadAsync(Stock.NordId)).Stops.First();
        checks.That("AC3", "Tourenkarte zeigt nur zugeordnete Touren ohne Kontakte, im Einsatz bleibt die Fahrreihenfolge erhalten",
            map.Tours.Single().Id == Stock.NordId && map.Stops.Count == 2 && map.Stops.All(s => s.TourId == Stock.NordId && s.Customer == "" && s.Comment == "" && s.Phone == "")
            && firstStop.Address == "Ahornweg 3" && firstStop.Point is null && firstStop.Status == CollectionStatus.Open);
        checks.That("AC3", "Fremde Touren erlauben weder Karte noch Statusänderungen, eine fremde Abhol-ID passt nicht zur Tour",
            await Refusal(() => run.LoadAsync(Stock.SuedId)) != null &&
            await Refusal(() => run.SetStatusAsync(firstStop with { TourId = Stock.SuedId }, CollectionStatus.Missing)) != null &&
            !await run.SetStatusAsync(firstStop with { Id = "ungueltig" }, CollectionStatus.Missing));
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Aktion:BasisUrl"] = "https://ctm.example.org",
            ["Aktion:Abholtag"] = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd")
        }).Build();
        var passes = new TourPassService(runServices.GetRequiredService<IServiceScopeFactory>(),
            runServices.GetRequiredService<AccessService>(), settings, app.Services.GetRequiredService<IHostEnvironment>(),
            new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        var req = new DefaultHttpContext().Request;
        var regular = await passes.PrintAsync(Stock.NordId, req);
        checks.That("AC3", "Ein Teamdruck gibt keinen neuen Gastzugang weiter", regular?.LastDay == null && regular?.Url.Contains("/run") == true);
        await SignIn(Accounts.Orga);
        var invitation = await passes.PrintAsync(Stock.NordId, req);
        var token = new Uri(invitation!.Url).Fragment.TrimStart('#');
        var tourPin = invitation.Pin!;
        var wrong = tourPin == "000000" ? "000001" : "000000";
        checks.That("AC3", "Der QR-Link enthält nur den Tourcode, die separate PIN ist zwingend",
            token == invitation.Code && token.Length == 8 && tourPin.Length == 6 && tourPin.All(char.IsAsciiDigit)
            && await Refusal(() => passes.SignInAsync(token, "", "Nord 1")) != null
            && await Refusal(() => passes.SignInAsync(token, wrong, "Nord 1")) != null);
        var crew = await passes.SignInAsync(token, tourPin, "Nord 1");
        var ticket = passes.Ticket(crew);
        var resumed = await passes.ResumeAsync(ticket);
        var manual = await passes.SignInAsync(token.ToLowerInvariant().Insert(4, " "), tourPin, "");
        checks.That("AC3", "Sitzung und manuelle Anmeldung bleiben auf Tour Nord beschränkt",
            resumed.TourId == Stock.NordId && resumed.Callsign == "Nord 1" && manual.TourId == Stock.NordId &&
            manual.Callsign == "Tourteam" && await Refusal(() => passes.ResumeAsync(token)) != null);
        var blocked = (await passes.PrintAsync(Stock.NordId, req))!;
        var badPin = blocked.Pin == "000000" ? "000001" : "000000";
        for (var i = 0; i < 5; i++)
            await Refusal(() => passes.SignInAsync(blocked.Code!, badPin, "Nord 1"));
        checks.That("AC3", "Nach fünf Fehlversuchen ist nur dieser Ausdruck vorübergehend gesperrt",
            await Refusal(() => passes.SignInAsync(blocked.Code!, blocked.Pin!, "Nord 1")) != null &&
            (await passes.SignInAsync(token, tourPin, "Nord 1")).TourId == Stock.NordId);
        var stop = (await run.LoadAsync(Stock.NordId, crew)).Stops.First();
        checks.That("AC3", "QR-Anmeldung erlaubt nur die gedruckte Tour, ohne Telefon, auch bei weitergehender Kontoanmeldung",
            invitation.LastDay != null && stop.Phone == "" && await Refusal(() => run.LoadAsync(null, crew)) != null &&
            await Refusal(() => run.LoadAsync(Stock.SuedId, crew)) != null &&
            await Refusal(() => passes.SignInAsync("x" + token, tourPin, "Nord 1")) != null);
        var pin = new MapPoint(47.865, 12.64);
        var changed = await run.SaveInfoAsync(stop, "Am Zaun", pin, crew);
        var reported = (await run.LoadAsync(Stock.NordId, crew)).Stops.First();
        checks.That("AC3", "Hinweis und markierter Ablageort erscheinen gemeinsam und schützen ältere Meldungen vor Überschreiben",
            changed && reported.Note == "Am Zaun" && reported.Point == pin && reported.ReportedBy == "Nord 1" &&
            !await run.SetStatusAsync(stop, CollectionStatus.Collected, crew));
        await passes.RevokeAsync(Stock.NordId);
        checks.That("AC3", "Die Sperre wirkt auf erneute Anmeldung, offene Ansicht und Schreibzugriff",
            await Refusal(() => passes.SignInAsync(token, tourPin, "Nord 1")) != null &&
            await Refusal(() => passes.ResumeAsync(ticket)) != null &&
            await Refusal(() => run.LoadAsync(Stock.NordId, crew)) != null &&
            await Refusal(() => run.SetStatusAsync(reported, CollectionStatus.Missing, crew)) != null);
        await SignIn(Accounts.TeamNord);
        firstStop = (await run.LoadAsync(Stock.NordId)).Stops.First();
        var collected = await run.SetStatusAsync(firstStop, CollectionStatus.Collected);
        var stale = await run.SetStatusAsync(firstStop, CollectionStatus.Missing);
        var saved = (await run.LoadAsync(Stock.NordId)).Stops.First();
        checks.That("AC3", "Der Einsatzstatus bleibt gespeichert und eine veraltete Meldung überschreibt ihn nicht",
            collected && !stale && saved.Status == CollectionStatus.Collected && saved.Revision == firstStop.Revision + 1 && saved.Note == "Am Zaun");
        await run.SetStatusAsync(saved, CollectionStatus.Missing);
        var missing = (await run.LoadAsync(Stock.NordId)).Stops.First();
        checks.That("AC3", "Baum fehlt kann wieder geöffnet werden", missing.Status == CollectionStatus.Missing &&
            await run.SetStatusAsync(missing, CollectionStatus.Open) && (await run.LoadAsync(Stock.NordId)).Stops.First().Status == CollectionStatus.Open);
        await Grants.Role(app, "Kartenleser", Rights.ClaimValue(Rights.ToursRead, Rights.AssignedTours));
        await Grants.Account(app, "leser@beispiel.de", ["Kartenleser"], [Stock.NordId]);
        await SignIn("leser@beispiel.de");
        var readOnly = await run.LoadAsync(Stock.NordId);
        checks.That("AC3", "Leserecht allein kann im Einsatz keinen Status setzen", !readOnly.Tours.Single().CanOperate &&
            await Refusal(() => run.SetStatusAsync(readOnly.Stops.First(), CollectionStatus.Collected)) != null);

        await using var nord = await Open<RegistrationsForCollectionTour>(services, app, Accounts.TeamNord, $"collection-tours/{Stock.NordId}/registrations");
        await nord.WaitFor(() => nord.Tree().All(n => n.HasClass("ctm-tour-pickup")).Any(), "Tour Nord ist geladen");
        var shown = Text(nord);
        checks.That("E11", "Tour Nord zeigt „Pritsche 1“ und Adresse, Name, Bäume, Kommentar, Telefon, ohne E-Mail, Betrag und „Team bearbeiten“",
            new[] { "Pritsche 1", "Musterstadt | Ahornweg 3", "Anna Ahorn", "2 Bäume", "Baum liegt am Tor", "Telefon: 0151 0000001", "Musterstadt | Eichenstraße 12", "Erik Eiche", "1 Baum" }.All(t => shown.Contains(t, StringComparison.Ordinal))
            && !shown.Contains("anna@beispiel.de", StringComparison.Ordinal) && !shown.Contains("E-Mail", StringComparison.Ordinal) && !shown.Contains("€", StringComparison.Ordinal)
            && !shown.Contains("20,00", StringComparison.Ordinal) && !shown.Contains("Team bearbeiten", StringComparison.Ordinal) && !shown.Contains("Korrigieren", StringComparison.Ordinal), shown);

        await nord.ClickWithoutWaiting(nord.Tree().ById("tour-export")!);
        await nord.WaitFor(() => nord.Tree().ById("tour-export-format") is not null, "Die Ausgabe ist offen");
        var formats = nord.Tree().ById("tour-export-format")!.All(n => n.Name == "option").Select(n => n.Text().Trim()).ToList();
        var preview = Regex.Replace(nord.Tree().ById("tour-export-preview")?.Text() ?? string.Empty, @"\s+", " ");
        var csv = await Get(team, $"export/collectiontours/{Stock.NordId}/registrations/csv");
        var excel = await Get(team, $"export/collectiontours/{Stock.NordId}/registrations/excel");
        checks.That("E11", "In der Ausgabe ist nur PDF wählbar; CSV und Excel der Tour antworten 403",
            formats.SequenceEqual(["PDF"]) && nord.Tree().ById("cover-template") == null && csv.Status == HttpStatusCode.Forbidden && !csv.File && excel.Status == HttpStatusCode.Forbidden && !excel.File,
            $"[{string.Join(", ", formats)}] CSV {(int)csv.Status}, Excel {(int)excel.Status}");

        using var pdfResponse = await team.GetAsync($"export/collectiontours/{Stock.NordId}/registrations/pdf");
        var pdf = pdfResponse.StatusCode == HttpStatusCode.OK ? Regex.Replace(PdfText.Read(await pdfResponse.Content.ReadAsStreamAsync()), @"\s+", " ") : string.Empty;
        string[] content = ["Sammeltour: Tour Nord", "Pritsche 1", "Ahornweg 3", "Anna Ahorn", "Baum liegt am Tor", "Eichenstraße 12", "Erik Eiche", "Summe Bäume:"];
        checks.That("E11", "Vorschau und PDF zeigen Kopf, Adresse, Name, Bäume, Kommentar und „Summe Bäume: 3“, ohne Telefon, E-Mail und Betrag",
            content.All(t => pdf.Contains(t, StringComparison.Ordinal) && preview.Contains(t, StringComparison.Ordinal)) && Regex.IsMatch(pdf, @"Summe Bäume: ?3") && preview.Contains("Summe Bäume: 3", StringComparison.Ordinal)
            && new[] { "0151", "anna@beispiel.de", "20,00", "€" }.All(t => !pdf.Contains(t, StringComparison.Ordinal) && !preview.Contains(t, StringComparison.Ordinal)),
            $"PDF: {pdf} | Vorschau: {preview}");

        var filters = new List<string>();
        foreach (var field in new[] { "Mail", "Phone", "Donation" })
        {
            using var filtered = await team.GetAsync($"export/collectiontours/{Stock.NordId}/registrations/pdf?$filter={Uri.EscapeDataString($"{field} ne null")}");
            filters.Add($"{field}={(int)filtered.StatusCode}");
        }
        checks.That("E11", "Filter auf Mail, Phone oder Donation antwortet 400", filters.SequenceEqual(["Mail=400", "Phone=400", "Donation=400"]), string.Join(", ", filters));

        await using var sued = await Open<RegistrationsForCollectionTour>(services, app, Accounts.TeamNord, $"collection-tours/{Stock.SuedId}/registrations");
        var suedPdf = await Get(team, $"export/collectiontours/{Stock.SuedId}/registrations/pdf");
        var registrations = await Get(team, "export/registrations/csv");
        checks.That("E11", "Tour Süd zeigt „Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet. Bitte wenden Sie sich an die Orga.“ ohne Abholung; ihr PDF und /export/registrations/csv: 403 ohne Datei",
            DeniedText(sued) == "Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet. Bitte wenden Sie sich an die Orga." && !sued.Tree().All(n => n.HasClass("ctm-tour-pickup")).Any()
            && !Text(sued).Contains("Karl Test", StringComparison.Ordinal) && suedPdf.Status == HttpStatusCode.Forbidden && !suedPdf.File && registrations.Status == HttpStatusCode.Forbidden && !registrations.File,
            $"{DeniedText(sued)}; PDF {(int)suedPdf.Status}; Abholungen {(int)registrations.Status}");
        await using var list = await Open<CollectionTours>(services, app, Accounts.TeamNord, "collection-tours");
        await list.WaitFor(() => list.Tree().All(n => n.Attr("data-tour-id") is not null).Any(), "Die Tourliste ist geladen");
        await using var start = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, Accounts.TeamNord, "");
        await start.WaitFor(() => start.Tree().All(n => n.HasClass("ctm-tour-card")).Any(), "Start ist geladen");
        var listed = list.Tree().All(n => n.Name == "tr" && n.Attr("data-tour-id") is not null).Select(n => n.Attr("data-tour-id")).ToList();
        var cards = start.Tree().All(n => n.HasClass("ctm-tour-card")).Select(n => n.Attr("data-tour-id")).ToList();
        checks.That("AC3", "E11: Tourliste und Tourkarten auf Start zeigen team-nord@beispiel.de nur Tour Nord, ohne „Team bearbeiten“, „Neue Sammeltour“ und Export der Liste",
            listed.SequenceEqual([Stock.NordId]) && cards.SequenceEqual([Stock.NordId]) && !Text(list).Contains("Team bearbeiten", StringComparison.Ordinal)
            && !Text(list).Contains("Neue Sammeltour", StringComparison.Ordinal) && list.Tree().ById("tour-export") is null && !Text(start).Contains("Einnahmen", StringComparison.Ordinal),
            $"Liste [{string.Join(", ", listed)}], Start [{string.Join(", ", cards)}]");
        checks.That("AC3", "E11: Tourdetail, Ausgabe und Dateien folgen dem Umfang „Zugeordnete Touren“; keine Renderfehler",
            nord.Errors.Count == 0 && sued.Errors.Count == 0 && list.Errors.Count == 0 && start.Errors.Count == 0, nord.ErrorText + sued.ErrorText + list.ErrorText + start.ErrorText);
    }

    // ---- E12: Abgewiesenes Löschen ändert nichts ----

    public static async Task E12_DeleteWithPickupsRefused(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.Role(app, "Stammdaten", Rights.StreetsRead, Rights.StreetsMaintain);
        await Grants.Account(app, Stamm, ["Stammdaten"]);
        var given = await Totals(services);
        const string Message = "Diese Straße hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht.";

        await using var streets = await Open<Streets>(services, app, Stamm, "streets");
        await streets.WaitFor(() => streets.Tree().All(n => n.Name == "button" && n.Attr("aria-label") == "Ahornweg löschen").Any(), "Die Straßenliste ist geladen");
        await streets.ClickWithoutWaiting(streets.Tree().All(n => n.Name == "button" && n.Attr("aria-label") == "Ahornweg löschen").Single());
        await streets.WaitFor(() => streets.Tree().All(n => n.Attr("role") == "alertdialog").Any(), "Der Dialog ist offen");
        var dialog = streets.Tree().All(n => n.Attr("role") == "alertdialog").Single();
        var dialogText = Regex.Replace(dialog.Text(), @"\s+", " ").Trim();
        var buttons = dialog.All(n => n.Name == "button").Select(n => n.Text().Trim()).ToList();
        checks.That("E12", "Der Dialog zeigt nur „Diese Straße hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht.“ und „Schließen“, ohne Namen",
            dialogText.Contains(Message, StringComparison.Ordinal) && buttons.SequenceEqual(["Schließen"]) && !dialogText.Contains("Anna", StringComparison.Ordinal)
            && dialogText.Replace(Message, string.Empty).Replace("Schließen", string.Empty).Replace("Straße löschen", string.Empty).Trim().Length == 0,
            $"{dialogText} [{string.Join(", ", buttons)}]");

        var direct = await Refusal(() => AsAccount(services, Stamm, service => service.DeleteStreet(Stock.Ahornweg)));
        checks.That("E12", "Derselbe Aufruf direkt im Fachdienst wird mit derselben Meldung abgelehnt", direct == Message, direct);
        var ahornweg = await Store.Query(services, db => db.Streets.AnyAsync(s => s.Id == Stock.Ahornweg));
        checks.That("E12", "Die Datenbank hat weiter den Ahornweg und vier Abholungen mit 6 Bäumen und 58 Euro",
            ahornweg && given == "4 Abholungen, 6 Bäume, 58 Euro" && await Totals(services) == given, await Totals(services));

        // Dasselbe für Annahmestellen und für Straßen ohne Abholungen.
        await Grants.Role(app, "Stellen", Rights.PointsRead, Rights.PointsMaintain);
        await Grants.Account(app, "stellen@beispiel.de", ["Stellen"]);
        var point = await Refusal(() => AsAccount(services, "stellen@beispiel.de", service => service.DeleteRegistrationPoint(Stock.PointId)));
        var lindenstrasse = await Refusal(() => AsAccount(services, Stamm, service => service.DeleteStreet(Stock.Lindenstrasse)));
        checks.That("AC3", "Löschen mit Abholungen braucht „Abholungen löschen“: Annahmestelle mit 4 Abholungen abgewiesen, Straße ohne Abholungen gelöscht, Bestand sonst unverändert",
            point == "Diese Annahmestelle hat 4 Abholungen. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht." && lindenstrasse is null
            && !await Store.Query(services, db => db.Streets.AnyAsync(s => s.Id == Stock.Lindenstrasse)) && await Totals(services) == given && streets.Errors.Count == 0,
            $"{point} | {lindenstrasse} | {await Totals(services)}");
    }

    // Anders als beim parallelen Verschieben ist die Änderung hier schon bestätigt.
    // Sitzung A kennt die vorherige Zuordnung noch aus der Erfassung.
    public static async Task AC3_DeleteAfterMove(IServiceProvider services, AppBackend app, Checks checks, bool street)
    {
        await SeedStock(services);
        await Store.Query(services, async db =>
        {
            db.RegistrationPoints.Add(new RegistrationPointEntity { Id = Stock.SecondPointId, Name = Stock.SecondPointName, Address = "Rathausplatz 1, 99999 Musterstadt" });
            return await db.SaveChangesAsync();
        });
        await Grants.SwitchOn(app);
        await Grants.Role(app, "Pflege", Rights.PickupsCreate,
            street ? Rights.StreetsRead : Rights.PointsRead, street ? Rights.StreetsMaintain : Rights.PointsMaintain);
        await Grants.Account(app, Stamm, ["Pflege"]);
        await AsAccount(services, Stamm, async service =>
        {
            var pickup = await service.CreateRegistration(Stamm, new Registration
            {
                Customer = "Mia Muster", Housenumber = 7, TreeCount = 2, Donation = 15,
                StreetId = street ? Stock.Lindenstrasse : Stock.Ahornweg,
                RegistrationPointId = street ? Stock.PointId : Stock.SecondPointId
            });
            async Task Delete(bool checkOnly)
            {
                if (street) await service.DeleteStreet(Stock.Lindenstrasse, checkOnly);
                else await service.DeleteRegistrationPoint(Stock.SecondPointId, checkOnly);
            }
            var refusal = await Refusal(() => Delete(false));
            var original = await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == pickup.Id &&
                r.StreetId == pickup.StreetId && r.RegistrationPointId == pickup.RegistrationPointId && r.TreeCount == 2 && r.Donation == 15));
            var label = street ? "Straße" : "Annahmestelle";
            checks.That("AC3", $"{label} ist mit Abholung ohne Löschrecht geschützt",
                original && refusal?.Contains("Abholungen löschen", StringComparison.Ordinal) == true, refusal ?? "nicht abgewiesen");

            await using (var other = services.CreateAsyncScope())
            {
                var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, Accounts.Orga)], "Pilot"));
                await other.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
                var db = other.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await db.Streets.LoadAsync();
                await db.RegistrationPoints.LoadAsync();
                if (street) pickup.StreetId = Stock.Ahornweg;
                else pickup.RegistrationPointId = Stock.PointId;
                await other.ServiceProvider.GetRequiredService<ApplicationDbService>().UpdateRegistration(Accounts.Orga, pickup.Id!, pickup);
            }

            await Delete(true);
            await Delete(false);
            var preserved = await Store.Query(services, async db =>
            {
                var oldExists = street ? await db.Streets.AnyAsync(s => s.Id == Stock.Lindenstrasse)
                    : await db.RegistrationPoints.AnyAsync(p => p.Id == Stock.SecondPointId);
                var moved = await db.Registrations.SingleOrDefaultAsync(r => r.Id == pickup.Id);
                return !oldExists && moved is not null && moved.StreetId == Stock.Ahornweg
                    && moved.RegistrationPointId == Stock.PointId && moved.TreeCount == 2 && moved.Donation == 15
                    && await db.Registrations.CountAsync() == 5;
            });
            checks.That("AC3", $"Alte {label} löschen erhält die inzwischen verschobene Abholung am neuen Ort",
                preserved, await Totals(services));
            return preserved;
        });
    }

    /// <summary>
    /// Die Exportauswahl der offenen Annahmestellenliste: Text, Sortierung und Reihenfolge sind Fachaktionen. Mit zwei
    /// Rollen, die „Annahmestellen lesen“ gewähren, filtert die Seite nach dem ersten Entzug weiter; nach dem letzten
    /// zeigt die nächste Eingabe nur die Zugriffsmeldung, ohne Zeilen, Hinweis und Exportlinks. Auch der Zwischenrender
    /// während der Prüfung leitet keine neue Trefferzahl ab.
    /// </summary>
    public static async Task AC2_OpenPointsExportChoice(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Store.Query(services, async db =>
        {
            db.RegistrationPoints.Add(new RegistrationPointEntity { Id = Stock.SecondPointId, Name = Stock.SecondPointName, Address = "Rathausplatz 1, 99999 Musterstadt", CreatedBy = "berta.berg@beispiel.de" });
            (await db.RegistrationPoints.SingleAsync(p => p.Id == Stock.PointId)).CreatedBy = "carl.cedric@beispiel.de";
            return await db.SaveChangesAsync();
        });
        await Grants.SwitchOn(app);
        const string stellen = "stellen@beispiel.de";
        var first = await Grants.Role(app, "Stellen lesen A", Rights.PointsRead);
        var second = await Grants.Role(app, "Stellen lesen B", Rights.PointsRead);
        await Grants.Account(app, stellen, ["Stellen lesen A", "Stellen lesen B"]);
        var (_, cookie, _) = await app.SignIn(stellen, Accounts.EntryOf(stellen));
        using var client = app.Client(cookie);
        var denied = Rights.Denied(Rights.Missing(Rights.PointsRead));
        string? Hint(UiSession page) => page.Tree().ById("export-hint")?.Text().Trim();
        bool ExportLinks(UiSession page) => page.Tree().All(n => n.Name == "a" && n.Attr("href")?.StartsWith("export/", StringComparison.Ordinal) == true).Any();
        bool OnlyDenial(UiSession page) => DeniedText(page) == denied && ListNames(page).Count == 0 && Hint(page) is null && !ExportLinks(page)
            && !Text(page).Contains(Stock.SecondPointName, StringComparison.Ordinal) && !Text(page).Contains("berta", StringComparison.Ordinal);

        // Drei offene Seiten, damit Text, Sortierung und Reihenfolge je als erste Aktion nach dem letzten Entzug laufen.
        await using var text = await Open<RegistrationPoints>(services, app, stellen, "registration-points");
        await using var sort = await Open<RegistrationPoints>(services, app, stellen, "registration-points");
        await using var direction = await Open<RegistrationPoints>(services, app, stellen, "registration-points");
        await text.Type("ExportText", "ber");
        checks.That("AC2", "Offene Annahmestellen: Vor dem Entzug findet die Auswahl über den Ersteller eine von zwei Annahmestellen",
            Hint(text) == "Die Dateien enthalten 1 von 2 Annahmestellen, sortiert nach Name aufsteigend." && ListNames(sort).Count == 2 && ListNames(direction).Count == 2,
            $"{Hint(text)} [{string.Join(", ", ListNames(sort))}]");

        async Task Revoke(string roleId)
        {
            await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
            await using var editor = await Editor.Open(services, roleId);
            await Editor.Tick(editor, Rights.PointsRead, false);
            await Editor.Save(editor);
        }

        await Revoke(first);
        await text.Type("ExportText", "bert");
        checks.That("AC2", "Offene Annahmestellen: Nach dem ersten Entzug eines doppelt vergebenen Rechts filtert die Auswahl weiter",
            Hint(text) == "Die Dateien enthalten 1 von 2 Annahmestellen, sortiert nach Name aufsteigend." && text.Value("ExportText") == "bert" && DeniedText(text) is null && ExportLinks(text),
            $"{Hint(text)} {DeniedText(text)}");

        await Revoke(second);
        // Die Eingabe des nächsten Zeichens, während die Prüfung noch auf die Datenbank wartet: Der Zwischenrender zeigt
        // höchstens den bisherigen Hinweis, keinen zum neuen Text.
        var (reached, release) = QueryPause.Instance.Arm();
        string? during;
        bool held;
        try
        {
            var typing = text.Type("ExportText", "berta");
            held = await Task.WhenAny(reached, Task.Delay(TimeSpan.FromSeconds(30))) == reached;
            during = Hint(text);
            release();
            await typing;
        }
        finally
        {
            release();
            QueryPause.Instance.Disarm();
        }
        try { await text.WaitFor(() => DeniedText(text) is not null, "Die Zugriffsmeldung erscheint"); }
        catch (TimeoutException) { /* die folgende Prüfung meldet die fehlende Zugriffsmeldung */ }
        checks.That("AC2", "Offene Annahmestellen: Nach dem letzten Entzug zeigt das nächste Zeichen des Erstellernamens nur „Kein Zugriff …“; der Zwischenrender leitet keinen neuen Treffer ab",
            held && during == "Die Dateien enthalten 1 von 2 Annahmestellen, sortiert nach Name aufsteigend." && OnlyDenial(text) && text.Errors.Count == 0,
            $"angehalten {held}; während: {during}; danach {DeniedText(text)} [{string.Join(", ", ListNames(text))}] {Hint(text)} {text.ErrorText}");

        await sort.Choose("ExportSort", "Ersteller");
        await direction.Choose("ExportDirection", "Absteigend");
        checks.That("AC2", "Offene Annahmestellen: Nach dem letzten Entzug zeigen auch Sortierfeld und Reihenfolge als erste Aktion nur „Kein Zugriff …“",
            OnlyDenial(sort) && OnlyDenial(direction) && sort.Errors.Count == 0 && direction.Errors.Count == 0,
            $"{DeniedText(sort)} [{string.Join(", ", ListNames(sort))}]; {DeniedText(direction)} [{string.Join(", ", ListNames(direction))}]");

        var csv = await Get(client, "export/registrationpoints/csv(fileName='RegistrationPoints')");
        var excel = await Get(client, "export/registrationpoints/excel(fileName='RegistrationPoints')");
        checks.That("AC2", "Offene Annahmestellen: CSV und Excel mit dem bisherigen Cookie antworten 403 ohne Datei",
            csv.Status == HttpStatusCode.Forbidden && !csv.File && excel.Status == HttpStatusCode.Forbidden && !excel.File
            && !csv.Body.Contains(Stock.SecondPointName, StringComparison.Ordinal) && !excel.Body.Contains(Stock.SecondPointName, StringComparison.Ordinal),
            $"{(int)csv.Status} {(int)excel.Status}");
    }

    /// <summary>
    /// Die Tourauswahl der Straßenpflege und des Abholungsfilters ist eine reine Namensauswahl aller Touren. Eine
    /// zusätzliche Rolle Tourteam mit nur Tour Nord verkleinert sie nicht (größerer Umfang gewinnt); Tourliste, Detail,
    /// Vorschau und Dateien bleiben auf den Umfang des Tourteams begrenzt.
    /// </summary>
    public static async Task AC2_TourChoiceWithTourTeam(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Store.Query(services, async db =>
        {
            db.DistributionTours.Add(new DistributionTourEntity { Id = Stock.OstId, Name = Stock.OstName });
            return await db.SaveChangesAsync();
        });
        await Grants.SwitchOn(app);
        const string pflege = "strassenpflege@beispiel.de", leser = "abholungsleser@beispiel.de";
        await Grants.Role(app, "Straßenpflege", Rights.StreetsRead, Rights.StreetsMaintain);
        await Grants.Role(app, "Abholungen lesen", Rights.PickupsRead);
        await Grants.Account(app, pflege, ["Straßenpflege"]);
        await Grants.Account(app, leser, ["Abholungen lesen"]);
        string[] both = [$"{Stock.NordName}={Stock.NordId}", $"{Stock.SuedName}={Stock.SuedId}"];

        List<string> Options(UiSession session, string field) => session.Field(field).All(n => n.Name == "option" && (n.Attr("value") ?? "").Length > 0)
            .Select(o => $"{o.Text().Trim()}={o.Attr("value")}").ToList();
        List<string> AddChoices(UiSession session)
        {
            var grid = session.Tree().All(n => n.Component is RadzenDropDownDataGrid<string> g && g.Name == "CollectionTourId").Single().Component!;
            return ((System.Collections.IEnumerable)grid.GetType().GetProperty("Data")!.GetValue(grid)!).Cast<CollectionTour>()
                .Select(t => $"{t.Name}={t.Id}").Order(StringComparer.Ordinal).ToList();
        }

        async Task<(List<string> Add, List<string> Edit, string Chosen, List<string> Filter, List<string> South)> Choices()
        {
            await using var add = await Open<AddStreet>(services, app, pflege, "street/add");
            await add.WaitFor(() => add.Tree().All(n => n.Component is RadzenDropDownDataGrid<string>).Any(), "„Straße anlegen“ ist geladen");
            await using var edit = await Open<EditStreet>(services, app, pflege, $"street/edit/{Stock.Birkenallee}");
            await edit.WaitFor(() => edit.Tree().All(n => n.Attr("name") == "CollectionTourId").Any(), "Die Birkenallee ist geladen");
            await using var list = await Open<Registrations>(services, app, leser, "registrations");
            await list.WaitFor(() => ListNames(list).Count > 0, "Die Abholungen sind geladen");
            var filter = Options(list, "tour").Where(o => o.Contains("ex-tour", StringComparison.Ordinal)).ToList();
            // Fehlt Tour Süd in der Auswahl, meldet die folgende Prüfung die leere Trefferliste.
            var south = new List<string>();
            if (filter.Contains($"{Stock.SuedName}=tour:{Stock.SuedId}"))
            {
                await list.Choose("tour", Stock.SuedName);
                south = ListNames(list).Order(StringComparer.Ordinal).ToList();
            }
            return (AddChoices(add), Options(edit, "CollectionTourId"), edit.ChosenText("CollectionTourId"), filter, south);
        }

        var before = await Choices();
        await Grants.AddRoles(app, pflege, "Tourteam");
        await Grants.AddRoles(app, leser, "Tourteam");
        await Accounts.Identity(app, async (users, _) =>
        {
            foreach (var email in new[] { pflege, leser })
                if (!(await users.AddClaimAsync((await users.FindByNameAsync(email))!, new Claim(Rights.TourClaimType, Stock.NordId))).Succeeded) return false;
            return true;
        });
        var after = await Choices();
        string Describe((List<string> Add, List<string> Edit, string Chosen, List<string> Filter, List<string> South) c) =>
            $"Anlegen [{string.Join(", ", c.Add)}], Bearbeiten [{string.Join(", ", c.Edit)}] gewählt {c.Chosen}, Filter [{string.Join(", ", c.Filter)}], Süd [{string.Join(", ", c.South)}]";
        foreach (var (label, c) in new[] { ("ohne Tourteam", before), ("mit Tourteam nur für Tour Nord", after) })
        {
            checks.That("AC2", $"Tourauswahl {label}: „Straße anlegen“ und „Birkenallee bearbeiten“ bieten Tour Nord und Tour Süd, Tour Süd ist vorausgewählt; der Abholungsfilter bietet beide Touren und filtert Tour Süd",
                c.Add.SequenceEqual(both) && c.Edit.SequenceEqual(both) && c.Chosen == Stock.SuedName && c.Filter.SequenceEqual([$"{Stock.NordName}=tour:{Stock.NordId}", $"{Stock.SuedName}=tour:{Stock.SuedId}"])
                && c.South.SequenceEqual(["Karl Test", "Mia Platzhalter"]), Describe(c));
        }

        // Die Birkenallee bleibt auf Tour Süd speicherbar, mit Zetteltour und Zettelzahl aus #41.
        await using (var edit = await Open<EditStreet>(services, app, pflege, $"street/edit/{Stock.Birkenallee}"))
        {
            await edit.WaitFor(() => edit.Tree().All(n => n.Attr("name") == "CollectionTourId").Any(), "Die Birkenallee ist geladen");
            await edit.Choose("DistributionTourId", Stock.OstName);
            await edit.Type("DistributionTourFormCount", "25");
            await edit.Save(Pilot.Trigger.SaveButton);
            var stored = await Store.Query(services, db => db.Streets.AsNoTracking().Where(s => s.Id == Stock.Birkenallee)
                .Select(s => new { s.CollectionTourId, s.DistributionTourId, s.DistributionTourFormCount }).SingleAsync());
            checks.That("AC2", "Mit Tourteam nur für Tour Nord speichert die Straßenpflege die Birkenallee auf Tour Süd mit Zettel Ost und 25 Zetteln",
                stored.CollectionTourId == Stock.SuedId && stored.DistributionTourId == Stock.OstId && stored.DistributionTourFormCount == 25
                && edit.Tree().ById("form-error") is null && edit.Errors.Count == 0, $"{stored} {edit.ErrorText}");
        }

        // Der Auswahlzweck erteilt kein Recht: Ein reines Tourteam bekommt auch damit nur Tour Nord, ein Konto ohne Fachrecht nichts.
        await Grants.AddRoles(app, Accounts.TeamNord, "Tourteam");
        await Accounts.Identity(app, async (users, _) => (await users.AddClaimAsync((await users.FindByNameAsync(Accounts.TeamNord))!, new Claim(Rights.TourClaimType, Stock.NordId))).Succeeded);
        var teamOnly = await AsAccount(services, Accounts.TeamNord, async service => (await service.GetCollectionTours(forChoice: true)).Select(t => t.Id).ToList());
        var none = await AsAccount(services, Accounts.TeamSued, service => Refusal(() => service.GetCollectionTours(forChoice: true)));
        checks.That("AC2", "Der Auswahlzweck allein erteilt kein Recht: team-nord@beispiel.de nur mit Tourteam erhält Tour Nord, ein Konto ohne Fachrecht „Kein Zugriff …“",
            teamOnly.SequenceEqual([Stock.NordId]) && none == Rights.Denied(Rights.Missing(Rights.ToursRead)), $"[{string.Join(", ", teamOnly)}] {none}");

        // Tourliste, Detail, Ausgabe und Dateien bleiben im Umfang des Tourteams.
        foreach (var email in new[] { pflege, leser })
        {
            var (listed, chosen, detail, pdf, file) = await AsAccount(services, email, async service =>
                ((await service.GetCollectionTourSummaries()).Select(s => s.Tour.Id).ToList(),
                 (await service.GetCollectionTours(forChoice: true)).Select(t => t.Id).Order(StringComparer.Ordinal).ToList(),
                 await Refusal(() => service.GetCollectionTourDetail(Stock.SuedId)),
                 await Refusal(() => service.GetCollectionTourExport(Stock.SuedId, CollectionTourOutput.Pdf)),
                 await Refusal(() => service.GetCollectionTourExport(Stock.NordId, CollectionTourOutput.File))));
            var (_, cookie, _) = await app.SignIn(email, Accounts.EntryOf(email));
            using var client = app.Client(cookie);
            var southPdf = await Get(client, $"export/collectiontours/{Stock.SuedId}/registrations/pdf");
            var listCsv = await Get(client, "export/collectiontours/csv");
            await using var tours = await Open<CollectionTours>(services, app, email, "collection-tours");
            await tours.WaitFor(() => tours.Tree().All(n => n.Name == "tr").Count() > 1 || DeniedText(tours) is not null, "Die Tourliste ist geladen");
            checks.That("AC2", $"{email} mit Tourteam für Tour Nord: Die Auswahl nennt beide Touren, Tourliste nur Tour Nord, Detail, PDF und Vorschau von Tour Süd „Kein Zugriff …“ beziehungsweise 403, ohne Ausgaberecht keine Datei",
                chosen.SequenceEqual([Stock.NordId, Stock.SuedId]) && listed.SequenceEqual([Stock.NordId])
                && detail == Rights.Denied(Rights.TourNotAssigned) && pdf == Rights.Denied(Rights.TourNotAssigned)
                && file == Rights.Denied(Rights.Missing(Rights.ToursExport))
                && southPdf.Status == HttpStatusCode.Forbidden && !southPdf.File && listCsv.Status == HttpStatusCode.Forbidden && !listCsv.File
                && Text(tours).Contains(Stock.NordName, StringComparison.Ordinal) && !Text(tours).Contains(Stock.SuedName, StringComparison.Ordinal) && tours.Errors.Count == 0,
                $"Auswahl [{string.Join(", ", chosen)}] Liste [{string.Join(", ", listed)}] Detail {detail} PDF {pdf} Datei {file} HTTP {(int)southPdf.Status}/{(int)listCsv.Status} {tours.ErrorText}");
        }
    }

    /// <summary>
    /// Korrektur als Annahme in einer frischen Sitzung: Die Abholung hat eine andere Sitzung erfasst, Straßen und
    /// Annahmestellen hat diese Sitzung nie mit Änderungsverfolgung geladen. Die Rückgabe des Fachdienstes, der Dialog,
    /// die Liste und der Bestand zeigen den gespeicherten Stand.
    /// </summary>
    public static async Task AC3_CorrectAsAnnahme(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        var anna = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Anna Ahorn").Select(r => r.Id).SingleAsync());
        var erik = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Erik Eiche").Select(r => r.Id).SingleAsync());

        // Direkt im Fachdienst, in einem neuen Bereich ohne geladene Stammdaten.
        var direct = await AsAccount(services, Accounts.Annahme, async service =>
        {
            var loaded = (await service.GetRegistrationById(erik))!;
            loaded.Donation = 12;
            loaded.StreetId = Stock.Kastanienweg;
            loaded.Housenumber = 4;
            try { return (Result: await service.UpdateRegistration(Accounts.Annahme, erik, loaded), Error: (string?)null); }
            catch (Exception ex) { return (Result: (Registration?)null, Error: $"{ex.GetType().Name}: {ex.Message}"); }
        });
        checks.That("AC3", "Korrektur als Annahme im Fachdienst: Die Rückgabe trägt Straße, Annahmestelle und Betrag des gespeicherten Stands",
            direct.Error is null && direct.Result is { } r && r.Id == erik && r.StreetId == Stock.Kastanienweg && r.Street == "Kastanienweg 1-20 | Musterstadt"
            && r.RegistrationPointId == Stock.PointId && r.RegistrationPointName == Stock.PointName && r.Donation == 12 && r.Housenumber == 4 && r.UpdatedBy == Accounts.Annahme,
            direct.Error ?? $"{direct.Result?.Street} {direct.Result?.RegistrationPointName} {direct.Result?.Donation}");

        // Über die Liste „Abholungen“ und den Dialog „Abholung bearbeiten“.
        await using var page = await Open<Registrations>(services, app, Accounts.Annahme, "registrations");
        await page.WaitFor(() => page.Tree().ById($"edit-{anna}") is not null, "Liste ist geladen");
        await page.ClickWithoutWaiting(page.Tree().ById($"edit-{anna}")!);
        await page.WaitFor(() => page.DialogOpen<EditRegistration>(), "Bearbeitungsdialog öffnet sich");
        await page.ChangeInDialog<EditRegistration>("Donation", "25");
        await page.SelectDropDownItem<EditRegistration>("StreetId", "Birkenallee 1-30 | Musterstadt");
        await page.SubmitRadzenDialog<EditRegistration>("Speichern");
        await page.WaitFor(() => !page.DialogOpen<EditRegistration>() || Text(page).Contains("nicht gespeichert werden", StringComparison.Ordinal), "Dialog antwortet");
        var row = page.Tree().All(n => n.Name == "tr" && n.All(c => c.HasClass("ctm-row-title") && c.Text().Trim() == "Anna Ahorn").Any())
            .Select(n => Regex.Replace(n.Text(), @"\s+", " ")).SingleOrDefault() ?? "";
        checks.That("AC3", "Korrektur als Annahme im Dialog: Der Dialog schließt ohne Fehlermeldung, die Liste zeigt Anna Ahorn an der Birkenallee auf Tour Süd mit 25 Euro",
            !page.DialogOpen<EditRegistration>() && !Text(page).Contains("Die Abholung konnte nicht gespeichert werden.", StringComparison.Ordinal)
            && row.Contains("Birkenallee 3", StringComparison.Ordinal) && row.Contains("25,00", StringComparison.Ordinal) && row.Contains(Stock.SuedName, StringComparison.Ordinal) && page.Errors.Count == 0,
            $"Dialog offen={page.DialogOpen<EditRegistration>()} Zeile=[{row}] {page.ErrorText}");

        var stored = await Store.Query(services, async db => await db.Registrations.AsNoTracking().Where(x => x.Id == anna || x.Id == erik)
            .Select(x => new { x.Id, x.StreetId, x.RegistrationPointId, x.Donation, x.TreeCount }).ToListAsync());
        var a = stored.Single(x => x.Id == anna);
        var e = stored.Single(x => x.Id == erik);
        checks.That("AC3", "Korrektur als Annahme: Der Bestand aus einem frischen Datenkontext hat Betrag, Straße und Annahmestelle der Korrekturen",
            a.Donation == 25 && a.StreetId == Stock.Birkenallee && a.RegistrationPointId == Stock.PointId && a.TreeCount == 2
            && e.Donation == 12 && e.StreetId == Stock.Kastanienweg && e.RegistrationPointId == Stock.PointId && (await Totals(services)) == "4 Abholungen, 6 Bäume, 65 Euro",
            $"{a} {e} {await Totals(services)}");
    }

    /// <summary>
    /// Löschen einer Straße oder Annahmestelle, während eine zweite Sitzung eine Abholung dorthin verschiebt: Zählen und
    /// Löschen laufen in einer Transaktion mit Sperre. Ohne „Abholungen löschen“ geht keine gespeicherte Abholung verloren,
    /// egal welche Sitzung zuerst speichert. Beide Sitzungen haben je einen eigenen Datenkontext auf derselben SQLite-Datei.
    /// </summary>
    public static async Task AC3_DeleteWhileMovedKeepsPickup(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Store.Query(services, async db =>
        {
            db.RegistrationPoints.Add(new RegistrationPointEntity { Id = Stock.SecondPointId, Name = Stock.SecondPointName, Address = "Rathausplatz 1, 99999 Musterstadt" });
            return await db.SaveChangesAsync();
        });
        await Grants.SwitchOn(app);
        await Grants.Role(app, "Stammdaten", Rights.StreetsRead, Rights.StreetsMaintain);
        await Grants.Account(app, Stamm, ["Stammdaten"]);
        await Grants.Role(app, "Stellen", Rights.PointsRead, Rights.PointsMaintain);
        await Grants.Account(app, "stellen@beispiel.de", ["Stellen"]);
        var given = await Totals(services);
        Task<string> PickupOf(string customer) => Store.Query(services, db => db.Registrations.Where(r => r.Customer == customer).Select(r => r.Id).SingleAsync());
        var erik = await PickupOf("Erik Eiche");
        var karl = await PickupOf("Karl Test");
        Task<Registration> Moved(string id, Action<Registration> change) => Store.Query(services, async db =>
        {
            var row = Registration.FromEntity(await db.Registrations.Include(r => r.Street).Include(r => r.RegistrationPoint).SingleAsync(r => r.Id == id));
            change(row);
            return row;
        });
        // Die Sitzung der Orga, die die Abholung verschiebt. Wie im Korrekturformular kennt ihr Datenkontext Straßen und
        // Annahmestellen schon.
        async Task<AsyncServiceScope> OrgaSession()
        {
            var scope = services.CreateAsyncScope();
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, Accounts.Orga)], "Pilot"));
            await scope.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Streets.LoadAsync();
            await db.RegistrationPoints.LoadAsync();
            return scope;
        }
        static async Task<string> Outcome(Func<Task> action)
        {
            try
            {
                await action();
                return "gespeichert";
            }
            catch (AccessDeniedException ex)
            {
                return ex.Message;
            }
            catch (Exception ex)
            {
                return $"Fehler: {ex.GetType().Name}";
            }
        }

        // Fall 1: Die Straße ist gezählt (keine Abholung) und das Löschen steht unmittelbar bevor; jetzt speichert die
        // zweite Sitzung die Verschiebung. Sie muss warten und scheitert am gelöschten Satz, statt mitgelöscht zu werden.
        var toLinden = await Moved(erik, row => row.StreetId = Stock.Lindenstrasse);
        var (reached, release) = QueryPause.Instance.Arm(sql => sql.Contains("DELETE FROM \"Streets\"", StringComparison.Ordinal));
        Task<string> deleting, moving;
        bool movedDuringDelete;
        try
        {
            deleting = Task.Run(() => Outcome(() => AsAccount(services, Stamm, service => service.DeleteStreet(Stock.Lindenstrasse))));
            await Task.WhenAny(reached, Task.Delay(TimeSpan.FromSeconds(20)));
            moving = Task.Run(() => Outcome(async () =>
            {
                await using var scope = await OrgaSession();
                await scope.ServiceProvider.GetRequiredService<ApplicationDbService>().UpdateRegistration(Accounts.Orga, erik, toLinden);
            }));
            movedDuringDelete = await Task.WhenAny(moving, Task.Delay(TimeSpan.FromSeconds(1))) == moving;
        }
        finally
        {
            release();
            QueryPause.Instance.Disarm();
        }
        var (deleted, moved) = (await deleting, await moving);
        var erikStreet = await Store.Query(services, db => db.Registrations.Where(r => r.Id == erik).Select(r => r.StreetId).SingleOrDefaultAsync());
        var lindenLeft = await Store.Query(services, db => db.Streets.AnyAsync(s => s.Id == Stock.Lindenstrasse));
        checks.That("AC3", "Straße löschen, während eine zweite Sitzung eine Abholung dorthin verschiebt: Die Verschiebung wartet und scheitert, die Abholung bleibt an der Eichenstraße, der Bestand hat weiter vier Abholungen mit 6 Bäumen und 58 Euro",
            reached.IsCompleted && !movedDuringDelete && deleted == "gespeichert" && moved == "Fehler: DbUpdateException"
            && erikStreet == Stock.Eichenstrasse && !lindenLeft && await Totals(services) == given,
            $"Pause erreicht: {reached.IsCompleted}; Verschiebung während des Löschens fertig: {movedDuringDelete}; Löschen: {deleted}; Verschieben: {moved}; Straße der Abholung: {erikStreet}; Lindenstraße da: {lindenLeft}; {await Totals(services)}");

        // Fall 2: Die Verschiebung zur zweiten Annahmestelle ist geschrieben, aber noch nicht bestätigt, als das Löschen
        // beginnt. Das Löschen wartet, zählt danach die Abholung mit und wird abgewiesen.
        var toRathaus = await Moved(karl, row => row.RegistrationPointId = Stock.SecondPointId);
        string? movedFirst;
        Task<string> deletingPoint;
        bool deletedBeforeCommit;
        await using (var scope = await OrgaSession())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync();
            movedFirst = await Outcome(() => scope.ServiceProvider.GetRequiredService<ApplicationDbService>().UpdateRegistration(Accounts.Orga, karl, toRathaus));
            deletingPoint = Task.Run(() => Outcome(() => AsAccount(services, "stellen@beispiel.de", service => service.DeleteRegistrationPoint(Stock.SecondPointId))));
            deletedBeforeCommit = await Task.WhenAny(deletingPoint, Task.Delay(TimeSpan.FromSeconds(1))) == deletingPoint;
            await transaction.CommitAsync();
        }
        var point = await deletingPoint;
        var karlPoint = await Store.Query(services, db => db.Registrations.Where(r => r.Id == karl).Select(r => r.RegistrationPointId).SingleOrDefaultAsync());
        var rathausLeft = await Store.Query(services, db => db.RegistrationPoints.AnyAsync(p => p.Id == Stock.SecondPointId));
        checks.That("AC3", "Annahmestelle löschen, während eine zweite Sitzung eine Abholung dorthin verschiebt: Das Löschen wartet, zählt die Abholung mit und wird abgewiesen, Annahmestelle und Abholung bleiben",
            movedFirst == "gespeichert" && !deletedBeforeCommit
            && point == "Diese Annahmestelle hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht."
            && karlPoint == Stock.SecondPointId && rathausLeft && await Totals(services) == given,
            $"Verschieben: {movedFirst}; Löschen vor dem Bestätigen fertig: {deletedBeforeCommit}; Löschen: {point}; Annahmestelle der Abholung: {karlPoint}; Rathaus da: {rathausLeft}; {await Totals(services)}");
    }

    // ---- AC3: Inventar der Fachdienstmethoden und Adressen ----

    private static string Design() => File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "openspec", "changes", "archive", "2026-12-14-issue-32-rechte-je-rolle", "mockup.html"));

    /// <summary>Das Fachdienst-Inventar des freigegebenen Entwurfs: Methode und die Rechte, von denen eines genügt.</summary>
    public static List<(string Name, string[] Rights)> ServiceInventory()
    {
        var block = Regex.Match(Design(), @"const SERVICE = \[(.*?)\]\.map", RegexOptions.Singleline).Groups[1].Value;
        return Regex.Matches(block, @"\['(\w+)', \[([^\]]*)\], '[^']*'\]")
            .Select(m => (m.Groups[1].Value, Regex.Matches(m.Groups[2].Value, "'([^']+)'").Select(r => r.Groups[1].Value).ToArray())).ToList();
    }

    /// <summary>Die Seiten und GET-Adressen des freigegebenen Entwurfs mit ihrem Modus.</summary>
    public static List<(string Method, string Path, string Mode)> RouteInventory()
    {
        var block = Regex.Match(Design(), @"const ROUTES = \[(.*?)\]\.map", RegexOptions.Singleline).Groups[1].Value;
        return Regex.Matches(block, @"\['(\w+)', (?:'([^']*)'|""([^""]*)""), (?:'([^']*)'|(ADMIN))")
            .Select(m => (m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value, m.Groups[5].Success ? Rights.Admin : m.Groups[4].Value)).ToList();
    }

    /// <summary>Ein Konto je Recht, mit genau diesem Recht und dem Leserecht, das der Editor mitsetzt; Umfang „Alle Touren“.</summary>
    private static async Task<Dictionary<string, string>> OneRightAccounts(AppBackend app)
    {
        var accounts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var right in Rights.Catalog)
        {
            var claims = right.Needs.Append(right.Id).Select(id => Rights.ClaimValue(id, Rights.AllTours)).ToArray();
            await Grants.Role(app, $"Nur {right.Id}", claims);
            var email = $"nur-{right.Id.Replace('.', '-')}@beispiel.de";
            await Grants.Account(app, email, [$"Nur {right.Id}"]);
            accounts[right.Id] = email;
        }

        return accounts;
    }

    /// <summary>Argumente für einen Aufruf, der nur die Prüfung erreicht: unbekannte Ids, leere Objekte, kein Löschen.</summary>
    private static object?[] ArgumentsFor(MethodInfo method, string? right) => method.GetParameters().Select(parameter =>
        parameter.ParameterType == typeof(string) ? "gibt-es-nicht"
        // Die Tourauswahl (GetCollectionTours) ist der Zweck der Rechte, die sie gewähren; „Sammeltouren lesen“ prüft die Liste.
        : parameter.ParameterType == typeof(bool) && parameter.Name == "forChoice" ? right is Rights.PickupsRead or Rights.StreetsMaintain
        : parameter.ParameterType == typeof(bool) ? true
        : parameter.ParameterType == typeof(CollectionTourOutput) ? (right == Rights.ToursExport ? CollectionTourOutput.File : CollectionTourOutput.Pdf)
        : parameter.ParameterType == typeof(CancellationToken) ? CancellationToken.None
        : (object?)null).ToArray();

    private static async Task Invoke(ApplicationDbService service, MethodInfo method, string? right)
    {
        var result = method.Invoke(service, ArgumentsFor(method, right));
        if (result is Task task) await task;
    }

    /// <summary>
    /// Ruft eine Datei ab wie die App im Betrieb: Das PDF einer Zetteltour liest sein Hintergrundbild aus „wwwroot“ im
    /// Arbeitsverzeichnis, das im Container das Verzeichnis der App ist. Der Lauf startet im Wurzelverzeichnis des Repositorys.
    /// </summary>
    private static async Task<(HttpStatusCode Status, string Body, bool File)> FileAsApp(HttpClient client, string path)
    {
        var appDirectory = Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager");
        var before = Environment.CurrentDirectory;
        Environment.CurrentDirectory = appDirectory;
        try
        {
            return await Get(client, path);
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }
    }

    public static async Task AC3_Inventory(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.Account(app, Grants.Neu, []);
        var single = await OneRightAccounts(app);
        var given = await Totals(services);

        var inventory = ServiceInventory();
        // Der Start liefert ein eigenes Lesemodell. Die Rechte der alten Abfrage gelten unverändert.
        var overviewIndex = inventory.FindIndex(entry => entry.Name == "GetRegistrationEntities");
        inventory[overviewIndex] = (nameof(ApplicationDbService.GetPickupOverview), inventory[overviewIndex].Rights);
        // P4 und der Sammeldruck ergänzen den ursprünglichen Entwurf.
        inventory.Add((nameof(ApplicationDbService.GetDistributionTourSummaries), [Rights.FlyersRead]));
        inventory.Add((nameof(ApplicationDbService.GetDistributionTourDetail), [Rights.FlyersRead]));
        inventory.Add((nameof(ApplicationDbService.GetDistributionTourStreetNames), [Rights.FlyersRead]));
        inventory.Add((nameof(ApplicationDbService.GetDistributionTourExports), [Rights.FlyersRead]));
        inventory.Add((nameof(ApplicationDbService.GetDistributionTourPrintPreview), [Rights.FlyersRead]));
        var methods = typeof(ApplicationDbService).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName).ToList();
        var names = methods.Select(m => m.Name).Distinct().Order(StringComparer.Ordinal).ToList();
        checks.That("AC3", "Jede öffentliche Methode des Fachdienstes steht im Inventar des Entwurfs und umgekehrt",
            inventory.Count > 30 && names.SequenceEqual(inventory.Select(i => i.Name).Order(StringComparer.Ordinal)), $"Quelltext: {string.Join(", ", names.Except(inventory.Select(i => i.Name)))}; Entwurf: {string.Join(", ", inventory.Select(i => i.Name).Except(names))}");

        var open = new List<string>();
        var closed = new List<string>();
        foreach (var (name, rights) in inventory.Where(i => !i.Rights.Contains("technisch")))
        {
            var method = methods.Single(m => m.Name == name);
            var refusal = await Refusal(() => AsAccount(services, Grants.Neu, service => Invoke(service, method, null).ContinueWith(t => t.IsFaulted ? throw t.Exception!.InnerException! : 0)));
            if (refusal is null) open.Add(name);
            foreach (var right in rights)
            {
                // Mit „Abholungen erfassen“ liest GetPickupRowById nur selbst Erfasstes; das belegt E10.
                if (name == nameof(ApplicationDbService.GetPickupRowById) && right == Rights.PickupsCreate) continue;
                var allowed = await Refusal(() => AsAccount(services, single[right], service => Invoke(service, method, right).ContinueWith(t => t.IsFaulted ? throw t.Exception!.InnerException! : 0)));
                if (allowed is not null) closed.Add($"{name} mit {right}: {allowed}");
            }
        }
        checks.That("AC3", "Jede Methode des Fachdienstes weist ein Konto ohne Fachrecht mit der Zugriffsmeldung ab und lässt jedes ihrer Inventar-Rechte zu",
            open.Count == 0 && closed.Count == 0, $"offen ohne Recht: {string.Join(", ", open)}; abgewiesen mit Recht: {string.Join(" | ", closed)}");
        checks.That("AC3", "Abgewiesene und geprüfte Aufrufe lassen den Bestand unverändert", await Totals(services) == given, await Totals(services));

        // Auswahllisten liefern nur, was das Formular braucht.
        var choices = await AsAccount(services, single[Rights.PickupsCreate], async service =>
            ((await service.GetRegistrationPoints()).ToList(), (await service.GetStreets()).ToList(), await Refusal(() => service.GetCollectionTours())));
        checks.That("AC3", "Mit „Abholungen erfassen“ liefern Annahmestellen nur Id und Name und Straßen nur Name, Ort, Bereich und Tour",
            choices.Item1.All(p => p.Name is not null && string.IsNullOrEmpty(p.Address) && string.IsNullOrEmpty(p.CreatedBy)) && choices.Item2.Count == 5
            && choices.Item2.All(s => string.IsNullOrEmpty(s.CreatedBy) && s.DistributionTourId is null && s.DistributionTourFormCount == 0)
            && choices.Item2.Single(s => s.Id == Stock.Ahornweg).CollectionTour?.Name == Stock.NordName && choices.Item3 is not null,
            $"{choices.Item1.Count} Stellen, {choices.Item2.Count} Straßen, Touren: {choices.Item3}");

        // Seiten: das Recht jeder Seite nach dem Inventar.
        var routes = RouteInventory();
        routes.Add(("GET", "/export/distributiontours/pdf", Rights.FlyersRead));
        var pages = routes.Where(r => r.Method == "SEITE").Select(r =>
        {
            var path = Regex.Replace(r.Path, @"\{[^}]+\}", "x1").TrimStart('/');
            var need = PageRights.For(path)?.Right;
            var expected = Rights.Find(r.Mode) is not null ? r.Mode : null;
            return need == expected ? null : $"{r.Path}: {need ?? "-"} statt {expected ?? "-"}";
        }).OfType<string>().ToList();
        checks.That("AC3", "Jede Seite des Inventars verlangt genau ihr Recht; Start, Mehr, Profil, Anmeldung und Registrieren nur die Anmeldung",
            routes.Count(r => r.Method == "SEITE") > 25 && pages.Count == 0, string.Join(", ", pages));

        // Nach dem Entwurf ergänzte Adressen und die für sie erforderlichen Rechte.
        var later = new Dictionary<string, string?> { ["/registration-point/edit/{Id}"] = Rights.PointsMaintain, ["/street/edit/{Id}"] = Rights.StreetsMaintain, ["/distribution-tour/edit/{Id}"] = Rights.FlyersMaintain, ["/forgot-password"] = null,
            ["/jahresberichte"] = Rights.Money, ["/collection-tours/{TourId}/run"] = Rights.ToursRead, ["/collection-tours/map"] = Rights.ToursRead, ["/einsatz"] = null };
        var listed = routes.Where(r => r.Method == "SEITE").Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sourcePages = typeof(App).Assembly.GetTypes().SelectMany(t => t.GetCustomAttributes<RouteAttribute>()).Select(a => a.Template).Distinct().ToList();
        var unlisted = sourcePages.Where(p => !listed.Contains(p)).Select(p =>
            !later.TryGetValue(p, out var right) ? $"{p}: nicht im Inventar"
            : PageRights.For(Regex.Replace(p, @"\{[^}]+\}", "x1").TrimStart('/'))?.Right == right ? null
            : $"{p}: {PageRights.For(p.TrimStart('/'))?.Right ?? "-"} statt {right ?? "-"}").OfType<string>().ToList();
        checks.That("AC3", "Jede Seite des Quelltexts steht im Inventar; /registration-point/edit/{Id} verlangt „Annahmestellen pflegen“, /forgot-password nur die Anmeldeseite",
            sourcePages.Count > 25 && unlisted.Count == 0 && later.Keys.All(sourcePages.Contains)
            && PageRights.For("collection-tours/x1/run")?.TourId == "x1"
            && PageRights.For("collection-tours/map")?.TourId == null, string.Join(", ", unlisted));

        // Dateiadressen: ohne ihr Recht 403 ohne Datei, mit ihrem Recht die Datei; Namens- und Parametervarianten gleich.
        var files = routes.Where(r => r.Method == "GET" && r.Path.StartsWith("/export/", StringComparison.Ordinal)).ToList();
        var wrong = new List<string>();
        using var neu = await Grants.ClientOf(app, Grants.Neu);
        foreach (var (_, path, mode) in files)
        {
            var address = path.TrimStart('/').Replace("{collectionTourId}", Stock.NordId).Replace("{distributionTourId}", Stock.WestId);
            using var owner = await Grants.ClientOf(app, single[mode]);
            foreach (var variant in new[] { address, $"{address}(fileName='Liste')", $"{address}?$top=1" })
            {
                var refused = await Get(neu, variant);
                var granted = await FileAsApp(owner, variant);
                // Ein PDF beginnt mit „%PDF“, auch das einer Zetteltour mit dem Hintergrundbild der App.
                var passed = granted.Status == HttpStatusCode.OK && granted.File
                    && (!path.EndsWith("/pdf", StringComparison.Ordinal) || granted.Body.StartsWith("%PDF", StringComparison.Ordinal));
                if (refused.Status != HttpStatusCode.Forbidden || refused.File || !passed)
                    wrong.Add($"{variant}: ohne {(int)refused.Status}, mit {(int)granted.Status}");
            }
        }
        checks.That("AC3", "Jede Dateiadresse des Inventars samt Dateinamen- und Parametervariante: ohne ihr Recht 403 ohne Datei, mit ihrem Recht die Datei (PDF beginnt mit „%PDF“, auch bei der Zetteltour)",
            files.Count == 15 && wrong.Count == 0, string.Join(" | ", wrong));
        using var orga = await Grants.ClientOf(app, Accounts.Orga);
        var badParameters = new List<string>();
        foreach (var variant in new[] { "export/registrations/csv?$filter=GibtEsNicht%20eq%201", "export/streets/excel?$orderby=GibtEsNicht", "export/collectiontours/csv?$filter=Donation%20gt%200",
                     $"export/collectiontours/{Stock.NordId}/registrations/csv?$filter=Donation%20gt%200", $"export/collectiontours/{Stock.NordId}/registrations/pdf?$orderby=Phone" })
        {
            var response = await Get(orga, variant);
            if (response.Status != HttpStatusCode.BadRequest || response.File) badParameters.Add($"{variant}: {(int)response.Status}");
        }
        checks.That("AC3", "Parameter auf Felder, die die Ausgabe nicht enthält, antworten 400 ohne Datei", badParameters.Count == 0, string.Join(" | ", badParameters));
    }

    // ---- AC2, AC3: offene Tourliste, Vorschau gleich Datei, Feldgrenzen der Dateien, Zettel- und Startseite ----

    private static List<string> TourRows(UiSession session) => session.Tree().All(n => n.Name == "tr" && n.Attr("data-tour-id") is not null).Select(n => n.Attr("data-tour-id")!).ToList();

    public static async Task AC2_OpenTourListSearch(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.AddRoles(app, Accounts.TeamNord, "Tourteam");
        var teamNord = (await Accounts.Find(app, Accounts.TeamNord))!.Id;
        await Accounts.Identity(app, async (users, _) => (await users.AddClaimsAsync((await users.FindByIdAsync(teamNord))!,
            [new Claim(Rights.TourClaimType, Stock.NordId), new Claim(Rights.TourClaimType, Stock.SuedId)])).Succeeded);
        await using var list = await Open<CollectionTours>(services, app, Accounts.TeamNord, "collection-tours");
        await list.WaitFor(() => TourRows(list).Count > 0, "Die Tourliste ist geladen");
        var before = TourRows(list);

        using var orga = await Grants.ClientOf(app, Accounts.Orga);
        using var unassign = await orga.PatchAsync($"odata/Identity/ApplicationUsers('{teamNord}')",
            Grants.Json(new { Roles = new[] { new { Name = "Tourteam" } }, CollectionTours = new[] { Stock.SuedId } }));
        await list.Type("TourSearch", "Tour");
        var afterUnassign = TourRows(list);
        var unassignText = Text(list);

        await app.SignInUi(Accounts.Orga, Accounts.EntryOf(Accounts.Orga));
        await using (var editor = await Editor.Open(services, await Grants.RoleId(app, "Tourteam")))
        {
            await Editor.Tick(editor, Rights.ToursOperate, false);
            await Editor.Tick(editor, Rights.ToursPrint, false);
            await Editor.Tick(editor, Rights.ToursRead, false);
            await Editor.Save(editor);
        }
        await list.Type("TourSearch", "Süd");
        checks.That("AC2", "Offene Sammeltourenliste: Nach dem Entzug der Zuordnung zu Tour Nord zeigt die nächste Suche nur Tour Süd, nach dem Entzug von „Sammeltouren lesen“ „Kein Zugriff“ ohne Tour",
            before.SequenceEqual([Stock.NordId, Stock.SuedId]) && unassign.StatusCode == HttpStatusCode.NoContent && afterUnassign.SequenceEqual([Stock.SuedId]) && !unassignText.Contains("Pritsche 1", StringComparison.Ordinal)
            && DeniedText(list) == Rights.Denied(Rights.Missing(Rights.ToursRead)) && TourRows(list).Count == 0 && !Text(list).Contains(Stock.SuedName, StringComparison.Ordinal) && list.Errors.Count == 0,
            $"vorher [{string.Join(", ", before)}], ohne Zuordnung [{string.Join(", ", afterUnassign)}], danach {DeniedText(list)} {list.ErrorText}");
    }

    /// <summary>
    /// Blättern, Seitenlänge und Filter der offenen Sammeltourenliste und der allgemeinen Straßenliste sind Fachaktionen:
    /// Nach einem gespeicherten Entzug zeigen sie den neuen Stand, keine Zeile aus dem vorher geladenen Umfang.
    /// </summary>
    public static async Task AC2_OpenListsNextAction(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Store.Query(services, async db =>
        {
            for (var i = 0; i < 10; i++)
                db.CollectionTours.Add(new CollectionTourEntity { Id = $"ex-tour-west-{i}", Name = $"Tour West {i}" });
            return await db.SaveChangesAsync();
        });
        const string blaettern = "blaettern@beispiel.de", laenge = "seitenlaenge@beispiel.de", strassen = "strassen@beispiel.de";
        var all = Rights.ClaimValue(Rights.ToursRead, Rights.AllTours);
        await Grants.Role(app, "Touren blättern", all);
        await Grants.Role(app, "Touren Seitenlänge", all);
        await Grants.Role(app, "Straßen lesen", Rights.StreetsRead);
        await Grants.Account(app, blaettern, ["Touren blättern"]);
        await Grants.Account(app, laenge, ["Touren Seitenlänge"], [Stock.NordId]);
        await Grants.Account(app, strassen, ["Straßen lesen"]);
        Task<bool> Change(string role, string? remove, string? add) => Accounts.Identity(app, async (_, roles) =>
        {
            var found = (await roles.FindByNameAsync(role))!;
            if (remove is not null && !(await roles.RemoveClaimAsync(found, new Claim(Rights.ClaimType, remove))).Succeeded) return false;
            return add is null || (await roles.AddClaimAsync(found, new Claim(Rights.ClaimType, add))).Succeeded;
        });

        // Blättern nach dem Entzug von „Sammeltouren lesen“: die Zugriffsmeldung statt der zweiten Seite.
        await using (var list = await Open<CollectionTours>(services, app, blaettern, "collection-tours"))
        {
            await list.WaitFor(() => TourRows(list).Count == 10, "Die erste Seite der Tourliste ist geladen");
            var revoked = await Change("Touren blättern", all, null);
            await list.Click(list.NativeButton("Weiter"));
            checks.That("AC2", "Offene Sammeltourenliste: Nach dem Entzug von „Sammeltouren lesen“ zeigt „Weiter“ „Kein Zugriff …“ und keine Tour",
                revoked && DeniedText(list) == Rights.Denied(Rights.Missing(Rights.ToursRead)) && TourRows(list).Count == 0
                && !Text(list).Contains("Tour West", StringComparison.Ordinal) && list.Errors.Count == 0,
                $"{DeniedText(list)} [{string.Join(", ", TourRows(list))}] {list.ErrorText}");
        }

        // Größere Seitenlänge nach dem Wechsel auf „Zugeordnete Touren“: nur die zugeordnete Tour Nord.
        await using (var list = await Open<CollectionTours>(services, app, laenge, "collection-tours"))
        {
            await list.WaitFor(() => TourRows(list).Count == 10, "Die erste Seite der Tourliste ist geladen");
            var narrowed = await Change("Touren Seitenlänge", all, Rights.ClaimValue(Rights.ToursRead, Rights.AssignedTours));
            await list.Dispatch(list.Tree().ById("tour-page-size")!, "onchange", new ChangeEventArgs { Value = "50" });
            checks.That("AC2", "Offene Sammeltourenliste: Nach dem Wechsel auf „Zugeordnete Touren“ zeigt die größere Seitenlänge nur Tour Nord",
                narrowed && TourRows(list).SequenceEqual([Stock.NordId]) && !Text(list).Contains("Tour West", StringComparison.Ordinal) && list.Errors.Count == 0,
                $"[{string.Join(", ", TourRows(list))}] {list.ErrorText}");
        }

        // Zwischenrender (F22): Solange die frische Prüfung einer Aktion noch wartet, rendert die Liste schon einmal. Dieser
        // Render darf nach dem Entzug keine Tour zeigen, die vorher nicht schon zu sehen war: weder beim Blättern noch bei
        // größerer Seitenlänge oder einer neuen Suche. Die Abfrage wird dazu angehalten, wie es eine langsame Datenbank tut.
        const string zwischenWeiter = "zwischen-weiter@beispiel.de", zwischenLaenge = "zwischen-laenge@beispiel.de", zwischenSuche = "zwischen-suche@beispiel.de";
        await Grants.Role(app, "Touren Zwischenstand Weiter", all);
        await Grants.Role(app, "Touren Zwischenstand Länge", all);
        await Grants.Role(app, "Touren Zwischenstand Suche", all);
        await Grants.Account(app, zwischenWeiter, ["Touren Zwischenstand Weiter"]);
        await Grants.Account(app, zwischenLaenge, ["Touren Zwischenstand Länge"], [Stock.NordId]);
        await Grants.Account(app, zwischenSuche, ["Touren Zwischenstand Suche"]);
        async Task<(bool Held, List<string> During)> Held(UiSession list, Func<Task> action)
        {
            var (reached, release) = QueryPause.Instance.Arm();
            try
            {
                await action();
                var held = await Task.WhenAny(reached, Task.Delay(TimeSpan.FromSeconds(30))) == reached;
                return (held, TourRows(list));
            }
            finally
            {
                release();
                QueryPause.Instance.Disarm();
            }
        }

        await using (var list = await Open<CollectionTours>(services, app, zwischenWeiter, "collection-tours"))
        {
            await list.WaitFor(() => TourRows(list).Count == 10, "Die erste Seite der Tourliste ist geladen");
            var shown = TourRows(list);
            var revoked = await Change("Touren Zwischenstand Weiter", all, null);
            var (held, during) = await Held(list, () => list.ClickWithoutWaiting(list.NativeButton("Weiter")));
            await list.WaitFor(() => DeniedText(list) is not null, "Die Zugriffsmeldung erscheint nach dem Entzug");
            checks.That("AC2", "Offene Sammeltourenliste: Während „Weiter“ die Rechte noch prüft, zeigt die Liste keine neue Tour; danach „Kein Zugriff …“",
                revoked && held && during.All(shown.Contains) && DeniedText(list) == Rights.Denied(Rights.Missing(Rights.ToursRead)) && TourRows(list).Count == 0 && list.Errors.Count == 0,
                $"angehalten {held}; vorher [{string.Join(", ", shown)}], während [{string.Join(", ", during)}]; {DeniedText(list)} {list.ErrorText}");
        }

        await using (var list = await Open<CollectionTours>(services, app, zwischenLaenge, "collection-tours"))
        {
            await list.WaitFor(() => TourRows(list).Count == 10, "Die erste Seite der Tourliste ist geladen");
            var shown = TourRows(list);
            var narrowed = await Change("Touren Zwischenstand Länge", all, Rights.ClaimValue(Rights.ToursRead, Rights.AssignedTours));
            var (held, during) = await Held(list, async () =>
            {
                var select = list.Tree().ById("tour-page-size")!;
                _ = list.Dispatch(select, "onchange", new ChangeEventArgs { Value = "50" });
                await Task.Delay(100);
            });
            await list.WaitFor(() => TourRows(list).SequenceEqual([Stock.NordId]), "Nach der Prüfung zeigt die Liste nur Tour Nord");
            checks.That("AC2", "Offene Sammeltourenliste: Während die größere Seitenlänge die Rechte noch prüft, zeigt die Liste keine neue Tour; danach nur Tour Nord",
                narrowed && held && during.All(shown.Contains) && list.Errors.Count == 0,
                $"angehalten {held}; vorher [{string.Join(", ", shown)}], während [{string.Join(", ", during)}]; danach [{string.Join(", ", TourRows(list))}] {list.ErrorText}");
        }

        await using (var list = await Open<CollectionTours>(services, app, zwischenSuche, "collection-tours"))
        {
            await list.WaitFor(() => TourRows(list).Count == 10, "Die erste Seite der Tourliste ist geladen");
            var shown = TourRows(list);
            var hidden = Enumerable.Range(0, 10).Select(i => $"ex-tour-west-{i}").First(id => !shown.Contains(id));
            var name = $"Tour West {hidden["ex-tour-west-".Length..]}";
            var revoked = await Change("Touren Zwischenstand Suche", all, null);
            var (held, during) = await Held(list, async () =>
            {
                var input = list.Tree().ById("tour-search")!;
                _ = list.Dispatch(input, "oninput", new ChangeEventArgs { Value = name });
                await Task.Delay(100);
            });
            await list.WaitFor(() => DeniedText(list) is not null, "Die Zugriffsmeldung erscheint nach dem Entzug");
            checks.That("AC2", "Offene Sammeltourenliste: Während die Suche nach einer noch nicht gezeigten Tour die Rechte prüft, erscheint sie nicht; danach „Kein Zugriff …“",
                revoked && held && during.All(shown.Contains) && !during.Contains(hidden) && DeniedText(list) == Rights.Denied(Rights.Missing(Rights.ToursRead)) && TourRows(list).Count == 0 && list.Errors.Count == 0,
                $"angehalten {held}; gesucht {name}; während [{string.Join(", ", during)}]; {DeniedText(list)} {list.ErrorText}");
        }

        // Filter der allgemeinen Straßenliste: frisch gelesen, nach dem Entzug von „Straßen lesen und ausgeben“ keine Zeile.
        await using (var streets = await Open<ChristmasTreeManager.Components.Pages.Streets>(services, app, strassen, "streets"))
        {
            await streets.WaitFor(() => Text(streets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßenliste ist geladen");
            await FilterColumn<Street>(streets, "Name", "Eichen");
            var filtered = Text(streets);
            var revoked = await Change("Straßen lesen", Rights.StreetsRead, null);
            await FilterColumn<Street>(streets, "Name", "weg");
            checks.That("AC2", "Offene Straßenliste: Der Filter liest frisch (nur Eichenstraße); nach dem Entzug von „Straßen lesen und ausgeben“ zeigt der nächste Filter „Kein Zugriff …“ ohne Zeile",
                filtered.Contains("Eichenstraße", StringComparison.Ordinal) && !filtered.Contains("Ahornweg", StringComparison.Ordinal)
                && revoked && DeniedText(streets) == Rights.Denied(Rights.Missing(Rights.StreetsRead))
                && !Text(streets).Contains("Ahornweg", StringComparison.Ordinal) && !Text(streets).Contains("Eichenstraße", StringComparison.Ordinal) && streets.Errors.Count == 0,
                $"gefiltert: {filtered.Contains("Ahornweg", StringComparison.Ordinal)}; danach {DeniedText(streets)} {streets.ErrorText}");
        }

        foreach (var filter in new[] { "sammlung", "zettel" })
        {
            await using var missing = await Open<Streets>(services, app, Accounts.Orga, $"streets?ohne={filter}");
            await missing.WaitFor(() => Text(missing).Contains("Lindenstraße", StringComparison.Ordinal), "Straße ohne Tour ist sichtbar");
            var before = Text(missing);
            await FilterColumn<Street>(missing, "Name", "Eichen");
            var after = Text(missing);
            checks.That("AC2", $"Startfilter {filter} und Spaltenfilter wirken zusammen",
                !before.Contains("Ahornweg") && !after.Contains("Lindenstraße")
                && before.Contains("Eichenstraße") == (filter == "zettel")
                && after.Contains("Eichenstraße") == (filter == "zettel")
                && missing.Errors.Count == 0, $"{before} -> {after} {missing.ErrorText}");
        }

        // Der Filter auf die Spalte einer Verknüpfung wirkt weiter, auch für Straßen ohne Sammeltour (Lindenstraße).
        await using (var streets = await Open<ChristmasTreeManager.Components.Pages.Streets>(services, app, Accounts.Orga, "streets"))
        {
            await streets.WaitFor(() => Text(streets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßenliste der Orga ist geladen");
            await streets.Run(() =>
            {
                ((RadzenDataGrid<Street>)streets.Tree().All(n => n.Component is RadzenDataGrid<Street>).Single().Component!).OrderBy("CollectionTour.Name");
                return Task.CompletedTask;
            });
            var sorted = Text(streets);
            await FilterColumn<Street>(streets, "CollectionTour.Name", "Süd");
            var shown = Text(streets);
            checks.That("AC2", "Straßenliste: Sortieren nach „Sammlungstour“ und der Filter darauf zeigen ohne Fehler bei einer Straße ohne Tour nur die Straßen von Tour Süd",
                sorted.Contains("Lindenstraße", StringComparison.Ordinal) && shown.Contains("Birkenallee", StringComparison.Ordinal) && shown.Contains("Kastanienweg", StringComparison.Ordinal)
                && !shown.Contains("Ahornweg", StringComparison.Ordinal) && !shown.Contains("Lindenstraße", StringComparison.Ordinal) && streets.Errors.Count == 0,
                $"{shown} {streets.ErrorText}");
        }

        // Der Filter auf eine Datumsspalte wie bisher: Erstelldatum enthält die Jahreszahl.
        await using (var streets = await Open<ChristmasTreeManager.Components.Pages.Streets>(services, app, Accounts.Orga, "streets"))
        {
            await streets.WaitFor(() => Text(streets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßenliste der Orga ist geladen");
            var year = await Store.Query(services, db => db.Streets.Where(s => s.Id == Stock.Ahornweg).Select(s => s.CreatedAt.Year).SingleAsync());
            await FilterColumn<Street>(streets, "CreatedAt", year.ToString(CultureInfo.InvariantCulture));
            var shown = Text(streets);
            checks.That("AC2", "Straßenliste: Der Filter auf „Erstelldatum“ zeigt die Straßen weiter ohne Fehler",
                shown.Contains("Ahornweg", StringComparison.Ordinal) && shown.Contains("Lindenstraße", StringComparison.Ordinal) && streets.Errors.Count == 0,
                $"{shown} {streets.ErrorText}");
        }
    }

    private static async Task<Node> OpenExport(UiSession session)
    {
        await session.ClickWithoutWaiting(session.NativeButton("Exportieren"));
        await session.WaitFor(() => session.DialogOpen<CollectionTourExportDialog>()
            && (session.DialogNode<CollectionTourExportDialog>().ById("tour-export-count") is not null || session.DialogNode<CollectionTourExportDialog>().ById("tour-export-denied") is not null), "Der Exportdialog ist geladen");
        return session.DialogNode<CollectionTourExportDialog>();
    }

    public static async Task AC3_PreviewEqualsFile(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        const string mix = "mix@beispiel.de";
        await Grants.Role(app, "Touren lesen", Rights.ClaimValue(Rights.ToursRead, Rights.AllTours));
        await Grants.Role(app, "Touren ausgeben", Rights.ClaimValue(Rights.ToursRead, Rights.AssignedTours), Rights.ClaimValue(Rights.ToursExport, Rights.AssignedTours));
        await Grants.Account(app, mix, ["Touren lesen", "Touren ausgeben"], [Stock.SuedId]);
        using var client = await Grants.ClientOf(app, mix);

        await using var list = await Open<CollectionTours>(services, app, mix, "collection-tours");
        await list.WaitFor(() => TourRows(list).Count > 0, "Die Tourliste ist geladen");
        var listed = TourRows(list);
        var dialog = await OpenExport(list);
        var count = dialog.ById("tour-export-count")!.Text().Trim();
        var preview = Regex.Replace(dialog.ById("tour-export-preview")!.Text(), @"\s+", " ");
        var file = await Get(client, "export/collectiontours/csv");
        var paged = await Get(client, "export/collectiontours/csv?$top=1");
        checks.That("AC3", "Lesen für alle Touren, Datei nur für zugeordnete: Die Liste zeigt alle Touren, Vorschau und Datei nur Tour Süd, auch mit $top=1",
            listed.Count >= 2 && count == "1" && preview.Contains(Stock.SuedName, StringComparison.Ordinal) && !preview.Contains(Stock.NordName, StringComparison.Ordinal)
            && file.Status == HttpStatusCode.OK && file.Body.Contains(Stock.SuedName, StringComparison.Ordinal) && !file.Body.Contains(Stock.NordName, StringComparison.Ordinal)
            && file.Body.Trim().Split('\n').Length == 2 && paged.Body.Contains(Stock.SuedName, StringComparison.Ordinal) && paged.Body.Trim().Split('\n').Length == 2,
            $"Liste [{string.Join(", ", listed)}], Vorschau {count}: {preview}; Datei: {file.Body}; $top=1: {paged.Body}");
        await list.EscapeRadzenDialog();

        // Im Tourdetail erscheint „Exportieren“ nur, wenn ein Ausgaberecht die geöffnete Tour erreicht: bei Tour Süd, nicht bei Tour Nord.
        static bool ExportOffered(UiSession session) => session.Tree().All(n => n.Name == "button" && n.Text().Trim() == "Exportieren").Any();
        await using (var nord = await Open<RegistrationsForCollectionTour>(services, app, mix, $"collection-tours/{Stock.NordId}/registrations"))
        await using (var sued = await Open<RegistrationsForCollectionTour>(services, app, mix, $"collection-tours/{Stock.SuedId}/registrations"))
        {
            await nord.WaitFor(() => nord.Headings().Contains(Stock.NordName), "Tour Nord ist geladen");
            await sued.WaitFor(() => sued.Headings().Contains(Stock.SuedName), "Tour Süd ist geladen");
            checks.That("AC3", "Lesen für alle Touren, Ausgabe nur für zugeordnete: Das Tourdetail von Tour Nord zeigt die Tour ohne „Exportieren“, das von Tour Süd mit",
                !ExportOffered(nord) && ExportOffered(sued) && Text(nord).Contains("Anna Ahorn", StringComparison.Ordinal) && nord.Errors.Count == 0 && sued.Errors.Count == 0,
                $"Nord {ExportOffered(nord)}, Süd {ExportOffered(sued)} {nord.ErrorText} {sued.ErrorText}");
        }

        // Nach dem Entzug des Dateirechts zeigt der neu geöffnete Dialog der offenen Liste die Meldung und keine Tour.
        var mixId = (await Accounts.Find(app, mix))!.Id;
        using var orga = await Grants.ClientOf(app, Accounts.Orga);
        using var revoke = await orga.PatchAsync($"odata/Identity/ApplicationUsers('{mixId}')", Grants.Json(new { Roles = new[] { new { Name = "Touren lesen" } } }));
        dialog = await OpenExport(list);
        var deniedText = dialog.ById("tour-export-denied")?.Text().Trim();
        checks.That("AC3", "Nach dem Entzug von „Sammellisten als Datei ausgeben“ zeigt der neu geöffnete Exportdialog „Kein Zugriff …“ ohne Vorschau, Zeilen oder Tour; die Datei antwortet 403",
            revoke.StatusCode == HttpStatusCode.NoContent && deniedText == Rights.Denied(Rights.Missing(Rights.ToursExport)) && dialog.ById("tour-export-preview") is null
            && !Regex.Replace(dialog.Text(), @"\s+", " ").Contains("Tour ", StringComparison.Ordinal) && (await Get(client, "export/collectiontours/csv")).Status == HttpStatusCode.Forbidden && list.Errors.Count == 0,
            $"{(int)revoke.StatusCode} {deniedText} {list.ErrorText}");
    }

    public static async Task AC3_FileFieldsAndPages(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        using var orga = await Grants.ClientOf(app, Accounts.Orga);
        string Q(string value) => Uri.EscapeDataString(value);
        var given = await Totals(services);

        // Auswahl, Erweiterung, Filter und Sortierung auf Felder, die die Datei nicht enthält: 400 ohne Datei.
        var bad = new List<string>();
        foreach (var path in new[]
        {
            "export/registrations/csv?$select=GibtEsNicht", "export/registrations/excel?$select=Customer,SecurityStamp", "export/streets/csv?$expand=Registrations",
            $"export/registrationpoints/csv?$filter={Q("x => x.GibtEsNicht == \"a\"")}", "export/distributiontours/excel?$select=Streets",
            "export/collectiontours/csv?$select=Donation", $"export/collectiontours/{Stock.NordId}/registrations/csv?$select=Donation",
            $"export/distributiontours/{Stock.WestId}/streets/pdf?$filter={Q("Mail eq 'x'")}", $"export/distributiontours/{Stock.WestId}/streets/pdf?$orderby=Phone",
            $"export/distributiontours/{Stock.WestId}/streets/pdf?$select=CreatedBy",
            "export/distributiontours/pdf?$select=CreatedBy", "export/distributiontours/pdf?$expand=Streets",
            // Felder einer Verknüpfung, die nur so heißen wie eine Spalte der Datei: der Ersteller der Straße, nicht der Abholung.
            $"export/registrations/csv?$expand=Street&$filter={Q("x => x.Street.CreatedBy == \"orga@beispiel.de\"")}",
            $"export/registrations/excel?$filter={Q("it.Street.CreatedBy != null")}", "export/registrations/csv?$orderby=Street.CreatedBy",
            $"export/registrations/csv?$filter={Q("Street/CreatedBy eq 'x'")}", $"export/streets/csv?$filter={Q("x => x.CollectionTour.CreatedBy != null")}"
        })
        {
            var response = await Get(orga, path);
            if (response.Status != HttpStatusCode.BadRequest || response.File) bad.Add($"{path}: {(int)response.Status}");
        }

        // Die Abfragen der Seiten bleiben gültig.
        var good = new List<string>();
        foreach (var path in new[]
        {
            "export/registrations/csv(fileName='Registrations')?$expand=RegistrationPoint,Street",
            $"export/streets/csv?$filter={Q($"x => x.DistributionTourId == \"{Stock.WestId}\"")}&$expand=CollectionTour,DistributionTour&$select=Name,City",
            $"export/registrationpoints/csv?$filter={Q("x => x.Name.Contains(\"a\")")}&$orderby=Name,Id", "export/distributiontours/csv?$filter=true&$select=Name,Staff",
            $"export/streets/csv?$filter={Q("x => x.CollectionTour.Name.Contains(\"Nord\")")}&$orderby=DistributionTour.Name"
        })
        {
            var response = await Get(orga, path);
            if (response.Status != HttpStatusCode.OK || !response.File) good.Add($"{path}: {(int)response.Status}");
        }
        // Der Name der Straße steht in der Spalte „Street“ der Datei: Filter darauf wirken.
        var byStreet = await Get(orga, $"export/registrations/csv?$filter={Q("x => x.Street.Name.Contains(\"Ahorn\")")}");
        checks.That("AC3", "Jede Dateiadresse: $select, $expand, $filter und $orderby auf nicht enthaltene Felder antworten 400 ohne Datei, auch beim PDF einer Zetteltour und für ein gleichnamiges Feld einer Verknüpfung (Street.CreatedBy); die Abfragen der Seiten liefern die Datei",
            bad.Count == 0 && good.Count == 0 && await Totals(services) == given
            && byStreet.Status == HttpStatusCode.OK && byStreet.Body.Contains("Anna Ahorn", StringComparison.Ordinal) && !byStreet.Body.Contains("Erik Eiche", StringComparison.Ordinal),
            $"{string.Join(" | ", bad)} || {string.Join(" | ", good)} || Straße: {(int)byStreet.Status}");

        // Die Schreibweise der Pilotanleitung liefert die Datei: Filter als Ausdruck mit Parameter, Sortierung als Pfad mit
        // Punkt. Die OData-Schreibweise mit Schrägstrich werten die Dateiadressen nicht aus: 400 ohne Datei statt eines Fehlers.
        var documented = new List<string>();
        foreach (var (path, expect) in new[]
        {
            ($"export/registrations/csv?$filter={Q("x => x.Street.Name == \"Ahornweg\"")}", "Anna Ahorn"),
            ($"export/registrations/excel?$orderby=RegistrationPoint.Name", ""),
            ($"export/registrations/csv?$filter={Q($"x => x.RegistrationPoint.Name == \"{Stock.PointName}\"")}&$orderby=Street.Name", "Anna Ahorn"),
            ($"export/streets/csv?$filter={Q($"x => x.CollectionTour.Name == \"{Stock.NordName}\"")}", "Eichenstraße"),
            ($"export/streets/excel?$filter={Q($"x => x.DistributionTour.Name == \"{Stock.WestName}\"")}&$orderby=CollectionTour.Name", "")
        })
        {
            var response = await Get(orga, path);
            if (response.Status != HttpStatusCode.OK || !response.File || !response.Body.Contains(expect, StringComparison.Ordinal)) documented.Add($"{path}: {(int)response.Status}");
        }
        foreach (var path in new[]
        {
            $"export/registrations/csv?$filter={Q("Street/Name eq 'Ahornweg'")}", "export/registrations/excel?$orderby=RegistrationPoint/Name",
            $"export/streets/csv?$filter={Q($"CollectionTour/Name eq '{Stock.NordName}'")}", "export/streets/csv?$orderby=DistributionTour/Name"
        })
        {
            var response = await Get(orga, path);
            if (response.Status != HttpStatusCode.BadRequest || response.File) documented.Add($"{path}: {(int)response.Status}");
        }
        checks.That("AC3", "Filter und Sortierung über Straße, Annahmestelle und Touren in der Schreibweise der Pilotanleitung (x => x.Street.Name == …, $orderby=RegistrationPoint.Name, CollectionTour.Name, DistributionTour.Name) liefern die Datei; die OData-Schreibweise mit Schrägstrich antwortet 400 ohne Datei",
            documented.Count == 0, string.Join(" | ", documented));

        // Zettelverteilung nur lesen: keine Schreibaktionen und keine Straßendateien.
        await Grants.Role(app, "Zettel lesen", Rights.FlyersRead);
        const string zettel = "zettel@beispiel.de";
        await Grants.Account(app, zettel, ["Zettel lesen"]);
        static bool HasLink(UiSession session, string prefix) => session.Tree().All(n => n.Name == "a")
            .Any(n => n.Attr("href")?.StartsWith(prefix, StringComparison.Ordinal) == true);
        static async Task<string[]> Formats(UiSession session)
        {
            await session.ClickWithoutWaiting(session.Tree().ById("tour-export")!);
            await session.WaitFor(() => session.DialogOpen<DistributionTourExportDialog>(), "Exportdialog geöffnet");
            return session.Tree().ById("tour-export-format")!.All(n => n.Name == "option").Select(n => n.Text().Trim()).ToArray();
        }
        await using (var tours = await Open<DistributionTours>(services, app, zettel, "distribution-tours"))
        await using (var streets = await Open<StreetsForDistributionTour>(services, app, zettel, $"distribution-tours/{Stock.WestId}/streets"))
        {
            await tours.WaitFor(() => Text(tours).Contains(Stock.WestName, StringComparison.Ordinal), "Die Zetteltouren sind geladen");
            await streets.WaitFor(() => Text(streets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
            await using var orgaTours = await Open<DistributionTours>(services, app, Accounts.Orga, "distribution-tours");
            await orgaTours.WaitFor(() => Text(orgaTours).Contains(Stock.WestName, StringComparison.Ordinal), "Die Zetteltouren der Orga sind geladen");
            await using var orgaStreets = await Open<StreetsForDistributionTour>(services, app, Accounts.Orga, $"distribution-tours/{Stock.WestId}/streets");
            await orgaStreets.WaitFor(() => Text(orgaStreets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Orga sind geladen");
            var formats = await Formats(streets);
            var orgaFormats = await Formats(orgaStreets);
            checks.That("AC3", "Nur Zettelrecht zeigt PDF ohne Pflege, die Orga hat alle Formate und Bearbeitungslinks",
                !HasLink(tours, "distribution-tour/") && !HasLink(streets, "street/edit/") && !HasLink(streets, "distribution-tour/edit/")
                && formats.SequenceEqual(["PDF zum Ausdrucken"]) && orgaFormats.SequenceEqual(["PDF zum Ausdrucken", "CSV", "Excel"])
                && HasLink(orgaTours, "distribution-tour/add") && HasLink(orgaTours, "distribution-tour/edit/") && HasLink(orgaStreets, "street/edit/")
                && tours.Errors.Count == 0 && streets.Errors.Count == 0,
                $"{string.Join(", ", formats)} / {string.Join(", ", orgaFormats)} {tours.ErrorText} {streets.ErrorText}");
        }

        // Start: Das Geldrecht allein liefert nur Tag, Betrag und Bäume; das Leserecht zeigt zuletzt Erfasstes.
        await Grants.Role(app, "Nur Geld", Rights.Money);
        const string geld = "geld@beispiel.de";
        await Grants.Account(app, geld, ["Nur Geld"]);
        await using (var moneyStart = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, geld, ""))
        await using (var readStart = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, Accounts.Annahme, ""))
        {
            await moneyStart.WaitFor(() => moneyStart.Tree().All(n => n.Name == "h2").Any(), "Start mit Geldrecht ist geladen");
            await readStart.WaitFor(() => readStart.Tree().All(n => n.Name == "h2").Any(), "Start mit Leserecht ist geladen");
            var recent = readStart.Tree().ById("recent-pickups");
            var names = recent?.All(n => n.HasClass("ctm-recent-pickup")).Select(n => n.All(c => c.Name == "td").First().Text().Trim()).Order(StringComparer.Ordinal).ToList() ?? [];
            checks.That("AC3", "Start: Mit dem Leserecht steht „Zuletzt erfasst“ mit den zuletzt erfassten Abholungen samt Adresse, Bäumen und Tour; mit dem Geldrecht allein Einnahmen und Spenden ohne Abholung",
                names.SequenceEqual(["Anna Ahorn", "Erik Eiche", "Karl Test", "Mia Platzhalter"]) && Text(readStart).Contains("Zuletzt erfasst", StringComparison.Ordinal)
                && Regex.Replace(recent!.Text(), @"\s+", " ").Contains("Ahornweg 3", StringComparison.Ordinal) && Regex.Replace(recent.Text(), @"\s+", " ").Contains(Stock.NordName, StringComparison.Ordinal)
                && Text(moneyStart).Contains("Einnahmen", StringComparison.Ordinal) && !Text(moneyStart).Contains("Zuletzt erfasst", StringComparison.Ordinal)
                && !Text(moneyStart).Contains("Anna Ahorn", StringComparison.Ordinal) && moneyStart.Errors.Count == 0 && readStart.Errors.Count == 0,
                $"[{string.Join(", ", names)}] {moneyStart.ErrorText} {readStart.ErrorText}");
        }

        // Der Fachdienst selbst fasst mit dem Geldrecht allein je Tag zusammen: Eine zweite Abholung am 5. Dezember
        // erscheint nicht als eigener Eintrag, sondern nur in der Tagessumme.
        await Stock.AddPickup(services, "Zoe Zeder", Stock.Eichenstrasse, 14, "", 5, 3, 25, phone: "0151 0000099");
        var money = await AsAccount(services, geld, service => service.GetPickupOverview());
        var days = money.Days.Select(r => $"{r.Date:dd.MM.}: {r.Revenue} Euro, {r.Trees} Bäume").ToList();
        checks.That("AC3", "Start liefert mit dem Geldrecht allein ausschließlich Tageswerte ohne Abholungen oder Annahmestellen",
            days.SequenceEqual(["05.12.: 45 Euro, 5 Bäume", "06.12.: 10 Euro, 1 Bäume", "07.12.: 18 Euro, 2 Bäume", "08.12.: 10 Euro, 1 Bäume"])
            && money is { ShowMoney: true, ShowPickups: false, Recent.Count: 0, Points.Count: 0, Revenue: 83, Donations: 56 }
            && money.Days.All(r => r.Pickups is null && r.Date == r.Date.Date),
            string.Join(" | ", days));
    }

    // ---- AC2, AC3: offene Zetteltouren und die Straßen einer Zetteltour ----

    /// <summary>Setzt in der offenen Radzen-Tabelle der Seite den Filter einer Spalte und lädt sie neu, wie es der Filter der Spaltenüberschrift tut.</summary>
    private static Task FilterColumn<TItem>(UiSession session, string property, string value) where TItem : notnull => session.Run(async () =>
    {
        var grid = (RadzenDataGrid<TItem>)session.Tree().All(n => n.Component is RadzenDataGrid<TItem>).Single().Component!;
        var column = grid.ColumnsCollection.Single(c => c.Property == property);
        column.SetFilterOperator(FilterOperator.Contains);
        await column.SetFilterValueAsync(value);
        await grid.Reload();
    });

    public static async Task AC2_OpenFlyerTables(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Store.Query(services, async db =>
        {
            db.DistributionTours.Add(new DistributionTourEntity { Id = Stock.OstId, Name = Stock.OstName });
            return await db.SaveChangesAsync();
        });
        const string zettel = "zettel@beispiel.de";
        await Grants.Role(app, "Zettel lesen", Rights.FlyersRead);
        await Grants.Account(app, zettel, ["Zettel lesen"]);

        // Ein Konto mit Zettelrecht, das außerdem Abholungen erfasst: Das Zetteltourdetail zeigt nur die Straßen der Zetteltour mit Zettelzahl.
        const string erfassung = "zettel-erfassung@beispiel.de";
        await Grants.Role(app, "Zettel und Erfassung", Rights.FlyersRead, Rights.PickupsCreate);
        await Grants.Account(app, erfassung, ["Zettel und Erfassung"]);
        var others = await Store.Query(services, db => db.Streets.Where(street => street.DistributionTourId != Stock.WestId).Select(street => street.Name).ToListAsync());
        await using (var detail = await Open<StreetsForDistributionTour>(services, app, erfassung, $"distribution-tours/{Stock.WestId}/streets"))
        {
            await detail.WaitFor(() => Text(detail).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
            var cells = detail.Tree().All(n => n.Name == "td").Select(n => n.Text().Trim()).ToList();
            checks.That("AC3", "Zettelrecht und „Abholungen erfassen“ ohne Straßenrecht: Das Detail von Zettel West zeigt nur den Ahornweg mit 40 Zetteln, keine Straße einer anderen Tour",
                others.Count >= 4 && cells.Contains("Ahornweg") && cells.Contains("40") && others.All(name => !cells.Contains(name)) && detail.Errors.Count == 0,
                $"[{string.Join(", ", cells.Where(c => c.Length > 0))}] {detail.ErrorText}");
        }

        await using var tours = await Open<DistributionTours>(services, app, zettel, "distribution-tours");
        await using var streets = await Open<StreetsForDistributionTour>(services, app, zettel, $"distribution-tours/{Stock.WestId}/streets");
        await tours.WaitFor(() => Text(tours).Contains(Stock.OstName, StringComparison.Ordinal), "Die Zetteltouren sind geladen");
        await streets.WaitFor(() => Text(streets).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
        // Entzug: Die Rolle verliert „Zettelverteilung lesen und ausgeben“; beide Seiten bleiben offen.
        await Accounts.Identity(app, async (_, roles) =>
        {
            var role = (await roles.FindByNameAsync("Zettel lesen"))!;
            return (await roles.RemoveClaimAsync(role, new Claim(Rights.ClaimType, Rights.FlyersRead))).Succeeded;
        });
        await tours.Click(tours.Tree().ById("tour-export")!);
        await streets.Click(streets.Tree().ById("tour-export")!);
        var expected = Rights.Denied(Rights.Missing(Rights.FlyersRead));
        checks.That("AC2", "Nach Rechteentzug verweigern Liste und Detail den Export und entfernen die Daten",
            !tours.DialogOpen<DistributionTourExportDialog>() && !streets.DialogOpen<DistributionTourExportDialog>()
            && DeniedText(tours) == expected && DeniedText(streets) == expected
            && !Text(tours).Contains(Stock.WestName, StringComparison.Ordinal) && !Text(streets).Contains("Ahornweg", StringComparison.Ordinal)
            && tours.Errors.Count == 0 && streets.Errors.Count == 0,
            $"{DeniedText(tours)} / {DeniedText(streets)} {tours.ErrorText} {streets.ErrorText}");
    }

    // ---- AC2: Formatwechsel im offenen Exportdialog einer Zetteltour nach Entzug des Straßenrechts (F41) ----

    private const string FlyerStreetEditor = "strassenpflege-marker@beispiel.de";

    private static string Plain(Node node) => Regex.Replace(node.Text(), @"\s+", " ").Trim();

    private static Node Link(Node scope, string label) => scope.All(node => node.Name == "a" && Plain(node) == label).Single();

    private static string Shown(IEnumerable<string?> values) => $"[{string.Join(", ", values)}]";

    /// <summary>
    /// Mit Zettel- und Straßenrecht öffnet das Konto die PDF-Vorschau von Zettel West. Mit Straßenrecht zeigt CSV die Zeilen
    /// der Straßendatei samt Bearbeiter. Nach gespeichertem Entzug von „Straßen lesen und ausgeben“ zeigt der Wechsel auf
    /// CSV oder Excel im offen gebliebenen Dialog nur die Zugriffsmeldung, ohne Vorschau, Bearbeiter und Link; auch der
    /// Zwischenrender während der Prüfung zeigt keine Tabelle. Die Datei mit dem bisherigen Cookie antwortet 403.
    /// </summary>
    public static async Task AC2_OpenFlyerExportFormatChange(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Store.Query(services, async db =>
        {
            var ahornweg = await db.Streets.SingleAsync(street => street.Id == Stock.Ahornweg);
            (ahornweg.CreatedBy, ahornweg.UpdatedBy) = (FlyerStreetEditor, FlyerStreetEditor);
            return await db.SaveChangesAsync();
        });
        const string role = "Zettel und Straßen";
        const string account = "zettel-strassen@beispiel.de";
        await Grants.Role(app, role, Rights.FlyersRead, Rights.StreetsRead);
        await Grants.Account(app, account, [role]);
        Task<bool> StreetsRight(bool granted) => Accounts.Identity(app, async (_, roles) =>
        {
            var stored = (await roles.FindByNameAsync(role))!;
            var claim = new Claim(Rights.ClaimType, Rights.StreetsRead);
            return (granted ? await roles.AddClaimAsync(stored, claim) : await roles.RemoveClaimAsync(stored, claim)).Succeeded;
        });
        static bool HasDownload(Node dialog) => dialog.All(n => n.Name == "a").Any(n => Plain(n) == "Datei herunterladen");

        // Vorher: Mit Straßenrecht zeigt CSV die Zeilen der Straßendatei samt Bearbeiter und den Link auf die Straßendatei.
        await using (var granted = await Open<StreetsForDistributionTour>(services, app, account, $"distribution-tours/{Stock.WestId}/streets"))
        {
            await granted.WaitFor(() => Text(granted).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
            await granted.ClickWithoutWaiting(granted.Tree().ById("tour-export")!);
            await granted.WaitFor(() => granted.DialogOpen<DistributionTourExportDialog>() && granted.Tree().ById("tour-export-format") is not null, "Die PDF-Vorschau ist offen");
            var pdf = Plain(granted.DialogNode<DistributionTourExportDialog>());
            await granted.Choose("TourExportFormat", "CSV");
            var dialog = granted.DialogNode<DistributionTourExportDialog>();
            var href = granted.PathOf(Link(dialog, "Datei herunterladen")) ?? string.Empty;
            checks.That("AC2", "Zetteltour-Export mit Zettel- und Straßenrecht: PDF-Vorschau ohne Bearbeiter, CSV zeigt die Straßendatei samt Bearbeiter und verlinkt sie",
                !pdf.Contains(FlyerStreetEditor, StringComparison.Ordinal) && pdf.Contains("Ahornweg", StringComparison.Ordinal)
                && Plain(dialog.ById("tour-export-preview")!).Contains(FlyerStreetEditor, StringComparison.Ordinal) && Plain(dialog.ById("tour-export-count")!) == "1"
                && href.StartsWith("/export/streets/csv", StringComparison.Ordinal) && granted.Errors.Count == 0,
                $"{href} {granted.ErrorText}");
        }

        var expected = Rights.Denied(Rights.Missing(Rights.StreetsRead));
        foreach (var (format, path) in new[] { ("CSV", "export/streets/csv"), ("Excel", "export/streets/excel") })
        {
            if (format != "CSV") await StreetsRight(true);
            await using var session = await Open<StreetsForDistributionTour>(services, app, account, $"distribution-tours/{Stock.WestId}/streets");
            using var client = await Grants.ClientOf(app, account);
            await session.WaitFor(() => Text(session).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
            await session.ClickWithoutWaiting(session.Tree().ById("tour-export")!);
            await session.WaitFor(() => session.DialogOpen<DistributionTourExportDialog>() && session.Tree().ById("tour-export-format") is not null, "Die PDF-Vorschau ist offen");
            var offered = session.Tree().ById("tour-export-format")!.All(n => n.Name == "option").Select(n => n.Text().Trim()).ToArray();

            // Entzug, während der Dialog offen bleibt; der Wechsel wartet in der Prüfung auf die Datenbank.
            await StreetsRight(false);
            var (reached, release) = QueryPause.Instance.Arm();
            string during;
            bool held, tableDuring;
            try
            {
                var choosing = session.Choose("TourExportFormat", format);
                held = await Task.WhenAny(reached, Task.Delay(TimeSpan.FromSeconds(30))) == reached;
                var open = session.DialogNode<DistributionTourExportDialog>();
                during = Plain(open);
                tableDuring = open.All(n => n.Name == "table").Any();
                release();
                await choosing;
            }
            finally
            {
                release();
                QueryPause.Instance.Disarm();
            }

            var after = session.DialogNode<DistributionTourExportDialog>();
            var denied = after.ById("tour-export-denied")?.All(n => n.Name == "p").Select(n => n.Text().Trim()).SingleOrDefault();
            var file = await Get(client, $"{path}?$filter={Uri.EscapeDataString($"x => x.DistributionTourId == \"{Stock.WestId}\"")}&$orderby=Name,Id");
            checks.That("AC2", $"Offener Zetteltour-Export: Nach Entzug des Straßenrechts zeigt der Wechsel von PDF auf {format} nur „Kein Zugriff …“, ohne Vorschau, Bearbeiter und Link; der Zwischenrender zeigt keine Tabelle; {path} mit dem bisherigen Cookie 403 ohne Datei",
                offered.SequenceEqual(["PDF zum Ausdrucken", "CSV", "Excel"]) && held && !tableDuring && !during.Contains(FlyerStreetEditor, StringComparison.Ordinal)
                && denied == expected && after.ById("tour-export-preview") is null && after.ById("tour-export-count") is null && !HasDownload(after)
                && !Plain(after).Contains(FlyerStreetEditor, StringComparison.Ordinal) && !Plain(after).Contains("Ahornweg", StringComparison.Ordinal)
                && file.Status == HttpStatusCode.Forbidden && !file.File && session.Errors.Count == 0,
                $"Formate [{string.Join(", ", offered)}]; angehalten {held}; Tabelle während {tableDuring}; Meldung {denied}; Datei {(int)file.Status}/{file.File}; {session.ErrorText}");
        }

        // Ohne Straßenrecht bleibt der Wechsel zurück auf PDF im neu geöffneten Dialog möglich, mit PDF als einzigem Format.
        await using (var pdfOnly = await Open<StreetsForDistributionTour>(services, app, account, $"distribution-tours/{Stock.WestId}/streets"))
        {
            await pdfOnly.WaitFor(() => Text(pdfOnly).Contains("Ahornweg", StringComparison.Ordinal), "Die Straßen der Zetteltour sind geladen");
            await pdfOnly.ClickWithoutWaiting(pdfOnly.Tree().ById("tour-export")!);
            await pdfOnly.WaitFor(() => pdfOnly.DialogOpen<DistributionTourExportDialog>() && pdfOnly.Tree().ById("tour-export-format") is not null, "Die PDF-Vorschau ist offen");
            var dialog = pdfOnly.DialogNode<DistributionTourExportDialog>();
            var formats = dialog.ById("tour-export-format")!.All(n => n.Name == "option").Select(n => n.Text().Trim()).ToArray();
            checks.That("AC2", "Ohne Straßenrecht bietet der neu geöffnete Zetteltour-Export nur PDF, mit Ahornweg und Link auf den Ausdruck",
                formats.SequenceEqual(["PDF zum Ausdrucken"]) && Plain(dialog.ById("tour-export-preview")!).Contains("Ahornweg", StringComparison.Ordinal)
                && pdfOnly.PathOf(Link(dialog, "Datei herunterladen")) == $"/export/distributiontours/{Stock.WestId}/streets/pdf" && pdfOnly.Errors.Count == 0,
                $"[{string.Join(", ", formats)}] {pdfOnly.ErrorText}");
        }
        await using var flyerList = await Open<DistributionTours>(services, app, account, "distribution-tours");
        await flyerList.WaitFor(() => Text(flyerList).Contains(Stock.WestName, StringComparison.Ordinal), "Die Zetteltouren sind geladen");
        await flyerList.ClickWithoutWaiting(flyerList.NativeButton("Exportieren"));
        await flyerList.WaitFor(() => flyerList.DialogOpen<DistributionTourExportDialog>() && flyerList.Tree().ById("tour-export-preview") is not null,
            "Die Sammelvorschau ist offen");
        var listDialog = flyerList.DialogNode<DistributionTourExportDialog>();
        using var flyerClient = await Grants.ClientOf(app, account);
        var listFile = await Get(flyerClient, "export/distributiontours/pdf");
        checks.That("AC2", "Sammeldruck mit Zettelrecht allein: Vorschau und Datei sind verfügbar, die Anzahl nicht zugeordneter Straßen fehlt",
            listDialog.ById("tour-export-preview") is not null && listDialog.ById("tour-export-unassigned-streets") is null
            && flyerList.PathOf(Link(listDialog, "Datei herunterladen")) == "/export/distributiontours/pdf"
            && listFile.Status == HttpStatusCode.OK && listFile.File && flyerList.Errors.Count == 0,
            $"{(int)listFile.Status}: {Plain(listDialog)} {flyerList.ErrorText}");

        await flyerList.Choose("TourExportFormat", "CSV");
        var removed = await Accounts.Identity(app, async (_, roles) =>
        {
            var stored = (await roles.FindByNameAsync(role))!;
            return (await roles.RemoveClaimAsync(stored, new Claim(Rights.ClaimType, Rights.FlyersRead))).Succeeded;
        });
        await flyerList.Choose("TourExportFormat", "PDF");
        var afterRemoval = flyerList.DialogNode<DistributionTourExportDialog>();
        var deniedFile = await Get(flyerClient, "export/distributiontours/pdf");
        checks.That("AC2", "Nach Entzug des Zettelrechts vor dem Rückwechsel auf PDF bleiben nur die Zugriffsmeldung und Schließen",
            removed && Plain(afterRemoval.ById("tour-export-denied")!) == Rights.Denied(Rights.Missing(Rights.FlyersRead))
            && afterRemoval.ById("tour-export-preview") is null && !HasDownload(afterRemoval)
            && deniedFile.Status == HttpStatusCode.Forbidden && !deniedFile.File && flyerList.Errors.Count == 0, Plain(afterRemoval));
    }

    // ---- AC3: Felder der Zettelverteilung im Fachdienst (F42) ----

    /// <summary>
    /// Der Ahornweg gehört zu Zettel West und zu Tour Nord mit Fahrzeug, Fahrer, Teamleitung und Team. Mit
    /// „Zettelverteilung lesen und ausgeben“ allein liefern Tourdetail, Ausdruck und die Straßen des Fachdienstes nur
    /// die Felder der Zettelverteilung: keine Sammeltour samt Besetzung, keine Position und keine Bearbeiter. Mit dem
    /// Straßenrecht bleibt die Straßenliste samt Sammeltour wie bisher.
    /// </summary>
    public static async Task AC3_FlyerServiceFields(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        string[] markers = ["Pritsche 1", "Paul Fahrer", "Anna Leitung", "Ben Helfer", Stock.NordName, Stock.NordId, FlyerStreetEditor];
        await Store.Query(services, async db =>
        {
            var nord = await db.CollectionTours.SingleAsync(tour => tour.Id == Stock.NordId);
            (nord.Driver, nord.TeamLeader, nord.Staff) = ("Paul Fahrer", "Anna Leitung", "Ben Helfer");
            var ahornweg = await db.Streets.SingleAsync(street => street.Id == Stock.Ahornweg);
            (ahornweg.CreatedBy, ahornweg.UpdatedBy) = (FlyerStreetEditor, FlyerStreetEditor);
            return await db.SaveChangesAsync();
        });
        const string reader = "strassen-leser@beispiel.de", south = "sued-pflege@beispiel.de";
        await Grants.Role(app, "Nur Straßen", Rights.StreetsRead);
        await Grants.Account(app, reader, ["Nur Straßen"]);
        await Grants.Role(app, "Straßenpflege", Rights.StreetsRead, Rights.StreetsMaintain, Rights.PickupsRead);
        await Grants.Account(app, south, ["Straßenpflege", "Tourteam"], [Stock.SuedId]);
        foreach (var email in new[] { Accounts.Annahme, south })
        {
            var overview = await AsAccount(services, email, service => service.GetPickupOverview());
            var reference = overview.Recent.Single(r => r.Customer == "Anna Ahorn");
            checks.That("AC3", $"Abholung für {email} hat nur den Tourverweis und keine Geldkennzahlen",
                reference.TourId == Stock.NordId && reference.TourName == Stock.NordName
                && overview.ShowPickups && !overview.ShowMoney && overview.Days.All(day => day.Revenue is null)
                && overview.Points.Sum(point => point.Trees) == overview.Trees, reference.TourName);
        }
        static bool ReferenceOnly(Street? street) => street?.CollectionTour is { Vehicle: "", Driver: "", TeamLeader: "", Staff: "" } tour
            && tour.Id == Stock.NordId && tour.Name == Stock.NordName && street.CollectionTourOrderNumber == 1
            && street.DistributionTour?.Name == Stock.WestName && street.DistributionTourFormCount == 40;
        foreach (var email in new[] { reader, south })
        {
            var row = await AsAccount(services, email, async service =>
                (await service.GetStreets(new Radzen.Query { Expand = "CollectionTour,DistributionTour" })).Single(street => street.Id == Stock.Ahornweg));
            checks.That("AC3", $"Straßenliste für {email} enthält nur den Verweis auf Nord", ReferenceOnly(row), row.Name);
        }
        var streetDetail = await AsAccount(services, south, service => service.GetStreetById(Stock.Ahornweg));
        var north = await AsAccount(services, Accounts.Orga, service => service.GetCollectionTourDetail(Stock.NordId));
        checks.That("AC3", "Straßenpflege liefert den Verweis, das berechtigte Tourdetail den vollständigen Kopf",
            ReferenceOnly(streetDetail) && north?.Tour is { Vehicle: "Pritsche 1", Driver: "Paul Fahrer", TeamLeader: "Anna Leitung", Staff: "Ben Helfer" }
            && await Refusal(() => AsAccount(services, reader, service => service.GetStreetById(Stock.Ahornweg))) is not null
            && await Refusal(() => AsAccount(services, south, service => service.GetCollectionTourDetail(Stock.NordId))) is not null, streetDetail?.Name);

        const string pickupReader = "liste@beispiel.de";
        var roleId = await Grants.Role(app, "Nur Abholungen", Rights.PickupsRead);
        await Grants.Account(app, pickupReader, ["Nur Abholungen"]);
        await using (var page = await Open<Registrations>(services, app, pickupReader, "registrations"))
        {
            foreach (var term in new[] { "0151 0000001", "anna@beispiel.de", "20,00", "Ahorn 20,00" })
            {
                await Search(page, term);
                var count = page.Tree().ById("result-count")?.Text().Trim();
                checks.That("AC3", $"Suche nach {term} zeigt genau Anna mit Telefon, E-Mail und Betrag",
                    ListNames(page).SequenceEqual(["Anna Ahorn"]) && count == "1 von 4 Abholungen"
                    && Text(page).Contains("0151 0000001") && Text(page).Contains("anna@beispiel.de") && Text(page).Contains("20,00"), count);
            }
            await Search(page, Stock.Ahornweg);
            checks.That("AC3", "Die interne Straßen-ID ist kein Suchfeld", ListNames(page).Count == 0
                && page.Tree().ById("result-count")?.Text().Trim() == "0 von 4 Abholungen", Text(page));
            await Search(page, "Ahorn");
            await Accounts.Identity(app, async (_, roles) => (await roles.RemoveClaimAsync((await roles.FindByIdAsync(roleId))!,
                new Claim(Rights.ClaimType, Rights.PickupsRead))).Succeeded);
            await Search(page, "Ahorn");
            checks.That("AC3", "Nach Entzug verschwinden Zeilen, Kontakte, Filter und Trefferzahl bei der nächsten Suche",
                DeniedText(page) == Rights.Denied(Rights.Missing(Rights.PickupsRead)) && ListNames(page).Count == 0
                && page.Tree().ById("f-q") is null && page.Tree().ById("f-stelle") is null && page.Tree().ById("f-tour") is null
                && !Text(page).Contains(Stock.NordName) && !Text(page).Contains(Stock.SuedName)
                && page.Tree().ById("result-count") is null && page.Tree().ById("result-tree-count") is null && !Text(page).Contains("0151 0000001")
                && !Text(page).Contains("anna@beispiel.de") && page.Errors.Count == 0, Text(page));
        }

        const string zettel = "zettel@beispiel.de";
        await Grants.Role(app, "Zettel lesen", Rights.FlyersRead);
        await Grants.Account(app, zettel, ["Zettel lesen"]);

        var flyerQuery = new Radzen.Query { Filter = $"x => x.DistributionTourId == \"{Stock.WestId}\"", OrderBy = "Name,Id", Expand = "CollectionTour,DistributionTour" };
        var (detail, export, streets) = await AsAccount(services, zettel, async service =>
            (await service.GetDistributionTourDetail(Stock.WestId), await service.GetDistributionTourExport(Stock.WestId), (await service.GetStreets(flyerQuery)).ToList()));
        static bool FlyerOnly(Street street) => street.CollectionTour is null && street.CollectionTourId is null && street.CollectionTourOrderNumber == 0
            && street.DistributionTour is null && street.CreatedBy is null && street.UpdatedBy is null && street.CreatedAt is null && street.UpdatedAt is null;
        static string Shape(Street street) => $"{street.Id}|{street.Name}|{street.City}|{street.District}|{street.LowestHouseNumber}|{street.DistributionTourId}|{street.DistributionTourFormCount}";
        var expected = $"{Stock.Ahornweg}|Ahornweg|{Stock.City}|Nord|3|{Stock.WestId}|40";
        var serialized = System.Text.Json.JsonSerializer.Serialize(new object?[] { detail, export, streets });
        var leaked = markers.Where(marker => serialized.Contains(marker, StringComparison.Ordinal)).ToList();
        checks.That("AC3", "Nur Zettelrecht: GetDistributionTourDetail, GetDistributionTourExport und GetStreets mit Tourfilter liefern den Ahornweg nur mit Name, Ort, Ortsteil, Hausnummern, Zetteltour und 40 Zetteln, ohne Sammeltour Nord samt Fahrzeug, Fahrer, Teamleitung und Team, ohne Position und Bearbeiter",
            detail is not null && export is not null && detail.Tour.Name == Stock.WestName && export.Name == Stock.WestName
            && detail.Streets.Select(Shape).SequenceEqual([expected]) && export.Streets.Select(Shape).SequenceEqual([expected]) && streets.Select(Shape).SequenceEqual([expected])
            && detail.Streets.Concat(export.Streets).Concat(streets).All(FlyerOnly) && leaked.Count == 0,
            $"durchgereicht: {Shown(leaked)}; {Shown(detail?.Streets.Select(Shape) ?? [])}");

        var full = await AsAccount(services, Accounts.Orga, async service => (await service.GetStreets(flyerQuery)).ToList());
        checks.That("AC3", "Mit Straßenrecht liefert GetStreets mit demselben Tourfilter weiter den Ahornweg samt Sammeltour Nord, Position und Bearbeiter",
            full.Count == 1 && full[0].CollectionTour?.Name == Stock.NordName && full[0].CollectionTourOrderNumber == 1 && full[0].CreatedBy == FlyerStreetEditor
            && full[0].DistributionTour?.Name == Stock.WestName, Shown(full.Select(Shape)));
    }

    // ---- AC6: jede Zelle der Startbelegung je Konto über Fachdienst und Adressen ----

    public static async Task SeasonClose(IServiceProvider services, Checks checks)
    {
        var date = new DateTime(2023, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        await Store.Query(services, async db =>
        {
            var r = await db.Registrations.SingleAsync(r => r.Customer == "Anna Ahorn");
            r.RegistrationDate = date;
            r.PickupLatitude = 48;
            r.CrewNote = "privater Hinweis";
            r.CollectionStatus = CollectionStatus.Collected;
            var january = await db.Registrations.SingleAsync(r => r.Customer == "Erik Eiche");
            january.RegistrationDate = date.AddMonths(1);
            january.CollectionStatus = CollectionStatus.Missing;
            db.PayPalImports.AddRange(
                new PayPalImportEntity { PaymentKey = "Test:DEZ", RegistrationId = r.Id, PaidAt = date, ImportedAt = date },
                new PayPalImportEntity { PaymentKey = "Test:Extra", RegistrationId = r.Id, PaidAt = date, ImportedAt = date, ExtraDonationCents = 525 },
                new PayPalImportEntity { PaymentKey = "Test:Weg", ImportedAt = date, ExtraDonationCents = 125 },
                new PayPalImportEntity { PaymentKey = "Test:Sommer", ImportedAt = new DateTime(2024, 6, 30, 22, 0, 0, DateTimeKind.Utc) });
            return await db.SaveChangesAsync();
        });
        static async Task<bool> Refused(Func<Task> work)
        {
            try { await work(); return false; }
            catch (Exception ex) when (ex is AccessDeniedException or SeasonException) { return true; }
        }
        async Task<SeasonReportService> Reports(IServiceProvider sp, string email)
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, email)], "Pilot"));
            await sp.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
            return new SeasonReportService(sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<AccessService>(),
                new ConfigurationBuilder().AddInMemoryCollection().Build());
        }

        await using var denied = services.CreateAsyncScope();
        var counter = await Reports(denied.ServiceProvider, Accounts.Annahme);
        await using var scope = services.CreateAsyncScope();
        var service = await Reports(scope.ServiceProvider, Accounts.Orga);
        var preview = await service.LoadAsync(2024);
        const string confirm = "ABSCHLUSS 2024";
        checks.That("AC6", "Die Vorschau zählt Dezember und Januar gemeinsam. Unzugeordnete Spenden bleiben in der Gesamtsumme",
            preview.Summary is { Registrations: 2, Collected: 1, CollectedTrees: 2, Missing: 1, Trees: 3, Revenue: 36.50m,
                Donations: 27.50m, WithoutRegistration: 1.25m, PayPalRegistrations: 1 }
            && preview.PaymentCount == 3 && preview.Summary.Points.Single().LaterDonations == 5.25m
            && (await service.YearsAsync()).SequenceEqual([2027, 2025, 2024]), preview.Summary.ToString());
        checks.That("AC6", "Die Annahme sieht keine Berichte und kann nicht abschließen. Falsche Bestätigung lässt die Daten stehen",
            await Refused(() => counter.YearsAsync()) && await Refused(() => counter.LoadAsync(2024))
            && await Refused(() => counter.CloseAsync(2024, preview.Fingerprint!, confirm))
            && await Refused(() => service.CloseAsync(2024, preview.Fingerprint!, "ABSCHLUSS 2023")), "");
        await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Anna Ahorn")
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.Donation, 22d)));
        checks.That("AC6", "Veraltete Vorschau speichert und löscht nichts",
            await Refused(() => service.CloseAsync(2024, preview.Fingerprint!, confirm))
            && await Store.Query(services, async db => !await db.SeasonReports.AnyAsync() && await db.Registrations.CountAsync() == 4), "");
        var current = await service.LoadAsync(2024);
        await Store.Query(services, db => db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER AbortSeason BEFORE DELETE ON Registrations BEGIN SELECT RAISE(ABORT, 'Test'); END;"));
        var failed = false;
        try { await service.CloseAsync(2024, current.Fingerprint!, confirm); }
        catch (Microsoft.Data.Sqlite.SqliteException) { failed = true; }
        checks.That("AC6", "Fehler während der Löschung setzt auch Bericht und PayPal-Löschung zurück",
            failed && await Store.Query(services, async db => !await db.SeasonReports.AnyAsync() && await db.PayPalImports.CountAsync() == 4
                && await db.Registrations.CountAsync() == 4), "");
        await Store.Query(services, db => db.Database.ExecuteSqlRawAsync("DROP TRIGGER AbortSeason"));
        await service.CloseAsync(2024, current.Fingerprint!, confirm);
        var saved = await service.LoadAsync(2024);
        var json = await Store.Query(services, db => db.SeasonReports.Select(x => x.Summary).SingleAsync());
        checks.That("AC6", "Der Jahresbericht enthält nur Summen und Annahmestellen, im Folgejahr steht der Vergleich bereit",
            saved.ClosedAt != null && saved.Summary.Revenue == 38.50m && (await service.LoadAsync(2025)).Previous?.Donations == 29.50m
            && !new[] { "Anna Ahorn", "Ahornweg", "Erik Eiche", "Eichenstraße", "0151", "privater Hinweis", "Latitude", "Test:", "RegistrationId", "@", "Fingerprint" }
                .Any(value => json.Contains(value, StringComparison.OrdinalIgnoreCase))
            && await Store.Query(services, async db => await db.Registrations.CountAsync() == 2 && (await db.PayPalImports.SingleAsync()).PaymentKey == "Test:Sommer"
                && await db.Streets.AnyAsync() && await db.RegistrationPoints.AnyAsync()), "");
        using var gateway = new PayPalFixture();
        var paypal = new PayPalImporter(scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            scope.ServiceProvider.GetRequiredService<AccessService>(), gateway, new ConfigurationBuilder().AddInMemoryCollection().Build());
        checks.That("AC6", "PayPal ruft keine Daten eines abgeschlossenen Aktionsjahres ab",
            await Refused(() => paypal.PreviewAsync(new DateOnly(2024, 6, 30), new DateOnly(2024, 7, 1))) && gateway.Calls == 0, "");
        var writer = scope.ServiceProvider.GetRequiredService<ApplicationDbService>();
        var draft = new Registration { RegistrationDate = date, RegistrationPointId = Stock.PointId,
            StreetId = Stock.Ahornweg, Customer = "Probe", Housenumber = 9 };
        checks.That("AC6", "Geschlossenes Jahr bleibt gegen doppelten Abschluss und erneute Erfassung gesperrt",
            await Refused(() => service.CloseAsync(2024, current.Fingerprint!, confirm)) &&
            await Refused(() => writer.CreateRegistration(Accounts.Orga, draft)), "");
    }

    public static async Task<bool> CheckPayPal(IServiceProvider services, string email, Checks? checks = null)
    {
        await using var scope = services.CreateAsyncScope();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, email)], "Pilot"));
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PayPal:ClientId"] = "test", ["PayPal:ClientSecret"] = "fixture"
        }).Build();
        using var paypal = new PayPalFixture();
        var importer = new PayPalImporter(sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<AccessService>(), paypal, config);
        var day = new DateOnly(2026, 12, 21);
        PayPalPreview preview;
        try { preview = await importer.PreviewAsync(day, day); }
        catch (AccessDeniedException) when (paypal.Calls == 0) { return false; }
        if (checks == null) return preview.Rows.Count == 3;
        var rows = preview.Rows;
        checks.That("AC6", "PayPal prüft beide Seiten, filtert Fremdzahlungen, offene und erstattete Zahlungen und zeigt jede Transaktion einmal",
            paypal.Calls == 3 && preview.Scanned == 11 && rows.Count == 3 && rows.All(r => !r.Selected && !r.Imported), rows.Count.ToString());
        var first = rows[0];
        var second = rows[1];
        checks.That("AC6", "PayPal ordnet Lieferadresse und Menge zu, erkennt den Verwendungszweck und setzt fehlende Mengen auf einen Baum",
            first.Form is { Customer: "Lena Winter", Housenumber: "7", HousenumberPostfix: "b", TreeCount: "2", StreetId: Stock.Ahornweg }
            && second.Form is { Customer: "Max Sommer", TreeCount: "1", StreetId: Stock.Eichenstrasse }
            && rows[2].Problem(preview.Streets) != null, first.Form.StreetId);
        checks.That("AC6", "Nur die zwei Spenden desselben Kontos werden vorgeschlagen. Ohne aktive Auswahl entsteht keine Zuordnung",
            preview.Donations.Count == 2 && preview.Donations.All(d => !d.Selected && d.Matches.Single().Draft == first
                && d.Problem(preview.Targets) != null), "");
        paypal.WithoutAccount = true;
        var ambiguous = await importer.PreviewAsync(day, day);
        checks.That("AC6", "Mehrere passende Anmeldungen zur gleichen E-Mail bleiben ohne Vorauswahl",
            ambiguous.Donations.Count == 2 && ambiguous.Donations.All(d => d.TargetId == "" && d.Matches.Count == 3), "");
        paypal.WithoutAccount = false;
        preview.Donations[0].Selected = true;
        first.Selected = true;
        second.Selected = true;
        second.Form.TreeCount = "3";
        second.Form.Donation = "0";
        paypal.Reversed = true;
        static async Task<bool> Refused(Func<Task> work)
        {
            try { await work(); return false; }
            catch (PayPalImportException) { return true; }
        }
        checks.That("AC6", "PayPal lehnt zu lange Zeiträume vor dem Abruf ab",
            await Refused(() => importer.PreviewAsync(day.AddDays(-31), day)) && paypal.Calls == 6, "");
        rows[2].Selected = true;
        checks.That("AC6", "Eine unbekannte Straße verhindert die Übernahme vor dem erneuten Abruf",
            await Refused(() => importer.ImportAsync(preview, Stock.PointId)) && paypal.Calls == 6, "");
        rows[2].Selected = false;
        checks.That("AC6", "Eine zwischenzeitliche Stornierung verhindert den gesamten Import",
            await Refused(() => importer.ImportAsync(preview, Stock.PointId))
            && !await Store.Query(services, db => db.PayPalImports.AnyAsync()), "");
        checks.That("AC6", "Stornierte Zahlung lässt sich nicht mehr erledigen",
            await Refused(() => importer.SetDismissedAsync(preview, first, true)), "");
        paypal.Reversed = false;
        var skippedGift = await importer.SetDismissedAsync(preview, preview.Donations[1], true);
        checks.That("AC6", "Spende ohne Zuordnung erledigen schreibt keinen Betrag gut",
            skippedGift.Donations.Count(d => d.Open) == 1 && skippedGift.DismissedCount == 1 &&
            await Store.Query(services, db => db.PayPalImports.SingleAsync()) is
                { RegistrationId: null, Dismissed: true, ExtraDonationCents: null }, "");
        await importer.SetDismissedAsync(skippedGift, skippedGift.Donations.Single(d => d.Dismissed), false);
        var skipped = await importer.SetDismissedAsync(preview, first, true);
        checks.That("AC6", "Erledigte Zahlung ist kein Spendenziel und auch mit alter Vorschau nicht mehr importierbar",
            skipped.Donations.Count == 2 && skipped.Donations.All(d => d.Open && d.Matches.Count == 0) &&
            await Refused(() => importer.ImportAsync(preview, Stock.PointId)), "");
        await importer.SetDismissedAsync(skipped, skipped.Rows.Single(r => r.Dismissed), false);
        var count = await importer.ImportAsync(preview, Stock.PointId);
        var saved = await Store.Query(services, db => db.Registrations.SingleAsync(r => r.Customer == "Max Sommer"));
        checks.That("AC6", "Nur die Auswahl wird mit korrigierter Baumzahl, Berliner Zahlungstag und unverändertem Bruttobetrag gespeichert",
            count == 2 && saved.TreeCount == 3 && saved.Donation == 12.50 && saved.RegistrationDate.Day == 21 && saved.CreatedBy == email
            && saved.Comment == "" && saved.Mail == "test@example.org" && await Refused(() => importer.ImportAsync(preview, Stock.PointId)), "");
        var overview = await AsAccount(services, email, service => service.GetPickupOverview());
        checks.That("AC6", "Zusatzspende erhöht nur Spenden und Einnahmen der passenden Stelle, keine Extra-Bäume",
            overview is { Pickups: 6, Trees: 11, Revenue: 95.50, Donations: 62.50 }
            && overview.Points.Single(p => p.Name == Stock.PointName).Extra == 12.50
            && overview.Points.Sum(p => p.Donations) == overview.Donations, overview.ToString());
        var followUp = await importer.PreviewAsync(day, day);
        var later = followUp.Donations.Single(d => !d.Imported);
        later.Selected = true;
        checks.That("AC6", "Eine spätere Spende kann ohne neue Annahmestelle derselben gespeicherten Abholung zugeordnet werden",
            later.Matches.Single() is { Name: "Lena Winter", Draft: null }
            && followUp.Donations.Single(d => d.Imported).TargetId == later.TargetId
            && await importer.ImportAsync(followUp, "") == 0
            && await Refused(() => importer.ImportAsync(followUp, "")), "");
        var updated = await AsAccount(services, email, service => service.GetPickupOverview());
        checks.That("AC6", "Zwei Spenden an einer Abholung zählen genau einmal, der Anmeldebetrag bleibt erhalten",
            updated is { Pickups: 6, Trees: 11, Revenue: 108, Donations: 75 }
            && updated.Points.Sum(p => p.Extra) == 25, updated.ToString());
        await Store.Query(services, db => db.Registrations.Where(r => r.Id == saved.Id).ExecuteDeleteAsync());
        var again = await importer.PreviewAsync(day, day);
        checks.That("AC6", "PayPal erkennt auch nach Löschen der Abholung die bereits importierte Zahlung",
            again.Rows.Count(r => r.Imported) == 2 && await Store.Query(services, db => db.PayPalImports.CountAsync(i => i.RegistrationId == null)) == 1, "");
        var unknown = again.Rows.Single(r => r.Open);
        var cleared = await importer.SetDismissedAsync(again, unknown, true);
        var closedRow = cleared.Rows.Single(r => r.Dismissed);
        checks.That("AC6", "Unklare Zahlung nur einmal erledigen, gelöschte Anmeldung weiterhin gegen Doppelimport schützen",
            !closedRow.Open && !closedRow.Imported && cleared.DismissedCount == 1 &&
            await Refused(() => importer.SetDismissedAsync(again, unknown, true)) &&
            await Refused(() => importer.SetDismissedAsync(cleared, cleared.Rows.Single(r => r.Form.Customer == "Max Sommer"), false)) &&
            (await importer.PreviewAsync(day, day)).DismissedCount == 1, "");
        var restored = await importer.SetDismissedAsync(cleared, closedRow, false);
        checks.That("AC6", "Wieder öffnen gibt nur die erledigte Zahlung frei",
            restored.Rows.Single(r => r.Open).Form.Customer == "Eva Berg" && restored.DismissedCount == 0 &&
            restored.Rows.Count(r => r.Imported) == 2 && restored.Donations.All(d => d.Imported), "");
        return true;
    }

    public static async Task AC6_EveryCellPerAccount(IServiceProvider services, AppBackend app, Checks checks)
    {
        await SeedStock(services);
        await Grants.SwitchOn(app);
        await Grants.AddRoles(app, Accounts.TeamNord, "Tourteam");
        await Accounts.Identity(app, async (users, _) => (await users.AddClaimAsync((await users.FindByNameAsync(Accounts.TeamNord))!, new Claim(Rights.TourClaimType, Stock.NordId))).Succeeded);
        await Grants.AddRoles(app, Accounts.TeamSued, "Tourteam");
        await Grants.Account(app, Grants.Neu, []);

        async Task<string> Cell(string email, HttpClient client, Right right)
        {
            if (right.Scoped)
            {
                async Task<string> Tour(string tourId) => right.Id switch
                {
                    Rights.ToursRead => await Act(email, async s => (await s.GetCollectionTourDetail(tourId))?.Tour.Id == tourId),
                    Rights.ToursPrint => await Download(client, $"export/collectiontours/{tourId}/registrations/pdf"),
                    _ => await Download(client, $"export/collectiontours/{tourId}/registrations/csv")
                };
                var (nord, sued) = (await Tour(Stock.NordId), await Tour(Stock.SuedId));
                if (nord.StartsWith("Fehler", StringComparison.Ordinal) || sued.StartsWith("Fehler", StringComparison.Ordinal)) return $"Nord {nord}, Süd {sued}";
                return nord == "Ja" && sued == "Ja" ? "Alle Touren" : nord == "Ja" || sued == "Ja" ? "Zugeordnete Touren" : "—";
            }

            // Ein „Ja“ verlangt die gelungene Fachaktion mit gültigen Daten und ihrem Ergebnis, nicht nur die bestandene Prüfung.
            var k = email.Split('@')[0];
            return right.Id switch
            {
                Rights.PickupsCreate => await Act(email, async s =>
                {
                    var created = await s.CreateRegistration(email, new Registration { Customer = $"Matrix {k}", StreetId = Stock.Ahornweg, Housenumber = 9, TreeCount = 1, Donation = 5, RegistrationPointId = Stock.PointId, RegistrationDate = DateTime.UtcNow.Date });
                    return created.Street == "Ahornweg 3-ꝏ | Musterstadt" && await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == created.Id && r.Customer == $"Matrix {k}"));
                }),
                Rights.PickupsRead => await Act(email, async s => (await s.GetPickupRows()).Any(r => r.Customer == "Anna Ahorn" && r.Phone == "0151 0000001")),
                Rights.PickupsEdit => await Act(email, async s =>
                {
                    var anna = await Store.Query(services, db => db.Registrations.Where(r => r.Customer == "Anna Ahorn").Select(r => r.Id).SingleAsync());
                    var loaded = (await s.GetRegistrationById(anna))!;
                    loaded.Comment = $"geprüft von {k}";
                    var saved = await s.UpdateRegistration(email, anna, loaded);
                    return saved.Comment == $"geprüft von {k}" && await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == anna && r.Comment == $"geprüft von {k}"));
                }),
                Rights.PickupsDelete => await Act(email, async s =>
                {
                    var probe = await Stock.AddPickup(services, $"Löschprobe {k}", Stock.Eichenstrasse, 30, "", 9, 1, 1);
                    await s.DeleteRegistration(probe);
                    return !await Store.Query(services, db => db.Registrations.AnyAsync(r => r.Id == probe));
                }),
                Rights.PickupsExport => await Download(client, "export/registrations/csv"),
                Rights.PayPalImport => await CheckPayPal(services, email) ? "Ja" : "—",
                Rights.Money => await StartShowsMoney(email) ? "Ja" : "—",
                Rights.ToursMaintain => await Act(email, async s =>
                {
                    var tour = await s.CreateCollectionTour(email, new CollectionTour { Name = $"Matrixtour {k}" });
                    var stored = await Store.Query(services, db => db.CollectionTours.AnyAsync(t => t.Id == tour.Id));
                    await s.DeleteCollectionTour(tour.Id!);
                    return stored && !await Store.Query(services, db => db.CollectionTours.AnyAsync(t => t.Id == tour.Id));
                }),
                Rights.FlyersRead => await Download(client, "export/distributiontours/csv"),
                Rights.FlyersMaintain => await Act(email, async s =>
                {
                    var tour = await s.CreateDistributionTour(email, new DistributionTour { Name = $"Matrixzettel {k}" });
                    var stored = await Store.Query(services, db => db.DistributionTours.AnyAsync(t => t.Id == tour.Id));
                    await s.DeleteDistributionTour(tour.Id!);
                    return stored && !await Store.Query(services, db => db.DistributionTours.AnyAsync(t => t.Id == tour.Id));
                }),
                Rights.StreetsRead => await Download(client, "export/streets/csv"),
                Rights.StreetsMaintain => await Act(email, async s =>
                {
                    var street = await s.CreateStreet(email, new Street { Name = $"Matrixweg {k}", ZipCode = "99999", City = Stock.City, District = "Mitte" });
                    var stored = await Store.Query(services, db => db.Streets.AnyAsync(x => x.Id == street.Id));
                    await s.DeleteStreet(street.Id!);
                    return stored && !await Store.Query(services, db => db.Streets.AnyAsync(x => x.Id == street.Id));
                }),
                Rights.PointsRead => await Download(client, "export/registrationpoints/csv"),
                Rights.PointsMaintain => await Act(email, async s =>
                {
                    var point = await s.CreateRegistrationPoint(email, new RegistrationPoint { Name = $"Matrixstelle {k}", Address = "Matrixweg 1, 99999 Musterstadt" });
                    var stored = await Store.Query(services, db => db.RegistrationPoints.AnyAsync(x => x.Id == point.Id));
                    await s.DeleteRegistrationPoint(point.Id!);
                    return stored && !await Store.Query(services, db => db.RegistrationPoints.AnyAsync(x => x.Id == point.Id));
                }),
                _ => await Admin(client)
            };
        }

        // „Ja“ nur mit gelungenem Ergebnis, „—“ bei der Zugriffsmeldung; jede andere Ausnahme oder ein falsches Ergebnis ist ein Fehler.
        async Task<string> Act(string email, Func<ApplicationDbService, Task<bool>> action)
        {
            try
            {
                return await AsAccount(services, email, action) ? "Ja" : "Fehler: falsches Ergebnis";
            }
            catch (AccessDeniedException)
            {
                return "—";
            }
            catch (Exception ex)
            {
                return $"Fehler: {ex.GetType().Name} {ex.Message}";
            }
        }

        async Task<string> Download(HttpClient client, string path)
        {
            var (status, body, file) = await Get(client, path);
            return status == HttpStatusCode.OK && file && body.Length > 0 ? "Ja" : status == HttpStatusCode.Forbidden && !file ? "—" : $"Fehler: {(int)status}";
        }

        async Task<string> Admin(HttpClient client)
        {
            var (status, body, _) = await Get(client, "odata/Identity/ApplicationUsers");
            return status == HttpStatusCode.OK && body.Contains(Accounts.Annahme, StringComparison.Ordinal) ? "Ja" : status == HttpStatusCode.Forbidden ? "—" : $"Fehler: {(int)status}";
        }

        async Task<bool> StartShowsMoney(string email)
        {
            await using var start = await Open<ChristmasTreeManager.Components.Pages.Index>(services, app, email, "");
            await start.WaitFor(() => start.Tree().All(n => n.Name == "h2" || n.Attr("id") == "no-rights").Any(), "Start ist geladen");
            return Text(start).Contains("Einnahmen", StringComparison.Ordinal);
        }

        var table = new Dictionary<string, Func<Right, string>>
        {
            [Accounts.Orga] = r => r.Scoped ? "Alle Touren" : "Ja",
            [Accounts.Annahme] = r => r.Id is Rights.PickupsCreate or Rights.PickupsRead or Rights.PickupsEdit ? "Ja" : "—",
            [Accounts.TeamNord] = r => r.Id is Rights.ToursRead or Rights.ToursPrint ? "Zugeordnete Touren" : "—",
            [Accounts.TeamSued] = _ => "—",
            [Grants.Neu] = _ => "—"
        };
        var wrong = new List<string>();
        foreach (var (email, expected) in table)
        {
            using var client = await Grants.ClientOf(app, email);
            foreach (var right in Rights.Catalog)
            {
                var cell = await Cell(email, client, right);
                if (cell != expected(right)) wrong.Add($"{email} {right.Id}: {cell} statt {expected(right)}");
            }
        }
        checks.That("AC6", "Jede Zelle der Startbelegung je Konto über Fachdienst und Adressen, ein „Ja“ nur mit gelungener Fachaktion samt Ergebnis (Erfassen, Korrigieren, Löschen, Anlegen und Löschen von Touren, Zetteltouren, Straßen und Annahmestellen, Dateien mit Inhalt): Orga alles, Annahme erfassen, lesen, korrigieren, Tourteam mit Tour Nord nur diese lesen und drucken, Tourteam ohne Tour und Konto ohne Rolle nichts",
            wrong.Count == 0, string.Join(" | ", wrong));
        var signIns = new List<string>();
        foreach (var email in table.Keys)
            if (!await Accounts.CanSignIn(app, email, Accounts.EntryOf(email))) signIns.Add(email);
        checks.That("AC6", "Jedes dieser Konten meldet sich mit seinem bisherigen Passwort an und behält seine Rollen",
            signIns.Count == 0 && (await Accounts.RolesOf(app, Accounts.Orga)).SequenceEqual(["Orga"]) && (await Accounts.RolesOf(app, Accounts.Annahme)).SequenceEqual(["Annahme"])
            && (await Accounts.RolesOf(app, Accounts.TeamSued)).SequenceEqual(["Tourteam"]), string.Join(", ", signIns));
    }
}

/// <summary>
/// Umgebung der P5-Suite: eine frische SQLite-Datei für App und Identity, ein Testhost an der Loopback-Adresse und
/// ein eigenes Test-Postfach. Der Testhost baut den Kontoteil von Program.cs nach (Controller, Identity mit
/// Cookie-Sitzungen, OData für Konten); die Seiten rendert weiter der Test, über den Router der App.
/// </summary>
sealed class AccountLab : IAsyncDisposable
{
    private readonly WebApplication _host;
    private readonly SocketsHttpHandler _connection = new() { UseCookies = false };

    public TestMailbox Mailbox { get; }
    public Uri BaseAddress { get; }
    public bool DatabaseWasNew { get; }
    public IReadOnlyDictionary<string, string?> MailSettings { get; }

    /// <summary>Dienste der gerenderten Seiten; jede Sitzung bekommt daraus einen eigenen Scope.</summary>
    public ServiceProvider Ui { get; }

    private AccountLab(WebApplication host, TestMailbox mailbox, Dictionary<string, string?> mailSettings, string connectionString, bool databaseWasNew)
    {
        _host = host;
        Mailbox = mailbox;
        MailSettings = mailSettings;
        DatabaseWasNew = databaseWasNew;
        BaseAddress = new Uri(host.Urls.Single().TrimEnd('/') + "/");
        Ui = BuildUiServices(connectionString, mailSettings, BaseAddress, _connection);
    }

    /// <param name="mailAvailable">Ohne Versand zeigen die Mail-Einstellungen auf einen Port, an dem niemand annimmt.</param>
    public static async Task Run(Checks checks, string title, Func<AccountLab, Task> body, bool mailAvailable = true)
    {
        Console.WriteLine($"--- {title} auf frischem Testhost mit eigenem Test-Postfach ---");
        var workDir = Path.Combine(Path.GetTempPath(), "ctm-pilot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        var databaseFile = Path.Combine(workDir, "ctm-pilot-p5.db");
        await using var mailbox = new TestMailbox();
        // Belegt einen Port, ohne Verbindungen anzunehmen: Der Versand dorthin scheitert sofort.
        using var closedPort = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        closedPort.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        try
        {
            var databaseWasNew = !File.Exists(databaseFile);
            var mailSettings = mailbox.AppSettings();
            if (!mailAvailable) mailSettings["Smtp:Port"] = ((IPEndPoint)closedPort.LocalEndPoint!).Port.ToString(CultureInfo.InvariantCulture);
            var connectionString = $"Data Source={databaseFile};Pooling=False";
            await using var lab = new AccountLab(await StartHost(connectionString, mailSettings), mailbox, mailSettings, connectionString, databaseWasNew);
            await body(lab);
        }
        catch (Exception ex)
        {
            checks.Fail("RUN", $"{title}: Unerwarteter Abbruch: {ex}");
        }
        finally
        {
            try { Directory.Delete(workDir, recursive: true); } catch { /* temporäre Dateien best effort */ }
        }
    }

    /// <summary>Der Kontoteil von Program.cs: dieselben Dienste und dieselbe Reihenfolge der Pipeline, ohne Seiten und statische Dateien.</summary>
    private static async Task<WebApplication> StartHost(string connectionString, Dictionary<string, string?> mailSettings)
    {
        // Umgebung „Production“: Der lokale Entwicklungszugang admin/admin des AccountControllers ist abgeschaltet.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection(mailSettings);
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole().SetMinimumLevel(LogLevel.Error);
        // Schlüssel der Anmelde-Cookies nur im Speicher; der Lauf legt nichts im Benutzerverzeichnis ab.
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();

        builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)));
        builder.Services.AddDbContext<IdentityDbContext>(options => options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)));
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        builder.Services.AddIdentity<ApplicationUser, ApplicationRole>()
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddDefaultTokenProviders();
        // Wie in Program.cs: der Entscheider der Rollenrechte und die Verwaltung der Konten.
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<AccessService>().AddScoped<AccountAdministration>();
        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(AccountController).Assembly)
            .AddOData(o =>
            {
                var oDataBuilder = new ODataConventionModelBuilder();
                oDataBuilder.EntitySet<ApplicationUser>("ApplicationUsers");
                var usersType = oDataBuilder.StructuralTypes.First(x => x.ClrType == typeof(ApplicationUser));
                usersType.AddProperty(typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.Password)));
                usersType.AddProperty(typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.ConfirmPassword)));
                usersType.AddCollectionProperty(typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.CollectionTours)));
                oDataBuilder.EntitySet<ApplicationRole>("ApplicationRoles");
                o.AddRouteComponents("odata/Identity", oDataBuilder.GetEdmModel()).Count().Filter().OrderBy().Expand().Select().SetMaxTop(null).TimeZone = TimeZoneInfo.Utc;
            });

        var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.MapControllers();
        app.UseAuthentication();
        app.UseAuthorization();
        // Steht für die Seiten der App: Der Testhost liefert keine Seiten aus, der Test rendert sie selbst.
        app.MapFallback(() => Results.Content("<!DOCTYPE html><title>CTM-Testhost</title>", "text/html"));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
        }
        await app.StartAsync();
        return app;
    }

    private static ServiceProvider BuildUiServices(string connectionString, Dictionary<string, string?> mailSettings, Uri baseAddress, HttpMessageHandler connection)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(mailSettings).Build());
        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)));
        services.AddScoped<ApplicationDbService>();
        services.AddScoped<WorkspaceSession>();
        services.AddRadzenComponents();
        services.AddHotKeys2();
        // Anmeldezustand wie in der App: SecurityService fragt den Testhost mit den Cookies des Seitenaufrufs.
        services.AddAuthorizationCore();
        services.AddScoped<BrowserTab>();
        services.AddScoped<IHttpClientFactory>(sp => new TabHttpClientFactory(sp.GetRequiredService<BrowserTab>(), baseAddress, connection));
        services.AddScoped<SecurityService>();
        services.AddScoped<AuthenticationStateProvider, ApplicationAuthenticationStateProvider>();
        // Der Entscheider der Rollenrechte liest wie in der App frisch aus dem Identity-Speicher.
        services.AddDbContext<IdentityDbContext>(options => options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)));
        services.AddScoped<AccessService>();
        // Browserdienste ersetzen.
        services.AddScoped<PilotJsRuntime>();
        services.AddScoped<IJSRuntime>(sp => sp.GetRequiredService<PilotJsRuntime>());
        services.AddScoped(_ => new PilotNavigationManager(baseAddress.AbsoluteUri) { ForceLoadLeavesPage = true });
        services.AddScoped<NavigationManager>(sp => sp.GetRequiredService<PilotNavigationManager>());
        services.AddSupplyValueFromQueryProvider();
        services.AddSingleton<INavigationInterception, NoNavigationInterception>();
        services.AddSingleton<IScrollToLocationHash, NoScrollToLocationHash>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    /// <summary>Absolute Adresse, wie die Navigation der Sitzung sie schreibt.</summary>
    public string Address(string relative) => new Uri(BaseAddress, relative).ToString();

    /// <summary>Arbeitet mit den Diensten des Testhosts, zum Beispiel für Testbestand und Nachlesen der Konten.</summary>
    public async Task<T> OnHost<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider);
    }

    public Task<ApplicationUser?> Account(string userName) =>
        OnHost(sp => sp.GetRequiredService<IdentityDbContext>().Users.AsNoTracking().SingleOrDefaultAsync(u => u.UserName == userName));

    public async ValueTask DisposeAsync()
    {
        await Ui.DisposeAsync();
        await _host.StopAsync();
        await _host.DisposeAsync();
        _connection.Dispose();
    }
}

/// <summary>Die Cookies, mit denen ein Seitenaufruf begann. Wie in der App gelten sie für die ganze Sitzung.</summary>
sealed class BrowserTab
{
    public string CookieHeader { get; set; } = string.Empty;
}

/// <summary>Ersetzt den HTTP-Client der App, der die Cookies der Browseranfrage weiterreicht (Program.cs, „ChristmasTreeManager“).</summary>
sealed class TabHttpClientFactory(BrowserTab tab, Uri baseAddress, HttpMessageHandler connection) : IHttpClientFactory
{
    public HttpClient CreateClient(string name)
    {
        var client = new HttpClient(connection, disposeHandler: false) { BaseAddress = baseAddress };
        if (tab.CookieHeader.Length > 0) client.DefaultRequestHeaders.Add("Cookie", tab.CookieHeader);
        return client;
    }
}

sealed class NoNavigationInterception : INavigationInterception
{
    public Task EnableNavigationInterceptionAsync() => Task.CompletedTask;
}

sealed class NoScrollToLocationHash : IScrollToLocationHash
{
    public Task RefreshScrollPositionForHash(string locationAbsolute) => Task.CompletedTask;
}

/// <summary>
/// Ein Browser der P5-Suite mit eigenen Cookies. Jeder Seitenaufruf ist eine neue Sitzung über den Router der App;
/// Adressen des Servers (Account/…) ruft er wirklich über HTTP ab und folgt den Weiterleitungen.
/// </summary>
sealed class Browser : IAsyncDisposable
{
    private readonly AccountLab _lab;
    private readonly CookieContainer _cookies = new();
    private readonly HttpClient _http;
    private UiSession? _page;

    public Browser(AccountLab lab)
    {
        _lab = lab;
        _http = new HttpClient(new SocketsHttpHandler { CookieContainer = _cookies, UseCookies = true }) { BaseAddress = lab.BaseAddress };
    }

    /// <summary>Adressen der Seitenaufrufe in ihrer Reihenfolge, relativ zur App.</summary>
    public List<string> History { get; } = [];

    /// <summary>Die Seite, die gerade offen ist.</summary>
    public UiSession Page => _page ?? throw new InvalidOperationException("Es ist noch keine Seite geladen.");

    private string Relative(string address)
    {
        var uri = new Uri(_lab.BaseAddress, address);
        if (uri.Authority != _lab.BaseAddress.Authority) throw new InvalidOperationException($"Die Adresse {uri} liegt außerhalb der App.");
        return uri.PathAndQuery.TrimStart('/');
    }

    private static bool IsServerAddress(string relative) =>
        relative.StartsWith("Account/", StringComparison.OrdinalIgnoreCase) || relative.StartsWith("odata/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Ruft eine Adresse auf, wie es die Adresszeile oder ein vollständiger Seitenwechsel tut, und liefert die Seite, die am Ende steht.</summary>
    public async Task<UiSession> Load(string address)
    {
        if (_page is not null) await _page.DisposeAsync();
        _page = null;

        var relative = Relative(address);
        for (var hop = 0; hop < 6; hop++)
        {
            if (IsServerAddress(relative))
            {
                using var response = await _http.GetAsync(relative);
                relative = Relative(response.RequestMessage!.RequestUri!.AbsoluteUri);
                if (IsServerAddress(relative)) throw new InvalidOperationException($"Der Server hat von {address} nicht auf eine Seite geleitet: {relative} ({(int)response.StatusCode}).");
                continue;
            }

            History.Add(relative);
            var cookies = _cookies.GetCookieHeader(_lab.BaseAddress);
            var session = await UiSession.Open(_lab.Ui, relative, services => services.GetRequiredService<BrowserTab>().CookieHeader = cookies);
            session.Js.SignIn = PostSignIn;
            await session.WaitFor(() => session.Errors.Count > 0 || session.Nav.Navigations.Any(n => n.ForceLoad) || session.Headings().Count > 0, $"Seite „{relative}“ ist geladen");
            // Die Anmeldeprüfung des Routers schickt nicht angemeldete Besucher mit einem vollständigen Seitenwechsel weiter.
            if (session.Headings().Count == 0 && session.Nav.Navigations.LastOrDefault(n => n.ForceLoad) is { Uri: not null } redirect)
            {
                await session.DisposeAsync();
                relative = Relative(redirect.Uri);
                continue;
            }

            return _page = session;
        }

        throw new InvalidOperationException($"Zu viele Weiterleitungen ab {address}: {string.Join(" -> ", History)}");
    }

    /// <summary>Folgt dem vollständigen Seitenwechsel, den die Seite zuletzt ausgelöst hat (nach Anmelden und Abmelden).</summary>
    public Task<UiSession> Follow() => Load(Page.Nav.Navigations.Last(n => n.ForceLoad).Uri);

    // Was die Browserfunktion ctmAccount.signIn tut: POST der Felder an Account/Login, Weiterleitungen folgen, Cookies behalten.
    private async Task<object> PostSignIn(Dictionary<string, string> fields)
    {
        using var response = await _http.PostAsync("Account/Login", new FormUrlEncodedContent(fields));
        return new { status = (int)response.StatusCode, url = response.RequestMessage!.RequestUri!.AbsoluteUri };
    }

    /// <summary>Fragt den Testhost mit den Cookies des Browsers, wer angemeldet ist; <c>null</c> heißt niemand.</summary>
    public async Task<string?> SignedInAs()
    {
        using var response = await _http.PostAsync("Account/CurrentUser", null);
        var state = JsonSerializer.Deserialize<ApplicationAuthenticationState>(await response.Content.ReadAsStringAsync(), JsonSerializerOptions.Web);
        return state is { IsAuthenticated: true } ? state.Name : null;
    }

    /// <summary>Eine Anfrage an den Server ohne Seite, zum Beispiel an eine geschützte Schnittstelle.</summary>
    public async Task<(int Status, string FinalAddress, string Body)> Request(HttpMethod method, string relative, Dictionary<string, string>? form = null)
    {
        using var request = new HttpRequestMessage(method, relative) { Content = form is null ? null : new FormUrlEncodedContent(form) };
        using var response = await _http.SendAsync(request);
        return ((int)response.StatusCode, Relative(response.RequestMessage!.RequestUri!.AbsoluteUri), await response.Content.ReadAsStringAsync());
    }

    public async ValueTask DisposeAsync()
    {
        if (_page is not null) await _page.DisposeAsync();
        _http.Dispose();
    }
}

/// <summary>P5 (Issue #20): Anmeldung, Registrierung, „Passwort vergessen“, Profil und Abmelden. Beispiele P5-E1 bis P5-E9, P5-K1 bis P5-K5.</summary>
static class AccountExamples
{
    public const string Orga = "orga@beispiel.de";
    public const string Annahme = "annahme@beispiel.de";
    public const string Neu = "neu@beispiel.de";
    /// <summary>Bestätigtes Konto mit einem Benutzernamen ohne E-Mail-Form, wie das eingebaute Konto der App.</summary>
    public const string Leitung = "testleitung";

    // Synthetische Kennwörter des Testbestands. Bis auf das letzte erfüllen sie die Passwortregel der App.
    public const string Tanne = "Tanne-2026";
    public const string Fichte = "Fichte-2027";
    public const string Linde = "Linde-2028";
    /// <summary>Gehört zu keinem Konto: das „falsche Passwort“ der Beispiele.</summary>
    public const string Kiefer = "Kiefer-1999";
    public const string ZuEinfach = "tanne";

    /// <summary>Die Namen der vier Abholungen des freigegebenen Testbestands.</summary>
    private static readonly string[] StockNames = ["Lea Probe", "Jonas Muster", "Karl Test", "Mia Platzhalter"];

    /// <summary>Die vier Adressen der App ohne Anmeldung, sortiert.</summary>
    public static readonly string[] OpenAddresses = ["/application-user/register", "/einsatz", "/forgot-password", "/login", "/unauthorized"];

    private const string RegistrationSubject = "Confirm your registration";
    private const string ResetSubject = "Confirm your password reset";

    // Englische Texte des Servers, die auf keiner Seite stehen dürfen.
    private static readonly string[] ServerWords = ["Invalid", "invalid", "Username", "already taken", "Passwords must", "Incorrect", "Exception", "refused", "Unable to", "Failure", "not confirmed"];

    public static async Task RunAll(Checks checks)
    {
        await AccountLab.Run(checks, "P5 Anmeldung, Registrierung und Passwortanfrage: P5-E1 bis P5-E6, P5-K1, P5-K2", async lab =>
        {
            await Seed(lab);
            await TestSetup(lab, checks);
            await E1_SignInLeadsToRequestedPage(lab, checks);
            await E2_WrongPasswordKeepsEmail(lab, checks);
            await using (var browser = new Browser(lab))
            {
                await E3_RegistrationSendsConfirmation(lab, checks, browser);
                await E4_UnconfirmedAccountIsRejected(lab, checks, browser);
            }
            await E5_PasswordRequestSendsLink(lab, checks);
            await E6_PasswordRequestWithoutEmail(lab, checks);
            await SignInRules(lab, checks);
            await ReturnAddress(lab, checks);
            await NativeSignInReturnAddress(lab, checks);
            await ConfirmationLinks(lab, checks);
            await RegistrationRejections(lab, checks);
            await PasswordRequestForUnknownAddress(lab, checks);
            await PasswordResetLink(lab, checks);
        });

        await AccountLab.Run(checks, "P5 Profil, Abmelden und Zugriffsschutz: P5-E7 bis P5-E9, P5-K3, P5-K4, P5-K5", async lab =>
        {
            await Seed(lab);
            await E7_DifferentRepetitionKeepsPassword(lab, checks);
            await E8_PasswordChange(lab, checks);
            // Ab hier gilt für orga@beispiel.de das in P5-E8 gesetzte Kennwort.
            await E9_SignOutProtectsPages(lab, checks);
            await ProfileRejections(lab, checks);
            await SignOutFromMoreAndProfile(lab, checks);
            await ProtectedPages(lab, checks);
            await FormsAndOperation(lab, checks);
        });

        await AccountLab.Run(checks, "P5 Versandfehler: P5-K2", async lab =>
        {
            await Seed(lab);
            await MailFailure(lab, checks);
        }, mailAvailable: false);

        Sources(checks);
        Rules.AccountStylesheet(checks);
    }

    // ---- Testbestand und Hilfen ----

    /// <summary>
    /// Der vollständige Testbestand des freigegebenen Entwurfs: Stammdaten mit Teams und Zetteltouren, die vier Abholungen
    /// und die vier Konten mit den Rollen Orga und Annahme.
    /// </summary>
    private static async Task Seed(AccountLab lab)
    {
        await Stock.SeedApprovedStock(lab.Ui);
        await lab.OnHost(async services =>
        {
            var roles = services.GetRequiredService<RoleManager<ApplicationRole>>();
            Ensure(await roles.CreateAsync(new ApplicationRole { Name = "Orga" }));
            Ensure(await roles.CreateAsync(new ApplicationRole { Name = "Annahme" }));
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var name in new[] { Orga, Annahme, "team-nord@beispiel.de", "team-sued@beispiel.de" })
                Ensure(await users.CreateAsync(new ApplicationUser { UserName = name, Email = name, EmailConfirmed = true }, Tanne));
            Ensure(await users.AddToRoleAsync((await users.FindByNameAsync(Orga))!, "Orga"));
            Ensure(await users.AddToRoleAsync((await users.FindByNameAsync(Annahme))!, "Annahme"));
            return 0;
        });
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Description)));
    }

    private static string PageText(UiSession page) => Regex.Replace(page.Tree().Text(), @"\s+", " ");

    private static List<string> ServerWordsOn(UiSession page) => ServerWords.Where(PageText(page).Contains).ToList();

    private static string Show(IEnumerable<string> values) => $"[{string.Join(" | ", values)}]";

    private static List<TestMailbox.Message> MailSince(AccountLab lab, int before) => lab.Mailbox.Messages.Skip(before).ToList();

    private static bool IsMail(TestMailbox.Message mail, string to, string subject) => mail.To.SequenceEqual([to]) && mail.Subject == subject && mail.From == TestMailbox.Sender;

    private static string Link(TestMailbox.Message mail) => Regex.Match(mail.Body, "href=\"([^\"]+)\"").Groups[1].Value;

    private static async Task SubmitSignIn(UiSession page, string user, string kennwort)
    {
        await page.Type("userName", user);
        await page.Type("password", kennwort);
        await page.SubmitForm("Anmelden");
    }

    /// <summary>Meldet in diesem Browser über die Anmeldeseite an und liefert die Seite, die danach erscheint.</summary>
    private static async Task<UiSession> SignIn(Browser browser, string address, string user, string kennwort)
    {
        var page = await browser.Load(address);
        if (!page.PageShown<Login>()) throw new InvalidOperationException($"Erwartet war die Anmeldeseite, gezeigt wird {Show(page.Headings())}.");
        await SubmitSignIn(page, user, kennwort);
        if (!page.Nav.Navigations.Any(n => n.ForceLoad)) throw new InvalidOperationException($"Die Anmeldung von {user} ist gescheitert: {page.Alert()}");
        return await browser.Follow();
    }

    /// <summary>Frische Sitzung ohne Cookies: Gelingt die Anmeldung über die Anmeldeseite?</summary>
    private static async Task<(bool SignedIn, string? Error)> TrySignIn(AccountLab lab, string user, string kennwort)
    {
        await using var browser = new Browser(lab);
        var page = await browser.Load("login");
        await SubmitSignIn(page, user, kennwort);
        return (page.Nav.Navigations.Any(n => n.ForceLoad) && await browser.SignedInAs() == user, page.Alert());
    }

    /// <summary>G5: frische SQLite-Datenbank mit dem Testbestand, Test-Postfach statt echtem Versand, Testhost nur an der Loopback-Adresse.</summary>
    private static async Task TestSetup(AccountLab lab, Checks checks)
    {
        // Stammdaten wie im Entwurf: Testhof, Tour Nord und Süd mit Teams, Zettel West und Ost, fünf Straßen mit ihren Touren.
        var points = await Store.Query(lab.Ui, db => db.RegistrationPoints.AsNoTracking().OrderBy(p => p.Name).Select(p => p.Name).ToListAsync());
        var tours = (await Store.Query(lab.Ui, db => db.CollectionTours.AsNoTracking().OrderBy(t => t.Name).ToListAsync()))
            .Select(t => $"{t.Name}: {t.Vehicle}, {t.Driver}, {t.TeamLeader}, {t.Staff}").ToList();
        var leaflets = (await Store.Query(lab.Ui, db => db.DistributionTours.AsNoTracking().OrderByDescending(t => t.Name).ToListAsync())).Select(t => $"{t.Name}: {t.Staff}").ToList();
        var streets = (await Store.Query(lab.Ui, db => db.Streets.AsNoTracking().Include(s => s.CollectionTour).Include(s => s.DistributionTour).OrderBy(s => s.Name).ToListAsync()))
            .Select(s => $"{s.Name}: {s.CollectionTour?.Name ?? "ohne Tour"}, {s.DistributionTour?.Name ?? "ohne Zetteltour"}, {s.DistributionTourFormCount} Zettel").ToList();
        checks.That("P5-K5", "Testumgebung: frische SQLite-Datenbank mit den Stammdaten des freigegebenen Testbestands: Testhof, Tour Nord und Süd mit Teams, Zettel West und Ost, fünf Straßen",
            lab.DatabaseWasNew && points.SequenceEqual([Stock.PointName])
            && tours.SequenceEqual(["Tour Nord: Transporter 1, Paul Fahrer, Anna Leitung, Ben Helfer, Clara Helferin", "Tour Süd: Transporter 2, Tom Fahrer, Sara Leitung, David Helfer, Eva Helferin"])
            && leaflets.SequenceEqual(["Zettel West: Jugendgruppe A", "Zettel Ost: Jugendgruppe B"])
            && streets.SequenceEqual(["Ahornweg: Tour Nord, Zettel West, 40 Zettel", "Birkenallee: Tour Süd, Zettel West, 25 Zettel", "Eichenstraße: Tour Nord, Zettel West, 35 Zettel", "Kastanienweg: Tour Süd, Zettel Ost, 30 Zettel", "Lindenstraße: ohne Tour, ohne Zetteltour, 0 Zettel"]),
            $"neu={lab.DatabaseWasNew}, Annahmestellen={Show(points)}, Touren={Show(tours)}, Zetteltouren={Show(leaflets)}, Straßen={Show(streets)}");

        // Die Abholungen stehen so in der Datenbank, wie sie der Entwurf als Bestand führt.
        var approved = Stock.ApprovedPickupsOfDesign();
        var stored = await Stock.StoredPickups(lab.Ui);
        var sums = await Store.Query(lab.Ui, async db => (Trees: await db.Registrations.SumAsync(r => (long)r.TreeCount), Euro: await db.Registrations.SumAsync(r => r.Donation)));
        checks.That("P5-K5", "Testumgebung: Die Datenbank enthält genau die vier Abholungen des freigegebenen Entwurfs (Lea Probe, Jonas Muster, Karl Test, Mia Platzhalter) mit 6 Bäumen und 58 Euro",
            approved.Count == 4 && stored.SequenceEqual(approved) && sums.Trees == 6 && sums.Euro == 58.0
            && approved.Select(a => a.Split(": ")[1].Split(", ")[0]).SequenceEqual(StockNames),
            $"Bäume={sums.Trees}, Euro={sums.Euro.ToString(CultureInfo.InvariantCulture)}, Datenbank={Show(stored)}, Entwurf={Show(approved)}");

        var accounts = await lab.OnHost(async services =>
        {
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var lines = new List<string>();
            foreach (var user in await users.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync())
                lines.Add($"{user.UserName} ({(user.EmailConfirmed ? "bestätigt" : "nicht bestätigt")}; Rollen: {string.Join(", ", await users.GetRolesAsync(user))})");
            return lines;
        });
        checks.That("P5-K5", "Testumgebung: genau die vier bestätigten Konten des Testbestands, orga@beispiel.de mit der Rolle Orga und annahme@beispiel.de mit der Rolle Annahme",
            accounts.SequenceEqual([$"{Annahme} (bestätigt; Rollen: Annahme)", $"{Orga} (bestätigt; Rollen: Orga)", "team-nord@beispiel.de (bestätigt; Rollen: )", "team-sued@beispiel.de (bestätigt; Rollen: )"]),
            Show(accounts));
        checks.That("P5-K5", "Testumgebung: Der Testhost lauscht nur an der Loopback-Adresse, seine Mail-Einstellungen zeigen auf das eigene Test-Postfach",
            IPAddress.IsLoopback(IPAddress.Parse(lab.BaseAddress.Host)) && lab.MailSettings["Smtp:Host"] == IPAddress.Loopback.ToString()
            && lab.MailSettings["Smtp:Port"] == lab.Mailbox.Port.ToString(CultureInfo.InvariantCulture) && lab.Mailbox.Port != Store.Mailbox!.Port && lab.Mailbox.Messages.Count == 0,
            $"Host={lab.BaseAddress}, Smtp={lab.MailSettings["Smtp:Host"]}:{lab.MailSettings["Smtp:Port"]}");
        var password = await lab.OnHost(services => Task.FromResult(services.GetRequiredService<IOptions<IdentityOptions>>().Value.Password));
        checks.That("P5-K2", "Die Passwortregel der Anzeige entspricht den Regeln, die Identity anwendet: 6 Zeichen, Groß- und Kleinbuchstabe, Ziffer, Sonderzeichen",
            password is { RequiredLength: 6, RequireUppercase: true, RequireLowercase: true, RequireDigit: true, RequireNonAlphanumeric: true }
            && AccountFeedback.PasswordRule == "Das Passwort braucht mindestens 6 Zeichen, je einen Groß- und Kleinbuchstaben, eine Ziffer und ein Sonderzeichen."
            && !File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager", "Program.cs")).Contains("IdentityOptions"),
            $"Länge={password.RequiredLength}, Groß={password.RequireUppercase}, Klein={password.RequireLowercase}, Ziffer={password.RequireDigit}, Sonderzeichen={password.RequireNonAlphanumeric}");
    }

    // ---- Beispiele P5-E1 bis P5-E6 ----

    public static async Task E1_SignInLeadsToRequestedPage(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: Niemand ist angemeldet, das Konto orga@beispiel.de ist bestätigt.
        var account = await lab.Account(Orga);
        checks.That("P5-E1", "Gegeben: Niemand ist angemeldet, das Konto orga@beispiel.de ist bestätigt",
            account is { EmailConfirmed: true } && await browser.SignedInAs() is null, $"bestätigt={account?.EmailConfirmed}");

        // Wenn: Jemand ruft die Seite der Abholungen auf ...
        var page = await browser.Load("registrations");
        checks.That("P5-E1", "Zuerst erscheint die Anmeldeseite, nicht die Abholungen",
            page.PageShown<Login>() && !page.PageShown<Registrations>() && page.Headings().SequenceEqual(["Anmelden"]) && browser.History.SequenceEqual(["registrations", "Login?redirectUrl=registrations"]),
            $"Überschriften={Show(page.Headings())}, Seitenaufrufe={Show(browser.History)}");

        // ... und meldet sich dort mit orga@beispiel.de und dem richtigen Passwort an.
        await SubmitSignIn(page, Orga, Tanne);
        checks.That("P5-E1", "Die Anmeldung gelingt und führt mit einem vollständigen Seitenwechsel zur gewünschten Seite",
            page.Alert() is null && page.Nav.Navigations.SequenceEqual([(lab.Address("registrations"), true)]), $"Meldung={page.Alert()}, Navigationen={Show(page.Nav.Navigations.Select(n => n.ToString()))}");

        page = await browser.Follow();
        checks.That("P5-E1", "Nach der Anmeldung erscheint die Seite der Abholungen",
            page.PageShown<Registrations>() && !page.PageShown<Login>() && page.Headings().SequenceEqual(["Abholungen"]) && PageText(page).Contains("4 Abholungen") && StockNames.All(PageText(page).Contains),
            $"Überschriften={Show(page.Headings())}, Seitenaufrufe={Show(browser.History)}, gezeigte Namen des Testbestands={Show(StockNames.Where(PageText(page).Contains))}");
        checks.That("P5-K1", "P5-E1: Die Sitzung gehört dem angemeldeten Konto; im Rahmen steht sein Konto-Menü",
            await browser.SignedInAs() == Orga && page.Tree().ById("account-toggle")?.Attr("aria-label") == $"Konto {Orga}", $"Konto={page.Tree().ById("account-toggle")?.Attr("aria-label")}");
        checks.That("P5-K1", "P5-E1: Weder E-Mail noch Passwort stehen in einer Adresse",
            browser.History.All(a => !a.Contains("beispiel") && !a.Contains(Tanne)), Show(browser.History));
        checks.That("P5-E1", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E2_WrongPasswordKeepsEmail(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: die Anmeldeseite.
        var page = await browser.Load("login");
        checks.That("P5-E2", "Gegeben: die Anmeldeseite", page.PageShown<Login>() && page.Headings().SequenceEqual(["Anmelden"]) && page.Alert() is null, Show(page.Headings()));

        // Wenn: Jemand gibt orga@beispiel.de mit falschem Passwort ein und klickt „Anmelden“.
        await SubmitSignIn(page, Orga, Kiefer);

        checks.That("P5-E2", "Die Seite zeigt „E-Mail oder Passwort stimmt nicht.“", page.PageShown<Login>() && page.Alert() == "E-Mail oder Passwort stimmt nicht.", $"Meldung: {page.Alert() ?? "keine"}");
        checks.That("P5-E2", "Die E-Mail steht noch im Feld", page.Value("userName") == Orga, $"E-Mail-Feld: „{page.Value("userName")}“");
        checks.That("P5-K1", "P5-E2: Das Passwortfeld ist geleert, der Fokus steht darin, und die Seite bleibt ohne Navigation",
            page.Value("password") == "" && page.Js.LastFocus == "f-password" && page.Nav.Navigations.Count == 0, $"Fokus={page.Js.LastFocus}, Navigationen={page.Nav.Navigations.Count}");
        checks.That("P5-K1", "P5-E2: Niemand ist angemeldet, und die Seite zeigt keinen Text des Servers", await browser.SignedInAs() is null && ServerWordsOn(page).Count == 0, Show(ServerWordsOn(page)));
        checks.That("P5-E2", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E3_RegistrationSendsConfirmation(AccountLab lab, Checks checks, Browser browser)
    {
        // Gegeben: die Seite „Konto registrieren“, ein Test-Postfach statt echtem E-Mail-Versand, noch kein Konto neu@beispiel.de.
        var page = await browser.Load("application-user/register");
        var before = lab.Mailbox.Messages.Count;
        checks.That("P5-E3", "Gegeben: die Seite „Konto registrieren“, das Test-Postfach und noch kein Konto neu@beispiel.de",
            page.PageShown<RegisterApplicationUser>() && page.Headings().SequenceEqual(["Konto registrieren"]) && await lab.Account(Neu) is null, Show(page.Headings()));

        // Wenn: Jemand registriert neu@beispiel.de mit zweimal demselben Passwort.
        await page.Type("email", Neu);
        await page.Type("password", Tanne);
        await page.Type("confirm", Tanne);
        await page.SubmitForm("Registrieren");

        checks.That("P5-E3", "Die Anmeldeseite zeigt „Konto angelegt. Bitte bestätigen Sie es über den Link in der E-Mail, dann können Sie sich anmelden.“",
            page.PageShown<Login>() && !page.PageShown<RegisterApplicationUser>()
            && page.StatusLines().SequenceEqual(["Konto angelegt. Bitte bestätigen Sie es über den Link in der E-Mail, dann können Sie sich anmelden."]) && page.Tree().ById("status")?.Attr("role") == "status",
            $"Überschriften={Show(page.Headings())}, Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}");
        var sent = MailSince(lab, before);
        checks.That("P5-E3", "Das Test-Postfach enthält genau eine E-Mail an neu@beispiel.de mit dem Betreff „Confirm your registration“",
            sent.Count == 1 && IsMail(sent[0], Neu, RegistrationSubject), Show(sent.Select(m => $"{string.Join(", ", m.To)}: {m.Subject}")));
        var account = await lab.Account(Neu);
        checks.That("P5-E3", "Das Konto ist angelegt und noch nicht bestätigt", account is { EmailConfirmed: false, Email: Neu }, account is null ? "kein Konto" : $"bestätigt={account.EmailConfirmed}");
        checks.That("P5-K2", "P5-E3: Der Weg zur Anmeldeseite trägt nur den festen Hinweiswert in der Adresse, weder E-Mail noch Passwort",
            page.Nav.Navigations.SequenceEqual([(lab.Address("login?info=registered"), false)]), Show(page.Nav.Navigations.Select(n => n.ToString())));
        checks.That("P5-E3", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    /// <summary>Setzt P5-E3 in derselben Sitzung fort: Die Anmeldeseite steht nach der Registrierung offen.</summary>
    public static async Task E4_UnconfirmedAccountIsRejected(AccountLab lab, Checks checks, Browser browser)
    {
        // Gegeben: das eben registrierte, noch nicht bestätigte Konto neu@beispiel.de.
        var page = browser.Page;
        var account = await lab.Account(Neu);
        checks.That("P5-E4", "Gegeben: das eben registrierte, noch nicht bestätigte Konto neu@beispiel.de", account is { EmailConfirmed: false } && page.PageShown<Login>(), $"bestätigt={account?.EmailConfirmed}");

        // Wenn: Jemand meldet sich mit neu@beispiel.de und dem bei der Registrierung gewählten Passwort an.
        await SubmitSignIn(page, Neu, Tanne);

        checks.That("P5-E4", "Die Anmeldeseite zeigt „Ihr Konto ist noch nicht bestätigt. Bitte öffnen Sie zuerst den Link in der E-Mail.“",
            page.PageShown<Login>() && page.Alert() == "Ihr Konto ist noch nicht bestätigt. Bitte öffnen Sie zuerst den Link in der E-Mail.", $"Meldung: {page.Alert() ?? "keine"}");
        checks.That("P5-E4", "Die E-Mail steht noch im Feld", page.Value("userName") == Neu && page.Value("password") == "", $"E-Mail-Feld: „{page.Value("userName")}“");
        var noNavigation = !page.Nav.Navigations.Any(n => n.ForceLoad);
        var nobody = await browser.SignedInAs() is null;
        page = await browser.Load("registrations");
        checks.That("P5-E4", "Niemand ist angemeldet: Die Abholungen führen weiter zur Anmeldeseite",
            noNavigation && nobody && page.PageShown<Login>() && !page.PageShown<Registrations>(), $"Navigation={!noNavigation}, angemeldet={!nobody}, Überschriften={Show(page.Headings())}");
        checks.That("P5-E4", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E5_PasswordRequestSendsLink(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: die Seite „Passwort vergessen“, das bestätigte Konto orga@beispiel.de, ein Test-Postfach.
        var page = await browser.Load("forgot-password");
        var before = lab.Mailbox.Messages.Count;
        checks.That("P5-E5", "Gegeben: die Seite „Passwort vergessen“, das bestätigte Konto orga@beispiel.de und das Test-Postfach",
            page.PageShown<ResetPassword>() && page.Headings().SequenceEqual(["Passwort vergessen"]) && await lab.Account(Orga) is { EmailConfirmed: true }, Show(page.Headings()));

        // Wenn: Jemand gibt orga@beispiel.de ein und klickt „Neues Passwort anfordern“.
        await page.Type("email", Orga);
        await page.SubmitForm("Neues Passwort anfordern");

        checks.That("P5-E5", "Die Anmeldeseite zeigt den neutralen Hinweis auf die E-Mail mit dem Bestätigungslink",
            page.PageShown<Login>() && page.Tree().ById("status")?.Attr("role") == "status" && page.StatusLines().SequenceEqual(
                ["Wenn es zu dieser E-Mail ein Konto gibt, kommt gleich eine E-Mail mit einem Bestätigungslink. Nach der Bestätigung bekommen Sie ein neues Passwort per E-Mail."]),
            $"Überschriften={Show(page.Headings())}, Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}");
        var sent = MailSince(lab, before);
        checks.That("P5-E5", "Das Test-Postfach enthält genau eine E-Mail an orga@beispiel.de mit dem Betreff „Confirm your password reset“",
            sent.Count == 1 && IsMail(sent[0], Orga, ResetSubject), Show(sent.Select(m => $"{string.Join(", ", m.To)}: {m.Subject}")));
        var stillValid = await TrySignIn(lab, Orga, Tanne);
        checks.That("P5-E5", "Das bisherige Passwort gilt weiter", stillValid.SignedIn, $"Meldung: {stillValid.Error}");
        checks.That("P5-K2", "P5-E5: Der Weg zur Anmeldeseite trägt nur den festen Hinweiswert in der Adresse, nicht die E-Mail",
            page.Nav.Navigations.SequenceEqual([(lab.Address("login?info=reset-requested"), false)]), Show(page.Nav.Navigations.Select(n => n.ToString())));
        checks.That("P5-E5", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E6_PasswordRequestWithoutEmail(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: die Seite „Passwort vergessen“.
        var page = await browser.Load("forgot-password");
        var before = lab.Mailbox.Messages.Count;
        checks.That("P5-E6", "Gegeben: die Seite „Passwort vergessen“ mit leerem Feld", page.PageShown<ResetPassword>() && page.Value("email") == "", page.Value("email"));

        // Wenn: Jemand klickt „Neues Passwort anfordern“ ohne E-Mail.
        await page.SubmitForm("Neues Passwort anfordern");

        var field = page.Field("email");
        checks.That("P5-E6", "Am Feld steht „Bitte E-Mail angeben.“",
            page.ErrorAt("email") == "Bitte E-Mail angeben." && page.LabelOf("f-email") == "E-Mail" && field.Attr("aria-invalid") == "true"
            && (field.Attr("aria-describedby") ?? string.Empty).Split(' ').Contains("f-email-err"), $"Meldung: {page.ErrorAt("email") ?? "keine"}, Beschriftung: {page.LabelOf("f-email")}");
        checks.That("P5-E6", "Es wird keine E-Mail verschickt, und die Seite bleibt stehen",
            MailSince(lab, before).Count == 0 && page.PageShown<ResetPassword>() && page.Nav.Navigations.Count == 0, $"E-Mails={MailSince(lab, before).Count}, Navigationen={page.Nav.Navigations.Count}");
        checks.That("P5-K5", "P5-E6: Die Fehlerliste meldet sich als Alarm, und der Fokus geht ins fehlerhafte Feld",
            page.Alert() == "Bitte eine Angabe prüfen. E-Mail: Bitte E-Mail angeben." && page.Js.LastFocus == "f-email", $"Alarm={page.Alert()}, Fokus={page.Js.LastFocus}");
        checks.That("P5-E6", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    // ---- P5-K1: Regeln der Anmeldung ----

    private static async Task SignInRules(AccountLab lab, Checks checks)
    {
        // Ein Benutzername ohne E-Mail-Form meldet sich über denselben Weg an: Das Formular prüft nur „nicht leer“.
        // Gegeben: Zum Testbestand kommt für diesen Fall ein bestätigtes Konto ohne „@“ hinzu.
        await lab.OnHost(async services =>
        {
            Ensure(await services.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(new ApplicationUser { UserName = Leitung, Email = Leitung, EmailConfirmed = true }, Tanne));
            return 0;
        });
        await using (var browser = new Browser(lab))
        {
            var page = await browser.Load("login");
            var form = page.Tree().All(n => n.Name == "form").Single();
            checks.That("P5-K1", "Das Anmeldeformular trägt novalidate; das E-Mail-Feld hat autocomplete username, das Passwortfeld current-password",
                form.Attributes.ContainsKey("novalidate") && page.Field("userName").Attr("autocomplete") == "username" && page.Field("password").Attr("autocomplete") == "current-password",
                $"novalidate={form.Attributes.ContainsKey("novalidate")}, autocomplete={page.Field("userName").Attr("autocomplete")}/{page.Field("password").Attr("autocomplete")}");
            checks.That("P5-K5", "Beim Öffnen der Anmeldeseite geht der Fokus ins Feld E-Mail", page.Js.FocusCalls.SequenceEqual(["f-userName"]), Show(page.Js.FocusCalls));

            await SubmitSignIn(page, Leitung, Tanne);
            checks.That("P5-K1", "Ein bestätigtes Konto mit einem Benutzernamen ohne „@“ meldet sich über den echten Anmeldeweg an; ohne Rücksprungadresse führt die Anmeldung zum Start",
                page.Alert() is null && page.Nav.Navigations.SequenceEqual([(lab.BaseAddress.ToString(), true)]) && await browser.SignedInAs() == Leitung,
                $"Meldung={page.Alert()}, Navigationen={Show(page.Nav.Navigations.Select(n => n.ToString()))}");
        }

        await using (var browser = new Browser(lab))
        {
            // Leere Felder: Meldungen am Feld, keine Anfrage an den Server.
            var page = await browser.Load("login");
            await page.SubmitForm("Anmelden");
            checks.That("P5-K1", "Ohne Angaben stehen „Bitte E-Mail angeben.“ und „Bitte Passwort angeben.“ am Feld, und es geht keine Anmeldeanfrage hinaus",
                page.ErrorAt("userName") == "Bitte E-Mail angeben." && page.ErrorAt("password") == "Bitte Passwort angeben." && page.LabelOf("f-userName") == "E-Mail" && page.LabelOf("f-password") == "Passwort"
                && page.Js.SignInCalls == 0 && page.Js.LastFocus == "f-userName", $"{page.ErrorAt("userName")} | {page.ErrorAt("password")} | Anfragen={page.Js.SignInCalls}");

            await page.Type("userName", "ohne-at-und-ohne-konto");
            await page.Type("password", Kiefer);
            await page.SubmitForm("Anmelden");
            checks.That("P5-K1", "Ein unbekannter Name ohne „@“ wird nicht am Format abgewiesen, sondern vom Server: „E-Mail oder Passwort stimmt nicht.“",
                page.Js.SignInCalls == 1 && page.Alert() == AccountFeedback.WrongCredentials && page.ErrorAt("userName") is null, $"Anfragen={page.Js.SignInCalls}, Meldung={page.Alert()}");

            // Antwortet die Browserfunktion nicht, steht die allgemeine Meldung da; das Passwort bleibt nicht im Formular.
            page.Js.SignIn = null;
            await SubmitSignIn(page, Orga, Tanne);
            checks.That("P5-K1", "Ohne Antwort auf die Anmeldeanfrage steht „Die Anmeldung hat nicht geklappt. Bitte versuchen Sie es noch einmal.“; E-Mail bleibt, Passwort ist leer",
                page.Alert() == "Die Anmeldung hat nicht geklappt. Bitte versuchen Sie es noch einmal." && page.Value("userName") == Orga && page.Value("password") == "" && page.Nav.Navigations.Count == 0, $"Meldung={page.Alert()}");

            // Die Adresse ist Eingabe: bekannte Werte des Controllers werden deutsche Meldungen, alles andere erscheint nicht.
            page = await browser.Load("login?error=" + Uri.EscapeDataString("Invalid user or password") + "&redirectUrl=registrations");
            checks.That("P5-K1", "Die Rückmeldung des Controllers in der Adresse (Absenden ohne Verbindung) wird zur deutschen Meldung, die Rücksprungadresse bleibt",
                page.Alert() == AccountFeedback.WrongCredentials && page.Value("redirectUrl") == "registrations" && ServerWordsOn(page).Count == 0, $"Meldung={page.Alert()}, Ziel={page.Value("redirectUrl")}");
            page = await browser.Load("login?error=" + Uri.EscapeDataString("Frei gewählter Text 4711 <b>fett</b>"));
            checks.That("P5-K1", "Ein unbekannter Fehlerwert zeigt die allgemeine Meldung; der frei gewählte Text aus der Adresse erscheint nicht auf der Seite",
                page.Alert() == AccountFeedback.SignInFailed && !PageText(page).Contains("4711") && !PageText(page).Contains("fett"), $"Meldung={page.Alert()}");
            page = await browser.Load("login?info=" + Uri.EscapeDataString("Frei gewählter Hinweis 4712"));
            checks.That("P5-K1", "Ein unbekannter Hinweiswert zeigt nichts", page.Alert() is null && page.StatusLines().Count == 0 && !PageText(page).Contains("4712"), $"Statusausgabe={Show(page.StatusLines())}");
        }
    }

    /// <summary>Die Rücksprungadresse mit Querystring bleibt über Fehlversuch und Seitenwechsel erhalten; fremde Ziele führen zum Start.</summary>
    private static async Task ReturnAddress(AccountLab lab, Checks checks)
    {
        var pickupId = await Store.Query(lab.Ui, db => db.Registrations.Where(r => r.Customer == "Jonas Muster").Select(r => r.Id).SingleAsync());
        var target = $"registrations?saved={pickupId}";
        var escaped = Uri.EscapeDataString(target);

        await using (var browser = new Browser(lab))
        {
            var page = await browser.Load(target);
            var kept = new List<string> { page.Value("redirectUrl") };
            await SubmitSignIn(page, Orga, Kiefer);
            kept.Add(page.Value("redirectUrl"));
            var links = page.Tree().All(n => n.Name == "a").Select(a => a.Attr("href")).ToList();
            await page.FollowLink("Konto registrieren");
            var onRegistration = page.PageShown<RegisterApplicationUser>() && page.Tree().All(n => n.Name == "a" && n.HasClass("ctm-login-back")).Single().Attr("href") == $"login?redirectUrl={escaped}";
            await page.FollowLink("Zur Anmeldung");
            kept.Add(page.Value("redirectUrl"));
            await page.FollowLink("Passwort vergessen?");
            var onRequest = page.PageShown<ResetPassword>() && page.Tree().All(n => n.Name == "a" && n.HasClass("ctm-login-back")).Single().Attr("href") == $"login?redirectUrl={escaped}";
            await page.FollowLink("Zur Anmeldung");
            kept.Add(page.Value("redirectUrl"));
            checks.That("P5-K1", "Ein Ziel mit Querystring bleibt nach einem Fehlversuch und nach dem Wechsel zu Registrierung und Passwortanfrage und zurück erhalten",
                browser.History.SequenceEqual([target, $"Login?redirectUrl={escaped}"]) && kept.All(k => k == target) && onRegistration && onRequest && page.PageShown<Login>()
                && links.Contains($"application-user/register?redirectUrl={escaped}") && links.Contains($"forgot-password?redirectUrl={escaped}"),
                $"Seitenaufrufe={Show(browser.History)}, Ziel im Formular={Show(kept)}, Registrierung={onRegistration}, Passwortanfrage={onRequest}");

            await SubmitSignIn(page, Orga, Tanne);
            var navigations = page.Nav.Navigations.Where(n => n.ForceLoad).ToList();
            page = await browser.Follow();
            checks.That("P5-K1", "Nach der Anmeldung wird genau dieses Ziel angesteuert; die Liste liest ihren Querystring und meldet die Abholung",
                navigations.SequenceEqual([(lab.Address(target), true)]) && page.PageShown<Registrations>()
                && page.StatusLines().FirstOrDefault() == "Abholung gespeichert: Jonas Muster, Eichenstraße 12. Sie steht auf Tour Nord.",
                $"Navigationen={Show(navigations.Select(n => n.ToString()))}, Statusausgabe={Show(page.StatusLines())}");
        }

        await using (var browser = new Browser(lab))
        {
            var page = await browser.Load("login?redirectUrl=" + Uri.EscapeDataString("https://fremd.example/start"));
            var offered = page.Value("redirectUrl");
            await SubmitSignIn(page, Orga, Tanne);
            checks.That("P5-K1", "Ein fremdes, absolutes Ziel wird nicht übernommen und nicht angesteuert: Die Anmeldung führt zum Start",
                offered == "" && page.Nav.Navigations.SequenceEqual([(lab.BaseAddress.ToString(), true)]) && await browser.SignedInAs() == Orga
                && page.Tree().All(n => n.Name == "a").All(a => !(a.Attr("href") ?? string.Empty).Contains("fremd")),
                $"Ziel im Formular=„{offered}“, Navigationen={Show(page.Nav.Navigations.Select(n => n.ToString()))}");
        }

        var rejected = new[] { "https://fremd.example/start", "//fremd.example/start", "/\\fremd.example", "\\\\fremd.example", "javascript:alert(1)", "mailto:orga@beispiel.de", "/", "~/", "~//fremd.example", "~/\\fremd.example", "~/https://fremd.example/start", "", "  ", "registrations\r\nX: y" }
            .Where(value => AccountFeedback.LocalTarget(value) is not null).ToList();
        var accepted = new[] { ("registrations", "registrations"), ("/registrations", "registrations"), ("~/registrations?saved=a:b", "registrations?saved=a:b"), ("collection-tours/x1/registrations", "collection-tours/x1/registrations") }
            .Where(pair => AccountFeedback.LocalTarget(pair.Item1) != pair.Item2).Select(pair => pair.Item1).ToList();
        checks.That("P5-K1", "Rücksprungadresse: Nur Ziele innerhalb der App gelten; absolute Adressen, Schemata, Rückstriche und Steuerzeichen ergeben kein Ziel",
            rejected.Count == 0 && accepted.Count == 0, $"fälschlich angenommen={Show(rejected)}, fälschlich abgelehnt={Show(accepted)}");
    }

    private static async Task NativeSignInReturnAddress(AccountLab lab, Checks checks)
    {
        foreach (var (target, heading) in new[] { ("registrations?filter=nord&saved=1", "Abholungen"), ("profile", "Profil"), ("more", "Mehr") })
        {
            await using var browser = new Browser(lab);
            var page = await browser.Load(target);
            var form = page.Tree().All(n => n.Name == "form").Single();
            var action = form.Attr("action")!;

            var fields = new Dictionary<string, string>
            {
                ["userName"] = Orga,
                ["password"] = Kiefer,
                ["redirectUrl"] = page.Value("redirectUrl")
            };
            checks.That("P5-K4", $"Ohne Anmeldung führt {target} zur Anmeldung mit dem Ziel im Formular",
                page.PageShown<Login>() && fields["redirectUrl"] == target && await browser.SignedInAs() is null, Show(browser.History));

            // Nativer POST: Der Browser lädt nach der Antwort ein neues Dokument, ohne Blazor-Interop.
            var rejected = await browser.Request(HttpMethod.Post, action, fields);
            page = await browser.Load(rejected.FinalAddress);
            checks.That("P5-K1", $"Nach nativem Fehlversuch bleibt {target} im Anmeldeformular",
                page.PageShown<Login>() && page.Alert() == "E-Mail oder Passwort stimmt nicht." && page.Value("redirectUrl") == target
                && page.Value("password") == "" && await browser.SignedInAs() is null,
                $"Ziel im Formular=„{page.Value("redirectUrl")}“, Meldung={page.Alert()}");

            fields["password"] = Tanne;
            fields["redirectUrl"] = page.Value("redirectUrl");
            var signedIn = await browser.Request(HttpMethod.Post, action, fields);
            page = await browser.Load(signedIn.FinalAddress);
            checks.That("P5-K1", $"Nach richtigem Passwort öffnet der native Versand genau {target}",
                signedIn.FinalAddress == target && await browser.SignedInAs() == Orga && page.Headings().SequenceEqual([heading]),
                $"Ziel={signedIn.FinalAddress}, Überschriften={Show(page.Headings())}");
        }
    }

    /// <summary>Die Bestätigungslinks der E-Mails führen wie bisher über den AccountController zur Anmeldeseite, jetzt mit deutscher Anzeige.</summary>
    private static async Task ConfirmationLinks(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var mail = lab.Mailbox.Messages.Single(m => IsMail(m, Neu, RegistrationSubject));
        var account = (await lab.Account(Neu))!;
        var link = Link(mail);
        checks.That("P5-K2", "Die Bestätigungsmail der Registrierung ist unverändert: Absender, Text und Link auf Account/ConfirmEmail mit Konto und Code",
            mail.Body == $"<a href=\"{link}\">Please confirm your registration</a>" && link.StartsWith(lab.Address("Account/ConfirmEmail") + $"?userId={account.Id}&code=", StringComparison.Ordinal), mail.Body.Length > 200 ? mail.Body[..200] : mail.Body);

        var page = await browser.Load($"Account/ConfirmEmail?userId={account.Id}&code=falsch");
        checks.That("P5-K1", "Ein ungültiger Bestätigungslink zeigt auf der Anmeldeseite „Der Bestätigungslink ist ungültig oder wurde schon verwendet.“",
            page.PageShown<Login>() && page.Alert() == "Der Bestätigungslink ist ungültig oder wurde schon verwendet." && ServerWordsOn(page).Count == 0 && await lab.Account(Neu) is { EmailConfirmed: false },
            $"Meldung={page.Alert()}, Serverwörter={Show(ServerWordsOn(page))}");
        page = await browser.Load("Account/ConfirmPasswordReset?userId=unbekannt&code=falsch");
        checks.That("P5-K1", "Ein Link zum Zurücksetzen mit unbekanntem Konto zeigt dieselbe deutsche Meldung",
            page.PageShown<Login>() && page.Alert() == AccountFeedback.ConfirmationLinkInvalid && ServerWordsOn(page).Count == 0, $"Meldung={page.Alert()}");

        page = await browser.Load(link);
        checks.That("P5-K1", "Der Bestätigungslink aus der E-Mail bestätigt das Konto; die Anmeldeseite zeigt „Ihr Konto ist bestätigt. Sie können sich jetzt anmelden.“",
            page.PageShown<Login>() && page.StatusLines().SequenceEqual(["Ihr Konto ist bestätigt. Sie können sich jetzt anmelden."]) && page.Alert() is null
            && ServerWordsOn(page).Count == 0 && !PageText(page).Contains("registration") && await lab.Account(Neu) is { EmailConfirmed: true },
            $"Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}");
        await SubmitSignIn(page, Neu, Tanne);
        checks.That("P5-K1", "Nach der Bestätigung gelingt die Anmeldung mit dem bei der Registrierung gewählten Passwort",
            page.Alert() is null && page.Nav.Navigations.Any(n => n.ForceLoad) && await browser.SignedInAs() == Neu, $"Meldung={page.Alert()}");
    }

    /// <summary>Ablehnungen der Registrierung: deutsche Meldung am Feld, kein Text des Servers, E-Mail bleibt, Passwortfelder leer.</summary>
    private static async Task RegistrationRejections(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var before = lab.Mailbox.Messages.Count;

        async Task<UiSession> Register(string email, string kennwort, string wiederholung)
        {
            var page = await browser.Load("application-user/register");
            await page.Type("email", email);
            await page.Type("password", kennwort);
            await page.Type("confirm", wiederholung);
            await page.SubmitForm("Registrieren");
            return page;
        }

        bool Stays(UiSession page, string email) =>
            page.PageShown<RegisterApplicationUser>() && page.Nav.Navigations.Count == 0 && page.Value("email") == email && page.Value("password") == "" && page.Value("confirm") == "" && ServerWordsOn(page).Count == 0;

        var page = await Register(Orga, Tanne, Tanne);
        checks.That("P5-K2", "Registrierung mit vorhandenem Konto: am Feld E-Mail steht „Diese E-Mail hat schon ein Konto.“, kein Text des Servers, E-Mail bleibt, Passwortfelder leer",
            page.ErrorAt("email") == "Diese E-Mail hat schon ein Konto." && page.Field("email").Attr("aria-invalid") == "true" && Stays(page, Orga) && page.Js.LastFocus == "f-email",
            $"Meldung={page.ErrorAt("email")}, Serverwörter={Show(ServerWordsOn(page))}, Felder=„{page.Value("email")}“/„{page.Value("password")}“/„{page.Value("confirm")}“");

        page = await Register("schwach@beispiel.de", ZuEinfach, ZuEinfach);
        checks.That("P5-K2", "Registrierung mit zu einfachem Passwort: am Passwortfeld steht die Passwortregel, kein Text des Servers, kein Konto",
            page.ErrorAt("password") == AccountFeedback.PasswordRule && page.Field("password").Attr("aria-invalid") == "true" && Stays(page, "schwach@beispiel.de") && await lab.Account("schwach@beispiel.de") is null,
            $"Meldung={page.ErrorAt("password")}, Serverwörter={Show(ServerWordsOn(page))}");

        page = await Register("ohne-at", Tanne, Tanne);
        checks.That("P5-K2", "Registrierung ohne gültige E-Mail: am Feld steht „Bitte eine gültige E-Mail angeben.“, kein Konto",
            page.ErrorAt("email") == "Bitte eine gültige E-Mail angeben." && Stays(page, "ohne-at") && await lab.Account("ohne-at") is null, $"Meldung={page.ErrorAt("email")}");

        page = await Register("anders@beispiel.de", Tanne, Fichte);
        checks.That("P5-K2", "Registrierung mit abweichender Wiederholung: an „Passwort wiederholen“ steht „Die Passwörter stimmen nicht überein.“, kein Konto",
            page.ErrorAt("confirm") == "Die Passwörter stimmen nicht überein." && page.LabelOf("f-confirm") == "Passwort wiederholen" && Stays(page, "anders@beispiel.de") && await lab.Account("anders@beispiel.de") is null,
            $"Meldung={page.ErrorAt("confirm")}");

        page = await browser.Load("application-user/register");
        await page.SubmitForm("Registrieren");
        checks.That("P5-K2", "Registrierung ohne Angaben: drei Pflichtmeldungen am Feld, die Fehlerliste nennt sie als Alarm",
            page.ErrorAt("email") == "Bitte E-Mail angeben." && page.ErrorAt("password") == "Bitte Passwort angeben." && page.ErrorAt("confirm") == "Bitte Passwort wiederholen."
            && page.Alert() == "Bitte 3 Angaben prüfen. E-Mail: Bitte E-Mail angeben. Passwort: Bitte Passwort angeben. Passwort wiederholen: Bitte Passwort wiederholen.",
            $"{page.ErrorAt("email")} | {page.ErrorAt("password")} | {page.ErrorAt("confirm")} | {page.Alert()}");

        checks.That("P5-K2", "Keine abgelehnte Registrierung verschickt eine E-Mail", MailSince(lab, before).Count == 0, $"E-Mails={MailSince(lab, before).Count}");
    }

    private static async Task PasswordRequestForUnknownAddress(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var before = lab.Mailbox.Messages.Count;
        var page = await browser.Load("forgot-password");
        await page.Type("email", "niemand@beispiel.de");
        await page.SubmitForm("Neues Passwort anfordern");
        checks.That("P5-K2", "Passwortanfrage mit unbekannter Adresse: dieselbe neutrale Anzeige wie bei einem vorhandenen Konto, und das Postfach bleibt leer",
            page.PageShown<Login>() && page.StatusLines().SequenceEqual([AccountFeedback.ResetRequested]) && page.Alert() is null && ServerWordsOn(page).Count == 0
            && page.Nav.Navigations.SequenceEqual([(lab.Address("login?info=reset-requested"), false)]) && MailSince(lab, before).Count == 0,
            $"Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}, E-Mails={MailSince(lab, before).Count}");
    }

    /// <summary>Der Link der Passwortanfrage setzt wie bisher zurück und löst die Folge-E-Mail mit dem neuen Passwort aus.</summary>
    private static async Task PasswordResetLink(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var before = lab.Mailbox.Messages.Count;
        var page = await browser.Load("forgot-password");
        await page.Type("email", Annahme);
        await page.SubmitForm("Neues Passwort anfordern");
        var request = MailSince(lab, before).SingleOrDefault(m => IsMail(m, Annahme, ResetSubject));
        var link = request is null ? string.Empty : Link(request);
        var account = (await lab.Account(Annahme))!;
        checks.That("P5-K2", "Die E-Mail der Passwortanfrage ist unverändert: Text und Link auf Account/ConfirmPasswordReset mit Konto und Code",
            request is not null && request.Body == $"<a href=\"{link}\">Please confirm your password reset.</a>" && link.StartsWith(lab.Address("Account/ConfirmPasswordReset") + $"?userId={account.Id}&code=", StringComparison.Ordinal),
            request is null ? "keine E-Mail" : request.Body.Length > 200 ? request.Body[..200] : request.Body);
        if (request is null) return;

        before = lab.Mailbox.Messages.Count;
        page = await browser.Load(link);
        var followUp = MailSince(lab, before);
        var sentPassword = followUp.Count == 1 ? Regex.Match(followUp[0].Body, "^<p>Your new password is: (.+)</p><p>Please change it after login.</p>$").Groups[1].Value : string.Empty;
        checks.That("P5-K2", "Nach dem Bestätigungslink zeigt die Anmeldeseite „Ihr Passwort wurde zurückgesetzt. Sie bekommen gleich eine E-Mail mit dem neuen Passwort.“",
            page.PageShown<Login>() && page.StatusLines().SequenceEqual(["Ihr Passwort wurde zurückgesetzt. Sie bekommen gleich eine E-Mail mit dem neuen Passwort."]) && page.Alert() is null && ServerWordsOn(page).Count == 0 && !PageText(page).Contains("successful"),
            $"Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}");
        checks.That("P5-K2", "Die Folge-E-Mail „New password“ geht wie bisher an das Konto und nennt das neue Passwort",
            followUp.Count == 1 && IsMail(followUp[0], Annahme, "New password") && sentPassword.Length >= 8, Show(followUp.Select(m => $"{string.Join(", ", m.To)}: {m.Subject}")));
        var withNew = await TrySignIn(lab, Annahme, sentPassword);
        var withOld = await TrySignIn(lab, Annahme, Tanne);
        checks.That("P5-K2", "Danach gelingt die Anmeldung mit dem Passwort aus der E-Mail und nicht mehr mit dem bisherigen",
            withNew.SignedIn && !withOld.SignedIn && withOld.Error == AccountFeedback.WrongCredentials, $"neu={withNew.SignedIn} ({withNew.Error}), bisher={withOld.SignedIn} ({withOld.Error})");
    }

    /// <summary>Scheitert der Versand, steht die deutsche Meldung als Alarm da; der Text des Servers erscheint nicht.</summary>
    private static async Task MailFailure(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var page = await browser.Load("application-user/register");
        await page.Type("email", "versand@beispiel.de");
        await page.Type("password", Tanne);
        await page.Type("confirm", Tanne);
        await page.SubmitForm("Registrieren");
        checks.That("P5-K2", "Versandfehler bei der Registrierung: Alarm „Das hat nicht geklappt. Bitte versuchen Sie es später noch einmal oder wenden Sie sich an die Orga.“, kein Text des Servers, E-Mail bleibt, Passwortfelder leer",
            page.PageShown<RegisterApplicationUser>() && page.Alert() == "Das hat nicht geklappt. Bitte versuchen Sie es später noch einmal oder wenden Sie sich an die Orga." && ServerWordsOn(page).Count == 0
            && page.Value("email") == "versand@beispiel.de" && page.Value("password") == "" && page.Value("confirm") == "" && page.Nav.Navigations.Count == 0 && page.Js.LastFocus == "err-summary",
            $"Alarm={page.Alert()}, Serverwörter={Show(ServerWordsOn(page))}, Navigationen={page.Nav.Navigations.Count}");

        page = await browser.Load("forgot-password");
        await page.Type("email", Orga);
        await page.SubmitForm("Neues Passwort anfordern");
        checks.That("P5-K2", "Versandfehler bei der Passwortanfrage: derselbe Alarm, kein Text des Servers, die Seite bleibt mit der E-Mail stehen",
            page.PageShown<ResetPassword>() && page.Alert() == AccountFeedback.RequestFailed && ServerWordsOn(page).Count == 0 && page.Value("email") == Orga && page.Nav.Navigations.Count == 0,
            $"Alarm={page.Alert()}, Serverwörter={Show(ServerWordsOn(page))}");
        checks.That("P5-K2", "Versandfehler: Im Test-Postfach ist nichts angekommen", lab.Mailbox.Messages.Count == 0 && lab.MailSettings["Smtp:Port"] != lab.Mailbox.Port.ToString(CultureInfo.InvariantCulture), $"E-Mails={lab.Mailbox.Messages.Count}");
    }

    // ---- Beispiele P5-E7 bis P5-E9 ----

    public static async Task E7_DifferentRepetitionKeepsPassword(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: die Profilseite von orga@beispiel.de.
        var page = await SignIn(browser, "profile", Orga, Tanne);
        checks.That("P5-E7", "Gegeben: die Profilseite von orga@beispiel.de",
            page.PageShown<Profile>() && page.Headings().SequenceEqual(["Profil"]) && page.Tree().ById("profile-email")?.Text().Trim() == Orga, $"Überschriften={Show(page.Headings())}");

        // Wenn: Die Orga gibt ein neues Passwort und eine abweichende Wiederholung ein und klickt „Passwort ändern“.
        await page.Type("newPassword", Fichte);
        await page.Type("confirmPassword", Linde);
        await page.SubmitForm("Passwort ändern");

        var field = page.Field("confirmPassword");
        checks.That("P5-E7", "An „Neues Passwort wiederholen“ steht „Die Passwörter stimmen nicht überein.“",
            page.ErrorAt("confirmPassword") == "Die Passwörter stimmen nicht überein." && page.LabelOf("f-confirmPassword") == "Neues Passwort wiederholen" && field.Attr("aria-invalid") == "true"
            && (field.Attr("aria-describedby") ?? string.Empty).Split(' ').Contains("f-confirmPassword-err"), $"Meldung: {page.ErrorAt("confirmPassword") ?? "keine"}");
        var withOld = await TrySignIn(lab, Orga, Tanne);
        var withNew = await TrySignIn(lab, Orga, Fichte);
        checks.That("P5-E7", "Das Passwort ist unverändert: Die Anmeldung gelingt mit dem bisherigen und nicht mit dem eingegebenen neuen",
            withOld.SignedIn && !withNew.SignedIn && page.StatusLines().Count == 0, $"bisher={withOld.SignedIn}, neu={withNew.SignedIn}, Statusausgabe={Show(page.StatusLines())}");
        checks.That("P5-E7", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E8_PasswordChange(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: die Profilseite von orga@beispiel.de.
        var page = await SignIn(browser, "profile", Orga, Tanne);
        checks.That("P5-E8", "Gegeben: die Profilseite von orga@beispiel.de", page.PageShown<Profile>() && page.Tree().ById("profile-email")?.Text().Trim() == Orga, Show(page.Headings()));

        // Wenn: Die Orga gibt das richtige bisherige Passwort und zweimal dasselbe neue ein und klickt „Passwort ändern“.
        await page.Type("oldPassword", Tanne);
        await page.Type("newPassword", Fichte);
        await page.Type("confirmPassword", Fichte);
        await page.SubmitForm("Passwort ändern");

        var status = page.Tree().ById("status");
        checks.That("P5-E8", "Die Statusausgabe zeigt „Passwort geändert.“",
            page.StatusLines().SequenceEqual(["Passwort geändert."]) && status?.Attr("role") == "status" && page.Alert() is null && page.VisibleErrors().Count == 0,
            $"Statusausgabe={Show(page.StatusLines())}, Meldung={page.Alert()}, Feldmeldungen={Show(page.VisibleErrors())}");
        // Frische Sitzungen ohne Cookies: nur das neue Passwort meldet an.
        var withNew = await TrySignIn(lab, Orga, Fichte);
        var withOld = await TrySignIn(lab, Orga, Tanne);
        checks.That("P5-E8", "Die Anmeldung gelingt danach nur mit dem neuen Passwort",
            withNew.SignedIn && !withOld.SignedIn && withOld.Error == "E-Mail oder Passwort stimmt nicht.", $"neu={withNew.SignedIn} ({withNew.Error}), bisher={withOld.SignedIn} ({withOld.Error})");
        checks.That("P5-K3", "P5-E8: Nach der Änderung sind die drei Passwortfelder leer, und die Seite bleibt das Profil",
            page.PageShown<Profile>() && page.Value("oldPassword") == "" && page.Value("newPassword") == "" && page.Value("confirmPassword") == "" && page.Nav.Navigations.Count == 0, $"Navigationen={page.Nav.Navigations.Count}");
        checks.That("P5-E8", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    public static async Task E9_SignOutProtectsPages(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        // Gegeben: orga@beispiel.de ist angemeldet.
        var page = await SignIn(browser, "registrations", Orga, Fichte);
        checks.That("P5-E9", "Gegeben: orga@beispiel.de ist angemeldet und sieht die Abholungen", page.PageShown<Registrations>() && await browser.SignedInAs() == Orga, Show(page.Headings()));

        // Wenn: Die Orga wählt im Konto-Menü „Abmelden“ ...
        await page.Click(page.Tree().ById("account-toggle")!);
        var signOut = page.Tree().ById("account-menu")!.All(n => n.Name == "button").Single();
        var menuOpen = !page.Tree().ById("account-menu")!.Attributes.ContainsKey("hidden");
        await page.Click(signOut);
        checks.That("P5-E9", "Im Konto-Menü steht „Abmelden“ und löst den vorhandenen Abmeldevorgang aus",
            menuOpen && signOut.Text().Trim() == "Abmelden" && page.Nav.Navigations.SequenceEqual([(lab.Address("Account/Logout"), true)]), Show(page.Nav.Navigations.Select(n => n.ToString())));
        page = await browser.Follow();
        var afterSignOut = (Login: page.PageShown<Login>(), Nobody: await browser.SignedInAs() is null);

        // ... und ruft danach die Seite der Abholungen auf.
        var calls = browser.History.Count;
        page = await browser.Load("registrations");
        checks.That("P5-E9", "Es erscheint die Anmeldeseite statt der Abholungen",
            afterSignOut.Login && afterSignOut.Nobody && page.PageShown<Login>() && !page.PageShown<Registrations>() && page.Headings().SequenceEqual(["Anmelden"])
            && browser.History.Skip(calls).SequenceEqual(["registrations", "Login?redirectUrl=registrations"]) && !StockNames.Any(PageText(page).Contains),
            $"nach dem Abmelden: Anmeldeseite={afterSignOut.Login}, niemand angemeldet={afterSignOut.Nobody}; Überschriften={Show(page.Headings())}, Seitenaufrufe={Show(browser.History.Skip(calls))}");
        checks.That("P5-E9", "Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    // ---- P5-K3: Profil und Abmelden ----

    private static async Task ProfileRejections(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var page = await SignIn(browser, "profile", Orga, Fichte);
        checks.That("P5-K3", "Das Profil zeigt über dem Formular E-Mail und Rollen des angemeldeten Kontos",
            page.Tree().ById("profile-email")?.Text().Trim() == Orga && page.Tree().ById("profile-roles")?.Text().Trim() == "Orga"
            && page.PageNode<Profile>().All(n => n.Name == "legend").Single().Text().Trim() == "Passwort ändern", $"{page.Tree().ById("profile-email")?.Text()} | {page.Tree().ById("profile-roles")?.Text()}");

        bool Cleared() => page.Value("oldPassword") == "" && page.Value("newPassword") == "" && page.Value("confirmPassword") == "";

        await page.SubmitForm("Passwort ändern");
        checks.That("P5-K3", "Profil ohne Angaben: drei Pflichtmeldungen am Feld, die Fehlerliste meldet sich als Alarm, der Fokus geht ins erste Feld",
            page.ErrorAt("oldPassword") == "Bitte bisheriges Passwort angeben." && page.ErrorAt("newPassword") == "Bitte neues Passwort angeben." && page.ErrorAt("confirmPassword") == "Bitte neues Passwort wiederholen."
            && page.Alert()?.StartsWith("Bitte 3 Angaben prüfen.", StringComparison.Ordinal) == true && page.Js.LastFocus == "f-oldPassword" && page.StatusLines().Count == 0,
            $"{page.ErrorAt("oldPassword")} | {page.ErrorAt("newPassword")} | {page.ErrorAt("confirmPassword")} | Fokus={page.Js.LastFocus}");

        await page.Type("oldPassword", Kiefer);
        await page.Type("newPassword", Linde);
        await page.Type("confirmPassword", Linde);
        await page.SubmitForm("Passwort ändern");
        checks.That("P5-K3", "Falsches bisheriges Passwort: am Feld „Bisheriges Passwort“ steht „Das bisherige Passwort stimmt nicht.“, kein Text des Servers, Passwortfelder leer",
            page.ErrorAt("oldPassword") == "Das bisherige Passwort stimmt nicht." && page.LabelOf("f-oldPassword") == "Bisheriges Passwort" && page.Field("oldPassword").Attr("aria-invalid") == "true"
            && ServerWordsOn(page).Count == 0 && Cleared() && page.StatusLines().Count == 0, $"Meldung={page.ErrorAt("oldPassword")}, Serverwörter={Show(ServerWordsOn(page))}");

        await page.Type("oldPassword", Fichte);
        await page.Type("newPassword", ZuEinfach);
        await page.Type("confirmPassword", ZuEinfach);
        await page.SubmitForm("Passwort ändern");
        checks.That("P5-K3", "Zu einfaches neues Passwort: am Feld „Neues Passwort“ steht die Passwortregel, kein Text des Servers, Passwortfelder leer",
            page.ErrorAt("newPassword") == AccountFeedback.PasswordRule && page.LabelOf("f-newPassword") == "Neues Passwort" && ServerWordsOn(page).Count == 0 && Cleared() && page.StatusLines().Count == 0,
            $"Meldung={page.ErrorAt("newPassword")}, Serverwörter={Show(ServerWordsOn(page))}");

        var unchanged = await TrySignIn(lab, Orga, Fichte);
        var rejected = new[] { await TrySignIn(lab, Orga, Linde), await TrySignIn(lab, Orga, ZuEinfach) };
        checks.That("P5-K3", "Nach den abgelehnten Änderungen gilt weiter das bisherige Passwort", unchanged.SignedIn && rejected.All(r => !r.SignedIn), $"bisher={unchanged.SignedIn}, abgelehnte={Show(rejected.Select(r => r.SignedIn.ToString()))}");
        checks.That("P5-K3", "Profil: Keine Renderfehler", page.Errors.Count == 0, page.ErrorText);
    }

    private static async Task SignOutFromMoreAndProfile(AccountLab lab, Checks checks)
    {
        await using var browser = new Browser(lab);
        var page = await SignIn(browser, "more", Orga, Fichte);
        var more = page.PageNode<More>();
        await page.Click(more.All(n => n.Name == "button" && n.Text().Trim() == "Abmelden").Single());
        var navigations = page.Nav.Navigations.ToList();
        page = await browser.Follow();
        checks.That("P5-K3", "„Abmelden“ unter „Mehr“ nutzt denselben Abmeldevorgang: Danach ist niemand angemeldet, und es erscheint die Anmeldeseite",
            navigations.SequenceEqual([(lab.Address("Account/Logout"), true)]) && page.PageShown<Login>() && await browser.SignedInAs() is null, Show(navigations.Select(n => n.ToString())));

        page = await SignIn(browser, "profile", Orga, Fichte);
        var button = page.PageNode<Profile>().All(n => n.Name == "button" && n.Text().Trim() == "Abmelden").Single();
        await page.Click(button);
        navigations = page.Nav.Navigations.ToList();
        page = await browser.Follow();
        var afterProfile = page.PageShown<Login>() && await browser.SignedInAs() is null;
        page = await browser.Load("profile");
        checks.That("P5-K3", "„Abmelden“ im Profil nutzt denselben Abmeldevorgang; das Profil verlangt danach wieder die Anmeldung",
            button.Attr("type") == "button" && navigations.SequenceEqual([(lab.Address("Account/Logout"), true)]) && afterProfile && page.PageShown<Login>() && !page.PageShown<Profile>(),
            Show(navigations.Select(n => n.ToString())));
    }

    // ---- P5-K4: Berechtigungen und Passwortfelder ----

    private static async Task ProtectedPages(AccountLab lab, Checks checks)
    {
        var pages = typeof(MainLayout).Assembly.GetTypes()
            .Select(t => (Type: t, Routes: t.GetCustomAttributes<RouteAttribute>().Select(r => r.Template).ToList()))
            .Where(p => p.Routes.Count > 0).ToList();
        var open = pages.Where(p => !p.Type.GetCustomAttributes<AuthorizeAttribute>().Any()).SelectMany(p => p.Routes).Order(StringComparer.Ordinal).ToList();
        checks.That("P5-K4", "Ohne Anmeldung erreichbar sind nur der QR-Einstieg, Anmeldung, Registrierung, „Passwort vergessen“ und /unauthorized; die Registrierung behält ihre Adresse",
            open.SequenceEqual(OpenAddresses) && typeof(RegisterApplicationUser).GetCustomAttributes<RouteAttribute>().Single().Template == "/application-user/register"
            && typeof(ResetPassword).GetCustomAttributes<RouteAttribute>().Single().Template == "/forgot-password" && typeof(Profile).GetCustomAttributes<AuthorizeAttribute>().Any(), Show(open));
        checks.That("P5-K4", "Anmeldung, Registrierung und „Passwort vergessen“ nutzen das Layout der Anmeldung, nicht den Arbeitsrahmen",
            new[] { typeof(Login), typeof(RegisterApplicationUser), typeof(ResetPassword) }.All(t => t.GetCustomAttribute<LayoutAttribute>()?.LayoutType == typeof(LoginLayout)), "LayoutAttribute weicht ab");

        // Jede geschützte Seite der App, ohne Anmeldung über den Router aufgerufen, führt zur Anmeldeseite.
        var protectedRoutes = pages.Where(p => p.Type.GetCustomAttributes<AuthorizeAttribute>().Any()).SelectMany(p => p.Routes).Order(StringComparer.Ordinal).ToList();
        var reachable = new List<string>();
        await using (var anonymous = new Browser(lab))
        {
            foreach (var route in protectedRoutes)
            {
                var address = Regex.Replace(route.TrimStart('/'), @"\{[^}]+\}", "x1");
                var page = await anonymous.Load(address);
                var last = anonymous.History[^1];
                if (!page.PageShown<Login>() || !last.StartsWith("Login", StringComparison.Ordinal) || page.Tree().ById("account-menu") is not null || page.Errors.Count > 0)
                    reachable.Add($"{route} -> {last} {Show(page.Headings())}");
            }
            checks.That("P5-K4", $"Alle {protectedRoutes.Count} geschützten Adressen der App führen ohne Anmeldung zur Anmeldeseite", reachable.Count == 0 && protectedRoutes.Count >= 24, Show(reachable));

            var users = await anonymous.Request(HttpMethod.Get, "odata/Identity/ApplicationUsers");
            var change = await anonymous.Request(HttpMethod.Post, "Account/ChangePassword", new() { ["oldPassword"] = Fichte, ["newPassword"] = Linde });
            var stillValid = await TrySignIn(lab, Orga, Fichte);
            checks.That("P5-K4", "Die Schnittstellen bleiben geschützt: Kontenliste und Passwortänderung leiten ohne Anmeldung zur Anmeldeseite und tun nichts",
                users.FinalAddress.StartsWith("Login?redirectUrl=", StringComparison.Ordinal) && !users.Body.Contains("beispiel.de") && change.FinalAddress.StartsWith("Login?redirectUrl=", StringComparison.Ordinal) && stillValid.SignedIn,
                $"Konten -> {users.FinalAddress}, Passwortänderung -> {change.FinalAddress}, Passwort unverändert={stillValid.SignedIn}");
        }

        await using var browser = new Browser(lab);
        var shown = new List<string>();
        var start = await SignIn(browser, "registrations", Orga, Fichte);
        if (start.PageShown<Registrations>()) shown.Add("registrations");
        if ((await browser.Load("registration/add")).PageShown<AddRegistration>()) shown.Add("registration/add");
        if ((await browser.Load("more")).PageShown<More>()) shown.Add("more");
        if ((await browser.Load("profile")).PageShown<Profile>()) shown.Add("profile");
        var list = await browser.Request(HttpMethod.Get, "odata/Identity/ApplicationUsers");
        checks.That("P5-K4", "Angemeldet öffnen sich die geschützten Seiten wie bisher, und die Kontenliste der Schnittstelle antwortet",
            shown.SequenceEqual(["registrations", "registration/add", "more", "profile"]) && browser.History.Count(a => a.StartsWith("Login", StringComparison.Ordinal)) == 1 && list.Status == 200 && list.Body.Contains(Orga),
            $"gezeigt={Show(shown)}, Seitenaufrufe={Show(browser.History)}, Kontenliste={list.Status}");

        var actions = typeof(AccountController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Select(m => (m.Name, Protected: m.GetCustomAttributes<AuthorizeAttribute>().Any(), Post: m.GetCustomAttributes<Microsoft.AspNetCore.Mvc.HttpPostAttribute>().Any())).ToList();
        checks.That("P5-K4", "Nur die Passwortänderung und die Microsoft-Einladung verlangen angemeldete POST-Anfragen",
            actions.Where(a => a.Protected).Select(a => a.Name).Order(StringComparer.Ordinal).SequenceEqual(["ChangePassword", "Invite"])
            && actions.Where(a => a.Protected).All(a => a.Post)
            && actions.Select(a => a.Name).Distinct().Order(StringComparer.Ordinal).SequenceEqual(["ChangePassword", "ConfirmEmail", "ConfirmPasswordReset", "CurrentUser", "Invite", "Login", "Logout", "Microsoft", "Register", "ResetPassword"])
            && typeof(AccountController).GetCustomAttribute<Microsoft.AspNetCore.Mvc.RouteAttribute>()?.Template == "Account/[action]",
            Show(actions.Select(a => $"{a.Name}{(a.Protected ? " [Authorize]" : string.Empty)}")));
    }

    // ---- P5-K4 und P5-K5: Formulare, Passwortfelder und Bedienung ----

    private static async Task FormsAndOperation(AccountLab lab, Checks checks)
    {
        var problems = new List<string>();
        var passwordFields = new List<string>();
        var used = new HashSet<string>();
        var titles = new List<string>();

        void Inspect(UiSession page, string name, Node scope, string[] expectedPasswords)
        {
            var form = scope.All(n => n.Name == "form").Single();
            if (form.Attr("method") != "post") problems.Add($"{name}: Formular ohne method post");
            if (!form.Attributes.ContainsKey("novalidate")) problems.Add($"{name}: Formular ohne novalidate");
            if (!form.Events.ContainsKey("onsubmit") || form.All(n => n.Name == "button" && n.Attr("type") == "submit").Count() != 1) problems.Add($"{name}: Absenden nicht über genau eine Submit-Schaltfläche");
            if (scope.All(n => n.Name == "h1").Count() != 1) problems.Add($"{name}: nicht genau eine Überschrift erster Ebene");
            titles.Add(scope.All(n => n.Name == "h1").Select(n => n.Text().Trim()).FirstOrDefault() ?? string.Empty);

            var visible = new Node("#scope");
            visible.Children.AddRange(scope.All(n => n.Name is "input" or "select" or "textarea" or "label").Where(n => n.Attr("type") != "hidden"));
            problems.AddRange(Markup.FieldsWithoutLabel(visible).Select(f => $"{name}: Feld {f} ohne Beschriftung"));
            problems.AddRange(Markup.PositiveTabIndexes(scope).Select(t => $"{name}: {t}"));
            // Alles Bedienbare ist ein natives Element: Schaltfläche, Link oder Formularfeld. Damit geht es per Tastatur.
            problems.AddRange(scope.All(n => n.Events.ContainsKey("onclick") && n.Name != "button").Select(n => $"{name}: Klick auf <{n.Name}>"));
            problems.AddRange(scope.All(n => n.Events.Keys.Any(e => e is "ondblclick")).Select(n => $"{name}: Doppelklick auf <{n.Name}>"));
            foreach (var input in scope.All(n => n.Name == "input" && n.Attr("type") != "hidden"))
            {
                var described = (input.Attr("aria-describedby") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (!described.Contains($"{input.Attr("id")}-err") || scope.ById($"{input.Attr("id")}-err") is null || described.Any(id => scope.ById(id) is null))
                    problems.Add($"{name}: Feld {input.Attr("name")} ist nicht mit seiner Meldung verknüpft");
                if (input.Attr("aria-required") != "true") problems.Add($"{name}: Feld {input.Attr("name")} ohne aria-required");
            }
            foreach (var control in scope.All(n => n.Name == "button"))
            {
                var classes = (control.Attr("class") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray();
                if (classes.Contains("ctm-btn") || classes.Contains("ctm-link-btn")) used.Add(string.Join(" ", classes));
                else problems.Add($"{name}: Schaltfläche „{control.Text().Trim()}“ ohne Klasse mit Mindesthöhe");
            }

            var passwords = scope.All(n => n.Name == "input" && n.Attr("type") == "password").ToList();
            passwordFields.AddRange(passwords.Select(p => $"{name}.{p.Attr("name")}={p.Attr("autocomplete")}"));
            if (!passwords.Select(p => $"{p.Attr("name")}={p.Attr("autocomplete")}").SequenceEqual(expectedPasswords)) problems.Add($"{name}: Passwortfelder {Show(passwords.Select(p => $"{p.Attr("name")}={p.Attr("autocomplete")}"))}");
            foreach (var password in passwords)
            {
                // Nichts sperrt Einfügen, Ziehen oder den Passwortmanager: keine Handler und Attribute für diese Ereignisse, kein readonly, kein autocomplete off.
                var blocked = password.Events.Keys.Concat(password.Attributes.Keys).Where(k => k is "onpaste" or "oncopy" or "oncut" or "ondrop" or "ondragover" or "oncontextmenu" or "onkeydown" or "onkeypress" or "onkeyup" or "onbeforeinput" or "readonly" or "disabled" or "maxlength" or "inputmode").ToList();
                if (blocked.Count > 0) problems.Add($"{name}: Passwortfeld {password.Attr("name")} mit {Show(blocked)}");
                if (page.LabelOf(password.Attr("id")!) is not { Length: > 0 }) problems.Add($"{name}: Passwortfeld {password.Attr("name")} ohne Beschriftung");
            }
        }

        await using var browser = new Browser(lab);
        var layoutProblems = new List<string>();
        Node? loginForm = null;
        foreach (var (address, name, expected) in new (string, string, string[])[]
                 {
                     ("login", "Anmeldung", ["password=current-password"]),
                     ("application-user/register", "Registrierung", ["password=new-password", "confirm=new-password"]),
                     ("forgot-password", "Passwort vergessen", [])
                 })
        {
            var page = await browser.Load(address);
            var layout = page.Tree().All(n => n.Component is LoginLayout).Single();
            Inspect(page, name, layout, expected);
            if (address == "login") loginForm = layout.All(n => n.Name == "form").Single();

            var root = layout.Children.First(c => c.Name == "div");
            var main = layout.All(n => n.Name == "main").Single();
            var elements = main.Children.Where(c => c.Name != "#text").ToList();
            var status = page.Tree().ById("status");
            var statusIndex = elements.FindIndex(e => e.Attr("id") == "status");
            var contentIndex = elements.FindIndex(e => e.All(n => n.Name == "h1").Any());
            if (!root.HasClass("ctm-app") || !root.HasClass("ctm-login")) layoutProblems.Add($"{name}: Klasse des Rahmens fehlt");
            if (!main.HasClass("ctm-login-card")) layoutProblems.Add($"{name}: Karte fehlt");
            if (status?.Attr("role") != "status" || status.Attr("aria-live") != "polite" || statusIndex < 0 || contentIndex <= statusIndex) layoutProblems.Add($"{name}: Statusausgabe steht nicht vor dem Inhalt");
            if (page.Tree().All(n => n.Component is MainLayout).Any() || page.Tree().All(n => n.Name == "nav").Any()) layoutProblems.Add($"{name}: Arbeitsrahmen oder Menü gerendert");
            if (PageText(page).Contains("Willkommen") || page.Tree().All(n => n.Name == "img").Any() || page.Tree().All(n => (n.Attr("style") ?? string.Empty).Contains("url(")).Any()) layoutProblems.Add($"{name}: altes Bild, Logo oder „Willkommen!“");
            if (address != "login" && (page.Field("email").Attr("autocomplete") != "email" || page.Tree().All(n => n.Name == "a" && n.HasClass("ctm-login-back") && n.Text().Trim() == "Zur Anmeldung").Count() != 1))
                layoutProblems.Add($"{name}: autocomplete email oder „Zur Anmeldung“ fehlt");
            if (page.Errors.Count > 0) layoutProblems.Add($"{name}: {page.ErrorText}");
        }

        var profile = await SignIn(browser, "profile", Orga, Fichte);
        Inspect(profile, "Profil", profile.PageNode<Profile>(), ["oldPassword=current-password", "newPassword=new-password", "confirmPassword=new-password"]);
        var frame = profile.Tree().All(n => n.Component is MainLayout).Any() && profile.Tree().ById("status")?.Attr("role") == "status";

        checks.That("P5-K4", "Passwortfelder: beschriftet, mit current-password beziehungsweise new-password, ohne Sperre für Einfügen und Passwortmanager",
            passwordFields.Count == 6 && !problems.Any(p => p.Contains("Passwortfeld")), Show(problems.Where(p => p.Contains("Passwortfeld")).Concat(passwordFields)));
        checks.That("P5-K4", "Jedes Formular mit Passwortfeld trägt method post; die Anmeldung behält die Zieladresse Account/Login mit den Feldnamen userName, password und redirectUrl",
            !problems.Any(p => p.Contains("method post")) && loginForm?.Attr("action") == "Account/Login"
            && loginForm.All(n => n.Name == "input").Select(n => n.Attr("name")).Order(StringComparer.Ordinal).SequenceEqual(["password", "redirectUrl", "userName"]), $"action={loginForm?.Attr("action")} {Show(problems.Where(p => p.Contains("method post")))}");
        checks.That("P5-K5", "Bedienung: je Seite eine Überschrift erster Ebene, verknüpfte Beschriftungen und Feldmeldungen, Absenden über Enter und Schaltfläche, nur native Bedienelemente, kein Doppelklick, kein positives tabindex",
            problems.Count == 0 && titles.SequenceEqual(["Anmelden", "Konto registrieren", "Passwort vergessen", "Profil"]), Show(problems.Concat(titles)));
        checks.That("P5-K5", "Anmeldung, Registrierung und „Passwort vergessen“ stehen als Karte mit der Klasse des Rahmens da; die Statusausgabe mit Statusrolle steht vor dem Inhalt; Bild, Logo und „Willkommen!“ sind entfallen",
            layoutProblems.Count == 0, Show(layoutProblems));
        checks.That("P5-K5", "Das Profil steht im Arbeitsrahmen mit dessen Statusausgabe", frame, "MainLayout oder Statusausgabe fehlt");
        var small = Rules.ButtonClassesBelow44(used);
        checks.That("P5-K5", $"Alle {used.Count} Schaltflächen-Klassen der vier Seiten sind mindestens 44 Pixel hoch", small.Count == 0 && used.Contains("block ctm-btn primary") && used.Contains("ctm-btn primary"), Show(small.Concat(used)));
    }

    // ---- Prüfungen an Quelltext und Regeln ----

    private static void Sources(Checks checks)
    {
        var app = Path.Combine(Rules.RepositoryRoot, "src", "ChristmasTreeManager");
        var script = File.ReadAllText(Path.Combine(app, "wwwroot", "js", "account-form.js"));
        var code = Regex.Replace(script, @"(?m)^\s*//.*$", string.Empty);
        checks.That("P5-K4", "Die Browserfunktion der Anmeldung sendet per POST an Account/Login der eigenen App und nutzt weder Browserspeicher noch Protokollausgaben",
            code.Contains("new URL('Account/Login', document.baseURI)") && code.Contains("method: 'POST'") && code.Contains("mode: 'same-origin'") && code.Contains("credentials: 'same-origin'")
            && !Regex.IsMatch(code, @"localStorage|sessionStorage|indexedDB|document\.cookie|console\.|https?:|//|\bif\b|\?|switch|location"), "account-form.js weicht ab");
        checks.That("P5-K1", "Die Browserfunktion liefert nur Status und Endadresse zurück; App.razor bindet sie mit Build-Version ein",
            Regex.IsMatch(code, @"return \{ status: response\.status, url: response\.url \};") && Regex.Matches(code, @"\breturn\b").Count == 1
            && File.ReadAllText(Path.Combine(app, "Components", "App.razor")).Contains("<script src=\"js/account-form.js?v=@Version\"></script>"), "account-form.js oder App.razor weicht ab");

        var pages = Path.Combine(app, "Components", "Pages");
        var titles = new[] { ("Login.razor", "Anmelden"), ("RegisterApplicationUser.razor", "Konto registrieren"), ("ResetPassword.razor", "Passwort vergessen"), ("Profile.razor", "Profil") }
            .Where(p => !File.ReadAllText(Path.Combine(pages, p.Item1)).Contains($"<PageTitle>{p.Item2} – Christbaum Manager</PageTitle>")).Select(p => p.Item1).ToList();
        checks.That("P5-K1", "Die Seitentitel folgen dem Muster von „Mehr“, zum Beispiel „Anmelden – Christbaum Manager“", titles.Count == 0, Show(titles));

        string? Signed(int status, string url) => AccountFeedback.SignInError(new SignInResponse(status, url), "https://ctm.example/");
        checks.That("P5-K1", "Auswertung der Anmeldeantwort: angemeldet ist nur, wen der Server von der Anmeldeaktion weg auf eine andere Seite als die Anmeldung geleitet hat",
            Signed(200, "https://ctm.example/registrations?saved=1") is null && Signed(200, "https://ctm.example/") is null && Signed(404, "https://ctm.example/gibt-es-nicht") is null
            && Signed(200, "https://ctm.example/Login?error=Invalid%20user%20or%20password&redirectUrl=registrations") == AccountFeedback.WrongCredentials
            && Signed(200, "https://ctm.example/Login?error=User%20email%20not%20confirmed") == AccountFeedback.NotConfirmed
            && Signed(200, "https://ctm.example/Login?error=Etwas%20anderes") == AccountFeedback.SignInFailed && Signed(200, "https://ctm.example/login") == AccountFeedback.SignInFailed
            && Signed(500, "https://ctm.example/Account/Login") == AccountFeedback.SignInFailed && Signed(200, "https://fremd.example/registrations") == AccountFeedback.SignInFailed
            && Signed(0, "") == AccountFeedback.SignInFailed && AccountFeedback.SignInError(null, "https://ctm.example/") == AccountFeedback.SignInFailed
            && AccountFeedback.SignInError(new SignInResponse(200, "https://ctm.example/ctm/Login?error=Invalid%20user%20or%20password"), "https://ctm.example/ctm/") == AccountFeedback.WrongCredentials
            && AccountFeedback.SignInError(new SignInResponse(200, "https://ctm.example/ctm/registrations"), "https://ctm.example/ctm/") is null, "SignInError weicht ab");
        checks.That("P5-K2", "Einordnung der Antworttexte des Servers: vorhandenes Konto, ungültige E-Mail, Passwortregel, falsches bisheriges Passwort, unbekanntes Konto, alles Übrige",
            AccountFeedback.Classify("Username 'orga@beispiel.de' is already taken.") == AccountProblem.DuplicateAccount
            && AccountFeedback.Classify("Username 'a b' is invalid, can only contain letters or digits.") == AccountProblem.InvalidEmail
            && AccountFeedback.Classify("Passwords must be at least 6 characters., Passwords must have at least one digit ('0'-'9').") == AccountProblem.WeakPassword
            && AccountFeedback.Classify("Incorrect password.") == AccountProblem.WrongCurrentPassword && AccountFeedback.Classify("Invalid user name.") == AccountProblem.UnknownAccount
            && AccountFeedback.Classify("Failure sending mail.") == AccountProblem.Other && AccountFeedback.Classify(null) == AccountProblem.Other && AccountFeedback.Classify("") == AccountProblem.Other, "Classify weicht ab");
    }
}

/// <summary>
/// Issue #41 (Teil von P3): Straße über ihre ID öffnen und Zetteltour mit Zettelzahl speichern. Die Seite
/// EditStreet steht unter /street/edit/{Id}; die Straßenliste führt über „Bearbeiten“ dorthin. Jede Prüfung läuft
/// auf einer frischen SQLite-Datenbank mit dem Testbestand des Entwurfs, der auch Zettel West und Zettel Ost anlegt.
/// Kennungen I41-AC1 bis I41-AC4.
/// </summary>
static class StreetPageExamples
{
    public const string Package = "#41";
    public static readonly string[] Ids = ["I41-AC1", "I41-AC2", "I41-AC3", "I41-AC4"];

    private const string ListAddress = "http://localhost/streets";
    private const string Linden = "Lindenstraße";
    private static readonly string LindenAddress = $"street/edit/{Stock.Lindenstrasse}";

    public static async Task Run(Checks checks, TestMailbox mailbox)
    {
        var mailsBefore = mailbox.Messages.Count;
        foreach (var (test, name) in new (Func<IServiceProvider, Checks, Task> Test, string Name)[]
        {
            (ListLinkAndDirectCall, "Liste und direkter Aufruf, AC1"), (SaveTourAndCount, "Zetteltour und Zettelzahl speichern, AC2"),
            (CancelKeepsStock, "Abbrechen, AC2"), (LinkOfTourDetail, "Bearbeiten im Zetteltourdetail, AC2"),
            (FieldRules, "Feldregeln, AC3"), (UnknownId, "unbekannte ID, AC3"), (FailedSaves, "gescheitertes Speichern, AC3")
        })
        {
            await Store.Run(checks, $"Straße bearbeiten (#41): {name}", async (services, databaseWasNew) =>
            {
                var empty = await Store.Query(services, async db => await db.Streets.CountAsync() + await db.DistributionTours.CountAsync());
                await Stock.SeedApprovedStock(services);
                var tours = await Store.Query(services, db => db.DistributionTours.AsNoTracking().OrderBy(tour => tour.Id).Select(tour => tour.Name).ToListAsync());
                checks.That("I41-AC4", $"{name}: Frische SQLite-Datenbank; der Test legt Straßen und die Zetteltouren „Zettel Ost“ und „Zettel West“ selbst an",
                    databaseWasNew && empty == 0 && tours.SequenceEqual([Stock.OstName, Stock.WestName]), $"neu={databaseWasNew}, vorher={empty}, Touren={Shown(tours)}");
                await test(services, checks);
            });
        }

        await AccountLab.Run(checks, "Straße bearbeiten (#41): Aufruf über den Router der App, als Gast und angemeldet", lab => ThroughRouter(lab, checks));
        Sources(checks);
        checks.That("I41-AC4", "G5: Kein Ablauf der Straßenseite hat eine E-Mail ausgelöst; das Test-Postfach ist unverändert",
            mailbox.Messages.Count == mailsBefore, $"vorher={mailsBefore}, nachher={mailbox.Messages.Count}");
    }

    // ---- Hilfen ----

    private static Task<UiSession> List(IServiceProvider services) => UiSession.Start<Streets>(services, "streets", signedIn: true);

    private static Task<UiSession> Edit(IServiceProvider services, string id) =>
        UiSession.Start<EditStreet>(services, $"street/edit/{Uri.EscapeDataString(id)}", signedIn: true);

    private static string? Heading(UiSession session) => session.Tree().ById("page-title")?.Text().Trim();

    private static string Shown(IEnumerable<string?> values) => $"[{string.Join(", ", values)}]";

    private static List<Node> EditLinks(UiSession session) =>
        session.PageNode<Streets>().All(node => node.Name == "a" && node.Text().Trim() == "Bearbeiten").ToList();

    private static Node EditLink(UiSession session, string id) =>
        EditLinks(session).Single(link => link.Attr("href") == $"street/edit/{Uri.EscapeDataString(id)}");

    private static Task<Dictionary<string, StreetEntity>> Stored(IServiceProvider services) =>
        Store.Query(services, db => db.Streets.AsNoTracking().ToDictionaryAsync(street => street.Id));

    /// <summary>Alle gespeicherten Angaben einer Straße, auch Audit-Felder.</summary>
    private static string Full(StreetEntity street) =>
        $"{Core(street)} | Zettel {street.DistributionTourId ?? "-"}:{street.DistributionTourFormCount} | {street.CreatedBy} {street.CreatedAt:O} | {street.UpdatedBy} {street.UpdatedAt:O}";

    /// <summary>Die Fachfelder außer Zetteltour und Zettelzahl.</summary>
    private static string Core(StreetEntity street) =>
        $"{street.Id}: {street.Name}, {street.ZipCode} {street.City}-{street.District}, {street.LowestHouseNumber}-{street.HighestHouseNumber}, Sammlung {street.CollectionTourId ?? "-"}:{street.CollectionTourOrderNumber}";

    /// <summary>Alle Straßen außer den genannten sind Zeichen für Zeichen unverändert.</summary>
    private static bool OthersUnchanged(Dictionary<string, StreetEntity> before, Dictionary<string, StreetEntity> after, params string[] except) =>
        before.Keys.Order(StringComparer.Ordinal).SequenceEqual(after.Keys.Order(StringComparer.Ordinal))
        && before.Where(pair => !except.Contains(pair.Key)).All(pair => Full(pair.Value) == Full(after[pair.Key]));

    /// <summary>Die Angaben, die das Formular gerade zeigt, in der Reihenfolge der Seite.</summary>
    private static string FormShows(UiSession session) =>
        $"{session.Value("Name")}, {session.Value("ZipCode")} {session.Value("City")}-{session.Value("District")}, {session.Value("LowestHouseNumber")}-{session.Value("HighestHouseNumber")}, "
        + $"Sammeltour {session.ChosenText("CollectionTourId")} Position {session.Value("CollectionTourOrderNumber")}, Zetteltour {session.ChosenText("DistributionTourId")} Zettel {session.Value("DistributionTourFormCount")}";

    private const string LindenShown = "Lindenstraße, 99999 Musterstadt-Mitte, 1-50, Sammeltour Keine Position 0, Zetteltour Keine Zettel 0";

    private static Task AddStreet(IServiceProvider services, string id, string name, string district) => Store.Query(services, async db =>
    {
        db.Streets.Add(new StreetEntity { Id = id, Name = name, ZipCode = "99999", City = Stock.City, District = district, LowestHouseNumber = 1, HighestHouseNumber = 9 });
        return await db.SaveChangesAsync();
    });

    // ---- AC1: Liste, Link, direkter Aufruf und Neuladen ----

    private static async Task ListLinkAndDirectCall(IServiceProvider services, Checks checks)
    {
        // Eine ID mit Leerzeichen und Umlaut zeigt, dass die ID kodiert in der Adresse steht und unverändert ankommt.
        const string specialId = "p41 straße ä";
        await AddStreet(services, specialId, "Ulmenweg", "Süd");
        var stored = await Stored(services);

        await using var session = await List(services);
        var links = EditLinks(session);
        var expected = stored.Values.Select(street => $"{street.Name} ({street.District}) bearbeiten -> street/edit/{Uri.EscapeDataString(street.Id)}").Order(StringComparer.Ordinal).ToList();
        var shown = links.Select(link => $"{link.Attr("aria-label")} -> {link.Attr("href")}").Order(StringComparer.Ordinal).ToList();
        checks.That("I41-AC1", "Jede Zeile der Straßenliste hat den sichtbaren Link „Bearbeiten“; sein zugänglicher Name nennt Straßenname und Ortsteil, sein Ziel ist /street/edit/ mit der kodierten ID",
            links.Count == stored.Count && shown.SequenceEqual(expected) && EditLink(session, specialId).Attr("href") == "street/edit/p41%20stra%C3%9Fe%20%C3%A4", Shown(shown));
        var grid = session.PageNode<Streets>().All(node => node.Component is RadzenDataGrid<Street>).Single().Component as RadzenDataGrid<Street>;
        checks.That("I41-AC1", "Der Link ist ein Link mit Ziel in Knopfform (ctm-btn) ohne tabindex und damit per Tastatur erreichbar; die Liste braucht keinen Doppelklick mehr",
            links.All(link => link.HasClass("ctm-btn") && link.Attr("tabindex") is null && link.Attr("href") is { Length: > 0 }) && grid is { RowDoubleClick.HasDelegate: false }
            && session.PageNode<Streets>().All(node => node.Events.ContainsKey("ondblclick")).Count() == 0, $"Doppelklick am Gitter={grid?.RowDoubleClick.HasDelegate}");

        await session.Follow<EditStreet>(EditLink(session, Stock.Lindenstrasse));
        var back = session.Tree().All(node => node.Name == "a" && node.HasClass("ctm-back")).Select(link => $"{link.Text().Trim()} -> {session.PathOf(link)}").SingleOrDefault();
        checks.That("I41-AC1", "„Bearbeiten“ der Lindenstraße öffnet ihre eigene Seite „Lindenstraße bearbeiten“ mit ihrer ID in der Adresse und ihren gespeicherten Angaben; kein Dialog",
            session.Nav.Uri == $"http://localhost/{LindenAddress}" && session.PageShown<EditStreet>() && Heading(session) == $"{Linden} bearbeiten" && FormShows(session) == LindenShown
            && session.OpenedDialogs.Count == 0 && back == "Alle Straßen -> /streets" && session.Errors.Count == 0,
            $"{session.Nav.Uri} | {Heading(session)} | {FormShows(session)} | Rückweg={back} {session.ErrorText}");

        // Direkter Aufruf in einer neuen Sitzung: nur die Adresse, keine Parameter eines Dialogs.
        await using var direct = await UiSession.Start<EditStreet>(services, LindenAddress, signedIn: true);
        checks.That("I41-AC1", "Direkter Aufruf von /street/edit/ex-st-lindenstrasse in einer neuen Sitzung zeigt dieselbe Straße mit denselben Angaben, ohne Dialog",
            Heading(direct) == $"{Linden} bearbeiten" && FormShows(direct) == FormShows(session) && direct.OpenedDialogs.Count == 0 && direct.Nav.Navigations.Count == 0 && direct.Errors.Count == 0,
            $"{Heading(direct)} | {FormShows(direct)} {direct.ErrorText}");

        // Neuladen: dieselbe Adresse noch einmal, nachdem im Formular etwas geändert, aber nicht gespeichert wurde.
        await direct.Type("DistributionTourFormCount", "77");
        await using var reloaded = await UiSession.Start<EditStreet>(services, new Uri(direct.Nav.Uri).PathAndQuery.TrimStart('/'), signedIn: true);
        checks.That("I41-AC1", "Neuladen derselben Adresse zeigt wieder die gespeicherte Lindenstraße; nicht gespeicherte Eingaben und Dialogzustand gehen nicht mit",
            Heading(reloaded) == $"{Linden} bearbeiten" && FormShows(reloaded) == LindenShown && reloaded.OpenedDialogs.Count == 0 && reloaded.Errors.Count == 0, FormShows(reloaded));

        await using var special = await List(services);
        await special.Follow<EditStreet>(EditLink(special, specialId));
        checks.That("I41-AC1", "Eine ID mit Leerzeichen und Umlaut kommt über den Link unverändert auf der Seite an: „Ulmenweg bearbeiten“",
            new Uri(special.Nav.Uri).AbsolutePath == "/street/edit/p41%20stra%C3%9Fe%20%C3%A4" && Heading(special) == "Ulmenweg bearbeiten" && special.Value("District") == "Süd" && special.Errors.Count == 0,
            $"{special.Nav.Uri} | {Heading(special)} {special.ErrorText}");
        checks.That("I41-AC1", "Liste und Seiten: Keine Renderfehler, nichts gespeichert",
            session.Errors.Count == 0 && OthersUnchanged(stored, await Stored(services)), session.ErrorText);
    }

    // ---- AC2: Anzeige, Speichern in einem Vorgang, Abbrechen, Dialog ----

    private static async Task SaveTourAndCount(IServiceProvider services, Checks checks)
    {
        var before = await Stored(services);
        await using var session = await Edit(services, Stock.Lindenstrasse);
        var page = session.PageNode<EditStreet>();
        string[] labels = ["Name", "ZipCode", "City", "District", "LowestHouseNumber", "HighestHouseNumber", "CollectionTourId", "CollectionTourOrderNumber", "DistributionTourId", "DistributionTourFormCount"];
        var labelTexts = labels.Select(field => session.LabelOf($"f-{field}")).ToList();
        checks.That("I41-AC2", "Die Seite beschriftet jedes Feld mit verknüpfter Beschriftung: Straßenname, Postleitzahl, Ort, Ortsteil, Hausnummer von und bis, Sammeltour, Position auf der Tour, Zetteltour, Anzahl Zettel",
            labelTexts.SequenceEqual(["Straßenname", "Postleitzahl", "Ort", "Ortsteil", "Hausnummer von", "Hausnummer bis", "Sammeltour", "Position auf der Tour", "Zetteltour", "Anzahl Zettel"])
            && Markup.FieldsWithoutLabel(page).Count == 0, Shown(labelTexts));
        checks.That("I41-AC2", "Die Seite zeigt die gespeicherte Lindenstraße: Adresse, Hausnummern, Sammeltour „Keine“ mit Position 0, Zetteltour „Keine“ mit 0 Zetteln",
            Heading(session) == $"{Linden} bearbeiten" && FormShows(session) == LindenShown, FormShows(session));
        var offered = session.Field("DistributionTourId").All(node => node.Name == "option").Select(option => $"{option.Text().Trim()}={option.Attr("value")}").ToList();
        var collection = session.Field("CollectionTourId").All(node => node.Name == "option").Select(option => $"{option.Text().Trim()}={option.Attr("value")}").ToList();
        checks.That("I41-AC2", "Zur Wahl stehen die vorhandenen Touren: Zetteltour „Keine“, Zettel Ost, Zettel West; Sammeltour „Keine“, Tour Nord, Tour Süd",
            offered.SequenceEqual(["Keine=", $"{Stock.OstName}={Stock.OstId}", $"{Stock.WestName}={Stock.WestId}"])
            && collection.SequenceEqual(["Keine=", $"{Stock.NordName}={Stock.NordId}", $"{Stock.SuedName}={Stock.SuedId}"]), $"{Shown(offered)} {Shown(collection)}");
        var buttons = page.All(node => node.Name is "button" or "a").Select(node => $"<{node.Name} class=\"{node.Attr("class")}\">{node.Text().Trim()}").ToList();
        var actions = page.All(node => node.HasClass("ctm-form-actions")).SingleOrDefault();
        checks.That("I41-AC2", "P3-Muster: „Speichern“ und „Abbrechen“ zur Liste stehen in der klebenden Aktionsleiste; jede Schaltfläche und jeder Link nutzt ctm-btn; kein positives tabindex",
            actions is not null && actions.HasClass("sticky") && actions.All(node => node.Name == "button" && node.Attr("type") == "submit" && node.Text().Trim() == "Speichern").Count() == 1
            && actions.All(node => node.Name == "a" && node.Text().Trim() == "Abbrechen" && session.PathOf(node) == "/streets").Count() == 1
            && page.All(node => node.Name is "button" or "a").All(node => node.HasClass("ctm-btn")) && Markup.PositiveTabIndexes(session.Tree()).Count == 0, Shown(buttons));

        // Das Beispiel aus #41: Zettel Ost wählen, 20 eintragen, speichern. Zweimal abgesendet ergibt einen Vorgang.
        await session.Choose("DistributionTourId", Stock.OstName);
        await session.Type("DistributionTourFormCount", "20");
        await session.Save(Pilot.Trigger.SaveButton);
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("I41-AC2", "„Speichern“ wechselt genau einmal zur Liste „/streets“, ohne Fehlermeldung",
            session.Nav.Navigations.SequenceEqual([(ListAddress, false)]) && session.Tree().ById("form-error") is null && session.VisibleErrors().Count == 0,
            Shown(session.Nav.Navigations.Select(navigation => navigation.Uri)));
        await session.Show<Streets>();
        checks.That("I41-AC2", "Die Statusausgabe der Liste meldet „Straße gespeichert: Lindenstraße.“",
            session.Tree().ById("status")?.Attr("role") == "status" && session.StatusLines().SequenceEqual([$"Straße gespeichert: {Linden}."]), Shown(session.StatusLines()));

        // Frischer Datenkontext: Zuordnung und Anzahl stehen gemeinsam, alles andere ist unverändert.
        var after = await Stored(services);
        var linden = after[Stock.Lindenstrasse];
        var old = before[Stock.Lindenstrasse];
        checks.That("I41-AC2", "Neu gelesen: Die Lindenstraße steht auf Zettel Ost mit 20 Zetteln",
            linden.DistributionTourId == Stock.OstId && linden.DistributionTourFormCount == 20, Full(linden));
        checks.That("I41-AC2", "Unveränderte Felder bleiben: Name, Adresse, Hausnummern, Sammeltour und Position der Lindenstraße wie vorher; Ersteller und Erstelldatum bleiben, das Änderungsdatum ist neu",
            Core(linden) == Core(old) && linden.CreatedBy == old.CreatedBy && linden.CreatedAt == old.CreatedAt && linden.UpdatedAt > old.UpdatedAt && linden.UpdatedBy.Length > 0,
            $"vorher {Full(old)} | nachher {Full(linden)}");
        checks.That("I41-AC2", "Der Kastanienweg und alle anderen Straßen sind unverändert; es entsteht keine neue Straße",
            OthersUnchanged(before, after, Stock.Lindenstrasse) && Full(after[Stock.Kastanienweg]) == Full(before[Stock.Kastanienweg]), Full(after[Stock.Kastanienweg]));

        await using var again = await Edit(services, Stock.Lindenstrasse);
        checks.That("I41-AC2", "Erneuter Aufruf der Seite zeigt „Zettel Ost“ und 20, die übrigen Angaben wie vorher",
            FormShows(again) == "Lindenstraße, 99999 Musterstadt-Mitte, 1-50, Sammeltour Keine Position 0, Zetteltour Zettel Ost Zettel 20", FormShows(again));
        await using var kastanie = await Edit(services, Stock.Kastanienweg);
        checks.That("I41-AC2", "Die Seite des Kastanienwegs zeigt weiter Tour Süd an Position 2 und Zettel Ost mit 30 Zetteln",
            FormShows(kastanie) == "Kastanienweg, 99999 Musterstadt-Süd, 1-20, Sammeltour Tour Süd Position 2, Zetteltour Zettel Ost Zettel 30", FormShows(kastanie));
        checks.That("I41-AC2", "Speichern: Keine Renderfehler, kein Dialog", session.Errors.Count == 0 && again.Errors.Count == 0 && session.OpenedDialogs.Count == 0, session.ErrorText + again.ErrorText);

        // Gespeicherte Angaben mit Leerzeichen am Rand bleiben Zeichen für Zeichen erhalten, wenn nur die Zetteltour geändert wird.
        const string paddedId = "p41-leerzeichen";
        await Store.Query(services, async db =>
        {
            db.Streets.Add(new StreetEntity { Id = paddedId, Name = " Birkenweg ", ZipCode = "99999 ", City = $" {Stock.City}", District = "Mitte ", LowestHouseNumber = 1, HighestHouseNumber = 9 });
            return await db.SaveChangesAsync();
        });
        var paddedBefore = await Stored(services);
        await using var padded = await Edit(services, paddedId);
        await padded.Choose("DistributionTourId", Stock.WestName);
        await padded.Type("DistributionTourFormCount", "5");
        await padded.Save(Pilot.Trigger.SaveButton);
        var paddedAfter = await Stored(services);
        var birke = paddedAfter[paddedId];
        checks.That("I41-AC2", "Nur Zetteltour und Zettelzahl geändert: Straßenname, Postleitzahl, Ort und Ortsteil mit Leerzeichen am Rand stehen neu gelesen unverändert in SQLite",
            birke.DistributionTourId == Stock.WestId && birke.DistributionTourFormCount == 5 && Core(birke) == Core(paddedBefore[paddedId])
            && OthersUnchanged(paddedBefore, paddedAfter, paddedId) && padded.Errors.Count == 0,
            $"vorher „{Core(paddedBefore[paddedId])}“ | nachher „{Full(birke)}“ {padded.ErrorText}");
    }

    private static async Task CancelKeepsStock(IServiceProvider services, Checks checks)
    {
        var before = await Stored(services);
        await using var session = await List(services);
        await session.Follow<EditStreet>(EditLink(session, Stock.Kastanienweg));
        await session.Type("Name", "Kastanienallee");
        await session.Choose("CollectionTourId", Stock.NordName);
        await session.Choose("DistributionTourId", Stock.WestName);
        await session.Type("DistributionTourFormCount", "99");
        var cancel = session.PageNode<EditStreet>().All(node => node.Name == "a" && node.Text().Trim() == "Abbrechen").Single();
        await session.Follow<Streets>(cancel);

        checks.That("I41-AC2", "„Abbrechen“ führt ohne Speichern zur Liste; keine Meldung in der Statusausgabe",
            session.Nav.Uri == ListAddress && session.PageShown<Streets>() && session.StatusLines().Count == 0 && session.Errors.Count == 0, $"{session.Nav.Uri} {Shown(session.StatusLines())}");
        checks.That("I41-AC2", "Nach „Abbrechen“ ist der Bestand unverändert: Name, Touren und Zettelzahl des Kastanienwegs wie vorher, alle anderen Straßen ebenso",
            OthersUnchanged(before, await Stored(services)), Full((await Stored(services))[Stock.Kastanienweg]));
        await using var again = await Edit(services, Stock.Kastanienweg);
        checks.That("I41-AC2", "Neu geöffnet zeigt die Seite den Ausgangsstand des Kastanienwegs",
            FormShows(again) == "Kastanienweg, 99999 Musterstadt-Süd, 1-20, Sammeltour Tour Süd Position 2, Zetteltour Zettel Ost Zettel 30", FormShows(again));
    }

    /// <summary>Seit #19 öffnet „Bearbeiten“ in der Zeile des Zetteltourdetails dieselbe Seite über die ID der Straße; der Doppelklick-Dialog ist entfallen.</summary>
    private static async Task LinkOfTourDetail(IServiceProvider services, Checks checks)
    {
        var before = await Stored(services);
        await using var session = await UiSession.Start<StreetsForDistributionTour>(services, $"distribution-tours/{Stock.OstId}/streets", signedIn: true);
        var detail = session.PageNode<StreetsForDistributionTour>();
        var link = detail.All(node => node.Name == "a" && node.Text().Trim() == "Bearbeiten" && node.Attr("aria-label") == "Kastanienweg bearbeiten").SingleOrDefault();
        checks.That("I41-AC2", "Im Zetteltourdetail führt „Bearbeiten“ in der Zeile des Kastanienwegs auf /street/edit/ mit seiner ID; kein Doppelklick öffnet mehr einen Dialog",
            link is not null && session.PathOf(link) == $"/street/edit/{Stock.Kastanienweg}" && detail.All(node => node.Events.ContainsKey("ondblclick")).Count() == 0,
            link is null ? "kein Link" : session.PathOf(link)!);
        if (link is null) return;

        await session.Follow<EditStreet>(link);
        checks.That("I41-AC2", "Der Link öffnet die Seite „Kastanienweg bearbeiten“ mit den gespeicherten Angaben, ohne Dialog",
            session.PageShown<EditStreet>() && Heading(session) == "Kastanienweg bearbeiten" && session.OpenedDialogs.Count == 0
            && FormShows(session) == "Kastanienweg, 99999 Musterstadt-Süd, 1-20, Sammeltour Tour Süd Position 2, Zetteltour Zettel Ost Zettel 30", FormShows(session));
        session.Nav.Navigations.Clear();
        await session.Type("DistributionTourFormCount", "31");
        await session.Save(Pilot.Trigger.SaveButton);
        var after = await Stored(services);
        checks.That("I41-AC2", "„Speichern“ auf der Seite speichert 31 Zettel für den Kastanienweg und führt zur Straßenliste; die übrigen Straßen bleiben unverändert",
            after[Stock.Kastanienweg].DistributionTourFormCount == 31 && after[Stock.Kastanienweg].DistributionTourId == Stock.OstId && Core(after[Stock.Kastanienweg]) == Core(before[Stock.Kastanienweg])
            && OthersUnchanged(before, after, Stock.Kastanienweg) && session.Nav.Navigations.SequenceEqual([(ListAddress, false)]) && session.Errors.Count == 0,
            $"{Full(after[Stock.Kastanienweg])} {session.ErrorText}");
    }

    // ---- AC3: Validierung, unbekannte IDs, Speicherfehler ----

    private static async Task FieldRules(IServiceProvider services, Checks checks)
    {
        var before = await Stored(services);
        await using var session = await Edit(services, Stock.Lindenstrasse);
        foreach (var field in new[] { "Name", "ZipCode", "City", "District", "LowestHouseNumber", "HighestHouseNumber" })
            await session.Type(field, "  ");
        await session.Type("CollectionTourOrderNumber", "zwei");
        await session.Type("DistributionTourFormCount", "-1");
        await session.Save(Pilot.Trigger.SaveButton);

        (string Field, string Message)[] expected =
        [
            ("Name", "Bitte Straßennamen angeben."), ("ZipCode", "Bitte Postleitzahl angeben."), ("City", "Bitte Ort angeben."), ("District", "Bitte Ortsteil angeben."),
            ("LowestHouseNumber", "Bitte die erste Hausnummer angeben."), ("HighestHouseNumber", "Bitte die letzte Hausnummer angeben."),
            ("CollectionTourOrderNumber", "Bitte eine ganze Zahl angeben."), ("DistributionTourFormCount", "Bitte eine ganze Zahl angeben.")
        ];
        var shown = expected.Select(item => $"{item.Field}: {session.ErrorAt(item.Field) ?? "keine"}").ToList();
        checks.That("I41-AC3", "Wie bisher sind Straßenname, Postleitzahl, Ort, Ortsteil und beide Hausnummern Pflicht, Position und Zettelzahl ganze Zahlen ab 0; die Meldungen stehen deutsch am Feld, auch bei Eingaben nur aus Leerzeichen",
            expected.All(item => session.ErrorAt(item.Field) == item.Message), Shown(shown));
        bool Flagged(string field) => session.Field(field).Attr("aria-invalid") == "true" && (session.Field(field).Attr("aria-describedby") ?? string.Empty).Split(' ').Contains($"f-{field}-err")
            && session.Tree().ById($"f-{field}-err")?.Attr("role") == "alert";
        var summary = session.Tree().ById("err-summary");
        checks.That("I41-AC3", "Jedes fehlerhafte Feld ist als ungültig markiert und mit seiner Meldung verknüpft; die Fehlerliste ist ein Alarm, der Fokus geht in den Straßennamen",
            expected.All(item => Flagged(item.Field)) && summary?.Attr("role") == "alert" && summary.All(node => node.Name == "button").Count() == expected.Length
            && session.Js.LastFocus == "f-Name" && session.Field("DistributionTourId").Attr("aria-invalid") is null, $"{summary?.Text()} Fokus={session.Js.LastFocus}");
        checks.That("I41-AC3", "Bei ungültigen Eingaben bleibt die Seite stehen und speichert nichts; die Eingaben bleiben stehen",
            session.Nav.Navigations.Count == 0 && session.PageShown<EditStreet>() && session.Value("CollectionTourOrderNumber") == "zwei" && OthersUnchanged(before, await Stored(services)),
            Shown(session.Nav.Navigations.Select(navigation => navigation.Uri)));

        // Eine Zahl über dem Wertebereich ist keine gültige Zettelzahl.
        await session.Type("Name", Linden);
        await session.Type("ZipCode", "99999");
        await session.Type("City", Stock.City);
        await session.Type("District", "Mitte");
        await session.Type("LowestHouseNumber", "1");
        await session.Type("HighestHouseNumber", "50");
        await session.Type("CollectionTourOrderNumber", "0");
        await session.Type("DistributionTourFormCount", "4294967296");
        await session.Save(Pilot.Trigger.SaveButton);
        checks.That("I41-AC3", "Eine Zettelzahl über dem Wertebereich gilt als ungültig: nur diese Meldung, nichts gespeichert",
            session.VisibleErrors().SequenceEqual(["Bitte eine ganze Zahl angeben."]) && session.ErrorAt("DistributionTourFormCount") is not null && session.Nav.Navigations.Count == 0
            && OthersUnchanged(before, await Stored(services)), Shown(session.VisibleErrors()));

        // Touren sind frei: Der Kastanienweg verliert beide Touren, leere Position und Zettelzahl gelten als 0.
        await using var kastanie = await Edit(services, Stock.Kastanienweg);
        await kastanie.Choose("CollectionTourId", "Keine");
        await kastanie.Choose("DistributionTourId", "Keine");
        await kastanie.Type("CollectionTourOrderNumber", "");
        await kastanie.Type("DistributionTourFormCount", "");
        await kastanie.Save(Pilot.Trigger.SaveButton);
        var after = await Stored(services);
        var saved = after[Stock.Kastanienweg];
        checks.That("I41-AC3", "Sammeltour und Zetteltour bleiben freiwillig: „Keine“ mit leerer Position und Zettelzahl speichert ohne Tour mit 0, die übrigen Straßen bleiben",
            kastanie.Nav.Navigations.SequenceEqual([(ListAddress, false)]) && saved is { CollectionTourId: null, DistributionTourId: null, CollectionTourOrderNumber: 0, DistributionTourFormCount: 0, Name: "Kastanienweg", District: "Süd" }
            && OthersUnchanged(before, after, Stock.Kastanienweg), Full(saved));
        checks.That("I41-AC3", "Feldregeln: Keine Renderfehler", session.Errors.Count == 0 && kastanie.Errors.Count == 0, session.ErrorText + kastanie.ErrorText);
    }

    private static async Task UnknownId(IServiceProvider services, Checks checks)
    {
        var before = await Stored(services);
        foreach (var address in new[] { "street/edit/gibt-es-nicht", "street/edit", "street/edit/%20" })
        {
            await using var session = await UiSession.Start<EditStreet>(services, address, signedIn: true);
            var page = session.PageNode<EditStreet>();
            var links = page.All(node => node.Name == "a").ToList();
            var back = session.Tree().All(node => node.Name == "a" && node.HasClass("ctm-back")).Select(link => session.PathOf(link)).SingleOrDefault();
            checks.That("I41-AC3", $"Adresse „/{address}“ zeigt „Straße nicht gefunden“ mit dem Hinweis „Diese Straße gibt es nicht (mehr)“ und dem Rückweg „Alle Straßen“, ohne Formular, Feld oder Schaltfläche",
                Heading(session) == "Straße nicht gefunden" && page.All(node => node.Name == "h2").Select(node => node.Text().Trim()).SequenceEqual(["Diese Straße gibt es nicht (mehr)"])
                && links.Count == 1 && links[0].Text().Trim() == "Alle Straßen" && session.PathOf(links[0]) == "/streets" && back == "/streets"
                && page.All(node => node.Name is "form" or "input" or "select" or "button").Count() == 0 && session.Errors.Count == 0,
                $"{Heading(session)} | {page.Text().Trim()} {session.ErrorText}");
        }
        checks.That("I41-AC3", "Unbekannte IDs schreiben nichts: alle Straßen unverändert", OthersUnchanged(before, await Stored(services)), "Bestand geändert");
    }

    private static async Task FailedSaves(IServiceProvider services, Checks checks)
    {
        // Die Straße verschwindet in einem zweiten Datenkontext, während ihre Seite offen ist.
        await AddStreet(services, "p41-st-wegfall", "Wegfallgasse", "Mitte");
        var before = await Stored(services);
        await using (var gone = await Edit(services, "p41-st-wegfall"))
        {
            await gone.Type("DistributionTourFormCount", "12");
            await Store.Query(services, db => db.Streets.Where(street => street.Id == "p41-st-wegfall").ExecuteDeleteAsync());
            await gone.Save(Pilot.Trigger.SaveButton);
            var alert = gone.Tree().ById("form-error");
            var after = await Stored(services);
            checks.That("I41-AC3", "Wurde die Straße inzwischen gelöscht, meldet die Seite als Alarm „Die Straße konnte nicht gespeichert werden.“; keine Navigation, die Eingaben bleiben",
                alert?.Attr("role") == "alert" && alert.Text().Contains("Die Straße konnte nicht gespeichert werden.") && alert.Text().Contains("Ihre Eingaben stehen noch da.")
                && gone.Js.LastFocus == "form-error" && gone.Nav.Navigations.Count == 0 && gone.Value("DistributionTourFormCount") == "12" && gone.Errors.Count == 0, alert?.Text() ?? "kein Hinweis");
            checks.That("I41-AC3", "Kein Schreibzugriff auf eine andere Straße: Die gelöschte Straße entsteht nicht neu, alle anderen sind unverändert",
                !after.ContainsKey("p41-st-wegfall") && before.Where(pair => pair.Key != "p41-st-wegfall").All(pair => Full(pair.Value) == Full(after[pair.Key])), Shown(after.Keys));
        }

        // Die gewählte Zetteltour verschwindet, während die Seite offen ist: Zuordnung und Anzahl werden gemeinsam abgelehnt.
        await Store.Query(services, async db =>
        {
            db.DistributionTours.Add(new DistributionTourEntity { Id = "p41-zettel-weg", Name = "Zettel Wegfall", Staff = "Jugendgruppe C" });
            return await db.SaveChangesAsync();
        });
        before = await Stored(services);
        await using var session = await Edit(services, Stock.Lindenstrasse);
        await session.Choose("DistributionTourId", "Zettel Wegfall");
        await session.Type("DistributionTourFormCount", "21");
        await Store.Query(services, db => db.DistributionTours.Where(tour => tour.Id == "p41-zettel-weg").ExecuteDeleteAsync());
        await session.Save(Pilot.Trigger.SaveButton);
        var rejected = await Stored(services);
        checks.That("I41-AC3", "Lehnt die Datenbank die Zetteltour ab, speichert sie auch die Zettelzahl nicht: Die Lindenstraße bleibt ohne Zetteltour mit 0 Zetteln; die Seite meldet den Fehler und bleibt stehen",
            session.Tree().ById("form-error")?.Attr("role") == "alert" && session.Nav.Navigations.Count == 0 && OthersUnchanged(before, rejected)
            && rejected[Stock.Lindenstrasse] is { DistributionTourId: null, DistributionTourFormCount: 0 }, Full(rejected[Stock.Lindenstrasse]));

        // In derselben Sitzung danach eine andere Straße speichern: Die abgelehnte Änderung geht nicht mit.
        session.Nav.NavigateTo($"street/edit/{Stock.Kastanienweg}");
        await session.Show<EditStreet>();
        await session.Type("DistributionTourFormCount", "33");
        await session.Save(Pilot.Trigger.SaveButton);
        var after2 = await Stored(services);
        checks.That("I41-AC3", "Danach speichert dieselbe Sitzung den Kastanienweg mit 33 Zetteln; die abgelehnte Änderung der Lindenstraße wird nicht nachträglich geschrieben",
            session.Nav.Navigations.LastOrDefault() == (ListAddress, false) && after2[Stock.Kastanienweg].DistributionTourFormCount == 33
            && Full(after2[Stock.Lindenstrasse]) == Full(before[Stock.Lindenstrasse]) && OthersUnchanged(before, after2, Stock.Kastanienweg) && session.Errors.Count == 0,
            $"{Full(after2[Stock.Lindenstrasse])} | {Full(after2[Stock.Kastanienweg])} {session.ErrorText}");
    }

    // ---- AC1 und AC3 über den Router der App ----

    private static async Task ThroughRouter(AccountLab lab, Checks checks)
    {
        await Stock.SeedApprovedStock(lab.Ui);
        await lab.OnHost(async services =>
        {
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var created = await users.CreateAsync(new ApplicationUser { UserName = AccountExamples.Orga, Email = AccountExamples.Orga, EmailConfirmed = true }, AccountExamples.Tanne);
            if (!created.Succeeded) throw new InvalidOperationException(string.Join(", ", created.Errors.Select(error => error.Description)));
            return 0;
        });
        var before = await Stored(lab.Ui);

        await using var browser = new Browser(lab);
        var page = await browser.Load(LindenAddress);
        var text = Regex.Replace(page.Tree().Text(), @"\s+", " ");
        checks.That("I41-AC3", "Gast: Der Router der App leitet /street/edit/ex-st-lindenstrasse zur Anmeldung weiter, mit der Adresse als Ziel; die Seite zeigt keine Straße und kein Formular",
            page.PageShown<Login>() && !page.PageShown<EditStreet>() && browser.History.SequenceEqual([LindenAddress, $"Login?redirectUrl={Uri.EscapeDataString(LindenAddress)}"])
            && !text.Contains(Linden) && page.Tree().All(node => node.Name == "input" && node.Attr("name") == "DistributionTourFormCount").Count() == 0,
            Shown(browser.History));

        await page.Type("userName", AccountExamples.Orga);
        await page.Type("password", AccountExamples.Tanne);
        await page.SubmitForm("Anmelden");
        page = await browser.Follow();
        await page.WaitFor(() => Heading(page) == $"{Linden} bearbeiten" || page.Errors.Count > 0, "Die Seite der Lindenstraße hat gelesen");
        checks.That("I41-AC1", "Über den Router der App: Nach der Anmeldung öffnet die Adresse direkt die Seite „Lindenstraße bearbeiten“ mit den gespeicherten Angaben",
            page.PageShown<EditStreet>() && browser.History[^1] == LindenAddress && Heading(page) == $"{Linden} bearbeiten" && FormShows(page) == LindenShown && page.Errors.Count == 0,
            $"{Shown(browser.History)} | {Heading(page)} | {FormShows(page)} {page.ErrorText}");

        page = await browser.Load("street/edit/gibt-es-nicht");
        checks.That("I41-AC3", "Angemeldet über den Router: Eine unbekannte ID zeigt „Straße nicht gefunden“ ohne Formular; nichts wurde geschrieben",
            page.PageShown<EditStreet>() && Heading(page) == "Straße nicht gefunden" && page.Tree().All(node => node.Name == "form").Count() == 0
            && OthersUnchanged(before, await Stored(lab.Ui)), $"{Heading(page)} {page.ErrorText}");
    }

    // ---- AC4: Route, Link und Dokumentation passen zusammen ----

    private static void Sources(Checks checks)
    {
        var routes = typeof(EditStreet).GetCustomAttributes<RouteAttribute>().Select(route => route.Template).Order(StringComparer.Ordinal).ToList();
        checks.That("I41-AC4", "Die Seite hat die Routen /street/edit (sicherer Einstieg ohne ID) und /street/edit/{Id} und verlangt wie die Straßenliste die Anmeldung",
            routes.SequenceEqual(["/street/edit", "/street/edit/{Id}"]) && typeof(EditStreet).GetCustomAttributes<AuthorizeAttribute>().Any() && typeof(Streets).GetCustomAttributes<AuthorizeAttribute>().Any(),
            Shown(routes));

        var guide = File.ReadAllText(Path.Combine(Rules.RepositoryRoot, "docs", "product", "ctm-pilot.md"));
        var section = Regex.Match(guide, @"### Straßen bearbeiten\n(?<body>.*?)\n### ", RegexOptions.Singleline).Groups["body"].Value;
        checks.That("I41-AC4", "Die Anleitung beschreibt im Abschnitt „Straßen bearbeiten“ den Einstieg für #19: Listenweg „Bearbeiten“, die Route /street/edit/{Id} der Seite, den Link mit kodierter ID, das Beispiel und den Rückweg",
            section.Contains("**Bearbeiten**") && section.Contains("`/street/edit/{Id}`") && routes.Contains("/street/edit/{Id}") && section.Contains("Uri.EscapeDataString")
            && section.Contains($"`/{LindenAddress}`") && section.Contains("**Alle Straßen**") && section.Contains("`/streets`") && section.Contains("#19"),
            section.Length == 0 ? "Abschnitt fehlt" : section[..Math.Min(section.Length, 200)]);
        checks.That("I41-AC4", "Die Anleitung schickt für die Straßenliste nicht mehr zum Doppelklick, sondern zu „Bearbeiten“",
            !guide.Contains("wie bisher per Doppelklick") && guide.Contains("Auf der Seite *Straßen* öffnet **Bearbeiten** in der Zeile die Seite der Straße"), "alter Doppelklick-Hinweis gefunden");
    }
}

/// <summary>
/// Issue #50: Die Diagnosezeilen der beiden Datenkontexte nennen Kontext und Anbieter, aber keine Verbindungsdaten.
/// Der Test löst beide echten Kontexte der App in einem frischen Dienstbereich auf und liest die Konsolenausgabe, bevor
/// der Filter des Laufs (WithoutConnectionLines) sie sieht. Für PostgreSQL stellt er die Konfiguration der laufenden App
/// kurz auf eindeutig markierte Testwerte um; ein Kontext öffnet beim Auflösen keine Verbindung, ein Server ist nicht nötig.
/// Die Testberichte nennen keine Rohwerte, nur die Namen der gefundenen Werte.
/// </summary>
static class ConnectionLogExamples
{
    public const string Package = "#50";
    public static readonly string[] Ids = ["I50-AC1", "I50-AC2"];

    private const string ProviderKey = "DatabaseProvider";
    private const string ConnectionKey = "ConnectionStrings:Application";

    public static async Task Run(Checks checks)
    {
        await Store.RunWithApp(checks, "Startprotokoll ohne Verbindungsdaten (#50): SQLite, I50-AC1", (_, app) =>
        {
            Sqlite(app, checks);
            return Task.CompletedTask;
        });
        await Store.RunWithApp(checks, "Startprotokoll ohne Verbindungsdaten (#50): PostgreSQL, I50-AC2", (_, app) =>
        {
            Postgres(app, checks);
            return Task.CompletedTask;
        });
    }

    private static void Sqlite(AppBackend app, Checks checks)
    {
        var configuration = app.Services.GetRequiredService<IConfiguration>();
        var connection = configuration[ConnectionKey] ?? string.Empty;
        var file = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connection).DataSource;
        var (lines, providers) = Resolve(app);
        var forbidden = new (string Name, string Value)[]
        {
            ("Verbindungszeichenfolge", connection), ("Dateipfad", file), ("Verzeichnis", Path.GetDirectoryName(file) ?? file),
            ("Dateiname", Path.GetFileName(file)), ("Schlüssel Data Source", "Data Source"), ("Wort ConnectionString", "ConnectionString")
        };

        checks.That("I50-AC1", "Gegeben: Die App läuft mit SQLite auf einer synthetischen Datei im temporären Verzeichnis; beide Kontexte nutzen SQLite",
            configuration[ProviderKey] == DatabaseProvider.Sqlite.Name && file.Length > 0 && File.Exists(file) && providers.All(provider => provider == "Microsoft.EntityFrameworkCore.Sqlite"),
            $"Anbieter={configuration[ProviderKey]}, Datei vorhanden={File.Exists(file)}, Kontexte={string.Join(", ", providers)}");
        checks.That("I50-AC1", "Die ungefilterte Ausgabe beim Auflösen beider Kontexte ist genau „[ApplicationDbContext] Use DatabaseProvider.Sqlite“ und „[IdentityDbContext] Use DatabaseProvider.Sqlite“",
            lines.SequenceEqual(["[ApplicationDbContext] Use DatabaseProvider.Sqlite", "[IdentityDbContext] Use DatabaseProvider.Sqlite"]), Redacted(lines, forbidden));
        var found = Found(lines, forbidden);
        checks.That("I50-AC1", "Keine der beiden Zeilen enthält Verbindungszeichenfolge, Dateipfad, Verzeichnis oder Dateiname der Datenbank",
            lines.Count == 2 && found.Count == 0, $"Zeilen={lines.Count}, gefunden: {string.Join(", ", found)}");
    }

    private static void Postgres(AppBackend app, Checks checks)
    {
        // Eindeutige Marken je Lauf; sie stehen nirgends sonst und gehören zu keinem echten Server.
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var server = $"i50-server-{suffix}";
        var database = $"i50-datenbank-{suffix}";
        var user = $"i50-benutzer-{suffix}";
        var secret = $"i50-kennwortmarke-{suffix}";
        var connection = new Npgsql.NpgsqlConnectionStringBuilder { Host = server, Database = database, Username = user, Password = secret }.ConnectionString;

        var configuration = app.Services.GetRequiredService<IConfiguration>();
        var previousProvider = configuration[ProviderKey];
        var previousConnection = configuration[ConnectionKey];
        List<string> lines;
        List<string> providers;
        try
        {
            configuration[ProviderKey] = DatabaseProvider.Postgres.Name;
            configuration[ConnectionKey] = connection;
            (lines, providers) = Resolve(app);
        }
        finally
        {
            configuration[ProviderKey] = previousProvider;
            configuration[ConnectionKey] = previousConnection;
        }
        var (afterwards, afterwardsProviders) = Resolve(app);
        var forbidden = new (string Name, string Value)[]
        {
            ("Verbindungszeichenfolge", connection), ("Server", server), ("Datenbankname", database), ("Benutzername", user), ("Passwort", secret),
            ("gemeinsame Marke", suffix), ("Wort ConnectionString", "ConnectionString")
        };

        checks.That("I50-AC2", "Gegeben: Mit DatabaseProvider Postgres und markierten Testwerten für Server, Datenbank, Benutzer und Passwort lösen beide Kontexte mit Npgsql auf, ohne Datenbankzugriff",
            providers.Count == 2 && providers.All(provider => provider == "Npgsql.EntityFrameworkCore.PostgreSQL"), $"Kontexte={string.Join(", ", providers)}");
        checks.That("I50-AC2", "Die ungefilterte Ausgabe beim Auflösen beider Kontexte ist genau „[ApplicationDbContext] Use DatabaseProvider.Postgres“ und „[IdentityDbContext] Use DatabaseProvider.Postgres“",
            lines.SequenceEqual(["[ApplicationDbContext] Use DatabaseProvider.Postgres", "[IdentityDbContext] Use DatabaseProvider.Postgres"]), Redacted(lines, forbidden));
        var found = Found(lines, forbidden);
        checks.That("I50-AC2", "Keine der beiden Zeilen enthält Verbindungszeichenfolge, Server, Datenbankname, Benutzername oder Passwort",
            lines.Count == 2 && found.Count == 0, $"Zeilen={lines.Count}, gefunden: {string.Join(", ", found)}");
        checks.That("I50-AC2", "Danach hat die App wieder ihre SQLite-Konfiguration: Beide Kontexte nutzen SQLite und melden „Use DatabaseProvider.Sqlite“",
            configuration[ProviderKey] == previousProvider && configuration[ConnectionKey] == previousConnection
            && afterwardsProviders.All(provider => provider == "Microsoft.EntityFrameworkCore.Sqlite")
            && afterwards.SequenceEqual(["[ApplicationDbContext] Use DatabaseProvider.Sqlite", "[IdentityDbContext] Use DatabaseProvider.Sqlite"]),
            $"Kontexte={string.Join(", ", afterwardsProviders)}, {Redacted(afterwards, [.. forbidden, ("SQLite-Verbindungszeichenfolge", previousConnection ?? string.Empty),
                ("SQLite-Dateipfad", new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(previousConnection).DataSource)])}");
    }

    /// <summary>Löst beide Kontexte in einem frischen Dienstbereich der App auf und liefert die Konsolenzeilen dabei, ungefiltert.</summary>
    private static (List<string> Lines, List<string> Providers) Resolve(AppBackend app)
    {
        var previous = Console.Out;
        using var capture = new StringWriter(CultureInfo.InvariantCulture);
        var providers = new List<string>();
        Console.SetOut(capture);
        try
        {
            using var scope = app.Services.CreateScope();
            providers.Add(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ProviderName ?? string.Empty);
            providers.Add(scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.ProviderName ?? string.Empty);
        }
        finally
        {
            Console.SetOut(previous);
        }
        return (capture.ToString().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).ToList(), providers);
    }

    private static List<string> Found(List<string> lines, (string Name, string Value)[] forbidden) =>
        forbidden.Where(item => item.Value.Length > 0 && lines.Any(line => line.Contains(item.Value, StringComparison.OrdinalIgnoreCase))).Select(item => item.Name).ToList();

    /// <summary>Die Zeilen für den Bericht, jeder verbotene Wert durch seinen Namen ersetzt.</summary>
    private static string Redacted(List<string> lines, (string Name, string Value)[] forbidden) =>
        "Zeilen: " + string.Join(" | ", lines.Select(line => forbidden.Where(item => item.Value.Length > 0).OrderByDescending(item => item.Value.Length)
            .Aggregate(line, (text, item) => text.Replace(item.Value, $"<{item.Name}>", StringComparison.OrdinalIgnoreCase))));
}

sealed class PayPalFixture : HttpMessageHandler, IHttpClientFactory
{
    public bool Live;
    public bool Fail;
    public bool SecondPayment;
    public bool Reversed;
    public bool WithoutAccount;
    public int Calls;
    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Calls++;
        var uri = request.RequestUri!;
        if (Fail) throw new HttpRequestException();
        if (uri.Host != (Live ? "api-m.paypal.com" : "api-m.sandbox.paypal.com")) throw new InvalidOperationException("Falsche Umgebung");
        static Task<HttpResponseMessage> Response(object data) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                { Content = System.Net.Http.Json.JsonContent.Create(data) });
        if (uri.AbsolutePath == "/v1/oauth2/token" && request.Method == HttpMethod.Post && request.Headers.Authorization?.Scheme == "Basic")
            return Response(new { access_token = "test-token" });
        if (uri.AbsolutePath != "/v1/reporting/transactions" || request.Headers.Authorization?.Parameter != "test-token")
            throw new InvalidOperationException("Falscher Zahlungsabruf");
        const string marker = "Aktion Christbaum 2027 - Anmeldung";
        object Payment(string id, string name, string address, string? quantity, string article = marker,
            string? note = null, string status = "S", string code = "T0006", string? reference = null) => new
        {
            transaction_info = new
            {
                transaction_id = id, transaction_status = status, transaction_event_code = code,
                transaction_amount = new { currency_code = "EUR", value = "12.50" },
                transaction_initiation_date = Live ? $"{PayPalImporter.Today:yyyy-MM-dd}T00:00:00Z" : "2026-12-20T23:10:00Z", transaction_note = note, paypal_reference_id = reference
            },
            cart_info = new { item_details = new[] { new { item_name = article, item_quantity = quantity } } },
            shipping_info = new { name, address = new { line1 = address, postal_code = "99999", city = "Musterstadt", country_code = "DE" } },
            payer_info = new { email_address = "test@example.org", account_id = id is "GIFT1" or "GIFT2" ? (WithoutAccount ? null : "TEST001") : id }
        };
        var first = Payment("TEST001", "Lena Winter", "Ahornweg 7 b", "2", status: Reversed ? "V" : "S");
        object[] rows = uri.Query.EndsWith("&page=1", StringComparison.Ordinal)
            ? [first, Payment("TEST003", "Anderer Zweck", "", "2", marker + " Extra"),
                Payment("TEST004", "Offen", "", "1", status: "P"), Payment("TEST005", "Erstattet", "", "1")]
            : [SecondPayment ? Payment("TEST008", "Zweite Anmeldung", "Ahornweg 7 B", "1") : first, Payment("TEST002", "Max Sommer", "Eichenstr. 15", null, "", marker),
                Payment("TEST006", "Eva Berg", "Unbekannter Weg 8", "1"),
                Payment("GIFT1", "Lena Winter", "", "1", "Spende", code: "T0013"),
                Payment("GIFT2", "Lena Winter", "", "1", "Spende", code: "T0013"),
                Payment("GIFT3", "Unbekannt", "", "1", "Spende", code: "T0013"),
                Payment("TEST007", "Erstattung", "", "1", code: "T1107", reference: "TEST005")];
        return Response(new { transaction_details = rows, total_pages = 2, total_items = 11 });
    }
}

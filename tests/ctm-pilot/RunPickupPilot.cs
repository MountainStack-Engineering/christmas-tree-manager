#:property TargetFramework=net10.0
#:property PublishAot=false
#:property NoWarn=$(NoWarn);BL0006;CS1998
#:project ../../src/ChristmasTreeManager/ChristmasTreeManager.csproj

// CTM: Abholpilot, Arbeitsoberfläche, Sammlung und Annahmestellen (Issues #9, #16, #17 und #18).
//
// Browserloser Durchlauftest gegen das App-Projekt. Er rendert die echten Blazor-Komponenten im
// gemeinsamen Rahmen (MainLayout mit der Seite „Abholung erfassen“, der Abholungsliste und „Mehr“,
// dazu RegistrationsForCollectionTour und die Seiten der Annahmestellen: Liste, „Neue Annahmestelle“
// und Bearbeiten) serverseitig, löst die Formularereignisse wie der Browser aus
// und nutzt die echte EF-Core-Speicherung in frischen, temporären SQLite-Datenbanken mit
// synthetischen Daten. Nur die Browserdienste (JavaScript-Interop, Navigation) sind ersetzt.
//
// Aufruf aus dem Repository-Wurzelverzeichnis:
//   dotnet run --file tests/ctm-pilot/RunPickupPilot.cs
// Exitcode 0 = alle Prüfungen grün und jede Kriteriums-ID geprüft, 1 = mindestens eine Abweichung.
//
// Derselbe Lauf gehört zum Release-Build der Projektmappe (tests/ctm-pilot-build/CtmPilot.csproj) und
// damit zur Prüfung „verify“ der CI: Eine Abweichung lässt den Build scheitern.

using ChristmasTreeManager.Components.Layout;
using ChristmasTreeManager.Components.Pages;
using ChristmasTreeManager.Configuration;
using ChristmasTreeManager.Controllers;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Mvc;
using RouteAttribute = Microsoft.AspNetCore.Components.RouteAttribute;
using System.IO.Compression;
using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Radzen;
using Radzen.Blazor;
using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Claims;
using System.Text;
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

// AC3: Der Pilotdurchlauf läuft zweimal, jedes Mal auf einem neuen, frischen synthetischen Store.
foreach (var run in new[] { 1, 2 })
{
    await Store.Run(checks, $"Pilot-Durchlauf {run} von 2", async (services, databaseWasNew) =>
    {
        checks.That("AC3", $"Durchlauf {run}: Store ist neu", databaseWasNew, "Datenbankdatei existiert bereits");
        await Pilot.CreateDatabaseWithSyntheticData(services, checks, run);
        // Straßen wie in der Anleitung über Straßen -> Add mit gewählter Sammlungstour anlegen.
        await Pilot.CreateStreetThroughForm(services, checks, Synthetic.TargetStreetName, Synthetic.TargetTourName, Synthetic.TargetTourId);
        await Pilot.CreateStreetThroughForm(services, checks, Synthetic.OtherStreetName, Synthetic.OtherTourName, Synthetic.OtherTourId);

        // AC2: fehlende Straße über „Speichern“, fehlende Hausnummer über „Speichern & neu“, beide über Strg+Enter.
        await Pilot.MissingAddressScenario(services, checks, Pilot.MissingField.Street, Pilot.Trigger.SaveButton);
        await Pilot.MissingAddressScenario(services, checks, Pilot.MissingField.Housenumber, Pilot.Trigger.SaveAndNewButton);
        await Pilot.MissingAddressScenario(services, checks, Pilot.MissingField.Street, Pilot.Trigger.CtrlEnterHotKey);
        await Pilot.MissingAddressScenario(services, checks, Pilot.MissingField.Housenumber, Pilot.Trigger.CtrlEnterHotKey);

        // AC1 + AC3: gültige Abholung mit zwei Bäumen, danach Solltour und Gegentour über neuen Kontext.
        var pickupId = await Pilot.ValidPickupScenario(services, checks);
        if (pickupId is not null) pickupIds.Add(pickupId);
    });
}

checks.That("AC3", "Beide Durchläufe haben je eine eigene Abholung erzeugt", pickupIds.Count == 2 && pickupIds.Distinct().Count() == 2,
    $"Abhol-IDs: [{string.Join(", ", pickupIds)}]");

// Beispiele E1 bis E5 und die Regeln der Erfassung, auf einem eigenen frischen Bestand.
await Store.Run(checks, "Erfassung: E1 bis E5, P1-K2, P1-K3", async (services, _) =>
{
    await Stock.SeedMasterData(services);
    await Capture.E2_MissingStreetOnSave(services, checks);
    await Capture.E3_MissingHousenumberOnCtrlEnter(services, checks);
    await Capture.E1_SaveReportsTour(services, checks);
    await Capture.E5_SaveWarnsWithoutTour(services, checks);
    await Capture.E4_SaveAndNewKeepsDateAndPoint(services, checks);
    await Capture.PrefillOnOpen(services, checks);
    await Capture.CtrlEnterSavesWithUntouchedAmount(services, checks);
    await Capture.FormRules(services, checks);
    await Capture.SaveGuards(services, checks);
    await Capture.SessionList(services, checks);
    await Capture.TourAssignedWhileFormIsOpen(services, checks);
});

// Beispiele E6 und E7 und die Regeln der Liste, auf einem eigenen frischen Bestand.
await Store.Run(checks, "Liste: E6, E7, P1-K4", async (services, _) =>
{
    await Stock.SeedMasterData(services);
    await Listing.SeasonStart(services, checks);
    await Stock.SeedThreePickups(services);
    await Listing.E6_SearchFindsOneRow(services, checks);
    await Listing.E7_SearchWithoutHit(services, checks);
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

Frame.ProtectedRoutesAndSources(checks);
Rules.Selection(checks);
Rules.FormModel(checks);
Rules.ExportContract(checks);
Rules.Stylesheet(checks);
await CollectionExamples.Run(checks);
await RegistrationPointExamples.Run(checks, mailbox);
Mail.NoFlowSentMail(checks, mailbox);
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

    public static async Task Run(Checks checks, string title, Func<IServiceProvider, bool, Task> body)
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
            }
            await body(services, databaseWasNew);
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

    private static ServiceProvider BuildServices(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // Testkonfiguration nach G5: Die Mail-Einstellungen der App (Abschnitt „Smtp“) zeigen auf das Test-Postfach.
        var mailbox = Mailbox ?? throw new InvalidOperationException("Das Test-Postfach fehlt.");
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(mailbox.AppSettings()).Build());
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)));
        services.AddScoped<ApplicationDbService>();
        services.AddScoped<WorkspaceSession>();
        services.AddRadzenComponents();
        services.AddHotKeys2();
        services.AddHttpClient();
        services.AddScoped<SecurityService>();
        // Browserdienste ersetzen.
        services.AddScoped<PilotJsRuntime>();
        services.AddScoped<IJSRuntime>(sp => sp.GetRequiredService<PilotJsRuntime>());
        services.AddScoped<PilotNavigationManager>();
        services.AddScoped<NavigationManager>(sp => sp.GetRequiredService<PilotNavigationManager>());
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
        checks.That("AC3", $"Durchlauf {run}: Store startet ohne Abholungen, Straßen, Touren und Annahmestellen", existing == 0, $"vorhandene Einträge={existing}");

        db.RegistrationPoints.Add(new RegistrationPointEntity { Id = Synthetic.RegistrationPointId, Name = Synthetic.RegistrationPointName, Address = "Testweg 1" });
        db.CollectionTours.Add(new CollectionTourEntity { Id = Synthetic.TargetTourId, Name = Synthetic.TargetTourName });
        db.CollectionTours.Add(new CollectionTourEntity { Id = Synthetic.OtherTourId, Name = Synthetic.OtherTourName });
        await db.SaveChangesAsync();
    }

    /// <summary>Legt eine Straße über Straßen -> Add (AddStreet) an und prüft die gespeicherte Tourzuordnung.</summary>
    public static async Task CreateStreetThroughForm(IServiceProvider services, Checks checks, string streetName, string tourName, string tourId)
    {
        var name = $"Einrichtung Straße {streetName} mit Sammlungstour {tourName}";
        await using (var session = await UiSession.Start<Streets>(services, "streets"))
        {
            await session.OpenRadzenDialog<AddStreet>("Add");
            await session.ChangeInDialog<AddStreet>("ZipCode", "99999");
            await session.ChangeInDialog<AddStreet>("City", Synthetic.City);
            await session.ChangeInDialog<AddStreet>("District", "Pilot");
            await session.ChangeInDialog<AddStreet>("Name", streetName);
            await session.SelectDropDownItem<AddStreet>("CollectionTourId", tourName);
            await session.SubmitRadzenDialog<AddStreet>("Speichern");

            checks.That("AC3", $"{name}: Dialog schließt nach dem Speichern", !session.DialogOpen<AddStreet>() && session.ClosedResults.Count == 1 && session.ClosedResults[0] is Street,
                $"offen={session.DialogOpen<AddStreet>()}, Ergebnisse={session.ClosedResults.Count}");
            checks.That("AC3", $"{name}: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
        }

        var street = await Store.Query(services, db => db.Streets.AsNoTracking().SingleOrDefaultAsync(s => s.Name == streetName));
        checks.That("AC3", $"{name}: Gespeicherte Straße ist der gewählten Sammlungstour zugeordnet", street?.CollectionTourId == tourId,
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

        checks.That("AC2", $"{name}: Feldmeldung nennt die fehlende Angabe", session.ErrorAt(field) == message, $"Meldung an {field}: {session.ErrorAt(field) ?? "keine"}");
        checks.That("AC2", $"{name}: Keine Meldung an der ausgefüllten Adressangabe", session.ErrorAt(otherField) is null, $"Meldung an {otherField}: {session.ErrorAt(otherField)}");
        checks.That("AC2", $"{name}: Beschriftung gehört zum leeren Adressfeld", session.LabelOf($"f-{field}") == label, $"Beschriftung von f-{field}: {session.LabelOf($"f-{field}") ?? "keine"}");
        checks.That("AC2", $"{name}: Alle Pflichtfeldmeldungen auf Deutsch", session.VisibleErrors().Count > 0 && session.VisibleErrors().All(t => t.StartsWith("Bitte ")),
            $"[{string.Join(", ", session.VisibleErrors())}]");
        checks.That("AC2", $"{name}: Keine Fehlermeldung zur Erstellung", session.Tree().ById("save-error") is null, "Fehlerhinweis sichtbar");
        // Früher „Dialog bleibt offen“: Die Seite bleibt stehen und navigiert nicht.
        checks.That("AC2", $"{name}: Seite bleibt, keine Navigation", session.PageShown<AddRegistration>() && session.Nav.Navigations.Count == 0,
            $"Seite offen={session.PageShown<AddRegistration>()}, Navigationen=[{string.Join(", ", session.Nav.Navigations.Select(n => n.Uri))}]");
        // Früher „Kein weiterer Dialog öffnet sich“: Die Seite öffnet gar keinen Dialog.
        checks.That("AC2", $"{name}: Kein Dialog öffnet sich", session.OpenedDialogs.Count == 0, $"geöffnete Dialoge={session.OpenedDialogs.Count}");

        // Übrige Eingaben bleiben erhalten (an der Formulargrenze, also in den gerenderten Feldern).
        checks.That("AC2", $"{name}: Annahmestelle bleibt erhalten", session.ChosenText("RegistrationPointId") == Synthetic.RegistrationPointName, session.ChosenText("RegistrationPointId"));
        checks.That("AC2", $"{name}: Name bleibt erhalten", session.Value("Customer") == Synthetic.Customer, session.Value("Customer"));
        checks.That("AC2", $"{name}: Zusatz bleibt erhalten", session.Value("HousenumberPostfix") == Synthetic.HousenumberPostfix, session.Value("HousenumberPostfix"));
        checks.That("AC2", $"{name}: Baumanzahl bleibt erhalten", session.Value("TreeCount") == Synthetic.TreeCount.ToString(), session.Value("TreeCount"));
        checks.That("AC2", $"{name}: Betrag bleibt erhalten", session.Value("Donation") == Synthetic.Donation, session.Value("Donation"));
        if (missing == MissingField.Street)
            checks.That("AC2", $"{name}: Hausnummer bleibt erhalten", session.Value("Housenumber") == Synthetic.Housenumber.ToString(), session.Value("Housenumber"));
        else
            checks.That("AC2", $"{name}: Straße bleibt erhalten", session.ChosenText("StreetId").StartsWith(Synthetic.TargetStreetName), session.ChosenText("StreetId"));

        // Neuer Datenkontext: Datenbank und beide Touren bleiben leer.
        var count = await Store.PickupCount(services);
        checks.That("AC2", $"{name}: Keine Abholung gespeichert", count == 0, $"Abholungen={count}");
        foreach (var tourId in new[] { Synthetic.TargetTourId, Synthetic.OtherTourId })
        {
            var rows = await TourView.Rows(services, tourId);
            checks.That("AC2", $"{name}: Tour {tourId} bleibt leer", rows.Count == 0, $"Zeilen={rows.Count}");
        }

        checks.That("AC2", $"{name}: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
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

            checks.That("AC1", $"{name}: Keine Fehlermeldung zur Erstellung", session.Tree().ById("save-error") is null && session.VisibleErrors().Count == 0, "Fehlerhinweis sichtbar");
            // Früher „Dialog schließt mit Ergebnis“: Die Seite wechselt zur Liste und übergibt nur die ID.
            checks.That("AC1", $"{name}: Wechsel zur Liste", session.Nav.Navigations.Count == 1 && session.Nav.Navigations[0] == ($"http://localhost/registrations?saved={savedId}", false),
                $"Navigationen=[{string.Join(", ", session.Nav.Navigations)}]");
            await session.Show<Registrations>();
            checks.That("AC1", $"{name}: Erfolgsmeldung", session.StatusLines().FirstOrDefault() == $"Abholung gespeichert: {Synthetic.Customer}, {Synthetic.TargetStreetName} {Synthetic.Housenumber}{Synthetic.HousenumberPostfix}. Sie steht auf {Synthetic.TargetTourName}.",
                $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
            checks.That("AC1", $"{name}: Kein Dialog öffnet sich", session.OpenedDialogs.Count == 0, $"geöffnete Dialoge={session.OpenedDialogs.Count}");
            checks.That("AC1", $"{name}: Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
        }

        // Erneut laden über einen neuen Kontext.
        var targetStreetId = await Store.Query(services, db => db.Streets.Where(s => s.Name == Synthetic.TargetStreetName).Select(s => s.Id).SingleAsync());
        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().ToListAsync());
        checks.That("AC1", $"{name}: Genau eine Abholung gespeichert", stored.Count == 1, $"Abholungen={stored.Count}");
        var row = stored.FirstOrDefault();
        var pickupId = row?.Id;
        checks.That("AC1", $"{name}: Gespeicherte Adresse samt Zusatz und Baumanzahl",
            row is not null && row.StreetId == targetStreetId && row.Housenumber == Synthetic.Housenumber
            && row.HousenumberPostfix == Synthetic.HousenumberPostfix && row.TreeCount == Synthetic.TreeCount
            && row.RegistrationPointId == Synthetic.RegistrationPointId && row.Customer == Synthetic.Customer,
            row is null ? "keine Zeile" : $"{row.StreetId} {row.Housenumber}{row.HousenumberPostfix} Bäume={row.TreeCount}");

        // Beide Touren unabhängig über ihre IDs öffnen (je eigener Scope und Datenkontext).
        var target = await TourView.Rows(services, Synthetic.TargetTourId);
        checks.That("AC1", $"Solltour {Synthetic.TargetTourId} zeigt genau eine Abholung", target.Count == 1, $"Zeilen={target.Count}");
        checks.That("AC1", "Adresse und Anzahl in der Solltour",
            target.Count == 1 && target[0].Address == Synthetic.ExpectedAddress && target[0].Count == Synthetic.TreeCount.ToString(),
            string.Join("; ", target.Select(r => $"Adresse='{r.Address}' Anzahl='{r.Count}'")));
        checks.That("AC3", $"Abhol-ID genau einmal in Solltour {Synthetic.TargetTourId}",
            pickupId is not null && target.Count(r => r.Id == pickupId) == 1, $"Abhol-ID={pickupId ?? "keine"}, IDs=[{string.Join(", ", target.Select(r => r.Id))}]");

        var other = await TourView.Rows(services, Synthetic.OtherTourId);
        checks.That("AC3", $"Gegentour {Synthetic.OtherTourId} zeigt die Abholung nicht",
            other.Count == 0 && other.All(r => r.Address != Synthetic.ExpectedAddress), $"Zeilen={other.Count}");
        checks.That("AC3", $"Abhol-ID keinmal in Gegentour {Synthetic.OtherTourId}",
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
    public static Task<string> AddPickup(IServiceProvider services, string customer, string streetId, uint housenumber, string postfix, int day, uint trees, double amount, string phone = "", string comment = "", string pointId = PointId) =>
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
                Comment = comment,
                CreatedBy = "orga@beispiel.de",
                CreatedAt = created,
                UpdatedAt = created
            });
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Der Bestand der Beispiele E6 und E7.</summary>
    public static async Task SeedThreePickups(IServiceProvider services)
    {
        await AddPickup(services, "Lea Probe", Ahornweg, 3, "", 5, 1, 8, phone: "0151 0000 0003");
        await AddPickup(services, "Erika Beispiel", Ahornweg, 7, "b", 12, 2, 20);
        await AddPickup(services, "Karl Test", Birkenallee, 21, "", 10, 3, 30, phone: "0151 0000 0021");
    }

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

/// <summary>Erfassung auf der Seite „Abholung erfassen“: Beispiele E1 bis E5, P1-K2 und P1-K3.</summary>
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

    public static async Task E1_SaveReportsTour(IServiceProvider services, Checks checks)
    {
        // Gegeben: Testhof, Ahornweg auf Tour Nord, Birkenallee auf Tour Süd, noch keine Abholung.
        var before = await Store.PickupCount(services);
        checks.That("E1", "Gegeben: noch keine Abholung im Bestand", before == 0, $"Abholungen={before}");

        await using var session = await OpenForm(services);
        await Fill(session, "2026-12-12", "Erika Beispiel", "Ahornweg", "7", "b", "2", "20");
        checks.That("P1-K3", "E1: Unter der Straße steht vorab die Tour", session.Tree().ById("tour-hint")?.Text().Trim() == "Kommt auf Tour Nord", session.Tree().ById("tour-hint")?.Text());
        await session.Save(Pilot.Trigger.SaveButton);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().ToListAsync());
        var row = stored.FirstOrDefault();
        checks.That("E1", "Die Datenbank enthält genau diese eine Abholung",
            stored.Count == 1 && row!.Customer == "Erika Beispiel" && row.StreetId == Stock.Ahornweg && row.Housenumber == 7 && row.HousenumberPostfix == "b"
            && row.TreeCount == 2 && row.Donation == 20.0 && row.RegistrationPointId == Stock.PointId && row.RegistrationDate.Date == new DateTime(2026, 12, 12),
            stored.Count != 1 ? $"Abholungen={stored.Count}" : $"{row!.Customer}, {row.StreetId} {row.Housenumber}{row.HousenumberPostfix}, Bäume={row.TreeCount}, Betrag={row.Donation}, Datum={row.RegistrationDate:O}");
        checks.That("P1-K8", "E1: Auditfelder der gespeicherten Abholung sind gesetzt", row is not null && row.CreatedBy == "Anonymous" && row.CreatedAt > DateTime.UtcNow.AddMinutes(-10),
            row is null ? "keine Zeile" : $"CreatedBy={row.CreatedBy}, CreatedAt={row.CreatedAt:O}");

        // Die Seite wechselt zur Liste; in der Adresse steht nur die ID der gespeicherten Abholung.
        checks.That("P1-K3", "E1: Wechsel zur Liste ohne Neuladen, Adresse enthält nur die ID",
            session.Nav.Navigations.Count == 1 && session.Nav.Navigations[0] == ($"http://localhost/registrations?saved={row?.Id}", false),
            $"Navigationen=[{string.Join(", ", session.Nav.Navigations)}]");
        await session.Show<Registrations>();

        var status = session.Tree().ById("status");
        checks.That("E1", "Statusausgabe zeigt die gespeicherte Abholung und ihre Tour",
            session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Erika Beispiel, Ahornweg 7b. Sie steht auf Tour Nord.", $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
        var link = status?.All(n => n.Name == "a").SingleOrDefault();
        checks.That("E1", "Statusausgabe hat den Link „Tour Nord öffnen“ zur heutigen Touransicht",
            link?.Text().Trim() == "Tour Nord öffnen" && session.PathOf(link) == $"/collection-tours/{Stock.NordId}/registrations", $"Link: {link?.Text()} -> {link?.Attr("href")}");
        checks.That("E1", "Statusausgabe steht mit Statusrolle im gemeinsamen Rahmen auf der Liste",
            status?.Attr("role") == "status" && session.PageShown<Registrations>() && session.Tree().Component is MainLayout, $"role={status?.Attr("role")}");
        var highlighted = session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).ToList();
        checks.That("E1", "Die gespeicherte Zeile ist in der Liste markiert",
            highlighted.Count == 1 && highlighted[0].All(n => n.Attr("id") == $"edit-{row?.Id}").Any() && highlighted[0].Text().Contains("Erika Beispiel"), $"markierte Zeilen={highlighted.Count}");
        // Die Touransicht der Sammlung zeigt die Abholung auf Tour Nord und nicht auf Tour Süd.
        var nord = await TourView.Rows(services, Stock.NordId);
        var sued = await TourView.Rows(services, Stock.SuedId);
        checks.That("P1-K3", "E1: Die Abholung steht in der Touransicht von Tour Nord und nicht von Tour Süd",
            nord.Count(r => r.Id == row?.Id) == 1 && sued.All(r => r.Id != row?.Id), $"Nord={nord.Count}, Süd={sued.Count}");
        checks.That("E1", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task E2_MissingStreetOnSave(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Gegeben: Name, Hausnummer 7, Zusatz b, 2 Bäume, Betrag 20 und leere Straße.
        await Fill(session, "2026-12-12", "Erika Beispiel", street: null, "7", "b", "2", "20");
        await session.Save(Pilot.Trigger.SaveButton);

        var street = session.Field("StreetId");
        var described = (street.Attr("aria-describedby") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        checks.That("E2", "Unter „Straße“ steht „Bitte Straße auswählen.“", session.ErrorAt("StreetId") == "Bitte Straße auswählen." && session.LabelOf("f-StreetId") == "Straße",
            $"Meldung: {session.ErrorAt("StreetId") ?? "keine"}, Beschriftung: {session.LabelOf("f-StreetId")}");
        checks.That("E2", "Das Feld ist als ungültig markiert und mit der Meldung verknüpft",
            street.Attr("aria-invalid") == "true" && described.Contains("f-StreetId-err") && session.Tree().ById("f-StreetId-err")?.Text().Trim() == "Bitte Straße auswählen.",
            $"aria-invalid={street.Attr("aria-invalid")}, aria-describedby={street.Attr("aria-describedby")}");
        checks.That("E2", "Alle anderen Eingaben stehen noch da",
            session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName && session.Value("Customer") == "Erika Beispiel"
            && session.Value("Housenumber") == "7" && session.Value("HousenumberPostfix") == "b" && session.Value("TreeCount") == "2" && session.Value("Donation") == "20",
            $"{session.Value("RegistrationDate")} | {session.ChosenText("RegistrationPointId")} | {session.Value("Customer")} | {session.Value("Housenumber")}{session.Value("HousenumberPostfix")} | {session.Value("TreeCount")} | {session.Value("Donation")}");
        var after = await Store.PickupCount(services);
        checks.That("E2", "Es gibt keine neue Abholung und keine Navigation", after == before && session.Nav.Navigations.Count == 0, $"vorher={before}, nachher={after}");

        var summary = session.Tree().ById("err-summary");
        checks.That("P1-K8", "E2: Die Fehlerliste hat die Alarmrolle und nennt Feld und Meldung", summary?.Attr("role") == "alert" && summary.Text().Contains("Straße: Bitte Straße auswählen."), summary?.Text());
        checks.That("P1-K2", "E2: Der Fokus geht nach dem Rendern ins erste fehlerhafte Feld", session.Js.LastFocus == "f-StreetId", $"Fokusziel: {session.Js.LastFocus ?? "keins"}");
        checks.That("P1-K2", "E2: Nur das fehlende Feld ist ungültig markiert", session.Tree().All(n => n.Attr("aria-invalid") == "true").Count() == 1 && session.VisibleErrors().Count == 1,
            $"[{string.Join(", ", session.VisibleErrors())}]");
        checks.That("E2", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task E3_MissingHousenumberOnCtrlEnter(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Gegeben: Straße Ahornweg, leere Hausnummer, sonst gültige Angaben. Nach dem Öffnen steht der Fokus im Feld Name.
        await Fill(session, "2026-12-12", "Erika Beispiel", "Ahornweg", "", "b", "2", "20");
        checks.That("E3", "Gegeben: Der Fokus steht nach dem Öffnen im Feld Name", session.Js.FocusCalls.FirstOrDefault() == "f-Customer", $"Fokusziele: [{string.Join(", ", session.Js.FocusCalls)}]");

        await session.Save(Pilot.Trigger.CtrlEnterHotKey);

        checks.That("E3", "Unter „Hausnummer“ steht „Bitte Hausnummer angeben.“",
            session.ErrorAt("Housenumber") == "Bitte Hausnummer angeben." && session.LabelOf("f-Housenumber") == "Hausnummer" && session.Field("Housenumber").Attr("aria-invalid") == "true",
            $"Meldung: {session.ErrorAt("Housenumber") ?? "keine"}");
        checks.That("E3", "Die Eingaben bleiben",
            session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName && session.Value("Customer") == "Erika Beispiel"
            && session.ChosenText("StreetId").StartsWith("Ahornweg") && session.Value("HousenumberPostfix") == "b" && session.Value("TreeCount") == "2" && session.Value("Donation") == "20",
            $"{session.Value("Customer")} | {session.ChosenText("StreetId")} | {session.Value("HousenumberPostfix")} | {session.Value("TreeCount")} | {session.Value("Donation")}");
        var after = await Store.PickupCount(services);
        checks.That("E3", "Es gibt keine neue Abholung und keine Navigation", after == before && session.Nav.Navigations.Count == 0, $"vorher={before}, nachher={after}");

        var entry = session.CtrlEnterEntry();
        checks.That("P1-K2", "E3: Strg+Enter wirkt in jedem Feld, auch in Zahlen-, Datums- und mehrzeiligen Feldern (keine Ausschlussregel)", entry.Exclude == Exclude.None, $"Exclude={entry.Exclude}");
        checks.That("E3", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task E4_SaveAndNewKeepsDateAndPoint(IServiceProvider services, Checks checks)
    {
        var before = await Store.PickupCount(services);
        await using var session = await OpenForm(services);
        // Gegeben: gültige Abholung „Jonas Muster, Eichenstraße 12“, Anmeldedatum 12.12.2026, Annahmestelle Testhof.
        // 2 Bäume und Betrag 10 sind eingegeben und unterscheiden sich von der Vorbelegung 1 Baum und 3 Euro.
        await Fill(session, "2026-12-12", "Jonas Muster", "Eichenstraße", "12", "", "2", "10");
        checks.That("E4", "Gegeben: Im Formular stehen die eingegebenen Werte 2 Bäume und Betrag 10",
            session.Value("TreeCount") == "2" && session.Value("Donation") == "10", $"Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}'");
        await session.Save(Pilot.Trigger.SaveAndNewButton);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().Where(r => r.Customer == "Jonas Muster").ToListAsync());
        var after = await Store.PickupCount(services);
        checks.That("E4", "Die Abholung ist gespeichert, mit den eingegebenen 2 Bäumen und Betrag 10",
            after == before + 1 && stored.Count == 1 && stored[0].StreetId == Stock.Eichenstrasse && stored[0].Housenumber == 12 && stored[0].TreeCount == 2 && stored[0].Donation == 10.0
            && stored[0].RegistrationDate.Date == new DateTime(2026, 12, 12),
            $"vorher={before}, nachher={after}, Jonas Muster={stored.Count}, Bäume={stored.FirstOrDefault()?.TreeCount}, Betrag={stored.FirstOrDefault()?.Donation}");
        checks.That("E4", "Das Formular bleibt offen mit Anmeldedatum 12.12.2026 und Annahmestelle Testhof",
            session.PageShown<AddRegistration>() && session.Nav.Navigations.Count == 0 && session.Value("RegistrationDate") == "2026-12-12" && session.ChosenText("RegistrationPointId") == Stock.PointName,
            $"Datum={session.Value("RegistrationDate")}, Annahmestelle={session.ChosenText("RegistrationPointId")}, Navigationen={session.Nav.Navigations.Count}");
        checks.That("E4", "Name, Straße und Hausnummer sind leer",
            session.Value("Customer") == "" && session.Value("StreetId") == "" && session.Value("Housenumber") == "",
            $"Name='{session.Value("Customer")}' Straße='{session.Value("StreetId")}' Hausnummer='{session.Value("Housenumber")}'");
        checks.That("E4", "Anzahl Bäume steht auf 1 und Betrag auf 3",
            session.Value("TreeCount") == "1" && session.Value("Donation") == "3", $"Bäume='{session.Value("TreeCount")}' Betrag='{session.Value("Donation")}'");
        checks.That("E4", "Die Statusausgabe auf dem offenen Formular nennt die gespeicherte Abholung",
            session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Jonas Muster, Eichenstraße 12. Sie steht auf Tour Nord." && session.Tree().ById("status")?.Attr("role") == "status",
            $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
        checks.That("P1-K3", "E4: Der Fokus steht nach „Speichern & neu“ im Namen, Zusatz und Kontaktfelder sind leer",
            session.Js.LastFocus == "f-Customer" && session.Value("HousenumberPostfix") == "" && session.Value("Phone") == "" && session.Value("Mail") == "" && session.Value("Comment") == "",
            $"Fokusziel: {session.Js.LastFocus ?? "keins"}");
        checks.That("E4", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task E5_SaveWarnsWithoutTour(IServiceProvider services, Checks checks)
    {
        // Gegeben: Lindenstraße ohne Sammeltour; das Paket für Straßen ist noch nicht umgesetzt.
        var linden = await Store.Query(services, db => db.Streets.AsNoTracking().SingleAsync(s => s.Id == Stock.Lindenstrasse));
        checks.That("E5", "Gegeben: Die Lindenstraße hat keine Sammeltour", linden.CollectionTourId is null, $"CollectionTourId={linden.CollectionTourId}");

        await using var session = await OpenForm(services);
        await Fill(session, "2026-12-12", "Otto Ohnetour", "Lindenstraße", "4", "", "1", "10");
        checks.That("P1-K3", "E5: Unter der Straße warnt die Vorschau vor der fehlenden Tour",
            session.Tree().ById("tour-hint")?.Text().Trim() == "Lindenstraße gehört noch zu keiner Sammeltour. Speichern geht trotzdem.", session.Tree().ById("tour-hint")?.Text());
        await session.Save(Pilot.Trigger.SaveButton);

        var stored = await Store.Query(services, db => db.Registrations.AsNoTracking().Where(r => r.Customer == "Otto Ohnetour").ToListAsync());
        checks.That("E5", "Die Abholung ist gespeichert",
            stored.Count == 1 && stored[0].StreetId == Stock.Lindenstrasse && stored[0].Housenumber == 4 && stored[0].TreeCount == 1 && stored[0].Donation == 10.0, $"Otto Ohnetour={stored.Count}");
        var id = stored.FirstOrDefault()?.Id;

        await session.Show<Registrations>();
        var status = session.Tree().ById("status");
        checks.That("E5", "Statusausgabe warnt vor der fehlenden Sammeltour",
            session.StatusLines().FirstOrDefault() == "Abholung gespeichert: Otto Ohnetour, Lindenstraße 4. Achtung: Lindenstraße gehört noch zu keiner Sammeltour." && status?.Attr("role") == "status",
            $"Statusausgabe: [{string.Join(" | ", session.StatusLines())}]");
        var link = status?.All(n => n.Name == "a").SingleOrDefault();
        checks.That("E5", "Der Link „Straße einer Tour zuordnen“ führt zur heutigen Straßenseite „/streets“",
            link?.Text().Trim() == "Straße einer Tour zuordnen" && session.PathOf(link) == "/streets", $"Link: {link?.Text()} -> {link?.Attr("href")}");
        var highlighted = session.Tree().All(n => n.Name == "tr" && n.HasClass("hl")).ToList();
        checks.That("P1-K3", "E5: Die gespeicherte Zeile ist markiert und zeigt „keine Tour“", highlighted.Count == 1 && highlighted[0].Text().Contains("Otto Ohnetour") && highlighted[0].Text().Contains("keine Tour"),
            $"markierte Zeilen={highlighted.Count}");

        var nord = await TourView.Rows(services, Stock.NordId);
        var sued = await TourView.Rows(services, Stock.SuedId);
        checks.That("E5", "Weder Tour Nord noch Tour Süd zeigt die Abholung", id is not null && nord.All(r => r.Id != id) && sued.All(r => r.Id != id),
            $"Nord=[{string.Join(", ", nord.Select(r => r.Address))}], Süd=[{string.Join(", ", sued.Select(r => r.Address))}]");
        checks.That("E5", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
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

/// <summary>Abholungsliste: Beispiele E6 und E7 und P1-K4.</summary>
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
            && session.Tree().All(n => n.Name == "table").Count() == 0 && Count(session) is null && session.Errors.Count == 0, $"{empty?.Text()} {session.ErrorText}");
    }

    public static async Task E6_SearchFindsOneRow(IServiceProvider services, Checks checks)
    {
        // Gegeben: „Lea Probe, Ahornweg 3“, „Erika Beispiel, Ahornweg 7b“ und „Karl Test, Birkenallee 21“.
        await using var session = await OpenList(services);
        var given = Names(session);
        checks.That("E6", "Gegeben: drei Abholungen, ohne Suche steht „3 Abholungen“ über der Liste",
            given.Order().SequenceEqual(["Erika Beispiel", "Karl Test", "Lea Probe"]) && Count(session) == "3 Abholungen", $"[{string.Join(", ", given)}] {Count(session)}");

        await Search(session, "Ahornweg 7");

        var rows = session.Tree().All(n => n.Name == "tbody").SelectMany(b => b.All(n => n.Name == "tr")).ToList();
        var edit = rows.FirstOrDefault()?.All(n => n.Name == "button" && n.Text().Trim() == "Bearbeiten").SingleOrDefault();
        checks.That("E6", "Die Liste zeigt genau eine Zeile „Erika Beispiel“ mit „Bearbeiten“",
            rows.Count == 1 && Names(session).SequenceEqual(["Erika Beispiel"]) && rows[0].Text().Contains("Ahornweg 7b") && edit is not null && edit.Events.ContainsKey("onclick"),
            $"Zeilen=[{string.Join(", ", Names(session))}]");
        checks.That("E6", "Darüber steht „1 von 3 Abholungen“", Count(session) == "1 von 3 Abholungen", Count(session));
        checks.That("P1-K4", "E6: Suchtext steht nicht in der Adresse der Seite", session.Nav.Navigations.Count == 0 && !session.Nav.Uri.Contains("Ahornweg"), session.Nav.Uri);
        checks.That("E6", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
    }

    public static async Task E7_SearchWithoutHit(IServiceProvider services, Checks checks)
    {
        await using var session = await OpenList(services);
        await Search(session, "Zypressenhain");

        var tree = session.Tree();
        var empty = tree.All(n => n.HasClass("ctm-empty")).SingleOrDefault();
        var reset = tree.All(n => n.Name == "button" && n.Text().Trim() == "Suche zurücksetzen").ToList();
        checks.That("E7", "Statt der Tabelle steht „Keine Abholung gefunden“",
            tree.All(n => n.Name == "table").Count() == 0 && empty is not null && empty.All(n => n.Name == "h2").Single().Text().Trim() == "Keine Abholung gefunden" && empty.Text().Contains("„Zypressenhain“"),
            empty?.Text() ?? "kein Leerzustand");
        checks.That("E7", "Die Schaltfläche „Suche zurücksetzen“ steht im Leerzustand", reset.Count == 1 && empty is not null && empty.All(n => n == reset[0]).Any() && reset[0].HasClass("ctm-btn"),
            $"Schaltflächen={reset.Count}");
        checks.That("P1-K4", "E7: Über dem Leerzustand steht „0 von 3 Abholungen“", Count(session) == "0 von 3 Abholungen", Count(session));

        await session.Click(reset[0]);
        checks.That("E7", "Nach „Suche zurücksetzen“ zeigt die Liste wieder alle drei Abholungen",
            Names(session).Count == 3 && Count(session) == "3 Abholungen" && session.Value("q") == "" && session.Tree().All(n => n.HasClass("ctm-empty")).Count() == 0,
            $"[{string.Join(", ", Names(session))}] {Count(session)}");
        checks.That("E7", "Keine Renderfehler", session.Errors.Count == 0, session.ErrorText);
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

        checks.That("P1-K8", "Jede Schaltfläche des Rahmens und der neuen Seiten nutzt eine Klasse mit Mindesthöhe (Konto-Einträge über die Regel des Konto-Menüs)", unstyled.Count == 0 && used.Count >= 7, string.Join(" | ", unstyled));
        var small = Rules.ButtonClassesBelow44(used);
        checks.That("P1-K8", $"Alle {used.Count} verwendeten Schaltflächen-Klassen (z. B. „ctm-btn danger small“) sind mindestens 44 Pixel hoch", small.Count == 0 && used.Contains("ctm-btn danger small"), string.Join(" | ", small));
        checks.That("P1-K8", "Auch die Textschaltflächen der Fehlerliste und „Suche zurücksetzen“ über den Treffern sind mindestens 44 Pixel hoch",
            used.Contains("ctm-link-btn") && Rules.ButtonClassesBelow44(["ctm-link-btn"]).Count == 0 && textButtons.Contains("Suche zurücksetzen") && textButtons.Any(t => t.StartsWith("Straße: ")),
            $"{string.Join(" | ", Rules.ButtonClassesBelow44(["ctm-link-btn"]))} [{string.Join(" | ", textButtons)}]");
        checks.That("P1-K8", "Kein positives tabindex im Rahmen und auf den neuen Seiten", tabIndexes.Count == 0, string.Join(", ", tabIndexes));
    }

    /// <summary>Zugriffsschutz und Themenwechsel: per Reflexion und Quelltext, weil der Test Router und App.razor nicht rendert.</summary>
    public static void ProtectedRoutesAndSources(Checks checks)
    {
        var pages = typeof(MainLayout).Assembly.GetTypes()
            .Select(t => (Type: t, Routes: t.GetCustomAttributes<RouteAttribute>().Select(r => r.Template).ToList()))
            .Where(p => p.Routes.Count > 0).ToList();
        var open = pages.Where(p => !p.Type.GetCustomAttributes<AuthorizeAttribute>().Any()).SelectMany(p => p.Routes).Order(StringComparer.Ordinal).ToList();
        checks.That("P1-K1", "Jede Seite mit Route außer /login und /unauthorized trägt das Authorize-Attribut, auch „Mehr“",
            open.SequenceEqual(["/login", "/unauthorized"]) && typeof(More).GetCustomAttributes<AuthorizeAttribute>().Any(), string.Join(", ", open));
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
        // Das eigene Radzen-Thema gilt nur auf Seiten mit dem Arbeitsrahmen; alle anderen Regeln beginnen mit einer Klasse des Rahmens.
        const string ThemeScope = ":root:has(.ctm-app)";
        var unscoped = rules.Concat(phoneRules).Where(r => r.Selector != ThemeScope && !r.Selector.Split(',').All(s => s.Trim().StartsWith(".ctm-"))).Select(r => r.Selector).ToList();
        checks.That("P1-K8", "Stylesheet: Die projektspezifischen Regeln sind auf den Rahmen begrenzt, die Anmeldung behält das Grundthema",
            phone.Success && unscoped.Count == 0 && Body(rules, ThemeScope).Contains("--rz-primary: #0f5c46"), string.Join(" | ", unscoped));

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
        checks.That("P1-K8", "Stylesheet: Systemschrift in 16 Pixel, gleich breite Ziffern in Zahlenspalten und Feldern",
            Body(rules, ".ctm-app").Contains("font-size: 16px") && Body(rules, ":root:has(.ctm-app)").Contains("--rz-text-font-family: system-ui") && Body(rules, ".ctm-table .num").Contains("tabular-nums"), Body(rules, ".ctm-table .num"));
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

    public sealed record Message(string From, IReadOnlyList<string> To, string Data);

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
            (E11_DetailPdf, nameof(E11_DetailPdf)), (E12_EmptyCsv, nameof(E12_EmptyCsv)),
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
            PreviewMatches(export, rows) && export.File.FileDownloadName == "sammeltouren.csv");

        await using var scope = services.CreateAsyncScope();
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        controller.Request.QueryString = QueryString.Create(new Dictionary<string, string?>
        {
            ["$orderBy"] = "Name desc",
            ["$top"] = "1"
        });
        var legacy = await controller.ExportCollectionToursToCSV(fileName: "touren-probe");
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
            && export.File.FileDownloadName == "sammeltouren.xlsx");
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
            PreviewMatches(export, rows) && export.File.FileDownloadName == "sammeltour-tour-nord.csv");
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
        var rows = ReadExcel(export.File);
        checks.That("P2-E10", nameof(E10_DetailExcel), string.Join(",", rows[0].Select(cell => cell.Value)) == DetailHeader && rows.Count == 3
            && rows.All(row => row.Length == 7) && (rows[1][2].Value, rows[1][5].Value) == ("Lea Probe", Phone)
            && (rows[2][2].Value, rows[2][6].Value) == ("Jonas Muster", Mail)
            && rows.Skip(1).All(row => row[3] == ("1", true)));
        checks.That("P2-K3", "Vorschau des Tourdetails entspricht der Excel-Datei",
            PreviewMatches(export, rows.Select(row => row.Select(cell => cell.Value).ToArray()).ToList())
            && export.File.FileDownloadName == "sammeltour-tour-nord.xlsx");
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
            && export.Name == "sammeltour-tour-nord.pdf" && !export.Preview.Contains(Phone) && !export.Preview.Contains(Mail), export.Preview);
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
            previewName == "sammeltour-tour-sued.pdf" && emptyPdf.FileDownloadName == previewName, previewName);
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
        builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme);
        builder.Services.AddAuthorization();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
        builder.Services.AddScoped<ApplicationDbService>();
        builder.Services.AddScoped<ExportService>();
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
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
                    anonymous.StatusCode is StatusCodes.Status302Found or StatusCodes.Status401Unauthorized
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
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        return await (Task<FileStreamResult>)method.Invoke(controller, parameters)!;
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
/// unter den Kennungen P3-K3, P3-K6 und P3-E6; im Nachweis der CI steht das Beispiel unter „E6“.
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
            (E6_NewPointIsOfferedInCapture, "E6"), (ListShowsPointsInGermanOrder, "Liste, P3-K3"),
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
            csv.FileDownloadName == "RegistrationPoints.csv" && string.Join(",", csvRows[0]) == ExportHeader && csvRows.Count == 3 && csvRows.All(row => row.Length == 7)
            && csvRows.Skip(1).Select(row => (row[0], row[1], row[2])).SequenceEqual([(BahnhofId, Bahnhof, BahnhofAddress), (Stock.PointId, Stock.PointName, TesthofAddress)]),
            Shown(csvRows.Select(row => string.Join(";", row))));
        var excel = await Download(services, targets[1]);
        var excelRows = CollectionExamples.ReadExcel(excel).Select(row => row.Select(cell => cell.Value).ToArray()).ToList();
        checks.That("P3-K6", "Die Excel-Datei hinter dem Link enthält dieselben Spalten und Zeilen in derselben Reihenfolge",
            excel.FileDownloadName == "RegistrationPoints.xlsx" && string.Join(",", excelRows[0]) == ExportHeader && excelRows.Count == 3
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
            return file.FileDownloadName == "RegistrationPoints.csv" && string.Join(",", rows[0]) == ExportHeader ? rows.Skip(1).Select(row => row[0]).ToList() : ["unerwartete Datei"];
        }
        async Task<List<string>> ExcelIds()
        {
            var file = await Download(services, Targets()[1]);
            var rows = CollectionExamples.ReadExcel(file).Select(row => row.Select(cell => cell.Value).ToArray()).ToList();
            return file.FileDownloadName == "RegistrationPoints.xlsx" && string.Join(",", rows[0]) == ExportHeader ? rows.Skip(1).Select(row => row[0]).ToList() : ["unerwartete Datei"];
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
        var controller = new ExportController(scope.ServiceProvider.GetRequiredService<ApplicationDbService>(), new ExportService())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() }
        };
        controller.Request.QueryString = new QueryString(parts.Length > 1 ? $"?{parts[1]}" : string.Empty);
        return await (Task<FileStreamResult>)method.Invoke(controller, [address.Groups[2].Value])!;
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
        var request = new HttpRequestFeature { Method = "GET", Scheme = "https", Path = path };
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
    private DialogOptions? _lastDialogOptions;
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
            _lastDialogOptions = options;
        };
        dialogs.OnClose += result => ClosedResults.Add(result);
    }

    public static async Task<UiSession> Start<TPage>(IServiceProvider services, string address, bool signedIn = false) where TPage : IComponent
    {
        var session = new UiSession(services.CreateAsyncScope());
        session.Nav.Place(address);
        session.Nav.Navigations.Clear();
        if (signedIn)
        {
            // Angemeldeter Principal ohne NameIdentifier: Der Dienst ruft dann kein Benutzerkonto über HTTP ab.
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "orga@beispiel.de")], "Pilot"));
            await session._scope.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
        }
        session._rootId = await session._renderer.RenderRoot<MainLayout>(session.BodyOf(typeof(TPage)));
        return session;
    }

    /// <summary>Zeigt nach einer Navigation die Zielseite in derselben Sitzung, wie es sonst der Router tut.</summary>
    public async Task Show<TPage>() where TPage : IComponent
    {
        await _renderer.SetParameters(_rootId, BodyOf(typeof(TPage)));
    }

    private Dictionary<string, object?> BodyOf(Type page)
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
                if (route is not null)
                {
                    foreach (var (part, segment) in route.Zip(segments))
                        if (part.StartsWith('{')) builder.AddAttribute(1, part.Trim('{', '}'), Uri.UnescapeDataString(segment));
                }
                builder.CloseComponent();
            })
        };
    }

    public async Task Follow<TPage>(Node link) where TPage : IComponent
    {
        Nav.NavigateTo(link.Attr("href") ?? throw new InvalidOperationException("Linkziel fehlt."));
        await Show<TPage>();
    }

    public Node Tree() => _renderer.Tree(_rootId).GetAwaiter().GetResult();
    public Node PageNode<T>() => Tree().All(n => n.Component is T).Single();
    public bool PageShown<T>() => Tree().All(n => n.Component is T).Any();
    public Task WaitFor(Func<bool> condition, string what) => _renderer.WaitFor(condition, what);
    public Task Dispatch(Node node, string eventName, EventArgs args) => _renderer.Dispatch(node, eventName, args);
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
        if (_lastDialogOptions?.CloseDialogOnEsc != true) return false;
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
    // Jede dieser IDs braucht mindestens eine Prüfung, sonst endet der Lauf mit Fehler.
    private static readonly string[] RequiredIds = ["E1", "E2", "E3", "E4", "E5", "E6", "E7", "P1-K1", "P1-K2", "P1-K3", "P1-K4", "P1-K8", "AC1", "AC2", "AC3",
        "P2-K1", "P2-K2", "P2-K3", "P2-K4", "P2-K5",
        "P2-E1", "P2-E2", "P2-E3", "P2-E4", "P2-E5", "P2-E6", "P2-E7", "P2-E8", "P2-E9", "P2-E10", "P2-E11", "P2-E12",
        "P3-K3", "P3-K6", "P3-E6"];

    private readonly List<(string Id, string Check, bool Ok, string Detail)> _results = [];

    public void That(string id, string check, bool ok, string? detail = null)
    {
        _results.Add((id, check, ok, detail ?? string.Empty));
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} [{id}] {check}{(ok ? string.Empty : $" -- {detail}")}");
    }

    public void Fail(string id, string detail) => That(id, "Durchlauf", false, detail);

    public int Report()
    {
        foreach (var id in RequiredIds.Where(id => _results.All(r => r.Id != id)))
            That(id, "Mindestens eine Prüfung für diese ID", false, "keine Prüfung gelaufen");

        var failed = _results.Count(r => !r.Ok);
        var perId = string.Join(", ", RequiredIds.Select(id => $"{id}: {_results.Count(r => r.Id == id)}"));
        Console.WriteLine($"Prüfungen je ID: {perId}");
        Console.WriteLine(failed == 0
            ? $"CTM-Durchlauf grün: {_results.Count} Prüfungen."
            : $"CTM-Durchlauf rot: {failed} von {_results.Count} Prüfungen abweichend.");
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
    /// Kriterium im Nachweis. Die Beispiele heißen in jedem Paket E1, E2, …: Die des Pakets P3 (Issue #18) stehen
    /// unter ihrem Namen aus der Spezifikation, die aus P1 und P2 behalten die Kennung ihres Pakets.
    /// </summary>
    private static string EvidenceCriterion(string id) =>
        id.StartsWith("P3-E", StringComparison.Ordinal) ? id[3..] : id.StartsWith('E') ? $"P1-{id}" : id;

    /// <summary>Die Einträge des Nachweises: je Kennung des Laufs ein Kriterium mit eigener Datei und den Zeilen seiner Prüfungen.</summary>
    private List<(string Id, string Criterion, string File, List<string> Lines)> EvidenceItems() =>
        _results.GroupBy(result => result.Id).Select(group =>
        {
            var criterion = EvidenceCriterion(group.Key);
            var id = criterion.ToLowerInvariant();
            return (id, criterion, id + ".log", group.Select(result => $"PASS [{criterion}] {result.Check}").ToList());
        }).ToList();

    /// <summary>
    /// Belegt im Lauf selbst, auch ohne die Umgebungsvariablen der CI, was der Nachweis welchem Kriterium zuordnet:
    /// „E6“ weist allein den Test des Pakets P3 aus, die gleichnamigen Beispiele aus P1 und P2 bleiben getrennt.
    /// </summary>
    public void EvidenceKeepsExamplesApart()
    {
        var items = EvidenceItems();
        List<string> Lines(string runId, string criterion) => _results.Where(result => result.Id == runId).Select(result => $"PASS [{criterion}] {result.Check}").ToList();
        bool Holds(string runId, string criterion) =>
            items.Where(item => item.Criterion == criterion).ToList() is [var entry] && entry.Lines.Count > 0 && entry.Lines.SequenceEqual(Lines(runId, criterion))
            && entry.Id == criterion.ToLowerInvariant() && entry.File == criterion.ToLowerInvariant() + ".log";

        // Die Prüfungen der Zuordnung laufen unter P3-K6, damit unter „E6“ nur die Zeilen des Beispiels selbst stehen.
        var e6 = Holds("P3-E6", "E6");
        var packages = Holds("E6", "P1-E6") && Holds("P2-E6", "P2-E6");
        var bare = items.Where(item => Regex.IsMatch(item.Criterion, @"^E\d+$")).Select(item => item.Criterion).ToList();
        var unique = items.Select(item => item.Id).Distinct().Count() == items.Count
            && items.Select(item => item.File).Distinct(StringComparer.OrdinalIgnoreCase).Count() == items.Count
            && items.Select(item => item.Criterion).Distinct().Count() == items.Count;
        That("P3-K6", "Nachweis: Das Kriterium „E6“ enthält ausschließlich die Zeilen des P3-Tests, in der Datei e6.log", e6,
            string.Join(" | ", items.Where(item => item.Criterion == "E6").SelectMany(item => item.Lines)));
        That("P3-K6", "Nachweis: Die gleichnamigen Beispiele aus P1 und P2 stehen mit ihren eigenen Zeilen unter „P1-E6“ und „P2-E6“; kein anderes Paket belegt eine Kennung ohne Paket",
            packages && bare.SequenceEqual(["E6"]), string.Join(", ", bare));
        That("P3-K6", "Nachweis: Kennung, Kriterium und Dateiname sind je Eintrag eindeutig", unique, string.Join(", ", items.Select(item => $"{item.Id}={item.File}")));
    }
}

/// <summary>Ersetzt den Browser: JavaScript-Aufrufe liefern Standardwerte und werden mitgeschrieben.</summary>
sealed class PilotJsRuntime : IJSRuntime
{
    public List<(string Identifier, object?[] Arguments)> Calls { get; } = [];

    /// <summary>Ziele des Fokushelfers in der Reihenfolge der Aufrufe.</summary>
    public List<string> FocusCalls => Calls.Where(c => c.Identifier == "ctmForm.focus").Select(c => c.Arguments.FirstOrDefault()?.ToString() ?? string.Empty).ToList();
    public string? LastFocus => FocusCalls.LastOrDefault();

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => new(Record<TValue>(identifier, args));
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => new(Record<TValue>(identifier, args));

    private TValue Record<TValue>(string identifier, object?[]? args)
    {
        Calls.Add((identifier, args ?? []));
        // Radzen fragt bei der ersten Darstellung die Größe des Diagramms über JavaScript ab.
        if (identifier == "Radzen.createChart")
            return System.Text.Json.JsonSerializer.Deserialize<TValue>("""{"width": 420, "height": 240}""",
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        return Result<TValue>();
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

    public PilotNavigationManager() => Initialize("http://localhost/", "http://localhost/");

    /// <summary>Setzt die Adresse, als hätte der Nutzer einen Menüpunkt gewählt.</summary>
    public void Place(string relativeAddress)
    {
        Uri = ToAbsoluteUri(relativeAddress).ToString();
        NotifyLocationChanged(isInterceptedLink: true);
    }

    protected override void NavigateToCore(string uri, NavigationOptions options)
    {
        Uri = ToAbsoluteUri(uri).ToString();
        Navigations.Add((Uri, options.ForceLoad));
        NotifyLocationChanged(isInterceptedLink: false);
    }
}

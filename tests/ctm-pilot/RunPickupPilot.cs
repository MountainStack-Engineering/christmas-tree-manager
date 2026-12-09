#:property TargetFramework=net10.0
#:property PublishAot=false
#:property NoWarn=$(NoWarn);BL0006;CS1998
#:project ../../src/ChristmasTreeManager/ChristmasTreeManager.csproj

// CTM-Pilot: Abholung erfassen und auf der Sammlungstour wiederfinden (Issue #9).
//
// Browserloser Durchlauftest gegen das App-Projekt. Er rendert die echten Blazor-Komponenten
// (Anmeldungen -> Neu -> AddRegistration im Radzen-Dialog, RegistrationsForCollectionTour)
// serverseitig, löst die Formularereignisse wie der Browser aus und nutzt die echte
// EF-Core-Speicherung in einer frischen, temporären SQLite-Datenbank mit synthetischen Daten.
// Nur die Browserdienste (JavaScript-Interop, Navigation) sind ersetzt.
//
// Aufruf aus dem Repository-Wurzelverzeichnis:
//   dotnet run --file tests/ctm-pilot/RunPickupPilot.cs
// Exitcode 0 = alle Prüfungen grün, 1 = mindestens eine Abweichung.

using ChristmasTreeManager.Components.Pages;
using ChristmasTreeManager.Configuration;
using ChristmasTreeManager.Data.Application;
using ChristmasTreeManager.Infrastructure;
using ChristmasTreeManager.Models;
using ChristmasTreeManager.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Radzen;
using Radzen.Blazor;
using System.Reflection;
using System.Text.RegularExpressions;
using Toolbelt.Blazor.Extensions.DependencyInjection;
using Toolbelt.Blazor.HotKeys2;

var checks = new Checks();
var pickupIds = new List<string>();

// AC3: Der gesamte Durchlauf läuft zweimal, jedes Mal auf einem neuen, frischen synthetischen Store.
foreach (var run in new[] { 1, 2 })
{
    Console.WriteLine($"--- Durchlauf {run} von 2 auf frischem synthetischem Store ---");
    var workDir = Path.Combine(Path.GetTempPath(), "ctm-pilot-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(workDir);
    var databaseFile = Path.Combine(workDir, "ctm-pilot.db");
    var connectionString = $"Data Source={databaseFile};Pooling=False";

    try
    {
        checks.That("AC3", $"Durchlauf {run}: Store ist neu", !File.Exists(databaseFile), "Datenbankdatei existiert bereits");
        await using var services = Pilot.BuildServices(connectionString);
        await Pilot.CreateDatabaseWithSyntheticData(services, checks, run);
        // Straßen wie in der Anleitung über Straßen -> Add mit gewählter Sammlungstour anlegen.
        await Pilot.CreateStreetThroughForm(services, checks, Synthetic.TargetStreetName, Synthetic.TargetTourName, Synthetic.TargetTourId);
        await Pilot.CreateStreetThroughForm(services, checks, Synthetic.OtherStreetName, Synthetic.OtherTourName, Synthetic.OtherTourId);

        // AC2: fehlende Straße, Speichern-Schaltfläche.
        await Pilot.MissingAddressScenario(services, checks, "AC2", missing: Pilot.MissingField.Street, trigger: Pilot.Trigger.SaveButton);
        // AC2: fehlende Hausnummer, Speichern&Neu-Schaltfläche.
        await Pilot.MissingAddressScenario(services, checks, "AC2", missing: Pilot.MissingField.Housenumber, trigger: Pilot.Trigger.SaveAndNewButton);
        // AC2: fehlende Straße und fehlende Hausnummer, Tastenkürzel Strg+Enter.
        await Pilot.MissingAddressScenario(services, checks, "AC2", missing: Pilot.MissingField.Street, trigger: Pilot.Trigger.CtrlEnterHotKey);
        await Pilot.MissingAddressScenario(services, checks, "AC2", missing: Pilot.MissingField.Housenumber, trigger: Pilot.Trigger.CtrlEnterHotKey);

        // AC1 + AC3: gültige Abholung mit zwei Bäumen, danach Solltour und Gegentour über neuen Kontext.
        var pickupId = await Pilot.ValidPickupScenario(services, checks);
        if (pickupId is not null) pickupIds.Add(pickupId);
    }
    catch (Exception ex)
    {
        checks.Fail("RUN", $"Durchlauf {run}: Unerwarteter Abbruch: {ex}");
    }
    finally
    {
        try { Directory.Delete(workDir, recursive: true); } catch { /* temporäre Dateien best effort */ }
    }
}

checks.That("AC3", "Beide Durchläufe haben je eine eigene Abholung erzeugt", pickupIds.Count == 2 && pickupIds.Distinct().Count() == 2,
    $"Abhol-IDs: [{string.Join(", ", pickupIds)}]");

return checks.Report();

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

    public static string ExpectedAddress => $"{City} | {TargetStreetName} {Housenumber}{HousenumberPostfix}";
}

static class Pilot
{
    public enum MissingField { Street, Housenumber }
    public enum Trigger { SaveButton, SaveAndNewButton, CtrlEnterHotKey }

    public const string StreetMessage = "Bitte Straße auswählen.";
    public const string HousenumberMessage = "Bitte Hausnummer angeben.";
    public const string CreateErrorText = "Anmeldung konnte nicht erstellt werden";

    public static ServiceProvider BuildServices(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlite(connectionString, x => x.MigrationsAssembly(DatabaseProvider.Sqlite.Assembly)));
        services.AddScoped<ApplicationDbService>();
        services.AddRadzenComponents();
        services.AddHotKeys2();
        services.AddHttpClient();
        services.AddScoped<SecurityService>();
        // Browserdienste ersetzen.
        services.AddScoped<IJSRuntime, PilotJsRuntime>();
        services.AddScoped<NavigationManager, PilotNavigationManager>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    public static async Task CreateDatabaseWithSyntheticData(IServiceProvider services, Checks checks, int run)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
        var existing = await db.Registrations.CountAsync() + await db.Streets.CountAsync() + await db.CollectionTours.CountAsync() + await db.RegistrationPoints.CountAsync();
        checks.That("AC3", $"Durchlauf {run}: Store startet ohne Anmeldungen, Straßen, Touren und Annahmestellen", existing == 0, $"vorhandene Einträge={existing}");

        db.RegistrationPoints.Add(new RegistrationPointEntity { Id = Synthetic.RegistrationPointId, Name = Synthetic.RegistrationPointName, Address = "Testweg 1" });
        db.CollectionTours.Add(new CollectionTourEntity { Id = Synthetic.TargetTourId, Name = Synthetic.TargetTourName });
        db.CollectionTours.Add(new CollectionTourEntity { Id = Synthetic.OtherTourId, Name = Synthetic.OtherTourName });
        await db.SaveChangesAsync();
    }

    /// <summary>Legt eine Straße über Straßen -> Add (AddStreet) an und prüft die gespeicherte Tourzuordnung.</summary>
    public static async Task CreateStreetThroughForm(IServiceProvider services, Checks checks, string streetName, string tourName, string tourId)
    {
        var name = $"AC3 Einrichtung Straße {streetName} mit Sammlungstour {tourName}";
        await using (var session = await UiSession.Start<Streets, AddStreet>(services))
        {
            await session.OpenDialog("Add");
            await session.Change("ZipCode", "99999");
            await session.Change("City", Synthetic.City);
            await session.Change("District", "Pilot");
            await session.Change("Name", streetName);
            await session.SelectDropDownItem("CollectionTourId", tourName);
            await session.Submit(Trigger.SaveButton);
            await session.WaitForDialogClosed();

            checks.That(name, "Dialog schließt nach dem Speichern", !session.DialogOpen && session.ClosedResults.Count == 1 && session.ClosedResults[0] is Street,
                $"offen={session.DialogOpen}, Ergebnisse={session.ClosedResults.Count}");
            checks.That(name, "Keine Renderfehler", session.Errors.Count == 0, string.Join(" | ", session.Errors.Select(e => e.Message)));
        }

        await using var scope = services.CreateAsyncScope();
        var street = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Streets.AsNoTracking().SingleOrDefaultAsync(s => s.Name == streetName);
        checks.That(name, "Gespeicherte Straße ist der gewählten Sammlungstour zugeordnet", street?.CollectionTourId == tourId,
            street is null ? "keine Straße" : $"CollectionTourId={street.CollectionTourId ?? "null"}");
    }

    public static async Task MissingAddressScenario(IServiceProvider services, Checks checks, string ac, MissingField missing, Trigger trigger)
    {
        var name = $"{ac} fehlende {(missing == MissingField.Street ? "Straße" : "Hausnummer")} über {trigger}";
        await using var session = await UiSession.Start<Registrations, AddRegistration>(services);
        await session.OpenDialog("Neu");

        await session.SelectDropDownItem("RegistrationPointId", Synthetic.RegistrationPointName);
        await session.Change("Customer", Synthetic.Customer);
        if (missing != MissingField.Street) await session.SelectDropDownItem("StreetId", $"{Synthetic.TargetStreetName} | {Synthetic.City}");
        if (missing != MissingField.Housenumber) await session.Change("Housenumber", Synthetic.Housenumber.ToString());
        await session.Change("HousenumberPostfix", Synthetic.HousenumberPostfix);
        await session.Change("TreeCount", Synthetic.TreeCount.ToString());

        await session.Submit(trigger);

        var tree = session.Tree();
        var (field, message) = missing == MissingField.Street ? ("StreetId", StreetMessage) : ("Housenumber", HousenumberMessage);
        var otherField = missing == MissingField.Street ? "Housenumber" : "StreetId";

        checks.That(name, "Feldmeldung nennt die fehlende Angabe", session.ValidationMessages(field).Contains(message),
            $"Meldungen an {field}: [{string.Join(", ", session.ValidationMessages(field))}]");
        checks.That(name, "Keine Meldung an der ausgefüllten Adressangabe", session.ValidationMessages(otherField).Count == 0,
            $"Meldungen an {otherField}: [{string.Join(", ", session.ValidationMessages(otherField))}]");
        checks.That(name, "Beschriftung gehört zum leeren Adressfeld", session.LabelTarget(missing == MissingField.Street ? "Straße" : "Hausnummer") == field,
            $"label for={session.LabelTarget(missing == MissingField.Street ? "Straße" : "Hausnummer")}");
        checks.That(name, "Alle Pflichtfeldmeldungen auf Deutsch", session.RequiredMessageTexts().All(t => t.StartsWith("Bitte ")),
            $"[{string.Join(", ", session.RequiredMessageTexts())}]");
        checks.That(name, "Keine Fehlermeldung zur Erstellung", !tree.Text().Contains(CreateErrorText), "Fehlerhinweis sichtbar");
        checks.That(name, "Dialog bleibt offen", session.DialogOpen && session.ClosedResults.Count == 0,
            $"offen={session.DialogOpen}, geschlossen={session.ClosedResults.Count}");
        checks.That(name, "Kein weiterer Dialog öffnet sich", session.OpenedDialogs == 1, $"geöffnete Dialoge={session.OpenedDialogs}");

        // Übrige Eingaben bleiben erhalten (an der Formulargrenze, also in den gerenderten Feldern).
        checks.That(name, "Annahmestelle bleibt erhalten", session.DropDownText("RegistrationPointId") == Synthetic.RegistrationPointName, session.DropDownText("RegistrationPointId"));
        checks.That(name, "Name bleibt erhalten", session.InputValue("Customer") == Synthetic.Customer, session.InputValue("Customer"));
        checks.That(name, "Zusatz bleibt erhalten", session.InputValue("HousenumberPostfix") == Synthetic.HousenumberPostfix, session.InputValue("HousenumberPostfix"));
        checks.That(name, "Baumanzahl bleibt erhalten", session.InputValue("TreeCount") == Synthetic.TreeCount.ToString(), session.InputValue("TreeCount"));
        if (missing == MissingField.Street)
            checks.That(name, "Hausnummer bleibt erhalten", session.InputValue("Housenumber") == Synthetic.Housenumber.ToString(), session.InputValue("Housenumber"));
        else
            checks.That(name, "Straße bleibt erhalten", session.DropDownText("StreetId") == $"{Synthetic.TargetStreetName} | {Synthetic.City}", session.DropDownText("StreetId"));

        // Neuer Datenkontext: Datenbank und beide Touren bleiben leer.
        await using (var scope = services.CreateAsyncScope())
        {
            var count = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Registrations.CountAsync();
            checks.That(name, "Keine Anmeldung gespeichert", count == 0, $"Anmeldungen={count}");
        }
        foreach (var tourId in new[] { Synthetic.TargetTourId, Synthetic.OtherTourId })
        {
            var rows = await TourView.Rows(services, tourId);
            checks.That(name, $"Tour {tourId} bleibt leer", rows.Count == 0, $"Zeilen={rows.Count}");
        }

        await session.Cancel();
        checks.That(name, "Keine Renderfehler", session.Errors.Count == 0, string.Join(" | ", session.Errors.Select(e => e.Message)));
    }

    /// <summary>Erfasst die gültige Abholung und liefert ihre gespeicherte ID.</summary>
    public static async Task<string?> ValidPickupScenario(IServiceProvider services, Checks checks)
    {
        string? pickupId;
        const string name = "AC1 gültige Abholung mit zwei Bäumen";
        await using (var session = await UiSession.Start<Registrations, AddRegistration>(services))
        {
            await session.OpenDialog("Neu");
            await session.SelectDropDownItem("RegistrationPointId", Synthetic.RegistrationPointName);
            await session.Change("Customer", Synthetic.Customer);
            await session.SelectDropDownItem("StreetId", $"{Synthetic.TargetStreetName} | {Synthetic.City}");
            await session.Change("Housenumber", Synthetic.Housenumber.ToString());
            await session.Change("HousenumberPostfix", Synthetic.HousenumberPostfix);
            await session.Change("TreeCount", Synthetic.TreeCount.ToString());

            await session.Submit(Trigger.SaveButton);
            await session.WaitForDialogClosed();

            checks.That(name, "Keine Fehlermeldung zur Erstellung", !session.Tree().Text().Contains(CreateErrorText), "Fehlerhinweis sichtbar");
            checks.That(name, "Erfolgsmeldung", session.Notifications.Any(n => n.Severity == NotificationSeverity.Success && n.Summary == "Anmeldung gespeichert!"),
                $"Meldungen: [{string.Join(", ", session.Notifications.Select(n => n.Summary))}]");
            checks.That(name, "Dialog mit Ergebnis geschlossen", !session.DialogOpen && session.ClosedResults.Count == 1 && session.ClosedResults[0] is Registration { ContinueToNew: false },
                $"offen={session.DialogOpen}, Ergebnisse={session.ClosedResults.Count}");
            checks.That(name, "Kein weiterer Dialog öffnet sich", session.OpenedDialogs == 1, $"geöffnete Dialoge={session.OpenedDialogs}");
            checks.That(name, "Keine Renderfehler", session.Errors.Count == 0, string.Join(" | ", session.Errors.Select(e => e.Message)));
        }

        // Erneut laden über einen neuen Kontext.
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var targetStreetId = await db.Streets.Where(s => s.Name == Synthetic.TargetStreetName).Select(s => s.Id).SingleAsync();
            var rows = await db.Registrations.AsNoTracking().ToListAsync();
            checks.That(name, "Genau eine Anmeldung gespeichert", rows.Count == 1, $"Anmeldungen={rows.Count}");
            var row = rows.FirstOrDefault();
            pickupId = row?.Id;
            checks.That(name, "Gespeicherte Adresse samt Zusatz und Baumanzahl",
                row is not null && row.StreetId == targetStreetId && row.Housenumber == Synthetic.Housenumber
                && row.HousenumberPostfix == Synthetic.HousenumberPostfix && row.TreeCount == Synthetic.TreeCount
                && row.RegistrationPointId == Synthetic.RegistrationPointId && row.Customer == Synthetic.Customer,
                row is null ? "keine Zeile" : $"{row.StreetId} {row.Housenumber}{row.HousenumberPostfix} Bäume={row.TreeCount}");
        }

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

        var headers = tree.All(n => n.Name == "th" && n.Attr("role") == "columnheader")
            .Select(th => th.All(c => c.HasClass("rz-column-title-content")).FirstOrDefault()?.Text().Trim() ?? string.Empty)
            .ToList();
        var addressIndex = headers.FindIndex(h => h == "Adresse");
        var countIndex = headers.FindIndex(h => h == "Anzahl");
        if (addressIndex < 0 || countIndex < 0) throw new InvalidOperationException($"Spalten Adresse/Anzahl fehlen: [{string.Join(", ", headers)}]");

        // Die IDs stehen nicht als Spalte in der Ansicht; sie kommen aus den Datensätzen, die das Raster in dieser Reihenfolge rendert.
        var grid = tree.All(n => n.Component is RadzenDataGrid<RegistrationExport>).Select(n => (RadzenDataGrid<RegistrationExport>)n.Component!).Single();
        var items = grid.View.ToList();
        var rows = tree.All(n => n.Name == "tr" && n.HasClass("rz-data-row"))
            .Select(tr => tr.Children.Where(c => c.Name == "td").ToList())
            .ToList();
        if (rows.Count != items.Count) throw new InvalidOperationException($"Gerenderte Zeilen ({rows.Count}) passen nicht zu den Datensätzen ({items.Count}).");
        return rows.Select((cells, i) => new Row(items[i].Id, cells[addressIndex].Text().Trim(), cells[countIndex].Text().Trim())).ToList();
    }
}

/// <summary>Eine Bediensitzung: eine Seite (Anmeldungen oder Straßen) plus Dialog-Host (im MainLayout über RadzenComponents eingebunden).</summary>
sealed class UiSession : IAsyncDisposable
{
    private readonly AsyncServiceScope _scope;
    private readonly PilotRenderer _renderer;
    private readonly Type _dialogType;
    private int _pageId;
    private int _dialogHostId;

    public List<object?> ClosedResults { get; } = [];
    public int OpenedDialogs { get; private set; }
    public IReadOnlyList<NotificationMessage> Notifications => _scope.ServiceProvider.GetRequiredService<NotificationService>().Messages.ToList();

    private UiSession(AsyncServiceScope scope, Type dialogType)
    {
        _scope = scope;
        _dialogType = dialogType;
        _renderer = new PilotRenderer(scope.ServiceProvider);
        var dialogs = scope.ServiceProvider.GetRequiredService<DialogService>();
        dialogs.OnOpen += (_, _, _, _) => OpenedDialogs++;
        dialogs.OnClose += result => ClosedResults.Add(result);
    }

    public static async Task<UiSession> Start<TPage, TDialog>(IServiceProvider services) where TPage : IComponent where TDialog : IComponent
    {
        var session = new UiSession(services.CreateAsyncScope(), typeof(TDialog));
        session._dialogHostId = await session._renderer.RenderRoot<RadzenDialog>([]);
        session._pageId = await session._renderer.RenderRoot<TPage>([]);
        return session;
    }

    public Node Tree() => _renderer.Tree(_dialogHostId).GetAwaiter().GetResult();
    public IReadOnlyList<Exception> Errors => _renderer.Errors;

    public bool DialogOpen => Tree().All(n => _dialogType.IsInstanceOfType(n.Component)).Any();

    private Node Form => Tree().All(n => _dialogType.IsInstanceOfType(n.Component)).SingleOrDefault()
        ?? throw new InvalidOperationException($"Dialog {_dialogType.Name} ist nicht geöffnet.");

    public async Task OpenDialog(string buttonText)
    {
        var page = await _renderer.Tree(_pageId);
        var button = page.All(n => n.IsButton(buttonText)).Single();
        _ = _renderer.Dispatch(button, "onclick", new MouseEventArgs());
        await _renderer.WaitFor(() => DialogOpen, $"Dialog {_dialogType.Name} öffnet sich");
    }

    public async Task Change(string fieldName, string value)
    {
        var input = Form.All(n => n.Name == "input" && n.Attr("name") == fieldName).Single();
        await _renderer.Dispatch(input, "onchange", new ChangeEventArgs { Value = value });
    }

    public async Task SelectDropDownItem(string fieldName, string itemText)
    {
        var dropdown = DropDown(fieldName);
        var component = dropdown.Component!;
        var data = ((System.Collections.IEnumerable)component.GetType().GetProperty("Data")!.GetValue(component)!).Cast<object>().ToList();
        var textProperty = (string)component.GetType().GetProperty("TextProperty")!.GetValue(component)!;
        var item = data.Single(d => d.GetType().GetProperty(textProperty)!.GetValue(d)?.ToString() == itemText);
        // Gleiche Methode, die ein Klick auf den Listeneintrag im Browser auslöst.
        var select = component.GetType().GetMethod("SelectItem", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [typeof(object), typeof(bool)])!;
        await _renderer.Dispatcher.InvokeAsync(() => (Task)select.Invoke(component, [item, true])!);
        await _renderer.Settle();
    }

    public async Task Submit(Pilot.Trigger trigger)
    {
        if (trigger == Pilot.Trigger.CtrlEnterHotKey)
        {
            var add = (AddRegistration)Form.Component!;
            var context = (HotKeysContext)typeof(AddRegistration).GetField("_hotKeysContext", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(add)!;
            var entry = context.HotKeyEntries.OfType<HotKeyEntryByCode>().Single(e => e.Code == Code.Enter && e.Modifiers == ModCode.Ctrl);
            // So ruft das Browser-Skript die .NET-Seite auf.
            await _renderer.Dispatcher.InvokeAsync(entry.InvokeAction);
            await _renderer.Settle();
            return;
        }

        var text = trigger == Pilot.Trigger.SaveButton ? "Speichern" : "Speichern&Neu";
        var button = Form.All(n => n.IsButton(text)).Single();
        var form = Form.All(n => n.Name == "form").Single();
        // Im Browser löst der Klick auf eine Submit-Schaltfläche erst click, dann submit aus.
        await _renderer.Dispatch(button, "onclick", new MouseEventArgs());
        _ = _renderer.Dispatch(form, "onsubmit", EventArgs.Empty);
        await _renderer.Settle();
    }

    public async Task Cancel()
    {
        if (!DialogOpen) return;
        var button = Form.All(n => n.IsButton("Abbruch")).Single();
        _ = _renderer.Dispatch(button, "onclick", new MouseEventArgs());
        await _renderer.WaitFor(() => !DialogOpen, "Dialog schließt nach Abbruch");
    }

    public async Task WaitForDialogClosed()
    {
        try { await _renderer.WaitFor(() => !DialogOpen, $"Dialog {_dialogType.Name} schließt nach dem Speichern"); }
        catch (TimeoutException) { /* die folgenden Prüfungen melden den offenen Dialog */ }
    }

    public List<string> RequiredMessageTexts() =>
        Form.All(n => n.Component is RadzenRequiredValidator).Select(n => ((RadzenRequiredValidator)n.Component!).Text).ToList();

    public List<string> ValidationMessages(string fieldName) =>
        Form.All(n => n.Component is RadzenRequiredValidator v && v.Component == fieldName)
            .Select(n => n.Text().Trim()).Where(t => t.Length > 0).ToList();

    public string? LabelTarget(string labelText) =>
        Form.All(n => n.Name == "label" && n.Text().Trim() == labelText).SingleOrDefault()?.Attr("for");

    public string? InputValue(string fieldName) =>
        Form.All(n => n.Name == "input" && n.Attr("name") == fieldName).SingleOrDefault()?.Attr("value");

    private Node DropDown(string fieldName) =>
        Form.All(n => n.Component is not null && n.Component.GetType().Name.StartsWith("RadzenDropDown")
            && (string?)n.Component.GetType().GetProperty("Name")!.GetValue(n.Component) == fieldName).Single();

    public string DropDownText(string fieldName) =>
        DropDown(fieldName).All(n => n.HasClass("rz-dropdown-label")).Select(n => n.Text().Trim()).FirstOrDefault() ?? string.Empty;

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
                        else node.Attributes[frames[j].AttributeName] = frames[j].AttributeValue?.ToString();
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
                    parent.Children.Add(new Node("#text") { Content = System.Text.RegularExpressions.Regex.Replace(frame.MarkupContent, "<[^>]*>", "") });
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

    public IEnumerable<Node> All(Func<Node, bool> predicate)
    {
        foreach (var child in Children)
        {
            if (predicate(child)) yield return child;
            foreach (var match in child.All(predicate)) yield return match;
        }
    }
}

sealed class Checks
{
    private readonly List<(string Id, string Check, bool Ok, string Detail)> _results = [];

    public void That(string id, string check, bool ok, string? detail = null)
    {
        _results.Add((id, check, ok, detail ?? string.Empty));
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} [{id}] {check}{(ok ? string.Empty : $" -- {detail}")}");
    }

    public void Fail(string id, string detail) => That(id, "Durchlauf", false, detail);

    public int Report()
    {
        var failed = _results.Count(r => !r.Ok);
        Console.WriteLine(failed == 0
            ? $"CTM-Pilot-Durchlauf grün: {_results.Count} Prüfungen (AC1, AC2, AC3)."
            : $"CTM-Pilot-Durchlauf rot: {failed} von {_results.Count} Prüfungen abweichend.");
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
        var items = _results.GroupBy(result => result.Id).Select(group =>
        {
            var id = group.Key.ToLowerInvariant();
            var file = id + ".log";
            File.WriteAllLines(Path.Combine(directory, file), group.Select(result => $"PASS [{result.Id}] {result.Check}"));
            return new { id, criterion = group.Key, kind = "log", file };
        }).ToArray();
        File.WriteAllText(Path.Combine(directory, "evidence.json"),
            System.Text.Json.JsonSerializer.Serialize(new { schema = 1, head, items }));
    }
}

/// <summary>Ersetzt den Browser: JavaScript-Aufrufe liefern Standardwerte.</summary>
sealed class PilotJsRuntime : IJSRuntime
{
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => new(Result<TValue>());
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => new(Result<TValue>());

    internal static TValue Result<TValue>() =>
        typeof(TValue) == typeof(IJSObjectReference) ? (TValue)(object)new PilotJsObject() : default!;
}

sealed class PilotJsObject : IJSObjectReference
{
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => new(PilotJsRuntime.Result<TValue>());
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => new(PilotJsRuntime.Result<TValue>());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

sealed class PilotNavigationManager : NavigationManager
{
    public PilotNavigationManager() => Initialize("http://localhost/", "http://localhost/registrations");
    protected override void NavigateToCore(string uri, NavigationOptions options) => Uri = ToAbsoluteUri(uri).ToString();
}

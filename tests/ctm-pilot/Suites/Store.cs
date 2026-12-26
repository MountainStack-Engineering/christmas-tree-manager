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
    public static Task<string> AddPickup(IServiceProvider services, string customer, string streetId, uint housenumber, string postfix, int day, uint trees, decimal amount, string phone = "", string comment = "", string pointId = PointId, string mail = "") =>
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

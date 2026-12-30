public static class PilotRunner
{
    public static async Task<int> Execute()
    {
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
        await Store.RunWithApp(checks, "Saisontrennung und konkurrierende Korrekturen",
            (services, app) => SeasonOperationsChecks.Check(services, app, checks));
        await Store.RunWithApp(checks, "Jahresabschluss mit Vorschau, Sperre und Löschprüfung", async (services, app) =>
        {
            await Accounts.Seed(app);
            await Enforcement.SeedStock(services);
            await Grants.SwitchOn(app);
            await Enforcement.SeasonClose(services, checks);
        });
        await Store.RunWithApp(checks, "Mehrfamilienhäuser und Aufteilung der Einnahmen", async (services, app) =>
        {
            await Accounts.Seed(app);
            await Stock.SeedMasterData(services);
            await Grants.SwitchOn(app);
            await RegistrationMergeChecks.Run(services, checks);
        });
        PayPalAddressChecks.Run(checks);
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
            await Store.Query(services, db =>
            {
                db.PayPalInquiries.AddRange(
                    new PayPalInquiry { PaymentKey = "Live:TEST001", Year = year, StartedUtc = DateTime.UtcNow },
                    new PayPalInquiry { PaymentKey = "Live:GIFT1", Year = year, StartedUtc = DateTime.UtcNow });
                return db.SaveChangesAsync();
            });
            var pending = await CheckOnce();
            checks.That("AC6", "Offene Nachfragen erscheinen auf der Startseite und verhindern automatische Buchungen",
                pending is { Error: null, Pickups: 0, Donations: 0 } && pending.PickupIssues.Contains("Nachfrage läuft")
                && pending.DonationIssues.Contains("Nachfrage läuft")
                && !await Store.Query(services, db => db.PayPalImports.AnyAsync()), pending?.Error ?? "");
            await Store.Query(services, db => db.PayPalInquiries.ExecuteDeleteAsync());
            paypal.WithoutAccount = true;
            var first = await CheckOnce();
            checks.That("AC6", "PayPal-Datenstand bleibt vom automatischen CTM-Abruf getrennt",
                first?.RefreshedAt == new DateTime(2025, 12, 1, 11, 0, 0) && first.CheckedAt > first.RefreshedAt, "");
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
            paypal.Reversed = true;
            var refund = await CheckOnce();
            checks.That("AC6", "Eine spätere Stornierung warnt, ohne die bereits erfasste Abholung zu löschen",
                refund is { Error: null } && refund.PickupIssues.Contains("Rückzahlung oder Storno nach Übernahme")
                && await Store.Query(services, db => db.Registrations.CountAsync()) == 1, refund?.Error ?? "");
            paypal.Reversed = false;
            paypal.SecondPayment = true;
            var duplicate = await CheckOnce();
            checks.That("AC6", "Mehrfamilienhaus mit anderem Namen wird ohne Warnung als eigene Abholung übernommen",
                duplicate is { Error: null, Pickups: 2, PickupIssues.Length: 2 }
                && await Store.Query(services, db => db.Registrations.CountAsync()) == 2, duplicate?.Error ?? "");
            paypal.SameCustomer = true;
            var merged = await CheckOnce();
            await CheckOnce();
            checks.That("AC6", "Gleicher Name und gleiche Adresse addieren jede Zahlung einmal und erhalten Spenden und Transaktionen",
                merged is { Error: null, PickupIssues.Length: 2 } && await Store.Query(services, async db =>
                {
                    var lena = await db.Registrations.SingleAsync(r => r.Customer == "Lena Winter");
                    return lena.TreeCount == 3 && lena.DonationCents == 2500 && await db.Registrations.CountAsync() == 2
                        && await db.PayPalImports.CountAsync(p => p.RegistrationId == lena.Id) == 4
                        && await db.RegistrationParts.CountAsync(p => p.RegistrationId == lena.Id) == 1;
                }), merged?.Error ?? "");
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
    }
}

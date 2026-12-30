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
                && start.All(n => n.Name is "a" or "button" or "table").Count() == 0 && menu.SequenceEqual(["Profil", "Abmelden"]) && nav.SequenceEqual(["Aufgaben"]) && tabs.SequenceEqual(["Aufgaben"]) && session.Errors.Count == 0,
                $"Start=„{Regex.Replace(start.Text(), @"\s+", " ").Trim()}“ Menü=[{string.Join(", ", menu)}] Navigation=[{string.Join(", ", nav)}] unten=[{string.Join(", ", tabs)}] {session.ErrorText}");

            await using (var scope = services.CreateAsyncScope())
            {
                var sp = scope.ServiceProvider;
                var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, Grants.Neu)], "Pilot"));
                await sp.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
                var board = ActivatorUtilities.CreateInstance<CampaignBoard>(sp);
                var year = (await board.Load()).Year;
                var due = CampaignBoard.Utc(new DateTime(year, 1, 8, 11, 0, 0));
                CampaignTask Day(int offset, string owner = "Team") => new()
                {
                    Id = Guid.NewGuid(), Year = year, Title = "Tagesaufgabe", Owner = owner,
                    DueUtc = due.AddDays(offset), Notes = offset == 0 ? "Feiertag" : ""
                };
                var days = Enumerable.Range(0, 8).Select(i => Day(i)).ToList();
                var compact = TaskSchedule.Create(days, true);
                checks.That("E2", "Tägliche Aufgabe zeigt den ersten Termin, alle acht bleiben erreichbar",
                    compact.Rows.SequenceEqual([days[0]]) && compact.Following[days[0].Id] == 7
                    && TaskSchedule.Create(days, false).Rows.SequenceEqual(days));
                days[0].CompletedUtc = due;
                var next = TaskSchedule.Create(days.Where(t => t.CompletedUtc == null).ToList(), true);
                checks.That("E2", "Abhaken rückt nur den nächsten offenen Tag nach",
                    next.Rows.SequenceEqual([days[1]]) && next.Following[days[1].Id] == 6);
                var later = Day(1);
                later.DueUtc = later.DueUtc.AddHours(1);
                var separate = new List<CampaignTask> { Day(0), Day(1, "Andere"), later, Day(3), Day(4), Day(4) };
                checks.That("E2", "Andere Zuständigkeit, Uhrzeit, Lücke und gleichzeitige Termine bleiben getrennt",
                    TaskSchedule.Create(separate, true).Rows.SequenceEqual(separate));
                var draft = new CampaignTask { Year = year, Title = "Testaufgabe", DueUtc = due, LeadMinutes = 60 };
                await board.Save(draft, "Alle");
                draft.Title = "Zweite Aufgabe";
                await board.Save(draft, " " + Grants.Neu.ToUpperInvariant() + " ");
                var pair = (await board.Load()).Items;
                checks.That("E2", "Checkliste ohne Fachrechte: keine Mail aus Namen, Erinnerung ab einer Stunde vorher",
                    pair.Count == 2 && pair[0].Owner == "Alle" && pair[0].NotifyUtc == null && pair[1].AssigneeId == neu
                    && pair[1].AssignmentPending && pair[1].NotifyUtc != null
                    && !CampaignBoard.Alert(pair[0], due.AddMinutes(-61)) && CampaignBoard.Alert(pair[0], due.AddHours(-1))
                    && CampaignBoard.Local(due).Hour == 11);
                pair[0].DueUtc = due.AddMinutes(15);
                await board.Save(pair[0], null);
                var firstTask = (await board.Load()).Items.First();
                var stale = false;
                try { await board.Delete(pair[0]); } catch (SeasonException) { stale = true; }
                firstTask.Title = "Vorbereitung";
                await board.Save(firstTask, null);
                var updated = (await board.Load()).Items.First();
                await board.Toggle(updated);
                var finished = (await board.Load()).Items.First();
                checks.That("E2", "Früheste Fälligkeit zuerst nach Terminänderung, Bearbeitung und Erledigung gespeichert, alte Änderungen gesperrt",
                    firstTask.Id == pair[1].Id && updated.Title == "Vorbereitung" && finished.CompletedUtc != null
                    && finished.NotifyUtc == null && !CampaignBoard.Alert(finished, due) && stale);
                await board.Toggle(finished);
                foreach (var t in (await board.Load()).Items) await board.Delete(t);
                TaskReminders.Record(pair[1], MailResult.Accepted, due.AddHours(-2));
                var planned = pair[1].NotifyUtc == due.AddHours(-1);
                TaskReminders.Record(pair[1], MailResult.Accepted, due);
                using var letter = TaskMailbox.Message(pair[1], Grants.Neu);
                var content = await letter.Content!.ReadAsStringAsync();
                checks.That("E2", "Nach Zuweisung nur eine Erinnerung, ohne Freitext, Löschen entfernt die Aufgaben",
                    planned && pair[1].NotifyUtc == null && !content.Contains(pair[1].Title) && content.Contains(Grants.Neu)
                    && (await board.Load()).Items.Count == 0);

                const string external = "helfer+aktion@example.org";
                draft.Title = "Karten abholen";
                draft.Notes = "Nur intern";
                await board.Save(draft, $" {external} ");
                var tasks = await board.Load();
                var direct = tasks.Items.Single();
                using var notification = TaskMailbox.Message(direct, tasks.Responsible(direct));
                using var json = System.Text.Json.JsonDocument.Parse(await notification.Content!.ReadAsStringAsync());
                var payload = json.RootElement.GetProperty("message");
                var body = payload.GetProperty("body").GetProperty("content").GetString()!;
                checks.That("E2", "E-Mail ohne Konto erhält Titel und Fälligkeit, keine Notizen oder internen Links",
                    direct.AssignmentPending && direct.NotifyUtc != null && TaskRecipient.IsDirect(direct.AssigneeId)
                    && payload.GetProperty("toRecipients").EnumerateArray().Single().GetProperty("emailAddress").GetProperty("address").GetString() == external
                    && body.Contains(draft.Title) && body.Contains($"08.01.{year} um 11:00") && !body.Contains(draft.Notes)
                    && !body.Contains("https://"));
                var invalid = new[] { "a@", "abc@localhost", "a@b.de;cc@d.de", "x <a@b.de>", "a..b@c.de", "a@b.de\r\nBcc: x@y.de" };
                var rejected = 0;
                foreach (var address in invalid)
                    try { await board.Save(direct, address); } catch (SeasonException) { rejected++; }
                checks.That("E2", "Ungültige und mehrfache Adressen ändern die Zuweisung nicht",
                    rejected == invalid.Length && (await board.Load()).Items.Single().Revision == direct.Revision);
                await board.Save(direct, "neu@example.org");
                var reassigned = (await board.Load()).Items.Single();
                checks.That("E2", "Wechsel der Adresse plant genau die neue Zuweisung",
                    reassigned.AssignmentPending && TaskRecipient.Address(reassigned.AssigneeId, tasks.People) == "neu@example.org");
                await board.Save(reassigned, "Team Nord");
                var team = (await board.Load()).Items.Single();
                checks.That("E2", "Wechsel zum Namen stoppt Zuweisung, Wiederholung und Mail-Erinnerung",
                    team.Owner == "Team Nord" && team.AssigneeId == null && team.NotifyUtc == null && team.RetryUtc == null
                    && !team.AssignmentPending && CampaignBoard.Alert(team, due));
                await board.Delete(team);

                var additions = new TaskFiles();
                additions.Added.Add(new("Laufkarte.pdf", "%PDF-1.7\nTest\n%%EOF"u8.ToArray()));
                await board.Save(draft, external, additions);
                var withFiles = await board.Load();
                var attached = withFiles.Items.Single();
                var file = withFiles.Files[attached.Id].Single();
                checks.That("E2", "Anhänge werden zusammen mit der Aufgabe gespeichert, die Startseite lädt keine Dateien",
                    file.Name == "Laufkarte.pdf" && file.Size == additions.Added.Single().Content.Length &&
                    !(await board.Load(false)).Files.Any());
                using var signedIn = app.Client(app.UiCookie);
                using var anonymous = app.Client();
                using var attachment = await signedIn.GetAsync(file.Url(attached.Id));
                using var deniedAttachment = await anonymous.GetAsync(file.Url(attached.Id));
                using var wrongTask = await signedIn.GetAsync(file.Url(Guid.NewGuid()));
                checks.That("E2", "Download nur angemeldet und mit passender Aufgabe, als Datei ohne Zwischenspeicherung",
                    attachment.StatusCode == HttpStatusCode.OK && attachment.Headers.CacheControl?.NoStore == true
                    && attachment.Content.Headers.ContentDisposition?.DispositionType == "attachment"
                    && (await attachment.Content.ReadAsByteArrayAsync()).SequenceEqual(additions.Added.Single().Content)
                    && deniedAttachment.StatusCode == HttpStatusCode.Unauthorized && wrongTask.StatusCode == HttpStatusCode.NotFound,
                    $"Download={attachment.StatusCode}, ohne Konto={deniedAttachment.StatusCode}, andere Aufgabe={wrongTask.StatusCode}");
                var changes = new TaskFiles();
                changes.Removed.Add(file.Id);
                changes.Added.Add(new("falsch.pdf", "kein PDF"u8.ToArray()));
                var blocked = false;
                try { await board.Save(attached, null, changes); } catch (SeasonException) { blocked = true; }
                var afterInvalid = await board.Load();
                checks.That("E2", "Ein ungültiger Anhang lässt Datei und Aufgabe unverändert",
                    blocked && afterInvalid.Items.Single().Revision == attached.Revision &&
                    afterInvalid.Files[attached.Id].Single() == file);
                changes.Added.Clear();
                changes.Added.Add(new("Karte.pdf", additions.Added.Single().Content));
                await board.Save(attached, null, changes);
                var replaced = await board.Load();
                var replacement = replaced.Items.Single();
                checks.That("E2", "Anhänge ersetzen ändert weder Versand noch Termin",
                    replaced.Files[replacement.Id].Single().Name == "Karte.pdf" &&
                    replacement.NotifyUtc == attached.NotifyUtc && replacement.AssignmentPending == attached.AssignmentPending
                    && replacement.DueUtc == attached.DueUtc);
                await board.Delete(replacement);
                checks.That("E2", "Das Löschen der Aufgabe entfernt auch ihre Datei",
                    !await Store.Query(services, db => db.TaskAttachments.AnyAsync(a => a.TaskId == replacement.Id)));
                var invalidFiles = new[] { ("../Hinweis.pdf", 16L), ("Bild.jpg", 0L), ("seite.html", 10L),
                    ("x.pdf", TaskFiles.MaxFile + 1L), ("x.pdf\r\nX.pdf", 11L) };
                int invalidCount = 0;
                foreach (var bad in invalidFiles)
                    try { TaskFiles.CheckName(bad.Item1, bad.Item2); } catch (SeasonException) { invalidCount++; }
                checks.That("E2", "Nur erlaubte Dateinamen, Typen und Größen werden akzeptiert", invalidCount == invalidFiles.Length);

                var accountTask = new CampaignTask { Id = Guid.NewGuid(), AssigneeId = "a" };
                var shared = new CampaignTask { Id = Guid.NewGuid(), Owner = " Mayer / Öttl " };
                var sample = new TaskList(year, null, [
                    accountTask, shared, direct,
                    new() { Id = Guid.NewGuid(), Owner = "MAYER" },
                    new() { Id = Guid.NewGuid(), Owner = "Alle" },
                    new() { Id = Guid.NewGuid() }
                ], new() { ["a"] = "anna.oettl@example.org" }, false);
                var options = TaskPersonFilter.Create(sample);
                checks.That("E2", "Personenfilter fasst eindeutige Namen und gemeinsame Aufgaben zusammen",
                    options.Single(p => p.Label == "Anna Oettl").TaskIds.SetEquals([accountTask.Id, shared.Id])
                    && options.Single(p => p.Label == "Mayer").TaskIds.Count == 2
                    && options.Single(p => p.Label == external).TaskIds.SetEquals([direct.Id])
                    && options.Any(p => p.Label == "Nicht zugewiesen") && options.Any(p => p.Label == "Team „Alle“")
                    && shared.AssigneeId == null && shared.NotifyUtc == null);
                sample.People["b"] = "ben.oettl@example.org";
                sample.Items.Add(new() { Id = Guid.NewGuid(), AssigneeId = "b" });
                var ambiguous = TaskPersonFilter.Create(sample);
                checks.That("E2", "Gleiche Nachnamen bleiben getrennt, unklare Freitexte werden keinem Konto zugerechnet",
                    ambiguous.Single(p => p.Label == "Öttl").TaskIds.SetEquals([shared.Id])
                    && ambiguous.Single(p => p.Label == "Anna Oettl").TaskIds.SetEquals([accountTask.Id])
                    && ambiguous.Single(p => p.Label == "Ben Oettl").TaskIds.Count == 1);
            }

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

static class VoiceChecks
{
    internal static void Check(Checks checks)
    {
        List<Street> streets = [
            new() { Id = "a", Name = "Ahornweg", HighestHouseNumber = 20 },
            new() { Id = "b", Name = "Ahornweg", LowestHouseNumber = 21, HighestHouseNumber = 60 },
            new() { Id = "c", Name = "Bergstraße" }
        ];
        List<RegistrationPoint> points = [new() { Id = "p", Name = "Feuerwehr" }];
        var date = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
        var form = VoiceIntake.EmptyAfter(PickupForm.CreateDefault(date, "p"));
        var intake = new VoiceIntake();
        string? Say(string text) => intake.Read(form, streets, points, text);

        checks.That("AC6", "Mikrofon übernimmt keine stillen Vorgaben für Bäume und Betrag",
            form.Donation == "" && form.TreeCount == "" && Say("Anna Sommer, Ahornweg sieben B.")?.Contains("Bäume") == true, "");
        checks.That("AC6", "Antworten ergänzen das Diktat feldweise bis zur vollständigen Anmeldung",
            Say("Zwei.")?.Contains("Euro") == true && Say("Sechs Euro fünfzig Cent.") == null &&
            form.TryCreateRegistration(out var r, out _) && r is { Customer: "Anna Sommer", Housenumber: 7,
                HousenumberPostfix: "b", StreetId: "a", TreeCount: 2, Donation: 6.50m }, "");

        form.Comment = "Hinter dem Haus";
        form.Phone = "123";
        form.Mail = "test@example.org";
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Neues Diktat behält ausschließlich Annahmestelle und Datum",
            form.RegistrationDate == date && form.RegistrationPointId == "p" &&
            new[] { form.Customer, form.StreetId, form.Housenumber, form.HousenumberPostfix, form.TreeCount,
                form.Donation, form.Phone, form.Mail, form.Comment }.All(string.IsNullOrEmpty), "");
        checks.That("AC6", "Baumzahl zählt nicht als Hausnummer, Antwort wählt den richtigen Straßenabschnitt",
            Say("Name Anna Winter. Ahornweg, zwei Bäume, zehn Euro.")?.Contains("Hausnummer") == true &&
            form.StreetId == "" && Say("Siebenundzwanzig A.") == null && form.StreetId == "b" &&
            form.Housenumber == "27" && form.HousenumberPostfix == "a", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Mehrdeutige Beträge, unbekannte Straßen und unsichere Zahlen werden nicht gebucht",
            Say("Max Meier, Bergstraße 8, zwei oder drei Bäume, zehn Euro.") != null &&
            Say("Max Meier, Fantasieweg 8, zwei Bäume, zehn Euro.") != null && form.StreetId == "" &&
            Say("Bergstraße 8, drei Euro, sechs Euro.") != null && form.Donation == "", "");

        foreach (var garbled in new[] { "Anersommersomme in der Bergstraße 8", "an der Sommer. In der Bergstraße 8" })
        {
            form = VoiceIntake.EmptyAfter(form);
            intake = new();
            checks.That("AC6", "Unklarer Name benötigt Rückfrage", Say(garbled + ". Zwei Bäume. Sechs Euro.")?.Contains("Namen") == true &&
                form.Customer == "" && Say("Anersommers. In der Bergstraße 8. Zwei Bäume. Sechs Euro.")?.Contains("Namen") == true &&
                form.Customer == "" && Say("Anna Sommer") == null && form.Customer == "Anna Sommer", "");
        }
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Ähnliche Straße wird nur mit ausdrücklicher Bestätigung und passendem Hausnummernbereich verwendet",
            Say("Anna Sommer, Arhorn Weg 7b, zwei Bäume, sechs Euro.")?.Contains("Ahornweg 7b") == true &&
            form.StreetId == "" && form.Housenumber == "" && Say("Ja.") == null &&
            form.Customer == "Anna Sommer" && form.StreetId == "a" && form.HousenumberPostfix == "b", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Nach abgelehntem Vorschlag bleibt die Adresse offen, andere Angaben bleiben erhalten",
            Say("Familie Huber, Ahornwek Nummer 27, zwei Christ Bäume, zehn Euro.")?.Contains("Ahornweg 27") == true &&
            Say("Nein.") != null && Say("Ja.") != null && form.StreetId == "" &&
            Say("Bergstraße Haus Nr. zwölf.") == null && form.StreetId == "c" &&
            form.Housenumber == "12" && form.TreeCount == "2" && form.Donation == "10", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Auch zusammengesprochene Baumzahlen und Nummern nach Rückfragen werden erkannt",
            Say("Max Meier, Ahornweg, zehn Euro und Zweikrist Bäume.")?.Contains("Hausnummer") == true &&
            Say("Nummer siebenundzwanzig A.") == null && form.StreetId == "b" &&
            form.HousenumberPostfix == "a" && form.TreeCount == "2" && form.Donation == "10", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Zusammenhängendes Diktat ohne Satzzeichen erhält den ganzen Namen und trennt die Zahlen",
            Say("Thomas Berger Bergstraße 14 3 Bäume 20 Euro") == null &&
            form.Customer == "Thomas Berger" && form.Housenumber == "14" && form.TreeCount == "3" && form.Donation == "20", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Gesprochene Hausnummer mit Buchstabe, Baumzahl und abgetrennte Cent",
            Say("Frau Sommer, Ahornweg acht und zwanzig Be, Baumzahl zwo, zwölf Euro, fünfzig Cent.") == null &&
            form.Customer == "Sommer" && form.StreetId == "b" && form.Housenumber == "28" && form.HousenumberPostfix == "b" &&
            form.TreeCount == "2" && form.Donation == "12,50", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Die Hausnummer verschmilzt nicht mit einem nachgereichten Eurobetrag",
            Say("Thomas Berger, Bergstraße 8 und 20 Euro, zwei Bäume.") == null &&
            form.Housenumber == "8" && form.TreeCount == "2" && form.Donation == "20", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Zwei Eurobeträge bleiben auch ohne Satzzeichen mehrdeutig",
            Say("Thomas Berger, Bergstraße 8, zwei Bäume, drei Euro und sechs Euro.") != null && form.Donation == "", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Unklare Centangabe ergibt keinen abgerundeten Betrag",
            Say("Anna Sommer, Bergstraße 14, zwei Bäume, zwölf Euro und Cent.")?.Contains("Euro") == true &&
            form.Donation == "" && Say("Zwölf Euro, fünfzig Cent.") == null && form.Donation == "12,50", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Satzgrenzen des Sprachmodells und Einbaum",
            Say("Markus Weber. Ahornweg 28 A. Einbaum. 5 Euro.") == null &&
            form.Customer == "Markus Weber" && form.HousenumberPostfix == "a" && form.TreeCount == "1" && form.Donation == "5", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        streets.Add(new() { Id = "d", Name = "Ahornsteg" });
        checks.That("AC6", "Mehrere ähnliche Straßen führen auch nach einem Ja nicht zum Speichern",
            Say("Anna Sommer, Ahornseg 7, ein Baum, fünf Euro.") is { } choices &&
            choices.Contains("Ahornsteg") && choices.Contains("Ahornweg") &&
            Say("Ja.") != null && form.StreetId == "" && Say("Ahornweg") == null && form.StreetId == "a", "");

        streets.AddRange([
            new() { Id = "e", Name = "Chiemseestraße", HighestHouseNumber = 34 },
            new() { Id = "f", Name = "Chiemseestraße", LowestHouseNumber = 35, HighestHouseNumber = 44 },
            new() { Id = "g", Name = "Waldstraße" },
            new() { Id = "h", Name = "St.-Oswald-Straße" },
            new() { Id = "i", Name = "Salzburger Straße", City = "Traunstein", HighestHouseNumber = 32 },
            new() { Id = "j", Name = "Salzburger Straße", City = "Surberg", District = "Thannreit" },
            new() { Id = "k", Name = "Balthasar-Permoser-Straße" }
        ]);
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Getrennt erkannte Straßennamen werden mit der passenden Hausnummer vorgeschlagen",
            Say("Familie Müller, Chem See Straße 39, zwei Bäume, zehn Euro.")?.Contains("Chiemseestraße 39") == true &&
            form.StreetId == "" && Say("Ja") == null && form.StreetId == "f", "");
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Auch mehrere Hörfehler in langen Namen brauchen eine Bestätigung",
            Say("Familie Huber, Baltasar Bärmoser Straße 42, ein Baum, fünf Euro.")?.Contains("Balthasar-Permoser-Straße") == true &&
            form.StreetId == "" && Say("Ja.") == null && form.StreetId == "k", "");
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Ein vollständiger Straßenname hat Vorrang vor einem kürzeren Teiltreffer",
            Say("Anna Sommer, Sankt Oswald Straße sieben, zwei Bäume, sechs Euro.") == null && form.StreetId == "h", "");
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Ein ähnlicher langer Name verhindert das automatische Buchen der kürzeren Straße",
            Say("Anna Sommer, Sankt aus Waldstraße sieben, zwei Bäume, sechs Euro.") is { } uncertain &&
            uncertain.Contains("St.-Oswald-Straße") && form.StreetId == "" && Say("Ja.") != null, "");
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Bei gleichnamigen Straßen bleibt der Entwurf bis zur eindeutigen Ortswahl offen",
            Say("Anna Sommer, Salzburger Straße 32 B, zwei Bäume, zehn Euro.") is { } places &&
            places.Contains("Traunstein") && places.Contains("Surberg") && Say("Ja.") != null &&
            Say("Unklar") != null && form.StreetId == "" && Say("Thannreit") == null &&
            form.StreetId == "j" && form.HousenumberPostfix == "b" && form.Customer == "Anna Sommer", "");
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Eine gesprochene Auswahl ist kein neuer Betrag und keine Hausnummer",
            Say("Anna Sommer, Salzburger Straße 32, zwei Bäume, zehn Euro.") != null &&
            Say("Nummer zwei.") == null && form.StreetId == "j" && form.Housenumber == "32" &&
            form.TreeCount == "2" && form.Donation == "10", "");
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Ort im Diktat identifiziert die richtige gleichnamige Straße",
            Say("Familie Wagner, Salzburger Straße 32 in Surberg, ein Baum, fünf Euro.") == null && form.StreetId == "j", "");
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Unpassende Hausnummer weicht nicht auf eine gleichnamige Straße im anderen Ort aus",
            Say("Familie Wagner, Salzburger Straße 45 in Traunstein, ein Baum, fünf Euro.") != null &&
            Say("45") != null && form.StreetId == "", "");
        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Eine nachgereichte Hausnummer mit Ort wählt den richtigen Abschnitt",
            Say("Familie Wagner, Salzburger Straße, ein Baum, fünf Euro.")?.Contains("Hausnummer") == true &&
            Say("32 in Surberg.") == null && form.StreetId == "j", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Eine neue Adresse während der Namensfrage übernimmt weder Betrag noch Hinweis",
            Say("Müller, Bergstraße Nummer zwölf, zwei Bäume, zehn Euro. Hinweis im Hof.")?.Contains("Namen") == true &&
            Say("Familie Wagner, Ahornweg sieben, ein Baum. Hinweis am Tor.")?.Contains("Weiter") == true &&
            Say("Fünf Euro.")?.Contains("Weiter") == true && form.Customer == "" && form.StreetId == "c" &&
            form.Donation == "10" && form.TreeCount == "2" && form.Comment == "im Hof" &&
            Say("Weiter.")?.Contains("Namen") == true && Say("Familie Müller.") == null && form.Customer == "Müller", "");

        form = VoiceIntake.EmptyAfter(form);
        intake = new();
        checks.That("AC6", "Eine andere Familie an derselben Adresse beantwortet nicht die offene Betragsfrage",
            Say("Anna Sommer, Bergstraße acht, ein Baum.")?.Contains("Euro") == true &&
            Say("Max Winter, Bergstraße acht, zwei Bäume, zehn Euro.")?.Contains("Weiter") == true &&
            form.Customer == "Anna Sommer" && form.Donation == "" && form.TreeCount == "1", "");

        form = VoiceIntake.EmptyAfter(PickupForm.CreateDefault(date));
        intake = new();
        checks.That("AC6", "Annahmestelle wird bei Bedarf erfragt, Hinweis und Betrag bleiben im Entwurf",
            Say("Name Max Muster. Bergstrasse 9. Ein Baum. 3,50 Euro. Hinweis, im Hof.")?.Contains("Annahmestelle") == true &&
            Say("Feuerwehr") == null && form.RegistrationPointId == "p" && form.Comment == "im Hof" &&
            form.TryCreateRegistration(out var result, out _) && result!.Donation == 3.50m, "");
    }
}

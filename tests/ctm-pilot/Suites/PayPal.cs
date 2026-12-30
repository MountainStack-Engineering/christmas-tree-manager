sealed class PayPalFixture : HttpMessageHandler, IHttpClientFactory
{
    public bool Live;
    public bool Fail;
    public bool SecondPayment;
    public bool SameCustomer;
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
            : [SameCustomer ? Payment("TEST009", " LENA  WINTER ", "Ahornweg 7 B", "1") : SecondPayment ? Payment("TEST008", "Zweite Anmeldung", "Ahornweg 7 B", "1") : first, Payment("TEST002", "Max Sommer", Live ? "Eichenstr 15" : "Eichenstr. 15", null, "", marker),
                Payment("TEST006", "Eva Berg", "Unbekannter Weg 8", "1"),
                Payment("GIFT1", "Lena Winter", "", "1", "Spende", code: "T0013"),
                Payment("GIFT2", "Lena Winter", "", "1", "Spende", code: "T0013"),
                Payment("GIFT3", "Unbekannt", "", "1", "Spende", code: "T0013"),
                Payment("TEST007", "Erstattung", "", "1", code: "T1107", reference: "TEST005")];
        return Response(new { last_refreshed_datetime = "2025-12-01T10:00:00Z", transaction_details = rows, total_pages = 2, total_items = 11 });
    }
}

static class PayPalAddressChecks
{
    internal static void Run(Checks checks)
    {
        List<PayPalStreet> streets = [
            new("low", "Ludwigstraße", "83278", "Traunstein", "Stadt", 1, 10),
            new("high", "Ludwigstraße", "83278", "Traunstein", "Stadt", 11, 50),
            new("other", "Ludwigstr.", "83362", "Surberg", "Ort", 1, 50),
            new("separate", "Salzburger Straße", "83278", "Traunstein", "Stadt", 1, 60)
        ];
        var source = new PayPalPayment("key", "id", DateTime.Today, 10m, "Test", "", "", "", "83278",
            "Traunstein", "DE", 1, "", false, DateTime.Today, "", false, false);
        PayPalDraft Draft(string address) => new(source with { Address = address }, null, streets);

        var payment = source with { Day = new DateTime(2026, 12, 30), Email = "test+baum@example.org", Address = "Unbekannt 8" };
        var open = new PayPalDraft(payment, null, streets);
        open.Form.Mail = "andere@example.org";
        var link = PayPalMail.Create(open)!.Link;
        var text = Uri.UnescapeDataString(link);
        checks.That("AC6", "PayPal-Rückfrage öffnet einen Entwurf für den Zahler mit Datum, Saison und vollständiger Abholadresse",
            link.StartsWith("mailto:test%2Bbaum@example.org?subject=") && link.Contains("&body=") && link.Contains("%0D%0A")
            && text.Contains("Aktion Christbaum 2027") && text.Contains("30.12.2026") && text.Contains("nicht eindeutig zuordnen")
            && text.Contains("Straße und Hausnummer") && text.Contains("Postleitzahl und Ort") && !text.Contains("Unbekannt")
            && !open.Selected && open.Open, "");
        var mapped = payment with { Address = "Ludwigstr. 12" };
        var gift = new PayPalDonation(payment with { IsDonation = true }, null, [], []);
        checks.That("AC6", "PayPal fragt bei reiner Zahleradresse nach, bei Spenden und zugeordneten Zahlungen nicht",
            PayPalMail.Create(new PayPalDraft(mapped with { PayerAddress = true }, null, streets))!.Link.Contains("Abholadresse")
            && !PayPalMail.Create(new PayPalDraft(mapped, null, streets))!.Link.Contains("Abholadresse")
            && !PayPalMail.Create(new PayPalDraft(payment, new() { PaymentKey = payment.Key }, streets))!.Link.Contains("Abholadresse")
            && PayPalMail.Create(gift)!.Link.Contains("Spende") && !PayPalMail.Create(gift)!.Link.Contains("Abholadresse"), "");
        checks.That("AC6", "PayPal bietet bei fehlendem, ungültigem oder mehrfachem Empfänger keinen Entwurf an",
            new[] { "", "keine-Adresse", "a@example.org,b@example.org", "a@example.org\r\nBcc:b@example.org", "a@example.org?cc=b@example.org" }
                .All(email => PayPalMail.Create(new PayPalDraft(payment with { Email = email }, null, streets)) == null), "");

        foreach (var name in new[] { "Ludwigstr", "Ludwigstr.", "LUDWIG STR", "Ludwig Str.", "Ludwigstrasse", "Ludwigstraße" })
        {
            var draft = Draft(name + "12 b");
            checks.That("AC6", $"PayPal erkennt {name} mit Abschnitt, Hausnummer und Zusatz",
                draft.AutomaticProblem(streets) == null && draft.Form.StreetId == "high" &&
                draft.Form.Housenumber == "12" && draft.Form.HousenumberPostfix == "b", "");
        }
        checks.That("AC6", "PayPal erkennt auch getrennte Endungen und die Hausnummer aus der zweiten Zeile",
            Draft("Salzburgerstr. 32").Form.StreetId == "separate" &&
            Draft("Salzburger Str 32").Form.StreetId == "separate" &&
            new PayPalDraft(source with { Address = "Ludwigstr", Extra = "7" }, null, streets).Form.StreetId == "low", "");
        checks.That("AC6", "Abgekürzter Verzeichniseintrag berücksichtigt Postleitzahl und Ort",
            new PayPalDraft(source with { Address = "Ludwigstraße 12", City = "Surberg", PostalCode = "83362" }, null, streets)
                .Form.StreetId == "other" &&
            new PayPalDraft(source with { Address = "Ludwigstr 12", City = "Surberg" }, null, streets).Form.StreetId == "", "");
        streets.Add(new("hill", "Muster-Berg-Straße", "83278", "Traunstein", "Stadt", 1, 50));
        streets.Add(new("river", "An der Teststraße", "83278", "Traunstein", "Stadt", 1, 50));
        foreach (var address in new[] { "Ludwigstraße, 12b", "Ludwigstr. \u206012 b", "12b Ludwigstraße" })
        {
            var row = Draft(address);
            checks.That("AC6", $"PayPal erkennt Nummer und Zusatz bei {address}",
                row.AutomaticProblem(streets) == null && row.Form.StreetId == "high" &&
                row.Form.Housenumber == "12" && row.Form.HousenumberPostfix == "b" &&
                row.Address.StartsWith(address, StringComparison.Ordinal), "");
        }
        checks.That("AC6", "PayPal akzeptiert Bindestrich vor Straße, Artikel und genaue Ortsteil-Kombination",
            Draft("Muster-Berg Str. 7").Form.StreetId == "hill" && Draft("An d. Teststr. 7").Form.StreetId == "river" &&
            new PayPalDraft(mapped with { City = "traunstein / stadt" }, null, streets).Form.StreetId == "high" &&
            new PayPalDraft(mapped with { City = "Traunstein/Falsch" }, null, streets).Form.StreetId == "" &&
            new PayPalDraft(mapped with { Extra = "Stadt" }, null, streets).AutomaticProblem(streets) == null &&
            new PayPalDraft(mapped with { Extra = "Stadt hinten" }, null, streets).AddressNeedsReview, "");
        streets.Add(new("river2", "An dem Teststraße", "83278", "Traunstein", "Stadt", 1, 50));
        checks.That("AC6", "PayPal lässt Bereiche, zweideutige Artikel, andere Schreibweisen und falsche PLZ offen",
            new[] { "An d. Teststraße 4", "Ludwigstraße 12a-14", "Ludwigstraße 12/14", "Muster Berg Str. 7", "12 Ludwigstr. 13" }
                .All(a => Draft(a).AutomaticProblem(streets) != null) &&
            new PayPalDraft(mapped with { Address = "7 Ludwigstr.", PostalCode = "00000" }, null, streets).Form.StreetId == "" &&
            new PayPalDraft(mapped with { Address = "12 Ludwigstraße", PayerAddress = true }, null, streets).AutomaticProblem(streets) != null, "");

        var early = payment with { IsDonation = true, Account = "payer", PaidAt = payment.Day.AddHours(22).AddMinutes(58) };
        DonationTarget Target(int seconds, string account = "payer") =>
            new($"t{seconds}", early.Customer, early.Email, "", "", early.Day, early.PaidAt.AddSeconds(seconds), account, null);
        PayPalDonation Match(params DonationTarget[] targets) => new(early, null, targets.ToList(), []);
        checks.That("AC6", "Vorgezogene Spende nur bis einschließlich fünf Minuten und bei gleichem PayPal-Konto",
            Match(Target(155)).TargetId == "t155" && Match(Target(300) with { Date = early.Day.AddDays(1) }).TargetId == "t300" &&
            Match(Target(301)).Matches.Count == 0 && Match(Target(10, "other")).Matches.Count == 0 &&
            Match(Target(10, "")).Matches.Count == 0 && Match(Target(10) with { Date = early.Day.AddYears(1) }).Matches.Count == 0, "");
        var dismissed = new PayPalDonation(early, null, [Target(155)], [Target(60)]);
        checks.That("AC6", "Vorgezogene Spende bleibt bei konkurrierenden Treffern oder erledigter Zahlung offen",
            Match(Target(-20), Target(155)).Matches.Count == 2 && Match(Target(15), Target(155)).TargetId == "" &&
            dismissed.RelatedDismissal && dismissed.TargetId == "", "");
        streets.Add(new("conflict", "Ludwig Str", "83278", "Traunstein", "Stadt", 12, 12));
        checks.That("AC6", "Mehrdeutige, unpassende und nur ähnlich geschriebene Adressen bleiben offen",
            new[] { "Ludwigstr. 12", "Ludwigstr 51", "Ludwigstrang 7", "Ludwigstr. West 7", "Ludwig 7" }
                .All(a => Draft(a).AutomaticProblem(streets) == "Straße zuordnen"), "");
        checks.That("AC6", "Kartenposition bleibt bei abgekürzten Straßen gleich",
            LocalAddresses.Find("83278", "Ludwigstraße", "12b") is { } point &&
            LocalAddresses.Find("83278", "Ludwigstr", "12b") == point &&
            LocalAddresses.Find("83278", "Ludwig Str.", "12 b") == point, "");
    }
}

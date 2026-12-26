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
            : [SameCustomer ? Payment("TEST009", " LENA  WINTER ", "Ahornweg 7 B", "1") : SecondPayment ? Payment("TEST008", "Zweite Anmeldung", "Ahornweg 7 B", "1") : first, Payment("TEST002", "Max Sommer", "Eichenstr. 15", null, "", marker),
                Payment("TEST006", "Eva Berg", "Unbekannter Weg 8", "1"),
                Payment("GIFT1", "Lena Winter", "", "1", "Spende", code: "T0013"),
                Payment("GIFT2", "Lena Winter", "", "1", "Spende", code: "T0013"),
                Payment("GIFT3", "Unbekannt", "", "1", "Spende", code: "T0013"),
                Payment("TEST007", "Erstattung", "", "1", code: "T1107", reference: "TEST005")];
        return Response(new { last_refreshed_datetime = "2025-12-01T10:00:00Z", transaction_details = rows, total_pages = 2, total_items = 11 });
    }
}

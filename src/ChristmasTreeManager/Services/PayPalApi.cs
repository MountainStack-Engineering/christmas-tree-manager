using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ChristmasTreeManager.Services;

public sealed class PayPalImportException(string message) : Exception(message);

internal sealed record PayPalPayment(string Key, string TransactionId, DateTime Day, decimal Amount,
    string Customer, string Email, string Address, string Extra, string PostalCode, string City, string Country,
    uint? Quantity, string Match, bool PayerAddress,
    DateTime PaidAt, string Account, bool IsDonation, bool MixedCart);

internal sealed record PayPalReport(List<PayPalPayment> Payments, int Scanned, string[] Reversed, DateTime? RefreshedAt = null);

internal sealed class PayPalApi(IHttpClientFactory clients, IConfiguration config)
{
    internal const string LiveHost = "api-m.paypal.com";
    internal const string ClientName = "PayPalReports";
    internal static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static readonly HashSet<string> PaymentCodes =
        ["T0000", "T0005", "T0006", "T0007", "T0011", "T0012", "T0013", "T0018", "T0019", "T0022", "T0023"];

    private readonly string mode = config["PayPal:Mode"] ?? "Sandbox";
    private readonly string? clientId = config["PayPal:ClientId"];
    private readonly string? secret = config["PayPal:ClientSecret"];
    internal bool Live => mode == "Live";
    internal bool Ready => (mode is "Live" or "Sandbox") && !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(secret);
    internal string Marker => config["PayPal:Marker"] ?? "Aktion Christbaum 2027 - Anmeldung";

    private readonly string donationMarker = config["PayPal:DonationMarker"] ??
        "Rund um die Uhr ehrenamtlich für die Stadt Traunstein im Einsatz - bei Bränden, Unfällen und Naturkatastrophen.";

    public Task<PayPalReport> Read(DateOnly from, DateOnly to, string marker, CancellationToken token) =>
        ReadRange(from, to, marker, false, token);

    internal Task<PayPalReport> ReadSeason(DateOnly from, DateOnly to, CancellationToken token) =>
        ReadRange(from, to, Marker, true, token);

    private async Task<PayPalReport> ReadRange(DateOnly from, DateOnly to, string marker, bool season, CancellationToken token)
    {
        if (!Ready) throw new PayPalImportException("Die PayPal-Verbindung ist noch nicht eingerichtet.");
        if (string.IsNullOrWhiteSpace(marker) || marker.Length > 160)
            throw new PayPalImportException("Bitte den vollständigen Artikelnamen oder Verwendungszweck angeben.");
        var now = DateTime.UtcNow;
        if (from.Year < 2000 || to < from || to.DayNumber - from.DayNumber >= (season ? 366 : 31) ||
            to > DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, Berlin)))
            throw new PayPalImportException("Bitte einen Zeitraum von höchstens 31 Tagen bis einschließlich heute wählen.");

        using var client = clients.CreateClient(ClientName);
        client.BaseAddress = new Uri(Live ? $"https://{LiveHost}/" : "https://api-m.sandbox.paypal.com/");
        using var auth = new HttpRequestMessage(HttpMethod.Post, "v1/oauth2/token");
        auth.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId}:{secret}")));
        auth.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials" });
        var credentials = await Send<Credentials>(client, auth, token);
        if (string.IsNullOrWhiteSpace(credentials.AccessToken)) throw new PayPalImportException("PayPal hat keinen Zugriff gewährt.");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", credentials.AccessToken);

        var end = Midnight(to.AddDays(1));
        if (end > now) end = now;
        DateTime? refreshed = null;
        List<Transaction> rows = [];
        // Kürzere Teilfenster halten auch bei der Zeitumstellung die 31-Tage-Grenze ein.
        for (var start = Midnight(from); start < end;)
        {
            var next = start.AddDays(30) < end ? start.AddDays(30) : end;
            for (int page = 1; ; page++)
            {
                var path = $"v1/reporting/transactions?start_date={start:yyyy-MM-ddTHH:mm:ssZ}&end_date={next:yyyy-MM-ddTHH:mm:ssZ}" +
                    $"&fields=transaction_info,payer_info,shipping_info,cart_info&balance_affecting_records_only=Y&page_size=100&page={page}";
                using var request = new HttpRequestMessage(HttpMethod.Get, path);
                var result = await Send<Report>(client, request, token);
                if (DateTimeOffset.TryParse(result.LastRefreshedDatetime, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var stamp) && stamp.UtcDateTime <= DateTime.UtcNow)
                {
                    var local = TimeZoneInfo.ConvertTime(stamp, Berlin).DateTime;
                    if (refreshed == null || local < refreshed) refreshed = local;
                }
                var details = result.TransactionDetails ?? [];
                if (details.Any(row => row?.TransactionInfo == null || row.CartInfo?.ItemDetails?.Any(item => item == null) == true)
                    || (details.Length == 0 && result.TotalItems > 0))
                    throw new PayPalImportException("Unvollständige PayPal-Antwort. Bitte erneut abrufen.");
                if (result.TotalPages > 50 || result.TotalItems > 5000 || rows.Count + details.Length > 5000)
                    throw new PayPalImportException("Zu viele Kontobewegungen. Bitte den Zeitraum verkürzen.");
                rows.AddRange(details);
                if (page >= result.TotalPages) break;
            }
            start = next;
        }
        return Extract(rows, from, to, marker) with { RefreshedAt = refreshed };
    }

    private static DateTime Midnight(DateOnly day) => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), Berlin);

    private static async Task<T> Send<T>(HttpClient client, HttpRequestMessage request, CancellationToken token) where T : class
    {
        using var response = await client.SendAsync(request, token);
        if (!response.IsSuccessStatusCode)
            throw new PayPalImportException(response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "PayPal hat die Anmeldung abgelehnt. Bitte Umgebung und Zugangsdaten prüfen.",
                HttpStatusCode.Forbidden => "PayPal verweigert den Abruf. Bitte die Berechtigung „Transaction Search“ prüfen.",
                HttpStatusCode.TooManyRequests => "PayPal begrenzt die Abfragen. Bitte später erneut versuchen.",
                HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => "PayPal konnte die Abfrage nicht ausführen. Bitte Zeitraum und Einrichtung prüfen.",
                _ => "Der Abruf bei PayPal ist fehlgeschlagen. Bitte später erneut versuchen."
            });
        return await response.Content.ReadFromJsonAsync<T>(Json, token)
            ?? throw new PayPalImportException("PayPal hat keine lesbaren Daten geliefert.");
    }

    private PayPalReport Extract(List<Transaction> rows, DateOnly from, DateOnly to, string marker)
    {
        static string Normal(string? value) => string.Join(" ", (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var expected = Normal(marker);
        bool Matches(string? value) => string.Equals(Normal(value), expected, StringComparison.OrdinalIgnoreCase);
        var purpose = Normal(donationMarker);
        bool DonationPurpose(string? value) => purpose != "" && string.Equals(Normal(value), purpose, StringComparison.OrdinalIgnoreCase);
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var info = row.TransactionInfo;
            if (info.TransactionStatus == "V") excluded.Add(info.TransactionId);
            if (info.TransactionEventCode is "T1100" or "T1106" or "T1107" or "T1116" or "T1120" or "T1201" && !string.IsNullOrEmpty(info.PaypalReferenceId))
                excluded.Add(info.PaypalReferenceId);
        }

        var reversed = excluded.Select(id => $"{mode}:{id}").ToArray();
        var payments = new Dictionary<string, PayPalPayment>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var info = row.TransactionInfo;
            var id = info.TransactionId;
            if (string.IsNullOrWhiteSpace(id) || id.Length > 64 || excluded.Contains(id) ||
                info.TransactionStatus != "S" || !PaymentCodes.Contains(info.TransactionEventCode) ||
                info.TransactionAmount?.CurrencyCode != "EUR" ||
                !decimal.TryParse(info.TransactionAmount.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ||
                amount <= 0 || amount > 999999999.99m || decimal.Round(amount, 2) != amount ||
                !DateTimeOffset.TryParse(info.TransactionInitiationDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
            var day = TimeZoneInfo.ConvertTime(date, Berlin).Date;
            if (DateOnly.FromDateTime(day) < from || DateOnly.FromDateTime(day) > to) continue;

            var items = row.CartInfo?.ItemDetails ?? [];
            var matched = items.Where(x => Matches(x.ItemName)).ToList();
            var reason = matched.Count > 0 ? "Artikel" : Matches(info.TransactionSubject) || Matches(info.TransactionNote) ? "Verwendungszweck" : null;
            // Ein eigener Spendenartikel kann ebenfalls eine Menge enthalten. Daraus entstehen keine Bäume.
            var donation = reason == null;
            if (donation)
            {
                if (DonationPurpose(info.TransactionSubject) || DonationPurpose(info.TransactionNote) ||
                    items.Any(item => DonationPurpose(item.ItemName) || DonationPurpose(item.ItemDescription)))
                    reason = "Spendenzweck";
                else if (info.TransactionEventCode == "T0013") reason = "PayPal-Spende";
                else continue;
            }
            var counted = matched.Count > 0 ? matched : items.Length == 1 ? items.ToList() : [];
            decimal total = 0;
            foreach (var item in counted)
            {
                if (!decimal.TryParse(item.ItemQuantity, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var q) ||
                    q <= 0 || q > uint.MaxValue || q != decimal.Truncate(q)) { total = 0; break; }
                total += q;
            }
            var shipping = row.ShippingInfo;
            var payer = row.PayerInfo;
            var usePayer = string.IsNullOrWhiteSpace(shipping?.Address?.Line1);
            var address = usePayer ? payer?.Address : shipping?.Address;
            var name = new[] { shipping?.Name, payer?.PayerName?.FullName, payer?.PayerName?.AlternateFullName,
                $"{payer?.PayerName?.GivenName} {payer?.PayerName?.Surname}" }.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
            var payment = new PayPalPayment($"{mode}:{id}", id, day, amount, Normal(name), Normal(payer?.EmailAddress),
                Normal(address?.Line1), Normal(address?.Line2), Normal(address?.PostalCode), Normal(address?.City),
                Normal(address?.CountryCode), total is > 0 and <= uint.MaxValue ? (uint)total : null, reason!, usePayer && address != null,
                date.UtcDateTime, Normal(payer?.AccountId), donation, items.Length > 1 && matched.Count != items.Length);
            if (!payments.TryAdd(id, payment) && payments[id] != payment) excluded.Add(id);
        }
        return new(payments.Values.Where(p => !excluded.Contains(p.TransactionId)).OrderByDescending(p => p.Day).ToList(), rows.Count, reversed);
    }

    private sealed record Credentials(string AccessToken);
    private sealed record Report(Transaction[]? TransactionDetails, int TotalPages, int TotalItems, string? LastRefreshedDatetime);
    private sealed record Transaction(Info TransactionInfo, Shipping? ShippingInfo, Payer? PayerInfo, Cart? CartInfo);
    private sealed record Info(string TransactionId, string TransactionEventCode, string TransactionStatus, Money? TransactionAmount,
        string TransactionInitiationDate, string? TransactionSubject, string? TransactionNote, string? PaypalReferenceId);
    private sealed record Money(string CurrencyCode, string Value);
    private sealed record Shipping(string? Name, Address? Address);
    private sealed record Address(string? Line1, string? Line2, string? City, string? CountryCode, string? PostalCode);
    private sealed record Payer(string? AccountId, Name? PayerName, string? EmailAddress, Address? Address);
    private sealed record Name(string? FullName, string? AlternateFullName, string? GivenName, string? Surname);
    private sealed record Cart(Item[]? ItemDetails);
    private sealed record Item(string? ItemName, string? ItemQuantity, string? ItemDescription);
}

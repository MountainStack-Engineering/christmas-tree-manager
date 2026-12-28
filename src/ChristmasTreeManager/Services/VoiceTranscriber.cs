using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ChristmasTreeManager.Services;

public sealed class VoiceTranscriber(VoiceAllowance allowance, IHttpClientFactory clients, AccessService access)
{
    public const int BytesPerSecond = 16_000 * sizeof(short);
    public const int MaxBytes = 39 * BytesPerSecond;
    public bool Available => allowance.AudioAvailable;
    private static readonly string[] Keywords =
        ["Traunstein", "Haslach", "Kammer", "Wolkersdorf", "Hochberg", "Surberg", "Chiemseestraße",
         "Wolkersdorfer Straße", "Balthasar-Permoser-Straße", "St.-Oswald-Straße", "Christbäume", "Annahmestelle"];

    // Nur rohe PCM16-Samples. Format und Dauer des abgerechneten WAV legt der Server fest.
    private static byte[] Wave(byte[] pcm)
    {
        using var buffer = new MemoryStream(44 + pcm.Length);
        using var writer = new BinaryWriter(buffer, Encoding.ASCII);
        writer.Write("RIFF"u8);
        writer.Write(36 + pcm.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(16_000);
        writer.Write(BytesPerSecond);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(pcm.Length);
        writer.Write(pcm);
        return buffer.ToArray();
    }

    // null beendet die Sitzung. Eine leere Antwort führt nur zu einer Rückfrage.
    public async Task<string?> TranscribeAsync(byte[] pcm, CancellationToken token)
    {
        if (pcm.Length is < BytesPerSecond / 10 or > MaxBytes || pcm.Length % 2 != 0 || !Available) return null;
        var user = await access.CurrentAsync(token);
        if (!user.Active || user.UserId == null || !user.Has(Rights.PickupsCreate)) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://" + VoiceAssistant.Host + "/v1/audio/transcriptions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", allowance.Key);
            request.Headers.Add("OpenAI-Project", allowance.Project);
            var form = new MultipartFormDataContent();
            request.Content = form;
            form.Add(new StringContent("gpt-transcribe"), "model");
            form.Add(new StringContent("de"), "languages[]");
            form.Add(new StringContent("Anmeldung zur Christbaumabholung in Traunstein und Umgebung. Bayerisches Deutsch. " +
                "Vorname, Nachname, Straße, Hausnummer mit Zusatz, Baumzahl, Gesamtbetrag in Euro und Cent, Ablagehinweis. " +
                "Auch kurze Antworten auf Rückfragen."), "prompt");
            foreach (var keyword in Keywords) form.Add(new StringContent(keyword), "keywords[]");
            var file = new ByteArrayContent(Wave(pcm));
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "diktat.wav");
            using var client = clients.CreateClient(VoiceAssistant.Client);
            token.ThrowIfCancellationRequested();
            if (!allowance.TryReserveAudio()) return null;
            using var response = await client.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.PaymentRequired ||
                    response.StatusCode == HttpStatusCode.TooManyRequests && await VoiceAssistant.IsQuotaError(response, token))
                    allowance.Block();
                return null;
            }
            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
            var root = document.RootElement;
            if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object &&
                usage.TryGetProperty("type", out var type) && type.GetString() == "duration" &&
                usage.TryGetProperty("seconds", out var seconds) && seconds.TryGetDouble(out var duration))
                allowance.SettleAudio(pcm.Length, duration);
            var text = root.GetProperty("text").GetString()?.Trim();
            return text is { Length: <= 2000 } ? text : null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        // Keine Wiederholung und keine Protokollierung von Aufnahmen, Antworten oder Zugangsdaten.
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or
            InvalidOperationException or KeyNotFoundException or ArgumentException or
            Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            return null;
        }
    }
}

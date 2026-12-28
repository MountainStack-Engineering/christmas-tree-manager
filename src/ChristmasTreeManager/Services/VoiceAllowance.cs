using Microsoft.Data.Sqlite;

namespace ChristmasTreeManager.Services;

// One independently provisioned, project-bound grant. Never initialize or refill it in CTM.
// All numbers use micro-USD. One row, no user IDs, transcripts, or customer data.
public sealed class VoiceAllowance(IConfiguration config, TimeProvider clock)
{
    internal const long Reserve = 200_000;
    private readonly string? path = config["VoiceAi:Ledger"];
    internal string? Project { get; } = config["VoiceAi:Project"];
    internal string? Key { get; } = config["VoiceAi:ApiKey"];

    private bool Included => config["VoiceAi:IncludedOnly"] == "true" && string.IsNullOrEmpty(config["VoiceAi:PaidSeason"]);
    private bool Paid => config["VoiceAi:IncludedOnly"] != "true" && config["VoiceAi:PaidSeason"] == "2027" &&
        ExportNames.Year(config) == 2027 && clock.GetUtcNow().UtcDateTime >= ActionSeason.LocalStartUtc(2027) &&
        clock.GetUtcNow().UtcDateTime < ActionSeason.LocalStartUtc(2028);
    private bool Configured => (Included || Paid) &&
        Key?.StartsWith("sk-proj-", StringComparison.Ordinal) == true && Key.Length > 10 &&
        Project?.StartsWith("proj_", StringComparison.Ordinal) == true &&
        path != null && Path.IsPathFullyQualified(path);

    private int Execute(string sql, long refund = 0, long reserve = Reserve)
    {
        if (!Configured) return 0;
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false, DefaultTimeout = 1
        }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$project", Paid ? "audio:2027:" + Project : Project!);
        command.Parameters.AddWithValue("$now", clock.GetUtcNow().AddMinutes(5).ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$reserve", reserve);
        command.Parameters.AddWithValue("$refund", refund);
        return (int)(long)(command.ExecuteScalar() ?? 0L);
    }

    private const string Eligible = " WHERE id=1 AND project=$project AND expires>$now AND blocked=0 AND available>=$reserve";
    public bool Available => Included && CanReserve(Reserve);
    internal bool AudioAvailable => config["VoiceAi:Transcription"] == "true" && CanReserve(AudioReserve);
    private const string AudioEligible = Eligible + " AND ($project NOT LIKE 'audio:%' OR available<=5000000)";
    // Ein Abschnitt ist kürzer als eine Minute. Keine Erstattung ohne Abrechnungsbeleg.
    private const long AudioReserve = 4_500;
    internal bool TryReserveAudio() => config["VoiceAi:Transcription"] == "true" &&
        Execute("UPDATE allowance SET available=available-$reserve, attempts=attempts+1" +
            AudioEligible + " RETURNING 1", reserve: AudioReserve) == 1;

    private bool CanReserve(long reserve)
    {
        try { return Execute("SELECT 1 FROM allowance" + (reserve == AudioReserve ? AudioEligible : Eligible), reserve: reserve) == 1; }
        catch (Exception ex) when (ex is SqliteException or IOException or ArgumentException) { return false; }
    }

    // Single atomic update before HTTP. A timeout, crash or unusable receipt keeps the reservation.
    internal bool TryReserve() => Included && Execute("UPDATE allowance SET available=available-$reserve, attempts=attempts+1" +
        Eligible + " RETURNING 1") == 1;

    internal void Block() => Execute("UPDATE allowance SET blocked=1 WHERE id=1 AND project=$project RETURNING 1");

    internal void SettleAudio(int pcmBytes, double reportedSeconds)
    {
        if (!double.IsFinite(reportedSeconds) || reportedSeconds <= 0) return;
        if (reportedSeconds > 60) { Block(); return; }
        // 0,0045 USD/Minute. Auf volle Sekunden aufrunden und nie weniger als die übertragene Dauer buchen.
        var seconds = Math.Ceiling(Math.Max(reportedSeconds, (double)pcmBytes / VoiceTranscriber.BytesPerSecond));
        var refund = AudioReserve - 75L * (long)seconds;
        Execute("UPDATE allowance SET available=available+$refund WHERE id=1 AND project=$project RETURNING 1", refund);
    }

    internal void Settle(int input, int output)
    {
        if (input <= 0 || output <= 0) return;
        // GPT-6.3 Astra, standard short context. Count cached input as full price.
        long used = 8L * input + 40L * output;
        if (used > Reserve) { Block(); return; }
        Execute("UPDATE allowance SET available=available+$refund WHERE id=1 AND project=$project RETURNING 1", Reserve - used);
    }
}

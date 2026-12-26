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

    private bool Configured => config["VoiceAi:IncludedOnly"] == "true" &&
        Key?.StartsWith("sk-proj-", StringComparison.Ordinal) == true && Key.Length > 10 &&
        Project?.StartsWith("proj_", StringComparison.Ordinal) == true &&
        path != null && Path.IsPathFullyQualified(path);

    private int Execute(string sql, long refund = 0)
    {
        if (!Configured) return 0;
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false, DefaultTimeout = 1
        }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$project", Project!);
        command.Parameters.AddWithValue("$now", clock.GetUtcNow().AddMinutes(5).ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$reserve", Reserve);
        command.Parameters.AddWithValue("$refund", refund);
        return (int)(long)(command.ExecuteScalar() ?? 0L);
    }

    private const string Eligible = " WHERE id=1 AND project=$project AND expires>$now AND blocked=0 AND available>=$reserve";
    public bool Available
    {
        get
        {
            try { return Execute("SELECT 1 FROM allowance" + Eligible) == 1; }
            catch (Exception ex) when (ex is SqliteException or IOException or ArgumentException) { return false; }
        }
    }

    // Single atomic update before HTTP. A timeout, crash or unusable receipt keeps the reservation.
    internal bool TryReserve() => Execute("UPDATE allowance SET available=available-$reserve, attempts=attempts+1" +
        Eligible + " RETURNING 1") == 1;

    internal void Block() => Execute("UPDATE allowance SET blocked=1 WHERE id=1 AND project=$project RETURNING 1");

    internal void Settle(int input, int output)
    {
        if (input <= 0 || output <= 0) return;
        // GPT-6.3 Astra, standard short context. Count cached input as full price.
        long used = 8L * input + 40L * output;
        if (used > Reserve) { Block(); return; }
        Execute("UPDATE allowance SET available=available+$refund WHERE id=1 AND project=$project RETURNING 1", Reserve - used);
    }
}

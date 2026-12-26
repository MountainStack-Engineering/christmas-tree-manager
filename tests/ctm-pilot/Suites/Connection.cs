/// <summary>
/// Issue #50: Die Diagnosezeilen der beiden Datenkontexte nennen Kontext und Anbieter, aber keine Verbindungsdaten.
/// Der Test löst beide echten Kontexte der App in einem frischen Dienstbereich auf und liest die Konsolenausgabe, bevor
/// der Filter des Laufs (WithoutConnectionLines) sie sieht. Für PostgreSQL stellt er die Konfiguration der laufenden App
/// kurz auf eindeutig markierte Testwerte um; ein Kontext öffnet beim Auflösen keine Verbindung, ein Server ist nicht nötig.
/// Die Testberichte nennen keine Rohwerte, nur die Namen der gefundenen Werte.
/// </summary>
static class ConnectionLogExamples
{
    public const string Package = "#50";
    public static readonly string[] Ids = ["I50-AC1", "I50-AC2"];

    private const string ProviderKey = "DatabaseProvider";
    private const string ConnectionKey = "ConnectionStrings:Application";

    public static async Task Run(Checks checks)
    {
        await Store.RunWithApp(checks, "Startprotokoll ohne Verbindungsdaten (#50): SQLite, I50-AC1", (_, app) =>
        {
            Sqlite(app, checks);
            return Task.CompletedTask;
        });
        await Store.RunWithApp(checks, "Startprotokoll ohne Verbindungsdaten (#50): PostgreSQL, I50-AC2", (_, app) =>
        {
            Postgres(app, checks);
            return Task.CompletedTask;
        });
    }

    private static void Sqlite(AppBackend app, Checks checks)
    {
        var configuration = app.Services.GetRequiredService<IConfiguration>();
        var connection = configuration[ConnectionKey] ?? string.Empty;
        var file = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connection).DataSource;
        var (lines, providers) = Resolve(app);
        var forbidden = new (string Name, string Value)[]
        {
            ("Verbindungszeichenfolge", connection), ("Dateipfad", file), ("Verzeichnis", Path.GetDirectoryName(file) ?? file),
            ("Dateiname", Path.GetFileName(file)), ("Schlüssel Data Source", "Data Source"), ("Wort ConnectionString", "ConnectionString")
        };

        checks.That("I50-AC1", "Gegeben: Die App läuft mit SQLite auf einer synthetischen Datei im temporären Verzeichnis; beide Kontexte nutzen SQLite",
            configuration[ProviderKey] == DatabaseProvider.Sqlite.Name && file.Length > 0 && File.Exists(file) && providers.All(provider => provider == "Microsoft.EntityFrameworkCore.Sqlite"),
            $"Anbieter={configuration[ProviderKey]}, Datei vorhanden={File.Exists(file)}, Kontexte={string.Join(", ", providers)}");
        checks.That("I50-AC1", "Die ungefilterte Ausgabe beim Auflösen beider Kontexte ist genau „[ApplicationDbContext] Use DatabaseProvider.Sqlite“ und „[IdentityDbContext] Use DatabaseProvider.Sqlite“",
            lines.SequenceEqual(["[ApplicationDbContext] Use DatabaseProvider.Sqlite", "[IdentityDbContext] Use DatabaseProvider.Sqlite"]), Redacted(lines, forbidden));
        var found = Found(lines, forbidden);
        checks.That("I50-AC1", "Keine der beiden Zeilen enthält Verbindungszeichenfolge, Dateipfad, Verzeichnis oder Dateiname der Datenbank",
            lines.Count == 2 && found.Count == 0, $"Zeilen={lines.Count}, gefunden: {string.Join(", ", found)}");
    }

    private static void Postgres(AppBackend app, Checks checks)
    {
        // Eindeutige Marken je Lauf; sie stehen nirgends sonst und gehören zu keinem echten Server.
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var server = $"i50-server-{suffix}";
        var database = $"i50-datenbank-{suffix}";
        var user = $"i50-benutzer-{suffix}";
        var secret = $"i50-kennwortmarke-{suffix}";
        var connection = new Npgsql.NpgsqlConnectionStringBuilder { Host = server, Database = database, Username = user, Password = secret }.ConnectionString;

        var configuration = app.Services.GetRequiredService<IConfiguration>();
        var previousProvider = configuration[ProviderKey];
        var previousConnection = configuration[ConnectionKey];
        List<string> lines;
        List<string> providers;
        try
        {
            configuration[ProviderKey] = DatabaseProvider.Postgres.Name;
            configuration[ConnectionKey] = connection;
            (lines, providers) = Resolve(app);
        }
        finally
        {
            configuration[ProviderKey] = previousProvider;
            configuration[ConnectionKey] = previousConnection;
        }
        var (afterwards, afterwardsProviders) = Resolve(app);
        var forbidden = new (string Name, string Value)[]
        {
            ("Verbindungszeichenfolge", connection), ("Server", server), ("Datenbankname", database), ("Benutzername", user), ("Passwort", secret),
            ("gemeinsame Marke", suffix), ("Wort ConnectionString", "ConnectionString")
        };

        checks.That("I50-AC2", "Gegeben: Mit DatabaseProvider Postgres und markierten Testwerten für Server, Datenbank, Benutzer und Passwort lösen beide Kontexte mit Npgsql auf, ohne Datenbankzugriff",
            providers.Count == 2 && providers.All(provider => provider == "Npgsql.EntityFrameworkCore.PostgreSQL"), $"Kontexte={string.Join(", ", providers)}");
        checks.That("I50-AC2", "Die ungefilterte Ausgabe beim Auflösen beider Kontexte ist genau „[ApplicationDbContext] Use DatabaseProvider.Postgres“ und „[IdentityDbContext] Use DatabaseProvider.Postgres“",
            lines.SequenceEqual(["[ApplicationDbContext] Use DatabaseProvider.Postgres", "[IdentityDbContext] Use DatabaseProvider.Postgres"]), Redacted(lines, forbidden));
        var found = Found(lines, forbidden);
        checks.That("I50-AC2", "Keine der beiden Zeilen enthält Verbindungszeichenfolge, Server, Datenbankname, Benutzername oder Passwort",
            lines.Count == 2 && found.Count == 0, $"Zeilen={lines.Count}, gefunden: {string.Join(", ", found)}");
        checks.That("I50-AC2", "Danach hat die App wieder ihre SQLite-Konfiguration: Beide Kontexte nutzen SQLite und melden „Use DatabaseProvider.Sqlite“",
            configuration[ProviderKey] == previousProvider && configuration[ConnectionKey] == previousConnection
            && afterwardsProviders.All(provider => provider == "Microsoft.EntityFrameworkCore.Sqlite")
            && afterwards.SequenceEqual(["[ApplicationDbContext] Use DatabaseProvider.Sqlite", "[IdentityDbContext] Use DatabaseProvider.Sqlite"]),
            $"Kontexte={string.Join(", ", afterwardsProviders)}, {Redacted(afterwards, [.. forbidden, ("SQLite-Verbindungszeichenfolge", previousConnection ?? string.Empty),
                ("SQLite-Dateipfad", new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(previousConnection).DataSource)])}");
    }

    /// <summary>Löst beide Kontexte in einem frischen Dienstbereich der App auf und liefert die Konsolenzeilen dabei, ungefiltert.</summary>
    private static (List<string> Lines, List<string> Providers) Resolve(AppBackend app)
    {
        var previous = Console.Out;
        using var capture = new StringWriter(CultureInfo.InvariantCulture);
        var providers = new List<string>();
        Console.SetOut(capture);
        try
        {
            using var scope = app.Services.CreateScope();
            providers.Add(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ProviderName ?? string.Empty);
            providers.Add(scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.ProviderName ?? string.Empty);
        }
        finally
        {
            Console.SetOut(previous);
        }
        return (capture.ToString().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).ToList(), providers);
    }

    private static List<string> Found(List<string> lines, (string Name, string Value)[] forbidden) =>
        forbidden.Where(item => item.Value.Length > 0 && lines.Any(line => line.Contains(item.Value, StringComparison.OrdinalIgnoreCase))).Select(item => item.Name).ToList();

    /// <summary>Die Zeilen für den Bericht, jeder verbotene Wert durch seinen Namen ersetzt.</summary>
    private static string Redacted(List<string> lines, (string Name, string Value)[] forbidden) =>
        "Zeilen: " + string.Join(" | ", lines.Select(line => forbidden.Where(item => item.Value.Length > 0).OrderByDescending(item => item.Value.Length)
            .Aggregate(line, (text, item) => text.Replace(item.Value, $"<{item.Name}>", StringComparison.OrdinalIgnoreCase))));
}

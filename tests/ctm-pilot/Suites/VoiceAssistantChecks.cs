using Microsoft.Data.Sqlite;

static class VoiceAssistantChecks
{
    private sealed class FakeOpenAi : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        public int Calls;
        public bool Contract = true;
        public string Trees = "drei Bäume";
        public string? Error;
        public bool Uncertain;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref Calls);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(token));
            var json = body.RootElement;
            Contract &= request.Method == HttpMethod.Post && request.RequestUri?.AbsoluteUri == "https://api.openai.com/v1/responses"
                && request.Headers.GetValues("OpenAI-Project").Single() == "proj_ctm" &&
                json.GetProperty("model").GetString() == "gpt-6.3-astra" &&
                json.GetProperty("reasoning").GetProperty("effort").GetString() == "low" &&
                !json.GetProperty("store").GetBoolean() && json.GetProperty("input").GetString() == Speech &&
                json.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean();
            if (Error == "timeout") throw new TaskCanceledException();
            if (Error != null)
                return new(System.Net.HttpStatusCode.TooManyRequests)
                { Content = new StringContent(JsonSerializer.Serialize(new { error = new { code = Error } })) };
            var text = JsonSerializer.Serialize(new { name = "Anna Sommer", strasse = "Ahornweg", hausnummer = "sieben B",
                baeume = Trees, betrag = "neun Euro", annahmestelle = "", hinweis = "im Hof", unsicher = Uncertain });
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    status = "completed", usage = new { input_tokens = 500, output_tokens = 200 },
                    output = new[] { new { type = "message", content = new[] { new { type = "output_text", text } } } }
                }))
            };
        }
    }

    private sealed class SeasonClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeAudio : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        public int Calls;
        public bool Contract = true;
        public bool Denied, Receipt;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref Calls);
            var form = (MultipartFormDataContent)request.Content!;
            var fields = form.ToLookup(part => part.Headers.ContentDisposition!.Name!.Trim('"'));
            var file = fields["file"].Single();
            var bytes = await file.ReadAsByteArrayAsync(token);
            Contract &= request.RequestUri?.AbsoluteUri == "https://api.openai.com/v1/audio/transcriptions" &&
                request.Method == HttpMethod.Post && request.Headers.Authorization?.Scheme == "Bearer" &&
                request.Headers.GetValues("OpenAI-Project").Single() == "proj_ctm" &&
                await fields["model"].Single().ReadAsStringAsync(token) == "gpt-transcribe" &&
                await fields["languages[]"].Single().ReadAsStringAsync(token) == "de" &&
                fields["keywords[]"].Count() > 0 && file.Headers.ContentType?.MediaType == "audio/wav" &&
                bytes.Length == 32044 && bytes.AsSpan().StartsWith("RIFF"u8) &&
                BitConverter.ToInt32(bytes, 24) == 16000 && BitConverter.ToInt32(bytes, 40) == 32000;
            if (Denied) return new(System.Net.HttpStatusCode.Forbidden);
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(Receipt
                    ? JsonSerializer.Serialize(new { text = Speech, usage = new { type = "duration", seconds = 1.1 } })
                    : JsonSerializer.Serialize(new { text = Speech }))
            };
        }
    }

    private const string Speech = "Also die Anna Sommer aus dem Ahornweg sieben B hat zwei Bäume, nein doch drei Bäume, insgesamt neun Euro. Baum liegt im Hof.";
    internal static async Task Run(IServiceProvider services, Checks checks)
    {
        var path = Path.Combine(Path.GetTempPath(), $"ctm-voice-{Guid.NewGuid():N}.sqlite");
        long Sql(string statement)
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = statement;
            return (long)(cmd.ExecuteScalar() ?? 0L);
        }
        try
        {
            using var fake = new FakeOpenAi();
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["VoiceAi:IncludedOnly"] = "true", ["VoiceAi:Project"] = "proj_ctm",
                ["VoiceAi:ApiKey"] = "sk-proj-synthetic", ["VoiceAi:Ledger"] = path
            }).Build();
            var allowance = new VoiceAllowance(config, TimeProvider.System);
            async Task<VoiceReading> Say(string account, VoiceAllowance? budget = null)
            {
                await using var scope = services.CreateAsyncScope();
                var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, account)], "Pilot"));
                await scope.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
                var ai = new VoiceAssistant(budget ?? allowance, fake, scope.ServiceProvider.GetRequiredService<AccessService>());
                return await ai.ReadAsync(Speech, CancellationToken.None);
            }
            checks.That("AC6", "Ohne freigegebenen Guthabenbestand bleibt das Diktat lokal",
                !(await Say(Accounts.Orga)).Assisted && fake.Calls == 0 && !File.Exists(path), "");
            Sql("CREATE TABLE allowance(id INTEGER,project TEXT,expires INTEGER,available INTEGER,attempts INTEGER,blocked INTEGER);" +
                "INSERT INTO allowance VALUES(1,'proj_ctm',unixepoch()+3600,1000000,0,0)");
            config["VoiceAi:IncludedOnly"] = "false";
            checks.That("AC6", "Ein Schlüssel allein aktiviert keine externe Auswertung",
                !(await Say(Accounts.Orga)).Assisted && fake.Calls == 0, "");
            config["VoiceAi:IncludedOnly"] = "true";
            bool refused = false;
            try { await Say(Accounts.TeamNord); } catch (AccessDeniedException) { refused = true; }
            checks.That("AC6", "Ohne Erfassungsrecht weder Anfrage noch Budgetverbrauch",
                refused && fake.Calls == 0 && Sql("SELECT attempts FROM allowance") == 0, "");
            var result = await Say(Accounts.Annahme);
            var form = VoiceIntake.EmptyAfter(PickupForm.CreateDefault(DateTime.Today, "p"));
            var dialog = new VoiceIntake();
            checks.That("AC6", "Astra Low ordnet nur zitierte Felder zu, CTM prüft die korrigierte Anmeldung",
                fake.Contract && result.Assisted && result.Text != null &&
                dialog.Read(form, [new Street { Id = "a", Name = "Ahornweg", HighestHouseNumber = 20 }],
                    [new RegistrationPoint { Id = "p", Name = "Feuerwehr" }], result.Text) == null &&
                form.Customer == "Anna Sommer" && form.TreeCount == "3" && form.Housenumber == "7" &&
                form.Donation == "9" && form.Comment == "im Hof" &&
                Sql("SELECT available FROM allowance") == 988000, "");
            fake.Trees = "vier Bäume";
            checks.That("AC6", "Nicht diktierte Baumzahl wird verworfen", (await Say(Accounts.Orga)).Uncertain, "");
            fake.Trees = "drei Bäume";
            fake.Uncertain = true;
            checks.That("AC6", "Unsichere Rückmeldung führt nicht zum Speichern", (await Say(Accounts.Orga)).Uncertain, "");
            fake.Uncertain = false;
            fake.Error = "timeout";
            long before = Sql("SELECT available FROM allowance");
            checks.That("AC6", "Zeitüberschreitung lässt die Reservierung stehen und liefert genau das lokale Diktat",
                await Say(Accounts.Orga) == new VoiceReading(Speech, false) &&
                Sql("SELECT available FROM allowance") == before - 200000, "");
            Sql("UPDATE allowance SET available=200000");
            var concurrent = await Task.WhenAll(Say(Accounts.Orga), Say(Accounts.Annahme));
            checks.That("AC6", "Bei konkurrierenden Diktaten wird der letzte Betrag genau einmal reserviert",
                concurrent.All(r => !r.Assisted) && Sql("SELECT available FROM allowance") == 0 &&
                fake.Calls == 5 && !new VoiceAllowance(config, TimeProvider.System).Available, "");
            Sql("UPDATE allowance SET available=900000,expires=unixepoch()+20");
            checks.That("AC6", "Kurz vor Ablauf wird kein Diktat mehr übermittelt", !allowance.Available, "");
            Sql("UPDATE allowance SET expires=unixepoch()+3600");
            fake.Error = "credit_balance_exhausted";
            await Say(Accounts.Annahme);
            await Say(Accounts.Orga);
            checks.That("AC6", "Aufgebrauchtes Guthaben sperrt weitere Anfragen auch nach einem Neustart",
                !new VoiceAllowance(config, TimeProvider.System).Available && fake.Calls == 6, "");

            using var audio = new FakeAudio();
            async Task<string?> Listen(string account, int length = 32000)
            {
                await using var scope = services.CreateAsyncScope();
                var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, account)], "Pilot"));
                await scope.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
                var model = new VoiceTranscriber(allowance, audio, scope.ServiceProvider.GetRequiredService<AccessService>());
                return await model.TranscribeAsync(new byte[length], CancellationToken.None);
            }
            Sql("UPDATE allowance SET blocked=0,available=9000,attempts=0");
            checks.That("AC6", "Textfreigabe erlaubt keine Audioübertragung",
                await Listen(Accounts.Orga) == null && audio.Calls == 0, "");
            config["VoiceAi:Transcription"] = "true";
            checks.That("AC6", "Ungültige Audioabschnitte und Konten ohne Erfassungsrecht verbrauchen kein Kontingent",
                await Listen(Accounts.TeamNord) == null && await Listen(Accounts.Orga, 17) == null &&
                await Listen(Accounts.Orga, VoiceTranscriber.MaxBytes + 2) == null &&
                await Listen(Accounts.Orga, 32001) == null && audio.Calls == 0 && Sql("SELECT attempts FROM allowance") == 0, "");
            checks.That("AC6", "Deutsches GPT-Transcribe erhält ausschließlich einen begrenzten WAV-Abschnitt und Fachbegriffe",
                await Listen(Accounts.Annahme) == Speech && audio.Contract && audio.Calls == 1 &&
                Sql("SELECT available FROM allowance") == 4500, "");
            var last = await Task.WhenAll(Listen(Accounts.Annahme), Listen(Accounts.Orga));
            checks.That("AC6", "Der letzte Audiobetrag kann nur einmal verbraucht werden",
                last.Count(x => x == Speech) == 1 && audio.Calls == 2 && Sql("SELECT available FROM allowance") == 0, "");
            Sql("UPDATE allowance SET available=9000");
            audio.Denied = true;
            checks.That("AC6", "Bei abgelehntem Cloud-Zugang keine Wiederholung oder lokale Ersatzbuchung",
                await Listen(Accounts.Orga) == null && await Listen(Accounts.Orga) == null && audio.Calls == 3 &&
                Sql("SELECT blocked FROM allowance") == 1, "");

            config["VoiceAi:IncludedOnly"] = "false";
            config["VoiceAi:PaidSeason"] = "2027";
            config["Aktion:Abholtag"] = "2027-01-09";
            allowance = new VoiceAllowance(config, new SeasonClock());
            audio.Denied = false;
            audio.Receipt = true;
            Sql("UPDATE allowance SET blocked=0,available=5000000,expires=unixepoch('2027-06-30')");
            checks.That("AC6", "Das bezahlte Audiobudget nutzt kein anderes Kontingent",
                await Listen(Accounts.Orga) == null && audio.Calls == 3, "");
            Sql("UPDATE allowance SET project='audio:2027:proj_ctm',available=5000001");
            checks.That("AC6", "Mehr als fünf USD werden nicht freigegeben",
                await Listen(Accounts.Orga) == null && audio.Calls == 3, "");
            Sql("UPDATE allowance SET available=5000000");
            checks.That("AC6", "Saisonbudget nur für Audio, aufgerundete Dauer und mindestens die eigene Aufnahmelänge",
                !allowance.Available && await Listen(Accounts.Orga) == Speech && Sql("SELECT available FROM allowance") == 4999850 &&
                await Listen(Accounts.Orga, 96000) == Speech && Sql("SELECT available FROM allowance") == 4999625, "");
            config["Aktion:Abholtag"] = "2028-01-09";
            checks.That("AC6", "Kein Übertrag des bezahlten Kontingents in eine neue Saison",
                await Listen(Accounts.Orga) == null && audio.Calls == 5, "");
        }
        finally { File.Delete(path); }
    }
}

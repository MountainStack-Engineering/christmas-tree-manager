sealed class PilotHttpServer : IServer
{
    private Func<IFeatureCollection, Task> process = null!;

    public IFeatureCollection Features { get; } = new FeatureCollection();

    public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull
    {
        process = async features =>
        {
            var context = application.CreateContext(features);
            Exception? error = null;
            try { await application.ProcessRequestAsync(context); }
            catch (Exception ex) { error = ex; throw; }
            finally { application.DisposeContext(context, error); }
        };
        return Task.CompletedTask;
    }

    public async Task<(int StatusCode, string Disposition, long Size)> Get(string path, string? cookie = null)
    {
        using var body = new MemoryStream();
        // Eine Adresse mit Abfrageteil kommt wie vom Browser: Pfad entschlüsselt, der Abfrageteil so, wie er im Link steht.
        var address = path.Split('?', 2);
        var request = new HttpRequestFeature { Method = "GET", Scheme = "https", Path = Uri.UnescapeDataString(address[0]), QueryString = address.Length == 2 ? "?" + address[1] : string.Empty };
        request.Headers.Host = "ctm.test";
        if (cookie is not null) request.Headers.Cookie = cookie;
        var response = new HttpResponseFeature();
        var features = new FeatureCollection();
        features.Set<IHttpRequestFeature>(request);
        features.Set<IHttpResponseFeature>(response);
        features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(body));
        await process(features);
        return (response.StatusCode, response.Headers.ContentDisposition.ToString(), body.Length);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public void Dispose() { }
}

/// <summary>Liest die sichtbaren Textoperatoren der QuestPDF-Testausgaben des Piloten.</summary>
static class PdfText
{
    public static string Read(Stream file)
    {
        using var buffer = new MemoryStream();
        file.CopyTo(buffer);
        var pdf = Encoding.Latin1.GetString(buffer.ToArray());
        if (!pdf.StartsWith("%PDF-", StringComparison.Ordinal)) throw new InvalidDataException("PDF-Kopf fehlt.");

        var objects = Regex.Matches(pdf, @"(?m)^(\d+) 0 obj\r?\n(.*?)\r?\nendobj", RegexOptions.Singleline)
            .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);
        var fonts = new Dictionary<string, Dictionary<string, string>>();
        foreach (Match reference in Regex.Matches(pdf, @"/(F\d+)\s+(\d+) 0 R"))
        {
            var font = reference.Groups[1].Value;
            if (fonts.ContainsKey(font)) continue;
            var mapId = Regex.Match(objects[reference.Groups[2].Value], @"/ToUnicode\s+(\d+) 0 R");
            if (mapId.Success) fonts.Add(font, ReadMap(DecodeStream(objects[mapId.Groups[1].Value])));
        }

        var text = new StringBuilder();
        foreach (Match content in Regex.Matches(pdf, @"/Contents\s+(\d+) 0 R"))
        {
            var stream = DecodeStream(objects[content.Groups[1].Value]);
            Dictionary<string, string>? map = null;
            foreach (Match op in Regex.Matches(stream, @"/(F\d+)\s+[\d.]+\s+Tf|(?:<([0-9A-Fa-f]+)>\s*Tj|\[([^\]]*)\]\s*TJ)|(\bET\b)"))
            {
                if (op.Groups[1].Success)
                {
                    map = fonts.GetValueOrDefault(op.Groups[1].Value);
                }
                else if (op.Groups[4].Success)
                {
                    text.Append(' ');
                }
                else if (map is not null)
                {
                    var glyphs = op.Groups[2].Success ? new[] { op.Groups[2].Value }
                        : Regex.Matches(op.Groups[3].Value, @"<([0-9A-Fa-f]+)>").Select(match => match.Groups[1].Value);
                    foreach (var glyph in glyphs)
                    {
                        foreach (var code in Regex.Matches(glyph.ToUpperInvariant(), ".{4}").Select(match => match.Value))
                            text.Append(map.GetValueOrDefault(code, "\uFFFD"));
                    }
                }
            }
        }
        return Regex.Replace(text.ToString(), @"\s+", " ").Trim();
    }

    /// <summary>Ein zusammenhängendes Textstück des Ausdrucks mit seinem Anfang auf der Seite, in Punkt von links und von oben.</summary>
    public sealed record Run(string Text, double X, double Top);

    /// <summary>
    /// Die Zeilen des Ausdrucks von oben nach unten, je Zeile die Textstücke von links nach rechts. Textstücke gehören zur
    /// selben Zeile, wenn ihre Grundlinien höchstens <paramref name="tolerance"/> Punkt auseinanderliegen.
    /// </summary>
    public static List<List<Run>> Lines(Stream file, double tolerance = 4)
    {
        var lines = new List<List<Run>>();
        foreach (var run in Pages(file).SelectMany(page => page).OrderBy(run => run.Top).ThenBy(run => run.X))
        {
            if (lines.Count > 0 && Math.Abs(lines[^1][0].Top - run.Top) <= tolerance) lines[^1].Add(run);
            else lines.Add([run]);
        }
        return lines.Select(line => line.OrderBy(run => run.X).ToList()).ToList();
    }

    public static string LineText(IEnumerable<Run> line) => string.Join(" ", line.Select(run => run.Text));

    /// <summary>
    /// Liest die Textstücke samt Position: verfolgt die Transformationsmatrix (q, Q, cm) und die Textmatrix (Tm) des
    /// Inhaltsstroms. Ein Textstück reicht von BT bis ET; seine Position ist der Anfang der Grundlinie.
    /// </summary>
    public static List<Run> Runs(Stream file) => Pages(file).SelectMany(page => page).ToList();

    public static List<List<Run>> Pages(Stream file)
    {
        using var buffer = new MemoryStream();
        file.CopyTo(buffer);
        var pdf = Encoding.Latin1.GetString(buffer.ToArray());
        if (!pdf.StartsWith("%PDF-", StringComparison.Ordinal)) throw new InvalidDataException("PDF-Kopf fehlt.");

        var objects = Regex.Matches(pdf, @"(?m)^(\d+) 0 obj\r?\n(.*?)\r?\nendobj", RegexOptions.Singleline)
            .ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);
        var fonts = new Dictionary<string, Dictionary<string, string>>();
        foreach (Match reference in Regex.Matches(pdf, @"/(F\d+)\s+(\d+) 0 R"))
        {
            var font = reference.Groups[1].Value;
            if (fonts.ContainsKey(font)) continue;
            var mapId = Regex.Match(objects[reference.Groups[2].Value], @"/ToUnicode\s+(\d+) 0 R");
            if (mapId.Success) fonts.Add(font, ReadMap(DecodeStream(objects[mapId.Groups[1].Value])));
        }
        var height = Regex.Match(pdf, @"/MediaBox\s*\[\s*[\d.]+\s+[\d.]+\s+[\d.]+\s+([\d.]+)\s*\]") is { Success: true } box
            ? double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture) : throw new InvalidDataException("Seitengröße fehlt.");

        const string Number = @"(-?(?:\d+\.?\d*|\.\d+))";
        var matrix = string.Join(@"\s+", Enumerable.Repeat(Number, 6));
        var operators = new Regex($@"(?<save>(?<![\w/<])q(?![\w>]))|(?<restore>(?<![\w/<])Q(?![\w>]))|{matrix}\s+(?<kind>cm|Tm)(?![\w>])|/(?<font>F\d+)\s+[\d.]+\s+Tf|<(?<glyph>[0-9A-Fa-f]+)>\s*Tj|\[(?<glyphs>[^\]]*)\]\s*TJ|(?<begin>(?<![\w/<])BT(?![\w>]))|(?<end>(?<![\w/<])ET(?![\w>]))");
        var pages = new List<List<Run>>();
        foreach (Match content in Regex.Matches(pdf, @"/Contents\s+(\d+) 0 R"))
        {
            var runs = new List<Run>();
            pages.Add(runs);
            // Matrizen als (a, b, c, d, e, f); ein Punkt (x, y) liegt bei (a·x + c·y + e, b·x + d·y + f).
            double[] page = [1, 0, 0, 1, 0, 0];
            var saved = new Stack<double[]>();
            double[]? start = null;
            Dictionary<string, string>? map = null;
            StringBuilder? text = null;
            foreach (Match op in operators.Matches(DecodeStream(objects[content.Groups[1].Value])))
            {
                if (op.Groups["save"].Success) saved.Push(page);
                else if (op.Groups["restore"].Success) page = saved.Count > 0 ? saved.Pop() : page;
                else if (op.Groups["kind"].Success)
                {
                    var m = Enumerable.Range(1, 6).Select(index => double.Parse(op.Groups[index].Value, CultureInfo.InvariantCulture)).ToArray();
                    if (op.Groups["kind"].Value == "cm")
                        page = [m[0] * page[0] + m[1] * page[2], m[0] * page[1] + m[1] * page[3], m[2] * page[0] + m[3] * page[2], m[2] * page[1] + m[3] * page[3],
                            m[4] * page[0] + m[5] * page[2] + page[4], m[4] * page[1] + m[5] * page[3] + page[5]];
                    else if (text is not null && start is null)
                        start = [page[0] * m[4] + page[2] * m[5] + page[4], page[1] * m[4] + page[3] * m[5] + page[5]];
                }
                else if (op.Groups["font"].Success) map = fonts.GetValueOrDefault(op.Groups["font"].Value);
                else if (op.Groups["begin"].Success) (text, start) = (new StringBuilder(), null);
                else if (op.Groups["end"].Success)
                {
                    if (text is not null && text.ToString().Trim() is { Length: > 0 } shown)
                        runs.Add(new Run(shown, start?[0] ?? page[4], height - (start?[1] ?? page[5])));
                    text = null;
                }
                else if (map is not null && text is not null)
                {
                    var glyphs = op.Groups["glyph"].Success ? new[] { op.Groups["glyph"].Value }
                        : Regex.Matches(op.Groups["glyphs"].Value, @"<([0-9A-Fa-f]+)>").Select(match => match.Groups[1].Value);
                    foreach (var glyph in glyphs)
                    {
                        foreach (var code in Regex.Matches(glyph.ToUpperInvariant(), ".{4}").Select(match => match.Value))
                            text.Append(map.GetValueOrDefault(code, "\uFFFD"));
                    }
                }
            }
        }
        return pages;
    }

    private static string DecodeStream(string obj)
    {
        var marker = Regex.Match(obj, @"\bstream\r?\n");
        if (!marker.Success) throw new InvalidDataException("PDF-Stream fehlt.");
        var length = Regex.Match(obj[..marker.Index], @"/Length\s+(\d+)");
        if (!length.Success) throw new InvalidDataException("PDF-Stream ohne Längenangabe.");

        var data = obj.Substring(marker.Index + marker.Length, int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture));
        if (!obj[..marker.Index].Contains("/FlateDecode")) return data;

        using var bytes = new MemoryStream(Encoding.Latin1.GetBytes(data));
        using var inflater = new ZLibStream(bytes, CompressionMode.Decompress);
        using var decoded = new StreamReader(inflater, Encoding.Latin1);
        return decoded.ReadToEnd();
    }

    private static Dictionary<string, string> ReadMap(string cmap)
    {
        var map = new Dictionary<string, string>();
        foreach (Match block in Regex.Matches(cmap, "beginbfchar(.*?)endbfchar", RegexOptions.Singleline))
        {
            foreach (Match entry in Regex.Matches(block.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
                map[entry.Groups[1].Value.ToUpperInvariant()] = Encoding.BigEndianUnicode.GetString(Convert.FromHexString(entry.Groups[2].Value));
        }
        foreach (Match block in Regex.Matches(cmap, "beginbfrange(.*?)endbfrange", RegexOptions.Singleline))
        {
            foreach (Match entry in Regex.Matches(block.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
            {
                var low = Convert.ToInt32(entry.Groups[1].Value, 16);
                var high = Convert.ToInt32(entry.Groups[2].Value, 16);
                var first = Convert.ToInt32(entry.Groups[3].Value, 16);
                for (var code = low; code <= high; code++)
                    map[code.ToString("X4", CultureInfo.InvariantCulture)] = char.ConvertFromUtf32(first + code - low);
            }
        }
        return map;
    }
}

/// <summary>Rendert die Touransicht für eine Tour in einem eigenen Scope (neuer Datenkontext).</summary>
static class TourView
{
    public record Row(string Id, string Address, string Count);

    public static async Task<List<Row>> Rows(IServiceProvider services, string collectionTourId)
    {
        await using var scope = services.CreateAsyncScope();
        await using var renderer = new PilotRenderer(scope.ServiceProvider);
        var id = await renderer.RenderRoot<RegistrationsForCollectionTour>(new() { ["collectionTourId"] = collectionTourId });
        var tree = await renderer.Tree(id);

        return tree.All(node => node.HasClass("ctm-tour-street"))
            .SelectMany(street => street.All(node => node.HasClass("ctm-tour-pickup")))
            .Select(card => new Row(card.Attr("data-pickup-id")!,
                card.All(node => node.HasClass("ctm-tour-address")).Single().Text().Trim(),
                card.All(node => node.HasClass("ctm-tour-trees")).Single().Text().Trim().Split(' ')[0]))
            .ToList();
    }
}

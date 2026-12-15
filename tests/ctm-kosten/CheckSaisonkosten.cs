#:property TargetFramework=net10.0
#:property PublishAot=false

// Issue #51: Nachrechnung des Saisonfalls Feuerwehr Traunstein in AC5 der Projektanalyse
// (docs/product/ctm-projektanalyse.md). Aufruf aus dem Repository-Wurzelverzeichnis:
//   dotnet run --file tests/ctm-kosten/CheckSaisonkosten.cs
// Optional erster Parameter: Pfad zur Projektanalyse. Exitcode 0 nur, wenn alle Fälle bestehen.
//
// I51-AC1  42 Tage vom 1.12. bis einschließlich 11.1., 1.008 Stunden, höchstens 3 Sitzungen, aktive Stunden gesondert.
// I51-AC2  Eurotabelle mit App, Datenbank, Sicherung, Wiederherstellung und Restjahr; Zeilen- und Spaltensummen,
//          Umsatzsteuer und Brutto stimmen; Beträge folgen aus den Tarifen der Tariftabelle und dem EZB-Kurs.
// I51-AC3  Preisstand, Quellen, Region, meterId, Einheit, Steuer, Freimengen und Schätzungen sind ausgewiesen;
//          EUR-Werte der API gelten als Referenz, gerundete 0,0000 nicht als Nullpreis (F2).

using System.Globalization;
using System.Text.RegularExpressions;

var path = args.Length > 0 ? args[0] : Path.Combine("docs", "product", "ctm-projektanalyse.md");
var text = File.ReadAllText(path);
var failures = new List<string>();
void Check(string id, bool ok, string what)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {id}: {what}");
    if (!ok) failures.Add($"{id}: {what}");
}

var start = text.IndexOf("### Saisonfall Feuerwehr Traunstein", StringComparison.Ordinal);
Check("I51-AC1", start >= 0, "Saisonabschnitt vorhanden");
if (start < 0) return Finish();
var end = text.IndexOf("\n### ", start + 5, StringComparison.Ordinal);
var section = end < 0 ? text[start..] : text[start..end];

var tables = ParseTables(section);
List<string>? Row(string first) =>
    tables.SelectMany(t => t).FirstOrDefault(r => Plain(r[0]) == first || Plain(r[0]).StartsWith(first + " ", StringComparison.Ordinal));

// I51-AC1
var days = new DateOnly(2027, 1, 11).DayNumber - new DateOnly(2026, 12, 1).DayNumber + 1;
Check("I51-AC1", days == 42, $"Kalender: 1.12.2026 bis 11.1.2027 inklusive = {days} Tage");
var dayRow = Row("Tage, beide Grenztage mitgezählt");
Check("I51-AC1", dayRow is not null && Num(dayRow[1]) == 31 && Num(dayRow[2]) == 11 && Num(dayRow[3]) == days, "Tageszeile 31 + 11 = 42");
var hourRow = Row("Verfügbare Stunden der warmen Replik (Tage × 24)");
Check("I51-AC1", hourRow is not null && Num(hourRow[1]) == 744 && Num(hourRow[2]) == 264 && Num(hourRow[3]) == days * 24, "Stunden 744 + 264 = 1.008");
var sessionRow = Row("Gleichzeitige Sitzungen, höchstens");
Check("I51-AC1", sessionRow is not null && sessionRow.Skip(1).All(c => Num(c) == 3), "höchstens 3 gleichzeitige Sitzungen");
var activeRow = Row("Angenommene aktive Stunden");
Check("I51-AC1", activeRow is not null && activeRow[0].Contains("**Schätzung**") && activeRow[1].EndsWith("= 120") && activeRow[2].EndsWith("= 64") && Num(activeRow[3]) == 184,
    "aktive Stunden 120 und 64 gesondert und als Schätzung ausgewiesen");

// I51-AC3: Preisstand, Kurs, Region, Tariftabelle
var rateMatch = Regex.Match(section, @"1 EUR = (\d+,\d+) USD");
Check("I51-AC3", rateMatch.Success, "EZB-Kurs ausgewiesen");
var rate = rateMatch.Success ? Num(rateMatch.Groups[1].Value) : 1m;
Check("I51-AC3", Regex.IsMatch(section, @"EZB-Referenzkurs\]\(https://[^)]+\) vom \d{2}\.\d{2}\.\d{4}"), "EZB-Quelle mit Datum");
Check("I51-AC3", Regex.IsMatch(section, @"Preisstand \d{2}\.\d{2}\.\d{4}"), "Preisstand mit Datum");
Check("I51-AC3", section.Contains("armRegionName eq 'westeurope'") && section.Contains("Rechenregion West Europe (**Schätzung**"), "Rechenregion West Europe als Schätzung");
Check("I51-AC3", section.Contains("Umsatzsteuer 19 %") && section.Contains("Nettopreise ohne Umsatzsteuer"), "Steueransatz ausgewiesen");
Check("I51-AC3", section.Contains("B2afs v2 (2 vCores, 2 GiB, **Schätzung**"), "DB-Rechengröße als Schätzung gekennzeichnet");

// F2: EUR-Werte der API sind Referenzwerte, gerundete Nullanzeigen sind kein Nullpreis, keine Abopreis-Zusicherung.
Check("I51-AC3", !section.Contains("zahlt diese Preise") && !section.Contains("EUR-Liste"), "keine Zusicherung, ein EUR-Abo zahle die API-Werte");
Check("I51-AC3", section.Contains("nur Referenzwerte für Budgetschätzungen") && section.Contains("kein verbindliches Angebot"),
    "EUR-Spalte als Referenz und Rechnung als unverbindliche Schätzung gekennzeichnet");
Check("I51-AC3", section.Contains("Anzeige ist eine Rundung und kein Nullpreis") && section.Contains("oberhalb der Monatsfreimenge ab"),
    "gerundete 0,0000 von tatsächlichen Nullkosten abgegrenzt");

var tariffs = new Dictionary<string, decimal>();
var tariffTable = tables.FirstOrDefault(t => t.Count > 0 && t[0].Count > 4 && t[0][0] == "Tarif");
Check("I51-AC3", tariffTable is not null, "Tariftabelle vorhanden");
Check("I51-AC3", tariffTable is not null && tariffTable[0][6].StartsWith("EUR-Referenz", StringComparison.Ordinal), "Spalte EUR-Referenz statt Listenpreis");
foreach (var r in tariffTable?.Skip(1) ?? [])
    if (Num(r[6]) == 0)
        Check("I51-AC3", r[6].Contains("kein Nullpreis") && Num(r[4]) > 0, $"Tarif {Plain(r[0])}: gerundete EUR-Referenz 0,0000 als Rundung gekennzeichnet");
foreach (var r in tariffTable?.Skip(1) ?? [])
{
    var key = Plain(r[0]);
    var hasSource = r[8].Contains("](https://") || r[8].Contains("Quelle");
    var meter = Regex.IsMatch(r[2], @"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");
    var usd = Num(r[4]);
    var eur = Num(r[5]);
    var digits = r[5].Length - r[5].IndexOf(',') - 1;
    var converted = Math.Round(usd / rate, digits, MidpointRounding.AwayFromZero) == eur;
    Check("I51-AC3", meter && r[3].Length > 0 && hasSource && converted && r[8].Length > 0,
        $"Tarif {key}: meterId, Einheit, Quelle, Freimenge und {r[4]} USD ÷ Kurs = {r[5]} €");
    tariffs[key] = usd;
}
var required = new[] { "aCPU", "aRAM", "iCPU", "iRAM", "req", "pg", "disk", "backup" };
foreach (var k in required)
    Check("I51-AC3", tariffs.ContainsKey(k), $"Tarif {k} vorhanden");

// I51-AC2: Eurotabelle
var euro = tables.FirstOrDefault(t => t.Count > 0 && t[0].Count == 6 && t[0][0] == "Posten" && t[0][2] == "Saison €");
Check("I51-AC2", euro is not null, "Eurotabelle mit Saison, Restjahr und Jahr vorhanden");
if (euro is null || !required.All(tariffs.ContainsKey)) return Finish();
var items = new[] { "App (ACA)", "Datenbank Rechenzeit", "Datenbank Speicher", "Sicherung", "Wiederherstellung", "Nebendienste" };
var rows = euro.Skip(1).ToDictionary(r => Plain(r[0]), r => r);
decimal sSum = 0, rSum = 0, ySum = 0;
foreach (var name in items)
{
    var ok = rows.TryGetValue(name, out var r);
    Check("I51-AC2", ok, $"Posten {name} vorhanden");
    if (!ok) continue;
    var (s, rest, year) = (Num(r![2]), Num(r[4]), Num(r[5]));
    Check("I51-AC2", s + rest == year, $"{name}: {s} + {rest} = {year}");
    sSum += s; rSum += rest; ySum += year;
}
var net = rows.GetValueOrDefault("Summe netto");
var vat = rows.GetValueOrDefault("Umsatzsteuer 19 %");
var gross = rows.GetValueOrDefault("Summe brutto");
Check("I51-AC2", net is not null && Num(net[2]) == sSum && Num(net[4]) == rSum && Num(net[5]) == ySum && sSum + rSum == ySum,
    $"Summe netto {sSum} + {rSum} = {ySum}");
foreach (var (col, n) in new[] { (2, sSum), (4, rSum), (5, ySum) })
{
    var v = Math.Round(n * 0.19m, 2, MidpointRounding.AwayFromZero);
    Check("I51-AC2", vat is not null && gross is not null && Num(vat[col]) == v && Num(gross[col]) == n + v, $"Spalte {col}: USt {v}, brutto {n + v}");
}

// Beträge aus Mengen und Tarifen nachrechnen (Freimengen je Kalendermonat einmal, zuerst aktiv).
decimal E(decimal usd) => Math.Round(usd / rate, 2, MidpointRounding.AwayFromZero);
decimal App(decimal activeH, decimal idleH)
{
    decimal ac = activeH * 3600 * 0.5m, am = activeH * 3600, ic = idleH * 3600 * 0.5m, im = idleH * 3600;
    decimal fc = 180_000, fm = 360_000;
    return Math.Max(0, ac - fc) * tariffs["aCPU"] + Math.Max(0, am - fm) * tariffs["aRAM"]
         + Math.Max(0, ic - Math.Max(0, fc - ac)) * tariffs["iCPU"] + Math.Max(0, im - Math.Max(0, fm - am)) * tariffs["iRAM"];
}
var pgHour = 2 * tariffs["pg"];
var diskMonth = 32 * tariffs["disk"];
Check("I51-AC2", E(App(120, 744 - 120) + App(64, 264 - 64)) == Num(rows["App (ACA)"][2]), "App Saison aus Tarifen");
Check("I51-AC2", E(1008 * pgHour) == Num(rows["Datenbank Rechenzeit"][2]) && E(7752 * pgHour) == Num(rows["Datenbank Rechenzeit"][4]),
    "DB-Rechenzeit 1.008 h und 7.752 h aus Tarif");
Check("I51-AC2", E(diskMonth * 12 * 42 / 365) == Num(rows["Datenbank Speicher"][2]) && E(diskMonth * 12 * 323 / 365) == Num(rows["Datenbank Speicher"][4]),
    "DB-Speicher 12 Monate anteilig aus Tarif");
Check("I51-AC2", E(4 * pgHour + diskMonth * 4 / 730) == Num(rows["Wiederherstellung"][4]), "Restore-Test 4 h aus Tarif");
Check("I51-AC2", Num(rows["Sicherung"][2]) == 0 && Num(rows["Sicherung"][4]) == 0 && section.Contains("8 GiB belegt, unter 32 GiB frei"),
    "Sicherung 0 € mit Begründung");
return Finish();

int Finish()
{
    Console.WriteLine(failures.Count == 0 ? "Alle Fälle bestanden." : $"{failures.Count} Fälle fehlgeschlagen.");
    return failures.Count == 0 ? 0 : 1;
}

static string Plain(string cell) => cell.Replace("**", "").Replace("`", "").Trim();

static decimal Num(string cell)
{
    var m = Regex.Match(Plain(cell), @"-?\d{1,3}(\.\d{3})*(,\d+)?|-?\d+(,\d+)?");
    return m.Success ? decimal.Parse(m.Value.Replace(".", "").Replace(',', '.'), CultureInfo.InvariantCulture) : -1m;
}

static List<List<List<string>>> ParseTables(string markdown)
{
    var result = new List<List<List<string>>>();
    List<List<string>>? current = null;
    foreach (var line in markdown.Split('\n'))
    {
        var l = line.Trim();
        if (!l.StartsWith('|')) { current = null; continue; }
        var cells = l.Trim('|').Split('|').Select(c => c.Trim()).ToList();
        if (cells.All(c => Regex.IsMatch(c, @"^:?-+:?$"))) continue;
        if (current is null) { current = []; result.Add(current); }
        current.Add(cells);
    }
    return result;
}

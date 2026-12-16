#:property TargetFramework=net10.0
#:property PublishAot=false

// Nachrechnung der Saisonkosten in AC5 der Projektanalyse (docs/product/ctm-projektanalyse.md).
// Aufruf aus dem Repository-Wurzelverzeichnis:
//   dotnet run --file tests/ctm-kosten/CheckSaisonkosten.cs
// Ohne Parameter: Nachrechnung des Dokuments und danach die Beispiele E1 bis E12 und Regressionsfälle F1 bis F4 an Prüfkopien im Speicher.
// Optional erster Parameter: Pfad zu einer Projektanalyse oder Prüfkopie; dann nur deren Nachrechnung.
// Exitcode 0 nur, wenn alle Fälle bestehen.
//
// Issue #51, Abschnitt „Saisonfall Feuerwehr Traunstein“ (unverändert weiter geprüft):
// I51-AC1  42 Tage vom 1.12. bis einschließlich 11.1., 1.008 Stunden, höchstens 3 Sitzungen, aktive Stunden gesondert.
// I51-AC2  Eurotabelle mit App, Datenbank, Sicherung, Wiederherstellung und Restjahr; Zeilen- und Spaltensummen,
//          Umsatzsteuer und Brutto stimmen; Beträge folgen aus den Tarifen der Tariftabelle und dem EZB-Kurs.
// I51-AC3  Preisstand, Quellen, Region, meterId, Einheit, Steuer, Freimengen und Schätzungen sind ausgewiesen;
//          EUR-Werte der API gelten als Referenz, gerundete 0,0000 nicht als Nullpreis (F2).
//
// Issue #62, Abschnitt „Saisonfenster 20.12. bis 12.01.“ (Meldungen ohne Präfix, wörtlich wie in #62):
// AC1  Kalender aus den Datumsgrenzen, aktive Stunden höchstens erreichbar, Bereitschaft, Phasen außerhalb der Erreichbarkeit.
// AC2  Jede Zeile aus Menge × Tarif ÷ Kurs, Freimengen je Monat einmal, Sicherungsüberlappung bis 31.01.,
//      Nullbeträge nur mit datierter Quelle, offene Spannen, Steuer, Reserve, Budgetabstand ohne Budgetzusage.
// AC3  Abgleich mit der Saisonplanung aus Issue 54.
// Danach Regressionsfälle F1 bis F4: offene Posten in Steuer- und Bruttospalte nie als Betrag, Soll und Ist bei jeder
// falschen Kostenzeile, Nullbeträge nur mit Quelle und Datum, Begleittext passend zu Speicher- und Phasentabelle.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

var path = args.Length > 0 ? args[0] : Path.Combine("docs", "product", "ctm-projektanalyse.md");
var text = File.ReadAllText(path);
var report = new Report(Console.WriteLine);
Checks.Evaluate(text, report);
Console.WriteLine(report.Code == 0 ? "Alle Fälle bestanden." : $"{report.Failures.Count} Fälle fehlgeschlagen.");
if (args.Length > 0) return report.Code;

Console.WriteLine();
Console.WriteLine("Beispiele E1 bis E12 und Regressionsfälle F1 bis F4 an Dokument und Prüfkopien:");
var examples = Examples.Run(text);
Console.WriteLine(examples == 0 ? "Alle Beispiele bestanden." : $"{examples} Beispiele fehlgeschlagen.");
return report.Code == 0 && examples == 0 ? 0 : 1;

sealed class Report(Action<string> write)
{
    public List<string> Lines { get; } = [];
    public List<string> Failures { get; } = [];
    public int Code => Failures.Count == 0 ? 0 : 1;

    // Format der Fälle aus Issue 51: „PASS I51-AC1: …“.
    public void Check(string id, bool ok, string what) => Emit(ok, $"{id}: {what}");

    // Fälle aus Issue 62: „PASS …“ bzw. „FAIL …“ mit der Meldung wörtlich.
    public void Emit(bool ok, string message)
    {
        var line = $"{(ok ? "PASS" : "FAIL")} {message}";
        write(line);
        Lines.Add(line);
        if (!ok) Failures.Add(message);
    }

    public void Pass(string message) => Emit(true, message);
    public void Fail(string message) => Emit(false, message);

    public void Info(string line)
    {
        write(line);
        Lines.Add(line);
    }
}

static class Checks
{
    public const string OldHeading = "### Saisonfall Feuerwehr Traunstein";
    public const string NewHeading = "### Saisonfenster 20.12. bis 12.01.";
    public const string BudgetHeading = "#### Jahressumme und Budget";
    public const string AbgleichHeading = "#### Abgleich mit der Saisonplanung";

    static readonly NumberFormatInfo De = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };
    public static string Eur(decimal v) => v.ToString("#,##0.00", De) + " €";
    public static string N(decimal v) => v.ToString("#,##0.####", De);
    static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    static readonly string[] MonthNames =
        ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];

    public static void Evaluate(string text, Report r)
    {
        var old = EvaluateI51(text, r);
        EvaluateSeason(text, r, old.Tariffs, old.Rate);
    }

    public static string? Section(string text, string heading)
    {
        var start = text.IndexOf(heading, StringComparison.Ordinal);
        if (start < 0) return null;
        var end = text.IndexOf("\n### ", start + 5, StringComparison.Ordinal);
        return end < 0 ? text[start..] : text[start..end];
    }

    public static string? Sub(string section, string heading)
    {
        var start = section.IndexOf(heading, StringComparison.Ordinal);
        if (start < 0) return null;
        var end = section.IndexOf("\n#### ", start + 5, StringComparison.Ordinal);
        return end < 0 ? section[start..] : section[start..end];
    }

    // ---------------------------------------------------------------- Issue 51, unverändert
    static (Dictionary<string, decimal> Tariffs, decimal Rate) EvaluateI51(string text, Report r)
    {
        var tariffs = new Dictionary<string, decimal>();
        var start = text.IndexOf(OldHeading, StringComparison.Ordinal);
        r.Check("I51-AC1", start >= 0, "Saisonabschnitt vorhanden");
        if (start < 0) return (tariffs, 1m);
        var end = text.IndexOf("\n### ", start + 5, StringComparison.Ordinal);
        var section = end < 0 ? text[start..] : text[start..end];

        var tables = ParseTables(section);
        List<string>? Row(string first) =>
            tables.SelectMany(t => t).FirstOrDefault(x => Plain(x[0]) == first || Plain(x[0]).StartsWith(first + " ", StringComparison.Ordinal));

        // I51-AC1
        var days = new DateOnly(2027, 1, 11).DayNumber - new DateOnly(2026, 12, 1).DayNumber + 1;
        r.Check("I51-AC1", days == 42, $"Kalender: 1.12.2026 bis 11.1.2027 inklusive = {days} Tage");
        var dayRow = Row("Tage, beide Grenztage mitgezählt");
        r.Check("I51-AC1", dayRow is not null && Num(dayRow[1]) == 31 && Num(dayRow[2]) == 11 && Num(dayRow[3]) == days, "Tageszeile 31 + 11 = 42");
        var hourRow = Row("Verfügbare Stunden der warmen Replik (Tage × 24)");
        r.Check("I51-AC1", hourRow is not null && Num(hourRow[1]) == 744 && Num(hourRow[2]) == 264 && Num(hourRow[3]) == days * 24, "Stunden 744 + 264 = 1.008");
        var sessionRow = Row("Gleichzeitige Sitzungen, höchstens");
        r.Check("I51-AC1", sessionRow is not null && sessionRow.Skip(1).All(c => Num(c) == 3), "höchstens 3 gleichzeitige Sitzungen");
        var activeRow = Row("Angenommene aktive Stunden");
        r.Check("I51-AC1", activeRow is not null && activeRow[0].Contains("**Schätzung**") && activeRow[1].EndsWith("= 120") && activeRow[2].EndsWith("= 64") && Num(activeRow[3]) == 184,
            "aktive Stunden 120 und 64 gesondert und als Schätzung ausgewiesen");

        // I51-AC3: Preisstand, Kurs, Region, Tariftabelle
        var rateMatch = Regex.Match(section, @"1 EUR = (\d+,\d+) USD");
        r.Check("I51-AC3", rateMatch.Success, "EZB-Kurs ausgewiesen");
        var rate = rateMatch.Success ? Num(rateMatch.Groups[1].Value) : 1m;
        r.Check("I51-AC3", Regex.IsMatch(section, @"EZB-Referenzkurs\]\(https://[^)]+\) vom \d{2}\.\d{2}\.\d{4}"), "EZB-Quelle mit Datum");
        r.Check("I51-AC3", Regex.IsMatch(section, @"Preisstand \d{2}\.\d{2}\.\d{4}"), "Preisstand mit Datum");
        r.Check("I51-AC3", section.Contains("armRegionName eq 'westeurope'") && section.Contains("Rechenregion West Europe (**Schätzung**"), "Rechenregion West Europe als Schätzung");
        r.Check("I51-AC3", section.Contains("Umsatzsteuer 19 %") && section.Contains("Nettopreise ohne Umsatzsteuer"), "Steueransatz ausgewiesen");
        r.Check("I51-AC3", section.Contains("B2afs v2 (2 vCores, 2 GiB, **Schätzung**"), "DB-Rechengröße als Schätzung gekennzeichnet");

        // F2: EUR-Werte der API sind Referenzwerte, gerundete Nullanzeigen sind kein Nullpreis, keine Abopreis-Zusicherung.
        r.Check("I51-AC3", !section.Contains("zahlt diese Preise") && !section.Contains("EUR-Liste"), "keine Zusicherung, ein EUR-Abo zahle die API-Werte");
        r.Check("I51-AC3", section.Contains("nur Referenzwerte für Budgetschätzungen") && section.Contains("kein verbindliches Angebot"),
            "EUR-Spalte als Referenz und Rechnung als unverbindliche Schätzung gekennzeichnet");
        r.Check("I51-AC3", section.Contains("Anzeige ist eine Rundung und kein Nullpreis") && section.Contains("oberhalb der Monatsfreimenge ab"),
            "gerundete 0,0000 von tatsächlichen Nullkosten abgegrenzt");

        var tariffTable = tables.FirstOrDefault(t => t.Count > 0 && t[0].Count > 4 && t[0][0] == "Tarif");
        r.Check("I51-AC3", tariffTable is not null, "Tariftabelle vorhanden");
        r.Check("I51-AC3", tariffTable is not null && tariffTable[0][6].StartsWith("EUR-Referenz", StringComparison.Ordinal), "Spalte EUR-Referenz statt Listenpreis");
        foreach (var x in tariffTable?.Skip(1) ?? [])
            if (Num(x[6]) == 0)
                r.Check("I51-AC3", x[6].Contains("kein Nullpreis") && Num(x[4]) > 0, $"Tarif {Plain(x[0])}: gerundete EUR-Referenz 0,0000 als Rundung gekennzeichnet");
        foreach (var x in tariffTable?.Skip(1) ?? [])
        {
            var key = Plain(x[0]);
            var hasSource = x[8].Contains("](https://") || x[8].Contains("Quelle");
            var meter = Regex.IsMatch(x[2], @"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");
            var usd = Num(x[4]);
            var eur = Num(x[5]);
            var digits = x[5].Length - x[5].IndexOf(',') - 1;
            var converted = Math.Round(usd / rate, digits, MidpointRounding.AwayFromZero) == eur;
            r.Check("I51-AC3", meter && x[3].Length > 0 && hasSource && converted && x[8].Length > 0,
                $"Tarif {key}: meterId, Einheit, Quelle, Freimenge und {x[4]} USD ÷ Kurs = {x[5]} €");
            tariffs[key] = usd;
        }
        var required = new[] { "aCPU", "aRAM", "iCPU", "iRAM", "req", "pg", "disk", "backup" };
        foreach (var k in required)
            r.Check("I51-AC3", tariffs.ContainsKey(k), $"Tarif {k} vorhanden");

        // I51-AC2: Eurotabelle
        var euro = tables.FirstOrDefault(t => t.Count > 0 && t[0].Count == 6 && t[0][0] == "Posten" && t[0][2] == "Saison €");
        r.Check("I51-AC2", euro is not null, "Eurotabelle mit Saison, Restjahr und Jahr vorhanden");
        if (euro is null || !required.All(tariffs.ContainsKey)) return (tariffs, rate);
        var items = new[] { "App (ACA)", "Datenbank Rechenzeit", "Datenbank Speicher", "Sicherung", "Wiederherstellung", "Nebendienste" };
        var rows = euro.Skip(1).ToDictionary(x => Plain(x[0]), x => x);
        decimal sSum = 0, rSum = 0, ySum = 0;
        foreach (var name in items)
        {
            var ok = rows.TryGetValue(name, out var x);
            r.Check("I51-AC2", ok, $"Posten {name} vorhanden");
            if (!ok) continue;
            var (s, rest, year) = (Num(x![2]), Num(x[4]), Num(x[5]));
            r.Check("I51-AC2", s + rest == year, $"{name}: {s} + {rest} = {year}");
            sSum += s; rSum += rest; ySum += year;
        }
        var net = rows.GetValueOrDefault("Summe netto");
        var vat = rows.GetValueOrDefault("Umsatzsteuer 19 %");
        var gross = rows.GetValueOrDefault("Summe brutto");
        r.Check("I51-AC2", net is not null && Num(net[2]) == sSum && Num(net[4]) == rSum && Num(net[5]) == ySum && sSum + rSum == ySum,
            $"Summe netto {sSum} + {rSum} = {ySum}");
        foreach (var (col, n) in new[] { (2, sSum), (4, rSum), (5, ySum) })
        {
            var v = Math.Round(n * 0.19m, 2, MidpointRounding.AwayFromZero);
            r.Check("I51-AC2", vat is not null && gross is not null && Num(vat[col]) == v && Num(gross[col]) == n + v, $"Spalte {col}: USt {v}, brutto {n + v}");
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
        r.Check("I51-AC2", E(App(120, 744 - 120) + App(64, 264 - 64)) == Num(rows["App (ACA)"][2]), "App Saison aus Tarifen");
        r.Check("I51-AC2", E(1008 * pgHour) == Num(rows["Datenbank Rechenzeit"][2]) && E(7752 * pgHour) == Num(rows["Datenbank Rechenzeit"][4]),
            "DB-Rechenzeit 1.008 h und 7.752 h aus Tarif");
        r.Check("I51-AC2", E(diskMonth * 12 * 42 / 365) == Num(rows["Datenbank Speicher"][2]) && E(diskMonth * 12 * 323 / 365) == Num(rows["Datenbank Speicher"][4]),
            "DB-Speicher 12 Monate anteilig aus Tarif");
        r.Check("I51-AC2", E(4 * pgHour + diskMonth * 4 / 730) == Num(rows["Wiederherstellung"][4]), "Restore-Test 4 h aus Tarif");
        r.Check("I51-AC2", Num(rows["Sicherung"][2]) == 0 && Num(rows["Sicherung"][4]) == 0 && section.Contains("8 GiB belegt, unter 32 GiB frei"),
            "Sicherung 0 € mit Begründung");
        return (tariffs, rate);
    }

    // ---------------------------------------------------------------- Issue 62, neuer Abschnitt
    static void EvaluateSeason(string text, Report r, Dictionary<string, decimal> oldTariffs, decimal oldRate)
    {
        var section = Section(text, NewHeading);
        if (section is null) { r.Fail("Saisonfenster 20.12. bis 12.01.: Abschnitt fehlt"); return; }
        if (section.Contains(OldHeading)) r.Fail("Saisonfenster: Abschnitt enthält die Überschrift des Saisonfalls aus Issue 51");
        var tables = ParseTables(section);
        List<List<string>>? Table(string header) => tables.FirstOrDefault(t => t.Count > 0 && Plain(t[0][0]) == header);
        List<string>? Row(List<List<string>>? t, string first) =>
            t?.Skip(1).FirstOrDefault(x => Plain(x[0]) == first || Plain(x[0]).StartsWith(first + " ", StringComparison.Ordinal));

        // Modelljahr und Kalender (AC1, E1, E2)
        var yearMatch = Regex.Match(section, @"Modelljahr (\d{2}\.\d{2}\.\d{4}) bis (\d{2}\.\d{2}\.\d{4})");
        if (!yearMatch.Success) { r.Fail("Modelljahr: Datumsgrenzen fehlen"); return; }
        var yearStart = Date(yearMatch.Groups[1].Value);
        var yearEnd = Date(yearMatch.Groups[2].Value);
        var yearDays = Days(yearStart, yearEnd);
        r.Emit(yearDays == 365, $"Modelljahr: {Fmt(yearStart)} bis {Fmt(yearEnd)} = {yearDays} Tage");

        var cal = Table("Kalender und Last");
        var range = Row(cal, "Erster und letzter Tag");
        if (cal is null || range is null || range.Count < 4) { r.Fail("Kalender: Tabelle mit Datumsgrenzen fehlt"); return; }
        var monthCols = new[] { 1, 2 };
        var window = Dates(range[3]);
        if (window.Count != 2) { r.Fail("Kalender: Saisonfenster ohne Datumsgrenzen"); return; }
        var (wStart, wEnd) = (window[0], window[1]);
        var monthDays = new Dictionary<string, int>();
        var cursor = wStart;
        foreach (var c in monthCols)
        {
            var d = Dates(range[c]);
            var name = Plain(cal[0][c]).Split(' ')[0];
            if (d.Count != 2) { r.Fail($"Kalender {name}: Datumsgrenzen fehlen"); continue; }
            var inMonth = MonthNames[d[0].Month - 1] == name && d[0].Month == d[1].Month && d[0].Year == d[1].Year;
            r.Emit(inMonth && d[0] == cursor, $"Kalender {name}: {Fmt(d[0])} bis {Fmt(d[1])} schließt an und liegt im {name}");
            cursor = d[1].AddDays(1);
            monthDays[name] = Days(d[0], d[1]);
        }
        r.Emit(cursor == wEnd.AddDays(1), $"Kalender: Monatszeilen decken {Fmt(wStart)} bis {Fmt(wEnd)} lückenlos ab");
        var totalDays = Days(wStart, wEnd);
        var monthsText = string.Join(" + ", monthDays.Values);
        r.Emit(totalDays == monthDays.Values.Sum(), $"Kalender: {Fmt(wStart)} bis {Fmt(wEnd)} = {monthsText} = {totalDays} Tage");
        var restDays = yearDays - totalDays;
        r.Emit(section.Contains($"{yearDays} − {totalDays} = {restDays}"), $"Modelljahr: {yearDays} − {totalDays} = {restDays} übrige Tage");

        var dayRow = Row(cal, "Tage, beide Grenztage mitgezählt");
        var hourRow = Row(cal, "Erreichbare Stunden (Tage × 24)");
        var sessionRow = Row(cal, "Gleichzeitige Sitzungen, höchstens");
        var activeRow = Row(cal, "Aktive Stunden");
        var readyRow = Row(cal, "Bereitschaft (erreichbar − aktiv)");
        var reqRow = Row(cal, "Externe HTTP-Anfragen");
        if (dayRow is null || hourRow is null || sessionRow is null || activeRow is null || readyRow is null || reqRow is null)
        { r.Fail("Kalender: Zeile für Tage, Stunden, Sitzungen, aktive Stunden, Bereitschaft oder Anfragen fehlt"); return; }
        r.Emit(activeRow[0].Contains("**Schätzung**") && reqRow[0].Contains("**Schätzung**"), "Kalender: aktive Stunden und Anfragen als Schätzung gekennzeichnet");
        r.Emit(sessionRow.Skip(1).All(c => Num(c) == 3), "Kalender: höchstens 3 gleichzeitige Sitzungen");
        var reach = new Dictionary<string, decimal>();
        var active = new Dictionary<string, decimal>();
        var ready = new Dictionary<string, decimal>();
        var requests = new Dictionary<string, decimal>();
        foreach (var c in monthCols)
        {
            var name = Plain(cal[0][c]).Split(' ')[0];
            var days = monthDays.GetValueOrDefault(name);
            var hours = days * 24m;
            reach[name] = hours;
            Compare(r, $"Tage {name}", days, Num(dayRow[c]), "");
            Compare(r, $"Erreichbare Stunden {name}", hours, Num(hourRow[c]), " h");
            var a = LastNum(activeRow[c]);
            active[name] = a;
            r.Emit(a <= hours, a <= hours
                ? $"{name}: {N(a)} aktive Stunden innerhalb von {N(hours)} erreichbaren Stunden"
                : $"{name}: {N(a)} aktive Stunden über {N(hours)} erreichbaren Stunden");
            var idle = Math.Max(0, hours - a);
            ready[name] = idle;
            var shown = Num(readyRow[c]);
            r.Emit(shown == idle, shown == idle
                ? $"{name}: Bereitschaft {N(hours)} − {N(a)} = {N(idle)} Stunden"
                : $"{name}: Bereitschaft Soll {N(idle)} h, Ist {N(shown)} h");
            requests[name] = Num(reqRow[c]);
        }
        Compare(r, "Tage gesamt", totalDays, Num(dayRow[3]), "");
        var shownReach = Num(hourRow[3]);
        r.Emit(shownReach == totalDays * 24, shownReach == totalDays * 24
            ? $"Erreichbarkeit: {totalDays} Tage × 24 = {totalDays * 24} Stunden"
            : $"Erreichbarkeit: Soll {totalDays * 24} h, Ist {N(shownReach)} h");
        Compare(r, "Aktive Stunden gesamt", active.Values.Sum(), Num(activeRow[3]), " h");
        Compare(r, "Bereitschaft gesamt", ready.Values.Sum(), Num(readyRow[3]), " h");
        Compare(r, "Anfragen gesamt", requests.Values.Sum(), Num(reqRow[3]), "");

        // Betriebsphasen (AC1, E3)
        var phases = Table("Phase");
        var phaseRows = new List<(string Name, DateOnly Date, string Month, decimal Hours, string Kind)>();
        if (phases is null) r.Fail("Betriebsphasen: Tabelle fehlt");
        foreach (var x in phases?.Skip(1) ?? [])
        {
            var name = Plain(x[0]);
            if (name.StartsWith("Serverstunden gesamt", StringComparison.Ordinal)) continue;
            var d = Dates(x[1]);
            var kind = Plain(x[4]);
            var month = Plain(x[2]);
            if (kind.StartsWith("Dauerbestand", StringComparison.Ordinal))
            {
                var ok = d.Count == 2 && d[0] == yearStart && d[1] == yearEnd && Num(x[3]) == 0;
                var dDays = d.Count == 2 ? Days(d[0], d[1]) : 0;
                r.Emit(ok && kind.Contains($"{dDays} Tage"), ok
                    ? $"Dauerbestand: {Fmt(d[0])} bis {Fmt(d[1])} = {dDays} Tage, ohne Server"
                    : $"Dauerbestand: Soll {Fmt(yearStart)} bis {Fmt(yearEnd)} = {yearDays} Tage, Ist {Plain(x[1])}");
                continue;
            }
            if (d.Count == 0) { r.Fail($"{name}: Datum fehlt"); continue; }
            var actualMonth = MonthNames[d[0].Month - 1];
            var inMonth = d.All(v => v.Month == d[0].Month) && actualMonth == month;
            var hours = Num(x[3]);
            r.Emit(inMonth, inMonth
                ? $"{ShortName(name)} am {Fmt(d[0])}: {N(hours)} Stunden im {month}"
                : $"{ShortName(name)}: Datum {Fmt(d[0])} liegt im {actualMonth}, Ist {month}");
            if (kind == "Erreichbarkeit")
            {
                var days = d.Count == 2 ? Days(d[0], d[1]) : 1;
                Compare(r, $"Erreichbarkeit {month} aus {Fmt(d[0])} bis {Fmt(d[^1])}", days * 24m, hours, " h");
                Compare(r, $"Erreichbarkeit {month} gegen Kalender", reach.GetValueOrDefault(month), hours, " h");
            }
            phaseRows.Add((name, d[0], actualMonth, hours, kind.StartsWith("Übergang", StringComparison.Ordinal) ? "Übergang" : kind));
        }
        var hReach = phaseRows.Where(p => p.Kind == "Erreichbarkeit").Sum(p => p.Hours);
        var hTrans = phaseRows.Where(p => p.Kind == "Übergang").Sum(p => p.Hours);
        var hProbe = phaseRows.Where(p => p.Kind == "Probe").Sum(p => p.Hours);
        var hTotal = hReach + hTrans + hProbe;
        var totalRow = Row(phases, "Serverstunden gesamt");
        var shownTotal = totalRow is null ? -1 : Num(totalRow[3]);
        r.Emit(hReach == totalDays * 24 && shownTotal == hTotal, shownTotal == hTotal
            ? $"Serverstunden: {N(hReach)} Erreichbarkeit + {N(hTrans)} Übergang + {N(hProbe)} Proben = {N(hTotal)}"
            : $"Serverstunden gesamt: Soll {N(hTotal)}, Ist {N(shownTotal)}");

        // Tarife (AC2)
        var rateMatch = Regex.Match(section, @"1 EUR = (\d+,\d+) USD");
        var rate = rateMatch.Success ? Num(rateMatch.Groups[1].Value) : 0m;
        r.Emit(rateMatch.Success && rate == oldRate && Regex.IsMatch(section, @"EZB-Referenzkurs\]\(https://[^)]+\) vom \d{2}\.\d{2}\.\d{4}"),
            $"Kurs: 1 EUR = {N(rate)} USD mit EZB-Quelle und Datum wie im Saisonfall aus Issue 51");
        r.Emit(Regex.IsMatch(section, @"Preisstand \d{2}\.\d{2}\.\d{4}"), "Tarife: Preisstand mit Datum");
        if (rate <= 0) return;
        var tariffTable = Table("Tarif");
        var tariffs = new Dictionary<string, (decimal Usd, decimal Per)>();
        if (tariffTable is null) r.Fail("Tarife: Tabelle fehlt");
        foreach (var x in tariffTable?.Skip(1) ?? [])
        {
            var key = Plain(x[0]);
            var usd = Num(x[3]);
            var per = UnitFactor(x[2]);
            var dated = Regex.IsMatch(x[4], @"\d{2}\.\d{2}\.\d{4}");
            if (tariffs.ContainsKey(key)) { r.Fail($"Tarif {key} mehrfach definiert"); continue; }
            tariffs[key] = (usd, per);
            r.Emit(usd > 0 && x[2].Length > 0 && dated, usd > 0 && dated
                ? $"Tarif {key}: {x[3]} USD je {x[2]}, Quelle mit Datum"
                : $"Tarif {key}: Preis, Einheit oder Quelle mit Datum fehlt");
            var oldKey = key == "db" ? "pg" : key;
            if (oldTariffs.TryGetValue(oldKey, out var o))
            {
                var soll = key == "db" ? 2 * o : o;
                r.Emit(soll == usd, soll == usd
                    ? $"Tarif {key}: gleich der Tariftabelle des Saisonfalls aus Issue 51"
                    : $"Tarif {key}: Soll {N(soll)} USD, Ist {N(usd)} USD");
            }
        }

        var assume = Table("Annahme");
        decimal A(string name)
        {
            var row = Row(assume, name);
            if (row is null) { r.Fail($"Annahme {name}: fehlt"); return 0; }
            return Num(row[1]);
        }
        var diskGiB = A("Datenbankspeicher");
        var pickupGb = A("Abholdaten-Sicherungen je Saison");
        var nextYearGb = A("Folgejahresbestand");
        var keyringGb = A("Schlüsselring, Manifeste, Zustandsablagen");
        var writes = A("Schreibvorgänge in der Saison");
        var reads = A("Lese- und Listenvorgänge in der Ruhezeit");
        var vaultOps = A("Schlüsselvorgänge je Zeitraum");
        var reserveHours = A("Reserve");

        // App-Mengen und Freimengen (AC2, E6)
        const decimal freeCpu = 180_000, freeRam = 360_000, freeReq = 2_000_000;
        var appTable = Table("App-Phase");
        var model = new List<ModelRow>();
        if (appTable is null) r.Fail("App-Mengen: Tabelle fehlt");
        var appRows = (appTable?.Skip(1) ?? []).Select(x => new
        {
            Name = Plain(x[0]), Month = Plain(x[1]), Active = Num(x[2]), Idle = Num(x[3]),
            Free = Pair(x[4]), BillA = Pair(x[5]), BillI = Pair(x[6]),
        }).ToList();
        foreach (var x in appRows)
        {
            var useCpu = (x.Active + x.Idle) * 1800;
            var useRam = (x.Active + x.Idle) * 3600;
            var sumCpu = x.Free.A + x.BillA.A + x.BillI.A;
            var sumRam = x.Free.B + x.BillA.B + x.BillI.B;
            r.Emit(sumCpu == useCpu && sumRam == useRam, sumCpu == useCpu && sumRam == useRam
                ? $"App {x.Name}: Freimenge und abrechenbare Mengen ergeben {N(useCpu)} vCPU-s und {N(useRam)} GiB-s"
                : $"App {x.Name}: Soll {N(useCpu)} vCPU-s / {N(useRam)} GiB-s, Ist {N(sumCpu)} / {N(sumRam)}");
            if (x.Name.StartsWith("Saison", StringComparison.Ordinal) && active.ContainsKey(x.Month))
            {
                Compare(r, $"App {x.Month}: aktive Stunden gegen Kalender", active[x.Month], x.Active, " h");
                Compare(r, $"App {x.Month}: Bereitschaft gegen Kalender", ready[x.Month], x.Idle, " h");
            }
        }
        foreach (var month in appRows.Select(x => x.Month).Distinct())
        {
            var rowsOfMonth = appRows.Where(x => x.Month == month).ToList();
            decimal aCpu = rowsOfMonth.Sum(x => x.Active) * 1800, aRam = rowsOfMonth.Sum(x => x.Active) * 3600;
            decimal iCpu = rowsOfMonth.Sum(x => x.Idle) * 1800, iRam = rowsOfMonth.Sum(x => x.Idle) * 3600;
            decimal fCpu = Math.Min(freeCpu, aCpu + iCpu), fRam = Math.Min(freeRam, aRam + iRam);
            decimal bAcpu = Math.Max(0, aCpu - freeCpu), bAram = Math.Max(0, aRam - freeRam);
            decimal bIcpu = Math.Max(0, iCpu - Math.Max(0, freeCpu - aCpu)), bIram = Math.Max(0, iRam - Math.Max(0, freeRam - aRam));
            var docFreeCpu = rowsOfMonth.Sum(x => x.Free.A);
            var docFreeRam = rowsOfMonth.Sum(x => x.Free.B);
            if (docFreeCpu > freeCpu || docFreeRam > freeRam)
                r.Fail($"Freimenge {month} mehrfach angerechnet");
            else if (docFreeCpu != fCpu || docFreeRam != fRam)
                r.Fail($"Freimenge {month}: Soll {N(fCpu)} vCPU-s / {N(fRam)} GiB-s, Ist {N(docFreeCpu)} / {N(docFreeRam)}");
            else
                r.Pass($"Freimenge {month}: {N(fCpu)} vCPU-s und {N(fRam)} GiB-s genau einmal angerechnet, zuerst aktiv");
            var docA = (rowsOfMonth.Sum(x => x.BillA.A), rowsOfMonth.Sum(x => x.BillA.B));
            var docI = (rowsOfMonth.Sum(x => x.BillI.A), rowsOfMonth.Sum(x => x.BillI.B));
            r.Emit(docA == (bAcpu, bAram) && docI == (bIcpu, bIram), docA == (bAcpu, bAram) && docI == (bIcpu, bIram)
                ? $"App {month}: abrechenbar aktiv {N(bAcpu)} / {N(bAram)}, idle {N(bIcpu)} / {N(bIram)}"
                : $"App {month} abrechenbar: Soll aktiv {N(bAcpu)} / {N(bAram)}, idle {N(bIcpu)} / {N(bIram)}; Ist aktiv {N(docA.Item1)} / {N(docA.Item2)}, idle {N(docI.Item1)} / {N(docI.Item2)}");
            model.Add(new("App", month, [("aCPU", bAcpu), ("aRAM", bAram), ("iCPU", bIcpu), ("iRAM", bIram)]));
        }
        var billReq = requests.Values.Sum(v => Math.Max(0, v - freeReq));
        r.Emit(requests.Values.All(v => v <= freeReq), $"Anfragen: je Monat höchstens {N(freeReq)} frei, abrechenbar {N(billReq)}");
        model.Add(new("App Anfragen", "Dezember und Januar", [("req", billReq)]));

        // Datenbank je Monat (AC2, E5)
        foreach (var month in reach.Keys)
            model.Add(new("Datenbank Rechenzeit", month, [("db", reach[month])]));
        foreach (var g in phaseRows.Where(p => p.Kind == "Übergang" && p.Hours > 0).GroupBy(p => p.Month))
            model.Add(new("Datenbank Übergang", g.Key, [("db", g.Sum(p => p.Hours))]));
        foreach (var g in phaseRows.Where(p => p.Kind == "Probe" && p.Hours > 0).GroupBy(p => p.Month))
            model.Add(new("Wiederherstellung und Proben", g.Key, [("db", g.Sum(p => p.Hours))]));
        foreach (var g in phaseRows.Where(p => p.Hours > 0).GroupBy(p => p.Month))
            model.Add(new("Datenbank Speicher", g.Key, [("disk", diskGiB * g.Sum(p => p.Hours) / 730)]));

        // Dauerbestand und Sicherungsablage (AC2, E7)
        var retentionEnd = new DateOnly(wEnd.Year, 1, 31);
        var storage = new (string Name, DateOnly From, DateOnly To, decimal Gb)[]
        {
            ("Sicherungsablage Abholdaten laufende Saison", wStart, yearEnd, pickupGb),
            ("Sicherungsablage Abholdaten Vorsaison", yearStart, retentionEnd, pickupGb),
            ("Folgejahresbestand", yearStart, yearEnd, nextYearGb),
            ("Schlüsselring, Manifeste, Zustandsablagen", yearStart, yearEnd, keyringGb),
        };
        foreach (var s in storage)
            model.Add(new(s.Name, null, [("blob", s.Gb * Days(s.From, s.To) * 12 / 365m)]) { Period = (s.From, s.To) });
        model.Add(new("Sicherungsoperationen", "Saison", [("write", writes)]));
        model.Add(new("Sicherungsoperationen", "Ruhezeit", [("read", reads), ("list", reads)]));
        model.Add(new("Schlüssel", "Saison", [("vault", vaultOps)]));
        model.Add(new("Schlüssel", "Ruhezeit", [("vault", vaultOps)]));
        // Posten ohne Menge: Soll 0,00 €, nur mit Quelle und Datum (F2, F3).
        foreach (var (posten, per) in new[] { ("Logs, Warnregeln, Egress", "je Monat"), ("Zertifikat", "Jahr"), ("DNS-Eintrag", "Jahr"), ("Gemeinsame Dienste", "Jahr") })
            model.Add(new(posten, per, []));

        // Begleittext zur Sicherungsablage gegen die Zeiträume des Modells (F4)
        var overlapDays = Days(wStart, retentionEnd);
        Says(r, section, "Begleittext Vorsaison",
            $"vom {Fmt(yearStart)} bis einschließlich {Fmt(retentionEnd)} in der Ablage ({Days(yearStart, retentionEnd)} Tage)",
            @"vom [0-9.]+ bis einschließlich [0-9.]+ (?:die Abholdaten der Vorsaison|in der Ablage \(\d+ Tage\))");
        Says(r, section, "Begleittext Überlappung",
            $"ab dem {Fmt(wStart)} hinzu, beide liegen also vom {Fmt(wStart)} bis {Fmt(retentionEnd)} gemeinsam vor ({overlapDays} Tage)",
            @"(?:ab dem [0-9.]+ hinzu, beide liegen also )?vom [0-9.]+ bis [0-9.]+ gemeinsam vor \(\d+ Tage\)|neben denen der laufenden Saison");

        // Kostenzeilen: Soll aus Modell, Ist aus dem Dokument
        var costs = Table("Posten");
        if (costs is null) { r.Fail("Kosten je Posten: Tabelle fehlt"); return; }
        var costRows = costs.Skip(1).Where(x => !Plain(x[0]).StartsWith("Summe", StringComparison.Ordinal)).ToList();
        decimal net = 0;
        var open = new Dictionary<string, string>();
        var matched = new HashSet<List<string>>();
        foreach (var m in model)
        {
            var row = costRows.FirstOrDefault(x => Plain(x[0]) == m.Posten && (m.Month is null || Plain(x[1]) == m.Month));
            var label = m.Month is null ? m.Posten : $"{m.Posten} {m.Month}";
            if (row is null) { r.Fail($"{label}: Zeile fehlt"); continue; }
            matched.Add(row);
            if (m.Period is { } p)
            {
                var d = Dates(row[1]);
                var okPeriod = d.Count == 2 && d[0] == p.From && d[1] == p.To;
                if (!okPeriod && m.Posten == "Sicherungsablage Abholdaten Vorsaison" && (d.Count < 2 || d[1] < p.To))
                    r.Fail("Sicherungsablage: Abholdaten der Vorsaison bis 31.01. fehlen");
                else
                    r.Emit(okPeriod, okPeriod
                        ? $"{label}: Zeitraum {Fmt(p.From)} bis {Fmt(p.To)} = {Days(p.From, p.To)} Tage"
                        : $"{label}: Zeitraum Soll {Fmt(p.From)}–{Fmt(p.To)}, Ist {Plain(row[1])}");
            }
            var keys = Regex.Matches(row[3], "`(\\w+)`").Select(k => k.Groups[1].Value).ToList();
            var qty = Regex.Matches(Plain(row[2]), @"\d{1,3}(?:\.\d{3})+(?:,\d+)?|\d+(?:,\d+)?").Select(v => ParseNum(v.Value)).ToList();
            var docTerms = keys.Zip(qty).Where(t => t.Second != 0).ToDictionary(t => t.First, t => t.Second);
            var sollTerms = m.Terms.Where(t => t.Qty != 0).ToList();
            var qtyOk = keys.Count == qty.Count && docTerms.Count == sollTerms.Count && sollTerms.All(t =>
                docTerms.TryGetValue(t.Key, out var q) && Math.Round(t.Qty, Decimals(q, row[2]), MidpointRounding.AwayFromZero) == q);
            r.Emit(qtyOk, qtyOk
                ? $"{label}: Menge {Terms(sollTerms)}"
                : $"{label}: Menge Soll {Terms(sollTerms)}, Ist {Plain(row[2])} mit {Plain(row[3])}");
            var missing = sollTerms.Where(t => !tariffs.ContainsKey(t.Key)).Select(t => t.Key).ToList();
            if (missing.Count > 0) { r.Fail($"{label}: Tarif {string.Join(", ", missing)} fehlt"); continue; }
            var usd = sollTerms.Sum(t => t.Qty / tariffs[t.Key].Per * tariffs[t.Key].Usd);
            var usdShown = sollTerms.Count == 0 && Plain(row[4]) == "–" ? 0 : Num(row[4]);
            var usdOk = Math.Round(usd, 4, MidpointRounding.AwayFromZero) == usdShown;
            if (!usdOk) r.Fail($"{label}: Soll {N(Math.Round(usd, 4, MidpointRounding.AwayFromZero))} USD, Ist {Plain(row[4])} USD");
            var soll = R2(usd / rate);
            var ist = Num(row[5]);
            r.Emit(soll == ist, soll == ist ? $"{label}: {Eur(soll)}" : $"{label}: Soll {Eur(soll)}, Ist {Eur(ist)}");
            if (ist == 0) ZeroNeedsSource(r, row);
            net += ist >= 0 ? ist : 0;
        }
        foreach (var row in costRows.Where(x => !matched.Contains(x)))
        {
            var posten = Plain(row[0]);
            var amount = Plain(row[5]);
            if (amount.StartsWith("offen", StringComparison.Ordinal))
            {
                var span = Plain(row[2]).Contains('×') && Plain(row[6]).Length > 0;
                r.Emit(span, span ? $"{posten}: offene Spanne {Plain(row[2])}" : $"{posten}: offene Spanne ohne Rechenweg");
                open[posten] = Plain(row[2]);
            }
            else if (Num(row[5]) == 0)
                ZeroNeedsSource(r, row);
            else
            {
                r.Fail($"{posten} {Plain(row[1])}: Soll kein Betrag (Posten nicht im Rechenmodell), Ist {Eur(Num(row[5]))}");
                net += Math.Max(0, Num(row[5]));
            }
        }
        if (!costRows.Any(x => Plain(x[0]) == "Lizenzen")) r.Fail("Lizenzen: Zeile fehlt, als offene Spanne ausweisen");
        if (open.ContainsKey("Lizenzen"))
            r.Emit(Plain(costRows.First(x => Plain(x[0]) == "Lizenzen")[2]).Contains("Kontenzahl × 12 Monate × Preis je Konto"),
                "Lizenzen: Kontenzahl × 12 Monate × Preis je Konto, Kontenzahl getrennt von den Sitzungen");
        var sumRow = costs.Skip(1).FirstOrDefault(x => Plain(x[0]).StartsWith("Summe netto", StringComparison.Ordinal));
        var sumShown = sumRow is null ? -1 : Num(sumRow[5]);
        r.Emit(sumShown == net, sumShown == net ? $"Summe netto bekannter Posten: {Eur(net)}" : $"Summe netto bekannter Posten: Soll {Eur(net)}, Ist {Eur(sumShown)}");

        // Reserve, Steuer, Budget (AC2, E4, E9)
        var reserve = R2(reserveHours * (tariffs.GetValueOrDefault("db").Usd + diskGiB * tariffs.GetValueOrDefault("disk").Usd / 730) / rate);
        var budget = Sub(section, BudgetHeading);
        if (budget is null) { r.Fail("Jahressumme und Budget: Abschnitt fehlt"); return; }
        var total = Budget(budget, r, net, open, reserve);
        if (open.Count > 0 && total is { } t)
            r.Emit(section.Contains($"Budgetschwelle") && section.Contains($"{Eur(200 - t)} ÷ (12 × Preis je Konto brutto)"),
                $"Budgetschwelle in Konten: {Eur(200 - t)} ÷ (12 × Preis je Konto brutto)");
        NoBudgetPromise(r, section, open.Keys);

        // Vergleichswerte (AC1, E10)
        var cmp = Table("Vergleichswert");
        var v51 = Row(cmp, "Ganzjähriger Betrieb, Saisonfall oben (Issue 51)");
        var v54 = Row(cmp, "Saisonplanung 42 Tage mit Reserve (Issue 54)");
        var vNew = Row(cmp, "Neue Jahressumme mit Reserve, 24 Tage");
        r.Emit(v51 is not null && Plain(v51[1]) == "1.079,34" && v51[2].Contains("nur Vergleich"), "Vergleichswert 1.079,34 € (Issue 51) nur zum Vergleich");
        r.Emit(v54 is not null && Plain(v54[1]) == "189,84" && v54[2].Contains("nur Vergleich"), "Vergleichswert 189,84 € (Issue 54) nur zum Vergleich");
        if (total is { } tt)
        {
            if (vNew is null) r.Fail($"Neue Jahressumme mit Reserve aus den Posten: Soll {Eur(tt)}, Ist Zeile fehlt");
            else Compare(r, "Neue Jahressumme mit Reserve aus den Posten", tt, Num(vNew[1]), " €");
            // Begleittext zu den Serverstunden gegen die Phasentabelle (F4)
            Says(r, section, "Begleittext Serverstunden",
                $"{N(Issue54ServerHours - hTotal)} Serverstunden weg ({N(hTotal)} statt {N(Issue54ServerHours)})",
                @"[\d.]+ Serverstunden weg \([^)]*\)");
        }

        // Abgleich (AC3, E11, E12)
        var abgleich = Sub(section, AbgleichHeading);
        if (abgleich is null) { r.Fail("Abgleich: Abschnitt fehlt"); return; }
        var plain = abgleich.Replace("**", "");
        foreach (var (name, pattern) in Abgleich)
        {
            var ok = Regex.IsMatch(plain, pattern);
            r.Emit(ok, ok ? $"Abgleich: {name}" : $"Abgleich: {name} fehlt");
        }
    }

    public static readonly (string Name, string Pattern)[] Abgleich =
    [
        ("neuer Kalender 20.12. bis 12.01. mit 24 Tagen und 576 h", @"20\.12\. bis 12\.01\., 24 Tage, 576 h"),
        ("Aufbau am 19.12.", @"Aufbau am 19\.12\. mit Funktionstest"),
        ("Öffnen am 20.12. um 0:00 Uhr mit der neuesten erfolgreichen Version", @"Öffnen am 20\.12\. um 0:00 Uhr mit der neuesten erfolgreichen Version"),
        ("Tagessicherung 20.12. bis 12.01. und vor jedem Update", @"Tagessicherung vom 20\.12\. bis 12\.01\., zusätzlich vor jedem Update"),
        ("Schließen am 13.01. um 0:00 Uhr", @"Schließen am 13\.01\. um 0:00 Uhr"),
        ("Abschlusssicherung, vollständige isolierte Probe, Abbau erst nach bestandener Probe", @"Abschlusssicherung, vollständige isolierte Probe[^|\n]*Abbau erst nach bestandener Probe"),
        ("Quelle und Sperre bleiben bei gescheiterter Probe", @"Quelle und Sperre bleiben bei einer gescheiterten Probe erhalten"),
        ("leere Abholungsliste zum Saisonstart", @"Zum Saisonstart beginnt die Abholungsliste leer: 0 Vorjahresabholungen, auch wenn die Sicherung 1\.251 Abholungen"),
        ("übernommene Stammdaten, Touren und Team", @"Straßen, Annahmestellen, Touren mit Straßenzuordnungen und Team bleiben erhalten"),
        ("Konten und Rechte erst nach Prüfung", @"Konten und Rechte erst nach Prüfung"),
        ("Aufbewahrung bis einschließlich 31.01.2028 als Planungsannahme", @"bis einschließlich 31\.01\.2028 als Planungsannahme"),
        ("Löschung ab 01.02.2028 nur als Rechengröße ohne Löschfreigabe", @"Löschung ab 01\.02\.2028 ist nur eine Rechengröße und keine Löschfreigabe"),
        ("189,84 € und 1.079,34 € nur als Vergleich", @"189,84 € und 1\.079,34 € nur als Vergleich"),
        ("offene Zugangsentscheidungen", @"Offene Zugangsentscheidungen: [^\n]*Microsoft-Mandant[^\n]*Kontenzahl[^\n]*zugelassen[^\n]*Notfallzugang"),
        ("offene Löschentscheidung", @"Offene Löschentscheidung: [^\n]*eigene Freigabe"),
        ("Issue 58 übernimmt die geprüfte Rechnung ohne zweite Nachrechnung", @"Issue 58 \([^)]*\) übernimmt die geprüfte Rechnung dieses Abschnitts, eine zweite Nachrechnung ist nicht beauftragt"),
        ("Issue 59 nach Issue 58, beide mit eigener Freigabe", @"Issue 59 \([^)]*\) nach Issue 58\. Beide brauchen ihre eigene Freigabe"),
        ("alte Szenarien vor Freigabe angepasst", @"passen ihre alten Szenarien[^\n]*?vor ihrer Freigabe an diesen Abgleich an"),
    ];

    // Jahressumme, Steuer, Reserve und Budgetabstand. Prüft einen Abschnitt „Jahressumme und Budget“;
    // ohne Posten (itemsNet null) nur den Block selbst, etwa als Prüfkopie. Gibt die Jahressumme mit Reserve brutto zurück.
    // itemsOpen: offene Posten der Kostentabelle mit ihrem Rechenweg (Name → Formel).
    public static decimal? Budget(string block, Report r, decimal? itemsNet, IReadOnlyDictionary<string, string>? itemsOpen, decimal? reserveSoll)
    {
        var t = ParseTables(block).FirstOrDefault(x => x.Count > 0 && Plain(x[0][0]) == "Jahreswert");
        List<string>? Row(string first) => t?.Skip(1).FirstOrDefault(x => Plain(x[0]).StartsWith(first, StringComparison.Ordinal));
        var known = Row("Bekannte Posten");
        var res = Row("Reserve");
        var sum = Row("Jahressumme mit Reserve");
        var openRow = Row("Offene Posten");
        var gap = Row("Abstand zu 200 € brutto");
        if (known is null || res is null || sum is null || gap is null) { r.Fail("Jahressumme und Budget: Zeile fehlt"); return null; }
        var net = Num(known[1]);
        if (itemsNet is { } n) Compare(r, "Jahresnetto aus den Posten", n, net, " €");
        r.Pass($"Jahresnetto bekannter Posten: {Eur(net)}");
        var vat = R2(net * 0.19m);
        Compare(r, "Umsatzsteuer 19 %", vat, Num(known[2]), " €");
        Compare(r, "Jahresbrutto", net + vat, Num(known[3]), " €");
        var reserve = Num(res[1]);
        if (reserveSoll is { } rs) Compare(r, "Reserve netto aus 240 Serverstunden mit Speicher", rs, reserve, " €");
        r.Emit(reserve > 0 && block.Length > 0, $"Reserve netto: {Eur(reserve)}");
        var resVat = R2(reserve * 0.19m);
        Compare(r, "Umsatzsteuer der Reserve", resVat, Num(res[2]), " €");
        Compare(r, "Reserve brutto", reserve + resVat, Num(res[3]), " €");
        var totalNet = net + reserve;
        var totalVat = R2(totalNet * 0.19m);
        var total = totalNet + totalVat;
        Compare(r, "Jahressumme mit Reserve netto", totalNet, Num(sum[1]), " €");
        Compare(r, "Umsatzsteuer 19 % auf die Jahressumme mit Reserve", totalVat, Num(sum[2]), " €");
        Compare(r, "Jahressumme mit Reserve", total, Num(sum[3]), " €");
        // Offene Posten: benannte Posten stehen in Steuer- und Bruttospalte als „offen“, nie als Betrag (F1).
        var open = new List<string>();
        if (openRow is not null)
        {
            var label = Plain(openRow[1]);
            var items = label is "" or "keine" or "–" ? [] : label.Split(';').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
            var anyOpen = openRow.Skip(2).Any(c => Plain(c).StartsWith("offen", StringComparison.Ordinal));
            if (items.Count > 0 || anyOpen)
                foreach (var (col, what) in new[] { (2, "USt 19 %"), (3, "brutto") })
                {
                    var cell = col < openRow.Count ? Plain(openRow[col]) : "";
                    var ok = cell.StartsWith("offen", StringComparison.Ordinal);
                    var ist = cell.Length == 0 ? "leer" : Num(cell) >= 0 ? Eur(Num(cell)) : cell;
                    r.Emit(ok, ok ? $"Offene Posten {what}: offen" : $"Offene Posten {what}: Soll offen, Ist {ist}");
                }
            foreach (var item in items)
            {
                var colon = item.IndexOf(':');
                var name = (colon < 0 ? item : item[..colon]).Trim();
                var formula = colon < 0 ? "" : item[(colon + 1)..].Trim();
                open.Add(name);
                if (itemsOpen is not null && itemsOpen.TryGetValue(name, out var soll))
                    r.Emit(formula == soll, formula == soll
                        ? $"Offene Posten {name}: {soll} wie in der Kostentabelle"
                        : $"Offene Posten {name}: Soll {soll}, Ist {(formula.Length == 0 ? "ohne Rechenweg" : formula)}");
            }
        }
        if (itemsOpen is not null)
        {
            var same = open.OrderBy(s => s).SequenceEqual(itemsOpen.Keys.OrderBy(s => s));
            r.Emit(same, same ? $"Offene Posten: {(open.Count == 0 ? "keine" : string.Join(", ", open))}"
                : $"Offene Posten: Soll {string.Join(", ", itemsOpen.Keys)}, Ist {string.Join(", ", open)}");
        }
        var distance = 200m - total;
        if (open.Count == 0)
            Compare(r, "Abstand zum Budget von 200 €", distance, Num(gap[3]), " €");
        else
        {
            Compare(r, "Abstand zum Budget ohne offene Posten", distance, Num(gap[3]), " €");
            r.Info($"Abstand zum Budget ohne offene Posten: {Eur(distance)}; Budgeteinhaltung nicht gesichert: {string.Join(", ", open)} offen");
        }
        NoBudgetPromise(r, block, open);
        return total;
    }

    public static readonly Regex Promise =
        new(@"(?i)budget (ist |wird )?(eingehalten|gehalten)|budgeteinhaltung (ist )?gesichert|innerhalb des budgets|hält das budget|budget reicht");

    static void NoBudgetPromise(Report r, string text, IReadOnlyCollection<string> open)
    {
        if (open.Count == 0) return;
        var hit = Promise.Match(text);
        r.Emit(!hit.Success, hit.Success
            ? $"Budgetzusage trotz offener Posten: „{hit.Value}“"
            : "Keine Budgetzusage bei offenen Posten");
    }

    // Quellenverweis: Link, Issue, Tariftabelle des Saisonfalls oder die Preis-API (F3: ein Datum allein genügt nicht).
    static readonly Regex SourceRef = new(@"\]\(https://[^)\s]+\)|Issue \d+|Tariftabelle|Saisonfall oben|Retail Prices API");

    static void ZeroNeedsSource(Report r, List<string> row)
    {
        var posten = Plain(row[0]);
        var cell = row.Count > 6 ? row[6] : "";
        var dated = Regex.IsMatch(cell, @"\d{2}\.\d{2}\.\d{4}");
        var sourced = SourceRef.IsMatch(cell);
        if (!dated && !sourced) { r.Fail($"{posten}: 0,00 € ohne Nachweis, als offene Spanne ausweisen"); return; }
        var ok = dated && sourced;
        r.Emit(ok, ok ? $"{posten} {Plain(row[1])}: 0,00 € mit datierter Quelle"
            : $"{posten} {Plain(row[1])}: 0,00 € ohne {(dated ? "Quelle" : "Datum")}; Soll Quelle mit Datum, Ist „{Plain(cell)}“");
    }

    // Server- und Speicherstunden der Saisonplanung aus Issue 54 (1.008 + 48 + 24), nur Vergleichsgröße im Begleittext.
    const decimal Issue54ServerHours = 1080;

    // Begleittext muss die aus den Tabellen berechnete Aussage wörtlich enthalten; sonst Soll und gefundene Ist-Aussage.
    static void Says(Report r, string section, string what, string soll, string loose)
    {
        var ok = section.Contains(soll, StringComparison.Ordinal);
        var m = Regex.Match(section, loose);
        var ist = m.Success ? m.Value : "fehlt";
        r.Emit(ok, ok ? $"{what}: {soll}" : $"{what}: Soll „{soll}“, Ist „{ist}“");
    }

    static void Compare(Report r, string what, decimal soll, decimal ist, string unit)
    {
        string F(decimal v) => unit == " €" ? Eur(v) : N(v) + unit;
        r.Emit(soll == ist, soll == ist ? $"{what}: {F(soll)}" : $"{what}: Soll {F(soll)}, Ist {F(ist)}");
    }

    static string Terms(List<(string Key, decimal Qty)> terms) =>
        terms.Count == 0 ? "0" : string.Join(" + ", terms.Select(t => $"{N(Math.Round(t.Qty, 4, MidpointRounding.AwayFromZero))} × {t.Key}"));

    static string ShortName(string name) => name.Split(':')[0].Split(',')[0].Trim();

    static int Decimals(decimal shown, string cell)
    {
        var m = Regex.Matches(Plain(cell), @"\d{1,3}(?:\.\d{3})+(?:,(\d+))?|\d+(?:,(\d+))?")
            .FirstOrDefault(x => ParseNum(x.Value) == shown);
        if (m is null) return 0;
        var frac = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        return frac.Length;
    }

    static decimal UnitFactor(string unit)
    {
        var u = Plain(unit);
        var m = Regex.Match(u, @"^(\d{1,3}(?:\.\d{3})*|\d+)");
        var f = m.Success ? ParseNum(m.Value) : 1m;
        return u.Contains("Mio.") ? f * 1_000_000 : f;
    }

    static (decimal A, decimal B) Pair(string cell)
    {
        var parts = Plain(cell).Split('/');
        return parts.Length == 2 ? (Num(parts[0]), Num(parts[1])) : (-1, -1);
    }

    static DateOnly Date(string s) => DateOnly.ParseExact(s, "dd.MM.yyyy", CultureInfo.InvariantCulture);
    static List<DateOnly> Dates(string cell) =>
        Regex.Matches(cell, @"\d{2}\.\d{2}\.\d{4}").Select(m => Date(m.Value)).ToList();
    static int Days(DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber + 1;
    static string Fmt(DateOnly d) => d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    public static string Plain(string cell) => cell.Replace("**", "").Replace("`", "").Trim();

    public static decimal Num(string cell)
    {
        var m = Regex.Match(Plain(cell), @"-?\d{1,3}(\.\d{3})*(,\d+)?|-?\d+(,\d+)?");
        return m.Success ? ParseNum(m.Value) : -1m;
    }

    static decimal LastNum(string cell)
    {
        var p = Plain(cell);
        var i = p.LastIndexOf('=');
        return Num(i >= 0 ? p[(i + 1)..] : p);
    }

    static decimal ParseNum(string s) => decimal.Parse(s.Replace(".", "").Replace(',', '.'), CultureInfo.InvariantCulture);

    public static List<List<List<string>>> ParseTables(string markdown)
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
}

sealed record ModelRow(string Posten, string? Month, List<(string Key, decimal Qty)> Terms)
{
    public (DateOnly From, DateOnly To)? Period { get; init; }
}

// Beispiele E1 bis E12 aus Issue 62: jede Prüfkopie läuft durch dieselbe Nachrechnung, die den Exitcode bestimmt.
static class Examples
{
    // Länge in UTF-8-Bytes und FNV-1a-Prüfsumme des Abschnitts „Saisonfall Feuerwehr Traunstein“ aus Issue 51 (Stand vor Issue 62).
    const int OldSectionBytes = 11326;
    const uint OldSectionFnv = 829422029;
    const int I51Cases = 63;

    public static int Run(string text)
    {
        var failed = 0;
        void T(string id, bool ok, string what)
        {
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {id}: {what}");
            if (!ok) failed++;
        }

        // E1: Kalender des Dokuments
        var doc = Eval(text);
        string[] e1 =
        [
            "PASS Kalender: 20.12.2026 bis 12.01.2027 = 12 + 12 = 24 Tage",
            "PASS Erreichbare Stunden Dezember: 288 h",
            "PASS Erreichbare Stunden Januar: 288 h",
            "PASS Erreichbarkeit: 24 Tage × 24 = 576 Stunden",
            "PASS Modelljahr: 365 − 24 = 341 übrige Tage",
            "PASS Dezember: 60 aktive Stunden innerhalb von 288 erreichbaren Stunden",
            "PASS Januar: 40 aktive Stunden innerhalb von 288 erreichbaren Stunden",
            "PASS Dezember: Bereitschaft 288 − 60 = 228 Stunden",
            "PASS Januar: Bereitschaft 288 − 40 = 248 Stunden",
        ];
        T("E1", doc.Code == 0 && e1.All(doc.Lines.Contains), Expect(doc, e1));

        // E2: 300 aktive Stunden im Dezember
        var e2 = Eval(SetCell(text, "| Aktive Stunden", 1, "300"));
        const string e2Line = "FAIL Dezember: 300 aktive Stunden über 288 erreichbaren Stunden";
        T("E2", e2.Code != 0 && e2.Lines.Contains(e2Line), $"Prüfkopie meldet „{e2Line}“: {e2.Lines.Contains(e2Line)}, Exitcode {e2.Code}");

        // E3: Phasen außerhalb der Erreichbarkeit
        string[] e3 =
        [
            "PASS Serverstunden: 576 Erreichbarkeit + 48 Übergang + 24 Proben = 648",
            "PASS Aufbau am 19.12.2026: 24 Stunden im Dezember",
            "PASS Abschluss mit Quelle am 13.01.2027: 24 Stunden im Januar",
            "PASS Abschlussprobe am 13.01.2027: 12 Stunden im Januar",
            "PASS Jahresprobe am 23.11.2027: 12 Stunden im November",
            "PASS Dauerbestand: 01.12.2026 bis 30.11.2027 = 365 Tage, ohne Server",
        ];
        T("E3", doc.Code == 0 && e3.All(doc.Lines.Contains), Expect(doc, e3));

        // E4 und E9: Prüfkopie des Blocks „Jahressumme und Budget“, ausgewertet von derselben Funktion wie im Dokument
        var section = Checks.Section(text, Checks.NewHeading) ?? "";
        var block = Checks.Sub(section, Checks.BudgetHeading) ?? "";
        var e4Block = SetRows(block, ("| Bekannte Posten", ["80,00", "15,20", "95,20"]), ("| Reserve", ["20,00", "3,80", "23,80"]),
            ("| Jahressumme mit Reserve", ["100,00", "19,00", "119,00"]), ("| Offene Posten", ["keine", "–", "–"]),
            ("| Abstand zu 200 € brutto", ["", "", "81,00"]));
        var e4 = new Report(_ => { });
        Checks.Budget(e4Block, e4, null, null, null);
        string[] e4Lines =
        [
            "PASS Jahresnetto bekannter Posten: 80,00 €", "PASS Umsatzsteuer 19 %: 15,20 €", "PASS Jahresbrutto: 95,20 €",
            "PASS Reserve netto: 20,00 €", "PASS Reserve brutto: 23,80 €", "PASS Jahressumme mit Reserve: 119,00 €",
            "PASS Abstand zum Budget von 200 €: 81,00 €",
        ];
        T("E4", e4.Code == 0 && e4Lines.All(e4.Lines.Contains), Expect(e4, e4Lines));

        // E5: Altbetrag 96,70 € in „Datenbank Rechenzeit“ Dezember
        var e5 = Eval(SetCell(text, "| Datenbank Rechenzeit | Dezember |", 5, "96,70"));
        const string e5Line = "FAIL Datenbank Rechenzeit Dezember: Soll 27,63 €, Ist 96,70 €";
        T("E5", e5.Code != 0 && e5.Lines.Contains(e5Line), $"Prüfkopie meldet „{e5Line}“: {e5.Lines.Contains(e5Line)}, Exitcode {e5.Code}");

        // E6: Dezember-Freimenge für Aufbau und Saison je einmal abgezogen
        var e6Text = SetCell(SetCell(text, "| Funktionstest beim Aufbau 19.12. |", 4, "180.000 / 360.000"), "| Saison 20.–31.12. |", 4, "180.000 / 360.000");
        var e6 = Eval(e6Text);
        const string e6Line = "FAIL Freimenge Dezember mehrfach angerechnet";
        T("E6", e6.Code != 0 && e6.Lines.Contains(e6Line), $"Prüfkopie meldet „{e6Line}“: {e6.Lines.Contains(e6Line)}, Exitcode {e6.Code}");

        // E7: Vorsaison nur bis 12.01.
        var e7 = Eval(SetCell(text, "| Sicherungsablage Abholdaten Vorsaison |", 1, "01.12.2026–12.01.2027"));
        const string e7Line = "FAIL Sicherungsablage: Abholdaten der Vorsaison bis 31.01. fehlen";
        T("E7", e7.Code != 0 && e7.Lines.Contains(e7Line), $"Prüfkopie meldet „{e7Line}“: {e7.Lines.Contains(e7Line)}, Exitcode {e7.Code}");

        // E8: Lizenzen 0,00 € ohne Quelle, Kontenzahl unbekannt
        var e8Text = SetCell(SetCell(SetCell(text, "| Lizenzen |", 2, "–"), "| Lizenzen |", 5, "0,00"), "| Lizenzen |", 6, "");
        var e8 = Eval(e8Text);
        const string e8Line = "FAIL Lizenzen: 0,00 € ohne Nachweis, als offene Spanne ausweisen";
        T("E8", e8.Code != 0 && e8.Lines.Contains(e8Line) && text.Contains("| Kontenzahl | unbekannt |"),
            $"Prüfkopie meldet „{e8Line}“: {e8.Lines.Contains(e8Line)}, Exitcode {e8.Code}");

        // E9: 119,00 € bekannte Kosten mit Reserve, Lizenzen offen
        var e9Block = SetRows(e4Block, ("| Offene Posten", ["Lizenzen: Kontenzahl × 12 Monate × Preis je Konto, beides unbekannt", "offen", "offen"]));
        var e9 = new Report(_ => { });
        Checks.Budget(e9Block, e9, null, null, null);
        const string e9Line = "Abstand zum Budget ohne offene Posten: 81,00 €; Budgeteinhaltung nicht gesichert: Lizenzen offen";
        var promise = e9.Lines.Where(l => Checks.Promise.IsMatch(l)).ToList();
        T("E9", e9.Lines.Contains(e9Line) && promise.Count == 0 && !Checks.Promise.IsMatch(e9Block) && e9.Code == 0,
            $"Prüfkopie meldet „{e9Line}“: {e9.Lines.Contains(e9Line)}, Budgetzusagen in der Ausgabe: {promise.Count}, Exitcode {e9.Code}");

        // E10: Abschnitt aus Issue 51 unverändert, alle bisherigen Fälle bestanden, Vergleichswerte ohne Soll
        var old = Checks.Section(text, Checks.OldHeading) ?? "";
        var bytes = Encoding.UTF8.GetBytes(old);
        var unchanged = bytes.Length == OldSectionBytes && bytes.Aggregate(2166136261u, (h, b) => unchecked((h ^ b) * 16777619u)) == OldSectionFnv;
        var i51Pass = doc.Lines.Count(l => l.StartsWith("PASS I51-", StringComparison.Ordinal));
        var i51Fail = doc.Lines.Count(l => l.StartsWith("FAIL I51-", StringComparison.Ordinal));
        var newCases = doc.Lines.Count(l => l.StartsWith("PASS ", StringComparison.Ordinal) && !l.StartsWith("PASS I51-", StringComparison.Ordinal));
        var asSoll = doc.Lines.Count(l => l.Contains("Soll 1.079,34") || l.Contains("Soll 189,84"));
        T("E10", unchanged && old.Contains("**907,01**") && old.Contains("**1.079,34**") && i51Pass == I51Cases && i51Fail == 0
                 && newCases > 0 && section.Contains("| 1.079,34 |") && section.Contains("| 189,84 |") && asSoll == 0
                 && doc.Lines.Contains("PASS Vergleichswert 1.079,34 € (Issue 51) nur zum Vergleich")
                 && doc.Lines.Contains("PASS Vergleichswert 189,84 € (Issue 54) nur zum Vergleich"),
            $"Abschnitt aus Issue 51 unverändert: {unchanged}; {i51Pass} von {I51Cases} bisherigen Fällen PASS, {i51Fail} FAIL; {newCases} eigene Fälle für 24 Tage; 1.079,34 € und 189,84 € nur Vergleich, als Soll verwendet: {asSoll}");

        // E11: Abgleich vollständig
        var e11 = Checks.Abgleich.Select(a => $"PASS Abgleich: {a.Name}").ToArray();
        T("E11", e11.All(doc.Lines.Contains), Expect(doc, e11));

        // E12: Satz zur leeren Abholungsliste fehlt
        const string sentence = "Zum Saisonstart beginnt die Abholungsliste leer: 0 Vorjahresabholungen, auch wenn die Sicherung 1.251 Abholungen der Vorsaison enthält. ";
        var e12Text = text.Contains(sentence) ? text.Replace(sentence, "") : text + "\n<!-- Prüfkopie nicht erzeugbar -->";
        var e12 = Eval(e12Text);
        const string e12Line = "FAIL Abgleich: leere Abholungsliste zum Saisonstart fehlt";
        T("E12", text.Contains(sentence) && e12.Code != 0 && e12.Lines.Contains(e12Line),
            $"Prüfkopie meldet „{e12Line}“: {e12.Lines.Contains(e12Line)}, Exitcode {e12.Code}");

        // Regressionsfälle zu den Prüfbefunden F1 bis F4 (Review von Issue 62)
        Console.WriteLine();
        Console.WriteLine("Regressionsfälle F1 bis F4 an Dokument und Prüfkopien:");

        // F1: offene Lizenzen in der Jahresübersicht als 0,00 € oder mit anderem Rechenweg
        var f1a = Eval(SetCell(text, "| Offene Posten", 3, "0,00"));
        const string f1aLine = "FAIL Offene Posten brutto: Soll offen, Ist 0,00 €";
        var f1b = Eval(SetCell(text, "| Offene Posten", 1, "Lizenzen: Kontenzahl × Preis je Konto"));
        const string f1bLine = "FAIL Offene Posten Lizenzen: Soll Kontenzahl × 12 Monate × Preis je Konto, Ist Kontenzahl × Preis je Konto";
        string[] f1Doc = ["PASS Offene Posten USt 19 %: offen", "PASS Offene Posten brutto: offen", "PASS Offene Posten Lizenzen: Kontenzahl × 12 Monate × Preis je Konto wie in der Kostentabelle"];
        T("F1", f1a.Code != 0 && f1a.Lines.Contains(f1aLine) && f1b.Code != 0 && f1b.Lines.Contains(f1bLine) && doc.Code == 0 && f1Doc.All(doc.Lines.Contains),
            $"Brutto 0,00 € meldet „{f1aLine}“: {f1a.Lines.Contains(f1aLine)}, Exitcode {f1a.Code}; anderer Rechenweg meldet „{f1bLine}“: {f1b.Lines.Contains(f1bLine)}, Exitcode {f1b.Code}; {Expect(doc, f1Doc)}");

        // F2: falsche Jahressumme im Vergleich und falscher Betrag eines Postens ohne Menge, je mit Soll und Ist
        var f2a = Eval(SetCell(text, "| Neue Jahressumme mit Reserve", 1, "189,84"));
        const string f2aLine = "FAIL Neue Jahressumme mit Reserve aus den Posten: Soll 117,98 €, Ist 189,84 €";
        var f2b = Eval(SetCell(text, "| Zertifikat |", 5, "5,00"));
        const string f2bLine = "FAIL Zertifikat Jahr: Soll 0,00 €, Ist 5,00 €";
        T("F2", f2a.Code != 0 && f2a.Lines.Contains(f2aLine) && f2b.Code != 0 && f2b.Lines.Contains(f2bLine),
            $"Jahressumme meldet „{f2aLine}“: {f2a.Lines.Contains(f2aLine)}, Exitcode {f2a.Code}; Zertifikat meldet „{f2bLine}“: {f2b.Lines.Contains(f2bLine)}, Exitcode {f2b.Code}");

        // F3: Nullbetrag mit Datum, aber ohne Quelle
        var f3 = Eval(SetCell(text, "| Zertifikat |", 6, "16.12.2026"));
        const string f3Line = "FAIL Zertifikat Jahr: 0,00 € ohne Quelle; Soll Quelle mit Datum, Ist „16.12.2026“";
        T("F3", f3.Code != 0 && f3.Lines.Contains(f3Line) && doc.Lines.Contains("PASS Zertifikat Jahr: 0,00 € mit datierter Quelle"),
            $"Prüfkopie meldet „{f3Line}“: {f3.Lines.Contains(f3Line)}, Exitcode {f3.Code}");

        // F4: Begleittext zu Speicherüberlappung und Serverstunden passt zu den Tabellen
        string[] f4Doc =
        [
            "PASS Begleittext Vorsaison: vom 01.12.2026 bis einschließlich 31.01.2027 in der Ablage (62 Tage)",
            "PASS Begleittext Überlappung: ab dem 20.12.2026 hinzu, beide liegen also vom 20.12.2026 bis 31.01.2027 gemeinsam vor (43 Tage)",
            "PASS Begleittext Serverstunden: 432 Serverstunden weg (648 statt 1.080)",
        ];
        var f4 = Eval(text.Replace("(648 statt 1.080)", "(1.080 statt 648)").Replace("gemeinsam vor (43 Tage)", "gemeinsam vor (62 Tage)"));
        string[] f4Lines =
        [
            "FAIL Begleittext Serverstunden: Soll „432 Serverstunden weg (648 statt 1.080)“, Ist „432 Serverstunden weg (1.080 statt 648)“",
            "FAIL Begleittext Überlappung: Soll „ab dem 20.12.2026 hinzu, beide liegen also vom 20.12.2026 bis 31.01.2027 gemeinsam vor (43 Tage)“, Ist „ab dem 20.12.2026 hinzu, beide liegen also vom 20.12.2026 bis 31.01.2027 gemeinsam vor (62 Tage)“",
        ];
        T("F4", doc.Code == 0 && f4Doc.All(doc.Lines.Contains) && f4.Code != 0 && f4Lines.All(f4.Lines.Contains),
            $"{Expect(doc, f4Doc)}; Prüfkopie mit vertauschten Stunden und falscher Überlappung: {Expect(f4, f4Lines)}");

        return failed;
    }

    static Report Eval(string text)
    {
        var r = new Report(_ => { });
        Checks.Evaluate(text, r);
        return r;
    }

    static string Expect(Report r, string[] lines)
    {
        var missing = lines.Where(l => !r.Lines.Contains(l)).ToList();
        return missing.Count == 0
            ? $"{lines.Length} erwartete Meldungen, Exitcode {r.Code}"
            : $"fehlende Meldungen: {string.Join(" | ", missing)}; Exitcode {r.Code}";
    }

    // Ersetzt in der einzigen Tabellenzeile, die mit prefix beginnt, die Zelle col (0-basiert).
    static string SetCell(string text, string prefix, int col, string value)
    {
        var lines = text.Split('\n');
        var hits = lines.Select((l, i) => (l, i)).Where(x => x.l.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        if (hits.Count != 1) throw new InvalidOperationException($"Prüfkopie: Zeile „{prefix}“ {hits.Count}-mal gefunden");
        var cells = hits[0].l.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToList();
        cells[col] = value;
        lines[hits[0].i] = "| " + string.Join(" | ", cells) + " |";
        return string.Join('\n', lines);
    }

    static string SetRows(string block, params (string Prefix, string[] Cells)[] rows)
    {
        foreach (var (prefix, cells) in rows)
            for (var c = 0; c < cells.Length; c++)
                block = SetCell(block, prefix, c + 1, cells[c]);
        return block;
    }
}

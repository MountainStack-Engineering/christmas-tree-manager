using ChristmasTreeManager.Models;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using static ChristmasTreeManager.Services.TourSheet;

namespace ChristmasTreeManager.Services;

internal sealed record RouteStop(int Number, string Street, MapPoint? Location);

internal static class TourRoutePage
{
    internal static IDocument Create(CollectionTourExport tour, Image crest, Image truck)
    {
        var stops = tour.Registrations.Select((r, i) => new RouteStop(i + 1, r.Street, r.Location)).ToList();
        return Document.Create(document =>
        {
            for (int first = 0; first < stops.Count;)
            {
                var chunk = new List<RouteStop>();
                var streets = new List<(string Name, int First, int Last)>();
                if (first > 0) first--; // Show the connecting leg on the next sheet.
                while (first < stops.Count && chunk.Count < 48)
                {
                    var stop = stops[first];
                    if (streets.Count > 0 && streets[^1].Name == stop.Street)
                        streets[^1] = (stop.Street, streets[^1].First, stop.Number);
                    else if (streets.Count == 14) break;
                    else streets.Add((stop.Street, stop.Number, stop.Number));
                    chunk.Add(stop);
                    first++;
                }
                var map = chunk.Any(s => s.Location != null) ? new TourRouteMap(chunk) : null;
                var drawing = map?.Draw();
                var missing = chunk.Where(s => s.Location == null).Select(s => s.Number).ToList();
                var start = chunk[0].Number;
                var last = chunk[^1].Number;
                document.Page(page =>
                {
                    Paper(page);
                    Header(page.Header(), crest, truck, $"Route · {tour.Name}");
                    page.Content().ScaleToFit().Column(body =>
                    {
                        body.Spacing(7);
                        body.Item().Row(row =>
                        {
                            row.RelativeItem().Text(start == last ? $"Stopp {start}" : $"Stopps {start}–{last} von {stops.Count}")
                                .ExtraBold().FontSize(14).FontColor(Red);
                            row.AutoItem().AlignMiddle().Text("Nummern wie auf der Sammelliste").Bold().FontColor(Grey);
                        });
                        if (drawing != null)
                            body.Item().Border(.7f).BorderColor(Line).Svg(drawing).FitWidth();
                        body.Item().Background(Shade).Padding(7).Row(row =>
                        {
                            void Endpoint(int number, string label) => row.RelativeItem().PaddingHorizontal(3).Column(entry =>
                            {
                                entry.Item().Text($"{label}  /  {number}").Bold().FontSize(9).FontColor(Red);
                                entry.Item().Text(tour.Registrations[number - 1].Address).ExtraBold().FontSize(11);
                            });
                            Endpoint(start, start == 1 ? "START" : "ANSCHLUSS");
                            if (last != start) Endpoint(last, last == stops.Count ? "LETZTER STOPP" : "WEITER AUF DER FOLGESEITE");
                        });
                        if (missing.Count > 0)
                            body.Item().BorderLeft(3).BorderColor(Red).PaddingLeft(6)
                                .Text($"Ohne Kartenpunkt · Nr. {string.Join(", ", missing)} – Adresse in der Liste prüfen.").Bold();
                        if (map?.Gaps.Count > 0)
                            body.Item().Text($"Anfahrt prüfen · Keine Straßenverbindung für Nr. {string.Join(", ", map.Gaps)}").Bold().FontColor(Red);
                        body.Item().PaddingTop(2).Row(row =>
                        {
                            var split = (streets.Count + 1) / 2;
                            for (int column = 0; column < 2; column++)
                                row.RelativeItem().PaddingRight(7).Column(index =>
                                {
                                    foreach (var (name, from, to) in streets.Skip(column * split).Take(split))
                                        index.Item().BorderBottom(.5f).BorderColor(Line).PaddingVertical(3).Row(line =>
                                        {
                                            line.ConstantItem(56).Text(from == to ? $"{from}" : $"{from}–{to}").ExtraBold().FontColor(Red);
                                            line.RelativeItem().Text(name).Bold();
                                        });
                                });
                        });
                        body.Item().Text(map?.HasRoute == true
                            ? "Die rote Linie zeigt die vorgeschlagene Route. Abbiegeverbote, Sperren und Fahrzeugmaße vor Ort prüfen."
                            : "Reihenfolge gemäß Sammelliste. Anfahrt und Fahrzeugmaße vor Ort prüfen.")
                            .FontColor(Grey).FontSize(9);
                        body.Item().Text("Kartendaten © OpenStreetMap-Mitwirkende  ·  openstreetmap.org/copyright  ·  ODbL 1.0")
                            .FontColor(Grey).FontSize(8);
                    });
                    Footer(page.Footer());
                });
            }
        });
    }
}

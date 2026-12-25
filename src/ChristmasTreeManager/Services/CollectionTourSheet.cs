using ChristmasTreeManager.Models;
using QuestPDF.Fluent;
using static ChristmasTreeManager.Services.TourSheet;
using QuestPDF.Infrastructure;

namespace ChristmasTreeManager.Services;

internal static class CollectionTourSheet
{
    public static byte[] Render(CollectionTourExport? tour, TourPrintLink? link)
    {
        using var crest = Asset("TourCrest");
        using var truck = Asset("TourTruck");
        var list = Document.Create(document => document.Page(page =>
        {
            Paper(page);
            if (tour == null) return;

            var total = tour.Registrations.Sum(x => (long)x.TreeCount);
            Header(page.Header(), crest, truck, $"Sammeltour: {tour.Name}");
            page.Content().Column(body =>
            {
                body.Item().PaddingBottom(10).Row(row =>
                {
                    row.RelativeItem().PaddingRight(10).AlignMiddle().Column(team =>
                    {
                        team.Spacing(3);
                        void Field(string label, string? value) => team.Item().Text(t =>
                        {
                            t.Span(label + ": ").Bold();
                            t.Span(string.IsNullOrWhiteSpace(value) ? "—" : value);
                        });
                        Field("Fahrzeug", tour.Vehicle);
                        Field("Fahrer", tour.Driver);
                        Field("Teamleiter", tour.TeamLeader);
                        Field("Team", tour.Staff);
                        Field("Anzahl", $"{total} {(total == 1 ? "Baum" : "Bäume")} · {StopCount(tour)}");
                    });
                });
                if (tour.Registrations.Count > 0 && tour.Registrations.All(r => r.Location == null))
                {
                    var streets = tour.Registrations.Select(r => r.Street).Where((s, i) => s.Length > 0 && (i == 0 || s != tour.Registrations[i - 1].Street));
                    body.Item().PaddingBottom(9).BorderLeft(3).BorderColor(Red).PaddingLeft(7).Column(route =>
                    {
                        route.Item().Text("Route ohne Kartenpunkte · Adressen vor Ort prüfen").Bold();
                        route.Item().Text(string.Join(" → ", streets));
                    });
                }
                body.Item().Table(table =>
                {
                    table.ColumnsDefinition(c => c.RelativeColumn());
                    table.Header(h => Pickup(h.Cell(), 0, null));
                    if (tour.Registrations.Count == 0)
                    {
                        table.Cell().Padding(12).Text("Für diese Tour sind keine Abholungen eingetragen.").FontColor(Grey);
                        Summary(table.Cell(), tour, total);
                    }
                    for (int i = 0; i < tour.Registrations.Count; i++)
                    {
                        var last = i == tour.Registrations.Count - 1;
                        table.Cell().PreventPageBreak().Column(block =>
                        {
                            Pickup(block.Item(), i + 1, tour.Registrations[i]);
                            if (last) Summary(block.Item(), tour, total);
                        });
                    }
                });
            });
            Footer(page.Footer());
        }));
        if (tour == null) return list.GeneratePdf();
        var cover = TourCoverPage.Collection(tour, link, crest, truck);
        var packet = tour.Registrations.Any(r => r.Location != null)
            ? Document.Merge(cover, TourRoutePage.Create(tour, crest, truck), list)
            : Document.Merge(cover, list);
        return packet.UseOriginalPageNumbers().GeneratePdf();
    }

    // Gemeinsames Raster für die wiederholte Kopfzeile und jeden Stopp.
    private static void Pickup(IContainer box, int number, RegistrationExport? item)
    {
        var heading = item == null;
        box.BorderBottom(.5f).BorderColor(heading ? Red : Line)
            .Background(heading ? Red : number % 2 == 0 ? Shade : "#FFFFFF")
            .Column(block =>
            {
                block.Item().MinHeight(23)
                    .DefaultTextStyle(s => heading ? s.FontColor("#FFFFFF").Bold().FontSize(9) : s)
                    .Row(row =>
                    {
                        row.ConstantItem(28).AlignMiddle().AlignCenter().Text(heading ? "Nr." : number.ToString())
                            .FontSize(9).FontColor(heading ? "#FFFFFF" : Grey);
                        row.RelativeItem(1.55f).AlignMiddle().Padding(3).Text(heading ? "Adresse / Hinweise" : item!.Address?.Trim() ?? "").Bold();
                        row.RelativeItem(1).AlignMiddle().Padding(3).Text(heading ? "Name" : item!.Customer?.Trim() ?? "");
                        row.ConstantItem(48).AlignMiddle().AlignCenter().Text(heading ? "Bäume" : item!.TreeCount.ToString())
                            .ExtraBold().FontSize(item?.TreeCount > 999999 ? 7 : heading ? 9 : 11);
                        var check = row.ConstantItem(30).AlignMiddle().AlignCenter();
                        if (heading) check.Text("OK");
                        else CheckBox(check);
                    });
                if (!string.IsNullOrWhiteSpace(item?.Comment))
                {
                    block.Item().PaddingLeft(31).PaddingRight(30).PaddingBottom(6)
                        .BorderLeft(2).BorderColor(Red).PaddingLeft(6)
                        .Text(item.Comment.Trim()).FontColor(Ink);
                }
            });
    }

    private static string StopCount(CollectionTourExport tour) =>
        tour.Registrations.Count == 1 ? "1 Stopp" : $"{tour.Registrations.Count} Stopps";

    private static void Summary(IContainer box, CollectionTourExport tour, long total) =>
        box.BorderTop(1).BorderColor(Red).PaddingVertical(7).Row(row =>
        {
            row.RelativeItem().Text(StopCount(tour)).Bold();
            row.AutoItem().Text($"Summe Bäume: {total}").ExtraBold().FontColor(Red).FontSize(13);
        });
}

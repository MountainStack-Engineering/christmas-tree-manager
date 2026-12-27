using ChristmasTreeManager.Models;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using static ChristmasTreeManager.Services.TourSheet;

namespace ChristmasTreeManager.Services;

internal static class DistributionTourSheet
{
    public static byte[] Render(IEnumerable<DistributionTourExport?> tours)
    {
        using var crest = Asset("TourCrest");
        using var truck = Asset("TourTruck");
        // Jede Tour behält auch im Sammeldruck ihre eigene Seitenzählung.
        var documents = tours.Select(tour => Document.Create(document => document.Page(page =>
        {
            Paper(page);
            if (tour == null) return;
            page.Background().PaddingVertical(7, Unit.Millimetre).AlignCenter()
                .LineVertical(.65f).LineColor("#99918D").LineDashPattern([4, 4]);
            Pair(page.Header(), half => Header(half, crest, truck, $"Zetteltour: {tour.Name}", compact: true));
            Pair(page.Footer(), half => Footer(half, compact: true));
            page.Content().Column(body =>
            {
                Pair(body.Item().PaddingBottom(10), half => half.Text(t =>
                {
                    t.Span("Team: ").Bold();
                    t.Span(string.IsNullOrWhiteSpace(tour.Staff) ? "—" : tour.Staff);
                }));
                if (tour.Streets.Count == 0)
                {
                    Summary(body.Item(), 0);
                    return;
                }
                var total = tour.Streets.Sum(street => (long)street.DistributionTourFormCount);
                body.Item().Table(table =>
                {
                    table.ColumnsDefinition(c => c.RelativeColumn());
                    table.Header(h => Pair(h.Cell(), half => StreetRow(half, null, false)));
                    for (int i = 0; i < tour.Streets.Count; i++)
                    {
                        table.Cell().PreventPageBreak().Column(block =>
                        {
                            Pair(block.Item(), half => StreetRow(half, tour.Streets[i], i % 2 == 1));
                            if (i == tour.Streets.Count - 1) Summary(block.Item(), total);
                        });
                    }
                });
                if (tour.Route is { } route)
                {
                    Pair(body.Item().ShowEntire(), half => half.Column(plan =>
                    {
                        plan.Item().Text(route.Summary).Bold().FontColor(Red).FontSize(10);
                        plan.Item().PaddingVertical(3).Image(route.Map).FitWidth();
                        plan.Item().Text("© OpenStreetMap-Mitwirkende · openstreetmap.org/copyright").FontSize(7);
                        plan.Item().PaddingTop(4).Text(route.Directions).FontSize(9);
                        plan.Item().PaddingTop(8).Text("Dauer ______ min       Zettel übrig ______").Bold().FontSize(9);
                    }));
                }
            });
        })));
        return Document.Merge(documents).UseOriginalPageNumbers().GeneratePdf();
    }

    // Beide Exemplare stehen auf derselben Höhe, auch wenn Straßennamen umbrechen.
    private static void Pair(IContainer box, Action<IContainer> draw) => box.Row(row =>
    {
        row.Spacing(7, Unit.Millimetre);
        draw(row.RelativeItem());
        draw(row.RelativeItem());
    });

    private static void StreetRow(IContainer box, Street? street, bool shaded)
    {
        var heading = street == null;
        box.BorderBottom(.5f).BorderColor(heading ? Red : Line)
            .Background(heading ? Red : shaded ? Shade : "#FFFFFF")
            .MinHeight(23).DefaultTextStyle(s => heading ? s.FontColor("#FFFFFF").Bold().FontSize(9) : s)
            .Row(row =>
            {
                row.RelativeItem(1).AlignMiddle().Padding(4).Text(heading ? "Ort" : street!.City?.Trim() ?? "").FontSize(9);
                row.RelativeItem(1.84f).AlignMiddle().Padding(3).Text(heading ? "Straße" : StreetLabel(street!)).Bold();
                var count = row.ConstantItem(45).AlignMiddle().AlignCenter();
                var check = row.ConstantItem(23).AlignMiddle().AlignCenter();
                if (heading)
                {
                    count.Text("Zettel");
                    check.Text("OK");
                }
                else
                {
                    var forms = street!.DistributionTourFormCount;
                    count.Text(forms.ToString()).ExtraBold().FontSize(forms > 999999 ? 7 : 11);
                    CheckBox(check);
                }
            });
    }

    internal static string StreetLabel(Street street)
    {
        var name = street.Name?.Trim() ?? "";
        var lo = street.LowestHouseNumber;
        var hi = street.HighestHouseNumber;
        if (hi == uint.MaxValue) return lo <= 1 ? name : $"{name} ab {lo}";
        return hi == lo ? $"{name} Nr. {lo}" : $"{name} {lo}–{hi}";
    }

    private static void Summary(IContainer box, long total) => Pair(box, half =>
        half.BorderTop(1).BorderColor(Red).PaddingVertical(7).AlignRight()
            .Text($"Summe Zettel: {total}").ExtraBold().FontColor(Red).FontSize(12));
}

using ChristmasTreeManager.Models;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using static ChristmasTreeManager.Services.TourSheet;

namespace ChristmasTreeManager.Services;

internal static class TourCoverPage
{
    internal static IDocument Collection(CollectionTourExport tour, TourPrintLink? link, Image crest, Image truck)
    {
        var count = tour.Registrations.Count;
        var trees = tour.Registrations.Sum(x => (long)x.TreeCount);
        var cover = tour.Cover;
        var amount = $"{count} {(count == 1 ? "Stopp" : "Stopps")}  ·  {trees} {(trees == 1 ? "Baum" : "Bäume")}";
        return Document.Create(document => document.Page(page =>
        {
            Paper(page);
            page.Header().PaddingBottom(12).Row(row =>
            {
                row.ConstantItem(56).AlignMiddle().Image(crest);
                row.RelativeItem().AlignMiddle().PaddingLeft(14).Column(title =>
                {
                    title.Item().Text("AKTION").ExtraBold().FontSize(15).LetterSpacing(.12f);
                    title.Item().Text("Christbaum").ExtraBold().FontSize(30).FontColor(Red);
                });
                row.ConstantItem(128).Image(truck);
            });
            // Die Zugangsdaten behalten ihre Größe, auch bei langen Teamnamen.
            if (link != null) page.Footer().PaddingTop(10).Element(box => Access(box, link));
            page.Content().ScaleToFit().Column(body =>
            {
                body.Spacing(14);
                body.Item().Background(Red).Padding(15).DefaultTextStyle(s => s.FontColor("#FFFFFF")).Row(row =>
                {
                    row.RelativeItem().Column(title =>
                    {
                        title.Item().Text("SAMMELTOUR").Bold().LetterSpacing(.1f).FontSize(11);
                        title.Item().Text(tour.Name).ExtraBold().FontSize(26);
                        title.Item().PaddingTop(4).Text(amount).Bold().FontSize(13);
                    });
                    if (!string.IsNullOrWhiteSpace(cover.Number))
                        row.ConstantItem(100).PaddingLeft(10).AlignMiddle().Background("#FFFFFF").Padding(7)
                            .AlignCenter().Text(cover.Number.Trim()).ExtraBold().FontSize(24).FontColor(Red);
                });

                body.Item().Column(crew =>
                {
                    crew.Spacing(4);
                    void Field(string label, string? value)
                    {
                        if (string.IsNullOrWhiteSpace(value)) return;
                        crew.Item().Row(row =>
                        {
                            row.ConstantItem(110).Text(label).FontColor(Grey).FontSize(12);
                            row.RelativeItem().Text(value.Trim()).Bold().FontSize(13);
                        });
                    }
                    Field("Fahrzeug", tour.Vehicle);
                    Field("Fahrer", tour.Driver);
                    Field("Teamleitung", tour.TeamLeader);
                    Field("Team", tour.Staff);
                });

                if (!string.IsNullOrWhiteSpace(cover.Phone) || !string.IsNullOrWhiteSpace(cover.Contact))
                    body.Item().Background(Shade).Padding(12).Column(contact =>
                    {
                        if (!string.IsNullOrWhiteSpace(cover.Phone))
                        {
                            contact.Item().Text("Kummernummer").Bold().FontSize(12).FontColor(Red);
                            contact.Item().Text(cover.Phone.Trim()).ExtraBold().FontSize(21);
                        }
                        if (!string.IsNullOrWhiteSpace(cover.Contact))
                            contact.Item().PaddingTop(2).Text(cover.Contact.Trim()).FontSize(12);
                    });
                if (!string.IsNullOrWhiteSpace(cover.Start) || !string.IsNullOrWhiteSpace(cover.Lunch))
                    body.Item().Row(row =>
                    {
                        row.Spacing(14);
                        void Time(string label, string value)
                        {
                            if (string.IsNullOrWhiteSpace(value)) return;
                            row.RelativeItem().BorderTop(1).BorderColor(Line).PaddingTop(6).Column(time =>
                            {
                                time.Item().Text(label).FontColor(Grey).FontSize(11);
                                time.Item().Text(value.Trim()).Bold().FontSize(14);
                            });
                        }
                        Time("Start", cover.Start);
                        Time("Mittag", cover.Lunch);
                    });
                if (!string.IsNullOrWhiteSpace(cover.Notes))
                {
                    body.Item().Column(notes =>
                    {
                        notes.Item().Text("Hinweise für das Team").ExtraBold().FontSize(14);
                        notes.Item().PaddingTop(4).Text(cover.Notes.Trim()).FontSize(12).LineHeight(1.25f);
                    });
                }
                if (!string.IsNullOrWhiteSpace(cover.Safety))
                    body.Item().BorderLeft(3).BorderColor(Red).Background("#FFF5F2").Padding(12).Column(safety =>
                    {
                        safety.Item().Text("Sicherheit").ExtraBold().FontSize(14).FontColor(Red);
                        safety.Item().PaddingTop(4).Text(cover.Safety.Trim()).FontSize(12).LineHeight(1.22f);
                    });
            });
        }));
    }

    private static void Access(IContainer box, TourPrintLink link)
    {
        using var code = QRCoder.QRCodeGenerator.GenerateQrCode(link.Url, QRCoder.QRCodeGenerator.ECCLevel.Q);
        using var png = new QRCoder.PngByteQRCode(code);
        box.BorderTop(2).BorderColor(Red).PaddingTop(6).Row(row =>
        {
            row.RelativeItem().PaddingRight(10).AlignMiddle().Column(guide =>
            {
                guide.Spacing(3);
                guide.Item().Text("Einsatzmodus").ExtraBold().FontSize(15).FontColor(Red);
                if (link.LastDay is { } day)
                {
                    guide.Item().Text("QR-Code scannen und PIN vom Deckblatt eingeben.").FontSize(11);
                    guide.Item().Text($"PIN  {link.Pin}       Tourcode  {link.Code}").ExtraBold().FontSize(16);
                    var entry = new Uri(link.Url);
                    guide.Item().Text(entry.Authority + entry.AbsolutePath).FontSize(10);
                    guide.Item().Text($"Nur für das Team · gültig bis {day:dd.MM.yyyy}").FontSize(10).FontColor(Grey);
                }
                else guide.Item().Text("QR-Code scannen und mit dem eigenen Konto anmelden.").FontSize(12);
            });
            row.ConstantItem(39, Unit.Millimetre).AlignMiddle().Hyperlink(link.Url).Image(png.GetGraphic(12));
        });
    }
}

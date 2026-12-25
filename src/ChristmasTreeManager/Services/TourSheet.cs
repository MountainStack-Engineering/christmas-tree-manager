using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ChristmasTreeManager.Services;

internal static class TourSheet
{
    internal const string Red = "#B91E12";
    internal const string Ink = "#241F1E";
    internal const string Grey = "#625D5A";
    internal const string Line = "#D6CFCA";
    internal const string Shade = "#F6F5F3";

    internal static void Paper(PageDescriptor page)
    {
        page.Size(PageSizes.A4);
        page.MarginHorizontal(13, Unit.Millimetre);
        page.MarginVertical(11, Unit.Millimetre);
        page.DefaultTextStyle(s => s.FontFamily(Fonts.Lato).FontSize(10).FontColor(Ink));
    }

    internal static void Header(IContainer box, Image crest, Image truck, string caption, bool compact = false)
    {
        box.PaddingBottom(10).BorderBottom(2).BorderColor(Red).PaddingBottom(5).Row(row =>
        {
            row.ConstantItem(compact ? 25 : 37).AlignMiddle().Image(crest);
            row.RelativeItem().AlignMiddle().PaddingLeft(compact ? 6 : 10).Column(title =>
            {
                title.Item().Text("AKTION CHRISTBAUM").ExtraBold().FontColor(Red).FontSize(compact ? 8 : 11).LetterSpacing(.08f);
                title.Item().Text(caption).ExtraBold().FontSize(compact ? 14 : 21);
            });
            row.ConstantItem(compact ? 46 : 78).AlignMiddle().Image(truck);
        });
    }

    internal static void Footer(IContainer box, bool compact = false)
    {
        box.PaddingTop(8).BorderTop(1).BorderColor(Line).PaddingTop(6).Row(row =>
        {
            row.RelativeItem().Text(compact ? "Feuerwehr Stadt Traunstein" : "Freiwillige Feuerwehr Stadt Traunstein  /  Aktion Christbaum")
                .FontSize(9).FontColor(Grey);
            row.AutoItem().Text(t =>
            {
                t.DefaultTextStyle(s => s.Bold().FontSize(9));
                t.Span("Seite ");
                t.CurrentPageNumber();
                t.Span(" von ");
                t.TotalPages();
            });
        });
    }

    internal static void CheckBox(IContainer box) =>
        box.Width(13).Height(13).Border(.9f).BorderColor(Grey).Background("#FFFFFF");

    internal static Image Asset(string name)
    {
        using var stream = typeof(TourSheet).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Druckmotiv {name} fehlt.");
        return Image.FromStream(stream);
    }
}

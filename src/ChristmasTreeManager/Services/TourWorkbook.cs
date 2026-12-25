using DocumentFormat.OpenXml.Spreadsheet;

namespace ChristmasTreeManager.Services;

internal static class TourWorkbook
{
    // Die vorhandenen Spalten, Zelltypen und Rechte bleiben beim Export erhalten.
    public static Stylesheet Styles()
    {
        static Fill Solid(string rgb) => new(new PatternFill(
            new ForegroundColor { Rgb = rgb }, new BackgroundColor { Indexed = 64 })
            { PatternType = PatternValues.Solid });

        static CellFormat Format(uint font, uint fill, bool date = false) => new(
            new Alignment { Vertical = VerticalAlignmentValues.Center, WrapText = true })
        {
            FontId = font, FillId = fill, BorderId = 0, FormatId = 0,
            NumberFormatId = date ? 14U : 0U, ApplyNumberFormat = date,
            ApplyAlignment = true, ApplyFill = true, ApplyFont = true
        };

        return new Stylesheet(
            new Fonts(
                new Font(new FontSize { Val = 11 }, new Color { Rgb = "FF241F1E" }, new FontName { Val = "Calibri" }),
                new Font(new Bold(), new FontSize { Val = 11 }, new Color { Rgb = "FFFFFFFF" }, new FontName { Val = "Calibri" })
            ) { Count = 2 },
            new Fills(
                new Fill(new PatternFill { PatternType = PatternValues.None }),
                new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
                Solid("FFB91E12"), Solid("FFF6F5F3")
            ) { Count = 4 },
            new Borders(new Border()) { Count = 1 },
            new CellStyleFormats(new CellFormat { NumberFormatId = 0, FontId = 0, FillId = 0, BorderId = 0 }) { Count = 1 },
            new CellFormats(Format(0, 0), Format(0, 0, true), Format(1, 2), Format(0, 3), Format(0, 3, true)) { Count = 5 },
            new CellStyles(new CellStyle { Name = "Normal", FormatId = 0, BuiltinId = 0 }) { Count = 1 });
    }

    public static void Layout(Worksheet sheet, SheetData data)
    {
        var header = data.GetFirstChild<Row>()!;
        header.Height = 27;
        header.CustomHeight = true;
        var columns = new Columns();
        uint index = 0;
        foreach (var cell in header.Elements<Cell>())
        {
            cell.StyleIndex = 2;
            index++;
            var width = cell.InnerText switch
            {
                "Address" or "Comment" or "Staff" or "DisplayName" => 42,
                "DistributionTourFormCount" or "CollectionTourOrderNumber" => 32,
                "Mail" or "Id" or "CollectionTourId" or "DistributionTourId" => 38,
                "Customer" or "Name" or "TeamLeader" or "Driver" => 28,
                "TreeCount" => 16,
                _ => 24
            };
            columns.Append(new Column { Min = index, Max = index, Width = width, CustomWidth = true });
        }
        var count = 1;
        foreach (var row in data.Elements<Row>().Skip(1))
        {
            if (++count % 2 == 0) continue;
            foreach (var cell in row.Elements<Cell>())
                cell.StyleIndex = cell.StyleIndex?.Value == 1 ? 4U : 3U;
        }

        sheet.InsertBefore(new SheetViews(new SheetView(
            new Pane { VerticalSplit = 1, TopLeftCell = "A2", ActivePane = PaneValues.BottomLeft, State = PaneStateValues.Frozen })
            { WorkbookViewId = 0, ShowGridLines = false }), data);
        sheet.InsertBefore(columns, data);
        var end = "";
        for (; index > 0; index = (index - 1) / 26)
            end = (char)('A' + (index - 1) % 26) + end;
        sheet.Append(new AutoFilter { Reference = $"A1:{end}{count}" });
    }
}

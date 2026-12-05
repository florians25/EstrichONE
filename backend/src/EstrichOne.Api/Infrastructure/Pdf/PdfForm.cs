using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>
/// Bausteine im ERP-Formularstil für Steckbrief und Basisdaten: gerahmte Kästen mit hellgrauer Kopfzeile und fetter serifenloser
/// Überschrift, darin Bezeichnung (klein, serifenlos) und Wert (Schreibmaschinenschrift) im Raster. Kästen bleiben zusammen auf einer
/// Seite; zwei Kästen können nebeneinander stehen.
/// </summary>
public static class PdfForm
{
    private const double Border = 0.5;
    private const double Gap = 0.3;
    private static readonly Color FrameColor = Color.FromRgb(0x8A, 0x8F, 0x94);

    /// <summary>Angabe in einem Kasten. <see cref="Wide"/> nimmt die ganze Kastenbreite, <see cref="Heading"/> ist eine Zwischenzeile.</summary>
    public readonly record struct InfoItem(string Label, string? Value, bool Wide = false, bool Heading = false);

    /// <summary>Kasten: Überschrift, Angaben, Zahl der Spalten im Kasten und Anteil an der Breite (bei Kästen nebeneinander).</summary>
    public sealed record Box(string Title, IReadOnlyList<InfoItem> Items, int Columns = 2, double Share = 1);

    /// <summary>Tabelle in einem Kasten: Spaltenköpfe mit Anteil an der Breite, Zeilen; optional Angaben über der Tabelle.</summary>
    public sealed record TableBox(string Title, IReadOnlyList<(string Header, double Share)> Columns, IReadOnlyList<string?[]> Rows,
        IReadOnlyList<InfoItem>? Intro = null);

    /// <summary>Angaben mit Wert (Zwischenzeilen nur, wenn danach noch Angaben folgen).</summary>
    public static List<InfoItem> Filled(IEnumerable<InfoItem> items)
    {
        var list = items.Where(i => i.Heading || !string.IsNullOrWhiteSpace(i.Value)).ToList();
        return [.. list.Where((item, index) => !item.Heading || (index + 1 < list.Count && !list[index + 1].Heading))];
    }

    /// <summary>
    /// Steckbrief oben auf Seite 1: kräftiger Rahmen, links groß Aktennummer und Bauvorhaben, rechts der Status als Fläche mit Rahmen,
    /// darunter die Kernwerte in drei Spalten in größerer Schrift. Leere Angaben entfallen.
    /// </summary>
    public static void AddProfile(Section section, double width, string number, string title, string status, IEnumerable<InfoItem> items)
    {
        const int columns = 3;
        var list = Filled(items);
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = Unit.FromPoint(6);
        table.RightPadding = Unit.FromPoint(6);
        table.Rows.LeftIndent = Unit.FromPoint(0.01); // ohne Einzug ragt der Rahmen um den Zellenabstand nach links
        table.TopPadding = Unit.FromPoint(3);
        table.BottomPadding = Unit.FromPoint(3);
        for (var i = 0; i < columns; i++)
        {
            table.AddColumn(Unit.FromCentimeter(width / columns));
        }

        var head = table.AddRow();
        head.TopPadding = Unit.FromPoint(6);
        head.BottomPadding = Unit.FromPoint(6);
        head.Shading.Color = PdfReport.Shade;
        var left = head.Cells[0];
        left.MergeRight = columns - 2;
        Caption(left, "Aktennummer");
        var numberText = left.AddParagraph(number);
        numberText.Format.Font.Size = 18;
        numberText.Format.Font.Bold = true;
        numberText.Format.SpaceAfter = Unit.FromPoint(2);
        var titleText = left.AddParagraph(PdfReport.Breakable(title, (width / columns * (columns - 1)) - 0.5));
        titleText.Format.Font.Name = PdfReport.Font;
        titleText.Format.Font.Size = 13;
        titleText.Format.Font.Bold = true;
        titleText.Format.SpaceAfter = 0;
        var right = head.Cells[columns - 1];
        right.VerticalAlignment = VerticalAlignment.Center;
        Caption(right, "Status");
        var badge = right.AddParagraph(status);
        badge.Format.Font.Name = PdfReport.Font;
        badge.Format.Font.Size = 12;
        badge.Format.Font.Bold = true;
        badge.Format.Alignment = ParagraphAlignment.Center;
        badge.Format.Shading.Color = Colors.White;
        badge.Format.Borders.Width = 1.25;
        badge.Format.Borders.Color = PdfReport.Text;
        badge.Format.Borders.Distance = Unit.FromPoint(4);
        badge.Format.SpaceBefore = Unit.FromPoint(4);
        badge.Format.SpaceAfter = Unit.FromPoint(4);
        badge.Format.LeftIndent = Unit.FromPoint(4);
        badge.Format.RightIndent = Unit.FromPoint(4);

        Row? row = null;
        var column = 0;
        foreach (var item in list.Where(i => !i.Heading))
        {
            if (row is null || column >= columns || (item.Wide && column > 0))
            {
                row = table.AddRow();
                column = 0;
            }

            var cell = row.Cells[column];
            if (item.Wide)
            {
                cell.MergeRight = columns - 1;
                column = columns;
            }
            else
            {
                column++;
            }

            Caption(cell, item.Label);
            var value = Value(cell, item.Value!, 10.5, (item.Wide ? width : width / columns) - 0.4, bold: true);
            value.Format.Font.Name = PdfReport.Font;
        }

        // Kräftiger Rahmen außen, feine Linie unter dem Kopf.
        for (var r = 0; r < table.Rows.Count; r++)
        {
            for (var c = 0; c < columns; c++)
            {
                var borders = table.Rows[r].Cells[c].Borders;
                if (c == 0)
                {
                    borders.Left.Width = 1.25;
                    borders.Left.Color = PdfReport.Text;
                }

                if (c == columns - 1 || (table.Rows[r].Cells[c].MergeRight > 0 && c + table.Rows[r].Cells[c].MergeRight == columns - 1))
                {
                    borders.Right.Width = 1.25;
                    borders.Right.Color = PdfReport.Text;
                }

                if (r == 0)
                {
                    borders.Top.Width = 1.25;
                    borders.Top.Color = PdfReport.Text;
                    borders.Bottom.Width = Border;
                    borders.Bottom.Color = PdfReport.Text;
                }

                if (r == table.Rows.Count - 1)
                {
                    borders.Bottom.Width = 1.25;
                    borders.Bottom.Color = PdfReport.Text;
                }
            }
        }

        table.Rows[0].KeepWith = table.Rows.Count - 1;
        Space(section, 8);
    }

    /// <summary>Ein Kasten über die ganze Breite oder mehrere Kästen nebeneinander (je nach <see cref="Box.Share"/>). Leere Kästen entfallen.</summary>
    public static void AddBoxes(Section section, double width, params Box[] boxes)
    {
        var present = boxes.Select(b => b with { Items = Filled(b.Items) }).Where(b => b.Items.Any(i => !i.Heading)).ToList();
        if (present.Count == 0)
        {
            return;
        }

        if (present.Count == 1 && boxes.Length > 1)
        {
            // Steht nur noch ein Kasten, nimmt er die ganze Breite (zweispaltig).
            present = [present[0] with { Share = 1, Columns = Math.Max(2, present[0].Columns) }];
        }

        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = Unit.FromPoint(4);
        table.RightPadding = Unit.FromPoint(4);
        table.Rows.LeftIndent = Unit.FromPoint(0.01);
        table.TopPadding = Unit.FromPoint(2);
        table.BottomPadding = Unit.FromPoint(2);
        var shares = present.Sum(b => b.Share);
        var available = width - (Gap * (present.Count - 1));
        var starts = new List<int>();
        var widths = new List<double>();
        for (var b = 0; b < present.Count; b++)
        {
            if (b > 0)
            {
                table.AddColumn(Unit.FromCentimeter(Gap));
            }

            starts.Add(table.Columns.Count);
            var boxWidth = available * present[b].Share / shares;
            widths.Add(boxWidth);
            for (var c = 0; c < present[b].Columns; c++)
            {
                table.AddColumn(Unit.FromCentimeter(boxWidth / present[b].Columns));
            }
        }

        // Raster je Kasten: Zeilen mit (Spalte, Breite, Angabe).
        var grids = present.Select(b => Layout(b)).ToList();
        var rows = 1 + grids.Max(g => g.Count);
        for (var r = 0; r < rows; r++)
        {
            table.AddRow();
        }

        for (var b = 0; b < present.Count; b++)
        {
            var box = present[b];
            var first = starts[b];
            var last = first + box.Columns - 1;
            var head = table.Rows[0].Cells[first];
            head.MergeRight = box.Columns - 1;
            head.Shading.Color = PdfReport.Shade;
            var title = head.AddParagraph(box.Title);
            title.Format.Font.Name = PdfReport.Font;
            title.Format.Font.Size = 8.5;
            title.Format.Font.Bold = true;
            title.Format.SpaceAfter = 0;
            Frame(head, top: true, bottom: true, left: true, right: true);

            var grid = grids[b];
            for (var r = 0; r < rows - 1; r++)
            {
                var row = table.Rows[r + 1];
                if (r < grid.Count)
                {
                    foreach (var (column, span, item) in grid[r])
                    {
                        var cell = row.Cells[first + column];
                        cell.MergeRight = span - 1;
                        var cellWidth = widths[b] / box.Columns * span;
                        if (item.Heading)
                        {
                            var sub = cell.AddParagraph(item.Label);
                            sub.Format.Font.Name = PdfReport.Font;
                            sub.Format.Font.Size = 7.5;
                            sub.Format.Font.Bold = true;
                            sub.Format.Font.Italic = true;
                            sub.Format.SpaceAfter = 0;
                        }
                        else
                        {
                            Caption(cell, item.Label);
                            Value(cell, item.Value!, 9, cellWidth - 0.3);
                        }

                        Frame(cell, top: true, bottom: true, left: true, right: true);
                    }

                    continue;
                }

                // Kürzerer Kasten neben einem längeren: unten offen bis zur letzten Zeile, nur Außenrahmen.
                for (var c = first; c <= last; c++)
                {
                    Frame(row.Cells[c], top: false, bottom: r == rows - 2, left: c == first, right: c == last);
                }
            }
        }

        table.Rows[0].KeepWith = rows - 1;
        Space(section, 6);
    }

    /// <summary>Tabelle im Kasten (z. B. Beteiligte, Belege) mit Kopfzeile, Spaltenköpfen und Rasterlinien. Ohne Zeilen und Angaben entfällt sie.</summary>
    public static void AddTableBox(Section section, double width, TableBox box)
    {
        var intro = Filled(box.Intro ?? []);
        if (box.Rows.Count == 0 && intro.Count == 0)
        {
            return;
        }

        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = Unit.FromPoint(4);
        table.RightPadding = Unit.FromPoint(4);
        table.Rows.LeftIndent = Unit.FromPoint(0.01);
        table.TopPadding = Unit.FromPoint(2);
        table.BottomPadding = Unit.FromPoint(2);
        var shares = box.Columns.Sum(c => c.Share);
        var columnWidths = box.Columns.Select(c => width * c.Share / shares).ToList();
        foreach (var w in columnWidths)
        {
            table.AddColumn(Unit.FromCentimeter(w));
        }

        var count = box.Columns.Count;
        var head = table.AddRow().Cells[0];
        head.MergeRight = count - 1;
        head.Shading.Color = PdfReport.Shade;
        var title = head.AddParagraph(box.Title);
        title.Format.Font.Name = PdfReport.Font;
        title.Format.Font.Size = 8.5;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = 0;
        Frame(head, true, true, true, true);
        foreach (var item in intro.Where(i => !i.Heading))
        {
            var cell = table.AddRow().Cells[0];
            cell.MergeRight = count - 1;
            Caption(cell, item.Label);
            Value(cell, item.Value!, 9, width - 0.3);
            Frame(cell, true, true, true, true);
        }

        if (box.Rows.Count > 0)
        {
            var captions = table.AddRow();
            for (var c = 0; c < count; c++)
            {
                Caption(captions.Cells[c], box.Columns[c].Header);
                Frame(captions.Cells[c], true, true, true, true);
            }

            foreach (var values in box.Rows)
            {
                var row = table.AddRow();
                for (var c = 0; c < count; c++)
                {
                    Value(row.Cells[c], c < values.Length ? values[c] ?? string.Empty : string.Empty, 8.5, columnWidths[c] - 0.3);
                    Frame(row.Cells[c], true, true, true, true);
                }
            }
        }

        table.Rows[0].KeepWith = Math.Min(table.Rows.Count - 1, 12);
        Space(section, 6);
    }

    /// <summary>Abschnittskopf im selben Stil: hellgraue Fläche mit Rahmen und fetter serifenloser Überschrift (bleibt im Inhaltsverzeichnis).</summary>
    public static Paragraph SectionHead(Section section, string title, bool major = false)
    {
        var paragraph = section.AddParagraph(title, major ? StyleNames.Heading1 : StyleNames.Heading2);
        paragraph.Format.Font.Size = major ? 12 : 10;
        paragraph.Format.Shading.Color = PdfReport.Shade;
        paragraph.Format.Borders.Width = Border;
        paragraph.Format.Borders.Color = PdfReport.Text;
        paragraph.Format.Borders.Distance = Unit.FromPoint(3);
        paragraph.Format.LeftIndent = Unit.FromPoint(3);
        paragraph.Format.RightIndent = Unit.FromPoint(3);
        paragraph.Format.SpaceBefore = Unit.FromPoint(major ? 4 : 12);
        paragraph.Format.SpaceAfter = Unit.FromPoint(8);
        paragraph.Format.KeepWithNext = true;
        return paragraph;
    }

    /// <summary>Angaben eines Kastens im Raster verteilen: normale Angaben nebeneinander, breite Angaben und Zwischenzeilen über die ganze Breite.</summary>
    private static List<List<(int Column, int Span, InfoItem Item)>> Layout(Box box)
    {
        var rows = new List<List<(int, int, InfoItem)>>();
        List<(int, int, InfoItem)>? open = null;
        var column = 0;
        foreach (var item in box.Items)
        {
            if (item.Wide || item.Heading)
            {
                Close();
                rows.Add([(0, box.Columns, item)]);
                continue;
            }

            if (open is null)
            {
                open = [];
                rows.Add(open);
                column = 0;
            }

            open.Add((column, 1, item));
            column++;
            if (column == box.Columns)
            {
                open = null;
            }
        }

        Close();
        return rows;

        void Close()
        {
            // Angefangene Zeile: die letzte Angabe nimmt den Rest der Zeile, damit das Raster geschlossen bleibt.
            if (open is { Count: > 0 } && column < box.Columns)
            {
                var (c, _, i) = open[^1];
                open[^1] = (c, box.Columns - c, i);
            }

            open = null;
        }
    }

    private static void Caption(Cell cell, string text)
    {
        var caption = cell.AddParagraph(text);
        caption.Style = "Label";
        caption.Format.Font.Color = PdfReport.Muted;
        caption.Format.SpaceAfter = Unit.FromPoint(1);
        caption.Format.KeepWithNext = true;
    }

    private static Paragraph Value(Cell cell, string value, double size, double widthCm, bool bold = false)
    {
        var text = cell.AddParagraph();
        text.Format.Font.Size = size;
        text.Format.Font.Bold = bold;
        text.Format.SpaceAfter = 0;
        var lines = value.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                text.AddLineBreak();
            }

            text.AddText(PdfReport.Breakable(lines[i], widthCm));
        }

        return text;
    }

    private static void Frame(Cell cell, bool top, bool bottom, bool left, bool right)
    {
        static void Set(Border border, bool on)
        {
            if (on)
            {
                border.Width = Border;
                border.Color = FrameColor;
            }
            else
            {
                border.Visible = false;
            }
        }

        Set(cell.Borders.Top, top);
        Set(cell.Borders.Bottom, bottom);
        Set(cell.Borders.Left, left);
        Set(cell.Borders.Right, right);
    }

    private static void Space(Section section, double points)
    {
        var space = section.AddParagraph();
        space.Format.SpaceAfter = 0;
        space.Format.LineSpacingRule = LineSpacingRule.Exactly;
        space.Format.LineSpacing = Unit.FromPoint(points);
    }
}

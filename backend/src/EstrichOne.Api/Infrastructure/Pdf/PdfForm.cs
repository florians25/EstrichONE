using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>
/// Bausteine im Stil eines ERP-Lieferscheins für Berichte wie die Bauakte: Abschnittskopf mit Linie, Feldraster mit fester
/// Bezeichnungsbreite, Positionstabellen mit Kopf (wiederholt auf jeder Folgeseite) und Summenzeile. Keine Kästen und keine Farbflächen.
/// Drei Schriftgrößen: <see cref="Large"/> (Titel), <see cref="Body"/> (Werte, Text, Abschnittsköpfe), <see cref="Small"/> (Bezeichnungen,
/// Tabellenköpfe).
/// </summary>
public static class PdfForm
{
    public const double Large = 13;
    public const double Body = 8.5;
    public const double Small = 7.5;

    /// <summary>Breite der Bezeichnungsspalte im Feldraster in cm (für alle Abschnitte gleich, damit die Werte untereinander stehen).</summary>
    public const double LabelWidth = 3.0;

    /// <summary>Angabe im Feldraster. Leere Werte entfallen.</summary>
    public readonly record struct Field(string Label, string? Value);

    /// <summary>Spalte einer Positionstabelle: Überschrift, Breite in cm, rechtsbündig für Zahlen mit Einheit.</summary>
    public readonly record struct Column(string Title, double Width, bool Right = false);

    /// <summary>Angaben mit Wert.</summary>
    public static List<Field> Filled(IEnumerable<Field> fields) => [.. fields.Where(f => !string.IsNullOrWhiteSpace(f.Value))];

    /// <summary>Titelzeile unter dem Kopf: links groß das Bauvorhaben, rechts optional ein Zusatz (z. B. Status).</summary>
    public static void Title(Section section, double width, string title, string? right = null)
    {
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        var rightWidth = right is null ? 0.01 : 5.0;
        table.AddColumn(Unit.FromCentimeter(width - rightWidth));
        table.AddColumn(Unit.FromCentimeter(rightWidth));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Bottom;
        var text = row.Cells[0].AddParagraph(PdfReport.Breakable(title, width - rightWidth));
        text.Format.Font.Name = PdfReport.Font;
        text.Format.Font.Size = Large;
        text.Format.Font.Bold = true;
        text.Format.SpaceAfter = 0;
        text.Format.LineSpacingRule = LineSpacingRule.Single;
        if (right is not null)
        {
            var status = row.Cells[1].AddParagraph(right);
            status.Format.Alignment = ParagraphAlignment.Right;
            status.Format.Font.Name = PdfReport.Font;
            status.Format.Font.Size = Body;
            status.Format.Font.Bold = true;
            status.Format.SpaceAfter = 0;
        }

        row.KeepWith = 0;
        Space(section, 4);
    }

    /// <summary>Abschnittskopf: fette serifenlose Überschrift mit durchgehender Linie darunter; bleibt mit dem Inhalt danach zusammen.</summary>
    public static Paragraph SectionHead(Section section, string title)
    {
        var paragraph = section.AddParagraph(title, StyleNames.Heading2);
        paragraph.Format.Font.Name = PdfReport.Font;
        paragraph.Format.Font.Size = Body;
        paragraph.Format.Font.Bold = true;
        paragraph.Format.Font.Color = PdfReport.Text;
        paragraph.Format.SpaceBefore = Unit.FromPoint(12);
        paragraph.Format.SpaceAfter = Unit.FromPoint(4);
        paragraph.Format.Borders.Bottom.Visible = true;
        paragraph.Format.Borders.Bottom.Width = 0.75;
        paragraph.Format.Borders.Bottom.Color = PdfReport.Text;
        paragraph.Format.Borders.DistanceFromBottom = Unit.FromPoint(2);
        paragraph.Format.KeepWithNext = true;
        return paragraph;
    }

    /// <summary>Zwischenüberschrift innerhalb eines Abschnitts (fett, ohne Linie), z. B. Gruppe der Kennwerte.</summary>
    public static Paragraph SubHead(Section section, string title)
    {
        var paragraph = section.AddParagraph(title);
        paragraph.Format.Font.Name = PdfReport.Font;
        paragraph.Format.Font.Size = Small;
        paragraph.Format.Font.Bold = true;
        paragraph.Format.Font.Color = PdfReport.Muted;
        paragraph.Format.SpaceBefore = Unit.FromPoint(6);
        paragraph.Format.SpaceAfter = Unit.FromPoint(2);
        paragraph.Format.KeepWithNext = true;
        return paragraph;
    }

    /// <summary>Kurzer Hinweis statt Inhalt (z. B. „Keine Bemerkungen“).</summary>
    public static Paragraph Note(Section section, string text)
    {
        var paragraph = section.AddParagraph(text);
        paragraph.Format.Font.Size = Body;
        paragraph.Format.Font.Color = PdfReport.Muted;
        paragraph.Format.SpaceAfter = 0;
        return paragraph;
    }

    /// <summary>
    /// Feldraster: Bezeichnung (klein, fett, serifenlos) mit fester Breite links neben dem Wert (Schreibmaschinenschrift), ein- oder
    /// zweispaltig. Zweispaltig wird erst die linke, dann die rechte Spalte gefüllt. Mehrzeilige Werte („\n“) bleiben mehrzeilig.
    /// </summary>
    public static void AddFields(Section section, double width, IEnumerable<Field> fields, int columns = 2)
    {
        var list = Filled(fields);
        if (list.Count == 0)
        {
            return;
        }

        const double gap = 0.3;
        var pairWidth = (width - (gap * (columns - 1))) / columns;
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = Unit.FromPoint(4);
        table.TopPadding = Unit.FromPoint(1.2);
        table.BottomPadding = Unit.FromPoint(1.2);
        for (var c = 0; c < columns; c++)
        {
            if (c > 0)
            {
                table.AddColumn(Unit.FromCentimeter(gap));
            }

            table.AddColumn(Unit.FromCentimeter(LabelWidth));
            table.AddColumn(Unit.FromCentimeter(pairWidth - LabelWidth));
        }

        var rows = (list.Count + columns - 1) / columns;
        for (var r = 0; r < rows; r++)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Top;
            for (var c = 0; c < columns; c++)
            {
                var index = (c * rows) + r;
                if (index >= list.Count)
                {
                    continue;
                }

                var first = c * 3;
                Label(row.Cells[first], list[index].Label);
                Value(row.Cells[first + 1], list[index].Value!, pairWidth - LabelWidth);
            }
        }

        // Kurze Raster bleiben zusammen, lange dürfen umbrechen.
        if (rows <= 8)
        {
            table.Rows[0].KeepWith = rows - 1;
        }

        Space(section, 2);
    }

    /// <summary>Positionstabelle: Kopf mit Linie darüber und darunter (auf Folgeseiten wiederholt), Zeilen mit feiner Linie.</summary>
    public static Table AddPositions(Section section, params Column[] columns)
    {
        // Direkt unter einem Abschnittskopf trägt dessen Linie die Tabelle, keine zweite Linie darüber.
        var underHead = section.Elements.Count > 0 && section.Elements[section.Elements.Count - 1] is Paragraph { Format.Borders.Bottom.Width.Point: > 0 };
        var table = section.AddTable();
        table.Tag = "eo-sheet";
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.TopPadding = Unit.FromPoint(1.8);
        table.BottomPadding = Unit.FromPoint(1.8);
        table.LeftPadding = 0;
        table.RightPadding = Unit.FromPoint(5);
        table.Format.Font.Size = Body;
        table.Format.SpaceAfter = 0;
        table.Format.LineSpacingRule = LineSpacingRule.Single;
        for (var i = 0; i < columns.Length; i++)
        {
            var added = table.AddColumn(Unit.FromCentimeter(columns[i].Width));
            added.Format.Alignment = columns[i].Right ? ParagraphAlignment.Right : ParagraphAlignment.Left;
            // Linksbündige Spalte nach einer rechtsbündigen Zahl: etwas Abstand, damit Zahl und Text nicht aneinanderstoßen.
            if (i > 0 && columns[i - 1].Right && !columns[i].Right)
            {
                added.LeftPadding = Unit.FromCentimeter(0.3);
            }
        }

        var head = table.AddRow();
        head.HeadingFormat = true;
        head.Format.Font.Name = PdfReport.Font;
        head.Format.Font.Size = Small;
        head.Format.Font.Bold = true;
        head.VerticalAlignment = VerticalAlignment.Bottom;
        head.TopPadding = Unit.FromPoint(3);
        head.BottomPadding = Unit.FromPoint(3);
        if (underHead)
        {
            head.TopPadding = Unit.FromPoint(1);
        }
        else
        {
            head.Borders.Top.Width = 0.75;
            head.Borders.Top.Color = PdfReport.Text;
        }

        head.Borders.Bottom.Width = 0.75;
        head.Borders.Bottom.Color = PdfReport.Text;
        for (var i = 0; i < columns.Length; i++)
        {
            head.Cells[i].AddParagraph(columns[i].Title);
        }

        // Kein KeepWith am Kopf: MigraDoc wiederholt sonst die damit verbundene erste Zeile auf jeder Folgeseite. Einen Kopf ohne Zeile setzt
        // MigraDoc ohnehin nicht allein ans Seitenende.
        return table;
    }

    /// <summary>Tabellenzeile; leere Werte bleiben leer. Mehrzeilige Werte („\n“) stehen untereinander in der Zelle.</summary>
    public static Row AddPosition(Table table, params string?[] values)
    {
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        row.Borders.Bottom.Width = 0.25;
        row.Borders.Bottom.Color = PdfReport.Line;
        for (var i = 0; i < values.Length && i < table.Columns.Count; i++)
        {
            if (!string.IsNullOrEmpty(values[i]))
            {
                var paragraph = row.Cells[i].AddParagraph();
                AddLines(paragraph, values[i]!, table.Columns[i].Width.Centimeter - 0.2);
            }
        }

        return row;
    }

    /// <summary>Summenzeile: fett mit kräftiger Linie darüber und darunter.</summary>
    public static Row AddSum(Table table, params string?[] values)
    {
        var row = AddPosition(table, values);
        row.Format.Font.Bold = true;
        row.Borders.Top.Width = 0.75;
        row.Borders.Top.Color = PdfReport.Text;
        row.Borders.Bottom.Width = 0.75;
        row.Borders.Bottom.Color = PdfReport.Text;
        table.Rows[table.Rows.Count - 2].Borders.Bottom.Width = 0.75;
        table.Rows[table.Rows.Count - 2].Borders.Bottom.Color = PdfReport.Text;
        return row;
    }

    /// <summary>Abschluss einer Tabelle ohne Summenzeile: kräftige Linie unter der letzten Zeile, danach etwas Abstand.</summary>
    public static void Close(Section section, Table table)
    {
        if (table.Rows.Count > 1)
        {
            var last = table.Rows[table.Rows.Count - 1];
            last.Borders.Bottom.Width = 0.75;
            last.Borders.Bottom.Color = PdfReport.Text;
            // Die letzten beiden Zeilen zusammen, damit keine Zeile allein auf der Folgeseite steht.
            if (table.Rows.Count > 3)
            {
                table.Rows[table.Rows.Count - 2].KeepWith = 1;
            }
        }

        Space(section, 2);
    }

    private static void Label(Cell cell, string text)
    {
        var caption = cell.AddParagraph(text);
        caption.Format.Font.Name = PdfReport.Font;
        caption.Format.Font.Size = Small;
        caption.Format.Font.Bold = true;
        caption.Format.Font.Color = PdfReport.Muted;
        caption.Format.SpaceBefore = 0;
        caption.Format.SpaceAfter = 0;
        caption.Format.LineSpacingRule = LineSpacingRule.Single;
    }

    private static void Value(Cell cell, string value, double widthCm)
    {
        var text = cell.AddParagraph();
        text.Format.Font.Size = Body;
        text.Format.SpaceAfter = 0;
        text.Format.LineSpacingRule = LineSpacingRule.Single;
        AddLines(text, value, widthCm - 0.2);
    }

    private static void AddLines(Paragraph paragraph, string value, double widthCm)
    {
        var lines = value.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                paragraph.AddLineBreak();
            }

            paragraph.AddText(PdfReport.Breakable(lines[i], widthCm));
        }
    }

    /// <summary>Fester Abstand in Punkt.</summary>
    public static void Space(Section section, double points)
    {
        var space = section.AddParagraph();
        space.Format.SpaceAfter = 0;
        space.Format.SpaceBefore = 0;
        space.Format.LineSpacingRule = LineSpacingRule.Exactly;
        space.Format.LineSpacing = Unit.FromPoint(points);
    }
}

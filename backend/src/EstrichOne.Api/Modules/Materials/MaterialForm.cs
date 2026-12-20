using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>Spalte einer Formulartabelle: Überschrift, Breite in cm, Ausrichtung.</summary>
internal readonly record struct FormColumn(string Title, double Width, ParagraphAlignment Align = ParagraphAlignment.Left);

/// <summary>
/// Bausteine der Materialformulare (Materialliste, Kommissionierliste) im ERP-Formularstil (<see cref="PdfErp"/>): A4 hoch, Ränder 12 mm, durchgehend die Formularschrift Liberation Sans, Bezeichnungen fett in Großbuchstaben,
/// alle Rahmen geschlossen in einheitlich 0,5 pt, Titel links mit Firmenlogo rechts (nur Seite 1), Fußzeile im Briefbogenstil mit „Blatt x von y“.
/// </summary>
internal static class MaterialForm
{
    /// <summary>Zeichen für angekreuzte Spalten (angekreuzt wie auf Papier).</summary>
    public const string Mark = "X";

    public const string Font = PdfErp.Font;
    public const double Left = PdfErp.Margin;
    public const double Right = PdfErp.Margin;
    public const double Width = 21.0 - Left - Right;
    public const double RowHeight = 0.6;
    public const double FieldWidth = Width / 3;

    /// <summary>Einheitliche Linienstärke aller Rahmen und Tabellenlinien in Punkt.</summary>
    public const double Stroke = PdfErp.Frame;

    public static readonly Color Ink = PdfReport.Text;
    public static readonly Color Rule = Color.FromRgb(0x80, 0x80, 0x80);

    /// <summary>Neues Dokument: Seite A4 hoch, Folgeseiten mit schmaler Kopfzeile (Titel links, Zusatz rechts), Fußlinie mit Firmenzeile und Blattzahl.</summary>
    public static (Document Document, Section Section) Create(string title, string subject, PdfCompany company, string? followRight)
    {
        PdfReport.EnsureFonts();
        var document = new Document();
        document.Info.Title = title;
        document.Info.Subject = subject;
        document.Info.Author = company.Name;
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = Font;
        normal.Font.Size = 9;
        normal.Font.Color = Ink;
        normal.ParagraphFormat.SpaceAfter = 0;
        normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Single;

        var section = document.AddSection();
        var setup = section.PageSetup;
        setup.PageFormat = PageFormat.A4;
        setup.Orientation = Orientation.Portrait;
        setup.LeftMargin = Unit.FromCentimeter(Left);
        setup.RightMargin = Unit.FromCentimeter(Right);
        setup.TopMargin = Unit.FromCentimeter(PdfErp.Margin + 0.35);
        setup.HeaderDistance = Unit.FromCentimeter(0.6);
        // Platz für die Fußzeile im Briefbogenstil (Linie, Überschriften, bis zu vier Zeilen).
        setup.BottomMargin = Unit.FromCentimeter(2.2);
        setup.FooterDistance = Unit.FromCentimeter(0.6);
        setup.DifferentFirstPageHeaderFooter = true;
        FollowHeader(section.Headers.Primary, title.ToUpperInvariant(), followRight);
        PdfErp.Footer(section, company, Width, "Blatt");
        return (document, section);
    }

    /// <summary>Seitenzahl nach dem Umbruch (für das Auffüllen mit leeren Zeilen).</summary>
    public static int Pages(Document document)
    {
        lock (PdfReport.MeasureLock)
        {
            var renderer = new DocumentRenderer(document);
            renderer.PrepareDocument();
            return renderer.FormattedDocument!.PageCount;
        }
    }

    /// <summary>
    /// Belegkopf im ERP-Formularstil (<see cref="PdfErp.Head"/>): links der Firmenname fett mit Anschrift, Mitte der Zweck des
    /// Formulars, rechts der Titel groß und kräftig mit „Blatt x von y“, darunter optional der Strichcode (<paramref name="barcode"/>, z. B. die
    /// Bauvorhaben-Nr.).
    /// </summary>
    public static void Head(Section section, PdfCompany company, string title, string subtitle, IReadOnlyList<PdfErp.Meta>? right = null,
        string? barcode = null) =>
        PdfErp.Head(section, company, title, [new(string.Empty, subtitle)], right ?? [], pageWord: "Blatt", barcode: barcode);

    /// <summary>Graue Titelleiste über der Tabelle (Großbuchstaben, auf Folgeseiten wiederholt).</summary>
    public static Row TitleBar(Table table, string title)
    {
        var bar = PdfErp.TitleBar(table, title);
        bar.Format.Font.Size = 8;
        foreach (var border in new[] { bar.Borders.Top, bar.Cells[0].Borders.Left, bar.Cells[table.Columns.Count - 1].Borders.Right })
        {
            border.Width = Stroke;
            border.Color = Ink;
        }

        return bar;
    }

    /// <summary>Kopffelder: drei Spalten, je Feld kleine fette Bezeichnung über dem Wert, jede Zelle rundum gerahmt; das Bauvorhaben groß und fett.</summary>
    public static void Fields(Section section, IReadOnlyList<(string Label, string? Value)> fields)
    {
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromPoint(4);
        table.RightPadding = Unit.FromPoint(4);
        for (var i = 0; i < 3; i++)
        {
            table.AddColumn(Unit.FromCentimeter(FieldWidth));
        }

        for (var start = 0; start < fields.Count; start += 3)
        {
            var row = FieldRow(table);
            for (var i = 0; i < 3 && start + i < fields.Count; i++)
            {
                var (label, value) = fields[start + i];
                Field(row.Cells[i], label, value, FieldWidth - 0.3, prominent: label == ProjectLabel);
            }
        }
    }

    /// <summary>Ein Feld über die volle Breite unter den Kopffeldern (z. B. Anlieferung und Baustelle); ohne Wert entfällt es.</summary>
    public static void WideField(Section section, string label, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromPoint(4);
        table.RightPadding = Unit.FromPoint(4);
        table.AddColumn(Unit.FromCentimeter(Width));
        Field(FieldRow(table).Cells[0], label, value, Width - 0.3);
    }

    /// <summary>Zeile mit Feldern: jede Zelle rundum gerahmt, damit der Block links und rechts geschlossen ist.</summary>
    public static Row FieldRow(Table table)
    {
        var row = table.AddRow();
        row.Height = Unit.FromCentimeter(1.15);
        row.HeightRule = RowHeightRule.AtLeast;
        row.TopPadding = Unit.FromPoint(4);
        row.BottomPadding = Unit.FromPoint(3);
        row.VerticalAlignment = VerticalAlignment.Top;
        Frame(row.Borders);
        return row;
    }

    /// <summary>Rahmen rundum in einheitlicher Stärke.</summary>
    public static void Frame(Borders borders)
    {
        foreach (var border in new[] { borders.Top, borders.Bottom, borders.Left, borders.Right })
        {
            border.Width = Stroke;
            border.Color = Ink;
        }
    }

    /// <summary>
    /// Feld: Bezeichnung klein und fett, darunter der Wert (mehrzeilig mit „\n“); ohne Wert bleibt das Feld zum Ausfüllen frei. Mit
    /// <paramref name="prominent"/> (Bauvorhaben) steht die erste Zeile groß und fett (<see cref="ProminentSize"/>), weitere Zeilen (Anschrift) normal.
    /// </summary>
    public static void Field(Cell cell, string label, string? value, double width, bool prominent = false)
    {
        Heading(cell.AddParagraph(label), 7);
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var text = cell.AddParagraph();
        text.Format.SpaceBefore = Unit.FromPoint(3);
        text.Format.Font.Size = 9;
        if (!prominent)
        {
            Lines(text, value, width);
            return;
        }

        var lines = value.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', 2);
        // Die Trennhilfe misst mit 9,5 pt: Breite auf die größere Schrift umrechnen.
        var head = text.AddFormattedText(PdfReport.Breakable(lines[0], width * 9.5 / ProminentSize), TextFormat.Bold);
        head.Font.Size = ProminentSize;
        if (lines.Length > 1 && !string.IsNullOrWhiteSpace(lines[1]))
        {
            var rest = cell.AddParagraph();
            rest.Format.SpaceBefore = Unit.FromPoint(1.5);
            rest.Format.Font.Size = 9;
            Lines(rest, lines[1], width);
        }
    }

    /// <summary>Bezeichnung des Kopffelds mit dem Bauvorhaben (wird groß und fett gesetzt).</summary>
    public const string ProjectLabel = "BAUVORHABEN";

    /// <summary>Schriftgröße des Bauvorhabens in den Kopffeldern (Punkt).</summary>
    public const double ProminentSize = 12;

    /// <summary>Formulartabelle: Spalten anlegen und den Tabellenkopf (fett, gerahmt, auf Folgeseiten wiederholt) setzen.</summary>
    public static Table Table(Section section, IReadOnlyList<FormColumn> columns)
    {
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromPoint(2.5);
        table.RightPadding = Unit.FromPoint(2.5);
        table.TopPadding = Unit.FromPoint(1.5);
        table.BottomPadding = Unit.FromPoint(1.5);
        table.Format.Font.Size = 9;
        // Spalten auf die Satzbreite (Ränder 12 mm) verteilt.
        var scale = Width / columns.Sum(c => c.Width);
        foreach (var column in columns)
        {
            table.AddColumn(Unit.FromCentimeter(column.Width * scale)).Format.Alignment = column.Align;
        }

        return table;
    }

    /// <summary>Zeile mit den Spaltenüberschriften (fett, Linie oben und unten schwarz), als Kopf auf Folgeseiten wiederholt.</summary>
    public static Row ColumnHead(Table table, IReadOnlyList<FormColumn> columns)
    {
        var head = table.AddRow();
        head.HeadingFormat = true;
        head.VerticalAlignment = VerticalAlignment.Bottom;
        head.Format.Font.Size = 8;
        head.Format.Font.Bold = true;
        head.TopPadding = Unit.FromPoint(4);
        head.BottomPadding = Unit.FromPoint(3);
        Grid(head, columns.Count);
        head.Borders.Top.Width = Stroke;
        head.Borders.Top.Color = Ink;
        head.Borders.Bottom.Color = Ink;
        head.Borders.Bottom.Width = 0.6;
        for (var i = 0; i < columns.Count; i++)
        {
            head.Cells[i].AddParagraph(columns[i].Title);
        }

        return head;
    }

    /// <summary>Datenzeile im Raster (mindestens bzw. genau eine Schreibzeile hoch).</summary>
    public static Row Row(Table table, int columns, RowHeightRule rule)
    {
        var row = table.AddRow();
        row.Height = Unit.FromCentimeter(RowHeight);
        row.HeightRule = rule;
        row.VerticalAlignment = VerticalAlignment.Center;
        Grid(row, columns);
        // Zeilen im Wechsel hellgrau (auch die leeren Schreibzeilen).
        if (table.Rows.Cast<Row>().Count(r => !r.HeadingFormat) % 2 == 0)
        {
            row.Shading.Color = PdfErp.Zebra;
        }

        return row;
    }

    /// <summary>Tabellenzeile im Raster: feine graue Linien zwischen den Spalten und unten, außen links und rechts schwarz (geschlossener Rahmen).</summary>
    public static void Grid(Row row, int columns)
    {
        row.Borders.Bottom.Width = Stroke;
        row.Borders.Bottom.Color = Rule;
        for (var i = 0; i < columns; i++)
        {
            var left = row.Cells[i].Borders.Left;
            left.Width = Stroke;
            left.Color = i == 0 ? Ink : Rule;
        }

        row.Cells[columns - 1].Borders.Right.Width = Stroke;
        row.Cells[columns - 1].Borders.Right.Color = Ink;
    }

    /// <summary>Bezeichnung fett, darunter klein und grau eine zweite Zeile (Bemerkung, Stand, Termin).</summary>
    public static void Description(Cell cell, string text, string? detail, double width)
    {
        cell.AddParagraph(PdfReport.Breakable(text, width)).Format.Font.Bold = true;
        if (!string.IsNullOrWhiteSpace(detail))
        {
            var second = cell.AddParagraph(PdfReport.Breakable(detail, width));
            second.Format.Font.Size = 7;
            second.Format.Font.Color = PdfReport.Muted;
        }
    }

    /// <summary>
    /// Text mit Wortumbruch (Art.-Nr., Lieferant): Die Schrift wird so weit verkleinert (bis 6,5 pt), dass das längste Wort in die Spalte passt;
    /// umbrochen wird nur an Wortgrenzen. Erst wenn ein Wort auch bei 6,5 pt zu breit ist, wird es getrennt.
    /// </summary>
    public static void Words(Cell cell, string? value, double width)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var available = Unit.FromCentimeter(width).Point - 5.5;
        var longest = value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Max(w => w.Length);
        var size = Math.Floor(Math.Min(9, available / (longest * 0.6)) * 10) / 10;
        var paragraph = cell.AddParagraph(size < 6.5 ? PdfReport.Breakable(value, width) : value);
        paragraph.Format.Font.Size = Math.Max(6.5, size);
    }

    /// <summary>Wert einzeilig in die Spalte setzen; ist er bei 9 pt zu breit, wird die Schrift passend verkleinert (geschätzt mit 0,55 em je Zeichen, Ziffern der Formularschrift).</summary>
    public static void Fit(Cell cell, string? value, double width)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var available = Unit.FromCentimeter(width).Point - 5.5;
        var size = Math.Min(9, available / (value.Length * 0.55));
        var paragraph = cell.AddParagraph(value.Replace(' ', ' '));
        paragraph.Format.Font.Size = Math.Max(4, Math.Floor(size * 10) / 10);
    }

    public static void Check(Cell cell, bool marked)
    {
        if (marked)
        {
            var mark = cell.AddParagraph(Mark);
            mark.Format.Font.Bold = true;
            mark.Format.Font.Size = 10;
        }
    }

    /// <summary>
    /// Abschluss auf der letzten Seite, immer zusammen: optional drei Felder (z. B. Liefertermin, Lieferadresse, Ansprechpartner), das gerahmte
    /// Hinweisfeld (Bezeichnung im Rahmen wie bei den Kopffeldern) und zwei Unterschriftslinien mit „Ort, Datum, Unterschrift“.
    /// </summary>
    public static void Closing(Section section, IReadOnlyList<(string Label, string? Value)>? fields, string notesLabel, string? notes,
        string leftSignature, string rightSignature)
    {
        // Raster aus den Kanten der drei Felder (je ein Drittel) und der zwei Unterschriften (je halbe Breite mit Abstand in der Mitte).
        const double signatureGap = 1.2;
        var signature = (Width - signatureGap) / 2;
        double[] widths = [FieldWidth, signature - FieldWidth, signatureGap, signature - FieldWidth, FieldWidth];
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromPoint(4);
        table.RightPadding = Unit.FromPoint(4);
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        if (fields is { Count: 3 })
        {
            var row = FieldRow(table);
            Field(row.Cells[0], fields[0].Label, fields[0].Value, FieldWidth - 0.3);
            row.Cells[1].MergeRight = 2;
            Field(row.Cells[1], fields[1].Label, fields[1].Value, FieldWidth - 0.3);
            Field(row.Cells[4], fields[2].Label, fields[2].Value, FieldWidth - 0.3);
        }

        if (fields is not null)
        {
            var gap = table.AddRow();
            gap.Height = Unit.FromPoint(12);
            gap.HeightRule = RowHeightRule.Exactly;
        }

        // Hinweisfeld: Rahmen an der Zeile, damit auch die rechte Kante der verbundenen Zelle gezeichnet wird.
        var box = table.AddRow();
        box.Height = Unit.FromCentimeter(fields is null ? 3.5 : 5.0);
        box.HeightRule = RowHeightRule.AtLeast;
        box.TopPadding = Unit.FromPoint(4);
        box.BottomPadding = Unit.FromPoint(5);
        Frame(box.Borders);
        var cell = box.Cells[0];
        cell.MergeRight = widths.Length - 1;
        cell.VerticalAlignment = VerticalAlignment.Top;
        Frame(cell.Borders);
        Frame(box.Cells[widths.Length - 1].Borders);
        Field(cell, notesLabel, notes, Width - 0.5);

        var space = table.AddRow();
        space.Height = Unit.FromCentimeter(1.5);
        space.HeightRule = RowHeightRule.Exactly;
        var lines = table.AddRow();
        lines.TopPadding = Unit.FromPoint(3);
        Signature(lines.Cells[0], leftSignature);
        lines.Cells[0].MergeRight = 1;
        Signature(lines.Cells[3], rightSignature);
        lines.Cells[3].MergeRight = 1;
        for (var i = 0; i < table.Rows.Count - 1; i++)
        {
            table.Rows[i].KeepWith = table.Rows.Count - 1 - i;
        }
    }

    private static void Signature(Cell cell, string title)
    {
        cell.Borders.Top.Width = Stroke;
        cell.Borders.Top.Color = Ink;
        var paragraph = cell.AddParagraph();
        paragraph.AddFormattedText(title, new Font { Size = 8, Bold = true });
        paragraph.AddFormattedText("  Ort, Datum, Unterschrift", new Font { Size = 6.5, Color = PdfReport.Muted });
    }

    private static void FollowHeader(HeaderFooter header, string title, string? right)
    {
        var table = header.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        table.AddColumn(Unit.FromCentimeter(6.0));
        table.AddColumn(Unit.FromCentimeter(Width - 6.0));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Bottom;
        row.BottomPadding = Unit.FromPoint(3);
        row.Borders.Bottom.Width = 0.75;
        row.Borders.Bottom.Color = Ink;
        Heading(row.Cells[0].AddParagraph(title), 9);
        var text = row.Cells[1].AddParagraph(FirstLine(right));
        text.Format.Alignment = ParagraphAlignment.Right;
        text.Format.Font.Size = 8;
    }

    public static void Heading(Paragraph paragraph, double size)
    {
        paragraph.Format.Font.Name = Font;
        paragraph.Format.Font.Bold = true;
        paragraph.Format.Font.Size = size;
        paragraph.Format.KeepWithNext = true;
    }

    public static void Space(Section section, double points)
    {
        var space = section.AddParagraph();
        space.Format.LineSpacingRule = LineSpacingRule.Exactly;
        space.Format.LineSpacing = Unit.FromPoint(points);
        space.Format.KeepWithNext = true;
    }

    private static string FirstLine(string? value) => (value ?? string.Empty).Split('\n')[0].Trim();

    public static void Lines(Paragraph paragraph, string value, double widthCm)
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
}

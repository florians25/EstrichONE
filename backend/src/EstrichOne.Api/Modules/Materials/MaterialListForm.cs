using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>Position der Materialliste. Leere Angaben bleiben zum Ausfüllen frei.</summary>
/// <param name="Description">Bezeichnung des Materials.</param>
/// <param name="Detail">Zweite, kleinere Zeile unter der Bezeichnung (Bemerkung, Termin, Stand).</param>
/// <param name="Ordered">Kreuz in der Spalte „Bestellt“.</param>
/// <param name="Delivered">Kreuz in der Spalte „Geliefert“.</param>
internal sealed record MaterialListItem(string Description, string? Detail, string? ArticleNumber, string? Quantity, string? Unit, string? Supplier,
    bool Ordered, bool Delivered);

/// <summary>Inhalt der Materialliste. Felder ohne Wert bleiben leer zum handschriftlichen Ausfüllen.</summary>
/// <param name="Company">Firmendaten (Logo oben rechts, sonst der Firmenname; Betrieb).</param>
/// <param name="Project">Bauvorhaben (Nummer und Bezeichnung, Anschrift in der zweiten Zeile).</param>
/// <param name="Section">Gewerk oder Abschnitt.</param>
/// <param name="Notes">Hinweise (Zufahrt, Kran, Lagerplatz), mehrzeilig.</param>
internal sealed record MaterialListSheet(
    PdfCompany Company, string? Project, string? ListNumber, string? Section, string? Date, string? CreatedBy, IReadOnlyList<MaterialListItem> Items,
    string? DeliveryDate, string? DeliveryAddress, string? SiteContact, string? Notes);

/// <summary>
/// Materialliste als Formular (A4 hoch, durchgehend Courier Prime): Kopf mit Titel und Firmenlogo, Kopffelder mit Schreiblinien, Materialtabelle
/// mit Ankreuzspalten „Bestellt“ und „Geliefert“, aufgefüllt mit leeren Zeilen bis die Seite voll ist, darunter Liefertermin, Lieferadresse,
/// Ansprechpartner, Hinweise und zwei Unterschriftslinien. Bei vielen Positionen folgen Seiten mit wiederholtem Tabellenkopf; Hinweise und
/// Unterschriften stehen nur auf der letzten Seite. Fußlinie mit „Blatt x von y“.
/// </summary>
internal static class MaterialListForm
{
    public const string Title = "MATERIALLISTE";
    public const string Subtitle = "Materialbedarf und Bestellung je Bauvorhaben";

    /// <summary>Zeichen für „bestellt“ bzw. „geliefert“ (Courier Prime enthält kein Hakenzeichen; angekreuzt wie auf Papier).</summary>
    public const string Mark = "X";

    private const string Font = PdfReport.Mono;
    private const double Left = 1.8;
    private const double Right = 1.8;
    private const double Width = 21.0 - Left - Right;
    private const double RowHeight = 0.66;
    private const double Gap = 0.6;
    private const double FieldWidth = (Width - (2 * Gap)) / 3;

    /// <summary>Spalten der Materialtabelle (Breite in cm, Ausrichtung).</summary>
    private static readonly (string Title, double Width, ParagraphAlignment Align)[] Columns =
    [
        ("NR.", 0.8, ParagraphAlignment.Center), ("BEZEICHNUNG", 6.0, ParagraphAlignment.Left), ("ART.-NR.", 2.2, ParagraphAlignment.Left),
        ("MENGE", 1.7, ParagraphAlignment.Right), ("EINHEIT", 1.4, ParagraphAlignment.Left), ("LIEFERANT", 2.3, ParagraphAlignment.Left),
        ("BESTELLT", 1.5, ParagraphAlignment.Center), ("GELIEFERT", 1.5, ParagraphAlignment.Center),
    ];

    private static readonly Color Ink = PdfReport.Text;
    private static readonly Color Rule = Color.FromRgb(0x9A, 0x9E, 0xA3);

    public static byte[] Render(MaterialListSheet sheet)
    {
        PdfReport.EnsureFonts();
        // So viele leere Zeilen, wie auf die Seiten passen, ohne dass Hinweise und Unterschriften eine weitere Seite brauchen.
        var pages = Pages(Build(sheet, 0));
        int low = 0, high = 120;
        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            if (Pages(Build(sheet, mid)) == pages)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        return PdfReport.Render(Build(sheet, low));
    }

    private static int Pages(Document document)
    {
        var renderer = new DocumentRenderer(document);
        renderer.PrepareDocument();
        return renderer.FormattedDocument!.PageCount;
    }

    private static Document Build(MaterialListSheet sheet, int blankRows)
    {
        var document = new Document();
        document.Info.Title = "Materialliste";
        document.Info.Subject = Subtitle;
        document.Info.Author = sheet.Company.Name;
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
        setup.TopMargin = Unit.FromCentimeter(2.0);
        setup.HeaderDistance = Unit.FromCentimeter(1.0);
        setup.BottomMargin = Unit.FromCentimeter(2.0);
        setup.FooterDistance = Unit.FromCentimeter(1.0);
        setup.DifferentFirstPageHeaderFooter = true;
        FollowHeader(section.Headers.Primary, sheet);
        Footer(section.Footers.Primary, sheet.Company);
        Footer(section.Footers.FirstPage, sheet.Company);

        Head(section, sheet.Company);
        Fields(section,
        [
            ("BETRIEB", sheet.Company.Name), ("BAUVORHABEN", sheet.Project), ("LISTEN-NR.", sheet.ListNumber),
            ("GEWERK / ABSCHNITT", sheet.Section), ("DATUM", sheet.Date), ("ERSTELLT VON", sheet.CreatedBy),
        ]);
        Space(section, 10);
        Heading(section.AddParagraph("MATERIAL"), 8);
        Space(section, 2);
        Positions(section, sheet.Items, blankRows);
        Space(section, 8);
        Closing(section, sheet);
        return document;
    }

    private static void Head(Section section, PdfCompany company)
    {
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        table.AddColumn(Unit.FromCentimeter(Width - 6.0));
        table.AddColumn(Unit.FromCentimeter(6.0));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Bottom;
        row.BottomPadding = Unit.FromPoint(5);
        row.Borders.Bottom.Width = 1.5;
        row.Borders.Bottom.Color = Ink;
        var title = row.Cells[0].AddParagraph(Title);
        title.Format.Font.Size = 22;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = Unit.FromPoint(2);
        var subtitle = row.Cells[0].AddParagraph(Subtitle);
        subtitle.Format.Font.Size = 9;

        var brand = row.Cells[1].AddParagraph();
        brand.Format.Alignment = ParagraphAlignment.Right;
        if (company.Logo is { } logo)
        {
            PdfImages.Add(brand, logo, 5.5, 1.6);
        }
        else
        {
            brand.AddFormattedText(company.Name, new Font { Name = Font, Size = 12, Bold = true, Color = PdfReport.Accent(company) });
        }
    }

    /// <summary>Kopffelder: drei Spalten, je Feld kleine fette Bezeichnung über dem Wert, darunter eine durchgehende Schreiblinie.</summary>
    private static void Fields(Section section, IReadOnlyList<(string Label, string? Value)> fields)
    {
        var table = FieldTable(section);
        for (var start = 0; start < fields.Count; start += 3)
        {
            var row = table.AddRow();
            row.Height = Unit.FromCentimeter(1.15);
            row.HeightRule = RowHeightRule.AtLeast;
            row.TopPadding = Unit.FromPoint(4);
            row.BottomPadding = Unit.FromPoint(3);
            row.Borders.Bottom.Width = 0.5;
            row.Borders.Bottom.Color = Ink;
            for (var i = 0; i < 3 && start + i < fields.Count; i++)
            {
                Field(row.Cells[i * 2], fields[start + i].Label, fields[start + i].Value, FieldWidth);
            }
        }
    }

    private static Table FieldTable(Section section)
    {
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        for (var i = 0; i < 3; i++)
        {
            if (i > 0)
            {
                table.AddColumn(Unit.FromCentimeter(Gap));
            }

            table.AddColumn(Unit.FromCentimeter(FieldWidth));
        }

        return table;
    }

    private static void Field(Cell cell, string label, string? value, double width)
    {
        Heading(cell.AddParagraph(label), 7);
        if (!string.IsNullOrWhiteSpace(value))
        {
            var text = cell.AddParagraph();
            text.Format.SpaceBefore = Unit.FromPoint(3);
            text.Format.Font.Size = 9;
            Lines(text, value, width);
        }
    }

    private static void Positions(Section section, IReadOnlyList<MaterialListItem> items, int blankRows)
    {
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromPoint(2.5);
        table.RightPadding = Unit.FromPoint(2.5);
        table.TopPadding = Unit.FromPoint(1.5);
        table.BottomPadding = Unit.FromPoint(1.5);
        table.Format.Font.Size = 8.5;
        foreach (var (_, width, align) in Columns)
        {
            table.AddColumn(Unit.FromCentimeter(width)).Format.Alignment = align;
        }

        var head = table.AddRow();
        head.HeadingFormat = true;
        head.VerticalAlignment = VerticalAlignment.Bottom;
        head.Format.Font.Size = 7;
        head.Format.Font.Bold = true;
        head.BottomPadding = Unit.FromPoint(3);
        head.Borders.Bottom.Width = 1.25;
        head.Borders.Bottom.Color = Ink;
        for (var i = 0; i < Columns.Length; i++)
        {
            head.Cells[i].AddParagraph(Columns[i].Title);
        }

        var number = 0;
        foreach (var item in items)
        {
            var row = Row(table, RowHeightRule.AtLeast);
            number++;
            Fit(row.Cells[0], number.ToString(PdfReport.German), 0);
            var description = row.Cells[1].AddParagraph(PdfReport.Breakable(item.Description, Columns[1].Width));
            description.Format.Font.Bold = true;
            if (!string.IsNullOrWhiteSpace(item.Detail))
            {
                var detail = row.Cells[1].AddParagraph(PdfReport.Breakable(item.Detail, Columns[1].Width));
                detail.Format.Font.Size = 7;
                detail.Format.Font.Color = PdfReport.Muted;
            }

            if (!string.IsNullOrWhiteSpace(item.ArticleNumber))
            {
                row.Cells[2].AddParagraph(PdfReport.Breakable(item.ArticleNumber, Columns[2].Width));
            }

            // Zahlen und Einheiten nie umbrechen: zu lange Werte werden kleiner gesetzt.
            Fit(row.Cells[3], item.Quantity, 3);
            Fit(row.Cells[4], item.Unit, 4);
            if (!string.IsNullOrWhiteSpace(item.Supplier))
            {
                row.Cells[5].AddParagraph(PdfReport.Breakable(item.Supplier, Columns[5].Width));
            }

            Check(row.Cells[6], item.Ordered);
            Check(row.Cells[7], item.Delivered);
        }

        for (var i = 0; i < blankRows; i++)
        {
            Row(table, RowHeightRule.Exactly);
        }

        var last = table.Rows[table.Rows.Count - 1];
        last.Borders.Bottom.Width = 0.75;
        last.Borders.Bottom.Color = Ink;
    }

    private static Row Row(Table table, RowHeightRule rule)
    {
        var row = table.AddRow();
        row.Height = Unit.FromCentimeter(RowHeight);
        row.HeightRule = rule;
        row.VerticalAlignment = VerticalAlignment.Center;
        row.Borders.Bottom.Width = 0.4;
        row.Borders.Bottom.Color = Rule;
        for (var i = 1; i < table.Columns.Count; i++)
        {
            row.Cells[i].Borders.Left.Width = 0.4;
            row.Cells[i].Borders.Left.Color = Rule;
        }

        return row;
    }

    private static void Check(Cell cell, bool marked)
    {
        if (marked)
        {
            var mark = cell.AddParagraph(Mark);
            mark.Format.Font.Bold = true;
            mark.Format.Font.Size = 10;
        }
    }

    /// <summary>Wert einzeilig in die Spalte setzen; ist er bei 8,5 pt zu breit, wird die Schrift passend verkleinert (Schreibmaschinenschrift: 0,6 em je Zeichen).</summary>
    private static void Fit(Cell cell, string? value, int column)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var available = Unit.FromCentimeter(Columns[column].Width).Point - 5.5;
        var size = Math.Min(8.5, available / (value.Length * 0.6));
        var paragraph = cell.AddParagraph(value.Replace(' ', '\u00A0'));
        paragraph.Format.Font.Size = Math.Max(4, Math.Floor(size * 10) / 10);
    }

    /// <summary>Liefertermin, Lieferadresse und Ansprechpartner, Hinweisfeld und Unterschriftslinien; immer zusammen auf der letzten Seite.</summary>
    private static void Closing(Section section, MaterialListSheet sheet)
    {
        // Raster: drei Felder (je FieldWidth mit Abstand) und zwei Unterschriften (je halbe Breite mit Abstand) in einer Tabelle.
        const double signatureGap = 1.2;
        var signature = (Width - signatureGap) / 2;
        var middleLeft = signature - FieldWidth - Gap;
        var middleRight = FieldWidth - middleLeft - signatureGap;
        double[] widths = [FieldWidth, Gap, middleLeft, signatureGap, middleRight, Gap, FieldWidth];
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        var fields = table.AddRow();
        fields.Height = Unit.FromCentimeter(1.15);
        fields.HeightRule = RowHeightRule.AtLeast;
        fields.TopPadding = Unit.FromPoint(2);
        fields.BottomPadding = Unit.FromPoint(3);
        fields.Borders.Bottom.Width = 0.5;
        fields.Borders.Bottom.Color = Ink;
        Field(fields.Cells[0], "LIEFERTERMIN", sheet.DeliveryDate, FieldWidth);
        fields.Cells[2].MergeRight = 2;
        Field(fields.Cells[2], "LIEFERADRESSE / ABLADESTELLE", sheet.DeliveryAddress, FieldWidth);
        Field(fields.Cells[6], "ANSPRECHPARTNER VOR ORT", sheet.SiteContact, FieldWidth);

        var label = table.AddRow();
        label.TopPadding = Unit.FromPoint(12);
        label.BottomPadding = Unit.FromPoint(3);
        label.Cells[0].MergeRight = widths.Length - 1;
        Heading(label.Cells[0].AddParagraph("HINWEISE (Z. B. ZUFAHRT, KRAN, LAGERPLATZ)"), 7);

        var box = table.AddRow();
        box.Height = Unit.FromCentimeter(5.0);
        box.HeightRule = RowHeightRule.AtLeast;
        box.TopPadding = Unit.FromPoint(5);
        box.BottomPadding = Unit.FromPoint(5);
        var notes = box.Cells[0];
        notes.MergeRight = widths.Length - 1;
        notes.VerticalAlignment = VerticalAlignment.Top;
        foreach (var border in new[] { notes.Borders.Top, notes.Borders.Bottom, notes.Borders.Left, notes.Borders.Right })
        {
            border.Width = 0.75;
            border.Color = Ink;
        }

        if (!string.IsNullOrWhiteSpace(sheet.Notes))
        {
            var text = notes.AddParagraph();
            text.Format.LeftIndent = Unit.FromPoint(5);
            text.Format.RightIndent = Unit.FromPoint(5);
            Lines(text, sheet.Notes, Width - 0.5);
        }

        var space = table.AddRow();
        space.Height = Unit.FromCentimeter(1.5);
        space.HeightRule = RowHeightRule.Exactly;
        var lines = table.AddRow();
        lines.TopPadding = Unit.FromPoint(3);
        Signature(lines.Cells[0], "Erstellt durch");
        lines.Cells[0].MergeRight = 2;
        Signature(lines.Cells[4], "Geprüft / bestellt durch");
        lines.Cells[4].MergeRight = 2;
        for (var i = 0; i < table.Rows.Count - 1; i++)
        {
            table.Rows[i].KeepWith = table.Rows.Count - 1 - i;
        }
    }

    private static void Signature(Cell cell, string title)
    {
        cell.Borders.Top.Width = 0.75;
        cell.Borders.Top.Color = Ink;
        var paragraph = cell.AddParagraph();
        paragraph.AddFormattedText(title, new Font { Size = 8, Bold = true });
        paragraph.AddFormattedText("  Ort, Datum, Unterschrift", new Font { Size = 6.5, Color = PdfReport.Muted });
    }

    private static void FollowHeader(HeaderFooter header, MaterialListSheet sheet)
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
        Heading(row.Cells[0].AddParagraph(Title), 9);
        var project = row.Cells[1].AddParagraph(FirstLine(sheet.Project));
        project.Format.Alignment = ParagraphAlignment.Right;
        project.Format.Font.Size = 8;
    }

    private static void Footer(HeaderFooter footer, PdfCompany company)
    {
        var table = footer.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        table.AddColumn(Unit.FromCentimeter(Width - 4.0));
        table.AddColumn(Unit.FromCentimeter(4.0));
        var row = table.AddRow();
        row.TopPadding = Unit.FromPoint(4);
        row.Borders.Top.Width = 1.25;
        row.Borders.Top.Color = Ink;
        row.Format.Font.Size = 7;
        row.Format.Font.Color = PdfReport.Muted;
        row.Cells[0].AddParagraph(string.Join(", ", new[] { company.Name, company.AddressLine, company.Phone is null ? null : $"Tel. {company.Phone}" }
            .Where(v => !string.IsNullOrWhiteSpace(v))));
        var pages = row.Cells[1].AddParagraph();
        pages.Format.Alignment = ParagraphAlignment.Right;
        pages.AddText("Blatt ");
        pages.AddPageField();
        pages.AddText(" von ");
        pages.AddNumPagesField();
    }

    private static void Heading(Paragraph paragraph, double size)
    {
        paragraph.Format.Font.Name = Font;
        paragraph.Format.Font.Bold = true;
        paragraph.Format.Font.Size = size;
        paragraph.Format.KeepWithNext = true;
    }

    private static void Space(Section section, double points)
    {
        var space = section.AddParagraph();
        space.Format.LineSpacingRule = LineSpacingRule.Exactly;
        space.Format.LineSpacing = Unit.FromPoint(points);
        space.Format.KeepWithNext = true;
    }

    private static string FirstLine(string? value) => (value ?? string.Empty).Split('\n')[0].Trim();

    private static void Lines(Paragraph paragraph, string value, double widthCm)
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

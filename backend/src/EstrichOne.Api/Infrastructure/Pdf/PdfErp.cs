using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>
/// ERP-Formularstil für formularartige Ausdrucke (Materialliste, Kommissionierliste, Bestellung, Stundenzettel, Tageseinteilung, Arbeitsplan,
/// Abnahmeprotokoll, Wochenplan) nach dem Vorbild klassischer Warenwirtschaftsbelege: Formularschrift <see cref="Font"/> (Liberation Sans,
/// metrisch wie Arial), Text 9 pt, Spaltenköpfe und Abschnittstitel 9,5 bis 10 pt fett, Belegtitel 14 pt fett, Zeilen etwa 4,5 mm hoch,
/// dünne schwarze Rahmen 0,5 pt, jede zweite Zeile hellgrau (etwa 10 %), Titelleisten grau (etwa 25 %), Ränder etwa 12 mm.
/// Belegkopf als gerahmtes Raster in drei Spalten (links Firmenname fett mit Anschrift, Mitte Angaben zur Erstellung, rechts Titel, Seite und grau
/// hinterlegter Stichtag), Abschnitte als gerahmte Tabellen mit grauer Titelleiste, Summenzeile fett mit Linie darüber, kleine Tabellen
/// nebeneinander in einem Kasten. Kein Logo; Folgeseiten mit schmaler Kopfzeile (Titel links, „Seite x von y“ rechts), Fußzeile mit
/// den Firmendaten wie alle Ausdrucke. Neutrale Grautöne; die Akzentfarbe erscheint nur im kleinen Quadrat der Fußzeile.
/// </summary>
public static class PdfErp
{
    /// <summary>Formularschrift (Liberation Sans, SIL OFL 1.1, metrisch kompatibel zu Arial).</summary>
    public const string Font = "Liberation Sans";

    /// <summary>Titelleisten und hervorgehobener Stichtag (etwa 25 % Grau).</summary>
    public static readonly Color Bar = Color.FromRgb(0xC4, 0xC4, 0xC4);

    /// <summary>Hintergrund jeder zweiten Zeile (etwa 10 % Grau).</summary>
    public static readonly Color Zebra = Color.FromRgb(0xE8, 0xE8, 0xE8);

    /// <summary>Hervorgehobener Wert im Belegkopf (wie die Titelleisten).</summary>
    public static readonly Color Highlight = Bar;

    /// <summary>Linien innerhalb eines Kastens (Raster, Spaltentrenner).</summary>
    public static readonly Color Grid = Color.FromRgb(0x30, 0x30, 0x30);

    /// <summary>Schwarz für Rahmen und Text.</summary>
    public static readonly Color Ink = Color.FromRgb(0x00, 0x00, 0x00);

    /// <summary>Rahmen (Punkt).</summary>
    public const double Frame = 0.5;

    /// <summary>Feine Linie innen (Punkt).</summary>
    public const double Hair = 0.35;

    public const double Title = 14;
    public const double Heading = 9.5;
    public const double Body = 9;
    public const double Small = 7.5;

    /// <summary>Innenabstand oben und unten je Zeile: 9 pt Text ergibt etwa 4,5 mm Zeilenhöhe.</summary>
    public const double RowPadding = 1.3;

    /// <summary>Seitenränder links, rechts und oben in cm.</summary>
    public const double Margin = 1.2;

    /// <summary>Kennzeichen der Kästen.</summary>
    public const string Tag = "eo-erp";

    /// <summary>Angabe im Belegkopf oder Feldraster; <paramref name="Highlight"/> hinterlegt die Zeile grau und setzt sie fett (Stichtag).</summary>
    public readonly record struct Meta(string Label, string? Value, bool Highlight = false);

    /// <summary>
    /// Bauvorhaben im Belegkopf (<see cref="Head"/>): Nummer und Bezeichnung groß und fett (<see cref="ProjectSize"/>) über die volle Breite, lange
    /// Bezeichnungen brechen um; darunter optional ein Hinweis in Textgröße (z. B. wer die Bauakte wann angelegt hat).
    /// </summary>
    public readonly record struct Project(string? Number, string? Title, string? Note = null);

    /// <summary>Schriftgröße von Nummer und Bezeichnung des Bauvorhabens im Belegkopf (Punkt).</summary>
    public const double ProjectSize = 13;

    /// <summary>Spalte eines Kastens: Überschrift, Breite in cm, rechtsbündig (Zahlen) oder zentriert.</summary>
    public readonly record struct Column(string Title, double Width, ParagraphAlignment Align = ParagraphAlignment.Left);

    /// <summary>Kleine Tabelle in <see cref="Panels"/>: Titel, Zeilen (Bezeichnung, Wert) und optional eine Summenzeile.</summary>
    public sealed record Panel(string Title, IReadOnlyList<(string Label, string Value)> Rows, (string Label, string Value)? Total = null,
        string LabelHead = "Vorgang", string ValueHead = "Wert");

    /// <summary>
    /// Neues Dokument im ERP-Formularstil (Formularschrift, Ränder 12 mm): Seite 1 ohne Kopfzeile (Firmenname und Angaben stehen im Belegkopf
    /// <see cref="Head"/>), Folgeseiten mit schmaler Kopfzeile, Fußzeile mit den Firmendaten.
    /// </summary>
    /// <param name="printedAt">Zeitpunkt für „Gedruckt am“ in der Fußzeile (Uhr des Servers, in Tests fest); ohne Angabe jetzt.</param>
    public static (Document Document, Section Section) Create(string title, string subject, PdfCompany company, bool landscape = false, bool a3 = false,
        string pageWord = "Seite", DateTimeOffset? printedAt = null)
    {
        var (document, section) = PdfReport.Create(title, subject, company, landscape, a3);
        Styles(document);
        Margins(section);
        Decorate(section, company, title, pageWord, printedAt);
        return (document, section);
    }

    /// <summary>Formularschrift 9 pt für alle Formatvorlagen des Dokuments.</summary>
    public static void Styles(Document document)
    {
        foreach (var name in new[] { StyleNames.Normal, StyleNames.Heading1, StyleNames.Heading2, "Muted", "Small", "Label" })
        {
            if (document.Styles[name] is { } style)
            {
                style.Font.Name = Font;
            }
        }

        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Size = Body;
        normal.Font.Color = Ink;
        normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Single;
    }

    /// <summary>
    /// Formularschrift für ein Dokument, das mit den allgemeinen Bausteinen (z. B. Briefbogen) gesetzt wurde: Formatvorlagen und alle ausdrücklich
    /// gesetzten Schriften (IBM Plex) in Absätzen, Tabellen, Kopf- und Fußzeilen werden durch die Formularschrift ersetzt.
    /// </summary>
    public static void UseFormFont(Document document)
    {
        Styles(document);
        foreach (var style in document.Styles.Cast<Style>())
        {
            Fix(style.Font);
        }

        foreach (var section in document.Sections.Cast<Section>())
        {
            foreach (var header in new[] { section.Headers.Primary, section.Headers.FirstPage, section.Headers.EvenPage,
                         section.Footers.Primary, section.Footers.FirstPage, section.Footers.EvenPage })
            {
                Walk(header.Elements);
            }

            Walk(section.Elements);
        }
    }

    /// <summary>Beschriftung mit Doppelpunkt; Fragen („Behinderungen?“) und schon abgeschlossene Beschriftungen ohne.</summary>
    internal static string Caption(string label) =>
        label.EndsWith('?') || label.EndsWith(':') ? label : label + ":";

    private static void Fix(MigraDoc.DocumentObjectModel.Font font)
    {
        // Gleich breite Schrift (Zugangsdaten) bleibt erhalten.
        if (font.Name.StartsWith("IBM Plex Sans", StringComparison.Ordinal))
        {
            font.Name = Font;
        }
    }

    private static void Walk(DocumentObjectCollection elements)
    {
        foreach (var element in elements.Cast<DocumentObject>())
        {
            switch (element)
            {
                case Paragraph paragraph:
                    Fix(paragraph.Format.Font);
                    Walk(paragraph.Elements);
                    break;
                case FormattedText text:
                    Fix(text.Font);
                    Walk(text.Elements);
                    break;
                case Hyperlink link:
                    Fix(link.Font);
                    Walk(link.Elements);
                    break;
                case MigraDoc.DocumentObjectModel.Shapes.TextFrame frame:
                    Walk(frame.Elements);
                    break;
                case Table table:
                    Fix(table.Format.Font);
                    foreach (var column in table.Columns.Cast<MigraDoc.DocumentObjectModel.Tables.Column>())
                    {
                        Fix(column.Format.Font);
                    }

                    foreach (var row in table.Rows.Cast<Row>())
                    {
                        Fix(row.Format.Font);
                        foreach (var cell in row.Cells.Cast<Cell>())
                        {
                            Fix(cell.Format.Font);
                            Walk(cell.Elements);
                        }
                    }

                    break;
            }
        }
    }

    /// <summary>Ränder 12 mm links, rechts und oben; unten Platz für die Fußzeile mit den Firmendaten.</summary>
    public static void Margins(Section section)
    {
        var setup = section.PageSetup;
        setup.LeftMargin = Unit.FromCentimeter(Margin);
        setup.RightMargin = Unit.FromCentimeter(Margin);
        setup.HeaderDistance = Unit.FromCentimeter(0.6);
        setup.TopMargin = Unit.FromCentimeter(Margin + 0.35);
        setup.FooterDistance = Unit.FromCentimeter(0.5);
        setup.BottomMargin = Unit.FromCentimeter(2.0);
    }

    /// <summary>Kopf- und Fußzeilen des Formularstils: Seite 1 ohne Kopfzeile, Folgeseiten schmal, Fußzeile mit Firmendaten.</summary>
    public static void Decorate(Section section, PdfCompany company, string title, string pageWord = "Seite", DateTimeOffset? printedAt = null)
    {
        var usable = PdfReport.Usable(section);
        section.PageSetup.DifferentFirstPageHeaderFooter = true;
        section.Headers.FirstPage.Elements.Clear();
        section.Headers.Primary.Elements.Clear();
        // Seite 1: nur ein leerer Absatz, damit MigraDoc die abweichende erste Seite beachtet.
        section.Headers.FirstPage.AddParagraph().Format.SpaceAfter = 0;
        FollowHeader(section.Headers.Primary, title, usable, pageWord);
        Footer(section, company, usable, pageWord, printedAt);
    }

    /// <summary>Schriftgröße der Fußzeile (Punkt) und Zeilenabstand.</summary>
    private const double FooterSize = 6.5;
    private const double FooterLine = 7.8;

    /// <summary>
    /// Fußzeile im Formularstil auf allen Seiten, im Satzspiegel des Inhalts (gleiche Ränder, Formularschrift, Linie 0,5 pt darüber): links die
    /// Mandantenangaben aus den Stammdaten in Spalten (Anschrift mit Firmenname fett, Kontakt, Steuerdaten, Bank, Handelsregister und
    /// Geschäftsführung; Spalten ohne Angaben entfallen), rechts bündig das Druckdatum
    /// und ab Seite 2 „Seite x von y“ (Seite 1 trägt die Seitenzahl im Belegkopf). Der untere Rand wird aus der Höhe der Fußzeile berechnet,
    /// damit nichts überlappt und kein Leerraum bleibt.
    /// </summary>
    /// <param name="pageWord">„Seite“ oder „Blatt“; ohne Angabe keine Seitenzahl in der Fußzeile (sie steht dann im Kopf der Folgeseiten).</param>
    public static void Footer(Section section, PdfCompany company, double usable, string? pageWord = "Seite", DateTimeOffset? printedAt = null)
    {
        var printed = PdfReport.DateTime(printedAt ?? DateTimeOffset.UtcNow);
        section.Footers.FirstPage.Elements.Clear();
        section.Footers.Primary.Elements.Clear();
        var lines = FormFooter(section.Footers.FirstPage, company, usable, null, printed);
        FormFooter(section.Footers.Primary, company, usable, pageWord, printed);
        var height = Unit.FromPoint((lines * FooterLine) + 6).Centimeter;
        section.PageSetup.FooterDistance = Unit.FromCentimeter(Margin);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(Margin + height + 0.35);
    }

    /// <summary>Fußzeile setzen; Ergebnis ist die Zahl der Zeilen (für den unteren Rand).</summary>
    private static int FormFooter(HeaderFooter footer, PdfCompany company, double usable, string? pageWord, string printed)
    {
        static List<string> Lines(params string?[] values) => [.. values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim())];
        static string? With(string label, string? value) => string.IsNullOrWhiteSpace(value) ? null : $"{label} {value.Trim()}";
        var city = string.Join(' ', new[] { company.PostalCode, company.City }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var phone = string.Join(", ", new[] { With("Tel.", company.Phone), With("Fax", company.Fax) }.Where(v => v is not null));
        var columns = new List<List<string>>
        {
            Lines(company.Name, company.Street, city),
            Lines(phone, company.Email, company.Website),
            Lines(With("USt-IdNr.", company.VatId), With("Steuernr.", company.TaxNumber)),
            Lines(company.BankName, With("IBAN", company.Iban), With("BIC", company.Bic)),
        }.Where(c => c.Count > 0).ToList();
        // Handelsregister, Geschäftsführung und die zusätzliche Fußzeile in einer Zeile über die volle Breite darunter.
        var notes = new[]
        {
            company.Register, With("Geschäftsführung:", company.ManagingDirectors), company.FooterText,
            company.ShowEstrichOneLogo ? "Erstellt mit EstrichONE" : null,
        }.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()).ToList();

        var widths = columns.Select(c => (c.Max(l => PdfReport.Measure(l, Font, FooterSize, bold: true)) / 72 * 2.54) + 0.35).ToList();
        if (widths.Sum() > usable)
        {
            var factor = usable / widths.Sum();
            widths = [.. widths.Select(w => w * factor)];
        }

        Table Grid(params double[] columnWidths)
        {
            var grid = footer.AddTable();
            grid.Borders.Visible = false;
            grid.LeftPadding = 0;
            grid.RightPadding = 0;
            grid.TopPadding = 0;
            grid.BottomPadding = 0;
            grid.Format.Font.Name = Font;
            grid.Format.Font.Size = FooterSize;
            grid.Format.Font.Color = Ink;
            grid.Format.SpaceAfter = 0;
            grid.Format.LineSpacingRule = LineSpacingRule.Exactly;
            grid.Format.LineSpacing = Unit.FromPoint(FooterLine);
            foreach (var w in columnWidths)
            {
                grid.AddColumn(Unit.FromCentimeter(w));
            }

            return grid;
        }

        // Spalten mit den Mandantenangaben über die volle Satzbreite unter einer Linie 0,5 pt.
        var table = Grid([.. widths, Math.Max(0.01, usable - widths.Sum())]);
        var row = table.AddRow();
        row.TopPadding = Unit.FromPoint(3);
        row.Borders.Top.Width = Frame;
        row.Borders.Top.Color = Ink;
        for (var c = 0; c < columns.Count; c++)
        {
            for (var l = 0; l < columns[c].Count; l++)
            {
                var p = row.Cells[c].AddParagraph(PdfReport.Ellipsis(columns[c][l], Unit.FromCentimeter(widths[c]).Point - 8, Font, FooterSize, bold: c == 0 && l == 0));
                p.Format.Font.Bold = c == 0 && l == 0;
            }
        }

        // Letzte Zeile: links Handelsregister, Geschäftsführung und zusätzliche Fußzeile, rechts bündig Druckdatum und Seitenzahl.
        var right = (PdfReport.Measure($"Gedruckt am {printed}    Seite 99 von 99", Font, FooterSize, bold: true) / 72 * 2.54) + 0.2;
        var last = Grid(usable - right, right).AddRow();
        last.TopPadding = Unit.FromPoint(1.5);
        last.Cells[0].AddParagraph(PdfReport.Ellipsis(string.Join("   ", notes), Unit.FromCentimeter(usable - right).Point - 8, Font, FooterSize));
        var stamp = last.Cells[1].AddParagraph("Gedruckt am " + printed);
        stamp.Format.Alignment = ParagraphAlignment.Right;
        if (pageWord is not null)
        {
            stamp.AddText("    ");
            var page = stamp.AddFormattedText(string.Empty, TextFormat.Bold);
            page.AddText(pageWord + " ");
            page.AddPageField();
            page.AddText(" von ");
            page.AddNumPagesField();
        }

        return columns.Select(c => c.Count).DefaultIfEmpty(0).Max() + 1;
    }

    /// <summary>Schmale Kopfzeile der Folgeseiten: Belegtitel links fett, Linie darunter.</summary>
    private static void FollowHeader(HeaderFooter header, string title, double usable, string pageWord)
    {
        var table = header.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        table.AddColumn(Unit.FromCentimeter(usable * 0.7));
        table.AddColumn(Unit.FromCentimeter(usable * 0.3));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Bottom;
        row.BottomPadding = Unit.FromPoint(2.5);
        row.Borders.Bottom.Width = Frame;
        row.Borders.Bottom.Color = Ink;
        var left = row.Cells[0].AddParagraph(PdfReport.Ellipsis(title, Unit.FromCentimeter(usable * 0.7).Point - 4, Font, 10, bold: true));
        left.Format.Font.Name = Font;
        left.Format.Font.Size = 10;
        left.Format.Font.Bold = true;
        left.Format.SpaceAfter = 0;
        // Seitenzahl steht in der Fußzeile, rechts bündig unter dem Druckdatum.
        _ = pageWord;
    }

    /// <summary>„Seite x von y“ als Seitenfelder.</summary>
    public static void AddPages(Paragraph paragraph, string pageWord = "Seite")
    {
        paragraph.AddText(pageWord + " ");
        paragraph.AddPageField();
        paragraph.AddText(" von ");
        paragraph.AddNumPagesField();
    }

    /// <summary>
    /// Belegkopf als gerahmtes Raster in drei Spalten: links der Firmenname fett mit Anschrift und Telefon (ohne Logo, E-Mail und Website), Mitte die Angaben
    /// zur Erstellung (<paramref name="middle"/>, Bezeichnung links, Wert rechtsbündig), rechts der Belegtitel 14 pt fett rechtsbündig, darunter
    /// „Seite: x von y“ und die übrigen Angaben (<paramref name="right"/>; hervorgehoben grau hinterlegt und fett, z. B. Stichtag). Darunter
    /// optional das Bauvorhaben über die volle Breite (<paramref name="project"/>: Nummer und Bezeichnung 13 pt fett, umbrechend, nie gekürzt) und eine
    /// Zeile über die volle Breite (<paramref name="line"/>, z. B. Betrieb, KW, Jahr, Bereich). Mit <paramref name="barcode"/> (z. B. der
    /// Bauvorhaben-Nr.) steht ein Strichcode (<see cref="PdfBarcode"/>) rechtsbündig in der Bauvorhaben-Zeile, deren Text vorher umbricht; ohne
    /// Bauvorhaben-Zeile unter den Angaben rechts. Ohne Nummer oder mit ausgeschalteten Strichcodes (Firmendaten) entfällt er.
    /// </summary>
    public static void Head(Section section, PdfCompany company, string title, IReadOnlyList<Meta> middle, IReadOnlyList<Meta> right,
        IReadOnlyList<Meta>? line = null, string pageWord = "Seite", Project? project = null, string? barcode = null)
    {
        var code = company.ShowBarcodes && !string.IsNullOrWhiteSpace(barcode) ? barcode.Trim() : null;
        var usable = PdfReport.Usable(section);
        var widths = new[] { usable * 0.345, usable * 0.33, usable * 0.325 };
        var table = section.AddTable();
        table.Tag = "eo-erp-head";
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromPoint(2.5);
        table.RightPadding = Unit.FromPoint(2.5);
        table.TopPadding = Unit.FromPoint(2);
        table.BottomPadding = Unit.FromPoint(3);
        table.Format.Font.Name = Font;
        table.Format.Font.Size = Body + 1;
        table.Format.SpaceAfter = 0;
        foreach (var w in widths)
        {
            table.AddColumn(Unit.FromCentimeter(w));
        }

        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        FrameRow(row, 3, top: true);
        row.Cells[1].Borders.Left.Width = Frame;
        row.Cells[1].Borders.Left.Color = Ink;
        row.Cells[2].Borders.Left.Width = Frame;
        row.Cells[2].Borders.Left.Color = Ink;

        // Links: Firmenname fett, darunter Anschrift und Telefon (ohne Logo, E-Mail und Website).
        var brand = row.Cells[0];
        var name = brand.AddParagraph();
        name.Format.SpaceAfter = Unit.FromPoint(1);
        name.AddFormattedText(PdfReport.Breakable(company.Name, widths[0] - 0.3), new MigraDoc.DocumentObjectModel.Font { Size = 11, Bold = true });
        var lines = new[] { company.Street, string.Join(' ', new[] { company.PostalCode, company.City }.Where(v => !string.IsNullOrWhiteSpace(v))),
            company.Phone is null ? null : $"Tel. {company.Phone}" };
        foreach (var text in lines.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            var p = brand.AddParagraph(PdfReport.Ellipsis(text, Unit.FromCentimeter(widths[0] - 0.2).Point - 2, Font, Body + 1));
            p.Format.Font.Size = Body + 1;
            p.Format.SpaceAfter = 0;
        }

        // Mitte: Angaben zur Erstellung.
        foreach (var meta in middle.Where(m => !string.IsNullOrWhiteSpace(m.Value)))
        {
            MetaLine(row.Cells[1], meta, widths[1]);
        }

        // Rechts: Titel, Seite, Angaben.
        var heading = row.Cells[2].AddParagraph(PdfReport.Breakable(title, widths[2] - 0.3));
        heading.Format.Alignment = ParagraphAlignment.Right;
        heading.Format.Font.Size = Title;
        heading.Format.Font.Bold = true;
        heading.Format.SpaceAfter = Unit.FromPoint(3);
        // Seitenfelder rechtsbündig (Tabulatoren richten Felder nicht verlässlich aus).
        var page = row.Cells[2].AddParagraph();
        page.Format.Alignment = ParagraphAlignment.Right;
        page.Format.SpaceAfter = Unit.FromPoint(1);
        AddPages(page, pageWord);
        foreach (var meta in right.Where(m => !string.IsNullOrWhiteSpace(m.Value)))
        {
            MetaLine(row.Cells[2], meta, widths[2]);
        }

        if (project is { } bv && (!string.IsNullOrWhiteSpace(bv.Number) || !string.IsNullOrWhiteSpace(bv.Title)))
        {
            ProjectRow(table, bv, usable, code, widths[2]);
        }
        else if (code is not null)
        {
            var place = row.Cells[2].AddParagraph();
            place.Format.SpaceBefore = Unit.FromPoint(3);
            place.Format.SpaceAfter = 0;
            place.Format.Font.Size = 1;
            PdfBarcode.AddTo(row.Cells[2], code, widths[2] - 0.2);
        }

        var shown = (line ?? []).Where(m => !string.IsNullOrWhiteSpace(m.Value)).ToList();
        if (shown.Count > 0)
        {
            var sub = table.AddRow();
            sub.TopPadding = Unit.FromPoint(RowPadding + 0.5);
            sub.BottomPadding = Unit.FromPoint(RowPadding + 0.5);
            sub.Cells[0].MergeRight = 2;
            FrameRow(sub, 3);
            sub.Borders.Top.Width = Frame;
            sub.Borders.Top.Color = Ink;
            var text = sub.Cells[0].AddParagraph();
            text.Format.Font.Size = Body;
            var step = (usable - 0.3) / shown.Count;
            for (var i = 0; i < shown.Count; i++)
            {
                if (i > 0)
                {
                    text.Format.TabStops.AddTabStop(Unit.FromCentimeter(step * i));
                    text.AddTab();
                }

                text.AddText(shown[i].Label + ": ");
                text.AddFormattedText(PdfReport.Ellipsis(shown[i].Value, Unit.FromCentimeter(step).Point - PdfReport.Measure(shown[i].Label + ": ", Font, Body) - 8,
                    Font, Body, bold: true), TextFormat.Bold);
            }
        }

        var last = table.Rows[table.Rows.Count - 1];
        last.Borders.Bottom.Width = Frame;
        last.Borders.Bottom.Color = Ink;
        table.Rows[0].KeepWith = table.Rows.Count - 1;
        Space(section, 10);
    }

    /// <summary>
    /// Zeile „Bauvorhaben“ im Belegkopf: kleine Bezeichnung, darunter Nummer und Bezeichnung groß und fett. Die Bezeichnung steht neben der Nummer und
    /// bricht bündig unter sich selbst um (hängender Einzug), damit die Nummer frei steht; darunter optional der Hinweis.
    /// </summary>
    private static void ProjectRow(Table table, Project project, double usable, string? code, double codeColumn)
    {
        var row = table.AddRow();
        row.TopPadding = Unit.FromPoint(2.5);
        row.BottomPadding = Unit.FromPoint(4);
        FrameRow(row, 3);
        row.Borders.Top.Width = Frame;
        row.Borders.Top.Color = Ink;
        // Strichcode rechts in der letzten Spalte, der Text bricht vor ihm um; ohne Code steht der Text über die volle Breite.
        if (code is not null && PdfBarcode.Fit(code, (codeColumn - 0.2) * 10) is not null)
        {
            row.Cells[0].MergeRight = 1;
            row.Cells[2].VerticalAlignment = VerticalAlignment.Center;
            PdfBarcode.AddTo(row.Cells[2], code, codeColumn - 0.2);
            usable -= codeColumn;
        }
        else
        {
            row.Cells[0].MergeRight = 2;
        }

        var cell = row.Cells[0];
        var caption = cell.AddParagraph("Bauvorhaben");
        caption.Format.Font.Size = 8;
        caption.Format.Font.Bold = true;
        caption.Format.SpaceAfter = Unit.FromPoint(1);

        var text = cell.AddParagraph();
        text.Format.Font.Size = ProjectSize;
        text.Format.Font.Bold = true;
        text.Format.SpaceAfter = 0;
        text.Format.KeepTogether = true;
        // Breite in cm für die Trennhilfe, die mit 9,5 pt misst: auf die größere Schrift umgerechnet.
        var inner = usable - 0.2;
        var scale = 9.5 / ProjectSize;
        var number = project.Number?.Trim();
        var name = project.Title?.Trim();
        if (string.IsNullOrEmpty(number))
        {
            text.AddText(PdfReport.Breakable(name ?? string.Empty, inner * scale));
        }
        else if (string.IsNullOrEmpty(name))
        {
            text.AddText(PdfReport.Breakable(number, inner * scale));
        }
        else
        {
            var indent = PdfReport.Measure(number, Font, ProjectSize, bold: true) + 14;
            // Sehr lange Nummern (über ein Drittel der Breite): Bezeichnung in die nächste Zeile statt in eine schmale Spalte.
            if (indent > Unit.FromCentimeter(inner / 3).Point)
            {
                text.AddText(PdfReport.Breakable(number, inner * scale));
                text.AddLineBreak();
                text.AddText(PdfReport.Breakable(name, inner * scale));
            }
            else
            {
                text.Format.LeftIndent = Unit.FromPoint(indent);
                text.Format.FirstLineIndent = Unit.FromPoint(-indent);
                text.Format.TabStops.AddTabStop(Unit.FromPoint(indent));
                text.AddText(number);
                text.AddTab();
                text.AddText(PdfReport.Breakable(name, (inner - Unit.FromPoint(indent).Centimeter) * scale));
            }
        }

        if (!string.IsNullOrWhiteSpace(project.Note))
        {
            var note = cell.AddParagraph(PdfReport.Breakable(project.Note, inner));
            note.Format.Font.Size = Body;
            note.Format.SpaceBefore = Unit.FromPoint(2.5);
            note.Format.SpaceAfter = 0;
        }
    }

    /// <summary>Angabe im Belegkopf: „Bezeichnung:“ links, Wert rechtsbündig; hervorgehoben grau hinterlegt und fett. Ohne Bezeichnung Text über die Spalte.</summary>
    private static Paragraph MetaLine(Cell cell, Meta meta, double widthCm)
    {
        var p = cell.AddParagraph();
        p.Format.SpaceAfter = 0;
        if (meta.Label.Length == 0)
        {
            p.AddText(PdfReport.Breakable(meta.Value ?? string.Empty, widthCm - 0.3));
            p.Format.SpaceAfter = Unit.FromPoint(1);
            return p;
        }

        var inner = Unit.FromCentimeter(widthCm).Point - 5;
        p.Format.TabStops.AddTabStop(Unit.FromPoint(inner), TabAlignment.Right);
        var label = p.AddFormattedText(Caption(meta.Label));
        label.Font.Bold = meta.Highlight;
        p.AddTab();
        var room = inner - PdfReport.Measure(meta.Label + ": ", Font, Body + 1, meta.Highlight) - 10;
        var value = p.AddFormattedText(PdfReport.Ellipsis(meta.Value, room, Font, Body + 1, meta.Highlight));
        value.Font.Bold = meta.Highlight;
        if (meta.Highlight)
        {
            p.Format.Shading.Color = Highlight;
        }

        return p;
    }

    /// <summary>
    /// Kasten: mit <paramref name="title"/> graue Titelleiste (fett, zentriert) und Spaltenkopf fett auf Weiß, ohne Titel ist der Spaltenkopf
    /// selbst grau hinterlegt; beide wiederholen sich auf Folgeseiten. Zeilen mit <see cref="Line"/>, Summe mit <see cref="Total"/>, Abschluss mit
    /// <see cref="Close"/>.
    /// </summary>
    public static Table Box(Section section, string? title, params Column[] columns)
    {
        var table = Table(section, columns);
        if (title is not null)
        {
            TitleBar(table, title);
        }

        if (columns.Any(c => c.Title.Length > 0))
        {
            var head = ColumnHead(table, columns, top: title is null);
            head.HeadingFormat = true;
            if (title is null)
            {
                head.Shading.Color = Bar;
            }
        }

        return table;
    }

    /// <summary>Leere Tabelle im Formularstil (Spalten, Abstände, Schrift).</summary>
    public static Table Table(Section section, IReadOnlyList<Column> columns)
    {
        var table = section.AddTable();
        table.Tag = Tag;
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.TopPadding = Unit.FromPoint(RowPadding);
        table.BottomPadding = Unit.FromPoint(RowPadding);
        table.LeftPadding = Unit.FromPoint(3);
        table.RightPadding = Unit.FromPoint(3);
        table.Format.Font.Name = Font;
        table.Format.Font.Size = Body;
        table.Format.SpaceAfter = 0;
        table.Format.LineSpacingRule = LineSpacingRule.Single;
        foreach (var column in columns)
        {
            table.AddColumn(Unit.FromCentimeter(column.Width)).Format.Alignment = column.Align;
        }

        return table;
    }

    /// <summary>Spaltenkopf: fett 9,5 pt, Linie darunter.</summary>
    public static Row ColumnHead(Table table, IReadOnlyList<Column> columns, bool top = false)
    {
        var head = table.AddRow();
        head.VerticalAlignment = VerticalAlignment.Bottom;
        head.Format.Font.Size = Heading;
        head.Format.Font.Bold = true;
        head.TopPadding = Unit.FromPoint(RowPadding + 0.5);
        head.BottomPadding = Unit.FromPoint(RowPadding);
        FrameRow(head, columns.Count, top);
        head.Borders.Bottom.Width = Frame;
        head.Borders.Bottom.Color = Ink;
        for (var i = 0; i < columns.Count; i++)
        {
            head.Cells[i].AddParagraph(columns[i].Title);
        }

        return head;
    }

    /// <summary>Graue Titelleiste über die volle Breite eines Kastens (fett, zentriert, auf Folgeseiten wiederholt), optional rechts ein Zusatz.</summary>
    public static Row TitleBar(Table table, string title, string? right = null)
    {
        var bar = table.AddRow();
        bar.HeadingFormat = true;
        bar.Shading.Color = Bar;
        bar.TopPadding = Unit.FromPoint(RowPadding + 0.3);
        bar.BottomPadding = Unit.FromPoint(RowPadding);
        bar.VerticalAlignment = VerticalAlignment.Center;
        var count = table.Columns.Count;
        FrameRow(bar, count, top: true);
        bar.Borders.Bottom.Width = Frame;
        bar.Borders.Bottom.Color = Ink;
        bar.Cells[0].MergeRight = count - 1;
        var p = bar.Cells[0].AddParagraph();
        p.Format.Alignment = ParagraphAlignment.Center;
        p.Format.Font.Size = Heading + 0.5;
        p.Format.Font.Bold = true;
        p.AddText(title);
        if (right is not null)
        {
            var width = table.Columns.Cast<MigraDoc.DocumentObjectModel.Tables.Column>().Sum(c => c.Width.Centimeter);
            p.Format.Alignment = ParagraphAlignment.Left;
            p.Format.TabStops.AddTabStop(Unit.FromCentimeter((width / 2) - 0.1), TabAlignment.Center);
            p.Format.TabStops.AddTabStop(Unit.FromCentimeter(width - 0.25), TabAlignment.Right);
            p.Elements.Clear();
            p.AddTab();
            p.AddText(title);
            p.AddTab();
            var r = p.AddFormattedText(right);
            r.Font.Bold = false;
            r.Font.Size = Body;
        }

        return bar;
    }

    /// <summary>Rahmen links und rechts an einer Zeile (äußere Zellen), optional oben.</summary>
    public static void FrameRow(Row row, int columns, bool top = false)
    {
        row.Cells[0].Borders.Left.Width = Frame;
        row.Cells[0].Borders.Left.Color = Ink;
        row.Cells[columns - 1].Borders.Right.Width = Frame;
        row.Cells[columns - 1].Borders.Right.Color = Ink;
        if (top)
        {
            row.Borders.Top.Width = Frame;
            row.Borders.Top.Color = Ink;
        }
    }

    /// <summary>Anzahl der Datenzeilen eines Kastens (ohne Kopfzeilen), für den Zeilenwechsel.</summary>
    private static int DataRows(Table table) => table.Rows.Cast<Row>().Count(r => !r.HeadingFormat);

    /// <summary>Datenzeile: jede zweite Zeile hellgrau; Werte mit „\n“ mehrzeilig, lange Wörter umbrechbar.</summary>
    public static Row Line(Table table, params string?[] values)
    {
        var zebra = DataRows(table) % 2 == 1;
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        FrameRow(row, table.Columns.Count);
        if (zebra)
        {
            row.Shading.Color = Zebra;
        }

        for (var i = 0; i < values.Length && i < table.Columns.Count; i++)
        {
            if (!string.IsNullOrEmpty(values[i]))
            {
                var p = row.Cells[i].AddParagraph();
                var lines = values[i]!.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
                for (var l = 0; l < lines.Length; l++)
                {
                    if (l > 0)
                    {
                        p.AddLineBreak();
                    }

                    p.AddText(PdfReport.Breakable(lines[l], table.Columns[i].Width.Centimeter));
                }
            }
        }

        return row;
    }

    /// <summary>Summenzeile: fett mit Linie darüber, bleibt mit der letzten Zeile zusammen.</summary>
    public static Row Total(Table table, params string?[] values)
    {
        var row = Line(table, values);
        row.Shading.Color = Colors.White;
        row.Format.Font.Bold = true;
        row.Format.Font.Size = Heading;
        row.Borders.Top.Width = Frame;
        row.Borders.Top.Color = Ink;
        row.Borders.Bottom.Width = Frame;
        row.Borders.Bottom.Color = Ink;
        if (table.Rows.Count > 2)
        {
            table.Rows[table.Rows.Count - 2].KeepWith = 1;
        }

        return row;
    }

    /// <summary>Kasten schließen: Linie unter der letzten Zeile, die letzten Zeilen zusammen, danach Abstand.</summary>
    public static void Close(Section section, Table table, double space = 10)
    {
        if (table.Rows.Count > 0)
        {
            var last = table.Rows[table.Rows.Count - 1];
            last.Borders.Bottom.Width = Frame;
            last.Borders.Bottom.Color = Ink;
            if (DataRows(table) > 3)
            {
                table.Rows[table.Rows.Count - 2].KeepWith = 1;
            }
        }

        Space(section, space);
    }

    /// <summary>Hinweiszeile im Kasten über die volle Breite (z. B. „Keine Positionen“).</summary>
    public static Row Note(Table table, string text)
    {
        var row = table.AddRow();
        FrameRow(row, table.Columns.Count);
        row.Cells[0].MergeRight = table.Columns.Count - 1;
        var p = row.Cells[0].AddParagraph(text);
        p.Format.Alignment = ParagraphAlignment.Left;
        return row;
    }

    /// <summary>
    /// Feldraster im Kasten: graue Titelleiste und Angaben in <paramref name="columns"/> Spalten („Bezeichnung:“ fett und klein über dem Wert),
    /// Spalten durch Linien getrennt. Leere Werte bleiben als Feld zum Ausfüllen stehen, wenn <paramref name="keepEmpty"/>.
    /// </summary>
    public static Table Fields(Section section, string? title, IReadOnlyList<Meta> fields, int columns = 3, bool keepEmpty = false, double? width = null)
    {
        var list = keepEmpty ? fields.ToList() : fields.Where(f => !string.IsNullOrWhiteSpace(f.Value)).ToList();
        var usable = width ?? PdfReport.Usable(section);
        var table = Table(section, [.. Enumerable.Range(0, columns).Select(_ => new Column(string.Empty, usable / columns))]);
        table.TopPadding = Unit.FromPoint(2);
        table.BottomPadding = Unit.FromPoint(2.5);
        if (title is not null)
        {
            TitleBar(table, title).HeadingFormat = false;
        }

        var rows = Math.Max(1, (list.Count + columns - 1) / columns);
        for (var r = 0; r < rows; r++)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Top;
            FrameRow(row, columns, top: title is null && r == 0);
            if (r % 2 == 1)
            {
                row.Shading.Color = Zebra;
            }

            for (var c = 0; c < columns; c++)
            {
                if (c > 0)
                {
                    row.Cells[c].Borders.Left.Width = Frame;
                    row.Cells[c].Borders.Left.Color = Ink;
                }

                var index = (r * columns) + c;
                if (index < list.Count)
                {
                    Field(row.Cells[c], list[index], (usable / columns) - 0.3);
                }
            }
        }

        for (var r = 0; r < table.Rows.Count - 1 && table.Rows.Count <= 8; r++)
        {
            table.Rows[r].KeepWith = table.Rows.Count - 1 - r;
        }

        var last = table.Rows[table.Rows.Count - 1];
        last.Borders.Bottom.Width = Frame;
        last.Borders.Bottom.Color = Ink;
        Space(section, 10);
        return table;
    }

    /// <summary>Feld im Raster: „Bezeichnung:“ fett und klein, Wert darunter (mehrzeilig mit „\n“), hervorgehoben grau hinterlegt und fett.</summary>
    public static void Field(Cell cell, Meta field, double widthCm)
    {
        var caption = cell.AddParagraph(Caption(field.Label));
        caption.Format.Font.Size = Small + 0.5;
        caption.Format.Font.Bold = true;
        caption.Format.SpaceAfter = Unit.FromPoint(0.5);
        var value = cell.AddParagraph();
        value.Format.Font.Size = Body;
        value.Format.SpaceAfter = 0;
        value.Format.Font.Bold = field.Highlight;
        if (field.Highlight)
        {
            value.Format.Shading.Color = Highlight;
        }

        if (string.IsNullOrWhiteSpace(field.Value))
        {
            value.AddText(" ");
            value.Format.LineSpacingRule = LineSpacingRule.Exactly;
            value.Format.LineSpacing = Unit.FromPoint(14);
            return;
        }

        var lines = field.Value.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                value.AddLineBreak();
            }

            value.AddText(PdfReport.Breakable(lines[i], widthCm));
        }
    }

    /// <summary>
    /// Mehrere kleine Tabellen nebeneinander in einem Kasten: graue Titelleiste, je Tabelle ein Titel fett und zentriert, Spaltenkopf
    /// („Vorgang“, „Wert“) fett, Zeilen im Wechsel hellgrau mit Bezeichnung links und Wert rechtsbündig, optional eine fette Summenzeile;
    /// die Tabellen sind durch senkrechte Linien getrennt.
    /// </summary>
    public static Table Panels(Section section, string? title, IReadOnlyList<Panel> panels, double? width = null)
    {
        var usable = width ?? PdfReport.Usable(section);
        var each = usable / panels.Count;
        var columns = new List<Column>();
        foreach (var _ in panels)
        {
            columns.Add(new Column(string.Empty, each * 0.64));
            columns.Add(new Column(string.Empty, each * 0.36, ParagraphAlignment.Right));
        }

        var table = Table(section, columns);
        var count = columns.Count;
        if (title is not null)
        {
            TitleBar(table, title).HeadingFormat = false;
        }

        var caption = table.AddRow();
        FrameRow(caption, count, top: title is null);
        caption.Format.Font.Bold = true;
        caption.Format.Font.Size = Heading + 0.5;
        var head = table.AddRow();
        FrameRow(head, count);
        head.Format.Font.Bold = true;
        head.Format.Font.Size = Heading;
        head.Borders.Bottom.Width = Frame;
        head.Borders.Bottom.Color = Ink;
        var max = panels.Max(p => p.Rows.Count);
        var hasTotal = panels.Any(p => p.Total is not null);
        var rows = new List<Row>();
        for (var r = 0; r < max; r++)
        {
            var row = table.AddRow();
            FrameRow(row, count);
            if (r % 2 == 1)
            {
                row.Shading.Color = Zebra;
            }

            rows.Add(row);
        }

        var total = hasTotal ? table.AddRow() : null;
        if (total is not null)
        {
            FrameRow(total, count);
            total.Format.Font.Bold = true;
            total.Format.Font.Size = Heading;
            total.Borders.Top.Width = Frame;
            total.Borders.Top.Color = Ink;
        }

        for (var p = 0; p < panels.Count; p++)
        {
            var first = p * 2;
            caption.Cells[first].MergeRight = 1;
            caption.Cells[first].AddParagraph(panels[p].Title).Format.Alignment = ParagraphAlignment.Center;
            head.Cells[first].AddParagraph(panels[p].LabelHead).Format.Alignment = ParagraphAlignment.Left;
            head.Cells[first + 1].AddParagraph(panels[p].ValueHead);
            for (var r = 0; r < max; r++)
            {
                if (r < panels[p].Rows.Count)
                {
                    rows[r].Cells[first].AddParagraph(PdfReport.Ellipsis(panels[p].Rows[r].Label, Unit.FromCentimeter(each * 0.64).Point - 8, Font, Body));
                    rows[r].Cells[first + 1].AddParagraph(panels[p].Rows[r].Value);
                }
            }

            if (total is not null && panels[p].Total is { } t)
            {
                total.Cells[first].AddParagraph(t.Label);
                total.Cells[first + 1].AddParagraph(t.Value);
            }

            if (p > 0)
            {
                foreach (var row in table.Rows.Cast<Row>().Skip(title is null ? 0 : 1))
                {
                    row.Cells[first].Borders.Left.Width = Frame;
                    row.Cells[first].Borders.Left.Color = Ink;
                }
            }
        }

        var last = table.Rows[table.Rows.Count - 1];
        last.Borders.Bottom.Width = Frame;
        last.Borders.Bottom.Color = Ink;
        for (var r = 0; r < table.Rows.Count - 1; r++)
        {
            table.Rows[r].KeepWith = table.Rows.Count - 1 - r;
        }

        Space(section, 10);
        return table;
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

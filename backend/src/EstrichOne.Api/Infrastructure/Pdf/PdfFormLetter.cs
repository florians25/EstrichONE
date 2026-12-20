using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>
/// Geschäftsformular nach DIN 5008, Form B, für Schreiben an Externe (Bestellung, Kundenschreiben, Zugangsbriefe) im ERP-Formularstil
/// (<see cref="PdfErp"/>, Formularschrift Liberation Sans) und passend für das Fensterkuvert DIN lang mit Fenster links:
/// <list type="bullet">
/// <item>Briefkopf (0 bis 45 mm): Firmenname fett mit Anschrift und Telefon aus den Stammdaten (ohne Logo, E-Mail und Website), rechts der Belegtitel.</item>
/// <item>Anschriftfeld 85 x 45 mm, 20 mm von links und 45 mm von oben: oben die Zusatz- und Vermerkzone (17,7 mm) mit der Rücksendeangabe in
/// ihrer untersten Zeile, darunter die Anschriftzone (27,3 mm), Text 5 mm eingerückt. Im Fensterbereich steht nichts außer diesen Angaben.</item>
/// <item>Informationsblock ab 125 mm von links auf Höhe des Anschriftfelds als gerahmtes Raster (Bezeichnung links, Wert rechts, Seite x von y).</item>
/// <item>Betreff ab 98,46 mm, linker Rand 25 mm, rechter Rand 20 mm, Falzmarken bei 105 und 210 mm, Lochmarke bei 148,5 mm.</item>
/// <item>Folgeseiten ohne Anschriftfeld mit kompaktem Kopf (Belegtitel und „Seite x von y“), Fußzeile wie alle Formulare (<see cref="PdfErp.Footer"/>).</item>
/// </list>
/// Nach dem Inhalt ruft der Aufrufer <see cref="PdfErp.UseFormFont"/> auf, damit allgemeine Bausteine (Grußformel) die Formularschrift tragen.
/// </summary>
public static class PdfFormLetter
{
    /// <summary>Maße in mm (DIN 5008 Form B, A4).</summary>
    public const double PageWidth = 210;
    public const double Left = 25;
    public const double Right = 20;
    public const double InfoLeft = 125;

    /// <summary>Breite der Bezeichnungsspalte im Informationsblock in mm.</summary>
    private const double LabelWidth = 25;
    public const double WindowLeft = 20;
    public const double WindowTop = 45;
    public const double WindowWidth = 85;
    public const double WindowHeight = 45;
    public const double NoteZone = 17.7;
    public const double AddressZone = 27.3;
    public const double SubjectTop = 98.46;
    private const double FollowTop = 25;

    public static readonly Color Text = PdfReport.Text;

    public static (Document Document, Section Section) Create(string title, string? documentTitle, PdfCompany company, IReadOnlyList<string> recipient,
        string? recipientContact, IReadOnlyList<(string Label, string? Value)> info, string subject, string? project = null, string? barcode = null)
    {
        PdfReport.EnsureFonts();
        var (document, section) = PdfReport.Create(title, title, company);
        PdfErp.Styles(document);
        var setup = section.PageSetup;
        setup.LeftMargin = Unit.FromMillimeter(Left);
        setup.RightMargin = Unit.FromMillimeter(Right);
        setup.HeaderDistance = Unit.FromMillimeter(12);
        setup.TopMargin = Unit.FromMillimeter(FollowTop);
        setup.DifferentFirstPageHeaderFooter = true;
        var usable = (PageWidth - Left - Right) / 10.0;
        section.Headers.FirstPage.Elements.Clear();
        section.Headers.Primary.Elements.Clear();

        var first = section.Headers.FirstPage;
        Brand(first, company);
        if (documentTitle is not null)
        {
            var heading = Frame(first, InfoLeft, 24, PageWidth - Right - InfoLeft, 12).AddParagraph(documentTitle);
            heading.Format.Alignment = ParagraphAlignment.Right;
            heading.Format.Font.Name = PdfErp.Font;
            heading.Format.Font.Size = PdfErp.Title;
            heading.Format.Font.Bold = true;
        }

        Window(first, company, recipient);
        InfoBlock(first, info, recipientContact);
        PdfReport.AddMarks(first);
        FollowHeader(section.Headers.Primary, documentTitle ?? subject, usable);
        PdfReport.AddMarks(section.Headers.Primary);
        PdfErp.Footer(section, company, usable, pageWord: null);

        // Platzhalter bis zum Betreff (98,46 mm): MigraDoc lässt den Abstand vor dem ersten Absatz einer Seite weg, eine feste Zeilenhöhe nicht.
        var spacer = section.AddParagraph();
        spacer.Format.LineSpacingRule = LineSpacingRule.Exactly;
        spacer.Format.LineSpacing = Unit.FromMillimeter(SubjectTop - FollowTop);
        spacer.Format.SpaceBefore = 0;
        spacer.Format.SpaceAfter = 0;
        var subjectLine = section.AddParagraph(subject);
        PdfReport.Subject(subjectLine);
        subjectLine.Format.SpaceBefore = 0;
        var code = company.ShowBarcodes && !string.IsNullOrWhiteSpace(barcode) ? barcode.Trim() : null;
        if (code is not null && PdfBarcode.Width(code, usable * 10) is { } codeWidth)
        {
            ProjectWithBarcode(section, subjectLine, project?.Trim(), code, usable, (codeWidth / 10) + 0.05);
        }
        else if (!string.IsNullOrWhiteSpace(project))
        {
            Project(section, subjectLine, project.Trim(), usable);
        }

        return (document, section);
    }

    /// <summary>
    /// Bauvorhaben unter dem Betreff: kleine Bezeichnung „Bauvorhaben“, darunter Nummer und Bezeichnung groß und fett
    /// (<see cref="PdfErp.ProjectSize"/>), lange Bezeichnungen brechen um. Steht im Textbereich unter dem Betreff, Anschriftfeld und
    /// Informationsblock bleiben unverändert.
    /// </summary>
    private static void Project(Section section, Paragraph subjectLine, string project, double usableCm)
    {
        subjectLine.Format.SpaceAfter = Unit.FromPoint(3);
        var caption = section.AddParagraph("Bauvorhaben");
        caption.Format.Font.Size = 8;
        caption.Format.Font.Bold = true;
        caption.Format.SpaceAfter = Unit.FromPoint(1);
        caption.Format.KeepWithNext = true;
        var text = section.AddParagraph(PdfReport.Breakable(project, usableCm * 9.5 / PdfErp.ProjectSize));
        text.Format.Font.Size = PdfErp.ProjectSize;
        text.Format.Font.Bold = true;
        text.Format.SpaceAfter = Unit.FromMillimeter(5);
        text.Format.KeepWithNext = true;
    }

    /// <summary>
    /// Bauvorhaben unter dem Betreff wie <see cref="Project"/>, rechts daneben der Strichcode (<see cref="PdfBarcode"/>, z. B. Bestell- oder
    /// Bauvorhaben-Nr.); die Bezeichnung bricht vor dem Code um. Ohne Bauvorhaben steht der Code allein rechts unter dem Betreff.
    /// </summary>
    private static void ProjectWithBarcode(Section section, Paragraph subjectLine, string? project, string code, double usableCm, double codeCm)
    {
        subjectLine.Format.SpaceAfter = Unit.FromPoint(3);
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.Rows.LeftIndent = 0;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        table.TopPadding = 0;
        table.BottomPadding = 0;
        var textCm = usableCm - codeCm;
        table.AddColumn(Unit.FromCentimeter(textCm));
        table.AddColumn(Unit.FromCentimeter(codeCm));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        row.BottomPadding = Unit.FromMillimeter(4);
        row.KeepWith = 0;
        if (!string.IsNullOrWhiteSpace(project))
        {
            var caption = row.Cells[0].AddParagraph("Bauvorhaben");
            caption.Format.Font.Size = 8;
            caption.Format.Font.Bold = true;
            caption.Format.SpaceAfter = Unit.FromPoint(1);
            var text = row.Cells[0].AddParagraph(PdfReport.Breakable(project, (textCm - 0.4) * 9.5 / PdfErp.ProjectSize));
            text.Format.Font.Size = PdfErp.ProjectSize;
            text.Format.Font.Bold = true;
            text.Format.RightIndent = Unit.FromCentimeter(0.4);
        }

        PdfBarcode.AddTo(row.Cells[1], code, codeCm);
    }

    /// <summary>Briefkopf links: Firmenname fett, darunter Anschrift und Telefon (ohne Logo, E-Mail und Website).</summary>
    private static void Brand(HeaderFooter header, PdfCompany company)
    {
        var frame = Frame(header, Left, 12, InfoLeft - Left - 5, 30);
        var top = frame.AddParagraph();
        top.Format.SpaceAfter = Unit.FromPoint(2);
        top.AddFormattedText(company.Name, new Font { Name = PdfErp.Font, Size = 14, Bold = true, Color = PdfErp.Ink });
        var phone = company.Phone is null ? null : $"Tel. {company.Phone}";
        foreach (var line in new[] { company.AddressLine, phone }.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            var p = frame.AddParagraph(PdfReport.Ellipsis(line, Unit.FromMillimeter(InfoLeft - Left - 5).Point, PdfErp.Font, 8));
            p.Format.Font.Name = PdfErp.Font;
            p.Format.Font.Size = 8;
            p.Format.SpaceAfter = 0;
        }
    }

    /// <summary>
    /// Anschriftfeld: Zusatz- und Vermerkzone (17,7 mm) mit der Rücksendeangabe in der untersten Zeile, darunter die Anschriftzone (27,3 mm)
    /// mit höchstens sechs Zeilen; Text 5 mm eingerückt.
    /// </summary>
    private static void Window(HeaderFooter header, PdfCompany company, IReadOnlyList<string> recipient)
    {
        const double indent = 5;
        if (company.ShowSenderLine)
        {
            var sender = Frame(header, WindowLeft + indent, WindowTop + NoteZone - 4.2, WindowWidth - indent - 2, 4.2).AddParagraph(PdfReport.Ellipsis(
                string.Join(", ", new[] { company.Name, company.AddressLine }.Where(v => !string.IsNullOrWhiteSpace(v))),
                Unit.FromMillimeter(WindowWidth - indent - 2).Point, PdfErp.Font, 6.5));
            sender.Format.Font.Name = PdfErp.Font;
            sender.Format.Font.Size = 6.5;
            sender.Format.Font.Underline = Underline.Single;
        }

        var address = Frame(header, WindowLeft + indent, WindowTop + NoteZone, WindowWidth - indent - 2, AddressZone);
        foreach (var line in recipient.Where(l => !string.IsNullOrWhiteSpace(l)).Take(6))
        {
            var p = address.AddParagraph(PdfReport.Ellipsis(line, Unit.FromMillimeter(WindowWidth - indent - 2).Point, PdfErp.Font, 10));
            p.Format.Font.Name = PdfErp.Font;
            p.Format.Font.Size = 10;
            p.Format.LineSpacingRule = LineSpacingRule.Exactly;
            p.Format.LineSpacing = Unit.FromPoint(12);
            p.Format.SpaceAfter = 0;
        }
    }

    /// <summary>Informationsblock ab 125 mm auf Höhe des Anschriftfelds: gerahmtes Raster, erste Angabe grau hinterlegt, zuletzt die Seite.</summary>
    private static void InfoBlock(HeaderFooter header, IReadOnlyList<(string Label, string? Value)> info, string? recipientContact)
    {
        var width = PageWidth - Right - InfoLeft;
        var frame = Frame(header, InfoLeft, WindowTop, width, SubjectTop - WindowTop - 4);
        var table = frame.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = Unit.FromPoint(2.5);
        table.RightPadding = Unit.FromPoint(2.5);
        table.TopPadding = Unit.FromPoint(PdfErp.RowPadding);
        table.BottomPadding = Unit.FromPoint(PdfErp.RowPadding);
        table.Format.Font.Name = PdfErp.Font;
        table.Format.Font.Size = 8.5;
        table.AddColumn(Unit.FromMillimeter(LabelWidth));
        table.AddColumn(Unit.FromMillimeter(width - LabelWidth));
        table.Columns[1].Format.Alignment = ParagraphAlignment.Right;
        var rows = info.Where(i => !string.IsNullOrWhiteSpace(i.Value)).Select(i => (i.Label, i.Value!)).ToList();
        foreach (var (label, value) in rows)
        {
            var row = table.AddRow();
            PdfErp.FrameRow(row, 2, table.Rows.Count == 1);
            row.Borders.Bottom.Width = PdfErp.Hair;
            row.Borders.Bottom.Color = PdfErp.Ink;
            row.Cells[0].AddParagraph(label.Length == 0 ? string.Empty : label + ":");
            row.Cells[1].AddParagraph(PdfReport.Ellipsis(value, Unit.FromMillimeter(width - LabelWidth).Point - 6, PdfErp.Font, 8.5, bold: table.Rows.Count == 1));
            if (table.Rows.Count == 1)
            {
                row.Shading.Color = PdfErp.Highlight;
                row.Format.Font.Bold = true;
            }
        }

        // Erreichbarkeit beim Empfänger (Telefon, E-Mail) über die volle Breite, damit lange Adressen nicht gekürzt werden.
        var contact = (recipientContact ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var (line, index) in contact.Select((l, i) => (l, i)))
        {
            var row = table.AddRow();
            PdfErp.FrameRow(row, 2, false);
            if (index == contact.Length - 1)
            {
                row.Borders.Bottom.Width = PdfErp.Hair;
                row.Borders.Bottom.Color = PdfErp.Ink;
            }

            row.Cells[0].MergeRight = 1;
            var p = row.Cells[0].AddParagraph();
            p.Format.Alignment = ParagraphAlignment.Left;
            var prefix = index == 0 ? "Empfänger: " : string.Empty;
            p.AddText(prefix + PdfReport.Ellipsis(line, Unit.FromMillimeter(width).Point - 6 - (index == 0 ? 45 : 0), PdfErp.Font, 8.5));
        }

        var pages = table.AddRow();
        PdfErp.FrameRow(pages, 2, table.Rows.Count == 1);
        pages.Borders.Bottom.Width = PdfErp.Frame;
        pages.Borders.Bottom.Color = PdfErp.Ink;
        pages.Cells[0].AddParagraph("Seite:");
        var number = pages.Cells[1].AddParagraph();
        number.AddPageField();
        number.AddText(" von ");
        number.AddNumPagesField();
    }

    /// <summary>Kompakter Kopf der Folgeseiten: Belegtitel links fett, „Seite x von y“ rechts, Linie darunter.</summary>
    private static void FollowHeader(HeaderFooter header, string title, double usable)
    {
        var table = header.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        table.Format.Font.Name = PdfErp.Font;
        table.AddColumn(Unit.FromCentimeter(usable * 0.7));
        table.AddColumn(Unit.FromCentimeter(usable * 0.3));
        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Bottom;
        row.BottomPadding = Unit.FromPoint(2.5);
        row.Borders.Bottom.Width = PdfErp.Frame;
        row.Borders.Bottom.Color = PdfErp.Ink;
        var left = row.Cells[0].AddParagraph(PdfReport.Ellipsis(title, Unit.FromCentimeter(usable * 0.7).Point - 4, PdfErp.Font, 10, bold: true));
        left.Format.Font.Size = 10;
        left.Format.Font.Bold = true;
        var pages = row.Cells[1].AddParagraph();
        pages.Format.Alignment = ParagraphAlignment.Right;
        pages.Format.Font.Size = PdfErp.Body;
        PdfErp.AddPages(pages);
    }

    /// <summary>Anrede und ein kurzer Satz, wie im Geschäftsbrief.</summary>
    public static void AddOpening(Section section, string salutation, string? sentence)
    {
        section.AddParagraph(salutation).Format.SpaceAfter = Unit.FromMillimeter(3);
        if (!string.IsNullOrWhiteSpace(sentence))
        {
            section.AddParagraph(sentence).Format.SpaceAfter = Unit.FromMillimeter(5);
        }
    }

    /// <summary>Positionstabelle: Kopf mit Linien oben und unten, Zeilen in Schreibmaschinenschrift (gemeinsamer Tabellenstil); Breiten in mm.</summary>
    public static Table AddPositions(Section section, params (string Title, double Width, ParagraphAlignment Align)[] columns) =>
        PdfReport.AddTable(section, [.. columns.Select(c => (c.Title, c.Width / 10.0, c.Align))]);

    private static TextFrame Frame(HeaderFooter header, double left, double top, double width, double height)
    {
        var frame = header.AddTextFrame();
        frame.RelativeHorizontal = RelativeHorizontal.Page;
        frame.RelativeVertical = RelativeVertical.Page;
        frame.Left = Unit.FromMillimeter(left);
        frame.Top = Unit.FromMillimeter(top);
        frame.Width = Unit.FromMillimeter(width);
        frame.Height = Unit.FromMillimeter(height);
        frame.WrapFormat.Style = WrapStyle.None;
        return frame;
    }
}

using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>
/// Geschäftsformular nach DIN 5008 (Form B) für Belege an Geschäftspartner (Bestellung, Materialliste, Schreiben): Firmenlogo rechts oben,
/// Belegtitel mit Linie darunter, Rücksendeangabe über dem Anschriftfeld (Fenster 20 mm von links, 45 mm von oben, 85 × 45 mm),
/// Kontaktzeile des Empfängers unter dem Fenster, rechts der Informationsblock (Bezeichnung klein über dem Wert), Falz- und
/// Lochmarken, Betreff fett ab etwa 98 mm. Folgeseiten mit schmaler Kopfzeile; Fußzeile mit Firmendaten in Spalten und Seitenzahl.
/// </summary>
public static class PdfFormLetter
{
    private const double PageWidth = 210;
    private const double Left = 25;
    private const double Right = 20;

    public static readonly Color Text = PdfReport.Text;

    public static (Document Document, Section Section) Create(string title, string? documentTitle, PdfCompany company, IReadOnlyList<string> recipient,
        string? recipientContact, IReadOnlyList<(string Label, string? Value)> info, string subject)
    {
        PdfReport.EnsureFonts();
        var (document, section) = PdfReport.Create(title, title, company);
        var accent = PdfReport.Accent(company);
        var setup = section.PageSetup;
        setup.LeftMargin = Unit.FromMillimeter(Left);
        setup.RightMargin = Unit.FromMillimeter(Right);
        setup.TopMargin = Unit.FromMillimeter(27);
        setup.BottomMargin = Unit.FromMillimeter(30);
        setup.HeaderDistance = Unit.FromMillimeter(10);
        setup.FooterDistance = Unit.FromMillimeter(8);
        setup.DifferentFirstPageHeaderFooter = true;
        var usable = (PageWidth - Left - Right) / 10.0;

        // Kopf (Logo rechts oben, Folgeseiten schmal) und Fußzeile wie bei allen Ausdrucken.
        PdfReport.Decorate(section, company, documentTitle ?? title, usable, 1.6);

        foreach (var y in new[] { 105.0, 148.5, 210.0 })
        {
            var mark = Frame(section, 4, y, y == 148.5 ? 7 : 5, 0.5);
            mark.LineFormat.Width = 0.4;
            mark.LineFormat.Color = PdfReport.Muted;
        }

        // Belegtitel rechts, mit Linie darunter (Briefe ohne Belegtitel).
        if (documentTitle is not null)
        {
            var titleFrame = Frame(section, 125, 31, PageWidth - Right - 125, 10);
            var heading = titleFrame.AddParagraph(documentTitle);
            heading.Format.Font.Size = 15;
            heading.Format.Font.Bold = true;
            heading.Format.Borders.Bottom.Width = 1;
            heading.Format.Borders.Bottom.Color = accent;
            heading.Format.Borders.DistanceFromBottom = Unit.FromPoint(3);
        }

        // Anschriftfeld mit Rücksendeangabe (unterstrichen) und Empfänger.
        var address = Frame(section, 20, 45, 85, 45);
        var sender = address.AddParagraph(string.Join(", ", new[] { company.Name, company.AddressLine }.Where(v => !string.IsNullOrWhiteSpace(v))));
        sender.Format.Font.Size = 7;
        sender.Format.Font.Color = PdfReport.Muted;
        sender.Format.Borders.Bottom.Width = 0.4;
        sender.Format.Borders.Bottom.Color = PdfReport.Muted;
        sender.Format.Borders.DistanceFromBottom = Unit.FromPoint(1);
        sender.Format.SpaceAfter = Unit.FromMillimeter(4);
        foreach (var line in recipient.Where(l => !string.IsNullOrWhiteSpace(l)).Take(6))
        {
            address.AddParagraph(line).Format.Font.Size = 10;
        }

        if (!string.IsNullOrWhiteSpace(recipientContact))
        {
            var contact = Frame(section, 20, 91, 85, 5).AddParagraph(recipientContact);
            contact.Format.Font.Size = 8;
            contact.Format.Font.Color = PdfReport.Muted;
        }

        // Informationsblock: Bezeichnung klein und fett, Wert darunter.
        var block = Frame(section, 125, 43, PageWidth - Right - 125, 56);
        foreach (var (label, value) in info.Where(i => !string.IsNullOrWhiteSpace(i.Value)))
        {
            var caption = block.AddParagraph(label);
            caption.Format.Font.Size = 7;
            caption.Format.Font.Bold = true;
            caption.Format.Font.Color = PdfReport.Muted;
            caption.Format.SpaceAfter = 0;
            var text = block.AddParagraph(value!);
            text.Format.Font.Size = 9.5;
            text.Format.SpaceAfter = Unit.FromPoint(3.5);
        }

        var subjectLine = section.AddParagraph(subject);
        subjectLine.Format.SpaceBefore = Unit.FromMillimeter(73);
        subjectLine.Format.Font.Bold = true;
        subjectLine.Format.Font.Size = 11.5;
        subjectLine.Format.SpaceAfter = Unit.FromMillimeter(7);
        return (document, section);
    }

    /// <summary>Hinweiskasten mit Rahmen und fetter Überschrift (z. B. „Wichtiger Hinweis“).</summary>
    public static void AddNotice(Section section, string title, IEnumerable<string> lines)
    {
        var table = section.AddTable();
        table.Borders.Width = 0.75;
        table.Borders.Color = Text;
        table.AddColumn(Unit.FromMillimeter(PageWidth - Left - Right));
        var titleRow = table.AddRow();
        titleRow.TopPadding = Unit.FromPoint(4);
        titleRow.BottomPadding = Unit.FromPoint(4);
        titleRow.Cells[0].AddParagraph(title).Format.Font.Bold = true;
        var body = table.AddRow();
        body.TopPadding = Unit.FromPoint(4);
        body.BottomPadding = Unit.FromPoint(4);
        foreach (var line in lines.Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            body.Cells[0].AddParagraph(line);
        }

        table.Rows.LeftIndent = 0;
        table.LeftPadding = Unit.FromPoint(5);
        table.RightPadding = Unit.FromPoint(5);
    }

    /// <summary>Positionstabelle: Kopf mit Linien oben und unten, Zeilen mit feiner Linie (gemeinsamer Tabellenstil); Breiten in mm.</summary>
    public static Table AddPositions(Section section, params (string Title, double Width, ParagraphAlignment Align)[] columns) =>
        PdfReport.AddTable(section, [.. columns.Select(c => (c.Title, c.Width / 10.0, c.Align))]);

    private static TextFrame Frame(Section section, double left, double top, double width, double height)
    {
        var frame = section.AddTextFrame();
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

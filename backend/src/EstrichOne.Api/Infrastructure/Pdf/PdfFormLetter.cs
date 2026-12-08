using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes;
using MigraDoc.DocumentObjectModel.Tables;

namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>
/// Geschäftsformular nach DIN 5008 (Form B) für Belege an Geschäftspartner (Bestellung, Materialliste, Schreiben) im Stil eines ERP-Belegs:
/// Firmenlogo links oben mit Linie über die Satzbreite, rechts der Belegtitel groß und fett und darunter der Informationsblock (Bezeichnung klein
/// serifenlos, Wert in Schreibmaschinenschrift), links die Rücksendeangabe mit Linie und die Anschrift in Schreibmaschinenschrift (Anschriftfeld
/// 45 mm von oben), Betreff fett ab etwa 98 mm, Falz- und Lochmarken. Folgeseiten mit Belegtitel im Kopf; Fußzeile mit Firmendaten und Seitenzahl.
/// </summary>
public static class PdfFormLetter
{
    private const double PageWidth = 210;
    private const double Left = 25;
    private const double Right = 20;
    private const double InfoLeft = 125;

    public static readonly Color Text = PdfReport.Text;

    public static (Document Document, Section Section) Create(string title, string? documentTitle, PdfCompany company, IReadOnlyList<string> recipient,
        string? recipientContact, IReadOnlyList<(string Label, string? Value)> info, string subject)
    {
        PdfReport.EnsureFonts();
        var (document, section) = PdfReport.Create(title, title, company);
        var setup = section.PageSetup;
        setup.LeftMargin = Unit.FromMillimeter(Left);
        setup.RightMargin = Unit.FromMillimeter(Right);
        setup.BottomMargin = Unit.FromMillimeter(29);
        var usable = (PageWidth - Left - Right) / 10.0;

        // Kopf (Logo links oben, Linie, Folgeseiten mit Belegtitel), Falz- und Lochmarken sowie Fußzeile wie bei allen Ausdrucken.
        PdfReport.Decorate(section, company, documentTitle ?? title, usable, 1.25);

        // Belegtitel rechts (Briefe ohne Belegtitel).
        if (documentTitle is not null)
        {
            PdfReport.Title(Frame(section, InfoLeft, 31, PageWidth - Right - InfoLeft, 9).AddParagraph(documentTitle));
        }

        // Anschriftfeld: Rücksendeangabe klein mit Linie darunter, Anschrift in Schreibmaschinenschrift.
        var address = Frame(section, Left, 45, 80, 45);
        // Absenderzeile (abschaltbar, Einstellungen, PDF-Layout); ohne sie beginnt die Anschrift an derselben Stelle.
        var sender = address.AddParagraph(company.ShowSenderLine
            ? string.Join(", ", new[] { company.Name, company.AddressLine }.Where(v => !string.IsNullOrWhiteSpace(v)))
            : string.Empty);
        sender.Format.Font.Name = PdfReport.Font;
        sender.Format.Font.Size = 6.5;
        sender.Format.Font.Color = PdfReport.Muted;
        sender.Format.LineSpacingRule = LineSpacingRule.Single;
        if (company.ShowSenderLine)
        {
            sender.Format.Borders.Bottom.Width = 0.5;
            sender.Format.Borders.Bottom.Color = PdfReport.Muted;
            sender.Format.Borders.DistanceFromBottom = Unit.FromPoint(2);
        }

        sender.Format.SpaceAfter = Unit.FromMillimeter(4);
        foreach (var line in recipient.Where(l => !string.IsNullOrWhiteSpace(l)).Take(6))
        {
            var p = address.AddParagraph(line);
            p.Format.Font.Size = 10;
            p.Format.SpaceAfter = 0;
        }

        // Kontakt des Empfängers klein unter der Anschrift (eine Angabe je Zeile).
        foreach (var (line, index) in (recipientContact ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select((l, i) => (l, i)))
        {
            var contact = address.AddParagraph(line);
            contact.Format.Font.Size = 8;
            contact.Format.Font.Color = PdfReport.Muted;
            contact.Format.SpaceAfter = 0;
            contact.Format.SpaceBefore = index == 0 ? Unit.FromMillimeter(2) : 0;
        }

        // Informationsblock: Bezeichnung klein und fett, Wert darunter.
        var block = Frame(section, InfoLeft, documentTitle is null ? 45 : 40, PageWidth - Right - InfoLeft, 56);
        foreach (var (label, value) in info.Where(i => !string.IsNullOrWhiteSpace(i.Value)))
        {
            PdfReport.Info(block.AddParagraph(), block.AddParagraph(), label, value!);
        }

        var subjectLine = section.AddParagraph(subject);
        PdfReport.Subject(subjectLine);
        subjectLine.Format.SpaceBefore = Unit.FromMillimeter(68);
        return (document, section);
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

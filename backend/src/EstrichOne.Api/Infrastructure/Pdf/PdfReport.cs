using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace EstrichOne.Api.Infrastructure.Pdf;

/// <summary>Firmendaten für Kopf- und Fußzeile (aus dem Organisationsmodul übergeben).</summary>
public sealed record PdfCompany(string Name, string? Street, string? PostalCode, string? City, string? Phone, string? Email, string? Website)
{
    /// <summary>Firmenlogo aus den Einstellungen (vorbereitet, PNG). Ohne Logo steht der Firmenname als Text im Kopf, nie ein anderes Logo.</summary>
    public PdfImage? Logo { get; init; }

    /// <summary>Hinweis „Erstellt mit EstrichONE“ als kleiner Text in der Fußzeile (kein Logo).</summary>
    public bool ShowEstrichOneLogo { get; init; }

    /// <summary>Akzentfarbe (#RRGGBB) für den Firmennamen im Kopf, wenn kein Logo hinterlegt ist.</summary>
    public string? AccentColor { get; init; }

    /// <summary>Zusätzliche Zeile in der Fußzeile (z. B. Bankverbindung, Registergericht).</summary>
    public string? FooterText { get; init; }

    /// <summary>Firmenlogo auf Seite 1 rechts statt links.</summary>
    public bool LogoRight { get; init; }

    /// <summary>Absenderzeile über der Anschrift (Briefe, Bestellungen).</summary>
    public bool ShowSenderLine { get; init; } = true;

    public string? Fax { get; init; }

    public string? VatId { get; init; }

    public string? TaxNumber { get; init; }

    public string? BankName { get; init; }

    public string? Iban { get; init; }

    public string? Bic { get; init; }

    /// <summary>Handelsregister (Registergericht und Nummer) für die Fußzeile der Formulare.</summary>
    public string? Register { get; init; }

    /// <summary>Geschäftsführung für die Fußzeile der Formulare.</summary>
    public string? ManagingDirectors { get; init; }

    public string AddressLine => string.Join(", ", new[] { Street, string.Join(' ', new[] { PostalCode, City }.Where(v => !string.IsNullOrWhiteSpace(v))) }
        .Where(v => !string.IsNullOrWhiteSpace(v)));

    public string ContactLine => string.Join(", ", new[] { Phone is null ? null : $"Tel. {Phone}", Email, Website }.Where(v => !string.IsNullOrWhiteSpace(v)));
}

/// <summary>Unterschriftsfeld am Belegende: Überschrift über einer Linie, Feld (gestrichelt mit „Firmenstempel“ oder leer) und Zeile darunter.</summary>
/// <param name="Heading">Überschrift, z. B. „Für Estrichbau Beispiel GmbH“.</param>
/// <param name="Caption">Kleine Zeile unter dem Feld, z. B. „Ort, Datum, Name, Unterschrift“.</param>
/// <param name="Stamp">Gestrichelter Kasten mit „Firmenstempel“.</param>
/// <param name="Image">Erfasste Unterschrift (PNG), wird im Feld gezeigt.</param>
/// <param name="Note">Zusätzliche Zeile unter der Bezeichnung, z. B. „unterschrieben 04.12.2026, 10:15“.</param>
public sealed record PdfSignature(string Heading, string Caption, bool Stamp = false, byte[]? Image = null, string? Note = null);

/// <summary>
/// Gemeinsames Layout aller PDF-Ausdrucke (MigraDoc, MIT) im Stil eines ERP-Belegs: Firmenlogo links oben mit durchgehender Linie darunter,
/// Belegtitel groß und kräftig rechts mit Informationsblock (Bezeichnung klein, Wert darunter oder daneben), Positionstabellen mit
/// Linie über und unter dem Kopf und am Ende, Falz- und Lochmarken im Hochformat, schlichte Fußzeile mit Firmendaten und „Seite x von y“.
/// Schrift: zentral <see cref="Font"/> (IBM Plex Sans, eingebettet, SIL OFL 1.1) für alle Ausdrucke; <see cref="Mono"/> (IBM Plex Mono, dieselbe
/// Familie) nur für Formulare, die ausdrücklich Schreibmaschinenoptik brauchen.
/// </summary>
public static class PdfReport
{
    /// <summary>Hausschrift aller Ausdrucke (Titel, Text, Werte, Tabellen, Fußzeile); Ziffern gleich breit, Zahlenspalten stehen sauber untereinander.</summary>
    public const string Font = "IBM Plex Sans";

    /// <summary>Gleich breite Schrift derselben Familie, nur für Formulare in Schreibmaschinenoptik (Materialliste, Kommissionierliste).</summary>
    public const string Mono = "IBM Plex Mono";

    public static readonly Color Brand = Color.FromRgb(0x0B, 0x2D, 0x5B);
    public static readonly Color Muted = Color.FromRgb(0x5A, 0x60, 0x68);
    public static readonly Color Line = Color.FromRgb(0xD3, 0xD7, 0xDC);
    public static readonly Color Shade = Color.FromRgb(0xF1, 0xF2, 0xF3);

    /// <summary>Textfarbe aller Ausdrucke (fast schwarz, auch für die Linien des Belegs).</summary>
    public static readonly Color Text = Color.FromRgb(0x12, 0x14, 0x16);
    public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Kennzeichen der Positionstabellen (Schlusslinie unter der letzten Zeile beim Rendern).</summary>
    private const string PositionsTag = "eo-positions";

    private const double HeaderDistance = 1.0;
    private const double HeaderHeight = 1.5;
    private const double LandscapeHeaderHeight = 1.2;

    private static readonly Lock FontLock = new();

    static PdfReport() => EnsureFonts();

    public static void EnsureFonts()
    {
        lock (FontLock)
        {
            if (GlobalFontSettings.FontResolver is not EmbeddedFontResolver)
            {
                GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            }
        }
    }

    public static Color Accent(PdfCompany company) =>
        company.AccentColor is { Length: 7 } c && c[0] == '#' && uint.TryParse(c[1..], System.Globalization.NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)
            ? Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
            : Brand;

    /// <summary>Neues Dokument mit Stilen und einem Abschnitt (A4 hoch oder quer, Plantafel auch A3 quer) inkl. Kopf-/Fußzeile.</summary>
    public static (Document Document, Section Section) Create(string title, string subject, PdfCompany company, bool landscape = false, bool a3 = false)
    {
        var document = new Document();
        document.Info.Title = title;
        document.Info.Subject = subject;
        document.Info.Author = company.Name;

        // Eine Schrift für Text, Werte und Überschriften; Hierarchie über Größe, Schnitt und Grauwert, keine Farbflächen.
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = Font;
        normal.Font.Size = 9;
        normal.Font.Color = Text;
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(2);
        normal.ParagraphFormat.LineSpacingRule = LineSpacingRule.Multiple;
        // IBM Plex hat mit 1,3 Geviert einen großzügigen Zeilenabstand; einfacher Abstand entspricht dem bisherigen Satzbild.
        normal.ParagraphFormat.LineSpacing = 1.0;
        var h1 = document.Styles[StyleNames.Heading1]!;
        h1.Font.Name = Font;
        h1.Font.Size = 10.5;
        h1.Font.Bold = true;
        h1.Font.Color = Text;
        h1.ParagraphFormat.SpaceBefore = Unit.FromPoint(10);
        h1.ParagraphFormat.SpaceAfter = Unit.FromPoint(6);
        h1.ParagraphFormat.KeepWithNext = true;
        h1.ParagraphFormat.OutlineLevel = OutlineLevel.Level1;
        h1.ParagraphFormat.Borders.Bottom.Width = 0.5;
        h1.ParagraphFormat.Borders.Bottom.Color = Text;
        h1.ParagraphFormat.Borders.DistanceFromBottom = Unit.FromPoint(2);
        var h2 = document.Styles[StyleNames.Heading2]!;
        h2.Font.Name = Font;
        h2.Font.Size = 9;
        h2.Font.Bold = true;
        h2.Font.Color = Text;
        h2.ParagraphFormat.SpaceBefore = Unit.FromPoint(10);
        h2.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);
        h2.ParagraphFormat.KeepWithNext = true;
        h2.ParagraphFormat.OutlineLevel = OutlineLevel.Level2;
        h2.ParagraphFormat.Borders.Bottom.Visible = false;
        var muted = document.Styles.AddStyle("Muted", StyleNames.Normal);
        muted.Font.Color = Muted;
        muted.Font.Size = 8;
        var small = document.Styles.AddStyle("Small", StyleNames.Normal);
        small.Font.Size = 8;
        var label = document.Styles.AddStyle("Label", StyleNames.Normal);
        label.Font.Name = Font;
        label.Font.Size = 7.5;
        label.Font.Bold = true;
        label.ParagraphFormat.SpaceAfter = 0;
        label.ParagraphFormat.LineSpacingRule = LineSpacingRule.Single;

        var section = document.AddSection();
        var setup = section.PageSetup;
        setup.PageFormat = a3 ? PageFormat.A3 : PageFormat.A4;
        setup.Orientation = landscape ? Orientation.Landscape : Orientation.Portrait;
        // Querformat (Planungslisten, Stundenzettel): flacherer Kopf und Fuß, damit Tabellen auf eine Seite passen.
        setup.TopMargin = Unit.FromCentimeter(HeaderDistance + (landscape ? LandscapeHeaderHeight + 0.4 : HeaderHeight + 0.5));
        // Unten Platz für die Fußzeile im Briefbogenstil (Linie, Überschriften, bis zu vier Zeilen).
        setup.BottomMargin = Unit.FromCentimeter(landscape ? 2.2 : 2.8);
        setup.LeftMargin = Unit.FromCentimeter(landscape ? 1.5 : 2.5);
        setup.RightMargin = Unit.FromCentimeter(landscape ? 1.5 : 2.0);
        setup.HeaderDistance = Unit.FromCentimeter(HeaderDistance);
        setup.FooterDistance = Unit.FromCentimeter(landscape ? 0.5 : 0.7);
        Decorate(section, company, title, Usable(section), 1.25);
        return (document, section);
    }

    /// <summary>Nutzbare Breite des Abschnitts in cm (A4 oder A3, hoch oder quer, abzüglich der Ränder).</summary>
    public static double Usable(Section section) =>
        PageSize(section).Width - section.PageSetup.LeftMargin.Centimeter - section.PageSetup.RightMargin.Centimeter;

    /// <summary>Seitengröße in cm nach Format (A4, A3) und Ausrichtung.</summary>
    public static (double Width, double Height) PageSize(Section section)
    {
        var (shorter, longer) = section.PageSetup.PageFormat == PageFormat.A3 ? (29.7, 42.0) : (21.0, 29.7);
        return section.PageSetup.Orientation == Orientation.Landscape ? (longer, shorter) : (shorter, longer);
    }

    /// <summary>
    /// Kopf- und Fußzeilen aller Ausdrucke: auf Seite 1 das Firmenlogo links oben (ohne Logo der Firmenname als Text) mit durchgehender Linie
    /// darunter; Folgeseiten ohne Logo mit ruhiger Kopfzeile (Belegtitel links, „Seite x von y“ rechts, feine Linie auf derselben Höhe); im
    /// Hochformat Falz- und Lochmarken; Fußzeile mit Firmendaten in Spalten, auf Seite 1 mit „Seite x von y“. Breiten in cm.
    /// </summary>
    public static void Decorate(Section section, PdfCompany company, string documentTitle, double usable, double logoHeight)
    {
        section.PageSetup.DifferentFirstPageHeaderFooter = true;
        section.Headers.FirstPage.Elements.Clear();
        section.Headers.Primary.Elements.Clear();
        var height = section.PageSetup.Orientation == Orientation.Landscape ? LandscapeHeaderHeight : HeaderHeight;
        AddHeader(section.Headers.FirstPage, company, null, usable, logoHeight, height);
        AddHeader(section.Headers.Primary, company, documentTitle, usable, logoHeight, height);
        if (section.PageSetup.Orientation != Orientation.Landscape)
        {
            AddMarks(section.Headers.FirstPage);
            AddMarks(section.Headers.Primary);
        }

        section.Footers.Primary.Elements.Clear();
        section.Footers.FirstPage.Elements.Clear();
        Letterhead(section.Footers.FirstPage, company, usable, "Seite");
        Letterhead(section.Footers.Primary, company, usable, null);
    }

    /// <summary>
    /// Kopf und Fuß im Stil eines ERP-Lieferscheins (Hochformat, z. B. Bauakte). Seite 1: links Firmenlogo oder Firmenname, rechts der
    /// Dokumenttitel und darunter Nummer, Datum und „Seite x von y“ mit fester Bezeichnungsbreite, darunter eine durchgehende Linie. Folgeseiten
    /// ohne Logo mit ruhiger Kopfzeile: links Dokumenttitel und die erste Angabe (Nummer), rechts die übrigen Angaben und „Seite x von y“ an
    /// derselben Stelle wie auf Seite 1, darunter eine feine Linie. Fußzeile mit Firmendaten in bis zu vier Spalten. Schriftgrößen: Titel 15 pt,
    /// Werte 8,5 pt, Bezeichnungen 7,5 pt (grau).
    /// </summary>
    public static void DecorateSheet(Section section, PdfCompany company, string title, IReadOnlyList<(string Label, string Value)> info)
    {
        var usable = Usable(section);
        var setup = section.PageSetup;
        setup.DifferentFirstPageHeaderFooter = true;
        setup.TopMargin = Unit.FromCentimeter(HeaderDistance + 2.8);
        section.Headers.FirstPage.Elements.Clear();
        section.Headers.Primary.Elements.Clear();
        section.Footers.FirstPage.Elements.Clear();
        section.Footers.Primary.Elements.Clear();

        SheetFirstHeader(section.Headers.FirstPage, company, title, info, usable);
        SheetFollowHeader(section.Headers.Primary, company.LogoRight, title, info, usable);
        AddMarks(section.Headers.FirstPage);
        AddMarks(section.Headers.Primary);
        // Nur die drei Schriftgrößen des Berichts: Fußzeile in 7,5 pt wie die Bezeichnungen.
        Letterhead(section.Footers.FirstPage, company, usable, null, size: 7.5);
        Letterhead(section.Footers.Primary, company, usable, null, size: 7.5);
    }

    private const double SheetLabelWidth = 2.6;
    private const double SheetValueWidth = 3.4;

    /// <summary>Spalten des Kopfes: freie Spalte (Logo, Titel), Bezeichnung und Wert; mit Logo rechts steht der Informationsblock links.</summary>
    private readonly record struct SheetColumns(int Free, int Label, int Value)
    {
        public static SheetColumns For(bool logoRight) => logoRight ? new(2, 0, 1) : new(0, 1, 2);
    }

    /// <summary>Informationsblock: Tabelle mit freier Spalte und Bezeichnung und Wert (feste Breiten); die freie Spalte steht auf der Seite des Logos.</summary>
    private static Table SheetTable(HeaderFooter header, double usable, bool logoRight)
    {
        var table = header.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        table.TopPadding = Unit.FromPoint(0.5);
        table.BottomPadding = Unit.FromPoint(0.5);
        var free = usable - SheetLabelWidth - SheetValueWidth;
        foreach (var width in logoRight ? new[] { SheetLabelWidth, SheetValueWidth, free } : [free, SheetLabelWidth, SheetValueWidth])
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        return table;
    }

    /// <summary>Zeile des Informationsblocks; ohne Wert bei „Seite“ die laufende Seitenzahl.</summary>
    private static Row SheetInfo(Table table, SheetColumns at, string label, string value)
    {
        var row = table.AddRow();
        var caption = row.Cells[at.Label].AddParagraph(label);
        caption.Format.Font.Name = Font;
        caption.Format.Font.Size = 7.5;
        caption.Format.Font.Color = Muted;
        caption.Format.SpaceAfter = 0;
        caption.Format.LineSpacingRule = LineSpacingRule.Single;
        row.Cells[at.Label].VerticalAlignment = VerticalAlignment.Center;
        var text = row.Cells[at.Value].AddParagraph();
        text.Format.Font.Size = 8.5;
        text.Format.SpaceAfter = 0;
        text.Format.LineSpacingRule = LineSpacingRule.Single;
        if (label == "Seite" && value.Length == 0)
        {
            text.AddPageField();
            text.AddText(" von ");
            text.AddNumPagesField();
        }
        else
        {
            text.AddText(value);
        }

        return row;
    }

    /// <summary>Linie unter dem Kopf über die ganze Breite (an der letzten Zeile).</summary>
    private static void SheetRule(Table table, double width)
    {
        var last = table.Rows[table.Rows.Count - 1];
        last.BottomPadding = Unit.FromPoint(4);
        for (var c = 0; c < table.Columns.Count; c++)
        {
            last.Cells[c].Borders.Bottom.Width = width;
            last.Cells[c].Borders.Bottom.Color = Text;
        }
    }

    /// <summary>
    /// Kopf von Seite 1: Logo über die ganze Höhe (unten bündig), daneben Titel und Informationsblock mit Seitenzahl. Standard: Logo links,
    /// Block rechts; mit „Logo rechts“ (Briefbogen) umgekehrt.
    /// </summary>
    private static void SheetFirstHeader(HeaderFooter header, PdfCompany company, string title, IReadOnlyList<(string Label, string Value)> info, double usable)
    {
        var at = SheetColumns.For(company.LogoRight);
        var table = SheetTable(header, usable, company.LogoRight);
        var titleRow = table.AddRow();
        titleRow.BottomPadding = Unit.FromPoint(3);
        var heading = titleRow.Cells[at.Label].AddParagraph(title);
        titleRow.Cells[at.Label].MergeRight = 1;
        heading.Format.Font.Name = Font;
        heading.Format.Font.Size = SheetTitle;
        heading.Format.Font.Bold = true;
        heading.Format.SpaceAfter = 0;
        heading.Format.LineSpacingRule = LineSpacingRule.Single;

        var lines = info.Append(("Seite", string.Empty)).ToList();
        foreach (var (label, value) in lines)
        {
            SheetInfo(table, at, label, value);
        }

        // Firmenlogo über die ganze Höhe, unten bündig; die Spalte hält Abstand zum Informationsblock.
        var brand = titleRow.Cells[at.Free];
        brand.MergeDown = lines.Count;
        brand.VerticalAlignment = VerticalAlignment.Bottom;
        var logo = brand.AddParagraph();
        logo.Format.SpaceAfter = 0;
        logo.Format.Alignment = company.LogoRight ? ParagraphAlignment.Right : ParagraphAlignment.Left;
        var room = usable - SheetLabelWidth - SheetValueWidth - 0.5;
        if (company.Logo is { } image)
        {
            PdfImages.Add(logo, image, Math.Min(6.0, room), 1.25);
        }
        else
        {
            logo.AddFormattedText(Breakable(company.Name, room), new Font { Name = Font, Size = SheetTitle, Bold = true, Color = Accent(company) });
        }

        SheetRule(table, 0.6);
        brand.Borders.Bottom.Width = 0.6;
        brand.Borders.Bottom.Color = Text;
    }

    /// <summary>
    /// Kopf der Folgeseiten ohne Logo: links der Dokumenttitel kräftig (15 pt wie auf Seite 1), rechts der Informationsblock mit „Seite x von y“ an derselben Stelle wie auf
    /// Seite 1, darunter eine feine Linie auf derselben Höhe wie auf Seite 1 (oben eine leere Zeile anstelle des großen Titels).
    /// </summary>
    private static void SheetFollowHeader(HeaderFooter header, bool logoRight, string title, IReadOnlyList<(string Label, string Value)> info, double usable)
    {
        var at = SheetColumns.For(logoRight);
        var table = SheetTable(header, usable, logoRight);
        var spacer = table.AddRow();
        spacer.Height = Unit.FromPoint(FirstTitleRow);
        spacer.HeightRule = RowHeightRule.Exactly;
        foreach (var (label, value) in info.Append(("Seite", string.Empty)))
        {
            SheetInfo(table, at, label, value);
        }

        var left = table.Rows[1].Cells[at.Free];
        left.MergeDown = table.Rows.Count - 2;
        left.VerticalAlignment = VerticalAlignment.Bottom;
        var heading = left.AddParagraph(Breakable(title, usable - SheetLabelWidth - SheetValueWidth - 0.5));
        heading.Format.Font.Name = Font;
        heading.Format.Font.Size = SheetTitle;
        heading.Format.Font.Bold = true;
        heading.Format.SpaceAfter = Unit.FromPoint(1);
        heading.Format.Alignment = logoRight ? ParagraphAlignment.Right : ParagraphAlignment.Left;
        heading.Format.LineSpacingRule = LineSpacingRule.Single;
        SheetRule(table, 0.6);
    }

    /// <summary>Höhe der Titelzeile im Kopf von Seite 1 in Punkt (15 pt Titel, Abstände), für die Leerzeile der Folgeseiten.</summary>
    private const double FirstTitleRow = 22.5;

    /// <summary>Schriftgröße des Dokumenttitels im Kopf (wie <see cref="PdfForm.Large"/>).</summary>
    private const double SheetTitle = PdfForm.Large;

    /// <summary>
    /// Kopf einer Seite: Seite 1 mit Firmenlogo (ohne Logo der Firmenname), Folgeseiten (<paramref name="title"/> gesetzt) ohne Logo mit dem
    /// Belegtitel links und „Seite x von y“ rechts. Die Linie steht auf allen Seiten auf derselben Höhe.
    /// </summary>
    private static void AddHeader(HeaderFooter header, PdfCompany company, string? title, double usable, double logoHeight, double height)
    {
        var table = header.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = 0;
        table.AddColumn(Unit.FromCentimeter(usable * 0.6));
        table.AddColumn(Unit.FromCentimeter(usable * 0.4));
        var row = table.AddRow();
        row.Height = Unit.FromCentimeter(height);
        row.HeightRule = RowHeightRule.Exactly;
        row.VerticalAlignment = VerticalAlignment.Bottom;
        row.BottomPadding = Unit.FromPoint(4);
        row.Borders.Bottom.Width = 0.5;
        row.Borders.Bottom.Color = Text;
        if (title is null)
        {
            // Logo links (Standard) oder rechts oben wie im Briefbogen.
            var logo = row.Cells[company.LogoRight ? 1 : 0].AddParagraph();
            logo.Format.SpaceAfter = 0;
            logo.Format.Alignment = company.LogoRight ? ParagraphAlignment.Right : ParagraphAlignment.Left;
            if (company.Logo is { } image)
            {
                PdfImages.Add(logo, image, Math.Min(6.0, usable * 0.4), Math.Min(logoHeight, height - 0.25));
            }
            else
            {
                logo.AddFormattedText(company.Name, new Font { Name = Font, Size = 16, Bold = true, Color = Accent(company) });
            }

            return;
        }

        var left = row.Cells[0].AddParagraph(Breakable(title, usable * 0.6));
        left.Format.Font.Name = Font;
        left.Format.Font.Size = 9.5;
        left.Format.Font.Bold = true;
        left.Format.SpaceAfter = 0;
        left.Format.LineSpacingRule = LineSpacingRule.Single;
        RunningPages(row.Cells[1].AddParagraph());
    }

    /// <summary>„Seite x von y“ rechtsbündig in der Kopfzeile der Folgeseiten (klein, serifenlos).</summary>
    private static void RunningPages(Paragraph pages)
    {
        pages.Format.Alignment = ParagraphAlignment.Right;
        pages.Format.Font.Name = Font;
        pages.Format.Font.Size = 8;
        pages.Format.SpaceAfter = 0;
        pages.Format.LineSpacingRule = LineSpacingRule.Single;
        pages.AddText("Seite ");
        pages.AddPageField();
        pages.AddText(" von ");
        pages.AddNumPagesField();
    }

    /// <summary>Falzmarken (105 und 210 mm) und Lochmarke (148,5 mm) am linken Rand.</summary>
    internal static void AddMarks(HeaderFooter header)
    {
        foreach (var y in new[] { 105.0, 148.5, 210.0 })
        {
            var mark = header.AddTextFrame();
            mark.RelativeHorizontal = RelativeHorizontal.Page;
            mark.RelativeVertical = RelativeVertical.Page;
            mark.Left = Unit.FromMillimeter(4);
            mark.Top = Unit.FromMillimeter(y);
            mark.Width = Unit.FromMillimeter(y == 148.5 ? 6 : 4);
            mark.Height = Unit.FromMillimeter(0.01);
            mark.WrapFormat.Style = WrapStyle.None;
            mark.LineFormat.Width = 0.4;
            mark.LineFormat.Color = Muted;
        }
    }

    /// <summary>
    /// Fußzeile im Stil eines Briefbogens auf jeder Seite: feine Linie mit kleinem Quadrat in der Akzentfarbe am linken Ende, darunter bis zu vier
    /// Spalten mit kleiner Überschrift in der Akzentfarbe: Anschrift, Kontakt (Telefon, Telefax, E-Mail, Website), Steuerdaten (USt-IdNr.,
    /// Steuernummer) und Bankverbindung (Bank, IBAN, BIC). Spalten ohne Angaben entfallen, die übrigen rücken nach links. Rechts optional die
    /// Seitenzahl (<paramref name="pageWord"/> „Seite“ oder „Blatt“), darunter die zusätzliche Fußzeile und der Hinweis „Erstellt mit EstrichONE“.
    /// </summary>
    /// <param name="size">Schriftgröße der Angaben und Überschriften (Standard: Überschrift 6 pt, Angaben 6,5 pt, gleich breite Schrift 6 pt).</param>
    public static void Letterhead(HeaderFooter footer, PdfCompany company, double usable, string? pageWord, string font = Font, double? size = null)
    {
        const double square = 0.16;
        var accent = Accent(company);
        var rule = footer.AddTable();
        rule.Borders.Visible = false;
        rule.LeftPadding = 0;
        rule.RightPadding = 0;
        rule.TopPadding = 0;
        rule.BottomPadding = 0;
        rule.AddColumn(Unit.FromCentimeter(square));
        rule.AddColumn(Unit.FromCentimeter(usable - square));
        for (var i = 0; i < 2; i++)
        {
            var half = rule.AddRow();
            half.Height = Unit.FromCentimeter(square / 2);
            half.HeightRule = RowHeightRule.Exactly;
        }

        rule.Rows[0].Cells[0].MergeDown = 1;
        rule.Rows[0].Cells[0].Shading.Color = accent;
        rule.Rows[0].Cells[1].Borders.Bottom.Width = 0.5;
        rule.Rows[0].Cells[1].Borders.Bottom.Color = Muted;

        var columns = FooterColumns(company);
        // Gleich breite Schrift läuft breiter: etwas kleiner, damit vier Spalten und die Seitenzahl nebeneinander passen.
        var valueSize = size ?? (font == Mono ? 6.0 : 6.5);
        var captionSize = size ?? 6.0;
        var pageWidth = pageWord is null ? 0 : (Measure($"{pageWord} 99 von 99", font, valueSize) / 72 * 2.54) + 0.3;
        var widths = FooterWidths(columns, usable - square - pageWidth, font, valueSize);
        var table = footer.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = Unit.FromPoint(4);
        table.TopPadding = 0;
        table.BottomPadding = 0;
        table.AddColumn(Unit.FromCentimeter(square));
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        table.AddColumn(Unit.FromCentimeter(Math.Max(0.01, usable - square - widths.Sum())));
        var row = table.AddRow();
        row.TopPadding = Unit.FromPoint(4);
        row.Format.Font.Name = font;
        row.Format.Font.Size = valueSize;
        row.Format.Font.Color = Muted;
        row.Format.SpaceAfter = 0;
        row.Format.LineSpacingRule = LineSpacingRule.Single;
        for (var c = 0; c < columns.Count; c++)
        {
            var cell = row.Cells[1 + c];
            var caption = cell.AddParagraph(columns[c].Caption);
            caption.Format.Font.Size = captionSize;
            caption.Format.Font.Bold = true;
            caption.Format.Font.Color = accent;
            caption.Format.SpaceAfter = Unit.FromPoint(1.5);
            foreach (var line in columns[c].Lines)
            {
                cell.AddParagraph(Breakable(line, widths[c] - 0.15));
            }
        }

        var last = row.Cells[1 + columns.Count];
        last.Format.Alignment = ParagraphAlignment.Right;
        if (pageWord is not null)
        {
            var number = last.AddParagraph();
            number.Format.Alignment = ParagraphAlignment.Right;
            number.Format.SpaceBefore = Unit.FromPoint(7.5);
            number.AddText(pageWord + " ");
            number.AddPageField();
            number.AddText(" von ");
            number.AddNumPagesField();
        }

        var notes = new[] { company.FooterText, company.ShowEstrichOneLogo ? "Erstellt mit EstrichONE" : null }.Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
        if (notes.Count > 0)
        {
            // Zusätzliche Fußzeile und, nur auf Wunsch, der Hinweis auf EstrichONE als Text (kein Produktlogo neben dem Firmenlogo).
            var extra = table.AddRow();
            extra.TopPadding = Unit.FromPoint(2);
            extra.Cells[1].MergeRight = columns.Count;
            var text = extra.Cells[1].AddParagraph(string.Join("    ", notes));
            text.Format.Font.Name = font;
            text.Format.Font.Size = valueSize;
            text.Format.Font.Color = Muted;
            text.Format.SpaceAfter = 0;
        }
    }

    /// <summary>
    /// Breiten der Fußzeilenspalten in cm: je ein Viertel des Platzes, damit die Spalten auf allen Belegen gleich stehen; braucht eine Spalte mehr
    /// (lange E-Mail-Adresse, IBAN), erhält sie den Platz, die anderen geben ab, solange ihr Inhalt einzeilig passt.
    /// </summary>
    private static List<double> FooterWidths(List<(string Caption, List<string> Lines)> columns, double available, string font, double size)
    {
        const double padding = 0.4;
        var slot = available / 4;
        var need = columns.Select(c => c.Lines.Max(l => Measure(l, font, size)) / 72 * 2.54 + padding).ToList();
        var widths = need.Select(n => Math.Max(n, slot)).ToList();
        var over = widths.Sum() - available;
        var slack = widths.Select((w, i) => w - need[i]).Sum();
        if (over > 0 && slack > 0)
        {
            var factor = Math.Min(1, over / slack);
            widths = [.. widths.Select((w, i) => w - ((w - need[i]) * factor))];
        }

        // Reicht der Platz auch dann nicht, werden alle Spalten gleich verkleinert; lange Wörter brechen um.
        var total = widths.Sum();
        return total > available ? [.. widths.Select(w => w * available / total)] : widths;
    }

    private static readonly Dictionary<string, PdfSharp.Drawing.XFont> MeasureFonts = [];

    /// <summary>Breite eines Textes in Punkt in der eingebetteten Schrift.</summary>
    public static double Measure(string text, string font, double size, bool bold = false)
    {
        lock (MeasureLock)
        {
            EnsureFonts();
            measure ??= PdfSharp.Drawing.XGraphics.CreateMeasureContext(new PdfSharp.Drawing.XSize(2000, 2000), PdfSharp.Drawing.XGraphicsUnit.Point,
                PdfSharp.Drawing.XPageDirection.Downwards);
            var key = $"{font}/{size}/{bold}";
            if (!MeasureFonts.TryGetValue(key, out var xfont))
            {
                xfont = new PdfSharp.Drawing.XFont(font, size, bold ? PdfSharp.Drawing.XFontStyleEx.Bold : PdfSharp.Drawing.XFontStyleEx.Regular);
                MeasureFonts[key] = xfont;
            }

            return measure.MeasureString(text, xfont).Width;
        }
    }

    /// <summary>
    /// Kürzungsregel für einzeilige Angaben in engen Rasterzellen (Plantafel): Passt der Text nicht in <paramref name="widthPt"/>, wird er am
    /// letzten Wortende davor (sonst mitten im Wort) gekürzt und erhält ein Auslassungszeichen. Gemessen in der eingebetteten Schrift.
    /// </summary>
    public static string Ellipsis(string? text, double widthPt, string font = Font, double size = 7, bool bold = false)
    {
        var value = (text ?? string.Empty).ReplaceLineEndings(" ").Trim();
        if (value.Length == 0 || Measure(value, font, size, bold) <= widthPt)
        {
            return value;
        }

        const string dots = "…";
        var cut = value.Length;
        while (cut > 0 && Measure(value[..cut].TrimEnd() + dots, font, size, bold) > widthPt)
        {
            cut--;
        }

        if (cut == 0)
        {
            return string.Empty;
        }

        // Am Wortende kürzen, wenn dabei nicht mehr als ein Drittel verloren geht.
        var space = value.LastIndexOf(' ', cut - 1);
        if (space > cut * 2 / 3)
        {
            cut = space;
        }

        return value[..cut].TrimEnd(' ', ',', '-') + dots;
    }

    /// <summary>Spalten der Fußzeile mit Angaben; Spalten ohne Angaben entfallen.</summary>
    internal static List<(string Caption, List<string> Lines)> FooterColumns(PdfCompany company)
    {
        static List<string> Lines(params string?[] values) => [.. values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim())];
        static string? With(string label, string? value) => string.IsNullOrWhiteSpace(value) ? null : $"{label} {value.Trim()}";
        var city = string.Join(' ', new[] { company.PostalCode, company.City }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var columns = new List<(string Caption, List<string> Lines)>
        {
            ("ANSCHRIFT", Lines(company.Name, company.Street, city)),
            ("KONTAKT", Lines(With("Telefon", company.Phone), With("Telefax", company.Fax), company.Email, company.Website)),
            ("STEUERDATEN", Lines(With("USt-IdNr.", company.VatId), With("Steuernr.", company.TaxNumber))),
            ("BANKVERBINDUNG", Lines(company.BankName, With("IBAN", company.Iban), With("BIC", company.Bic))),
        };
        return [.. columns.Where(c => c.Lines.Count > 0)];
    }

    /// <summary>
    /// Belegkopf für Listen und Berichte ohne Anschrift. Hochformat: rechts der Belegtitel groß und fett, darunter der Informationsblock
    /// (Bezeichnung klein und kräftig, Wert darunter), danach optional die Betreffzeile kräftig.
    /// Querformat (Planungslisten): Titel groß links über die halbe Breite in einer Zeile, Betreff darunter, rechts daneben der Informationsblock
    /// in drei Spalten.
    /// </summary>
    public static void Head(Section section, string title, IEnumerable<(string Label, string? Value)> info, string? subject = null)
    {
        var usable = Usable(section);
        var landscape = section.PageSetup.Orientation == Orientation.Landscape;
        var items = info.Where(i => !string.IsNullOrWhiteSpace(i.Value)).ToList();
        var columns = landscape ? Math.Clamp(items.Count, 1, 3) : 1;
        var columnWidth = landscape ? 5.2 : 6.5;
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = 0;
        table.RightPadding = Unit.FromPoint(4);
        table.AddColumn(Unit.FromCentimeter(usable - (columns * columnWidth)));
        for (var i = 0; i < columns; i++)
        {
            table.AddColumn(Unit.FromCentimeter(columnWidth));
        }

        if (landscape)
        {
            var rows = Math.Max(1, (items.Count + columns - 1) / columns);
            for (var r = 0; r < rows; r++)
            {
                var row = table.AddRow();
                row.KeepWith = rows - 1 - r;
                for (var c = 0; c < columns && (r * columns) + c < items.Count; c++)
                {
                    var item = items[(r * columns) + c];
                    Info(row.Cells[1 + c], item.Label, item.Value!);
                }
            }

            var left = table.Rows[0].Cells[0];
            left.MergeDown = rows - 1;
            var heading = left.AddParagraph(title);
            Title(heading);
            heading.Format.Font.Size = 17;
            heading.Format.SpaceAfter = Unit.FromPoint(3);
            if (subject is not null)
            {
                Subject(left.AddParagraph(subject));
            }
        }
        else
        {
            var titleRow = table.AddRow();
            titleRow.KeepWith = 1;
            Title(titleRow.Cells[1].AddParagraph(title));
            foreach (var item in items)
            {
                Info(table.AddRow().Cells[1], item.Label, item.Value!);
            }
        }

        var after = section.AddParagraph();
        after.Format.SpaceAfter = Unit.FromMillimeter(subject is null || landscape ? 2 : 4);
        after.Format.LineSpacingRule = LineSpacingRule.Exactly;
        after.Format.LineSpacing = Unit.FromPoint(1);
        if (subject is not null && !landscape)
        {
            Subject(section.AddParagraph(subject));
        }
    }

    /// <summary>Belegtitel (serifenlos, groß und fett).</summary>
    public static void Title(Paragraph paragraph)
    {
        paragraph.Format.Font.Name = Font;
        paragraph.Format.Font.Size = 15;
        paragraph.Format.Font.Bold = true;
        paragraph.Format.SpaceAfter = Unit.FromPoint(6);
        paragraph.Format.LineSpacingRule = LineSpacingRule.Single;
        paragraph.Format.KeepWithNext = true;
    }

    /// <summary>Betreffzeile (kräftig).</summary>
    public static void Subject(Paragraph paragraph)
    {
        paragraph.Format.Font.Bold = true;
        paragraph.Format.Font.Size = 10;
        paragraph.Format.SpaceAfter = Unit.FromMillimeter(5);
        paragraph.Format.KeepWithNext = true;
    }

    /// <summary>Angabe des Informationsblocks: Bezeichnung klein und kräftig, Wert darunter.</summary>
    public static void Info(Cell cell, string label, string value) => Info(cell.AddParagraph(), cell.AddParagraph(), label, value);

    public static void Info(Paragraph caption, Paragraph text, string label, string value)
    {
        caption.AddText(label);
        caption.Style = "Label";
        caption.Format.KeepWithNext = true;
        text.AddText(value);
        text.Format.Font.Size = 9.5;
        text.Format.SpaceAfter = Unit.FromPoint(4);
    }

    /// <summary>Kleine serifenlose Beschriftung (z. B. über einem Wert in Lieferangaben).</summary>
    public static Paragraph Caption(Cell cell, string text)
    {
        var caption = cell.AddParagraph(text);
        caption.Style = "Label";
        caption.Format.SpaceAfter = Unit.FromPoint(1);
        return caption;
    }

    /// <summary>Zweite, kleinere Zeile in einer Tabellenzelle (Quelle, Bemerkung).</summary>
    public static Paragraph Secondary(Cell cell, string text)
    {
        var paragraph = cell.AddParagraph(text);
        paragraph.Format.Font.Size = 7.5;
        paragraph.Format.Font.Color = Muted;
        return paragraph;
    }

    /// <summary>Positionsnummer wie im ERP: 10, 20, 30 …</summary>
    public static string Position(int index) => (index * 10).ToString(German);

    /// <summary>Menge mit Einheit rechtsbündig in einer Spalte, z. B. „12 Rolle“ oder „2,5 m²“.</summary>
    public static string Quantity(decimal quantity, string? unit) =>
        $"{PdfReport.Number(quantity, quantity % 1 == 0 ? 0 : 2)} {unit}".TrimEnd();

    /// <summary>Kurzer Schlusstext mit Grußformel, Name fett und Funktion darunter (Name leer: Firmenname).</summary>
    public static void AddClosing(Section section, PdfCompany company, string? name, string? function = null)
    {
        var greeting = section.AddParagraph("Mit freundlichen Grüßen");
        greeting.Format.SpaceBefore = Unit.FromMillimeter(6);
        greeting.Format.SpaceAfter = Unit.FromMillimeter(6);
        greeting.Format.KeepWithNext = true;
        var signer = section.AddParagraph(string.IsNullOrWhiteSpace(name) ? company.Name : name);
        signer.Format.Font.Bold = true;
        signer.Format.SpaceAfter = 0;
        signer.Format.KeepWithNext = true;
        var role = function ?? (string.IsNullOrWhiteSpace(name) ? null : company.Name);
        if (!string.IsNullOrWhiteSpace(role))
        {
            section.AddParagraph(role);
        }
    }

    /// <summary>Firmenstempel-Feld für die eigene Firma rechts am Belegende („Für Firma“, gestrichelter Kasten, Ort, Datum, Name, Unterschrift).</summary>
    public static void AddStamp(Section section, PdfCompany company, double height = 2.2) =>
        AddSignatures(section, height, new PdfSignature($"Für {company.Name}", "Ort, Datum, Name, Unterschrift", Stamp: true));

    /// <summary>Unterschriftsfelder nebeneinander, rechtsbündig (je 8 cm, das letzte ganz rechts); Höhe des Feldes in cm.</summary>
    public static void AddSignatures(Section section, double height, params PdfSignature[] boxes)
    {
        const double box = 8.0;
        const double gap = 1.0;
        var usable = Usable(section);
        var spacer = section.AddParagraph();
        spacer.Format.SpaceBefore = Unit.FromMillimeter(8);
        spacer.Format.SpaceAfter = 0;
        spacer.Format.LineSpacingRule = LineSpacingRule.Exactly;
        spacer.Format.LineSpacing = Unit.FromPoint(1);
        spacer.Format.KeepWithNext = true;

        var table = section.AddTable();
        table.Borders.Visible = false;
        table.LeftPadding = Unit.FromPoint(3);
        table.RightPadding = Unit.FromPoint(3);
        var lead = usable - (boxes.Length * box) - ((boxes.Length - 1) * gap);
        table.AddColumn(Unit.FromCentimeter(Math.Max(lead, 0.01)));
        for (var i = 0; i < boxes.Length; i++)
        {
            if (i > 0)
            {
                table.AddColumn(Unit.FromCentimeter(gap));
            }

            table.AddColumn(Unit.FromCentimeter(box));
        }

        var heading = table.AddRow();
        heading.KeepWith = 2;
        heading.TopPadding = Unit.FromPoint(3);
        heading.BottomPadding = Unit.FromPoint(3);
        var field = table.AddRow();
        field.Height = Unit.FromCentimeter(height);
        field.HeightRule = RowHeightRule.Exactly;
        var caption = table.AddRow();
        caption.TopPadding = Unit.FromPoint(2);
        for (var i = 0; i < boxes.Length; i++)
        {
            var column = 1 + (i * 2);
            SignatureCells(heading.Cells[column], field.Cells[column], caption.Cells[column], boxes[i], height);
        }
    }

    private static void SignatureCells(Cell top, Cell area, Cell caption, PdfSignature b, double height)
    {
        top.Borders.Top.Width = 0.75;
        top.Borders.Top.Color = Text;
        var name = top.AddParagraph(b.Heading);
        name.Style = "Label";
        name.Format.Font.Size = 8;
        if (b.Note is not null)
        {
            var note = top.AddParagraph(b.Note);
            note.Style = "Label";
            note.Format.Font.Bold = false;
            note.Format.Font.Color = Muted;
        }

        area.VerticalAlignment = VerticalAlignment.Bottom;
        if (b.Stamp)
        {
            foreach (var border in new[] { area.Borders.Top, area.Borders.Bottom, area.Borders.Left, area.Borders.Right })
            {
                border.Width = 0.5;
                border.Color = Text;
                border.Style = BorderStyle.DashLargeGap;
            }
        }
        else
        {
            area.Borders.Bottom.Width = 0.5;
            area.Borders.Bottom.Color = Text;
        }

        if (b.Image is { Length: > 0 } png && height > 0)
        {
            var holder = area.AddParagraph();
            holder.Format.Alignment = ParagraphAlignment.Left;
            var image = holder.AddImage(ImageSource(png));
            image.Height = Unit.FromCentimeter(Math.Max(0.5, height - (b.Stamp ? 0.7 : 0.3)));
            image.LockAspectRatio = true;
        }

        if (b.Stamp)
        {
            var stamp = area.AddParagraph("Firmenstempel");
            stamp.Style = "Label";
            stamp.Format.Font.Bold = false;
            stamp.Format.Font.Size = 6.5;
            stamp.Format.Font.Color = Muted;
            stamp.Format.Alignment = ParagraphAlignment.Right;
            stamp.Format.SpaceAfter = Unit.FromPoint(1);
        }

        var line = caption.AddParagraph(b.Caption);
        line.Style = "Label";
        line.Format.Font.Bold = false;
        line.Format.Font.Size = 7;
    }

    /// <summary>Bild für MigraDoc ohne Datei (Base64-Quelle).</summary>
    public static string ImageSource(byte[] bytes) => "base64:" + Convert.ToBase64String(bytes);

    /// <summary>
    /// Positionstabelle wie im ERP-Beleg: Kopf in kleiner serifenloser Schrift (zweizeilig mit „\n“) mit Linie darüber und darunter, Zeilen in
    /// Hausschrift mit feiner Trennlinie, Schlusslinie unter der letzten Zeile; Breiten in cm.
    /// </summary>
    public static Table AddTable(Section section, params (string Title, double Width, ParagraphAlignment Align)[] columns)
    {
        var table = section.AddTable();
        table.Tag = PositionsTag;
        table.Borders.Width = 0;
        table.Rows.LeftIndent = 0;
        table.TopPadding = Unit.FromPoint(2.5);
        table.BottomPadding = Unit.FromPoint(2.5);
        table.LeftPadding = Unit.FromPoint(3);
        table.RightPadding = Unit.FromPoint(3);
        table.Format.Font.Size = 8.5;
        table.Format.SpaceAfter = 0;
        foreach (var (_, width, align) in columns)
        {
            table.AddColumn(Unit.FromCentimeter(width)).Format.Alignment = align;
        }

        var head = table.AddRow();
        head.HeadingFormat = true;
        head.Format.Font.Name = Font;
        head.Format.Font.Size = 7.5;
        head.Format.Font.Bold = false;
        head.Format.LineSpacingRule = LineSpacingRule.Single;
        head.VerticalAlignment = VerticalAlignment.Bottom;
        head.TopPadding = Unit.FromPoint(4);
        head.BottomPadding = Unit.FromPoint(4);
        for (var i = 0; i < columns.Length; i++)
        {
            head.Cells[i].AddParagraph(columns[i].Title);
            // Linien nur über Spalten mit Überschrift: Spalten ohne Titel dienen der Anordnung (Abstand, Nebenbereich).
            if (!string.IsNullOrEmpty(columns[i].Title))
            {
                head.Cells[i].Borders.Top.Width = 0.75;
                head.Cells[i].Borders.Top.Color = Text;
                head.Cells[i].Borders.Bottom.Width = 0.75;
                head.Cells[i].Borders.Bottom.Color = Text;
            }
        }

        return table;
    }

    /// <summary>Zeile mit feiner Linie; lange Wörter (z. B. Adressen, Artikelnummern) brechen innerhalb der Spalte um.</summary>
    public static Row AddRow(Table table, params string?[] values)
    {
        var row = table.AddRow();
        row.Borders.Bottom.Width = 0.25;
        row.Borders.Bottom.Color = Line;
        row.VerticalAlignment = VerticalAlignment.Top;
        for (var i = 0; i < values.Length; i++)
        {
            row.Cells[i].AddParagraph(Breakable(values[i] ?? "–", i < table.Columns.Count ? table.Columns[i].Width.Centimeter : 0));
        }

        return row;
    }

    /// <summary>
    /// Lange Wörter für schmale Tabellenspalten umbrechbar machen: Ein Wort, das breiter als die Spalte ist (z. B. E-Mail-Adresse,
    /// Artikelnummer, Pfad), erhält bedingte Trennstriche, die nur bei einem Umbruch sichtbar werden. Der Text selbst bleibt unverändert.
    /// Gemessen wird mit der eingebetteten Hausschrift (fett, 9,5 pt, also eher zu breit als zu schmal).
    /// </summary>
    public static string Breakable(string text, double widthCm)
    {
        // Zellenabstand links und rechts abziehen; Wörter bis etwa 4 mm pro Zeichen passen ohne Messung sicher.
        var available = Unit.FromCentimeter(widthCm).Point - 6;
        if (widthCm <= 0 || text.Length * 4.0 < available)
        {
            return text;
        }

        var builder = new System.Text.StringBuilder(text.Length + 8);
        // MigraDoc bricht an Leerzeichen und nach Bindestrichen um; nur Teile dazwischen, die selbst zu breit sind, erhalten Trennstellen.
        foreach (var token in System.Text.RegularExpressions.Regex.Split(text, @"(\s+)|(?<=-)"))
        {
            if (token.Length == 0 || char.IsWhiteSpace(token[0]) || Width(token) <= available)
            {
                builder.Append(token);
                continue;
            }

            var start = 0;
            for (var i = 1; i <= token.Length; i++)
            {
                if (i < token.Length && Width(token[start..(i + 1)]) + 4 > available)
                {
                    builder.Append(token, start, i - start).Append('­');
                    start = i;
                }
            }

            builder.Append(token, start, token.Length - start);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Eine Sperre für Messen und Rendern: PDFsharp und MigraDoc teilen Schrift-Zwischenspeicher über alle Threads; gleichzeitige Ausdrucke
    /// setzten sonst gelegentlich Text in der falschen Schrift. Ausdrucke dauern Millisekunden, die Reihenfolge fällt nicht ins Gewicht.
    /// </summary>
    internal static readonly Lock MeasureLock = new();
    private static PdfSharp.Drawing.XGraphics? measure;
    private static PdfSharp.Drawing.XFont? measureFont;

    private static double Width(string text)
    {
        lock (MeasureLock)
        {
            EnsureFonts();
            measure ??= PdfSharp.Drawing.XGraphics.CreateMeasureContext(new PdfSharp.Drawing.XSize(2000, 2000), PdfSharp.Drawing.XGraphicsUnit.Point,
                PdfSharp.Drawing.XPageDirection.Downwards);
            measureFont ??= new PdfSharp.Drawing.XFont(Font, 9.5, PdfSharp.Drawing.XFontStyleEx.Bold);
            return measure.MeasureString(text, measureFont).Width;
        }
    }

    /// <summary>Zweispaltige Angaben (Bezeichnung klein, Wert daneben).</summary>
    public static void AddFacts(Section section, double width, params (string Label, string? Value)[] facts)
    {
        var table = section.AddTable();
        table.Borders.Width = 0;
        table.LeftPadding = 0;
        table.AddColumn(Unit.FromCentimeter(4.2));
        table.AddColumn(Unit.FromCentimeter(width - 4.2));
        foreach (var (label, value) in facts.Where(f => !string.IsNullOrWhiteSpace(f.Value)))
        {
            var row = table.AddRow();
            row.TopPadding = Unit.FromPoint(1.5);
            row.BottomPadding = Unit.FromPoint(1.5);
            var caption = row.Cells[0].AddParagraph(label);
            caption.Style = "Label";
            caption.Format.SpaceBefore = Unit.FromPoint(1);
            row.Cells[1].AddParagraph(value!).Format.SpaceAfter = 0;
        }
    }

    public static string Date(DateOnly? day) => day?.ToString("dd.MM.yyyy", German) ?? "–";

    public static string DateTime(DateTimeOffset? at) =>
        at is { } value ? TimeZoneInfo.ConvertTime(value, Berlin).ToString("dd.MM.yyyy, HH:mm", German) : "–";

    /// <summary>Heutiger Tag in deutscher Zeit.</summary>
    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Berlin).DateTime);

    public static string Number(decimal? value, int decimals = 2) => value?.ToString("N" + decimals, German) ?? "–";

    /// <summary>Deutsche Zeit (Europe/Berlin) für Datumsangaben in Ausdrucken und Fristen.</summary>
    public static readonly TimeZoneInfo Berlin = FindBerlin();

    private static TimeZoneInfo FindBerlin()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    public static byte[] Render(Document document)
    {
        EnsureFonts();
        Finish(document);
        lock (MeasureLock)
        {
            var renderer = new PdfDocumentRenderer { Document = document };
            renderer.RenderDocument();
            using var stream = new MemoryStream();
            renderer.PdfDocument.Save(stream, false);
            return stream.ToArray();
        }
    }

    /// <summary>Schlusslinie unter der letzten Zeile jeder Positionstabelle (nur über Spalten mit Überschrift).</summary>
    private static void Finish(Document document)
    {
        foreach (var section in document.Sections.OfType<Section>())
        {
            foreach (var table in section.Elements.OfType<Table>().Where(t => Equals(t.Tag, PositionsTag) && t.Rows.Count > 1))
            {
                var last = table.Rows[table.Rows.Count - 1];
                for (var i = 0; i < table.Columns.Count; i++)
                {
                    if (table.Rows[0].Cells[i].Borders.Top.Width.Point > 0)
                    {
                        last.Cells[i].Borders.Bottom.Width = 0.75;
                        last.Cells[i].Borders.Bottom.Color = Text;
                    }
                }
            }
        }
    }
}

/// <summary>
/// Liefert die eingebettete Hausschrift IBM Plex (SIL OFL 1.1) für alle Schriftanfragen (Server ohne Systemschriften): IBM Plex Sans für alle
/// Ausdrucke, IBM Plex Mono für Familien mit „Mono“ oder „Courier“ im Namen (Formulare in Schreibmaschinenoptik), Liberation Sans (SIL OFL 1.1,
/// metrisch wie Arial) für „Liberation“, „Arial“ und „Helvetica“ (Formularschrift des ERP-Formularstils, <see cref="PdfErp.Font"/>). „Fett“ ist der Schnitt
/// SemiBold: im Druck klar abgesetzt, aber ruhiger als Bold.
/// </summary>
internal sealed class EmbeddedFontResolver : IFontResolver
{
    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic)
    {
        // Formularschrift des ERP-Formularstils (metrisch wie Arial): echte fette Schnitte.
        if (familyName.Contains("Liberation", StringComparison.OrdinalIgnoreCase) || familyName.Contains("Arial", StringComparison.OrdinalIgnoreCase)
            || familyName.Contains("Helvetica", StringComparison.OrdinalIgnoreCase))
        {
            return new FontResolverInfo((bold, italic) switch
            {
                (true, true) => "LiberationSans-BoldItalic",
                (true, false) => "LiberationSans-Bold",
                (false, true) => "LiberationSans-Italic",
                _ => "LiberationSans-Regular",
            });
        }

        var family = familyName.Contains("Courier", StringComparison.OrdinalIgnoreCase) || familyName.Contains("Mono", StringComparison.OrdinalIgnoreCase)
            ? "IBMPlexMono"
            : "IBMPlexSans";
        return new FontResolverInfo((bold, italic) switch
        {
            (true, true) => $"{family}-SemiBoldItalic",
            (true, false) => $"{family}-SemiBold",
            (false, true) => $"{family}-Italic",
            _ => $"{family}-Regular",
        });
    }

    public byte[] GetFont(string faceName) => Read(faceName + ".ttf");

    internal static byte[] Read(string name)
    {
        using var stream = typeof(EmbeddedFontResolver).Assembly.GetManifestResourceStream("EstrichOne.Pdf." + name)
            ?? throw new InvalidOperationException($"Eingebettete Ressource {name} fehlt.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}

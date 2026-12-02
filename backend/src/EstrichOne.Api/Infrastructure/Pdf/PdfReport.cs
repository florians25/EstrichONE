using System.Globalization;
using MigraDoc.DocumentObjectModel;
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

    /// <summary>Akzentfarbe (#RRGGBB) für Überschriften.</summary>
    public string? AccentColor { get; init; }

    /// <summary>Zusätzliche Zeile in der Fußzeile (z. B. Bankverbindung, Registergericht).</summary>
    public string? FooterText { get; init; }

    public string AddressLine => string.Join(", ", new[] { Street, string.Join(' ', new[] { PostalCode, City }.Where(v => !string.IsNullOrWhiteSpace(v))) }
        .Where(v => !string.IsNullOrWhiteSpace(v)));

    public string ContactLine => string.Join(", ", new[] { Phone is null ? null : $"Tel. {Phone}", Email, Website }.Where(v => !string.IsNullOrWhiteSpace(v)));
}

/// <summary>
/// Gemeinsames Layout aller PDF-Ausdrucke (MigraDoc, MIT): Schrift Liberation Sans (eingebettet, SIL OFL 1.1),
/// Kopfzeile mit Firmenlogo (oder Firmenname als Text) und Firma, Fußzeile mit Firmendaten und „Seite x von y“, deutsche Formate.
/// </summary>
public static class PdfReport
{
    public const string Font = "Liberation Sans";
    public static readonly Color Brand = Color.FromRgb(0x0B, 0x2D, 0x5B);
    public static readonly Color Muted = Color.FromRgb(0x5B, 0x67, 0x73);
    public static readonly Color Line = Color.FromRgb(0xD5, 0xDA, 0xDF);
    public static readonly Color Shade = Color.FromRgb(0xF2, 0xF4, 0xF6);

    /// <summary>Textfarbe aller Ausdrucke (wie im Bestell-PDF).</summary>
    public static readonly Color Text = Color.FromRgb(0x1D, 0x23, 0x2A);
    public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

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

    /// <summary>Neues Dokument mit Stilen und einem Abschnitt (A4 hoch oder quer) inkl. Kopf-/Fußzeile.</summary>
    public static Color Accent(PdfCompany company) =>
        company.AccentColor is { Length: 7 } c && c[0] == '#' && uint.TryParse(c[1..], System.Globalization.NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)
            ? Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
            : Brand;

    public static (Document Document, Section Section) Create(string title, string subject, PdfCompany company, bool landscape = false)
    {
        var brand = Accent(company);
        var document = new Document();
        document.Info.Title = title;
        document.Info.Subject = subject;
        document.Info.Author = company.Name;

        // Typografie wie im Bestell-PDF: Liberation Sans 9,5 pt in fast schwarzem Grau, Überschriften ohne Farbfläche.
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = Font;
        normal.Font.Size = 9.5;
        normal.Font.Color = Text;
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(3);
        var h1 = document.Styles[StyleNames.Heading1]!;
        h1.Font.Size = 15;
        h1.Font.Bold = true;
        h1.Font.Color = Text;
        h1.ParagraphFormat.SpaceBefore = Unit.FromPoint(2);
        h1.ParagraphFormat.SpaceAfter = Unit.FromPoint(9);
        h1.ParagraphFormat.KeepWithNext = true;
        h1.ParagraphFormat.OutlineLevel = OutlineLevel.Level1;
        h1.ParagraphFormat.Borders.Bottom.Width = 1;
        h1.ParagraphFormat.Borders.Bottom.Color = brand;
        h1.ParagraphFormat.Borders.DistanceFromBottom = Unit.FromPoint(3);
        var h2 = document.Styles[StyleNames.Heading2]!;
        h2.Font.Size = 11.5;
        h2.Font.Bold = true;
        h2.Font.Color = Text;
        h2.ParagraphFormat.SpaceBefore = Unit.FromPoint(12);
        h2.ParagraphFormat.SpaceAfter = Unit.FromPoint(5);
        h2.ParagraphFormat.KeepWithNext = true;
        h2.ParagraphFormat.Borders.Bottom.Width = 0.5;
        h2.ParagraphFormat.Borders.Bottom.Color = Line;
        h2.ParagraphFormat.Borders.DistanceFromBottom = Unit.FromPoint(2);
        h2.ParagraphFormat.OutlineLevel = OutlineLevel.Level2;
        var muted = document.Styles.AddStyle("Muted", StyleNames.Normal);
        muted.Font.Color = Muted;
        muted.Font.Size = 8.5;
        var small = document.Styles.AddStyle("Small", StyleNames.Normal);
        small.Font.Size = 8;

        var section = document.AddSection();
        var setup = section.PageSetup;
        setup.PageFormat = PageFormat.A4;
        setup.Orientation = landscape ? Orientation.Landscape : Orientation.Portrait;
        setup.TopMargin = Unit.FromCentimeter(2.7);
        setup.BottomMargin = Unit.FromCentimeter(2.6);
        setup.LeftMargin = Unit.FromCentimeter(landscape ? 1.5 : 2.0);
        setup.RightMargin = Unit.FromCentimeter(landscape ? 1.5 : 1.8);
        setup.HeaderDistance = Unit.FromCentimeter(1.0);
        setup.FooterDistance = Unit.FromCentimeter(0.8);
        var usable = (landscape ? 29.7 : 21.0) - setup.LeftMargin.Centimeter - setup.RightMargin.Centimeter;
        Decorate(section, company, title, usable, 1.4);
        return (document, section);
    }

    /// <summary>
    /// Kopf- und Fußzeilen aller Ausdrucke nach dem Vorbild der Bestellung: erste Seite mit Firmenlogo rechts oben (ohne Logo der
    /// Firmenname als Text), Folgeseiten mit schmaler Kopfzeile (Firma links, Beleg rechts), Fußzeile mit Firmendaten in Spalten
    /// und „Seite x von y“. Breiten in cm.
    /// </summary>
    public static void Decorate(Section section, PdfCompany company, string documentTitle, double usable, double logoHeight)
    {
        var brand = Accent(company);
        section.PageSetup.DifferentFirstPageHeaderFooter = true;

        section.Headers.FirstPage.Elements.Clear();
        var logo = section.Headers.FirstPage.AddParagraph();
        logo.Format.Alignment = ParagraphAlignment.Right;
        if (company.Logo is { } image)
        {
            PdfImages.Add(logo, image, Math.Min(6.5, usable * 0.45), logoHeight);
        }
        else
        {
            logo.AddFormattedText(company.Name, new Font { Size = 15, Bold = true, Color = brand });
        }

        section.Headers.Primary.Elements.Clear();
        var head = section.Headers.Primary.AddTable();
        head.Borders.Visible = false;
        head.AddColumn(Unit.FromCentimeter(usable * 0.6));
        head.AddColumn(Unit.FromCentimeter(usable * 0.4));
        var headRow = head.AddRow();
        headRow.Cells[0].AddParagraph(company.Name).Format.Font.Bold = true;
        var headRight = headRow.Cells[1].AddParagraph(documentTitle);
        headRight.Format.Alignment = ParagraphAlignment.Right;
        headRight.Style = "Muted";
        headRow.Borders.Bottom.Width = 0.5;
        headRow.Borders.Bottom.Color = Line;
        headRow.BottomPadding = Unit.FromPoint(2);

        section.Footers.Primary.Elements.Clear();
        section.Footers.FirstPage.Elements.Clear();
        AddFooter(section.Footers.FirstPage, company, usable);
        AddFooter(section.Footers.Primary, company, usable);
    }

    private static void AddFooter(HeaderFooter footer, PdfCompany company, double usable)
    {
        var table = footer.AddTable();
        table.Borders.Visible = false;
        table.AddColumn(Unit.FromCentimeter(usable * 0.34));
        table.AddColumn(Unit.FromCentimeter(usable * 0.34));
        table.AddColumn(Unit.FromCentimeter(usable * 0.32));
        var row = table.AddRow();
        row.Borders.Top.Width = 0.5;
        row.Borders.Top.Color = Line;
        row.TopPadding = Unit.FromPoint(4);
        row.Format.Font.Size = 7;
        row.Format.Font.Color = Muted;
        row.Format.SpaceAfter = 0;

        var first = row.Cells[0];
        first.AddParagraph(company.Name).Format.Font.Bold = true;
        if (!string.IsNullOrWhiteSpace(company.Street))
        {
            first.AddParagraph(company.Street);
        }

        var city = string.Join(' ', new[] { company.PostalCode, company.City }.Where(v => !string.IsNullOrWhiteSpace(v)));
        if (city.Length > 0)
        {
            first.AddParagraph(city);
        }

        var second = row.Cells[1];
        foreach (var line in new[] { company.Phone is null ? null : $"Telefon {company.Phone}", company.Email, company.Website }.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            second.AddParagraph(Breakable(line!, usable * 0.34));
        }

        var third = row.Cells[2];
        if (!string.IsNullOrWhiteSpace(company.FooterText))
        {
            third.AddParagraph(company.FooterText);
        }

        if (company.ShowEstrichOneLogo)
        {
            // Nur auf Wunsch (Einstellungen, PDF-Layout) und nur als Text: kein Produktlogo neben dem Firmenlogo.
            third.AddParagraph("Erstellt mit EstrichONE");
        }

        var pages = third.AddParagraph();
        pages.Format.Alignment = ParagraphAlignment.Right;
        pages.Format.SpaceBefore = Unit.FromPoint(2);
        pages.AddText("Seite ");
        pages.AddPageField();
        pages.AddText(" von ");
        pages.AddNumPagesField();
    }

    /// <summary>Bild für MigraDoc ohne Datei (Base64-Quelle).</summary>
    public static string ImageSource(byte[] bytes) => "base64:" + Convert.ToBase64String(bytes);

    /// <summary>Tabelle im Stil der Positionstabelle der Bestellung (Kopf fett mit Linien oben und unten, Zeilen mit feiner Linie); Breiten in cm.</summary>
    public static Table AddTable(Section section, params (string Title, double Width, ParagraphAlignment Align)[] columns)
    {
        var table = section.AddTable();
        table.Borders.Width = 0;
        table.Rows.LeftIndent = 0;
        table.TopPadding = Unit.FromPoint(3);
        table.BottomPadding = Unit.FromPoint(3);
        table.LeftPadding = Unit.FromPoint(2);
        table.RightPadding = Unit.FromPoint(2);
        foreach (var (_, width, align) in columns)
        {
            table.AddColumn(Unit.FromCentimeter(width)).Format.Alignment = align;
        }

        var head = table.AddRow();
        head.HeadingFormat = true;
        head.Format.Font.Size = 8;
        head.Format.Font.Bold = true;
        head.VerticalAlignment = VerticalAlignment.Bottom;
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
        row.Borders.Bottom.Width = 0.4;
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
    /// Gemessen wird mit der eingebetteten Schrift (fett, 9,5 pt, also eher zu breit als zu schmal).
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
                    builder.Append(token, start, i - start).Append('\u00AD');
                    start = i;
                }
            }

            builder.Append(token, start, token.Length - start);
        }

        return builder.ToString();
    }

    private static readonly Lock MeasureLock = new();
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

    /// <summary>Zweispaltige Angaben (Bezeichnung: Wert).</summary>
    public static void AddFacts(Section section, double width, params (string Label, string? Value)[] facts)
    {
        var table = section.AddTable();
        table.Borders.Width = 0;
        table.AddColumn(Unit.FromCentimeter(4.2));
        table.AddColumn(Unit.FromCentimeter(width - 4.2));
        foreach (var (label, value) in facts.Where(f => !string.IsNullOrWhiteSpace(f.Value)))
        {
            var row = table.AddRow();
            row.TopPadding = Unit.FromPoint(1.5);
            row.BottomPadding = Unit.FromPoint(1.5);
            row.Cells[0].AddParagraph(label).Style = "Muted";
            row.Cells[1].AddParagraph(value!);
        }
    }

    public static string Date(DateOnly? day) => day?.ToString("dd.MM.yyyy", German) ?? "–";

    public static string DateTime(DateTimeOffset? at) =>
        at is { } value ? TimeZoneInfo.ConvertTime(value, Berlin).ToString("dd.MM.yyyy, HH:mm", German) : "–";

    public static string Number(decimal? value, int decimals = 2) => value?.ToString("N" + decimals, German) ?? "–";

    private static readonly TimeZoneInfo Berlin = FindBerlin();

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
        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }
}

/// <summary>Liefert die eingebettete Liberation Sans für alle Schriftanfragen (Server ohne Systemschriften).</summary>
internal sealed class EmbeddedFontResolver : IFontResolver
{
    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
        new((bold, italic) switch
        {
            (true, true) => "LiberationSans-BoldItalic",
            (true, false) => "LiberationSans-Bold",
            (false, true) => "LiberationSans-Italic",
            _ => "LiberationSans-Regular",
        });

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

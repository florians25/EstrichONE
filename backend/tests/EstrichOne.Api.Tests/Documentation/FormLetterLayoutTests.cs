using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Tests.Support;
using MigraDoc.DocumentObjectModel;
using NetVips;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Briefformulare an Externe (Bestellung, Kundenschreiben, Zugangsbrief) nach DIN 5008 Form B für das Fensterkuvert, gemessen am gerenderten PDF
/// mit erfundenen Daten: Anschriftfeld 85 x 45 mm (20 mm von links, 45 mm von oben) mit Rücksendeangabe in der Zusatz- und Vermerkzone (oberste
/// 17,7 mm) und Anschrift in der Anschriftzone (27,3 mm), im Fensterbereich nichts anderes; Informationsblock ab 125 mm auf Höhe des
/// Anschriftfelds; Falzmarken bei 105 und 210 mm, Lochmarke bei 148,5 mm; linker Rand 25 mm, rechter Rand mindestens 20 mm; Folgeseiten ohne
/// Anschriftfeld mit „Seite x von y“; Fußzeile mit Bank, USt-IdNr., Handelsregister und Geschäftsführung nur, wenn hinterlegt.
/// </summary>
public sealed class FormLetterLayoutTests
{
    private const double Mm = 72 / 25.4;
    private const double Tolerance = 0.6;

    private static readonly PdfCompany Company = new("Estrichbau Beispiel GmbH", "Industriestraße 4", "84028", "Landshut", "0871 12345",
        "buero@estrichbau-beispiel.example", "www.estrichbau-beispiel.example")
    {
        VatId = "DE000000000", BankName = "Beispielbank Landshut", Iban = "DE00 0000 0000 0000 0000 00", Bic = "BEISDEXXXXX",
        Register = "Amtsgericht Beispielstadt HRB 0000", ManagingDirectors = "Max Beispiel",
    };

    private static readonly string[] Recipient = ["Baustoffe Nord GmbH", "z. Hd. Frau Beispiel", "Lagerstraße 7", "84030 Ergolding"];

    private static PdfImage Logo()
    {
        using var white = (Image.Black(900, 300, bands: 3) + new[] { 255.0, 255.0, 255.0 }).Cast(Enums.BandFormat.Uchar);
        using var mark = (Image.Black(260, 260, bands: 3) + new[] { 11.0, 45.0, 91.0 }).Cast(Enums.BandFormat.Uchar);
        using var logo = white.Insert(mark, 20, 20);
        using var srgb = logo.Copy(interpretation: Enums.Interpretation.Srgb);
        return PdfImages.PrepareLogo(srgb.PngsaveBuffer())!;
    }

    /// <summary>Bestellung mit so vielen Positionen, dass sie auf eine zweite Seite läuft.</summary>
    private static byte[] Order(PdfCompany company, int positions = 45)
    {
        var (document, section) = PdfFormLetter.Create("Bestellung B-2026-0001", "Bestellung", company, Recipient, "Tel. 0800 123456\nE-Mail bestellung@baustoffe.example",
            [("Bestell-Nr.", "B-2026-0001"), ("Datum", "14.12.2026"), ("Ansprechpartner", "Max Beispiel"), ("Versand", "Lieferung frei Baustelle")],
            "Bestellung B-2026-0001", "2026-001 Musterhaus", "B-2026-0001");
        PdfFormLetter.AddOpening(section, "Guten Tag Frau Beispiel,", "hiermit bestellen wir die nachstehend aufgeführten Positionen.");
        var table = PdfErp.Box(section, $"Positionen ({positions})", new PdfErp.Column("Pos.", 1.2), new PdfErp.Column("Bezeichnung", 9.3),
            new PdfErp.Column("Artikelnummer", 3.4), new PdfErp.Column("Menge", 2.6, ParagraphAlignment.Right));
        for (var i = 1; i <= positions; i++)
        {
            PdfErp.Line(table, (i * 10).ToString(PdfReport.German), $"Randdämmstreifen {i} mm", $"RD-{i}", $"{i} Rolle");
        }

        PdfErp.Close(section, table);
        PdfReport.AddClosing(section, company, "Max Beispiel");
        PdfErp.UseFormFont(document);
        return PdfReport.Render(document);
    }

    /// <summary>Abstand von oben in mm (PdfPig misst von unten).</summary>
    private static double Top(Page page, double y) => (page.Height - y) / Mm;

    private static PdfRectangle Window(Page page) =>
        new(20 * Mm, page.Height - (90 * Mm), 105 * Mm, page.Height - (45 * Mm));

    private static bool Inside(PdfRectangle outer, PdfRectangle box) =>
        box.Left < outer.Right && box.Right > outer.Left && box.Bottom < outer.Top && box.Top > outer.Bottom;

    [Fact]
    public void AddressField_InfoBlock_Marks_AndMargins_FollowDin5008FormB()
    {
        var pdf = Order(Company with { Logo = Logo() });
        PdfText.Of(pdf, "r137-bestellung-din5008");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBeGreaterThan(1);
        var page = document.GetPage(1);
        page.Width.ShouldBe(595.28, 1);
        var words = page.GetWords().ToList();

        // Anschriftzone: alle Zeilen ab 62,7 mm (45 + 17,7), innerhalb 45 + 45 = 90 mm, 5 mm eingerückt (25 mm), höchstens bis 105 mm.
        foreach (var line in Recipient)
        {
            var first = words.First(w => w.Text == line.Split(' ')[0] && Top(page, w.BoundingBox.Top) > 62);
            Top(page, first.BoundingBox.Top).ShouldBeGreaterThanOrEqualTo(45 + 17.7 - Tolerance, line);
            Top(page, first.BoundingBox.Bottom).ShouldBeLessThanOrEqualTo(90, line);
            (first.BoundingBox.Left / Mm).ShouldBe(25, Tolerance, line);
        }

        // Rücksendeangabe in der Zusatz- und Vermerkzone (45 bis 62,7 mm).
        var sender = words.Where(w => Top(page, w.BoundingBox.Top) is > 45 and < 62.7 && w.BoundingBox.Left < 105 * Mm).ToList();
        sender.ShouldNotBeEmpty();
        string.Join(' ', sender.Select(w => w.Text)).ShouldContain("Estrichbau Beispiel GmbH");

        // Im Fenster nur Rücksendeangabe und Anschrift: keine anderen Wörter, kein Bild, keine Linie außer der Unterstreichung der Rücksendeangabe.
        var window = Window(page);
        var allowed = string.Join(' ', Recipient) + " Estrichbau Beispiel GmbH, Industriestraße 4, 84028 Landshut";
        foreach (var word in words.Where(w => Inside(window, w.BoundingBox)))
        {
            allowed.ShouldContain(word.Text, customMessage: $"„{word.Text}“ im Fensterbereich");
        }

        page.GetImages().ShouldAllBe(i => !Inside(window, i.BoundingBox));
        foreach (var path in page.Paths)
        {
            if (path.GetBoundingRectangle() is { } box && Inside(window, box))
            {
                Top(page, box.Top).ShouldBeInRange(45, 62.7, "Linie im Fensterbereich");
            }
        }

        // Informationsblock ab 125 mm, beginnend auf Höhe des Anschriftfelds (45 mm).
        var info = words.Where(w => w.BoundingBox.Left >= 124 * Mm && Top(page, w.BoundingBox.Top) is > 40 and < 98).ToList();
        info.ShouldNotBeEmpty();
        (info.Min(w => w.BoundingBox.Left) / Mm).ShouldBeGreaterThanOrEqualTo(125);
        Top(page, info.Max(w => w.BoundingBox.Top)).ShouldBe(45 + 1.5, 1.5);
        string.Join(' ', info.Select(w => w.Text)).ShouldContain("Seite:");
        page.Paths.Select(p => p.GetBoundingRectangle()).OfType<PdfRectangle>()
            .Where(b => b.Left >= 124.5 * Mm && Top(page, b.Top) > 44 && Top(page, b.Top) < 46).ShouldNotBeEmpty("Rahmen oben");

        // Falzmarken bei 105 und 210 mm, Lochmarke bei 148,5 mm am linken Rand.
        foreach (var mark in new[] { 105.0, 148.5, 210.0 })
        {
            page.Paths.Select(p => p.GetBoundingRectangle()).OfType<PdfRectangle>()
                .Count(b => b.Right < 15 * Mm && Math.Abs(Top(page, (b.Top + b.Bottom) / 2) - mark) < 0.5).ShouldBeGreaterThan(0, $"Marke bei {mark} mm");
        }

        // Ränder: Text links ab 25 mm (außer Anschriftfeld ab 25 mm), rechts höchstens bis 190 mm.
        foreach (var p in document.GetPages())
        {
            foreach (var word in p.GetWords())
            {
                (word.BoundingBox.Left / Mm).ShouldBeGreaterThanOrEqualTo(25 - Tolerance, word.Text);
                (word.BoundingBox.Right / Mm).ShouldBeLessThanOrEqualTo(190 + Tolerance, word.Text);
            }
        }

        // Betreff ab 98,46 mm.
        var subject = words.First(w => w.Text == "Bestellung" && Top(page, w.BoundingBox.Top) > 90);
        Top(page, subject.BoundingBox.Top).ShouldBe(98.46, 1.5);

        // Bauvorhaben unter dem Betreff groß und fett (13 pt), unterhalb des Anschriftfelds und links bündig mit dem Betreff.
        var project = words.First(w => w.Text == "Musterhaus");
        Top(page, project.BoundingBox.Top).ShouldBeGreaterThan(Top(page, subject.BoundingBox.Bottom));
        project.Letters[0].PointSize.ShouldBe(PdfErp.ProjectSize, 0.5);
        (project.Letters[0].FontName ?? string.Empty).ShouldContain("Bold");
        words.First(w => w.Text == "2026-001" && Top(page, w.BoundingBox.Top) > 98).BoundingBox.Left.ShouldBe(subject.BoundingBox.Left, 1);

        // Strichcode mit der Bestell-Nr. rechts neben dem Bauvorhaben unter dem Betreff: außerhalb von Anschriftfeld und Informationsblock,
        // rechtsbündig am rechten Rand (190 mm) samt Ruhezone, Modul mindestens 0,33 mm, Striche mindestens 12 mm hoch.
        var code = BarcodeReader.Read(page).ShouldHaveSingleItem();
        code.Value.ShouldBe("B-2026-0001");
        code.ModuleMm.ShouldBeGreaterThanOrEqualTo(0.33 - 0.005);
        code.HeightMm.ShouldBeGreaterThanOrEqualTo(12 - 0.05);
        var quiet = Code128.QuietZone * code.ModuleMm;
        Top(page, code.Bars.Top).ShouldBeGreaterThan(Top(page, subject.BoundingBox.Bottom));
        Top(page, code.Bars.Top).ShouldBeLessThan(Top(page, project.BoundingBox.Bottom) + 5);
        ((code.Bars.Right / Mm) + quiet).ShouldBe(190, 0.5);
        ((code.Bars.Left / Mm) - quiet).ShouldBeGreaterThan(project.BoundingBox.Right / Mm);
        Inside(Window(page), code.Bars).ShouldBeFalse();
    }

    [Fact]
    public void FollowPages_HaveCompactHead_NoAddressField_AndTheFooterOnlyShowsStoredData()
    {
        var pdf = Order(Company);
        using var document = PdfDocument.Open(pdf);
        var count = document.NumberOfPages;
        count.ShouldBeGreaterThan(1);
        for (var n = 2; n <= count; n++)
        {
            var page = document.GetPage(n);
            var text = string.Join(' ', page.GetWords().Select(w => w.Text));
            text.ShouldContain($"Seite {n} von {count}");
            text.ShouldNotContain("Baustoffe Nord GmbH");
            text.ShouldNotContain("Lagerstraße");
        }

        var footer = string.Join(' ', document.GetPage(1).GetWords().Where(w => w.BoundingBox.Bottom < 30 * Mm).Select(w => w.Text));
        foreach (var expected in new[] { "IBAN", "USt-IdNr.", "HRB", "Geschäftsführung:", "Gedruckt" })
        {
            footer.ShouldContain(expected);
        }

        var plain = Order(Company with { VatId = null, BankName = null, Iban = null, Bic = null, Register = null, ManagingDirectors = null });
        using var bare = PdfDocument.Open(plain);
        var bareFooter = string.Join(' ', bare.GetPage(1).GetWords().Where(w => w.BoundingBox.Bottom < 30 * Mm).Select(w => w.Text));
        foreach (var missing in new[] { "IBAN", "USt-IdNr.", "HRB", "Geschäftsführung" })
        {
            bareFooter.ShouldNotContain(missing);
        }

        // Inhalt und Fußzeile überlappen nicht: das tiefste Wort des Inhalts steht über der Linie der Fußzeile.
        foreach (var page in document.GetPages())
        {
            // Linie über der Fußzeile: höchste waagrechte Linie im unteren Seitenbereich.
            var rule = page.Paths.Select(p => p.GetBoundingRectangle()).OfType<PdfRectangle>()
                .Where(b => b.Height < 1 && b.Width > 10 * Mm && b.Top < 35 * Mm).Max(b => b.Top);
            var above = page.GetWords().Where(w => w.BoundingBox.Bottom > rule).Select(w => w.BoundingBox.Bottom - rule).ToList();
            above.ShouldAllBe(gap => gap > 1);
        }

        document.GetPages().SelectMany(p => p.Letters).Select(l => l.FontName ?? string.Empty).Distinct()
            .ShouldAllBe(f => f.Contains("Liberation", StringComparison.Ordinal));
    }
}

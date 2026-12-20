using EstrichOne.Api.Infrastructure.Pdf;
using MigraDoc.DocumentObjectModel;
using UglyToad.PdfPig;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Gemeinsame Gestaltung aller Ausdrucke nach dem Vorbild der Bestellung: Kopf, Fußzeile mit Seitenzahlen, Tabellenstil und
/// lange Wörter in schmalen Tabellenspalten.
/// </summary>
public sealed class PdfLayoutTests
{
    private static readonly PdfCompany Company = new("Estrichbau Beispiel GmbH", "Industriestraße 4", "84028", "Landshut", "0871 12345",
        "buero@estrichbau-beispiel.example", "www.estrichbau-beispiel.example");

    [Fact]
    public void Breakable_LeavesFittingTextAlone_AndMakesOverlongWordsBreakable()
    {
        PdfReport.Breakable("09.12.2026", 1.9).ShouldBe("09.12.2026");
        PdfReport.Breakable("Randdämmstreifen 8 mm", 4.1).ShouldBe("Randdämmstreifen 8 mm");
        var mail = "bestellung.estrichbau-niederbayern-sued@baustoffhandel-beispiel.example";
        var broken = PdfReport.Breakable(mail, 2.5);
        broken.ShouldContain('­');
        broken.Replace("­", "", StringComparison.Ordinal).ShouldBe(mail);
    }

    [Fact]
    public void ErpHead_ShowsTheProjectLarge_Bold_AndWrapsLongTitlesWithoutCuttingOrOverlapping()
    {
        const string title = "Neubau Wohnanlage Beispielpark mit Tiefgarage, Haus A bis D, zweiter Bauabschnitt einschließlich Außenanlagen und Nebengebäuden";
        var (document, section) = PdfErp.Create("Bauakte", "Test", Company);
        PdfErp.Head(section, Company, "Bauakte", [new("Erstellt am", "19.12.2026, 08:00")], [new("Datum", "19.12.2026")],
            project: new("2026-014", title, "Angelegt am 02.12.2026 von Max Beispiel"));
        section.AddParagraph("Inhalt");
        PdfReport.EnsureFonts();
        var pdf = PdfReport.Render(document);
        Support.PdfText.Of(pdf, "erp-kopf-bauvorhaben-lang");
        using var doc = PdfDocument.Open(pdf);
        var page = doc.GetPage(1);
        var words = page.GetWords().ToList();
        var text = string.Join(' ', words.Select(w => w.Text));
        // Nichts gekürzt: die ganze Bezeichnung steht im PDF, kein Auslassungszeichen.
        text.Replace("­", "", StringComparison.Ordinal).ShouldContain($"Bauvorhaben 2026-014 {title} Angelegt am 02.12.2026 von Max Beispiel Inhalt");
        text.ShouldNotContain("…");
        var number = words.First(w => w.Text == "2026-014");
        number.Letters[0].PointSize.ShouldBe(PdfErp.ProjectSize, 0.5);
        (number.Letters[0].FontName ?? string.Empty).ShouldContain("Bold");
        // Lange Bezeichnung bricht um; Folgezeilen bündig unter der Bezeichnung, nicht unter der Nummer.
        var first = words.First(w => w.Text == "Neubau");
        var last = words.First(w => w.Text.StartsWith("Nebengeb", StringComparison.Ordinal));
        last.BoundingBox.Bottom.ShouldBeLessThan(first.BoundingBox.Bottom - 10);
        last.BoundingBox.Left.ShouldBeGreaterThan(number.BoundingBox.Right);
        // Innerhalb der Seite und unterhalb von Firmenname und Titel.
        var right = page.Width - (PdfErp.Margin / 2.54 * 72);
        words.Where(w => w.Letters[0].PointSize > 12).ShouldAllBe(w => w.BoundingBox.Right <= right + 1);
        var company = words.Where(w => w.Text == "Estrichbau").MaxBy(w => w.BoundingBox.Top)!;
        number.BoundingBox.Top.ShouldBeLessThan(company.BoundingBox.Bottom - 20);
    }

    [Fact]
    public void ErpHead_ShowsTheProjectNumberAsBarcode_RightInTheProjectRow_WithQuietZones_AndTheTextWrapsBeforeIt()
    {
        const string title = "Neubau Wohnanlage Beispielpark mit Tiefgarage, Haus A bis D, zweiter Bauabschnitt einschließlich Außenanlagen und Nebengebäuden";
        byte[] Render(PdfCompany company, string? barcode)
        {
            var (document, section) = PdfErp.Create("Bauakte", "Test", company);
            PdfErp.Head(section, company, "Bauakte", [new("Erstellt am", "19.12.2026, 08:00")], [new("Datum", "19.12.2026")],
                project: new("2026-041", title, "Angelegt am 02.12.2026 von Max Beispiel"), barcode: barcode);
            section.AddParagraph("Inhalt");
            return PdfReport.Render(document);
        }

        var pdf = Render(Company, "2026-041");
        Support.PdfText.Of(pdf, "erp-kopf-strichcode");
        using var doc = PdfDocument.Open(pdf);
        var page = doc.GetPage(1);
        var code = Support.BarcodeReader.Read(page).ShouldHaveSingleItem();
        code.Value.ShouldBe("2026-041");
        // Maße: Modul mindestens 0,33 mm, Striche mindestens 12 mm hoch, Gesamtbreite mit Ruhezonen 40 bis 55 mm.
        code.ModuleMm.ShouldBeGreaterThanOrEqualTo(0.33 - 0.005);
        code.HeightMm.ShouldBeGreaterThanOrEqualTo(12 - 0.05);
        var total = (code.Bars.Width / Support.BarcodeReader.Mm) + (2 * Code128.QuietZone * code.ModuleMm);
        total.ShouldBeInRange(40, 55);

        // Rechtsbündig in der Bauvorhaben-Zeile: unter dem Titel, rechte Ruhezone vor dem Rahmen, kein Text in den Ruhezonen.
        var quiet = Code128.QuietZone * code.ModuleMm * Support.BarcodeReader.Mm;
        var frame = page.Width - (PdfErp.Margin / 2.54 * 72);
        (code.Bars.Right + quiet).ShouldBeLessThanOrEqualTo(frame);
        (frame - code.Bars.Right).ShouldBeLessThan(quiet + (3 * Support.BarcodeReader.Mm));
        var words = page.GetWords().ToList();
        var heading = words.First(w => w.Text == "Bauakte" && w.Letters[0].PointSize > 12);
        code.Bars.Top.ShouldBeLessThan(heading.BoundingBox.Bottom);
        var number = words.First(w => w.Text == "2026-041" && w.Letters[0].PointSize > 12);
        code.Bars.Top.ShouldBeGreaterThan(number.BoundingBox.Bottom - 20);
        var zone = new UglyToad.PdfPig.Core.PdfRectangle(code.Bars.Left - quiet, code.Bars.Bottom, code.Bars.Right + quiet, code.Bars.Top);
        words.Where(w => w.BoundingBox.Left < zone.Right && w.BoundingBox.Right > zone.Left && w.BoundingBox.Bottom < zone.Top && w.BoundingBox.Top > zone.Bottom)
            .ShouldBeEmpty();
        // Die lange Bezeichnung bricht vor dem Code um und bleibt vollständig; der Klartext steht unter den Strichen.
        words.Where(w => Math.Abs(w.Letters[0].PointSize - PdfErp.ProjectSize) < 0.3).ShouldAllBe(w => w.BoundingBox.Right < zone.Left);
        string.Join(' ', words.Select(w => w.Text)).Replace("\u00AD", "", StringComparison.Ordinal).ShouldContain("Nebengebäuden");
        var label = words.Last(w => w.Text == "2026-041");
        label.Letters[0].PointSize.ShouldBe(PdfBarcode.TextSize, 0.5);
        label.BoundingBox.Top.ShouldBeLessThan(code.Bars.Bottom);
        ((label.BoundingBox.Left + label.BoundingBox.Right) / 2).ShouldBe((code.Bars.Left + code.Bars.Right) / 2, 2);

        // Ohne Nummer oder mit ausgeschalteten Strichcodes (Firmendaten) kein Code.
        foreach (var plain in new[] { Render(Company, null), Render(Company with { ShowBarcodes = false }, "2026-041") })
        {
            using var none = PdfDocument.Open(plain);
            Support.BarcodeReader.Read(none.GetPage(1)).ShouldBeEmpty();
        }
    }

    [Fact]
    public void Report_UsesOrderStyle_HeaderFooterPageNumbers_AndKeepsLongWordsInsideTheTable()
    {
        var (document, section) = PdfReport.Create("Beispielliste", "Test", Company);
        section.AddParagraph("Beispielliste", StyleNames.Heading1);
        var table = PdfReport.AddTable(section, ("Name", 3.0, ParagraphAlignment.Left), ("Bemerkung", 2.2, ParagraphAlignment.Left),
            ("Menge", 2.0, ParagraphAlignment.Right));
        var overlong = "Sonderanfertigung-Randdämmstreifen-mit-Folienlasche-und-Klebestreifen";
        PdfReport.AddRow(table, "Zeile 1", overlong, "12");
        for (var i = 2; i < 90; i++)
        {
            PdfReport.AddRow(table, $"Zeile {i}", "kurz", "1");
        }

        using var pdf = PdfDocument.Open(PdfReport.Render(document));
        pdf.NumberOfPages.ShouldBeGreaterThan(1);
        var pages = pdf.GetPages().ToList();
        var text = string.Join('\n', pages.Select(p => string.Join(' ', p.GetWords().Select(w => w.Text))));
        text.ShouldContain($"Seite 1 von {pages.Count}");
        text.ShouldContain("Industriestraße 4");
        text.ShouldContain("Telefon 0871 12345");
        // Folgeseiten: schmale Kopfzeile mit Firma und Beleg, Tabellenkopf wiederholt.
        var second = string.Join(' ', pages[1].GetWords().Select(w => w.Text));
        second.ShouldContain("Estrichbau Beispiel GmbH");
        second.ShouldContain("Beispielliste");
        second.ShouldContain("Bemerkung");

        // Das lange Wort bleibt in seiner Spalte (2,5 cm Rand links, Spalten 3,0 und 2,2 cm): kein Buchstabe ragt in die Spalte „Menge“.
        var columnLeft = (2.5 + 3.0) / 2.54 * 72;
        var columnRight = (2.5 + 3.0 + 2.2) / 2.54 * 72;
        var inColumn = pages[0].Letters.Where(l => l.BoundingBox.Left > columnLeft && l.BoundingBox.Left < columnRight && l.PointSize < 10
            && l.BoundingBox.Bottom > 2.8 / 2.54 * 72).ToList(); // ohne Fußzeile
        string.Concat(inColumn.Select(l => l.Value)).Replace("-", "", StringComparison.Ordinal).ShouldContain("SonderanfertigungRanddämmstreifen");
        inColumn.ShouldAllBe(l => l.BoundingBox.Right <= columnRight + 1);
    }

    [Fact]
    public void FormLetter_And_Report_ShareFooterAndTableStyle()
    {
        var (letter, letterSection) = PdfFormLetter.Create("Bestellung B-1", "Bestellung", Company, ["Baustoffe Beispiel KG", "Hauptstraße 1", "84028 Landshut"],
            null, [("Bestell-Nr.", "B-1")], "Bestellung B-1");
        PdfFormLetter.AddPositions(letterSection, ("Pos.", 10, ParagraphAlignment.Left), ("Bezeichnung", 100, ParagraphAlignment.Left));
        var (report, reportSection) = PdfReport.Create("Liste", "Test", Company);
        PdfReport.AddTable(reportSection, ("Pos.", 1.0, ParagraphAlignment.Left), ("Bezeichnung", 10.0, ParagraphAlignment.Left));

        foreach (var section in new[] { letterSection, reportSection })
        {
            section.PageSetup.DifferentFirstPageHeaderFooter.ShouldBeTrue();
            var head = (MigraDoc.DocumentObjectModel.Tables.Table)section.Elements.LastObject!;
            head.Rows[0].Cells[1].Borders.Top.Width.Point.ShouldBe(0.75);
            head.Rows[0].Shading.Color.IsEmpty.ShouldBeTrue();
            head.Rows[0].HeadingFormat.ShouldBeTrue();
        }

        foreach (var document in new[] { letter, report })
        {
            using var pdf = PdfDocument.Open(PdfReport.Render(document));
            var words = string.Join(' ', pdf.GetPage(1).GetWords().Select(w => w.Text));
            // Brief: „Seite: 1 von 1“ im Informationsblock; Bericht: „Seite 1 von 1“ in der Fußzeile.
            words.Replace("Seite:", "Seite", StringComparison.Ordinal).ShouldContain("Seite 1 von 1");
            words.ShouldContain("buero@estrichbau-beispiel.example");
        }
    }
}

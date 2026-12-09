using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Materials;
using EstrichOne.Api.Tests.Support;
using MigraDoc.DocumentObjectModel;
using NetVips;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace EstrichOne.Api.Tests.Documentation;

/// <summary>
/// Kundenmeldung: Ab Seite 2 stieß das Firmenlogo an den Informationsblock und die Seitenzahl. Das Logo steht in allen Ausdrucken nur auf
/// Seite 1; Folgeseiten tragen eine ruhige Kopfzeile (Belegtitel links, Informationsblock mit „Seite x von y“ rechts, feine Linie), ohne dass sich
/// Angaben überlagern. Geprüft an mehrseitigen Beispielen mit erfundenen Daten (Bauakte, Bericht, Bestellung, Materialliste, Kommissionierliste);
/// mit ESTRICHONE_PDF_SAMPLES werden die Beispiele zur Sichtprüfung abgelegt.
/// </summary>
public sealed class PdfFollowPageTests
{
    private static readonly PdfCompany Company = new("Estrichbau Beispiel GmbH", "Industriestraße 4", "84028", "Landshut", "0871 12345",
        "buero@estrichbau-beispiel.example", "www.estrichbau-beispiel.example")
    {
        Logo = Logo(), AccentColor = "#2B4C8C", Fax = "0871 12346", VatId = "DE000000000", TaxNumber = "000/000/00000", BankName = "Beispielbank Landshut",
        Iban = "DE00 0000 0000 0000 0000 00", Bic = "BEISDEXXXXX",
    };

    /// <summary>Breites Firmenlogo 900 × 300 (dunkelblaues Feld links, zwei Balken rechts).</summary>
    private static PdfImage Logo()
    {
        using var white = (Image.Black(900, 300, bands: 3) + new[] { 255.0, 255.0, 255.0 }).Cast(Enums.BandFormat.Uchar);
        using var mark = (Image.Black(260, 260, bands: 3) + new[] { 11.0, 45.0, 91.0 }).Cast(Enums.BandFormat.Uchar);
        using var accent = (Image.Black(560, 70, bands: 3) + new[] { 31.0, 78.0, 121.0 }).Cast(Enums.BandFormat.Uchar);
        using var second = (Image.Black(420, 50, bands: 3) + new[] { 90.0, 140.0, 190.0 }).Cast(Enums.BandFormat.Uchar);
        using var a = white.Insert(mark, 20, 20);
        using var b = a.Insert(accent, 320, 80);
        using var c = b.Insert(second, 320, 180);
        using var srgb = c.Copy(interpretation: Enums.Interpretation.Srgb);
        return PdfImages.PrepareLogo(srgb.PngsaveBuffer())!;
    }

    private static string Text(Page page) => string.Join(' ', page.GetWords().Select(w => w.Text));

    /// <summary>Logo nur auf Seite 1, Folgeseiten mit Kopfzeile; keine zwei Wörter im Kopfbereich überlagern sich.</summary>
    private static void AssertFollowPages(byte[] pdf, string sample, params string[] followHeader)
    {
        PdfText.Of(pdf, sample);
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBeGreaterThan(1, sample);
        var pages = document.GetPages().ToList();
        pages[0].GetImages().Count().ShouldBe(1, $"{sample}: Logo auf Seite 1");
        foreach (var page in pages.Skip(1))
        {
            page.GetImages().ShouldBeEmpty($"{sample}: kein Logo auf Seite {page.Number}");
            var text = Text(page);
            foreach (var expected in followHeader)
            {
                text.ShouldContain(expected, customMessage: $"{sample}, Seite {page.Number}");
            }

            // Kopfbereich (obere 4 cm): keine Überlagerung von Wörtern.
            var top = page.Height - (4 / 2.54 * 72);
            var head = page.GetWords().Where(w => w.BoundingBox.Bottom > top).ToList();
            head.ShouldNotBeEmpty();
            for (var i = 0; i < head.Count; i++)
            {
                for (var j = i + 1; j < head.Count; j++)
                {
                    var a = head[i].BoundingBox;
                    var b = head[j].BoundingBox;
                    var overlap = a.Left < b.Right - 0.5 && b.Left < a.Right - 0.5 && a.Bottom < b.Top - 0.5 && b.Bottom < a.Top - 0.5;
                    overlap.ShouldBeFalse($"{sample}, Seite {page.Number}: „{head[i].Text}“ überlagert „{head[j].Text}“");
                }
            }
        }
    }

    [Fact]
    public void Sheet_LongBauakte_ShowsLogoOnlyOnFirstPage()
    {
        var (document, section) = PdfReport.Create("Bauakte 2026-014: Neubau Wohnanlage Beispielpark", "Bauakte", Company);
        PdfReport.DecorateSheet(section, Company, "Bauakte", [("Bauvorhaben-Nr.", "2026-014"), ("Datum", "08.12.2026")]);
        var width = PdfReport.Usable(section);
        PdfForm.Title(section, width, "Neubau Wohnanlage Beispielpark, Haus B", "in Ausführung");
        PdfForm.SectionHead(section, "Basisdaten");
        PdfForm.AddFields(section, width,
        [
            new("Auftraggeber", "Wohnbau Beispiel GmbH"), new("Baustelle", "Parkallee 12\n84028 Landshut"), new("Bauleitung", "Frau Beispiel"),
            new("Estrichart", "Zementestrich CT-C25-F4"), new("Fläche", "1.240,50 m²"), new("Beginn", "02.11.2026"),
        ]);
        PdfForm.SectionHead(section, "Räume und Flächen");
        var rooms = PdfForm.AddPositions(section, new PdfForm.Column("Pos.", 1.2), new PdfForm.Column("Raum", 6.0), new PdfForm.Column("Geschoss", 2.5),
            new PdfForm.Column("Fläche", 2.5, Right: true), new PdfForm.Column("Bemerkung", 4.3));
        for (var i = 1; i <= 120; i++)
        {
            PdfForm.AddPosition(rooms, PdfReport.Position(i), $"Wohnung {(i + 1) / 2}, Raum {i}", i % 3 == 0 ? "OG" : "EG", $"{18 + (i % 9)},50 m²",
                i % 4 == 0 ? "Fußbodenheizung" : null);
        }

        PdfForm.Close(section, rooms);
        var pdf = PdfReport.Render(document);
        AssertFollowPages(pdf, "r114-bauakte-lang", "Bauakte", "Bauvorhaben-Nr.", "2026-014", "Seite");

        // Auf Folgeseiten wird nur der Tabellenkopf wiederholt, nicht die erste Zeile der Tabelle.
        using var read = PdfDocument.Open(pdf);
        Text(read.GetPage(2)).ShouldContain($"2 von {read.NumberOfPages}");
        Text(read.GetPage(2)).ShouldNotContain("Wohnung 1,");
        Text(read.GetPage(2)).ShouldContain("Bemerkung");
    }

    [Fact]
    public void Report_And_FormLetter_ShowLogoOnlyOnFirstPage()
    {
        var (report, reportSection) = PdfReport.Create("Abnahmeprotokoll", "Abnahme 2026-014", Company);
        PdfReport.Head(reportSection, "Abnahmeprotokoll", [("Bauvorhaben-Nr.", "2026-014"), ("Datum", "08.12.2026")], "Neubau Wohnanlage Beispielpark");
        var table = PdfReport.AddTable(reportSection, ("Pos.", 1.5, ParagraphAlignment.Left), ("Bezeichnung", 11.0, ParagraphAlignment.Left),
            ("Menge", 4.0, ParagraphAlignment.Right));
        for (var i = 1; i <= 90; i++)
        {
            PdfReport.AddRow(table, PdfReport.Position(i), $"Raum {i}, Zementestrich eingebracht", $"{20 + (i % 7)},00 m²");
        }

        AssertFollowPages(PdfReport.Render(report), "r114-bericht-lang", "Abnahmeprotokoll", "Seite");

        var (wide, wideSection) = PdfReport.Create("Tankliste", "Tankbelege", Company, landscape: true);
        PdfReport.Head(wideSection, "Tankliste 01.11.2026 bis 30.11.2026", [("Fahrzeug", "LA-EB 100"), ("Datum", "08.12.2026")]);
        var fuel = PdfReport.AddTable(wideSection, ("Datum", 3.0, ParagraphAlignment.Left), ("Fahrzeug", 4.0, ParagraphAlignment.Left),
            ("Tankstelle", 12.0, ParagraphAlignment.Left), ("Liter", 4.0, ParagraphAlignment.Right), ("Betrag", 3.7, ParagraphAlignment.Right));
        for (var i = 1; i <= 50; i++)
        {
            PdfReport.AddRow(fuel, $"{1 + (i % 28):00}.11.2026", "LA-EB 100", "Tankstelle Beispielstraße", $"{40 + i},00", $"{70 + i},50 EUR");
        }

        AssertFollowPages(PdfReport.Render(wide), "r114-tankliste-quer", "Tankliste", "Seite");

        var (letter, letterSection) = PdfFormLetter.Create("Bestellung B-2026-0042", "Bestellung", Company,
            ["Baustoffhandel Beispiel KG", "Hauptstraße 1", "84028 Landshut"], null, [("Bestell-Nr.", "B-2026-0042"), ("Datum", "08.12.2026")],
            "Bestellung B-2026-0042");
        var positions = PdfFormLetter.AddPositions(letterSection, ("Pos.", 15, ParagraphAlignment.Left), ("Bezeichnung", 110, ParagraphAlignment.Left),
            ("Menge", 40, ParagraphAlignment.Right));
        for (var i = 1; i <= 70; i++)
        {
            PdfReport.AddRow(positions, PdfReport.Position(i), $"Randdämmstreifen 8 mm, Lieferung {i}", $"{i} Rolle");
        }

        AssertFollowPages(PdfReport.Render(letter), "r114-bestellung-lang", "Bestellung", "Seite");
    }

    [Fact]
    public void MaterialForms_ShowLogoOnlyOnFirstPage()
    {
        var items = Enumerable.Range(1, 60).Select(i => new MaterialListItem($"Randdämmstreifen 8 mm, Abschnitt {i}", i % 5 == 0 ? "für das Obergeschoss" : null,
            $"RD-{i:000}", $"{i}", "Rolle", "Baustoffhandel Beispiel KG", i % 2 == 0, i % 3 == 0)).ToList();
        var list = MaterialListForm.Render(new MaterialListSheet(Company, "2026-014 Neubau Wohnanlage Beispielpark\nParkallee 12, 84028 Landshut", "ML-7",
            "Erdgeschoss", "08.12.2026", "Max Beispiel", items, "14.12.2026", "Parkallee 12, 84028 Landshut", "Frau Beispiel\n0871 99999", "Zufahrt über den Hof."));
        AssertFollowPages(list, "r114-materialliste-lang", "MATERIALLISTE", "Blatt");

        var blocks = Enumerable.Range(1, 6).Select(b => new PickingBlock($"2026-0{10 + b} Bauvorhaben Beispiel {b}", "Musterweg 12, 12345 Beispielstadt",
            "14.12.2026", "Herr Muster\n0123 456789", null,
            [.. Enumerable.Range(1, 12).Select(i => new PickingItem($"K{i}", $"Material {i}, Bauvorhaben {b}", null, $"ART-{i:00}", i * 2, "Sack"))])).ToList();
        var picking = PickingListForm.Render(new PickingSheet(Company, "08.12.2026", "Max Beispiel", "Angefordert", blocks));
        AssertFollowPages(picking, "r114-kommissionierliste-lang", "KOMMISSIONIERLISTE", "Blatt");
    }

    /// <summary>Fußzeile im Briefbogenstil: vier Spalten mit Überschrift auf jeder Seite, Spalten ohne Angaben entfallen.</summary>
    [Fact]
    public void Letterhead_ShowsFourColumns_AndHidesEmptyOnes()
    {
        var columns = PdfReport.FooterColumns(Company).Select(c => c.Caption).ToList();
        columns.ShouldBe(["ANSCHRIFT", "KONTAKT", "STEUERDATEN", "BANKVERBINDUNG"]);
        var plain = Company with { VatId = null, TaxNumber = null, BankName = null, Iban = null, Bic = null, Fax = null };
        PdfReport.FooterColumns(plain).Select(c => c.Caption).ShouldBe(["ANSCHRIFT", "KONTAKT"]);

        foreach (var (company, name) in new[] { (Company, "r114-brief-voll"), (plain with { ShowSenderLine = false }, "r114-brief-ohne-bank") })
        {
            var (letter, section) = PdfFormLetter.Create("Bestellung B-2026-0043", "Bestellung", company,
                ["Baustoffhandel Beispiel KG", "Hauptstraße 1", "84028 Landshut"], null, [("Bestell-Nr.", "B-2026-0043"), ("Datum", "08.12.2026")],
                "Bestellung B-2026-0043");
            var table = PdfFormLetter.AddPositions(section, ("Pos.", 15, ParagraphAlignment.Left), ("Bezeichnung", 150, ParagraphAlignment.Left));
            for (var i = 1; i <= 45; i++)
            {
                PdfReport.AddRow(table, PdfReport.Position(i), $"Randdämmstreifen 8 mm, Lieferung {i}");
            }

            var pdf = PdfReport.Render(letter);
            PdfText.Of(pdf, name);
            using var document = PdfDocument.Open(pdf);
            foreach (var page in document.GetPages())
            {
                var text = Text(page);
                text.ShouldContain("ANSCHRIFT");
                text.ShouldContain("KONTAKT");
                text.ShouldContain("Telefon 0871 12345");
                if (company.VatId is null)
                {
                    text.ShouldNotContain("STEUERDATEN");
                    text.ShouldNotContain("BANKVERBINDUNG");
                    text.ShouldNotContain("IBAN");
                }
                else
                {
                    text.ShouldContain("STEUERDATEN");
                    text.ShouldContain("BANKVERBINDUNG");
                    text.ShouldContain("USt-IdNr. DE000000000");
                    text.ShouldContain("IBAN DE00 0000 0000 0000 0000 00");
                    text.ShouldContain("Telefax 0871 12346");
                }
            }

            // Absenderzeile über der Anschrift nur, wenn eingeschaltet.
            var first = Text(document.GetPage(1));
            first.Contains("Estrichbau Beispiel GmbH, Industriestraße 4, 84028 Landshut", StringComparison.Ordinal).ShouldBe(company.ShowSenderLine);
        }
    }

    /// <summary>Logo rechts (Briefbogen): Bauakte mit Informationsblock links, Logo rechts oben auf Seite 1; Folgeseiten ohne Logo.</summary>
    [Fact]
    public void LogoRight_PutsLogoTopRight_OnFirstPageOnly()
    {
        var company = Company with { LogoRight = true };
        var (document, section) = PdfReport.Create("Bauakte 2026-014", "Bauakte", company);
        PdfReport.DecorateSheet(section, company, "Bauakte", [("Bauvorhaben-Nr.", "2026-014"), ("Datum", "08.12.2026")]);
        var rooms = PdfForm.AddPositions(section, new PdfForm.Column("Pos.", 1.5), new PdfForm.Column("Raum", 15.0));
        for (var i = 1; i <= 90; i++)
        {
            PdfForm.AddPosition(rooms, PdfReport.Position(i), $"Raum {i}");
        }

        var pdf = PdfReport.Render(document);
        AssertFollowPages(pdf, "r114-bauakte-logo-rechts", "Bauakte", "Seite");
        using var read = PdfDocument.Open(pdf);
        var page = read.GetPage(1);
        page.GetImages().Single().BoundingBox.Left.ShouldBeGreaterThan(page.Width / 2);
        page.GetWords().First(w => w.Text == "Bauvorhaben-Nr.").BoundingBox.Left.ShouldBeLessThan(page.Width / 2);

        var (report, reportSection) = PdfReport.Create("Abnahmeprotokoll", "Abnahme", company);
        reportSection.AddParagraph("Inhalt");
        using var single = PdfDocument.Open(PdfReport.Render(report));
        single.GetPage(1).GetImages().Single().BoundingBox.Left.ShouldBeGreaterThan(single.GetPage(1).Width / 2);
    }
}

using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Materials;
using EstrichOne.Api.Tests.Support;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace EstrichOne.Api.Tests.Materials;

/// <summary>
/// Materialliste als Formular: Kopf, Kopffelder, Materialtabelle mit Ankreuzspalten, leere Zeilen bis die Seite voll ist, Folgeseiten mit
/// wiederholtem Tabellenkopf, Hinweise und Unterschriften nur auf der letzten Seite, „Blatt x von y“, durchgehend Formularschrift Liberation Sans.
/// </summary>
public sealed class MaterialListFormTests
{
    private static readonly string[] Labels =
    [
        "MATERIALLISTE", "Materialbedarf und Bestellung je Bauvorhaben", "BETRIEB", "BAUVORHABEN", "LISTEN-NR.", "GEWERK / ABSCHNITT", "DATUM",
        "ERSTELLT VON", "MATERIAL", "NR.", "BEZEICHNUNG", "ART.-NR.", "MENGE", "EINHEIT", "LIEFERANT", "BESTELLT", "GELIEFERT", "LIEFERTERMIN",
        "LIEFERADRESSE / ABLADESTELLE", "ANSPRECHPARTNER VOR ORT", "HINWEISE (Z. B. ZUFAHRT, KRAN, LAGERPLATZ)", "Erstellt durch",
        "Geprüft / bestellt durch", "Ort, Datum, Unterschrift",
    ];

    private static readonly PdfCompany Company = new("Estrichbau Beispiel GmbH", "Werkstraße 1", "12345", "Beispielstadt", "0123 4567", null, null);

    private static MaterialListSheet Sheet(IReadOnlyList<MaterialListItem> items, string? notes = "Zufahrt über den Hof, Kran nicht möglich.") =>
        new(Company, "2026-001 Neubau Musterhaus\nMusterweg 12, 12345 Beispielstadt", null, null, "08.12.2026", "Max Beispiel", items, "14.12.2026",
            "Musterweg 12, 12345 Beispielstadt", "Herr Muster\n0123 456789", notes, ProjectNumber: "2026-001");

    private static string PageText(Page page) => string.Join(' ', page.GetWords().Select(w => w.Text));

    [Fact]
    public void ShortList_HasAllLabels_FilledPositions_AndCrossesForOrderedAndDelivered()
    {
        var pdf = MaterialListForm.Render(Sheet(
        [
            new("Randdämmstreifen 8 mm", "Bestellung B-2026-0001, für das Erdgeschoss", "RD-8", "12", "Rolle", "Baustoffe Nord", Ordered: true, Delivered: false),
            new("PE-Folie 0,2 mm", "Aus Lager bereitgestellt", null, "2,50", "Rolle", "Lager", Ordered: false, Delivered: false),
            new("Zementestrich CT-C25-F4", null, "ZE-25", "1.250", "Sack", "Baustoffhandel Isartal KG", Ordered: true, Delivered: true),
        ]));
        var text = PdfText.Of(pdf, "materialliste-formular");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(1);
        // Strichcode mit der Bauvorhaben-Nr. rechts im Belegkopf unter dem Datum, oberhalb der Kopffelder.
        var code = BarcodeReader.Read(document.GetPage(1)).ShouldHaveSingleItem();
        code.Value.ShouldBe("2026-001");
        var datum = document.GetPage(1).GetWords().First(w => w.Text.StartsWith("Datum", StringComparison.Ordinal));
        code.Bars.Top.ShouldBeLessThan(datum.BoundingBox.Bottom);
        code.Bars.Left.ShouldBeGreaterThan(datum.BoundingBox.Left);
        var betrieb = document.GetPage(1).GetWords().First(w => w.Text == "BETRIEB");
        code.Bars.Bottom.ShouldBeGreaterThan(betrieb.BoundingBox.Top);
        foreach (var label in Labels)
        {
            foreach (var word in label.Split(' '))
            {
                text.ShouldContain(word, customMessage: label);
            }
        }

        foreach (var expected in new[]
        {
            "Estrichbau", "2026-001", "Musterhaus", "08.12.2026", "Max", "Beispiel", "Randdämmstreifen", "RD-8", "12", "Rolle", "Baustoffe", "Nord",
            "Erdgeschoss", "PE-Folie", "2,50", "Lager", "ZE-25", "1.250", "Sack", "14.12.2026", "Musterweg", "Muster", "0123", "Zufahrt", "Kran", "Blatt 1 von 1",
        })
        {
            text.ShouldContain(expected);
        }

        // Kreuze stehen unter den Spaltenköpfen „Bestellt“ und „Geliefert“ in der Zeile ihrer Position.
        var page = document.GetPage(1);
        var words = page.GetWords().ToList();
        var ordered = words.Single(w => w.Text == "BESTELLT").BoundingBox;
        var delivered = words.Single(w => w.Text == "GELIEFERT").BoundingBox;
        var crosses = words.Where(w => w.Text == MaterialListForm.Mark).ToList();
        crosses.Count.ShouldBe(3);
        double Row(string word) => words.First(w => w.Text.StartsWith(word, StringComparison.Ordinal)).BoundingBox.Centroid.Y;
        bool In(Word w, UglyToad.PdfPig.Core.PdfRectangle column) => w.BoundingBox.Centroid.X > column.Left - 4 && w.BoundingBox.Centroid.X < column.Right + 4;
        crosses.Count(c => In(c, ordered)).ShouldBe(2);
        crosses.Count(c => In(c, delivered)).ShouldBe(1);
        var edge = Row("Randdämmstreifen");
        var screed = Row("Zementestrich");
        var foil = Row("PE-Folie");
        crosses.Count(c => In(c, ordered) && Math.Abs(c.BoundingBox.Centroid.Y - edge) < 10).ShouldBe(1);
        crosses.Count(c => In(c, ordered) && Math.Abs(c.BoundingBox.Centroid.Y - screed) < 6).ShouldBe(1);
        crosses.Single(c => In(c, delivered)).BoundingBox.Centroid.Y.ShouldBe(screed, 6);
        crosses.Count(c => Math.Abs(c.BoundingBox.Centroid.Y - foil) < 6).ShouldBe(0);

        // Durchgehend Formularschrift Liberation Sans (Bezeichnungen fett).
        var fonts = page.Letters.Select(l => l.FontName ?? string.Empty).Distinct().ToList();
        fonts.ShouldAllBe(f => f.Contains("Liberation", StringComparison.Ordinal), string.Join(", ", fonts));
        page.Letters.Where(l => "BEZEICHNUNG".Contains(l.Value, StringComparison.Ordinal) && l.PointSize < 8)
            .ShouldContain(l => (l.FontName ?? string.Empty).Contains("Bold", StringComparison.Ordinal));

        AssertClosedFrames(page);
        // Lange Lieferantennamen: kleiner gesetzt und nur an Wortgrenzen umbrochen, kein Trennstrich.
        words.Where(w => w.Text.StartsWith("Baustoffh", StringComparison.Ordinal)).Select(w => w.Text).ShouldBe(["Baustoffhandel"]);
        words.Single(w => w.Text == "Baustoffhandel").BoundingBox.Left.ShouldBeGreaterThan(words.Single(w => w.Text == "LIEFERANT").BoundingBox.Left - 4);

        // Hinweise und Unterschriften unten, darüber leere Zeilen zum Ergänzen bis die Seite gefüllt ist.
        var notes = words.First(w => w.Text == "HINWEISE").BoundingBox.Bottom;
        notes.ShouldBeLessThan(page.Height * 0.5);
        words.First(w => w.Text == "Erstellt").BoundingBox.Bottom.ShouldBeLessThan(page.Height * 0.15);
        Lines(page).Count(y => y > notes && y < screed).ShouldBeGreaterThan(8);
    }

    /// <summary>Waagrechte Linien der Tabelle (gefüllte Rechtecke oder Striche) als y-Werte.</summary>
    private static List<double> Lines(Page page) =>
        [.. page.Paths.SelectMany(p => p).SelectMany(p => p.Commands.OfType<UglyToad.PdfPig.Core.PdfSubpath.Line>()).Where(l => Math.Abs(l.From.Y - l.To.Y) < 0.1
            && Math.Abs(l.From.X - l.To.X) > 10).Select(l => Math.Round(l.From.Y, 1)).Distinct()];

    /// <summary>
    /// Alle Rahmen geschlossen: Jede feine waagrechte Linie, die an der linken oder rechten Kante des Formulars endet (Tabelle, Kopffelder,
    /// Lieferfelder, Hinweisfeld), trifft dort auf eine senkrechte Linie. Die rechten Kanten liegen alle auf derselben x-Position.
    /// Unterschriftslinien (unter dem Hinweisfeld), die kräftigeren Kopflinien und die Fußzeile unterhalb des Satzspiegels (Linie mit Quadrat in der
    /// Akzentfarbe) sind keine Rahmen, ebenso hinterlegte Flächen (Titelleisten, Zeilen im Wechsel grau).
    /// </summary>
    internal static void AssertClosedFrames(Page page, int minimumEdges = 20)
    {
        // Nur gezeichnete Linien: hinterlegte Flächen (graue Titelleisten, Zeilen im Wechsel) sind keine Rahmen.
        var all = page.Paths.Where(p => p.IsStroked && p.LineWidth <= 0.6).SelectMany(p => p.SelectMany(sp => sp.Commands.OfType<UglyToad.PdfPig.Core.PdfSubpath.Line>()))
            .Select(l => (X1: Math.Min(l.From.X, l.To.X), X2: Math.Max(l.From.X, l.To.X), Y1: Math.Min(l.From.Y, l.To.Y), Y2: Math.Max(l.From.Y, l.To.Y))).ToList();
        // Die Fußzeile beginnt mit der ersten waagrechten Linie über der Zeile „Gedruckt am“; ohne Fußzeile endet der Satzspiegel 2,4 cm über dem Rand.
        var stamp = page.GetWords().Where(w => w.Text == "Gedruckt").Select(w => w.BoundingBox.Top).DefaultIfEmpty(0).Min();
        var footer = stamp > 0
            ? all.Where(l => l.Y2 - l.Y1 < 0.1 && l.X2 - l.X1 > 5 && l.Y1 > stamp).Select(l => l.Y1).DefaultIfEmpty(2.4 / 2.54 * 72).Min() + 0.5
            : 2.4 / 2.54 * 72;
        var segments = all.Where(l => l.Y1 > footer).ToList();
        var cutoff = page.GetWords().FirstOrDefault(w => w.Text is "Erstellt" or "Kommissioniert")?.BoundingBox.Top + 10 ?? 0;
        var horizontal = segments.Where(l => l.Y2 - l.Y1 < 0.1 && l.X2 - l.X1 > 5 && l.Y1 > cutoff).ToList();
        var vertical = segments.Where(l => l.X2 - l.X1 < 0.1 && l.Y2 - l.Y1 > 5).ToList();
        horizontal.Count.ShouldBeGreaterThan(Math.Min(10, minimumEdges / 2));
        var left = horizontal.Min(l => l.X1);
        var right = horizontal.Max(l => l.X2);
        var checkedEdges = 0;
        foreach (var line in horizontal)
        {
            foreach (var (end, edge) in new[] { (line.X1, left), (line.X2, right) })
            {
                if (Math.Abs(end - edge) > 1)
                {
                    continue;
                }

                checkedEdges++;
                vertical.ShouldContain(v => Math.Abs(v.X1 - edge) < 1 && v.Y1 - 1 <= line.Y1 && v.Y2 + 1 >= line.Y1,
                    $"Rahmen bei y={line.Y1:0.0} an der {(edge == right ? "rechten" : "linken")} Kante offen");
            }
        }

        checkedEdges.ShouldBeGreaterThan(minimumEdges);
        var edges = string.Join(", ", vertical.Where(v => v.X1 > right - 5 || v.X1 < left + 5).Select(v => $"{v.X1:0.00}:{v.Y1:0}-{v.Y2:0}"));
        vertical.Where(v => v.X1 > right - 5).ShouldAllBe(v => Math.Abs(v.X1 - right) < 0.5, $"rechte Kante {right:0.00}, senkrechte Linien {edges}");
        vertical.Where(v => v.X1 < left + 5).ShouldAllBe(v => Math.Abs(v.X1 - left) < 0.5, $"linke Kante {left:0.00}, senkrechte Linien {edges}");
    }

    [Fact]
    public void EmptyForm_HasAllLabels_AndOnlyBlankRows()
    {
        var pdf = MaterialListForm.Render(new MaterialListSheet(Company, null, null, null, null, null, [], null, null, null, null));
        var text = PdfText.Of(pdf, "materialliste-leer");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBe(1);
        foreach (var label in Labels)
        {
            text.ShouldContain(label.Split(' ')[0]);
        }

        text.ShouldNotContain(MaterialListForm.Mark + " ");
        var page = document.GetPage(1);
        var head = page.GetWords().First(w => w.Text == "BEZEICHNUNG").BoundingBox.Bottom;
        var notes = page.GetWords().First(w => w.Text == "HINWEISE").BoundingBox.Top;
        Lines(page).Count(y => y < head && y > notes).ShouldBeGreaterThan(15);
        AssertClosedFrames(page);
    }

    [Fact]
    public void LongList_ContinuesOnFollowPages_WithRepeatedTableHead_AndNotesOnlyOnTheLastPage()
    {
        var items = Enumerable.Range(1, 70).Select(i => new MaterialListItem($"Dämmplatte EPS 035 Stärke {i} mm", i % 4 == 0 ? "für das Obergeschoss" : null,
            $"EPS-{i:000}", (i * 1000.5m).ToString("N2", PdfReport.German), "m²", "Baustoffe Nord", i % 2 == 0, i % 3 == 0)).ToList();
        var pdf = MaterialListForm.Render(Sheet(items, string.Join('\n', Enumerable.Repeat("Lagerplatz neben der Einfahrt, Anlieferung nur vormittags.", 4))));
        PdfText.Of(pdf, "materialliste-lang");
        using var document = PdfDocument.Open(pdf);
        var pages = document.GetPages().ToList();
        pages.Count.ShouldBeGreaterThan(1);
        for (var i = 0; i < pages.Count; i++)
        {
            var text = PageText(pages[i]);
            text.ShouldContain($"Blatt {i + 1} von {pages.Count}");
            foreach (var head in new[] { "NR.", "BEZEICHNUNG", "ART.-NR.", "MENGE", "EINHEIT", "LIEFERANT", "BESTELLT", "GELIEFERT" })
            {
                text.ShouldContain(head);
            }

            var last = i == pages.Count - 1;
            text.Contains("HINWEISE", StringComparison.Ordinal).ShouldBe(last);
            text.Contains("Erstellt durch", StringComparison.Ordinal).ShouldBe(last);
            text.Contains("Geprüft / bestellt durch", StringComparison.Ordinal).ShouldBe(last);
            text.Contains("BETRIEB", StringComparison.Ordinal).ShouldBe(i == 0);
            pages[i].Letters.ShouldAllBe(l => (l.FontName ?? string.Empty).Contains("Liberation", StringComparison.Ordinal));
            AssertClosedFrames(pages[i]);
        }

        // Jede Position genau einmal, Mengen ohne Zeilenumbruch (eine Zeile, ein Wort).
        var all = string.Join(' ', pages.Select(PageText));
        foreach (var item in items)
        {
            all.Split(' ').Count(w => w == item.ArticleNumber).ShouldBe(1, item.ArticleNumber);
            all.Split(' ').ShouldContain(item.Quantity!);
        }

        all.ShouldContain("Anlieferung nur vormittags.");
    }

    [Fact]
    public void LongNumbersAndUnits_StayOnOneLine()
    {
        var pdf = MaterialListForm.Render(Sheet([new("Fließestrich CA-C30", null, "FE-30-LOSE-SILO-2026", "999.999,99", "Kubikmeter", null, false, false)]));
        using var document = PdfDocument.Open(pdf);
        var words = document.GetPage(1).GetWords().ToList();
        words.ShouldContain(w => w.Text == "999.999,99");
        words.ShouldContain(w => w.Text == "Kubikmeter");
        var unit = words.Single(w => w.Text == "Kubikmeter").BoundingBox;
        var head = words.Single(w => w.Text == "EINHEIT").BoundingBox;
        unit.Left.ShouldBeGreaterThan(head.Left - 4);
        unit.Right.ShouldBeLessThan(words.Single(w => w.Text == "LIEFERANT").BoundingBox.Left);
    }

    [Fact]
    public void VeryLongNotes_StillRender()
    {
        var notes = string.Join('\n', Enumerable.Range(1, 120).Select(i => $"Hinweis {i}: Zufahrt über den Hof, Kran nicht möglich, Lagerplatz neben der Garage."));
        var pdf = MaterialListForm.Render(Sheet([new("Randdämmstreifen 8 mm", null, "RD-8", "12", "Rolle", null, false, false)], notes));
        using var document = PdfDocument.Open(pdf);
        var text = string.Join(' ', document.GetPages().Select(PageText));
        text.ShouldContain("Hinweis 1:");
        text.ShouldContain("Hinweis 120:");
        text.ShouldContain("Geprüft / bestellt durch");
    }
}

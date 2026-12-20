using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Materials;
using EstrichOne.Api.Tests.Support;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace EstrichOne.Api.Tests.Materials;

/// <summary>
/// Kommissionierliste zum schnellen Zusammensuchen: schlanker Kopf (Termin, Lager, Blatt, Firmenname rechts), je Bauvorhaben ein Block mit großer
/// Nummer und Strichcode rechts, wenige große Spalten (Kästchen, Menge, Einheit, Artikel, Lagerplatz), gleiche Artikel zusammengefasst und nach
/// Lagerplatz sortiert, Blöcke nicht geteilt, Sammelliste und Abschluss „Kommissioniert von / am / Geladen von“.
/// </summary>
public sealed class PickingListFormTests
{
    private static readonly PdfCompany Company = new("Estrichbau Beispiel GmbH", "Werkstraße 1", "12345", "Beispielstadt", "0123 4567", null, null);
    private const string Warehouse = "Lager Nord, Industriestraße 4, 84030 Ergolding";

    private static PickingItem Item(string name, decimal quantity, string unit, string? article, string? location = null, int group = 0, string? note = null) =>
        new(article is null ? "D:" + name.ToUpperInvariant() : "A:" + article, name, note, article, quantity, unit, location, group);

    private static PickingBlock Block(string number, string title, params PickingItem[] items) => new(number, title, "Beispielstadt", null, null, items);

    private static string PageText(Page page) => string.Join(' ', page.GetWords().Select(w => w.Text));

    [Fact]
    public void TwoProjects_HaveLargeBlocks_SortedByLocation_WithBarcodes_AndASummary()
    {
        var pdf = PickingListForm.Render(new PickingSheet(Company, "14.12.2026", Warehouse, "Erstellt am 08.12.2026 von Max Beispiel",
        [
            Block("2026-001", "Neubau Musterhaus",
                Item("Randdämmstreifen 8 mm", 12, "Rolle", "RD-8", "R10-01", note: "Lager Regal 4"),
                Item("Zementestrich CT-C25-F4 Sackware", 1250, "Sack", "ZE-25", "R2-03"),
                Item("Randdämmstreifen 8 mm", 8, "Rolle", "RD-8", "R10-01"),
                Item("Bewehrungsmatte Q188", 40, "Stk", null, group: 6),
                Item("PE-Folie 0,2 mm", 3, "Rolle", "PE-02", group: 4)) with { Notes = "Anlieferung bis 9 Uhr" },
            Block("2026-002", "Wohnanlage Beispielpark", Item("Randdämmstreifen 8 mm", 20, "Rolle", "RD-8", "R10-01"),
                Item("Zementestrich CT-C25-F4 Sackware", 800, "Sack", "ZE-25", "R2-03"),
                Item("Fließestrich CA-C30 lose", 999_999.99m, "Kubikmeter", "FE-30-LOSE-26")) with { Date = "15.12.2026" },
        ]));
        var text = PdfText.Of(pdf, "kommissionierliste-formular");
        using var document = PdfDocument.Open(pdf);
        foreach (var expected in new[]
        {
            "KOMMISSIONIERLISTE", "Estrichbau Beispiel GmbH", "LIEFER- / ABHOLTERMIN", "14.12.2026", "LAGER", Warehouse, "BLATT",
            "2 Bauvorhaben, 7 Positionen", "Erstellt am 08.12.2026 von Max Beispiel", "2026-001", "Neubau Musterhaus", "2026-002", "Wohnanlage Beispielpark",
            "Anlieferung bis 9 Uhr", "Termin 15.12.2026", "MENGE", "EINHEIT", "ARTIKEL", "LAGERPLATZ", "Art.-Nr. RD-8", "Lager Regal 4", "R10-01",
            "Sammelliste aller Bauvorhaben", "2026-001: 20, 2026-002: 20", "Kommissioniert von", "Geladen von",
        })
        {
            text.ShouldContain(expected);
        }

        // Keine Anschriften, Ansprechpartner, Preise oder Formularfelder ohne Nutzen beim Zusammensuchen.
        foreach (var absent in new[] { "ANSPRECHPARTNER", "LIEFERADRESSE", "FAHRZEUG", "LISTEN-NR.", "€", "GEPACKT", "Musterweg" })
        {
            text.ShouldNotContain(absent);
        }

        // Gleiche Artikel eines Bauvorhabens zusammengefasst (12 + 8 Rollen), sortiert nach Lagerplatz (R2 vor R10), ohne Lagerplatz nach Warengruppe.
        var first = document.GetPage(1);
        var words = first.GetWords().ToList();
        double Y(string word) => words.First(w => w.Text == word).BoundingBox.Centroid.Y;
        var edge = Y("Randdämmstreifen");
        words.Count(w => w.Text == "20" && Math.Abs(w.BoundingBox.Centroid.Y - edge) < 6).ShouldBe(1);
        Y("Zementestrich").ShouldBeGreaterThan(Y("Randdämmstreifen"));
        Y("Randdämmstreifen").ShouldBeGreaterThan(Y("PE-Folie"));
        Y("PE-Folie").ShouldBeGreaterThan(Y("Bewehrungsmatte"));

        // Menge groß und fett (12 pt), Artikel 11 pt.
        var quantity = first.Letters.Where(l => l.Value == "1").First(l => Math.Abs(l.BoundingBox.Centroid.Y - Y("Zementestrich")) < 6);
        quantity.PointSize.ShouldBeGreaterThanOrEqualTo(11.5);
        (quantity.FontName ?? string.Empty).ShouldContain("Bold");
        first.Letters.First(l => l.Value == "Z" && Math.Abs(l.BoundingBox.Centroid.Y - Y("Zementestrich")) < 6).PointSize.ShouldBeGreaterThanOrEqualTo(10.5);

        // Lange Mengen, Einheiten und Artikelnummern ohne Umbruch.
        var all = document.GetPages().SelectMany(p => p.GetWords()).ToList();
        all.ShouldContain(w => w.Text == "999.999,99");
        all.ShouldContain(w => w.Text == "Kubikmeter");
        all.ShouldContain(w => w.Text.Contains("FE-30-LOSE-26", StringComparison.Ordinal));

        // Je Bauvorhaben ein lesbarer Strichcode rechts im Blockkopf auf Höhe der Nummer; die Sammelliste hat keinen.
        var codes = document.GetPages().SelectMany(BarcodeReader.Read).ToList();
        codes.Select(c => c.Value).ShouldBe(["2026-001", "2026-002"], ignoreOrder: true);
        foreach (var page in document.GetPages())
        {
            foreach (var code in BarcodeReader.Read(page))
            {
                code.Bars.Left.ShouldBeGreaterThan(page.Width / 2);
                var number = page.GetWords().First(w => w.Text == code.Value);
                code.Bars.Bottom.ShouldBeLessThan(number.BoundingBox.Top);
                code.Bars.Top.ShouldBeGreaterThan(number.BoundingBox.Bottom);
            }

            page.Letters.ShouldAllBe(l => (l.FontName ?? string.Empty).Contains("Liberation", StringComparison.Ordinal));
        }

        // Abhakkästchen: je Position ein leeres Quadrat (etwa 4,5 mm) links.
        var boxes = BoxesOn(first);
        boxes.Count.ShouldBeGreaterThanOrEqualTo(4);
        boxes.ShouldAllBe(b => b.Left < 60);
    }

    [Fact]
    public void WithoutLocations_HasNoLocationColumn_AndOneProjectHasNoSummary()
    {
        var pdf = PickingListForm.Render(new PickingSheet(Company, null, Warehouse, null,
            [Block("2026-003", "Anbau Ahornweg", Item("PE-Folie 0,2 mm", 3, "Rolle", "PE-02"), Item("Estrichfaser PP 12 mm", 2, "Beutel", null))]));
        var text = PdfText.Of(pdf);
        text.ShouldNotContain("LAGERPLATZ");
        text.ShouldNotContain("Sammelliste");
        text.ShouldContain("1 Bauvorhaben, 2 Positionen");
        text.ShouldContain("Kommissioniert von");
    }

    [Fact]
    public void Blocks_StayOnOnePage_AndLongBlocksRepeatTheirHead()
    {
        var blocks = Enumerable.Range(1, 3).Select(b => Block($"2026-01{b}", $"Bauvorhaben {b}",
            [.. Enumerable.Range(1, 15).Select(i => Item($"Material {i:00} für Bauvorhaben {b}", i * 3, "Sack", $"M-{b}-{i:00}", $"A{i:00}"))]))
            .Append(Block("2026-099", "Großbaustelle Beispielpark",
                [.. Enumerable.Range(1, 40).Select(i => Item($"Dämmplatte EPS 035 Stärke {i * 5} mm", i, "m²", $"EPS-{i:000}", $"C{i:00}"))]))
            .ToList();
        var pdf = PickingListForm.Render(new PickingSheet(Company, "14.12.2026", Warehouse, null, blocks));
        PdfText.Of(pdf, "kommissionierliste-lang");
        using var document = PdfDocument.Open(pdf);
        var pages = document.GetPages().ToList();
        pages.Count.ShouldBeGreaterThan(3);

        // Kurze Blöcke: alle Positionen auf demselben Blatt wie ihr Kopf.
        foreach (var block in blocks.Take(3))
        {
            var holder = pages.Single(p => p.GetWords().Any(w => w.Text == block.Number));
            foreach (var item in block.Items)
            {
                PageText(holder).ShouldContain(item.ArticleNumber!);
            }
        }

        // Langer Block: Kopf mit Nummer und Spaltenkopf auch auf dem Folgeblatt, vor der ersten Position.
        var big = pages.Where(p => p.GetWords().Any(w => w.Text == "2026-099")).ToList();
        big.Count.ShouldBeGreaterThanOrEqualTo(2);
        foreach (var page in big)
        {
            var words = page.GetWords().ToList();
            var number = words.First(w => w.Text == "2026-099").BoundingBox.Bottom;
            var head = words.First(w => w.Text == "MENGE").BoundingBox.Bottom;
            words.Where(w => w.Text.StartsWith("EPS-", StringComparison.Ordinal)).ShouldAllBe(w => w.BoundingBox.Top < head && w.BoundingBox.Top < number);
        }

        // Jede Position des langen Blocks genau einmal (keine mitwiederholten Zeilen unter dem Kopf).
        var numbers = big.SelectMany(p => p.GetWords()).Where(w => w.Text.StartsWith("EPS-", StringComparison.Ordinal)).Select(w => w.Text).ToList();
        numbers.Count.ShouldBe(40);
        numbers.Distinct().Count().ShouldBe(40);

        // Abschluss genau einmal, direkt unter dem letzten Bauvorhaben; danach nur noch die Sammelliste.
        var signed = pages.Where(p => PageText(p).Contains("Kommissioniert von", StringComparison.Ordinal)).ToList();
        signed.ShouldHaveSingleItem().Number.ShouldBeGreaterThanOrEqualTo(big[^1].Number);
        pages.Where(p => p.Number > signed[0].Number).ShouldAllBe(p => !p.GetWords().Any(w => w.Text == "2026-099"));
        PageText(pages[^1]).ShouldContain("Aufteilung");

        PageText(pages[0]).ShouldContain($"1 von {pages.Count}");
    }

    [Fact]
    public void NoPositions_SaysSo()
    {
        var text = PdfText.Of(PickingListForm.Render(new PickingSheet(Company, "08.12.2026", Warehouse, null, [])));
        text.ShouldContain("Keine Positionen für diese Auswahl.");
        text.ShouldContain("Kommissioniert von");
        text.ShouldContain(Warehouse);
    }

    [Fact]
    public void Arrange_MergesSameArticles_AndSortsLikeAWalkThroughTheWarehouse()
    {
        var arranged = PickingListForm.Arrange(
        [
            Item("Folie", 1, "Rolle", "F-1", group: 4),
            Item("Sand", 2, "t", "S-1", "R10"),
            Item("Zement", 3, "Sack", "Z-1", "R2", note: "Palette oben"),
            Item("Zement", 4, "sack", "Z-1", "R2", note: "Palette oben"),
            Item("Dämmung", 5, "m²", "D-1", group: 3),
            Item("Zement", 1, "Big Bag", "Z-1", "R2"),
        ]);
        arranged.Select(i => (i.Description, i.Quantity, i.Unit)).ShouldBe(
        [
            ("Zement", 7m, "Sack"), ("Zement", 1m, "Big Bag"), ("Sand", 2m, "t"), ("Dämmung", 5m, "m²"), ("Folie", 1m, "Rolle"),
        ]);
        arranged[0].Note.ShouldBe("Palette oben");
    }

    /// <summary>Leere, etwa quadratische Rahmen von 3,5 bis 6 mm Kantenlänge (Abhakkästchen).</summary>
    private static List<UglyToad.PdfPig.Core.PdfRectangle> BoxesOn(Page page)
    {
        var lines = page.Paths.Where(p => p.IsStroked).SelectMany(p => p.SelectMany(sp => sp.Commands.OfType<UglyToad.PdfPig.Core.PdfSubpath.Line>()))
            .Select(l => (l.From, l.To)).ToList();
        var horizontal = lines.Where(l => Math.Abs(l.From.Y - l.To.Y) < 0.1 && Math.Abs(l.From.X - l.To.X) is > 3.5 * 72 / 25.4 and < 6 * 72 / 25.4).ToList();
        var boxes = new List<UglyToad.PdfPig.Core.PdfRectangle>();
        foreach (var top in horizontal)
        {
            var left = Math.Min(top.From.X, top.To.X);
            var right = Math.Max(top.From.X, top.To.X);
            var bottom = horizontal.FirstOrDefault(b => b != top && Math.Abs(Math.Min(b.From.X, b.To.X) - left) < 0.5 && Math.Abs(Math.Max(b.From.X, b.To.X) - right) < 0.5
                && top.From.Y - b.From.Y is > 3 * 72 / 25.4 and < 6.5 * 72 / 25.4);
            if (bottom != default)
            {
                boxes.Add(new UglyToad.PdfPig.Core.PdfRectangle(left, bottom.From.Y, right, top.From.Y));
            }
        }

        return boxes;
    }
}

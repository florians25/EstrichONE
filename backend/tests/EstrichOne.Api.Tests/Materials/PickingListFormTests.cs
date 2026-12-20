using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Materials;
using EstrichOne.Api.Tests.Support;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace EstrichOne.Api.Tests.Materials;

/// <summary>
/// Kommissionierliste als Formular: Kopffelder, je Bauakte ein gerahmter Block mit Spaltenkopf (auf Folgeseiten wiederholt, nie allein am
/// Seitenende), Zusammenstellung je Material über alle Bauakten, Hinweisfeld und Unterschriften, geschlossene Rahmen, nur Formularschrift Liberation Sans.
/// </summary>
public sealed class PickingListFormTests
{
    private static readonly PdfCompany Company = new("Estrichbau Beispiel GmbH", "Werkstraße 1", "12345", "Beispielstadt", "0123 4567", null, null);

    private static PickingItem Item(string name, decimal quantity, string unit, string? article, string? detail = null) =>
        new(article is null ? "D:" + name.ToUpperInvariant() : "A:" + article, name, detail, article, quantity, unit);

    private static PickingBlock Block(string project, params PickingItem[] items) =>
        new(project, "Musterweg 12, 12345 Beispielstadt", "14.12.2026", "Herr Muster\n0123 456789", null, items, ProjectNumber: project.Split(' ')[0]);

    private static string PageText(Page page) => string.Join(' ', page.GetWords().Select(w => w.Text));

    [Fact]
    public void SeveralBauakten_HaveBlocks_AndTheSummaryAddsUpEachMaterial()
    {
        var pdf = PickingListForm.Render(new PickingSheet(Company, "08.12.2026", "Max Beispiel", "Angefordert",
        [
            Block("2026-001 Neubau Musterhaus", Item("Randdämmstreifen 8 mm", 12, "Rolle", "RD-8", "Lager Regal 4"),
                Item("Zementestrich CT-C25-F4 Sackware", 1250, "Sack", "ZE-25")) with { Notes = "Anlieferung bis 9 Uhr" },
            Block("2026-002 Wohnanlage Beispielpark", Item("Randdämmstreifen 8 mm", 20, "Rolle", "RD-8"), Item("Zementestrich CT-C25-F4 Sackware", 800, "Sack", "ZE-25"),
                Item("Bewehrungsmatte Q188", 40, "Stk", null), Item("Fließestrich CA-C30 lose", 999_999.99m, "Kubikmeter", "FE-30-LOSE-26")),
        ]));
        var text = PdfText.Of(pdf, "kommissionierliste-formular");
        using var document = PdfDocument.Open(pdf);
        document.NumberOfPages.ShouldBeLessThanOrEqualTo(2);
        foreach (var expected in new[]
        {
            "KOMMISSIONIERLISTE", "BETRIEB", "LADETAG / DATUM", "FAHRZEUG / KOLONNE", "ERSTELLT VON", "LISTEN-NR.", "AUSWAHL", "Angefordert, 2 Bauakten, 6 Positionen",
            "BAUAKTE / BAUVORHABEN", "2026-001 Neubau Musterhaus", "2026-002 Wohnanlage Beispielpark", "LIEFERTERMIN", "14.12.2026", "LIEFERADRESSE",
            "Musterweg 12, 12345 Beispielstadt", "ANSPRECHPARTNER VOR ORT", "Herr Muster", "HINWEISE", "Anlieferung bis 9 Uhr", "Lager Regal 4",
            "NR.", "BEZEICHNUNG", "ART.-NR.", "MENGE", "EINHEIT", "GEPACKT", "ZUSAMMENSTELLUNG", "GESAMT", "BAUAKTEN", "BEREIT",
            "Kommissioniert durch", "Geprüft / verladen durch", "Ort, Datum, Unterschrift", $"Blatt 1 von {document.NumberOfPages}", "Estrichbau Beispiel GmbH", "08.12.2026", "Max Beispiel",
        })
        {
            text.ShouldContain(expected);
        }

        // Je Bauakte ein Strichcode mit der Bauvorhaben-Nr., rechts neben dem Liefertermin.
        var codes = document.GetPages().SelectMany(BarcodeReader.Read).ToList();
        codes.Select(c => c.Value).ShouldBe(["2026-001", "2026-002"], ignoreOrder: true);
        foreach (var termin in document.GetPage(1).GetWords().Where(w => w.Text == "LIEFERTERMIN"))
        {
            codes.ShouldContain(c => c.Bars.Left > termin.BoundingBox.Right + 20 && c.Bars.Top > termin.BoundingBox.Bottom - 40 && c.Bars.Bottom < termin.BoundingBox.Top);
        }

        // Kein Lagerplatz im Materialstamm: keine Spalte dafür; Fahrzeug und Listen-Nr. bleiben leer.
        text.ShouldNotContain("LAGERPLATZ ");
        var page = document.GetPage(1);
        var words = page.GetWords().ToList();
        words.Count(w => w.Text == "GEPACKT").ShouldBe(2);

        // Zusammenstellung: 12 + 20 Rollen, 1.250 + 800 Sack, je in zwei Bauakten.
        var summary = words.Single(w => w.Text == "ZUSAMMENSTELLUNG").BoundingBox.Bottom;
        var below = words.Where(w => w.BoundingBox.Top < summary).ToList();
        double Line(string word) => below.First(w => w.Text == word).BoundingBox.Centroid.Y;
        var edge = Line("RD-8");
        var screed = Line("ZE-25");
        below.Count(w => w.Text == "32" && Math.Abs(w.BoundingBox.Centroid.Y - edge) < 3).ShouldBe(1);
        below.Count(w => w.Text == "2.050" && Math.Abs(w.BoundingBox.Centroid.Y - screed) < 3).ShouldBe(1);
        below.Count(w => w.Text == "2").ShouldBeGreaterThanOrEqualTo(2);

        // Zahlen, Einheiten und Artikelnummern ohne Umbruch und ohne Trennstrich.
        words.ShouldContain(w => w.Text == "999.999,99");
        words.ShouldContain(w => w.Text == "Kubikmeter");
        words.ShouldContain(w => w.Text == "FE-30-LOSE-26");

        foreach (var each in document.GetPages())
        {
            each.Letters.ShouldAllBe(l => (l.FontName ?? string.Empty).Contains("Liberation", StringComparison.Ordinal));
            MaterialListFormTests.AssertClosedFrames(each, each.Number == 1 ? 20 : 2);
        }
    }

    [Fact]
    public void ManyPositions_RepeatBlockAndColumnHead_OnFollowPages_AndNeverLeaveTheHeadAlone()
    {
        var blocks = Enumerable.Range(1, 6).Select(b => Block($"2026-00{b} Bauvorhaben {b}",
            [.. Enumerable.Range(1, 6 + (b * 3)).Select(i => Item($"Dämmplatte EPS 035 Stärke {i * 5} mm", i * 3, "m²", $"EPS-{i:000}"))])).ToList();
        var pdf = PickingListForm.Render(new PickingSheet(Company, "08.12.2026", "Max Beispiel", "Angefordert", blocks));
        PdfText.Of(pdf, "kommissionierliste-lang");
        using var document = PdfDocument.Open(pdf);
        var pages = document.GetPages().ToList();
        pages.Count.ShouldBeGreaterThan(2);
        var blocksSeen = new HashSet<string>();
        for (var i = 0; i < pages.Count; i++)
        {
            var text = PageText(pages[i]);
            text.ShouldContain($"Blatt {i + 1} von {pages.Count}");
            var last = i == pages.Count - 1;
            text.Contains("Kommissioniert durch", StringComparison.Ordinal).ShouldBe(last);
            pages[i].Letters.ShouldAllBe(l => (l.FontName ?? string.Empty).Contains("Liberation", StringComparison.Ordinal));
            MaterialListFormTests.AssertClosedFrames(pages[i], last ? 2 : 20);

            // Jeder Spaltenkopf hat auf derselben Seite direkt darunter eine Position.
            var words = pages[i].GetWords().ToList();
            foreach (var head in words.Where(w => w.Text is "GEPACKT" or "BEREIT"))
            {
                words.Count(w => int.TryParse(w.Text, out var n) && n > 0 && w.BoundingBox.Left < head.BoundingBox.Left - 300
                    && w.BoundingBox.Top < head.BoundingBox.Bottom && w.BoundingBox.Top > head.BoundingBox.Bottom - 30)
                    .ShouldBeGreaterThan(0, $"Blatt {i + 1}: Kopf ohne Position");
            }

            // Ein Block, der auf dem Blatt fortgesetzt wird, steht mit seinen Angaben und dem Spaltenkopf oben.
            foreach (var block in blocks.Where(b => text.Contains(b.Project, StringComparison.Ordinal)))
            {
                blocksSeen.Add(block.Project);
            }

            if (i > 0 && text.Contains("GEPACKT", StringComparison.Ordinal))
            {
                text.IndexOf("BAUAKTE / BAUVORHABEN", StringComparison.Ordinal).ShouldBeInRange(0, text.IndexOf("GEPACKT", StringComparison.Ordinal));
            }
        }

        blocksSeen.Count.ShouldBe(blocks.Count);
        var all = string.Join(' ', pages.Select(PageText));
        all.ShouldContain("ZUSAMMENSTELLUNG");
        // Zusammenstellung: EPS-001 kommt in allen sechs Bauakten vor, 6 x 3 m².
        all.ShouldContain("Dämmplatte EPS 035 Stärke 5 mm EPS-001 18 m² 6");
    }

    [Fact]
    public void NoPositions_SaysSo_AndKeepsTheForm()
    {
        var pdf = PickingListForm.Render(new PickingSheet(Company, "08.12.2026", null, "Angefordert", []));
        var text = PdfText.Of(pdf);
        text.ShouldContain("Keine Positionen für diese Auswahl.");
        text.ShouldContain("Kommissioniert durch");
        text.ShouldContain("FAHRZEUG / KOLONNE");
        using var document = PdfDocument.Open(pdf);
        MaterialListFormTests.AssertClosedFrames(document.GetPage(1), 4);
    }
}

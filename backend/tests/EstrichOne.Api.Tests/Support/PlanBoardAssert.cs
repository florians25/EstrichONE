using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace EstrichOne.Api.Tests.Support;

/// <summary>
/// Prüfungen für die Plantafel als PDF: keine zwei Wörter überlagern sich, auf jeder Seite steht der Rasterkopf (erste Spalte und Wochentage),
/// und kein Wort im Raster ragt über eine Spaltenlinie oder den rechten Rand des Rasters.
/// </summary>
public static partial class PlanBoardAssert
{
    [GeneratedRegex("^(Mo|Di|Mi|Do|Fr|Sa|So)$")]
    private static partial Regex Weekday();

    /// <summary>Rand links und rechts im ERP-Formularstil (1,2 cm) in Punkt.</summary>
    private const double Margin = 1.2 / 2.54 * 72;

    /// <summary>Zellenabstand links in Punkt (Abstand der Kopfwörter zur Spaltenlinie).</summary>
    private const double Padding = 2.5;

    public static void Grid(byte[] pdf, string sample, string laneCaption, IReadOnlyList<string> header)
    {
        using var document = PdfDocument.Open(pdf);
        foreach (var page in document.GetPages())
        {
            var words = page.GetWords().ToList();
            var at = $"{sample}, Seite {page.Number}";
            NoOverlap(words, at);

            // Rasterköpfe: Bezeichnung der ersten Spalte mit Wochentagen auf derselben Grundlinie.
            var heads = words.Where(w => w.Text == laneCaption)
                .Select(caption => (Caption: caption, Days: words.Where(w => Weekday().IsMatch(w.Text) && Math.Abs(w.BoundingBox.Bottom - caption.BoundingBox.Bottom) < 1.5)
                    .OrderBy(w => w.BoundingBox.Left).ToList()))
                .Where(h => h.Days.Count > 0).OrderByDescending(h => h.Caption.BoundingBox.Bottom).ToList();
            // Nur die letzte Seite darf ohne Raster sein, wenn dort allein die Legende steht.
            if (heads.Count == 0 && page.Number == document.NumberOfPages && words.Any(w => w.Text == "Legende"))
            {
                continue;
            }

            heads.ShouldNotBeEmpty($"{at}: Rasterkopf fehlt");
            var text = string.Join(' ', words.Select(w => w.Text));
            foreach (var expected in header)
            {
                text.ShouldContain(expected, customMessage: $"{at}: Rasterkopf");
            }

            var right = page.Width - Margin;
            var footer = 2.2 / 2.54 * 72;
            for (var h = 0; h < heads.Count; h++)
            {
                var (caption, days) = heads[h];
                var top = caption.BoundingBox.Bottom - 2;
                var bottom = h + 1 < heads.Count ? heads[h + 1].Caption.BoundingBox.Top + 4 : footer;
                // Ende des Rasters: Überschrift der nächsten Woche oder Legende am linken Rand.
                // „KW“ auch zusammen mit der Wochennummer: Im kräftigen Schnitt ist der Wortabstand schmal, PdfPig zieht Wörter dann zusammen.
                var end = words.Where(w => (w.Text.StartsWith("KW", StringComparison.Ordinal) || w.Text == "Legende") && w.BoundingBox.Top < top && w.BoundingBox.Bottom > bottom)
                    .Select(w => w.BoundingBox.Top).DefaultIfEmpty(bottom).Max();
                var lines = days.Select(d => d.BoundingBox.Left - Padding).ToList();
                lines[0].ShouldBeGreaterThan(Margin + 10, at);
                foreach (var word in words.Where(w => w.BoundingBox.Top < top && w.BoundingBox.Bottom > end + 0.5))
                {
                    var box = word.BoundingBox;
                    box.Left.ShouldBeGreaterThanOrEqualTo(Margin - 0.5, $"{at}: „{word.Text}“ links außerhalb des Rasters");
                    box.Right.ShouldBeLessThanOrEqualTo(right + 0.5, $"{at}: „{word.Text}“ rechts außerhalb des Rasters");
                    foreach (var line in lines)
                    {
                        (box.Left < line - 0.5 && box.Right > line + 0.5).ShouldBeFalse($"{at}: „{word.Text}“ ragt über die Spaltenlinie bei {line:0.0} pt");
                    }
                }
            }
        }
    }

    /// <summary>Keine zwei Wörter einer Seite überlagern sich (Toleranz 0,5 pt).</summary>
    public static void NoOverlap(IReadOnlyList<Word> words, string at)
    {
        for (var i = 0; i < words.Count; i++)
        {
            for (var j = i + 1; j < words.Count; j++)
            {
                var a = words[i].BoundingBox;
                var b = words[j].BoundingBox;
                var overlap = a.Left < b.Right - 0.5 && b.Left < a.Right - 0.5 && a.Bottom < b.Top - 0.5 && b.Bottom < a.Top - 0.5;
                overlap.ShouldBeFalse($"{at}: „{words[i].Text}“ überlagert „{words[j].Text}“");
            }
        }
    }
}

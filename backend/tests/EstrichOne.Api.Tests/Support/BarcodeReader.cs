using EstrichOne.Api.Infrastructure.Pdf;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace EstrichOne.Api.Tests.Support;

/// <summary>
/// Liest Code-128-Strichcodes aus den gefüllten Rechtecken einer PDF-Seite (PdfPig): Striche gleicher Höhe und Lage werden zu einem Code
/// zusammengefasst, die Breiten in Module umgerechnet und unabhängig vom Encoder dekodiert (Muster, Prüfzeichen, Zeichensätze B und C).
/// </summary>
public static class BarcodeReader
{
    public const double Mm = 72 / 25.4;

    /// <summary>Gefundener Code: Klartext, Umriss der Striche, Modulbreite und Strichhöhe in mm.</summary>
    public sealed record Found(string Value, PdfRectangle Bars, double ModuleMm, double HeightMm);

    public static IReadOnlyList<Found> Read(Page page)
    {
        var bars = page.Paths.Where(p => p.IsFilled).Select(p => p.GetBoundingRectangle()).OfType<PdfRectangle>()
            .Where(b => b.Height > 10 * Mm && b.Width < 2.5 * Mm)
            .ToList();
        var result = new List<Found>();
        foreach (var group in bars.GroupBy(b => (Math.Round(b.Bottom), Math.Round(b.Top))))
        {
            var sorted = group.OrderBy(b => b.Left).ToList();
            // Getrennte Codes auf gleicher Höhe: Lücke über 5 mm trennt.
            var run = new List<PdfRectangle> { sorted[0] };
            for (var i = 1; i <= sorted.Count; i++)
            {
                if (i == sorted.Count || sorted[i].Left - run[^1].Right > 5 * Mm)
                {
                    if (Decode(run) is { } found)
                    {
                        result.Add(found);
                    }

                    if (i < sorted.Count)
                    {
                        run = [sorted[i]];
                    }
                }
                else
                {
                    run.Add(sorted[i]);
                }
            }
        }

        return result;
    }

    private static Found? Decode(List<PdfRectangle> bars)
    {
        if (bars.Count < 10)
        {
            return null;
        }

        var widths = new List<double>();
        for (var i = 0; i < bars.Count; i++)
        {
            widths.Add(bars[i].Width);
            if (i + 1 < bars.Count)
            {
                widths.Add(bars[i + 1].Left - bars[i].Right);
            }
        }

        var module = (bars[^1].Right - bars[0].Left) / Math.Round((bars[^1].Right - bars[0].Left) / widths.Min());
        var modules = widths.Select(w => (int)Math.Round(w / module)).ToList();
        if (modules.Any(m => m is < 1 or > 4))
        {
            return null;
        }

        var text = Decode(modules);
        return text is null ? null : new Found(text, new PdfRectangle(bars[0].Left, bars.Min(b => b.Bottom), bars[^1].Right, bars.Max(b => b.Top)),
            module / Mm, bars.Min(b => b.Height) / Mm);
    }

    /// <summary>Dekodiert Modulbreiten (Strich, Lücke, ...) zu Klartext; null bei ungültigem Muster oder falschem Prüfzeichen.</summary>
    public static string? Decode(IReadOnlyList<int> modules)
    {
        if ((modules.Count - 7) % 6 != 0)
        {
            return null;
        }

        var lookup = Code128.Patterns.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i);
        var symbols = new List<int>();
        for (var i = 0; i + 6 <= modules.Count - 7; i += 6)
        {
            if (!lookup.TryGetValue(string.Concat(modules.Skip(i).Take(6)), out var symbol))
            {
                return null;
            }

            symbols.Add(symbol);
        }

        if (string.Concat(modules.Skip(modules.Count - 7)) != Code128.Patterns[Code128.Stop] || symbols.Count < 2)
        {
            return null;
        }

        var check = symbols[^1];
        var data = symbols.Take(symbols.Count - 1).ToList();
        var sum = data[0];
        for (var i = 1; i < data.Count; i++)
        {
            sum += data[i] * i;
        }

        if (sum % 103 != check)
        {
            return null;
        }

        var set = data[0] switch { Code128.StartB => 'B', Code128.StartC => 'C', _ => '?' };
        if (set == '?')
        {
            return null;
        }

        var text = new System.Text.StringBuilder();
        foreach (var s in data.Skip(1))
        {
            if (set == 'B' && s == Code128.CodeC)
            {
                set = 'C';
            }
            else if (set == 'C' && s == Code128.CodeB)
            {
                set = 'B';
            }
            else if (set == 'C' && s < 100)
            {
                text.Append(s.ToString("00", System.Globalization.CultureInfo.InvariantCulture));
            }
            else if (set == 'B' && s < 95)
            {
                text.Append((char)(s + 32));
            }
            else
            {
                return null;
            }
        }

        return text.ToString();
    }
}

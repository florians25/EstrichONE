using UglyToad.PdfPig;

namespace EstrichOne.Api.Tests.Support;

/// <summary>Text erzeugter PDFs für Prüfungen (PdfPig); legt die Datei auf Wunsch zur Sichtprüfung ab (ESTRICHONE_PDF_SAMPLES).</summary>
public static class PdfText
{
    public static string Of(byte[] pdf, string? sampleName = null)
    {
        if (sampleName is not null && Environment.GetEnvironmentVariable("ESTRICHONE_PDF_SAMPLES") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, sampleName + ".pdf"), pdf);
        }

        using var document = PdfDocument.Open(pdf);
        return string.Join('\n', document.GetPages().Select(p => string.Join(' ', p.GetWords().Select(w => w.Text))));
    }

    /// <summary>
    /// Text in Reihenfolge des Inhalts (Zelle für Zelle), Leerraum zusammengefasst, ohne weiche Trennstriche. Im ERP-Formularstil stehen
    /// Bezeichnungen als „Baustelle:“ über dem Wert; der Doppelpunkt entfällt hier, damit Bezeichnung und Wert als „Baustelle Am Anger 7“
    /// geprüft werden können.
    /// </summary>
    public static string Flow(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return Labels(string.Join(' ', document.GetPages().Select(p => UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(p))));
    }

    /// <summary>Leerraum zusammenfassen, weiche Trennstriche und den Doppelpunkt hinter Bezeichnungen („Status:“) entfernen.</summary>
    public static string Labels(string text) => System.Text.RegularExpressions.Regex.Replace(
        System.Text.RegularExpressions.Regex.Replace(text.Replace("\u00AD", string.Empty, StringComparison.Ordinal), @"\s+", " "), @"(?<=[\p{L}\p{N}).]):(?= )", string.Empty);

    /// <summary>
    /// Doppelte Angaben im Feldraster: Bezeichnungen („Status:“), die mehrfach vorkommen, und Werte (erste Zeile unter der Bezeichnung),
    /// die unter verschiedenen Bezeichnungen stehen. Kurze Werte (ja, nein, nicht erfasst), Datum und Uhrzeit zählen nicht.
    /// <paramref name="until"/>: nur der Text bis zu dieser Überschrift (z. B. die Basisdaten vor der Dokumentation).
    /// </summary>
    public static IReadOnlyList<string> Duplicates(byte[] pdf, string? until = null)
    {
        using var document = PdfDocument.Open(pdf);
        var text = string.Join('\n', document.GetPages().Select(p => UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(p)))
            .Replace("\u00AD", string.Empty, StringComparison.Ordinal);
        if (until is not null && text.IndexOf(until, StringComparison.Ordinal) is > 0 and var end)
        {
            text = text[..end];
        }

        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var pairs = new List<(string Label, string Value)>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].EndsWith(':') && i + 1 < lines.Count && !lines[i + 1].EndsWith(':'))
            {
                pairs.Add((lines[i].TrimEnd(':'), lines[i + 1]));
            }
        }

        var trivial = new System.Text.RegularExpressions.Regex(@"^(ja|nein|nicht erfasst|ohne|\S{0,3}|[\d.,: ]+( Uhr)?)$");
        return
        [
            .. pairs.GroupBy(p => p.Label).Where(g => g.Count() > 1).Select(g => $"Bezeichnung „{g.Key}“ {g.Count()}-mal"),
            .. pairs.Where(p => !trivial.IsMatch(p.Value)).GroupBy(p => p.Value).Where(g => g.Select(p => p.Label).Distinct().Count() > 1)
                .Select(g => $"Wert „{g.Key}“ unter {string.Join(", ", g.Select(p => p.Label))}"),
        ];
    }
}

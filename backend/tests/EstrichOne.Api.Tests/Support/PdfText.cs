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
}

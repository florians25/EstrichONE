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
}

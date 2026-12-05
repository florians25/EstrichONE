using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace EstrichOne.Api.Modules.Lexware;

/// <summary>Art einer Datei aus Lexware Office, erkannt am Inhalt (nicht am gemeldeten Content-Type).</summary>
public enum LexwareFileKind
{
    Other,
    Pdf,
    Jpeg,
    Png,
}

/// <summary>
/// Dateien der Belege aus Lexware Office für die Anzeige: Erkennung am Inhalt und Zusammenstellung mehrerer Dateien
/// (PDF-Seiten, Fotos und Scans als JPG oder PNG) zu einem PDF. Es wird nichts gespeichert.
/// </summary>
public static class LexwareFiles
{
    /// <summary>Höchstens so viele Dateien eines Eingangsbelegs werden zusammengestellt.</summary>
    public const int MaxFiles = 20;

    public static LexwareFileKind Kind(ReadOnlySpan<byte> content)
    {
        // Manche Erzeuger setzen vor „%PDF-“ ein paar Bytes (BOM, Leerzeichen); PDF-Leser erlauben das in den ersten 1024 Bytes.
        var head = content[..Math.Min(content.Length, 1024)];
        if (head.IndexOf("%PDF-"u8) >= 0)
        {
            return LexwareFileKind.Pdf;
        }

        if (content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF)
        {
            return LexwareFileKind.Jpeg;
        }

        return content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? LexwareFileKind.Png : LexwareFileKind.Other;
    }

    /// <summary>
    /// Stellt PDF-Dateien und Bilder in der gegebenen Reihenfolge zu einem PDF zusammen (Bilder je auf einer A4-Seite, an
    /// die Seite angepasst, Hoch- oder Querformat nach dem Bild). Lässt sich eine Datei nicht lesen, fehlt sie im Ergebnis;
    /// gelingt keine, ist das Ergebnis <c>null</c>.
    /// </summary>
    public static byte[]? Combine(IReadOnlyList<byte[]> parts)
    {
        using var result = new PdfDocument();
        result.Info.Title = "Beleg";
        foreach (var part in parts)
        {
            try
            {
                switch (Kind(part))
                {
                    case LexwareFileKind.Pdf:
                        AddPdf(result, part);
                        break;
                    case LexwareFileKind.Jpeg or LexwareFileKind.Png:
                        AddImage(result, part);
                        break;
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // Beschädigte oder geschützte Datei: die übrigen trotzdem zeigen.
            }
        }

        if (result.PageCount == 0)
        {
            return null;
        }

        using var output = new MemoryStream();
        result.Save(output, closeStream: false);
        return output.ToArray();
    }

    private static void AddPdf(PdfDocument result, byte[] content)
    {
        using var input = new MemoryStream(content, writable: false);
        using var source = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        foreach (var page in source.Pages)
        {
            result.AddPage(page);
        }
    }

    private static void AddImage(PdfDocument result, byte[] content)
    {
        // Aufrichten nach EXIF, sRGB, JPEG: dieselbe Vorbereitung wie bei Fotos in allen Ausdrucken; lang genug für lesbare Belege.
        var prepared = Infrastructure.Pdf.PdfImages.PreparePhoto(content, maxEdge: 2800).Image
            ?? throw new InvalidDataException("Bild nicht lesbar.");
        using var input = new MemoryStream(prepared.Content, writable: false);
        using var image = XImage.FromStream(input);
        var landscape = prepared.Width > prepared.Height;
        var page = result.AddPage();
        page.Width = XUnit.FromMillimeter(landscape ? 297 : 210);
        page.Height = XUnit.FromMillimeter(landscape ? 210 : 297);
        var margin = XUnit.FromMillimeter(10).Point;
        var width = page.Width.Point - (2 * margin);
        var height = page.Height.Point - (2 * margin);
        var scale = Math.Min(width / Math.Max(1, prepared.Width), height / Math.Max(1, prepared.Height));
        var drawWidth = prepared.Width * scale;
        var drawHeight = prepared.Height * scale;
        using var graphics = XGraphics.FromPdfPage(page);
        graphics.DrawImage(image, margin + ((width - drawWidth) / 2), margin + ((height - drawHeight) / 2), drawWidth, drawHeight);
    }
}

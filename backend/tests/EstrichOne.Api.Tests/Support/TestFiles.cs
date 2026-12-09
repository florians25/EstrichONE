using NetVips;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace EstrichOne.Api.Tests.Support;

/// <summary>Gültige Testdateien (PDF mit Text, JPEG, PNG), z. B. für Belege aus Lexware Office.</summary>
public static class TestFiles
{
    /// <summary>PDF mit einer Seite je Zeile; der Text ist per PdfPig lesbar.</summary>
    public static byte[] Pdf(IReadOnlyList<string> pages)
    {
        EstrichOne.Api.Infrastructure.Pdf.PdfReport.EnsureFonts();
        using var document = new PdfDocument();
        foreach (var text in pages)
        {
            var page = document.AddPage();
            using var graphics = XGraphics.FromPdfPage(page);
            graphics.DrawString(text, new XFont(EstrichOne.Api.Infrastructure.Pdf.PdfReport.Font, 14), XBrushes.Black, new XPoint(60, 80));
        }

        using var output = new MemoryStream();
        document.Save(output, closeStream: false);
        return output.ToArray();
    }

    public static byte[] Jpeg(int width, int height)
    {
        using var image = Image.Black(width, height, bands: 3).Linear([1.0], [180.0]).Cast(Enums.BandFormat.Uchar);
        return image.JpegsaveBuffer(q: 80);
    }

    public static byte[] Png(int width, int height)
    {
        using var image = Image.Black(width, height, bands: 3).Linear([1.0], [90.0]).Cast(Enums.BandFormat.Uchar);
        return image.PngsaveBuffer();
    }
}

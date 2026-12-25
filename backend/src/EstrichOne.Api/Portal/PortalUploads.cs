using EstrichOne.Api.Modules.Calls;
using Microsoft.AspNetCore.Http.Features;

namespace EstrichOne.Api.Portal;

/// <summary>Geprüfte Datei eines Kunden; die Endung passt zum Inhalt.</summary>
internal sealed record PortalUpload(string FileName, byte[] Content);

/// <summary>Eingaben der Kundenseiten lesen: Größe und Anzahl begrenzt, Dateien nur als PDF oder Bild und nach Inhalt geprüft.</summary>
internal static class PortalUploads
{
    private const long MaxBody = (InquiryPages.MaxTotalMegabytes + 1) * 1024L * 1024L;

    public static async Task<(IFormCollection? Form, IReadOnlyList<PortalUpload> Files, string? Problem)> ReadAsync(HttpContext http, CancellationToken cancellationToken)
    {
        var tooLarge = $"Die Dateien sind zusammen zu groß (höchstens {InquiryPages.MaxTotalMegabytes} MB).";
        if (!http.Request.HasFormContentType)
        {
            return (null, [], "Die Eingaben konnten nicht gelesen werden. Bitte noch einmal absenden.");
        }

        if (http.Request.ContentLength > MaxBody)
        {
            return (null, [], tooLarge);
        }

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = MaxBody;
        }

        IFormCollection form;
        try
        {
            form = await http.Request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = MaxBody, ValueLengthLimit = 64 * 1024, ValueCountLimit = 100 }, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or BadHttpRequestException)
        {
            return (null, [], tooLarge);
        }

        var chosen = form.Files.Where(f => f.Length > 0).ToList();
        if (chosen.Count > InquiryPages.MaxFiles)
        {
            return (form, [], $"Bitte höchstens {InquiryPages.MaxFiles} Dateien auswählen.");
        }

        var files = new List<PortalUpload>();
        foreach (var file in chosen)
        {
            if (file.Length > InquiryPages.MaxFileMegabytes * 1024L * 1024L)
            {
                return (form, [], $"Jede Datei darf höchstens {InquiryPages.MaxFileMegabytes} MB groß sein.");
            }

            using var memory = new MemoryStream((int)file.Length);
            await file.CopyToAsync(memory, cancellationToken);
            var content = memory.ToArray();
            var extension = InquirySpam.Extension(content);
            if (extension is null)
            {
                return (form, [], "Bitte nur Fotos (JPEG, PNG, WebP, HEIC) oder PDF-Dateien auswählen.");
            }

            if (extension == ".pdf" && InquirySpam.HasActiveContent(content))
            {
                return (form, [], "Diese PDF-Datei enthält Programmcode oder eingebettete Dateien und wird aus Sicherheitsgründen nicht angenommen. Bitte als einfache PDF oder als Foto senden.");
            }

            files.Add(new PortalUpload(SafeName(file.FileName, extension), content));
        }

        return (form, files, null);
    }

    /// <summary>Dateiname ohne Pfad; die Endung richtet sich nach dem geprüften Inhalt, nie nach der Angabe des Absenders.</summary>
    internal static string SafeName(string name, string extension)
    {
        var last = InquiryService.Clean(name.Replace('\\', '/').Split('/')[^1], false);
        var stem = Path.GetExtension(last) is { Length: > 1 and <= 6 } ending ? last[..^ending.Length] : last;
        stem = string.Concat(stem.Where(c => !char.IsControl(c) && !"<>:\"|?*".Contains(c, StringComparison.Ordinal))).Trim(' ', '.');
        return (stem.Length == 0 ? "Datei" : stem.Length > 140 ? stem[..140] : stem) + extension;
    }
}

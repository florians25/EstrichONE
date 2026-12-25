using System.Text.RegularExpressions;
using EstrichOne.Api.Modules.Documentation.Exports;

namespace EstrichOne.Api.Modules.Calls;

/// <summary>Prüfung öffentlicher Eingaben auf Werbung und unerwünschte Dateien; jede Ablehnung nennt dem Kunden den Grund.</summary>
internal static partial class InquirySpam
{
    public const int MaxLinks = 3;

    /// <summary>Internetadressen gehören nur in die Nachricht und auch dort nur wenige; Formatierungscode nirgends.</summary>
    public static string? Check(InquiryFormField field, string value)
    {
        if (Markup().IsMatch(value))
        {
            return "Bitte reinen Text ohne Formatierungscode eingeben.";
        }

        var links = Link().Count(value);
        return field.Kind == InquiryFieldKind.Textarea
            ? links > MaxLinks ? $"Bitte höchstens {MaxLinks} Internetadressen angeben." : null
            : links > 0 && field.Kind == InquiryFieldKind.Text && InquiryFieldKeys.Standard.ContainsKey(field.Key) ? "Bitte ohne Internetadresse ausfüllen." : null;
    }

    /// <summary>Endung nach dem tatsächlichen Inhalt; null, wenn es weder PDF noch erlaubtes Bild ist.</summary>
    public static string? Extension(byte[] content) => ContentSniffer.Detect(content) switch
    {
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        "image/webp" => ".webp",
        "image/heic" => ".heic",
        "application/pdf" => ".pdf",
        _ => null,
    };

    /// <summary>
    /// PDF mit Skript, Programmstart, eingebetteten Dateien oder Medien. Erkennt offen abgelegte Einträge; komprimierte Strukturen
    /// bleiben unerkannt, die Prüfung ersetzt also keinen Virenscanner.
    /// </summary>
    public static bool HasActiveContent(ReadOnlySpan<byte> pdf) =>
        pdf.IndexOf("/JavaScript"u8) >= 0 || pdf.IndexOf("/Launch"u8) >= 0 || pdf.IndexOf("/EmbeddedFile"u8) >= 0 || pdf.IndexOf("/RichMedia"u8) >= 0;

    [GeneratedRegex(@"https?://|\bwww\.", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    [GeneratedRegex(@"<\s*(a|script|iframe|img)\b|\[(url|link)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Markup();
}

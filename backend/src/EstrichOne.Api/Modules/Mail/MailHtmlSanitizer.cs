using System.Text.RegularExpressions;

namespace EstrichOne.Api.Modules.Mail;

/// <summary>
/// Entfernt aktive Inhalte aus Signatur-HTML (Skripte, Rahmen, Formulare, Ereignis-Attribute, javascript:-Adressen).
/// Die Vorschau im Web zeigt Signaturen zusätzlich nur in einem abgeschotteten Rahmen ohne Skripte.
/// </summary>
public static partial class MailHtmlSanitizer
{
    public static string Clean(string html)
    {
        var result = DangerousBlocks().Replace(html, string.Empty);
        result = DangerousTags().Replace(result, string.Empty);
        result = EventAttributes().Replace(result, string.Empty);
        result = ScriptUrls().Replace(result, "$1=\"#\"");
        return result;
    }

    [GeneratedRegex(@"<\s*(script|style|iframe|object|embed|form|template|svg|math)\b[^>]*>.*?<\s*/\s*\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex DangerousBlocks();

    [GeneratedRegex(@"<\s*/?\s*(script|style|iframe|object|embed|form|input|button|textarea|select|link|meta|base|frame|frameset|template|svg|math)\b[^>]*>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex DangerousTags();

    [GeneratedRegex(@"\s+on[a-z]+\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex EventAttributes();

    [GeneratedRegex(@"\b(href|src|action|background)\s*=\s*([""']?)\s*(javascript|vbscript|data(?!:image/(png|jpeg|gif|webp);base64,)):[^""'\s>]*\2", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex ScriptUrls();
}

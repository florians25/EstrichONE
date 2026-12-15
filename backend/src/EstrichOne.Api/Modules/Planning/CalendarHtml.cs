using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Einfache Formatierung in Terminbeschreibungen: nur fett, kursiv, unterstrichen, Absätze, Zeilenumbrüche, Listen und Links
/// (http, https, mailto). Alles andere wird entfernt (Positivliste), Text wird neu maskiert, offene Elemente werden geschlossen.
/// </summary>
public static partial class CalendarHtml
{
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) { "b", "strong", "i", "em", "u", "p", "div", "br", "ul", "ol", "li", "a" };
    private static readonly HashSet<string> Formatting = new(StringComparer.Ordinal) { "b", "strong", "i", "em", "u", "ul", "ol", "li", "a" };
    private static readonly HashSet<string> Dropped = new(StringComparer.Ordinal) { "script", "style", "iframe", "object", "embed", "template", "svg", "math", "head", "title", "textarea", "select" };

    /// <summary>Bereinigt das HTML; leer (auch nur Leerraum oder leere Elemente) ergibt <c>null</c>.</summary>
    public static string? Clean(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var output = new StringBuilder(html.Length);
        var open = new Stack<string>();
        string? skipUntil = null;
        var position = 0;
        foreach (Match tag in Tag().Matches(html))
        {
            if (skipUntil is null)
            {
                Text(output, html[position..tag.Index]);
            }

            position = tag.Index + tag.Length;
            var closing = tag.Groups["close"].Success;
            var name = tag.Groups["name"].Value.ToLowerInvariant();
            if (skipUntil is not null)
            {
                if (closing && name == skipUntil)
                {
                    skipUntil = null;
                }

                continue;
            }

            if (Dropped.Contains(name))
            {
                if (!closing && !tag.Value.EndsWith("/>", StringComparison.Ordinal))
                {
                    skipUntil = name;
                }

                continue;
            }

            if (!Allowed.Contains(name))
            {
                continue;
            }

            if (name == "br")
            {
                if (!closing)
                {
                    output.Append("<br>");
                }

                continue;
            }

            if (closing)
            {
                if (!open.Contains(name))
                {
                    continue;
                }

                while (open.Count > 0)
                {
                    var top = open.Pop();
                    output.Append("</").Append(top).Append('>');
                    if (top == name)
                    {
                        break;
                    }
                }

                continue;
            }

            if (open.Count >= 20)
            {
                continue;
            }

            if (name == "a")
            {
                var href = Href().Match(tag.Groups["attrs"].Value) is { Success: true } m
                    ? WebUtility.HtmlDecode(m.Groups["v1"].Success ? m.Groups["v1"].Value : m.Groups["v2"].Success ? m.Groups["v2"].Value : m.Groups["v3"].Value).Trim()
                    : null;
                if (href is null || !SafeUrl().IsMatch(href))
                {
                    continue;
                }

                output.Append("<a href=\"").Append(Encode(href)).Append("\" target=\"_blank\" rel=\"noopener noreferrer\">");
            }
            else
            {
                output.Append('<').Append(name).Append('>');
            }

            open.Push(name);
        }

        if (skipUntil is null)
        {
            Text(output, html[position..]);
        }

        while (open.Count > 0)
        {
            output.Append("</").Append(open.Pop()).Append('>');
        }

        var result = output.ToString().Trim();
        return ToText(result) is null ? null : result;
    }

    /// <summary>Enthält das (bereinigte) HTML eine Formatierung, die im reinen Text verloren ginge?</summary>
    public static bool HasFormatting(string html) =>
        Tag().Matches(html).Any(m => !m.Groups["close"].Success && Formatting.Contains(m.Groups["name"].Value.ToLowerInvariant()));

    /// <summary>Reiner Text: Absätze, Umbrüche und Listenpunkte als Zeilen, Links mit Adresse, wenn sie vom Text abweicht.</summary>
    public static string? ToText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var text = LinkWithText().Replace(html, m =>
        {
            var href = WebUtility.HtmlDecode(m.Groups["href"].Value);
            var label = WebUtility.HtmlDecode(AnyTag().Replace(m.Groups["text"].Value, string.Empty));
            return WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(label) || label.Trim() == href ? href : $"{label.Trim()} ({href})");
        });
        text = LineBreaks().Replace(text, "\n");
        text = AnyTag().Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text).Replace("\r", string.Empty, StringComparison.Ordinal).Replace(' ', ' ');
        text = string.Join('\n', text.Split('\n').Select(line => line.TrimEnd()));
        text = ManyNewLines().Replace(text, "\n\n").Trim();
        return text.Length == 0 ? null : text;
    }

    private static void Text(StringBuilder output, string raw)
    {
        if (raw.Length > 0)
        {
            output.Append(Encode(WebUtility.HtmlDecode(raw)));
        }
    }

    private static string Encode(string value) =>
        value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);

    [GeneratedRegex(@"<\s*(?<close>/)?\s*(?<name>[a-zA-Z][a-zA-Z0-9]*)(?<attrs>[^>]*)>|<!--.*?-->", RegexOptions.Singleline, 1000)]
    private static partial Regex Tag();

    [GeneratedRegex(@"\bhref\s*=\s*(?:""(?<v1>[^""]*)""|'(?<v2>[^']*)'|(?<v3>[^\s>]+))", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Href();

    [GeneratedRegex(@"^(https?://[^\s]+|mailto:[^\s]+)$", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex SafeUrl();

    [GeneratedRegex(@"<a\b[^>]*\bhref=""(?<href>[^""]*)""[^>]*>(?<text>.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex LinkWithText();

    [GeneratedRegex(@"<\s*br\s*/?>|</\s*(p|div|li)\s*>|<\s*(ul|ol)\s*>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex LineBreaks();

    [GeneratedRegex(@"<[^>]*>", RegexOptions.None, 1000)]
    private static partial Regex AnyTag();

    [GeneratedRegex(@"\n{3,}", RegexOptions.None, 1000)]
    private static partial Regex ManyNewLines();
}

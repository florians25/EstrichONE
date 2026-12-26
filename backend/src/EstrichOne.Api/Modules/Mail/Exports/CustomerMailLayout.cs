using System.Text;

namespace EstrichOne.Api.Modules.Mail.Exports;

/// <summary>
/// Abschluss für Mitteilungen des Betriebs: Gruß mit Signatur und Fußnote, begrenzte Zeilenlänge. Bewusst ohne Kopf, Rahmen und Farbflächen.
/// </summary>
/// <param name="Footnote">Kleingedrucktes unter der Signatur (Text).</param>
/// <param name="FootLink">Link hinter der Fußnote.</param>
public sealed record CustomerMailLayout(string? Footnote = null, (string Text, string Url)? FootLink = null)
{
    private const string Closing = "Mit freundlichen Grüßen";

    /// <summary>Textteil: Inhalt, Gruß, Signatur, Fußnote.</summary>
    public string Text(string body, string? signature, string company)
    {
        var text = new StringBuilder(body.TrimEnd()).Append("\n\n").Append(Closing).Append("\n\n").Append(signature?.Trim() ?? company);
        if (Footnote is not null)
        {
            text.Append("\n\n").Append(Footnote);
        }

        if (FootLink is { } link)
        {
            text.Append(Footnote is null ? "\n\n" : "\n").Append(link.Text).Append(": ").Append(link.Url);
        }

        return text.ToString();
    }

    /// <summary>HTML-Teil mit demselben Inhalt.</summary>
    public string Html(string body, string? signature, string company)
    {
        var html = new StringBuilder("<div style=\"max-width:600px;line-height:1.5\">").Append(body).Append("<p style=\"margin:0 0 12px 0\">").Append(Closing).Append("</p>")
            .Append(signature ?? CustomerMailHtml.FromText(company));
        if (Footnote is not null || FootLink is not null)
        {
            html.Append("<p style=\"margin:20px 0 0 0;padding-top:10px;border-top:1px solid #e0e0e0;font-size:12px;color:#6a6d70\">").Append(CustomerMailHtml.Encode(Footnote));
            if (FootLink is { } link)
            {
                html.Append(Footnote is null ? string.Empty : "<br>").Append(CustomerMailHtml.Link(link.Text, link.Url));
            }

            html.Append("</p>");
        }

        return html.Append("</div>").ToString();
    }
}

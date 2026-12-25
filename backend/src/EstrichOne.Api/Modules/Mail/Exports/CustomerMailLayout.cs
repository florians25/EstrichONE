using System.Text;

namespace EstrichOne.Api.Modules.Mail.Exports;

/// <summary>
/// Einheitlicher Rahmen für Mitteilungen des Betriebs: Kopf mit Firmenname, Überschrift, Inhalt, Gruß mit Signatur und Fußnote.
/// Persönliche Schreiben aus dem Büro kommen ohne Rahmen aus und sehen aus wie ein Brief.
/// </summary>
/// <param name="Area">Bereich rechts im Kopf, z. B. „Kundenportal“.</param>
/// <param name="Title">Überschrift: worum es geht.</param>
/// <param name="Preview">Zeile, die Posteingänge neben dem Betreff zeigen.</param>
/// <param name="Footnote">Kleingedrucktes unter der Signatur (Text).</param>
/// <param name="FootLink">Link hinter der Fußnote.</param>
/// <param name="Greeting">Mit Gruß schließen; aus bei Mitteilungen an das eigene Büro.</param>
public sealed record CustomerMailLayout(string Area, string Title, string? Preview = null, string? Footnote = null, (string Text, string Url)? FootLink = null, bool Greeting = true)
{
    private const string Closing = "Mit freundlichen Grüßen";
    private const string Side = "padding-left:28px;padding-right:28px";

    /// <summary>Textteil: Inhalt, Gruß, Signatur, Fußnote.</summary>
    public string Text(string body, string? signature, string company)
    {
        var text = new StringBuilder(body.TrimEnd());
        if (Greeting)
        {
            text.Append("\n\n").Append(Closing).Append("\n\n").Append(signature?.Trim() ?? company);
        }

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

    /// <summary>HTML-Teil: Tabellen und Angaben am Element, damit Outlook, Gmail und Apple Mail dasselbe zeigen.</summary>
    public string Html(string body, string? signature, string company)
    {
        static string E(string? value) => CustomerMailHtml.Encode(value);
        var html = new StringBuilder();
        if (Preview is not null)
        {
            html.Append("<div style=\"display:none;max-height:0;overflow:hidden;mso-hide:all\">").Append(E(Preview)).Append("</div>");
        }

        html.Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" bgcolor=\"#eaf0f8\" style=\"background:#eaf0f8\"><tr><td align=\"center\" style=\"padding:24px 8px\">")
            .Append("<table role=\"presentation\" width=\"600\" cellspacing=\"0\" cellpadding=\"0\" bgcolor=\"#ffffff\" style=\"width:100%;max-width:600px;background:#ffffff;text-align:left\">")
            .Append("<tr><td bgcolor=\"#0b1f3f\" style=\"").Append(Side).Append(";padding-top:18px;padding-bottom:18px;background:#0b1f3f;color:#ffffff;font-size:16px;line-height:1.4\"><strong>")
            .Append(E(company)).Append("</strong><br><span style=\"font-size:13px;color:#c6d6ee\">").Append(E(Area)).Append("</span></td></tr>")
            .Append("<tr><td style=\"").Append(Side).Append(";padding-top:28px;padding-bottom:4px\"><h1 style=\"margin:0 0 16px 0;font-size:22px;line-height:1.3;font-weight:normal;color:#12233d\">")
            .Append(E(Title)).Append("</h1><div style=\"font-size:15px;line-height:1.5;color:#12233d\">").Append(body).Append("</div></td></tr>");
        if (Greeting)
        {
            html.Append("<tr><td style=\"").Append(Side).Append(";padding-top:8px;padding-bottom:28px;font-size:15px;line-height:1.5;color:#12233d\">").Append(Closing)
                .Append(signature ?? $"<br>{E(company)}").Append("</td></tr>");
        }
        else
        {
            html.Append("<tr><td style=\"padding-bottom:16px\"></td></tr>");
        }

        if (Footnote is not null || FootLink is not null)
        {
            html.Append("<tr><td bgcolor=\"#f4f7fb\" style=\"").Append(Side).Append(";padding-top:16px;padding-bottom:16px;background:#f4f7fb;border-top:1px solid #d9e2ee;font-size:12px;line-height:1.5;color:#4a5b73\">").Append(E(Footnote));
            if (FootLink is { } link)
            {
                html.Append(Footnote is null ? string.Empty : "<br>").Append(CustomerMailHtml.Link(link.Text, link.Url));
            }

            html.Append("</td></tr>");
        }

        return html.Append("</table></td></tr></table>").ToString();
    }
}

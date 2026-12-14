using System.Text;
using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Modules.Mail.Exports;

namespace EstrichOne.Api.Modules.Confirmations;

/// <summary>
/// Texte der E-Mails (Text und HTML; die Signatur hängt der Kundenmailversand an). Bewusst fest (keine änderbare Vorlage): Links, Frist und Hinweise müssen immer vollständig enthalten sein.
/// Antworten auf die E-Mail verarbeitet EstrichONE nie; gültig ist nur die Antwort über den persönlichen Link.
/// </summary>
internal static class ConfirmationMails
{
    public const string RejectQuery = "?antwort=ablehnen";

    public static string RequestBody(string company, ConfirmationRequest request, string? site, string? sender, string link, bool attached)
    {
        var text = new StringBuilder();
        text.Append("Guten Tag").Append(request.RecipientName is { } name ? $" {name}" : string.Empty).Append(",\n\n");
        text.Append(company).Append(" bittet Sie, das folgende Dokument zu prüfen und zu bestätigen.\n\n");
        text.Append("Dokument: ").Append(request.DocumentName).Append('\n');
        if (site is not null)
        {
            text.Append("Bauvorhaben: ").Append(site).Append('\n');
        }

        if (sender is not null)
        {
            text.Append("Gesendet von: ").Append(sender).Append('\n');
        }

        text.Append("Antwort bis: ").Append(PdfReport.DateTime(request.ExpiresAt)).Append(" Uhr\n");
        if (request.Message is { } message)
        {
            text.Append("\nNachricht:\n").Append(message).Append('\n');
        }

        text.Append("\n[ Bestätigen ]\n").Append(link).Append("\n\n");
        text.Append("[ Ablehnen oder Rückfrage ]\n").Append(link).Append(RejectQuery).Append("\n\n");
        text.Append(attached
            ? "Das Dokument liegt dieser E-Mail als PDF bei. Auf der Seite hinter dem Link sehen Sie genau dieses Dokument noch einmal.\n"
            : "Das Dokument können Sie auf der Seite hinter dem Link ansehen und herunterladen.\n");
        text.Append("Prüfsumme (SHA-256) des Dokuments: ").Append(request.DocumentSha256).Append("\n\n");
        text.Append("Wichtig: Der Link gilt nur für Sie (").Append(request.RecipientEmail).Append("), nur für dieses Dokument und nur einmal. ");
        text.Append("Eine Antwort auf diese E-Mail wird nicht ausgewertet; bitte verwenden Sie ausschließlich den Link. ");
        text.Append("Bitte leiten Sie diese E-Mail nicht weiter.\n\n");
        text.Append("Ihre Bestätigung ist eine einfache elektronische Signatur im Sinne der eIDAS-Verordnung (EU) Nr. 910/2014. ");
        text.Append("Gespeichert werden Zeitpunkt, Ihr Name, Ihre E-Mail-Adresse, IP-Adresse und Browserkennung als Nachweis.\n\n");
        text.Append("Wenn Sie diese E-Mail nicht erwartet haben, können Sie sie ignorieren.\n\n");
        text.Append("Mit freundlichen Grüßen\n");
        return text.ToString();
    }

    /// <summary>HTML-Fassung der Anfrage mit den Schaltflächen „Bestätigen“ und „Ablehnen“; alle Angaben maskiert.</summary>
    public static string RequestHtml(string company, ConfirmationRequest request, string? site, string? sender, string link, bool attached)
    {
        static string Row(string label, string value) =>
            $"<tr><td style=\"padding:2px 12px 2px 0;color:#6a6d70;white-space:nowrap\">{CustomerMailHtml.Encode(label)}</td>"
            + $"<td style=\"padding:2px 0\">{CustomerMailHtml.Encode(value)}</td></tr>";

        var html = new StringBuilder();
        html.Append("<p style=\"margin:0 0 12px 0\">Guten Tag")
            .Append(request.RecipientName is { } name ? " " + CustomerMailHtml.Encode(name) : string.Empty).Append(",</p>");
        html.Append("<p style=\"margin:0 0 12px 0\">").Append(CustomerMailHtml.Encode(company))
            .Append(" bittet Sie, das folgende Dokument zu prüfen und zu bestätigen.</p>");
        html.Append("<table role=\"presentation\" cellspacing=\"0\" cellpadding=\"0\" style=\"margin:0 0 12px 0;font-size:14px\">");
        html.Append(Row("Dokument", request.DocumentName));
        if (site is not null)
        {
            html.Append(Row("Bauvorhaben", site));
        }

        if (sender is not null)
        {
            html.Append(Row("Gesendet von", sender));
        }

        html.Append(Row("Antwort bis", PdfReport.DateTime(request.ExpiresAt) + " Uhr")).Append("</table>");
        if (request.Message is { } message)
        {
            html.Append("<p style=\"margin:0 0 4px 0;color:#6a6d70\">Nachricht</p>").Append(CustomerMailHtml.FromText(message));
        }

        html.Append("<table role=\"presentation\" cellspacing=\"0\" cellpadding=\"0\"><tr><td style=\"padding-right:12px\">")
            .Append(CustomerMailHtml.Button("Bestätigen", link)).Append("</td><td>")
            .Append(RejectButton(link + RejectQuery)).Append("</td></tr></table>");
        html.Append("<p style=\"margin:0 0 12px 0\">").Append(attached
            ? "Das Dokument liegt dieser E-Mail als PDF bei. Auf der Seite hinter dem Link sehen Sie genau dieses Dokument noch einmal."
            : "Das Dokument können Sie auf der Seite hinter dem Link ansehen und herunterladen.").Append("</p>");
        html.Append("<p style=\"margin:0 0 12px 0;font-size:12px;color:#6a6d70\">Prüfsumme (SHA-256) des Dokuments: ")
            .Append(CustomerMailHtml.Encode(request.DocumentSha256)).Append("<br>");
        html.Append("Wichtig: Der Link gilt nur für Sie (").Append(CustomerMailHtml.Encode(request.RecipientEmail))
            .Append("), nur für dieses Dokument und nur einmal. Eine Antwort auf diese E-Mail wird nicht ausgewertet; bitte verwenden Sie ausschließlich den Link. ")
            .Append("Bitte leiten Sie diese E-Mail nicht weiter.<br>");
        html.Append("Ihre Bestätigung ist eine einfache elektronische Signatur im Sinne der eIDAS-Verordnung (EU) Nr. 910/2014. ")
            .Append("Gespeichert werden Zeitpunkt, Ihr Name, Ihre E-Mail-Adresse, IP-Adresse und Browserkennung als Nachweis.<br>");
        html.Append("Wenn Sie diese E-Mail nicht erwartet haben, können Sie sie ignorieren.</p>");
        html.Append("<p style=\"margin:0 0 12px 0\">Mit freundlichen Grüßen</p>");
        return html.ToString();
    }

    /// <summary>Zweite Schaltfläche, umrandet statt gefüllt (Ablehnen ist nicht die Hauptaktion).</summary>
    private static string RejectButton(string url) =>
        CustomerMailHtml.Button("Ablehnen", url)
            .Replace("background:#0a6ed1", "background:#ffffff;border:1px solid #0a6ed1", StringComparison.Ordinal)
            .Replace("color:#ffffff", "color:#0a6ed1", StringComparison.Ordinal);

    public static string CodeBody(string company, string document, string code, DateTimeOffset expires) =>
        $"Guten Tag,\n\nIhr Bestätigungscode für „{document}“ lautet:\n\n    {code}\n\n"
        + $"Der Code gilt bis {PdfReport.DateTime(expires)} Uhr und nur zusammen mit Ihrem persönlichen Link. "
        + "Geben Sie ihn niemandem weiter; Mitarbeiter von " + company + " fragen nie nach diesem Code.\n\n"
        + "Wenn Sie keinen Code angefordert haben, können Sie diese E-Mail ignorieren.\n\nMit freundlichen Grüßen\n" + company + "\n";
}

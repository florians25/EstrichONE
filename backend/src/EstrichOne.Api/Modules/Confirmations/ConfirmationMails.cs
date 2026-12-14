using System.Text;
using EstrichOne.Api.Infrastructure.Pdf;

namespace EstrichOne.Api.Modules.Confirmations;

/// <summary>
/// Texte der E-Mails. Bewusst fest (keine änderbare Vorlage): Links, Frist und Hinweise müssen immer vollständig enthalten sein.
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
        text.Append("Mit freundlichen Grüßen\n").Append(company).Append('\n');
        return text.ToString();
    }

    public static string CodeBody(string company, string document, string code, DateTimeOffset expires) =>
        $"Guten Tag,\n\nIhr Bestätigungscode für „{document}“ lautet:\n\n    {code}\n\n"
        + $"Der Code gilt bis {PdfReport.DateTime(expires)} Uhr und nur zusammen mit Ihrem persönlichen Link. "
        + "Geben Sie ihn niemandem weiter; Mitarbeiter von " + company + " fragen nie nach diesem Code.\n\n"
        + "Wenn Sie keinen Code angefordert haben, können Sie diese E-Mail ignorieren.\n\nMit freundlichen Grüßen\n" + company + "\n";
}

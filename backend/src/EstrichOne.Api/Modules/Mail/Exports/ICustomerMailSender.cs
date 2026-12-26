using System.Net;
using System.Text;

namespace EstrichOne.Api.Modules.Mail.Exports;

/// <summary>
/// Auslöser einer E-Mail an Kunden oder andere externe Empfänger. Entscheidet über die zentrale Sperre:
/// <see cref="Manual"/> braucht nur ein eingerichtetes E-Mail-Konto, <see cref="Automatic"/> zusätzlich die Einstellung
/// „Automatische E-Mails an Kunden“ und den Schalter der jeweiligen Art (<see cref="AutomaticMailTypes"/>).
/// </summary>
public enum CustomerMailTrigger
{
    /// <summary>Ein Benutzer hat ausdrücklich auf „Senden“ gedrückt.</summary>
    Manual,

    /// <summary>Vom System ausgelöst (Einladung, Erinnerung, Benachrichtigung), ohne dass jemand die Mail sieht.</summary>
    Automatic,
}

/// <summary>Empfänger; <paramref name="Name"/> erscheint als Anzeigename (ohne Zeilenumbrüche).</summary>
public sealed record CustomerMailRecipient(string Address, string? Name = null);

/// <summary>
/// E-Mail an Kunden, Beteiligte oder andere externe Empfänger.
/// </summary>
/// <param name="To">Mindestens ein Empfänger (höchstens 20 über To, Cc und Bcc zusammen).</param>
/// <param name="Subject">Betreff (ohne Zeilenumbrüche, bis 300 Zeichen).</param>
/// <param name="TextBody">Text ohne Signatur. Pflicht, auch wenn <paramref name="HtmlBody"/> gesetzt ist (Textteil der Mail).</param>
/// <param name="HtmlBody">
/// Optionaler HTML-Inhalt ohne Signatur und ohne &lt;html&gt;/&lt;body&gt;. Ohne Angabe entsteht er aus <paramref name="TextBody"/>.
/// Benutzereingaben darin immer mit <see cref="CustomerMailHtml.Encode"/> maskieren; Schaltflächen mit <see cref="CustomerMailHtml.Button"/>.
/// </param>
/// <param name="Attachments">Anhänge (zusammen höchstens 20 MB). Der Aufrufer prüft, ob der Benutzer sie lesen darf.</param>
/// <param name="BauakteId">Bauakte: Die Mail erscheint in „Notizen und Verlauf“ der Akte (Empfänger, Betreff, Anhänge, Status).</param>
/// <param name="ContactId">Kunde: Empfänger und Betreff werden beim Anonymisieren des Kunden entfernt.</param>
/// <param name="Category">Art der Mail für Protokoll und Verlauf (<see cref="CustomerMailCategories"/>).</param>
/// <param name="AutomaticType">Bei <see cref="CustomerMailTrigger.Automatic"/> Pflicht: Art aus <see cref="AutomaticMailTypes"/>.</param>
/// <param name="SenderUserId">Benutzer, dessen Signatur angehängt wird; ohne Angabe der angemeldete Benutzer bzw. nur die Firmensignatur.</param>
/// <param name="ReplyTo">Abweichende Antwortadresse (sonst die des E-Mail-Kontos).</param>
/// <param name="AppendSignature">Signatur anhängen (Standard). Nur für Mails ohne Absenderbezug abschalten.</param>
/// <param name="SenderAddress">
/// „Senden als“: Adresse aus der Liste erlaubter Absender (System, E-Mail) oder, wenn erlaubt, die eigene Adresse des Benutzers; leer = Standard-Absender.
/// Andere Adressen werden abgelehnt (<see cref="CustomerMailOutcome.Invalid"/>). Bei <see cref="CustomerMailCategories.Confirmation"/> fest das Postfach des Kontos.
/// </param>
/// <param name="Layout">Gruß, Signatur und Fußnote für Mitteilungen (Kundenportal, Anfragen, Bestätigungen); ohne Angabe steht der Gruß im Text.</param>
public sealed record CustomerMailMessage(
    IReadOnlyList<CustomerMailRecipient> To,
    string Subject,
    string TextBody,
    string? HtmlBody = null,
    IReadOnlyList<MailAttachment>? Attachments = null,
    Guid? BauakteId = null,
    Guid? ContactId = null,
    string Category = CustomerMailCategories.Message,
    CustomerMailTrigger Trigger = CustomerMailTrigger.Manual,
    string? AutomaticType = null,
    Guid? SenderUserId = null,
    IReadOnlyList<CustomerMailRecipient>? Cc = null,
    IReadOnlyList<CustomerMailRecipient>? Bcc = null,
    string? ReplyTo = null,
    bool AppendSignature = true,
    string? SenderAddress = null,
    CustomerMailLayout? Layout = null);

public enum CustomerMailOutcome
{
    /// <summary>In der Warteschlange; der Versand folgt im Hintergrund mit Wiederholung.</summary>
    Queued,

    /// <summary>Kein E-Mail-Konto eingerichtet oder Versand ausgeschaltet. Nichts wurde gesendet.</summary>
    NotConfigured,

    /// <summary>Automatische E-Mails an Kunden (bzw. diese Art) sind ausgeschaltet. Im Versandprotokoll als „Nicht gesendet“ vermerkt.</summary>
    AutomaticDisabled,

    /// <summary>Ungültige Angaben (Adresse, Größe, Betreff); <see cref="CustomerMailResult.Message"/> nennt die Ursache.</summary>
    Invalid,
}

/// <param name="MailId">Eintrag im Versandprotokoll (bei <see cref="CustomerMailOutcome.Queued"/> und <see cref="CustomerMailOutcome.AutomaticDisabled"/>).</param>
/// <param name="Message">Verständlicher Satz für die Oberfläche, wenn nicht eingereiht.</param>
public sealed record CustomerMailResult(CustomerMailOutcome Outcome, Guid? MailId, string? Message)
{
    public bool IsQueued => Outcome == CustomerMailOutcome.Queued;
}

/// <summary>Stand des Versands für Oberflächen (z. B. „Zur Bestätigung gesendet“).</summary>
public enum CustomerMailState
{
    Queued,
    Sent,
    Failed,
    NotSent,
}

public sealed record CustomerMailStatus(Guid Id, CustomerMailState State, int Attempts, DateTimeOffset CreatedAt, DateTimeOffset? SentAt, string? Error);

/// <param name="Configured">E-Mail-Konto eingerichtet und eingeschaltet (manueller Versand möglich).</param>
/// <param name="Transport"><c>smtp</c> oder <c>graph</c> (Microsoft 365 / Exchange Online); <c>null</c> ohne Konto.</param>
/// <param name="AutomaticEnabled">Hauptschalter „Automatische E-Mails an Kunden“.</param>
/// <param name="AutomaticTypes">Eingeschaltete Arten automatischer E-Mails.</param>
public sealed record CustomerMailAvailability(bool Configured, string? Transport, bool AutomaticEnabled, IReadOnlyList<string> AutomaticTypes)
{
    public bool CanSendAutomatic(string type) => Configured && AutomaticEnabled && AutomaticTypes.Contains(type, StringComparer.Ordinal);
}

/// <summary>
/// Versand an Kunden und andere externe Empfänger (Bauakte, Kundenseite, Sign and Confirm, Einladungen). Zentrale Sperre:
/// ohne eingerichtetes Konto wird nie gesendet; automatische Mails zusätzlich nur mit eingeschalteter Einstellung
/// „Automatische E-Mails an Kunden“ (ab Werk aus). Jede Mail bekommt die dynamische Signatur des Absenders, steht im
/// Versandprotokoll und, mit <see cref="CustomerMailMessage.BauakteId"/>, im Verlauf der Bauakte.
/// Die Schnittstelle ist stabil; neue Angaben kommen nur als optionale Parameter hinzu.
/// </summary>
public interface ICustomerMailSender
{
    Task<CustomerMailAvailability> GetAvailabilityAsync(CancellationToken cancellationToken);

    /// <summary>Prüft, rendert Signatur und HTML, reiht ein. Wirft nicht bei ungültigen Angaben (Ergebnis <see cref="CustomerMailOutcome.Invalid"/>).</summary>
    Task<CustomerMailResult> SendAsync(CustomerMailMessage message, CancellationToken cancellationToken);

    Task<CustomerMailStatus?> GetStatusAsync(Guid mailId, CancellationToken cancellationToken);

    /// <summary>Stand mehrerer E-Mails (Rundschreiben); unbekannte fehlen im Ergebnis.</summary>
    Task<IReadOnlyDictionary<Guid, CustomerMailStatus>> GetStatusesAsync(IReadOnlyCollection<Guid> mailIds, CancellationToken cancellationToken);
}

/// <summary>Kategorien im Versandprotokoll und im Verlauf der Bauakte.</summary>
public static class CustomerMailCategories
{
    /// <summary>Freie Nachricht aus Bauakte oder Kundenseite.</summary>
    public const string Message = "customer.message";

    /// <summary>Protokoll oder Dokument aus der Bauakte.</summary>
    public const string Document = "customer.document";

    /// <summary>Bitte um Bestätigung eines Dokuments (Sign and Confirm).</summary>
    public const string Confirmation = "customer.confirmation";

    /// <summary>Einladung oder Benachrichtigung aus einem Portal.</summary>
    public const string Portal = "customer.portal";

    /// <summary>Rundschreiben an mehrere Kunden (je Kunde eine eigene Mail).</summary>
    public const string Mailing = "customer.mailing";

    /// <summary>Aus einer Regel des Moduls Automatisierungen.</summary>
    public const string Automation = "customer.automation";

    /// <summary>Bestätigung, Nachricht oder Statuswechsel zu einer Anfrage.</summary>
    public const string Inquiry = "customer.inquiry";

    /// <summary>Kundenportal: Einladung, neues Passwort, Neuigkeiten zur Baustelle. Neuigkeiten gehen hinaus, solange die Freigabe der Bauakte es vorsieht.</summary>
    public const string CustomerPortal = "customer.customerportal";
}

/// <summary>Arten automatischer E-Mails mit eigenem Schalter unter System › E-Mail › Automatische E-Mails.</summary>
public static class AutomaticMailTypes
{
    /// <summary>Subunternehmerportal: Einladung, neue Freigaben, neue Unterlagen, Antworten des Büros.</summary>
    public const string Portal = "portal";

    /// <summary>Bestätigungsanfragen und Erinnerungen an Kunden (Sign and Confirm), wenn sie ohne Klick auf „Senden“ entstehen.</summary>
    public const string Confirmations = "confirmations";

    /// <summary>E-Mails an Kunden aus eigenen Regeln (Modul Automatisierungen).</summary>
    public const string Automations = "automations";

    /// <summary>Eingangsbestätigung an Kunden, die ein Webformular abgeschickt haben.</summary>
    public const string Inquiries = "inquiries";

    /// <summary>Nachricht an den Anfragenden, wenn sich der Stand seiner Anfrage ändert.</summary>
    public const string InquiryUpdates = "inquiryUpdates";

    public static IReadOnlyList<(string Key, string Name, string Description)> All { get; } =
    [
        (Portal, "Subunternehmerportal", "Einladung mit Zugangsdaten, neue Baustellen, neue Unterlagen und Antworten des Büros"),
        (Confirmations, "Bestätigungen und Erinnerungen", "Automatische Erinnerungen an offene Bestätigungen durch den Kunden"),
        (Automations, "Automatisierungen", "E-Mails an Kunden aus eigenen Regeln, z. B. Terminerinnerung vor Ausführungsbeginn"),
        (Inquiries, "Anfragen", "Eingangsbestätigung mit Link zum Kundenportal nach dem Absenden eines Webformulars"),
        (InquiryUpdates, "Stand der Anfrage", "Nachricht an den Anfragenden, wenn seine Anfrage in Bearbeitung, übernommen oder abgeschlossen ist"),
    ];
}

/// <summary>Bausteine für den HTML-Teil von Kundenmails (inline gestaltet, wie es Mailprogramme verlangen).</summary>
public static class CustomerMailHtml
{
    /// <summary>Tabellen erben die Schrift in manchen Mailprogrammen nicht, sie nennen sie deshalb selbst.</summary>
    private const string Font = "font-family:Arial,Helvetica,sans-serif;font-size:14px;line-height:1.5";

    /// <summary>Maskiert Text für HTML (Benutzereingaben, Namen, Betreffzeilen).</summary>
    public static string Encode(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);

    /// <summary>Text mit Absätzen (Leerzeile) und Zeilenumbrüchen als HTML; Inhalt wird maskiert.</summary>
    public static string FromText(string text)
    {
        var builder = new StringBuilder();
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split("\n\n"))
        {
            if (paragraph.Trim().Length == 0)
            {
                continue;
            }

            builder.Append("<p style=\"margin:0 0 12px 0\">")
                .Append(string.Join("<br>", paragraph.Trim('\n').Split('\n').Select(Encode)))
                .Append("</p>");
        }

        return builder.ToString();
    }

    /// <summary>Blöcke mit blauer Linie links: fette Überschrift („Bezeichnung: Wert“), darunter Einzelheiten. Leere entfallen, alles wird maskiert.</summary>
    public static string Rows(IEnumerable<(string Label, string? Value, string? Detail)> rows)
    {
        static string Lines(string text) => string.Join("<br>", text.ReplaceLineEndings("\n").Split('\n').Select(Encode)).Replace(" Uhr", "&nbsp;Uhr", StringComparison.Ordinal);
        var html = new StringBuilder();
        foreach (var (label, value, detail) in rows)
        {
            // Mehrere Werte (Dateinamen) stehen untereinander statt in der Überschrift.
            var list = value?.Contains('\n', StringComparison.Ordinal) == true;
            html.Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"margin:0 0 14px 0\"><tr><td style=\"").Append(Font).Append(";color:#32363a;border-left:3px solid #0f62fe;padding:2px 0 2px 12px\"><strong>").Append(Lines(string.IsNullOrWhiteSpace(value) || list ? label : $"{label}: {value}")).Append("</strong>");
            foreach (var part in new[] { list ? value : null, detail }.Where(p => !string.IsNullOrWhiteSpace(p)))
            {
                html.Append("<br>").Append(Lines(part!));
            }

            html.Append("</td></tr></table>");
        }

        return html.ToString();
    }

    /// <summary>Kurze Angaben als Tabelle, Bezeichnung links und Wert rechts, mit feinen Linien; leere entfallen, alles wird maskiert.</summary>
    public static string Facts(IEnumerable<(string Label, string? Value)> facts)
    {
        var rows = facts.Where(f => !string.IsNullOrWhiteSpace(f.Value)).ToList();
        if (rows.Count == 0)
        {
            return string.Empty;
        }

        const string cell = Font + ";padding:7px 12px 7px 0;border-bottom:1px solid #e0e0e0;vertical-align:top";
        var html = new StringBuilder("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"margin:4px 0 18px 0;border-top:1px solid #e0e0e0\">");
        foreach (var (label, value) in rows)
        {
            html.Append("<tr><td width=\"130\" style=\"").Append(cell).Append(";color:#6a6d70\">").Append(Encode(label)).Append("</td><td style=\"").Append(cell).Append(";color:#32363a\">")
                .Append(Encode(value!.ReplaceLineEndings(", "))).Append("</td></tr>");
        }

        return html.Append("</table>").ToString();
    }

    /// <summary>Link im Fließtext.</summary>
    public static string Link(string text, string url) => $"<a href=\"{Encode(Address(url))}\" style=\"color:#0f62fe\">{Encode(text)}</a>";

    private static string Address(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? uri.AbsoluteUri
            : throw new ArgumentException("Nur http(s)-Adressen sind als Link erlaubt.", nameof(url));

    /// <summary>Schaltfläche als Link (nur https bzw. http für lokale Tests). <paramref name="secondary"/>: umrandet statt gefüllt.</summary>
    public static string Button(string text, string url, bool secondary = false)
    {
        var (fill, color) = secondary ? ("#ffffff", "#0f62fe") : ("#0f62fe", "#ffffff");
        return $"<table role=\"presentation\" cellspacing=\"0\" cellpadding=\"0\" style=\"margin:18px 0\"><tr><td bgcolor=\"{fill}\" style=\"background:{fill};border:1px solid #0f62fe\">"
            + $"<a href=\"{Encode(Address(url))}\" style=\"display:inline-block;padding:10px 20px;color:{color};text-decoration:none;font-weight:bold;font-size:14px;"
            + $"font-family:Arial,Helvetica,sans-serif\">{Encode(text)}</a></td></tr></table>";
    }
}

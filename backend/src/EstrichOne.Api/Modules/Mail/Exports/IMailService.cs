namespace EstrichOne.Api.Modules.Mail.Exports;

/// <summary>Anhang einer E-Mail (z. B. Benutzerbrief als PDF).</summary>
public sealed record MailAttachment(string FileName, string ContentType, byte[] Content);

/// <summary>
/// Freie E-Mail. <paramref name="Category"/> und <paramref name="RelatedEntity"/> erscheinen im Versandprotokoll.
/// <paramref name="SenderAddress"/>: „Senden als“ (nur erlaubte Absender, sonst <see cref="ArgumentException"/>); leer = Standard-Absender.
/// <paramref name="SenderUserId"/>: auslösender Benutzer (Anzeigename „Benutzer, Firma“, eigene Adresse).
/// <paramref name="ReplyTo"/>: abweichende Antwortadresse, z. B. der Kunde bei einer Anfrage.
/// <paramref name="HtmlBody"/>: gestalteter Inhalt zusätzlich zum Text; Benutzereingaben darin mit <see cref="CustomerMailHtml.Encode"/> maskieren.
/// </summary>
public sealed record MailRequest(
    string To, string Subject, string TextBody, string? Category = null, string? RelatedEntity = null,
    IReadOnlyList<MailAttachment>? Attachments = null, string? SenderAddress = null, Guid? SenderUserId = null, string? ReplyTo = null,
    string? HtmlBody = null);

/// <summary>Auswahl im Feld „Senden als“; <paramref name="Name"/> ist der Anzeigename im Absender (immer der Betrieb).</summary>
/// <param name="Kind"><c>account</c> (Postfach des Kontos), <c>list</c> (erlaubte Adresse) oder <c>own</c> (eigene Adresse des Benutzers).</param>
/// <param name="SendAs">Die Mail kommt tatsächlich von <paramref name="Address"/>; sonst aus dem Postfach des Kontos mit Antwortadresse.</param>
/// <param name="ReplyTo">Wohin Antworten gehen.</param>
public sealed record MailSenderOption(string Address, string Name, string Kind, bool SendAs, string ReplyTo, bool IsDefault);

/// <summary>
/// E-Mail-Versand für alle Module (SMTP-Konto in Einstellungen → E-Mail). Versand im Hintergrund mit Wiederholung;
/// jede Mail steht im Versandprotokoll. Ohne eingerichtetes Konto liefern die Methoden <c>null</c> (kein Fehler) –
/// Aufrufer bieten dann den bisherigen Weg (z. B. Ausdruck) an.
/// </summary>
public interface IMailService
{
    Task<bool> IsConfiguredAsync(CancellationToken cancellationToken);

    /// <summary>Reiht eine Mail ein; Rückgabe = Protokoll-ID oder null, wenn kein Konto eingerichtet ist.</summary>
    Task<Guid?> QueueAsync(MailRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Mail aus einer Vorlage (<see cref="MailTemplateKeys"/>); Platzhalter <c>{{name}}</c> werden aus
    /// <paramref name="values"/> ersetzt, dazu immer <c>{{firma}}</c> und <c>{{adresse}}</c> (Web-Adresse des Servers).
    /// </summary>
    Task<Guid?> QueueTemplateAsync(string templateKey, string recipient, IReadOnlyDictionary<string, string?> values,
        string? relatedEntity = null, IReadOnlyList<MailAttachment>? attachments = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Einträge samt Inhalt und Anhängen aus dem Versandprotokoll entfernen, auch noch nicht gesendete: alles zum Objekt
    /// (<see cref="MailRequest.RelatedEntity"/>) und, mit <paramref name="recipient"/>, die E-Mails dieser Art an diese Adresse. Wirkt sofort.
    /// </summary>
    Task EraseAsync(IReadOnlyCollection<string> relatedEntities, string? recipient, string category, CancellationToken cancellationToken);

    /// <summary>Betreff und Text einer Vorlage mit ersetzten Platzhaltern (z. B. zur Vorbelegung eines Mailformulars).</summary>
    Task<(string Subject, string Body)> RenderAsync(string templateKey, IReadOnlyDictionary<string, string?> values, CancellationToken cancellationToken);

    /// <summary>Auswahl „Senden als“ für einen Benutzer (leer ohne eingerichtetes Konto); Standard-Absender mit <c>IsDefault</c>.</summary>
    Task<IReadOnlyList<MailSenderOption>> SendersAsync(Guid? userId, CancellationToken cancellationToken);
}

/// <summary>Vorlagen, die andere Module verwenden. Texte sind in Einstellungen → E-Mail → Vorlagen anpassbar.</summary>
public static class MailTemplateKeys
{
    public const string Test = "test";

    /// <summary>Zugangsdaten für neue Benutzer (Platzhalter: name, benutzername, passwort). Anhang: Benutzerbrief (PDF).</summary>
    public const string UserWelcome = "user.welcome";

    /// <summary>Passwort zurückgesetzt (Platzhalter: name, benutzername, passwort).</summary>
    public const string PasswordReset = "user.password_reset";

    /// <summary>Freigabe angefordert (Platzhalter: name, dokument, bauakte, nachricht, link).</summary>
    public const string ApprovalRequested = "approval.requested";

    /// <summary>Freigabe entschieden (Platzhalter: name, dokument, bauakte, entscheidung, kommentar, link).</summary>
    public const string ApprovalDecided = "approval.decided";

    /// <summary>Helpdesk-Ticket geändert (Platzhalter: name, ticket, titel, status, kommentar, link).</summary>
    public const string HelpdeskUpdated = "helpdesk.ticket_updated";

    /// <summary>Abnahme zur Freigabe an den Kunden (Platzhalter: name, bauakte, link, frist). Anhang optional: Abnahmeprotokoll (PDF).</summary>
    public const string AcceptanceCustomerApproval = "acceptance.customer_approval";

    /// <summary>
    /// Bestellung an den Lieferanten (Platzhalter: anrede, lieferant, bestellnummer, bauvorhaben, liefertermin, lieferadresse, absender, telefon).
    /// Anhang: Bestell-PDF.
    /// </summary>
    public const string MaterialOrder = "material.order";

    /// <summary>Einladung ins Subunternehmerportal (Platzhalter: name, subunternehmer, benutzername, passwort, link).</summary>
    public const string SubcontractorInvitation = "subcontractor.invitation";

    /// <summary>Subunternehmerportal: neue Freigabe (Platzhalter: name, subunternehmer, baustelle, anschrift, zeitraum, pfad).</summary>
    public const string SubcontractorShared = "subcontractor.shared";

    /// <summary>Subunternehmerportal: neue Pläne, Dokumente oder Fotos (Platzhalter: name, baustelle, anzahl, dokumente, pfad).</summary>
    public const string SubcontractorDocuments = "subcontractor.documents";

    /// <summary>Subunternehmerportal: Antwort des Büros (Platzhalter: name, baustelle, pfad; ohne Inhalt).</summary>
    public const string SubcontractorReply = "subcontractor.reply";

    /// <summary>Subunternehmerportal: Passwort vergessen (Platzhalter: name, benutzername, pfad, gueltig).</summary>
    public const string SubcontractorPasswordReset = "subcontractor.password_reset";

    /// <summary>Nachricht an den Kunden aus der Bauakte (Platzhalter: anrede, kunde, bauvorhaben, nummer, baustelle, dokumente, firma).</summary>
    public const string CustomerMessage = "customer.message";

    /// <summary>Unterlagen an den Kunden (Platzhalter wie <see cref="CustomerMessage"/>; dokumente = Liste der Anhänge).</summary>
    public const string CustomerDocuments = "customer.documents";

    /// <summary>Protokoll an den Kunden (Anlage- oder Abnahmeprotokoll; Platzhalter wie <see cref="CustomerMessage"/>).</summary>
    public const string CustomerProtocol = "customer.protocol";

    /// <summary>Nachricht von der Kundenseite ohne Bauakte (Platzhalter: anrede, kunde, firma).</summary>
    public const string CustomerContact = "customer.contact";

    /// <summary>Vorlagen, die im Dialog „Per E-Mail senden“ zur Auswahl stehen.</summary>
    public static IReadOnlyList<string> CustomerTemplates { get; } = [CustomerMessage, CustomerDocuments, CustomerProtocol, CustomerContact];

    /// <summary>Archivierung fehlgeschlagen (Platzhalter: dokument, bauakte, fehler, link).</summary>
    public const string ArchiveFailed = "archive.failed";
}

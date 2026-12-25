using System.Text.Json;
using System.Text.RegularExpressions;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace EstrichOne.Api.Modules.Mail;

/// <summary>
/// Versand an Kunden und externe Empfänger mit zentraler Sperre, Signatur und Eintrag im Verlauf der Bauakte
/// (<see cref="ICustomerMailSender"/>).
/// </summary>
internal sealed partial class CustomerMailSender(
    EstrichOneDbContext db, MailSignatureRenderer signatures, TimeProvider clock, MailSignal signal, IAuditLog audit, ICurrentUser currentUser,
    MailSenderResolver senders, ICompanyProfiles companies, ILogger<CustomerMailSender> logger) : ICustomerMailSender
{
    public const int MaxRecipients = 20;
    public const long MaxAttachmentBytes = 20 * 1024 * 1024;

    public async Task<CustomerMailAvailability> GetAvailabilityAsync(CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return Availability(account);
    }

    internal static CustomerMailAvailability Availability(MailAccount? account) => new(
        account?.IsUsable == true,
        account?.IsUsable == true ? account.Transport == MailTransport.Graph ? "graph" : "smtp" : null,
        account?.AutomaticCustomerMails == true,
        account?.AutomaticTypeList ?? []);

    public async Task<CustomerMailStatus?> GetStatusAsync(Guid mailId, CancellationToken cancellationToken) =>
        await db.Set<MailLogEntry>().AsNoTracking().Where(m => m.Id == mailId)
            .Select(m => new CustomerMailStatus(m.Id, m.Status == MailStatus.Sent ? CustomerMailState.Sent : m.Status == MailStatus.Failed
                ? CustomerMailState.Failed : m.Status == MailStatus.Skipped ? CustomerMailState.NotSent : CustomerMailState.Queued,
                m.Attempts, m.CreatedAt, m.SentAt, m.Error))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, CustomerMailStatus>> GetStatusesAsync(IReadOnlyCollection<Guid> mailIds, CancellationToken cancellationToken)
    {
        if (mailIds.Count == 0)
        {
            return new Dictionary<Guid, CustomerMailStatus>();
        }

        var rows = await db.Set<MailLogEntry>().AsNoTracking().Where(m => mailIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Status, m.Attempts, m.CreatedAt, m.SentAt, m.Error }).ToListAsync(cancellationToken);
        return rows.ToDictionary(m => m.Id, m => new CustomerMailStatus(m.Id, State(m.Status), m.Attempts, m.CreatedAt, m.SentAt, m.Error));
    }

    internal static CustomerMailState State(MailStatus status) => status switch
    {
        MailStatus.Sent => CustomerMailState.Sent,
        MailStatus.Failed => CustomerMailState.Failed,
        MailStatus.Skipped => CustomerMailState.NotSent,
        _ => CustomerMailState.Queued,
    };

    public async Task<CustomerMailResult> SendAsync(CustomerMailMessage message, CancellationToken cancellationToken)
    {
        if (Validate(message) is { } invalid)
        {
            return new CustomerMailResult(CustomerMailOutcome.Invalid, null, invalid);
        }

        var account = await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var automatic = message.Trigger == CustomerMailTrigger.Automatic;
        var to = MailDispatcher.Format(message.To.Select(r => (r.Address, r.Name)));
        var subject = Limit(message.Subject.ReplaceLineEndings(" ").Trim(), 300);
        if (account?.IsUsable != true)
        {
            if (automatic)
            {
                // Ohne Konto keine automatische Mail; im Protokoll sichtbar, damit nichts unbemerkt verloren geht.
                await RecordSkippedAsync(message, to, subject, "Kein E-Mail-Konto eingerichtet.", cancellationToken);
            }

            return new CustomerMailResult(CustomerMailOutcome.NotConfigured, null,
                "Es ist kein E-Mail-Konto eingerichtet. Bitte unter System › E-Mail ein Konto einrichten.");
        }

        if (automatic && !Availability(account).CanSendAutomatic(message.AutomaticType!))
        {
            var reason = account.AutomaticCustomerMails
                ? "Diese Art automatischer E-Mails ist ausgeschaltet (System › E-Mail › Automatische E-Mails)."
                : "Automatische E-Mails an Kunden sind ausgeschaltet (System › E-Mail › Automatische E-Mails).";
            var id = await RecordSkippedAsync(message, to, subject, reason, cancellationToken);
            return new CustomerMailResult(CustomerMailOutcome.AutomaticDisabled, id, reason);
        }

        var sender = message.SenderUserId ?? (automatic ? null : CurrentUserId());

        // Sign and Confirm: Absender fest (Postfach des Kontos, Anzeigename Firma, keine abweichende Antwortadresse).
        var locked = message.Category == CustomerMailCategories.Confirmation;
        var (from, problem) = await senders.ResolveAsync(account, message.SenderAddress, sender, locked,
            string.IsNullOrWhiteSpace(message.ReplyTo) ? null : message.ReplyTo.Trim(), cancellationToken);
        if (from is null)
        {
            return new CustomerMailResult(CustomerMailOutcome.Invalid, null, problem);
        }

        var signature = message.AppendSignature ? await signatures.RenderAsync(account, sender, inlineLogo: true, cancellationToken) : null;
        var text = signature is null ? message.TextBody.TrimEnd() : $"{message.TextBody.TrimEnd()}\n\n-- \n{signature.Text}";
        var bodyHtml = message.HtmlBody ?? CustomerMailHtml.FromText(message.TextBody.TrimEnd());
        var html = Document(bodyHtml, signature?.Html);
        if (message.Layout is { } layout)
        {
            // Im Kopf steht immer der Betrieb, nie der Produktname.
            var company = await companies.GetDisplayNameAsync(cancellationToken);
            company = MailSenderResolver.IsProductName(company) && !string.IsNullOrWhiteSpace(account.FromName) ? account.FromName : company;
            text = layout.Text(message.TextBody, signature?.Text, company);
            html = Document(layout.Html(bodyHtml, signature?.Html, company), null, framed: true);
        }

        var attachments = (message.Attachments ?? []).Select(a => new StoredAttachment(SafeFileName(a.FileName), a.ContentType, Convert.ToBase64String(a.Content), null))
            .ToList();
        if (signature?.Logo is { } logo)
        {
            attachments.Add(new StoredAttachment(logo.FileName, logo.ContentType, Convert.ToBase64String(logo.Content), logo.ContentId));
        }

        var names = (message.Attachments ?? []).Select(a => SafeFileName(a.FileName)).ToList();
        var entry = MailLogEntry.QueueCustomer(to,
            message.Cc is { Count: > 0 } cc ? MailDispatcher.Format(cc.Select(r => (r.Address, r.Name))) : null,
            message.Bcc is { Count: > 0 } bcc ? MailDispatcher.Format(bcc.Select(r => (r.Address, r.Name))) : null,
            subject, text, html, from.ReplyTo, message.Category, message.BauakteId,
            message.ContactId, sender, automatic ? message.AutomaticType : null,
            attachments.Count == 0 ? null : JsonSerializer.Serialize(attachments), names.Count == 0 ? null : Limit(string.Join(", ", names), 1000),
            clock.GetUtcNow());
        entry.UseSender(from);
        db.Add(entry);
        RecordHistory(entry, sender, "bauakte.mail_queued");
        await db.SaveChangesAsync(cancellationToken);
        signal.Wake();
        return new CustomerMailResult(CustomerMailOutcome.Queued, entry.Id, null);
    }

    /// <summary>Vollständiges HTML-Dokument aus Inhalt und Signatur.</summary>
    internal static string Document(string bodyHtml, string? signatureHtml, bool framed = false) =>
        "<!DOCTYPE html><html lang=\"de\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"></head><body style=\""
        + (framed ? "margin:0;padding:0;background:#eaf0f8;" : string.Empty) + "font-family:Arial,Helvetica,sans-serif;font-size:14px;color:#32363a\">"
        + bodyHtml + (signatureHtml ?? string.Empty) + "</body></html>";

    /// <summary>Verlauf der Bauakte: Empfänger, Betreff, Anhänge (nie der Inhalt).</summary>
    internal void RecordHistory(MailLogEntry entry, Guid? actor, string action, string? error = null)
    {
        if (entry.BauakteId is not { } bauakte)
        {
            return;
        }

        audit.Record(action, actor, "bauakte", bauakte.ToString(), new Dictionary<string, string?>
        {
            ["mailId"] = entry.Id.ToString(), ["to"] = Limit(entry.To, 500), ["subject"] = Limit(entry.Subject, 200),
            ["attachments"] = entry.AttachmentNames is null ? null : Limit(entry.AttachmentNames, 500), ["category"] = entry.Category,
            ["automatic"] = entry.AutomaticType is null ? null : "true", ["error"] = error is null ? null : Limit(error, 300),
        });
    }

    private async Task<Guid> RecordSkippedAsync(CustomerMailMessage message, string to, string subject, string reason, CancellationToken cancellationToken)
    {
        var entry = MailLogEntry.QueueCustomer(to, null, null, subject, string.Empty, null, null, message.Category, message.BauakteId, message.ContactId,
            null, message.AutomaticType, null,
            message.Attachments is { Count: > 0 } a ? Limit(string.Join(", ", a.Select(x => SafeFileName(x.FileName))), 1000) : null, clock.GetUtcNow());
        entry.Skip(reason);
        db.Add(entry);
        RecordHistory(entry, null, "bauakte.mail_skipped", reason);
        await db.SaveChangesAsync(cancellationToken);
        LogSkipped(logger, message.Category, reason);
        return entry.Id;
    }

    internal static string? Validate(CustomerMailMessage message)
    {
        if (message.To is not { Count: > 0 })
        {
            return "Bitte mindestens einen Empfänger angeben.";
        }

        var all = message.To.Concat(message.Cc ?? []).Concat(message.Bcc ?? []).ToList();
        if (all.Count > MaxRecipients)
        {
            return $"Höchstens {MaxRecipients} Empfänger je E-Mail.";
        }

        if (all.FirstOrDefault(r => !IsValidAddress(r.Address)) is { } bad)
        {
            return $"Ungültige E-Mail-Adresse: {Limit(bad.Address, 100)}";
        }

        if (!string.IsNullOrWhiteSpace(message.ReplyTo) && !IsValidAddress(message.ReplyTo))
        {
            return "Die Antwortadresse ist ungültig.";
        }

        if (string.IsNullOrWhiteSpace(message.Subject) || message.Subject.Length > 300)
        {
            return "Bitte einen Betreff angeben (bis 300 Zeichen).";
        }

        if (string.IsNullOrWhiteSpace(message.TextBody) || message.TextBody.Length > 50_000)
        {
            return "Bitte einen Text angeben (bis 50 000 Zeichen).";
        }

        if (message.HtmlBody is { Length: > 200_000 })
        {
            return "Der HTML-Teil ist zu lang.";
        }

        if ((message.Attachments ?? []).Sum(a => (long)a.Content.Length) > MaxAttachmentBytes)
        {
            return "Anhänge sind zusammen größer als 20 MB. Bitte weniger oder kleinere Dokumente auswählen.";
        }

        if (message.Trigger == CustomerMailTrigger.Automatic
            && !AutomaticMailTypes.All.Any(t => t.Key == message.AutomaticType))
        {
            return "Automatische E-Mails brauchen eine bekannte Art (AutomaticMailTypes).";
        }

        return null;
    }

    /// <summary>Genau eine Adresse, ohne Anzeigename, Zeilenumbrüche oder Kommas (keine Kopfzeilen-Injektion).</summary>
    internal static bool IsValidAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address) || address.Length > 254 || address.Any(c => char.IsControl(c) || c is ',' or ';' or '<' or '>' or '"' or ' '))
        {
            return false;
        }

        return MailboxAddress.TryParse(address.Trim(), out var parsed) && parsed.Address == address.Trim() && SimpleAddress().IsMatch(parsed.Address);
    }

    internal static string SafeFileName(string name)
    {
        var cleaned = string.Concat(name.Where(c => !char.IsControl(c) && c is not ('/' or '\\' or '"'))).Trim();
        return cleaned.Length == 0 ? "Anhang" : Limit(cleaned, 150);
    }

    /// <summary>Angemeldeter Benutzer; im Hintergrund (ohne Anfrage) keiner.</summary>
    private Guid? CurrentUserId()
    {
        try
        {
            return currentUser.UserId;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static string Limit(string value, int length) => value.Length > length ? value[..length] : value;

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.None, 1000)]
    private static partial Regex SimpleAddress();

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-Mail ({Category}) nicht gesendet: {Reason}")]
    private static partial void LogSkipped(ILogger logger, string category, string reason);
}

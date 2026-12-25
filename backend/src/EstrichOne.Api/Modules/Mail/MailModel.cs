using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Mail;

public enum MailSecurity
{
    /// <summary>STARTTLS (Port 587) – Standard bei den meisten Anbietern.</summary>
    StartTls,

    /// <summary>SSL/TLS ab Verbindungsbeginn (Port 465).</summary>
    SslOnConnect,

    /// <summary>Unverschlüsselt (nur interne Relays, z. B. im Firmennetz).</summary>
    None,
}

public enum MailStatus
{
    Queued,
    Sent,
    Failed,

    /// <summary>
    /// Nicht gesendet: kein E-Mail-Konto eingerichtet oder automatische E-Mails an Kunden ausgeschaltet. Steht im Protokoll,
    /// damit nichts unbemerkt verloren geht; ohne Inhalt, keine Wiederholung.
    /// </summary>
    Skipped,
}

/// <summary>Versandweg des E-Mail-Kontos.</summary>
public enum MailTransport
{
    /// <summary>SMTP-Server (Anbieter, eigenes Relay).</summary>
    Smtp,

    /// <summary>Microsoft 365 / Exchange Online über Microsoft Graph (App-Registrierung, Sammelpostfach).</summary>
    Graph,
}

/// <summary>Anzeigename im Absender (From) jeder Mail.</summary>
public enum MailSenderNameMode
{
    /// <summary>Nur der Firmenname aus den Firmendaten (Vorgabe).</summary>
    Company,

    /// <summary>„Vorname Nachname, Firma“, wenn ein Benutzer die Mail auslöst; sonst nur die Firma.</summary>
    UserAndCompany,
}

/// <summary>Anmeldung der App-Registrierung bei Entra ID.</summary>
public enum MailGraphAuth
{
    Secret,
    Certificate,
}

/// <summary>
/// E-Mail-Konto (eines je Installation): SMTP oder Microsoft 365 (Graph) mit Sammelpostfach, dazu Signatur und die Sperre
/// für automatische E-Mails an Kunden. Passwort, Clientschlüssel und Zertifikat liegen nur verschlüsselt (Data Protection) in der Datenbank.
/// </summary>
public sealed class MailAccount : IAuditedEntity
{
    public static readonly Guid SingletonId = new("00006a11-0000-7000-8000-000000000001");

    public Guid Id { get; private set; } = SingletonId;
    public bool Enabled { get; private set; }
    public string Host { get; private set; } = string.Empty;
    public int Port { get; private set; } = 587;
    public MailSecurity Security { get; private set; } = MailSecurity.StartTls;
    public string? UserName { get; private set; }
    public string? ProtectedPassword { get; private set; }
    public string FromAddress { get; private set; } = string.Empty;
    public string? FromName { get; private set; }
    public string? ReplyTo { get; private set; }
    public DateTimeOffset? LastTestAt { get; private set; }
    public bool? LastTestOk { get; private set; }
    public string? LastTestError { get; private set; }

    public MailTransport Transport { get; private set; } = MailTransport.Smtp;
    public string? GraphTenantId { get; private set; }
    public string? GraphClientId { get; private set; }
    public MailGraphAuth GraphAuth { get; private set; } = MailGraphAuth.Secret;
    public string? ProtectedGraphSecret { get; private set; }
    public string? ProtectedGraphCertificate { get; private set; }

    /// <summary>Sammelpostfach (oder Benutzerpostfach), aus dem gesendet wird.</summary>
    public string? GraphMailbox { get; private set; }

    /// <summary>Gesendete Mails im Ordner „Gesendete Elemente“ des Postfachs ablegen.</summary>
    public bool GraphSaveToSentItems { get; private set; } = true;

    /// <summary>Hauptschalter „Automatische E-Mails an Kunden“ (ab Werk aus).</summary>
    public bool AutomaticCustomerMails { get; private set; }

    /// <summary>Eingeschaltete Arten automatischer E-Mails (<see cref="Exports.AutomaticMailTypes"/>), kommagetrennt.</summary>
    public string? AutomaticTypes { get; private set; }

    public bool SignatureEnabled { get; private set; } = true;
    public string? SignatureText { get; private set; }
    public string? SignatureHtml { get; private set; }

    /// <summary>Firmenlogo in der HTML-Signatur (Platzhalter <c>{{logo}}</c>).</summary>
    public bool SignatureLogo { get; private set; } = true;

    /// <summary>Benutzer dürfen eine eigene Signatur hinterlegen.</summary>
    public bool AllowUserSignatures { get; private set; } = true;

    /// <summary>Anzeigename im Absender: Firma (Vorgabe) oder Benutzer und Firma.</summary>
    public MailSenderNameMode SenderNameMode { get; private set; } = MailSenderNameMode.Company;

    /// <summary>Benutzer dürfen ihre eigene Adresse (Benutzerkonto) als Antwortadresse wählen („Senden als“ mit eigener Adresse).</summary>
    public bool AllowOwnAddress { get; private set; }

    /// <summary>Standard-Absender aus <see cref="MailSenderAddress"/>; leer = Postfach des Kontos.</summary>
    public string? DefaultSenderAddress { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public static MailAccount Create() => new();

    public IReadOnlyList<string> AutomaticTypeList =>
        (AutomaticTypes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Wechselt den Versandweg; das Ergebnis der letzten Testmail galt dem alten Weg und wird verworfen.</summary>
    public void UseTransport(MailTransport transport)
    {
        if (Transport == transport)
            return;
        Transport = transport;
        LastTestAt = null;
        LastTestOk = null;
        LastTestError = null;
    }

    public void UpdateGraph(string? tenantId, string? clientId, MailGraphAuth auth, string? mailbox, bool saveToSentItems)
    {
        GraphTenantId = string.IsNullOrWhiteSpace(tenantId) ? null : tenantId.Trim();
        GraphClientId = string.IsNullOrWhiteSpace(clientId) ? null : clientId.Trim();
        GraphAuth = auth;
        GraphMailbox = string.IsNullOrWhiteSpace(mailbox) ? null : mailbox.Trim();
        GraphSaveToSentItems = saveToSentItems;
    }

    public void SetProtectedGraphSecret(string? value) => ProtectedGraphSecret = value;

    public void SetProtectedGraphCertificate(string? value) => ProtectedGraphCertificate = value;

    public void UpdateAutomatic(bool enabled, IEnumerable<string> types)
    {
        AutomaticCustomerMails = enabled;
        var known = Exports.AutomaticMailTypes.All.Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
        var list = types.Where(known.Contains).Distinct(StringComparer.Ordinal).ToList();
        AutomaticTypes = list.Count == 0 ? null : string.Join(',', list);
    }

    public void UpdateSignature(bool enabled, string? text, string? html, bool logo, bool allowUserSignatures)
    {
        SignatureEnabled = enabled;
        SignatureText = string.IsNullOrWhiteSpace(text) ? null : text;
        SignatureHtml = string.IsNullOrWhiteSpace(html) ? null : html;
        SignatureLogo = logo;
        AllowUserSignatures = allowUserSignatures;
    }

    public void Update(bool enabled, string host, int port, MailSecurity security, string? userName, string fromAddress, string? fromName,
        string? replyTo)
    {
        Enabled = enabled;
        Host = host.Trim();
        Port = port;
        Security = security;
        UserName = string.IsNullOrWhiteSpace(userName) ? null : userName.Trim();
        FromAddress = fromAddress.Trim();
        FromName = string.IsNullOrWhiteSpace(fromName) ? null : fromName.Trim();
        ReplyTo = string.IsNullOrWhiteSpace(replyTo) ? null : replyTo.Trim();
    }

    public void UpdateSenders(MailSenderNameMode mode, bool allowOwnAddress, string? defaultSenderAddress)
    {
        SenderNameMode = mode;
        AllowOwnAddress = allowOwnAddress;
        DefaultSenderAddress = string.IsNullOrWhiteSpace(defaultSenderAddress) ? null : defaultSenderAddress.Trim().ToLowerInvariant();
    }

    public void SetProtectedPassword(string? protectedPassword) => ProtectedPassword = protectedPassword;

    public void Tested(DateTimeOffset at, string? error)
    {
        LastTestAt = at;
        LastTestOk = error is null;
        LastTestError = error;
    }

    /// <summary>Eingerichtet und eingeschaltet: Versand möglich.</summary>
    public bool IsUsable => Enabled && IsComplete;

    /// <summary>Alle Pflichtangaben des gewählten Versandwegs vorhanden (unabhängig vom Schalter).</summary>
    public bool IsComplete => Transport == MailTransport.Graph
        ? GraphTenantId is not null && GraphClientId is not null && GraphMailbox is not null
            && (GraphAuth == MailGraphAuth.Secret ? ProtectedGraphSecret is not null : ProtectedGraphCertificate is not null)
        : Host.Length > 0 && FromAddress.Length > 0;

    /// <summary>Absenderadresse für Anzeige und Protokoll.</summary>
    public string SenderAddress => Transport == MailTransport.Graph ? GraphMailbox ?? string.Empty : FromAddress;
}

/// <summary>
/// Erlaubte Absenderadresse („Senden als“), gepflegt unter System, E-Mail. <see cref="SendAs"/>: die Mail kommt tatsächlich von dieser
/// Adresse (Microsoft 365: aus diesem Postfach; SMTP: als From, wenn der Server es erlaubt). Sonst geht sie aus dem Postfach des Kontos
/// mit dieser Adresse als Antwortadresse (Reply-To). Ohne Eintrag hier ist keine andere Absenderadresse möglich.
/// </summary>
public sealed class MailSenderAddress : IAuditedEntity
{
    public Guid Id { get; private set; }

    /// <summary>Adresse, kleingeschrieben.</summary>
    public string Address { get; private set; } = string.Empty;

    /// <summary>Anzeigename; leer = Firmenname (bzw. Benutzer und Firma, je nach Einstellung).</summary>
    public string? DisplayName { get; private set; }

    public bool SendAs { get; private set; }
    public int SortOrder { get; private set; }
    public DateTimeOffset? LastTestAt { get; private set; }
    public bool? LastTestOk { get; private set; }
    public string? LastTestError { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public static MailSenderAddress Create(Guid id, string address) => new() { Id = id, Address = address.Trim().ToLowerInvariant() };

    public void Update(string? displayName, bool sendAs, int sortOrder)
    {
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
        if (SendAs != sendAs)
        {
            LastTestAt = null;
            LastTestOk = null;
            LastTestError = null;
        }

        SendAs = sendAs;
        SortOrder = sortOrder;
    }

    public void Tested(DateTimeOffset at, string? error)
    {
        LastTestAt = at;
        LastTestOk = error is null;
        LastTestError = error is { Length: > 1000 } ? error[..1000] : error;
    }
}

/// <summary>Eigene Signatur eines Benutzers (überschreibt die Firmensignatur, wenn erlaubt).</summary>
public sealed class MailUserSignature : IAuditedEntity
{
    public Guid UserId { get; private set; }
    public string? Text { get; private set; }
    public string? Html { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public static MailUserSignature Create(Guid userId) => new() { UserId = userId };

    public void Update(string? text, string? html)
    {
        Text = string.IsNullOrWhiteSpace(text) ? null : text;
        Html = string.IsNullOrWhiteSpace(html) ? null : html;
    }
}

/// <summary>Angepasste Vorlage; ohne Eintrag gilt der eingebaute Text (<see cref="DefaultMailTemplates"/>).</summary>
public sealed class MailTemplate : IAuditedEntity
{
    public string Key { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public static MailTemplate Create(string key) => new() { Key = key };

    public void Update(string subject, string body)
    {
        Subject = subject.Trim();
        Body = body;
    }
}

/// <summary>Versandprotokoll; zugleich Warteschlange (Status Queued) mit Wiederholung.</summary>
public sealed class MailLogEntry : IAuditedEntity
{
    public Guid Id { get; private set; }
    public string To { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public string? TemplateKey { get; private set; }
    public string? Category { get; private set; }
    public string? RelatedEntity { get; private set; }

    /// <summary>Anhänge (JSON mit Base64) bis zum Versand; danach geleert, nur die Namen bleiben.</summary>
    public string? AttachmentsJson { get; private set; }
    public string? AttachmentNames { get; private set; }

    /// <summary>Weitere Empfänger (Kopie, Blindkopie) wie <see cref="To"/> als Adressliste.</summary>
    public string? Cc { get; private set; }
    public string? Bcc { get; private set; }

    /// <summary>HTML-Teil mit Signatur (bis zum Versand; danach geleert wie <see cref="Body"/>).</summary>
    public string? HtmlBody { get; private set; }
    public string? ReplyTo { get; private set; }

    /// <summary>Gewählter Absender („Senden als“); leer = Postfach des Kontos.</summary>
    public string? FromAddress { get; private set; }

    /// <summary>Anzeigename im From (Firma bzw. Benutzer und Firma), beim Einreihen festgelegt.</summary>
    public string? FromName { get; private set; }

    /// <summary>Tatsächlich von <see cref="FromAddress"/> senden (sonst Postfach des Kontos, Antwortadresse = <see cref="FromAddress"/>).</summary>
    public bool SendAs { get; private set; }

    /// <summary>Bauakte bzw. Kunde (Verlauf der Bauakte, Anonymisierung).</summary>
    public Guid? BauakteId { get; private set; }
    public Guid? ContactId { get; private set; }

    /// <summary>Benutzer, der die Mail ausgelöst hat (bei automatischen Mails leer).</summary>
    public Guid? SenderUserId { get; private set; }

    /// <summary>Automatisch ausgelöst (Art aus <see cref="Exports.AutomaticMailTypes"/>); leer bei manuellem Versand und internen Mails.</summary>
    public string? AutomaticType { get; private set; }

    public MailStatus Status { get; private set; } = MailStatus.Queued;
    public int Attempts { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public string? Error { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private MailLogEntry()
    {
    }

    public static MailLogEntry Queue(string to, string subject, string body, string? templateKey, string? category, string? relatedEntity,
        string? attachmentsJson, string? attachmentNames, DateTimeOffset now, string? html = null) => new()
    {
        Id = Guid.CreateVersion7(now), To = to, Subject = subject, Body = body, HtmlBody = html, TemplateKey = templateKey, Category = category,
        RelatedEntity = relatedEntity, AttachmentsJson = attachmentsJson, AttachmentNames = attachmentNames, NextAttemptAt = now,
    };

    /// <summary>Mail an Kunden bzw. externe Empfänger (mehrere Empfänger, HTML, Bezug zu Bauakte und Kunde).</summary>
    public static MailLogEntry QueueCustomer(string to, string? cc, string? bcc, string subject, string body, string? html, string? replyTo,
        string category, Guid? bauakteId, Guid? contactId, Guid? senderUserId, string? automaticType, string? attachmentsJson, string? attachmentNames,
        DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now), To = to, Cc = cc, Bcc = bcc, Subject = subject, Body = body, HtmlBody = html, ReplyTo = replyTo, Category = category,
        BauakteId = bauakteId, ContactId = contactId, SenderUserId = senderUserId, AutomaticType = automaticType,
        RelatedEntity = bauakteId is { } b ? $"bauakte:{b}" : contactId is { } c ? $"contact:{c}" : null,
        AttachmentsJson = attachmentsJson, AttachmentNames = attachmentNames, NextAttemptAt = now,
    };

    /// <summary>Absender festlegen (aus <see cref="MailSenderResolver"/>).</summary>
    public void UseSender(MailSenderChoice sender)
    {
        FromAddress = sender.Address;
        FromName = sender.Name.Length == 0 ? null : sender.Name;
        SendAs = sender.SendAs && sender.Address is not null;
        ReplyTo = sender.ReplyTo;
    }

    public void AnswerTo(string address) => ReplyTo = address;

    /// <summary>Nicht gesendet (kein Konto, automatische Mails aus): ohne Inhalt, ohne Wiederholung.</summary>
    public void Skip(string reason)
    {
        Status = MailStatus.Skipped;
        Error = reason.Length > 1000 ? reason[..1000] : reason;
        Body = string.Empty;
        HtmlBody = null;
        AttachmentsJson = null;
    }

    public void Sent(DateTimeOffset at)
    {
        Attempts++;
        Status = MailStatus.Sent;
        SentAt = at;
        Error = null;
        AttachmentsJson = null;
        // Inhalt nach dem Versand nicht aufbewahren (kann Einmalpasswörter oder Bestätigungslinks enthalten); Protokoll behält Empfänger und Betreff.
        Body = string.Empty;
        HtmlBody = null;
    }

    /// <summary>Empfänger und Inhalt entfernen (Kunde gelöscht oder anonymisiert); Zeitpunkt und Status bleiben im Protokoll.</summary>
    public void Anonymize()
    {
        To = "anonymisiert";
        Cc = null;
        Bcc = null;
        Subject = "(anonymisiert)";
        Body = string.Empty;
        HtmlBody = null;
        AttachmentsJson = null;
        AttachmentNames = null;
        if (Status == MailStatus.Queued)
        {
            Failed("Empfänger gelöscht", NextAttemptAt, permanent: true);
        }
    }

    /// <summary>Wiederholung nach 1, 5, 30 Minuten und 2 Stunden; danach endgültig fehlgeschlagen.</summary>
    public void Failed(string error, DateTimeOffset now, bool permanent)
    {
        Attempts++;
        Error = error.Length > 1000 ? error[..1000] : error;
        TimeSpan? delay = permanent ? null : Attempts switch
        {
            1 => TimeSpan.FromMinutes(1),
            2 => TimeSpan.FromMinutes(5),
            3 => TimeSpan.FromMinutes(30),
            4 => TimeSpan.FromHours(2),
            _ => null,
        };
        if (delay is { } wait)
        {
            NextAttemptAt = now + wait;
        }
        else
        {
            Status = MailStatus.Failed;
        }
    }

    /// <summary>Fehlgeschlagene Mail erneut senden, wartende sofort. Ohne Inhalt oder schon gesendet: <c>false</c>.</summary>
    public bool SendNow(DateTimeOffset now)
    {
        if (Status is not (MailStatus.Failed or MailStatus.Queued) || Body.Length == 0)
        {
            return false;
        }

        Status = MailStatus.Queued;
        NextAttemptAt = now;
        return true;
    }

    /// <summary>Wartende Mail nicht mehr senden.</summary>
    public bool Cancel()
    {
        if (Status != MailStatus.Queued)
        {
            return false;
        }

        Skip("Versand in der Verwaltung abgebrochen.");
        return true;
    }

    public void Retry(DateTimeOffset now)
    {
        if (Status == MailStatus.Failed)
        {
            Status = MailStatus.Queued;
            NextAttemptAt = now;
        }
    }
}

internal sealed class MailAccountConfiguration : IEntityTypeConfiguration<MailAccount>
{
    public void Configure(EntityTypeBuilder<MailAccount> builder)
    {
        builder.ToTable("mail_account");
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Host).HasMaxLength(253);
        builder.Property(a => a.Security).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.UserName).HasMaxLength(254);
        builder.Property(a => a.FromAddress).HasMaxLength(254);
        builder.Property(a => a.FromName).HasMaxLength(200);
        builder.Property(a => a.ReplyTo).HasMaxLength(254);
        builder.Property(a => a.LastTestError).HasMaxLength(1000);
        builder.Property(a => a.Transport).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.GraphTenantId).HasMaxLength(100);
        builder.Property(a => a.GraphClientId).HasMaxLength(100);
        builder.Property(a => a.GraphAuth).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.GraphMailbox).HasMaxLength(254);
        builder.Property(a => a.AutomaticTypes).HasMaxLength(500);
        builder.Property(a => a.SignatureText).HasMaxLength(4000);
        builder.Property(a => a.SignatureHtml).HasMaxLength(20_000);
        builder.Property(a => a.GraphSaveToSentItems).HasDefaultValue(true);
        builder.Property(a => a.SignatureEnabled).HasDefaultValue(true);
        builder.Property(a => a.SignatureLogo).HasDefaultValue(true);
        builder.Property(a => a.AllowUserSignatures).HasDefaultValue(true);
        builder.Property(a => a.SenderNameMode).HasConversion<string>().HasMaxLength(20).HasDefaultValue(MailSenderNameMode.Company);
        builder.Property(a => a.AllowOwnAddress).HasDefaultValue(false);
        builder.Property(a => a.DefaultSenderAddress).HasMaxLength(254);
    }
}

internal sealed class MailSenderAddressConfiguration : IEntityTypeConfiguration<MailSenderAddress>
{
    public void Configure(EntityTypeBuilder<MailSenderAddress> builder)
    {
        builder.ToTable("mail_sender_addresses");
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Address).HasMaxLength(254);
        builder.HasIndex(a => a.Address).IsUnique();
        builder.Property(a => a.DisplayName).HasMaxLength(200);
        builder.Property(a => a.LastTestError).HasMaxLength(1000);
    }
}

internal sealed class MailUserSignatureConfiguration : IEntityTypeConfiguration<MailUserSignature>
{
    public void Configure(EntityTypeBuilder<MailUserSignature> builder)
    {
        builder.ToTable("mail_user_signatures");
        builder.HasKey(s => s.UserId);
        builder.Property(s => s.Text).HasMaxLength(4000);
        builder.Property(s => s.Html).HasMaxLength(20_000);
    }
}

internal sealed class MailTemplateConfiguration : IEntityTypeConfiguration<MailTemplate>
{
    public void Configure(EntityTypeBuilder<MailTemplate> builder)
    {
        builder.ToTable("mail_templates");
        builder.HasKey(t => t.Key);
        builder.Property(t => t.Key).HasMaxLength(60);
        builder.Property(t => t.Subject).HasMaxLength(300);
        builder.Property(t => t.Body).HasMaxLength(20_000);
    }
}

internal sealed class MailLogEntryConfiguration : IEntityTypeConfiguration<MailLogEntry>
{
    public void Configure(EntityTypeBuilder<MailLogEntry> builder)
    {
        builder.ToTable("mail_log");
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.To).HasMaxLength(2000);
        builder.Property(m => m.Cc).HasMaxLength(2000);
        builder.Property(m => m.Bcc).HasMaxLength(2000);
        builder.Property(m => m.ReplyTo).HasMaxLength(254);
        builder.Property(m => m.FromAddress).HasMaxLength(254);
        builder.Property(m => m.FromName).HasMaxLength(200);
        builder.Property(m => m.SendAs).HasDefaultValue(false);
        builder.Property(m => m.AutomaticType).HasMaxLength(40);
        builder.HasIndex(m => m.BauakteId);
        builder.HasIndex(m => m.ContactId);
        builder.Property(m => m.Subject).HasMaxLength(300);
        builder.Property(m => m.TemplateKey).HasMaxLength(60);
        builder.Property(m => m.Category).HasMaxLength(60);
        builder.Property(m => m.RelatedEntity).HasMaxLength(100);
        builder.Property(m => m.AttachmentNames).HasMaxLength(1000);
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Error).HasMaxLength(1000);
        builder.HasIndex(m => new { m.Status, m.NextAttemptAt });
        builder.HasIndex(m => m.CreatedAt);
    }
}

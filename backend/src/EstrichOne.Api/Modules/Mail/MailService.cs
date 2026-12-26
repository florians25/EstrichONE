using System.Text.Json;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MimeKit;

namespace EstrichOne.Api.Modules.Mail;

/// <summary>Versendet über das eingerichtete SMTP-Konto. Getrennt, damit Tests und Testmail denselben Weg nehmen.</summary>
public sealed class SmtpSender(IDataProtectionProvider protection)
{
    public const string ProtectorPurpose = "EstrichOne.Mail.Password";

    public string Protect(string password) => protection.CreateProtector(ProtectorPurpose).Protect(password);

    public Task SendAsync(MailAccount account, string to, string subject, string body, IReadOnlyList<MailAttachment> attachments,
        CancellationToken cancellationToken) =>
        SendAsync(account, new OutgoingMail(to, null, null, subject, body, null, null,
            attachments.Select(a => new OutgoingAttachment(a.FileName, a.ContentType, a.Content, null)).ToList()), cancellationToken);

    public async Task SendAsync(MailAccount account, OutgoingMail mail, CancellationToken cancellationToken)
    {
        var message = mail.ToMime(account.FromAddress);
        using var smtp = new SmtpClient { Timeout = 30_000 };
        var security = account.Security switch
        {
            MailSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
            MailSecurity.None => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls,
        };
        await smtp.ConnectAsync(account.Host, account.Port, security, cancellationToken);
        if (account.UserName is not null)
        {
            var password = account.ProtectedPassword is null
                ? string.Empty
                : protection.CreateProtector(ProtectorPurpose).Unprotect(account.ProtectedPassword);
            await smtp.AuthenticateAsync(account.UserName, password, cancellationToken);
        }

        try
        {
            await smtp.SendAsync(message, cancellationToken);
        }
        catch (SmtpCommandException exception) when (mail.SendAsAddress is { } other
            && !string.Equals(other, account.FromAddress, StringComparison.OrdinalIgnoreCase) && IsSendAsDenied(exception))
        {
            throw new MailSendException($"Der Mailserver erlaubt das Senden als {other} nicht ({exception.Message.Trim()}). Bitte beim Anbieter freischalten "
                + "oder die Adresse unter System, E-Mail nur als Antwortadresse verwenden.", true, true);
        }

        await smtp.DisconnectAsync(true, cancellationToken);
    }

    /// <summary>Absender abgelehnt (MAIL FROM) oder „SendAsDenied“ (Exchange, nach DATA).</summary>
    internal static bool IsSendAsDenied(SmtpCommandException exception) =>
        exception.ErrorCode == SmtpErrorCode.SenderNotAccepted
        || exception.Message.Contains("SendAsDenied", StringComparison.OrdinalIgnoreCase)
        || exception.Message.Contains("not owned", StringComparison.OrdinalIgnoreCase)
        || exception.Message.Contains("5.7.60", StringComparison.Ordinal)
        || exception.Message.Contains("5.7.1", StringComparison.Ordinal) && exception.Message.Contains("sender", StringComparison.OrdinalIgnoreCase);

    /// <summary>Verständliche Ursache statt Ausnahme-Text.</summary>
    public static (string Message, bool Permanent) Describe(Exception exception) => exception switch
    {
        AuthenticationException => ("Anmeldung am Mailserver fehlgeschlagen. Bitte Benutzername und Passwort prüfen.", true),
        SslHandshakeException => ("Verschlüsselung fehlgeschlagen. Bitte Sicherheit (STARTTLS/SSL) und Port prüfen.", false),
        SmtpCommandException command when command.ErrorCode == SmtpErrorCode.RecipientNotAccepted =>
            ($"Empfänger abgelehnt: {command.Message}", true),
        SmtpCommandException command when command.ErrorCode == SmtpErrorCode.SenderNotAccepted =>
            ($"Absenderadresse abgelehnt: {command.Message}", true),
        SmtpCommandException command => ($"Mailserver meldet: {command.Message}", false),
        SmtpProtocolException protocol => ($"Protokollfehler: {protocol.Message}", false),
        ParseException => ("Ungültige E-Mail-Adresse.", true),
        System.Net.Sockets.SocketException socket => ($"Mailserver nicht erreichbar ({socket.SocketErrorCode}). Bitte Server und Port prüfen.", false),
        TimeoutException or OperationCanceledException => ("Zeitüberschreitung beim Mailserver.", false),
        System.Security.Cryptography.CryptographicException => ("Gespeichertes Passwort nicht lesbar. Bitte neu eingeben.", true),
        IOException io => ($"Verbindung abgebrochen: {io.Message}", false),
        _ => (exception.Message, false),
    };
}

internal sealed record StoredAttachment(string FileName, string ContentType, string Base64, string? ContentId = null);

/// <summary>Öffentliche Schnittstelle für andere Module und Verwaltung der Warteschlange.</summary>
internal sealed partial class MailService(
    EstrichOneDbContext db, MailDispatcher sender, TimeProvider clock, IOptions<EstrichOneOptions> options,
    MailSignal signal, ISystemSettings systemSettings, IAuditLog audit, MailSenderResolver senders, ILogger<MailService> logger) : IMailService
{
    public const long MaxAttachmentBytes = 10 * 1024 * 1024;

    public async Task<MailAccount?> AccountAsync(CancellationToken cancellationToken) =>
        await db.Set<MailAccount>().SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> IsConfiguredAsync(CancellationToken cancellationToken) =>
        (await AccountAsync(cancellationToken))?.IsUsable == true;

    public Task EraseAsync(IReadOnlyCollection<string> relatedEntities, string? recipient, string category, CancellationToken cancellationToken)
    {
        var address = recipient?.Trim().ToLowerInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // Vergleich läuft in der Datenbank.
        return db.Set<MailLogEntry>().Where(m => (m.RelatedEntity != null && relatedEntities.Contains(m.RelatedEntity))
            || (address != null && m.Category == category && m.To.ToLower() == address)).ExecuteDeleteAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
    }

    public async Task<IReadOnlyList<MailSenderOption>> SendersAsync(Guid? userId, CancellationToken cancellationToken) =>
        await AccountAsync(cancellationToken) is { IsUsable: true } account ? await senders.OptionsAsync(account, userId, cancellationToken) : [];

    public async Task<Guid?> QueueAsync(MailRequest request, CancellationToken cancellationToken) =>
        await QueueCoreAsync(request, null, cancellationToken);

    public async Task<Guid?> QueueTemplateAsync(string templateKey, string recipient, IReadOnlyDictionary<string, string?> values,
        string? relatedEntity = null, IReadOnlyList<MailAttachment>? attachments = null, CancellationToken cancellationToken = default)
    {
        if (!await NotificationEnabledAsync(templateKey, cancellationToken))
        {
            return null;
        }

        var (subject, body) = await RenderAsync(templateKey, values, cancellationToken);
        if (AutomaticTypeOf(templateKey) is { } automaticType)
        {
            // Automatische Mail an Externe (z. B. Subunternehmerportal): nur mit eingeschalteter Einstellung „Automatische E-Mails“.
            var account = await AccountAsync(cancellationToken);
            if (account?.IsUsable == true && !CustomerMailSender.Availability(account).CanSendAutomatic(automaticType))
            {
                var skipped = MailLogEntry.Queue(Limit(recipient.Trim(), 254), Limit(subject, 300), string.Empty, templateKey, templateKey, relatedEntity, null,
                    null, clock.GetUtcNow());
                skipped.Skip(account.AutomaticCustomerMails
                    ? "Diese Art automatischer E-Mails ist ausgeschaltet (System › E-Mail › Automatische E-Mails)."
                    : "Automatische E-Mails an Kunden sind ausgeschaltet (System › E-Mail › Automatische E-Mails).");
                db.Add(skipped);
                await db.SaveChangesAsync(cancellationToken);
                return null;
            }
        }

        return await QueueCoreAsync(new MailRequest(recipient, subject, body, templateKey, relatedEntity, attachments), templateKey, cancellationToken);
    }

    /// <summary>
    /// Vorlagen, die ohne ausdrücklichen Klick auf „Senden“ an Externe gehen (Einladung und Benachrichtigungen im Subunternehmerportal).
    /// „Passwort vergessen“ fordert der Empfänger selbst an und gilt nicht als automatische Mail.
    /// </summary>
    internal static string? AutomaticTypeOf(string templateKey) => templateKey switch
    {
        MailTemplateKeys.SubcontractorInvitation or MailTemplateKeys.SubcontractorShared or MailTemplateKeys.SubcontractorDocuments
            or MailTemplateKeys.SubcontractorReply => AutomaticMailTypes.Portal,
        _ => null,
    };

    /// <summary>Schalter aus Einstellungen → Benachrichtigungen (Bereich <c>notifications</c> der Installationseinstellungen).</summary>
    private async Task<bool> NotificationEnabledAsync(string templateKey, CancellationToken cancellationToken)
    {
        var notifications = (await systemSettings.GetAsync(cancellationToken)).Notifications;
        return templateKey switch
        {
            MailTemplateKeys.ApprovalRequested => notifications.ApprovalRequested,
            MailTemplateKeys.ApprovalDecided => notifications.ApprovalDecided,
            MailTemplateKeys.HelpdeskUpdated => notifications.HelpdeskUpdates,
            MailTemplateKeys.UserWelcome or MailTemplateKeys.PasswordReset => notifications.NewUserLetterByEmail,
            _ => true,
        };
    }

    public async Task<(string Subject, string Body)> RenderAsync(string templateKey, IReadOnlyDictionary<string, string?> values,
        CancellationToken cancellationToken)
    {
        var definition = DefaultMailTemplates.Find(templateKey)
            ?? throw new ArgumentException($"Unbekannte Vorlage '{templateKey}'.", nameof(templateKey));
        var custom = await db.Set<MailTemplate>().AsNoTracking().SingleOrDefaultAsync(t => t.Key == templateKey, cancellationToken);
        var all = new Dictionary<string, string?>(values, StringComparer.Ordinal)
        {
            ["firma"] = values.GetValueOrDefault("firma") ?? await senders.CompanyNameAsync(cancellationToken),
            ["adresse"] = values.GetValueOrDefault("adresse") ?? options.Value.PublicUrl?.ToString().TrimEnd('/') ?? string.Empty,
        };
        return (DefaultMailTemplates.Render(custom?.Subject ?? definition.Subject, all), DefaultMailTemplates.Render(custom?.Body ?? definition.Body, all));
    }

    private async Task<Guid?> QueueCoreAsync(MailRequest request, string? templateKey, CancellationToken cancellationToken)
    {
        var account = await AccountAsync(cancellationToken);
        if (account?.IsUsable != true)
        {
            // Nicht still verwerfen: im Versandprotokoll als „Nicht gesendet“ und im Serverprotokoll vermerken.
            if (MailboxAddress.TryParse(request.To ?? string.Empty, out _))
            {
                var skipped = MailLogEntry.Queue(Limit(request.To!.Trim(), 254), Limit(request.Subject, 300), string.Empty, templateKey, request.Category,
                    request.RelatedEntity, null, null, clock.GetUtcNow());
                skipped.Skip("Kein E-Mail-Konto eingerichtet.");
                db.Add(skipped);
                await db.SaveChangesAsync(cancellationToken);
            }

            LogNotConfigured(logger, templateKey ?? request.Category ?? "mail");
            return null;
        }

        var attachments = request.Attachments ?? [];
        if (attachments.Sum(a => (long)a.Content.Length) > MaxAttachmentBytes)
        {
            throw new ArgumentException("Anhänge sind zusammen größer als 10 MB.", nameof(request));
        }

        if (!MailboxAddress.TryParse(request.To, out _))
        {
            throw new ArgumentException("Ungültige E-Mail-Adresse.", nameof(request));
        }

        // Absender: Firma als Anzeigename, Standard-Absender bzw. gewählte erlaubte Adresse (sonst Fehler, keine freie Absenderadresse).
        var (sender, problem) = await senders.ResolveAsync(account, request.SenderAddress, request.SenderUserId, false, null, cancellationToken);
        if (sender is null)
        {
            throw new ArgumentException(problem, nameof(request));
        }

        var entry = MailLogEntry.Queue(request.To.Trim(), Limit(request.Subject, 300), request.TextBody, templateKey, request.Category,
            request.RelatedEntity, attachments.Count == 0 ? null : JsonSerializer.Serialize(attachments.Select(a =>
                new StoredAttachment(a.FileName, a.ContentType, Convert.ToBase64String(a.Content)))),
            attachments.Count == 0 ? null : Limit(string.Join(", ", attachments.Select(a => a.FileName)), 1000), clock.GetUtcNow(),
            request.HtmlBody is { } html ? CustomerMailSender.Document(html, null) : null);
        entry.UseSender(sender);
        if (request.ReplyTo is { } replyTo && MailboxAddress.TryParse(replyTo, out var parsed))
        {
            entry.AnswerTo(parsed.Address);
        }

        db.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        signal.Wake();
        return entry.Id;
    }

    /// <summary>Fällige Mails versenden (Hintergrunddienst).</summary>
    public async Task<int> SendDueAsync(CancellationToken cancellationToken)
    {
        var account = await AccountAsync(cancellationToken);
        if (account is not { IsUsable: true })
        {
            return 0;
        }

        var now = clock.GetUtcNow();
        var due = await db.Set<MailLogEntry>().Where(m => m.Status == MailStatus.Queued && m.NextAttemptAt <= now)
            .OrderBy(m => m.NextAttemptAt).Take(20).ToListAsync(cancellationToken);
        string? companyName = null;
        foreach (var mail in due)
        {
            try
            {
                var attachments = mail.AttachmentsJson is null
                    ? []
                    : JsonSerializer.Deserialize<List<StoredAttachment>>(mail.AttachmentsJson)!
                        .Select(a => new OutgoingAttachment(a.FileName, a.ContentType, Convert.FromBase64String(a.Base64), a.ContentId)).ToList();
                // Ältere Einträge ohne Anzeigenamen: Firma. „Senden als“ nur, solange die Adresse dafür freigegeben ist; sonst aus dem Postfach des Kontos
                // mit der Adresse als Antwortadresse.
                var name = mail.FromName ?? (companyName ??= await senders.NameAsync(account, null, null, true, cancellationToken));
                var sendAs = mail.SendAs && mail.FromAddress is { } from && await senders.SendAsAllowedAsync(from, cancellationToken) ? mail.FromAddress : null;
                var replyTo = mail.ReplyTo ?? (mail.FromAddress is not null && sendAs is null ? mail.FromAddress : null);
                await sender.SendAsync(account, new OutgoingMail(mail.To, mail.Cc, mail.Bcc, mail.Subject, mail.Body, mail.HtmlBody, replyTo, attachments,
                    name, sendAs), cancellationToken);
                mail.Sent(clock.GetUtcNow());
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                var (message, permanent) = MailDispatcher.Describe(exception);
                mail.Failed(message, clock.GetUtcNow(), permanent);
                if (mail.Status == MailStatus.Failed && mail.BauakteId is { } bauakte)
                {
                    audit.Record("bauakte.mail_failed", null, "bauakte", bauakte.ToString(), new Dictionary<string, string?>
                    {
                        ["mailId"] = mail.Id.ToString(), ["to"] = Limit(mail.To, 500), ["subject"] = Limit(mail.Subject, 200), ["error"] = Limit(message, 300),
                    });
                }
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        return due.Count;
    }

    private static string Limit(string value, int length) => value.Length > length ? value[..length] : value;

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-Mail ({What}) nicht gesendet: kein E-Mail-Konto eingerichtet.")]
    private static partial void LogNotConfigured(ILogger logger, string what);
}

/// <summary>Weckt den Versanddienst sofort nach dem Einreihen.</summary>
public sealed class MailSignal : IDisposable
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Dispose() => _signal.Dispose();

    public void Wake()
    {
        if (_signal.CurrentCount == 0)
        {
            try
            {
                _signal.Release();
            }
            catch (SemaphoreFullException)
            {
            }
        }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _signal.WaitAsync(timeout, cancellationToken);
}

internal sealed partial class MailWorker(IServiceScopeFactory scopes, MailSignal signal, TimeProvider clock, ILogger<MailWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastCleanup = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<MailService>();
                while (await service.SendDueAsync(stoppingToken) > 0)
                {
                }

                if (clock.GetUtcNow() - lastCleanup > TimeSpan.FromDays(1))
                {
                    // Versandprotokoll 180 Tage aufbewahren.
                    var cutoff = clock.GetUtcNow().AddDays(-180);
                    await scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>().Set<MailLogEntry>()
                        .Where(m => m.CreatedAt < cutoff && m.Status != MailStatus.Queued).ExecuteDeleteAsync(stoppingToken);
                    lastCleanup = clock.GetUtcNow();
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception.Message);
            }

            try
            {
                await signal.WaitAsync(TimeSpan.FromSeconds(30), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-Mail-Versand: {Error}")]
    private static partial void LogFailed(ILogger logger, string error);
}

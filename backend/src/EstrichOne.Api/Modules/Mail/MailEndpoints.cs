using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace EstrichOne.Api.Modules.Mail;

public sealed record AutomaticMailTypeDto(string Key, string Name, string Description, bool Enabled);

/// <summary>Einstellungen des E-Mail-Kontos. Geheimnisse (Passwort, Clientschlüssel, Zertifikat) nur als „gespeichert ja/nein“.</summary>
public sealed record MailSettingsDto(
    bool Configured, bool Enabled, string Host, int Port, MailSecurity Security, string? UserName, bool HasPassword, string FromAddress,
    string? FromName, string? ReplyTo, DateTimeOffset? LastTestAt, bool? LastTestOk, string? LastTestError,
    MailTransport Transport, string? GraphTenantId, string? GraphClientId, MailGraphAuth GraphAuth, bool HasGraphSecret, bool HasGraphCertificate,
    string? GraphMailbox, bool GraphSaveToSentItems, bool AutomaticCustomerMails, IReadOnlyList<AutomaticMailTypeDto> AutomaticTypes);

/// <summary>
/// <paramref name="Password"/>, <paramref name="GraphSecret"/>, <paramref name="GraphCertificate"/>: null = unverändert lassen;
/// <paramref name="ClearPassword"/> entfernt das SMTP-Passwort.
/// </summary>
public sealed record UpdateMailSettingsRequest(
    bool Enabled, string Host, int Port, MailSecurity Security, string? UserName, string? Password, bool ClearPassword, string FromAddress,
    string? FromName, string? ReplyTo, MailTransport Transport = MailTransport.Smtp, string? GraphTenantId = null, string? GraphClientId = null,
    MailGraphAuth GraphAuth = MailGraphAuth.Secret, string? GraphSecret = null, string? GraphCertificate = null, string? GraphMailbox = null,
    bool GraphSaveToSentItems = true);

/// <summary>Automatische E-Mails an Kunden: Hauptschalter und eingeschaltete Arten.</summary>
public sealed record UpdateAutomaticMailsRequest(bool Enabled, IReadOnlyList<string>? Types);

public sealed record GraphConnectionTestResult(bool Ok, string? Error, bool TokenOk, bool MailSendGranted, IReadOnlyList<string> Roles, string? Hint);

public sealed record MailSignatureDto(
    bool Enabled, string Text, string Html, bool Logo, bool AllowUserSignatures, bool Customized, string DefaultText, string DefaultHtml,
    IReadOnlyList<MailPlaceholderDto> Placeholders);

public sealed record MailPlaceholderDto(string Key, string Description);

public sealed record UpdateMailSignatureRequest(bool Enabled, string? Text, string? Html, bool Logo, bool AllowUserSignatures);

/// <summary>Vorschau einer Signatur (gespeichert oder Entwurf) für den angemeldeten Benutzer.</summary>
public sealed record MailSignaturePreviewRequest(string? Text, string? Html, bool? Logo);

public sealed record MailSignaturePreview(string Text, string Html);

public sealed record TestMailRequest(string To);

public sealed record TestMailResult(bool Ok, string? Error, DateTimeOffset At);

public sealed record MailTemplateDto(string Key, string Name, string Subject, string Body, bool Customized, IReadOnlyList<string> Placeholders);

public sealed record UpdateMailTemplateRequest(string Subject, string Body);

public sealed record MailLogItem(
    Guid Id, DateTimeOffset CreatedAt, string To, string Subject, string? TemplateKey, string? Category, string? RelatedEntity,
    MailStatus Status, int Attempts, DateTimeOffset? SentAt, string? Error, string? AttachmentNames, string? Cc = null, Guid? BauakteId = null,
    string? AutomaticType = null);

internal static class MailEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var mail = api.MapGroup("/mail").WithTags("E-Mail").RequirePermission(Permissions.SettingsManage);
        mail.MapGet("/settings", GetSettingsAsync).WithName("GetMailSettings");
        mail.MapPut("/settings", UpdateSettingsAsync).WithName("UpdateMailSettings");
        mail.MapPost("/test", TestAsync).WithName("SendTestMail").WithSummary("Testmail sofort senden (ohne Warteschlange), Ergebnis mit Ursache");
        mail.MapGet("/templates", GetTemplatesAsync).WithName("GetMailTemplates");
        mail.MapPut("/templates/{key}", UpdateTemplateAsync).WithName("UpdateMailTemplate");
        mail.MapDelete("/templates/{key}", ResetTemplateAsync).WithName("ResetMailTemplate").WithSummary("Eingebauten Text wiederherstellen");
        mail.MapPost("/test-connection", TestConnectionAsync).WithName("TestMailConnection")
            .WithSummary("Microsoft 365: Anmeldung der App-Registrierung und Berechtigung Mail.Send prüfen (sendet nichts)");
        mail.MapPut("/automatic", UpdateAutomaticAsync).WithName("UpdateAutomaticMails")
            .WithSummary("Automatische E-Mails an Kunden ein- oder ausschalten (ab Werk aus), je Art");
        mail.MapGet("/signature", GetSignatureAsync).WithName("GetMailSignature");
        mail.MapPut("/signature", UpdateSignatureAsync).WithName("UpdateMailSignature");
        mail.MapPost("/signature/preview", PreviewSignatureAsync).WithName("PreviewMailSignature")
            .WithSummary("Signatur mit den Daten des angemeldeten Benutzers und der Firma (Entwurf oder gespeichert)");
        mail.MapGet("/log", GetLogAsync).WithName("GetMailLog");
        mail.MapPost("/log/{id:guid}/retry", RetryAsync).WithName("RetryMail");
    }

    private static List<AutomaticMailTypeDto> Types(MailAccount? a) =>
        AutomaticMailTypes.All.Select(t => new AutomaticMailTypeDto(t.Key, t.Name, t.Description, a?.AutomaticTypeList.Contains(t.Key) == true)).ToList();

    internal static MailSettingsDto ToDto(MailAccount? a) => a is null
        ? new MailSettingsDto(false, false, string.Empty, 587, MailSecurity.StartTls, null, false, string.Empty, null, null, null, null, null,
            MailTransport.Smtp, null, null, MailGraphAuth.Secret, false, false, null, true, false, Types(null))
        : new MailSettingsDto(a.IsUsable, a.Enabled, a.Host, a.Port, a.Security, a.UserName, a.ProtectedPassword is not null, a.FromAddress,
            a.FromName, a.ReplyTo, a.LastTestAt, a.LastTestOk, a.LastTestError, a.Transport, a.GraphTenantId, a.GraphClientId, a.GraphAuth,
            a.ProtectedGraphSecret is not null, a.ProtectedGraphCertificate is not null, a.GraphMailbox, a.GraphSaveToSentItems,
            a.AutomaticCustomerMails, Types(a));

    private static async Task<Ok<MailSettingsDto>> GetSettingsAsync(MailService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ToDto(await service.AccountAsync(cancellationToken)));

    private static async Task<Results<Ok<MailSettingsDto>, ProblemHttpResult>> UpdateSettingsAsync(
        UpdateMailSettingsRequest request, EstrichOneDbContext db, SmtpSender sender, GraphMailSender graph, IAuditLog audit, ICurrentUser user,
        CancellationToken cancellationToken)
    {
        var host = request.Host?.Trim() ?? string.Empty;
        var smtp = request.Transport == MailTransport.Smtp;
        if (smtp && request.Enabled && (host.Length == 0 || host.Contains(' ', StringComparison.Ordinal)))
        {
            return Invalid("Bitte den SMTP-Server angeben (z. B. smtp.ionos.de).");
        }

        if (request.Port is < 1 or > 65535)
        {
            return Invalid("Der Port muss zwischen 1 und 65535 liegen (üblich: 587 STARTTLS, 465 SSL).");
        }

        if (smtp && (request.Enabled || !string.IsNullOrWhiteSpace(request.FromAddress))
            && !CustomerMailSender.IsValidAddress(request.FromAddress?.Trim() ?? string.Empty))
        {
            return Invalid("Bitte eine gültige Absenderadresse angeben.");
        }

        if (!smtp && !string.IsNullOrWhiteSpace(request.FromAddress) && !CustomerMailSender.IsValidAddress(request.FromAddress.Trim()))
        {
            return Invalid("Die Absenderadresse ist ungültig.");
        }

        if (!string.IsNullOrWhiteSpace(request.ReplyTo) && !CustomerMailSender.IsValidAddress(request.ReplyTo.Trim()))
        {
            return Invalid("Die Antwortadresse ist ungültig.");
        }

        if (!string.IsNullOrWhiteSpace(request.FromName) && request.FromName.Any(char.IsControl))
        {
            return Invalid("Der Absendername darf keine Zeilenumbrüche enthalten.");
        }

        var account = await db.Set<MailAccount>().SingleOrDefaultAsync(cancellationToken);
        if (account is null)
        {
            account = MailAccount.Create();
            db.Add(account);
        }

        if (!smtp)
        {
            if (GraphProblem(request, account) is { } problem)
            {
                return Invalid(problem);
            }

            account.UpdateGraph(request.GraphTenantId, request.GraphClientId, request.GraphAuth, request.GraphMailbox, request.GraphSaveToSentItems);
            if (!string.IsNullOrWhiteSpace(request.GraphSecret))
            {
                account.SetProtectedGraphSecret(graph.Protect(request.GraphSecret.Trim()));
            }

            if (!string.IsNullOrWhiteSpace(request.GraphCertificate))
            {
                account.SetProtectedGraphCertificate(graph.Protect(request.GraphCertificate.Trim()));
            }

            graph.Forget();
        }

        account.UseTransport(request.Transport);
        account.Update(request.Enabled, host, request.Port, request.Security, request.UserName,
            request.FromAddress ?? (smtp ? string.Empty : account.FromAddress), request.FromName, request.ReplyTo);
        if (request.ClearPassword)
        {
            account.SetProtectedPassword(null);
        }
        else if (!string.IsNullOrEmpty(request.Password))
        {
            account.SetProtectedPassword(sender.Protect(request.Password));
        }

        audit.Record("mail.settings.changed", user.UserId, "mail_account", account.Id.ToString(), new Dictionary<string, string?>
        {
            ["transport"] = account.Transport.ToString(), ["host"] = smtp ? account.Host : null, ["mailbox"] = smtp ? null : account.GraphMailbox,
            ["enabled"] = account.Enabled ? "true" : "false",
        });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToDto(account));
    }

    /// <summary>Pflichtangaben und Formate für Microsoft 365 (keine Netzanfrage).</summary>
    private static string? GraphProblem(UpdateMailSettingsRequest request, MailAccount account)
    {
        var tenant = request.GraphTenantId?.Trim() ?? string.Empty;
        if (tenant.Length == 0 || tenant.Length > 100 || !(Guid.TryParse(tenant, out _)
            || System.Text.RegularExpressions.Regex.IsMatch(tenant, @"^[a-zA-Z0-9][a-zA-Z0-9.-]*\.[a-zA-Z]{2,}$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1))))
        {
            return "Bitte die Verzeichnis-ID (Mandanten-ID) aus Entra ID angeben, z. B. 00000000-0000-0000-0000-000000000000 oder firma.onmicrosoft.com.";
        }

        if (!Guid.TryParse(request.GraphClientId?.Trim(), out _))
        {
            return "Bitte die Anwendungs-ID (Client-ID) der App-Registrierung angeben (GUID).";
        }

        if (!CustomerMailSender.IsValidAddress(request.GraphMailbox?.Trim()))
        {
            return "Bitte die Adresse des Postfachs angeben, aus dem gesendet wird (z. B. info@firma.de).";
        }

        if (request.GraphSecret is { Length: > 500 })
        {
            return "Der Clientschlüssel ist zu lang.";
        }

        if (!string.IsNullOrWhiteSpace(request.GraphCertificate))
        {
            if (request.GraphCertificate.Length > 20_000 || !request.GraphCertificate.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal)
                || !request.GraphCertificate.Contains("PRIVATE KEY", StringComparison.Ordinal))
            {
                return "Bitte Zertifikat und privaten Schlüssel im PEM-Format einfügen (-----BEGIN CERTIFICATE----- und -----BEGIN PRIVATE KEY-----).";
            }

            try
            {
                using var certificate = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(request.GraphCertificate, request.GraphCertificate);
                if (!certificate.HasPrivateKey)
                {
                    return "Dem Zertifikat fehlt der private Schlüssel.";
                }
            }
            catch (Exception exception) when (exception is System.Security.Cryptography.CryptographicException or ArgumentException)
            {
                return "Zertifikat nicht lesbar. Bitte Zertifikat und privaten Schlüssel im PEM-Format einfügen.";
            }
        }

        if (request.Enabled && request.GraphAuth == MailGraphAuth.Secret && string.IsNullOrWhiteSpace(request.GraphSecret) && account.ProtectedGraphSecret is null)
        {
            return "Bitte den geheimen Clientschlüssel (Wert) der App-Registrierung eintragen.";
        }

        if (request.Enabled && request.GraphAuth == MailGraphAuth.Certificate && string.IsNullOrWhiteSpace(request.GraphCertificate)
            && account.ProtectedGraphCertificate is null)
        {
            return "Bitte das Zertifikat mit privatem Schlüssel einfügen.";
        }

        return null;
    }

    private static async Task<Results<Ok<TestMailResult>, ProblemHttpResult>> TestAsync(
        TestMailRequest request, EstrichOneDbContext db, MailService service, MailDispatcher sender, TimeProvider clock, IAuditLog audit,
        ICurrentUser user, CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().SingleOrDefaultAsync(cancellationToken);
        if (account is null || !account.IsComplete)
        {
            return TypedResults.Problem(statusCode: 409, title: "E-Mail nicht eingerichtet", detail: "Bitte zuerst die Angaben zum Versand speichern.",
                extensions: new Dictionary<string, object?> { ["code"] = "MAIL_NOT_CONFIGURED" });
        }

        if (!CustomerMailSender.IsValidAddress(request.To?.Trim()))
        {
            return Invalid("Bitte eine gültige Empfängeradresse angeben.");
        }

        var now = clock.GetUtcNow();
        var (subject, body) = await service.RenderAsync(MailTemplateKeys.Test,
            new Dictionary<string, string?> { ["zeitpunkt"] = now.ToOffset(TimeSpan.FromHours(1)).ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture) },
            cancellationToken);
        var log = MailLogEntry.Queue(request.To!.Trim(), subject, body, MailTemplateKeys.Test, "test", null, null, null, now);
        string? error = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            await sender.SendAsync(account, new OutgoingMail(log.To, null, null, subject, body, null, null, []), timeout.Token);
            log.Sent(clock.GetUtcNow());
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            error = MailDispatcher.Describe(exception).Message;
            log.Failed(error, clock.GetUtcNow(), permanent: true);
        }

        account.Tested(now, error);
        db.Add(log);
        audit.Record("mail.test", user.UserId, "mail_account", account.Id.ToString(),
            new Dictionary<string, string?> { ["ok"] = error is null ? "true" : "false", ["transport"] = account.Transport.ToString() });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new TestMailResult(error is null, error, now));
    }

    private static async Task<Results<Ok<GraphConnectionTestResult>, ProblemHttpResult>> TestConnectionAsync(
        EstrichOneDbContext db, GraphMailSender graph, IAuditLog audit, ICurrentUser user, CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (account is not { Transport: MailTransport.Graph })
        {
            return TypedResults.Problem(statusCode: 409, title: "Microsoft 365 nicht eingerichtet",
                detail: "Bitte zuerst „Microsoft 365 / Exchange Online“ als Versandweg wählen und speichern.",
                extensions: new Dictionary<string, object?> { ["code"] = "MAIL_NOT_CONFIGURED" });
        }

        var result = await graph.TestAsync(account, cancellationToken);
        audit.Record("mail.connection_test", user.UserId, "mail_account", account.Id.ToString(),
            new Dictionary<string, string?> { ["ok"] = result.Ok ? "true" : "false" });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new GraphConnectionTestResult(result.Ok, result.Error, result.TokenOk, result.MailSendGranted, result.Roles,
            result.Ok ? "Anmeldung und Berechtigung in Ordnung. Ob das Postfach erreichbar ist (Zugriffsrichtlinie), zeigt die Testmail." : null));
    }

    private static async Task<Ok<MailSettingsDto>> UpdateAutomaticAsync(UpdateAutomaticMailsRequest request, EstrichOneDbContext db, IAuditLog audit,
        ICurrentUser user, CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().SingleOrDefaultAsync(cancellationToken);
        if (account is null)
        {
            account = MailAccount.Create();
            db.Add(account);
        }

        account.UpdateAutomatic(request.Enabled, request.Types ?? []);
        audit.Record("mail.automatic.changed", user.UserId, "mail_account", account.Id.ToString(), new Dictionary<string, string?>
        {
            ["enabled"] = account.AutomaticCustomerMails ? "true" : "false", ["types"] = account.AutomaticTypes,
        });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(ToDto(account));
    }

    private static MailSignatureDto SignatureDto(MailAccount? a) => new(
        a?.SignatureEnabled ?? true, a?.SignatureText ?? MailSignatureRenderer.DefaultText, a?.SignatureHtml ?? MailSignatureRenderer.DefaultHtml,
        a?.SignatureLogo ?? true, a?.AllowUserSignatures ?? true, a?.SignatureText is not null || a?.SignatureHtml is not null,
        MailSignatureRenderer.DefaultText, MailSignatureRenderer.DefaultHtml,
        MailSignatureRenderer.Placeholders.Select(p => new MailPlaceholderDto(p.Key, p.Description)).ToList());

    private static async Task<Ok<MailSignatureDto>> GetSignatureAsync(EstrichOneDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(SignatureDto(await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken)));

    private static async Task<Results<Ok<MailSignatureDto>, ProblemHttpResult>> UpdateSignatureAsync(UpdateMailSignatureRequest request,
        EstrichOneDbContext db, IAuditLog audit, ICurrentUser user, CancellationToken cancellationToken)
    {
        if (request.Text is { Length: > 4000 } || request.Html is { Length: > 20_000 })
        {
            return Invalid("Die Signatur ist zu lang (Text bis 4 000, HTML bis 20 000 Zeichen).");
        }

        var account = await db.Set<MailAccount>().SingleOrDefaultAsync(cancellationToken);
        if (account is null)
        {
            account = MailAccount.Create();
            db.Add(account);
        }

        // Unveränderte Vorgabe nicht speichern, damit spätere Verbesserungen der Vorgabe wirken.
        var text = request.Text?.ReplaceLineEndings("\n") is { } t && t != MailSignatureRenderer.DefaultText ? t : null;
        var html = request.Html is { } h && h.ReplaceLineEndings("\n") != MailSignatureRenderer.DefaultHtml ? MailHtmlSanitizer.Clean(h) : null;
        account.UpdateSignature(request.Enabled, text, html, request.Logo, request.AllowUserSignatures);
        audit.Record("mail.signature.changed", user.UserId, "mail_account", account.Id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(SignatureDto(account));
    }

    private static async Task<Ok<MailSignaturePreview>> PreviewSignatureAsync(MailSignaturePreviewRequest request, EstrichOneDbContext db,
        MailSignatureRenderer renderer, ICurrentUser user, CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var rendered = await renderer.RenderAsync(account, user.UserId, inlineLogo: false, cancellationToken,
            request.Text ?? account?.SignatureText ?? MailSignatureRenderer.DefaultText,
            request.Html is null ? account?.SignatureHtml ?? MailSignatureRenderer.DefaultHtml : MailHtmlSanitizer.Clean(request.Html),
            request.Logo, ignoreUserSignature: true);
        return TypedResults.Ok(new MailSignaturePreview(rendered?.Text ?? string.Empty, rendered?.Html ?? string.Empty));
    }

    private static async Task<Ok<List<MailTemplateDto>>> GetTemplatesAsync(EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var custom = await db.Set<MailTemplate>().AsNoTracking().ToDictionaryAsync(t => t.Key, cancellationToken);
        return TypedResults.Ok(DefaultMailTemplates.All.Select(d => custom.TryGetValue(d.Key, out var c)
            ? new MailTemplateDto(d.Key, d.Name, c.Subject, c.Body, true, d.Placeholders)
            : new MailTemplateDto(d.Key, d.Name, d.Subject, d.Body, false, d.Placeholders)).ToList());
    }

    private static async Task<Results<Ok<MailTemplateDto>, ProblemHttpResult>> UpdateTemplateAsync(
        string key, UpdateMailTemplateRequest request, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (DefaultMailTemplates.Find(key) is not { } definition)
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(request.Subject) || request.Subject.Length > 300 || string.IsNullOrWhiteSpace(request.Body)
            || request.Body.Length > 20_000)
        {
            return Invalid("Betreff (bis 300 Zeichen) und Text (bis 20 000 Zeichen) sind Pflicht.");
        }

        var template = await db.Set<MailTemplate>().SingleOrDefaultAsync(t => t.Key == key, cancellationToken);
        if (template is null)
        {
            template = MailTemplate.Create(key);
            db.Add(template);
        }

        template.Update(request.Subject, request.Body);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new MailTemplateDto(key, definition.Name, template.Subject, template.Body, true, definition.Placeholders));
    }

    private static async Task<Results<Ok<MailTemplateDto>, ProblemHttpResult>> ResetTemplateAsync(
        string key, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (DefaultMailTemplates.Find(key) is not { } definition)
        {
            return NotFound();
        }

        await db.Set<MailTemplate>().Where(t => t.Key == key).ExecuteDeleteAsync(cancellationToken);
        return TypedResults.Ok(new MailTemplateDto(key, definition.Name, definition.Subject, definition.Body, false, definition.Placeholders));
    }

    private static async Task<Ok<List<MailLogItem>>> GetLogAsync(EstrichOneDbContext db, MailStatus? status, int? take,
        CancellationToken cancellationToken)
    {
        var query = db.Set<MailLogEntry>().AsNoTracking();
        if (status is not null)
        {
            query = query.Where(m => m.Status == status);
        }

        return TypedResults.Ok(await query.OrderByDescending(m => m.CreatedAt).Take(Math.Clamp(take ?? 200, 1, 1000))
            .Select(m => new MailLogItem(m.Id, m.CreatedAt, m.To, m.Subject, m.TemplateKey, m.Category, m.RelatedEntity, m.Status, m.Attempts,
                m.SentAt, m.Error, m.AttachmentNames, m.Cc, m.BauakteId, m.AutomaticType))
            .ToListAsync(cancellationToken));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RetryAsync(Guid id, EstrichOneDbContext db, TimeProvider clock,
        MailSignal signal, CancellationToken cancellationToken)
    {
        var entry = await db.Set<MailLogEntry>().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (entry is null)
        {
            return NotFound();
        }

        if (entry.Status == MailStatus.Failed && entry.Body.Length == 0)
        {
            return Invalid("Diese Mail kann nicht erneut gesendet werden (Inhalt nicht mehr vorhanden).");
        }

        entry.Retry(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        signal.Wake();
        return TypedResults.NoContent();
    }

    internal static ProblemHttpResult Invalid(string detail) =>
        TypedResults.Problem(statusCode: 422, title: "Ungültige Angaben", detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = "VALIDATION_FAILED" });

    internal static ProblemHttpResult NotFound() =>
        TypedResults.Problem(statusCode: 404, title: "Nicht gefunden", extensions: new Dictionary<string, object?> { ["code"] = "NOT_FOUND" });
}

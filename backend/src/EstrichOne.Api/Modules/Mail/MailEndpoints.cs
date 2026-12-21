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

/// <summary>Erlaubte Absenderadresse in der Verwaltung.</summary>
/// <param name="SendAs">Tatsächlich von dieser Adresse senden (sonst Postfach des Kontos mit dieser Adresse als Antwortadresse).</param>
/// <param name="EffectiveName">Anzeigename, wie er im Absender erscheint (ohne Benutzer).</param>
public sealed record MailSenderAddressDto(
    Guid Id, string Address, string? DisplayName, bool SendAs, string EffectiveName, DateTimeOffset? LastTestAt, bool? LastTestOk, string? LastTestError);

/// <summary>„Senden als“ und Absendername.</summary>
/// <param name="AccountAddress">Postfach bzw. Absenderadresse des Kontos (technischer Versand).</param>
/// <param name="AccountReplyTo">Standard-Antwortadresse (Einstellung im Konto).</param>
/// <param name="CompanyName">Firmenname aus den Firmendaten (Vorgabe für den Anzeigenamen).</param>
/// <param name="NamePreview">Beispiel des Anzeigenamens für den angemeldeten Benutzer.</param>
public sealed record MailSendersDto(
    IReadOnlyList<MailSenderAddressDto> Addresses, string? DefaultSenderAddress, MailSenderNameMode SenderNameMode, bool AllowOwnAddress,
    string AccountAddress, string? AccountReplyTo, string CompanyName, string NamePreview, MailTransport Transport);

public sealed record MailSenderAddressInput(string Address, string? DisplayName, bool SendAs);

public sealed record UpdateMailSendersRequest(
    IReadOnlyList<MailSenderAddressInput>? Addresses, string? DefaultSenderAddress, MailSenderNameMode SenderNameMode = MailSenderNameMode.Company,
    bool AllowOwnAddress = false);

/// <summary>Testmail mit einem bestimmten Absender („Senden als“ prüfen).</summary>
public sealed record SenderTestRequest(string Address, string To);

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
        mail.MapGet("/senders", GetSendersAsync).WithName("GetMailSenders")
            .WithSummary("Erlaubte Absenderadressen („Senden als“), Standard-Absender und Anzeigename");
        mail.MapPut("/senders", UpdateSendersAsync).WithName("UpdateMailSenders");
        mail.MapPost("/senders/test", TestSenderAsync).WithName("TestMailSender")
            .WithSummary("Testmail sofort mit diesem Absender senden; zeigt, ob „Senden als“ berechtigt ist");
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

        if (MailSenderResolver.IsProductName(request.FromName))
        {
            return Invalid(ProductNameProblem);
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

    private const string ProductNameProblem =
        "Als Absendername bitte den Namen des Betriebs verwenden, nicht den Produktnamen. Leer lassen = Firmenname aus den Firmendaten.";

    private static async Task<Results<Ok<TestMailResult>, ProblemHttpResult>> TestAsync(
        TestMailRequest request, EstrichOneDbContext db, MailService service, MailDispatcher sender, MailSenderResolver senders, TimeProvider clock,
        IAuditLog audit, ICurrentUser user, CancellationToken cancellationToken)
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
        var (from, _) = await senders.ResolveAsync(account, account.SenderAddress, user.UserId, false, null, cancellationToken);
        if (from is not null)
        {
            log.UseSender(from);
        }

        string? error = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            await sender.SendAsync(account, new OutgoingMail(log.To, null, null, subject, body, null, from?.ReplyTo, [], from?.Name), timeout.Token);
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

    // ---------- Senden als ----------

    private static async Task<MailSendersDto> SendersDtoAsync(EstrichOneDbContext db, MailSenderResolver senders, MailAccount? account, Guid userId,
        CancellationToken cancellationToken)
    {
        var current = account ?? MailAccount.Create();
        var list = await db.Set<MailSenderAddress>().AsNoTracking().OrderBy(a => a.SortOrder).ThenBy(a => a.Address).ToListAsync(cancellationToken);
        var items = new List<MailSenderAddressDto>();
        foreach (var a in list)
        {
            items.Add(new MailSenderAddressDto(a.Id, a.Address, a.DisplayName, a.SendAs, await senders.NameAsync(current, a.DisplayName, null, true, cancellationToken),
                a.LastTestAt, a.LastTestOk, a.LastTestError));
        }

        return new MailSendersDto(items, current.DefaultSenderAddress, current.SenderNameMode, current.AllowOwnAddress, current.SenderAddress, current.ReplyTo,
            await senders.CompanyNameAsync(cancellationToken), await senders.NameAsync(current, null, userId, false, cancellationToken), current.Transport);
    }

    private static async Task<Ok<MailSendersDto>> GetSendersAsync(EstrichOneDbContext db, MailSenderResolver senders, ICurrentUser user,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await SendersDtoAsync(db, senders, await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken), user.UserId,
            cancellationToken));

    private static async Task<Results<Ok<MailSendersDto>, ProblemHttpResult>> UpdateSendersAsync(UpdateMailSendersRequest request, EstrichOneDbContext db,
        MailSenderResolver senders, IAuditLog audit, ICurrentUser user, CancellationToken cancellationToken)
    {
        var inputs = request.Addresses ?? [];
        if (inputs.Count > 50)
        {
            return Invalid("Höchstens 50 Absenderadressen.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in inputs)
        {
            var address = input.Address?.Trim().ToLowerInvariant() ?? string.Empty;
            if (!CustomerMailSender.IsValidAddress(address))
            {
                return Invalid($"Ungültige Absenderadresse: {(address.Length > 100 ? address[..100] : address)}");
            }

            if (!seen.Add(address))
            {
                return Invalid($"Die Adresse {address} steht doppelt in der Liste.");
            }

            if (input.DisplayName is { } name && (name.Length > 200 || name.Any(char.IsControl)))
            {
                return Invalid("Der Anzeigename darf höchstens 200 Zeichen und keine Zeilenumbrüche enthalten.");
            }

            if (MailSenderResolver.IsProductName(input.DisplayName))
            {
                return Invalid(ProductNameProblem);
            }
        }

        var account = await db.Set<MailAccount>().SingleOrDefaultAsync(cancellationToken);
        if (account is null)
        {
            account = MailAccount.Create();
            db.Add(account);
        }

        var preferred = string.IsNullOrWhiteSpace(request.DefaultSenderAddress) ? null : request.DefaultSenderAddress.Trim().ToLowerInvariant();
        if (preferred is not null && !seen.Contains(preferred) && !string.Equals(preferred, account.SenderAddress, StringComparison.OrdinalIgnoreCase))
        {
            return Invalid("Der Standard-Absender muss in der Liste der erlaubten Absender stehen.");
        }

        var existing = await db.Set<MailSenderAddress>().ToListAsync(cancellationToken);
        foreach (var gone in existing.Where(e => !seen.Contains(e.Address)))
        {
            db.Remove(gone);
        }

        for (var i = 0; i < inputs.Count; i++)
        {
            var address = inputs[i].Address.Trim().ToLowerInvariant();
            var entry = existing.FirstOrDefault(e => e.Address == address);
            if (entry is null)
            {
                entry = MailSenderAddress.Create(Guid.CreateVersion7(), address);
                db.Add(entry);
            }

            entry.Update(inputs[i].DisplayName, inputs[i].SendAs, i);
        }

        account.UpdateSenders(request.SenderNameMode, request.AllowOwnAddress,
            preferred is not null && string.Equals(preferred, account.SenderAddress, StringComparison.OrdinalIgnoreCase) ? null : preferred);
        audit.Record("mail.senders.changed", user.UserId, "mail_account", account.Id.ToString(), new Dictionary<string, string?>
        {
            ["addresses"] = string.Join(", ", seen), ["default"] = account.DefaultSenderAddress, ["nameMode"] = account.SenderNameMode.ToString(),
            ["ownAddress"] = account.AllowOwnAddress ? "true" : "false",
        });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await SendersDtoAsync(db, senders, account, user.UserId, cancellationToken));
    }

    private static async Task<Results<Ok<TestMailResult>, ProblemHttpResult>> TestSenderAsync(SenderTestRequest request, EstrichOneDbContext db,
        MailService service, MailDispatcher dispatcher, MailSenderResolver senders, TimeProvider clock, IAuditLog audit, ICurrentUser user,
        CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (account is null || !account.IsComplete)
        {
            return TypedResults.Problem(statusCode: 409, title: "E-Mail nicht eingerichtet", detail: "Bitte zuerst die Angaben zum Versand speichern.",
                extensions: new Dictionary<string, object?> { ["code"] = "MAIL_NOT_CONFIGURED" });
        }

        if (!CustomerMailSender.IsValidAddress(request.To?.Trim()))
        {
            return Invalid("Bitte eine gültige Empfängeradresse angeben.");
        }

        var address = request.Address?.Trim().ToLowerInvariant() ?? string.Empty;
        var entry = await db.Set<MailSenderAddress>().SingleOrDefaultAsync(a => a.Address == address, cancellationToken);
        if (entry is null)
        {
            return Invalid("Diese Adresse steht nicht in der Liste der erlaubten Absender. Bitte zuerst speichern.");
        }

        var now = clock.GetUtcNow();
        var (subject, body) = await service.RenderAsync(MailTemplateKeys.Test,
            new Dictionary<string, string?> { ["zeitpunkt"] = now.ToOffset(TimeSpan.FromHours(1)).ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture) },
            cancellationToken);
        var (from, problem) = await senders.ResolveAsync(account, entry.Address, user.UserId, false, null, cancellationToken);
        if (from is null)
        {
            return Invalid(problem ?? "Absender nicht erlaubt.");
        }

        var log = MailLogEntry.Queue(request.To!.Trim(), subject, body, MailTemplateKeys.Test, "test", null, null, null, now);
        log.UseSender(from);
        string? error = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            await dispatcher.SendAsync(account, new OutgoingMail(log.To, null, null, subject, body, null, from.ReplyTo, [], from.Name,
                from.SendAs ? from.Address : null), timeout.Token);
            log.Sent(clock.GetUtcNow());
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            error = MailDispatcher.Describe(exception).Message;
            log.Failed(error, clock.GetUtcNow(), permanent: true);
        }

        entry.Tested(now, error);
        db.Add(log);
        audit.Record("mail.sender_test", user.UserId, "mail_sender", entry.Id.ToString(), new Dictionary<string, string?>
        {
            ["address"] = entry.Address, ["sendAs"] = entry.SendAs ? "true" : "false", ["ok"] = error is null ? "true" : "false",
        });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new TestMailResult(error is null, error, now));
    }

    internal static ProblemHttpResult Invalid(string detail) =>
        TypedResults.Problem(statusCode: 422, title: "Ungültige Angaben", detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = "VALIDATION_FAILED" });

    internal static ProblemHttpResult NotFound() =>
        TypedResults.Problem(statusCode: 404, title: "Nicht gefunden", extensions: new Dictionary<string, object?> { ["code"] = "NOT_FOUND" });
}

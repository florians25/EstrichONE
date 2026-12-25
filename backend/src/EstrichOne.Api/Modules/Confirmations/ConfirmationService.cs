using System.Globalization;
using System.Security.Cryptography;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Confirmations;

/// <summary>Fachlicher Fehler mit stabilem Code für die API.</summary>
public sealed class ConfirmationException(string code, string message, int status = StatusCodes.Status422UnprocessableEntity) : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

/// <summary>Wer hat zugegriffen (für Nachweis und Protokoll).</summary>
public sealed record ConfirmationClient(string? Ip, string? UserAgent);

/// <summary>Ergebnis der Prüfung eines Links: entweder eine aktive Anfrage samt Dokument oder nichts.</summary>
internal sealed record ActiveConfirmation(ConfirmationRequest Request, DocumentContent Document);

/// <summary>
/// Ablauf der Bestätigungen per E-Mail (docs/bestaetigungen.md): anlegen und senden, erneut senden, widerrufen, Link prüfen,
/// Code senden, Entscheidung mit Nachweis-PDF. Jeder Zugriff über einen Link wird protokolliert, abgelehnte ebenso.
/// </summary>
internal sealed class ConfirmationService(
    EstrichOneDbContext db,
    IDocumentContents documents,
    IGeneratedDocuments generated,
    ICustomerMailSender customerMail,
    INotifier notifier,
    IAuditLog audit,
    IBauakteReportSource bauakten,
    ICompanyProfiles companies,
    IPdfBranding branding,
    IOptions<EstrichOneOptions> options,
    TimeProvider clock,
    ILogger<ConfirmationService> logger)
{
    public const string EntityType = "bauakte";
    public const int MaxRecipients = 10;

    /// <summary>Größe, bis zu der ein Dokument zur Bestätigung gesendet werden kann (Prüfsumme bei jedem Zugriff).</summary>
    public const long MaxDocumentBytes = 25L * 1024 * 1024;

    /// <summary>Bis zu dieser Größe hängt das PDF an der E-Mail (Grenze des Versands: 10 MB).</summary>
    public const long MaxAttachmentBytes = 8L * 1024 * 1024;

    public async Task<ConfirmationSettings> SettingsAsync(CancellationToken cancellationToken) =>
        await db.Set<ConfirmationSettings>().AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? ConfirmationSettings.Default();

    public async Task<ConfirmationSettings> UpdateSettingsAsync(bool requireCode, int validityDays, bool attachDocument, Guid actor,
        CancellationToken cancellationToken)
    {
        var settings = await db.Set<ConfirmationSettings>().SingleOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = ConfirmationSettings.Default();
            db.Add(settings);
        }

        settings.Update(requireCode, validityDays, attachDocument, clock.GetUtcNow());
        audit.Record("confirmation.settings_changed", actor, "settings", "confirmations", new Dictionary<string, string?>
        {
            ["requireCode"] = requireCode ? "true" : "false", ["validityDays"] = settings.ValidityDays.ToString(CultureInfo.InvariantCulture),
            ["attachDocument"] = attachDocument ? "true" : "false",
        });
        await db.SaveChangesAsync(cancellationToken);
        return settings;
    }

    private string BaseUrl(string fallback) => (PublicAddress.Portal(options.Value) ?? options.Value.PublicUrl?.ToString() ?? fallback).TrimEnd('/');

    public static string Link(string baseUrl, string token) => $"{baseUrl}/bestaetigen/{token}";

    /// <summary>Für jede Adresse eine eigene Anfrage mit eigenem Link; alle an dasselbe Dokument (gleiche Prüfsumme) gebunden.</summary>
    public async Task<IReadOnlyList<ConfirmationRequest>> CreateAsync(Guid bauakteId, Guid fileId, IReadOnlyList<(string Email, string? Name)> recipients,
        string? message, DateOnly? expiresOn, Guid actor, string fallbackBaseUrl, CancellationToken cancellationToken)
    {
        if (!(await customerMail.GetAvailabilityAsync(cancellationToken)).Configured)
        {
            throw new ConfirmationException("MAIL_NOT_CONFIGURED",
                "Es ist kein E-Mail-Konto eingerichtet. Bitte zuerst unter Einstellungen, E-Mail ein Konto einrichten.", StatusCodes.Status409Conflict);
        }

        var cleaned = recipients.Select(r => (Email: r.Email.Trim(), Name: string.IsNullOrWhiteSpace(r.Name) ? null : r.Name.Trim()))
            .Where(r => r.Email.Length > 0).DistinctBy(r => r.Email.ToUpperInvariant()).ToList();
        if (cleaned.Count == 0 || cleaned.Count > MaxRecipients)
        {
            throw new ConfirmationException("VALIDATION_FAILED", $"Bitte zwischen 1 und {MaxRecipients} Empfänger angeben.");
        }

        foreach (var (email, _) in cleaned)
        {
            if (!MimeKit.MailboxAddress.TryParse(email, out var parsed) || parsed.Address != email || !email.Contains('@', StringComparison.Ordinal))
            {
                throw new ConfirmationException("VALIDATION_FAILED", $"Ungültige E-Mail-Adresse: {email}");
            }
        }

        var document = await ReadDocumentAsync(bauakteId, fileId, cancellationToken)
            ?? throw new ConfirmationException("DOCUMENT_NOT_FOUND", "Das Dokument gibt es nicht (mehr) oder es ist größer als 25 MB.", StatusCodes.Status404NotFound);
        if (!IsPdf(document))
        {
            throw new ConfirmationException("DOCUMENT_NOT_PDF", "Zur Bestätigung lassen sich nur PDF-Dokumente senden.");
        }

        if (document.Superseded)
        {
            throw new ConfirmationException("DOCUMENT_SUPERSEDED", "Von diesem Dokument gibt es eine neuere Fassung. Bitte die aktuelle Fassung senden.");
        }

        var settings = await SettingsAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var expires = expiresOn is { } day
            ? new DateTimeOffset(day.ToDateTime(new TimeOnly(23, 59, 59)), PdfReport.Berlin.GetUtcOffset(day.ToDateTime(new TimeOnly(12, 0)))).ToUniversalTime()
            : now.AddDays(settings.ValidityDays);
        if (expires <= now || expires > now.AddDays(90))
        {
            throw new ConfirmationException("VALIDATION_FAILED", "Die Frist muss in der Zukunft und höchstens 90 Tage entfernt liegen.");
        }

        var sha = Convert.ToHexStringLower(SHA256.HashData(document.Content));
        var info = await bauakten.GetAsync(bauakteId, cancellationToken);
        var sender = await db.Set<User>().AsNoTracking().Where(u => u.Id == actor).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken);
        var baseUrl = BaseUrl(fallbackBaseUrl);
        var created = new List<ConfirmationRequest>();
        var pending = new List<(ConfirmationRequest Request, string Token)>();
        foreach (var (email, name) in cleaned)
        {
            var token = ConfirmationTokens.NewToken();
            var request = ConfirmationRequest.Create(Guid.CreateVersion7(now), bauakteId, fileId, document.Name, sha, document.Content.LongLength, email, name,
                message, actor, now, expires, settings.RequireCode, ConfirmationTokens.Hash(token));
            db.Add(request);
            db.Add(ConfirmationEvent.Create(request.Id, ConfirmationEventKinds.Sent, null, null, now, email));
            audit.Record("bauakte.confirmation_requested", actor, EntityType, bauakteId.ToString(), new Dictionary<string, string?>
            {
                ["document"] = document.Name, ["email"] = email, ["expires"] = expires.ToString("O", CultureInfo.InvariantCulture),
                ["request"] = request.Id.ToString(),
            });
            created.Add(request);
            pending.Add((request, token));
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var (request, token) in pending)
        {
            await QueueRequestMailAsync(request, token, document, info, sender, settings.AttachDocument, baseUrl, cancellationToken);
        }

        return created;
    }

    /// <summary>Neuer Link per E-Mail; der bisherige Link wird sofort ungültig. Abgelaufene Anfragen erhalten eine neue Frist.</summary>
    public async Task ResendAsync(ConfirmationRequest request, Guid actor, string fallbackBaseUrl, CancellationToken cancellationToken)
    {
        if (request.Status != ConfirmationStatus.Open)
        {
            throw new ConfirmationException("ALREADY_CLOSED", "Die Anfrage ist bereits abgeschlossen.", StatusCodes.Status409Conflict);
        }

        if (!(await customerMail.GetAvailabilityAsync(cancellationToken)).Configured)
        {
            throw new ConfirmationException("MAIL_NOT_CONFIGURED", "Es ist kein E-Mail-Konto eingerichtet.", StatusCodes.Status409Conflict);
        }

        var document = await VerifyDocumentAsync(request, cancellationToken);
        if (document is null)
        {
            throw new ConfirmationException("DOCUMENT_CHANGED",
                "Das Dokument wurde geändert oder gelöscht. Die Anfrage ist ungültig; bitte eine neue Anfrage zur aktuellen Fassung senden.", StatusCodes.Status409Conflict);
        }

        var settings = await SettingsAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var token = ConfirmationTokens.NewToken();
        request.Renew(ConfirmationTokens.Hash(token), now, request.ExpiresAt > now ? request.ExpiresAt : now.AddDays(settings.ValidityDays));
        db.Add(ConfirmationEvent.Create(request.Id, ConfirmationEventKinds.Resent, null, null, now, request.RecipientEmail));
        audit.Record("bauakte.confirmation_resent", actor, EntityType, request.BauakteId.ToString(), new Dictionary<string, string?>
        {
            ["document"] = request.DocumentName, ["email"] = request.RecipientEmail, ["request"] = request.Id.ToString(),
        });
        await db.SaveChangesAsync(cancellationToken);
        var info = await bauakten.GetAsync(request.BauakteId, cancellationToken);
        var sender = await db.Set<User>().AsNoTracking().Where(u => u.Id == request.RequestedByUserId).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken);
        await QueueRequestMailAsync(request, token, document, info, sender, settings.AttachDocument, BaseUrl(fallbackBaseUrl), cancellationToken);
    }

    public async Task RevokeAsync(ConfirmationRequest request, Guid actor, CancellationToken cancellationToken)
    {
        if (request.Status != ConfirmationStatus.Open)
        {
            throw new ConfirmationException("ALREADY_CLOSED", "Die Anfrage ist bereits abgeschlossen.", StatusCodes.Status409Conflict);
        }

        var now = clock.GetUtcNow();
        request.Revoke(actor, now);
        db.Add(ConfirmationEvent.Create(request.Id, ConfirmationEventKinds.Revoked, null, null, now));
        audit.Record("bauakte.confirmation_revoked", actor, EntityType, request.BauakteId.ToString(), new Dictionary<string, string?>
        {
            ["document"] = request.DocumentName, ["email"] = request.RecipientEmail, ["request"] = request.Id.ToString(),
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Link prüfen: nur eine offene, nicht abgelaufene Anfrage mit unverändertem Dokument zählt. Alles andere wird abgelehnt und
    /// protokolliert; der Aufrufer zeigt dann nur eine allgemeine Meldung (keine Rückschlüsse, ob es den Link gab).
    /// </summary>
    public async Task<ActiveConfirmation?> ResolveAsync(string? token, ConfirmationClient client, string action, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        ConfirmationRequest? request = null;
        string? denial;
        if (!ConfirmationTokens.LooksValid(token))
        {
            denial = "unknown";
        }
        else
        {
            var hash = ConfirmationTokens.Hash(token!);
            request = await db.Set<ConfirmationRequest>().SingleOrDefaultAsync(r => r.TokenHash == hash, cancellationToken);
            denial = request is null || !ConfirmationTokens.FixedTimeEqualsHex(request.TokenHash, hash) ? "unknown"
                : request.Status != ConfirmationStatus.Open ? "closed"
                : request.ExpiresAt <= now ? "expired"
                : null;
            if (denial == "unknown")
            {
                request = null;
            }
        }

        if (denial is null)
        {
            var document = await VerifyDocumentAsync(request!, cancellationToken);
            if (document is not null)
            {
                return new ActiveConfirmation(request!, document);
            }

            denial = "document_changed";
        }

        await DenyAsync(request, denial, action, client, cancellationToken);
        return null;
    }

    private async Task DenyAsync(ConfirmationRequest? request, string reason, string action, ConfirmationClient client, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        db.Add(ConfirmationEvent.Create(request?.Id, ConfirmationEventKinds.Denied, client.Ip, client.UserAgent, now, $"{reason}:{action}"));
        audit.Record("confirmation.link_denied", null, request is null ? null : "confirmation", request?.Id.ToString(), new Dictionary<string, string?>
        {
            ["reason"] = reason, ["action"] = action, ["ip"] = client.Ip,
        });
        await db.SaveChangesAsync(cancellationToken);
        LogDenied(logger, reason, action, client.Ip);
    }

    private static readonly Action<ILogger, string, string, string?, Exception?> LogDeniedMessage = LoggerMessage.Define<string, string, string?>(
        LogLevel.Warning, new EventId(4710, "ConfirmationLinkDenied"), "Bestätigungslink abgelehnt ({Reason}, {Action}) von {Ip}");

    private static void LogDenied(ILogger logger, string reason, string action, string? ip) => LogDeniedMessage(logger, reason, action, ip, null);

    /// <summary>Dokument lesen und gegen die gespeicherte Prüfsumme prüfen; bei Abweichung wird die Anfrage ungültig.</summary>
    private async Task<DocumentContent?> VerifyDocumentAsync(ConfirmationRequest request, CancellationToken cancellationToken)
    {
        DocumentContent? document;
        try
        {
            document = await ReadDocumentAsync(request.BauakteId, request.FileId, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // Ausgelagert und Speicher gerade nicht erreichbar: nicht ungültig machen, nur jetzt nicht anzeigen.
            throw new ConfirmationException("DOCUMENT_UNAVAILABLE", "Das Dokument ist gerade nicht erreichbar. Bitte später erneut versuchen.",
                StatusCodes.Status503ServiceUnavailable);
        }

        var matches = document is not null && request.DocumentSha256.Length == 64
            && ConfirmationTokens.FixedTimeEqualsHex(request.DocumentSha256, Convert.ToHexStringLower(SHA256.HashData(document.Content)));
        if (matches)
        {
            return document;
        }

        if (request.Status == ConfirmationStatus.Open)
        {
            var now = clock.GetUtcNow();
            request.Invalidate(now);
            db.Add(ConfirmationEvent.Create(request.Id, ConfirmationEventKinds.Invalidated, null, null, now, document is null ? "missing" : "hash_mismatch"));
            audit.Record("bauakte.confirmation_invalidated", null, EntityType, request.BauakteId.ToString(), new Dictionary<string, string?>
            {
                ["document"] = request.DocumentName, ["email"] = request.RecipientEmail, ["request"] = request.Id.ToString(),
            });
            await db.SaveChangesAsync(cancellationToken);
            await NotifyRequesterAsync(request, "Bestätigung ungültig: Dokument geändert", cancellationToken);
        }

        return null;
    }

    private async Task<DocumentContent?> ReadDocumentAsync(Guid bauakteId, Guid fileId, CancellationToken cancellationToken) =>
        await documents.ReadAsync(bauakteId, fileId, MaxDocumentBytes, cancellationToken);

    private static bool IsPdf(DocumentContent document) =>
        document.ContentType == "application/pdf" && document.Content.Length > 4 && document.Content.AsSpan(0, 5).SequenceEqual("%PDF-"u8);

    public async Task RecordAsync(ConfirmationRequest request, string kind, ConfirmationClient client, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (kind == ConfirmationEventKinds.Opened)
        {
            var first = request.FirstOpenedAt is null;
            request.Opened(now);
            if (first)
            {
                audit.Record("bauakte.confirmation_opened", null, EntityType, request.BauakteId.ToString(), new Dictionary<string, string?>
                {
                    ["document"] = request.DocumentName, ["email"] = request.RecipientEmail, ["request"] = request.Id.ToString(),
                });
            }
        }

        db.Add(ConfirmationEvent.Create(request.Id, kind, client.Ip, client.UserAgent, now));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>6-stelligen Code an die Adresse der Anfrage senden (15 Minuten gültig, höchstens fünf je Anfrage).</summary>
    public async Task<DateTimeOffset> SendCodeAsync(ConfirmationRequest request, ConfirmationClient client, CancellationToken cancellationToken)
    {
        if (!request.RequireCode)
        {
            throw new ConfirmationException("CODE_NOT_REQUIRED", "Für diese Bestätigung ist kein Code nötig.");
        }

        var now = clock.GetUtcNow();
        var code = ConfirmationTokens.NewCode();
        if (!request.IssueCode(ConfirmationTokens.Hash(code), now))
        {
            throw new ConfirmationException("CODE_LIMIT", "Es wurden bereits zu viele Codes angefordert. Bitte wenden Sie sich an den Absender.",
                StatusCodes.Status429TooManyRequests);
        }

        db.Add(ConfirmationEvent.Create(request.Id, ConfirmationEventKinds.CodeSent, client.Ip, client.UserAgent, now));
        await db.SaveChangesAsync(cancellationToken);
        var company = await companies.GetDisplayNameAsync(cancellationToken);
        // Ohne Bauakte (kein Eintrag im Verlauf) und ohne persönliche Signatur: der Code gehört nur dem Empfänger.
        var result = await customerMail.SendAsync(new CustomerMailMessage(
            [new CustomerMailRecipient(request.RecipientEmail, request.RecipientName)], $"Ihr Bestätigungscode für {request.DocumentName}",
            ConfirmationMails.CodeBody(company, request.DocumentName, code, request.CodeExpiresAt!.Value),
            Category: CustomerMailCategories.Confirmation, AppendSignature: false,
            Layout: ConfirmationMails.Layout("Ihr Bestätigungscode")), cancellationToken);
        LogIfNotQueued(request, result);
        return request.CodeExpiresAt!.Value;
    }

    /// <summary>Bestätigen oder ablehnen; legt den Nachweis als PDF in der Bauakte ab und benachrichtigt den Absender.</summary>
    public async Task DecideAsync(ActiveConfirmation active, bool confirm, bool accepted, string name, string? comment, string? code,
        ConfirmationClient client, CancellationToken cancellationToken)
    {
        var request = active.Request;
        var now = clock.GetUtcNow();
        if (confirm && !accepted)
        {
            throw new ConfirmationException("VALIDATION_FAILED", "Bitte bestätigen Sie, dass Sie das Dokument gelesen haben.");
        }

        var codeVerified = false;
        if (confirm && request.RequireCode)
        {
            codeVerified = request.CheckCode(code, now);
            if (!codeVerified)
            {
                db.Add(ConfirmationEvent.Create(request.Id, ConfirmationEventKinds.CodeWrong, client.Ip, client.UserAgent, now));
                await db.SaveChangesAsync(cancellationToken);
                throw new ConfirmationException("CODE_INVALID",
                    request.CodeHash is null
                        ? "Der Code ist abgelaufen oder wurde zu oft falsch eingegeben. Bitte fordern Sie einen neuen Code an."
                        : "Der Code stimmt nicht. Bitte prüfen Sie die Eingabe.");
            }
        }

        try
        {
            request.Decide(confirm, name, comment, client.Ip, client.UserAgent, codeVerified, now);
        }
        catch (ArgumentException exception)
        {
            throw new ConfirmationException("VALIDATION_FAILED", exception.Message);
        }

        db.Add(ConfirmationEvent.Create(request.Id, confirm ? ConfirmationEventKinds.Confirmed : ConfirmationEventKinds.Rejected, client.Ip, client.UserAgent, now));
        audit.Record(confirm ? "bauakte.confirmation_confirmed" : "bauakte.confirmation_rejected", null, EntityType, request.BauakteId.ToString(),
            new Dictionary<string, string?>
            {
                ["document"] = request.DocumentName, ["email"] = request.RecipientEmail, ["name"] = request.DecisionName, ["request"] = request.Id.ToString(),
            });

        // Gleichzeitige zweite Antwort: Die Versionsprüfung lässt nur eine durch.
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var events = await db.Set<ConfirmationEvent>().AsNoTracking().Where(e => e.RequestId == request.Id).OrderBy(e => e.At).ToListAsync(cancellationToken);
            var info = await bauakten.GetAsync(request.BauakteId, cancellationToken);
            var requester = await db.Set<User>().AsNoTracking().Where(u => u.Id == request.RequestedByUserId).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken);
            var company = await branding.GetAsync(cancellationToken);
            var pdf = ConfirmationEvidence.Render(request, info, requester, company, events);
            var stamp = TimeZoneInfo.ConvertTime(now, PdfReport.Berlin).ToString("yyyy-MM-dd HH-mm", CultureInfo.InvariantCulture);
            var baseName = Path.GetFileNameWithoutExtension(request.DocumentName);
            var fileName = $"{(confirm ? "Bestätigungsnachweis" : "Ablehnung")} {baseName} {stamp}.pdf";
            var evidence = await generated.StoreAsync(request.BauakteId, request.RequestedByUserId, fileName, pdf, "protocol", "Bestätigungen",
                $"{(confirm ? "Bestätigt" : "Abgelehnt")} von {request.DecisionName} ({request.RecipientEmail})", cancellationToken);
            request.AttachEvidence(evidence);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Die Entscheidung selbst ist gespeichert (mit allen Angaben); der Nachweis lässt sich aus der Anfrage jederzeit neu erzeugen.
            logger.LogError(exception, "Nachweis zur Bestätigung {Request} konnte nicht abgelegt werden", request.Id);
        }

        await NotifyRequesterAsync(request, confirm ? "Dokument bestätigt" : "Bestätigung abgelehnt", cancellationToken);
    }

    /// <summary>Nachweis als PDF (auch nachträglich, z. B. wenn das Ablegen fehlschlug).</summary>
    public async Task<byte[]> EvidencePdfAsync(ConfirmationRequest request, CancellationToken cancellationToken)
    {
        var events = await db.Set<ConfirmationEvent>().AsNoTracking().Where(e => e.RequestId == request.Id).OrderBy(e => e.At).ToListAsync(cancellationToken);
        var info = await bauakten.GetAsync(request.BauakteId, cancellationToken);
        var requester = await db.Set<User>().AsNoTracking().Where(u => u.Id == request.RequestedByUserId).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken);
        return ConfirmationEvidence.Render(request, info, requester, await branding.GetAsync(cancellationToken), events);
    }

    private async Task NotifyRequesterAsync(ConfirmationRequest request, string title, CancellationToken cancellationToken)
    {
        try
        {
            var info = await bauakten.GetAsync(request.BauakteId, cancellationToken);
            var site = info is null ? null : $"{info.Number} {info.Title}".Trim();
            // Nur Dokument und Bauakte, nie Kommentar oder Name: Titel und Text erscheinen auch in Pushnachrichten.
            await notifier.NotifyAsync([request.RequestedByUserId], new NotificationRequest(NotificationCategory.Bauakte, title,
                site is null ? request.DocumentName : $"{request.DocumentName}, {site}", $"/bauakten/{request.BauakteId}?abschnitt=dokumente", "bauakte",
                request.BauakteId, request.Status == ConfirmationStatus.Confirmed ? NotificationUrgency.Normal : NotificationUrgency.High,
                Event: NotificationEvents.ConfirmationDecided), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Benachrichtigung zur Bestätigung {Request} fehlgeschlagen", request.Id);
        }
    }

    private async Task QueueRequestMailAsync(ConfirmationRequest request, string token, DocumentContent document, BauakteReportInfo? info, string? sender,
        bool attach, string baseUrl, CancellationToken cancellationToken)
    {
        var company = await companies.GetDisplayNameAsync(cancellationToken);
        var site = info is null ? null : $"{info.Number} {info.Title}".Trim();
        var link = Link(baseUrl, token);
        var withAttachment = attach && document.Content.LongLength <= MaxAttachmentBytes;
        IReadOnlyList<MailAttachment>? attachments = withAttachment ? [new MailAttachment(document.Name, "application/pdf", document.Content)] : null;
        // Ausgelöst durch „Senden“ bzw. „Erneut senden“ im Büro: manueller Versand (braucht nur ein eingerichtetes Konto),
        // Signatur des anfragenden Benutzers, Eintrag im Verlauf der Bauakte.
        var result = await customerMail.SendAsync(new CustomerMailMessage(
            [new CustomerMailRecipient(request.RecipientEmail, request.RecipientName)],
            $"Bitte um Bestätigung: {request.DocumentName}{(site is null ? "" : $" ({site})")}",
            ConfirmationMails.RequestBody(company, request, site, sender, link, withAttachment),
            ConfirmationMails.RequestHtml(company, request, site, sender, link, withAttachment),
            attachments, BauakteId: request.BauakteId, Category: CustomerMailCategories.Confirmation, SenderUserId: request.RequestedByUserId,
            Layout: ConfirmationMails.Layout("Bitte prüfen und bestätigen")),
            cancellationToken);
        LogIfNotQueued(request, result);
    }

    private void LogIfNotQueued(ConfirmationRequest request, CustomerMailResult result)
    {
        if (!result.IsQueued)
        {
            logger.LogWarning("E-Mail zur Bestätigung {Request} nicht eingereiht: {Outcome} {Message}", request.Id, result.Outcome, result.Message);
        }
    }
}

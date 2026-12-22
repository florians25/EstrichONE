using System.ComponentModel.DataAnnotations;
using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.CustomerMailings;

/// <param name="Phases">Nur Kunden mit einer Bauakte in einem dieser Status.</param>
/// <param name="ActiveSince">Nur Kunden mit einer Bauakte, die seit diesem Tag angelegt wurde.</param>
/// <param name="PostalCode">Anfang der Postleitzahl, z. B. „84“.</param>
/// <param name="ContactIds">Nur diese Kunden (Auswahl aus der Kundenliste).</param>
public sealed record MailingAudienceRequest(MailingPurpose Purpose, ContactKind? Kind = null, IReadOnlyList<BauaktePhase>? Phases = null, DateOnly? ActiveSince = null,
    [property: MaxLength(5)] string? PostalCode = null, [property: MaxLength(2000)] IReadOnlyList<Guid>? ContactIds = null);

/// <param name="Excluded">Grund, warum der Kunde dieses Rundschreiben nicht erhält; leer = wählbar.</param>
public sealed record MailingAudienceRow(Guid ContactId, string Name, string? CustomerNumber, string? City, string? Address, MailingConsentState? Consent, string? Excluded);

public sealed record MailingAudienceResult(IReadOnlyList<MailingAudienceRow> Rows, int Selectable, int MaxRecipients);

public sealed record MailingPreviewRequest([property: Required, MaxLength(200)] string Subject, [property: Required, MaxLength(20_000)] string Body, MailingPurpose Purpose, Guid? ContactId);

public sealed record MailingPreview(string Subject, string Text, string? Recipient);

public sealed record SendMailingRequest(Guid Id, [property: Required, MaxLength(200)] string Subject, [property: Required, MaxLength(20_000)] string Body, MailingPurpose Purpose,
    [property: Required, MinLength(1), MaxLength(Mailing.MaxRecipients)] IReadOnlyList<Guid> ContactIds, [property: MaxLength(254)] string? SenderAddress = null);

public sealed record MailingSummaryDto(Guid Id, string Subject, MailingPurpose Purpose, DateTimeOffset CreatedAt, string? CreatedByName, int Recipients, int Sent, int Open, int Failed);

public sealed record MailingRecipientDto(Guid ContactId, string Name, string Address, CustomerMailState? State, DateTimeOffset? SentAt, string? Problem);

public sealed record MailingDto(MailingSummaryDto Summary, string Body, IReadOnlyList<MailingRecipientDto> Recipients);

public sealed record MailingTemplateDto(Guid Id, string Name, string Subject, string Body, MailingPurpose Purpose);

public sealed record SaveMailingTemplateRequest([property: Required, MaxLength(100)] string Name, [property: Required, MaxLength(200)] string Subject,
    [property: Required, MaxLength(20_000)] string Body, MailingPurpose Purpose);

/// <param name="State">Leer = Vermerk entfernen.</param>
public sealed record SaveMailingConsentRequest(MailingConsentState? State, [property: MaxLength(500)] string? Note);

public sealed record MailingConsentDto(MailingConsentState? State, string? Note, DateTimeOffset? RecordedAt, string? RecordedByName);

/// <summary>Rundschreiben an Kunden: Empfänger wählen, Vorschau, Versand je Kunde einzeln, Vorlagen und Einwilligungen.</summary>
internal static class MailingEndpoints
{
    private static readonly SemaphoreSlim Sending = new(1, 1);

    /// <summary>Hinweis auf das Widerspruchsrecht, Pflicht bei jeder Werbung (§ 7 Abs. 3 UWG).</summary>
    internal const string ObjectionNote = "Sie möchten solche Informationen nicht mehr erhalten? Dann genügt eine kurze Antwort auf diese E-Mail.";

    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/mailings").WithTags("Kundenmailings").RequireModule(AppModules.Mailings).RequirePermission(Permissions.MailingsManage);
        group.MapGet("/", ListAsync).WithName("ListMailings").WithSummary("Rundschreiben mit Versandstand");
        group.MapPost("/audience", AudienceAsync).WithName("FindMailingAudience").WithSummary("Empfänger suchen; ausgeschlossene mit Grund");
        group.MapPost("/preview", PreviewAsync).WithName("PreviewMailing").WithSummary("Text so, wie ihn ein Empfänger erhält");
        group.MapPost("/", SendAsync).WithName("SendMailing").WithSummary("Versenden: je Kunde eine eigene E-Mail; derselbe Aufruf ein zweites Mal setzt fort statt doppelt zu senden")
            .ProducesProblem(409).ProducesProblem(422).ProducesValidationProblem();
        group.MapGet("/{id:guid}", GetAsync).WithName("GetMailing").WithSummary("Rundschreiben mit Empfängern").ProducesProblem(404);
        group.MapGet("/templates", TemplatesAsync).WithName("ListMailingTemplates");
        group.MapPut("/templates/{id:guid}", SaveTemplateAsync).WithName("SaveMailingTemplate").ProducesValidationProblem();
        group.MapDelete("/templates/{id:guid}", DeleteTemplateAsync).WithName("DeleteMailingTemplate");
        group.MapGet("/consents/{contactId:guid}", ConsentAsync).WithName("GetMailingConsent").ProducesProblem(404);
        group.MapPut("/consents/{contactId:guid}", SaveConsentAsync).WithName("SaveMailingConsent").WithSummary("Einwilligung oder Sperre am Kunden vermerken")
            .ProducesProblem(404).ProducesValidationProblem();
    }

    private static ProblemHttpResult Problem(int status, string code, string title, string? detail = null) =>
        TypedResults.Problem(statusCode: status, title: title, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static async Task<List<MailingAudienceRow>> RowsAsync(MailingAudienceRequest request, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var query = db.Set<Contact>().AsNoTracking().Where(c => c.ArchivedAt == null && c.AnonymizedAt == null);
        if (request.ContactIds is { Count: > 0 } ids)
        {
            query = query.Where(c => ids.Contains(c.Id));
        }

        if (request.Kind is { } kind)
        {
            query = query.Where(c => c.Kind == kind);
        }

        if (!string.IsNullOrWhiteSpace(request.PostalCode))
        {
            var prefix = request.PostalCode.Trim();
            query = query.Where(c => c.PostalCode != null && c.PostalCode.StartsWith(prefix));
        }

        if (request.Phases is { Count: > 0 } || request.ActiveSince is not null)
        {
            var bauakten = db.Set<Bauakte>().AsNoTracking().Where(b => b.CustomerId != null);
            if (request.Phases is { Count: > 0 } phases)
            {
                bauakten = bauakten.Where(b => phases.Contains(b.Phase));
            }

            if (request.ActiveSince is { } since)
            {
                var from = new DateTimeOffset(since.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                bauakten = bauakten.Where(b => b.CreatedAt >= from);
            }

            query = query.Where(c => bauakten.Any(b => b.CustomerId == c.Id));
        }

        var contacts = (await query.OrderBy(c => c.Name).ThenBy(c => c.Id).Select(c => new { c.Id, c.Name, c.CustomerNumber, c.City, c.Email, c.Emails }).ToListAsync(cancellationToken))
            .Select(c => new { c.Id, c.Name, c.CustomerNumber, c.City, Email = string.IsNullOrWhiteSpace(c.Email) ? c.Emails.FirstOrDefault()?.Address : c.Email }).ToList();
        var consents = await db.Set<MailingConsent>().AsNoTracking().ToDictionaryAsync(c => c.ContactId, c => c.State, cancellationToken);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return contacts.Select(c =>
        {
            MailingConsentState? consent = consents.TryGetValue(c.Id, out var state) ? state : null;
            var excluded = string.IsNullOrWhiteSpace(c.Email) ? "Keine E-Mail-Adresse"
                : consent == MailingConsentState.Blocked ? "Möchte keine Rundschreiben"
                : request.Purpose == MailingPurpose.Advertising && consent != MailingConsentState.Allowed ? "Keine Einwilligung in Werbung"
                : seen.Add(c.Email.Trim()) ? null : "Adresse schon bei einem anderen Kunden enthalten";
            return new MailingAudienceRow(c.Id, c.Name, c.CustomerNumber, c.City, c.Email, consent, excluded);
        }).ToList();
    }

    private static async Task<Ok<MailingAudienceResult>> AudienceAsync(MailingAudienceRequest request, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var rows = await RowsAsync(request, db, cancellationToken);
        return TypedResults.Ok(new MailingAudienceResult(rows, rows.Count(r => r.Excluded is null), Mailing.MaxRecipients));
    }

    /// <summary>Platzhalter füllen; bei Werbung mit Hinweis auf das Widerspruchsrecht.</summary>
    internal static (string Subject, string Text) Render(string subject, string body, MailingPurpose purpose, Contact? contact)
    {
        var salutation = contact is { Kind: ContactKind.Person } c ? MailSalutation.For(c.Salutation, c.Title, c.Name) : MailSalutation.Neutral;
        string Fill(string text) => text
            .Replace("{Anrede},", salutation, StringComparison.Ordinal)
            .Replace("{Anrede}", salutation, StringComparison.Ordinal)
            .Replace("{Name}", contact?.Name ?? "Muster", StringComparison.Ordinal)
            .Replace("{Kundennummer}", contact?.CustomerNumber ?? string.Empty, StringComparison.Ordinal)
            .Replace("{Ort}", contact?.City ?? string.Empty, StringComparison.Ordinal);
        var text = Fill(body.Trim());
        return (Fill(subject.Trim()).ReplaceLineEndings(" "), purpose == MailingPurpose.Advertising ? $"{text}\n\n{ObjectionNote}" : text);
    }

    private static async Task<Ok<MailingPreview>> PreviewAsync(MailingPreviewRequest request, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var contact = request.ContactId is { } id ? await db.Set<Contact>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken) : null;
        var (subject, text) = Render(request.Subject, request.Body, request.Purpose, contact);
        return TypedResults.Ok(new MailingPreview(subject, text, contact is null ? null : $"{contact.Name} ({contact.Email})"));
    }

    private static async Task<Results<Ok<MailingSummaryDto>, ProblemHttpResult>> SendAsync(SendMailingRequest request, EstrichOneDbContext db, ICustomerMailSender sender,
        ICurrentUser currentUser, IAuditLog audit, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Subject) || string.IsNullOrWhiteSpace(request.Body))
        {
            return Problem(422, "VALIDATION_FAILED", "Bitte Betreff und Text angeben.");
        }

        if (!(await sender.GetAvailabilityAsync(cancellationToken)).Configured)
        {
            return Problem(422, "MAIL_NOT_CONFIGURED", "Es ist kein E-Mail-Konto eingerichtet.", "Bitte zuerst unter System, E-Mail ein Konto einrichten. Es wurde nichts gesendet.");
        }

        var mailing = await db.Set<Mailing>().SingleOrDefaultAsync(m => m.Id == request.Id, cancellationToken);
        if (mailing is not null && mailing.CreatedByUserId != currentUser.UserId)
        {
            return Problem(409, "ID_CONFLICT", "Die Kennung ist bereits vergeben.");
        }

        if (mailing is null)
        {
            // Sperren und Einwilligungen gelten auch dann, wenn die Auswahl im Browser schon älter ist.
            var rows = (await RowsAsync(new MailingAudienceRequest(request.Purpose, ContactIds: request.ContactIds.Distinct().ToList()), db, cancellationToken))
                .Where(r => r.Excluded is null).ToList();
            if (rows.Count == 0)
            {
                return Problem(422, "MAILING_EMPTY", "Keiner der gewählten Kunden darf dieses Rundschreiben erhalten.",
                    "Gründe können fehlende E-Mail-Adressen, Sperrvermerke oder fehlende Einwilligungen sein.");
            }

            mailing = new Mailing(request.Id, request.Subject, request.Body, request.Purpose, request.SenderAddress, currentUser.UserId);
            db.Add(mailing);
            db.AddRange(rows.Select(r => new MailingRecipient(mailing.Id, r.ContactId, r.Name.Length > 200 ? r.Name[..200] : r.Name, r.Address!.Trim())));
            audit.Record("mailing.sent", currentUser.UserId, "mailing", mailing.Id.ToString(), new Dictionary<string, string?>
            {
                ["subject"] = mailing.Subject, ["recipients"] = rows.Count.ToString(CultureInfo.InvariantCulture), ["purpose"] = mailing.Purpose.ToString(),
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        // Ab hier unabhängig vom Browser weiterarbeiten: Jeder Empfänger ist gespeichert und wird einzeln eingereiht. Immer nur ein
        // Durchlauf gleichzeitig, sonst erhielten Kunden bei einem zweiten Klick dieselbe E-Mail doppelt.
        await Sending.WaitAsync(cancellationToken);
        try
        {
            await QueueAsync(mailing, db, sender);
        }
        finally
        {
            Sending.Release();
        }

        return TypedResults.Ok((await SummariesAsync(db, sender, [mailing], CancellationToken.None)).Single());
    }

    private static async Task QueueAsync(Mailing mailing, EstrichOneDbContext db, ICustomerMailSender sender)
    {
        var open = await db.Set<MailingRecipient>().Where(r => r.MailingId == mailing.Id && r.MailId == null).ToListAsync(CancellationToken.None);
        var ids = open.Select(r => r.ContactId).ToList();
        var contacts = await db.Set<Contact>().AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, CancellationToken.None);
        foreach (var recipient in open)
        {
            var (subject, text) = Render(mailing.Subject, mailing.Body, mailing.Purpose, contacts.GetValueOrDefault(recipient.ContactId));
            var result = await sender.SendAsync(new CustomerMailMessage([new CustomerMailRecipient(recipient.Address, recipient.Name)], subject, text,
                ContactId: recipient.ContactId, Category: CustomerMailCategories.Mailing, SenderAddress: mailing.SenderAddress), CancellationToken.None);
            if (result is { IsQueued: true, MailId: { } mailId })
            {
                recipient.Queued(mailId);
            }
            else
            {
                recipient.Rejected(result.Message);
            }

            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    private static async Task<List<MailingSummaryDto>> SummariesAsync(EstrichOneDbContext db, ICustomerMailSender sender, IReadOnlyList<Mailing> mailings, CancellationToken cancellationToken)
    {
        var ids = mailings.Select(m => m.Id).ToList();
        var recipients = await db.Set<MailingRecipient>().AsNoTracking().Where(r => ids.Contains(r.MailingId)).ToListAsync(cancellationToken);
        var states = await sender.GetStatusesAsync(recipients.Where(r => r.MailId is not null).Select(r => r.MailId!.Value).ToList(), cancellationToken);
        var users = mailings.Select(m => m.CreatedByUserId).Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(u => users.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        return mailings.Select(m =>
        {
            var own = recipients.Where(r => r.MailingId == m.Id).Select(r => r.MailId is { } id ? states.GetValueOrDefault(id)?.State : CustomerMailState.Failed).ToList();
            return new MailingSummaryDto(m.Id, m.Subject, m.Purpose, m.CreatedAt, names.GetValueOrDefault(m.CreatedByUserId), own.Count, own.Count(s => s == CustomerMailState.Sent),
                own.Count(s => s == CustomerMailState.Queued), own.Count(s => s is CustomerMailState.Failed or CustomerMailState.NotSent));
        }).ToList();
    }

    private static async Task<Ok<List<MailingSummaryDto>>> ListAsync(EstrichOneDbContext db, ICustomerMailSender sender, CancellationToken cancellationToken) =>
        TypedResults.Ok(await SummariesAsync(db, sender,
            await db.Set<Mailing>().AsNoTracking().OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(200).ToListAsync(cancellationToken), cancellationToken));

    private static async Task<Results<Ok<MailingDto>, ProblemHttpResult>> GetAsync(Guid id, EstrichOneDbContext db, ICustomerMailSender sender, CancellationToken cancellationToken)
    {
        var mailing = await db.Set<Mailing>().AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (mailing is null)
        {
            return Problem(404, "MAILING_NOT_FOUND", "Das Rundschreiben gibt es nicht.");
        }

        var recipients = await db.Set<MailingRecipient>().AsNoTracking().Where(r => r.MailingId == id).OrderBy(r => r.Name).ToListAsync(cancellationToken);
        var states = await sender.GetStatusesAsync(recipients.Where(r => r.MailId is not null).Select(r => r.MailId!.Value).ToList(), cancellationToken);
        return TypedResults.Ok(new MailingDto((await SummariesAsync(db, sender, [mailing], cancellationToken)).Single(), mailing.Body, recipients.Select(r =>
        {
            var status = r.MailId is { } mailId ? states.GetValueOrDefault(mailId) : null;
            return new MailingRecipientDto(r.ContactId, r.Name, r.Address, status?.State, status?.SentAt, r.Problem ?? status?.Error);
        }).ToList()));
    }

    private static async Task<Ok<List<MailingTemplateDto>>> TemplatesAsync(EstrichOneDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(await db.Set<MailingTemplate>().AsNoTracking().OrderBy(t => t.Name)
            .Select(t => new MailingTemplateDto(t.Id, t.Name, t.Subject, t.Body, t.Purpose)).ToListAsync(cancellationToken));

    private static async Task<Ok<MailingTemplateDto>> SaveTemplateAsync(Guid id, SaveMailingTemplateRequest request, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var template = await db.Set<MailingTemplate>().SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (template is null)
        {
            template = new MailingTemplate(id);
            db.Add(template);
        }

        template.Update(request.Name, request.Subject, request.Body, request.Purpose);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new MailingTemplateDto(template.Id, template.Name, template.Subject, template.Body, template.Purpose));
    }

    private static async Task<NoContent> DeleteTemplateAsync(Guid id, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        await db.Set<MailingTemplate>().Where(t => t.Id == id).ExecuteDeleteAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<MailingConsentDto> ToDtoAsync(MailingConsent? consent, EstrichOneDbContext db, CancellationToken cancellationToken) => consent is null
        ? new MailingConsentDto(null, null, null, null)
        : new MailingConsentDto(consent.State, consent.Note, consent.RecordedAt,
            await db.Set<User>().AsNoTracking().Where(u => u.Id == consent.RecordedByUserId).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken));

    private static async Task<Results<Ok<MailingConsentDto>, ProblemHttpResult>> ConsentAsync(Guid contactId, EstrichOneDbContext db, CancellationToken cancellationToken) =>
        await db.Set<Contact>().AnyAsync(c => c.Id == contactId, cancellationToken)
            ? TypedResults.Ok(await ToDtoAsync(await db.Set<MailingConsent>().AsNoTracking().SingleOrDefaultAsync(c => c.ContactId == contactId, cancellationToken), db, cancellationToken))
            : Problem(404, "CONTACT_NOT_FOUND", "Den Kunden gibt es nicht.");

    private static async Task<Results<Ok<MailingConsentDto>, ProblemHttpResult>> SaveConsentAsync(Guid contactId, SaveMailingConsentRequest request, EstrichOneDbContext db,
        ICurrentUser currentUser, IAuditLog audit, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!await db.Set<Contact>().AnyAsync(c => c.Id == contactId, cancellationToken))
        {
            return Problem(404, "CONTACT_NOT_FOUND", "Den Kunden gibt es nicht.");
        }

        var consent = await db.Set<MailingConsent>().SingleOrDefaultAsync(c => c.ContactId == contactId, cancellationToken);
        if (request.State is { } state)
        {
            if (consent is null)
            {
                consent = new MailingConsent(contactId);
                db.Add(consent);
            }

            consent.Record(state, request.Note, currentUser.UserId, clock.GetUtcNow());
        }
        else if (consent is not null)
        {
            db.Remove(consent);
            consent = null;
        }

        audit.Record("mailing.consent_changed", currentUser.UserId, "contact", contactId.ToString(), new Dictionary<string, string?> { ["state"] = request.State?.ToString() });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await ToDtoAsync(consent, db, cancellationToken));
    }
}

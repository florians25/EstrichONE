using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Mail;

public sealed record MailRecipientOption(string Name, string Address, string Source, bool Preselected);

public sealed record MailAttachmentOption(string Key, string Name, string Group, long? SizeBytes, DateTimeOffset? CreatedAt);

/// <summary>Vorlage mit bereits ersetzten Platzhaltern; <c>{{dokumente}}</c> bleibt stehen und wird beim Senden durch die Anhänge ersetzt.</summary>
public sealed record CustomerMailTemplateOption(string Key, string Name, string Subject, string Body);

/// <summary>Alles für den Dialog „Per E-Mail senden“ (Web und Apps).</summary>
/// <param name="Configured">Versand möglich; sonst erklärt <paramref name="Hint"/>, was fehlt.</param>
/// <param name="SenderAddress">Absender (SMTP-Absender bzw. Sammelpostfach).</param>
/// <param name="UserEmail">Adresse des angemeldeten Benutzers (für „Kopie an mich“ und „Antworten an mich“).</param>
/// <param name="Senders">Auswahl „Senden als“ (Postfach des Kontos, erlaubte Absender, eigene Adresse); Anzeigename immer der Betrieb.</param>
/// <param name="DefaultSender">Vorausgewählte Adresse in „Senden als“.</param>
public sealed record CustomerMailCompose(
    bool Configured, string? Transport, string? SenderAddress, string? Hint, IReadOnlyList<MailRecipientOption> Recipients,
    IReadOnlyList<MailAttachmentOption> Attachments, IReadOnlyList<CustomerMailTemplateOption> Templates, string DefaultTemplateKey,
    string? UserEmail, bool CanEditOwnSignature, IReadOnlyList<MailSenderOption>? Senders = null, string? DefaultSender = null);

public sealed record CustomerMailRecipientInput([property: Required, MaxLength(254)] string Address, [property: MaxLength(200)] string? Name = null);

/// <param name="Attachments">Schlüssel aus <see cref="CustomerMailCompose.Attachments"/>.</param>
/// <param name="CopyToMe">Blindkopie an den Absender.</param>
/// <param name="ReplyToMe">Antworten gehen an den Absender statt an das Postfach des Kontos.</param>
/// <param name="SenderAddress">„Senden als“: Adresse aus <see cref="CustomerMailCompose.Senders"/>; leer = Standard-Absender.</param>
/// <param name="Bcc">Blindkopie.</param>
public sealed record SendCustomerMailRequest(
    IReadOnlyList<CustomerMailRecipientInput> To, [property: Required, MaxLength(300)] string Subject, [property: Required, MaxLength(50_000)] string Body,
    IReadOnlyList<CustomerMailRecipientInput>? Cc = null, IReadOnlyList<string>? Attachments = null, [property: MaxLength(60)] string? TemplateKey = null,
    bool CopyToMe = false, bool ReplyToMe = false, [property: MaxLength(254)] string? SenderAddress = null,
    IReadOnlyList<CustomerMailRecipientInput>? Bcc = null);

public sealed record CustomerMailPreviewRequest([property: MaxLength(300)] string? Subject, [property: MaxLength(50_000)] string? Body,
    IReadOnlyList<string>? Attachments = null);

public sealed record CustomerMailPreview(string Subject, string Html, string Text);

/// <param name="Outcome"><c>queued</c>, <c>notConfigured</c>, <c>automaticDisabled</c> oder <c>invalid</c>.</param>
public sealed record CustomerMailSendResponse(string Outcome, Guid? MailId, string? Message);

/// <summary>Gesendete E-Mail im Verlauf der Bauakte bzw. des Kunden.</summary>
/// <param name="Status"><c>queued</c>, <c>sent</c>, <c>failed</c>, <c>skipped</c>.</param>
public sealed record CustomerMailHistoryItem(
    Guid Id, DateTimeOffset CreatedAt, string To, string? Cc, string Subject, string Status, int Attempts, DateTimeOffset? SentAt, string? Error,
    string? AttachmentNames, string? SenderName, bool CanRetry, string? Category, bool Automatic);

public sealed record MyMailSignatureDto(bool Allowed, bool Customized, string Text, string Html, string CompanyText, string CompanyHtml,
    IReadOnlyList<MailPlaceholderDto> Placeholders);

public sealed record UpdateMyMailSignatureRequest([property: MaxLength(4000)] string? Text, [property: MaxLength(20_000)] string? Html);

/// <summary>Versand an Kunden aus Bauakte und Kundenseite, Verlauf, eigene Signatur.</summary>
internal static class CustomerMailEndpoints
{
    public const string RateLimitPolicy = "mail-customer-send";

    public static void Map(IEndpointRouteBuilder api)
    {
        var bauakte = api.MapGroup("/bauakten/{id:guid}").WithTags("E-Mail an Kunden").RequirePermission(Permissions.MailSendCustomer);
        bauakte.MapGet("/mail/compose", BauakteComposeAsync).WithName("ComposeBauakteMail")
            .WithSummary("Empfänger (Kunde, Ansprechpartner, Beteiligte), Anhänge (Dokumente, Protokolle, Berichte) und Vorlagen für eine E-Mail aus der Bauakte");
        bauakte.MapPost("/mail/preview", BauaktePreviewAsync).WithName("PreviewBauakteMail")
            .WithSummary("Vorschau der E-Mail mit Signatur (HTML und Text)");
        bauakte.MapPost("/mail", BauakteSendAsync).WithName("SendBauakteMail").RequireRateLimiting(RateLimitPolicy)
            .WithSummary("E-Mail an Kunden bzw. Beteiligte senden (Warteschlange); erscheint im Verlauf der Bauakte")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        bauakte.MapGet("/mails", BauakteMailsAsync).WithName("ListBauakteMails").WithSummary("Gesendete E-Mails der Bauakte mit Status");
        bauakte.MapPost("/mails/{mailId:guid}/retry", BauakteRetryAsync).WithName("RetryBauakteMail").WithSummary("Fehlgeschlagene E-Mail erneut senden");

        var contact = api.MapGroup("/contacts/{id:guid}").WithTags("E-Mail an Kunden").RequirePermission(Permissions.MailSendCustomer)
            .RequirePermission(Permissions.ContactsRead);
        contact.MapGet("/mail/compose", ContactComposeAsync).WithName("ComposeContactMail");
        contact.MapPost("/mail/preview", ContactPreviewAsync).WithName("PreviewContactMail");
        contact.MapPost("/mail", ContactSendAsync).WithName("SendContactMail").RequireRateLimiting(RateLimitPolicy)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        contact.MapGet("/mails", ContactMailsAsync).WithName("ListContactMails").WithSummary("E-Mails an den Kunden (Kundenseite und Bauakten)");

        var mine = api.MapGroup("/mail/my-signature").WithTags("E-Mail an Kunden").RequirePermission(Permissions.MailSendCustomer);
        mine.MapGet("/", GetMySignatureAsync).WithName("GetMyMailSignature");
        mine.MapPut("/", UpdateMySignatureAsync).WithName("UpdateMyMailSignature");
        mine.MapDelete("/", ResetMySignatureAsync).WithName("ResetMyMailSignature").WithSummary("Eigene Signatur löschen (Firmensignatur gilt)");
        mine.MapPost("/preview", PreviewMySignatureAsync).WithName("PreviewMyMailSignature");

        api.MapGet("/mail/availability", AvailabilityAsync).WithTags("E-Mail an Kunden").WithName("GetMailAvailability")
            .RequirePermission(Permissions.MailSendCustomer)
            .WithSummary("Ist der Versand an Kunden möglich (Konto eingerichtet) und sind automatische E-Mails eingeschaltet?");
    }

    private static async Task<Ok<CustomerMailAvailability>> AvailabilityAsync(ICustomerMailSender sender, CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.GetAvailabilityAsync(cancellationToken));

    // ---------- Bauakte ----------

    private static Dictionary<string, string?> Values(BauakteMailContext context, string company) => new(StringComparer.Ordinal)
    {
        ["anrede"] = context.Salutation, ["kunde"] = context.CustomerName, ["bauvorhaben"] = $"{context.Number} {context.Title}".Trim(),
        ["nummer"] = context.Number, ["baustelle"] = context.Site, ["firma"] = company, ["dokumente"] = "{{dokumente}}",
    };

    private static async Task<Results<Ok<CustomerMailCompose>, ProblemHttpResult>> BauakteComposeAsync(
        Guid id, IBauakteAccess access, IBauakteMailRecipients recipients, IBauakteMailDocuments documents, MailService mail,
        EstrichOneDbContext db, ICurrentUser user, MailSenderResolver senders, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken) || await recipients.GetAsync(id, cancellationToken) is not { } context)
        {
            return MailEndpoints.NotFound();
        }

        var values = Values(context, await senders.CompanyNameAsync(cancellationToken));
        var templates = new List<CustomerMailTemplateOption>();
        foreach (var key in new[] { MailTemplateKeys.CustomerMessage, MailTemplateKeys.CustomerDocuments, MailTemplateKeys.CustomerProtocol })
        {
            var (subject, body) = await mail.RenderAsync(key, values, cancellationToken);
            templates.Add(new CustomerMailTemplateOption(key, DefaultMailTemplates.Find(key)!.Name.Replace("Kunde: ", string.Empty, StringComparison.Ordinal), subject, body));
        }

        var attachments = (await documents.ListAsync(id, cancellationToken)).Select(d => new MailAttachmentOption(d.Key, d.Name, d.Group, d.SizeBytes, d.CreatedAt)).ToList();
        return TypedResults.Ok(await ComposeAsync(db, user, senders,
            context.Recipients.Select(r => new MailRecipientOption(r.Name, r.Address, r.Source, r.Preselected)).ToList(), attachments, templates,
            MailTemplateKeys.CustomerDocuments, cancellationToken));
    }

    private static async Task<CustomerMailCompose> ComposeAsync(EstrichOneDbContext db, ICurrentUser user, MailSenderResolver senders,
        IReadOnlyList<MailRecipientOption> recipients,
        IReadOnlyList<MailAttachmentOption> attachments, IReadOnlyList<CustomerMailTemplateOption> templates, string defaultTemplate,
        CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var availability = CustomerMailSender.Availability(account);
        var email = await db.Set<User>().AsNoTracking().Where(u => u.Id == user.UserId).Select(u => u.Email).SingleOrDefaultAsync(cancellationToken);
        var hint = availability.Configured ? null
            : account is { IsComplete: true, Enabled: false } ? "Der E-Mail-Versand ist ausgeschaltet. Bitte unter System › E-Mail einschalten."
            : "Es ist kein E-Mail-Konto eingerichtet. Eine Administratorin oder ein Administrator richtet es unter System › E-Mail ein.";
        var options = availability.Configured ? await senders.OptionsAsync(account!, user.UserId, cancellationToken) : [];
        var preferred = availability.Configured ? MailSenderResolver.DefaultAddress(account!) : null;
        return new CustomerMailCompose(availability.Configured, availability.Transport, availability.Configured ? account!.SenderAddress : null, hint,
            recipients, attachments, templates, defaultTemplate, email, account?.AllowUserSignatures != false, options,
            options.FirstOrDefault(o => o.Address == preferred)?.Address ?? (options.Count > 0 ? options[0].Address : null));
    }

    private static async Task<Results<Ok<CustomerMailPreview>, ProblemHttpResult>> BauaktePreviewAsync(
        Guid id, CustomerMailPreviewRequest request, IBauakteAccess access, IBauakteMailDocuments documents, MailSignatureRenderer renderer,
        EstrichOneDbContext db, ICurrentUser user, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return MailEndpoints.NotFound();
        }

        var names = await AttachmentNamesAsync(documents, id, request.Attachments, cancellationToken);
        return TypedResults.Ok(await PreviewAsync(request, names, renderer, db, user, cancellationToken));
    }

    private static async Task<IReadOnlyList<string>> AttachmentNamesAsync(IBauakteMailDocuments documents, Guid id, IReadOnlyList<string>? keys,
        CancellationToken cancellationToken)
    {
        if (keys is not { Count: > 0 })
        {
            return [];
        }

        var all = await documents.ListAsync(id, cancellationToken);
        return keys.Select(k => all.FirstOrDefault(d => d.Key == k)?.Name).OfType<string>().ToList();
    }

    private static async Task<CustomerMailPreview> PreviewAsync(CustomerMailPreviewRequest request, IReadOnlyList<string> attachmentNames,
        MailSignatureRenderer renderer, EstrichOneDbContext db, ICurrentUser user, CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var body = FillDocuments(request.Body ?? string.Empty, attachmentNames);
        var signature = await renderer.RenderAsync(account, user.UserId, inlineLogo: false, cancellationToken);
        var text = signature is null ? body.TrimEnd() : $"{body.TrimEnd()}\n\n-- \n{signature.Text}";
        return new CustomerMailPreview((request.Subject ?? string.Empty).ReplaceLineEndings(" "),
            CustomerMailSender.Document(CustomerMailHtml.FromText(body.TrimEnd()), signature?.Html), text);
    }

    /// <summary>Ersetzt <c>{{dokumente}}</c> durch die Liste der Anhänge (eine Zeile je Anhang).</summary>
    internal static string FillDocuments(string body, IReadOnlyList<string> names) =>
        body.Replace("{{dokumente}}", names.Count == 0 ? string.Empty : string.Join('\n', names.Select(n => $"- {n}")), StringComparison.Ordinal);

    private static async Task<Results<Ok<CustomerMailSendResponse>, ProblemHttpResult>> BauakteSendAsync(
        Guid id, SendCustomerMailRequest request, IBauakteAccess access, IBauakteMailRecipients recipients, IBauakteMailDocuments documents,
        ICustomerMailSender sender, EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken) || await recipients.GetAsync(id, cancellationToken) is not { } context)
        {
            return MailEndpoints.NotFound();
        }

        if (!(await sender.GetAvailabilityAsync(cancellationToken)).Configured)
        {
            return NotConfigured();
        }

        var keys = request.Attachments ?? [];
        if (keys.Count > 20)
        {
            return MailEndpoints.Invalid("Höchstens 20 Anhänge je E-Mail.");
        }

        IReadOnlyList<MailAttachment> attachments = [];
        if (keys.Count > 0)
        {
            try
            {
                attachments = await documents.LoadAsync(id, keys, cancellationToken)
                    ?? throw new InvalidOperationException();
            }
            catch (InvalidOperationException)
            {
                return MailEndpoints.Invalid("Mindestens ein gewählter Anhang ist nicht (mehr) verfügbar. Bitte die Auswahl prüfen.");
            }
        }

        return await SendAsync(request, attachments, id, context.CustomerId, sender, db, user, audit, $"bauakte:{id}", cancellationToken);
    }

    private static async Task<Results<Ok<CustomerMailSendResponse>, ProblemHttpResult>> SendAsync(
        SendCustomerMailRequest request, IReadOnlyList<MailAttachment> attachments, Guid? bauakteId, Guid? contactId, ICustomerMailSender sender,
        EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, string entity, CancellationToken cancellationToken)
    {
        var email = await db.Set<User>().AsNoTracking().Where(u => u.Id == user.UserId).Select(u => u.Email).SingleOrDefaultAsync(cancellationToken);
        if ((request.CopyToMe || request.ReplyToMe) && !CustomerMailSender.IsValidAddress(email))
        {
            return MailEndpoints.Invalid("Für „Kopie an mich“ bzw. „Antworten an mich“ ist an Ihrem Benutzerkonto keine gültige E-Mail-Adresse hinterlegt.");
        }

        var body = FillDocuments(request.Body, attachments.Select(a => a.FileName).ToList());
        var category = attachments.Count > 0 ? CustomerMailCategories.Document : CustomerMailCategories.Message;
        var result = await sender.SendAsync(new CustomerMailMessage(
            (request.To ?? []).Select(r => new CustomerMailRecipient(r.Address?.Trim() ?? string.Empty, r.Name)).ToList(),
            request.Subject ?? string.Empty, body, null, attachments, bauakteId, contactId, category, CustomerMailTrigger.Manual, null, user.UserId,
            request.Cc?.Select(r => new CustomerMailRecipient(r.Address?.Trim() ?? string.Empty, r.Name)).ToList(),
            Bcc(request, email), request.ReplyToMe ? email : null, SenderAddress: string.IsNullOrWhiteSpace(request.SenderAddress) ? null : request.SenderAddress.Trim()),
            cancellationToken);
        switch (result.Outcome)
        {
            case CustomerMailOutcome.Invalid:
                return MailEndpoints.Invalid(result.Message ?? "Ungültige Angaben.");
            case CustomerMailOutcome.NotConfigured:
                return NotConfigured();
        }

        audit.Record("mail.customer_sent", user.UserId, entity.Split(':')[0], entity.Split(':')[1], new Dictionary<string, string?>
        {
            ["mailId"] = result.MailId?.ToString(), ["recipients"] = ((request.To?.Count ?? 0) + (request.Cc?.Count ?? 0) + (request.Bcc?.Count ?? 0)).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["attachments"] = attachments.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), ["template"] = request.TemplateKey,
        });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new CustomerMailSendResponse(result.Outcome == CustomerMailOutcome.Queued ? "queued" : "automaticDisabled", result.MailId,
            result.Message));
    }

    private static List<CustomerMailRecipient>? Bcc(SendCustomerMailRequest request, string? email)
    {
        var list = (request.Bcc ?? []).Select(r => new CustomerMailRecipient(r.Address?.Trim() ?? string.Empty, r.Name)).ToList();
        if (request.CopyToMe && email is not null && !list.Any(r => string.Equals(r.Address, email, StringComparison.OrdinalIgnoreCase)))
        {
            list.Add(new CustomerMailRecipient(email, null));
        }

        return list.Count == 0 ? null : list;
    }

    private static ProblemHttpResult NotConfigured() =>
        TypedResults.Problem(statusCode: 409, title: "E-Mail nicht eingerichtet",
            detail: "Es ist kein E-Mail-Konto eingerichtet oder der Versand ist ausgeschaltet. Bitte unter System › E-Mail einrichten.",
            extensions: new Dictionary<string, object?> { ["code"] = "MAIL_NOT_CONFIGURED" });

    private static async Task<Results<Ok<List<CustomerMailHistoryItem>>, ProblemHttpResult>> BauakteMailsAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return MailEndpoints.NotFound();
        }

        return TypedResults.Ok(await HistoryAsync(db, db.Set<MailLogEntry>().Where(m => m.BauakteId == id), cancellationToken));
    }

    private static async Task<List<CustomerMailHistoryItem>> HistoryAsync(EstrichOneDbContext db, IQueryable<MailLogEntry> query,
        CancellationToken cancellationToken)
    {
        var entries = await query.AsNoTracking().OrderByDescending(m => m.CreatedAt).Take(200).ToListAsync(cancellationToken);
        var senders = entries.Select(e => e.SenderUserId).OfType<Guid>().Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(u => senders.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        return entries.Select(e => new CustomerMailHistoryItem(e.Id, e.CreatedAt, e.To, e.Cc, e.Subject, e.Status.ToString().ToLowerInvariant(), e.Attempts,
            e.SentAt, e.Error, e.AttachmentNames, e.SenderUserId is { } s ? names.GetValueOrDefault(s) : null,
            e.Status == MailStatus.Failed && e.Body.Length > 0, e.Category, e.AutomaticType is not null)).ToList();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> BauakteRetryAsync(
        Guid id, Guid mailId, IBauakteAccess access, EstrichOneDbContext db, TimeProvider clock, MailSignal signal, IAuditLog audit, ICurrentUser user,
        CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return MailEndpoints.NotFound();
        }

        var entry = await db.Set<MailLogEntry>().SingleOrDefaultAsync(m => m.Id == mailId && m.BauakteId == id, cancellationToken);
        if (entry is null)
        {
            return MailEndpoints.NotFound();
        }

        if (entry.Status != MailStatus.Failed || entry.Body.Length == 0)
        {
            return MailEndpoints.Invalid("Nur fehlgeschlagene E-Mails mit vorhandenem Inhalt können erneut gesendet werden.");
        }

        entry.Retry(clock.GetUtcNow());
        audit.Record("bauakte.mail_retry", user.UserId, "bauakte", id.ToString(), new Dictionary<string, string?>
        {
            ["mailId"] = entry.Id.ToString(), ["to"] = entry.To.Length > 500 ? entry.To[..500] : entry.To, ["subject"] = entry.Subject,
        });
        await db.SaveChangesAsync(cancellationToken);
        signal.Wake();
        return TypedResults.NoContent();
    }

    // ---------- Kunde ----------

    private static async Task<Contact?> ContactAsync(EstrichOneDbContext db, Guid id, CancellationToken cancellationToken) =>
        await db.Set<Contact>().AsNoTracking().Include(c => c.Persons).SingleOrDefaultAsync(c => c.Id == id && c.AnonymizedAt == null, cancellationToken);

    private static List<MailRecipientOption> ContactRecipients(Contact contact)
    {
        var list = new List<MailRecipientOption>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string name, string? address, string source, bool preselected)
        {
            if (!string.IsNullOrWhiteSpace(address) && seen.Add(address.Trim()))
            {
                list.Add(new MailRecipientOption(name, address.Trim(), source, preselected));
            }
        }

        Add(contact.Name, contact.Email, "Kunde", true);
        foreach (var email in contact.Emails)
        {
            Add(contact.Name, email.Address, email.Label is { Length: > 0 } l ? $"Kunde ({l})" : "Kunde", list.Count == 0);
        }

        foreach (var person in contact.Persons.OrderBy(p => p.Name, StringComparer.CurrentCulture))
        {
            Add(person.Name, person.Email, person.Function is { Length: > 0 } f ? $"Ansprechpartner ({f})" : "Ansprechpartner", false);
        }

        return list;
    }

    private static async Task<Results<Ok<CustomerMailCompose>, ProblemHttpResult>> ContactComposeAsync(
        Guid id, MailService mail, EstrichOneDbContext db, ICurrentUser user, MailSenderResolver senders,
        CancellationToken cancellationToken)
    {
        if (await ContactAsync(db, id, cancellationToken) is not { } contact)
        {
            return MailEndpoints.NotFound();
        }

        var values = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["anrede"] = contact.Kind == ContactKind.Person ? MailSalutation.For(contact.Salutation, contact.Title, contact.Name) : MailSalutation.Neutral,
            ["kunde"] = contact.Name, ["firma"] = await senders.CompanyNameAsync(cancellationToken), ["dokumente"] = string.Empty,
        };
        var (subject, body) = await mail.RenderAsync(MailTemplateKeys.CustomerContact, values, cancellationToken);
        var templates = new List<CustomerMailTemplateOption> { new(MailTemplateKeys.CustomerContact, "Nachricht", subject, body) };
        return TypedResults.Ok(await ComposeAsync(db, user, senders, ContactRecipients(contact), [], templates, MailTemplateKeys.CustomerContact,
            cancellationToken));
    }

    private static async Task<Results<Ok<CustomerMailPreview>, ProblemHttpResult>> ContactPreviewAsync(
        Guid id, CustomerMailPreviewRequest request, MailSignatureRenderer renderer, EstrichOneDbContext db, ICurrentUser user, CancellationToken cancellationToken)
    {
        if (await ContactAsync(db, id, cancellationToken) is null)
        {
            return MailEndpoints.NotFound();
        }

        return TypedResults.Ok(await PreviewAsync(request, [], renderer, db, user, cancellationToken));
    }

    private static async Task<Results<Ok<CustomerMailSendResponse>, ProblemHttpResult>> ContactSendAsync(
        Guid id, SendCustomerMailRequest request, ICustomerMailSender sender, EstrichOneDbContext db, ICurrentUser user, IAuditLog audit,
        CancellationToken cancellationToken)
    {
        if (await ContactAsync(db, id, cancellationToken) is null)
        {
            return MailEndpoints.NotFound();
        }

        if (!(await sender.GetAvailabilityAsync(cancellationToken)).Configured)
        {
            return NotConfigured();
        }

        if (request.Attachments is { Count: > 0 })
        {
            return MailEndpoints.Invalid("Anhänge sind nur beim Senden aus einer Bauakte möglich.");
        }

        return await SendAsync(request, [], null, id, sender, db, user, audit, $"contact:{id}", cancellationToken);
    }

    private static async Task<Results<Ok<List<CustomerMailHistoryItem>>, ProblemHttpResult>> ContactMailsAsync(
        Guid id, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (await ContactAsync(db, id, cancellationToken) is null)
        {
            return MailEndpoints.NotFound();
        }

        return TypedResults.Ok(await HistoryAsync(db, db.Set<MailLogEntry>().Where(m => m.ContactId == id), cancellationToken));
    }

    // ---------- Eigene Signatur ----------

    private static async Task<Ok<MyMailSignatureDto>> GetMySignatureAsync(EstrichOneDbContext db, ICurrentUser user, CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var own = await db.Set<MailUserSignature>().AsNoTracking().SingleOrDefaultAsync(s => s.UserId == user.UserId, cancellationToken);
        var companyText = account?.SignatureText ?? MailSignatureRenderer.DefaultText;
        var companyHtml = account?.SignatureHtml ?? MailSignatureRenderer.DefaultHtml;
        return TypedResults.Ok(new MyMailSignatureDto(account?.AllowUserSignatures != false, own is not null, own?.Text ?? companyText, own?.Html ?? companyHtml,
            companyText, companyHtml, MailSignatureRenderer.Placeholders.Select(p => new MailPlaceholderDto(p.Key, p.Description)).ToList()));
    }

    private static async Task<Results<Ok<MyMailSignatureDto>, ProblemHttpResult>> UpdateMySignatureAsync(UpdateMyMailSignatureRequest request,
        EstrichOneDbContext db, ICurrentUser user, IAuditLog audit, CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (account?.AllowUserSignatures == false)
        {
            return TypedResults.Problem(statusCode: 403, title: "Nicht erlaubt", detail: "Eigene Signaturen sind in den Einstellungen ausgeschaltet.",
                extensions: new Dictionary<string, object?> { ["code"] = "FORBIDDEN" });
        }

        if (request.Text is { Length: > 4000 } || request.Html is { Length: > 20_000 })
        {
            return MailEndpoints.Invalid("Die Signatur ist zu lang (Text bis 4 000, HTML bis 20 000 Zeichen).");
        }

        var own = await db.Set<MailUserSignature>().SingleOrDefaultAsync(s => s.UserId == user.UserId, cancellationToken);
        if (own is null)
        {
            own = MailUserSignature.Create(user.UserId);
            db.Add(own);
        }

        own.Update(request.Text, request.Html is null ? null : MailHtmlSanitizer.Clean(request.Html));
        audit.Record("mail.user_signature.changed", user.UserId, "user", user.UserId.ToString());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await GetMySignatureAsync(db, user, cancellationToken)).Value!);
    }

    private static async Task<Ok<MyMailSignatureDto>> ResetMySignatureAsync(EstrichOneDbContext db, ICurrentUser user, CancellationToken cancellationToken)
    {
        await db.Set<MailUserSignature>().Where(s => s.UserId == user.UserId).ExecuteDeleteAsync(cancellationToken);
        return await GetMySignatureAsync(db, user, cancellationToken);
    }

    private static async Task<Ok<MailSignaturePreview>> PreviewMySignatureAsync(MailSignaturePreviewRequest request, EstrichOneDbContext db,
        MailSignatureRenderer renderer, ICurrentUser user, CancellationToken cancellationToken)
    {
        var account = await db.Set<MailAccount>().AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var rendered = await renderer.RenderAsync(account, user.UserId, inlineLogo: false, cancellationToken,
            request.Text ?? MailSignatureRenderer.DefaultText, request.Html is null ? MailSignatureRenderer.DefaultHtml : MailHtmlSanitizer.Clean(request.Html),
            null, ignoreUserSignature: true);
        return TypedResults.Ok(new MailSignaturePreview(rendered?.Text ?? string.Empty, rendered?.Html ?? string.Empty));
    }
}

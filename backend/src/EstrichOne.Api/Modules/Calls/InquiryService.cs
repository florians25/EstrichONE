using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Portal;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Calls;

/// <param name="Values">Geprüfte Eingaben je Feldschlüssel (leere fehlen).</param>
internal sealed record InquirySubmission(Guid Id, IReadOnlyDictionary<string, string> Values, IReadOnlyList<PortalUpload> Files);

/// <param name="StatusToken">Link zum Kundenportal; null ohne Kundenportal.</param>
internal sealed record InquiryReceipt(string Number, string? StatusToken, bool MailQueued);

/// <summary>E-Mail an den Anfragenden bei neuem Stand: geht hinaus, noch nicht freigegeben oder hier nicht möglich.</summary>
public enum InquiryUpdateMails
{
    None,
    NotReleased,
    On,
}

/// <summary>
/// Anfragen aus Webformularen: anlegen, Betrieb und Kunde benachrichtigen, Kundenportal, Nachrichten. E-Mails an Kunden laufen über
/// <see cref="ICustomerMailSender"/>; die Eingangsbestätigung ist eine automatische E-Mail und damit ab Werk aus.
/// </summary>
internal sealed partial class InquiryService(
    EstrichOneDbContext db, INumberRanges numbers, IGeneratedDocuments documents, IMailService mail, ICustomerMailSender customerMail, INotifier notifier,
    ICompanyProfiles companies, IDataProtectionProvider protection, IOptions<EstrichOneOptions> options, TimeProvider clock, ILogger<InquiryService> logger)
{
    /// <summary>So lange bleibt das Kundenportal nach der letzten Änderung erreichbar.</summary>
    public static readonly TimeSpan StatusPageLifetime = TimeSpan.FromDays(180);

    private const int MaxSubmissionsPerFormAndHour = 120;
    private const int MaxSubmissionsPerAddressAndDay = 5;
    private const int MaxConfirmationsPerAddressAndDay = 3;
    private const int MaxCustomerMessagesPerDay = 20;
    public const int MaxFilesPerInquiry = 20;
    public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private IDataProtector Links => protection.CreateProtector("EstrichOne.Inquiries.Status.v1");

    /// <summary>Adresse für Links an Kunden (Formular, Kundenportal).</summary>
    public string BaseUrl(HttpRequest request) => PublicAddress.ResolvePortal(options.Value, request);

    /// <summary>Adresse für Links an das Büro.</summary>
    public string OfficeUrl(HttpRequest request) => PublicAddress.Resolve(options.Value, request);

    public Task<InquiryForm?> FindFormAsync(string key, CancellationToken cancellationToken) =>
        db.Set<InquiryForm>().AsNoTracking().SingleOrDefaultAsync(f => f.Key == key, cancellationToken);

    /// <summary>Zu viele Eingänge in der letzten Stunde (Schutz vor automatisierten Eingaben).</summary>
    public async Task<bool> IsFloodedAsync(Guid formId, CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow().AddHours(-1);
        return await db.Set<CallRecord>().IgnoreQueryFilters().CountAsync(c => c.FormId == formId && c.CalledAt > since, cancellationToken) >= MaxSubmissionsPerFormAndHour;
    }

    /// <summary>Gleiche Nachricht derselben Adresse binnen eines Tages (Nummer der vorhandenen Anfrage) oder zu viele Anfragen einer Adresse.</summary>
    public async Task<(string? Number, bool TooMany)> RepetitionAsync(Guid submissionId, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken)
    {
        if (Value(values, InquiryFieldKeys.Email) is not { } address)
        {
            return (null, false);
        }

        var since = clock.GetUtcNow().AddDays(-1);
        var recent = await db.Set<CallRecord>().IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.FormId != null && c.CallerEmail == address && c.CalledAt > since && c.Id != submissionId)
            .Select(c => new { c.Number, c.Notes, c.DeletedAt }).ToListAsync(cancellationToken);
        var message = Value(values, InquiryFieldKeys.Message);
        return (message is null ? null : recent.FirstOrDefault(c => c.DeletedAt is null && c.Notes == message)?.Number, recent.Count >= MaxSubmissionsPerAddressAndDay);
    }

    private static string? FullName(IReadOnlyDictionary<string, string> values)
    {
        var name = $"{Value(values, InquiryFieldKeys.FirstName)} {Value(values, InquiryFieldKeys.Name)}".Trim();
        return name.Length > 200 ? name[..200] : name;
    }

    public async Task<InquiryReceipt> SubmitAsync(InquiryForm form, InquirySubmission submission, string baseUrl, string officeUrl, CancellationToken cancellationToken)
    {
        // Zweimal gesendet (Doppelklick, Seite neu geladen): dieselbe Bestätigung zeigen, nichts doppelt anlegen.
        if (await ExistingAsync(submission.Id, cancellationToken) is { } existing)
        {
            return existing;
        }

        var now = clock.GetUtcNow();
        var v = submission.Values;
        var call = CallRecord.Create(submission.Id, CallKind.Inquiry, form.ResponsibleUserId, now);
        call.Update(new CallDetails(CallDirection.Inbound, CallSource.Website, CallPriority.Normal, FullName(v), Value(v, InquiryFieldKeys.Phone),
            Value(v, InquiryFieldKeys.Email), Value(v, InquiryFieldKeys.Company), null, null, Value(v, InquiryFieldKeys.Subject) ?? form.Title,
            Value(v, InquiryFieldKeys.Message), false, null, null, Number(Value(v, InquiryFieldKeys.Area)), Value(v, InquiryFieldKeys.ScreedType),
            Date(Value(v, InquiryFieldKeys.DesiredStart)), Value(v, InquiryFieldKeys.SiteStreet), Value(v, InquiryFieldKeys.SitePostalCode),
            Value(v, InquiryFieldKeys.SiteCity), null));
        call.FromForm(form.Id, form.Fields.Where(f => !InquiryFieldKeys.Standard.ContainsKey(f.Key) && v.ContainsKey(f.Key))
            .Select(f => new InquiryAnswer(f.Label, Display(f, v[f.Key]))));
        string? token = null;
        if (form.StatusPage)
        {
            token = InquiryTokens.New();
            call.OpenStatusPage(InquiryTokens.Hash(token), Links.Protect(token));
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            call.SetNumber(await numbers.NextAsync(NumberRangeKeys.Inquiry, cancellationToken));
            db.Add(call);
            db.Add(InquiryEntry.Create(call.Id, InquiryEntryKind.Received, $"Webformular „{form.Name}“", null, now));
            await StoreFilesAsync(call.Id, form.ResponsibleUserId ?? form.EditedByUserId, submission.Files, cancellationToken);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException) when (!cancellationToken.IsCancellationRequested)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                if (await ExistingAsync(submission.Id, cancellationToken) is { } parallel)
                {
                    return parallel;
                }

                throw;
            }
        }

        await NotifyOfficeAsync(call, form.NotifyEmails, $"Neue Anfrage {call.Number}", "Über das Webformular ist eine neue Anfrage eingegangen.", null,
            submission.Files, officeUrl, cancellationToken, form);
        var queued = form.ConfirmByMail && await ConfirmAsync(form, call, token, baseUrl, cancellationToken);
        return new InquiryReceipt(call.Number!, token, queued);
    }

    private async Task<InquiryReceipt?> ExistingAsync(Guid id, CancellationToken cancellationToken)
    {
        var call = await db.Set<CallRecord>().IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        return call is null ? null : new InquiryReceipt(call.Number ?? string.Empty, TokenOf(call), false);
    }

    private async Task StoreFilesAsync(Guid inquiryId, Guid ownerId, IReadOnlyList<PortalUpload> files, CancellationToken cancellationToken)
    {
        foreach (var file in files)
        {
            if (await documents.StoreLooseAttachmentAsync(ownerId, file.FileName, file.Content, cancellationToken) is { } fileId)
            {
                db.Add(new InquiryFile(inquiryId, fileId));
            }
        }
    }

    /// <summary>Dateien brauchen einen Benutzer: der Zuständige, sonst wer das Formular pflegt, sonst wer die Anfrage zuletzt bearbeitet hat.</summary>
    private async Task<Guid> FileOwnerAsync(CallRecord call, CancellationToken cancellationToken) =>
        call.HandledByUserId
        ?? await db.Set<InquiryForm>().IgnoreQueryFilters().Where(f => f.Id == call.FormId).Select(f => (Guid?)f.EditedByUserId).SingleOrDefaultAsync(cancellationToken)
        ?? await db.Set<InquiryEntry>().Where(e => e.InquiryId == call.Id && e.UserId != null).OrderByDescending(e => e.At).Select(e => e.UserId!.Value).FirstAsync(cancellationToken);

    /// <summary>Eingangsbestätigung. Enthält bewusst keine Eingaben: Über das Formular soll niemand fremde Texte verschicken können.</summary>
    private async Task<bool> ConfirmAsync(InquiryForm form, CallRecord call, string? token, string baseUrl, CancellationToken cancellationToken)
    {
        if (call.CallerEmail is not { } address)
        {
            return false;
        }

        var now = clock.GetUtcNow();
        var since = now.AddDays(-1);
        if (await db.Set<CallRecord>().IgnoreQueryFilters().CountAsync(c => c.FormId != null && c.CallerEmail == address && c.CalledAt > since, cancellationToken)
            > MaxConfirmationsPerAddressAndDay)
        {
            await LogMailAsync(call.Id, "Eingangsbestätigung nicht gesendet: zu viele Anfragen mit derselben Adresse an einem Tag.", null, cancellationToken);
            return false;
        }

        var company = await companies.GetDisplayNameAsync(cancellationToken);
        var text = form.ConfirmText ?? "vielen Dank für Ihre Anfrage. Wir haben sie erhalten und melden uns in Kürze bei Ihnen.";
        var result = await SendAsync(call, $"Ihre Anfrage {call.Number} bei {company}", $"Guten Tag,\n\n{text}", token, baseUrl,
            AutomaticMailTypes.Inquiries, form.ResponsibleUserId, cancellationToken);
        await LogMailAsync(call.Id, result.IsQueued ? "Eingangsbestätigung an den Kunden gesendet." : $"Eingangsbestätigung nicht gesendet: {result.Message}", null, cancellationToken);
        return result.IsQueued;
    }

    private Task<CustomerMailResult> SendAsync(CallRecord call, string subject, string text, string? token, string baseUrl, string? automaticType, Guid? senderUserId,
        CancellationToken cancellationToken, string? message = null)
    {
        var facts = new (string Label, string? Value)[]
        {
            ("Anfrage", call.Number), ("Betreff", call.Subject), ("Eingegangen", InquiryPages.When(call.CalledAt)), ("Stand", InquiryPages.StatusName(call.InquiryStatus)),
        };
        var body = new StringBuilder(text).Append(message is null ? string.Empty : $"\n\n{message}").Append("\n\n").AppendJoin('\n', facts.Where(f => !string.IsNullOrWhiteSpace(f.Value)).Select(f => $"{f.Label}: {f.Value}"));
        var html = new StringBuilder(CustomerMailHtml.FromText(text)).Append(message is null ? string.Empty : CustomerMailHtml.Rows([("Nachricht", null, message)])).Append(CustomerMailHtml.Facts(facts));
        if (token is not null)
        {
            var link = StatusUrl(baseUrl, token);
            body.Append("\n\nIm Kundenportal sehen Sie den aktuellen Stand und können uns schreiben:\n").Append(link);
            html.Append(CustomerMailHtml.FromText("Im Kundenportal sehen Sie den aktuellen Stand und können uns schreiben:")).Append(CustomerMailHtml.Button("Zum Kundenportal", link));
        }

        return customerMail.SendAsync(new CustomerMailMessage([new CustomerMailRecipient(call.CallerEmail!)], subject, body.ToString(), html.ToString(),
            ContactId: call.CustomerId, Category: CustomerMailCategories.Inquiry, 
            Trigger: automaticType is null ? CustomerMailTrigger.Manual : CustomerMailTrigger.Automatic, AutomaticType: automaticType, SenderUserId: senderUserId,
            Layout: new CustomerMailLayout(token is null ? null : "Der Link zum Kundenportal gilt nur für Ihre Anfrage. Bitte leiten Sie diese E-Mail nicht weiter.")), cancellationToken);
    }

    /// <summary>
    /// Bekommt der Anfragende bei einem neuen Stand eine E-Mail? Nur mit Adresse und nur, wenn die Anfrage aus einem Webformular kommt
    /// oder das Kundenportal eingeschaltet ist; am Telefon erfasste Anfragen lösen nichts aus.
    /// </summary>
    public async Task<InquiryUpdateMails> UpdateMailsAsync(CallRecord call, CancellationToken cancellationToken)
    {
        if (call.CallerEmail is null || (call.FormId is null && call.StatusTokenHash is null))
        {
            return InquiryUpdateMails.None;
        }

        var mails = await customerMail.GetAvailabilityAsync(cancellationToken);
        return !mails.Configured ? InquiryUpdateMails.None
            : mails.AutomaticEnabled && mails.AutomaticTypes.Contains(AutomaticMailTypes.InquiryUpdates) ? InquiryUpdateMails.On : InquiryUpdateMails.NotReleased;
    }

    /// <summary>E-Mail an den Anfragenden nach einem Wechsel des Stands; derselbe Stand höchstens einmal am Tag (Fehlklick, hin und zurück).</summary>
    public async Task NotifyCustomerAsync(CallRecord call, Guid userId, string baseUrl, CancellationToken cancellationToken)
    {
        if (call.InquiryStatus == InquiryStatus.Open || await UpdateMailsAsync(call, cancellationToken) != InquiryUpdateMails.On)
        {
            return;
        }

        var (_, headline, info) = InquiryPages.StatusText(call.InquiryStatus);
        var log = $"Kunde benachrichtigt: {headline}";
        var since = clock.GetUtcNow().AddDays(-1);
        if (await db.Set<InquiryEntry>().AnyAsync(e => e.InquiryId == call.Id && e.Kind == InquiryEntryKind.Mail && e.Text == log && e.At > since, cancellationToken))
        {
            return;
        }

        var company = await companies.GetDisplayNameAsync(cancellationToken);
        var result = await SendAsync(call, OneLine($"Ihre Anfrage {call.Number} bei {company}: {InquiryPages.StatusName(call.InquiryStatus)}"),
            $"Guten Tag,\n\n{headline}. {info}", TokenOf(call), baseUrl, AutomaticMailTypes.InquiryUpdates, userId, cancellationToken);
        await LogMailAsync(call.Id, result.IsQueued ? log : $"Kunde nicht benachrichtigt: {result.Message}", null, cancellationToken);
    }

    private async Task LogMailAsync(Guid inquiryId, string text, Guid? userId, CancellationToken cancellationToken)
    {
        db.Add(InquiryEntry.Create(inquiryId, InquiryEntryKind.Mail, text, userId, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>E-Mail an die Adressen des Betriebs und Benachrichtigung an den Zuständigen, falls es einen gibt; ein Fehler verhindert die Anfrage nie.</summary>
    private async Task NotifyOfficeAsync(CallRecord call, List<string> addresses, string subject, string intro, string? message, IReadOnlyList<PortalUpload> files,
        string baseUrl, CancellationToken cancellationToken, InquiryForm? form = null)
    {
        // Ohne Person und ohne Adresse (Formular gelöscht, Anfrage von Hand erfasst) bleibt die Adresse des Betriebs, damit nichts liegen bleibt.
        // Rückmeldungen des Kunden gehen immer auch als kurze E-Mail an den Betrieb.
        if ((call.HandledByUserId is null || message is not null) && addresses.Count == 0)
        {
            addresses = (await companies.GetProfileAsync(cancellationToken))?.Email is { } central && InquiryText.IsEmail(central) ? [central] : [];
        }

        await notifier.NotifyAsync(call.HandledByUserId is { } handler ? [handler] : [], new NotificationRequest(NotificationCategory.Work, subject,
            message is null ? "Eingang über das Webformular" : "Nachricht über das Kundenportal", $"/anfragen/{call.Id}", "inquiry", call.Id,
            Event: NotificationEvents.InquiryReceived), cancellationToken);

        // Was das Formular abfragt und der Kunde offen gelassen hat, steht als „keine Angabe“ da: So weiß das Büro, wonach es fragen muss.
        string? Asked(string key, string? value) => value ?? (form?.Fields.Any(f => f.Key == key) == true ? Missing : null);
        var place = string.Join(", ", new[] { call.SiteStreet, $"{call.SitePostalCode} {call.SiteCity}".Trim() }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var details = new List<(string Label, string? Value)>
        {
            ("Anfrage", call.Number), ("Eingegangen", InquiryPages.When(call.CalledAt)), ("Formular", form?.Name), ("Name", call.CallerName), ("Firma", Asked(InquiryFieldKeys.Company, call.Company)),
            ("Telefon", Asked(InquiryFieldKeys.Phone, call.CallerPhone)), ("E-Mail", Asked(InquiryFieldKeys.Email, call.CallerEmail)), ("Betreff", call.Subject),
            ("Baustelle", Asked(InquiryFieldKeys.SiteStreet, place.Length > 0 ? place : null)),
            ("Fläche", Asked(InquiryFieldKeys.Area, call.AreaSquareMeters is { } area ? $"{area.ToString("0.##", German)} m²" : null)),
            ("Estrich", Asked(InquiryFieldKeys.ScreedType, call.ScreedType)),
            ("Wunschtermin", Asked(InquiryFieldKeys.DesiredStart, call.DesiredStart?.ToString("dddd, dd.MM.yyyy", German))),
        };
        details.AddRange(call.Answers.Select(a => (a.Label, (string?)a.Value)));
        details.AddRange((form?.Fields ?? []).Where(f => !InquiryFieldKeys.Standard.ContainsKey(f.Key) && call.Answers.All(a => a.Label != f.Label))
            .Select(f => (f.Label, (string?)(f.Kind == InquiryFieldKind.Checkbox ? "Nein" : Missing))));
        details.Add(("Dateien", files.Count > 0 ? string.Join(", ", files.Select(f => f.FileName)) : message is null ? Asked(InquiryFieldKeys.Files, null) : null));
        if (message is not null)
        {
            // Kurz halten: Alle Angaben standen schon in der E-Mail zum Eingang.
            details.RemoveAll(d => d.Label is not ("Anfrage" or "Name" or "Telefon" or "E-Mail" or "Baustelle" or "Dateien"));
        }

        var lines = details.Select(d => Line(d.Label, d.Value)).ToList();
        var note = message ?? call.Notes;
        if (note is not null)
        {
            lines.Add($"\nNachricht:\n{note}");
        }

        // Anhänge mitschicken, solange sie in eine E-Mail passen; vollständig stehen sie immer in EstrichONE.
        var attachments = files.Sum(f => (long)f.Content.Length) <= 8 * 1024 * 1024
            ? files.Select(f => new MailAttachment(f.FileName, ContentType(f.Content), f.Content)).ToList()
            : null;
        if (files.Count > 0)
        {
            lines.Add(attachments is null ? $"\n{TooLarge(files.Count)}" : null);
        }

        var text = $"{intro}\n\n{string.Join('\n', lines.OfType<string>())}\n\nIn EstrichONE bearbeiten:\n{baseUrl}/anfragen/{call.Id}";
        var html = OfficeHtml(intro, details, note, attachments is null ? TooLarge(files.Count) : null, $"{baseUrl}/anfragen/{call.Id}");
        foreach (var address in addresses)
        {
            try
            {
                await mail.QueueAsync(new MailRequest(address, OneLine($"{subject}: {call.CallerName}"), text, "inquiry.received", $"inquiry:{call.Id}", attachments,
                    ReplyTo: call.CallerEmail, HtmlBody: html), cancellationToken);
            }
            catch (ArgumentException exception)
            {
                LogOfficeMailFailed(logger, exception.Message);
            }
        }
    }

    private const string Missing = "keine Angabe";

    private static string TooLarge(int count) => $"{count} Dateien sind für die E-Mail zu groß und liegen in EstrichONE.";

    /// <summary>Angaben zeilenweise, damit das Büro die Anfrage in der Mail auf einen Blick erfasst. Alle Eingaben sind maskiert.</summary>
    private static string OfficeHtml(string intro, IReadOnlyList<(string Label, string? Value)> details, string? note, string? hint, string link) =>
        "<div style=\"max-width:600px;font-family:Arial,Helvetica,sans-serif;font-size:14px;line-height:1.5;color:#32363a\">" + CustomerMailHtml.FromText(intro) + CustomerMailHtml.Facts(details) + (note is null ? string.Empty : CustomerMailHtml.Rows([("Nachricht", null, note)]))
            + (hint is null ? string.Empty : CustomerMailHtml.FromText(hint)) + CustomerMailHtml.Button("In EstrichONE öffnen", link) + "</div>";

    // Kundenportal

    public static string StatusUrl(string baseUrl, string token) => $"{baseUrl}/anfrage/{token}";

    /// <summary>Token des bestehenden Links; null ohne Kundenportal oder wenn der Schlüssel des Servers gewechselt hat.</summary>
    public string? TokenOf(CallRecord call)
    {
        if (call.StatusTokenProtected is not { } stored)
        {
            return null;
        }

        try
        {
            return Links.Unprotect(stored);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>Kundenportal einschalten bzw. bestehenden Link liefern; der Aufrufer speichert.</summary>
    public string OpenStatusPage(CallRecord call)
    {
        if (TokenOf(call) is { } current)
        {
            return current;
        }

        var token = InquiryTokens.New();
        call.OpenStatusPage(InquiryTokens.Hash(token), Links.Protect(token));
        return token;
    }

    public async Task<CallRecord?> ResolveAsync(string token, CancellationToken cancellationToken)
    {
        if (!InquiryTokens.LooksValid(token))
        {
            return null;
        }

        var hash = InquiryTokens.Hash(token);
        var since = clock.GetUtcNow() - StatusPageLifetime;
        return await db.Set<CallRecord>().SingleOrDefaultAsync(c => c.StatusTokenHash == hash && c.UpdatedAt > since, cancellationToken);
    }

    public Task<List<InquiryEntry>> PublicEntriesAsync(Guid inquiryId, CancellationToken cancellationToken) =>
        db.Set<InquiryEntry>().AsNoTracking().Where(e => e.InquiryId == inquiryId
                && (e.Kind == InquiryEntryKind.MessageToCustomer || e.Kind == InquiryEntryKind.CustomerMessage))
            .OrderBy(e => e.At).ToListAsync(cancellationToken);

    /// <summary>Namen der Dateien, die der Kunde geschickt hat (nur Namen; der Abruf bleibt dem Büro vorbehalten).</summary>
    public async Task<IReadOnlyList<string>> PublicFileNamesAsync(Guid inquiryId, IStoredFiles storedFiles, CancellationToken cancellationToken)
    {
        var ids = await db.Set<InquiryFile>().AsNoTracking().Where(f => f.InquiryId == inquiryId).Select(f => f.FileId).ToListAsync(cancellationToken);
        return (await storedFiles.FindAsync(ids, cancellationToken)).Values.OrderBy(f => f.Id).Select(f => f.OriginalName).ToList();
    }

    /// <summary>Nachricht des Kunden; liefert einen Satz, wenn sie nicht angenommen wird.</summary>
    public async Task<string?> CustomerMessageAsync(CallRecord call, string text, IReadOnlyList<PortalUpload> files, string officeUrl, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var entries = db.Set<InquiryEntry>().Where(e => e.InquiryId == call.Id && e.Kind == InquiryEntryKind.CustomerMessage);
        if (await entries.CountAsync(e => e.At > now.AddDays(-1), cancellationToken) >= MaxCustomerMessagesPerDay)
        {
            return "Heute sind bereits viele Nachrichten eingegangen. Bitte rufen Sie uns an.";
        }

        if (files.Count > 0 && await db.Set<InquiryFile>().CountAsync(f => f.InquiryId == call.Id, cancellationToken) + files.Count > MaxFilesPerInquiry)
        {
            return $"Zu dieser Anfrage sind höchstens {MaxFilesPerInquiry} Dateien möglich.";
        }

        // Dieselbe Nachricht noch einmal (Seite neu geladen): nicht doppelt speichern.
        var last = await entries.OrderByDescending(e => e.At).FirstOrDefaultAsync(cancellationToken);
        if (files.Count == 0 && last is not null && last.Text == text.Trim() && last.At > now.AddMinutes(-10))
        {
            return null;
        }

        db.Add(InquiryEntry.Create(call.Id, InquiryEntryKind.CustomerMessage, text, null, now));
        call.SetAwaitingReply(true);
        if (files.Count > 0)
        {
            await StoreFilesAsync(call.Id, await FileOwnerAsync(call, cancellationToken), files, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        var addresses = call.FormId is { } formId
            ? await db.Set<InquiryForm>().IgnoreQueryFilters().AsNoTracking().Where(f => f.Id == formId).Select(f => f.NotifyEmails).SingleOrDefaultAsync(cancellationToken) ?? []
            : [];
        await NotifyOfficeAsync(call, addresses, $"Nachricht zur Anfrage {call.Number}", "Der Kunde hat über das Kundenportal geschrieben.", text, files, officeUrl, cancellationToken);
        return null;
    }

    // Büro

    /// <summary>Nachricht an den Kunden: steht im Kundenportal und geht auf Wunsch als E-Mail hinaus (von Hand ausgelöst).</summary>
    public async Task<CustomerMailResult?> MessageAsync(CallRecord call, string text, bool byMail, Guid userId, string baseUrl, CancellationToken cancellationToken)
    {
        var token = TokenOf(call);
        CustomerMailResult? result = null;
        // Wer antwortet, bearbeitet die Anfrage: Der Stand folgt ohne eigene E-Mail und steht schon in der Nachricht richtig.
        var started = call.InquiryStatus == InquiryStatus.Open;
        if (started)
        {
            call.SetStatus(InquiryStatus.InProgress);
        }

        if (byMail)
        {
            result = await SendAsync(call, $"Neue Nachricht zu Ihrer Anfrage {call.Number}", $"Guten Tag,\n\nes gibt eine neue Nachricht zu Ihrer Anfrage {call.Number}:", token, baseUrl, null, userId,
                cancellationToken, text.Trim());
            if (!result.IsQueued)
            {
                if (started)
                {
                    call.SetStatus(InquiryStatus.Open);
                }

                return result;
            }
        }

        if (started)
        {
            Record(call.Id, InquiryEntryKind.StatusChanged, null, userId, InquiryStatus.InProgress);
        }

        db.Add(InquiryEntry.Create(call.Id, InquiryEntryKind.MessageToCustomer, text, userId, clock.GetUtcNow()));
        call.SetAwaitingReply(false);
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<string?> ColorAsync(Guid? formId, CancellationToken cancellationToken) => formId is not { } id ? null
        : await db.Set<InquiryForm>().IgnoreQueryFilters().AsNoTracking().Where(f => f.Id == id).Select(f => f.Color).SingleOrDefaultAsync(cancellationToken);

    public void Record(Guid inquiryId, InquiryEntryKind kind, string? text, Guid? userId, InquiryStatus? status = null) =>
        db.Add(InquiryEntry.Create(inquiryId, kind, text, userId, clock.GetUtcNow(), status));

    // Eingaben

    /// <summary>Prüft eine Eingabe; liefert den bereinigten Wert oder einen Satz für den Kunden.</summary>
    public static (string? Value, string? Error) Check(InquiryFormField field, string? raw)
    {
        var value = Clean(raw, field.Kind == InquiryFieldKind.Textarea);
        if (field.Kind == InquiryFieldKind.Checkbox)
        {
            value = value.Length > 0 ? "ja" : string.Empty;
        }

        if (value.Length == 0)
        {
            return (null, field.Required ? field.Kind switch
            {
                InquiryFieldKind.Checkbox => "Bitte bestätigen.",
                InquiryFieldKind.Select => "Bitte auswählen.",
                _ => "Bitte ausfüllen.",
            } : null);
        }

        var max = InquiryFieldKeys.Standard.TryGetValue(field.Key, out var standard) ? standard.MaxLength : field.Kind == InquiryFieldKind.Textarea ? 3000 : 500;
        if (value.Length > max)
        {
            return (value, $"Höchstens {max.ToString(German)} Zeichen.");
        }

        return field.Kind switch
        {
            InquiryFieldKind.Email when !InquiryText.IsEmail(value) => (value, "Bitte eine gültige E-Mail-Adresse angeben."),
            InquiryFieldKind.Phone when value.Count(char.IsAsciiDigit) < 5 => (value, "Bitte eine vollständige Telefonnummer angeben."),
            InquiryFieldKind.Number when Number(value) is not (>= 0 and <= 100_000) => (value, "Bitte eine Zahl angeben, zum Beispiel 120,5."),
            InquiryFieldKind.Date when Date(value) is not { Year: >= 2000 and <= 2100 } => (value, "Bitte ein gültiges Datum angeben."),
            InquiryFieldKind.Select when field.Options?.Contains(value) != true => (null, "Bitte auswählen."),
            _ => (value, null),
        };
    }

    public static decimal? Number(string? value)
    {
        if (value is null)
        {
            return null;
        }

        // Deutsche Schreibweise zuerst; „120.5“ mit einem Punkt vor ein oder zwei Stellen meint ein Komma.
        var text = value.Replace(" ", string.Empty, StringComparison.Ordinal);
        var dot = text.LastIndexOf('.');
        if (dot >= 0 && !text.Contains(',', StringComparison.Ordinal) && text.Length - dot - 1 != 3)
        {
            text = text.Replace('.', ',');
        }

        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, German, out var number) ? Math.Round(number, 2) : null;
    }

    private static DateOnly? Date(string? value) =>
        DateOnly.TryParseExact(value, ["yyyy-MM-dd", "d.M.yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static string Display(InquiryFormField field, string value) => field.Kind switch
    {
        InquiryFieldKind.Date => Date(value)?.ToString("dd.MM.yyyy", German) ?? value,
        InquiryFieldKind.Checkbox => "Ja",
        _ => value,
    };

    private static string? Value(IReadOnlyDictionary<string, string> values, string key) => values.TryGetValue(key, out var value) ? value : null;

    public static string Clean(string? raw, bool lines)
    {
        var text = (raw ?? string.Empty).ReplaceLineEndings("\n");
        return new string(text.Where(c => !char.IsControl(c) || (lines && c == '\n')).ToArray()).Trim();
    }

    private static string? Line(string label, string? value) => string.IsNullOrWhiteSpace(value) ? null : $"{label}: {value}";

    private static string OneLine(string text) => new(text.Where(c => !char.IsControl(c)).ToArray());

    private static string ContentType(byte[] content) => Documentation.Exports.ContentSniffer.Detect(content) ?? "application/octet-stream";

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-Mail zur Anfrage an den Betrieb nicht eingereiht: {Reason}")]
    private static partial void LogOfficeMailFailed(ILogger logger, string reason);
}

/// <summary>Dateien von Anfragen sieht, wer Anfragen lesen darf.</summary>
internal sealed class InquiryFileGrant(EstrichOneDbContext db, Access.Exports.IUserPermissions permissions) : IFileReadGrant
{
    public async Task<bool> CanReadAsync(Guid fileId, CancellationToken cancellationToken) =>
        await permissions.HasAsync(Access.Exports.Permissions.ContactsRead, cancellationToken)
        && await db.Set<InquiryFile>().AnyAsync(f => f.FileId == fileId && db.Set<CallRecord>().Any(c => c.Id == f.InquiryId), cancellationToken);
}

using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Calls;

public sealed record CallResponse(
    Guid Id, CallKind Kind, CallDirection Direction, CallSource Source, CallPriority Priority, string? CallerName, string? CallerPhone,
    string? CallerEmail, string? Company, Guid? CustomerId, string? CustomerName, Guid? BauakteId, string? BauakteLabel, string? Subject,
    string? Notes, bool FollowUp, DateOnly? DueDate, string? NextStep, InquiryStatus InquiryStatus, decimal? AreaSquareMeters, string? ScreedType,
    DateOnly? DesiredStart, string? SiteStreet, string? SitePostalCode, string? SiteCity, Guid? ConvertedBauakteId, string? ConvertedBauakteNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? HandledByUserId, string? HandledByName, DateTimeOffset CalledAt, DateTimeOffset UpdatedAt, long Version, string? Number = null, Guid? FormId = null, string? FormName = null, bool AwaitingReply = false);

public sealed record SaveCallRequest(
    [property: Required] Guid Id,
    CallKind Kind,
    CallDirection Direction = CallDirection.Inbound,
    CallSource Source = CallSource.Phone,
    CallPriority Priority = CallPriority.Normal,
    [property: MaxLength(200)] string? CallerName = null,
    [property: MaxLength(80)] string? CallerPhone = null,
    [property: MaxLength(320)] string? CallerEmail = null,
    [property: MaxLength(200)] string? Company = null,
    Guid? CustomerId = null,
    Guid? BauakteId = null,
    [property: MaxLength(300)] string? Subject = null,
    [property: MaxLength(10_000)] string? Notes = null,
    bool FollowUp = false,
    DateOnly? DueDate = null,
    [property: MaxLength(300)] string? NextStep = null,
    [property: Range(0, 100_000)] decimal? AreaSquareMeters = null,
    [property: MaxLength(100)] string? ScreedType = null,
    DateOnly? DesiredStart = null,
    [property: MaxLength(200)] string? SiteStreet = null,
    [property: MaxLength(10)] string? SitePostalCode = null,
    [property: MaxLength(100)] string? SiteCity = null,
    DateTimeOffset? CalledAt = null)
{
    internal CallDetails ToDetails() => new(Direction, Source, Priority, CallerName, CallerPhone, CallerEmail, Company, CustomerId, BauakteId,
        Subject, Notes, FollowUp, DueDate, NextStep, AreaSquareMeters, ScreedType, DesiredStart, SiteStreet, SitePostalCode, SiteCity, CalledAt);
}

/// <param name="NotifyCustomer">Anfragenden per E-Mail informieren, sofern freigegeben (System, E-Mail, Automatische E-Mails).</param>
public sealed record SetInquiryStatusRequest(InquiryStatus Status, bool NotifyCustomer = true);

/// <param name="Title">Bauvorhaben; leer = aus Betreff, Firma oder Name der Anfrage.</param>
/// <param name="CreateCustomer">Ohne verknüpften Kunden einen Kunden aus Name/Firma der Anfrage anlegen.</param>
/// <param name="CustomerId">Vorhandener Kunde statt des verknüpften bzw. neuen.</param>
/// <param name="Status">Beginn als Anfrage (noch kein Auftrag) oder geplant (Standard).</param>
/// <param name="CopyFiles">Dateien der Anfrage in die Bauakte übernehmen.</param>
/// <param name="NotifyCustomer">Anfragenden per E-Mail informieren, sofern freigegeben.</param>
/// <param name="CallerName">Beim Umwandeln ergänzt, wenn die Angabe in der Anfrage fehlt; ebenso Telefon, E-Mail, Fläche, Estrich und Wunschtermin.</param>
/// <param name="SiteAddressForCustomer">Die Baustelle ist zugleich die Anschrift eines neu angelegten Kunden.</param>
/// <param name="ProjectType">Projektart (Schlüssel der Werteliste „projectType“); leer: aus dem Webformular der Anfrage.</param>
public sealed record ConvertInquiryRequest([property: MaxLength(200)] string? Title = null, bool CreateCustomer = true, Guid? CustomerId = null,
    [property: MaxLength(200)] string? SiteStreet = null, [property: MaxLength(10)] string? SitePostalCode = null, [property: MaxLength(100)] string? SiteCity = null,
    BauakteStatus Status = BauakteStatus.Planned, bool CopyFiles = true, bool NotifyCustomer = true, [property: MaxLength(200)] string? CallerName = null,
    [property: MaxLength(50)] string? Phone = null, [property: MaxLength(254)] string? Email = null, [property: Range(0, 1000000)] decimal? AreaSquareMeters = null,
    [property: MaxLength(100)] string? ScreedType = null, DateOnly? DesiredStart = null, bool SiteAddressForCustomer = false,
    [property: MaxLength(40)] string? ProjectType = null);

/// <param name="FilesCopied">Übernommene Dateien.</param>
/// <param name="FilesFailed">Dateien, die zurzeit nicht lesbar waren und in der Anfrage bleiben.</param>
public sealed record ConvertInquiryResponse(CallResponse Inquiry, Guid BauakteId, string? BauakteNumber, int FilesCopied = 0, int FilesFailed = 0);

/// <summary>Anrufe und Anfragen (Büro). Lesen mit „Kontakte lesen“, Erfassen mit „Kontakte bearbeiten“.</summary>
internal static class CallEndpoints
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly System.Globalization.CultureInfo German = System.Globalization.CultureInfo.GetCultureInfo("de-DE");

    public static void Map(IEndpointRouteBuilder api)
    {
        var calls = api.MapGroup("/calls").WithTags("Anrufe und Anfragen").RequireModule(AppModules.Calls);
        calls.MapGet("/", ListAsync).WithName("ListCalls")
            .WithSummary("Anrufe oder Anfragen, neueste zuerst; due=true nur fällige Wiedervorlagen")
            .RequirePermission(Permissions.ContactsRead);
        calls.MapGet("/{id:guid}", GetAsync).WithName("GetCall").ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.ContactsRead);
        calls.MapPut("/{id:guid}", SaveAsync).WithName("SaveCall").WithSummary("Anruf oder Anfrage anlegen bzw. ändern")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.ContactsEdit);
        calls.MapPost("/{id:guid}/status", SetStatusAsync).WithName("SetInquiryStatus")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).RequirePermission(Permissions.ContactsEdit);
        calls.MapPost("/{id:guid}/follow-up-done", FollowUpDoneAsync).WithName("CompleteFollowUp")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.ContactsEdit);
        calls.MapPost("/{id:guid}/convert", ConvertAsync).WithName("ConvertInquiry")
            .WithSummary("Anfrage in eine Bauakte umwandeln (legt bei Bedarf den Kunden an)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(Permissions.ContactsEdit).RequirePermission(Permissions.BauaktenCreate);
        calls.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteCall").ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.ContactsEdit);
    }

    private static async Task<Ok<List<CallResponse>>> ListAsync(
        EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken,
        [FromQuery] string? kind = null, [FromQuery] string? status = null, [FromQuery] bool due = false, [FromQuery] bool open = false,
        [FromQuery] Guid? customerId = null, [FromQuery] Guid? bauakteId = null, [FromQuery] string? search = null, [FromQuery] int? limit = null,
        [FromQuery] Guid? handledBy = null, [FromQuery] Guid? formId = null)
    {
        var query = db.Set<CallRecord>().AsNoTracking();
        if (Enum.TryParse<CallKind>(kind, ignoreCase: true, out var k))
        {
            query = query.Where(c => c.Kind == k);
        }

        if (Enum.TryParse<InquiryStatus>(status?.Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true, out var s))
        {
            query = query.Where(c => c.InquiryStatus == s);
        }

        if (open)
        {
            query = query.Where(c => c.InquiryStatus == InquiryStatus.Open || c.InquiryStatus == InquiryStatus.InProgress);
        }

        if (due)
        {
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Berlin).DateTime);
            query = query.Where(c => c.FollowUp && (c.DueDate == null || c.DueDate <= today));
        }

        if (customerId is { } customer)
        {
            query = query.Where(c => c.CustomerId == customer);
        }

        if (bauakteId is { } bauakte)
        {
            query = query.Where(c => c.BauakteId == bauakte || c.ConvertedBauakteId == bauakte);
        }

        if (handledBy is { } user)
        {
            query = query.Where(c => c.HandledByUserId == user);
        }

        if (formId is { } form)
        {
            query = query.Where(c => c.FormId == form);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(c => (c.Number != null && EF.Functions.ILike(c.Number, pattern))
                || (c.CallerName != null && EF.Functions.ILike(c.CallerName, pattern))
                || (c.Company != null && EF.Functions.ILike(c.Company, pattern))
                || (c.CallerEmail != null && EF.Functions.ILike(c.CallerEmail, pattern))
                || (c.SiteCity != null && EF.Functions.ILike(c.SiteCity, pattern))
                || (c.CallerPhone != null && EF.Functions.ILike(c.CallerPhone, pattern))
                || (c.Subject != null && EF.Functions.ILike(c.Subject, pattern))
                || (c.Notes != null && EF.Functions.ILike(c.Notes, pattern)));
        }

        var rows = await query.OrderByDescending(c => c.CalledAt).Take(Math.Clamp(limit ?? 200, 1, 500)).ToListAsync(cancellationToken);
        return TypedResults.Ok(await ToResponsesAsync(db, rows, cancellationToken));
    }

    private static async Task<Results<Ok<CallResponse>, ProblemHttpResult>> GetAsync(Guid id, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var call = await db.Set<CallRecord>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        return call is null ? NotFound() : TypedResults.Ok((await ToResponsesAsync(db, [call], cancellationToken))[0]);
    }

    private static async Task<Results<Ok<CallResponse>, ProblemHttpResult>> SaveAsync(
        Guid id, SaveCallRequest request, EstrichOneDbContext db, ICurrentUser currentUser, IBauakteAccess access, TimeProvider clock,
        INumberRanges numberRanges, CancellationToken cancellationToken)
    {
        if (request.Id != id)
        {
            return Validation("Die ID passt nicht zur Adresse.");
        }

        // Bisherige Zuordnung bleibt erlaubt; neu zuordnen nur aktive Kunden.
        var currentCustomer = await db.Set<CallRecord>().AsNoTracking().Where(c => c.Id == id).Select(c => c.CustomerId).SingleOrDefaultAsync(cancellationToken);
        if (await CustomerAssignment.CheckAsync(db, request.CustomerId, currentCustomer, cancellationToken) is { } refused)
        {
            return Validation(refused.Message, refused.Code);
        }

        if (request.BauakteId is { } bauakteId && !await access.CanReadAsync(bauakteId, cancellationToken))
        {
            return Validation("Die Bauakte existiert nicht.");
        }

        var call = await db.Set<CallRecord>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (call is null)
        {
            call = CallRecord.Create(id, request.Kind, currentUser.UserId, request.CalledAt ?? clock.GetUtcNow());
            if (call.Kind == CallKind.Inquiry)
            {
                call.SetNumber(await numberRanges.NextAsync(NumberRangeKeys.Inquiry, cancellationToken));
            }

            db.Add(call);
            if (call.Kind == CallKind.Inquiry)
            {
                db.Add(InquiryEntry.Create(call.Id, InquiryEntryKind.Received, null, currentUser.UserId, clock.GetUtcNow()));
            }
        }
        else if (call.Kind != request.Kind)
        {
            return Validation("Ein Anruf kann nicht nachträglich in eine Anfrage umgewandelt werden. Bitte eine neue Anfrage anlegen.");
        }

        try
        {
            call.Update(request.ToDetails());
        }
        catch (ArgumentException exception)
        {
            return Validation(exception.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await ToResponsesAsync(db, [call], cancellationToken))[0]);
    }

    private static async Task<Results<Ok<CallResponse>, ProblemHttpResult>> SetStatusAsync(
        Guid id, SetInquiryStatusRequest request, EstrichOneDbContext db, ICurrentUser currentUser, InquiryService inquiries, HttpRequest http, CancellationToken cancellationToken)
    {
        var call = await db.Set<CallRecord>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (call is null)
        {
            return NotFound();
        }

        if (request.Status == InquiryStatus.Converted)
        {
            return Conflict("Zur Bauakte wird eine Anfrage über „In Bauakte umwandeln“.");
        }

        var changed = call.InquiryStatus != request.Status;
        try
        {
            call.SetStatus(request.Status);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }

        if (changed)
        {
            inquiries.Record(call.Id, InquiryEntryKind.StatusChanged, null, currentUser.UserId, request.Status);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (changed && request.NotifyCustomer)
        {
            await inquiries.NotifyCustomerAsync(call, currentUser.UserId, inquiries.BaseUrl(http), cancellationToken);
        }

        return TypedResults.Ok((await ToResponsesAsync(db, [call], cancellationToken))[0]);
    }

    private static async Task<Results<Ok<CallResponse>, ProblemHttpResult>> FollowUpDoneAsync(Guid id, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var call = await db.Set<CallRecord>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (call is null)
        {
            return NotFound();
        }

        call.CompleteFollowUp();
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await ToResponsesAsync(db, [call], cancellationToken))[0]);
    }

    private static async Task<Results<Ok<ConvertInquiryResponse>, ProblemHttpResult>> ConvertAsync(
        Guid id, ConvertInquiryRequest request, EstrichOneDbContext db, IBauakteFactory bauakten, ICustomerNumbers numbers, ICustomerSyncDefault syncDefault,
        ICurrentUser currentUser, InquiryService inquiries, IGeneratedDocuments documents, IValueLists valueLists, IFormSchemas forms, HttpRequest http, CancellationToken cancellationToken)
    {
        var call = await db.Set<CallRecord>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (call is null || call.Kind != CallKind.Inquiry)
        {
            return NotFound();
        }

        if (call.InquiryStatus == InquiryStatus.Converted)
        {
            return Conflict("Die Anfrage ist bereits eine Bauakte.");
        }

        if (request.Status is not (BauakteStatus.Planned or BauakteStatus.Inquiry))
        {
            return Validation("Eine neue Bauakte beginnt als Anfrage oder geplant.");
        }

        if (await CustomerAssignment.CheckAsync(db, request.CustomerId ?? call.CustomerId, null, cancellationToken) is { } refused)
        {
            return Validation(refused.Message, refused.Code);
        }

        if (Blank(request.Email) is { } added && !InquiryText.IsEmail(added))
        {
            return Validation("Bitte eine gültige E-Mail-Adresse angeben.");
        }

        if (Blank(request.ProjectType) is { } projectType && !await valueLists.ContainsAsync(ValueLists.ProjectType, projectType, cancellationToken))
        {
            return Validation("Diese Projektart gibt es nicht in den Stammdaten.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Ergänzte Angaben gehören auch in die Anfrage; was der Kunde selbst angegeben hat, bleibt unverändert.
        call.Update(new CallDetails(call.Direction, call.Source, call.Priority, call.CallerName ?? Blank(request.CallerName), call.CallerPhone ?? Blank(request.Phone),
            call.CallerEmail ?? Blank(request.Email), call.Company, call.CustomerId, null, call.Subject, call.Notes, call.FollowUp, call.DueDate, call.NextStep,
            call.AreaSquareMeters ?? request.AreaSquareMeters, call.ScreedType ?? Blank(request.ScreedType), call.DesiredStart ?? request.DesiredStart,
            call.SiteStreet ?? Blank(request.SiteStreet), call.SitePostalCode ?? Blank(request.SitePostalCode), call.SiteCity ?? Blank(request.SiteCity), null));
        var (street, postalCode, city) = (Blank(request.SiteStreet) ?? call.SiteStreet, Blank(request.SitePostalCode) ?? call.SitePostalCode, Blank(request.SiteCity) ?? call.SiteCity);
        var customerId = request.CustomerId ?? call.CustomerId;
        if (customerId is null && request.CreateCustomer && (call.Company ?? call.CallerName) is { } customerName)
        {
            var contact = Contact.Create(Guid.CreateVersion7(), call.Company is null ? ContactKind.Person : ContactKind.Company, customerName);
            contact.Update(contact.Kind, customerName, null, request.SiteAddressForCustomer ? street : null, request.SiteAddressForCustomer ? postalCode : null,
                request.SiteAddressForCustomer ? city : null, call.CallerPhone, call.CallerEmail,
                call.Company is not null && call.CallerName is not null ? $"Ansprechpartner: {call.CallerName}" : null);
            contact.SetLexwareSync(await syncDefault.NewCustomersAsync(cancellationToken));
            try
            {
                await numbers.AssignIfMissingAsync(contact, cancellationToken);
            }
            catch (CustomerNumbersExhaustedException exhausted)
            {
                return exhausted.ToProblem();
            }

            db.Add(contact);
            await db.SaveChangesAsync(cancellationToken);
            customerId = contact.Id;
        }

        var title = new[] { request.Title, call.Subject, call.Company, call.CallerName }.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))!.Trim();
        // Bekannte Angaben direkt in die Felder der Bauakte, der Rest als Text in die Bemerkungen (nichts doppelt).
        var known = InquiryProject.From(call, Blank(request.ProjectType), await forms.FieldsAsync(FormSchemaKeys.Bauakte, cancellationToken),
            await valueLists.GetAllAsync(cancellationToken));
        var description = string.Join(Environment.NewLine, new[]
        {
            call.Notes,
            call.ScreedType is { } screed && !known.ScreedTaken ? $"Estrich laut Anfrage: {screed}" : null,
        }.Concat(known.Rest.Select(a => $"{a.Label}: {a.Value}")).Where(s => !string.IsNullOrWhiteSpace(s)));
        if (description.Length > MaxDescription)
        {
            var hint = $"{Environment.NewLine}Gekürzt, vollständiger Text in der Anfrage.";
            description = description[..(MaxDescription - hint.Length)].TrimEnd() + hint;
        }

        var created = await bauakten.CreateAsync(Guid.CreateVersion7(), title, street, postalCode, city,
            string.IsNullOrWhiteSpace(description) ? null : description, customerId, request.Status,
            OriginOf(call), known.Project, new SiteContact(call.CallerName, call.CallerPhone, call.CallerEmail), cancellationToken);
        if (created is not { } bauakte)
        {
            return Validation("Die Bauakte konnte nicht angelegt werden.");
        }

        if (call.CustomerId != customerId && customerId is not null)
        {
            call.Update(new CallDetails(call.Direction, call.Source, call.Priority, call.CallerName, call.CallerPhone, call.CallerEmail, call.Company,
                customerId, null, call.Subject, call.Notes, call.FollowUp, call.DueDate, call.NextStep, call.AreaSquareMeters, call.ScreedType,
                call.DesiredStart, call.SiteStreet, call.SitePostalCode, call.SiteCity, null));
        }

        call.MarkConverted(bauakte.Id);
        call.CompleteFollowUp();
        inquiries.Record(call.Id, InquiryEntryKind.Converted, bauakte.Number, currentUser.UserId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // Erst nach dem Anlegen: Eine Datei, die gerade nicht lesbar ist, verhindert die Bauakte nicht.
        var (copied, failed) = (0, 0);
        if (request.CopyFiles)
        {
            foreach (var fileId in await db.Set<InquiryFile>().Where(f => f.InquiryId == call.Id).Select(f => f.FileId).ToListAsync(cancellationToken))
            {
                if (await documents.CopyLooseToBauakteAsync(fileId, bauakte.Id, currentUser.UserId, $"Aus Anfrage {call.Number}", cancellationToken))
                {
                    copied++;
                }
                else
                {
                    failed++;
                }
            }
        }

        if (request.NotifyCustomer)
        {
            await inquiries.NotifyCustomerAsync(call, currentUser.UserId, inquiries.BaseUrl(http), cancellationToken);
        }

        return TypedResults.Ok(new ConvertInquiryResponse((await ToResponsesAsync(db, [call], cancellationToken))[0], bauakte.Id, bauakte.Number, copied, failed));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(Guid id, EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var call = await db.Set<CallRecord>().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (call is null)
        {
            return NotFound();
        }

        call.Delete(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Höchstlänge der Bemerkungen einer Bauakte; eine Anfrage darf länger sein.</summary>
    private const int MaxDescription = 4000;

    /// <summary>Fester Hinweis in der Bauakte; gleicher Wortlaut wie in der Migration BauakteHerkunft.</summary>
    private static string OriginOf(CallRecord call)
    {
        var day = TimeZoneInfo.ConvertTime(call.CalledAt, Berlin).ToString("dd.MM.yyyy", German);
        return call.Number is { } number ? $"Diese Bauakte wurde aus der Anfrage {number} vom {day} übernommen."
            : $"Diese Bauakte wurde aus einer Anfrage vom {day} übernommen.";
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Anzeige, wenn keine feste Person zuständig ist.</summary>
    internal const string Central = "Zentrale";

    internal static async Task<List<CallResponse>> ToResponsesAsync(EstrichOneDbContext db, IReadOnlyList<CallRecord> calls, CancellationToken cancellationToken)
    {
        var customerIds = calls.Select(c => c.CustomerId).OfType<Guid>().Distinct().ToList();
        var bauakteIds = calls.SelectMany(c => new[] { c.BauakteId, c.ConvertedBauakteId }).OfType<Guid>().Distinct().ToList();
        var userIds = calls.Select(c => c.HandledByUserId).OfType<Guid>().Distinct().ToList();
        var customers = await db.Set<Contact>().AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var bauakten = await db.Set<Bauakte>().AsNoTracking().Where(b => bauakteIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, b => (b.Number, b.Title), cancellationToken);
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        var formIds = calls.Select(c => c.FormId).OfType<Guid>().Distinct().ToList();
        var forms = formIds.Count == 0 ? [] : await db.Set<InquiryForm>().IgnoreQueryFilters().AsNoTracking().Where(f => formIds.Contains(f.Id))
            .ToDictionaryAsync(f => f.Id, f => f.Name, cancellationToken);

        return calls.Select(c =>
        {
            var linked = c.BauakteId is { } b && bauakten.TryGetValue(b, out var x) ? $"{x.Number ?? "neu"}, {x.Title}" : null;
            var converted = c.ConvertedBauakteId is { } cb && bauakten.TryGetValue(cb, out var y) ? y.Number : null;
            return new CallResponse(c.Id, c.Kind, c.Direction, c.Source, c.Priority, c.CallerName, c.CallerPhone, c.CallerEmail, c.Company,
                c.CustomerId, c.CustomerId is { } cid ? customers.GetValueOrDefault(cid) : null, c.BauakteId, linked, c.Subject, c.Notes,
                c.FollowUp, c.DueDate, c.NextStep, c.InquiryStatus, c.AreaSquareMeters, c.ScreedType, c.DesiredStart, c.SiteStreet, c.SitePostalCode,
                c.SiteCity, c.ConvertedBauakteId, converted, c.HandledByUserId, c.HandledByUserId is { } by ? users.GetValueOrDefault(by) : Central, c.CalledAt, c.UpdatedAt,
                c.Version, c.Number, c.FormId, c.FormId is { } fid ? forms.GetValueOrDefault(fid) : null, c.AwaitingReply);
        }).ToList();
    }

    internal static ProblemHttpResult NotFound() => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Nicht gefunden",
        extensions: new Dictionary<string, object?> { ["code"] = "CALL_NOT_FOUND" });

    internal static ProblemHttpResult Conflict(string detail) => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Nicht möglich",
        detail: detail, extensions: new Dictionary<string, object?> { ["code"] = "INQUIRY_STATE_CONFLICT" });

    internal static ProblemHttpResult Validation(string detail, string code = "VALIDATION_FAILED") => TypedResults.Problem(
        statusCode: StatusCodes.Status422UnprocessableEntity, title: "Ungültige Angaben", detail: detail,
        extensions: new Dictionary<string, object?> { ["code"] = code });
}

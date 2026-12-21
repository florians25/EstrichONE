using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Confirmations;

/// <summary>Stand einer Anfrage für die Anzeige (abgelaufen ist eine offene Anfrage nach Fristende).</summary>
public enum ConfirmationState
{
    Open,
    Expired,
    Confirmed,
    Rejected,
    Revoked,
    Invalidated,
}

public sealed record ConfirmationRecipientInput(
    [property: Required, MaxLength(ConfirmationRequest.MaxEmailLength)] string Email,
    [property: MaxLength(ConfirmationRequest.MaxNameLength)] string? Name = null);

/// <param name="ExpiresOn">Letzter Tag der Frist (deutsche Zeit, bis 23:59 Uhr); ohne Angabe gilt die Vorgabe aus den Einstellungen.</param>
public sealed record CreateConfirmationsRequest(
    Guid FileId,
    [property: Required, MinLength(1), MaxLength(ConfirmationService.MaxRecipients)] IReadOnlyList<ConfirmationRecipientInput> Recipients,
    [property: MaxLength(ConfirmationRequest.MaxMessageLength)] string? Message = null,
    DateOnly? ExpiresOn = null);

public sealed record ConfirmationDto(
    Guid Id, Guid BauakteId, string? BauakteNumber, string BauakteTitle, Guid FileId, string DocumentName, string DocumentSha256, string RecipientEmail,
    string? RecipientName, string? Message, Guid RequestedByUserId, string? RequestedByName, DateTimeOffset RequestedAt, DateTimeOffset ExpiresAt,
    ConfirmationState State, DateTimeOffset? DecidedAt, string? DecisionName, string? DecisionComment, bool RequireCode, bool DecisionCodeVerified,
    Guid? EvidenceFileId, DateTimeOffset? FirstOpenedAt, int OpenCount, int SendCount, DateTimeOffset? LastSentAt, DateTimeOffset? ClosedAt);

public sealed record ConfirmationEventDto(DateTimeOffset At, string Kind, string Text, string? Ip, string? UserAgent, string? Detail);

/// <param name="Source">Herkunft, z. B. „Kunde“, „Ansprechpartner“ oder die Rolle des Beteiligten.</param>
public sealed record ConfirmationRecipientSuggestion(string Email, string? Name, string Source);

/// <param name="Sender">Fester Absender der Anfragen (Firma und Postfach des Kontos); „Senden als“ ist hier gesperrt.</param>
public sealed record ConfirmationSettingsDto(bool RequireCode, int ValidityDays, bool AttachDocument, bool MailConfigured, string? Sender = null);

public sealed record UpdateConfirmationSettingsRequest(bool RequireCode, [property: Range(1, 90)] int ValidityDays, bool AttachDocument);

/// <summary>Bestätigungen im Büro: anfordern, auflisten, widerrufen, erneut senden, Protokoll, Einstellungen.</summary>
internal static class ConfirmationEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/").WithTags("Bestätigungen").RequireModule(AppModules.Confirmations);
        group.MapGet("/bauakten/{id:guid}/confirmations", ListForBauakteAsync).WithName("ListBauakteConfirmations")
            .WithSummary("Bestätigungsanfragen der Bauakte (neueste zuerst)").ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.BauaktenRead);
        group.MapGet("/bauakten/{id:guid}/confirmation-recipients", RecipientsAsync).WithName("ListConfirmationRecipients")
            .WithSummary("Vorschläge für Empfänger: Kunde, Ansprechpartner und Beteiligte mit E-Mail-Adresse")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.ConfirmationsRequest);
        group.MapPost("/bauakten/{id:guid}/confirmations", CreateAsync).WithName("CreateConfirmations")
            .WithSummary("Dokument per E-Mail zur Bestätigung senden (je Empfänger eine Anfrage mit eigenem Link)")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).ProducesValidationProblem()
            .RequirePermission(Permissions.ConfirmationsRequest);
        group.MapGet("/confirmations", ListAsync).WithName("ListConfirmations")
            .WithSummary("Bestätigungsanfragen aller sichtbaren Bauakten (state = open | closed | all; Vorgabe open)")
            .RequirePermission(Permissions.ConfirmationsRequest);
        group.MapGet("/confirmations/{id:guid}/events", EventsAsync).WithName("ListConfirmationEvents")
            .WithSummary("Protokoll der Zugriffe auf den Link einer Anfrage").ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.ConfirmationsRequest);
        group.MapGet("/confirmations/{id:guid}/evidence.pdf", EvidenceAsync).WithName("GetConfirmationEvidence")
            .WithSummary("Nachweis als PDF (beantwortete Anfragen)").Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.BauaktenRead);
        group.MapPost("/confirmations/{id:guid}/revoke", RevokeAsync).WithName("RevokeConfirmation")
            .WithSummary("Anfrage widerrufen: Der Link ist sofort ungültig").ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(Permissions.ConfirmationsRequest);
        group.MapPost("/confirmations/{id:guid}/resend", ResendAsync).WithName("ResendConfirmation")
            .WithSummary("Erneut senden: neuer Link per E-Mail, der bisherige Link ist sofort ungültig").ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(Permissions.ConfirmationsRequest);
        group.MapGet("/confirmations/settings", SettingsAsync).WithName("GetConfirmationSettings")
            .WithSummary("Einstellungen der Bestätigungen per E-Mail").RequirePermission(Permissions.ConfirmationsRequest);
        group.MapPut("/confirmations/settings", UpdateSettingsAsync).WithName("UpdateConfirmationSettings")
            .WithSummary("Einstellungen ändern (Code per E-Mail, Gültigkeit, Anhang)").ProducesValidationProblem()
            .RequirePermission(Permissions.SettingsManage);
    }

    internal static ConfirmationState StateOf(ConfirmationRequest r, DateTimeOffset now) => r.Status switch
    {
        ConfirmationStatus.Open when r.ExpiresAt <= now => ConfirmationState.Expired,
        ConfirmationStatus.Open => ConfirmationState.Open,
        ConfirmationStatus.Confirmed => ConfirmationState.Confirmed,
        ConfirmationStatus.Rejected => ConfirmationState.Rejected,
        ConfirmationStatus.Revoked => ConfirmationState.Revoked,
        _ => ConfirmationState.Invalidated,
    };

    private static async Task<List<ConfirmationDto>> ToDtosAsync(List<ConfirmationRequest> list, EstrichOneDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var akten = list.Select(r => r.BauakteId).Distinct().ToList();
        var users = list.Select(r => r.RequestedByUserId).Distinct().ToList();
        var titles = await db.Set<Bauakte>().AsNoTracking().IgnoreQueryFilters().Where(b => akten.Contains(b.Id))
            .Select(b => new { b.Id, b.Number, b.Title }).ToDictionaryAsync(b => b.Id, cancellationToken);
        var names = await db.Set<User>().AsNoTracking().Where(u => users.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var now = clock.GetUtcNow();
        return list.Select(r => new ConfirmationDto(r.Id, r.BauakteId, titles.GetValueOrDefault(r.BauakteId)?.Number,
            titles.GetValueOrDefault(r.BauakteId)?.Title ?? "Bauakte", r.FileId, r.DocumentName, r.DocumentSha256, r.RecipientEmail, r.RecipientName, r.Message,
            r.RequestedByUserId, names.GetValueOrDefault(r.RequestedByUserId), r.RequestedAt, r.ExpiresAt, StateOf(r, now), r.DecidedAt, r.DecisionName,
            r.DecisionComment, r.RequireCode, r.DecisionCodeVerified, r.EvidenceFileId, r.FirstOpenedAt, r.OpenCount, r.SendCount, r.LastSentAt, r.ClosedAt)).ToList();
    }

    private static async Task<Results<Ok<List<ConfirmationDto>>, ProblemHttpResult>> ListForBauakteAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return BauakteWriteProblems.NotFound();
        }

        var list = await db.Set<ConfirmationRequest>().AsNoTracking().Where(r => r.BauakteId == id).OrderByDescending(r => r.RequestedAt)
            .Take(500).ToListAsync(cancellationToken);
        return TypedResults.Ok(await ToDtosAsync(list, db, clock, cancellationToken));
    }

    private static async Task<Ok<List<ConfirmationDto>>> ListAsync(string? state, IBauakteAccess access, EstrichOneDbContext db, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var visible = (await access.VisibleAsync(db.Set<Bauakte>().AsNoTracking(), cancellationToken)).Select(b => b.Id);
        var query = db.Set<ConfirmationRequest>().AsNoTracking().Where(r => visible.Contains(r.BauakteId));
        query = state switch
        {
            "all" => query,
            "closed" => query.Where(r => r.Status != ConfirmationStatus.Open),
            _ => query.Where(r => r.Status == ConfirmationStatus.Open),
        };
        var list = await query.OrderByDescending(r => r.RequestedAt).Take(500).ToListAsync(cancellationToken);
        return TypedResults.Ok(await ToDtosAsync(list, db, clock, cancellationToken));
    }

    private static async Task<Results<Ok<List<ConfirmationRecipientSuggestion>>, ProblemHttpResult>> RecipientsAsync(
        Guid id, IBauakteAccess access, IBauakteReportSource source, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return BauakteWriteProblems.NotFound();
        }

        var info = await source.GetAsync(id, cancellationToken);
        var data = await source.BaseDataAsync(id, cancellationToken);
        var list = new List<ConfirmationRecipientSuggestion>();
        void Add(string? email, string? name, string origin)
        {
            if (!string.IsNullOrWhiteSpace(email) && email.Contains('@', StringComparison.Ordinal)
                && !list.Any(s => string.Equals(s.Email, email.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                list.Add(new ConfirmationRecipientSuggestion(email.Trim(), string.IsNullOrWhiteSpace(name) ? null : name.Trim(), origin));
            }
        }

        if (info?.Customer is { } customer)
        {
            Add(customer.Email, customer.Name, "Kunde");
            foreach (var email in data?.Customer?.Emails ?? [])
            {
                Add(email, customer.Name, "Kunde");
            }
        }

        foreach (var person in data?.Customer?.Persons ?? [])
        {
            Add(person.Email, person.Name, person.Function is { Length: > 0 } f ? $"Ansprechpartner ({f})" : "Ansprechpartner");
        }

        foreach (var party in data?.Parties ?? [])
        {
            foreach (var email in party.Emails)
            {
                Add(email, party.Company is { Length: > 0 } c && c != party.Name ? $"{party.Name} ({c})" : party.Name, party.Role);
            }
        }

        Add(data?.SiteContactEmail, info?.SiteContactName, "Baustellenkontakt");
        return TypedResults.Ok(list);
    }

    private static async Task<Results<Created<List<ConfirmationDto>>, ProblemHttpResult>> CreateAsync(
        Guid id, CreateConfirmationsRequest request, IBauakteAccess access, ConfirmationService service, EstrichOneDbContext db, ICurrentUser user,
        TimeProvider clock, HttpContext http, CancellationToken cancellationToken)
    {
        if (BauakteWriteProblems.For(await access.CheckWriteAsync(id, cancellationToken)) is { } denied)
        {
            return denied;
        }

        try
        {
            var created = await service.CreateAsync(id, request.FileId, request.Recipients.Select(r => (r.Email, r.Name)).ToList(), request.Message,
                request.ExpiresOn, user.UserId, $"{http.Request.Scheme}://{http.Request.Host}", cancellationToken);
            return TypedResults.Created($"/api/v1/bauakten/{id}/confirmations", await ToDtosAsync(created.ToList(), db, clock, cancellationToken));
        }
        catch (ConfirmationException exception)
        {
            return Problem(exception.Status, exception.Code, exception.Message);
        }
    }

    private static async Task<ConfirmationRequest?> VisibleAsync(Guid id, IBauakteAccess access, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        var request = await db.Set<ConfirmationRequest>().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        return request is not null && await access.CanReadAsync(request.BauakteId, cancellationToken) ? request : null;
    }

    private static async Task<Results<Ok<List<ConfirmationEventDto>>, ProblemHttpResult>> EventsAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, CancellationToken cancellationToken)
    {
        if (await VisibleAsync(id, access, db, cancellationToken) is null)
        {
            return NotFound();
        }

        var events = await db.Set<ConfirmationEvent>().AsNoTracking().Where(e => e.RequestId == id).OrderBy(e => e.At).ToListAsync(cancellationToken);
        return TypedResults.Ok(events.Select(e => new ConfirmationEventDto(e.At, e.Kind, ConfirmationEvidence.EventText(e.Kind), e.Ip, e.UserAgent, e.Detail)).ToList());
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> EvidenceAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, ConfirmationService service, CancellationToken cancellationToken)
    {
        var request = await VisibleAsync(id, access, db, cancellationToken);
        if (request is null || request.Status is not (ConfirmationStatus.Confirmed or ConfirmationStatus.Rejected))
        {
            return NotFound();
        }

        var pdf = await service.EvidencePdfAsync(request, cancellationToken);
        return TypedResults.File(pdf, "application/pdf", $"Nachweis {Path.GetFileNameWithoutExtension(request.DocumentName)}.pdf");
    }

    private static async Task<Results<Ok<ConfirmationDto>, ProblemHttpResult>> RevokeAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, ConfirmationService service, ICurrentUser user, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var request = await VisibleAsync(id, access, db, cancellationToken);
        if (request is null)
        {
            return NotFound();
        }

        if (BauakteWriteProblems.For(await access.CheckWriteAsync(request.BauakteId, cancellationToken)) is { } denied)
        {
            return denied;
        }

        try
        {
            await service.RevokeAsync(request, user.UserId, cancellationToken);
        }
        catch (ConfirmationException exception)
        {
            return Problem(exception.Status, exception.Code, exception.Message);
        }

        return TypedResults.Ok((await ToDtosAsync([request], db, clock, cancellationToken))[0]);
    }

    private static async Task<Results<Ok<ConfirmationDto>, ProblemHttpResult>> ResendAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, ConfirmationService service, ICurrentUser user, TimeProvider clock, HttpContext http,
        CancellationToken cancellationToken)
    {
        var request = await VisibleAsync(id, access, db, cancellationToken);
        if (request is null)
        {
            return NotFound();
        }

        if (BauakteWriteProblems.For(await access.CheckWriteAsync(request.BauakteId, cancellationToken)) is { } denied)
        {
            return denied;
        }

        try
        {
            await service.ResendAsync(request, user.UserId, $"{http.Request.Scheme}://{http.Request.Host}", cancellationToken);
        }
        catch (ConfirmationException exception)
        {
            return Problem(exception.Status, exception.Code, exception.Message);
        }

        return TypedResults.Ok((await ToDtosAsync([request], db, clock, cancellationToken))[0]);
    }

    private static async Task<Ok<ConfirmationSettingsDto>> SettingsAsync(ConfirmationService service, IMailService mail, CancellationToken cancellationToken)
    {
        var settings = await service.SettingsAsync(cancellationToken);
        return TypedResults.Ok(new ConfirmationSettingsDto(settings.RequireCode, settings.ValidityDays, settings.AttachDocument,
            await mail.IsConfiguredAsync(cancellationToken), await SenderAsync(mail, cancellationToken)));
    }

    private static async Task<Ok<ConfirmationSettingsDto>> UpdateSettingsAsync(UpdateConfirmationSettingsRequest request, ConfirmationService service,
        IMailService mail, ICurrentUser user, CancellationToken cancellationToken)
    {
        var settings = await service.UpdateSettingsAsync(request.RequireCode, request.ValidityDays, request.AttachDocument, user.UserId, cancellationToken);
        return TypedResults.Ok(new ConfirmationSettingsDto(settings.RequireCode, settings.ValidityDays, settings.AttachDocument,
            await mail.IsConfiguredAsync(cancellationToken), await SenderAsync(mail, cancellationToken)));
    }

    /// <summary>Absender der Anfragen: immer das Postfach des Kontos mit dem Firmennamen.</summary>
    private static async Task<string?> SenderAsync(IMailService mail, CancellationToken cancellationToken) =>
        (await mail.SendersAsync(null, cancellationToken)).FirstOrDefault(o => o.Kind == "account") is { } account
            ? $"{account.Name} <{account.Address}>".Trim()
            : null;

    private static ProblemHttpResult NotFound() => Problem(StatusCodes.Status404NotFound, "NOT_FOUND", "Die Anfrage gibt es nicht oder sie ist nicht sichtbar.");

    internal static ProblemHttpResult Problem(int status, string code, string detail) => TypedResults.Problem(statusCode: status,
        title: status == 404 ? "Nicht gefunden" : "Nicht möglich", detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });
}

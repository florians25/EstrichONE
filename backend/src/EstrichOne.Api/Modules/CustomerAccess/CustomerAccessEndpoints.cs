using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.CustomerAccess;

/// <param name="HasPassword">Der Kunde hat seinen Zugang eingerichtet.</param>
/// <param name="LinkExpiresAt">Offener Link für das erste oder ein neues Passwort.</param>
/// <param name="MailUpdates">Der Kunde möchte E-Mails über Neuigkeiten.</param>
public sealed record CustomerAccountResponse(Guid Id, string Name, string Email, bool IsActive, bool HasPassword, DateTimeOffset? LastLoginAt, DateTimeOffset? LinkExpiresAt,
    DateTimeOffset? LockedUntil, bool MailUpdates);

public sealed record CustomerPortalSiteResponse(Guid BauakteId, string? Number, string Title, int Files, int Appointments, int Unread);

/// <param name="Url">Adresse der Anmeldung.</param>
public sealed record CustomerPortalOverviewResponse(string Url, IReadOnlyList<CustomerAccountResponse> Accounts, IReadOnlyList<CustomerPortalSiteResponse> Sites);

public sealed record CreateCustomerAccountRequest(
    [property: Required, MaxLength(CustomerAccount.MaxNameLength)] string Name,
    [property: Required, MaxLength(CustomerAccount.MaxEmailLength), EmailAddress] string Email,
    bool SendMail);

public sealed record CustomerInviteRequest(bool SendMail);

/// <param name="Link">Persönlicher Link zum Weitergeben, wenn keine E-Mail hinausging. Er wird nur dieses eine Mal gezeigt.</param>
/// <param name="Message">Ergebnis des Versands in einem Satz.</param>
public sealed record CustomerInviteResponse(CustomerAccountResponse Account, string? Link, string Message);

public sealed record SetCustomerAccountActiveRequest(bool Active);

public sealed record CustomerAppointmentDto(
    [property: Required] DateOnly Date, DateOnly? EndDate, TimeOnly? StartTime, TimeOnly? EndTime,
    [property: Required, MaxLength(200)] string Title, [property: MaxLength(1000)] string? Note);

public sealed record CustomerShareFileResponse(Guid Id, string Name, string Kind, string? Category, DateTimeOffset CreatedAt, bool HasPreview, bool Shared);

public sealed record CustomerMessageResponse(Guid Id, bool FromOffice, string AuthorName, string Text, IReadOnlyList<Guid> FileIds, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

/// <param name="Mailed">Der Kunde wurde darüber per E-Mail informiert.</param>
public sealed record CustomerUpdateResponse(string Kind, string Title, string? Detail, DateTimeOffset CreatedAt, bool Mailed);

/// <param name="Shared">Für den jetzigen Kunden der Bauakte freigegeben.</param>
/// <param name="ActiveAccounts">Eingerichtete, nicht gesperrte Zugänge des Kunden.</param>
/// <param name="Files">Alles, was freigegeben werden kann (ohne Angebote, Aufträge und Rechnungen).</param>
/// <param name="MailUpdates">Den Kunden bei Neuem von selbst per E-Mail informieren.</param>
/// <param name="News">Die letzten Neuigkeiten aus Sicht des Kunden.</param>
public sealed record CustomerShareResponse(Guid BauakteId, Guid? CustomerId, string? CustomerName, int Accounts, int ActiveAccounts, bool Shared, string? Info, bool AllowMessages,
    IReadOnlyList<CustomerAppointmentDto> Appointments, IReadOnlyList<CustomerShareFileResponse> Files, IReadOnlyList<CustomerMessageResponse> Messages, long Version, string Url,
    bool MailUpdates, IReadOnlyList<CustomerUpdateResponse> News);

/// <param name="Version">Beim Ändern die gelesene Version; 0 beim Freigeben.</param>
/// <param name="NotifyByMail">Kunden über diese Änderung per E-Mail informieren; ohne Angabe wie <paramref name="MailUpdates"/>.</param>
/// <param name="MailUpdates">Kunden bei Neuem von selbst per E-Mail informieren (Vorgabe).</param>
public sealed record SaveCustomerShareRequest(
    [property: MaxLength(CustomerShare.MaxInfoLength)] string? Info, bool AllowMessages,
    [property: Required, MaxLength(CustomerShare.MaxAppointments)] IReadOnlyList<CustomerAppointmentDto> Appointments,
    [property: Required, MaxLength(CustomerShare.MaxFiles)] IReadOnlyList<Guid> FileIds, long Version,
    bool? NotifyByMail = null, bool MailUpdates = true);

/// <param name="NotifyByMail">Antwort zusätzlich per E-Mail senden; ohne Angabe wie in der Freigabe eingestellt.</param>
public sealed record CustomerReplyRequest([property: Required, MaxLength(CustomerMessage.MaxTextLength)] string Text, bool? NotifyByMail = null);

/// <param name="MailInfo">Ergebnis der gewünschten E-Mail in einem Satz.</param>
public sealed record CustomerShareResult(CustomerShareResponse Share, string? MailInfo);

/// <summary>Kundenportal aus Sicht des Büros: Zugänge je Kunde, Freigabe und Nachrichten je Bauakte.</summary>
internal static class CustomerAccessEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/customer-portal").WithTags("Kundenportal").RequirePermission(Permissions.CustomerPortalManage).RequireModule(AppModules.CustomerPortal);
        group.MapGet("/customers/{contactId:guid}", CustomerAsync).WithName("GetCustomerPortal").WithSummary("Zugänge und freigegebene Bauakten eines Kunden")
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/customers/{contactId:guid}/accounts", CreateAsync).WithName("CreateCustomerAccount").WithSummary("Zugang anlegen und auf Wunsch per E-Mail einladen")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost("/accounts/{id:guid}/invite", InviteAsync).WithName("InviteCustomerAccount").WithSummary("Neuer Link zum Wählen des Passworts; frühere Links verlieren ihre Gültigkeit")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPost("/accounts/{id:guid}/active", SetActiveAsync).WithName("SetCustomerAccountActive").WithSummary("Zugang sperren (meldet sofort ab) oder entsperren")
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapDelete("/accounts/{id:guid}", DeleteAsync).WithName("DeleteCustomerAccount").ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/bauakten/{id:guid}", ShareAsync).WithName("GetCustomerShare").WithSummary("Freigabe der Bauakte für ihren Kunden").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPut("/bauakten/{id:guid}", SaveAsync).WithName("SaveCustomerShare").WithSummary("Bauakte für den Kunden freigeben oder Freigabe ändern")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapDelete("/bauakten/{id:guid}", EndAsync).WithName("DeleteCustomerShare").WithSummary("Freigabe beenden; Nachrichten bleiben für das Büro erhalten")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/bauakten/{id:guid}/messages", ReplyAsync).WithName("ReplyCustomerMessage").ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost("/bauakten/{id:guid}/messages/read", ReadAsync).WithName("ReadCustomerMessages").WithSummary("Nachrichten des Kunden als gelesen vermerken")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static ProblemHttpResult Problem(int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static ProblemHttpResult AccountNotFound() => Problem(StatusCodes.Status404NotFound, "ACCOUNT_NOT_FOUND", "Diesen Zugang gibt es nicht (mehr).");

    private static CustomerAccountResponse Dto(CustomerAccount a, DateTimeOffset now) => new(a.Id, a.Name, a.Email, a.IsActive, a.PasswordHash is not null, a.LastLoginAt,
        a.LinkHash is not null && a.LinkExpiresAt > now ? a.LinkExpiresAt : null, a.LockedUntil > now ? a.LockedUntil : null, a.MailUpdates);

    // Zugänge

    private static async Task<Results<Ok<CustomerPortalOverviewResponse>, ProblemHttpResult>> CustomerAsync(
        Guid contactId, EstrichOneDbContext db, CustomerAccessService service, IBauakteAccess access, TimeProvider clock, HttpContext http, CancellationToken cancellationToken)
    {
        if (!await db.Set<Contact>().AnyAsync(c => c.Id == contactId, cancellationToken))
        {
            return Problem(StatusCodes.Status404NotFound, "CONTACT_NOT_FOUND", "Kunde nicht gefunden.");
        }

        var accounts = await db.Set<CustomerAccount>().AsNoTracking().Where(a => a.ContactId == contactId).OrderBy(a => a.Name).ToListAsync(cancellationToken);
        var shares = (await service.SharesAsync(contactId, cancellationToken)).ToDictionary(s => s.BauakteId);
        var ids = shares.Keys.ToList();
        var bauakten = await (await access.VisibleAsync(db.Set<Bauakte>().AsNoTracking(), cancellationToken)).Where(b => ids.Contains(b.Id)).OrderByDescending(b => b.CreatedAt)
            .Select(b => new { b.Id, b.Number, b.Title }).ToListAsync(cancellationToken);
        var unread = await db.Set<CustomerMessage>().Where(m => ids.Contains(m.BauakteId) && m.ContactId == contactId && !m.FromOffice && m.ReadAt == null)
            .GroupBy(m => m.BauakteId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        return TypedResults.Ok(new CustomerPortalOverviewResponse(service.PortalUrl(http.Request), accounts.Select(a => Dto(a, clock.GetUtcNow())).ToList(),
            bauakten.Select(b => new CustomerPortalSiteResponse(b.Id, b.Number, b.Title, shares[b.Id].FileIds.Count, shares[b.Id].Appointments.Count, unread.GetValueOrDefault(b.Id))).ToList()));
    }

    private static async Task<Results<Ok<CustomerInviteResponse>, ProblemHttpResult>> CreateAsync(
        Guid contactId, CreateCustomerAccountRequest request, EstrichOneDbContext db, CustomerAccessService service, ICurrentUser current, IAuditLog audit, TimeProvider clock,
        HttpContext http, CancellationToken cancellationToken)
    {
        if (!await db.Set<Contact>().AnyAsync(c => c.Id == contactId, cancellationToken))
        {
            return Problem(StatusCodes.Status404NotFound, "CONTACT_NOT_FOUND", "Kunde nicht gefunden.");
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Bitte einen Namen angeben.");
        }

        var email = CustomerAccount.Normalize(request.Email);
        if (await db.Set<CustomerAccount>().AnyAsync(a => a.Email == email, cancellationToken))
        {
            return Problem(StatusCodes.Status409Conflict, "ACCOUNT_EXISTS", "Mit dieser E-Mail-Adresse gibt es bereits einen Zugang.");
        }

        var account = CustomerAccount.Create(Guid.CreateVersion7(clock.GetUtcNow()), contactId, request.Name, email);
        db.Add(account);
        audit.Record("customer_portal.account_created", current.UserId, "customer_account", account.Id.ToString());
        return TypedResults.Ok(await IssueAsync(account, request.SendMail, db, service, current, clock, http, cancellationToken));
    }

    private static async Task<CustomerInviteResponse> IssueAsync(CustomerAccount account, bool sendMail, EstrichOneDbContext db, CustomerAccessService service, ICurrentUser current,
        TimeProvider clock, HttpContext http, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var link = account.IssueLink(now, CustomerAccount.InvitationLifetime);
        await db.SaveChangesAsync(cancellationToken);
        var url = service.PortalUrl(http.Request);
        var result = sendMail ? await service.InviteAsync(account, link, url, current.UserId, cancellationToken) : null;
        return result?.IsQueued == true
            ? new CustomerInviteResponse(Dto(account, now), null, $"Die Einladung ist an {account.Email} unterwegs.")
            : new CustomerInviteResponse(Dto(account, now), CustomerAccessService.LinkUrl(url, link),
                result is null ? "Bitte geben Sie dem Kunden diesen Link. Er gilt sieben Tage." : $"Keine E-Mail gesendet: {result.Message} Bitte geben Sie dem Kunden diesen Link. Er gilt sieben Tage.");
    }

    private static async Task<Results<Ok<CustomerInviteResponse>, ProblemHttpResult>> InviteAsync(
        Guid id, CustomerInviteRequest request, EstrichOneDbContext db, CustomerAccessService service, ICurrentUser current, IAuditLog audit, TimeProvider clock, HttpContext http,
        CancellationToken cancellationToken)
    {
        if (await db.Set<CustomerAccount>().SingleOrDefaultAsync(a => a.Id == id, cancellationToken) is not { } account)
        {
            return AccountNotFound();
        }

        if (!account.IsActive)
        {
            return Problem(StatusCodes.Status409Conflict, "ACCOUNT_INACTIVE", "Der Zugang ist gesperrt. Bitte zuerst entsperren.");
        }

        audit.Record("customer_portal.account_invited", current.UserId, "customer_account", account.Id.ToString());
        return TypedResults.Ok(await IssueAsync(account, request.SendMail, db, service, current, clock, http, cancellationToken));
    }

    private static async Task<Results<Ok<CustomerAccountResponse>, ProblemHttpResult>> SetActiveAsync(
        Guid id, SetCustomerAccountActiveRequest request, EstrichOneDbContext db, CustomerAccessService service, ICurrentUser current, IAuditLog audit, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (await db.Set<CustomerAccount>().SingleOrDefaultAsync(a => a.Id == id, cancellationToken) is not { } account)
        {
            return AccountNotFound();
        }

        account.SetActive(request.Active);
        audit.Record(request.Active ? "customer_portal.account_activated" : "customer_portal.account_deactivated", current.UserId, "customer_account", account.Id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        await service.EndSessionsAsync(account.Id, cancellationToken);
        return TypedResults.Ok(Dto(account, clock.GetUtcNow()));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(Guid id, EstrichOneDbContext db, ICurrentUser current, IAuditLog audit, CancellationToken cancellationToken)
    {
        if (await db.Set<CustomerAccount>().SingleOrDefaultAsync(a => a.Id == id, cancellationToken) is not { } account)
        {
            return AccountNotFound();
        }

        db.Remove(account);
        audit.Record("customer_portal.account_deleted", current.UserId, "customer_account", account.Id.ToString());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    // Freigabe je Bauakte

    private static async Task<CustomerShareResponse> DtoAsync(Bauakte bauakte, EstrichOneDbContext db, IPortalFiles files, CustomerAccessService service, HttpContext http,
        CancellationToken cancellationToken)
    {
        var share = await db.Set<CustomerShare>().AsNoTracking().SingleOrDefaultAsync(s => s.BauakteId == bauakte.Id && s.ContactId == bauakte.CustomerId, cancellationToken);
        var customer = bauakte.CustomerId is { } id ? await db.Set<Contact>().AsNoTracking().Where(c => c.Id == id).Select(c => c.Name).SingleOrDefaultAsync(cancellationToken) : null;
        var accounts = await db.Set<CustomerAccount>().AsNoTracking().Where(a => a.ContactId == bauakte.CustomerId).Select(a => new { a.IsActive, Ready = a.PasswordHash != null }).ToListAsync(cancellationToken);
        var list = await files.ListAsync(bauakte.Id, cancellationToken);
        var messages = await db.Set<CustomerMessage>().AsNoTracking().Where(m => m.BauakteId == bauakte.Id && m.ContactId == bauakte.CustomerId).OrderBy(m => m.CreatedAt).ToListAsync(cancellationToken);
        var news = share is null ? [] : await db.Set<CustomerUpdate>().AsNoTracking().Where(u => u.BauakteId == bauakte.Id && u.ContactId == bauakte.CustomerId)
            .OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id).Take(10).ToListAsync(cancellationToken);
        return new CustomerShareResponse(bauakte.Id, bauakte.CustomerId, customer, accounts.Count, accounts.Count(a => a.IsActive && a.Ready), share is not null, share?.Info, share?.AllowMessages ?? true,
            share?.Appointments.Select(a => new CustomerAppointmentDto(a.Date, a.EndDate, a.StartTime, a.EndTime, a.Title, a.Note)).ToList() ?? [],
            list.Where(CustomerAccessService.Shareable).Select(f => new CustomerShareFileResponse(f.Id, f.Name, f.Kind, f.Category, f.CapturedAt ?? f.CreatedAt, f.HasPreview,
                share is not null && CustomerAccessService.IsShared(share, f))).ToList(),
            messages.Select(m => new CustomerMessageResponse(m.Id, m.FromOffice, m.AuthorName, m.Text, m.FileIds, m.CreatedAt, m.ReadAt)).ToList(), share?.Version ?? 0,
            $"{service.PortalUrl(http.Request)}/baustelle/{bauakte.Id}", share?.MailUpdates ?? true,
            news.Select(u => new CustomerUpdateResponse(u.Kind, u.Title, u.Detail, u.CreatedAt, u.Mailed)).ToList());
    }

    private static async Task<(Bauakte? Bauakte, ProblemHttpResult? Problem)> BauakteAsync(Guid id, bool write, EstrichOneDbContext db, IBauakteAccess access, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return (null, BauakteWriteProblems.NotFound());
        }

        if (write && BauakteWriteProblems.For(await access.CheckWriteAsync(id, cancellationToken)) is { } denied)
        {
            return (null, denied);
        }

        return await db.Set<Bauakte>().AsNoTracking().SingleOrDefaultAsync(b => b.Id == id, cancellationToken) is { } bauakte ? (bauakte, null) : (null, BauakteWriteProblems.NotFound());
    }

    private static async Task<Results<Ok<CustomerShareResponse>, ProblemHttpResult>> ShareAsync(
        Guid id, EstrichOneDbContext db, IBauakteAccess access, IPortalFiles files, CustomerAccessService service, HttpContext http, CancellationToken cancellationToken)
    {
        var (bauakte, problem) = await BauakteAsync(id, false, db, access, cancellationToken);
        return bauakte is null ? problem! : TypedResults.Ok(await DtoAsync(bauakte, db, files, service, http, cancellationToken));
    }

    private static async Task<Results<Ok<CustomerShareResult>, ProblemHttpResult>> SaveAsync(
        Guid id, SaveCustomerShareRequest request, EstrichOneDbContext db, IBauakteAccess access, IPortalFiles files, IBauakteHistory history, CustomerAccessService service,
        ICurrentUser current, HttpContext http, CancellationToken cancellationToken)
    {
        var (bauakte, denied) = await BauakteAsync(id, true, db, access, cancellationToken);
        if (bauakte is null)
        {
            return denied!;
        }

        if (bauakte.CustomerId is not { } customerId)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "NO_CUSTOMER", "Die Bauakte hat noch keinen Kunden. Bitte zuerst einen Kunden zuordnen.");
        }

        if (request.Appointments.Any(a => string.IsNullOrWhiteSpace(a.Title) || a.EndDate < a.Date || (a.EndTime is not null && a.StartTime is null)
            || (a.EndTime <= a.StartTime && (a.EndDate ?? a.Date) == a.Date)))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Bitte die Termine prüfen: Jeder braucht eine Bezeichnung, und das Ende muss nach dem Beginn liegen.");
        }

        var available = (await files.ListAsync(id, cancellationToken)).ToDictionary(f => f.Id);
        if (request.FileIds.Any(f => !available.TryGetValue(f, out var file) || !CustomerAccessService.Shareable(file)))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "FILE_NOT_SHAREABLE",
                "Mindestens eine Datei kann nicht freigegeben werden. Angebote, Aufträge und Rechnungen laufen nicht über das Kundenportal.");
        }

        var share = await db.Set<CustomerShare>().SingleOrDefaultAsync(s => s.BauakteId == id, cancellationToken);
        var created = share is null || share.ContactId != customerId;
        if (!created && share!.Version != request.Version)
        {
            return Problem(StatusCodes.Status412PreconditionFailed, "VERSION_CONFLICT", "Die Freigabe wurde inzwischen geändert. Bitte neu laden.");
        }

        var before = created ? null : new CustomerShareState(share!.Info, share.Appointments, share.FileIds);
        if (share is null)
        {
            share = CustomerShare.Create(id, current.UserId);
            db.Add(share);
        }

        share.Update(customerId, request.Info, request.AllowMessages, request.FileIds,
            request.Appointments.Select(a => new CustomerAppointment(a.Date, a.EndDate, a.StartTime, a.EndTime, a.Title.Trim(), string.IsNullOrWhiteSpace(a.Note) ? null : a.Note.Trim())),
            request.MailUpdates, service.PortalUrl(http.Request));
        if (created)
        {
            share.StatusKnown(CustomerAccessService.Status(bauakte.Phase).Text);
        }

        history.Record(id, created ? BauakteHistoryActions.CustomerPortalShared : BauakteHistoryActions.CustomerPortalChanged, new Dictionary<string, string?>
        {
            ["files"] = share.FileIds.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["appointments"] = share.Appointments.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        await db.SaveChangesAsync(cancellationToken);
        var info = await service.AnnounceAsync(share, service.Changes(before, share, bauakte, available), request.NotifyByMail ?? request.MailUpdates, service.PortalUrl(http.Request),
            current.UserId, cancellationToken);
        return TypedResults.Ok(new CustomerShareResult(await DtoAsync(bauakte, db, files, service, http, cancellationToken), info));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> EndAsync(Guid id, EstrichOneDbContext db, IBauakteAccess access, IBauakteHistory history, CancellationToken cancellationToken)
    {
        var (bauakte, denied) = await BauakteAsync(id, true, db, access, cancellationToken);
        if (bauakte is null)
        {
            return denied!;
        }

        if (await db.Set<CustomerShare>().SingleOrDefaultAsync(s => s.BauakteId == id, cancellationToken) is { } share)
        {
            db.Remove(share);
            history.Record(id, BauakteHistoryActions.CustomerPortalUnshared);
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<CustomerShareResult>, ProblemHttpResult>> ReplyAsync(
        Guid id, CustomerReplyRequest request, EstrichOneDbContext db, IBauakteAccess access, IPortalFiles files, CustomerAccessService service, ICurrentUser current,
        TimeProvider clock, HttpContext http, CancellationToken cancellationToken)
    {
        var (bauakte, denied) = await BauakteAsync(id, true, db, access, cancellationToken);
        if (bauakte is null)
        {
            return denied!;
        }

        if (string.IsNullOrWhiteSpace(request.Text))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Bitte eine Nachricht eingeben.");
        }

        if (await db.Set<CustomerShare>().SingleOrDefaultAsync(s => s.BauakteId == id && s.ContactId == bauakte.CustomerId, cancellationToken) is not { } share)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "NOT_SHARED", "Die Bauakte ist nicht für den Kunden freigegeben.");
        }

        var author = await db.Set<User>().AsNoTracking().Where(u => u.Id == current.UserId).Select(u => u.DisplayName).SingleAsync(cancellationToken);
        db.Add(CustomerMessage.Create(share, true, author, request.Text, [], clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        await MarkReadAsync(bauakte, db, clock, cancellationToken);
        var info = await service.AnnounceAsync(share, [new CustomerNewsItem("message", $"Nachricht von {author}", CustomerNews.Shorten(request.Text.Trim()))],
            request.NotifyByMail ?? share.MailUpdates, service.PortalUrl(http.Request), current.UserId, cancellationToken);
        return TypedResults.Ok(new CustomerShareResult(await DtoAsync(bauakte, db, files, service, http, cancellationToken), info));
    }

    private static Task<int> MarkReadAsync(Bauakte bauakte, EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return db.Set<CustomerMessage>().Where(m => m.BauakteId == bauakte.Id && m.ContactId == bauakte.CustomerId && !m.FromOffice && m.ReadAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.ReadAt, now), cancellationToken);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ReadAsync(Guid id, EstrichOneDbContext db, IBauakteAccess access, TimeProvider clock, CancellationToken cancellationToken)
    {
        var (bauakte, denied) = await BauakteAsync(id, false, db, access, cancellationToken);
        if (bauakte is null)
        {
            return denied!;
        }

        await MarkReadAsync(bauakte, db, clock, cancellationToken);
        return TypedResults.NoContent();
    }
}

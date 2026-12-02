using System.ComponentModel.DataAnnotations;
using System.Globalization;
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
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Subcontractors;

public sealed record SubcontractorListItem(
    Guid Id, string Name, string? Trade, string? Email, string? Phone, bool IsActive, int Accounts, int ActiveShares, int UnreadMessages, long Version,
    bool NotifyByEmail = true);

public sealed record SubcontractorAccountResponse(Guid UserId, string DisplayName, string UserName, string? Email, bool IsActive, DateTimeOffset? LastLoginAt);

public sealed record SubcontractorAppointmentResponse(Guid Id, DateOnly Date, DateOnly? EndDate, TimeOnly? StartTime, TimeOnly? EndTime, string Title,
    string? Note, long Version);

/// <param name="Active">Heute gültig (Zeitraum, Firma aktiv).</param>
public sealed record SubcontractorShareResponse(
    Guid Id, Guid SubcontractorId, string SubcontractorName, Guid BauakteId, string? BauakteNumber, string BauakteTitle, DateOnly? ValidFrom,
    DateOnly? ValidUntil, bool Active, bool ShowPlans, bool ShowDocuments, bool ShowInfo, bool ShowAppointments, bool ShowPhotos, bool AllowUpload,
    bool AllowMessages, string? Info, IReadOnlyList<Guid> DocumentFileIds, IReadOnlyList<SubcontractorAppointmentResponse> Appointments,
    int UnreadMessages, int Messages, long Version, int? EndsInDays = null, DateTimeOffset? LastVisitAt = null, bool Planned = false);

public sealed record SubcontractorDetail(
    Guid Id, string Name, string? Trade, string? Email, string? Phone, string? Notes, Guid? ContactId, Guid? SupplierId, bool IsActive,
    IReadOnlyList<SubcontractorAccountResponse> Accounts, IReadOnlyList<SubcontractorShareResponse> Shares, long Version, bool NotifyByEmail = true);

public sealed record SaveSubcontractorRequest(
    [property: Required, MaxLength(Subcontractor.MaxNameLength)] string Name,
    [property: MaxLength(100)] string? Trade,
    [property: MaxLength(User.MaxEmailLength), EmailAddress] string? Email,
    [property: MaxLength(50)] string? Phone,
    [property: MaxLength(2000)] string? Notes,
    Guid? ContactId,
    Guid? SupplierId,
    bool IsActive = true,
    long? Version = null,
    bool NotifyByEmail = true);

/// <param name="UserName">Leer: aus der E-Mail-Adresse.</param>
public sealed record CreateSubcontractorAccountRequest(
    [property: Required, MaxLength(User.MaxNameLength)] string DisplayName,
    [property: Required, MaxLength(User.MaxEmailLength), EmailAddress] string Email,
    [property: MaxLength(User.MaxUserNameLength)] string? UserName = null);

/// <param name="OneTimePassword">Nur in dieser Antwort sichtbar; bei der ersten Anmeldung zu ersetzen.</param>
/// <param name="Emailed">Einladung per E-Mail verschickt (E-Mail-Konto eingerichtet).</param>
public sealed record SubcontractorAccountCreated(SubcontractorAccountResponse Account, string OneTimePassword, bool Emailed, string PortalUrl);

public sealed record SaveShareRequest(
    [property: Required] Guid SubcontractorId,
    [property: Required] Guid BauakteId,
    DateOnly? ValidFrom,
    DateOnly? ValidUntil,
    bool ShowPlans = true,
    bool ShowDocuments = false,
    bool ShowInfo = true,
    bool ShowAppointments = true,
    bool ShowPhotos = false,
    bool AllowUpload = true,
    bool AllowMessages = true,
    [property: MaxLength(SubcontractorShare.MaxInfoLength)] string? Info = null,
    IReadOnlyList<Guid>? DocumentFileIds = null,
    long? Version = null);

public sealed record SaveAppointmentRequest(
    [property: Required] DateOnly Date,
    DateOnly? EndDate,
    TimeOnly? StartTime,
    TimeOnly? EndTime,
    [property: Required, MaxLength(SubcontractorAppointment.MaxTitleLength)] string Title,
    [property: MaxLength(2000)] string? Note);

public sealed record SubcontractorMessageResponse(Guid Id, bool FromOffice, Guid AuthorUserId, string AuthorName, string Text, DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

public sealed record OfficeMessageRequest([property: Required, MaxLength(SubcontractorMessage.MaxTextLength)] string Text);

/// <summary>Verwaltung des Subunternehmerportals im Web: Firmen, Zugänge, Freigaben je Bauakte, Termine und Nachrichten.</summary>
internal static class SubcontractorEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/subcontractors").WithTags("Subunternehmerportal")
            .RequirePermission(Permissions.SubcontractorsManage).RequireModule(AppModules.Subcontractors);

        group.MapGet("/", ListAsync).WithName("ListSubcontractors");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetSubcontractor").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPut("/{id:guid}", SaveAsync).WithName("SaveSubcontractor").WithSummary("Subunternehmer anlegen oder ändern")
            .ProducesProblem(StatusCodes.Status412PreconditionFailed).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost("/{id:guid}/accounts", CreateAccountAsync).WithName("CreateSubcontractorAccount")
            .WithSummary("Zugang mit Einmalpasswort anlegen und per E-Mail einladen")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapPost("/{id:guid}/accounts/{userId:guid}/reset-password", ResetPasswordAsync).WithName("ResetSubcontractorAccountPassword")
            .WithSummary("Neues Einmalpasswort und erneute Einladung per E-Mail; beendet alle Sitzungen")
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/{id:guid}/accounts/{userId:guid}/deactivate", (Guid id, Guid userId, AccountActions actions, CancellationToken ct) =>
            actions.SetActiveAsync(id, userId, false, ct)).WithName("DeactivateSubcontractorAccount").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/{id:guid}/accounts/{userId:guid}/activate", (Guid id, Guid userId, AccountActions actions, CancellationToken ct) =>
            actions.SetActiveAsync(id, userId, true, ct)).WithName("ActivateSubcontractorAccount").ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/shares/active", ActiveSharesAsync).WithName("ListActiveSubcontractorShares")
            .WithSummary("Alle laufenden und geplanten Freigaben (Ablaufdatum, bald ablaufende zuerst)");
        group.MapGet("/shares/{shareId:guid}/preview", PreviewAsync).WithName("PreviewSubcontractorShare")
            .WithSummary("So sieht der Subunternehmer die Baustelle (ohne den Besuch zu vermerken)").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapGet("/shares", ListSharesAsync).WithName("ListSubcontractorShares").WithSummary("Freigaben einer Bauakte (bauakteId)")
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPut("/shares/{shareId:guid}", SaveShareAsync).WithName("SaveSubcontractorShare")
            .WithSummary("Bauakte für einen Subunternehmer freigeben oder Freigabe ändern (Zeitraum, Bereiche, Dokumente)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapDelete("/shares/{shareId:guid}", DeleteShareAsync).WithName("DeleteSubcontractorShare").WithSummary("Freigabe beenden")
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPut("/shares/{shareId:guid}/appointments/{appointmentId:guid}", SaveAppointmentAsync).WithName("SaveSubcontractorAppointment")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        group.MapDelete("/shares/{shareId:guid}/appointments/{appointmentId:guid}", DeleteAppointmentAsync).WithName("DeleteSubcontractorAppointment")
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapGet("/shares/{shareId:guid}/messages", MessagesAsync).WithName("ListSubcontractorMessages")
            .WithSummary("Nachrichten zur Freigabe (markiert die des Subunternehmers als gelesen)").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/shares/{shareId:guid}/messages", ReplyAsync).WithName("ReplySubcontractorMessage")
            .WithSummary("Antwort des Büros an den Subunternehmer").ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Ok<List<SubcontractorListItem>>> ListAsync(EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var today = PortalScope.Day(clock);
        var list = await db.Set<Subcontractor>().AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancellationToken);
        var accounts = await db.Set<SubcontractorAccount>().AsNoTracking().GroupBy(a => a.SubcontractorId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        var shares = await db.Set<SubcontractorShare>().AsNoTracking()
            .Where(s => (s.ValidFrom == null || s.ValidFrom <= today) && (s.ValidUntil == null || s.ValidUntil >= today) && db.Set<Bauakte>().Any(b => b.Id == s.BauakteId))
            .GroupBy(s => s.SubcontractorId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        var unread = await db.Set<SubcontractorMessage>().AsNoTracking().Where(m => !m.FromOffice && m.ReadAt == null).GroupBy(m => m.SubcontractorId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
        return TypedResults.Ok(list.Select(s => new SubcontractorListItem(s.Id, s.Name, s.Trade, s.Email, s.Phone, s.IsActive,
            accounts.GetValueOrDefault(s.Id), shares.GetValueOrDefault(s.Id), unread.GetValueOrDefault(s.Id), s.Version, s.NotifyByEmail)).ToList());
    }

    private static async Task<Results<Ok<SubcontractorDetail>, ProblemHttpResult>> GetAsync(
        Guid id, EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken) =>
        await DetailAsync(id, db, clock, cancellationToken) is { } detail ? TypedResults.Ok(detail) : NotFound();

    internal static async Task<SubcontractorDetail?> DetailAsync(Guid id, EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var s = await db.Set<Subcontractor>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (s is null)
        {
            return null;
        }

        var accounts = await db.Set<SubcontractorAccount>().AsNoTracking().Where(a => a.SubcontractorId == id)
            .Join(db.Set<User>().AsNoTracking(), a => a.UserId, u => u.Id, (_, u) => u).OrderBy(u => u.DisplayName)
            .Select(u => new SubcontractorAccountResponse(u.Id, u.DisplayName, u.UserName, u.Email, u.IsActive, u.LastLoginAt))
            .ToListAsync(cancellationToken);
        var shares = await SharesAsync(db, clock, db.Set<SubcontractorShare>().Where(x => x.SubcontractorId == id), cancellationToken);
        return new SubcontractorDetail(s.Id, s.Name, s.Trade, s.Email, s.Phone, s.Notes, s.ContactId, s.SupplierId, s.IsActive, accounts, shares, s.Version,
            s.NotifyByEmail);
    }

    private static async Task<List<SubcontractorShareResponse>> SharesAsync(EstrichOneDbContext db, TimeProvider clock, IQueryable<SubcontractorShare> query,
        CancellationToken cancellationToken)
    {
        var today = PortalScope.Day(clock);
        var shares = await query.AsNoTracking().ToListAsync(cancellationToken);
        var bauakteIds = shares.Select(s => s.BauakteId).Distinct().ToList();
        var bauakten = await db.Set<Bauakte>().AsNoTracking().Where(b => bauakteIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, b => (b.Number, b.Title), cancellationToken);
        var firmIds = shares.Select(s => s.SubcontractorId).Distinct().ToList();
        var firms = await db.Set<Subcontractor>().AsNoTracking().Where(f => firmIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, cancellationToken);
        var shareIds = shares.Select(s => s.Id).ToList();
        var appointments = (await db.Set<SubcontractorAppointment>().AsNoTracking().Where(a => shareIds.Contains(a.ShareId))
            .OrderBy(a => a.Date).ThenBy(a => a.StartTime).ToListAsync(cancellationToken)).ToLookup(a => a.ShareId);
        var messages = (await db.Set<SubcontractorMessage>().AsNoTracking().Where(m => shareIds.Contains(m.ShareId))
            .Select(m => new { m.ShareId, m.FromOffice, m.ReadAt }).ToListAsync(cancellationToken)).ToLookup(m => m.ShareId);
        var accounts = (await db.Set<SubcontractorAccount>().AsNoTracking().Where(a => firmIds.Contains(a.SubcontractorId))
            .Select(a => new { a.UserId, a.SubcontractorId }).ToListAsync(cancellationToken)).ToLookup(a => a.SubcontractorId, a => a.UserId);
        var accountIds = accounts.SelectMany(g => g).ToList();
        var visits = await db.Set<SubcontractorVisit>().AsNoTracking().Where(v => accountIds.Contains(v.UserId) && bauakteIds.Contains(v.BauakteId))
            .ToListAsync(cancellationToken);
        DateTimeOffset? LastVisit(SubcontractorShare s) => visits.Where(v => v.BauakteId == s.BauakteId && accounts[s.SubcontractorId].Contains(v.UserId))
            .Select(v => (DateTimeOffset?)v.LastSeenAt).Max();
        return shares.Where(s => bauakten.ContainsKey(s.BauakteId)).Select(s => new SubcontractorShareResponse(
                s.Id, s.SubcontractorId, firms[s.SubcontractorId].Name, s.BauakteId, bauakten[s.BauakteId].Number, bauakten[s.BauakteId].Title,
                s.ValidFrom, s.ValidUntil, s.IsActiveOn(today) && firms[s.SubcontractorId].IsActive, s.ShowPlans, s.ShowDocuments, s.ShowInfo,
                s.ShowAppointments, s.ShowPhotos, s.AllowUpload, s.AllowMessages, s.Info, s.DocumentFileIds,
                appointments[s.Id].Select(a => new SubcontractorAppointmentResponse(a.Id, a.Date, a.EndDate, a.StartTime, a.EndTime, a.Title, a.Note, a.Version)).ToList(),
                messages[s.Id].Count(m => !m.FromOffice && m.ReadAt == null), messages[s.Id].Count(), s.Version,
                s.ValidUntil is { } until && until.DayNumber - today.DayNumber is >= 0 and <= 7 ? until.DayNumber - today.DayNumber : null,
                LastVisit(s), s.ValidFrom is { } from && from > today))
            .OrderBy(s => s.BauakteNumber).ToList();
    }

    private static async Task<Results<Ok<SubcontractorDetail>, ProblemHttpResult>> SaveAsync(
        Guid id, SaveSubcontractorRequest request, EstrichOneDbContext db, IAuditLog audit, ICurrentUser current, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.ContactId is { } contactId && !await db.Set<Contact>().AnyAsync(c => c.Id == contactId, cancellationToken))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Der verknüpfte Kontakt existiert nicht.");
        }

        var firm = await db.Set<Subcontractor>().SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        var created = firm is null;
        if (firm is null)
        {
            firm = Subcontractor.Create(id);
            db.Add(firm);
        }
        else if (request.Version is { } version && version != firm.Version)
        {
            return Problem(StatusCodes.Status412PreconditionFailed, "VERSION_CONFLICT", "Der Subunternehmer wurde inzwischen geändert. Bitte neu laden.");
        }

        try
        {
            firm.Update(request.Name, request.Trade, request.Email, request.Phone, request.Notes, request.ContactId, request.SupplierId);
        }
        catch (ArgumentException exception)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", exception.Message);
        }

        firm.SetActive(request.IsActive);
        firm.SetNotifications(request.NotifyByEmail);
        audit.Record(created ? "subcontractors.created" : "subcontractors.updated", current.UserId, "subcontractor", id.ToString(),
            new Dictionary<string, string?> { ["name"] = firm.Name, ["active"] = firm.IsActive ? "true" : "false" });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await DetailAsync(id, db, clock, cancellationToken))!);
    }

    private static async Task<Results<Created<SubcontractorAccountCreated>, ProblemHttpResult>> CreateAccountAsync(
        Guid id, CreateSubcontractorAccountRequest request, EstrichOneDbContext db, IUserOnboarding onboarding, IMailService mail, IAuditLog audit,
        ICurrentUser current, TimeProvider clock, HttpRequest http, CancellationToken cancellationToken)
    {
        var firm = await db.Set<Subcontractor>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (firm is null)
        {
            return NotFound();
        }

        var userName = string.IsNullOrWhiteSpace(request.UserName) ? request.Email.Trim() : request.UserName.Trim();
        var account = await onboarding.CreateAccountAsync(request.DisplayName, userName, request.Email, [PortalRoles.SubcontractorRoleId], cancellationToken);
        if (account.ErrorCode is { } code)
        {
            return Problem(code == "USER_EXISTS" ? StatusCodes.Status409Conflict : StatusCodes.Status422UnprocessableEntity, code,
                account.Error ?? "Der Zugang konnte nicht angelegt werden.");
        }

        var user = await db.Set<User>().SingleAsync(u => u.Id == account.UserId, cancellationToken);
        user.MarkAsPortalUser();
        db.Add(SubcontractorAccount.Create(user.Id, firm.Id, clock.GetUtcNow()));
        audit.Record("subcontractors.account_created", current.UserId, "subcontractor", id.ToString(),
            new Dictionary<string, string?> { ["user"] = user.Id.ToString() });
        await db.SaveChangesAsync(cancellationToken);

        var portalUrl = $"{onboarding.ServerUrl(http).TrimEnd('/')}/portal";
        var emailed = await InviteAsync(mail, user, firm, account.Password!, portalUrl, cancellationToken);
        return TypedResults.Created($"/api/v1/subcontractors/{id}", new SubcontractorAccountCreated(
            new SubcontractorAccountResponse(user.Id, user.DisplayName, user.UserName, user.Email, user.IsActive, user.LastLoginAt),
            account.Password!, emailed, portalUrl));
    }

    private static async Task<Results<Ok<SubcontractorAccountCreated>, ProblemHttpResult>> ResetPasswordAsync(
        Guid id, Guid userId, EstrichOneDbContext db, IUserOnboarding onboarding, IMailService mail, HttpRequest http, CancellationToken cancellationToken)
    {
        var firm = await db.Set<Subcontractor>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (firm is null || !await db.Set<SubcontractorAccount>().AnyAsync(a => a.UserId == userId && a.SubcontractorId == id, cancellationToken))
        {
            return NotFound();
        }

        var account = await onboarding.NewPasswordAsync(userId, cancellationToken);
        if (account.ErrorCode is { } code)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, code, account.Error ?? "Kein neues Passwort möglich.");
        }

        await db.SaveChangesAsync(cancellationToken);
        var user = await db.Set<User>().AsNoTracking().SingleAsync(u => u.Id == userId, cancellationToken);
        var portalUrl = $"{onboarding.ServerUrl(http).TrimEnd('/')}/portal";
        var emailed = await InviteAsync(mail, user, firm, account.Password!, portalUrl, cancellationToken);
        return TypedResults.Ok(new SubcontractorAccountCreated(
            new SubcontractorAccountResponse(user.Id, user.DisplayName, user.UserName, user.Email, user.IsActive, user.LastLoginAt),
            account.Password!, emailed, portalUrl));
    }

    private static async Task<bool> InviteAsync(IMailService mail, User user, Subcontractor firm, string password, string portalUrl,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            return false;
        }

        try
        {
            return await mail.QueueTemplateAsync(MailTemplateKeys.SubcontractorInvitation, user.Email, new Dictionary<string, string?>
            {
                ["name"] = user.DisplayName, ["subunternehmer"] = firm.Name, ["benutzername"] = user.UserName, ["passwort"] = password, ["link"] = portalUrl,
            }, $"user:{user.Id}", cancellationToken: cancellationToken) is not null;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static async Task<Results<Ok<List<SubcontractorShareResponse>>, ProblemHttpResult>> ListSharesAsync(
        [FromQuery] Guid bauakteId, EstrichOneDbContext db, IBauakteAccess access, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(bauakteId, cancellationToken))
        {
            return BauakteWriteProblems.NotFound();
        }

        return TypedResults.Ok(await SharesAsync(db, clock, db.Set<SubcontractorShare>().Where(s => s.BauakteId == bauakteId), cancellationToken));
    }

    private static async Task<Results<Ok<SubcontractorShareResponse>, ProblemHttpResult>> SaveShareAsync(
        Guid shareId, SaveShareRequest request, EstrichOneDbContext db, IBauakteAccess access, IBauakteHistory history, IPortalFiles files,
        ICurrentUser current, TimeProvider clock, PortalMail mail, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(request.BauakteId, cancellationToken))
        {
            return BauakteWriteProblems.NotFound();
        }

        var firm = await db.Set<Subcontractor>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == request.SubcontractorId, cancellationToken);
        if (firm is null)
        {
            return NotFound();
        }

        // Einzelne Dokumente: nur Dokumente dieser Bauakte, keine Belege mit Preisen (Angebot, Auftrag, Rechnung).
        var wanted = (request.DocumentFileIds ?? []).Distinct().ToList();
        if (wanted.Count > 0)
        {
            var documents = (await files.ListAsync(request.BauakteId, cancellationToken)).Where(f => f.Kind == "document").ToDictionary(f => f.Id);
            if (wanted.Any(w => !documents.ContainsKey(w)))
            {
                return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Mindestens ein Dokument gehört nicht zu dieser Bauakte.");
            }

            if (wanted.Any(w => documents[w].Category is "offer" or "order" or "invoice"))
            {
                return Problem(StatusCodes.Status422UnprocessableEntity, "DOCUMENT_NOT_SHAREABLE",
                    "Angebote, Aufträge und Rechnungen enthalten Preise und können nicht für Subunternehmer freigegeben werden.");
            }
        }

        var share = await db.Set<SubcontractorShare>().SingleOrDefaultAsync(s => s.Id == shareId, cancellationToken);
        var created = share is null;
        var before = share?.DocumentFileIds.ToHashSet() ?? [];
        var documentsBefore = share?.ShowDocuments ?? false;
        if (share is null)
        {
            if (await db.Set<SubcontractorShare>().AnyAsync(s => s.SubcontractorId == request.SubcontractorId && s.BauakteId == request.BauakteId, cancellationToken))
            {
                return Problem(StatusCodes.Status409Conflict, "SHARE_EXISTS", "Diese Bauakte ist für den Subunternehmer bereits freigegeben. Bitte die bestehende Freigabe ändern.");
            }

            share = SubcontractorShare.Create(shareId, request.SubcontractorId, request.BauakteId, current.UserId);
            db.Add(share);
        }
        else if (share.SubcontractorId != request.SubcontractorId || share.BauakteId != request.BauakteId)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Subunternehmer und Bauakte einer Freigabe sind fest.");
        }
        else if (request.Version is { } version && version != share.Version)
        {
            return Problem(StatusCodes.Status412PreconditionFailed, "VERSION_CONFLICT", "Die Freigabe wurde inzwischen geändert. Bitte neu laden.");
        }

        try
        {
            share.Update(request.ValidFrom, request.ValidUntil, request.ShowPlans, request.ShowDocuments, request.ShowInfo, request.ShowAppointments,
                request.ShowPhotos, request.AllowUpload, request.AllowMessages, request.Info, wanted);
        }
        catch (ArgumentException exception)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", exception.Message);
        }

        history.Record(share.BauakteId, created ? BauakteHistoryActions.SubcontractorShared : BauakteHistoryActions.SubcontractorShareChanged,
            new Dictionary<string, string?>
            {
                ["subcontractor"] = firm.Name, ["share"] = share.Id.ToString(),
                ["from"] = share.ValidFrom?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["until"] = share.ValidUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["areas"] = Areas(share),
            });
        if (created)
        {
            // Ab jetzt meldet „Neue Dokumente“ nur, was nach der Freigabe dazukommt (die Einladung zur Baustelle geht gleich raus).
            share.Notified(clock.GetUtcNow());
        }

        await db.SaveChangesAsync(cancellationToken);
        var firmEntity = await db.Set<Subcontractor>().AsNoTracking().SingleAsync(s => s.Id == share.SubcontractorId, cancellationToken);
        var today = PortalScope.Day(clock);
        if (share.IsActiveOn(today) || share.ValidFrom > today)
        {
            if (created)
            {
                await mail.SharedAsync(firmEntity, share, cancellationToken);
            }
            else if (share.ShowDocuments && share.IsActiveOn(today))
            {
                // Neu freigegebene Dokumente sofort melden (sie sind meist älter als die letzte Meldung).
                var added = share.DocumentFileIds.Where(id => !documentsBefore || !before.Contains(id)).ToHashSet();
                if (added.Count > 0)
                {
                    var names = (await files.ListAsync(share.BauakteId, cancellationToken)).Where(f => added.Contains(f.Id)).Select(f => f.Name).ToList();
                    if (names.Count > 0)
                    {
                        await mail.DocumentsAsync(firmEntity, share, names, cancellationToken);
                    }
                }
            }
        }

        return TypedResults.Ok((await SharesAsync(db, clock, db.Set<SubcontractorShare>().Where(s => s.Id == share.Id), cancellationToken)).Single());
    }

    /// <summary>Freigegebene Bereiche als Text für den Verlauf.</summary>
    internal static string Areas(SubcontractorShare share)
    {
        var areas = new List<string>();
        if (share.ShowPlans) areas.Add("Pläne");
        if (share.ShowDocuments) areas.Add($"Dokumente ({share.DocumentFileIds.Count})");
        if (share.ShowInfo) areas.Add("Infos und Hinweise");
        if (share.ShowAppointments) areas.Add("Termine");
        if (share.ShowPhotos) areas.Add("Fotos");
        if (share.AllowUpload) areas.Add("Upload");
        if (share.AllowMessages) areas.Add("Nachrichten");
        return areas.Count == 0 ? "nur Adresse und Ansprechpartner" : string.Join(", ", areas);
    }

    private static async Task<Ok<List<SubcontractorShareResponse>>> ActiveSharesAsync(EstrichOneDbContext db, IBauakteAccess access, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var today = PortalScope.Day(clock);
        var visible = await access.VisibleAsync(db.Set<Bauakte>(), cancellationToken);
        var shares = await SharesAsync(db, clock, db.Set<SubcontractorShare>().Where(s => (s.ValidUntil == null || s.ValidUntil >= today)
            && visible.Any(b => b.Id == s.BauakteId)), cancellationToken);
        return TypedResults.Ok(shares.OrderBy(s => s.EndsInDays is null ? 1 : 0).ThenBy(s => s.ValidUntil ?? DateOnly.MaxValue)
            .ThenBy(s => s.SubcontractorName).ThenBy(s => s.BauakteNumber).ToList());
    }

    private static async Task<Results<Ok<PortalSiteDetail>, ProblemHttpResult>> PreviewAsync(Guid shareId, EstrichOneDbContext db, IBauakteAccess access,
        PortalView view, CancellationToken cancellationToken)
    {
        var share = await db.Set<SubcontractorShare>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == shareId, cancellationToken);
        if (share is null || !await access.CanReadAsync(share.BauakteId, cancellationToken))
        {
            return ShareNotFound();
        }

        return TypedResults.Ok(await view.DetailAsync(share, DateTimeOffset.MaxValue, cancellationToken));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteShareAsync(
        Guid shareId, EstrichOneDbContext db, IBauakteAccess access, IBauakteHistory history, CancellationToken cancellationToken)
    {
        var share = await db.Set<SubcontractorShare>().SingleOrDefaultAsync(s => s.Id == shareId, cancellationToken);
        if (share is null || !await access.CanReadAsync(share.BauakteId, cancellationToken))
        {
            return ShareNotFound();
        }

        var name = await db.Set<Subcontractor>().Where(s => s.Id == share.SubcontractorId).Select(s => s.Name).SingleAsync(cancellationToken);
        db.Remove(share);
        history.Record(share.BauakteId, BauakteHistoryActions.SubcontractorUnshared, new Dictionary<string, string?> { ["subcontractor"] = name });
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<SubcontractorAppointmentResponse>, ProblemHttpResult>> SaveAppointmentAsync(
        Guid shareId, Guid appointmentId, SaveAppointmentRequest request, EstrichOneDbContext db, IBauakteAccess access, CancellationToken cancellationToken)
    {
        var share = await db.Set<SubcontractorShare>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == shareId, cancellationToken);
        if (share is null || !await access.CanReadAsync(share.BauakteId, cancellationToken))
        {
            return ShareNotFound();
        }

        var appointment = await db.Set<SubcontractorAppointment>().SingleOrDefaultAsync(a => a.Id == appointmentId, cancellationToken);
        if (appointment is null)
        {
            appointment = SubcontractorAppointment.Create(appointmentId, shareId);
            db.Add(appointment);
        }
        else if (appointment.ShareId != shareId)
        {
            return Problem(StatusCodes.Status404NotFound, "APPOINTMENT_NOT_FOUND", "Termin nicht gefunden.");
        }

        try
        {
            appointment.Update(request.Date, request.EndDate, request.StartTime, request.EndTime, request.Title, request.Note);
        }
        catch (ArgumentException exception)
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", exception.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new SubcontractorAppointmentResponse(appointment.Id, appointment.Date, appointment.EndDate, appointment.StartTime,
            appointment.EndTime, appointment.Title, appointment.Note, appointment.Version));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAppointmentAsync(
        Guid shareId, Guid appointmentId, EstrichOneDbContext db, IBauakteAccess access, CancellationToken cancellationToken)
    {
        var share = await db.Set<SubcontractorShare>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == shareId, cancellationToken);
        var appointment = await db.Set<SubcontractorAppointment>().SingleOrDefaultAsync(a => a.Id == appointmentId && a.ShareId == shareId, cancellationToken);
        if (share is null || appointment is null || !await access.CanReadAsync(share.BauakteId, cancellationToken))
        {
            return Problem(StatusCodes.Status404NotFound, "APPOINTMENT_NOT_FOUND", "Termin nicht gefunden.");
        }

        db.Remove(appointment);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<List<SubcontractorMessageResponse>>, ProblemHttpResult>> MessagesAsync(
        Guid shareId, EstrichOneDbContext db, IBauakteAccess access, TimeProvider clock, CancellationToken cancellationToken)
    {
        var share = await db.Set<SubcontractorShare>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == shareId, cancellationToken);
        if (share is null || !await access.CanReadAsync(share.BauakteId, cancellationToken))
        {
            return ShareNotFound();
        }

        var messages = await db.Set<SubcontractorMessage>().Where(m => m.ShareId == shareId).OrderBy(m => m.CreatedAt).ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();
        foreach (var message in messages.Where(m => !m.FromOffice && m.ReadAt is null))
        {
            message.MarkRead(now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await MessageResponsesAsync(db, messages, cancellationToken));
    }

    private static async Task<Results<Ok<List<SubcontractorMessageResponse>>, ProblemHttpResult>> ReplyAsync(
        Guid shareId, OfficeMessageRequest request, EstrichOneDbContext db, IBauakteAccess access, ICurrentUser current, TimeProvider clock,
        PortalMail mail, CancellationToken cancellationToken)
    {
        var share = await db.Set<SubcontractorShare>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == shareId, cancellationToken);
        if (share is null || !await access.CanReadAsync(share.BauakteId, cancellationToken))
        {
            return ShareNotFound();
        }

        if (string.IsNullOrWhiteSpace(request.Text))
        {
            return Problem(StatusCodes.Status422UnprocessableEntity, "VALIDATION_FAILED", "Bitte eine Nachricht eingeben.");
        }

        db.Add(SubcontractorMessage.Create(Guid.CreateVersion7(clock.GetUtcNow()), share, current.UserId, fromOffice: true, request.Text, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        var firm = await db.Set<Subcontractor>().AsNoTracking().SingleAsync(s => s.Id == share.SubcontractorId, cancellationToken);
        if (share.IsActiveOn(PortalScope.Day(clock)))
        {
            await mail.ReplyAsync(firm, share, cancellationToken);
        }
        var messages = await db.Set<SubcontractorMessage>().AsNoTracking().Where(m => m.ShareId == shareId).OrderBy(m => m.CreatedAt).ToListAsync(cancellationToken);
        return TypedResults.Ok(await MessageResponsesAsync(db, messages, cancellationToken));
    }

    private static async Task<List<SubcontractorMessageResponse>> MessageResponsesAsync(EstrichOneDbContext db, List<SubcontractorMessage> messages,
        CancellationToken cancellationToken)
    {
        var authors = messages.Select(m => m.AuthorUserId).Distinct().ToList();
        var names = await db.Set<User>().AsNoTracking().Where(u => authors.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        return messages.Select(m => new SubcontractorMessageResponse(m.Id, m.FromOffice, m.AuthorUserId, names.GetValueOrDefault(m.AuthorUserId, "?"), m.Text,
            m.CreatedAt, m.ReadAt)).ToList();
    }

    private static ProblemHttpResult NotFound() => Problem(StatusCodes.Status404NotFound, "SUBCONTRACTOR_NOT_FOUND", "Subunternehmer nicht gefunden.");

    private static ProblemHttpResult ShareNotFound() => Problem(StatusCodes.Status404NotFound, "SHARE_NOT_FOUND", "Freigabe nicht gefunden.");

    internal static ProblemHttpResult Problem(int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
}

/// <summary>Zugänge sperren und entsperren (sperren beendet alle Sitzungen sofort).</summary>
internal sealed class AccountActions(EstrichOneDbContext db, IUserAccounts accounts, IAuditLog audit, ICurrentUser current)
{
    public async Task<Results<Ok<SubcontractorAccountResponse>, ProblemHttpResult>> SetActiveAsync(Guid id, Guid userId, bool active,
        CancellationToken cancellationToken)
    {
        if (!await db.Set<SubcontractorAccount>().AnyAsync(a => a.UserId == userId && a.SubcontractorId == id, cancellationToken))
        {
            return SubcontractorEndpoints.Problem(StatusCodes.Status404NotFound, "USER_NOT_FOUND", "Zugang nicht gefunden.");
        }

        await accounts.SetActiveAsync(userId, active, cancellationToken);
        audit.Record(active ? "subcontractors.account_activated" : "subcontractors.account_deactivated", current.UserId, "subcontractor", id.ToString(),
            new Dictionary<string, string?> { ["user"] = userId.ToString() });
        await db.SaveChangesAsync(cancellationToken);
        var user = await db.Set<User>().AsNoTracking().SingleAsync(u => u.Id == userId, cancellationToken);
        return TypedResults.Ok(new SubcontractorAccountResponse(user.Id, user.DisplayName, user.UserName, user.Email, user.IsActive, user.LastLoginAt));
    }
}

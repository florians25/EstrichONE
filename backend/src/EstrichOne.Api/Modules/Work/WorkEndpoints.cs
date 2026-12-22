using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Work;

public sealed record CreateWorkItemRequest(
    [property: Required] Guid Id,
    Guid? BauakteId,
    WorkItemKind Kind,
    [property: Required, MaxLength(200)] string Title,
    [property: MaxLength(4000)] string? Description,
    DateOnly? DueDate,
    Guid? AssigneeUserId);

/// <summary>Nur gesetzte Felder werden geändert; <c>ClearDueDate</c>/<c>Unassign</c> leeren ausdrücklich.</summary>
public sealed record UpdateWorkItemRequest(
    [property: MaxLength(200)] string? Title,
    [property: MaxLength(4000)] string? Description,
    DateOnly? DueDate,
    bool ClearDueDate,
    Guid? AssigneeUserId,
    bool Unassign,
    WorkItemStatus? Status);

/// <summary>Aufgaben und Mängel für Web und Desktop. Die Apps nutzen den Sync (gleiche Regeln).</summary>
internal static class WorkEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/bauakten/{id:guid}/work-items", ListForBauakteAsync).WithName("ListBauakteWorkItems").WithTags("Aufgaben")
            .ProducesProblem(StatusCodes.Status404NotFound).RequirePermission(Permissions.WorkRead).RequireModule(AppModules.Tasks, AppModules.Defects);

        var group = api.MapGroup("/work-items").WithTags("Aufgaben").RequireModule(AppModules.Tasks, AppModules.Defects);
        group.MapGet("/mine", MineAsync).WithName("ListMyWorkItems").WithSummary("Offene Aufgaben, die mir zugewiesen sind")
            .RequirePermission(Permissions.WorkRead);
        group.MapPost("/", CreateAsync).WithName("CreateWorkItem").ProducesProblem(StatusCodes.Status403Forbidden).WithSummary("Aufgabe oder Mangel anlegen (idempotent über die ID)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).RequirePermission(Permissions.WorkEdit);
        group.MapPatch("/{id:guid}", UpdateAsync).WithName("UpdateWorkItem").ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.WorkEdit);
    }

    /// <summary>Arten, deren Modul eingeschaltet ist (Aufgaben, Mängel).</summary>
    internal static async Task<WorkItemKind[]> EnabledKindsAsync(ISystemSettings settings, CancellationToken cancellationToken)
    {
        var modules = (await settings.GetAsync(cancellationToken)).Modules;
        var kinds = new List<WorkItemKind>(2);
        if (modules.Tasks)
        {
            kinds.Add(WorkItemKind.Task);
        }

        if (modules.Defects)
        {
            kinds.Add(WorkItemKind.Defect);
        }

        return [.. kinds];
    }

    private static async Task<Results<Ok<List<WorkItemDto>>, ProblemHttpResult>> ListForBauakteAsync(
        Guid id, IBauakteAccess access, EstrichOneDbContext db, ISystemSettings settings, CancellationToken cancellationToken)
    {
        if (!await access.CanReadAsync(id, cancellationToken))
        {
            return BauakteNotFound();
        }

        var kinds = await EnabledKindsAsync(settings, cancellationToken);
        var items = await db.Set<WorkItem>().AsNoTracking().Where(w => w.BauakteId == id && kinds.Contains(w.Kind))
            .OrderBy(w => w.Status == WorkItemStatus.Done).ThenBy(w => w.DueDate == null).ThenBy(w => w.DueDate).ThenBy(w => w.Title)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(items.Select(WorkItemDto.From).ToList());
    }

    private static async Task<Ok<List<WorkItemDto>>> MineAsync(
        EstrichOneDbContext db, ICurrentUser currentUser, ISystemSettings settings, CancellationToken cancellationToken)
    {
        var kinds = await EnabledKindsAsync(settings, cancellationToken);
        var items = await db.Set<WorkItem>().AsNoTracking()
            .Where(w => w.AssigneeUserId == currentUser.UserId && w.Status != WorkItemStatus.Done && kinds.Contains(w.Kind))
            .OrderBy(w => w.DueDate == null).ThenBy(w => w.DueDate).Take(200).ToListAsync(cancellationToken);
        return TypedResults.Ok(items.Select(WorkItemDto.From).ToList());
    }

    /// <summary>Neuer Mangel einer Bauakte: optional als Karte in die verknüpfte Teams-Unterhaltung.</summary>
    internal static void PublishDefect(Teams.Exports.ITeamsIntegration teams, WorkItem item)
    {
        if (item.Kind == WorkItemKind.Defect && item.BauakteId is { } bauakteId)
        {
            teams.Publish(new Teams.Exports.TeamsEvent(bauakteId, Teams.Exports.TeamsEventKind.DefectCreated,
                $"{item.Number} {item.Title}".Trim(), Link: $"/bauakten/{bauakteId}"));
        }
    }

    private static async Task<Results<Created<WorkItemDto>, Ok<WorkItemDto>, ProblemHttpResult>> CreateAsync(
        CreateWorkItemRequest request, IBauakteAccess access, IBauakteHistory history, ICurrentUser currentUser, EstrichOneDbContext db,
        INotifier notifier, IBauakteReportSource bauakten, ISystemSettings settings, INumberRanges numberRanges, Teams.Exports.ITeamsIntegration teams,
        CancellationToken cancellationToken)
    {
        if (!(await EnabledKindsAsync(settings, cancellationToken)).Contains(request.Kind))
        {
            var key = request.Kind == WorkItemKind.Defect ? AppModules.Defects : AppModules.Tasks;
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Modul deaktiviert",
                detail: $"Das Modul „{AppModules.Find(key)!.Title}“ ist deaktiviert (Einstellungen › Module).",
                extensions: new Dictionary<string, object?> { ["code"] = AppModules.DisabledCode, ["module"] = key });
        }

        if (request.BauakteId is { } bauakteId && !await access.CanReadAsync(bauakteId, cancellationToken))
        {
            return BauakteNotFound();
        }

        if (request.BauakteId is { } writable && !await access.CanWriteAsync(writable, cancellationToken))
        {
            return BauakteWriteProblems.NotAssigned();
        }

        var existing = await db.Set<WorkItem>().IgnoreQueryFilters([QueryFilters.NotDeleted]).AsNoTracking().SingleOrDefaultAsync(w => w.Id == request.Id, cancellationToken);
        if (existing is not null)
        {
            return existing.CreatedByUserId == currentUser.UserId
                ? TypedResults.Ok(WorkItemDto.From(existing))
                : TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "ID bereits vergeben", extensions: new Dictionary<string, object?> { ["code"] = "ID_CONFLICT" });
        }

        if (request.AssigneeUserId is { } assignee && !await db.Set<User>().AnyAsync(u => u.Id == assignee && u.IsActive && !u.IsPortalUser, cancellationToken))
        {
            return Validation("Der zugewiesene Benutzer existiert nicht oder ist gesperrt.");
        }

        WorkItem item;
        try
        {
            item = WorkItem.Create(request.Id, request.Kind, request.Title, currentUser.UserId, request.BauakteId);
            item.Update(item.Title, Clean(request.Description), request.DueDate, request.AssigneeUserId);
        }
        catch (ArgumentException exception)
        {
            return Validation(exception.Message);
        }

        item.SetNumber(await numberRanges.NextAsync(WorkItem.NumberRange(item.Kind), cancellationToken));
        db.Add(item);
        if (request.BauakteId is { } owner)
        {
            history.Record(owner, BauakteHistoryActions.WorkItemCreated, new Dictionary<string, string?> { ["kind"] = item.Kind.ToString() });
        }

        await db.SaveChangesAsync(cancellationToken);
        await NotifyAssignedAsync(item, null, notifier, bauakten, cancellationToken);
        PublishDefect(teams, item);
        return TypedResults.Created($"/api/v1/work-items/{item.Id}", WorkItemDto.From(item));
    }

    private static async Task<Results<Ok<WorkItemDto>, ProblemHttpResult>> UpdateAsync(
        Guid id, UpdateWorkItemRequest request, IBauakteAccess access, IBauakteHistory history, EstrichOneDbContext db, TimeProvider clock,
        INotifier notifier, IBauakteReportSource bauakten, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        var item = await db.Set<WorkItem>().SingleOrDefaultAsync(w => w.Id == id, cancellationToken);
        if (item is null || (item.BauakteId is { } bauakteId && !await access.CanReadAsync(bauakteId, cancellationToken)))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Aufgabe nicht gefunden",
                extensions: new Dictionary<string, object?> { ["code"] = "NOT_FOUND" });
        }

        // Wer die Aufgabe zugewiesen bekommen hat, darf sie bearbeiten (z. B. erledigen) – auch ohne Zuteilung zur Bauakte.
        if (item.BauakteId is { } itemBauakte && item.AssigneeUserId != currentUser.UserId && !await access.CanWriteAsync(itemBauakte, cancellationToken))
        {
            return BauakteWriteProblems.NotAssigned();
        }

        var previousAssignee = item.AssigneeUserId;
        var assignee = request.Unassign ? null : request.AssigneeUserId ?? item.AssigneeUserId;
        if (request.AssigneeUserId is { } newAssignee && !await db.Set<User>().AnyAsync(u => u.Id == newAssignee && u.IsActive && !u.IsPortalUser, cancellationToken))
        {
            return Validation("Der zugewiesene Benutzer existiert nicht oder ist gesperrt.");
        }

        try
        {
            item.Update(request.Title ?? item.Title, request.Description is null ? item.Description : Clean(request.Description),
                request.ClearDueDate ? null : request.DueDate ?? item.DueDate, assignee);
            if (request.Status is { } status)
            {
                var wasDone = item.Status == WorkItemStatus.Done;
                item.ChangeStatus(status, clock.GetUtcNow());
                if (!wasDone && status == WorkItemStatus.Done && item.BauakteId is { } owner)
                {
                    history.Record(owner, BauakteHistoryActions.WorkItemDone, new Dictionary<string, string?> { ["kind"] = item.Kind.ToString() });
                }
            }
        }
        catch (ArgumentException exception)
        {
            return Validation(exception.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        await NotifyAssignedAsync(item, previousAssignee, notifier, bauakten, cancellationToken);
        return TypedResults.Ok(WorkItemDto.From(item));
    }

    /// <summary>Neu zugewiesene Person benachrichtigen (nur Titel und Bauakte, nie die Beschreibung).</summary>
    internal static async Task NotifyAssignedAsync(WorkItem item, Guid? previousAssignee, INotifier notifier, IBauakteReportSource bauakten,
        CancellationToken cancellationToken)
    {
        if (item.AssigneeUserId is not { } assignee || assignee == previousAssignee || item.Status == WorkItemStatus.Done)
        {
            return;
        }

        var info = item.BauakteId is { } id ? await bauakten.GetAsync(id, cancellationToken) : null;
        var defect = item.Kind == WorkItemKind.Defect;
        await notifier.NotifyAsync([assignee], new NotificationRequest(NotificationCategory.Work,
            defect ? "Mangel zugewiesen" : "Aufgabe zugewiesen",
            info is null ? item.Title : $"{item.Title}, {info.Number} {info.Title}".Trim(),
            item.BauakteId is { } b ? $"/bauakten/{b}" : "/start", "workItem", item.Id, defect ? NotificationUrgency.High : NotificationUrgency.Normal,
            Event: NotificationEvents.WorkAssigned), cancellationToken);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static ProblemHttpResult BauakteNotFound() => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound,
        title: "Bauakte nicht gefunden", extensions: new Dictionary<string, object?> { ["code"] = "BAUAKTE_NOT_FOUND" });

    private static ProblemHttpResult Validation(string detail) => TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity,
        title: "Ungültige Angaben", detail: detail, extensions: new Dictionary<string, object?> { ["code"] = "VALIDATION_FAILED" });
}

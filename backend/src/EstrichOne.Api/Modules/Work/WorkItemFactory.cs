using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Work.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Work;

internal sealed class WorkItemFactory(EstrichOneDbContext db, ISystemSettings settings, INumberRanges numbers, IAuditLog audit, INotifier notifier,
    IBauakteReportSource bauakten) : IWorkItemFactory
{
    public async Task<Guid?> CreateTaskAsync(Guid bauakteId, string title, string? description, DateOnly? dueDate, Guid? assigneeUserId, Guid createdByUserId,
        string source, CancellationToken cancellationToken)
    {
        if (!(await settings.GetAsync(cancellationToken)).Modules.Tasks)
        {
            return null;
        }

        // Gesperrte oder gelöschte Personen erhalten keine Aufgaben; die Aufgabe bleibt dann ohne Zuweisung sichtbar.
        var assignee = assigneeUserId is { } id && await db.Set<User>().AnyAsync(u => u.Id == id && u.IsActive && !u.IsPortalUser, cancellationToken) ? assigneeUserId : null;
        var item = WorkItem.Create(Guid.CreateVersion7(), WorkItemKind.Task, title.Length > 200 ? title[..200] : title, createdByUserId, bauakteId);
        item.Update(item.Title, string.IsNullOrWhiteSpace(description) ? null : description.Trim(), dueDate, assignee);
        item.SetNumber(await numbers.NextAsync(WorkItem.NumberRange(WorkItemKind.Task), cancellationToken));
        db.Add(item);
        audit.Record($"bauakte.{BauakteHistoryActions.WorkItemCreated}", null, "bauakte", bauakteId.ToString(), new Dictionary<string, string?>
        {
            ["kind"] = nameof(WorkItemKind.Task), ["automation"] = source,
        });
        await db.SaveChangesAsync(cancellationToken);
        await WorkEndpoints.NotifyAssignedAsync(item, null, notifier, bauakten, cancellationToken);
        return item.Id;
    }
}

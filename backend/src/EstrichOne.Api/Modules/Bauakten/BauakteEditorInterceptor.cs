using System.Security.Claims;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EstrichOne.Api.Modules.Bauakten;

/// <summary>
/// Hält fest, wer eine Bauakte angelegt und zuletzt geändert hat, zentral für alle Wege (Web, Apps über die Synchronisation,
/// Import, Übernahme einer Anfrage). Der Name wird mitgespeichert, damit die Apps ihn auch offline anzeigen können.
/// Änderungen ohne angemeldeten Benutzer (Hintergrundaufträge wie die Standortermittlung) lassen den letzten Bearbeiter stehen.
/// </summary>
internal sealed class BauakteEditorInterceptor(IHttpContextAccessor http) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ApplyAsync(eventData.Context, sync: true, CancellationToken.None).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await ApplyAsync(eventData.Context, sync: false, cancellationToken);
        return result;
    }

    private async Task ApplyAsync(DbContext? context, bool sync, CancellationToken cancellationToken)
    {
        if (context is null)
        {
            return;
        }

        var entries = context.ChangeTracker.Entries<Bauakte>()
            .Where(e => e.State is EntityState.Added || (e.State is EntityState.Modified && e.Entity.DeletedAt is null))
            .ToList();
        if (entries.Count == 0)
        {
            return;
        }

        var editor = CurrentUserId();
        var ids = entries.Where(e => e.State is EntityState.Added).Select(e => e.Entity.CreatedByUserId)
            .Concat(editor is { } id ? [id] : []).Distinct().ToList();
        var query = context.Set<User>().AsNoTracking().Where(u => ids.Contains(u.Id)).Select(u => new { u.Id, u.DisplayName });
        var names = (sync ? query.ToList() : await query.ToListAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.DisplayName);

        foreach (var entry in entries)
        {
            if (entry.State is EntityState.Added)
            {
                entry.Entity.StampCreator(names.GetValueOrDefault(entry.Entity.CreatedByUserId));
            }
            else if (editor is { } userId)
            {
                entry.Entity.StampEditor(userId, names.GetValueOrDefault(userId));
            }
        }
    }

    private Guid? CurrentUserId() =>
        Guid.TryParse(http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}

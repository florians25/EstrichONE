using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Einsätze für die automatischen Statuswechsel „Geplant“ und „In Ausführung“ (Bauakten-Modul).</summary>
internal sealed class PlanningSchedule(EstrichOneDbContext db) : IBauakteScheduleSource
{
    public async Task<IReadOnlyList<Guid>> ScheduledOnAsync(DateOnly day, CancellationToken cancellationToken) =>
        await db.Set<Assignment>().AsNoTracking().Where(a => a.Day == day).Select(a => a.BauakteId).Distinct().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> WithAssignmentsAsync(IReadOnlyCollection<Guid> bauakteIds, CancellationToken cancellationToken) =>
        bauakteIds.Count == 0 ? []
            : await db.Set<Assignment>().AsNoTracking().Where(a => bauakteIds.Contains(a.BauakteId)).Select(a => a.BauakteId).Distinct()
                .ToListAsync(cancellationToken);
}

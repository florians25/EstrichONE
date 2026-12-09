using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Bauakten;

internal sealed class BauakteSiteConditionsSource(EstrichOneDbContext db, IValueLists valueLists) : IBauakteSiteConditions
{
    public async Task<IReadOnlyDictionary<Guid, BauakteSiteConditions>> GetAsync(IReadOnlyCollection<Guid> bauakteIds, CancellationToken cancellationToken)
    {
        var ids = bauakteIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, BauakteSiteConditions>();
        }

        var projects = await db.Set<Bauakte>().AsNoTracking().Where(b => ids.Contains(b.Id)).Select(b => new { b.Id, b.Project }).ToListAsync(cancellationToken);
        var lists = await valueLists.GetAllAsync(cancellationToken);
        return projects.ToDictionary(p => p.Id, p => new BauakteSiteConditions(p.Project.DesiredDate, SiteConditions.Of(p.Project, lists)));
    }
}

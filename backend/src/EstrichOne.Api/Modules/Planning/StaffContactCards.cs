using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Planning.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

internal sealed class StaffContactCards(EstrichOneDbContext db) : IStaffContactCards
{
    public async Task<StaffContactCard?> ForUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Set<Employee>().AsNoTracking().Where(e => e.UserId == userId)
            .Select(e => new StaffContactCard(e.JobTitle, e.Phone, e.Mobile, e.Email)).FirstOrDefaultAsync(cancellationToken);
}

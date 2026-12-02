using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Subcontractors;

/// <summary>
/// Was ein angemeldetes Portalkonto sehen darf: die eigene Firma (aktiv) und deren Freigaben, die heute gelten, zu Bauakten,
/// die nicht gelöscht sind. Jede Portalanfrage geht hierüber; es gibt keinen anderen Weg zu Bauakten.
/// </summary>
internal sealed class PortalScope(EstrichOneDbContext db, ICurrentUser currentUser, TimeProvider clock)
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private Subcontractor? _company;
    private bool _loaded;

    /// <summary>Heutiger Tag in Deutschland (Freigaben gelten ganztägig).</summary>
    public DateOnly Today => Day(clock);

    public static DateOnly Day(TimeProvider clock) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Berlin).DateTime);

    /// <summary>Firma des Portalkontos; <c>null</c> für andere Konten und für deaktivierte Firmen.</summary>
    public async Task<Subcontractor?> CompanyAsync(CancellationToken cancellationToken)
    {
        if (_loaded)
        {
            return _company;
        }

        _loaded = true;
        if (!currentUser.IsPortalUser)
        {
            return null;
        }

        var userId = currentUser.UserId;
        _company = await db.Set<SubcontractorAccount>().AsNoTracking().Where(a => a.UserId == userId)
            .Join(db.Set<Subcontractor>().AsNoTracking().Where(s => s.IsActive), a => a.SubcontractorId, s => s.Id, (_, s) => s)
            .SingleOrDefaultAsync(cancellationToken);
        return _company;
    }

    /// <summary>Heute gültige Freigaben der eigenen Firma (nur Bauakten, die es noch gibt).</summary>
    public async Task<List<SubcontractorShare>> SharesAsync(CancellationToken cancellationToken)
    {
        if (await CompanyAsync(cancellationToken) is not { } company)
        {
            return [];
        }

        var today = Today;
        return await db.Set<SubcontractorShare>().AsNoTracking()
            .Where(s => s.SubcontractorId == company.Id
                && (s.ValidFrom == null || s.ValidFrom <= today) && (s.ValidUntil == null || s.ValidUntil >= today)
                && db.Set<Bauakte>().Any(b => b.Id == s.BauakteId))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Freigabe für genau diese Bauakte, sonst <c>null</c> (dann antwortet das Portal mit 404).</summary>
    public async Task<SubcontractorShare?> ShareForAsync(Guid bauakteId, CancellationToken cancellationToken) =>
        (await SharesAsync(cancellationToken)).SingleOrDefault(s => s.BauakteId == bauakteId);

    /// <summary>Konten der eigenen Firma (eigene Uploads sind immer sichtbar).</summary>
    public async Task<HashSet<Guid>> CompanyUsersAsync(Guid subcontractorId, CancellationToken cancellationToken) =>
        (await db.Set<SubcontractorAccount>().AsNoTracking().Where(a => a.SubcontractorId == subcontractorId).Select(a => a.UserId)
            .ToListAsync(cancellationToken)).ToHashSet();

    /// <summary>Portalkonten anderer Firmen unter <paramref name="uploaders"/>: deren Uploads bleiben für diese Firma unsichtbar.</summary>
    public async Task<HashSet<Guid>> OtherPortalUploadersAsync(IReadOnlyCollection<Guid> uploaders, HashSet<Guid> own, CancellationToken cancellationToken) =>
        (await db.Set<User>().AsNoTracking().Where(u => uploaders.Contains(u.Id) && u.IsPortalUser).Select(u => u.Id).ToListAsync(cancellationToken))
            .Where(id => !own.Contains(id)).ToHashSet();
}

using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Identity.Sessions;

internal sealed class UserActivityReader(EstrichOneDbContext db, TimeProvider clock) : IUserActivity
{
    public async Task<IReadOnlyDictionary<Guid, UserActivity>> GetAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var since = now - IUserActivity.OnlineWindow;

        // Je Benutzer und Programm eine Zeile: Konten sammeln über die Jahre viele beendete Sitzungen.
        var rows = await db.Set<Session>().AsNoTracking()
            .Where(s => userIds.Contains(s.UserId))
            .GroupBy(s => new { s.UserId, s.ClientKind })
            .Select(g => new
            {
                g.Key.UserId,
                g.Key.ClientKind,
                LastSeenAt = g.Max(s => s.LastSeenAt),
                Online = g.Any(s => s.RevokedAt == null && s.ExpiresAt > now && s.LastSeenAt >= since),
            })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g =>
        {
            // Läuft noch eine Sitzung, zählt deren Programm, nicht eine eben beendete andere.
            var latest = g.OrderByDescending(r => r.Online).ThenByDescending(r => r.LastSeenAt).First();
            return new UserActivity(g.Max(r => r.LastSeenAt), latest.Online, latest.ClientKind.ToString().ToLowerInvariant());
        });
    }
}

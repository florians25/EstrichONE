using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Notifications.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Empfänger „Kolonne“ für Nachrichten aus dem Büro: wer heute bei der Kolonne eingeteilt ist (Tagesbesetzung ihrer Einsätze bzw.
/// Vorbesetzung) und die Stammbesetzung.
/// </summary>
internal sealed class CrewAudience(EstrichOneDbContext db, TimeProvider clock) : INotificationAudience
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public async Task<IReadOnlyList<Guid>> CrewMembersAsync(IReadOnlyCollection<Guid> crewIds, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Berlin).DateTime);
        var crews = await db.Set<Crew>().AsNoTracking().Where(c => crewIds.Contains(c.Id)).ToListAsync(cancellationToken);
        var staffed = await db.Set<Assignment>().AsNoTracking().Where(a => a.Day == today && a.CrewId != null && crewIds.Contains(a.CrewId.Value))
            .Select(a => a.UserIds).ToListAsync(cancellationToken);
        var rosters = await db.Set<CrewDay>().AsNoTracking().Where(d => d.Day == today && crewIds.Contains(d.CrewId)).Select(d => d.MemberUserIds)
            .ToListAsync(cancellationToken);
        return crews.SelectMany(c => c.MemberUserIds).Concat(staffed.SelectMany(u => u)).Concat(rosters.SelectMany(u => u)).Distinct().ToList();
    }

    public async Task<IReadOnlyList<AudienceOption>> CrewsAsync(CancellationToken cancellationToken)
    {
        var crews = await db.Set<Crew>().AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(cancellationToken);
        return crews.Select(c => new AudienceOption(c.Id, c.Name, c.MemberUserIds.Count)).ToList();
    }
}

/// <summary>
/// Benachrichtigt die eingeplanten Mitarbeiter, wenn ihr Plan freigegeben wird (gebündelt: eine Nachricht je Person und Freigabe).
/// Bei einer erneuten Freigabe nur die Personen, deren Einsätze sich seit der letzten Freigabe geändert haben oder neu sind.
/// </summary>
internal static class PlanningNotifications
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <param name="previous">Einsätze (ID → Version) der vorigen Freigabe; <c>null</c> = erste Freigabe.</param>
    /// <param name="previousItems">Stand der vorigen Freigabe mit Tagesbesetzung: wer seitdem aus einem Einsatz herausgenommen wurde,
    /// erhält „Nicht mehr eingeplant“.</param>
    public static async Task ReleasedAsync(PlanningService planning, INotifier notifier, DateOnly from, DateOnly to,
        IReadOnlyDictionary<Guid, long>? previous, CancellationToken cancellationToken, Teams.Exports.ITeamsIntegration? teams = null,
        IReadOnlyList<(DateOnly Day, PlanReleaseItem Item)>? previousItems = null)
    {
        var update = previous is not null;
        var range = await planning.RangeAsync(from, to, null, cancellationToken);
        if (teams is not null)
        {
            // Je Bauakte eine Karte „Termin geändert“ (nur Tag, Uhrzeit, Tätigkeit – keine Namen).
            foreach (var bauakte in range.Assignments.Where(a => previous is null || !previous.TryGetValue(a.Id, out var v) || v != a.Version)
                .GroupBy(a => a.BauakteId))
            {
                var days = bauakte.OrderBy(a => a.Day).ThenBy(a => a.Sequence).Take(5).Select(a => string.Join(", ",
                    new[] { a.Day.ToString("ddd dd.MM.", German), a.StartTime is { } s ? s.ToString("H:mm", German) + " Uhr" : null, a.Activity }
                        .Where(p => !string.IsNullOrEmpty(p))));
                teams.Publish(new Teams.Exports.TeamsEvent(bauakte.Key, Teams.Exports.TeamsEventKind.ScheduleChanged,
                    update ? "Einsatzplan geändert" : "Einsatz eingeplant", string.Join("\n", days), $"/bauakten/{bauakte.Key}"));
            }
        }

        await RemovedAsync(range, notifier, previousItems, cancellationToken);
        var byPerson = range.Assignments
            .SelectMany(a => a.People.Select(p => (p.Id, Assignment: a)))
            .GroupBy(x => x.Id, x => x.Assignment);
        foreach (var person in byPerson)
        {
            var items = person.OrderBy(a => a.Day).ThenBy(a => a.Sequence)
                .Where(a => previous is null || !previous.TryGetValue(a.Id, out var version) || version != a.Version).ToList();
            if (items.Count == 0)
            {
                continue; // Für diese Person hat sich nichts geändert.
            }

            var lines = items.Take(3).Select(a => string.Join(", ",
                new[] { a.Day.ToString("ddd dd.MM.", German), a.StartTime is { } s ? s.ToString("H:mm", German) + " Uhr" : null, a.BauakteTitle }
                    .Where(p => !string.IsNullOrEmpty(p)))).ToList();
            if (items.Count > 3)
            {
                lines.Add(items.Count == 4 ? "1 weiterer Einsatz" : $"{items.Count - 3} weitere Einsätze");
            }

            await notifier.NotifyAsync([person.Key], new NotificationRequest(
                NotificationCategory.Planning,
                update ? "Einsatzplan geändert" : "Einsatzplan freigegeben",
                string.Join("\n", lines),
                $"/planung/wer-faehrt-wohin?tag={items[0].Day:yyyy-MM-dd}",
                "plan", null, update ? NotificationUrgency.High : NotificationUrgency.Normal,
                Event: update ? NotificationEvents.PlanChanged : NotificationEvents.PlanReleased), cancellationToken);
        }
    }

    /// <summary>
    /// Personen, die bei der vorigen Freigabe in einem Einsatz eingeteilt waren und jetzt nicht mehr (herausgenommen oder Einsatz gelöscht):
    /// eine Nachricht „Nicht mehr eingeplant“ je Person.
    /// </summary>
    private static async Task RemovedAsync(PlanningRange range, INotifier notifier, IReadOnlyList<(DateOnly Day, PlanReleaseItem Item)>? previousItems,
        CancellationToken cancellationToken)
    {
        if (previousItems is null)
        {
            return;
        }

        var current = range.Assignments.ToDictionary(a => a.Id, a => a.People.Select(p => p.Id).ToHashSet());
        var removed = previousItems.Where(p => p.Item.People is { Count: > 0 })
            .SelectMany(p => p.Item.People!.Where(person => !current.TryGetValue(p.Item.AssignmentId, out var now) || !now.Contains(person))
                .Select(person => (Person: person, p.Day, p.Item)))
            .GroupBy(x => x.Person);
        foreach (var person in removed)
        {
            var items = person.OrderBy(x => x.Day).ToList();
            var lines = items.Take(3).Select(x => $"{x.Day.ToString("ddd dd.MM.", German)}, {x.Item.Title}").ToList();
            if (items.Count > 3)
            {
                lines.Add(items.Count == 4 ? "1 weiterer Einsatz" : $"{items.Count - 3} weitere Einsätze");
            }

            await notifier.NotifyAsync([person.Key], new NotificationRequest(
                NotificationCategory.Planning, "Nicht mehr eingeplant", string.Join("\n", lines),
                $"/planung/wer-faehrt-wohin?tag={items[0].Day:yyyy-MM-dd}", "plan", null, NotificationUrgency.High,
                Event: NotificationEvents.PlanChanged), cancellationToken);
        }
    }
}

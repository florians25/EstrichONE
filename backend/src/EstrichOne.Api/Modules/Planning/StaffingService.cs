using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Ergebnis einer Übernahme der Tagesbesetzung (Vortag, Vorwoche).</summary>
/// <param name="Assignments">Einsätze, deren Besetzung gesetzt wurde.</param>
/// <param name="Rosters">Kolonnentage ohne Einsatz, deren Vorbesetzung gesetzt wurde.</param>
/// <param name="Skipped">Einsätze, die schon besetzt waren und nicht überschrieben wurden.</param>
public sealed record StaffingCopyResult(int Assignments, int Rosters, int Skipped);

/// <summary>
/// Tagesbesetzung: Personen werden je Tag und Einsatz eingeteilt, nicht fest einer Kolonne zugeordnet.
/// Die Stammbesetzung einer Kolonne ist nur ein Vorschlag; eine Vorbesetzung (<see cref="CrewDay"/>) hält fest,
/// wer an einem Tag bei der Kolonne eingeteilt ist, auch bevor dort ein Einsatz geplant ist.
/// </summary>
public sealed class StaffingService(EstrichOneDbContext db)
{
    /// <summary>
    /// Vorschlag für einen neuen Einsatz der Kolonne an dem Tag: Vorbesetzung des Tages, sonst die Besetzung anderer Einsätze der
    /// Kolonne an dem Tag, sonst die Stammbesetzung.
    /// </summary>
    public async Task<List<Guid>> SuggestionAsync(Guid crewId, DateOnly day, Guid? exceptAssignmentId, CancellationToken cancellationToken)
    {
        var roster = await db.Set<CrewDay>().AsNoTracking().SingleOrDefaultAsync(d => d.CrewId == crewId && d.Day == day, cancellationToken);
        if (roster is not null)
        {
            return roster.MemberUserIds;
        }

        var sameDay = await db.Set<Assignment>().AsNoTracking().Where(a => a.CrewId == crewId && a.Day == day && a.Id != exceptAssignmentId)
            .Select(a => a.UserIds).ToListAsync(cancellationToken);
        if (sameDay.Count > 0)
        {
            return sameDay.SelectMany(u => u).Distinct().ToList();
        }

        return await db.Set<Crew>().AsNoTracking().Where(c => c.Id == crewId).Select(c => c.MemberUserIds).SingleOrDefaultAsync(cancellationToken) ?? [];
    }

    /// <summary>
    /// Besetzung aus einer Anfrage: <paramref name="staff"/> ist die vollständige Tagesbesetzung (aktuelle Clients). Ältere Clients schicken
    /// nur Kolonne, Zusatzpersonen und Ausnahmen; dann gilt der Vorschlag der Kolonne ohne Ausnahmen plus Zusatzpersonen.
    /// Ein bestehender Einsatz behält seine Besetzung, wenn ein älterer Client Kolonne und Personen unverändert zurückschickt.
    /// </summary>
    public async Task<List<Guid>> ResolveAsync(Assignment? existing, Guid? crewId, DateOnly day, IReadOnlyCollection<Guid>? staff,
        IReadOnlyCollection<Guid>? userIds, IReadOnlyCollection<Guid>? excluded, CancellationToken cancellationToken)
    {
        if (staff is not null)
        {
            return staff.Distinct().ToList();
        }

        var extra = (userIds ?? []).Distinct().ToList();
        if (crewId is not { } crew)
        {
            return extra;
        }

        if (existing is not null && existing.CrewId == crew && existing.Day == day)
        {
            // Älterer Client: Besetzung bleibt, Zusatzpersonen kommen hinzu, Ausnahmen fallen weg.
            return existing.UserIds.Except(excluded ?? []).Concat(extra.Except(existing.UserIds)).Distinct().ToList();
        }

        var suggestion = await SuggestionAsync(crew, day, existing?.Id, cancellationToken);
        return suggestion.Except(excluded ?? []).Concat(extra).Distinct().ToList();
    }

    /// <summary>Besetzung der Kolonne an dem Tag: Einsätze der Kolonne (vereinigt), ohne Einsatz die Vorbesetzung.</summary>
    public static List<Guid> CrewDayPeople(IEnumerable<Assignment> crewJobsOfDay, CrewDay? roster)
    {
        var jobs = crewJobsOfDay.ToList();
        return jobs.Count > 0 ? jobs.SelectMany(a => a.UserIds).Distinct().ToList() : roster?.MemberUserIds.ToList() ?? [];
    }

    /// <summary>Tagesbesetzung der Kolonne setzen: Vorbesetzung speichern und auf alle Einsätze der Kolonne an dem Tag übertragen.</summary>
    public async Task<CrewDay> ApplyRosterAsync(Crew crew, DateOnly day, IReadOnlyCollection<Guid> members, IReadOnlyCollection<Guid>? resources,
        string? note, CancellationToken cancellationToken)
    {
        var roster = await RosterAsync(crew, day, cancellationToken);
        roster.Update(members, resources ?? roster.ResourceIds, note);
        foreach (var job in await db.Set<Assignment>().Where(a => a.CrewId == crew.Id && a.Day == day).ToListAsync(cancellationToken))
        {
            job.SetStaff(members);
        }

        return roster;
    }

    /// <summary>Vorbesetzung holen (zum Ändern); ohne Eintrag aus der aktuellen Besetzung des Tages angelegt, Fahrzeuge aus der festen Zuordnung.</summary>
    public async Task<CrewDay> RosterAsync(Crew crew, DateOnly day, CancellationToken cancellationToken)
    {
        var roster = db.Set<CrewDay>().Local.FirstOrDefault(d => d.CrewId == crew.Id && d.Day == day)
            ?? await db.Set<CrewDay>().SingleOrDefaultAsync(d => d.CrewId == crew.Id && d.Day == day, cancellationToken);
        if (roster is not null)
        {
            return roster;
        }

        var jobs = await db.Set<Assignment>().AsNoTracking().Where(a => a.CrewId == crew.Id && a.Day == day).ToListAsync(cancellationToken);
        var vehicles = await db.Set<Resource>().AsNoTracking().Where(r => r.CrewId == crew.Id && r.IsActive).Select(r => r.Id).ToListAsync(cancellationToken);
        roster = CrewDay.Create(crew.Id, day, CrewDayPeople(jobs, null), vehicles);
        db.Add(roster);
        return roster;
    }

    /// <summary>
    /// Tagesbesetzung übernehmen: für jeden Tag ab <paramref name="targetFrom"/> die Besetzung des entsprechenden Quelltages.
    /// Kolonnen: Besetzung der Kolonne am Quelltag auf ihre Einsätze bzw. die Vorbesetzung am Zieltag. Einsätze ohne Kolonne:
    /// Besetzung des Einsatzes auf derselben Baustelle am Quelltag. Bereits besetzte Einsätze nur mit <paramref name="overwrite"/>.
    /// </summary>
    public async Task<StaffingCopyResult> CopyAsync(DateOnly sourceFrom, DateOnly targetFrom, int days, bool overwrite, CancellationToken cancellationToken)
    {
        var sourceTo = sourceFrom.AddDays(days - 1);
        var targetTo = targetFrom.AddDays(days - 1);
        var source = await db.Set<Assignment>().AsNoTracking().Where(a => a.Day >= sourceFrom && a.Day <= sourceTo).ToListAsync(cancellationToken);
        var target = await db.Set<Assignment>().Where(a => a.Day >= targetFrom && a.Day <= targetTo).ToListAsync(cancellationToken);
        var sourceRosters = await db.Set<CrewDay>().AsNoTracking().Where(d => d.Day >= sourceFrom && d.Day <= sourceTo).ToListAsync(cancellationToken);
        var targetRosters = await db.Set<CrewDay>().Where(d => d.Day >= targetFrom && d.Day <= targetTo).ToListAsync(cancellationToken);
        var crews = await db.Set<Crew>().AsNoTracking().Where(c => c.IsActive).ToListAsync(cancellationToken);
        var (changed, rosters, skipped) = (0, 0, 0);
        for (var i = 0; i < days; i++)
        {
            var from = sourceFrom.AddDays(i);
            var to = targetFrom.AddDays(i);
            foreach (var crew in crews)
            {
                var sourceRoster = sourceRosters.FirstOrDefault(d => d.CrewId == crew.Id && d.Day == from);
                var people = CrewDayPeople(source.Where(a => a.CrewId == crew.Id && a.Day == from), sourceRoster);
                if (people.Count == 0)
                {
                    continue;
                }

                var jobs = target.Where(a => a.CrewId == crew.Id && a.Day == to).ToList();
                foreach (var job in jobs)
                {
                    if (job.UserIds.Count > 0 && !overwrite)
                    {
                        skipped++;
                        continue;
                    }

                    job.SetStaff(people);
                    changed++;
                }

                var roster = targetRosters.FirstOrDefault(d => d.CrewId == crew.Id && d.Day == to);
                if (roster is null)
                {
                    roster = CrewDay.Create(crew.Id, to, people, sourceRoster?.ResourceIds
                        ?? (await db.Set<Resource>().AsNoTracking().Where(r => r.CrewId == crew.Id && r.IsActive).Select(r => r.Id).ToListAsync(cancellationToken)));
                    db.Add(roster);
                    targetRosters.Add(roster);
                    rosters += jobs.Count == 0 ? 1 : 0;
                }
                else if (overwrite || roster.MemberUserIds.Count == 0)
                {
                    roster.Update(people, sourceRoster?.ResourceIds ?? roster.ResourceIds, roster.Note);
                    rosters += jobs.Count == 0 ? 1 : 0;
                }
            }

            foreach (var job in target.Where(a => a.CrewId is null && a.Day == to))
            {
                var match = source.FirstOrDefault(a => a.CrewId is null && a.Day == from && a.BauakteId == job.BauakteId);
                if (match is null || match.UserIds.Count == 0)
                {
                    continue;
                }

                if (!overwrite)
                {
                    skipped++;
                    continue;
                }

                job.SetStaff(match.UserIds);
                changed++;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return new StaffingCopyResult(changed, rosters, skipped);
    }
}

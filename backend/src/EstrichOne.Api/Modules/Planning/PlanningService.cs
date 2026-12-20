using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

public sealed record PersonRef(Guid Id, string Name);

public sealed record ResourceRef(Guid Id, string Name, ResourceKind Kind);

/// <param name="Warnings">Hinweise wie Doppelbelegung oder Abwesenheit – sie blockieren nicht, die Planung entscheidet.</param>
public sealed record AssignmentView(
    Guid Id, DateOnly Day, TimeOnly? StartTime, string Activity, Guid BauakteId, string? BauakteNumber, string BauakteTitle,
    string? BauakteAddress, Guid? CrewId, string? CrewName, string? CrewColor, IReadOnlyList<PersonRef> People,
    IReadOnlyList<ResourceRef> Resources, string? Notes, IReadOnlyList<string> Warnings, long Version,
    AssignmentKind Kind = AssignmentKind.Screed, TimeOnly? EndTime = null, BauakteStatus? BauakteStatus = null,
    IReadOnlyList<Guid>? ExcludedUserIds = null, int Sequence = 0, string? Change = null, BauaktePhase? BauaktePhase = null,
    IReadOnlyList<StaffingConflict>? Conflicts = null);

/// <summary>Konflikt einer eingeteilten Person: „double“ (am selben Tag doppelt eingeteilt), „absence“ (Urlaub, krank, Schule …), „appointment“ (Termin).</summary>
/// <param name="OtherAssignmentId">Bei „double“: der andere Einsatz.</param>
public sealed record StaffingConflict(Guid UserId, string Kind, string Text, Guid? OtherAssignmentId = null);

/// <param name="TypeId">Abwesenheitsart; leer, wenn der Betrachter die Art nicht sehen darf.</param>
/// <param name="Label">Bezeichnung der Art für die Anzeige (ohne Recht: „Abwesend“).</param>
/// <param name="Masked">Art, Bemerkung und Farbe der Art sind für den Betrachter ausgeblendet (Datenschutz): grauer Balken „Abwesend“.</param>
public sealed record AbsenceView(Guid Id, Guid UserId, string UserName, DateOnly From, DateOnly To, AbsenceKind Kind, string? Note,
    Guid? TypeId = null, string? Label = null, string? Color = null, bool HalfDayStart = false, bool HalfDayEnd = false, bool Masked = false)
{
    /// <summary>Am Tag nur halb abwesend (erster/letzter Tag).</summary>
    public bool IsHalf(DateOnly day) => (day == From && HalfDayStart) || (day == To && HalfDayEnd);

    public static AbsenceView Of(Absence a, string userName, AbsenceVisibility visibility, IReadOnlyDictionary<Guid, AbsenceType> types)
    {
        // Betriebsferien gelten für alle und sind kein persönlicher Grund.
        if (!visibility.MaySee(a.UserId, a.Kind) && a.ClosureId is null)
        {
            return Neutral(a.Id, a.UserId, userName, a.From, a.To, a.HalfDayStart, a.HalfDayEnd);
        }

        var typeId = HrService.TypeOf(a);
        var type = types.GetValueOrDefault(typeId);
        return new AbsenceView(a.Id, a.UserId, userName, a.From, a.To, a.Kind, a.Note, typeId, type?.Name, type?.Color, a.HalfDayStart, a.HalfDayEnd);
    }

    /// <summary>Neutrale Abwesenheit ohne Art, Bemerkung und Farbe der Art.</summary>
    public static AbsenceView Neutral(Guid id, Guid userId, string userName, DateOnly from, DateOnly to, bool halfDayStart, bool halfDayEnd) =>
        new(id, userId, userName, from, to, AbsenceKind.Other, null, null, AbsenceVisibility.NeutralLabel, AbsenceVisibility.NeutralColor, halfDayStart, halfDayEnd, true);
}

/// <param name="Appointments">Termine aus den Kalendern mit Teilnehmern oder Kolonnen (Termine ohne Bauvorhaben im Plan).</param>
/// <param name="Internal">Einplanungen auf interne Bereiche (z. B. VERW), ohne Bauakte.</param>
public sealed record PlanningRange(
    DateOnly From, DateOnly To, IReadOnlyList<AssignmentView> Assignments, IReadOnlyList<AbsenceView> Absences,
    IReadOnlyList<CalendarOccurrence>? Appointments = null, IReadOnlyList<Holiday>? Holidays = null,
    IReadOnlyList<InternalAssignmentView>? Internal = null);

/// <summary>Einsätze lesen und auf Konflikte prüfen (Doppelbelegung von Personen und Geräten, Abwesenheiten).</summary>
public sealed class PlanningService(EstrichOneDbContext db, CalendarService calendar, HrService hr, ISystemSettings systemSettings)
{
    private static readonly Dictionary<AbsenceKind, string> AbsenceNames = new()
    {
        [AbsenceKind.Vacation] = "im Urlaub", [AbsenceKind.Sick] = "krankgemeldet", [AbsenceKind.Training] = "auf Schulung",
        [AbsenceKind.Other] = "abwesend", [AbsenceKind.SpecialLeave] = "im Sonderurlaub", [AbsenceKind.School] = "in der Berufsschule",
    };

    /// <summary>
    /// Einsätze, Abwesenheiten und Termine eines Zeitraums. Termine der Art „Erstbegehung“ entfallen, solange das Modul
    /// „Erstbegehung“ aus ist (sie bleiben gespeichert und erscheinen nach dem Einschalten wieder); Konflikte berücksichtigen sie
    /// weiterhin. <paramref name="includeHidden"/>: auch diese (Antwort auf eine Änderung genau dieses Einsatzes).
    /// </summary>
    /// <param name="visibility">Sichtbarkeit der Abwesenheitsgründe; leer = die des angemeldeten Benutzers.</param>
    public async Task<PlanningRange> RangeAsync(DateOnly from, DateOnly to, Guid? onlyForUser, CancellationToken cancellationToken, bool includeHidden = false,
        AbsenceVisibility? visibility = null)
    {
        var hideInitialInspections = !includeHidden && !(await systemSettings.GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.Inspections);
        var assignments = await db.Set<Assignment>().AsNoTracking().Where(a => a.Day >= from && a.Day <= to).ToListAsync(cancellationToken);
        var crews = await db.Set<Crew>().AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);
        var absences = await db.Set<Absence>().AsNoTracking().Where(a => a.From <= to && a.To >= from).ToListAsync(cancellationToken);
        var rosters = (await db.Set<CrewDay>().AsNoTracking().Where(d => d.Day >= from && d.Day <= to).ToListAsync(cancellationToken))
            .ToDictionary(d => (d.CrewId, d.Day));
        var releases = (await db.Set<PlanRelease>().AsNoTracking().Where(r => r.Day >= from && r.Day <= to).ToListAsync(cancellationToken))
            .ToDictionary(r => r.Day, r => r.Items().ToDictionary(i => i.AssignmentId, i => i.Version));

        // Tagesbesetzung: maßgeblich sind die im Einsatz eingeteilten Personen, nicht die Mitglieder der Kolonne.
        static IReadOnlyList<Guid> PeopleOf(Assignment a) => a.People;
        IReadOnlyList<Guid> ResourcesOf(Assignment a) => a.CrewId is { } c && rosters.TryGetValue((c, a.Day), out var r)
            ? a.ResourceIds.Union(r.ResourceIds).ToList() : a.ResourceIds;

        var settings = await hr.SettingsAsync(cancellationToken);
        var holidays = Enumerable.Range(from.Year, to.Year - from.Year + 1).SelectMany(y => GermanHolidays.For(y, settings.State))
            .Where(h => h.Date >= from && h.Date <= to).ToList();
        var allInternal = await db.Set<InternalAssignment>().AsNoTracking().Where(a => a.Day >= from && a.Day <= to).ToListAsync(cancellationToken);

        // Standard-Arbeitspläne beim Lesen auflösen (nichts gespeichert); Vorrang haben Abwesenheit, Baustelle und eigene Einplanung.
        var standard = await StandardEntriesAsync(from, to, assignments, absences, allInternal, holidays, cancellationToken);
        var standardRules = standard.ToDictionary(s => s.Entry.Id, s => s.RuleId);
        allInternal = [.. allInternal, .. standard.Select(s => s.Entry)];
        var internals = allInternal;
        var areas = await db.Set<InternalArea>().AsNoTracking().ToDictionaryAsync(a => a.Id, cancellationToken);
        if (onlyForUser is { } userId)
        {
            assignments = assignments.Where(a => PeopleOf(a).Contains(userId)).ToList();
            absences = absences.Where(a => a.UserId == userId).ToList();
            internals = internals.Where(a => a.UserIds.Contains(userId)).ToList();
        }

        // Termine der Beteiligten (für Konflikte alle, angezeigt nur die sichtbaren mit Teilnehmern/Kolonnen).
        var busy = await calendar.OccurrencesAsync(from.ToDateTime(TimeOnly.MinValue), to.AddDays(1).ToDateTime(TimeOnly.MinValue), null, true,
            cancellationToken, all: true);
        // „Frei“ markierte Termine belegen niemanden.
        busy = busy.Where(o => o.ShowAs != CalendarShowAs.Free).ToList();
        var shown = await calendar.OccurrencesAsync(from.ToDateTime(TimeOnly.MinValue), to.AddDays(1).ToDateTime(TimeOnly.MinValue), null, true,
            cancellationToken);
        if (onlyForUser is { } me)
        {
            shown = shown.Where(o => o.People.Any(p => p.Id == me)).ToList();
        }

        // Datenschutz: Art und Bemerkung fremder Abwesenheiten nur mit „Abwesenheitsgründe sehen“, sonst „abwesend“. Krankheit anderer
        // heißt in der Planung immer „abwesend“ (Einzelheiten nur in der Personalverwaltung); die eigene Abwesenheit sieht jeder.
        var seen = (visibility ?? await hr.VisibilityAsync(cancellationToken)) with { Sickness = false };
        var types = await hr.TypesAsync(cancellationToken);
        var userIds = assignments.SelectMany(PeopleOf).Concat(absences.Select(a => a.UserId)).Concat(internals.SelectMany(a => a.UserIds)).Distinct().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var resourceIds = assignments.SelectMany(ResourcesOf).Distinct().ToList();
        var resources = await db.Set<Resource>().AsNoTracking().Where(r => resourceIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, cancellationToken);
        var bauakteIds = assignments.Select(a => a.BauakteId).Distinct().ToList();
        var bauakten = await db.Set<Bauakte>().AsNoTracking().Where(b => bauakteIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, cancellationToken);

        // Konflikte über alle Einsätze des Tages, nicht nur die angezeigten (sonst sähe ein Mitarbeiter sie nie).
        var allOfDays = onlyForUser is null
            ? assignments
            : await db.Set<Assignment>().AsNoTracking().Where(a => a.Day >= from && a.Day <= to).ToListAsync(cancellationToken);
        var allAbsences = onlyForUser is null
            ? absences
            : await db.Set<Absence>().AsNoTracking().Where(a => a.From <= to && a.To >= from).ToListAsync(cancellationToken);

        string Name(Guid id) => users.GetValueOrDefault(id) ?? "Unbekannt";

        var views = assignments.Where(a => !hideInitialInspections || a.Kind != AssignmentKind.InitialInspection)
            .OrderBy(a => a.Day).ThenBy(a => a.Sequence == 0 ? int.MaxValue : a.Sequence).ThenBy(a => a.StartTime).ThenBy(a => a.Activity).Select(a =>
        {
            var warnings = new List<string>();
            var conflicts = new List<StaffingConflict>();
            var people = PeopleOf(a);
            if (people.Count == 0)
            {
                warnings.Add("Noch niemand eingeteilt.");
            }

            var (spanFrom, spanTo) = a.Span();
            bool Overlaps(Assignment other)
            {
                var (otherFrom, otherTo) = other.Span();
                return other.Id != a.Id && other.Day == a.Day && otherFrom < spanTo && spanFrom < otherTo;
            }

            var dayStart = a.Day.ToDateTime(spanFrom);
            var dayEnd = spanTo == TimeOnly.MaxValue ? a.Day.AddDays(1).ToDateTime(TimeOnly.MinValue) : a.Day.ToDateTime(spanTo);
            foreach (var person in people)
            {
                // Mehrere Einsätze derselben Kolonne am Tag sind eine Tour (Fahrtreihenfolge), kein Konflikt.
                if (allOfDays.FirstOrDefault(other => Overlaps(other) && PeopleOf(other).Contains(person) && !(a.CrewId is not null && other.CrewId == a.CrewId))
                    is { } twice)
                {
                    var text = $"{Name(person)} ist an diesem Tag mehrfach eingeplant.";
                    warnings.Add(text);
                    conflicts.Add(new StaffingConflict(person, "double", text, twice.Id));
                }
                else if (allInternal.FirstOrDefault(other => other.Day == a.Day && other.UserIds.Contains(person) && SpansOverlap(other.Span(), (spanFrom, spanTo)))
                    is { } office)
                {
                    var text = $"{Name(person)} ist zur selben Zeit für {AreaCode(office.AreaId)} eingeplant.";
                    warnings.Add(text);
                    conflicts.Add(new StaffingConflict(person, "double", text));
                }

                if (allAbsences.FirstOrDefault(abs => abs.UserId == person && abs.Covers(a.Day)) is { } absence)
                {
                    var half = (a.Day == absence.From && absence.HalfDayStart) || (a.Day == absence.To && absence.HalfDayEnd);
                    var text = $"{Name(person)} ist {AbsenceNames[seen.Kind(absence.UserId, absence.Kind)]}{(half ? " (halber Tag)" : string.Empty)}.";
                    warnings.Add(text);
                    conflicts.Add(new StaffingConflict(person, "absence", text));
                }

                if (busy.FirstOrDefault(o => o.Start < dayEnd && dayStart < o.End && o.People.Any(p => p.Id == person)) is { } appointment)
                {
                    var text = appointment.CalendarId == Guid.Empty
                        ? $"{Name(person)} hat zur selben Zeit einen privaten Termin."
                        : $"{Name(person)} hat zur selben Zeit den Termin „{appointment.Title}“.";
                    warnings.Add(text);
                    conflicts.Add(new StaffingConflict(person, "appointment", text));
                }
            }

            foreach (var resourceId in ResourcesOf(a))
            {
                if (allOfDays.Any(other => Overlaps(other) && ResourcesOf(other).Contains(resourceId)))
                {
                    warnings.Add($"{(resources.TryGetValue(resourceId, out var r) ? r.Name : "Ein Gerät")} ist an diesem Tag mehrfach eingeplant.");
                }
            }

            var bauakte = bauakten.GetValueOrDefault(a.BauakteId);
            var crew = a.CrewId is { } crewId ? crews.GetValueOrDefault(crewId) : null;
            var place = bauakte is null ? null : string.Join(" ", new[] { bauakte.PostalCode, bauakte.City }.Where(s => !string.IsNullOrEmpty(s)));
            var address = bauakte is null ? null : string.Join(", ", new[] { bauakte.Street, place }.Where(s => !string.IsNullOrEmpty(s)));
            return new AssignmentView(a.Id, a.Day, a.StartTime, a.Activity, a.BauakteId, bauakte?.Number, bauakte?.Title ?? "Bauakte gelöscht",
                string.IsNullOrEmpty(address) ? null : address, a.CrewId, crew?.Name, crew?.Color,
                people.Select(id => new PersonRef(id, Name(id))).OrderBy(p => p.Name, StringComparer.CurrentCulture).ToList(),
                a.ResourceIds.Where(resources.ContainsKey).Select(id => new ResourceRef(id, resources[id].Name, resources[id].Kind)).ToList(),
                a.Notes, warnings.Distinct().ToList(), a.Version, a.Kind, a.EndTime, bauakte?.Status, a.ExcludedUserIds, a.Sequence,
                releases.TryGetValue(a.Day, out var released) ? released.TryGetValue(a.Id, out var version) ? version == a.Version ? null : "changed" : "new" : null,
                bauakte?.Phase, conflicts);
        }).ToList();

        // Interne Bereiche: Konflikte mit Einsätzen, anderen Bereichen, Abwesenheiten und Terminen wie bei Baustellen.
        var internalViews = internals.OrderBy(i => i.Day).ThenBy(i => i.StartTime ?? TimeOnly.MinValue).ThenBy(i => areas.GetValueOrDefault(i.AreaId)?.SortOrder ?? 0)
            .Select(i =>
            {
                var warnings = new List<string>();
                var conflicts = new List<StaffingConflict>();
                var span = i.Span();
                var dayStart = i.Day.ToDateTime(span.From);
                var dayEnd = span.To == TimeOnly.MaxValue ? i.Day.AddDays(1).ToDateTime(TimeOnly.MinValue) : i.Day.ToDateTime(span.To);
                foreach (var person in i.UserIds)
                {
                    if (allOfDays.FirstOrDefault(other => other.Day == i.Day && PeopleOf(other).Contains(person) && SpansOverlap(other.Span(), span)) is { } job)
                    {
                        var site = bauakten.GetValueOrDefault(job.BauakteId)?.Title;
                        var text = site is null
                            ? $"{Name(person)} ist zur selben Zeit auf einer Baustelle eingeplant."
                            : $"{Name(person)} ist zur selben Zeit auf der Baustelle „{site}“ eingeplant.";
                        warnings.Add(text);
                        conflicts.Add(new StaffingConflict(person, "double", text, job.Id));
                    }
                    else if (allInternal.FirstOrDefault(other => other.Id != i.Id && other.Day == i.Day && other.UserIds.Contains(person)
                        && SpansOverlap(other.Span(), span)) is { } twice)
                    {
                        var text = $"{Name(person)} ist zur selben Zeit für {AreaCode(twice.AreaId)} eingeplant.";
                        warnings.Add(text);
                        conflicts.Add(new StaffingConflict(person, "double", text));
                    }

                    if (allAbsences.FirstOrDefault(abs => abs.UserId == person && abs.Covers(i.Day)) is { } absence)
                    {
                        var half = (i.Day == absence.From && absence.HalfDayStart) || (i.Day == absence.To && absence.HalfDayEnd);
                        var text = $"{Name(person)} ist {AbsenceNames[seen.Kind(absence.UserId, absence.Kind)]}{(half ? " (halber Tag)" : string.Empty)}.";
                        warnings.Add(text);
                        conflicts.Add(new StaffingConflict(person, "absence", text));
                    }

                    if (busy.FirstOrDefault(o => o.Start < dayEnd && dayStart < o.End && o.People.Any(p => p.Id == person)) is { } appointment)
                    {
                        var text = appointment.CalendarId == Guid.Empty
                            ? $"{Name(person)} hat zur selben Zeit einen privaten Termin."
                            : $"{Name(person)} hat zur selben Zeit den Termin „{appointment.Title}“.";
                        warnings.Add(text);
                        conflicts.Add(new StaffingConflict(person, "appointment", text));
                    }
                }

                var area = areas.GetValueOrDefault(i.AreaId);
                return new InternalAssignmentView(i.Id, i.AreaId, area?.Code ?? "INTERN", area?.Name ?? "Interner Bereich", area?.Color, i.Day, i.StartTime, i.EndTime,
                    i.UserIds.Select(id => new PersonRef(id, Name(id))).OrderBy(p => p.Name, StringComparer.CurrentCulture).ToList(), i.Notes,
                    warnings.Distinct().ToList(), conflicts, i.Version, standardRules.TryGetValue(i.Id, out var rule) ? rule : null);
            }).ToList();

        return new PlanningRange(from, to, views,
            absences.OrderBy(a => a.From).Select(a => AbsenceView.Of(a, Name(a.UserId), seen, types)).ToList(), shown, holidays, internalViews);

        string AreaCode(Guid areaId) => areas.GetValueOrDefault(areaId)?.Code ?? "einen internen Bereich";
    }

    /// <summary>Einträge der Standard-Arbeitspläne im Zeitraum (aktive Mitarbeiter, aktive Bereiche).</summary>
    private async Task<List<(InternalAssignment Entry, Guid RuleId)>> StandardEntriesAsync(DateOnly from, DateOnly to, IReadOnlyList<Assignment> assignments,
        IReadOnlyList<Absence> absences, IReadOnlyList<InternalAssignment> internals, IReadOnlyList<Holiday> holidays, CancellationToken cancellationToken)
    {
        var rules = await db.Set<StandardPlanRule>().AsNoTracking()
            .Where(r => (r.ValidFrom == null || r.ValidFrom <= to) && (r.ValidTo == null || r.ValidTo >= from)).ToListAsync(cancellationToken);
        if (rules.Count == 0)
        {
            return [];
        }

        var userIds = rules.Select(r => r.UserId).Distinct().ToList();
        var active = (await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id) && u.IsActive && !u.IsPortalUser).Select(u => u.Id)
            .ToListAsync(cancellationToken)).ToHashSet();
        var activeAreas = (await db.Set<InternalArea>().AsNoTracking().Where(a => a.IsActive).Select(a => a.Id).ToListAsync(cancellationToken)).ToHashSet();
        rules = rules.Where(r => active.Contains(r.UserId) && activeAreas.Contains(r.AreaId)).ToList();
        var ruleIds = rules.Select(r => r.Id).ToList();
        var skips = await db.Set<StandardPlanSkip>().AsNoTracking().Where(s => ruleIds.Contains(s.RuleId) && s.Day >= from && s.Day <= to)
            .ToListAsync(cancellationToken);
        var onSite = assignments.SelectMany(a => a.People.Select(p => (p, a.Day))).ToHashSet();
        return StandardPlan.Expand(rules, skips, from, to, holidays.Select(h => h.Date).ToHashSet(), (user, day) => new StandardPlan.DayFacts(
            absences.Any(a => a.UserId == user && a.Covers(day)), onSite.Contains((user, day)),
            internals.Where(i => i.Day == day && i.UserIds.Contains(user)).Select(i => i.Span()).ToList()));
    }

    /// <summary>Zwei Zeiträume eines Tages überschneiden sich.</summary>
    internal static bool SpansOverlap((TimeOnly From, TimeOnly To) a, (TimeOnly From, TimeOnly To) b) => a.From < b.To && b.From < a.To;

    public static bool TryParseDay(string? value, out DateOnly day) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
}

using EstrichOne.Api.Infrastructure.Pdf;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static EstrichOne.Api.Infrastructure.Pdf.PdfReport;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Planungsausdrucke als Plantafel (<see cref="PlanBoardPdf"/>): Kolonnenplan der Woche (Zeilen Kolonnen oder Mitarbeiter, Spalten Tage),
/// Arbeitsplan (mehrere Wochen, optional nur eine Kolonne oder die eigenen Einsätze) sowie die Tageseinteilung als Formular
/// (<see cref="DayPlanPdf"/>: Bauvorhaben, Adresse, Zeit, Personen, was gemacht wird). Baustellenbedingungen (Zugang, Anlieferung, Wasser, Strom,
/// Restsand) stehen im Arbeitsplan eines Tages ausgeschrieben, im Wochenraster kurz. Abwesenheiten stehen in der Mitarbeiteransicht in der Zeile, sonst in der Fußzeile „Abwesend“.
/// </summary>
internal static class PlanningPrint
{
    public static void Map(RouteGroupBuilder routes)
    {
        // Jede PDF entsteht beim Abruf aus dem aktuellen Stand und darf nirgends zwischengespeichert werden.
        var planning = routes.MapGroup(string.Empty).AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "private, no-store";
            return await next(context);
        });
        planning.MapGet("/print.pdf", CreateAsync).WithName("PlanningPdf")
            .WithSummary("Plantafel als PDF: mode=week|day (day: Tageseinteilung als Formular), from (Tag bzw. Montag), rows=crews|people, format=a4|a3 (Querformat); "
                + "Samstag und Sonntag erscheinen, sobald dort etwas geplant ist (weekend bleibt für ältere Clients erlaubt)")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .RequirePermission(Permissions.PlanningRead);
        planning.MapGet("/work-plan.pdf", WorkPlanAsync).WithName("WorkPlanPdf")
            .WithSummary("Arbeitsplan als Plantafel: from (Standard heute), days (1 bis 31, Standard 7), crewId, mine=true (nur eigene Einsätze), format=a4|a3")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .RequirePermission(Permissions.PlanningRead);
        planning.MapGet("/timeline.pdf", TimelineAsync).WithName("PlanningTimelinePdf")
            .WithSummary("Wochenplan als Zeitstrahl: from (Tag bzw. ein Tag der Woche, Standard heute), days=1|5|6|7 (je Tag eine Seite, ab 5 Tagen "
                + "ab Montag), hours=6-22 (Zeitstrahl, Standard 06 bis 22 Uhr, erweitert um frühere oder spätere Einsätze), group=crews (nach Kolonne gruppiert), "
                + "sort=name|start, crewId (nur eine Kolonne), format=a4 (hoch, Standard)|a4q (quer)|a3 (quer)")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.PlanningRead);
    }

    /// <summary>
    /// Wochenplan als Zeitstrahl (<see cref="PlanTimelinePdf"/>): Personen sind alle aktiven Mitarbeitenden mit Personalakte oder in einer aktiven
    /// Kolonne sowie alle, die im Zeitraum eingeteilt oder abwesend sind; mit Kolonne nur deren Stammbesetzung und die dort Eingeteilten.
    /// </summary>
    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> TimelineAsync(
        PlanningService service, HrService hr, EstrichOneDbContext db, IPdfBranding branding, ICurrentUser currentUser, TimeProvider clock, CancellationToken cancellationToken,
        [FromQuery] DateOnly? from = null, [FromQuery] int? days = null, [FromQuery] string? hours = null, [FromQuery] string? group = null,
        [FromQuery] string? sort = null, [FromQuery] Guid? crewId = null, [FromQuery] string? format = null)
    {
        var count = days ?? 1;
        if (count is not (1 or 5 or 6 or 7))
        {
            return Invalid("TIMELINE_DAYS", "Bitte 1, 5, 6 oder 7 Tage wählen.");
        }

        var (fromHour, toHour) = (PlanTimelinePdf.DefaultFromHour, PlanTimelinePdf.DefaultToHour);
        if (!string.IsNullOrWhiteSpace(hours))
        {
            var parts = hours.Split('-', 2);
            if (parts.Length != 2 || !int.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out fromHour)
                || !int.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out toHour) || fromHour < 0 || toHour > 24 || toHour - fromHour < 4)
            {
                return Invalid("TIMELINE_HOURS", "Bitte den Zeitstrahl als Stunden von bis angeben, z. B. 6-20 (mindestens 4 Stunden).");
            }
        }

        var start = from ?? PdfReport.Today(clock);
        if (count > 1)
        {
            start = start.AddDays(-(((int)start.DayOfWeek + 6) % 7));
        }

        var printed = Enumerable.Range(0, count).Select(start.AddDays).ToList();
        // Wochensummen über die ganzen Kalenderwochen der gedruckten Tage.
        var weekStart = printed[0].AddDays(-(((int)printed[0].DayOfWeek + 6) % 7));
        var weekEnd = printed[^1].AddDays(6 - (((int)printed[^1].DayOfWeek + 6) % 7));
        var week = Enumerable.Range(0, weekEnd.DayNumber - weekStart.DayNumber + 1).Select(weekStart.AddDays).ToList();
        // Datenschutz: RangeAsync liefert fremde Abwesenheiten ohne Recht „Abwesenheitsgründe sehen“ bereits neutral („abwesend“, Kürzel ABW).
        var range = await service.RangeAsync(weekStart, weekEnd, null, cancellationToken);
        var crews = await db.Set<Crew>().AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(cancellationToken);
        var crew = crewId is null ? null : crews.FirstOrDefault(c => c.Id == crewId);
        if (crewId is not null && crew is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Nicht gefunden", extensions: new Dictionary<string, object?> { ["code"] = "CREW_NOT_FOUND" });
        }

        var assignments = range.Assignments.Where(a => crew is null || a.CrewId == crew.Id).ToList();
        var employees = await db.Set<Employee>().AsNoTracking().Where(e => e.UserId != null).ToListAsync(cancellationToken);
        var activeCrews = crews.Where(c => c.IsActive && (crew is null || c.Id == crew.Id)).ToList();
        var crewMembers = activeCrews.SelectMany(c => c.MemberUserIds.Concat(c.LeaderUserId is { } l ? [l] : [])).ToHashSet();
        var internals = range.Internal ?? [];
        var assigned = assignments.SelectMany(a => a.People.Select(p => p.Id))
            .Concat(crew is null ? internals.SelectMany(i => i.People.Select(p => p.Id)) : []).ToHashSet();
        var absent = range.Absences.Where(a => a.From <= printed[^1] && a.To >= printed[0]).Select(a => a.UserId).ToHashSet();
        var candidates = crew is null
            ? employees.Select(e => e.UserId!.Value).Concat(crewMembers).Concat(assigned).Concat(absent).ToHashSet()
            : crewMembers.Concat(assigned).ToHashSet();
        var users = await db.Set<User>().AsNoTracking().Where(u => candidates.Contains(u.Id)).ToListAsync(cancellationToken);
        users = [.. users.Where(u => (u.IsActive && !u.IsPortalUser) || assigned.Contains(u.Id))];
        var holidays = (range.Holidays ?? []).ToDictionary(h => h.Date, h => h.Name);
        var byUser = employees.ToDictionary(e => e.UserId!.Value);

        TimelineBar BarOf(AssignmentView a)
        {
            var label = string.Join(" ", new[] { a.BauakteNumber, a.BauakteTitle }.Where(v => !string.IsNullOrWhiteSpace(v)));
            var code = PlanBoardPdf.Kinds[a.Kind].Code;
            return a.StartTime is { } s
                ? new TimelineBar(s, a.EndTime is { } e && e > s ? e : (PlanTimelinePdf.OpenEnd > s ? PlanTimelinePdf.OpenEnd : s.AddHours(1)), label, code, a.EndTime is null, a.Kind)
                : new TimelineBar(PlanTimelinePdf.AllDayFrom, PlanTimelinePdf.AllDayTo, label, code, true, a.Kind);
        }

        // Interner Bereich (z. B. VERW): Kürzel und Bezeichnung, ganztägig wie ein Einsatz ohne Uhrzeit.
        static TimelineBar InternalBar(InternalAssignmentView i)
        {
            var label = $"{i.AreaCode} {i.AreaName}";
            return i.StartTime is { } s
                ? new TimelineBar(s, i.EndTime is { } e && e > s ? e : (PlanTimelinePdf.OpenEnd > s ? PlanTimelinePdf.OpenEnd : s.AddHours(1)), label, i.AreaCode,
                    i.EndTime is null, AssignmentKind.Other, Internal: true)
                : new TimelineBar(PlanTimelinePdf.AllDayFrom, PlanTimelinePdf.AllDayTo, label, i.AreaCode, true, AssignmentKind.Other, Internal: true);
        }

        var people = users.Select(u =>
        {
            var home = activeCrews.FirstOrDefault(c => c.LeaderUserId == u.Id || c.MemberUserIds.Contains(u.Id));
            var entries = new Dictionary<DateOnly, TimelineDay>();
            Dictionary<DateOnly, decimal>? target = null;
            var employee = byUser.GetValueOrDefault(u.Id);
            var workDays = employee?.WorkDayList ?? [];
            if (employee?.WeeklyHours is > 0 && workDays.Count > 0)
            {
                target = [];
            }

            foreach (var day in week)
            {
                var bars = assignments.Where(a => a.Day == day && a.People.Any(p => p.Id == u.Id)).Select(BarOf)
                    .Concat(internals.Where(i => i.Day == day && i.People.Any(p => p.Id == u.Id)).Select(InternalBar)).ToList();
                var absence = range.Absences.FirstOrDefault(a => a.UserId == u.Id && a.From <= day && day <= a.To);
                // Druckpläne nennen nie den Abwesenheitsgrund.
                var text = absence is null ? null : "Abwesend";
                var half = absence?.IsHalf(day) == true;
                if (bars.Count > 0 || text is not null)
                {
                    entries[day] = new TimelineDay(bars, text, half);
                }

                if (target is not null && workDays.Contains(day.DayOfWeek) && !holidays.ContainsKey(day))
                {
                    var perDay = employee!.WeeklyHours!.Value / workDays.Count;
                    target[day] = Math.Round(absence is null ? perDay : half ? perDay / 2 : 0, 2);
                }
            }

            return new TimelinePerson(PlanBoardPdf.LastFirst(u.DisplayName), home?.Name, home is null ? int.MaxValue : activeCrews.IndexOf(home), entries, target);
        }).ToList();

        if (string.IsNullOrWhiteSpace(hours))
        {
            // Ohne Vorgabe 06 bis 22 Uhr, erweitert um Einsätze außerhalb dieses Bereichs.
            var bars = people.SelectMany(p => printed.SelectMany(d => p.On(d).Bars)).ToList();
            if (bars.Count > 0)
            {
                fromHour = Math.Min(fromHour, bars.Min(b => b.From.Hour));
                toHour = Math.Max(toHour, bars.Max(b => b.To.Minute > 0 ? b.To.Hour + 1 : b.To.Hour));
            }
        }

        var me = await db.Set<User>().AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken);
        var plan = new TimelinePlan(printed, week, people, holidays, fromHour, Math.Min(24, toHour),
            Grouped: string.Equals(group, "crews", StringComparison.OrdinalIgnoreCase), SortByStart: string.Equals(sort, "start", StringComparison.OrdinalIgnoreCase),
            Scope: crew?.Name ?? "Gesamtbetrieb", clock.GetUtcNow(), me, FormatOf(format),
            ShowAbsenceReason: false);
        var company = await branding.GetAsync(cancellationToken);
        var name = count == 1 ? $"Wochenplan {printed[0]:yyyy-MM-dd}.pdf" : $"Wochenplan KW {System.Globalization.ISOWeek.GetWeekOfYear(printed[0].ToDateTime(TimeOnly.MinValue))} {printed[0]:yyyy-MM-dd}.pdf";
        return TypedResults.File(PlanTimelinePdf.Render(plan, company), "application/pdf", name);
    }

    /// <summary>Arbeitsplan: je Kalenderwoche ein Raster; mit Kolonne nur deren Zeile, mit „mine“ nur die eigene Zeile.</summary>
    private static async Task<FileContentHttpResult> WorkPlanAsync(
        PlanningService service, HrService hr, EstrichOneDbContext db, IPdfBranding branding, ICurrentUser currentUser, IBauakteSiteConditions siteConditions,
        TimeProvider clock, CancellationToken cancellationToken,
        [FromQuery] DateOnly? from = null, [FromQuery] int? days = null, [FromQuery] Guid? crewId = null, [FromQuery] bool mine = false,
        [FromQuery] string? format = null)
    {
        var start = from ?? PdfReport.Today(clock);
        var count = Math.Clamp(days ?? 7, 1, 31);
        var end = start.AddDays(count - 1);
        Guid? me = mine ? currentUser.UserId : null;
        var range = await service.RangeAsync(start, end, me, cancellationToken);
        var board = await BuildAsync(db, siteConditions, range, [.. Enumerable.Range(0, count).Select(start.AddDays)], "Arbeitsplan",
            count == 1 ? start.ToString("dddd, dd.MM.yyyy", German) : $"{start:dd.MM.} bis {end:dd.MM.yyyy}", people: me is not null, crewId, me,
            allDays: false, format, me is not null || (await hr.VisibilityAsync(cancellationToken)).Reasons, clock, cancellationToken);
        var company = await branding.GetAsync(cancellationToken);
        return TypedResults.File(PlanBoardPdf.Render(board, company), "application/pdf", $"Arbeitsplan {start:yyyy-MM-dd}.pdf");
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> CreateAsync(
        PlanningService service, HrService hr, EstrichOneDbContext db, IPdfBranding branding, IBauakteSiteConditions siteConditions, ICurrentUser currentUser,
        TimeProvider clock, CancellationToken cancellationToken, [FromQuery] DateOnly? from = null, [FromQuery] string? mode = null, [FromQuery] string? rows = null, [FromQuery] bool weekend = false,
        [FromQuery] string? format = null)
    {
        var day = mode?.ToLowerInvariant() == "day";
        var start = from ?? PdfReport.Today(clock);
        if (!day)
        {
            start = start.AddDays(-(((int)start.DayOfWeek + 6) % 7));
        }

        // Woche immer bis Sonntag laden: Samstag und Sonntag erscheinen nur mit Einträgen.
        var days = Enumerable.Range(0, day ? 1 : 7).Select(start.AddDays).ToList();
        var range = await service.RangeAsync(days[0], days[^1], null, cancellationToken);
        if (day)
        {
            return TypedResults.File(DayPlanPdf.Render(await DayPlanAsync(db, currentUser, range, days[0], clock, cancellationToken),
                await branding.GetAsync(cancellationToken)), "application/pdf", $"Tageseinteilung {days[0]:yyyy-MM-dd}.pdf");
        }

        var byPeople = rows?.ToLowerInvariant() == "people";
        var title = day ? "Tageseinteilung" : $"Plantafel KW {System.Globalization.ISOWeek.GetWeekOfYear(days[0].ToDateTime(TimeOnly.MinValue))}";
        var subject = day ? days[0].ToString("dddd, dd.MM.yyyy", German) : $"{days[0]:dd.MM.} bis {days[4]:dd.MM.yyyy}";
        var board = await BuildAsync(db, siteConditions, range, days, title, subject, byPeople, null, null, allDays: day, format,
            (await hr.VisibilityAsync(cancellationToken)).Reasons, clock, cancellationToken);
        var company = await branding.GetAsync(cancellationToken);
        var fileName = day ? $"Tageseinteilung {days[0]:yyyy-MM-dd}.pdf" : $"Kolonnenplan {days[0]:yyyy-MM-dd}.pdf";
        return TypedResults.File(PlanBoardPdf.Render(board, company), "application/pdf", fileName);
    }

    /// <summary>
    /// Tageseinteilung (<see cref="DayPlanPdf"/>): je Einsatz Bauvorhaben, Adresse, Zeit, eingeteilte Personen und was gemacht wird (Art und
    /// Tätigkeit, Notizen des Einsatzes als kurzer Hinweis), gruppiert nach Kolonne und je Kolonne nach Beginn (ohne Uhrzeit wie 07:00).
    /// </summary>
    private static async Task<DaySheet> DayPlanAsync(EstrichOneDbContext db, ICurrentUser currentUser, PlanningRange range, DateOnly day, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var me = await db.Set<User>().AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken);
        var crews = await db.Set<Crew>().AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(cancellationToken);
        Crew? Home(Guid user) => crews.FirstOrDefault(c => c.IsActive && (c.LeaderUserId == user || c.MemberUserIds.Contains(user)));

        // Ohne eingetragene Kolonne zählt die gemeinsame Stammkolonne der Eingeteilten.
        Crew? CrewOf(AssignmentView a)
        {
            if (a.CrewId is { } id)
            {
                return crews.FirstOrDefault(c => c.Id == id);
            }

            var homes = a.People.Select(p => Home(p.Id)).Distinct().ToList();
            return homes.Count == 1 ? homes[0] : null;
        }

        var rows = range.Assignments.Where(a => a.Day == day).Select(a => (Assignment: a, Crew: CrewOf(a)))
            .OrderBy(x => x.Crew is null ? int.MaxValue : crews.IndexOf(x.Crew))
            .ThenBy(x => x.Assignment.StartTime ?? PlanTimelinePdf.AllDayFrom).ThenBy(x => x.Assignment.BauakteNumber, StringComparer.CurrentCulture)
            .ThenBy(x => x.Assignment.BauakteTitle, StringComparer.CurrentCulture)
            .Select(x => new DaySheetRow(x.Assignment.BauakteNumber, x.Assignment.BauakteTitle, x.Assignment.BauakteAddress, x.Assignment.StartTime, x.Assignment.EndTime,
                [.. x.Assignment.People.OrderBy(p => p.Name, StringComparer.CurrentCulture)
                    .Select(p => new DaySheetPerson(p.Name, Home(p.Id) is { } home && home.Id != x.Crew?.Id ? home.Name : null))],
                Work(x.Assignment), x.Crew?.Name ?? "Ohne Kolonne"))
            .ToList();
        // Interne Bereiche (z. B. VERW) unter eigenem Zwischentitel am Ende: Kürzel statt Bauvorhaben-Nr., keine Adresse.
        rows.AddRange((range.Internal ?? []).Where(i => i.Day == day).OrderBy(i => i.StartTime ?? PlanTimelinePdf.AllDayFrom).ThenBy(i => i.AreaCode, StringComparer.Ordinal)
            .Select(i => new DaySheetRow(i.AreaCode, i.AreaName, null, i.StartTime, i.EndTime,
                [.. i.People.Select(p => p.Name).Order(StringComparer.CurrentCulture).Select(n => new DaySheetPerson(n))],
                string.IsNullOrWhiteSpace(i.Notes) ? string.Empty : i.Notes.Trim(), "Interne Bereiche")));
        var holiday = (range.Holidays ?? []).FirstOrDefault(h => h.Date == day)?.Name;
        return new DaySheet(day, holiday, rows, clock.GetUtcNow(), me);
    }

    /// <summary>Was gemacht wird: Art und Tätigkeit, Notizen gekürzt als Hinweis.</summary>
    private static string Work(AssignmentView a)
    {
        var kind = PlanBoardPdf.Kinds[a.Kind].Name;
        var work = string.IsNullOrWhiteSpace(a.Activity) ? kind : $"{kind}: {a.Activity.Trim()}";
        if (a.Notes is { } notes && !string.IsNullOrWhiteSpace(notes))
        {
            var flat = string.Join(' ', notes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            work += "\nHinweis: " + (flat.Length <= 140 ? flat : flat[..139].TrimEnd() + "…");
        }

        return work;
    }

    /// <summary>Plantafel aus dem Planungszeitraum: Zeilen, Karten (Einsätze und Vorbesetzungen), Abwesenheiten, Feiertage und Kürzel.</summary>
    private static async Task<PlanBoard> BuildAsync(EstrichOneDbContext db, IBauakteSiteConditions siteConditions, PlanningRange range, List<DateOnly> days, string title, string subject, bool people,
        Guid? crewId, Guid? onlyUser, bool allDays, string? format, bool showReasons, TimeProvider clock, CancellationToken cancellationToken)
    {
        var from = days[0];
        var to = days[^1];
        var crews = await db.Set<Crew>().AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(cancellationToken);
        var rosters = await db.Set<CrewDay>().AsNoTracking().Where(d => d.Day >= from && d.Day <= to).ToListAsync(cancellationToken);
        var assignments = range.Assignments.Where(a => crewId is null || a.CrewId == crewId).ToList();
        var crewIds = assignments.Where(a => a.CrewId is not null).Select(a => a.CrewId!.Value).ToHashSet();
        var shownCrews = crews.Where(c => (crewId is null ? c.IsActive || crewIds.Contains(c.Id) : c.Id == crewId)).ToList();

        // Personen: Tagesbesetzung, Vorbesetzungen und Stammbesetzung der gezeigten Kolonnen.
        var userIds = assignments.SelectMany(a => a.People.Select(p => p.Id))
            .Concat(crewId is null ? (range.Internal ?? []).SelectMany(i => i.People.Select(p => p.Id)) : [])
            .Concat(rosters.Where(r => shownCrews.Any(c => c.Id == r.CrewId)).SelectMany(r => r.MemberUserIds))
            .Concat(people && onlyUser is null ? shownCrews.Where(c => c.IsActive).SelectMany(c => c.MemberUserIds.Concat(c.LeaderUserId is { } l ? [l] : [])) : [])
            .Concat(onlyUser is { } own ? [own] : [])
            .Distinct().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, cancellationToken);
        var resourceIds = rosters.SelectMany(r => r.ResourceIds).Distinct().ToList();
        var resources = await db.Set<Resource>().AsNoTracking().Where(r => resourceIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name, cancellationToken);
        var conditions = await siteConditions.GetAsync([.. assignments.Select(a => a.BauakteId).Distinct()], cancellationToken);
        string NameOf(Guid id) => users.TryGetValue(id, out var u) ? u.DisplayName : "Unbekannt";

        // Besetzung und Abwesende als „M. Nachname“, keine Personenkürzel.
        var brief = PersonName.Shortener(users.Values.Select(u => u.DisplayName));

        PlanBoardCard Card(AssignmentView a, bool forPerson) => new(
            a.Day, a.StartTime, a.EndTime, a.BauakteNumber, a.BauakteTitle, Place(a.BauakteAddress), a.Kind, a.Activity,
            forPerson ? [] : [.. a.People.Select(p => brief(p.Name))], [.. a.People.Select(p => brief(p.Name))], [.. a.Resources.Select(r => r.Name)],
            forPerson ? a.CrewName ?? "ohne Kolonne" : null, a.Warnings, a.Notes, a.BauakteAddress,
            Conditions: conditions.GetValueOrDefault(a.BauakteId)?.Lines);

        PlanBoardCard RosterCard(CrewDay r, bool forPerson) => new(
            r.Day, null, null, null, string.Empty, null, AssignmentKind.Other, r.Note,
            forPerson ? [] : [.. r.MemberUserIds.Where(users.ContainsKey).OrderBy(NameOf, StringComparer.CurrentCulture).Select(id => brief(NameOf(id)))],
            [.. r.MemberUserIds.Where(users.ContainsKey).Select(NameOf).OrderBy(n => n, StringComparer.CurrentCulture).Select(brief)],
            [.. r.ResourceIds.Where(resources.ContainsKey).Select(id => resources[id])],
            forPerson ? crews.FirstOrDefault(c => c.Id == r.CrewId)?.Name : null, [], r.Note, null, Roster: true);

        // Interner Bereich (z. B. VERW): Kürzel als „Nummer“, Bezeichnung als Ort der Einplanung, keine Baustellenangaben.
        var internals = (range.Internal ?? []).Where(i => days.Contains(i.Day)).ToList();
        PlanBoardCard InternalCard(InternalAssignmentView i, bool forPerson) => new(
            i.Day, i.StartTime, i.EndTime, i.AreaCode, i.AreaName, null, AssignmentKind.Other, i.Notes ?? "Interner Bereich",
            forPerson ? [] : [.. i.People.Select(p => brief(p.Name))], [.. i.People.Select(p => brief(p.Name))], [], null, i.Warnings, i.Notes, null,
            AreaCode: i.AreaCode, AreaColor: i.AreaColor);

        static IEnumerable<PlanBoardCard> Ordered(IEnumerable<PlanBoardCard> cards) => cards.OrderBy(c => c.Day).ThenBy(c => c.Roster).ThenBy(c => c.Start ?? TimeOnly.MinValue);

        List<PlanBoardLane> lanes;
        if (people)
        {
            lanes = users.Values.Where(u => onlyUser is null
                    ? u.IsActive || assignments.Any(a => a.People.Any(p => p.Id == u.Id)) || internals.Any(i => i.People.Any(p => p.Id == u.Id))
                    : u.Id == onlyUser)
                .OrderBy(u => PlanBoardPdf.LastFirst(u.DisplayName), StringComparer.CurrentCulture)
                .Select(u =>
                {
                    var cards = assignments.Where(a => a.People.Any(p => p.Id == u.Id)).Select(a => Card(a, true))
                        .Concat(rosters.Where(r => r.MemberUserIds.Contains(u.Id) && !assignments.Any(a => a.Day == r.Day && a.CrewId == r.CrewId))
                            .Select(r => RosterCard(r, true)))
                        .Concat(internals.Where(i => i.People.Any(p => p.Id == u.Id)).Select(i => InternalCard(i, true)));
                    var absences = new Dictionary<DateOnly, string>();
                    foreach (var absence in range.Absences.Where(a => a.UserId == u.Id))
                    {
                        for (var d = Max(absence.From, from); d <= Min(absence.To, to); d = d.AddDays(1))
                        {
                            // Druckpläne nennen nie den Abwesenheitsgrund.
                            absences[d] = absence.IsHalf(d) ? "½ Abwesend" : "Abwesend";
                        }
                    }

                    return new PlanBoardLane(PlanBoardPdf.LastFirst(u.DisplayName), [.. Ordered(cards)], absences);
                }).ToList();
        }
        else
        {
            var empty = new Dictionary<DateOnly, string>();
            lanes = shownCrews.Select(c => new PlanBoardLane(c.Name,
                [.. Ordered(assignments.Where(a => a.CrewId == c.Id).Select(a => Card(a, false))
                    .Concat(rosters.Where(r => r.CrewId == c.Id && !assignments.Any(a => a.Day == r.Day && a.CrewId == c.Id)).Select(r => RosterCard(r, false))))],
                empty)).ToList();
            if (crewId is null && assignments.Any(a => a.CrewId is null))
            {
                lanes.Add(new PlanBoardLane("Ohne Kolonne", [.. Ordered(assignments.Where(a => a.CrewId is null).Select(a => Card(a, false)))], empty));
            }

            // Je internem Bereich mit Einplanungen eine eigene Zeile unter den Kolonnen, z. B. „VERW Verwaltung“.
            if (crewId is null)
            {
                lanes.AddRange(internals.GroupBy(i => (i.AreaId, i.AreaCode, i.AreaName)).OrderBy(g => g.Key.AreaCode, StringComparer.Ordinal)
                    .Select(g => new PlanBoardLane($"{g.Key.AreaCode} {g.Key.AreaName}", [.. Ordered(g.Select(i => InternalCard(i, false)))], empty)));
            }
        }

        var absent = people ? null : range.Absences.Select(a => new PlanBoardAbsence(Max(a.From, from), Min(a.To, to),
            brief(a.UserName), PlanBoardPdf.AbsenceCodes[AbsenceKind.Other].Code)).ToList();
        var crewName = crewId is null ? null : shownCrews.FirstOrDefault()?.Name;
        var info = new List<(string, string?)>
        {
            ("Zeilen", people ? "Mitarbeiter" : "Kolonnen"),
            ("Kolonne", crewName),
            ("Einsätze", assignments.Count(a => days.Contains(a.Day)).ToString(German)),
        };
        return new PlanBoard(title, subject, people ? "Mitarbeiter" : "Kolonne", days, lanes,
            (range.Holidays ?? []).ToDictionary(h => h.Date, h => h.Name), absent, info, clock.GetUtcNow(),
            A3: string.Equals(format, "a3", StringComparison.OrdinalIgnoreCase), AllDays: allDays, ShowAbsenceReasons: false);
    }

    private static ProblemHttpResult Invalid(string code, string detail) => TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest,
        title: "Ungültige Angaben", detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    /// <summary>Ort aus der Adresse („Straße, PLZ Ort“): der Ort ohne Postleitzahl.</summary>
    internal static string? Place(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        var last = address[(address.LastIndexOf(',') + 1)..].Trim();
        var space = last.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 && last[..space].All(char.IsDigit) ? last[(space + 1)..] : last;
    }

    /// <summary>Papierformat des Wochenplans: a4 (hoch, Standard), a4q (quer) oder a3 (quer).</summary>
    private static TimelineFormat FormatOf(string? format) => format?.ToLowerInvariant() switch
    {
        "a3" => TimelineFormat.A3Landscape,
        "a4q" or "quer" => TimelineFormat.A4Landscape,
        _ => TimelineFormat.A4Portrait,
    };
}

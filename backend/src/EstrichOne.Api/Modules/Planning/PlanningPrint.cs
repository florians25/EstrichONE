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
/// Tageseinteilung (ein Tag, breite Karten mit Adresse, Besetzung, Geräten und Hinweisen) und Arbeitsplan (mehrere Wochen, optional nur eine
/// Kolonne oder die eigenen Einsätze). Baustellenbedingungen (Zugang, Anlieferung, Wasser, Strom, Restsand) stehen in der Tageseinteilung
/// ausgeschrieben, im Wochenraster kurz. Abwesenheiten stehen in der Mitarbeiteransicht in der Zeile, sonst in der Fußzeile „Abwesend“.
/// </summary>
internal static class PlanningPrint
{
    public static void Map(RouteGroupBuilder planning)
    {
        planning.MapGet("/print.pdf", CreateAsync).WithName("PlanningPdf")
            .WithSummary("Plantafel als PDF: mode=week|day, from (Tag bzw. Montag), rows=crews|people, format=a4|a3 (Querformat); "
                + "Samstag und Sonntag erscheinen, sobald dort etwas geplant ist (weekend bleibt für ältere Clients erlaubt)")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .RequirePermission(Permissions.PlanningRead);
        planning.MapGet("/work-plan.pdf", WorkPlanAsync).WithName("WorkPlanPdf")
            .WithSummary("Arbeitsplan als Plantafel: from (Standard heute), days (1 bis 31, Standard 7), crewId, mine=true (nur eigene Einsätze), format=a4|a3")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .RequirePermission(Permissions.PlanningRead);
    }

    /// <summary>Arbeitsplan: je Kalenderwoche ein Raster; mit Kolonne nur deren Zeile, mit „mine“ nur die eigene Zeile.</summary>
    private static async Task<FileContentHttpResult> WorkPlanAsync(
        PlanningService service, EstrichOneDbContext db, IPdfBranding branding, ICurrentUser currentUser, IBauakteSiteConditions siteConditions,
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
            allDays: false, format, clock, cancellationToken);
        var company = await branding.GetAsync(cancellationToken);
        return TypedResults.File(PlanBoardPdf.Render(board, company), "application/pdf", $"Arbeitsplan {start:yyyy-MM-dd}.pdf");
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> CreateAsync(
        PlanningService service, EstrichOneDbContext db, IPdfBranding branding, IBauakteSiteConditions siteConditions, TimeProvider clock,
        CancellationToken cancellationToken, [FromQuery] DateOnly? from = null, [FromQuery] string? mode = null, [FromQuery] string? rows = null, [FromQuery] bool weekend = false,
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
        var byPeople = rows?.ToLowerInvariant() == "people";
        var title = day ? "Tageseinteilung" : $"Plantafel KW {System.Globalization.ISOWeek.GetWeekOfYear(days[0].ToDateTime(TimeOnly.MinValue))}";
        var subject = day ? days[0].ToString("dddd, dd.MM.yyyy", German) : $"{days[0]:dd.MM.} bis {days[4]:dd.MM.yyyy}";
        var board = await BuildAsync(db, siteConditions, range, days, title, subject, byPeople, null, null, allDays: day, format, clock, cancellationToken);
        var company = await branding.GetAsync(cancellationToken);
        var fileName = day ? $"Tageseinteilung {days[0]:yyyy-MM-dd}.pdf" : $"Kolonnenplan {days[0]:yyyy-MM-dd}.pdf";
        return TypedResults.File(PlanBoardPdf.Render(board, company), "application/pdf", fileName);
    }

    /// <summary>Plantafel aus dem Planungszeitraum: Zeilen, Karten (Einsätze und Vorbesetzungen), Abwesenheiten, Feiertage und Kürzel.</summary>
    private static async Task<PlanBoard> BuildAsync(EstrichOneDbContext db, IBauakteSiteConditions siteConditions, PlanningRange range, List<DateOnly> days, string title, string subject, bool people,
        Guid? crewId, Guid? onlyUser, bool allDays, string? format, TimeProvider clock, CancellationToken cancellationToken)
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
            .Concat(rosters.Where(r => shownCrews.Any(c => c.Id == r.CrewId)).SelectMany(r => r.MemberUserIds))
            .Concat(people && onlyUser is null ? shownCrews.Where(c => c.IsActive).SelectMany(c => c.MemberUserIds.Concat(c.LeaderUserId is { } l ? [l] : [])) : [])
            .Concat(onlyUser is { } own ? [own] : [])
            .Distinct().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, cancellationToken);
        var resourceIds = rosters.SelectMany(r => r.ResourceIds).Distinct().ToList();
        var resources = await db.Set<Resource>().AsNoTracking().Where(r => resourceIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name, cancellationToken);
        var conditions = await siteConditions.GetAsync([.. assignments.Select(a => a.BauakteId).Distinct()], cancellationToken);
        var codes = PlanBoardPdf.Codes(users.Values.Select(u => (u.Id, u.DisplayName)));
        string Code(Guid id) => codes.GetValueOrDefault(id) ?? "?";
        string NameOf(Guid id) => users.TryGetValue(id, out var u) ? u.DisplayName : "Unbekannt";

        PlanBoardCard Card(AssignmentView a, bool forPerson) => new(
            a.Day, a.StartTime, a.EndTime, a.BauakteNumber, a.BauakteTitle, Place(a.BauakteAddress), a.Kind, a.Activity,
            forPerson ? [] : [.. a.People.Select(p => Code(p.Id))], [.. a.People.Select(p => p.Name)], [.. a.Resources.Select(r => r.Name)],
            forPerson ? a.CrewName ?? "ohne Kolonne" : null, a.Warnings, a.Notes, a.BauakteAddress,
            Conditions: conditions.GetValueOrDefault(a.BauakteId)?.Lines);

        PlanBoardCard RosterCard(CrewDay r, bool forPerson) => new(
            r.Day, null, null, null, string.Empty, null, AssignmentKind.Other, r.Note,
            forPerson ? [] : [.. r.MemberUserIds.Where(users.ContainsKey).OrderBy(NameOf, StringComparer.CurrentCulture).Select(Code)],
            [.. r.MemberUserIds.Where(users.ContainsKey).Select(NameOf).OrderBy(n => n, StringComparer.CurrentCulture)],
            [.. r.ResourceIds.Where(resources.ContainsKey).Select(id => resources[id])],
            forPerson ? crews.FirstOrDefault(c => c.Id == r.CrewId)?.Name : null, [], r.Note, null, Roster: true);

        static IEnumerable<PlanBoardCard> Ordered(IEnumerable<PlanBoardCard> cards) => cards.OrderBy(c => c.Day).ThenBy(c => c.Roster).ThenBy(c => c.Start ?? TimeOnly.MinValue);

        List<PlanBoardLane> lanes;
        if (people)
        {
            lanes = users.Values.Where(u => onlyUser is null ? u.IsActive || assignments.Any(a => a.People.Any(p => p.Id == u.Id)) : u.Id == onlyUser)
                .OrderBy(u => PlanBoardPdf.LastFirst(u.DisplayName), StringComparer.CurrentCulture)
                .Select(u =>
                {
                    var cards = assignments.Where(a => a.People.Any(p => p.Id == u.Id)).Select(a => Card(a, true))
                        .Concat(rosters.Where(r => r.MemberUserIds.Contains(u.Id) && !assignments.Any(a => a.Day == r.Day && a.CrewId == r.CrewId))
                            .Select(r => RosterCard(r, true)));
                    var absences = new Dictionary<DateOnly, string>();
                    foreach (var absence in range.Absences.Where(a => a.UserId == u.Id))
                    {
                        for (var d = Max(absence.From, from); d <= Min(absence.To, to); d = d.AddDays(1))
                        {
                            var text = absence.Label is { Length: > 0 } label && absence.Kind != AbsenceKind.Other
                                ? label : PlanBoardPdf.AbsenceCodes[absence.Kind].Name;
                            absences[d] = absence.IsHalf(d) ? $"½ {text}" : char.ToUpper(text[0], German) + text[1..];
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
        }

        var absent = people ? null : range.Absences.Select(a => new PlanBoardAbsence(Max(a.From, from), Min(a.To, to),
            PlanBoardPdf.Short(a.UserName), PlanBoardPdf.AbsenceCodes[a.Kind].Code)).ToList();
        var shownCodes = people ? [] : lanes.SelectMany(l => l.Cards).SelectMany(c => c.Staff).ToHashSet();
        var legend = people ? [] : codes.Where(c => shownCodes.Contains(c.Value)).OrderBy(c => c.Value, StringComparer.Ordinal)
            .Select(c => (c.Value, NameOf(c.Key))).ToList();
        var crewName = crewId is null ? null : shownCrews.FirstOrDefault()?.Name;
        var info = new List<(string, string?)>
        {
            ("Zeilen", people ? "Mitarbeiter" : "Kolonnen"),
            ("Kolonne", crewName),
            ("Einsätze", assignments.Count(a => days.Contains(a.Day)).ToString(German)),
        };
        return new PlanBoard(title, subject, people ? "Mitarbeiter" : "Kolonne", days, lanes,
            (range.Holidays ?? []).ToDictionary(h => h.Date, h => h.Name), absent, legend, info, clock.GetUtcNow(),
            A3: string.Equals(format, "a3", StringComparison.OrdinalIgnoreCase), AllDays: allDays);
    }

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
}

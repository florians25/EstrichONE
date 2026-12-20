using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Eingebaute Ebene (nur lesen): Baustellenplanung oder Abwesenheiten.</summary>
/// <param name="Key"><c>planning</c> oder <c>absences</c>.</param>
/// <param name="Filter">Nur Baustellenplanung: <c>mine</c> (eigene Einsätze), <c>all</c> oder <c>crew:{id}</c>.</param>
/// <param name="Available">Für den Benutzer nutzbar (Modul an, Rechte vorhanden).</param>
/// <param name="CanSeeAll">Alle Einsätze und Kolonnen wählbar („Planung sehen“).</param>
/// <param name="ColorBy">Nur Baustellenplanung: Farbe der Einsätze nach <c>bauakte</c> (Vorgabe), <c>crew</c> (Kolonnenfarbe) oder <c>layer</c> (eine Farbe).</param>
/// <param name="CanPlan">Einsätze im Kalender anlegen, verschieben und bearbeiten („Einsätze planen“).</param>
public sealed record CalendarLayerResponse(string Key, string Name, string Color, bool Hidden, string? Filter, bool Available, bool CanSeeAll, string? Hint,
    string? ColorBy = null, bool CanPlan = false);

/// <param name="Hidden">Ausblenden (ohne Angabe unverändert).</param>
/// <param name="Color">Eigene Farbe #RRGGBB; leer = Farbe des Kalenders (ohne Angabe unverändert).</param>
/// <param name="Filter">Nur <c>layer:planning</c>: <c>mine</c>, <c>all</c> oder <c>crew:{id}</c>.</param>
/// <param name="ColorBy">Nur <c>layer:planning</c>: <c>bauakte</c>, <c>crew</c> oder <c>layer</c>.</param>
public sealed record SaveCalendarPreferenceRequest(bool? Hidden = null, [property: MaxLength(7)] string? Color = null, [property: MaxLength(60)] string? Filter = null,
    bool ResetColor = false, [property: MaxLength(20)] string? ColorBy = null);

public sealed record CalendarShareEntry(CalendarPrincipalType PrincipalType, Guid PrincipalId, CalendarAccess Access, string? Name = null);

public sealed record SaveCalendarSharesRequest(IReadOnlyList<CalendarShareEntry> Shares);

/// <summary>Eintrag einer Ebene: ein Einsatz (Bauakte, Kolonne, Personen, Zeit) bzw. eine Abwesenheit.</summary>
/// <param name="Layer"><c>planning</c> oder <c>absences</c>.</param>
/// <param name="Mine">Der Benutzer ist eingeteilt bzw. selbst abwesend.</param>
/// <param name="Editable">Einsatz: im Kalender verschieben und bearbeiten („Einsätze planen“).</param>
/// <param name="StartTime">Einsatz: Beginn wie geplant (leer = ganztägig).</param>
/// <param name="EndTime">Einsatz: Ende wie geplant (leer = ohne Ende; <see cref="End"/> ist dann Beginn plus zwei Stunden).</param>
public sealed record CalendarOverlayItem(
    string Layer, Guid Id, string Title, string? Subtitle, DateOnly Day, DateTime Start, DateTime End, bool AllDay, string Color,
    Guid? BauakteId, string? BauakteNumber, string? BauakteTitle, string? Address, Guid? CrewId, string? CrewName, IReadOnlyList<PersonRef> People,
    IReadOnlyList<string> Resources, string? Activity, string? Kind, bool Mine, IReadOnlyList<string> Warnings, string? Notes,
    bool Editable = false, TimeOnly? StartTime = null, TimeOnly? EndTime = null);

/// <summary>
/// Farbpalette der Kalender (zwölf gut unterscheidbare Farben). Jede Farbe erreicht mit weißer oder dunkler Schrift
/// mindestens 4,5 : 1 nach WCAG. Einsätze ohne eigene Farbe erhalten je Bauakte bzw. Kolonne eine feste Farbe daraus.
/// </summary>
public static class CalendarPalette
{
    public static readonly IReadOnlyList<(string Color, string Name)> Colors =
    [
        ("#AA0808", "Rot"), ("#E57373", "Koralle"), ("#E76500", "Orange"), ("#F2C230", "Gelb"), ("#8D6E00", "Ocker"), ("#188918", "Grün"),
        ("#00838F", "Petrol"), ("#0064D9", "Blau"), ("#1B3B6F", "Dunkelblau"), ("#7800A4", "Violett"), ("#C0399F", "Magenta"), ("#5D6D7E", "Graphit"),
    ];

    /// <summary>Feste Farbe zu einer ID (gleiche Bauakte, gleiche Farbe auf allen Geräten).</summary>
    public static string For(Guid id)
    {
        var hash = 2166136261u;
        foreach (var b in id.ToByteArray())
        {
            hash = (hash ^ b) * 16777619u;
        }

        return Colors[(int)(hash % (uint)Colors.Count)].Color;
    }
}

/// <param name="PlanningFilter">Angewendeter Filter der Baustellenplanung.</param>
public sealed record CalendarOverlayResponse(DateOnly From, DateOnly To, string PlanningFilter, bool PlanningAvailable, bool AbsencesAvailable,
    IReadOnlyList<CalendarOverlayItem> Items, IReadOnlyList<Holiday> Holidays);

internal static partial class CalendarEndpoints
{
    public const string PlanningKey = "layer:planning";
    public const string AbsencesKey = "layer:absences";
    public const string PlanningColor = "#0B2D5B";
    public const string AbsenceColor = "#7A5BA8";

    /// <summary>Farbe der Einsätze: je Bauakte (Vorgabe), je Kolonne oder eine Farbe für die ganze Ebene.</summary>
    private static readonly string[] ColorModes = ["bauakte", "crew", "layer"];

    /// <summary>Gespeicherte Farbwahl; ältere Einstellungen mit eigener Ebenenfarbe bleiben einfarbig.</summary>
    private static string ColorByOf(CalendarUserSetting? setting) =>
        setting?.ColorBy is { } mode && ColorModes.Contains(mode) ? mode : setting?.Color is not null ? "layer" : "bauakte";

    /// <summary>Farbe eines Einsatzes nach der Farbwahl.</summary>
    internal static string AssignmentColor(string colorBy, string? layerColor, Guid bauakteId, Guid? crewId, string? crewColor) => colorBy switch
    {
        "layer" => layerColor ?? PlanningColor,
        "crew" => crewColor ?? (crewId is { } crew ? CalendarPalette.For(crew) : layerColor ?? PlanningColor),
        _ => CalendarPalette.For(bauakteId),
    };

    private static async Task<(bool Planning, bool Absences)> LayerAvailabilityAsync(CalendarService service, ISystemSettings settings, CancellationToken cancellationToken)
    {
        var modules = (await settings.GetAsync(cancellationToken)).Modules;
        var rights = await service.RightsAsync(cancellationToken);
        return (modules.IsEnabled(AppModules.Planning), modules.IsEnabled(AppModules.Planning) && rights.PlanningRead);
    }

    private static async Task<Ok<List<CalendarLayerResponse>>> LayersAsync(CalendarService service, EstrichOneDbContext db, ISystemSettings settings,
        CancellationToken cancellationToken)
    {
        var (planning, absences) = await LayerAvailabilityAsync(service, settings, cancellationToken);
        var rights = await service.RightsAsync(cancellationToken);
        var userId = service.UserId;
        var stored = await db.Set<CalendarUserSetting>().AsNoTracking().Where(s => s.UserId == userId && (s.Key == PlanningKey || s.Key == AbsencesKey))
            .ToDictionaryAsync(s => s.Key, cancellationToken);
        var p = stored.GetValueOrDefault(PlanningKey);
        var a = stored.GetValueOrDefault(AbsencesKey);
        return TypedResults.Ok(new List<CalendarLayerResponse>
        {
            new("planning", "Baustellenplanung", p?.Color ?? PlanningColor, p?.Hidden ?? false, EffectiveFilter(p?.Filter, rights), planning, rights.PlanningRead,
                planning ? null : "Das Modul Disposition ist ausgeschaltet.", ColorByOf(p), planning && rights.PlanningManage),
            new("absences", "Abwesenheiten", a?.Color ?? AbsenceColor, a?.Hidden ?? true, null, absences, rights.PlanningRead,
                absences ? null : "Abwesenheiten sieht, wer die Planung sehen darf."),
        });
    }

    /// <summary>Filter der Baustellenplanung: ohne „Planung sehen“ immer die eigenen Einsätze.</summary>
    private static string EffectiveFilter(string? filter, CalendarRights rights)
    {
        if (!rights.PlanningRead)
        {
            return "mine";
        }

        return filter is "all" or "mine" || (filter?.StartsWith("crew:", StringComparison.Ordinal) == true && Guid.TryParse(filter[5..], out _))
            ? filter!
            : "all";
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SavePreferenceAsync(
        string key, SaveCalendarPreferenceRequest request, CalendarService service, EstrichOneDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (key is "planning" or "absences")
        {
            key = $"layer:{key}";
        }

        if (key.StartsWith(CalendarCategoryEndpoints.PreferencePrefix, StringComparison.Ordinal))
        {
            var categoryId = Guid.TryParse(key[CalendarCategoryEndpoints.PreferencePrefix.Length..], out var cid) ? cid : Guid.Empty;
            if (!await db.Set<CalendarCategory>().AnyAsync(c => c.Id == categoryId, cancellationToken))
            {
                return NotFound("Kategorie nicht gefunden");
            }

            key = CalendarCategoryEndpoints.PreferencePrefix + categoryId;
            if (request.Color is not null || request.Filter is not null || request.ColorBy is not null)
            {
                return Validation("Kategorien lassen sich nur ein- und ausblenden.");
            }
        }
        else if (key is not (PlanningKey or AbsencesKey))
        {
            var calendar = Guid.TryParse(key, out var id) ? await db.Set<Calendar>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken) : null;
            if (calendar is null || await service.AccessAsync(calendar, cancellationToken) == CalendarAccess.None)
            {
                return NotFound("Kalender nicht gefunden");
            }

            key = calendar.Id.ToString();
        }

        string? color = null;
        if (!string.IsNullOrWhiteSpace(request.Color))
        {
            try
            {
                color = PlanningText.Color(request.Color);
            }
            catch (ArgumentException)
            {
                return Validation("Bitte eine Farbe im Format #RRGGBB wählen.");
            }
        }

        if (request.ColorBy is { } mode && (key != PlanningKey || !ColorModes.Contains(mode)))
        {
            return Validation("Farbe nach: bauakte, crew oder layer (nur Baustellenplanung).");
        }

        if (request.Filter is { } filter && (key != PlanningKey
            || !(filter is "mine" or "all" || (filter.StartsWith("crew:", StringComparison.Ordinal) && Guid.TryParse(filter[5..], out _)))))
        {
            return Validation("Filter: mine, all oder crew:ID (nur Baustellenplanung).");
        }

        var userId = service.UserId;
        var row = await db.Set<CalendarUserSetting>().SingleOrDefaultAsync(s => s.UserId == userId && s.Key == key, cancellationToken);
        if (row is null)
        {
            row = CalendarUserSetting.Create(userId, key);
            if (key == AbsencesKey)
            {
                row.Hidden = true;
            }

            db.Add(row);
        }

        row.Hidden = request.Hidden ?? row.Hidden;
        row.Color = request.ResetColor ? null : color ?? row.Color;
        row.Filter = request.Filter ?? row.Filter;
        row.ColorBy = request.ColorBy ?? row.ColorBy;
        row.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<List<CalendarShareEntry>>, ProblemHttpResult>> ListSharesAsync(
        Guid id, CalendarService service, EstrichOneDbContext db, IRoleAssignments roles, CancellationToken cancellationToken)
    {
        var calendar = await db.Set<Calendar>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        var access = calendar is null ? CalendarAccess.None : await service.AccessAsync(calendar, cancellationToken);
        if (calendar is null || access == CalendarAccess.None)
        {
            return NotFound("Kalender nicht gefunden");
        }

        if (access < CalendarAccess.Manage)
        {
            return Forbidden("Freigaben sieht der Besitzer bzw. wer Kalender verwalten darf.");
        }

        return TypedResults.Ok(await SharesOfAsync(id, db, roles, cancellationToken));
    }

    private static async Task<List<CalendarShareEntry>> SharesOfAsync(Guid id, EstrichOneDbContext db, IRoleAssignments roles, CancellationToken cancellationToken)
    {
        var shares = await db.Set<CalendarShare>().AsNoTracking().Where(s => s.CalendarId == id).ToListAsync(cancellationToken);
        var userIds = shares.Where(s => s.PrincipalType == CalendarPrincipalType.User).Select(s => s.PrincipalId).ToList();
        var crewIds = shares.Where(s => s.PrincipalType == CalendarPrincipalType.Crew).Select(s => s.PrincipalId).ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var crews = await db.Set<Crew>().AsNoTracking().Where(c => crewIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var roleNames = shares.Any(s => s.PrincipalType == CalendarPrincipalType.Role) ? await roles.GetRoleNamesAsync(cancellationToken) : new Dictionary<Guid, string>();
        return shares.Select(s => new CalendarShareEntry(s.PrincipalType, s.PrincipalId, s.Access, s.PrincipalType switch
        {
            CalendarPrincipalType.User => users.GetValueOrDefault(s.PrincipalId),
            CalendarPrincipalType.Crew => crews.GetValueOrDefault(s.PrincipalId),
            _ => roleNames.GetValueOrDefault(s.PrincipalId),
        })).OrderBy(s => s.PrincipalType).ThenBy(s => s.Name, StringComparer.CurrentCulture).ToList();
    }

    private static async Task<Results<Ok<List<CalendarShareEntry>>, ProblemHttpResult>> SaveSharesAsync(
        Guid id, SaveCalendarSharesRequest request, CalendarService service, EstrichOneDbContext db, IRoleAssignments roles, IAuditLog audit,
        CalendarHub hub, CancellationToken cancellationToken)
    {
        var calendar = await db.Set<Calendar>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        var access = calendar is null ? CalendarAccess.None : await service.AccessAsync(calendar, cancellationToken);
        if (calendar is null || access == CalendarAccess.None)
        {
            return NotFound("Kalender nicht gefunden");
        }

        if (access < CalendarAccess.Manage)
        {
            return Forbidden("Freigaben ändert der Besitzer bzw. wer Kalender verwalten darf.");
        }

        var entries = request.Shares.DistinctBy(s => (s.PrincipalType, s.PrincipalId)).ToList();
        if (entries.Count > 200 || entries.Any(s => s.Access is not (CalendarAccess.Read or CalendarAccess.Edit)))
        {
            return Validation("Freigaben nur zum Lesen oder Bearbeiten, höchstens 200.");
        }

        var userIds = entries.Where(s => s.PrincipalType == CalendarPrincipalType.User).Select(s => s.PrincipalId).ToList();
        var crewIds = entries.Where(s => s.PrincipalType == CalendarPrincipalType.Crew).Select(s => s.PrincipalId).ToList();
        var roleIds = entries.Where(s => s.PrincipalType == CalendarPrincipalType.Role).Select(s => s.PrincipalId).ToList();
        var roleNames = roleIds.Count > 0 ? await roles.GetRoleNamesAsync(cancellationToken) : new Dictionary<Guid, string>();
        if (await db.Set<User>().CountAsync(u => userIds.Contains(u.Id) && !u.IsPortalUser, cancellationToken) != userIds.Count
            || await db.Set<Crew>().CountAsync(c => crewIds.Contains(c.Id), cancellationToken) != crewIds.Count
            || roleIds.Any(r => !roleNames.ContainsKey(r)))
        {
            return Validation("Unbekannte Benutzer, Rollen oder Kolonnen.");
        }

        if (calendar.IsPrivate && entries.Count > 0)
        {
            return Validation("Ein privater Kalender lässt sich nicht freigeben. Stellen Sie ihn zuerst auf „für alle sichtbar“.");
        }

        if (calendar.Kind == CalendarKind.Personal && userIds.Contains(calendar.OwnerUserId ?? Guid.Empty))
        {
            return Validation("Der Besitzer braucht keine Freigabe.");
        }

        await db.Set<CalendarShare>().Where(s => s.CalendarId == id).ExecuteDeleteAsync(cancellationToken);
        db.AddRange(entries.Select(s => CalendarShare.Create(id, s.PrincipalType, s.PrincipalId, s.Access)));
        audit.Record("calendar.shares.changed", service.UserId, "calendar", id.ToString(), new Dictionary<string, string?>
        {
            ["count"] = entries.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        await db.SaveChangesAsync(cancellationToken);
        service.Reset();
        hub.Publish(new CalendarChange("calendar", id));
        return TypedResults.Ok(await SharesOfAsync(id, db, roles, cancellationToken));
    }

    private static async Task<Results<Ok<CalendarOverlayResponse>, ProblemHttpResult>> OverlayAsync(
        CalendarService service, PlanningService planning, EstrichOneDbContext db, ISystemSettings settings, CancellationToken cancellationToken,
        [FromQuery] string? from = null, [FromQuery] string? to = null, [FromQuery(Name = "planning")] string? planningFilter = null,
        [FromQuery] bool? absences = null)
    {
        if (!PlanningService.TryParseDay(from, out var start) || !PlanningService.TryParseDay(to, out var end) || end < start
            || end.DayNumber - start.DayNumber > 61)
        {
            return InvalidRange("from und to im Format JJJJ-MM-TT, höchstens 62 Tage.");
        }

        var rights = await service.RightsAsync(cancellationToken);
        var (planningOn, absencesOn) = await LayerAvailabilityAsync(service, settings, cancellationToken);
        var userId = service.UserId;
        var stored = await db.Set<CalendarUserSetting>().AsNoTracking().Where(s => s.UserId == userId && (s.Key == PlanningKey || s.Key == AbsencesKey))
            .ToDictionaryAsync(s => s.Key, cancellationToken);
        var filter = EffectiveFilter(planningFilter ?? stored.GetValueOrDefault(PlanningKey)?.Filter, rights);
        var showPlanning = planningOn && (planningFilter is not null || !(stored.GetValueOrDefault(PlanningKey)?.Hidden ?? false));
        var showAbsences = absencesOn && (absences ?? !(stored.GetValueOrDefault(AbsencesKey)?.Hidden ?? true));
        var planningColor = stored.GetValueOrDefault(PlanningKey)?.Color;
        var colorBy = ColorByOf(stored.GetValueOrDefault(PlanningKey));
        var editable = planningOn && rights.PlanningManage;
        var absenceColor = stored.GetValueOrDefault(AbsencesKey)?.Color ?? AbsenceColor;
        if (!showPlanning && !showAbsences)
        {
            return TypedResults.Ok(new CalendarOverlayResponse(start, end, filter, planningOn, absencesOn, [], []));
        }

        var range = await planning.RangeAsync(start, end, filter == "mine" ? userId : null, cancellationToken);
        var items = new List<CalendarOverlayItem>();
        if (showPlanning)
        {
            var assignments = range.Assignments.AsEnumerable();
            if (filter.StartsWith("crew:", StringComparison.Ordinal) && Guid.TryParse(filter[5..], out var crewId))
            {
                assignments = assignments.Where(a => a.CrewId == crewId);
            }

            foreach (var a in assignments)
            {
                var timed = a.StartTime is not null;
                var begin = a.Day.ToDateTime(a.StartTime ?? TimeOnly.MinValue);
                var finish = timed
                    ? a.Day.ToDateTime(a.EndTime is { } e && e > a.StartTime!.Value ? e : a.StartTime!.Value.AddHours(2))
                    : a.Day.AddDays(1).ToDateTime(TimeOnly.MinValue);
                var title = string.Join(" ", new[] { a.BauakteNumber, a.BauakteTitle }.Where(x => !string.IsNullOrWhiteSpace(x)));
                var subtitle = string.Join(", ", new[] { a.CrewName, a.Activity }.Where(x => !string.IsNullOrWhiteSpace(x)));
                items.Add(new CalendarOverlayItem("planning", a.Id, title, subtitle.Length == 0 ? null : subtitle, a.Day, begin, finish, !timed,
                    AssignmentColor(colorBy, planningColor, a.BauakteId, a.CrewId, a.CrewColor), a.BauakteId, a.BauakteNumber, a.BauakteTitle, a.BauakteAddress,
                    a.CrewId, a.CrewName, a.People, a.Resources.Select(r => r.Name).ToList(), a.Activity, a.Kind.ToString(), a.People.Any(p => p.Id == userId),
                    a.Warnings, a.Notes, editable, a.StartTime, a.EndTime));
            }

            // Interne Bereiche (z. B. VERW Bürozeit): ohne Bauakte, Adresse und Route; nicht im Kalender verschiebbar.
            if (!filter.StartsWith("crew:", StringComparison.Ordinal))
            {
                foreach (var i in range.Internal ?? [])
                {
                    var timed = i.StartTime is not null;
                    var begin = i.Day.ToDateTime(i.StartTime ?? TimeOnly.MinValue);
                    var finish = timed
                        ? i.Day.ToDateTime(i.EndTime is { } e && e > i.StartTime!.Value ? e : i.StartTime!.Value.AddHours(2))
                        : i.Day.AddDays(1).ToDateTime(TimeOnly.MinValue);
                    items.Add(new CalendarOverlayItem("planning", i.Id, $"{i.AreaCode} {i.AreaName}", string.IsNullOrWhiteSpace(i.Notes) ? "Interner Bereich" : i.Notes,
                        i.Day, begin, finish, !timed, i.AreaColor ?? planningColor ?? PlanningColor, null, null, null, null, null, null, i.People, [], null, "internal",
                        i.People.Any(p => p.Id == userId), i.Warnings, i.Notes, false, i.StartTime, i.EndTime));
                }
            }
        }

        if (showAbsences)
        {
            var all = filter == "mine" ? await planning.RangeAsync(start, end, null, cancellationToken) : range;
            foreach (var a in all.Absences)
            {
                var label = a.Label ?? "Abwesend";
                items.Add(new CalendarOverlayItem("absences", a.Id, $"{a.UserName}: {label}", a.HalfDayStart || a.HalfDayEnd ? "halber Tag" : null, a.From,
                    a.From.ToDateTime(TimeOnly.MinValue), a.To.AddDays(1).ToDateTime(TimeOnly.MinValue), true, a.Color ?? absenceColor, null, null, null, null,
                    null, null, [new PersonRef(a.UserId, a.UserName)], [], null, a.Kind.ToString(), a.UserId == userId, [], null));
            }
        }

        return TypedResults.Ok(new CalendarOverlayResponse(start, end, filter, planningOn, absencesOn,
            items.OrderBy(i => i.Start).ThenBy(i => i.Title, StringComparer.CurrentCulture).ToList(), range.Holidays ?? []));
    }
}

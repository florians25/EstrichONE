using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

public sealed record CrewRef(Guid Id, string Name, string? Color);

/// <summary>Ein Vorkommen eines Termins im angefragten Zeitraum (bei Serien je Wiederholung eines).</summary>
/// <param name="OccurrenceDate">Bei Serien: Tag des Vorkommens (zum Verschieben oder Löschen nur dieses Termins).</param>
/// <param name="Color">Eigene Farbe des Termins, sonst leer (dann <paramref name="CalendarColor"/> bzw. Farbe der Terminart).</param>
/// <param name="People">Alle Beteiligten: Teilnehmer und Mitglieder der eingeladenen Kolonnen.</param>
/// <param name="MyResponse">Eigene Antwort, wenn der Benutzer eingeladen ist (sonst leer).</param>
/// <param name="CalendarColor">Farbe des Kalenders (bzw. die eigene Farbe, die der Benutzer dem Kalender gegeben hat).</param>
/// <param name="ExternalAttendeeCount">Anzahl externer Teilnehmer (E-Mail-Adressen).</param>
/// <param name="ReminderMinutes">Erinnerungen in Minuten vor Beginn.</param>
public sealed record CalendarOccurrence(
    Guid EventId, DateOnly? OccurrenceDate, DateTime Start, DateTime End, bool AllDay, string Title, string? Location, string? Description,
    CalendarEventKind Kind, string? Color, Guid CalendarId, string CalendarName, string CalendarColor, bool IsRecurring, bool CanEdit,
    IReadOnlyList<PersonRef> Participants, IReadOnlyList<CrewRef> Crews, IReadOnlyList<PersonRef> People,
    Guid? BauakteId, string? BauakteNumber, string? BauakteTitle, long Version,
    AttendeeResponse? MyResponse = null, int ExternalAttendeeCount = 0, IReadOnlyList<int>? ReminderMinutes = null,
    Guid? CategoryId = null, string? CategoryName = null, string? CategoryColor = null, CalendarShowAs ShowAs = CalendarShowAs.Busy,
    CalendarVisibility Visibility = CalendarVisibility.Default, int AttachmentCount = 0, bool Masked = false);

/// <summary>Rechte des Benutzers im Kalender (einmal je Anfrage ermittelt).</summary>
/// <param name="Read">„Kalender nutzen“ (oder bei älteren Rollen „Planung sehen“).</param>
/// <param name="Edit">„Gemeinsame Termine bearbeiten“ (oder bei älteren Rollen „Einsätze planen“).</param>
/// <param name="Admin">„Kalender verwalten“.</param>
/// <param name="PlanningManage">„Einsätze planen“: Einsätze im Kalender anlegen, verschieben und bearbeiten.</param>
public sealed record CalendarRights(Guid UserId, bool Read, bool Edit, bool Admin, bool PlanningRead, IReadOnlySet<Guid> RoleIds, IReadOnlySet<Guid> CrewIds,
    bool PlanningManage = false);

/// <summary>Kalender und Termine lesen: Sichtbarkeit, Freigaben, Rechte, Wiederholungen auflösen.</summary>
public sealed class CalendarService(EstrichOneDbContext db, ICurrentUser currentUser, IUserPermissions permissions, IBauakteAccess bauakten,
    IRoleAssignments roles, ISystemSettings settings)
{
    private bool? _invitations;

    /// <summary>Einladungen und Zusagen verwenden (Einstellungen › Kalender); aus: Teilnehmer ohne Antwortstatus.</summary>
    public async Task<bool> InvitationsEnabledAsync(CancellationToken cancellationToken) =>
        _invitations ??= (await settings.GetAsync(cancellationToken)).Calendar.InvitationsEnabled;

    public const string DefaultPersonalColor = "#188918";

    private CalendarRights? _rights;
    private List<CalendarShare>? _shares;
    private Guid? _user;

    public Guid UserId => _user ?? currentUser.UserId;

    /// <summary>
    /// Für einen anderen Benutzer rechnen (abonnierte Kalenderadresse ohne Anmeldung): Rechte aus seinen Rollen; nur aktive
    /// Benutzer. Liefert false, wenn der Benutzer den Kalender nicht (mehr) nutzen darf.
    /// </summary>
    public async Task<bool> ActAsAsync(Guid userId, CancellationToken cancellationToken)
    {
        _user = userId;
        _shares = null;
        async Task<bool> Has(string permission) => (await roles.GetUserIdsWithPermissionAsync(permission, cancellationToken)).Contains(userId);
        var read = await Has(Permissions.CalendarRead);
        var planningRead = await Has(Permissions.PlanningRead);
        var roleIds = (await roles.GetRoleIdsAsync(userId, cancellationToken)).ToHashSet();
        var crews = await db.Set<Crew>().AsNoTracking().Where(c => c.MemberUserIds.Contains(userId) || c.LeaderUserId == userId)
            .Select(c => c.Id).ToListAsync(cancellationToken);
        _rights = new CalendarRights(userId, read, await Has(Permissions.CalendarEdit) || await Has(Permissions.PlanningManage),
            await Has(Permissions.CalendarAdmin), planningRead, roleIds, crews.ToHashSet(), await Has(Permissions.PlanningManage));
        return read;
    }

    public async Task<CalendarRights> RightsAsync(CancellationToken cancellationToken)
    {
        if (_rights is not null)
        {
            return _rights;
        }

        var granted = await permissions.GetAsync(cancellationToken);
        var userId = UserId;
        var roleIds = userId == Guid.Empty ? [] : (await roles.GetRoleIdsAsync(userId, cancellationToken)).ToHashSet();
        var crews = await db.Set<Crew>().AsNoTracking().Where(c => c.MemberUserIds.Contains(userId) || c.LeaderUserId == userId)
            .Select(c => c.Id).ToListAsync(cancellationToken);
        _rights = new CalendarRights(userId,
            granted.Contains(Permissions.CalendarRead) || granted.Contains(Permissions.PlanningRead),
            granted.Contains(Permissions.CalendarEdit) || granted.Contains(Permissions.PlanningManage),
            granted.Contains(Permissions.CalendarAdmin), granted.Contains(Permissions.PlanningRead), roleIds, crews.ToHashSet(),
            granted.Contains(Permissions.PlanningManage));
        return _rights;
    }

    private async Task<List<CalendarShare>> SharesAsync(CancellationToken cancellationToken) =>
        _shares ??= await db.Set<CalendarShare>().AsNoTracking().ToListAsync(cancellationToken);

    /// <summary>Freigaben neu laden (nach dem Speichern von Freigaben in derselben Anfrage).</summary>
    public void Reset() => _shares = null;

    /// <summary>
    /// Zugriff auf einen Kalender. Persönlich: Besitzer verwaltet; alle mit „Kalender nutzen“ lesen, Freigaben heben an.
    /// Privat (<see cref="Calendar.IsPrivate"/>): ausschließlich der Besitzer, auch Administratoren und Freigaben nicht. Gemeinsam, Kolonne, Ressource: „Kalender verwalten“ verwaltet; sonst lesen alle mit
    /// „Kalender nutzen“ (außer bei <see cref="Calendar.Restricted"/>), bearbeiten mit „Gemeinsame Termine bearbeiten“;
    /// Mitglieder einer Kolonne sehen deren Kalender immer; Freigaben heben den Zugriff an.
    /// </summary>
    public static CalendarAccess AccessOf(Calendar calendar, CalendarRights rights, IEnumerable<CalendarShare> shares)
    {
        var shared = shares.Where(s => s.CalendarId == calendar.Id && (
                (s.PrincipalType == CalendarPrincipalType.User && s.PrincipalId == rights.UserId)
                || (s.PrincipalType == CalendarPrincipalType.Role && rights.RoleIds.Contains(s.PrincipalId))
                || (s.PrincipalType == CalendarPrincipalType.Crew && rights.CrewIds.Contains(s.PrincipalId))))
            .Select(s => s.Access).DefaultIfEmpty(CalendarAccess.None).Max();
        if (calendar.Kind == CalendarKind.Personal)
        {
            if (calendar.OwnerUserId == rights.UserId && rights.UserId != Guid.Empty)
            {
                return CalendarAccess.Manage;
            }

            if (calendar.IsPrivate)
            {
                return CalendarAccess.None;
            }

            return (CalendarAccess)Math.Max((int)(rights.Read ? CalendarAccess.Read : CalendarAccess.None), (int)shared);
        }

        if (rights.Admin)
        {
            return CalendarAccess.Manage;
        }

        var access = CalendarAccess.None;
        var member = calendar.Kind == CalendarKind.Crew && calendar.CrewId is { } crewId && rights.CrewIds.Contains(crewId);
        if (rights.Read && (!calendar.Restricted || member))
        {
            access = rights.Edit ? CalendarAccess.Edit : CalendarAccess.Read;
        }

        return (CalendarAccess)Math.Max((int)access, (int)shared);
    }

    public async Task<CalendarAccess> AccessAsync(Calendar calendar, CancellationToken cancellationToken) =>
        AccessOf(calendar, await RightsAsync(cancellationToken), await SharesAsync(cancellationToken));

    public async Task<bool> CanEditAsync(Calendar calendar, CancellationToken cancellationToken) =>
        await AccessAsync(calendar, cancellationToken) >= CalendarAccess.Edit;

    /// <summary>Alle Kalender mit Zugriff (persönlicher Kalender wird beim ersten Aufruf angelegt).</summary>
    public async Task<List<(Calendar Calendar, CalendarAccess Access)>> VisibleCalendarsAsync(bool ensurePersonal, CancellationToken cancellationToken)
    {
        var userId = UserId;
        var rights = await RightsAsync(cancellationToken);
        var shares = await SharesAsync(cancellationToken);
        var all = await db.Set<Calendar>().AsNoTracking().ToListAsync(cancellationToken);
        if (ensurePersonal && userId != Guid.Empty && !all.Any(c => c.Kind == CalendarKind.Personal && c.OwnerUserId == userId)
            && await db.Set<User>().AnyAsync(u => u.Id == userId, cancellationToken))
        {
            var personal = Calendar.Create(Guid.CreateVersion7(), CalendarKind.Personal, userId, "Mein Kalender", DefaultPersonalColor);
            db.Add(personal);
            await db.SaveChangesAsync(cancellationToken);
            all.Add(personal);
        }

        return all.Select(c => (Calendar: c, Access: AccessOf(c, rights, shares))).Where(x => x.Access > CalendarAccess.None)
            // Reihenfolge wie bisher: gemeinsame Kalender zuerst, dann der eigene, Kolonnen, Fahrzeuge und Geräte, freigegebene fremde.
            .OrderBy(x => x.Calendar.Kind switch
            {
                CalendarKind.Shared => 0,
                CalendarKind.Personal when x.Calendar.OwnerUserId == userId => 1,
                CalendarKind.Crew => 2,
                CalendarKind.Resource => 3,
                _ => 4,
            })
            .ThenBy(x => x.Calendar.SortOrder).ThenBy(x => x.Calendar.Name, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>Termin, den der Benutzer sehen darf (Kalender sichtbar oder selbst Teilnehmer).</summary>
    public async Task<(CalendarEvent Event, Calendar Calendar, CalendarAccess Access)?> FindReadableAsync(Guid id, bool track,
        CancellationToken cancellationToken)
    {
        var query = track ? db.Set<CalendarEvent>() : db.Set<CalendarEvent>().AsNoTracking();
        var item = await query.SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (item is null)
        {
            return null;
        }

        var calendar = await db.Set<Calendar>().AsNoTracking().SingleAsync(c => c.Id == item.CalendarId, cancellationToken);
        var access = await AccessAsync(calendar, cancellationToken);
        if (access > CalendarAccess.None)
        {
            return (item, calendar, access);
        }

        var rights = await RightsAsync(cancellationToken);
        return item.ParticipantUserIds.Contains(UserId) || item.CrewIds.Any(rights.CrewIds.Contains)
            ? (item, calendar, CalendarAccess.None)
            : null;
    }

    /// <summary>
    /// Vorkommen im Zeitraum [from, to). <paramref name="calendarIds"/> = null: alle sichtbaren Kalender;
    /// <paramref name="teamOnly"/>: nur Termine mit Teilnehmern oder Kolonnen (für Plantafel und Konflikte).
    /// <paramref name="all"/>: ohne Sichtbarkeitsprüfung (Konfliktprüfung braucht alle Termine der Beteiligten).
    /// <paramref name="search"/>: nur Termine, deren Titel, Ort oder Beschreibung den Text enthalten.
    /// </summary>
    public async Task<List<CalendarOccurrence>> OccurrencesAsync(DateTime from, DateTime to, IReadOnlyCollection<Guid>? calendarIds, bool teamOnly,
        CancellationToken cancellationToken, bool all = false, string? search = null)
    {
        var userId = UserId;
        var calendars = await db.Set<Calendar>().AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);
        var fromDay = DateOnly.FromDateTime(from);
        var query = db.Set<CalendarEvent>().AsNoTracking()
            .Where(e => e.Start < to && ((e.Frequency == RecurrenceFrequency.None && e.End > from)
                || (e.Frequency != RecurrenceFrequency.None && (e.Until == null || e.Until >= fromDay.AddDays(-366)))));
        if (teamOnly)
        {
            query = query.Where(e => e.ParticipantUserIds.Count > 0 || e.CrewIds.Count > 0);
        }

        if (calendarIds is not null)
        {
            query = query.Where(e => calendarIds.Contains(e.CalendarId));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            query = query.Where(e => EF.Functions.ILike(e.Title, pattern) || (e.Location != null && EF.Functions.ILike(e.Location, pattern))
                || (e.Description != null && EF.Functions.ILike(e.Description, pattern)));
        }

        var events = await query.ToListAsync(cancellationToken);
        var crews = await db.Set<Crew>().AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);
        var rights = await RightsAsync(cancellationToken);
        var shares = await SharesAsync(cancellationToken);
        var access = calendars.Values.ToDictionary(c => c.Id, c => AccessOf(c, rights, shares));
        if (!all)
        {
            events = events.Where(e => calendars.TryGetValue(e.CalendarId, out var c) && c.IsActive
                && (access[c.Id] > CalendarAccess.None || e.ParticipantUserIds.Contains(userId) || e.CrewIds.Any(rights.CrewIds.Contains))).ToList();
        }

        IReadOnlyList<Guid> PeopleOf(CalendarEvent e) =>
            e.ParticipantUserIds.Concat(e.CrewIds.SelectMany(id => crews.TryGetValue(id, out var crew) ? crew.MemberUserIds : [])).Distinct().ToList();

        var userIds = events.SelectMany(PeopleOf).Distinct().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var bauakteIds = events.Select(e => e.BauakteId).OfType<Guid>().Distinct().ToList();
        var visible = bauakteIds.Count == 0
            ? new Dictionary<Guid, (string? Number, string Title)>()
            : (await (await bauakten.VisibleAsync(db.Set<Bauakte>().AsNoTracking(), cancellationToken)).Where(b => bauakteIds.Contains(b.Id))
                .Select(b => new { b.Id, b.Number, b.Title }).ToListAsync(cancellationToken)).ToDictionary(b => b.Id, b => (b.Number, b.Title));
        // Ohne Einladungen und Zusagen: keine eigene Antwort (Teilnehmer sind nur zugeordnet).
        var invitations = await InvitationsEnabledAsync(cancellationToken);
        var invited = invitations ? events.Where(e => e.ParticipantUserIds.Contains(userId)).Select(e => e.Id).ToList() : [];
        var responses = invited.Count == 0 ? new Dictionary<Guid, AttendeeResponse>()
            : await db.Set<CalendarEventResponse>().AsNoTracking().Where(r => r.UserId == userId && invited.Contains(r.EventId))
                .ToDictionaryAsync(r => r.EventId, r => r.Status, cancellationToken);
        var categories = await db.Set<CalendarCategory>().AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);
        var colors = userId == Guid.Empty ? new Dictionary<string, string?>()
            : await db.Set<CalendarUserSetting>().AsNoTracking().Where(s => s.UserId == userId && s.Color != null)
                .ToDictionaryAsync(s => s.Key, s => s.Color, cancellationToken);

        PersonRef Person(Guid id) => new(id, users.GetValueOrDefault(id) ?? "Unbekannt");

        var result = new List<CalendarOccurrence>();
        foreach (var e in events)
        {
            var calendar = calendars[e.CalendarId];
            var canEdit = access[calendar.Id] >= CalendarAccess.Edit;
            var participants = e.ParticipantUserIds.Select(Person).OrderBy(p => p.Name, StringComparer.CurrentCulture).ToList();
            var crewRefs = e.CrewIds.Where(crews.ContainsKey).Select(id => new CrewRef(id, crews[id].Name, crews[id].Color)).ToList();
            var people = PeopleOf(e).Select(Person).OrderBy(p => p.Name, StringComparer.CurrentCulture).ToList();
            (string? Number, string Title)? bauakte = e.BauakteId is { } bid && visible.TryGetValue(bid, out var b) ? b : null;
            AttendeeResponse? mine = invitations && e.ParticipantUserIds.Contains(userId) ? responses.GetValueOrDefault(e.Id, AttendeeResponse.NeedsAction) : null;
            var color = colors.GetValueOrDefault(calendar.Id.ToString()) ?? calendar.Color;
            var category = e.CategoryId is { } cid ? categories.GetValueOrDefault(cid) : null;
            // Nur für die Konfliktprüfung (all): Termine aus Kalendern, die der Benutzer nicht sieht (z. B. privat), ohne Inhalte.
            var hiddenContent = access[calendar.Id] == CalendarAccess.None && !e.ParticipantUserIds.Contains(userId) && !e.CrewIds.Any(rights.CrewIds.Contains);
            // Privater Termin: andere ohne Bearbeitungsrecht sehen nur „Beschäftigt“ im Kalender.
            var masked = !hiddenContent && CalendarEndpoints.IsMasked(e, access[calendar.Id], userId);
            foreach (var start in e.Occurrences(from, to))
            {
                if (masked && search is not null)
                {
                    // Suche findet private Termine anderer nicht (sonst verriete der Treffer den Inhalt).
                    break;
                }

                if (masked)
                {
                    result.Add(new CalendarOccurrence(e.Id, e.IsRecurring ? DateOnly.FromDateTime(start) : null, start, start + e.Duration, e.AllDay,
                        CalendarEndpoints.PrivateTitle, null, null, CalendarEventKind.Other, null, calendar.Id, calendar.Name, color, e.IsRecurring, false,
                        [], [], [], null, null, null, e.Version, ShowAs: e.ShowAs, Visibility: e.Visibility, Masked: true));
                    continue;
                }

                result.Add(hiddenContent
                    ? new CalendarOccurrence(e.Id, e.IsRecurring ? DateOnly.FromDateTime(start) : null, start, start + e.Duration, e.AllDay,
                        "Belegt", null, null, CalendarEventKind.Other, null, Guid.Empty, string.Empty, CalendarService.DefaultPersonalColor, e.IsRecurring, false,
                        [], [], people, null, null, null, 0)
                    : new CalendarOccurrence(e.Id, e.IsRecurring ? DateOnly.FromDateTime(start) : null, start, start + e.Duration, e.AllDay,
                        e.Title, e.Location, e.Description, e.Kind, e.Color, calendar.Id, calendar.Name, color, e.IsRecurring, canEdit,
                        participants, crewRefs, people, e.BauakteId, bauakte?.Number, bauakte?.Title, e.Version, mine, e.ExternalAttendees.Count,
                        e.ReminderMinutes, category?.Id, category?.Name, category?.Color, e.ShowAs, e.Visibility, e.AttachmentFileIds.Count));
            }
        }

        return result.OrderBy(o => o.Start).ThenBy(o => o.Title, StringComparer.CurrentCulture).ToList();
    }
}

/// <summary>Legt den gemeinsamen Firmenkalender an, wenn es noch keinen gemeinsamen Kalender gibt.</summary>
internal sealed class CalendarSeed(EstrichOneDbContext db) : IDataInitializer
{
    public int Order => 60;

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (await db.Set<Calendar>().AnyAsync(c => c.Kind == CalendarKind.Shared, cancellationToken))
        {
            return;
        }

        var company = Calendar.Create(Guid.CreateVersion7(), CalendarKind.Shared, null, "Firmenkalender", "#0064D9");
        var customers = Calendar.Create(Guid.CreateVersion7(), CalendarKind.Shared, null, "Kundentermine", "#E76500");
        customers.Update(customers.Name, "Besichtigungen, Aufmaß und Abnahmen mit Kunden", customers.Color, 1, true);
        db.AddRange(company, customers);
        await db.SaveChangesAsync(cancellationToken);
    }
}

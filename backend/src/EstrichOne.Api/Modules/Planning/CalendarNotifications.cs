using System.Globalization;
using System.Text;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Folgen einer Terminänderung: Protokoll, Echtzeit an offene Kalender, Benachrichtigung der Teilnehmer (Einladung,
/// verschoben, abgesagt, Antwort an den Organisator), Einladung per E-Mail an externe Teilnehmer nur auf ausdrücklichen
/// Wunsch und nur über den zentralen Versand (<see cref="ICustomerMailSender"/>).
/// </summary>
public sealed class CalendarNotifications(EstrichOneDbContext db, ICurrentUser currentUser, IAuditLog audit, INotifier notifier, CalendarHub hub,
    IServiceProvider services, TimeProvider clock, ILogger<CalendarNotifications> logger, ISystemSettings settings)
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public void Audit(string action, CalendarEvent item) =>
        audit.Record(action, currentUser.UserId, "calendar_event", item.Id.ToString(), new Dictionary<string, string?>
        {
            ["calendarId"] = item.CalendarId.ToString(),
            ["start"] = item.Start.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture),
        });

    public static string When(DateTime start, DateTime end, bool allDay)
    {
        if (allDay)
        {
            var last = end.AddDays(-1);
            return last.Date > start.Date
                ? $"{start.ToString("ddd dd.MM.", German)} bis {last.ToString("ddd dd.MM.yyyy", German)}, ganztägig"
                : $"{start.ToString("dddd, dd.MM.yyyy", German)}, ganztägig";
        }

        return end.Date == start.Date
            ? $"{start.ToString("dddd, dd.MM.yyyy", German)}, {start:HH:mm} bis {end:HH:mm} Uhr"
            : $"{start.ToString("ddd dd.MM. HH:mm", German)} bis {end.ToString("ddd dd.MM. HH:mm", German)} Uhr";
    }

    public static string Link(CalendarEvent item) => $"/kalender?datum={item.Start:yyyy-MM-dd}&termin={item.Id}";

    /// <summary>
    /// Wer offene Kalender neu laden soll: bei privaten Kalendern nur der Besitzer und eingeladene Teilnehmer bzw. Mitglieder
    /// eingeladener Kolonnen (nie andere), sonst alle verbundenen (nur IDs, keine Inhalte).
    /// </summary>
    private async Task<List<Guid>?> AudienceAsync(Calendar calendar, CalendarEvent? item, CancellationToken cancellationToken)
    {
        if (!calendar.IsPrivate)
        {
            return null;
        }

        var result = new List<Guid> { calendar.OwnerUserId ?? Guid.Empty };
        if (item is not null)
        {
            result.AddRange(item.ParticipantUserIds);
            if (item.CrewIds.Count > 0)
            {
                var crewIds = item.CrewIds.ToList();
                var crews = await db.Set<Crew>().AsNoTracking().Where(c => crewIds.Contains(c.Id)).ToListAsync(cancellationToken);
                result.AddRange(crews.SelectMany(c => c.MemberUserIds));
            }
        }

        return result.Distinct().ToList();
    }

    public void Publish(CalendarEvent item, Calendar calendar)
    {
        // Private Kalender: nur Besitzer und Teilnehmer (Kolonnen ohne Datenbankzugriff: Besitzer und Teilnehmer genügen).
        hub.Publish(new CalendarChange("event", calendar.Id, item.Id),
            calendar.IsPrivate ? item.ParticipantUserIds.Append(calendar.OwnerUserId ?? Guid.Empty).Distinct().ToList() : null);
    }

    /// <summary>
    /// Betroffene Personen eines Termins: eingeladene Teilnehmer und Mitglieder bzw. Leiter eingeladener Kolonnen (ohne Doppelte).
    /// </summary>
    private async Task<List<Guid>> PeopleAsync(IEnumerable<Guid> participants, List<Guid> crewIds, CancellationToken cancellationToken)
    {
        var result = participants.ToList();
        if (crewIds.Count > 0)
        {
            var crews = await db.Set<Crew>().AsNoTracking().Where(c => crewIds.Contains(c.Id)).Select(c => new { c.MemberUserIds, c.LeaderUserId })
                .ToListAsync(cancellationToken);
            result.AddRange(crews.SelectMany(c => c.MemberUserIds));
            result.AddRange(crews.Select(c => c.LeaderUserId).OfType<Guid>());
        }

        return result.Distinct().ToList();
    }

    /// <summary>
    /// Nach dem Speichern: Echtzeit und Benachrichtigung der betroffenen Personen (Teilnehmer und eingeladene Kolonnen): neu
    /// zugeordnet, verschoben, geändert (Titel, Ort) oder entfernt; liefert einen Hinweis zum E-Mail-Versand. Wer ändert, erhält
    /// selbst keine Nachricht (<see cref="INotifier"/>).
    /// </summary>
    public async Task<string?> AfterSaveAsync(CalendarEvent item, CalendarEvent? before, Calendar calendar, bool sendInvitations,
        CancellationToken cancellationToken)
    {
        hub.Publish(new CalendarChange("event", calendar.Id, item.Id), await AudienceAsync(calendar, item, cancellationToken));
        // Ohne Einladungen und Zusagen (Standard): Teilnehmer sind zugeordnete Personen, keine Einladung und keine E-Mail an externe.
        var invitations = (await settings.GetAsync(cancellationToken)).Calendar.InvitationsEnabled;
        var now = await PeopleAsync(item.ParticipantUserIds, item.CrewIds, cancellationToken);
        var earlier = before is null ? [] : await PeopleAsync(before.ParticipantUserIds, before.CrewIds, cancellationToken);
        var invited = now.Except(earlier).ToList();
        var when = When(item.Start, item.End, item.AllDay);
        if (invited.Count > 0)
        {
            await notifier.NotifyAsync(invited, new NotificationRequest(NotificationCategory.Calendar,
                invitations ? $"Einladung: {item.Title}" : $"Neuer Termin: {item.Title}", when, Link(item),
                "calendarEvent", item.Id, Event: NotificationEvents.CalendarInvitation), cancellationToken);
        }

        var stay = now.Intersect(earlier).ToList();
        if (before is not null && stay.Count > 0)
        {
            if (before.Start != item.Start || before.End != item.End || before.AllDay != item.AllDay)
            {
                await notifier.NotifyAsync(stay, new NotificationRequest(NotificationCategory.Calendar, $"Termin verschoben: {item.Title}", $"Neu: {when}",
                    Link(item), "calendarEvent", item.Id, Event: NotificationEvents.CalendarInvitation), cancellationToken);
            }
            else if (before.Title != item.Title || !string.Equals(before.Location ?? string.Empty, item.Location ?? string.Empty, StringComparison.Ordinal))
            {
                var place = string.IsNullOrWhiteSpace(item.Location) ? string.Empty : $", {item.Location}";
                await notifier.NotifyAsync(stay, new NotificationRequest(NotificationCategory.Calendar, $"Termin geändert: {item.Title}", $"{when}{place}",
                    Link(item), "calendarEvent", item.Id, Event: NotificationEvents.CalendarInvitation), cancellationToken);
            }
        }

        if (earlier.Except(now).ToList() is { Count: > 0 } removed)
        {
            await notifier.NotifyAsync(removed, new NotificationRequest(NotificationCategory.Calendar,
                invitations ? $"Ausgeladen: {item.Title}" : $"Nicht mehr beteiligt: {item.Title}", when, null,
                "calendarEvent", item.Id, Event: NotificationEvents.CalendarInvitation), cancellationToken);
        }

        return invitations && sendInvitations && item.ExternalAttendees.Count > 0 ? await InviteExternalAsync(item, calendar, cancellationToken) : null;
    }

    /// <summary>Einladung als iCalendar (METHOD:REQUEST) an externe Teilnehmer, ausgelöst durch den Benutzer (manueller Versand).</summary>
    private async Task<string> InviteExternalAsync(CalendarEvent item, Calendar calendar, CancellationToken cancellationToken)
    {
        var sender = services.GetService<ICustomerMailSender>();
        if (sender is null)
        {
            return "Der E-Mail-Versand an externe Teilnehmer ist auf diesem Server nicht verfügbar. Der Termin ist gespeichert.";
        }

        try
        {
            var availability = await sender.GetAvailabilityAsync(cancellationToken);
            if (!availability.Configured)
            {
                return "Es ist kein E-Mail-Konto eingerichtet (System › E-Mail). Die Einladung wurde nicht verschickt, der Termin ist gespeichert.";
            }

            var ics = ICalendarFormat.Write(calendar.Name, [CalendarFeedEndpoints.ToIcs(item, null)], clock.GetUtcNow(), "REQUEST");
            var when = When(item.Start, item.End, item.AllDay);
            var text = new StringBuilder().Append("Guten Tag,\n\nhiermit laden wir Sie zu folgendem Termin ein:\n\n").Append(item.Title).Append('\n').Append(when);
            if (!string.IsNullOrWhiteSpace(item.Location))
            {
                text.Append('\n').Append(item.Location);
            }

            if (!string.IsNullOrWhiteSpace(item.Description))
            {
                text.Append("\n\n").Append(item.Description);
            }

            text.Append("\n\nDen Termin finden Sie im Anhang zum Übernehmen in Ihren Kalender.");
            var result = await sender.SendAsync(new CustomerMailMessage(
                item.ExternalAttendees.Select(e => new CustomerMailRecipient(e)).ToList(), $"Einladung: {item.Title}, {when}", text.ToString(),
                Attachments: [new MailAttachment("einladung.ics", "text/calendar; method=REQUEST; charset=utf-8", Encoding.UTF8.GetBytes(ics))],
                BauakteId: item.BauakteId, Trigger: CustomerMailTrigger.Manual), cancellationToken);
            return result.Outcome switch
            {
                CustomerMailOutcome.Queued => $"Einladung an {item.ExternalAttendees.Count} externe Teilnehmer wird per E-Mail verschickt.",
                CustomerMailOutcome.NotConfigured => "Es ist kein E-Mail-Konto eingerichtet. Die Einladung wurde nicht verschickt.",
                _ => result.Message ?? "Die Einladung konnte nicht verschickt werden.",
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Einladung zu Termin {EventId} konnte nicht verschickt werden", item.Id);
            return "Die Einladung konnte nicht verschickt werden. Der Termin ist gespeichert.";
        }
    }

    public async Task CancelledAsync(CalendarEvent item, CancellationToken cancellationToken)
    {
        var people = await PeopleAsync(item.ParticipantUserIds, item.CrewIds, cancellationToken);
        if (people.Count > 0)
        {
            await notifier.NotifyAsync(people, new NotificationRequest(NotificationCategory.Calendar, $"Abgesagt: {item.Title}",
                When(item.Start, item.End, item.AllDay), null, "calendarEvent", item.Id, Event: NotificationEvents.CalendarInvitation), cancellationToken);
        }
    }

    /// <summary>Ein Vorkommen einer Serie gelöscht (bzw. alle ab diesem Tag): die Betroffenen erfahren den Tag.</summary>
    public async Task OccurrenceCancelledAsync(CalendarEvent series, DateOnly day, bool following, CancellationToken cancellationToken)
    {
        var people = await PeopleAsync(series.ParticipantUserIds, series.CrewIds, cancellationToken);
        if (people.Count == 0)
        {
            return;
        }

        var start = day.ToDateTime(TimeOnly.FromTimeSpan(series.Start.TimeOfDay));
        var body = following
            ? $"Alle Termine ab {day.ToDateTime(TimeOnly.MinValue).ToString("dddd, dd.MM.yyyy", German)} entfallen."
            : When(start, start + series.Duration, series.AllDay);
        await notifier.NotifyAsync(people, new NotificationRequest(NotificationCategory.Calendar, $"Abgesagt: {series.Title}", body, null,
            "calendarEvent", series.Id, DedupKey: $"calendar-cancelled:{series.Id:N}:{day:yyyyMMdd}", Event: NotificationEvents.CalendarInvitation),
            cancellationToken);
    }

    public async Task RespondedAsync(CalendarEvent item, Calendar calendar, AttendeeResponse response, CancellationToken cancellationToken)
    {
        hub.Publish(new CalendarChange("response", calendar.Id, item.Id), await AudienceAsync(calendar, item, cancellationToken));
        var name = await db.Set<User>().AsNoTracking().Where(u => u.Id == currentUser.UserId).Select(u => u.DisplayName).SingleOrDefaultAsync(cancellationToken);
        var verb = response switch
        {
            AttendeeResponse.Accepted => "zugesagt",
            AttendeeResponse.Declined => "abgesagt",
            AttendeeResponse.Tentative => "unter Vorbehalt angenommen",
            _ => "die Antwort zurückgenommen",
        };
        await notifier.NotifyAsync([item.CreatedByUserId], new NotificationRequest(NotificationCategory.Calendar, $"{name ?? "Ein Teilnehmer"} hat {verb}",
            $"{item.Title}, {When(item.Start, item.End, item.AllDay)}", Link(item), "calendarEvent", item.Id, NotificationUrgency.Low,
            Event: NotificationEvents.CalendarResponse), cancellationToken);
    }
}

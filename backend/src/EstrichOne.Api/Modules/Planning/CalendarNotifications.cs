using System.Globalization;
using System.Text;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Folgen einer Terminänderung: Protokoll, Echtzeit an offene Kalender, Benachrichtigung der Teilnehmer (Einladung,
/// verschoben, abgesagt, Antwort an den Organisator), Einladung per E-Mail an externe Teilnehmer nur auf ausdrücklichen
/// Wunsch und nur über den zentralen Versand (<see cref="ICustomerMailSender"/>).
/// </summary>
public sealed class CalendarNotifications(EstrichOneDbContext db, ICurrentUser currentUser, IAuditLog audit, INotifier notifier, CalendarHub hub,
    IServiceProvider services, TimeProvider clock, ILogger<CalendarNotifications> logger)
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

    /// <summary>Wer offene Kalender neu laden soll: bei persönlichen Kalendern nur Beteiligte, sonst alle verbundenen.</summary>
    private async Task<List<Guid>?> AudienceAsync(Calendar calendar, CalendarEvent? item, CancellationToken cancellationToken)
    {
        if (calendar.Kind != CalendarKind.Personal)
        {
            return null;
        }

        var shares = await db.Set<CalendarShare>().AsNoTracking().Where(s => s.CalendarId == calendar.Id).ToListAsync(cancellationToken);
        if (shares.Any(s => s.PrincipalType != CalendarPrincipalType.User))
        {
            return null;
        }

        var result = shares.Select(s => s.PrincipalId).Append(calendar.OwnerUserId ?? Guid.Empty).ToList();
        if (item is not null)
        {
            result.AddRange(item.ParticipantUserIds);
            if (item.CrewIds.Count > 0)
            {
                return null;
            }
        }

        return result;
    }

    public void Publish(CalendarEvent item, Calendar calendar)
    {
        // Ohne Datenbankzugriff: Freigaben sind bei persönlichen Kalendern selten, dann an alle (nur IDs, keine Inhalte).
        hub.Publish(new CalendarChange("event", calendar.Id, item.Id),
            calendar.Kind == CalendarKind.Personal && item.CrewIds.Count == 0 && !db.Set<CalendarShare>().AsNoTracking().Any(s => s.CalendarId == calendar.Id)
                ? item.ParticipantUserIds.Append(calendar.OwnerUserId ?? Guid.Empty).ToList()
                : null);
    }

    /// <summary>Nach dem Speichern: Echtzeit, Einladungen und Verschiebungen; liefert einen Hinweis zum E-Mail-Versand.</summary>
    public async Task<string?> AfterSaveAsync(CalendarEvent item, CalendarEvent? before, Calendar calendar, bool sendInvitations,
        CancellationToken cancellationToken)
    {
        hub.Publish(new CalendarChange("event", calendar.Id, item.Id), await AudienceAsync(calendar, item, cancellationToken));
        var invited = before is null ? item.ParticipantUserIds.ToList() : item.ParticipantUserIds.Except(before.ParticipantUserIds).ToList();
        var when = When(item.Start, item.End, item.AllDay);
        if (invited.Count > 0)
        {
            await notifier.NotifyAsync(invited, new NotificationRequest(NotificationCategory.Calendar, $"Einladung: {item.Title}", when, Link(item),
                "calendarEvent", item.Id, Event: NotificationEvents.CalendarInvitation), cancellationToken);
        }

        if (before is not null && (before.Start != item.Start || before.End != item.End || before.AllDay != item.AllDay))
        {
            var stay = item.ParticipantUserIds.Intersect(before.ParticipantUserIds).ToList();
            if (stay.Count > 0)
            {
                await notifier.NotifyAsync(stay, new NotificationRequest(NotificationCategory.Calendar, $"Termin verschoben: {item.Title}", $"Neu: {when}",
                    Link(item), "calendarEvent", item.Id, Event: NotificationEvents.CalendarInvitation), cancellationToken);
            }
        }

        if (before is not null && before.ParticipantUserIds.Except(item.ParticipantUserIds).ToList() is { Count: > 0 } removed)
        {
            await notifier.NotifyAsync(removed, new NotificationRequest(NotificationCategory.Calendar, $"Ausgeladen: {item.Title}", when, null,
                "calendarEvent", item.Id, Event: NotificationEvents.CalendarInvitation), cancellationToken);
        }

        return sendInvitations && item.ExternalAttendees.Count > 0 ? await InviteExternalAsync(item, calendar, cancellationToken) : null;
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

    /// <summary>Vor dem Löschen: beidseitig mit Google abgeglichene Termine auch dort löschen (beim nächsten Abgleich).</summary>
    public async Task BeforeDeleteAsync(CalendarEvent item, CancellationToken cancellationToken)
    {
        if (item.GoogleEventId is not { } googleId)
        {
            return;
        }

        var links = await db.Set<GoogleCalendarLink>().AsNoTracking()
            .Where(l => l.TargetCalendarId == item.CalendarId && l.Mode == GoogleSyncMode.TwoWay).Select(l => l.Id).ToListAsync(cancellationToken);
        foreach (var link in links)
        {
            db.Add(new GoogleCalendarDeletion { Id = Guid.CreateVersion7(), LinkId = link, GoogleEventId = googleId, CreatedAt = clock.GetUtcNow() });
        }
    }

    public async Task CancelledAsync(CalendarEvent item, CancellationToken cancellationToken)
    {
        if (item.ParticipantUserIds.Count > 0)
        {
            await notifier.NotifyAsync(item.ParticipantUserIds, new NotificationRequest(NotificationCategory.Calendar, $"Abgesagt: {item.Title}",
                When(item.Start, item.End, item.AllDay), null, "calendarEvent", item.Id, Event: NotificationEvents.CalendarInvitation), cancellationToken);
        }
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

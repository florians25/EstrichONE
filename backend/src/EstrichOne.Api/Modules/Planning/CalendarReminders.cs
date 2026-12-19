using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Terminerinnerungen als Pushnachricht (über das Postfach): je Termin, Vorkommen und Vorlauf genau einmal. Empfänger sind die
/// eingeladenen Teilnehmer (ohne Absagen) und Mitglieder eingeladener Kolonnen, bei persönlichen Kalendern zusätzlich der
/// Besitzer, sonst ohne Teilnehmer der Ersteller.
/// </summary>
internal sealed class CalendarReminderJob(IServiceScopeFactory scopes, IOptions<CalendarOptions> options, TimeProvider clock, ILogger<CalendarReminderJob> logger)
    : BackgroundService
{
    /// <summary>Verspätete Erinnerungen (Server war aus) werden bis zu dieser Zeit nach dem Zeitpunkt noch gesendet.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.ReminderWorker)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(scopes, clock, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Terminerinnerungen fehlgeschlagen");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
        }
    }

    /// <returns>Anzahl gesendeter Erinnerungen (je Termin und Vorlauf).</returns>
    public static async Task<int> RunOnceAsync(IServiceScopeFactory scopes, TimeProvider clock, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var system = await services.GetRequiredService<ISystemSettings>().GetAsync(cancellationToken);
        if (!system.Modules.IsEnabled(AppModules.Calendar))
        {
            return 0;
        }

        // Absagen zählen nur mit Einladungen und Zusagen; sonst erhalten alle Beteiligten die Erinnerung.
        var invitations = system.Calendar.InvitationsEnabled;

        var db = services.GetRequiredService<EstrichOneDbContext>();
        var notifier = services.GetRequiredService<INotifier>();
        var now = clock.GetUtcNow();
        var local = TimeZoneInfo.ConvertTimeFromUtc(now.UtcDateTime, ICalendarFormat.Berlin);
        var horizon = local.AddDays(29);
        var fromDay = DateOnly.FromDateTime(local).AddDays(-1);
        var events = await db.Set<CalendarEvent>().AsNoTracking()
            .Where(e => e.ReminderMinutes.Count > 0 && e.Start < horizon
                && ((e.Frequency == RecurrenceFrequency.None && e.Start > local.AddDays(-1)) || (e.Frequency != RecurrenceFrequency.None && (e.Until == null || e.Until >= fromDay))))
            .ToListAsync(cancellationToken);
        if (events.Count == 0)
        {
            return 0;
        }

        var calendars = await db.Set<Calendar>().AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);
        var crews = await db.Set<Crew>().AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.MemberUserIds, cancellationToken);
        var sent = 0;
        foreach (var e in events)
        {
            if (!calendars.TryGetValue(e.CalendarId, out var calendar) || !calendar.IsActive)
            {
                continue;
            }

            foreach (var start in e.Occurrences(local.AddMinutes(-Grace.TotalMinutes), horizon))
            {
                foreach (var minutes in e.ReminderMinutes)
                {
                    var due = start.AddMinutes(-minutes);
                    if (due > local || due < local - Grace || start < local.AddMinutes(-5))
                    {
                        continue;
                    }

                    if (await db.Set<CalendarReminderSent>().AnyAsync(r => r.EventId == e.Id && r.OccurrenceStart == start && r.Minutes == minutes, cancellationToken))
                    {
                        continue;
                    }

                    List<Guid> declined = !invitations ? [] : await db.Set<CalendarEventResponse>().AsNoTracking()
                        .Where(r => r.EventId == e.Id && r.Status == AttendeeResponse.Declined).Select(r => r.UserId).ToListAsync(cancellationToken);
                    var recipients = e.ParticipantUserIds.Concat(e.CrewIds.SelectMany(c => crews.GetValueOrDefault(c) ?? [])).ToList();
                    if (calendar.Kind == CalendarKind.Personal && calendar.OwnerUserId is { } owner)
                    {
                        recipients.Add(owner);
                    }
                    else if (recipients.Count == 0)
                    {
                        recipients.Add(e.CreatedByUserId);
                    }

                    recipients = recipients.Distinct().Except(declined).ToList();
                    db.Add(CalendarReminderSent.Create(e.Id, start, minutes, now));
                    await db.SaveChangesAsync(cancellationToken);
                    var lead = minutes switch
                    {
                        0 => "Jetzt",
                        < 60 => $"In {minutes} Minuten",
                        60 => "In einer Stunde",
                        < 1440 when minutes % 60 == 0 => $"In {minutes / 60} Stunden",
                        1440 => "Morgen",
                        _ => "Demnächst",
                    };
                    var item = e;
                    await notifier.NotifyAsync(recipients, new NotificationRequest(NotificationCategory.Calendar, $"Erinnerung: {e.Title}",
                        $"{lead}: {CalendarNotifications.When(start, start + e.Duration, e.AllDay)}", $"/kalender?datum={start:yyyy-MM-dd}&termin={item.Id}",
                        "calendarEvent", e.Id, NotificationUrgency.High, $"calendar-reminder:{e.Id:N}:{start:yyyyMMddHHmm}:{minutes}",
                        NotificationEvents.CalendarReminder), cancellationToken);
                    sent++;
                }
            }
        }

        // Alte Einträge aufräumen.
        await db.Set<CalendarReminderSent>().Where(r => r.SentAt < now.AddDays(-60)).ExecuteDeleteAsync(cancellationToken);
        return sent;
    }
}

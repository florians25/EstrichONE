using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Notifications;

/// <summary>Weckt den Versand sofort nach neuen Benachrichtigungen (sonst prüft er alle 30 Sekunden).</summary>
internal sealed class PushSignal : IDisposable
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Dispose() => _signal.Dispose();

    public void Wake()
    {
        if (_signal.CurrentCount == 0)
        {
            try
            {
                _signal.Release();
            }
            catch (SemaphoreFullException)
            {
                // Schon geweckt.
            }
        }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _signal.WaitAsync(timeout, cancellationToken);
}

internal sealed partial class Notifier(
    EstrichOneDbContext db, ICurrentUser currentUser, TimeProvider clock, PushSignal signal, ISystemSettings settings, ILogger<Notifier> logger)
    : INotifier
{
    public async Task NotifyAsync(IEnumerable<Guid> userIds, NotificationRequest notification, CancellationToken cancellationToken)
    {
        try
        {
            var actor = Actor();
            var ids = userIds.Where(id => id != Guid.Empty && id != actor).Distinct().ToList();
            if (ids.Count == 0)
            {
                return;
            }

            // Abgeschaltete Module (Einstellungen › Module) benachrichtigen nicht – weder Postfach noch Push.
            if (!(await settings.GetAsync(cancellationToken)).Modules.AllowsNotification(notification.Event ?? NotificationEvents.Default(notification.Category)))
            {
                return;
            }

            var active = await db.Set<User>().AsNoTracking().Where(u => ids.Contains(u.Id) && u.IsActive).Select(u => u.Id).ToListAsync(cancellationToken);
            if (notification.DedupKey is { } key)
            {
                var existing = await db.Set<Notification>().AsNoTracking().Where(n => active.Contains(n.UserId) && n.DedupKey == key)
                    .Select(n => n.UserId).ToListAsync(cancellationToken);
                active = active.Except(existing).ToList();
            }

            if (active.Count == 0)
            {
                return;
            }

            // Abbestellte Ereignisse je Benutzer (Konto → Benachrichtigungen); Pflicht-Ereignisse kommen immer ins Postfach.
            var eventCode = notification.Event ?? NotificationEvents.Default(notification.Category);
            var info = NotificationEvents.Find(eventCode);
            var preferences = await db.Set<NotificationPreference>().AsNoTracking()
                .Where(p => active.Contains(p.UserId) && p.Event == eventCode).ToDictionaryAsync(p => p.UserId, p => p.Delivery, cancellationToken);
            if (info?.Mandatory != true)
            {
                active = active.Where(id => preferences.GetValueOrDefault(id, NotificationDelivery.Push) != NotificationDelivery.Off).ToList();
            }

            if (active.Count == 0)
            {
                return;
            }

            // Fortlaufende Hinweise (Chat): im Postfach nur der neueste je Objekt; schon zugestellte Vorgänger entfallen.
            if (notification.ReplacePrevious && notification.ObjectType is { } replaceType && notification.ObjectId is { } replaceId)
            {
                await db.Set<Notification>()
                    .Where(n => active.Contains(n.UserId) && n.ObjectType == replaceType && n.ObjectId == replaceId && n.PushState != PushState.Pending)
                    .ExecuteDeleteAsync(cancellationToken);
            }

            // Eigener Kontext-Zustand: nur die neuen Einträge speichern, nichts vom Aufrufer mitnehmen.
            var now = clock.GetUtcNow();
            var rows = active.Select(id =>
            {
                var row = Notification.Create(id, notification, now, actor);
                if (preferences.GetValueOrDefault(id, NotificationDelivery.Push) != NotificationDelivery.Push)
                {
                    row.SetPush(PushState.InAppOnly, now, "Push für dieses Ereignis abbestellt");
                }

                return row;
            }).ToList();
            db.AddRange(rows);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            finally
            {
                foreach (var row in rows)
                {
                    db.Entry(row).State = EntityState.Detached;
                }
            }

            signal.Wake();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Benachrichtigung ist Zusatz – die fachliche Änderung ist gespeichert.
            LogFailed(logger, exception, notification.Category.ToString());
        }
    }

    public Task RemoveAsync(string objectType, IReadOnlyCollection<Guid> objectIds, CancellationToken cancellationToken) =>
        db.Set<Notification>().Where(n => n.ObjectType == objectType && n.ObjectId != null && objectIds.Contains(n.ObjectId.Value)).ExecuteDeleteAsync(cancellationToken);

    public async Task MarkReadAsync(Guid userId, string objectType, Guid objectId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await db.Set<Notification>().Where(n => n.UserId == userId && n.ObjectType == objectType && n.ObjectId == objectId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), cancellationToken);
    }

    private Guid? Actor()
    {
        try
        {
            return currentUser.UserId;
        }
        catch (InvalidOperationException)
        {
            return null; // Hintergrunddienst ohne angemeldeten Benutzer.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Benachrichtigung ({Category}) nicht angelegt")]
    private static partial void LogFailed(ILogger logger, Exception exception, string category);
}

/// <summary>
/// Stellt neue Benachrichtigungen als Push zu (Web Push, APNs) und vermerkt den Zustellstatus. Vorübergehende Fehler wiederholt
/// das <see cref="PushGateway"/> mit wachsendem Abstand; ungültige Geräte (APNs 410, abgelaufene Web-Push-Abos) werden entfernt.
/// Viele Hinweise derselben Art für eine Person in kurzer Zeit (z. B. Massenänderung im Kalender) gehen als eine Sammelnachricht.
/// </summary>
internal sealed partial class NotificationDispatcher(IServiceScopeFactory scopes, PushSignal signal, TimeProvider clock, ILogger<NotificationDispatcher> logger)
    : BackgroundService
{
    /// <summary>Ab so vielen wartenden Hinweisen derselben Art je Person: eine Sammelnachricht statt einzelner Pushnachrichten.</summary>
    public const int BundleThreshold = 4;

    /// <summary>Nach dem Wecken kurz sammeln, damit Massenänderungen in einem Durchlauf gebündelt werden.</summary>
    public static readonly TimeSpan BundleWindow = TimeSpan.FromSeconds(2);

    /// <summary>Geräte, die so oft hintereinander scheitern und seit 30 Tagen nichts erhalten haben, werden entfernt.</summary>
    public const int MaxDeviceFailures = 25;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (await DispatchBatchAsync(stoppingToken) > 0)
                {
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogBatchFailed(logger, exception);
            }

            try
            {
                if (await signal.WaitAsync(TimeSpan.FromSeconds(30), stoppingToken))
                {
                    await Task.Delay(BundleWindow, TimeProvider.System, stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Bis zu 50 wartende Benachrichtigungen zustellen; gibt die Anzahl zurück.</summary>
    public async Task<int> DispatchBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EstrichOneDbContext>();
        List<Notification> pending;
        try
        {
            pending = await db.Set<Notification>().Where(n => n.PushState == PushState.Pending).OrderBy(n => n.CreatedAt).Take(50).ToListAsync(cancellationToken);
        }
        catch (Npgsql.PostgresException exception) when (exception.SqlState == Npgsql.PostgresErrorCodes.UndefinedTable)
        {
            return 0; // Datenbank noch nicht migriert.
        }

        if (pending.Count == 0)
        {
            return 0;
        }

        var keys = scope.ServiceProvider.GetRequiredService<PushKeys>();
        var gateway = scope.ServiceProvider.GetRequiredService<PushGateway>();
        var config = await keys.ConfigAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var users = pending.Select(n => n.UserId).Distinct().ToList();
        var devices = await db.Set<PushDevice>().Where(d => users.Contains(d.UserId)).ToListAsync(cancellationToken);
        var removed = new HashSet<Guid>();
        // Badge: ungelesene Hinweise, Chat zählt je Unterhaltung einmal (= ungelesene Chats).
        var unreadRows = await db.Set<Notification>().AsNoTracking().Where(n => users.Contains(n.UserId) && n.ReadAt == null)
            .Select(n => new { n.UserId, n.Id, n.Category, n.ObjectId }).ToListAsync(cancellationToken);
        var unread = unreadRows.GroupBy(n => n.UserId).ToDictionary(g => g.Key,
            g => g.Select(n => n.Category == NotificationCategory.Chat && n.ObjectId is { } chat ? "c" + chat.ToString("N") : n.Id.ToString("N")).Distinct().Count());

        foreach (var expired in pending.Where(n => now - n.CreatedAt > TimeSpan.FromHours(24)))
        {
            expired.SetPush(PushState.Expired, now);
        }

        // Je Person und Art: einzeln oder (ab BundleThreshold, nicht Chat) als eine Sammelnachricht.
        var groups = pending.Where(n => n.PushState == PushState.Pending)
            .GroupBy(n => (n.UserId, n.Category))
            .SelectMany(g => g.Key.Category != NotificationCategory.Chat && g.Count() >= BundleThreshold ? [g.ToList()] : g.Select(n => new List<Notification> { n }))
            .OrderBy(g => g[0].CreatedAt)
            .ToList();
        foreach (var group in groups)
        {
            var first = group[0];
            var targets = devices.Where(d => d.UserId == first.UserId && !removed.Contains(d.Id)).ToList();
            if (targets.Count == 0)
            {
                group.ForEach(n => n.SetPush(PushState.NoDevice, now));
                continue;
            }

            var message = group.Count == 1 ? Single(first, config, unread.GetValueOrDefault(first.UserId)) : Bundle(group, config, unread.GetValueOrDefault(first.UserId));
            var delivered = 0;
            var notConfigured = 0;
            string? lastError = null;
            foreach (var device in targets)
            {
                var (result, error) = await gateway.SendAsync(device, message, config, cancellationToken);
                switch (result)
                {
                    case PushResult.Delivered:
                        delivered++;
                        device.Succeeded(now);
                        break;
                    case PushResult.Gone:
                        db.Remove(device);
                        removed.Add(device.Id);
                        lastError = error;
                        break;
                    case PushResult.NotConfigured:
                        notConfigured++;
                        lastError = error;
                        break;
                    default:
                        device.Failed(error ?? "Fehler");
                        if (device.FailureCount >= MaxDeviceFailures && (device.LastSuccessAt is null || now - device.LastSuccessAt > TimeSpan.FromDays(30)))
                        {
                            db.Remove(device);
                            removed.Add(device.Id);
                        }

                        lastError = error;
                        break;
                }
            }

            var state = delivered > 0 ? PushState.Sent : notConfigured == targets.Count ? PushState.InAppOnly : PushState.Failed;
            group.ForEach(n => n.SetPush(state, now, delivered > 0 ? null : lastError));
            // Nach jeder Zustellung speichern: nach einem Absturz oder Neustart geht nichts doppelt hinaus.
            await db.SaveChangesAsync(cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return pending.Count;
    }

    private static PushMessage Single(Notification notification, PushConfig config, int badge) =>
        new(notification.Id,
            config.ShowContent ? notification.Title : "Neue Benachrichtigung",
            config.ShowContent ? Short(notification.Body) : "In EstrichONE öffnen",
            notification.Link, notification.Category.ToString().ToLowerInvariant(), notification.Urgency.ToString().ToLowerInvariant(),
            badge, notification.ObjectType, notification.ObjectId);

    /// <summary>Sammelnachricht: Anzahl und Titel der einzelnen Hinweise; Tippen öffnet den Bereich bzw. das Postfach.</summary>
    internal static PushMessage Bundle(IReadOnlyList<Notification> group, PushConfig config, int badge)
    {
        var newest = group.MaxBy(n => n.CreatedAt)!;
        var category = newest.Category;
        var title = category == NotificationCategory.Calendar ? $"{group.Count} Änderungen im Kalender" : $"{group.Count} neue Benachrichtigungen";
        var body = string.Join("; ", group.OrderBy(n => n.CreatedAt).Select(n => n.Title));
        var urgency = group.Any(n => n.Urgency == NotificationUrgency.High) ? NotificationUrgency.High : newest.Urgency;
        return new PushMessage(newest.Id,
            config.ShowContent ? title : "Neue Benachrichtigungen",
            config.ShowContent ? Short(body) : "In EstrichONE öffnen",
            category == NotificationCategory.Calendar ? "/kalender" : "/benachrichtigungen",
            category.ToString().ToLowerInvariant(), urgency.ToString().ToLowerInvariant(), badge);
    }

    /// <summary>Text der Pushnachricht kurz halten (Sperrbildschirm); vollständig im Postfach.</summary>
    private static string? Short(string? body) => body is null ? null : body.Length > 180 ? body[..177] + "…" : body;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Versand der Pushnachrichten fehlgeschlagen")]
    private static partial void LogBatchFailed(ILogger logger, Exception exception);
}

/// <summary>Meldet einmal je Tag fällige Fristen (heute oder morgen) aller Quellen ins Postfach.</summary>
internal sealed partial class DeadlineScanner(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DeadlineScanner> logger) : BackgroundService
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(1), clock);
            do
            {
                try
                {
                    await ScanAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogScanFailed(logger, exception);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Herunterfahren.
        }
    }

    public async Task<int> ScanAsync(CancellationToken cancellationToken)
    {
        var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Berlin);
        if (local.Hour < 6)
        {
            return 0; // Nicht nachts melden.
        }

        var today = DateOnly.FromDateTime(local.DateTime);
        await using var scope = scopes.CreateAsyncScope();
        var notifier = scope.ServiceProvider.GetRequiredService<INotifier>();
        var count = 0;
        foreach (var source in scope.ServiceProvider.GetServices<IDeadlineSource>())
        {
            foreach (var item in await source.DueAsync(today.AddDays(1), cancellationToken))
            {
                var due = item.DueDate.ToString("dd.MM.", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));
                var (title, body) = item.DueDate < today ? ("Frist überschritten", $"{item.Title}, fällig seit {due}")
                    : item.DueDate == today ? ("Heute fällig", item.Title) : ("Morgen fällig", item.Title);
                await notifier.NotifyAsync([item.UserId], new NotificationRequest(NotificationCategory.Deadline, title, body, item.Link,
                    item.ObjectType, item.ObjectId, item.DueDate <= today ? NotificationUrgency.High : NotificationUrgency.Normal,
                    $"deadline:{item.Key}:{item.DueDate:yyyy-MM-dd}"), cancellationToken);
                count++;
            }
        }

        return count;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Fristenprüfung fehlgeschlagen")]
    private static partial void LogScanFailed(ILogger logger, Exception exception);
}

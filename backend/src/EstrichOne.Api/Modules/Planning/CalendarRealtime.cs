using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Änderung im Kalender für offene Clients (Server-Sent Events). Enthält nur IDs, nie Inhalte; der Client lädt den
/// sichtbaren Zeitraum mit seinen eigenen Rechten neu.
/// </summary>
/// <param name="Type"><c>event</c> (Termin angelegt, geändert, gelöscht), <c>response</c> (Zu- oder Absage), <c>calendar</c> (Kalender oder Freigaben), <c>planning</c> (Baustellenplanung).</param>
public sealed record CalendarChange(string Type, Guid? CalendarId = null, Guid? EventId = null);

/// <summary>Verteilt Kalenderänderungen an verbundene Clients dieses Servers (ein Prozess, kein Bus nötig).</summary>
public sealed class CalendarHub
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Guid, Channel<CalendarChange>>> _connections = new();

    public int ConnectionCount => _connections.Values.Sum(c => c.Count);

    public (Guid Id, ChannelReader<CalendarChange> Reader) Subscribe(Guid userId)
    {
        var channel = Channel.CreateBounded<CalendarChange>(new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        var id = Guid.NewGuid();
        _connections.GetOrAdd(userId, _ => new ConcurrentDictionary<Guid, Channel<CalendarChange>>())[id] = channel;
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid userId, Guid connectionId)
    {
        if (_connections.TryGetValue(userId, out var list) && list.TryRemove(connectionId, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }

    /// <summary>An bestimmte Benutzer (<paramref name="userIds"/>) oder, ohne Angabe, an alle verbundenen.</summary>
    public void Publish(CalendarChange change, IEnumerable<Guid>? userIds = null)
    {
        var targets = userIds is null ? _connections.Keys.ToList() : userIds.Distinct().ToList();
        foreach (var userId in targets)
        {
            if (_connections.TryGetValue(userId, out var list))
            {
                foreach (var channel in list.Values)
                {
                    channel.Writer.TryWrite(change);
                }
            }
        }
    }
}

/// <summary>SSE-Strom <c>GET /calendar/stream</c>: hinter Caddy und Nginx Proxy Manager tauglich (kein Puffern, Herzschlag).</summary>
internal static class CalendarStream
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(20);

    public static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(15);

    public static async Task RunAsync(HttpContext http, CalendarHub hub, Guid userId, TimeProvider clock)
    {
        var response = http.Response;
        response.Headers.ContentType = "text/event-stream; charset=utf-8";
        response.Headers.CacheControl = "no-cache, no-store, no-transform";
        response.Headers["X-Accel-Buffering"] = "no";
        response.Headers.Connection = "keep-alive";
        http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();

        var (connection, reader) = hub.Subscribe(userId);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
        lifetime.CancelAfter(MaxDuration);
        var token = lifetime.Token;
        try
        {
            await response.WriteAsync($"retry: 3000\nevent: ready\ndata: {{\"type\":\"ready\",\"at\":\"{clock.GetUtcNow():O}\"}}\n\n", token);
            await response.Body.FlushAsync(token);
            while (!token.IsCancellationRequested)
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
                wait.CancelAfter(Heartbeat);
                try
                {
                    var item = await reader.ReadAsync(wait.Token);
                    await response.WriteAsync($"event: {item.Type}\ndata: {JsonSerializer.Serialize(item, Json)}\n\n", token);
                    while (reader.TryRead(out var more))
                    {
                        await response.WriteAsync($"event: {more.Type}\ndata: {JsonSerializer.Serialize(more, Json)}\n\n", token);
                    }
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    await response.WriteAsync(": ping\n\n", token);
                }

                await response.Body.FlushAsync(token);
            }
        }
        catch (OperationCanceledException)
        {
            // Client weg oder Höchstdauer erreicht.
        }
        catch (ChannelClosedException)
        {
            // Abgemeldet.
        }
        catch (IOException)
        {
            // Verbindung abgebrochen.
        }
        finally
        {
            hub.Unsubscribe(userId, connection);
        }
    }
}

/// <summary>
/// Meldet gespeicherte Änderungen an Einsätzen als <c>planning</c> an offene Kalender: Ein Einsatz aus dem Kalender, der
/// Plantafel, der Bauakte oder den Apps erscheint überall ohne Neuladen.
/// </summary>
internal sealed class PlanningChangeInterceptor(CalendarHub hub) : SaveChangesInterceptor
{
    private static readonly ConditionalWeakTable<DbContext, object> Pending = new();

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Inspect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Inspect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Publish(eventData.Context);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Publish(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    private static void Inspect(DbContext? context)
    {
        if (context is not null && (context.ChangeTracker.Entries<Assignment>().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            || context.ChangeTracker.Entries<InternalAssignment>().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            || context.ChangeTracker.Entries<StandardPlanRule>().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            || context.ChangeTracker.Entries<StandardPlanSkip>().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)))
        {
            Pending.AddOrUpdate(context, true);
        }
    }

    private void Publish(DbContext? context)
    {
        if (context is not null && Pending.Remove(context))
        {
            hub.Publish(new CalendarChange("planning"));
        }
    }
}

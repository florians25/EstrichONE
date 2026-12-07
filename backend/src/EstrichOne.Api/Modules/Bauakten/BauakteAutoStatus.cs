using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Bauakten;

/// <summary>
/// Automatische Statuswechsel (Phase der Bauakte) nach den Einstellungen. Nur vorwärts, jede Regel je Bauakte höchstens einmal;
/// eine von Hand weitergeschaltete Bauakte wird nie zurückgesetzt. Abschließen bleibt eine Handlung im Büro.
/// </summary>
internal sealed class BauakteAutoStatus(EstrichOneDbContext db, ISystemSettings settings, IAuditLog audit, TimeProvider clock,
    IServiceScopeFactory scopes, ILogger<BauakteAutoStatus> logger) : IBauakteAutoStatus, IBauakteExternalStatus
{
    internal const string ReviewRule = "paid";

    public async Task<bool> TryAdvanceAsync(Guid bauakteId, BauakteAutoRule rule, string reason, string? source, CancellationToken cancellationToken,
        BauaktePhase? minimum = null)
    {
        var defaults = (await settings.GetAsync(cancellationToken)).Bauakte;
        var config = defaults.AutoPhase ?? new AutoPhaseSettings();
        var key = BauakteAutoRules.Key(rule);
        // Ziel deaktiviert (Statuskonfiguration): Die Regel ist nicht wirksam und überspringt auch nicht auf einen späteren
        // Status, denn der würde etwas behaupten, das nicht eingetreten ist (z. B. „Beauftragt“ ohne Auftrag).
        if (!config.IsOn(key) || !defaults.PhaseEnabled(PhaseKey(BauakteAutoRules.Target(rule))))
        {
            return false;
        }

        var bauakte = await db.Set<Bauakte>().SingleOrDefaultAsync(b => b.Id == bauakteId, cancellationToken);
        if (bauakte is null || bauakte.HasAutoRule(key) || !BauakteAutoRules.Allowed(rule, bauakte.Phase, config.ScheduledFromInquiry, minimum))
        {
            return false;
        }

        var from = bauakte.Phase;
        bauakte.ChangePhase(BauakteAutoRules.Target(rule), clock.GetUtcNow());
        bauakte.MarkAutoRule(key);
        Record(bauakte, from, rule, reason, source);
        if (BauakteAutoRules.Important(rule))
        {
            await NotifyAsync(bauakte, reason, source, cancellationToken);
        }

        return true;
    }

    public async Task<bool> TryStartAsync(Guid bauakteId, BauakteAutoTrigger trigger, CancellationToken cancellationToken) => trigger switch
    {
        BauakteAutoTrigger.AssignmentDay => await TryAdvanceAsync(bauakteId, BauakteAutoRule.Started, "Erster Einsatztag erreicht", null, cancellationToken),
        BauakteAutoTrigger.Diary => await TryAdvanceAsync(bauakteId, BauakteAutoRule.Started, "Bautagebuch geschrieben", null, cancellationToken),
        BauakteAutoTrigger.Photo => await TryAdvanceAsync(bauakteId, BauakteAutoRule.SiteActivity, "Erstes Foto von der Baustelle", null, cancellationToken),
        BauakteAutoTrigger.Inspection => await TryAdvanceAsync(bauakteId, BauakteAutoRule.SiteActivity, "Erstbegehung erfasst", null, cancellationToken),
        _ => false,
    };

    public async Task<bool> RequestReviewAsync(Guid bauakteId, string reason, string stamp, string source, CancellationToken cancellationToken)
    {
        var defaults = (await settings.GetAsync(cancellationToken)).Bauakte;
        var config = defaults.AutoPhase ?? new AutoPhaseSettings();
        if (!config.Paid || !defaults.PhaseEnabled(PhaseKey(BauaktePhase.Review)))
        {
            return false;
        }

        var bauakte = await db.Set<Bauakte>().SingleOrDefaultAsync(b => b.Id == bauakteId, cancellationToken);
        if (bauakte is null)
        {
            return false;
        }

        var from = bauakte.Phase;
        if (!bauakte.RequestReview(reason, stamp, clock.GetUtcNow()))
        {
            return false;
        }

        bauakte.MarkAutoRule(ReviewRule);
        Record(bauakte, from, BauakteAutoRule.Paid, reason, source);
        await NotifyAsync(bauakte, reason, source, cancellationToken);
        return true;
    }

    /// <summary>Schlüssel wie in JSON (camelCase), z. B. „readyForCovering“.</summary>
    internal static string PhaseKey(BauaktePhase phase) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(phase.ToString());

    public async Task ForgetReviewStampAsync(Guid bauakteId, CancellationToken cancellationToken)
    {
        if (await db.Set<Bauakte>().SingleOrDefaultAsync(b => b.Id == bauakteId, cancellationToken) is { } bauakte)
        {
            bauakte.ForgetReviewStamp();
        }
    }

    private void Record(Bauakte bauakte, BauaktePhase from, BauakteAutoRule rule, string reason, string? source)
    {
        // Ohne handelnde Person: der Verlauf zeigt „Automatisch: Grund“.
        var details = new Dictionary<string, string?>
        {
            ["from"] = from.ToString(), ["to"] = bauakte.Phase.ToString(), ["auto"] = "true", ["rule"] = BauakteAutoRules.Key(rule), ["reason"] = reason,
        };
        if (source is not null)
        {
            details["source"] = source;
        }

        audit.Record($"bauakte.{BauakteHistoryActions.StatusChanged}", null, BauakteHistory.EntityType, bauakte.Id.ToString(), details);
    }

    /// <summary>Zuständige Person benachrichtigen (eigener Kontext, damit nichts vom Aufrufer vorzeitig gespeichert wird).</summary>
    private async Task NotifyAsync(Bauakte bauakte, string reason, string? source, CancellationToken cancellationToken)
    {
        if (bauakte.ResponsibleUserId is not { } responsible)
        {
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var notifier = scope.ServiceProvider.GetRequiredService<INotifier>();
            var name = $"{bauakte.Number} {bauakte.Title}".Trim();
            await notifier.NotifyAsync([responsible], new NotificationRequest(NotificationCategory.Bauakte, BauaktePhases.Name(bauakte.Phase),
                $"{name}: Automatisch: {reason}.{(source is null ? string.Empty : $" Quelle: {source}.")}", $"/bauakten/{bauakte.Id}", "bauakte", bauakte.Id,
                Event: NotificationEvents.BauakteLexwareStatus), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Benachrichtigung zum automatischen Statuswechsel fehlgeschlagen");
        }
    }
}

/// <summary>
/// Prüft regelmäßig die Regeln aus der Planung: erster Einsatz eingeplant („Geplant“) und erster Einsatztag erreicht
/// („In Ausführung“). Ergänzt die sofortigen Wechsel beim Einplanen, falls ein Weg ohne Rückmeldung plant.
/// </summary>
internal sealed class BauakteAutoStartJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<BauakteAutoStartJob> logger) : BackgroundService
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Kurz nach dem Start, dann alle 30 Minuten (auch nach Mitternacht schnell wirksam).
        await Task.Delay(TimeSpan.FromSeconds(30), clock, stoppingToken).ConfigureAwait(false);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CorrectUnavailablePhasesAsync(stoppingToken);
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Automatischer Statuswechsel (Planung) fehlgeschlagen");
            }

            await Task.Delay(TimeSpan.FromMinutes(30), clock, stoppingToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Bauakten in einem vom Server deaktivierten Status (z. B. „Trocknung“, „Belegreif“) auf „In Ausführung“ stellen, damit
    /// keine Bauakte in einem Status hängt, der nirgends mehr angeboten wird (<see cref="BauaktePhaseAvailability.CorrectAsync"/>).
    /// </summary>
    internal async Task<int> CorrectUnavailablePhasesAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;
        var corrected = await services.GetRequiredService<BauaktePhaseAvailability>()
            .CorrectAsync(services.GetRequiredService<EstrichOneDbContext>(), services.GetRequiredService<IAuditLog>(), cancellationToken);
        if (corrected > 0 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("{Count} Bauakten aus einem deaktivierten Status auf „In Ausführung“ gestellt", corrected);
        }

        return corrected;
    }

    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<EstrichOneDbContext>();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Berlin).DateTime);
        var sources = services.GetServices<IBauakteScheduleSource>().ToList();
        var auto = services.GetRequiredService<IBauakteAutoStatus>();
        var changed = 0;

        // Erster Einsatz eingeplant.
        var early = new[] { BauaktePhase.Inquiry, BauaktePhase.Quoted, BauaktePhase.Ordered };
        var waiting = await db.Set<Bauakte>().Where(b => early.Contains(b.Phase)).Select(b => b.Id).ToListAsync(cancellationToken);
        var scheduled = new HashSet<Guid>();
        foreach (var source in sources)
        {
            scheduled.UnionWith(await source.WithAssignmentsAsync(waiting, cancellationToken));
        }

        foreach (var id in scheduled)
        {
            if (await auto.TryAdvanceAsync(id, BauakteAutoRule.Scheduled, "Erster Einsatz eingeplant", null, cancellationToken))
            {
                changed++;
            }
        }

        // Erster Einsatztag erreicht.
        var ids = new HashSet<Guid>();
        foreach (var source in sources)
        {
            ids.UnionWith(await source.ScheduledOnAsync(today, cancellationToken));
        }

        var ready = new[] { BauaktePhase.Ordered, BauaktePhase.Planned };
        var due = await db.Set<Bauakte>().Where(b => ids.Contains(b.Id) && ready.Contains(b.Phase)).Select(b => b.Id).ToListAsync(cancellationToken);
        foreach (var id in due)
        {
            if (await auto.TryStartAsync(id, BauakteAutoTrigger.AssignmentDay, cancellationToken))
            {
                changed++;
            }
        }

        if (changed > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return changed;
    }
}

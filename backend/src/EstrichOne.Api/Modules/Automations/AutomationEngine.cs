using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using EstrichOne.Api.Modules.Work.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Automations;

/// <summary>Bauakte und Anlass, für die eine Regel greift.</summary>
internal sealed record AutomationMatch(Guid BauakteId, string Key, DateTimeOffset At);

/// <summary>
/// Findet Bauakten, für die eine Regel greift, und führt die Aktionen einmal je Anlass aus. Änderungen durch Regeln tragen im Protokoll
/// den Vermerk <c>automation</c> und lösen selbst keine Regel aus, dadurch sind Endlosschleifen ausgeschlossen.
/// </summary>
internal sealed class AutomationEngine(EstrichOneDbContext db, IAuditQueries events, IAuditLog audit, IWorkItemFactory tasks, INotifier notifier, IRoleAssignments roles,
    ICustomerMailSender mail, IBauakteMailRecipients recipients, ISystemSettings settings, TimeProvider clock, ILogger<AutomationEngine> logger)
{
    /// <summary>Höchstens so viele Bauakten je Regel und Durchlauf; der Rest folgt im nächsten.</summary>
    internal const int MaxPerRun = 200;

    /// <summary>Überlappung beim Lesen des Protokolls für Vorgänge, die beim letzten Durchlauf noch nicht gespeichert waren.</summary>
    private static readonly TimeSpan Overlap = TimeSpan.FromMinutes(10);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    internal static readonly IReadOnlyDictionary<AutomationTrigger, string[]> Actions = new Dictionary<AutomationTrigger, string[]>
    {
        [AutomationTrigger.BauakteCreated] = ["bauakte.created"],
        [AutomationTrigger.StatusChanged] = ["bauakte.status_changed"],
        [AutomationTrigger.DefectCreated] = ["bauakte.workitem_created"],
        [AutomationTrigger.AcceptanceCompleted] = ["bauakte.acceptance_completed"],
        [AutomationTrigger.ConfirmationConfirmed] = ["bauakte.confirmation_confirmed"],
        [AutomationTrigger.ConfirmationRejected] = ["bauakte.confirmation_rejected"],
        [AutomationTrigger.MaterialRequested] = ["bauakte.material_requested"],
        [AutomationTrigger.MeasurementFinalized] = ["bauakte.measurement_finalized"],
        [AutomationTrigger.SubcontractorFeedback] = ["bauakte.subcontractor_message", "bauakte.subcontractor_upload"],
        [AutomationTrigger.MailFailed] = ["bauakte.mail_failed"],
    };

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Berlin).DateTime);

    private static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Berlin).DateTime);

    /// <param name="timed">Auch zeitgesteuerte Regeln prüfen (stündlich, nicht nachts).</param>
    public async Task<int> RunAsync(bool timed, CancellationToken cancellationToken)
    {
        if (!(await settings.GetAsync(cancellationToken)).Modules.Automations)
        {
            return 0;
        }

        var count = 0;
        foreach (var rule in await db.Set<AutomationRule>().Where(r => r.Enabled).OrderBy(r => r.CreatedAt).ToListAsync(cancellationToken))
        {
            if (rule.IsTimed && !timed)
            {
                continue;
            }

            var now = clock.GetUtcNow();
            var matches = await FindAsync(rule, rule.IsTimed ? rule.ActiveSince!.Value : Later(rule.CheckedUntil!.Value - Overlap, rule.ActiveSince!.Value), cancellationToken);
            foreach (var match in matches.Take(MaxPerRun))
            {
                await ExecuteAsync(rule, match, cancellationToken);
                count++;
            }

            // Mehr Treffer als je Durchlauf erlaubt: nur bis zum letzten ausgeführten Ereignis weiterzählen.
            rule.Checked(!rule.IsTimed && matches.Count > MaxPerRun ? matches[MaxPerRun - 1].At : now);
            await db.SaveChangesAsync(cancellationToken);
        }

        return count;
    }

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    /// <summary>Noch nicht ausgeführte Treffer ab <paramref name="since"/>, älteste zuerst.</summary>
    internal async Task<List<AutomationMatch>> FindAsync(AutomationRule rule, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var matches = rule.IsTimed ? await TimedAsync(rule, since, cancellationToken) : await EventsAsync(rule, since, cancellationToken);
        if (matches.Count == 0)
        {
            return matches;
        }

        var keys = matches.Select(m => m.Key).Distinct().ToList();
        var done = (await db.Set<AutomationRun>().AsNoTracking().Where(r => r.RuleId == rule.Id && keys.Contains(r.Key)).Select(r => new { r.BauakteId, r.Key })
            .ToListAsync(cancellationToken)).Select(r => (r.BauakteId, r.Key)).ToHashSet();
        return matches.Where(m => !done.Contains((m.BauakteId, m.Key))).OrderBy(m => m.At).ToList();
    }

    private async Task<List<AutomationMatch>> EventsAsync(AutomationRule rule, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var found = (await events.SinceAsync("bauakte", Actions[rule.Trigger], since, 5_000, cancellationToken))
            .Where(e => !e.Details.ContainsKey("automation") && Guid.TryParse(e.EntityId, out _)
                && (rule.Trigger != AutomationTrigger.DefectCreated || e.Details.GetValueOrDefault("kind") == "Defect")
                && (rule.Trigger != AutomationTrigger.StatusChanged || rule.Phases.Count == 0
                    || (BauaktePhases.Parse(e.Details.GetValueOrDefault("to")) is { } to && rule.Phases.Contains(to))))
            .Select(e => new AutomationMatch(Guid.Parse(e.EntityId), $"event:{e.Id}", e.OccurredAt)).ToList();
        if (found.Count == 0)
        {
            return found;
        }

        var ids = found.Select(m => m.BauakteId).Distinct().ToList();
        var query = db.Set<Bauakte>().AsNoTracking().Where(b => ids.Contains(b.Id));
        if (rule.Phases.Count > 0 && rule.Trigger != AutomationTrigger.StatusChanged)
        {
            query = query.Where(b => rule.Phases.Contains(b.Phase));
        }

        var visible = (await query.Select(b => b.Id).ToListAsync(cancellationToken)).ToHashSet();
        return found.Where(m => visible.Contains(m.BauakteId)).ToList();
    }

    private async Task<List<AutomationMatch>> TimedAsync(AutomationRule rule, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var today = Today;
        var days = rule.Days ?? 0;
        var first = Day(since);
        var open = BauaktePhases.Open.ToList();
        var phases = rule.Phases.Count > 0 ? rule.Phases : open;
        var query = db.Set<Bauakte>().AsNoTracking().Where(b => phases.Contains(b.Phase));
        if (rule.Trigger == AutomationTrigger.DaysBeforeStart)
        {
            var until = today.AddDays(days);
            return (await query.Where(b => b.PlannedStart != null && b.PlannedStart >= today && b.PlannedStart <= until).Select(b => new { b.Id, Start = b.PlannedStart!.Value })
                    .ToListAsync(cancellationToken))
                .Select(b => new AutomationMatch(b.Id, $"start:{b.Start:yyyy-MM-dd}", clock.GetUtcNow())).ToList();
        }

        if (rule.Trigger == AutomationTrigger.DaysWithoutChange)
        {
            return (await query.Select(b => new { b.Id, At = b.UpdatedAt }).ToListAsync(cancellationToken))
                .Where(b => Due(b.At)).Select(b => new AutomationMatch(b.Id, $"idle:{Day(b.At):yyyy-MM-dd}", b.At)).ToList();
        }

        // Seit wann im Status: letzter Statuswechsel laut Protokoll, sonst Anlage der Bauakte.
        var rows = await query.Select(b => new { b.Id, b.Phase, b.CreatedAt }).ToListAsync(cancellationToken);
        var changes = await events.LatestAsync("bauakte", "bauakte.status_changed", rows.Select(r => r.Id.ToString()).ToList(), cancellationToken);
        return rows.Select(b => (b.Id, b.Phase, At: changes.TryGetValue(b.Id.ToString(), out var at) ? at : b.CreatedAt))
            .Where(b => Due(b.At)).Select(b => new AutomationMatch(b.Id, $"status:{b.Phase}:{b.At.UtcDateTime:yyyyMMddHHmmss}", b.At)).ToList();

        // Fällig, und zwar erst nach dem Einschalten der Regel fällig geworden (keine Flut alter Bauakten).
        bool Due(DateTimeOffset at) => Day(at).AddDays(days) is var due && due <= today && due >= first;
    }

    internal async Task ExecuteAsync(AutomationRule rule, AutomationMatch match, CancellationToken cancellationToken)
    {
        var run = new AutomationRun(rule.Id, match.BauakteId, match.Key, clock.GetUtcNow());
        db.Add(run);
        await db.SaveChangesAsync(cancellationToken);
        var outcome = AutomationOutcome.Done;
        var messages = new List<string>();
        foreach (var action in rule.Actions)
        {
            try
            {
                var (result, message) = await ExecuteActionAsync(rule, action, match.BauakteId, cancellationToken);
                messages.Add(message);
                outcome = result > outcome ? result : outcome;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Aktion {Action} der Regel {Rule} fehlgeschlagen", action.Kind, rule.Id);
                outcome = AutomationOutcome.Failed;
                messages.Add($"{Label(action.Kind)}: technischer Fehler, Einzelheiten im Serverprotokoll");
            }
        }

        run.Finish(outcome, string.Join("; ", messages));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Label(AutomationActionKind kind) => kind switch
    {
        AutomationActionKind.CreateTask => "Aufgabe", AutomationActionKind.Notify => "Benachrichtigung", AutomationActionKind.ChangeStatus => "Status", _ => "E-Mail",
    };

    private async Task<(AutomationOutcome Outcome, string Message)> ExecuteActionAsync(AutomationRule rule, AutomationAction action, Guid bauakteId, CancellationToken cancellationToken)
    {
        var bauakte = await db.Set<Bauakte>().SingleAsync(b => b.Id == bauakteId, cancellationToken);
        var context = (await recipients.GetAsync(bauakteId, cancellationToken))!;
        string Fill(string? text) => Render(text, bauakte, context);
        switch (action.Kind)
        {
            case AutomationActionKind.CreateTask:
            {
                var due = action.DueInDays is { } days ? Today.AddDays(days) : (DateOnly?)null;
                var title = Fill(action.Title);
                return await tasks.CreateTaskAsync(bauakteId, title, Fill(action.Text), due, action.ToResponsible ? bauakte.ResponsibleUserId : action.UserId, rule.UpdatedByUserId,
                    rule.Name, cancellationToken) is null
                    ? (AutomationOutcome.Skipped, "Aufgabe: Das Modul Aufgaben ist ausgeschaltet")
                    : (AutomationOutcome.Done, $"Aufgabe „{title}“ angelegt");
            }

            case AutomationActionKind.Notify:
            {
                var users = new HashSet<Guid>();
                if (action.ToResponsible && bauakte.ResponsibleUserId is { } responsible)
                {
                    users.Add(responsible);
                }

                if (action.UserId is { } user)
                {
                    users.Add(user);
                }

                if (action.RoleId is { } role)
                {
                    users.UnionWith(await roles.GetUserIdsInRoleAsync(role, cancellationToken));
                }

                if (users.Count == 0)
                {
                    return (AutomationOutcome.Skipped, "Benachrichtigung: kein Empfänger, die Bauakte hat keine zuständige Person");
                }

                await notifier.NotifyAsync(users, new NotificationRequest(NotificationCategory.Bauakte, Fill(action.Title), Fill(action.Text), $"/bauakten/{bauakteId}", "bauakte", bauakteId,
                    Event: NotificationEvents.Automation), cancellationToken);
                return (AutomationOutcome.Done, users.Count == 1 ? "1 Person benachrichtigt" : $"{users.Count} Personen benachrichtigt");
            }

            case AutomationActionKind.ChangeStatus:
            {
                var target = action.Phase!.Value;
                if (BauaktePhases.Rank(bauakte.Phase) is not { } from || BauaktePhases.Rank(target) is not { } to || to <= from)
                {
                    return (AutomationOutcome.Skipped, $"Status: bleibt „{BauaktePhases.Name(bauakte.Phase)}“, Regeln schalten nur vorwärts");
                }

                if (!(await settings.GetAsync(cancellationToken)).Bauakte.PhaseEnabled(System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(target.ToString())))
                {
                    return (AutomationOutcome.Skipped, $"Status: „{BauaktePhases.Name(target)}“ ist ausgeschaltet");
                }

                var before = bauakte.Phase;
                bauakte.ChangePhase(target, clock.GetUtcNow());
                audit.Record("bauakte.status_changed", null, "bauakte", bauakteId.ToString(), new Dictionary<string, string?>
                {
                    ["from"] = before.ToString(), ["to"] = target.ToString(), ["auto"] = "true", ["reason"] = $"Regel „{rule.Name}“", ["automation"] = rule.Name,
                });
                await db.SaveChangesAsync(cancellationToken);
                return (AutomationOutcome.Done, $"Status auf „{BauaktePhases.Name(target)}“ gesetzt");
            }

            default:
            {
                // Nur an den Kunden selbst, nie an weitere Beteiligte: Der Empfänger ist ohne Ansehen eindeutig.
                if (context.Recipients.FirstOrDefault(r => r.Preselected) is not { } to)
                {
                    return (AutomationOutcome.Skipped, "E-Mail: Der Kunde hat keine E-Mail-Adresse");
                }

                var result = await mail.SendAsync(new CustomerMailMessage([new CustomerMailRecipient(to.Address, to.Name)], Fill(action.Title), Fill(action.Text), BauakteId: bauakteId,
                    ContactId: context.CustomerId, Category: CustomerMailCategories.Automation, Trigger: CustomerMailTrigger.Automatic, AutomaticType: AutomaticMailTypes.Automations),
                    cancellationToken);
                return result.IsQueued ? (AutomationOutcome.Done, $"E-Mail an {to.Address}")
                    : (result.Outcome == CustomerMailOutcome.Invalid ? AutomationOutcome.Failed : AutomationOutcome.Skipped, $"E-Mail: {result.Message}");
            }
        }
    }

    internal static readonly IReadOnlyList<(string Key, string Description)> Placeholders =
    [
        ("{Nummer}", "Nummer der Bauakte"), ("{Bauvorhaben}", "Titel der Bauakte"), ("{Baustelle}", "Anschrift der Baustelle"), ("{Kunde}", "Name des Kunden"),
        ("{Anrede}", "Anrede mit Komma, z. B. „Sehr geehrte Frau Muster,“"), ("{Status}", "aktueller Status"), ("{Beginn}", "geplanter Ausführungsbeginn"),
    ];

    private static string Render(string? text, Bauakte bauakte, BauakteMailContext context) => (text ?? string.Empty)
        .Replace("{Nummer}", bauakte.Number ?? string.Empty, StringComparison.Ordinal)
        .Replace("{Bauvorhaben}", bauakte.Title, StringComparison.Ordinal)
        .Replace("{Baustelle}", context.Site, StringComparison.Ordinal)
        .Replace("{Kunde}", context.CustomerName ?? string.Empty, StringComparison.Ordinal)
        .Replace("{Anrede}", context.Salutation, StringComparison.Ordinal)
        .Replace("{Status}", BauaktePhases.Name(bauakte.Phase), StringComparison.Ordinal)
        .Replace("{Beginn}", bauakte.PlannedStart?.ToString("dd.MM.yyyy", German) ?? "noch offen", StringComparison.Ordinal);
}

/// <summary>Ereignisse jede Minute, zeitgesteuerte Regeln stündlich und nicht vor 6 Uhr.</summary>
internal sealed class AutomationWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AutomationWorker> logger) : BackgroundService
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        DateTimeOffset? lastTimed = null;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var now = clock.GetUtcNow();
                var timed = TimeZoneInfo.ConvertTime(now, Berlin).Hour >= 6 && (lastTimed is null || now - lastTimed >= TimeSpan.FromHours(1));
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<AutomationEngine>().RunAsync(timed, stoppingToken);
                    lastTimed = timed ? now : lastTimed;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogWarning(exception, "Automatisierungen konnten nicht geprüft werden");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Herunterfahren.
        }
    }
}

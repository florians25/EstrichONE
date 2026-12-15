using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EstrichOne.Api.Modules.Lexware;

/// <summary>Ergebnis eines vollständigen Kundenabgleichs.</summary>
/// <param name="Active">Modul eingeschaltet, Schlüssel hinterlegt und (bei automatischen Läufen) Kundenabgleich nicht aus.</param>
/// <param name="Imported">Neue Kontakte aus Lexware Office, die als Kunden angelegt und verknüpft wurden.</param>
/// <param name="Duplicates">Neue Kontakte mit möglicher Dublette in EstrichONE: nicht übernommen, Entscheidung in „Kunden aus Lexware übernehmen“.</param>
/// <param name="Checked">Verknüpfte Kunden, die mit Lexware Office verglichen wurden.</param>
/// <param name="Failed">Kunden, bei denen der Abgleich fehlschlug; der nächste Lauf versucht es erneut.</param>
/// <param name="CreatedInLexware">Neue Kunden aus EstrichONE, die in Lexware Office angelegt wurden.</param>
/// <param name="Error">Lexware Office war nicht erreichbar oder hat abgelehnt; der Lauf wurde abgebrochen.</param>
/// <param name="FromLexware">Kunden, bei denen Werte aus Lexware Office übernommen wurden.</param>
/// <param name="ToLexware">Kunden, deren Werte nach Lexware Office übertragen wurden.</param>
public sealed record LexwareCustomerSyncResult(bool Active, int Imported, int Duplicates, int Checked, int Failed, int CreatedInLexware, string? Error,
    int FromLexware = 0, int ToLexware = 0, int Removed = 0, int Kept = 0, int Blocked = 0);

/// <summary>Stand des Kundenabgleichs für die Einstellungen.</summary>
/// <param name="Mode">Grundeinstellung: <c>off</c>, <c>interval</c> (alle 2 Stunden) oder <c>immediate</c> (sofort bei Änderungen).</param>
/// <param name="Running">Ein Abgleich läuft gerade.</param>
/// <param name="LastAt">Ende des letzten vollständigen Abgleichs.</param>
/// <param name="LastResult">Ergebnis als Satz, z. B. „3 Kunden übernommen, 2 Kunden aktualisiert“.</param>
/// <param name="LastError">Fehler des letzten Laufs; der nächste Lauf versucht es erneut.</param>
/// <param name="ContactsAt">Stand der lokalen Kontaktliste aus Lexware Office.</param>
/// <param name="ContactsCount">Kontakte in der lokalen Kontaktliste.</param>
/// <param name="NextAt">Nächster geplanter vollständiger Abgleich (ohne Angabe: keiner geplant).</param>
public sealed record LexwareCustomerSyncStatus(LexwareCustomerSync Mode, bool ImportNewContacts, bool Running, DateTimeOffset? LastAt, string? LastResult,
    string? LastError, DateTimeOffset? ContactsAt, int ContactsCount, DateTimeOffset? NextAt);

/// <summary>
/// Vollständiger Kundenabgleich mit Lexware Office: Kontaktliste neu laden (und lokal ablegen), neue Kontakte als Kunden
/// übernehmen (nur ohne mögliche Dublette und nur mit „Neue Kontakte übernehmen“), verknüpfte Kunden in beide Richtungen
/// abgleichen (Dreiwege-Abgleich je Feld, <see cref="LexwareChangeSyncService"/>) und neue Kunden aus EstrichONE in
/// Lexware Office anlegen (<see cref="LexwareAutoCreateService"/>). In Lexware Office wird nie ein Kontakt gelöscht oder
/// archiviert; in Lexware Office gelöschte Kunden ohne Bauakte entfernt der Abgleich in EstrichONE.
/// </summary>
public sealed class LexwareCustomerSyncService(
    LexwareService lexware, LexwareCustomerImport import, LexwareChangeSyncService changes, LexwareAutoCreateService autoCreate, IAuditLog audit,
    ISystemSettings system, ILogger<LexwareCustomerSyncService> logger)
{
    /// <param name="nightly">
    /// Nächtlicher Abgleich: läuft unabhängig von der Grundeinstellung, vergleicht jede Verknüpfung und übernimmt bei
    /// Unterschieden immer den Wert aus Lexware Office (<see cref="LexwareChangeSyncService.RunAsync"/> mit reconcile).
    /// </param>
    public async Task<LexwareCustomerSyncResult> RunAsync(bool manual, Guid? actor, CancellationToken cancellationToken, bool nightly = false)
    {
        var db = lexware.Db;
        var row = await lexware.SettingsAsync(cancellationToken);
        if (!(await system.GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.Lexware) || !row.Configured
            || (!manual && !nightly && row.CustomerSync == LexwareCustomerSync.Off) || (nightly && !row.NightlyReconcile))
        {
            return new LexwareCustomerSyncResult(false, 0, 0, 0, 0, 0, null);
        }

        var imported = 0;
        var duplicates = 0;
        var failed = 0;
        string? error = null;
        LexwareChangeSyncRun? run = null;
        var created = 0;
        try
        {
            // Frisch aus Lexware Office (seitenweise, Ratenbegrenzung im Client); schreibt die lokale Kontaktliste neu.
            var (remote, _) = await lexware.ContactsAsync(row, refresh: true, cancellationToken);
            if (row.ImportNewContacts)
            {
                (imported, duplicates, failed) = await ImportNewAsync(remote, actor, cancellationToken);
            }

            run = await changes.RunAsync(full: true, cancellationToken, reload: false, reconcile: nightly);
            error = run.Error;
            if (!nightly || row.CustomerSync != LexwareCustomerSync.Off)
            {
                created = await autoCreate.RunAsync(cancellationToken);
            }
        }
        catch (LexwareException exception)
        {
            logger.LogWarning("Lexware-Kundenabgleich abgebrochen: {Code}", exception.Code);
            error = exception.Message;
        }

        var result = new LexwareCustomerSyncResult(true, imported, duplicates, run?.Checked ?? 0, failed + (run?.Failed ?? 0), created, error,
            run?.FromLexware ?? 0, run?.ToLexware ?? 0, run?.Removed ?? 0, run?.Kept ?? 0, run?.Blocked ?? 0);
        var now = lexware.Clock.GetUtcNow();
        var text = ResultText(result);
        var cut = error is { Length: > 2000 } ? error[..2000] : error;
        await db.Set<LexwareSettingsRow>().ExecuteUpdateAsync(s => s.SetProperty(r => r.LastCustomerSyncAt, now)
            .SetProperty(r => r.LastCustomerSyncResult, text).SetProperty(r => r.LastCustomerSyncError, cut), cancellationToken);
        if (nightly)
        {
            var nightlyText = NightlyText(result);
            await db.Set<LexwareSettingsRow>().ExecuteUpdateAsync(s => s.SetProperty(r => r.LastNightlyAt, now)
                .SetProperty(r => r.LastNightlyResult, nightlyText).SetProperty(r => r.LastNightlyError, cut), cancellationToken);
            // Zusammenfassung jedes nächtlichen Laufs im Protokoll (Einzelheiten je Kunde: lexware.contact_synced).
            audit.Record("lexware.customers_reconciled", actor, "settings", "lexware", new Dictionary<string, string?>
            {
                ["trigger"] = "nightly", ["rule"] = "Lexware Office hat Vorrang", ["checked"] = Text(result.Checked),
                ["fromLexware"] = Text(result.FromLexware), ["toLexware"] = Text(result.ToLexware), ["imported"] = Text(result.Imported),
                ["duplicates"] = Text(result.Duplicates), ["failed"] = Text(result.Failed), ["createdInLexware"] = Text(result.CreatedInLexware),
                ["removed"] = Text(result.Removed), ["keptWithBauakten"] = Text(result.Kept), ["removalsBlocked"] = Text(result.Blocked),
                ["summary"] = nightlyText, ["error"] = cut,
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        else if (manual || result.Imported > 0 || result.CreatedInLexware > 0 || result.Failed > 0 || error is not null)
        {
            audit.Record("lexware.customers_synced", actor, "settings", "lexware", new Dictionary<string, string?>
            {
                ["trigger"] = manual ? "manual" : "automatic", ["imported"] = Text(result.Imported), ["duplicates"] = Text(result.Duplicates),
                ["checked"] = Text(result.Checked), ["failed"] = Text(result.Failed), ["createdInLexware"] = Text(result.CreatedInLexware), ["error"] = cut,
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Neue Kontakte übernehmen. Idempotent über die Kennung des Lexware-Kontakts: Verknüpfte Kontakte werden übersprungen.
    /// Gibt es einen ähnlichen Kunden in EstrichONE, wird nichts angelegt und nichts automatisch verknüpft.
    /// </summary>
    private async Task<(int Imported, int Duplicates, int Failed)> ImportNewAsync(IReadOnlyList<LexwareContact> remote, Guid? actor,
        CancellationToken cancellationToken)
    {
        var db = lexware.Db;
        var (customers, links) = await LexwareCustomerImport.CustomersAsync(db, cancellationToken);
        var linked = links.Values.ToHashSet(StringComparer.Ordinal);
        int imported = 0, duplicates = 0, failed = 0;
        foreach (var contact in remote.Where(c => c.IsCustomer && !c.Archived && !linked.Contains(c.Id)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (LexwareCustomerImport.Candidates(contact, customers, links, 1).Count > 0)
            {
                duplicates++;
                continue;
            }

            try
            {
                if (await db.Set<LexwareContactLink>().AnyAsync(l => l.LexwareContactId == contact.Id, cancellationToken))
                {
                    continue; // inzwischen anderweitig übernommen (Sammelübernahme)
                }

                var customer = await import.CreateAsync(contact, actor ?? Guid.Empty, 0, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                links[customer.Id] = contact.Id;
                imported++;
            }
            catch (Exception exception) when (exception is DbUpdateException or LexwareException or NumberRangeExhaustedException)
            {
                failed++;
                db.ChangeTracker.Clear();
                if (exception is NumberRangeExhaustedException)
                {
                    throw new LexwareException("NUMBERS_EXHAUSTED", exception.Message);
                }
            }
        }

        return (imported, duplicates, failed);
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Ergebnis des nächtlichen Abgleichs als Satz, z. B. „120 Kunden geprüft, 3 aus Lexware Office aktualisiert“.</summary>
    public static string NightlyText(LexwareCustomerSyncResult r)
    {
        static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
        var parts = new List<string>
        {
            Count(r.Checked, "Kunde", "Kunden") + " geprüft",
            Count(r.FromLexware, "Kunde", "Kunden") + " aus Lexware Office aktualisiert",
        };
        if (r.ToLexware > 0)
        {
            parts.Add(Count(r.ToLexware, "Kunde", "Kunden") + " nach Lexware Office übertragen");
        }

        if (r.Imported > 0)
        {
            parts.Add(Count(r.Imported, "Kunde", "Kunden") + " übernommen");
        }

        if (r.Removed > 0)
        {
            parts.Add(Count(r.Removed, "Kunde", "Kunden") + " entfernt (in Lexware Office gelöscht)");
        }

        if (r.Kept > 0)
        {
            parts.Add(Count(r.Kept, "Kunde", "Kunden") + " mit Bauakten erhalten (in Lexware gelöscht)");
        }

        if (r.Blocked > 0)
        {
            parts.Add($"Löschungen wegen der Sicherheitsgrenze angehalten ({r.Blocked})");
        }

        if (r.Failed > 0)
        {
            parts.Add(Count(r.Failed, "Fehler", "Fehler"));
        }

        return string.Join(", ", parts);
    }

    /// <summary>Ergebnis als Satz für die Einstellungen.</summary>
    public static string ResultText(LexwareCustomerSyncResult r)
    {
        static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
        var parts = new List<string>
        {
            Count(r.Imported, "Kunde", "Kunden") + " übernommen",
            Count(r.Checked, "Kunde", "Kunden") + " aktualisiert",
        };
        if (r.CreatedInLexware > 0)
        {
            parts.Add(Count(r.CreatedInLexware, "Kunde", "Kunden") + " in Lexware Office angelegt");
        }

        if (r.Duplicates > 0)
        {
            parts.Add(Count(r.Duplicates, "mögliche Dublette", "mögliche Dubletten") + " offen");
        }

        if (r.Failed > 0)
        {
            parts.Add(Count(r.Failed, "Fehler", "Fehler"));
        }

        return string.Join(", ", parts);
    }
}

/// <summary>
/// Steuerung des Kundenabgleichs je Server: höchstens ein vollständiger Abgleich zugleich, „Jetzt abgleichen“ im
/// Hintergrund und das Signal „Kunde geändert“, das den Hintergrunddienst bei „Sofort bei Änderungen“ sofort weckt.
/// </summary>
public sealed class LexwareCustomerSyncRunner(IServiceScopeFactory scopes, IHostApplicationLifetime lifetime, LexwareWake wake,
    ILogger<LexwareCustomerSyncRunner> logger) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool Running => _gate.CurrentCount == 0;

    /// <summary>Vollständiger Abgleich; <c>null</c>, wenn bereits einer läuft. <paramref name="nightly"/>: nächtlicher Abgleich mit Vorrang für Lexware Office.</summary>
    public async Task<LexwareCustomerSyncResult?> RunAsync(bool manual, Guid? actor, CancellationToken cancellationToken, bool nightly = false)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
        {
            return null;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<LexwareCustomerSyncService>().RunAsync(manual, actor, cancellationToken, nightly);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>„Jetzt abgleichen“: startet im Hintergrund; <c>false</c>, wenn bereits ein Abgleich läuft.</summary>
    public bool TryStart(Guid? actor)
    {
        if (Running)
        {
            return false;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await RunAsync(true, actor, lifetime.ApplicationStopping);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Lexware-Kundenabgleich fehlgeschlagen");
            }
        });
        return true;
    }

    /// <summary>Ein Kunde wurde in EstrichONE angelegt oder geändert.</summary>
    public void Signal() => wake.Signal();

    /// <summary>Wartet bis zum nächsten Abstand oder bis ein Kunde oder Material geändert wurde (dann <c>true</c>).</summary>
    public Task<bool> WaitAsync(TimeSpan interval, CancellationToken cancellationToken) => wake.WaitAsync(interval, cancellationToken);

    public void Dispose() => _gate.Dispose();
}

/// <summary>Weckt den Hintergrunddienst, sobald ein Kunde oder ein Material gespeichert wurde.</summary>
public sealed class LexwareWake : IDisposable
{
    private readonly SemaphoreSlim _wake = new(0, 1);

    public void Signal()
    {
        if (_wake.CurrentCount == 0)
        {
            try
            {
                _wake.Release();
            }
            catch (SemaphoreFullException)
            {
                // bereits signalisiert
            }
        }
    }

    public Task<bool> WaitAsync(TimeSpan interval, CancellationToken cancellationToken) => _wake.WaitAsync(interval, cancellationToken);

    public void Dispose() => _wake.Dispose();
}

/// <summary>Meldet gespeicherte Änderungen an Kunden an den Kundenabgleich (für „Sofort bei Änderungen“).</summary>
internal sealed class LexwareCustomerChangeInterceptor(LexwareCustomerSyncRunner runner) : SaveChangesInterceptor
{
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

    private void Inspect(DbContext? context)
    {
        if (context is not null && context.ChangeTracker.Entries<Contact>().Any(e => e.State is EntityState.Added or EntityState.Modified))
        {
            runner.Signal();
        }
    }
}

/// <summary>Zeitplan des nächtlichen Kundenabgleichs: einmal je Nacht zur eingestellten Uhrzeit (Ortszeit Europe/Berlin).</summary>
public static class LexwareNightly
{
    /// <summary>Nach der geplanten Zeit wird der Lauf höchstens so lange nachgeholt (z. B. nach einem Neustart), nie tagsüber.</summary>
    public static readonly TimeSpan CatchUp = TimeSpan.FromHours(3);

    public static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <summary>Letzter geplanter Zeitpunkt bis einschließlich <paramref name="now"/>.</summary>
    public static DateTimeOffset Previous(DateTimeOffset now, TimeOnly at)
    {
        var local = TimeZoneInfo.ConvertTime(now, Berlin);
        var day = DateOnly.FromDateTime(local.DateTime);
        var today = At(day, at);
        return today <= now ? today : At(day.AddDays(-1), at);
    }

    /// <summary>Nächster geplanter Zeitpunkt nach <paramref name="now"/>.</summary>
    public static DateTimeOffset Next(DateTimeOffset now, TimeOnly at)
    {
        var local = TimeZoneInfo.ConvertTime(now, Berlin);
        var day = DateOnly.FromDateTime(local.DateTime);
        var today = At(day, at);
        return today > now ? today : At(day.AddDays(1), at);
    }

    /// <summary>Fällig: Der letzte geplante Zeitpunkt liegt höchstens <see cref="CatchUp"/> zurück und lief noch nicht.</summary>
    public static bool Due(DateTimeOffset now, TimeOnly at, DateTimeOffset? last)
    {
        var previous = Previous(now, at);
        return now - previous < CatchUp && (last is null || last < previous);
    }

    private static DateTimeOffset At(DateOnly day, TimeOnly at)
    {
        var local = day.ToDateTime(at, DateTimeKind.Unspecified);
        if (Berlin.IsInvalidTime(local))
        {
            local = local.AddHours(1); // Zeitumstellung im Frühjahr: die Stunde gibt es nicht
        }

        return new DateTimeOffset(local, Berlin.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Uhrzeit aus „HH:mm“ lesen.</summary>
    public static bool TryParse(string? text, out TimeOnly at) =>
        TimeOnly.TryParseExact(text?.Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out at);

    public static string Format(TimeOnly at) => at.ToString("HH:mm", CultureInfo.InvariantCulture);
}

using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EstrichOne.Api.Modules.Lexware;

/// <summary>Ergebnis eines Laufs des Änderungsabgleichs.</summary>
/// <param name="Active">Modul eingeschaltet, Schlüssel hinterlegt und Änderungsabgleich nicht aus.</param>
/// <param name="Checked">Verknüpfungen, die verglichen wurden.</param>
/// <param name="Error">Lexware Office war nicht erreichbar oder hat den Zugriff abgelehnt; der Lauf wurde abgebrochen.</param>
/// <param name="FromLexware">Kunden, bei denen Werte aus Lexware Office übernommen wurden.</param>
/// <param name="ToLexware">Kunden, deren Werte nach Lexware Office übertragen wurden.</param>
/// <param name="Removed">In Lexware Office gelöschte oder archivierte Kontakte, deren Kunden ohne Bauakte gelöscht oder archiviert wurden.</param>
/// <param name="Kept">Kontakte, die in Lexware Office fehlen, deren Kunden wegen Bauakten erhalten bleiben (Markierung „In Lexware gelöscht“).</param>
/// <param name="Blocked">Löschungen, die die Sicherheitsgrenze aufgehalten hat (0 = keine).</param>
public sealed record LexwareChangeSyncRun(bool Active, bool Full, int Checked, int Failed, string? Error, int FromLexware = 0, int ToLexware = 0,
    int Removed = 0, int Kept = 0, int Blocked = 0);

/// <summary>Ergebnis der Übernahme von Löschungen aus Lexware Office in einem Lauf.</summary>
public sealed record LexwareRemovalOutcome(int Deleted, int Archived, int Kept, int Blocked)
{
    public static readonly LexwareRemovalOutcome None = new(0, 0, 0, 0);
}

/// <summary>Was der Abgleich eines Kunden geändert hat.</summary>
public sealed record LexwareCustomerOutcome(bool FromLexware, bool ToLexware);

/// <summary>
/// Änderungsabgleich verknüpfter Kunden mit Lexware Office: Dreiwege-Abgleich je Feld gegen den zuletzt abgeglichenen
/// Stand (<see cref="LexwareContactSync"/>). Abgeglichen werden nur Kunden mit Verknüpfung und eingeschaltetem „Mit
/// Lexware Office abgleichen“, die weder archiviert noch anonymisiert sind. In Lexware Office wird dabei ausschließlich
/// der Kontakt geändert (<c>PUT /v1/contacts/{id}</c>), nie angelegt, archiviert oder gelöscht. Löschungen gehen nur in
/// eine Richtung: Ist der Kontakt in Lexware Office gelöscht (404 beim Einzelabruf) oder archiviert, wird der Kunde ohne
/// Bauakte in EstrichONE gelöscht bzw. archiviert (<see cref="ICustomerRemoval"/>), mit Sicherheitsgrenze je Lauf.
/// </summary>
public sealed class LexwareChangeSyncService(
    LexwareService lexware, IAuditLog audit, ISystemSettings system, IServiceScopeFactory scopes, ILogger<LexwareChangeSyncService> logger)
{
    /// <summary>Höchstens so viele Kunden darf ein Lauf wegen Löschungen in Lexware Office entfernen.</summary>
    internal const int MaxRemovals = 20;

    /// <summary>
    /// Sicherheitsgrenze: mehr als <see cref="MaxRemovals"/> Kunden oder mehr als 10 Prozent der abgeglichenen Kunden. Die
    /// Prozentgrenze greift ab drei Kunden, damit kleine Bestände einzelne Löschungen übernehmen können.
    /// </summary>
    internal static bool TooManyRemovals(int removals, int total) => removals > MaxRemovals || (removals >= 3 && removals * 10 > total);

    internal const string RemovalReason = "Kontakt in Lexware Office gelöscht oder archiviert";

    /// <summary>Gelöschte Kontakte, deren Bezüge schon geprüft wurden (der kurze Lauf prüft nur neu hinzugekommene).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> Evaluated = new();

    /// <summary>Verknüpfungen, die ein Lauf ohne Kontaktliste höchstens einzeln abruft; darüber wird die Liste gelesen.</summary>
    private const int SingleLimit = 25;

    /// <summary>Fehler, die nicht an einem einzelnen Kontakt liegen: Der Lauf wird abgebrochen und später wiederholt.</summary>
    internal static bool Global(LexwareException exception) => exception.Code is "OFFLINE" or "TIMEOUT" or "UNAVAILABLE" or "RATE_LIMITED" or "UNAUTHORIZED"
        or "NO_API_ACCESS" or "KEY_UNREADABLE" or "NOT_CONFIGURED" or "INVALID_BASE_URL";

    public static bool Eligible(Contact contact) => contact.LexwareSync && contact.ArchivedAt is null && contact.AnonymizedAt is null && contact.DeletedAt is null;

    /// <summary>
    /// Einen verknüpften Kunden abgleichen. <paramref name="known"/> ist der Stand aus der Kontaktliste; geschrieben wird
    /// in Lexware Office aber immer erst nach frischem Lesen. <paramref name="choices"/> sind Entscheidungen des Nutzers
    /// zu Abweichungen (Feld auf <c>estrichOne</c> oder <c>lexware</c>).
    /// </summary>
    /// <param name="reconcile">Nächtlicher Abgleich: Lexware Office hat immer Vorrang (<see cref="LexwareContactSync.Merge"/>).</param>
    public async Task<LexwareCustomerOutcome> SyncAsync(LexwareSettingsRow row, LexwareContactLink link, Contact contact, LexwareContact? known, Guid? actor,
        IReadOnlyDictionary<string, string>? choices, CancellationToken cancellationToken, bool reconcile = false)
    {
        var db = lexware.Db;
        var connection = lexware.Connection(row);
        var baseline = LexwareContactSync.Baseline(link.SyncedFields);
        LexwareMergeResult? merge = null;
        IReadOnlyList<LexwareContactChange> Decide(LexwareContact current)
        {
            if (current.Archived)
            {
                merge = null;
                return [];
            }

            var local = LexwareContactSync.Local(contact, current.IsCompany);
            var theirs = LexwareContactSync.Remote(current, local, baseline);
            merge = LexwareContactSync.Merge(baseline, local, theirs, row.ChangeSync, choices, row.ConflictRule, reconcile);
            return merge.ToLexware.Select(c => new LexwareContactChange(c.Key, c.Value, theirs.GetValueOrDefault(c.Key))).ToList();
        }

        LexwareContact remote;
        var written = false;
        if (known is not null && Decide(known).Count == 0)
        {
            remote = known;
        }
        else
        {
            try
            {
                var update = await lexware.Client.UpdateContactAsync(connection, link.LexwareContactId, Decide, cancellationToken);
                remote = update.Contact;
                written = update.Written;
            }
            catch (LexwareException exception) when (exception.Code == "NOT_FOUND")
            {
                Settle(link, contact, LexwareContactLink.RemoteMissing);
                await db.SaveChangesAsync(cancellationToken);
                return new LexwareCustomerOutcome(false, false);
            }
        }

        if (remote.Archived || merge is null)
        {
            link.LexwareVersion = remote.Version;
            link.LexwareUpdatedAt = remote.UpdatedAt;
            Settle(link, contact, LexwareContactLink.RemoteArchived);
            await db.SaveChangesAsync(cancellationToken);
            return new LexwareCustomerOutcome(false, false);
        }

        LexwareContactSync.ApplyToCustomer(contact, merge.ToEstrichOne);
        link.SyncedFields = LexwareContactSync.Serialize(merge.Baseline);
        link.Deviations = LexwareContactSync.Serialize(merge.Deviations);
        link.DeviationCount = merge.Deviations.Count;
        link.LexwareVersion = remote.Version;
        link.LexwareUpdatedAt = remote.UpdatedAt;
        link.LexwareName = LexwareService.Cut(remote.Name, LexwareContactLink.MaxName) ?? link.LexwareName;
        link.LexwareNumber = LexwareService.Cut(remote.CustomerNumber, 50) ?? link.LexwareNumber;
        link.SyncedAt = lexware.Clock.GetUtcNow();
        Settle(link, contact, null);
        if (contact.LexwareGoneAt is not null)
        {
            contact.MarkLexwareGone(null); // Der Kontakt ist in Lexware Office wieder da.
        }

        if (written)
        {
            Audit(contact, actor, "EstrichONE nach Lexware Office", merge.ToLexware.Keys);
        }

        if (merge.ToEstrichOne.Count > 0)
        {
            Audit(contact, actor, "Lexware Office nach EstrichONE", merge.ToEstrichOne.Keys);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (link.LocalVersion != contact.Version)
        {
            // Die Übernahme aus Lexware Office hat die Version des Kunden erhöht; das ist keine neue Änderung in EstrichONE.
            link.LocalVersion = contact.Version;
            await db.SaveChangesAsync(cancellationToken);
        }

        return new LexwareCustomerOutcome(merge.ToEstrichOne.Count > 0, written);
    }

    private static void Settle(LexwareContactLink link, Contact contact, string? remoteState)
    {
        link.RemoteState = remoteState;
        link.LocalVersion = contact.Version;
        link.SyncError = null;
        link.SyncAttempts = 0;
        link.NextSyncAt = null;
        if (remoteState is not null)
        {
            link.Deviations = null;
            link.DeviationCount = 0;
        }
    }

    private void Audit(Contact contact, Guid? actor, string direction, IEnumerable<string> fields) =>
        audit.Record("lexware.contact_synced", actor, "contact", contact.Id.ToString(), new Dictionary<string, string?>
        {
            ["name"] = contact.Name, ["direction"] = direction, ["fields"] = string.Join(", ", fields.Select(LexwareSyncFields.Label)),
            ["auto"] = actor is null ? "true" : null,
        });

    /// <summary>
    /// Kunde mit seiner Verknüpfung laden und abgleichen (ein Abgleich zur selben Zeit je Server). Liefert <c>false</c>,
    /// wenn es nichts abzugleichen gibt (nicht verknüpft, Abgleich aus, archiviert).
    /// </summary>
    public async Task<LexwareCustomerOutcome?> SyncCustomerAsync(Guid contactId, LexwareContact? known, Guid? actor, IReadOnlyDictionary<string, string>? choices,
        CancellationToken cancellationToken, bool reconcile = false)
    {
        var gate = lexware.SyncGate;
        await gate.WaitAsync(cancellationToken);
        try
        {
            var db = lexware.Db;
            var row = await lexware.SettingsAsync(cancellationToken);
            if ((row.ChangeSync == LexwareChangeSync.Off && !reconcile)
                || await db.Set<LexwareContactLink>().SingleOrDefaultAsync(l => l.ContactId == contactId, cancellationToken) is not { } link
                || await db.Set<Contact>().SingleOrDefaultAsync(c => c.Id == contactId, cancellationToken) is not { } contact || !Eligible(contact))
            {
                return null;
            }

            return await SyncAsync(row, link, contact, known, actor, choices, cancellationToken, reconcile);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Ein Lauf des Änderungsabgleichs. Ohne <paramref name="full"/> nur Kunden, die in EstrichONE seit dem letzten
    /// Abgleich geändert wurden (einzeln gegen Lexware Office). Mit <paramref name="full"/> wird die Kontaktliste aus
    /// Lexware Office gelesen und jede Verknüpfung verglichen, deren Kontakt dort eine andere Version hat.
    /// </summary>
    /// <param name="reload">Kontaktliste für den vollständigen Lauf neu aus Lexware Office lesen (sonst gilt der kurze Cache).</param>
    /// <param name="reconcile">
    /// Nächtlicher Abgleich: vollständig, jede Verknüpfung (auch mit offenen Abweichungen) wird verglichen, und Lexware Office
    /// hat immer Vorrang; läuft auch, wenn der Änderungsabgleich aus ist.
    /// </param>
    public async Task<LexwareChangeSyncRun> RunAsync(bool full, CancellationToken cancellationToken, bool reload = false, bool reconcile = false)
    {
        var db = lexware.Db;
        var row = await lexware.SettingsAsync(cancellationToken);
        full = full || reconcile;
        if (!(await system.GetAsync(cancellationToken)).Modules.IsEnabled(AppModules.Lexware) || !row.Configured
            || (row.ChangeSync == LexwareChangeSync.Off && !reconcile))
        {
            return new LexwareChangeSyncRun(false, full, 0, 0, null);
        }

        var now = lexware.Clock.GetUtcNow();
        var links = await db.Set<LexwareContactLink>().AsNoTracking()
            .Join(db.Set<Contact>().AsNoTracking(), l => l.ContactId, c => c.Id, (l, c) => new
            {
                l.ContactId, l.LexwareContactId, l.LexwareVersion, l.LocalVersion, l.NextSyncAt, l.RemoteState, HasBaseline = l.SyncedFields != null,
                Version = c.Version, Eligible = c.LexwareSync && c.ArchivedAt == null && c.AnonymizedAt == null,
            }).ToListAsync(cancellationToken);

        // Solange der Abgleich für einen Kunden ruht (Schalter aus, archiviert), gilt kein abgeglichener Stand mehr: Beim
        // Wiedereinschalten werden vorhandene Unterschiede als Abweichungen gezeigt und nicht still übernommen.
        var resting = links.Where(l => !l.Eligible && (l.HasBaseline || l.LocalVersion != null)).Select(l => l.ContactId).ToList();
        if (resting.Count > 0)
        {
            await ForgetAsync(db.Set<LexwareContactLink>().Where(l => resting.Contains(l.ContactId)), cancellationToken);
        }

        var due = links.Where(l => l.Eligible && (reconcile || l.NextSyncAt is null || l.NextSyncAt <= now)).ToList();
        var changed = due.Where(l => l.LocalVersion != l.Version).ToList();
        full = full || changed.Count > SingleLimit;
        var work = new List<(Guid ContactId, LexwareContact? Known)>();
        try
        {
            if (!full)
            {
                work.AddRange(changed.Select(l => (l.ContactId, (LexwareContact?)null)));
            }
            else
            {
                var (contacts, _) = await lexware.ContactsAsync(row, reload, cancellationToken);
                var byId = contacts.ToDictionary(c => c.Id, StringComparer.Ordinal);
                foreach (var l in due)
                {
                    var known = byId.GetValueOrDefault(l.LexwareContactId);
                    if (known is null && l.RemoteState == LexwareContactLink.RemoteMissing && !reconcile)
                    {
                        // Schon als gelöscht festgestellt (404) und weiter nicht in der Liste: kein erneuter Einzelabruf bei
                        // jedem Lauf (bei vielen gelöschten Kontakten sonst hunderte Abrufe); der nächtliche Abgleich prüft neu.
                        continue;
                    }

                    if (reconcile || known is null || known.Version is null || known.Version != l.LexwareVersion || l.LocalVersion != l.Version || !l.HasBaseline
                        || l.RemoteState is not null)
                    {
                        work.Add((l.ContactId, known));
                    }
                }
            }

            int failed = 0, fromLexware = 0, toLexware = 0;
            foreach (var (contactId, known) in work)
            {
                using var scope = scopes.CreateScope();
                var worker = scope.ServiceProvider.GetRequiredService<LexwareChangeSyncService>();
                try
                {
                    if (await worker.SyncCustomerAsync(contactId, known, null, null, cancellationToken, reconcile) is { } outcome)
                    {
                        fromLexware += outcome.FromLexware ? 1 : 0;
                        toLexware += outcome.ToLexware ? 1 : 0;
                    }
                }
                catch (LexwareException exception) when (!Global(exception))
                {
                    failed++;
                    await FailAsync(contactId, exception.Message, cancellationToken);
                }
                catch (DbUpdateConcurrencyException)
                {
                    failed++; // Der Kunde wurde gerade bearbeitet; der nächste Lauf gleicht ihn ab.
                }
            }

            if (full)
            {
                await db.Set<LexwareSettingsRow>().ExecuteUpdateAsync(s => s.SetProperty(r => r.LastChangeSyncAt, now)
                    .SetProperty(r => r.LastChangeSyncError, (string?)null), cancellationToken);
            }

            var removal = await RemoveGoneAsync(links.Count(l => l.Eligible), now, onlyNew: !full, cancellationToken);
            return new LexwareChangeSyncRun(true, full, work.Count, failed, null, fromLexware, toLexware, removal.Deleted + removal.Archived, removal.Kept,
                removal.Blocked);
        }
        catch (LexwareException exception)
        {
            logger.LogWarning("Lexware-Änderungsabgleich abgebrochen: {Code}", exception.Code);
            var message = exception.Message.Length > 2000 ? exception.Message[..2000] : exception.Message;
            await db.Set<LexwareSettingsRow>().ExecuteUpdateAsync(s => s.SetProperty(r => r.LastChangeSyncError, message), cancellationToken);
            return new LexwareChangeSyncRun(true, full, work.Count, 0, exception.Message);
        }
    }

    /// <summary>
    /// Löschungen aus Lexware Office übernehmen. Grundlage ist nur der festgestellte Zustand der Verknüpfung (404 beim
    /// Einzelabruf oder archiviert), nie eine fehlende Zeile in der Kontaktliste. Kunden mit Bauakten bleiben und bekommen
    /// die Markierung „In Lexware gelöscht“; würden zu viele entfernt (<see cref="TooManyRemovals"/>), wird nichts entfernt.
    /// </summary>
    /// <param name="onlyNew">
    /// Kurzer Lauf (alle 30 Sekunden): nur, wenn ein Kontakt neu als gelöscht festgestellt wurde (noch nicht markiert und
    /// seit dem letzten Lauf nicht geprüft). Bereits markierte oder angehaltene Löschungen prüft erst der vollständige Lauf
    /// erneut, denn die Prüfung der Bezüge kostet je Kontakt mehrere Abfragen.
    /// </param>
    private async Task<LexwareRemovalOutcome> RemoveGoneAsync(int total, DateTimeOffset now, bool onlyNew, CancellationToken cancellationToken)
    {
        var db = lexware.Db;
        var gone = await db.Set<LexwareContactLink>().AsNoTracking().Where(l => l.RemoteState != null)
            .Join(db.Set<Contact>().AsNoTracking().Where(c => c.LexwareSync && c.ArchivedAt == null && c.AnonymizedAt == null && c.DeletedAt == null),
                l => l.ContactId, c => c.Id, (l, c) => new { l.ContactId, l.RemoteState, l.LexwareName, c.Name, c.LexwareGoneAt })
            .ToListAsync(cancellationToken);
        // Wieder vorhandene Kontakte vergessen: Fehlen sie später erneut, gelten sie wieder als neu.
        var current = gone.Select(g => g.ContactId).ToHashSet();
        foreach (var id in Evaluated.Keys.Where(id => !current.Contains(id)).ToList())
        {
            Evaluated.TryRemove(id, out _);
        }

        if (onlyNew && !gone.Any(g => g.LexwareGoneAt is null && !Evaluated.ContainsKey(g.ContactId)))
        {
            return LexwareRemovalOutcome.None;
        }

        foreach (var id in current)
        {
            Evaluated[id] = 0;
        }

        if (gone.Count == 0)
        {
            await ClearBlockedAsync(cancellationToken);
            return LexwareRemovalOutcome.None;
        }

        using var scope = scopes.CreateScope();
        var removal = scope.ServiceProvider.GetRequiredService<ICustomerRemoval>();
        var plan = new List<(Guid ContactId, string Name, string? State, bool Marked, CustomerRemovalResult Check)>();
        foreach (var g in gone)
        {
            plan.Add((g.ContactId, g.Name, g.RemoteState, g.LexwareGoneAt is not null, await removal.CheckAsync(g.ContactId, cancellationToken)));
        }

        var kept = plan.Where(p => p.Check.Action == CustomerRemovalAction.Kept).ToList();
        var newlyKept = kept.Where(p => !p.Marked).Select(p => p.ContactId).ToList();
        if (newlyKept.Count > 0)
        {
            foreach (var contact in await db.Set<Contact>().Where(c => newlyKept.Contains(c.Id)).ToListAsync(cancellationToken))
            {
                contact.MarkLexwareGone(now);
                var item = kept.First(p => p.ContactId == contact.Id);
                audit.Record("lexware.contact_gone_kept", null, "contact", contact.Id.ToString(), new Dictionary<string, string?>
                {
                    ["name"] = contact.Name, ["remoteState"] = item.State, ["bauakten"] = item.Check.Bauakten.ToString(System.Globalization.CultureInfo.InvariantCulture),
                });
            }

            await db.SaveChangesAsync(cancellationToken);
            // Die Markierung erhöht die Version des Kunden; das ist keine Änderung, die nach Lexware Office gehört.
            await db.Set<LexwareContactLink>().Where(l => newlyKept.Contains(l.ContactId))
                .Join(db.Set<Contact>(), l => l.ContactId, c => c.Id, (l, c) => new { l, c.Version })
                .ForEachAsync(x => x.l.LocalVersion = x.Version, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        var removable = plan.Where(p => p.Check.Action is CustomerRemovalAction.Deleted or CustomerRemovalAction.Archived).ToList();
        if (removable.Count == 0)
        {
            await ClearBlockedAsync(cancellationToken);
            return new LexwareRemovalOutcome(0, 0, kept.Count, 0);
        }

        if (TooManyRemovals(removable.Count, total))
        {
            var message = $"{removable.Count} Kunden wären gelöscht oder archiviert worden (von {total} abgeglichenen). Das ist mehr als die "
                + $"Sicherheitsgrenze ({MaxRemovals} Kunden oder 10 Prozent), daher wurde nichts gelöscht. Bitte prüfen Sie Lexware Office.";
            logger.LogWarning("Lexware: Übernahme von {Count} Löschungen wegen der Sicherheitsgrenze abgebrochen", removable.Count);
            var first = await db.Set<LexwareSettingsRow>().AsNoTracking().Select(r => r.DeletionsBlockedAt).FirstOrDefaultAsync(cancellationToken) is null;
            await db.Set<LexwareSettingsRow>().ExecuteUpdateAsync(s => s.SetProperty(r => r.DeletionsBlockedAt, now)
                .SetProperty(r => r.DeletionsBlocked, message), cancellationToken);
            if (first)
            {
                audit.Record("lexware.customer_deletions_blocked", null, "lexware", "customers", new Dictionary<string, string?>
                {
                    ["count"] = removable.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["total"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["names"] = string.Join(", ", removable.Take(10).Select(p => p.Name)),
                });
                await db.SaveChangesAsync(cancellationToken);
            }

            return new LexwareRemovalOutcome(0, 0, kept.Count, removable.Count);
        }

        int deleted = 0, archived = 0;
        foreach (var item in removable)
        {
            using var each = scopes.CreateScope();
            var result = await each.ServiceProvider.GetRequiredService<ICustomerRemoval>().RemoveAsync(item.ContactId, null, RemovalReason, cancellationToken);
            deleted += result.Action == CustomerRemovalAction.Deleted ? 1 : 0;
            archived += result.Action == CustomerRemovalAction.Archived ? 1 : 0;
        }

        audit.Record("lexware.customers_removed", null, "lexware", "customers", new Dictionary<string, string?>
        {
            ["deleted"] = deleted.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["archived"] = archived.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["names"] = string.Join(", ", removable.Take(10).Select(p => p.Name)),
        });
        await db.SaveChangesAsync(cancellationToken);
        await ClearBlockedAsync(cancellationToken);
        return new LexwareRemovalOutcome(deleted, archived, kept.Count, 0);
    }

    private Task<int> ClearBlockedAsync(CancellationToken cancellationToken) =>
        lexware.Db.Set<LexwareSettingsRow>().Where(r => r.DeletionsBlockedAt != null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.DeletionsBlockedAt, (DateTimeOffset?)null).SetProperty(r => r.DeletionsBlocked, (string?)null),
                cancellationToken);

    /// <summary>Abgeglichenen Stand und Abweichungen verwerfen (der nächste Abgleich ist wieder ein Erstabgleich).</summary>
    public static Task ForgetAsync(IQueryable<LexwareContactLink> links, CancellationToken cancellationToken) =>
        links.ExecuteUpdateAsync(s => s.SetProperty(l => l.SyncedFields, (string?)null).SetProperty(l => l.LocalVersion, (long?)null)
            .SetProperty(l => l.LexwareVersion, (int?)null).SetProperty(l => l.Deviations, (string?)null).SetProperty(l => l.DeviationCount, 0)
            .SetProperty(l => l.SyncError, (string?)null).SetProperty(l => l.SyncAttempts, 0).SetProperty(l => l.NextSyncAt, (DateTimeOffset?)null),
            cancellationToken);

    /// <summary>Fehler an einem einzelnen Kontakt merken; der nächste Versuch folgt mit wachsendem Abstand (2, 4, 8 … höchstens 60 Minuten).</summary>
    private async Task FailAsync(Guid contactId, string message, CancellationToken cancellationToken)
    {
        var db = lexware.Db;
        var attempts = await db.Set<LexwareContactLink>().Where(l => l.ContactId == contactId).Select(l => l.SyncAttempts).FirstOrDefaultAsync(cancellationToken) + 1;
        var next = lexware.Clock.GetUtcNow() + TimeSpan.FromMinutes(Math.Min(60, Math.Pow(2, Math.Min(attempts, 6))));
        var text = message.Length > 2000 ? message[..2000] : message;
        await db.Set<LexwareContactLink>().Where(l => l.ContactId == contactId).ExecuteUpdateAsync(s => s.SetProperty(l => l.SyncError, text)
            .SetProperty(l => l.SyncAttempts, attempts).SetProperty(l => l.NextSyncAt, next), cancellationToken);
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Lexware-Änderungsabgleich für Kunde {ContactId} fehlgeschlagen (Versuch {Attempt})", contactId, attempts);
        }
    }
}

/// <summary>
/// Hintergrunddienst des Änderungsabgleichs: sieht in kurzem Abstand nach in EstrichONE geänderten, verknüpften Kunden und
/// gleicht in größerem Abstand alle Verknüpfungen gegen die Kontaktliste aus Lexware Office ab. Das Speichern eines Kunden
/// wartet nie auf Lexware Office; ist es nicht erreichbar, pausiert der Dienst und holt den Abgleich nach.
/// </summary>
internal sealed class LexwareChangeSyncJob(IServiceScopeFactory scopes, TimeProvider clock, IOptions<LexwareOptions> options, LexwareCustomerSyncRunner runner,
    LexwareMaterialSyncRunner materialRunner,
    ILogger<LexwareChangeSyncJob> logger)
    : BackgroundService
{
    private DateTimeOffset _lastFull = DateTimeOffset.MinValue;
    private DateTimeOffset _lastArticles = DateTimeOffset.MinValue;
    private DateTimeOffset _lastStatus = DateTimeOffset.MinValue;
    private DateTimeOffset _pausedUntil = DateTimeOffset.MinValue;
    private DateTimeOffset _lastMaterialFull = DateTimeOffset.MinValue;
    private DateTimeOffset _materialPausedUntil = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.BackgroundChangeSync)
        {
            return;
        }

        await Task.Delay(TimeSpan.FromSeconds(20), clock, stoppingToken).ConfigureAwait(false);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Lexware-Änderungsabgleich fehlgeschlagen");
            }

            // Nächster Lauf nach dem Abstand oder sofort, wenn ein Kunde gespeichert wurde (kurz gebündelt).
            if (await runner.WaitAsync(options.Value.ChangePollInterval, stoppingToken).ConfigureAwait(false))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), clock, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Materialabgleich: vollständig bei „Sofort“ im kurzen Abstand, bei „Alle 2 Stunden“ nach dem letzten Abgleich; bei
    /// „Sofort“ dazwischen nur die seit dem letzten Abgleich gespeicherten Materialien.
    /// </summary>
    internal async Task<LexwareMaterialSyncResult?> MaterialsOnceAsync(LexwareSettingsRow row, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (row.MaterialSync == LexwareMaterialSync.Off || !row.Configured || now < _materialPausedUntil)
        {
            return null;
        }

        var full = row.MaterialSync == LexwareMaterialSync.Immediate
            ? now - _lastMaterialFull >= options.Value.ChangeSyncInterval
            : row.LastMaterialSyncAt is not { } last || now - last >= options.Value.CustomerSyncInterval;
        if (!full && row.MaterialSync != LexwareMaterialSync.Immediate)
        {
            return null;
        }

        var result = await materialRunner.RunAsync(false, full, null, cancellationToken);
        if (result is null)
        {
            return null;
        }

        if (result.Error is not null)
        {
            _materialPausedUntil = now + options.Value.ChangeSyncPause;
        }
        else if (full && result.Active)
        {
            _lastMaterialFull = now;
        }

        return result;
    }

    /// <summary>
    /// Nächtlicher Kundenabgleich mit Vorrang für Lexware Office: einmal je Nacht zur eingestellten Uhrzeit (Vorgabe 02:30,
    /// Europe/Berlin), unabhängig von der Grundeinstellung des Kundenabgleichs. Läuft gerade „Jetzt abgleichen“, folgt er
    /// im nächsten Durchgang.
    /// </summary>
    internal async Task<LexwareCustomerSyncResult?> NightlyOnceAsync(LexwareSettingsRow row, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!row.Configured || !row.NightlyReconcile || !LexwareNightly.Due(now, row.NightlyAt, row.LastNightlyAt))
        {
            return null;
        }

        return await runner.RunAsync(false, null, cancellationToken, nightly: true);
    }

    internal async Task<LexwareChangeSyncRun?> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (now < _pausedUntil)
        {
            return null;
        }

        LexwareSettingsRow row;
        using (var settings = scopes.CreateScope())
        {
            row = await settings.ServiceProvider.GetRequiredService<LexwareService>().SettingsAsync(cancellationToken);
        }

        var mode = row.CustomerSync;
        if (mode == LexwareCustomerSync.Immediate)
        {
            using var creation = scopes.CreateScope();
            // Neue Kunden ohne ähnlichen Kontakt sofort anlegen; ihr Erstabgleich folgt im selben Lauf.
            await creation.ServiceProvider.GetRequiredService<LexwareAutoCreateService>().RunAsync(cancellationToken);
        }

        if (now - _lastArticles >= options.Value.ArticleSyncInterval)
        {
            using var articles = scopes.CreateScope();
            var articleRun = await articles.ServiceProvider.GetRequiredService<LexwareArticleSyncService>().RunAsync(null, cancellationToken);
            if (articleRun.Error is null)
            {
                _lastArticles = now;
            }
        }

        if (now - _lastStatus >= options.Value.ChangeSyncInterval)
        {
            using var status = scopes.CreateScope();
            // Sichere Belege zuerst automatisch zuordnen, danach greifen die Statusregeln auch für sie.
            await status.ServiceProvider.GetRequiredService<LexwareAutoAssignService>().RunAsync(null, cancellationToken);
            await status.ServiceProvider.GetRequiredService<LexwareBauakteStatusService>().RunAsync(cancellationToken);
            _lastStatus = now;
        }

        await MaterialsOnceAsync(row, now, cancellationToken);
        await NightlyOnceAsync(row, now, cancellationToken);

        if (mode == LexwareCustomerSync.Off)
        {
            return new LexwareChangeSyncRun(false, false, 0, 0, null);
        }

        // Vollständiger Kundenabgleich: bei „Sofort“ im kurzen Abstand, bei „Alle 2 Stunden“ nach dem letzten Abgleich (auch über
        // einen Neustart hinweg).
        var fullDue = mode == LexwareCustomerSync.Immediate
            ? now - _lastFull >= options.Value.ChangeSyncInterval
            : row.LastCustomerSyncAt is not { } last || now - last >= options.Value.CustomerSyncInterval;
        if (fullDue)
        {
            var result = await runner.RunAsync(false, null, cancellationToken);
            if (result is null)
            {
                return null; // „Jetzt abgleichen“ läuft gerade
            }

            if (result.Error is not null)
            {
                _pausedUntil = now + options.Value.ChangeSyncPause;
            }
            else if (result.Active)
            {
                _lastFull = now;
            }

            return new LexwareChangeSyncRun(result.Active, true, result.Checked, result.Failed, result.Error);
        }

        if (mode != LexwareCustomerSync.Immediate)
        {
            return new LexwareChangeSyncRun(true, false, 0, 0, null);
        }

        using var scope = scopes.CreateScope();
        var run = await scope.ServiceProvider.GetRequiredService<LexwareChangeSyncService>().RunAsync(false, cancellationToken);
        if (run.Error is not null)
        {
            _pausedUntil = now + options.Value.ChangeSyncPause;
        }

        return run;
    }
}

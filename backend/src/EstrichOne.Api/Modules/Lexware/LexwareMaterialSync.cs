using System.Globalization;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Materials.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Lexware;

/// <summary>
/// Felder des Materialabgleichs und ihre Zuordnung: Bezeichnung (title), Beschreibung (description, mehrzeilig mit
/// Zeilenumbrüchen), Artikelnummer (articleNumber), Einheit (unitName), Verkaufspreis netto (netPrice) und Steuersatz (taxRate).
/// Ist die Artikelnummer auf beiden Seiten leer, trägt der Abgleich die Materialnummer ein. Die Art ist immer Ware (PRODUCT);
/// Leistungen gehören nicht in den Materialstamm. Einkaufspreis, Lieferant, Kategorie und Hinweise bleiben nur in EstrichONE.
/// </summary>
public static class LexwareMaterialRules
{
    public static IReadOnlyList<string> Fields { get; } =
    [
        LexwareArticleFields.Title, LexwareArticleFields.Description, LexwareArticleFields.ArticleNumber, LexwareArticleFields.Unit, LexwareArticleFields.NetPrice,
        LexwareArticleFields.TaxRate,
    ];

    /// <summary>
    /// Die Materialnummer kommt immer aus dem Nummernkreis von EstrichONE. Die Artikelnummer wird mit Lexware Office
    /// abgeglichen; ist sie auf beiden Seiten leer, wird die Materialnummer auf beiden Seiten als Artikelnummer eingetragen.
    /// </summary>
    public static LexwareMergeResult FillNumber(LexwareMergeResult merge, MaterialLexwareItem item, LexwareArticle article)
    {
        // Stand nach diesem Abgleich: übernommene bzw. übertragene Werte zählen schon.
        var mine = merge.ToEstrichOne.TryGetValue(LexwareArticleFields.ArticleNumber, out var pulled) ? pulled : item.ArticleNumber;
        var theirs = merge.ToLexware.TryGetValue(LexwareArticleFields.ArticleNumber, out var pushed) ? pushed : article.ArticleNumber;
        if (LexwareContactSync.Clean(item.Number) is not { } number || LexwareContactSync.Clean(mine) is not null || LexwareContactSync.Clean(theirs) is not null
            || merge.Deviations.Any(d => d.Field == LexwareArticleFields.ArticleNumber))
        {
            return merge;
        }

        return merge with
        {
            ToLexware = new Dictionary<string, string?>(merge.ToLexware, StringComparer.Ordinal) { [LexwareArticleFields.ArticleNumber] = number },
            ToEstrichOne = new Dictionary<string, string?>(merge.ToEstrichOne, StringComparer.Ordinal) { [LexwareArticleFields.ArticleNumber] = number },
            Baseline = new Dictionary<string, string?>(merge.Baseline, StringComparer.Ordinal) { [LexwareArticleFields.ArticleNumber] = number },
        };
    }

    public const string Product = "PRODUCT";

    public static Dictionary<string, string?> Local(MaterialLexwareItem m) => new(StringComparer.Ordinal)
    {
        [LexwareArticleFields.Title] = LexwareContactSync.Clean(m.Name),
        [LexwareArticleFields.Description] = LexwareArticleRules.MultiLine(m.Description),
        [LexwareArticleFields.ArticleNumber] = LexwareContactSync.Clean(m.ArticleNumber),
        [LexwareArticleFields.Unit] = LexwareContactSync.Clean(m.Unit),
        [LexwareArticleFields.NetPrice] = LexwareArticleRules.Number(m.SalesPrice ?? 0m),
        [LexwareArticleFields.TaxRate] = LexwareArticleRules.Number(m.TaxRate),
    };

    public static Dictionary<string, string?> Remote(LexwareArticle article)
    {
        var all = LexwareArticleRules.Remote(article);
        return Fields.ToDictionary(f => f, f => all.GetValueOrDefault(f), StringComparer.Ordinal);
    }

    /// <summary>Werte aus Lexware Office für den Materialstamm (auf die Feldlängen gekürzt).</summary>
    public static MaterialLexwareValues Values(IReadOnlyDictionary<string, string?> values)
    {
        var result = new MaterialLexwareValues();
        foreach (var (field, value) in values)
        {
            result = field switch
            {
                LexwareArticleFields.Title => result with { Name = LexwareService.Cut(value, 200) },
                LexwareArticleFields.Unit => result with { Unit = LexwareService.Cut(value, 20) },
                LexwareArticleFields.Description => result with { Description = LexwareService.Cut(value, 2000), HasDescription = true },
                LexwareArticleFields.ArticleNumber => result with { ArticleNumber = LexwareService.Cut(value, 50), HasArticleNumber = true },
                LexwareArticleFields.NetPrice => result with { SalesPrice = LexwareArticleRules.Parse(value), HasSalesPrice = true },
                LexwareArticleFields.TaxRate => result with { TaxRate = LexwareArticleRules.Parse(value) },
                _ => result,
            };
        }

        return result;
    }

    /// <summary>Neuer Artikel in Lexware Office aus einem Material (Ware, Preis netto).</summary>
    public static LexwareArticleDraft Draft(MaterialLexwareItem m) =>
        new(m.Name, LexwareArticleRules.MultiLine(m.Description), Product, LexwareContactSync.Clean(m.ArticleNumber) ?? m.Number, null, m.Unit, m.SalesPrice ?? 0m, m.TaxRate);

    /// <summary>Gründe, aus denen ein Material und ein Lexware-Artikel derselbe Artikel sein könnten (leer = kein Treffer).</summary>
    public static List<string> Reasons(MaterialLexwareItem m, LexwareArticle article)
    {
        var reasons = new List<string>();
        var remoteNumber = LexwareContactSync.Clean(article.ArticleNumber);
        if (remoteNumber is not null && (string.Equals(LexwareContactSync.Clean(m.Number), remoteNumber, StringComparison.OrdinalIgnoreCase)
            || string.Equals(LexwareContactSync.Clean(m.ArticleNumber), remoteNumber, StringComparison.OrdinalIgnoreCase)))
        {
            reasons.Add("gleiche Artikelnummer");
        }

        if (LexwareArticleRules.Normalize(m.Name) is { Length: > 0 } name && name == LexwareArticleRules.Normalize(article.Title))
        {
            reasons.Add("gleiche Bezeichnung");
        }

        return reasons;
    }

    /// <summary>
    /// Abgleichstand nach Verknüpfen, Übernehmen oder Anlegen: Gleiche Werte gelten als abgeglichen; ist eine Seite leer,
    /// füllt der nächste Abgleich sie; unterschiedliche Werte stehen als Abweichung zur Entscheidung (überschrieben wird nichts).
    /// </summary>
    public static (Dictionary<string, string?> Baseline, List<LexwareFieldDeviation> Deviations) Settle(
        IReadOnlyDictionary<string, string?> local, IReadOnlyDictionary<string, string?> remote)
    {
        var baseline = new Dictionary<string, string?>(StringComparer.Ordinal);
        var deviations = new List<LexwareFieldDeviation>();
        foreach (var field in Fields)
        {
            var mine = LexwareArticleRules.Clean(field, local.GetValueOrDefault(field));
            var theirs = LexwareArticleRules.Clean(field, remote.GetValueOrDefault(field));
            if (mine == theirs)
            {
                baseline[field] = mine;
            }
            else if (Blank(field, mine) || Blank(field, theirs))
            {
                // Eine Seite leer: Der Abgleich füllt sie mit dem Wert der anderen (kein Überschreiben).
                baseline[field] = Blank(field, mine) ? mine : theirs;
            }
            else
            {
                deviations.Add(new LexwareFieldDeviation(field, mine, theirs));
            }
        }

        return (baseline, deviations);
    }

    private static bool Blank(string field, string? value) =>
        value is null || (field == LexwareArticleFields.NetPrice && LexwareArticleRules.Parse(value) is null or 0m);

    /// <summary>Ergebnis als Satz, z. B. „3 Artikel aktualisiert, 1 Artikel in Lexware Office angelegt, 2 mögliche Dubletten offen“.</summary>
    public static string ResultText(LexwareMaterialSyncResult r)
    {
        static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
        var parts = new List<string> { Count(r.Updated, "Artikel", "Artikel") + " aktualisiert" };
        if (r.CreatedInLexware > 0)
        {
            parts.Add(Count(r.CreatedInLexware, "Artikel", "Artikel") + " in Lexware Office angelegt");
        }

        if (r.Duplicates > 0)
        {
            parts.Add(Count(r.Duplicates, "mögliche Dublette", "mögliche Dubletten") + " offen");
        }

        if (r.Deviations > 0)
        {
            parts.Add(Count(r.Deviations, "Abweichung", "Abweichungen") + " offen");
        }

        if (r.Failed > 0)
        {
            parts.Add(Count(r.Failed, "Fehler", "Fehler"));
        }

        return string.Join(", ", parts);
    }
}

/// <summary>Ergebnis eines Materialabgleichs.</summary>
/// <param name="Active">Module eingeschaltet, Schlüssel hinterlegt und (bei automatischen Läufen) Materialabgleich nicht aus.</param>
/// <param name="Full">Vollständiger Lauf mit frisch geladener Artikelliste (sonst nur geänderte Materialien).</param>
/// <param name="Updated">Verknüpfte Materialien, deren Werte in EstrichONE oder Lexware Office geändert wurden.</param>
/// <param name="CreatedInLexware">Neue Materialien, die in Lexware Office angelegt wurden.</param>
/// <param name="Duplicates">Neue Materialien mit möglichem Treffer in Lexware Office: nicht angelegt, Entscheidung am Material.</param>
/// <param name="Deviations">Verknüpfte Materialien mit offenen Abweichungen.</param>
/// <param name="Failed">Materialien, bei denen der Abgleich fehlschlug; der nächste Lauf versucht es erneut.</param>
public sealed record LexwareMaterialSyncResult(bool Active, bool Full, int Updated, int CreatedInLexware, int Duplicates, int Deviations, int Failed,
    string? Error);

/// <summary>Stand des Materialabgleichs für die Einstellungen.</summary>
/// <param name="Mode">Grundeinstellung: <c>off</c> (Vorgabe), <c>interval</c> (alle 2 Stunden) oder <c>immediate</c> (sofort bei Änderungen).</param>
/// <param name="CreateInLexware">Neue Materialien ohne Treffer in Lexware Office anlegen.</param>
/// <param name="ArticlesAt">Stand der lokalen Artikelliste aus Lexware Office.</param>
/// <param name="Linked">Mit Lexware Office verknüpfte Materialien.</param>
/// <param name="WithDeviations">Verknüpfte Materialien mit offenen Abweichungen.</param>
/// <param name="NextAt">Nächster geplanter vollständiger Abgleich (ohne Angabe: keiner geplant).</param>
public sealed record LexwareMaterialSyncStatus(LexwareMaterialSync Mode, bool CreateInLexware, bool Running, DateTimeOffset? LastAt, string? LastResult,
    string? LastError, DateTimeOffset? ArticlesAt, int ArticlesCount, int Linked, int WithDeviations, DateTimeOffset? NextAt);

/// <summary>
/// Abgleich des Materialstamms mit den Artikeln (Ware) in Lexware Office: verknüpfte Materialien je Feld im Dreiwege-Abgleich
/// gegen den zuletzt abgeglichenen Stand (gleiche Regel wie bei Kunden), auf Wunsch neue Materialien in Lexware Office anlegen.
/// Mögliche Dubletten (gleiche Artikelnummer oder Bezeichnung) bleiben zur Entscheidung stehen. Gelöscht oder archiviert wird nie etwas.
/// </summary>
public sealed class LexwareMaterialSyncService(
    LexwareService lexware, IMaterialLexware materials, IAuditLog audit, ISystemSettings system, ILogger<LexwareMaterialSyncService> logger)
{
    public async Task<bool> ModulesAsync(CancellationToken cancellationToken)
    {
        var modules = (await system.GetAsync(cancellationToken)).Modules;
        return modules.IsEnabled(AppModules.Lexware) && modules.IsEnabled(AppModules.Materials);
    }

    /// <summary>
    /// Ein Lauf. <paramref name="full"/>: Artikelliste frisch laden und alle verknüpften Materialien abgleichen; sonst nur
    /// Materialien, die seit dem letzten Abgleich in EstrichONE gespeichert wurden (je Material ein gezielter Abruf).
    /// </summary>
    public async Task<LexwareMaterialSyncResult> RunAsync(bool manual, bool full, Guid? actor, CancellationToken cancellationToken)
    {
        var db = lexware.Db;
        var row = await lexware.SettingsAsync(cancellationToken);
        if (!await ModulesAsync(cancellationToken) || !row.Configured || (!manual && row.MaterialSync == LexwareMaterialSync.Off))
        {
            return new LexwareMaterialSyncResult(false, full, 0, 0, 0, 0, 0, null);
        }

        int updated = 0, created = 0, duplicates = 0, failed = 0;
        string? error = null;
        try
        {
            var connection = lexware.Connection(row);
            var links = await db.Set<LexwareMaterialLink>().ToListAsync(cancellationToken);
            var items = (await materials.ListAsync(null, cancellationToken)).ToDictionary(m => m.Id);
            IReadOnlyList<LexwareArticle>? remote = null;
            if (full)
            {
                remote = (await lexware.ArticlesAsync(row, refresh: true, cancellationToken)).Articles;
            }

            var byId = remote?.ToDictionary(a => a.Id, StringComparer.Ordinal);
            foreach (var link in links)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!items.TryGetValue(link.MaterialId, out var item))
                {
                    continue; // Material gelöscht: Verknüpfung bleibt, in Lexware Office ändert sich nichts
                }

                if (!full && link.SyncedAt is { } at && item.UpdatedAt <= at && link.SyncError is null)
                {
                    continue;
                }

                try
                {
                    LexwareArticle? article;
                    if (byId is not null)
                    {
                        article = byId.GetValueOrDefault(link.LexwareArticleId);
                    }
                    else
                    {
                        article = await FetchAsync(connection, link.LexwareArticleId, cancellationToken);
                    }

                    if (article is null)
                    {
                        link.RemoteState = "missing";
                        continue;
                    }

                    if (article.Archived)
                    {
                        link.RemoteState = "archived";
                        link.LexwareVersion = article.Version;
                        continue;
                    }

                    if (await SyncOneAsync(connection, link, item, article, null, cancellationToken))
                    {
                        updated++;
                    }
                }
                catch (LexwareException exception) when (!LexwareChangeSyncService.Global(exception))
                {
                    link.SyncError = LexwareService.Cut(exception.Message, 2000);
                    failed++;
                }
            }

            await db.SaveChangesAsync(cancellationToken);

            if (row.MaterialCreateInLexware && row.MaterialCreateSince is { } since)
            {
                var linkedIds = links.Select(l => l.MaterialId).ToHashSet();
                var fresh = items.Values.Where(m => m.IsActive && !linkedIds.Contains(m.Id) && m.CreatedAt >= since).ToList();
                if (fresh.Count > 0)
                {
                    remote ??= (await lexware.ArticlesAsync(row, refresh: false, cancellationToken)).Articles;
                    var linkedArticles = links.Select(l => l.LexwareArticleId).ToHashSet(StringComparer.Ordinal);
                    var open = remote.Where(a => !linkedArticles.Contains(a.Id)).ToList();
                    foreach (var item in fresh)
                    {
                        if (open.Any(a => LexwareMaterialRules.Reasons(item, a).Count > 0))
                        {
                            duplicates++;
                            continue;
                        }

                        try
                        {
                            await CreateInLexwareAsync(connection, item, actor, cancellationToken);
                            created++;
                        }
                        catch (LexwareException exception) when (!LexwareChangeSyncService.Global(exception))
                        {
                            logger.LogWarning("Material in Lexware Office anlegen fehlgeschlagen: {Code}", exception.Code);
                            failed++;
                        }
                    }
                }
            }
        }
        catch (LexwareException exception)
        {
            logger.LogWarning("Lexware-Materialabgleich abgebrochen: {Code}", exception.Code);
            error = exception.Message;
            db.ChangeTracker.Clear();
        }

        var deviations = await db.Set<LexwareMaterialLink>().CountAsync(l => l.DeviationCount > 0, cancellationToken);
        var result = new LexwareMaterialSyncResult(true, full, updated, created, duplicates, deviations, failed, error);
        var cut = error is { Length: > 2000 } ? error[..2000] : error;
        if (full || error is not null)
        {
            var now = lexware.Clock.GetUtcNow();
            var text = LexwareMaterialRules.ResultText(result);
            await db.Set<LexwareSettingsRow>().ExecuteUpdateAsync(s => s.SetProperty(r => r.LastMaterialSyncAt, now)
                .SetProperty(r => r.LastMaterialSyncResult, text).SetProperty(r => r.LastMaterialSyncError, cut), cancellationToken);
        }

        if (manual || updated > 0 || created > 0 || failed > 0 || error is not null)
        {
            audit.Record("lexware.materials_synced", actor, "settings", "lexware", new Dictionary<string, string?>
            {
                ["trigger"] = manual ? "manual" : "automatic", ["full"] = full ? "ja" : "nein", ["updated"] = Text(updated), ["createdInLexware"] = Text(created),
                ["duplicates"] = Text(duplicates), ["deviations"] = Text(deviations), ["failed"] = Text(failed), ["error"] = cut,
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    private async Task<LexwareArticle?> FetchAsync(LexwareConnection connection, string id, CancellationToken cancellationToken)
    {
        try
        {
            return await lexware.Client.GetArticleAsync(connection, id, cancellationToken);
        }
        catch (LexwareException exception) when (exception.Code is "NOT_FOUND")
        {
            return null;
        }
    }

    /// <summary>
    /// Ein verknüpftes Material abgleichen (Dreiwege je Feld, beide Richtungen). In Lexware Office wird nur nach frischem
    /// Lesen mit Version geschrieben. <paramref name="choices"/> sind Entscheidungen bei Abweichungen. Liefert, ob Werte
    /// übernommen oder übertragen wurden.
    /// </summary>
    public async Task<bool> SyncOneAsync(LexwareConnection connection, LexwareMaterialLink link, MaterialLexwareItem item, LexwareArticle article,
        IReadOnlyDictionary<string, string>? choices, CancellationToken cancellationToken)
    {
        var baseline = LexwareArticleRules.Baseline(link.SyncedFields);
        if (baseline is not null && !baseline.ContainsKey(LexwareArticleFields.ArticleNumber))
        {
            // Verknüpfung von vor dem Abgleich der Artikelnummer: Ist eine Seite leer, füllt der Abgleich sie mit dem Wert der
            // anderen; unterschiedliche Nummern stehen als Abweichung zur Entscheidung.
            baseline[LexwareArticleFields.ArticleNumber] = null;
        }

        var local = LexwareMaterialRules.Local(item);
        var merge = LexwareMaterialRules.FillNumber(
            LexwareArticleRules.Merge(baseline, local, LexwareMaterialRules.Remote(article), LexwareArticleSync.Both, choices, LexwareMaterialRules.Fields), item, article);
        var current = article;
        var changed = false;
        if (merge.ToLexware.Count > 0)
        {
            LexwareMergeResult? fresh = null;
            var (written, wrote) = await lexware.Client.UpdateArticleAsync(connection, link.LexwareArticleId, latest =>
            {
                fresh = LexwareMaterialRules.FillNumber(
                    LexwareArticleRules.Merge(baseline, local, LexwareMaterialRules.Remote(latest), LexwareArticleSync.Both, choices, LexwareMaterialRules.Fields),
                    item, latest);
                return fresh.ToLexware.Count == 0 ? null : LexwareArticleRules.Draft(latest, fresh.ToLexware);
            }, cancellationToken);
            current = written;
            merge = fresh ?? merge;
            if (wrote)
            {
                changed = true;
                audit.Record("lexware.material_synced", null, "material", item.Id.ToString(), new Dictionary<string, string?>
                {
                    ["name"] = item.Name, ["direction"] = "EstrichONE nach Lexware Office",
                    ["fields"] = string.Join(", ", merge.ToLexware.Keys.Select(LexwareArticleFields.Label)),
                });
            }
        }

        var next = new Dictionary<string, string?>(merge.Baseline, StringComparer.Ordinal);
        var deviations = merge.Deviations.ToList();
        if (merge.ToEstrichOne.Count > 0)
        {
            await materials.ApplyAsync(item.Id, LexwareMaterialRules.Values(merge.ToEstrichOne), cancellationToken);
            var after = (await materials.ListAsync([item.Id], cancellationToken)) is [var again, ..] ? again : item;
            var applied = LexwareMaterialRules.Local(after);
            foreach (var (field, value) in merge.ToEstrichOne)
            {
                if (LexwareArticleRules.Clean(field, applied.GetValueOrDefault(field)) == LexwareArticleRules.Clean(field, value))
                {
                    changed = true;
                    continue;
                }

                // Nicht übernehmbar (z. B. Text zu lang): bleibt als Abweichung stehen.
                deviations.Add(new LexwareFieldDeviation(field, applied.GetValueOrDefault(field), value));
                if (baseline?.TryGetValue(field, out var before) == true)
                {
                    next[field] = before;
                }
                else
                {
                    next.Remove(field);
                }
            }

            if (changed)
            {
                audit.Record("lexware.material_synced", null, "material", item.Id.ToString(), new Dictionary<string, string?>
                {
                    ["name"] = after.Name, ["direction"] = "Lexware Office nach EstrichONE",
                    ["fields"] = string.Join(", ", merge.ToEstrichOne.Keys.Select(LexwareArticleFields.Label)),
                });
            }
        }

        link.SyncedFields = LexwareArticleRules.Serialize(next);
        link.Deviations = deviations.Count == 0 ? null : LexwareArticleRules.Serialize(deviations);
        link.DeviationCount = deviations.Count;
        link.LexwareVersion = current.Version;
        link.RemoteState = current.Archived ? "archived" : null;
        link.SyncError = null;
        link.SyncedAt = lexware.Clock.GetUtcNow();
        return changed;
    }

    /// <summary>Material als Ware in Lexware Office anlegen und verknüpfen.</summary>
    public async Task<LexwareMaterialLink> CreateInLexwareAsync(LexwareConnection connection, MaterialLexwareItem item, Guid? actor,
        CancellationToken cancellationToken)
    {
        var created = await lexware.Client.CreateArticleAsync(connection, LexwareMaterialRules.Draft(item), cancellationToken);
        var local = LexwareMaterialRules.Local(item);
        var link = new LexwareMaterialLink
        {
            MaterialId = item.Id, LexwareArticleId = created.Id, LexwareVersion = created.Version, Origin = "created",
            SyncedFields = LexwareArticleRules.Serialize(local), SyncedAt = lexware.Clock.GetUtcNow(), CreatedAt = lexware.Clock.GetUtcNow(),
        };
        lexware.Db.Add(link);
        lexware.ForgetArticles();
        audit.Record("lexware.material_created", actor, "material", item.Id.ToString(), new Dictionary<string, string?> { ["name"] = item.Name });
        await lexware.Db.SaveChangesAsync(cancellationToken);
        return link;
    }

    /// <summary>Verknüpfen ohne zu überschreiben: Gleiches gilt als abgeglichen, Unterschiedliches steht als Abweichung zur Entscheidung.</summary>
    public LexwareMaterialLink Link(MaterialLexwareItem item, LexwareArticle article, string origin)
    {
        var (baseline, deviations) = LexwareMaterialRules.Settle(LexwareMaterialRules.Local(item), LexwareMaterialRules.Remote(article));
        var now = lexware.Clock.GetUtcNow();
        var link = new LexwareMaterialLink
        {
            MaterialId = item.Id, LexwareArticleId = article.Id, LexwareVersion = article.Version, Origin = origin, SyncedFields = LexwareArticleRules.Serialize(baseline),
            Deviations = deviations.Count == 0 ? null : LexwareArticleRules.Serialize(deviations), DeviationCount = deviations.Count,
            RemoteState = article.Archived ? "archived" : null, SyncedAt = now, CreatedAt = now,
        };
        lexware.Db.Add(link);
        return link;
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Höchstens ein Materialabgleich zugleich je Server; „Jetzt abgleichen“ läuft im Hintergrund.</summary>
public sealed class LexwareMaterialSyncRunner(IServiceScopeFactory scopes, IHostApplicationLifetime lifetime, ILogger<LexwareMaterialSyncRunner> logger)
    : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool Running => _gate.CurrentCount == 0;

    /// <summary>Ein Lauf; <c>null</c>, wenn bereits einer läuft.</summary>
    public async Task<LexwareMaterialSyncResult?> RunAsync(bool manual, bool full, Guid? actor, CancellationToken cancellationToken)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
        {
            return null;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<LexwareMaterialSyncService>().RunAsync(manual, full, actor, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>„Jetzt abgleichen“: vollständiger Lauf im Hintergrund; <c>false</c>, wenn bereits einer läuft.</summary>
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
                await RunAsync(true, true, actor, lifetime.ApplicationStopping);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Lexware-Materialabgleich fehlgeschlagen");
            }
        });
        return true;
    }

    public void Dispose() => _gate.Dispose();
}

/// <summary>Ein Material wurde gespeichert: Hintergrunddienst wecken (für „Sofort bei Änderungen“).</summary>
internal sealed class LexwareMaterialSavedListener(LexwareWake wake) : IMaterialSavedListener
{
    public void MaterialSaved(Guid id) => wake.Signal();
}

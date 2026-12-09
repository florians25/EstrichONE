using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Materials.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Lexware;

/// <summary>Artikel aus Lexware Office in der Vorschau „Material aus Lexware übernehmen“.</summary>
/// <param name="NetPrice">Verkaufspreis netto.</param>
public sealed record LexwareMaterialArticle(
    string Id, string Title, string? Description, string? ArticleNumber, string? Unit, decimal? NetPrice, decimal? TaxRate, string Url);

/// <summary>Material als möglicher Treffer bzw. verknüpftes Gegenstück.</summary>
public sealed record LexwareMaterialMatch(Guid MaterialId, string Name, string? Number, string Unit, bool Linked, IReadOnlyList<string> Reasons);

/// <summary>Zeile der Vorschau: <c>new</c> (kein Treffer), <c>duplicate</c> (möglicher Treffer, Entscheidung) oder <c>linked</c>.</summary>
public sealed record LexwareMaterialPreviewItem(LexwareMaterialArticle Article, string State, LexwareMaterialMatch? Match);

/// <summary>Vorschau der Übernahme: Waren aus Lexware Office (Leistungen gehören nicht in den Materialstamm).</summary>
/// <param name="Services">Leistungen in Lexware Office, die nicht angeboten werden.</param>
public sealed record LexwareMaterialPreview(DateTimeOffset LoadedAt, int Total, int New, int Linked, int Duplicates, int Services,
    IReadOnlyList<LexwareMaterialPreviewItem> Items);

/// <summary>Ein Artikel der Übernahme.</summary>
/// <param name="Action"><c>create</c> (neues Material; bei möglichem Treffer übersprungen), <c>createAnyway</c> (trotz Treffer neu) oder <c>link</c> (mit <paramref name="MaterialId"/> verknüpfen).</param>
public sealed record LexwareMaterialImportItem([property: Required, MaxLength(100)] string LexwareArticleId, [property: Required] string Action,
    Guid? MaterialId = null);

public sealed record LexwareMaterialImportRequest([property: Required, MaxLength(5000)] IReadOnlyList<LexwareMaterialImportItem> Items);

public sealed record LexwareMaterialImportIssue(string LexwareArticleId, string Name, string Reason);

/// <summary>Ergebnis der Übernahme.</summary>
public sealed record LexwareMaterialImportResult(int Created, int Linked, int Skipped, IReadOnlyList<LexwareMaterialImportIssue> Issues);

/// <summary>Abgleichstand eines Materials.</summary>
/// <param name="State"><c>none</c> (nicht verknüpft), <c>synced</c>, <c>deviations</c>, <c>missing</c>, <c>archived</c> oder <c>error</c>.</param>
public sealed record LexwareMaterialState(Guid MaterialId, string State, string? LexwareArticleId, string? Url, DateTimeOffset? SyncedAt,
    IReadOnlyList<LexwareDeviationField> Deviations, string? Error, string? Origin);

/// <summary>Verknüpfen mit einem Artikel (Ware) in Lexware Office.</summary>
public sealed record LexwareMaterialLinkRequest([property: Required, MaxLength(100)] string LexwareArticleId);

/// <summary>Abweichungen entscheiden: alle Felder <c>estrichOne</c> oder <c>lexware</c>, oder je Feld.</summary>
public sealed record LexwareMaterialResolveRequest(string? Source = null, IReadOnlyDictionary<string, string>? Fields = null);

/// <summary>Material in Lexware Office anlegen; bei möglichen Treffern nur mit <paramref name="CreateAnyway"/>.</summary>
public sealed record LexwareMaterialCreateRequest(bool CreateAnyway = false);

/// <summary>Materialabgleich mit Lexware Office: Einstellungsstand, „Jetzt abgleichen“, Übernahme mit Vorschau und Aktionen je Material.</summary>
internal static class LexwareMaterialEndpoints
{
    private const string Tag = "Lexware Office";
    private const string MaterialsReadPermission = Permissions.MaterialsRead;

    public static void Map(IEndpointRouteBuilder api)
    {
        var settings = api.MapGroup("/settings/integrations/lexware/material-sync").WithTags(Tag).RequirePermission(Permissions.LexwareSettings)
            .AddEndpointFilter(LexwareEndpoints.GuardAsync);
        settings.MapGet("/", StatusAsync).WithName("GetLexwareMaterialSync")
            .WithSummary("Stand des Materialabgleichs: Grundeinstellung, letzter Abgleich mit Ergebnis und Fehler, lokale Artikelliste, nächster Lauf");
        settings.MapPost("/run", RunAsync).WithName("RunLexwareMaterialSync")
            .WithSummary("Jetzt abgleichen: vollständiger Materialabgleich im Hintergrund (höchstens einer zugleich)")
            .RequireModule(AppModules.Lexware).RequireModule(AppModules.Materials).ProducesProblem(StatusCodes.Status409Conflict);

        var materials = api.MapGroup("/lexware/materials").WithTags(Tag).RequireModule(AppModules.Lexware).RequireModule(AppModules.Materials)
            .AddEndpointFilter(LexwareEndpoints.GuardAsync);
        materials.MapGet("/states", StatesAsync).WithName("ListLexwareMaterialStates")
            .WithSummary("Abgleichstand aller verknüpften Materialien (ohne Aufruf bei Lexware Office)").RequirePermission(MaterialsReadPermission);
        materials.MapGet("/import/preview", PreviewAsync).WithName("PreviewLexwareMaterialImport")
            .WithSummary("Waren aus Lexware Office mit Stand (neu, verknüpft, mögliche Dublette über Artikelnummer oder Bezeichnung)")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequirePermission(Permissions.LexwareArticles).RequirePermission(Permissions.MaterialsManage);
        materials.MapPost("/import", ImportAsync).WithName("ImportLexwareMaterials")
            .WithSummary("Ausgewählte Waren als Material übernehmen oder mit vorhandenem Material verknüpfen; nie doppelt")
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequirePermission(Permissions.LexwareArticles).RequirePermission(Permissions.MaterialsManage);
        materials.MapGet("/{id:guid}", StateAsync).WithName("GetLexwareMaterialState")
            .WithSummary("Abgleichstand eines Materials mit Abweichungen").ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(MaterialsReadPermission);
        materials.MapPost("/{id:guid}/link", LinkAsync).WithName("LinkLexwareMaterial")
            .WithSummary("Material mit einer Ware in Lexware Office verknüpfen; Unterschiede stehen danach als Abweichungen zur Entscheidung")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(Permissions.LexwareArticles).RequirePermission(Permissions.MaterialsManage);
        materials.MapDelete("/{id:guid}/link", UnlinkAsync).WithName("UnlinkLexwareMaterial")
            .WithSummary("Verknüpfung lösen (in beiden Systemen bleibt alles erhalten)").ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.LexwareArticles).RequirePermission(Permissions.MaterialsManage);
        materials.MapPost("/{id:guid}/create", CreateAsync).WithName("CreateLexwareMaterial")
            .WithSummary("Material als Ware in Lexware Office anlegen und verknüpfen; bei möglichen Treffern nur mit createAnyway")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(Permissions.LexwareArticles).RequirePermission(Permissions.MaterialsManage);
        materials.MapPost("/{id:guid}/resolve", ResolveAsync).WithName("ResolveLexwareMaterial")
            .WithSummary("Abweichungen entscheiden: alle Felder oder je Feld EstrichONE oder Lexware übernehmen")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.LexwareArticles).RequirePermission(Permissions.MaterialsManage);
    }

    private static ProblemHttpResult Fail(int status, string code, string detail) =>
        TypedResults.Problem(statusCode: status, title: Tag, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    internal static async Task<LexwareMaterialSyncStatus> BuildStatusAsync(LexwareService lexware, LexwareSettingsRow row, CancellationToken cancellationToken)
    {
        var runner = lexware.Services.GetRequiredService<LexwareMaterialSyncRunner>();
        var interval = row.MaterialSync == LexwareMaterialSync.Immediate ? lexware.Options.ChangeSyncInterval : lexware.Options.CustomerSyncInterval;
        DateTimeOffset? next = row.MaterialSync == LexwareMaterialSync.Off || !row.Configured ? null
            : row.LastMaterialSyncAt is { } last ? last + interval : lexware.Clock.GetUtcNow();
        var links = lexware.Db.Set<LexwareMaterialLink>();
        return new LexwareMaterialSyncStatus(row.MaterialSync, row.MaterialCreateInLexware, runner.Running, row.LastMaterialSyncAt, row.LastMaterialSyncResult,
            row.LastMaterialSyncError, row.ArticlesMirroredAt, await lexware.Db.Set<LexwareArticleMirror>().CountAsync(cancellationToken),
            await links.CountAsync(cancellationToken), await links.CountAsync(l => l.DeviationCount > 0, cancellationToken), next);
    }

    private static async Task<Ok<LexwareMaterialSyncStatus>> StatusAsync(LexwareService lexware, CancellationToken cancellationToken) =>
        TypedResults.Ok(await BuildStatusAsync(lexware, await lexware.SettingsAsync(cancellationToken), cancellationToken));

    private static async Task<Results<Accepted<LexwareMaterialSyncStatus>, ProblemHttpResult>> RunAsync(LexwareService lexware,
        LexwareMaterialSyncRunner runner, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        var row = await lexware.SettingsAsync(cancellationToken);
        lexware.Connection(row); // ohne Schlüssel: klare Meldung
        if (!runner.TryStart(currentUser.UserId))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: Tag, detail: "Es läuft bereits ein Materialabgleich.",
                extensions: new Dictionary<string, object?> { ["code"] = "SYNC_RUNNING" });
        }

        var status = await BuildStatusAsync(lexware, row, cancellationToken);
        return TypedResults.Accepted("/api/v1/settings/integrations/lexware/material-sync", status with { Running = true });
    }

    private static LexwareMaterialState State(LexwareService lexware, LexwareSettingsRow row, Guid materialId, LexwareMaterialLink? link)
    {
        if (link is null)
        {
            return new LexwareMaterialState(materialId, "none", null, null, null, [], null, null);
        }

        var deviations = LexwareArticleRules.Deviations(link.Deviations)
            .Select(d => new LexwareDeviationField(d.Field, LexwareArticleFields.Label(d.Field), d.EstrichOne, d.Lexware)).ToList();
        var state = link.RemoteState ?? (link.SyncError is not null ? "error" : deviations.Count > 0 ? "deviations" : "synced");
        return new LexwareMaterialState(materialId, state, link.LexwareArticleId, LexwareArticleEndpoints.ArticleUrl(lexware, row, link.LexwareArticleId),
            link.SyncedAt, deviations, link.SyncError, link.Origin);
    }

    private static async Task<Ok<List<LexwareMaterialState>>> StatesAsync(LexwareService lexware, CancellationToken cancellationToken)
    {
        var row = await lexware.SettingsAsync(cancellationToken);
        var links = await lexware.Db.Set<LexwareMaterialLink>().AsNoTracking().ToListAsync(cancellationToken);
        return TypedResults.Ok(links.Select(l => State(lexware, row, l.MaterialId, l)).ToList());
    }

    private static async Task<Results<Ok<LexwareMaterialState>, ProblemHttpResult>> StateAsync(Guid id, LexwareService lexware, IMaterialLexware materials,
        CancellationToken cancellationToken)
    {
        if ((await materials.ListAsync([id], cancellationToken)).Count == 0)
        {
            return Fail(StatusCodes.Status404NotFound, "MATERIAL_NOT_FOUND", "Das Material wurde nicht gefunden.");
        }

        var row = await lexware.SettingsAsync(cancellationToken);
        var link = await lexware.Db.Set<LexwareMaterialLink>().AsNoTracking().SingleOrDefaultAsync(l => l.MaterialId == id, cancellationToken);
        return TypedResults.Ok(State(lexware, row, id, link));
    }

    private static LexwareMaterialArticle Article(LexwareService lexware, LexwareSettingsRow row, LexwareArticle a) =>
        new(a.Id, a.Title, a.Description, a.ArticleNumber, a.UnitName, a.NetPrice, a.TaxRate, LexwareArticleEndpoints.ArticleUrl(lexware, row, a.Id));

    private static async Task<Ok<LexwareMaterialPreview>> PreviewAsync(LexwareService lexware, IMaterialLexware materials, CancellationToken cancellationToken,
        [FromQuery] bool refresh = false)
    {
        var row = await lexware.SettingsAsync(cancellationToken);
        lexware.Connection(row);
        var (remote, loadedAt) = await lexware.ArticlesAsync(row, refresh, cancellationToken);
        var links = await lexware.Db.Set<LexwareMaterialLink>().AsNoTracking().ToListAsync(cancellationToken);
        var byArticle = links.ToDictionary(l => l.LexwareArticleId, StringComparer.Ordinal);
        var linkedMaterials = links.Select(l => l.MaterialId).ToHashSet();
        var items = await materials.ListAsync(null, cancellationToken);
        var byId = items.ToDictionary(m => m.Id);
        var products = remote.Where(a => !a.Archived && a.Type == LexwareMaterialRules.Product).OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        var result = new List<LexwareMaterialPreviewItem>();
        foreach (var article in products)
        {
            if (byArticle.TryGetValue(article.Id, out var link))
            {
                var m = byId.GetValueOrDefault(link.MaterialId);
                result.Add(new LexwareMaterialPreviewItem(Article(lexware, row, article), "linked",
                    m is null ? null : new LexwareMaterialMatch(m.Id, m.Name, m.Number, m.Unit, true, [])));
                continue;
            }

            var match = items.Select(m => (Material: m, Reasons: LexwareMaterialRules.Reasons(m, article))).Where(x => x.Reasons.Count > 0)
                .OrderBy(x => linkedMaterials.Contains(x.Material.Id)).ThenByDescending(x => x.Reasons.Count).FirstOrDefault();
            result.Add(match.Material is null
                ? new LexwareMaterialPreviewItem(Article(lexware, row, article), "new", null)
                : new LexwareMaterialPreviewItem(Article(lexware, row, article), "duplicate", new LexwareMaterialMatch(match.Material.Id, match.Material.Name,
                    match.Material.Number, match.Material.Unit, linkedMaterials.Contains(match.Material.Id), match.Reasons)));
        }

        return TypedResults.Ok(new LexwareMaterialPreview(loadedAt, result.Count, result.Count(i => i.State == "new"), result.Count(i => i.State == "linked"),
            result.Count(i => i.State == "duplicate"), remote.Count(a => !a.Archived && a.Type != LexwareMaterialRules.Product), result));
    }

    private static async Task<Results<Ok<LexwareMaterialImportResult>, ProblemHttpResult>> ImportAsync(LexwareMaterialImportRequest request,
        LexwareService lexware, IMaterialLexware materials, LexwareMaterialSyncService sync, IAuditLog audit, ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var row = await lexware.SettingsAsync(cancellationToken);
        lexware.Connection(row);
        var (remote, _) = await lexware.ArticlesAsync(row, refresh: false, cancellationToken);
        var byId = remote.ToDictionary(a => a.Id, StringComparer.Ordinal);
        int created = 0, linked = 0;
        var issues = new List<LexwareMaterialImportIssue>();
        foreach (var item in request.Items.DistinctBy(i => i.LexwareArticleId))
        {
            if (!byId.TryGetValue(item.LexwareArticleId, out var article) || article.Archived || article.Type != LexwareMaterialRules.Product)
            {
                issues.Add(new LexwareMaterialImportIssue(item.LexwareArticleId, article?.Title ?? item.LexwareArticleId, "nicht als Ware in Lexware Office vorhanden"));
                continue;
            }

            var links = lexware.Db.Set<LexwareMaterialLink>();
            if (await links.AnyAsync(l => l.LexwareArticleId == article.Id, cancellationToken))
            {
                issues.Add(new LexwareMaterialImportIssue(article.Id, article.Title, "bereits verknüpft"));
                continue;
            }

            var all = await materials.ListAsync(null, cancellationToken);
            switch (item.Action)
            {
                case "link" when item.MaterialId is { } materialId:
                {
                    var target = all.FirstOrDefault(m => m.Id == materialId);
                    if (target is null || await links.AnyAsync(l => l.MaterialId == materialId, cancellationToken))
                    {
                        issues.Add(new LexwareMaterialImportIssue(article.Id, article.Title, "Material nicht vorhanden oder bereits verknüpft"));
                        continue;
                    }

                    sync.Link(target, article, "linked");
                    await lexware.Db.SaveChangesAsync(cancellationToken);
                    linked++;
                    break;
                }

                case "create" or "createAnyway":
                {
                    var linkedIds = (await links.Select(l => l.MaterialId).ToListAsync(cancellationToken)).ToHashSet();
                    if (item.Action == "create" && all.Any(m => !linkedIds.Contains(m.Id) && LexwareMaterialRules.Reasons(m, article).Count > 0))
                    {
                        issues.Add(new LexwareMaterialImportIssue(article.Id, article.Title, "möglicher Treffer im Materialstamm, bitte einzeln entscheiden"));
                        continue;
                    }

                    var values = LexwareMaterialRules.Values(LexwareMaterialRules.Remote(article));
                    var material = await materials.CreateAsync(Guid.CreateVersion7(), values, cancellationToken);
                    sync.Link(material, article, "imported");
                    await lexware.Db.SaveChangesAsync(cancellationToken);
                    created++;
                    break;
                }

                default:
                    issues.Add(new LexwareMaterialImportIssue(article.Id, article.Title, "unbekannte Aktion"));
                    break;
            }
        }

        audit.Record("lexware.materials_imported", currentUser.UserId, "settings", "lexware", new Dictionary<string, string?>
        {
            ["created"] = created.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["linked"] = linked.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["skipped"] = issues.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        await lexware.Db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new LexwareMaterialImportResult(created, linked, issues.Count, issues));
    }

    private static async Task<Results<Ok<LexwareMaterialState>, ProblemHttpResult>> LinkAsync(Guid id, LexwareMaterialLinkRequest request,
        LexwareService lexware, IMaterialLexware materials, LexwareMaterialSyncService sync, IAuditLog audit, ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var item = (await materials.ListAsync([id], cancellationToken)) is [var found, ..] ? found : null;
        if (item is null)
        {
            return Fail(StatusCodes.Status404NotFound, "MATERIAL_NOT_FOUND", "Das Material wurde nicht gefunden.");
        }

        var row = await lexware.SettingsAsync(cancellationToken);
        var connection = lexware.Connection(row);
        var links = lexware.Db.Set<LexwareMaterialLink>();
        if (await links.AnyAsync(l => l.MaterialId == id || l.LexwareArticleId == request.LexwareArticleId, cancellationToken))
        {
            return Fail(StatusCodes.Status409Conflict, "LEXWARE_MATERIAL_LINKED", "Material oder Artikel ist bereits verknüpft.");
        }

        var article = await lexware.Client.GetArticleAsync(connection, request.LexwareArticleId, cancellationToken);
        if (article.Type != LexwareMaterialRules.Product)
        {
            return Fail(StatusCodes.Status409Conflict, "LEXWARE_ARTICLE_SERVICE", "Der Artikel ist in Lexware Office eine Leistung. Mit dem Materialstamm werden nur Waren abgeglichen.");
        }

        var link = sync.Link(item, article, "linked");
        audit.Record("lexware.material_linked", currentUser.UserId, "material", id.ToString(), new Dictionary<string, string?> { ["name"] = item.Name });
        await lexware.Db.SaveChangesAsync(cancellationToken);
        if (link.SyncedFields is not null && link.RemoteState is null)
        {
            // Leere Felder sofort füllen (z. B. Verkaufspreis aus Lexware Office, Materialnummer nach Lexware Office).
            await sync.SyncOneAsync(connection, link, item, article, null, cancellationToken);
            await lexware.Db.SaveChangesAsync(cancellationToken);
        }
        return TypedResults.Ok(State(lexware, row, id, link));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UnlinkAsync(Guid id, LexwareService lexware, IAuditLog audit, ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var link = await lexware.Db.Set<LexwareMaterialLink>().SingleOrDefaultAsync(l => l.MaterialId == id, cancellationToken);
        if (link is null)
        {
            return Fail(StatusCodes.Status404NotFound, "LEXWARE_MATERIAL_NOT_LINKED", "Das Material ist nicht mit Lexware Office verknüpft.");
        }

        lexware.Db.Remove(link);
        audit.Record("lexware.material_unlinked", currentUser.UserId, "material", id.ToString(), new Dictionary<string, string?> { ["article"] = link.LexwareArticleId });
        await lexware.Db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<LexwareMaterialState>, ProblemHttpResult>> CreateAsync(Guid id, LexwareMaterialCreateRequest? request,
        LexwareService lexware, IMaterialLexware materials, LexwareMaterialSyncService sync, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        var item = (await materials.ListAsync([id], cancellationToken)) is [var found, ..] ? found : null;
        if (item is null)
        {
            return Fail(StatusCodes.Status404NotFound, "MATERIAL_NOT_FOUND", "Das Material wurde nicht gefunden.");
        }

        var row = await lexware.SettingsAsync(cancellationToken);
        var connection = lexware.Connection(row);
        if (await lexware.Db.Set<LexwareMaterialLink>().AnyAsync(l => l.MaterialId == id, cancellationToken))
        {
            return Fail(StatusCodes.Status409Conflict, "LEXWARE_MATERIAL_LINKED", "Das Material ist bereits mit Lexware Office verknüpft.");
        }

        if (request?.CreateAnyway != true)
        {
            var (remote, _) = await lexware.ArticlesAsync(row, refresh: true, cancellationToken);
            var linked = (await lexware.Db.Set<LexwareMaterialLink>().Select(l => l.LexwareArticleId).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
            var hits = remote.Where(a => !a.Archived && !linked.Contains(a.Id) && LexwareMaterialRules.Reasons(item, a).Count > 0).ToList();
            if (hits.Count > 0)
            {
                return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: Tag,
                    detail: $"In Lexware Office gibt es bereits einen ähnlichen Artikel: {string.Join(", ", hits.Take(3).Select(a => a.Title))}. Verknüpfen Sie ihn oder legen Sie trotzdem neu an.",
                    extensions: new Dictionary<string, object?> { ["code"] = "LEXWARE_ARTICLE_EXISTS", ["candidates"] = hits.Take(10).Select(a => Article(lexware, row, a)).ToList() });
            }
        }

        var link = await sync.CreateInLexwareAsync(connection, item, currentUser.UserId, cancellationToken);
        return TypedResults.Ok(State(lexware, row, id, link));
    }

    private static async Task<Results<Ok<LexwareMaterialState>, ProblemHttpResult>> ResolveAsync(Guid id, LexwareMaterialResolveRequest request,
        LexwareService lexware, IMaterialLexware materials, LexwareMaterialSyncService sync, CancellationToken cancellationToken)
    {
        var item = (await materials.ListAsync([id], cancellationToken)) is [var found, ..] ? found : null;
        var link = await lexware.Db.Set<LexwareMaterialLink>().SingleOrDefaultAsync(l => l.MaterialId == id, cancellationToken);
        if (item is null || link is null)
        {
            return Fail(StatusCodes.Status404NotFound, "LEXWARE_MATERIAL_NOT_LINKED", "Das Material ist nicht mit Lexware Office verknüpft.");
        }

        var open = LexwareArticleRules.Deviations(link.Deviations).Select(d => d.Field).ToList();
        var choices = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in open)
        {
            var choice = request.Fields?.GetValueOrDefault(field) ?? request.Source;
            if (choice is null)
            {
                continue;
            }

            if (choice is not (LexwareContactSync.EstrichOne or LexwareContactSync.Lexware))
            {
                return Fail(StatusCodes.Status422UnprocessableEntity, "LEXWARE_INVALID_CHOICE", "Bitte je Feld „estrichOne“ oder „lexware“ wählen.");
            }

            choices[field] = choice;
        }

        var row = await lexware.SettingsAsync(cancellationToken);
        var connection = lexware.Connection(row);
        var article = await lexware.Client.GetArticleAsync(connection, link.LexwareArticleId, cancellationToken);
        await sync.SyncOneAsync(connection, link, item, article, choices, cancellationToken);
        await lexware.Db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(State(lexware, row, id, link));
    }
}

using System.ComponentModel.DataAnnotations;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Lexware.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>Angeforderte Position.</summary>
/// <param name="Source"><c>lexware</c>, <c>material</c> oder <c>free</c>.</param>
/// <param name="OrderNumber">Bestellung, in der die Position bestellt ist (mit Status und Liefertermin).</param>
public sealed record MaterialRequestLineResponse(
    Guid Id, int Position, Guid? CatalogItemId, Guid? MaterialId, string? ArticleNumber, string Description, decimal Quantity, string Unit, string? Notes,
    MaterialRequestStatus Status, string StatusText, string Source, Guid? OrderId, string? OrderNumber, OrderStatus? OrderStatus, DateOnly? DeliveryDate,
    string? DecisionNote, string? SupplierName);

/// <summary>Materialanforderung einer Bauakte.</summary>
/// <param name="CanEdit">Noch nicht disponiert und von Ihnen angefordert (oder Recht „Material bestellen“).</param>
public sealed record MaterialRequestResponse(
    Guid Id, Guid BauakteId, string? BauakteNumber, string? BauakteTitle, Guid RequestedByUserId, string? RequestedByName, DateTimeOffset RequestedAt,
    DateOnly? NeededBy, string? Notes, string Source, IReadOnlyList<MaterialRequestLineResponse> Lines, bool CanEdit, long Version);

/// <summary>Zeile der Disposition: angeforderte Position mit Bauakte, Anforderndem und Termin.</summary>
public sealed record MaterialRequestLineView(
    MaterialRequestLineResponse Line, Guid RequestId, Guid BauakteId, string? BauakteNumber, string? BauakteTitle, string? BauakteAddress,
    string? RequestedByName, DateTimeOffset RequestedAt, DateOnly? NeededBy, string? RequestNotes);

public sealed record SaveRequestLine(
    [property: Required] Guid Id,
    [property: Required, MaxLength(300)] string Description,
    [property: Range(0.001, 1_000_000)] decimal Quantity,
    [property: Required, MaxLength(20)] string Unit,
    Guid? CatalogItemId = null,
    Guid? MaterialId = null,
    [property: MaxLength(50)] string? ArticleNumber = null,
    [property: MaxLength(500)] string? Notes = null);

public sealed record SaveMaterialRequisition(
    [property: Required] Guid Id,
    [property: Required] Guid BauakteId,
    IReadOnlyList<SaveRequestLine> Lines,
    DateOnly? NeededBy = null,
    [property: MaxLength(2000)] string? Notes = null);

/// <param name="Decision"><c>fromStock</c> (aus dem Lager bereitstellen), <c>done</c>, <c>rejected</c> oder <c>requested</c> (zurücksetzen).</param>
/// <param name="Note">Vermerk, z. B. Lagerentnahme oder Grund der Ablehnung.</param>
public sealed record DecideRequestLinesRequest(IReadOnlyList<Guid> LineIds, MaterialRequestStatus Decision, [property: MaxLength(500)] string? Note = null);

/// <summary>Positionen (auch aus mehreren Bauakten) in eine Bestellung bei einem Lieferanten umwandeln.</summary>
/// <param name="DeliveryTarget"><c>site</c> nur bei Positionen einer Bauakte; sonst <c>warehouse</c> oder <c>other</c>.</param>
public sealed record OrderRequestLinesRequest(
    IReadOnlyList<Guid> LineIds,
    [property: Required] Guid SupplierId,
    DeliveryTarget DeliveryTarget = DeliveryTarget.Site,
    DateOnly? DeliveryDate = null,
    [property: MaxLength(200)] string? DeliveryStreet = null,
    [property: MaxLength(10)] string? DeliveryPostalCode = null,
    [property: MaxLength(100)] string? DeliveryCity = null);

internal sealed record RequestResult<T>(T? Value, OrderFailure Failure = OrderFailure.None, string? Message = null)
{
    public static RequestResult<T> Fail(OrderFailure failure, string message) => new(default, failure, message);
}

/// <summary>Materialanforderungen: erfassen (Bauakte, Apps), disponieren (Lager, erledigt, abgelehnt), in Bestellungen umwandeln, Stand aus der Bestellung.</summary>
internal sealed class RequestService(
    EstrichOneDbContext db, IBauakteAccess access, ICurrentUser currentUser, TimeProvider clock, OrderService orders, ILexwareArticleDirectory lexwareArticles,
    IBauakteHistory history)
{
    public EstrichOneDbContext Db => db;

    public async Task<RequestResult<MaterialRequest>> SaveAsync(Guid id, SaveMaterialRequisition request, OrderRights rights, string source,
        CancellationToken cancellationToken)
    {
        if (request.Id != id)
        {
            return RequestResult<MaterialRequest>.Fail(OrderFailure.Validation, "Die ID passt nicht zur Adresse.");
        }

        if (!await db.Set<Bauakte>().AnyAsync(b => b.Id == request.BauakteId, cancellationToken) || !await access.CanReadAsync(request.BauakteId, cancellationToken))
        {
            return RequestResult<MaterialRequest>.Fail(OrderFailure.Validation, "Die Bauakte existiert nicht.");
        }

        var existing = await db.Set<MaterialRequest>().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (existing is not null && (existing.BauakteId != request.BauakteId || (!rights.Manage && existing.RequestedByUserId != currentUser.UserId)))
        {
            return RequestResult<MaterialRequest>.Fail(OrderFailure.Forbidden, "Diese Anforderung ändert nur, wer sie erfasst hat, oder das Büro.");
        }

        var lines = request.Lines ?? [];
        var (articleSource, allowFree, _) = await orders.SourceAsync(cancellationToken);
        var catalogIds = lines.Select(l => l.CatalogItemId).OfType<Guid>().Distinct().ToList();
        var catalog = (await lexwareArticles.GetAsync(catalogIds, cancellationToken)).ToDictionary(a => a.Id);
        if (catalog.Count != catalogIds.Count)
        {
            return RequestResult<MaterialRequest>.Fail(OrderFailure.Validation, "Ein Artikel aus Lexware Office existiert nicht mehr.");
        }

        var materialIds = lines.Select(l => l.MaterialId).OfType<Guid>().Distinct().ToList();
        var materials = await db.Set<Material>().AsNoTracking().Where(m => materialIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, cancellationToken);
        if (materials.Count != materialIds.Count)
        {
            return RequestResult<MaterialRequest>.Fail(OrderFailure.Validation, "Ein Artikel existiert nicht mehr.");
        }

        foreach (var (line, index) in lines.Select((l, i) => (l, i + 1)))
        {
            if (articleSource == OrderSources.Lexware && line.CatalogItemId is null && line.MaterialId is not null)
            {
                return RequestResult<MaterialRequest>.Fail(OrderFailure.Validation,
                    $"Position {index}: Material kommt ausschließlich aus Lexware Office. Bitte einen Artikel aus „Artikel und Leistungen“ wählen.");
            }

            if (articleSource == OrderSources.Lexware && line.CatalogItemId is null && line.MaterialId is null && !allowFree)
            {
                return RequestResult<MaterialRequest>.Fail(OrderFailure.Validation,
                    $"Position {index}: Freie Positionen sind ausgeschaltet. Bitte einen Artikel aus Lexware Office wählen.");
            }

            if (articleSource == OrderSources.Materials && line.CatalogItemId is not null)
            {
                return RequestResult<MaterialRequest>.Fail(OrderFailure.Validation,
                    "Artikel aus Lexware Office stehen nur mit dem Modul „Lexware Office: Artikel“ bereit.");
            }
        }

        var created = existing is null;
        var target = existing ?? MaterialRequest.Create(id, request.BauakteId, currentUser.UserId, source);
        try
        {
            target.Update(request.NeededBy, request.Notes, lines.Select((l, i) => new MaterialRequestLine(l.Id, id, i + 1, l.CatalogItemId, l.MaterialId,
                l.CatalogItemId is { } c ? catalog[c].ArticleNumber : l.MaterialId is { } m ? materials[m].ArticleNumber : l.ArticleNumber,
                l.Description, l.Quantity, l.Unit, l.Notes)).ToList());
        }
        catch (ArgumentException exception)
        {
            return RequestResult<MaterialRequest>.Fail(OrderFailure.Validation, exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return RequestResult<MaterialRequest>.Fail(OrderFailure.NotEditable, exception.Message);
        }

        if (created)
        {
            db.Add(target);
            history.Record(target.BauakteId, RequestHistoryActions.Requested, new Dictionary<string, string?>
            {
                ["count"] = target.Lines.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["items"] = Summary(target.Lines),
                ["source"] = target.Source,
            });
        }
        else if (db.Entry(target).State == EntityState.Unchanged)
        {
            db.Entry(target).Property(r => r.UpdatedAt).IsModified = true;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new(target);
    }

    /// <summary>Lager, erledigt, abgelehnt oder zurück auf angefordert (je Position).</summary>
    public async Task<RequestResult<int>> DecideAsync(DecideRequestLinesRequest request, CancellationToken cancellationToken)
    {
        var lines = await LinesAsync(request.LineIds, cancellationToken);
        if (lines is null)
        {
            return RequestResult<int>.Fail(OrderFailure.NotFound, "Eine Position gibt es nicht.");
        }

        var now = clock.GetUtcNow();
        try
        {
            foreach (var (line, _) in lines)
            {
                line.Decide(request.Decision, request.Note, currentUser.UserId, now);
            }
        }
        catch (ArgumentException exception)
        {
            return RequestResult<int>.Fail(OrderFailure.Validation, exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return RequestResult<int>.Fail(OrderFailure.NotEditable, exception.Message);
        }

        foreach (var group in lines.GroupBy(l => l.Request.BauakteId))
        {
            history.Record(group.Key, RequestHistoryActions.Decided, new Dictionary<string, string?>
            {
                ["status"] = request.Decision.ToString(), ["items"] = Summary(group.Select(g => g.Line)), ["note"] = Text.Blank(request.Note),
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        return new(lines.Count);
    }

    /// <summary>Positionen in eine Bestellung (Entwurf) umwandeln; Bestellung und Anforderungen bleiben verknüpft.</summary>
    public async Task<RequestResult<MaterialOrder>> OrderAsync(OrderRequestLinesRequest request, OrderRights rights, CancellationToken cancellationToken)
    {
        var lines = await LinesAsync(request.LineIds, cancellationToken);
        if (lines is null || lines.Count == 0)
        {
            return RequestResult<MaterialOrder>.Fail(OrderFailure.NotFound, "Bitte Positionen wählen.");
        }

        var open = lines.FirstOrDefault(l => l.Line.Status is not (MaterialRequestStatus.Requested or MaterialRequestStatus.Rejected));
        if (open.Line is not null)
        {
            return RequestResult<MaterialOrder>.Fail(OrderFailure.NotEditable,
                $"„{open.Line.Description}“ ist bereits disponiert ({MaterialRequest.Labels.Of(open.Line.Status)}).");
        }

        var bauakten = lines.Select(l => l.Request.BauakteId).Distinct().ToList();
        if (request.DeliveryTarget == DeliveryTarget.Site && bauakten.Count > 1)
        {
            return RequestResult<MaterialOrder>.Fail(OrderFailure.Validation,
                "Positionen aus mehreren Bauakten: Bitte Lieferung ins Lager oder an eine andere Adresse wählen.");
        }

        var neededBy = lines.Select(l => l.Request.NeededBy).OfType<DateOnly>().DefaultIfEmpty().Min();
        var orderId = Guid.CreateVersion7();
        var save = new SaveOrderRequest(orderId, request.SupplierId, bauakten.Count == 1 ? bauakten[0] : null, request.DeliveryDate ?? (neededBy == default ? null : neededBy),
            DeliveryStreet: request.DeliveryStreet, DeliveryPostalCode: request.DeliveryPostalCode, DeliveryCity: request.DeliveryCity,
            Notes: string.Join(" ", lines.Select(l => l.Request.Notes).OfType<string>().Distinct()) is { Length: > 0 } notes ? notes : null,
            Lines: lines.OrderBy(l => l.Request.CreatedAt).ThenBy(l => l.Line.Position).Select(l => new SaveOrderLineRequest(Guid.CreateVersion7(),
                l.Line.CatalogItemId is null ? l.Line.MaterialId : null, l.Line.Description, l.Line.Quantity, l.Line.Unit, null, l.Line.CatalogItemId,
                l.Line.ArticleNumber)).ToList(),
            DeliveryTarget: request.DeliveryTarget);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await orders.SaveAsync(orderId, save, rights, "web", cancellationToken);
        if (result.Order is not { } order)
        {
            return RequestResult<MaterialOrder>.Fail(result.Failure, result.Message!);
        }

        // Positionen verknüpfen (Reihenfolge wie oben).
        var ordered = lines.OrderBy(l => l.Request.CreatedAt).ThenBy(l => l.Line.Position).ToList();
        var orderLines = order.Lines.OrderBy(l => l.Position).ToList();
        var now = clock.GetUtcNow();
        for (var i = 0; i < ordered.Count; i++)
        {
            db.Entry(orderLines[i]).Property(nameof(MaterialOrderLine.RequestLineId)).CurrentValue = ordered[i].Line.Id;
            ordered[i].Line.LinkOrder(order.Id, currentUser.UserId, now);
        }

        var supplier = await db.Set<Supplier>().AsNoTracking().Where(s => s.Id == order.SupplierId).Select(s => s.Name).SingleAsync(cancellationToken);
        orders.AddEvent(order, "status", $"Aus Materialanforderungen erstellt ({ordered.Count} Positionen aus {bauakten.Count} Bauakte{(bauakten.Count == 1 ? "" : "n")}).");
        foreach (var group in ordered.GroupBy(l => l.Request.BauakteId))
        {
            history.Record(group.Key, RequestHistoryActions.Ordered, new Dictionary<string, string?>
            {
                ["number"] = order.Number, ["supplier"] = supplier, ["items"] = Summary(group.Select(g => g.Line)), ["orderId"] = order.Id.ToString(),
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(order);
    }

    private async Task<List<(MaterialRequestLine Line, MaterialRequest Request)>?> LinesAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var wanted = (ids ?? []).Distinct().ToList();
        var requests = await db.Set<MaterialRequest>().Where(r => r.Lines.Any(l => wanted.Contains(l.Id))).ToListAsync(cancellationToken);
        var lines = requests.SelectMany(r => r.Lines.Where(l => wanted.Contains(l.Id)).Select(l => (Line: l, Request: r))).ToList();
        if (lines.Count != wanted.Count)
        {
            return null;
        }

        foreach (var bauakte in requests.Select(r => r.BauakteId).Distinct())
        {
            if (!await access.CanReadAsync(bauakte, cancellationToken))
            {
                return null;
            }
        }

        return lines;
    }

    internal static string Summary(IEnumerable<MaterialRequestLine> lines)
    {
        var text = string.Join(", ", lines.OrderBy(l => l.Position).Select(l => $"{OrderEndpoints.Quantity(l.Quantity)} {l.Unit} {l.Description}"));
        return text.Length > 400 ? text[..397] + "..." : text;
    }
}

/// <summary>
/// Stand der Anforderungspositionen aus der verknüpften Bestellung: bestellt, geliefert (Wareneingang vollständig) oder wieder angefordert
/// (Bestellung storniert, gelöscht oder Position entfernt). Aufruf nach jeder Änderung der Bestellung, vor <c>SaveChanges</c>.
/// </summary>
internal sealed class RequestLinks(EstrichOneDbContext db, IBauakteHistory history)
{
    public async Task SyncAsync(MaterialOrder order, CancellationToken cancellationToken)
    {
        var requests = await db.Set<MaterialRequest>().Where(r => r.Lines.Any(l => l.OrderId == order.Id)).ToListAsync(cancellationToken);
        var gone = order.DeletedAt is not null || order.Status == OrderStatus.Cancelled;
        foreach (var request in requests)
        {
            var delivered = new List<MaterialRequestLine>();
            foreach (var line in request.Lines.Where(l => l.OrderId == order.Id))
            {
                var orderLine = order.Lines.FirstOrDefault(l => l.RequestLineId == line.Id);
                var status = gone || orderLine is null ? MaterialRequestStatus.Requested
                    : order.Status == OrderStatus.Delivered || orderLine.ReceivedQuantity >= orderLine.Quantity ? MaterialRequestStatus.Delivered
                    : MaterialRequestStatus.Ordered;
                if (line.FollowOrder(status) && status == MaterialRequestStatus.Delivered)
                {
                    delivered.Add(line);
                }
            }

            if (delivered.Count > 0)
            {
                history.Record(request.BauakteId, RequestHistoryActions.Delivered, new Dictionary<string, string?>
                {
                    ["number"] = order.Number, ["items"] = RequestService.Summary(delivered),
                });
            }
        }
    }
}

/// <summary>Einträge im Verlauf der Bauakte (Aktion <c>bauakte.material_*</c>).</summary>
public static class RequestHistoryActions
{
    public const string Requested = "material_requested";
    public const string Decided = "material_decided";
    public const string Ordered = "material_ordered";
    public const string Delivered = "material_delivered";
}

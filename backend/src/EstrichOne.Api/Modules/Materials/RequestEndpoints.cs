using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>
/// Materialanforderungen (Modul „Bestellungen“): anfordern mit „Material anfordern“ (Monteure, Bauleitung), disponieren und bestellen
/// mit „Material bestellen“ (Büro), lesen mit „Material sehen“. Materialliste und Kommissionierliste als PDF.
/// </summary>
internal static class RequestEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var requests = api.MapGroup("/material-requests").WithTags("Material").RequireModule(AppModules.Orders);
        requests.MapGet("/", ListAsync).WithName("ListMaterialRequests").WithSummary("Materialanforderungen einer Bauakte (bauakteId) mit Stand je Position")
            .RequireAnyPermission(Permissions.MaterialsRead, Permissions.MaterialsRequest);
        requests.MapPut("/{id:guid}", SaveAsync).WithName("SaveMaterialRequisition")
            .WithSummary("Material anfordern bzw. Anforderung ändern (solange keine Position disponiert ist)")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireAnyPermission(Permissions.MaterialsRequest, Permissions.MaterialsManage);
        requests.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteMaterialRequest").WithSummary("Noch nicht disponierte Anforderung zurückziehen")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAnyPermission(Permissions.MaterialsRequest, Permissions.MaterialsManage);
        requests.MapPut("/lines/{id:guid}", SaveLineAsync).WithName("SaveShoppingListLine")
            .WithSummary("Materialbedarf der Bauakte: Zeile anlegen oder ändern, abhaken (Stand); nach Übernahme in eine Bestellung nur durch das Büro")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireAnyPermission(Permissions.MaterialsRequest, Permissions.MaterialsManage);
        requests.MapDelete("/lines/{id:guid}", DeleteLineAsync).WithName("DeleteShoppingListLine")
            .WithSummary("Materialbedarf: Zeile entfernen (nicht, sobald sie in einer Bestellung ist)")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAnyPermission(Permissions.MaterialsRequest, Permissions.MaterialsManage);
        requests.MapGet("/lines", LinesAsync).WithName("ListMaterialRequestLines")
            .WithSummary("Disposition: angeforderte Positionen aller Bauakten; status=open (Vorgabe: angefordert), all oder ein Status; bauakteId, search, neededTo")
            .RequirePermission(Permissions.MaterialsRead);
        requests.MapGet("/merchants", async (RequestService service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.MerchantsAsync(cancellationToken))).WithName("ListMaterialMerchants")
            .WithSummary("Vorschläge zu „Bestellt bei“: zuletzt eingetragene Händler, danach die Lieferanten")
            .RequirePermission(Permissions.MaterialsManage);
        requests.MapPost("/lines/decide", DecideAsync).WithName("DecideMaterialRequestLines")
            .WithSummary("Je Position: bestellt (ordered, ohne Bestellung beim Lieferanten), aus dem Lager bereitstellen (fromStock), erledigt, abgelehnt oder zurück auf angefordert")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.MaterialsManage);
        requests.MapPost("/lines/order", OrderAsync).WithName("OrderMaterialRequestLines")
            .WithSummary("Positionen (auch aus mehreren Bauakten) in eine Bestellung bei einem Lieferanten umwandeln (Entwurf)")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.MaterialsManage);
        requests.MapGet("/list.pdf", PdfAsync).WithName("MaterialListPdf")
            .WithSummary("Materialliste einer Bauakte (bauakteId) bzw. Kommissionierliste der Disposition (Filter wie /lines) als PDF")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf").ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAnyPermission(Permissions.MaterialsRead, Permissions.MaterialsRequest);
    }

    private static async Task<Results<Ok<List<MaterialRequestResponse>>, ProblemHttpResult>> ListAsync(
        EstrichOneDbContext db, IBauakteAccess access, IUserPermissions permissions, ICurrentUser currentUser, CancellationToken cancellationToken,
        [FromQuery] Guid? bauakteId = null)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        if (bauakteId is not { } b || !await access.CanReadAsync(b, cancellationToken))
        {
            return Problems.NotFound("BAUAKTE_NOT_FOUND");
        }

        var requests = await db.Set<MaterialRequest>().AsNoTracking().Where(r => r.BauakteId == b).OrderByDescending(r => r.CreatedAt).ToListAsync(cancellationToken);
        return TypedResults.Ok(await ResponsesAsync(db, requests, rights, currentUser.UserId, cancellationToken));
    }

    private static async Task<Results<Ok<MaterialRequestResponse>, ProblemHttpResult>> SaveAsync(
        Guid id, SaveMaterialRequisition request, RequestService service, IUserPermissions permissions, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        var result = await service.SaveAsync(id, request, rights, "web", cancellationToken);
        if (result.Value is not { } saved)
        {
            return Fail(result.Failure, result.Message!);
        }

        return TypedResults.Ok((await ResponsesAsync(service.Db, [saved], rights, currentUser.UserId, cancellationToken))[0]);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, EstrichOneDbContext db, IBauakteAccess access, IUserPermissions permissions, ICurrentUser currentUser, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        var request = await db.Set<MaterialRequest>().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null || !await access.CanReadAsync(request.BauakteId, cancellationToken))
        {
            return Problems.NotFound("REQUEST_NOT_FOUND");
        }

        if (!rights.Manage && request.RequestedByUserId != currentUser.UserId)
        {
            return Fail(OrderFailure.Forbidden, "Diese Anforderung zieht nur zurück, wer sie erfasst hat, oder das Büro.");
        }

        try
        {
            request.Delete(clock.GetUtcNow());
        }
        catch (InvalidOperationException exception)
        {
            return Problems.Conflict("REQUEST_NOT_EDITABLE", exception.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<MaterialRequestLineResponse>, ProblemHttpResult>> SaveLineAsync(
        Guid id, SaveShoppingLine request, RequestService service, IUserPermissions permissions, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        var result = await service.SaveLineAsync(id, request, rights, "web", cancellationToken);
        if (result.Value is not { } line)
        {
            return Fail(result.Failure, result.Message!);
        }

        var owner = await service.Db.Set<MaterialRequest>().AsNoTracking().SingleAsync(r => r.Id == line.RequestId, cancellationToken);
        return TypedResults.Ok((await ResponsesAsync(service.Db, [owner], rights, currentUser.UserId, cancellationToken))[0].Lines.Single(l => l.Id == id));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteLineAsync(Guid id, RequestService service, IUserPermissions permissions,
        CancellationToken cancellationToken)
    {
        var result = await service.DeleteLineAsync(id, await OrderRights.GetAsync(permissions, cancellationToken), cancellationToken);
        return result.Failure == OrderFailure.None ? TypedResults.NoContent() : Fail(result.Failure, result.Message!);
    }

    private static async Task<Ok<List<MaterialRequestLineView>>> LinesAsync(
        EstrichOneDbContext db, IBauakteAccess access, CancellationToken cancellationToken, [FromQuery] string? status = null, [FromQuery] Guid? bauakteId = null,
        [FromQuery] string? search = null, [FromQuery] DateOnly? neededTo = null) =>
        TypedResults.Ok(await QueryLinesAsync(db, access, status, bauakteId, search, neededTo, cancellationToken));

    internal static async Task<List<MaterialRequestLineView>> QueryLinesAsync(EstrichOneDbContext db, IBauakteAccess access, string? status, Guid? bauakteId,
        string? search, DateOnly? neededTo, CancellationToken cancellationToken)
    {
        var visible = (await access.VisibleAsync(db.Set<Bauakte>(), cancellationToken)).Select(b => b.Id);
        var query = db.Set<MaterialRequest>().AsNoTracking().Where(r => visible.Contains(r.BauakteId));
        if (bauakteId is { } b)
        {
            query = query.Where(r => r.BauakteId == b);
        }

        if (neededTo is { } to)
        {
            query = query.Where(r => r.NeededBy == null || r.NeededBy <= to);
        }

        // Die jüngsten Anforderungen zuerst begrenzen (die Ausgabe wird unten nach Termin sortiert), damit neue Zeilen nie herausfallen.
        var requests = await query.OrderByDescending(r => r.CreatedAt).Take(1000).ToListAsync(cancellationToken);
        requests.Reverse();
        var wanted = status switch
        {
            null or "" or "open" => [MaterialRequestStatus.Requested],
            "all" => Enum.GetValues<MaterialRequestStatus>(),
            _ when Enum.TryParse<MaterialRequestStatus>(status, true, out var s) => [s],
            _ => [MaterialRequestStatus.Requested],
        };
        var term = search?.Trim();
        var lines = requests.SelectMany(r => r.Lines.Where(l => wanted.Contains(l.Status)).OrderBy(l => l.Position).Select(l => (Line: l, Request: r))).ToList();
        var info = await InfoAsync(db, requests, lines.Select(l => l.Line).ToList(), cancellationToken);
        bool Match(string? value) => value?.Contains(term!, StringComparison.OrdinalIgnoreCase) == true;
        return lines.Select(x =>
        {
            var bauakte = info.Bauakten.GetValueOrDefault(x.Request.BauakteId);
            return new MaterialRequestLineView(LineResponse(x.Line, info), x.Request.Id, x.Request.BauakteId, bauakte.Number, bauakte.Title, bauakte.Address,
                info.Users.GetValueOrDefault(x.Line.CreatedByUserId ?? x.Request.RequestedByUserId), x.Request.CreatedAt, x.Line.NeededBy ?? x.Request.NeededBy,
                x.Request.Notes);
        }).Where(v => string.IsNullOrEmpty(term) || Match(v.Line.Description) || Match(v.Line.ArticleNumber) || Match(v.BauakteNumber) || Match(v.BauakteTitle)
            || Match(v.Line.OrderNumber) || Match(v.Line.OrderedFrom))
            .OrderBy(v => v.NeededBy == null).ThenBy(v => v.NeededBy).ThenBy(v => v.RequestedAt).ThenBy(v => v.Line.Position).ToList();
    }

    private static async Task<Results<Ok<int>, ProblemHttpResult>> DecideAsync(DecideRequestLinesRequest request, RequestService service,
        CancellationToken cancellationToken)
    {
        var result = await service.DecideAsync(request, cancellationToken);
        return result.Failure == OrderFailure.None ? TypedResults.Ok(result.Value) : Fail(result.Failure, result.Message!);
    }

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> OrderAsync(OrderRequestLinesRequest request, RequestService service,
        IUserPermissions permissions, CancellationToken cancellationToken)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        var result = await service.OrderAsync(request, rights, cancellationToken);
        if (result.Value is not { } order)
        {
            return Fail(result.Failure, result.Message!);
        }

        return TypedResults.Ok((await OrderEndpoints.ToResponsesAsync(service.Db, [order], rights, cancellationToken, withHistory: true))[0]);
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> PdfAsync(
        EstrichOneDbContext db, IBauakteAccess access, IUserPermissions permissions, MaterialListPdf pdf, HttpContext http, CancellationToken cancellationToken,
        [FromQuery] Guid? bauakteId = null, [FromQuery] string? status = null, [FromQuery] string? search = null, [FromQuery] DateOnly? neededTo = null)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        if (bauakteId is { } b && !await access.CanReadAsync(b, cancellationToken))
        {
            return Problems.NotFound("BAUAKTE_NOT_FOUND");
        }

        if (bauakteId is null && !rights.Read)
        {
            return Fail(OrderFailure.Forbidden, "Die Kommissionierliste steht mit dem Recht „Material sehen“ bereit.");
        }

        var lines = await QueryLinesAsync(db, access, bauakteId is null ? status : status ?? "all", bauakteId, search, neededTo, cancellationToken);
        var (bytes, name) = await pdf.RenderAsync(bauakteId, lines, cancellationToken);
        // Anzeige im Rahmen derselben Herkunft (PDF-Vorschau im Web); immer frisch, nie aus einem Zwischenspeicher (Browser, App, Proxy).
        http.Items[EstrichOne.Api.Infrastructure.Http.SecurityHeadersMiddleware.AllowSameOriginFramingKey] = true;
        http.Response.Headers.CacheControl = "private, no-store";
        var disposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(name);
        http.Response.Headers.ContentDisposition = disposition.ToString();
        return TypedResults.File(bytes, "application/pdf");
    }

    private static ProblemHttpResult Fail(OrderFailure failure, string message) => failure switch
    {
        OrderFailure.NotFound => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Nicht gefunden", detail: message,
            extensions: new Dictionary<string, object?> { ["code"] = "REQUEST_NOT_FOUND" }),
        OrderFailure.Forbidden => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Nicht erlaubt", detail: message,
            extensions: new Dictionary<string, object?> { ["code"] = "PERMISSION_DENIED" }),
        OrderFailure.NotEditable => Problems.Conflict("REQUEST_NOT_EDITABLE", message),
        _ => Problems.Validation(message),
    };

    internal sealed record Lookup(
        IReadOnlyDictionary<Guid, (string? Number, string Title, string? Address)> Bauakten, IReadOnlyDictionary<Guid, string> Users,
        IReadOnlyDictionary<Guid, (string Number, OrderStatus Status, DateOnly? Delivery, string Supplier)> Orders);

    private static async Task<Lookup> InfoAsync(EstrichOneDbContext db, IReadOnlyList<MaterialRequest> requests, IReadOnlyList<MaterialRequestLine> lines,
        CancellationToken cancellationToken)
    {
        var bauakteIds = requests.Select(r => r.BauakteId).Distinct().ToList();
        var userIds = requests.Select(r => r.RequestedByUserId).Concat(lines.Select(l => l.CreatedByUserId).OfType<Guid>())
            .Concat(lines.SelectMany(l => l.History).Select(e => e.UserId).OfType<Guid>()).Distinct().ToList();
        var orderIds = lines.Select(l => l.OrderId).OfType<Guid>().Distinct().ToList();
        var bauakten = (await db.Set<Bauakte>().AsNoTracking().Where(b => bauakteIds.Contains(b.Id))
                .Select(b => new { b.Id, b.Number, b.Title, b.Street, b.PostalCode, b.City }).ToListAsync(cancellationToken))
            .ToDictionary(b => b.Id, b => (b.Number, b.Title, (string?)string.Join(", ", new[] { b.Street, $"{b.PostalCode} {b.City}".Trim() }
                .Where(v => !string.IsNullOrWhiteSpace(v)))));
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
        var orders = (await db.Set<MaterialOrder>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(o => orderIds.Contains(o.Id))
                .Select(o => new { o.Id, o.Number, o.Status, o.DeliveryDate, o.SupplierId }).ToListAsync(cancellationToken));
        var supplierIds = orders.Select(o => o.SupplierId).Distinct().ToList();
        var suppliers = await db.Set<Supplier>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(s => supplierIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        return new(bauakten, users, orders.ToDictionary(o => o.Id, o => (o.Number, o.Status, o.DeliveryDate, suppliers.GetValueOrDefault(o.SupplierId) ?? "Lieferant")));
    }

    private static MaterialRequestLineResponse LineResponse(MaterialRequestLine l, Lookup info)
    {
        var order = l.OrderId is { } o && info.Orders.TryGetValue(o, out var x) ? x : ((string, OrderStatus, DateOnly?, string)?)null;
        return new MaterialRequestLineResponse(l.Id, l.Position, l.CatalogItemId, l.MaterialId, l.ArticleNumber, l.Description, l.Quantity, l.Unit, l.Notes,
            l.Status, MaterialRequest.Labels.Of(l.Status), l.CatalogItemId is not null ? "lexware" : l.MaterialId is not null ? "material" : "free", l.OrderId,
            order?.Item1, order?.Item2, order?.Item3, l.DecisionNote, order?.Item4, l.NeededBy,
            l.CreatedByUserId is { } u ? info.Users.GetValueOrDefault(u) : null, l.DeliveryMode, l.PhotoFileId,
            l.History.Select(e => new MaterialLineEventResponse(e.Status, MaterialRequest.Labels.Of(e.Status), e.At,
                e.UserId is { } by ? info.Users.GetValueOrDefault(by) : null, e.Note)).ToList(), l.OrderedFrom);
    }

    internal static async Task<List<MaterialRequestResponse>> ResponsesAsync(EstrichOneDbContext db, IReadOnlyList<MaterialRequest> requests, OrderRights rights,
        Guid userId, CancellationToken cancellationToken)
    {
        var info = await InfoAsync(db, requests, requests.SelectMany(r => r.Lines).ToList(), cancellationToken);
        return requests.Select(r =>
        {
            var bauakte = info.Bauakten.GetValueOrDefault(r.BauakteId);
            return new MaterialRequestResponse(r.Id, r.BauakteId, bauakte.Number, bauakte.Title, r.RequestedByUserId, info.Users.GetValueOrDefault(r.RequestedByUserId),
                r.CreatedAt, r.NeededBy, r.Notes, r.Source, r.Lines.OrderBy(l => l.Position).Select(l => LineResponse(l, info)).ToList(),
                r.IsOpen && (rights.Manage || (rights.Request && r.RequestedByUserId == userId)), r.Version);
        }).ToList();
    }
}

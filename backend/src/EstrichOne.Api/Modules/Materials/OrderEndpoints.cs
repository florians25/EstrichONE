using System.ComponentModel.DataAnnotations;
using System.Globalization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Lexware.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>Bestellposition.</summary>
/// <param name="Source"><c>lexware</c> (Artikel aus Lexware Office), <c>material</c> (Materialstamm) oder <c>free</c> (freie Position).</param>
/// <param name="ReceivedQuantity">Bisher eingegangene Menge (Wareneingang).</param>
public sealed record OrderLineResponse(
    Guid Id, int Position, Guid? MaterialId, string? ArticleNumber, string Description, decimal Quantity, string Unit, decimal? UnitPrice,
    decimal? Total, Guid? CatalogItemId = null, string Source = "free", decimal ReceivedQuantity = 0, Guid? RequestLineId = null,
    Guid? RequestBauakteId = null, string? RequestBauakte = null);

/// <summary>Eintrag im Verlauf einer Bestellung.</summary>
/// <param name="Kind"><c>created</c>, <c>sent</c>, <c>status</c>, <c>received</c>.</param>
public sealed record OrderEventResponse(DateTimeOffset At, string Kind, string Text, string? UserName);

/// <param name="History">Verlauf (nur beim Abruf einer einzelnen Bestellung).</param>
/// <param name="CanEdit">Darf der Benutzer diese Bestellung ändern (Entwurf aus der Bauakte oder Recht „Material bestellen“)?</param>
public sealed record OrderResponse(
    Guid Id, string Number, OrderStatus Status, Guid SupplierId, string SupplierName, string? SupplierCustomerNumber, string? SupplierEmail,
    string? SupplierPhone, Guid? BauakteId, string? BauakteNumber, string? BauakteTitle, DateOnly? DeliveryDate, string? DeliveryTime,
    string? DeliveryStreet, string? DeliveryPostalCode, string? DeliveryCity, string? SiteContact, string? Notes, IReadOnlyList<OrderLineResponse> Lines,
    decimal? Total, Guid CreatedByUserId, string? CreatedByName, DateTimeOffset? OrderedAt, DateTimeOffset? DeliveredAt, DateTimeOffset UpdatedAt,
    long Version, DeliveryTarget DeliveryTarget = DeliveryTarget.Other, string? SupplierReference = null, string? ShippingMethod = null,
    string Source = "web", DateTimeOffset? SentAt = null, string? SentTo = null, string? SupplierContactName = null, string StatusText = "",
    IReadOnlyList<OrderEventResponse>? History = null, bool CanEdit = false);

public sealed record SaveOrderLineRequest(
    [property: Required] Guid Id,
    Guid? MaterialId,
    [property: Required, MaxLength(300)] string Description,
    [property: Range(0.001, 1_000_000)] decimal Quantity,
    [property: Required, MaxLength(20)] string Unit,
    [property: Range(0, 1_000_000)] decimal? UnitPrice = null,
    Guid? CatalogItemId = null,
    [property: MaxLength(50)] string? ArticleNumber = null);

/// <param name="DeliveryTarget">
/// <c>site</c>: Baustelle der Bauakte, <c>warehouse</c>: Lager (Einstellungen, sonst Firmenanschrift), <c>other</c>: die angegebene Adresse.
/// Leer (ältere Clients): mit Bauakte und ohne Adresse die Baustelle.
/// </param>
public sealed record SaveOrderRequest(
    [property: Required] Guid Id,
    [property: Required] Guid SupplierId,
    Guid? BauakteId = null,
    DateOnly? DeliveryDate = null,
    [property: MaxLength(50)] string? DeliveryTime = null,
    [property: MaxLength(200)] string? DeliveryStreet = null,
    [property: MaxLength(10)] string? DeliveryPostalCode = null,
    [property: MaxLength(100)] string? DeliveryCity = null,
    [property: MaxLength(200)] string? SiteContact = null,
    [property: MaxLength(4000)] string? Notes = null,
    IReadOnlyList<SaveOrderLineRequest>? Lines = null,
    DeliveryTarget? DeliveryTarget = null,
    [property: MaxLength(100)] string? SupplierReference = null,
    [property: MaxLength(100)] string? ShippingMethod = null);

public sealed record SetOrderStatusRequest(OrderStatus Status);

/// <summary>Bestellung an den Lieferanten senden.</summary>
/// <param name="SendEmail">true: per E-Mail mit Bestell-PDF im Anhang; false: nur als bestellt markieren (z. B. telefonisch bestellt).</param>
public sealed record SendOrderRequest(
    bool SendEmail = true,
    [property: MaxLength(320)] string? To = null,
    [property: MaxLength(300)] string? Subject = null,
    [property: MaxLength(20000)] string? Body = null,
    [property: MaxLength(254)] string? SenderAddress = null);

/// <param name="MailId">Eintrag im Versandprotokoll (Einstellungen, E-Mail).</param>
public sealed record SendOrderResponse(OrderResponse Order, bool Emailed, Guid? MailId, string? FileName);

/// <summary>Vorbelegung der Bestellmail: Empfänger aus dem Lieferanten, Betreff und Text aus der Vorlage „Bestellung an Lieferanten“.</summary>
/// <param name="Senders">Auswahl „Senden als“ (Anzeigename immer der Betrieb).</param>
public sealed record OrderMailDraft(string? To, string Subject, string Body, string FileName, bool MailConfigured,
    IReadOnlyList<MailSenderOption>? Senders = null);

public sealed record ReceiveOrderLineRequest([property: Required] Guid LineId, [property: Range(0, 1_000_000)] decimal Quantity);

/// <param name="Complete">Bestellung als vollständig geliefert abschließen, auch wenn Mengen fehlen.</param>
public sealed record ReceiveOrderRequest(IReadOnlyList<ReceiveOrderLineRequest> Lines, bool Complete = false, [property: MaxLength(500)] string? Note = null);

public sealed record OrderSupplierOption(Guid Id, string Name, string? Number, string? CustomerNumber, string? ContactName, string? Email, string? Phone,
    string? OrderNotes);

/// <summary>Artikel zur Auswahl in Bestellungen.</summary>
/// <param name="Source"><c>lexware</c> (Artikel und Leistungen, abgeglichen mit Lexware Office) oder <c>material</c> (Materialstamm).</param>
/// <param name="Price">Einkaufspreis aus dem Materialstamm (Verkaufspreise aus Lexware Office werden nicht übernommen); nur mit „Material sehen“
/// oder „Material bestellen“, wer nur anfordern darf, erhält keinen Preis.</param>
public sealed record OrderArticle(Guid Id, string Source, string Name, string? ArticleNumber, string? Description, string Unit, decimal? Price,
    Guid? SupplierId, string? SupplierName);

/// <summary>Auswahl für Bestellungen (auch für die Apps zum Zwischenspeichern).</summary>
/// <param name="Source"><c>lexware</c> (Material ausschließlich aus Lexware Office), <c>materials</c> oder <c>both</c>.</param>
/// <param name="AllowFreeLines">Freie Positionen ohne Artikel erlaubt.</param>
/// <param name="LexwareOnlyRequested">Schalter „Material ausschließlich aus Lexware Office“ an, aber Lexware Office oder Artikelabgleich aus.</param>
public sealed record OrderCatalogResponse(string Source, bool AllowFreeLines, bool LexwareOnlyRequested, IReadOnlyList<OrderSupplierOption> Suppliers,
    IReadOnlyList<OrderArticle> Articles, OrderAddress Warehouse, bool MailConfigured, IReadOnlyList<string> ShippingMethods, bool CanManage);

/// <summary>Materialbestellungen (AP-20): Entwurf, Bestellt, Bestätigt, Teilweise geliefert, Geliefert, Storniert.</summary>
internal static class OrderEndpoints
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly string[] Shipping = ["Lieferung frei Baustelle", "Lieferung mit Kranentladung", "Lieferung ins Lager", "Abholung", "Spedition"];

    public static void Map(IEndpointRouteBuilder api)
    {
        var orders = api.MapGroup("/material-orders").WithTags("Material").RequireModule(AppModules.Orders);
        orders.MapGet("/", ListAsync).WithName("ListMaterialOrders")
            .WithSummary("Bestellungen; open=true nur Bestellt, Bestätigt, Teilweise geliefert; from/to auf den Liefertag")
            .RequirePermission(Permissions.MaterialsRead);
        orders.MapGet("/catalog", CatalogAsync).WithName("GetMaterialOrderCatalog")
            .WithSummary("Lieferanten und Artikel für Bestellungen je nach Einstellung (Lexware Office, Materialstamm oder beides); search sucht in Name und Artikelnummer")
            .RequireAnyPermission(Permissions.MaterialsRead, Permissions.MaterialsRequest);
        orders.MapGet("/{id:guid}", GetAsync).WithName("GetMaterialOrder").ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.MaterialsRead);
        orders.MapPut("/{id:guid}", SaveAsync).WithName("SaveMaterialOrder").WithSummary("Bestellung anlegen oder ändern (mit allen Positionen)")
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.MaterialsManage);
        orders.MapPost("/{id:guid}/status", SetStatusAsync).WithName("SetMaterialOrderStatus")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).RequirePermission(Permissions.MaterialsManage);
        orders.MapGet("/{id:guid}/mail", MailDraftAsync).WithName("GetMaterialOrderMail")
            .WithSummary("Vorbelegung der Bestellmail (Empfänger, Betreff, Text, Dateiname des PDF)").ProducesProblem(StatusCodes.Status404NotFound)
            .RequirePermission(Permissions.MaterialsManage);
        orders.MapPost("/{id:guid}/send", SendAsync).WithName("SendMaterialOrder")
            .WithSummary("Bestellen: per E-Mail mit Bestell-PDF im Anhang an den Lieferanten (oder nur als bestellt markieren); bei bestellten Bestellungen erneut senden")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.MaterialsManage);
        orders.MapPost("/{id:guid}/receipts", ReceiveAsync).WithName("ReceiveMaterialOrder")
            .WithSummary("Wareneingang erfassen: gelieferte Mengen je Position; danach Teilweise geliefert oder Geliefert")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequirePermission(Permissions.MaterialsManage);
        orders.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteMaterialOrder").WithSummary("Entwurf oder stornierte Bestellung löschen")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .RequirePermission(Permissions.MaterialsManage);
    }

    private static async Task<Results<Ok<List<OrderResponse>>, ProblemHttpResult>> ListAsync(
        EstrichOneDbContext db, IBauakteAccess access, IUserPermissions permissions, CancellationToken cancellationToken,
        [FromQuery] string? status = null, [FromQuery] bool open = false, [FromQuery] Guid? supplierId = null, [FromQuery] Guid? bauakteId = null,
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null, [FromQuery] string? search = null, [FromQuery] int? limit = null)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        var visible = (await access.VisibleAsync(db.Set<Bauakte>(), cancellationToken)).Select(b => b.Id);
        var query = db.Set<MaterialOrder>().AsNoTracking().Where(o => o.BauakteId == null || visible.Contains(o.BauakteId.Value));
        if (Enum.TryParse<OrderStatus>(status, ignoreCase: true, out var s))
        {
            query = query.Where(o => o.Status == s);
        }

        if (open)
        {
            query = query.Where(o => MaterialOrder.OpenStatuses.Contains(o.Status));
        }

        if (supplierId is { } supplier)
        {
            query = query.Where(o => o.SupplierId == supplier);
        }

        if (bauakteId is { } bauakte)
        {
            query = query.Where(o => o.BauakteId == bauakte);
        }

        if (from is { } f)
        {
            query = query.Where(o => o.DeliveryDate >= f);
        }

        if (to is { } t)
        {
            query = query.Where(o => o.DeliveryDate <= t);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            var suppliers = db.Set<Supplier>().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(x => EF.Functions.ILike(x.Name, pattern)).Select(x => x.Id);
            query = query.Where(o => EF.Functions.ILike(o.Number, pattern)
                || (o.Notes != null && EF.Functions.ILike(o.Notes, pattern))
                || (o.DeliveryCity != null && EF.Functions.ILike(o.DeliveryCity, pattern))
                || suppliers.Contains(o.SupplierId)
                || o.Lines.Any(l => EF.Functions.ILike(l.Description, pattern) || (l.ArticleNumber != null && EF.Functions.ILike(l.ArticleNumber, pattern))));
        }

        var rows = await query.OrderBy(o => o.DeliveryDate == null).ThenByDescending(o => o.DeliveryDate).ThenByDescending(o => o.Number)
            .Take(Math.Clamp(limit ?? 200, 1, 500)).ToListAsync(cancellationToken);
        return TypedResults.Ok(await ToResponsesAsync(db, rows, rights, cancellationToken));
    }

    private static async Task<Ok<OrderCatalogResponse>> CatalogAsync(
        OrderService service, ILexwareArticleDirectory lexware, ISystemSettings settings, IMailService mail, IUserPermissions permissions,
        CancellationToken cancellationToken, [FromQuery] string? search = null, [FromQuery] int? limit = null)
    {
        var db = service.Db;
        var (source, allowFree, materialSettings) = await service.SourceAsync(cancellationToken);
        var all = await settings.GetAsync(cancellationToken);
        var take = Math.Clamp(limit ?? 2000, 1, 5000);
        var supplierRows = await db.Set<Supplier>().AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Name).ToListAsync(cancellationToken);
        var supplierNames = supplierRows.ToDictionary(s => s.Id, s => s.Name);
        var articles = new List<OrderArticle>();
        var pattern = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%";

        if (source is OrderSources.Lexware or OrderSources.Both)
        {
            var found = await lexware.SearchAsync(search, take, cancellationToken);
            if (source == OrderSources.Lexware)
            {
                // Ausschließlich abgeglichene Artikel aus Lexware Office.
                found = found.Where(a => a.Linked).ToList();
            }

            var linkedIds = found.Select(a => a.MaterialId).OfType<Guid>().Distinct().ToList();
            var linked = await db.Set<Material>().AsNoTracking().Where(m => linkedIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, cancellationToken);
            articles.AddRange(found.Select(a =>
            {
                var material = a.MaterialId is { } m ? linked.GetValueOrDefault(m) : null;
                var supplierId = material?.SupplierId;
                return new OrderArticle(a.Id, "lexware", a.Title, a.ArticleNumber, a.Description, a.Unit ?? material?.Unit ?? "Stk", material?.Price,
                    supplierId, supplierId is { } sid ? supplierNames.GetValueOrDefault(sid) : null);
            }));
        }

        if (source is OrderSources.Materials or OrderSources.Both)
        {
            var query = db.Set<Material>().AsNoTracking().Where(m => m.IsActive);
            if (pattern is not null)
            {
                query = query.Where(m => EF.Functions.ILike(m.Name, pattern) || (m.ArticleNumber != null && EF.Functions.ILike(m.ArticleNumber, pattern))
                    || (m.Number != null && EF.Functions.ILike(m.Number, pattern)));
            }

            var materials = await query.OrderBy(m => m.Name).Take(take).ToListAsync(cancellationToken);
            articles.AddRange(materials.Select(m => new OrderArticle(m.Id, "material", m.Name, m.ArticleNumber, m.Notes, m.Unit, m.Price, m.SupplierId,
                m.SupplierId is { } sid ? supplierNames.GetValueOrDefault(sid) : null)));
        }

        if (pattern is not null)
        {
            // Lieferant als Suchbegriff: Artikel dieses Lieferanten.
            var term = search!.Trim();
            var bySupplier = supplierRows.Where(s => s.Name.Contains(term, StringComparison.OrdinalIgnoreCase)).Select(s => s.Id).ToHashSet();
            if (bySupplier.Count > 0 && source is OrderSources.Materials or OrderSources.Both)
            {
                var more = await db.Set<Material>().AsNoTracking().Where(m => m.IsActive && m.SupplierId != null && bySupplier.Contains(m.SupplierId.Value))
                    .OrderBy(m => m.Name).Take(take).ToListAsync(cancellationToken);
                articles.AddRange(more.Where(m => articles.All(a => a.Id != m.Id)).Select(m => new OrderArticle(m.Id, "material", m.Name, m.ArticleNumber,
                    m.Notes, m.Unit, m.Price, m.SupplierId, supplierNames.GetValueOrDefault(m.SupplierId!.Value))));
            }
        }

        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        return TypedResults.Ok(new OrderCatalogResponse(source, allowFree, materialSettings.OrdersFromLexwareOnly && source != OrderSources.Lexware,
            supplierRows.Select(s => new OrderSupplierOption(s.Id, s.Name, s.Number, s.CustomerNumber, s.ContactName, s.Email, s.Phone, s.OrderNotes)).ToList(),
            articles.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Take(take)
                .Select(a => rights.Read || rights.Manage ? a : a with { Price = null }).ToList(),
            await service.WarehouseAsync(cancellationToken), await mail.IsConfiguredAsync(cancellationToken), Shipping, rights.Manage));
    }

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> GetAsync(
        Guid id, EstrichOneDbContext db, IBauakteAccess access, IUserPermissions permissions, CancellationToken cancellationToken)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        var order = await db.Set<MaterialOrder>().AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null || !await VisibleAsync(order, rights, access, cancellationToken))
        {
            return Problems.NotFound("ORDER_NOT_FOUND");
        }

        return TypedResults.Ok((await ToResponsesAsync(db, [order], rights, cancellationToken, withHistory: true))[0]);
    }

    private static async Task<bool> VisibleAsync(MaterialOrder order, OrderRights rights, IBauakteAccess access, CancellationToken cancellationToken) =>
        order.BauakteId is { } b ? await access.CanReadAsync(b, cancellationToken) : rights.Read || rights.Manage;

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> SaveAsync(
        Guid id, SaveOrderRequest request, OrderService service, RequestLinks links, IUserPermissions permissions, CancellationToken cancellationToken)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        var result = await service.SaveAsync(id, request, rights, "web", cancellationToken);
        if (result.Order is { } saved)
        {
            // Entfernte Positionen: Anforderung wieder offen.
            await links.SyncAsync(saved, cancellationToken);
            await service.Db.SaveChangesAsync(cancellationToken);
        }

        if (result.Order is not { } order)
        {
            return result.Failure switch
            {
                OrderFailure.NotFound => Problems.NotFound("ORDER_NOT_FOUND"),
                OrderFailure.NotEditable => Problems.Conflict("ORDER_NOT_EDITABLE", result.Message!),
                OrderFailure.Forbidden => Forbidden(result.Message!),
                _ => Problems.Validation(result.Message!),
            };
        }

        return TypedResults.Ok((await ToResponsesAsync(service.Db, [order], rights, cancellationToken, withHistory: true))[0]);
    }

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> SetStatusAsync(
        Guid id, SetOrderStatusRequest request, OrderService service, IBauakteAccess access, OrderPdf pdf, ICurrentUser currentUser,
        IUserPermissions permissions, RequestLinks links, CancellationToken cancellationToken)
    {
        var db = service.Db;
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        var order = await db.Set<MaterialOrder>().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null || !await VisibleAsync(order, rights, access, cancellationToken))
        {
            return Problems.NotFound("ORDER_NOT_FOUND");
        }

        var before = order.Status;
        try
        {
            order.ChangeStatus(request.Status, service.Clock.GetUtcNow());
        }
        catch (InvalidOperationException exception)
        {
            return Problems.Conflict("ORDER_STATUS_CONFLICT", exception.Message);
        }

        if (before != order.Status)
        {
            var supplier = await SupplierNameAsync(db, order.SupplierId, cancellationToken);
            var text = request.Status == OrderStatus.Ordered && before == OrderStatus.Draft
                ? "Als bestellt markiert (ohne E-Mail)."
                : $"Status von „{MaterialOrder.Labels.Of(before)}“ auf „{MaterialOrder.Labels.Of(order.Status)}“ gesetzt.";
            service.AddEvent(order, "status", text);
            service.RecordHistory(order, OrderHistoryActions.StatusChanged, supplier, new Dictionary<string, string?>
            {
                ["from"] = before.ToString(), ["to"] = order.Status.ToString(),
            });
        }

        if (request.Status == OrderStatus.Ordered && before == OrderStatus.Draft)
        {
            // Bestellt: Bestellschein automatisch zur Bauakte.
            await pdf.StoreAsync(order, await pdf.RenderAsync(order, cancellationToken), currentUser.UserId, cancellationToken);
        }

        await links.SyncAsync(order, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await ToResponsesAsync(db, [order], rights, cancellationToken, withHistory: true))[0]);
    }

    private static async Task<(MaterialOrder? Order, OrderRights Rights, ProblemHttpResult? Problem)> LoadForWriteAsync(
        Guid id, EstrichOneDbContext db, IBauakteAccess access, IUserPermissions permissions, CancellationToken cancellationToken)
    {
        var rights = await OrderRights.GetAsync(permissions, cancellationToken);
        var order = await db.Set<MaterialOrder>().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null || !await VisibleAsync(order, rights, access, cancellationToken))
        {
            return (null, rights, Problems.NotFound("ORDER_NOT_FOUND"));
        }

        return (order, rights, null);
    }

    private static async Task<Results<Ok<OrderMailDraft>, ProblemHttpResult>> MailDraftAsync(
        Guid id, OrderService service, OrderMail mail, IBauakteAccess access, IUserPermissions permissions, CancellationToken cancellationToken)
    {
        var (order, _, problem) = await LoadForWriteAsync(id, service.Db, access, permissions, cancellationToken);
        if (order is null)
        {
            return problem!;
        }

        return TypedResults.Ok(await mail.DraftAsync(order, cancellationToken));
    }

    private static async Task<Results<Ok<SendOrderResponse>, ProblemHttpResult>> SendAsync(
        Guid id, SendOrderRequest request, OrderService service, OrderMail mail, OrderPdf pdf, IBauakteAccess access, ICurrentUser currentUser,
        IUserPermissions permissions, CancellationToken cancellationToken)
    {
        var db = service.Db;
        var (order, rights, problem) = await LoadForWriteAsync(id, db, access, permissions, cancellationToken);
        if (order is null)
        {
            return problem!;
        }

        if (order.Lines.Count == 0)
        {
            return Problems.Conflict("ORDER_EMPTY", "Bitte zuerst mindestens eine Position erfassen.");
        }

        if (order.Status is OrderStatus.Delivered or OrderStatus.Cancelled)
        {
            return Problems.Conflict("ORDER_STATUS_CONFLICT", "Gelieferte oder stornierte Bestellungen werden nicht mehr gesendet.");
        }

        if (!request.SendEmail && order.Status != OrderStatus.Draft)
        {
            return Problems.Conflict("ORDER_STATUS_CONFLICT", "Die Bestellung ist bereits bestellt.");
        }

        var supplier = await db.Set<Supplier>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).SingleAsync(s => s.Id == order.SupplierId, cancellationToken);
        var to = (request.To ?? supplier.Email)?.Trim();
        if (request.SendEmail)
        {
            if (!await mail.ConfiguredAsync(cancellationToken))
            {
                return Problems.Conflict("MAIL_NOT_CONFIGURED",
                    "Für den Versand fehlt das E-Mail-Konto (Einstellungen, E-Mail). Sie können die Bestellung als bestellt markieren und selbst senden.");
            }

            if (string.IsNullOrWhiteSpace(to) || !new EmailAddressAttribute().IsValid(to))
            {
                return Problems.Validation("Bitte eine gültige E-Mail-Adresse des Lieferanten angeben.");
            }
        }

        var now = service.Clock.GetUtcNow();
        var first = order.Status == OrderStatus.Draft;
        if (first)
        {
            order.ChangeStatus(OrderStatus.Ordered, now);
        }

        var bytes = await pdf.RenderAsync(order, cancellationToken);
        Guid? mailId = null;
        string? fileName = null;
        if (request.SendEmail)
        {
            var draft = await mail.DraftAsync(order, cancellationToken);
            fileName = draft.FileName;
            try
            {
                mailId = await mail.QueueAsync(order, to!, request.Subject ?? draft.Subject, request.Body ?? draft.Body, fileName, bytes,
                    string.IsNullOrWhiteSpace(request.SenderAddress) ? null : request.SenderAddress.Trim(), cancellationToken);
            }
            catch (ArgumentException exception)
            {
                return Problems.Validation(exception.Message);
            }

            order.MarkSent(to!, now);
            service.AddEvent(order, "sent", $"{(first ? "Per E-Mail bestellt" : "Erneut per E-Mail gesendet")} an {to} (Anhang {fileName}).");
            service.RecordHistory(order, OrderHistoryActions.Sent, supplier.Name, new Dictionary<string, string?> { ["to"] = to, ["file"] = fileName });
        }
        else
        {
            service.AddEvent(order, "status", "Als bestellt markiert (ohne E-Mail).");
            service.RecordHistory(order, OrderHistoryActions.StatusChanged, supplier.Name, new Dictionary<string, string?>
            {
                ["from"] = OrderStatus.Draft.ToString(), ["to"] = OrderStatus.Ordered.ToString(),
            });
        }

        // Gesendete Fassung zur Bauakte (Büro, Bestellungen).
        await pdf.StoreAsync(order, bytes, currentUser.UserId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new SendOrderResponse((await ToResponsesAsync(db, [order], rights, cancellationToken, withHistory: true))[0],
            request.SendEmail, mailId, fileName));
    }

    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> ReceiveAsync(
        Guid id, ReceiveOrderRequest request, OrderService service, IBauakteAccess access, IUserPermissions permissions, RequestLinks links,
        CancellationToken cancellationToken)
    {
        var db = service.Db;
        var (order, rights, problem) = await LoadForWriteAsync(id, db, access, permissions, cancellationToken);
        if (order is null)
        {
            return problem!;
        }

        var quantities = (request.Lines ?? []).Where(l => l.Quantity > 0).GroupBy(l => l.LineId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        if (quantities.Count == 0 && !request.Complete)
        {
            return Problems.Validation("Bitte mindestens eine gelieferte Menge angeben.");
        }

        try
        {
            order.Receive(quantities, request.Complete, service.Clock.GetUtcNow());
        }
        catch (ArgumentException exception)
        {
            return Problems.Validation(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Problems.Conflict("ORDER_STATUS_CONFLICT", exception.Message);
        }

        var parts = order.Lines.Where(l => quantities.ContainsKey(l.Id)).OrderBy(l => l.Position)
            .Select(l => $"{Quantity(quantities[l.Id])} {l.Unit} {l.Description}").ToList();
        var state = MaterialOrder.Labels.Of(order.Status);
        var text = $"Wareneingang erfasst{(parts.Count > 0 ? $": {string.Join(", ", parts)}" : string.Empty)}. Stand: {state}."
            + (string.IsNullOrWhiteSpace(request.Note) ? string.Empty : $" Bemerkung: {request.Note.Trim()}");
        service.AddEvent(order, "received", text);
        service.RecordHistory(order, OrderHistoryActions.Received, await SupplierNameAsync(db, order.SupplierId, cancellationToken),
            new Dictionary<string, string?> { ["state"] = state });
        await links.SyncAsync(order, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok((await ToResponsesAsync(db, [order], rights, cancellationToken, withHistory: true))[0]);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, EstrichOneDbContext db, IBauakteAccess access, IUserPermissions permissions, TimeProvider clock, RequestLinks links,
        CancellationToken cancellationToken)
    {
        var (order, rights, problem) = await LoadForWriteAsync(id, db, access, permissions, cancellationToken);
        if (order is null)
        {
            return problem!;
        }

        try
        {
            order.Delete(clock.GetUtcNow());
        }
        catch (InvalidOperationException exception)
        {
            return Problems.Conflict("ORDER_STATUS_CONFLICT", exception.Message);
        }

        await links.SyncAsync(order, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    internal static string Quantity(decimal value) => value.ToString(value % 1 == 0 ? "N0" : "N2", German);

    private static async Task<string> SupplierNameAsync(EstrichOneDbContext db, Guid id, CancellationToken cancellationToken) =>
        await db.Set<Supplier>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(s => s.Id == id).Select(s => s.Name)
            .SingleOrDefaultAsync(cancellationToken) ?? "Lieferant";

    private static ProblemHttpResult Forbidden(string detail) => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Nicht erlaubt",
        detail: detail, extensions: new Dictionary<string, object?> { ["code"] = "PERMISSION_DENIED" });

    internal static async Task<List<OrderResponse>> ToResponsesAsync(EstrichOneDbContext db, IReadOnlyList<MaterialOrder> orders, OrderRights rights,
        CancellationToken cancellationToken, bool withHistory = false)
    {
        var supplierIds = orders.Select(o => o.SupplierId).Distinct().ToList();
        var bauakteIds = orders.Select(o => o.BauakteId).OfType<Guid>().Distinct().ToList();
        var materialIds = orders.SelectMany(o => o.Lines).Select(l => l.MaterialId).OfType<Guid>().Distinct().ToList();
        var suppliers = await db.Set<Supplier>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(s => supplierIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellationToken);
        var bauakten = await db.Set<Bauakte>().AsNoTracking().Where(b => bauakteIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, b => (b.Number, b.Title), cancellationToken);
        var articles = await db.Set<Material>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(m => materialIds.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => m.ArticleNumber, cancellationToken);
        var orderIds = orders.Select(o => o.Id).ToList();
        var events = withHistory
            ? await db.Set<MaterialOrderEvent>().AsNoTracking().Where(e => orderIds.Contains(e.OrderId)).OrderByDescending(e => e.At).ThenByDescending(e => e.Id).ToListAsync(cancellationToken)
            : [];
        var requestLineIds = orders.SelectMany(o => o.Lines).Select(l => l.RequestLineId).OfType<Guid>().Distinct().ToList();
        var requested = requestLineIds.Count == 0 ? []
            : await db.Set<MaterialRequestLine>().AsNoTracking().Where(l => requestLineIds.Contains(l.Id))
                .Join(db.Set<MaterialRequest>().IgnoreQueryFilters([QueryFilters.NotDeleted]), l => l.RequestId, r => r.Id, (l, r) => new { l.Id, r.BauakteId })
                .Join(db.Set<Bauakte>(), x => x.BauakteId, b => b.Id, (x, b) => new { x.Id, x.BauakteId, b.Number, b.Title })
                .ToDictionaryAsync(x => x.Id, x => (x.BauakteId, Text: $"{x.Number} {x.Title}".Trim()), cancellationToken);
        var userIds = orders.Select(o => o.CreatedByUserId).Concat(events.Select(e => e.UserId).OfType<Guid>()).Distinct().ToList();
        var users = await db.Set<User>().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        return orders.Select(o =>
        {
            var supplier = suppliers[o.SupplierId];
            var lines = o.Lines.OrderBy(l => l.Position).Select(l => new OrderLineResponse(l.Id, l.Position, l.MaterialId,
                l.ArticleNumber ?? (l.MaterialId is { } mid ? articles.GetValueOrDefault(mid) : null), l.Description, l.Quantity, l.Unit, l.UnitPrice,
                l.UnitPrice is { } price ? Math.Round(price * l.Quantity, 2) : null, l.CatalogItemId,
                l.CatalogItemId is not null ? "lexware" : l.MaterialId is not null ? "material" : "free", l.ReceivedQuantity, l.RequestLineId,
                l.RequestLineId is { } rl && requested.TryGetValue(rl, out var rq) ? rq.BauakteId : null,
                l.RequestLineId is { } rl2 && requested.TryGetValue(rl2, out var rq2) ? rq2.Text : null)).ToList();
            var priced = lines.Where(l => l.Total is not null).ToList();
            var bauakte = o.BauakteId is { } bid && bauakten.TryGetValue(bid, out var x) ? x : ((string?)null, (string?)null);
            var history = withHistory
                ? events.Where(e => e.OrderId == o.Id).Select(e => new OrderEventResponse(e.At, e.Kind, e.Text, e.UserId is { } u ? users.GetValueOrDefault(u) : null))
                    .ToList()
                : null;
            var canEdit = o.IsEditable && rights.Manage;
            return new OrderResponse(o.Id, o.Number, o.Status, o.SupplierId, supplier.Name, supplier.CustomerNumber, supplier.Email, supplier.Phone,
                o.BauakteId, bauakte.Item1, bauakte.Item2, o.DeliveryDate, o.DeliveryTime, o.DeliveryStreet, o.DeliveryPostalCode, o.DeliveryCity,
                o.SiteContact, o.Notes, lines, priced.Count == 0 ? null : priced.Sum(l => l.Total!.Value), o.CreatedByUserId,
                users.GetValueOrDefault(o.CreatedByUserId), o.OrderedAt, o.DeliveredAt, o.UpdatedAt, o.Version, o.DeliveryTarget, o.SupplierReference,
                o.ShippingMethod, o.Source, o.SentAt, o.SentTo, supplier.ContactName, MaterialOrder.Labels.Of(o.Status), history, canEdit);
        }).ToList();
    }
}

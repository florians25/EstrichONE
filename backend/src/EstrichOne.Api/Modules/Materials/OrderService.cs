using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Access.Exports;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Lexware.Exports;
using EstrichOne.Api.Modules.Organization.Exports;
using Microsoft.EntityFrameworkCore;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>Ergebnis beim Speichern einer Bestellung (Web, Apps und Outbox).</summary>
internal sealed record OrderSaveResult(MaterialOrder? Order, OrderFailure Failure = OrderFailure.None, string? Message = null)
{
    public static OrderSaveResult Fail(OrderFailure failure, string message) => new(null, failure, message);
}

internal enum OrderFailure
{
    None,
    Validation,
    NotFound,
    NotEditable,
    Forbidden,
}

/// <summary>
/// Rechte: „Material sehen“ (Bestellungen und Anforderungen lesen), „Material bestellen“ (disponieren und bestellen),
/// „Material anfordern“ (Materialanforderungen für sichtbare Bauakten erfassen).
/// </summary>
internal sealed record OrderRights(bool Read, bool Manage, bool Request)
{
    public static async Task<OrderRights> GetAsync(IUserPermissions permissions, CancellationToken cancellationToken)
    {
        var all = await permissions.GetAsync(cancellationToken);
        return new(all.Contains(Permissions.MaterialsRead), all.Contains(Permissions.MaterialsManage), all.Contains(Permissions.MaterialsRequest));
    }
}

/// <summary>Anlegen und Ändern von Bestellungen samt Lieferadresse, Prüfung der Artikelquelle und Verlauf.</summary>
internal sealed class OrderService(
    EstrichOneDbContext db, IBauakteAccess access, ICurrentUser currentUser, TimeProvider clock, INumberRanges numberRanges, ISystemSettings settings,
    IWarehouses warehouses, ILexwareArticleDirectory lexwareArticles, IBauakteHistory history)
{
    public EstrichOneDbContext Db => db;

    public TimeProvider Clock => clock;

    /// <summary>Artikelquelle laut Einstellungen: nur Lexware Office, nur Materialstamm oder beides.</summary>
    public async Task<(string Source, bool AllowFreeLines, MaterialSettings Settings)> SourceAsync(CancellationToken cancellationToken)
    {
        var all = await settings.GetAsync(cancellationToken);
        var lexwareArticlesOn = all.Modules.Lexware && all.Modules.LexwareArticles;
        if (all.Materials.LexwareOnly(all.Modules))
        {
            return (OrderSources.Lexware, all.Materials.AllowFreeOrderLines, all.Materials);
        }

        return (lexwareArticlesOn ? OrderSources.Both : OrderSources.Materials, true, all.Materials);
    }

    /// <summary>Wirksames Lager (Einstellungen › Firma › Lager; wie Firmensitz oder eigene Anschrift).</summary>
    public async Task<OrderAddress> WarehouseAsync(CancellationToken cancellationToken)
    {
        var w = await warehouses.GetAsync(cancellationToken);
        return new OrderAddress(w.Name, w.Street, w.PostalCode, w.City, w.Phone, w.ContactName, w.Hours);
    }

    public async Task<OrderSaveResult> SaveAsync(Guid id, SaveOrderRequest request, OrderRights rights, string source, CancellationToken cancellationToken)
    {
        if (request.Id != id)
        {
            return OrderSaveResult.Fail(OrderFailure.Validation, "Die ID passt nicht zur Adresse.");
        }

        var supplier = await db.Set<Supplier>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == request.SupplierId, cancellationToken);
        if (supplier is null)
        {
            return OrderSaveResult.Fail(OrderFailure.Validation, "Bitte einen Lieferanten wählen.");
        }

        Bauakte? bauakte = null;
        if (request.BauakteId is { } bauakteId)
        {
            bauakte = await db.Set<Bauakte>().AsNoTracking().SingleOrDefaultAsync(b => b.Id == bauakteId, cancellationToken);
            if (bauakte is null || !await access.CanReadAsync(bauakteId, cancellationToken))
            {
                return OrderSaveResult.Fail(OrderFailure.Validation, "Die Bauakte existiert nicht.");
            }
        }

        var order = await db.Set<MaterialOrder>().SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is not null)
        {
            if (order.BauakteId is { } previous && previous != request.BauakteId && !await access.CanReadAsync(previous, cancellationToken))
            {
                return OrderSaveResult.Fail(OrderFailure.NotFound, "Die Bestellung gibt es nicht.");
            }
        }

        var lineRequests = request.Lines ?? [];
        var (articleSource, allowFree, materialSettings) = await SourceAsync(cancellationToken);
        var previousLines = order?.Lines.ToDictionary(l => l.Id) ?? [];
        var materialIds = lineRequests.Select(l => l.MaterialId).OfType<Guid>().Distinct().ToList();
        var materials = materialIds.Count == 0 ? []
            : await db.Set<Material>().AsNoTracking().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(m => materialIds.Contains(m.Id))
                .ToDictionaryAsync(m => m.Id, cancellationToken);
        if (materials.Count != materialIds.Count || materials.Values.Any(m => m.DeletedAt is not null && !previousLines.Values.Any(p => p.MaterialId == m.Id)))
        {
            return OrderSaveResult.Fail(OrderFailure.Validation, "Ein Artikel existiert nicht mehr.");
        }

        var catalogIds = lineRequests.Select(l => l.CatalogItemId).OfType<Guid>().Distinct().ToList();
        var catalog = (await lexwareArticles.GetAsync(catalogIds, cancellationToken)).ToDictionary(a => a.Id);
        if (catalog.Count != catalogIds.Count)
        {
            return OrderSaveResult.Fail(OrderFailure.Validation, "Ein Artikel aus Lexware Office existiert nicht mehr.");
        }

        if (articleSource == OrderSources.Lexware)
        {
            // Bestehende Positionen (z. B. aus dem Materialstamm vor der Umstellung) bleiben erhalten, neue kommen aus Lexware Office.
            foreach (var (line, index) in lineRequests.Select((l, i) => (l, i + 1)))
            {
                var kept = previousLines.TryGetValue(line.Id, out var before) && before.MaterialId == line.MaterialId && before.CatalogItemId == line.CatalogItemId;
                if (line.CatalogItemId is null && line.MaterialId is not null && !kept)
                {
                    return OrderSaveResult.Fail(OrderFailure.Validation,
                        $"Position {index}: Material kommt ausschließlich aus Lexware Office. Bitte einen Artikel aus „Artikel und Leistungen“ wählen.");
                }

                if (line.CatalogItemId is null && line.MaterialId is null && !allowFree && !kept)
                {
                    return OrderSaveResult.Fail(OrderFailure.Validation,
                        $"Position {index}: Freie Positionen sind ausgeschaltet. Bitte einen Artikel aus Lexware Office wählen.");
                }
            }
        }
        else if (articleSource == OrderSources.Materials && catalogIds.Any(c => !previousLines.Values.Any(p => p.CatalogItemId == c)))
        {
            return OrderSaveResult.Fail(OrderFailure.Validation, "Artikel aus Lexware Office stehen nur mit dem Modul „Lexware Office: Artikel“ bereit.");
        }

        var target = request.DeliveryTarget
            ?? (bauakte is not null && string.IsNullOrWhiteSpace(request.DeliveryStreet) && string.IsNullOrWhiteSpace(request.DeliveryCity)
                ? DeliveryTarget.Site
                : DeliveryTarget.Other);
        if (target == DeliveryTarget.Site && bauakte is null)
        {
            return OrderSaveResult.Fail(OrderFailure.Validation, "Lieferung auf die Baustelle geht nur mit Bauakte. Bitte eine Bauakte wählen oder eine Adresse angeben.");
        }

        string? street = request.DeliveryStreet, postal = request.DeliveryPostalCode, city = request.DeliveryCity, warehouseContact = null;
        if (target == DeliveryTarget.Site)
        {
            (street, postal, city) = (bauakte!.Street, bauakte.PostalCode, bauakte.City);
        }
        else if (target == DeliveryTarget.Warehouse)
        {
            var warehouse = await WarehouseAsync(cancellationToken);
            (street, postal, city) = (warehouse.Street, warehouse.PostalCode, warehouse.City);
            warehouseContact = string.Join(", ", new[] { warehouse.ContactName, warehouse.Phone }.Where(v => !string.IsNullOrWhiteSpace(v)));
        }

        // Ansprechpartner: angegeben, sonst bei Lieferung auf die Baustelle der Ansprechpartner vor Ort, ins Lager der des Lagers.
        var siteContact = request.SiteContact ?? (target == DeliveryTarget.Site && bauakte?.SiteContactName is { } name
            ? bauakte.SiteContactPhone is { } phone ? $"{name}, {phone}" : name
            : string.IsNullOrEmpty(warehouseContact) ? null : warehouseContact);

        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var created = order is null;
        if (order is null)
        {
            order = MaterialOrder.Create(id, await numberRanges.NextAsync(NumberRangeKeys.Order, cancellationToken), currentUser.UserId);
            order.SetSource(source);
            db.Add(order);
        }

        try
        {
            var lines = lineRequests.Select((l, i) =>
            {
                var article = l.CatalogItemId is { } c ? catalog[c] : null;
                var number = article?.ArticleNumber ?? (l.MaterialId is null ? l.ArticleNumber : null);
                var kept = previousLines.GetValueOrDefault(l.Id);
                return new MaterialOrderLine(l.Id, id, i + 1, l.MaterialId, l.Description, l.Quantity, l.Unit, l.UnitPrice, l.CatalogItemId, number,
                    kept?.ReceivedQuantity ?? 0, kept?.RequestLineId);
            }).ToList();
            order.Update(request.SupplierId, request.BauakteId, request.DeliveryDate, request.DeliveryTime, street, postal, city, siteContact, request.Notes, lines);
            order.SetDetails(target, request.SupplierReference, request.ShippingMethod);
        }
        catch (ArgumentException exception)
        {
            return OrderSaveResult.Fail(OrderFailure.Validation, exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return OrderSaveResult.Fail(OrderFailure.NotEditable, exception.Message);
        }

        // Positionen allein ändern den Kopf nicht, trotzdem soll die Version steigen.
        if (db.Entry(order).State == EntityState.Unchanged)
        {
            db.Entry(order).Property(o => o.UpdatedAt).IsModified = true;
        }

        if (created)
        {
            var from = source switch { "ios" => " in der iOS-App", "android" => " in der Android-App", _ => string.Empty };
            AddEvent(order, "created", $"Bestellung bei {supplier.Name}{from} angelegt.");
            if (order.BauakteId is { } b)
            {
                history.Record(b, OrderHistoryActions.Created, Details(order, supplier.Name));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return new OrderSaveResult(order);
    }

    public void AddEvent(MaterialOrder order, string kind, string text) =>
        db.Add(new MaterialOrderEvent(order.Id, clock.GetUtcNow(), currentUser.UserId == Guid.Empty ? null : currentUser.UserId, kind, text));

    public void RecordHistory(MaterialOrder order, string action, string supplierName, IReadOnlyDictionary<string, string?>? extra = null)
    {
        if (order.BauakteId is not { } bauakteId)
        {
            return;
        }

        var details = new Dictionary<string, string?>(Details(order, supplierName));
        foreach (var (key, value) in extra ?? new Dictionary<string, string?>())
        {
            details[key] = value;
        }

        history.Record(bauakteId, action, details);
    }

    private static Dictionary<string, string?> Details(MaterialOrder order, string supplierName) => new()
    {
        ["number"] = order.Number, ["supplier"] = supplierName, ["orderId"] = order.Id.ToString(),
    };
}

/// <summary>Herkunft der Artikel in Bestellungen.</summary>
public static class OrderSources
{
    /// <summary>Nur Artikel aus Lexware Office („Material ausschließlich aus Lexware Office“).</summary>
    public const string Lexware = "lexware";

    /// <summary>Nur Materialstamm (ohne Lexware Office).</summary>
    public const string Materials = "materials";

    /// <summary>Materialstamm und Artikel aus Lexware Office.</summary>
    public const string Both = "both";
}

/// <summary>Einträge im Verlauf der Bauakte (Aktion <c>bauakte.order_*</c>).</summary>
public static class OrderHistoryActions
{
    public const string Created = "order_created";
    public const string Sent = "order_sent";
    public const string StatusChanged = "order_status";
    public const string Received = "order_received";
}

/// <summary>Anschrift für „Lieferung ins Lager“ mit Telefon, Ansprechpartner und Öffnungs- bzw. Ladezeiten des Lagers.</summary>
public sealed record OrderAddress(string Name, string? Street, string? PostalCode, string? City, string? Phone = null, string? ContactName = null,
    string? Hours = null);

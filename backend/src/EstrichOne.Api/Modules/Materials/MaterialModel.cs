using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Materials.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Materials;

public enum MaterialCategory
{
    Screed,
    Binder,
    Aggregate,
    Insulation,
    Membrane,
    EdgeStrip,
    Additive,
    Other,
}

public enum OrderStatus
{
    /// <summary>Entwurf: noch nicht beim Lieferanten.</summary>
    Draft,
    Ordered,
    Confirmed,
    Delivered,
    Cancelled,

    /// <summary>Teilweise geliefert: Wareneingang erfasst, aber noch nicht alle Mengen.</summary>
    PartiallyDelivered,
}

/// <summary>Wohin geliefert wird.</summary>
public enum DeliveryTarget
{
    /// <summary>Andere Adresse bzw. Abholung (Vorgabe ohne Bauakte).</summary>
    Other,

    /// <summary>Baustelle der Bauakte (Vorgabe mit Bauakte).</summary>
    Site,

    /// <summary>Eigenes Lager (Adresse aus Einstellungen, sonst Firmenanschrift).</summary>
    Warehouse,
}

/// <summary>Lieferant (Baustoffhandel, Werk, Transportbeton).</summary>
public sealed class Supplier : IVersionedEntity, ISoftDeletable
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>Lieferantennummer aus dem Nummernkreis „Lieferanten“ (Standard 70{NNNN}).</summary>
    public string? Number { get; private set; }

    /// <summary>Unsere Kundennummer beim Lieferanten (steht auf der Bestellung).</summary>
    public string? CustomerNumber { get; private set; }
    public string? ContactName { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Street { get; private set; }
    public string? PostalCode { get; private set; }
    public string? City { get; private set; }

    /// <summary>Hinweise zum Bestellen, z. B. „bis 12 Uhr für Lieferung am Folgetag“.</summary>
    public string? OrderNotes { get; private set; }
    public bool IsActive { get; private set; } = true;

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    private Supplier()
    {
    }

    public static Supplier Create(Guid id) => new() { Id = id };

    public void Update(string name, string? customerNumber, string? contactName, string? phone, string? email, string? street, string? postalCode,
        string? city, string? orderNotes, bool isActive)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Bitte den Namen des Lieferanten angeben.", nameof(name)) : name.Trim();
        CustomerNumber = Text.Blank(customerNumber);
        ContactName = Text.Blank(contactName);
        Phone = Text.Blank(phone);
        Email = Text.Blank(email);
        Street = Text.Blank(street);
        PostalCode = Text.Blank(postalCode);
        City = Text.Blank(city);
        OrderNotes = Text.Blank(orderNotes);
        IsActive = isActive;
    }

    public void Delete(DateTimeOffset at) => DeletedAt ??= at;

    public void SetNumber(string? number) => Number = string.IsNullOrWhiteSpace(number) ? Number : number.Trim();
}

/// <summary>Artikel im Materialstamm (Estrichmörtel, Dämmung, Folie, Randdämmstreifen …).</summary>
public sealed class Material : IVersionedEntity, ISoftDeletable
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>Eigene Materialnummer aus dem Nummernkreis „Material“ (Standard 50{NNNN}).</summary>
    public string? Number { get; private set; }

    /// <summary>Artikelnummer des Lieferanten (steht auf der Bestellung).</summary>
    public string? ArticleNumber { get; private set; }
    public MaterialCategory Category { get; private set; }
    public string Unit { get; private set; } = "Stk";

    /// <summary>Lagerplatz im eigenen Lager (z. B. „R3-02“, „Halle 2, Regal 4“); ordnet die Kommissionierliste nach dem Weg durchs Lager.</summary>
    public string? StorageLocation { get; private set; }
    public Guid? SupplierId { get; private set; }

    /// <summary>Einkaufspreis je Einheit (netto), optional.</summary>
    public decimal? Price { get; private set; }
    public string? Notes { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>Beschreibung für Angebote und Rechnungen (abgeglichen mit dem Artikel in Lexware Office), anders als die internen Hinweise.</summary>
    public string? Description { get; private set; }

    /// <summary>Verkaufspreis je Einheit (netto), abgeglichen mit dem Artikel in Lexware Office. Der Einkaufspreis bleibt in <see cref="Price"/>.</summary>
    public decimal? SalesPrice { get; private set; }

    /// <summary>Steuersatz in Prozent für den Verkauf.</summary>
    public decimal TaxRate { get; private set; } = 19m;

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    private Material()
    {
    }

    public static Material Create(Guid id) => new() { Id = id };

    public void Update(string name, string? articleNumber, MaterialCategory category, string unit, Guid? supplierId, decimal? price, string? notes,
        bool isActive)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Bitte die Bezeichnung angeben.", nameof(name)) : name.Trim();
        Unit = string.IsNullOrWhiteSpace(unit) ? throw new ArgumentException("Bitte die Einheit angeben.", nameof(unit)) : unit.Trim();
        ArticleNumber = Text.Blank(articleNumber);
        Category = category;
        SupplierId = supplierId;
        Price = price;
        Notes = Text.Blank(notes);
        IsActive = isActive;
    }

    public void SetStorageLocation(string? location) => StorageLocation = Text.Blank(location);

    /// <summary>Angaben für den Verkauf (Beschreibung, Verkaufspreis, Steuersatz).</summary>
    public void UpdateSales(string? description, decimal? salesPrice, decimal taxRate)
    {
        Description = Text.Blank(description);
        SalesPrice = salesPrice;
        TaxRate = taxRate;
    }

    /// <summary>Werte aus Lexware Office übernehmen (nur die angegebenen; die Bezeichnung und die Einheit werden nie leer).</summary>
    public void ApplyLexware(MaterialLexwareValues values)
    {
        if (!string.IsNullOrWhiteSpace(values.Name))
        {
            Name = values.Name.Trim();
        }

        if (!string.IsNullOrWhiteSpace(values.Unit))
        {
            Unit = values.Unit.Trim();
        }

        if (values.HasDescription)
        {
            Description = Text.Blank(values.Description);
        }

        if (values.HasSalesPrice)
        {
            SalesPrice = values.SalesPrice;
        }

        if (values.HasArticleNumber)
        {
            var number = Text.Blank(values.ArticleNumber);
            ArticleNumber = number is { Length: > 50 } ? number[..50] : number;
        }

        if (values.TaxRate is { } taxRate)
        {
            TaxRate = taxRate;
        }
    }

    public void Delete(DateTimeOffset at) => DeletedAt ??= at;

    /// <summary>Inaktiv setzen: bleibt erhalten (Verweise in Bestellungen), wird aber nicht mehr zur Auswahl angeboten.</summary>
    public void Deactivate() => IsActive = false;

    public void SetNumber(string? number) => Number = string.IsNullOrWhiteSpace(number) ? Number : number.Trim();
}

/// <summary>Materialbestellung beim Lieferanten, meist für eine Bauakte und Lieferung auf die Baustelle.</summary>
public sealed class MaterialOrder : IVersionedEntity, ISoftDeletable
{
    private static readonly Dictionary<OrderStatus, OrderStatus[]> Transitions = new()
    {
        [OrderStatus.Draft] = [OrderStatus.Ordered, OrderStatus.Cancelled],
        [OrderStatus.Ordered] = [OrderStatus.Confirmed, OrderStatus.PartiallyDelivered, OrderStatus.Delivered, OrderStatus.Cancelled, OrderStatus.Draft],
        [OrderStatus.Confirmed] = [OrderStatus.PartiallyDelivered, OrderStatus.Delivered, OrderStatus.Cancelled, OrderStatus.Ordered],
        [OrderStatus.PartiallyDelivered] = [OrderStatus.Delivered, OrderStatus.Confirmed, OrderStatus.Cancelled],
        [OrderStatus.Delivered] = [OrderStatus.Confirmed, OrderStatus.PartiallyDelivered],
        [OrderStatus.Cancelled] = [OrderStatus.Draft],
    };

    public Guid Id { get; private set; }
    public string Number { get; private set; } = string.Empty;
    public Guid SupplierId { get; private set; }
    public Guid? BauakteId { get; private set; }
    public OrderStatus Status { get; private set; } = OrderStatus.Draft;
    public DateOnly? DeliveryDate { get; private set; }

    /// <summary>Lieferung auf die Baustelle, ins Lager oder an eine andere Adresse.</summary>
    public DeliveryTarget DeliveryTarget { get; private set; } = DeliveryTarget.Other;

    /// <summary>„Ihr Zeichen“: Angebots- oder Vorgangsnummer des Lieferanten (steht auf der Bestellung).</summary>
    public string? SupplierReference { get; private set; }

    /// <summary>Versandart, z. B. „Lieferung frei Baustelle“, „Abholung“, „Kranentladung“.</summary>
    public string? ShippingMethod { get; private set; }

    /// <summary>Erfasst in <c>web</c>, <c>ios</c> oder <c>android</c>.</summary>
    public string Source { get; private set; } = "web";

    /// <summary>Zuletzt per E-Mail an den Lieferanten gesendet (mit Bestell-PDF).</summary>
    public DateTimeOffset? SentAt { get; private set; }
    public string? SentTo { get; private set; }

    /// <summary>Zeitfenster als Text, z. B. „7:00 bis 8:00“ oder „vormittags“.</summary>
    public string? DeliveryTime { get; private set; }
    public string? DeliveryStreet { get; private set; }
    public string? DeliveryPostalCode { get; private set; }
    public string? DeliveryCity { get; private set; }

    /// <summary>Ansprechpartner vor Ort für den Fahrer.</summary>
    public string? SiteContact { get; private set; }
    public string? Notes { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset? OrderedAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    public List<MaterialOrderLine> Lines { get; private set; } = [];

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    private MaterialOrder()
    {
    }

    public static MaterialOrder Create(Guid id, string number, Guid createdByUserId) =>
        new() { Id = id, Number = number, CreatedByUserId = createdByUserId };

    public bool IsEditable => Status is OrderStatus.Draft or OrderStatus.Ordered or OrderStatus.Confirmed;

    /// <summary>Offen beim Lieferanten (bestellt, bestätigt oder teilweise geliefert).</summary>
    public static readonly OrderStatus[] OpenStatuses = [OrderStatus.Ordered, OrderStatus.Confirmed, OrderStatus.PartiallyDelivered];

    public void SetDetails(DeliveryTarget target, string? supplierReference, string? shippingMethod)
    {
        if (!IsEditable)
        {
            throw new InvalidOperationException("Gelieferte oder stornierte Bestellungen können nicht mehr geändert werden.");
        }

        DeliveryTarget = target;
        SupplierReference = Text.Blank(supplierReference);
        ShippingMethod = Text.Blank(shippingMethod);
    }

    public void SetSource(string source) => Source = source is "ios" or "android" ? source : "web";

    public void MarkSent(string to, DateTimeOffset at)
    {
        SentTo = to.Trim();
        SentAt = at;
    }

    /// <summary>
    /// Wareneingang: Mengen je Position addieren. Danach „Geliefert“, wenn alle Positionen vollständig sind, sonst „Teilweise geliefert“
    /// (oder auf Wunsch <paramref name="complete"/> als vollständig abschließen).
    /// </summary>
    public void Receive(IReadOnlyDictionary<Guid, decimal> quantities, bool complete, DateTimeOffset now)
    {
        if (!OpenStatuses.Contains(Status))
        {
            throw new InvalidOperationException("Wareneingang ist nur für bestellte oder bestätigte Bestellungen möglich.");
        }

        foreach (var (lineId, quantity) in quantities)
        {
            var line = Lines.SingleOrDefault(l => l.Id == lineId) ?? throw new ArgumentException("Eine Position gehört nicht zu dieser Bestellung.", nameof(quantities));
            line.AddReceived(quantity);
        }

        var all = complete || Lines.All(l => l.ReceivedQuantity >= l.Quantity);
        ChangeStatus(all ? OrderStatus.Delivered : OrderStatus.PartiallyDelivered, now);
    }

    public void Update(Guid supplierId, Guid? bauakteId, DateOnly? deliveryDate, string? deliveryTime, string? street, string? postalCode, string? city,
        string? siteContact, string? notes, IReadOnlyList<MaterialOrderLine> lines)
    {
        if (!IsEditable)
        {
            throw new InvalidOperationException("Gelieferte oder stornierte Bestellungen können nicht mehr geändert werden.");
        }

        if (Status != OrderStatus.Draft && lines.Count == 0)
        {
            throw new ArgumentException("Eine abgeschickte Bestellung braucht mindestens eine Position.", nameof(lines));
        }

        SupplierId = supplierId;
        BauakteId = bauakteId;
        DeliveryDate = deliveryDate;
        DeliveryTime = Text.Blank(deliveryTime);
        DeliveryStreet = Text.Blank(street);
        DeliveryPostalCode = Text.Blank(postalCode);
        DeliveryCity = Text.Blank(city);
        SiteContact = Text.Blank(siteContact);
        Notes = Text.Blank(notes);
        Lines.Clear();
        Lines.AddRange(lines);
    }

    public void ChangeStatus(OrderStatus status, DateTimeOffset now)
    {
        if (status == Status)
        {
            return;
        }

        if (!Transitions[Status].Contains(status))
        {
            throw new InvalidOperationException($"Von „{Labels.Of(Status)}“ geht es nicht zu „{Labels.Of(status)}“.");
        }

        if (status == OrderStatus.Ordered && Lines.Count == 0)
        {
            throw new InvalidOperationException("Bitte zuerst mindestens eine Position erfassen.");
        }

        if (status == OrderStatus.Ordered && OrderedAt is null)
        {
            OrderedAt = now;
        }

        DeliveredAt = status == OrderStatus.Delivered ? now : null;
        if (status is OrderStatus.Draft or OrderStatus.Ordered or OrderStatus.Confirmed)
        {
            // Zurück vor die Lieferung: erfasste Eingänge gelten nicht mehr.
            foreach (var line in Lines)
            {
                line.ResetReceived();
            }
        }

        Status = status;
    }

    public void Delete(DateTimeOffset at)
    {
        if (Status != OrderStatus.Draft && Status != OrderStatus.Cancelled)
        {
            throw new InvalidOperationException("Nur Entwürfe und stornierte Bestellungen lassen sich löschen.");
        }

        DeletedAt ??= at;
    }

    internal static class Labels
    {
        public static string Of(DeliveryTarget target) => target switch
        {
            DeliveryTarget.Site => "Baustelle",
            DeliveryTarget.Warehouse => "Lager",
            _ => "Andere Adresse",
        };

        public static string Of(OrderStatus status) => status switch
        {
            OrderStatus.Draft => "Entwurf",
            OrderStatus.Ordered => "Bestellt",
            OrderStatus.Confirmed => "Bestätigt",
            OrderStatus.Delivered => "Geliefert",
            OrderStatus.PartiallyDelivered => "Teilweise geliefert",
            _ => "Storniert",
        };
    }
}

public sealed class MaterialOrderLine
{
    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public int Position { get; private set; }
    public Guid? MaterialId { get; private set; }

    /// <summary>Artikel aus „Artikel und Leistungen“ (Lexware Office), ohne Fremdschlüssel über Modulgrenzen.</summary>
    public Guid? CatalogItemId { get; private set; }

    /// <summary>Artikelnummer zum Zeitpunkt der Bestellung (Lexware-Artikel und freie Positionen).</summary>
    public string? ArticleNumber { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public string Unit { get; private set; } = string.Empty;
    public decimal? UnitPrice { get; private set; }

    /// <summary>Bisher eingegangene Menge (Wareneingang).</summary>
    public decimal ReceivedQuantity { get; private set; }

    /// <summary>Position einer Materialanforderung, aus der diese Bestellposition entstand.</summary>
    public Guid? RequestLineId { get; private set; }

    private MaterialOrderLine()
    {
    }

    public MaterialOrderLine(Guid id, Guid orderId, int position, Guid? materialId, string description, decimal quantity, string unit, decimal? unitPrice,
        Guid? catalogItemId = null, string? articleNumber = null, decimal receivedQuantity = 0, Guid? requestLineId = null)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            throw new ArgumentException($"Position {position}: Bitte die Bezeichnung angeben.", nameof(description));
        }

        if (quantity <= 0)
        {
            throw new ArgumentException($"Position {position}: Die Menge muss größer als 0 sein.", nameof(quantity));
        }

        if (string.IsNullOrWhiteSpace(unit))
        {
            throw new ArgumentException($"Position {position}: Bitte die Einheit angeben.", nameof(unit));
        }

        Id = id;
        OrderId = orderId;
        Position = position;
        MaterialId = materialId;
        Description = description.Trim();
        Quantity = quantity;
        Unit = unit.Trim();
        UnitPrice = unitPrice;
        CatalogItemId = catalogItemId;
        ArticleNumber = Text.Blank(articleNumber);
        ReceivedQuantity = receivedQuantity;
        RequestLineId = requestLineId;
    }

    internal void AddReceived(decimal quantity)
    {
        if (quantity < 0)
        {
            throw new ArgumentException($"Position {Position}: Die gelieferte Menge darf nicht negativ sein.", nameof(quantity));
        }

        ReceivedQuantity += quantity;
    }

    internal void ResetReceived() => ReceivedQuantity = 0;
}

/// <summary>Verlauf einer Bestellung: angelegt, gesendet (an wen), Statuswechsel, Wareneingang.</summary>
public sealed class MaterialOrderEvent
{
    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public DateTimeOffset At { get; private set; }
    public Guid? UserId { get; private set; }

    /// <summary><c>created</c>, <c>sent</c>, <c>status</c>, <c>received</c>, <c>changed</c>.</summary>
    public string Kind { get; private set; } = string.Empty;
    public string Text { get; private set; } = string.Empty;

    private MaterialOrderEvent()
    {
    }

    public MaterialOrderEvent(Guid orderId, DateTimeOffset at, Guid? userId, string kind, string text)
    {
        Id = Guid.CreateVersion7(at);
        OrderId = orderId;
        At = at;
        UserId = userId;
        Kind = kind;
        Text = text.Length > 1000 ? text[..1000] : text;
    }
}

internal static class Text
{
    public static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("suppliers");
        builder.ConfigureVersioned();
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(200);
        builder.Property(s => s.CustomerNumber).HasMaxLength(50);
        builder.Property(s => s.Number).HasMaxLength(30);
        builder.HasIndex(s => s.Number).IsUnique().HasFilter("number IS NOT NULL");
        builder.Property(s => s.ContactName).HasMaxLength(200);
        builder.Property(s => s.Phone).HasMaxLength(80);
        builder.Property(s => s.Email).HasMaxLength(320);
        builder.Property(s => s.Street).HasMaxLength(200);
        builder.Property(s => s.PostalCode).HasMaxLength(10);
        builder.Property(s => s.City).HasMaxLength(100);
        builder.Property(s => s.OrderNotes).HasMaxLength(2000);
        builder.HasIndex(s => s.Name);
    }
}

internal sealed class MaterialConfiguration : IEntityTypeConfiguration<Material>
{
    public void Configure(EntityTypeBuilder<Material> builder)
    {
        builder.ToTable("materials");
        builder.ConfigureVersioned();
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Name).HasMaxLength(200);
        builder.Property(m => m.ArticleNumber).HasMaxLength(50);
        builder.Property(m => m.StorageLocation).HasMaxLength(50);
        builder.Property(m => m.Number).HasMaxLength(30);
        builder.HasIndex(m => m.Number).IsUnique().HasFilter("number IS NOT NULL");
        builder.Property(m => m.Category).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Unit).HasMaxLength(20);
        builder.Property(m => m.Price).HasPrecision(12, 2);
        builder.Property(m => m.Notes).HasMaxLength(2000);
        builder.Property(m => m.Description).HasMaxLength(2000);
        builder.Property(m => m.SalesPrice).HasPrecision(12, 2);
        builder.Property(m => m.TaxRate).HasPrecision(5, 2).HasDefaultValue(19m);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(m => m.SupplierId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(m => m.Name);
    }
}

internal sealed class MaterialOrderConfiguration : IEntityTypeConfiguration<MaterialOrder>
{
    public void Configure(EntityTypeBuilder<MaterialOrder> builder)
    {
        builder.ToTable("material_orders");
        builder.ConfigureVersioned();
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Number).HasMaxLength(20);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.DeliveryTime).HasMaxLength(50);
        builder.Property(o => o.DeliveryStreet).HasMaxLength(200);
        builder.Property(o => o.DeliveryPostalCode).HasMaxLength(10);
        builder.Property(o => o.DeliveryCity).HasMaxLength(100);
        builder.Property(o => o.SiteContact).HasMaxLength(200);
        builder.Property(o => o.Notes).HasMaxLength(4000);
        builder.Property(o => o.DeliveryTarget).HasConversion<string>().HasMaxLength(20).HasDefaultValue(DeliveryTarget.Other);
        builder.Property(o => o.SupplierReference).HasMaxLength(100);
        builder.Property(o => o.ShippingMethod).HasMaxLength(100);
        builder.Property(o => o.Source).HasMaxLength(20).HasDefaultValue("web");
        builder.Property(o => o.SentTo).HasMaxLength(320);
        builder.Ignore(o => o.IsEditable);
        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Lines).AutoInclude();
        builder.HasOne<Supplier>().WithMany().HasForeignKey(o => o.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(o => o.BauakteId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<User>().WithMany().HasForeignKey(o => o.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(o => o.Number).IsUnique();
        builder.HasIndex(o => new { o.Status, o.DeliveryDate });
        builder.HasIndex(o => o.BauakteId);
    }
}

internal sealed class MaterialOrderLineConfiguration : IEntityTypeConfiguration<MaterialOrderLine>
{
    public void Configure(EntityTypeBuilder<MaterialOrderLine> builder)
    {
        builder.ToTable("material_order_lines");
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Description).HasMaxLength(300);
        builder.Property(l => l.Quantity).HasPrecision(12, 3);
        builder.Property(l => l.Unit).HasMaxLength(20);
        builder.Property(l => l.UnitPrice).HasPrecision(12, 2);
        builder.Property(l => l.ArticleNumber).HasMaxLength(50);
        builder.Property(l => l.ReceivedQuantity).HasPrecision(12, 3).HasDefaultValue(0m);
        builder.HasIndex(l => l.CatalogItemId);
        builder.HasIndex(l => l.RequestLineId);
        builder.HasOne<Material>().WithMany().HasForeignKey(l => l.MaterialId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(l => new { l.OrderId, l.Position });
    }
}

internal sealed class MaterialOrderEventConfiguration : IEntityTypeConfiguration<MaterialOrderEvent>
{
    public void Configure(EntityTypeBuilder<MaterialOrderEvent> builder)
    {
        builder.ToTable("material_order_events");
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Kind).HasMaxLength(20);
        builder.Property(e => e.Text).HasMaxLength(1000);
        builder.HasOne<MaterialOrder>().WithMany().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(e => new { e.OrderId, e.At });
    }
}

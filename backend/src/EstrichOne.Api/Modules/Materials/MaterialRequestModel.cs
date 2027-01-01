using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Materials;

/// <summary>Stand einer angeforderten Position.</summary>
public enum MaterialRequestStatus
{
    /// <summary>Angefordert, noch nicht disponiert.</summary>
    Requested,

    /// <summary>Aus dem Lager bereitgestellt.</summary>
    FromStock,

    /// <summary>In einer Bestellung beim Lieferanten.</summary>
    Ordered,

    /// <summary>Geliefert (Wareneingang der Bestellung vollständig).</summary>
    Delivered,

    /// <summary>Erledigt (z. B. vor Ort vorhanden).</summary>
    Done,

    /// <summary>Abgelehnt.</summary>
    Rejected,
}

/// <summary>Wie das Material auf die Baustelle kommt.</summary>
public enum MaterialDeliveryMode
{
    /// <summary>Lieferung auf die Baustelle (Standard).</summary>
    Site,

    /// <summary>Abholung im Lager durch die Kolonne.</summary>
    Pickup,
}

/// <summary>Eintrag im Verlauf einer Position: Stand, Zeitpunkt, wer und ein kurzer Vermerk (z. B. Bestellnummer).</summary>
public sealed record MaterialLineEvent(MaterialRequestStatus Status, DateTimeOffset At, Guid? UserId = null, string? Note = null);

/// <summary>
/// Materialanforderung aus der Bauakte: Wer anfordert, muss weder Lieferant noch Lager kennen. Das Büro disponiert je Position
/// (aus dem Lager oder bestellen) und wandelt Positionen, auch aus mehreren Bauakten, in Bestellungen um.
/// </summary>
public sealed class MaterialRequest : IVersionedEntity, ISoftDeletable
{
    public Guid Id { get; private set; }
    public Guid BauakteId { get; private set; }
    public Guid RequestedByUserId { get; private set; }

    /// <summary>Benötigt bis (Tag auf der Baustelle).</summary>
    public DateOnly? NeededBy { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>Erfasst in <c>web</c>, <c>ios</c> oder <c>android</c>.</summary>
    public string Source { get; private set; } = "web";
    public List<MaterialRequestLine> Lines { get; private set; } = [];

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    private MaterialRequest()
    {
    }

    public static MaterialRequest Create(Guid id, Guid bauakteId, Guid userId, string source) =>
        new() { Id = id, BauakteId = bauakteId, RequestedByUserId = userId, Source = source is "ios" or "android" ? source : "web" };

    /// <summary>Noch unbearbeitet (alle Positionen angefordert): Anfordernde dürfen ändern und löschen.</summary>
    public bool IsOpen => Lines.All(l => l.Status == MaterialRequestStatus.Requested);

    public void Update(DateOnly? neededBy, string? notes, IReadOnlyList<MaterialRequestLine> lines)
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException("Die Anforderung ist bereits disponiert und lässt sich nicht mehr ändern.");
        }

        if (lines.Count == 0)
        {
            throw new ArgumentException("Bitte mindestens eine Position erfassen.", nameof(lines));
        }

        NeededBy = neededBy;
        Notes = Text.Blank(notes);
        Lines.Clear();
        Lines.AddRange(lines);
    }

    /// <summary>Einkaufsliste: Zeile anhängen (auch wenn andere Zeilen schon disponiert sind).</summary>
    internal void AddLine(MaterialRequestLine line) => Lines.Add(line);

    public void Delete(DateTimeOffset at)
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException("Disponierte Anforderungen lassen sich nicht löschen.");
        }

        DeletedAt ??= at;
    }

    internal static class Labels
    {
        public static string Of(MaterialRequestStatus status) => status switch
        {
            MaterialRequestStatus.Requested => "Angefordert",
            MaterialRequestStatus.FromStock => "Aus Lager bereitgestellt",
            MaterialRequestStatus.Ordered => "Bestellt",
            MaterialRequestStatus.Delivered => "Geliefert",
            MaterialRequestStatus.Done => "Erledigt",
            _ => "Abgelehnt",
        };
    }
}

public sealed class MaterialRequestLine
{
    public Guid Id { get; private set; }
    public Guid RequestId { get; private set; }
    public int Position { get; private set; }
    public Guid? CatalogItemId { get; private set; }
    public Guid? MaterialId { get; private set; }
    public string? ArticleNumber { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public string Unit { get; private set; } = string.Empty;
    public string? Notes { get; private set; }

    /// <summary>Benötigt bis (je Zeile der Einkaufsliste; sonst gilt der Termin der Anforderung).</summary>
    public DateOnly? NeededBy { get; private set; }

    /// <summary>Wer die Zeile erfasst hat (Einkaufsliste); ältere Anforderungen: der Anfordernde.</summary>
    public Guid? CreatedByUserId { get; private set; }
    public MaterialRequestStatus Status { get; private set; } = MaterialRequestStatus.Requested;

    /// <summary>Bestellung, in der die Position bestellt ist.</summary>
    public Guid? OrderId { get; private set; }

    /// <summary>Vermerk des Büros (z. B. Lagerentnahme, Grund der Ablehnung).</summary>
    public string? DecisionNote { get; private set; }
    public Guid? DecidedByUserId { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>Bestellt bei: Händler als freier Text, nur solange die Position bestellt ist. Bestellungen beim Lieferanten nennen ihn selbst.</summary>
    public string? OrderedFrom { get; private set; }

    /// <summary>Lieferung auf die Baustelle oder Abholung im Lager.</summary>
    public MaterialDeliveryMode DeliveryMode { get; private set; } = MaterialDeliveryMode.Site;

    /// <summary>Foto zur Position (z. B. vom fehlenden Material), eine Datei der Bauakte.</summary>
    public Guid? PhotoFileId { get; private set; }

    /// <summary>Verlauf des Stands (angefordert, in Bearbeitung, bestellt, geliefert …), älteste zuerst.</summary>
    public List<MaterialLineEvent> History { get; private set; } = [];

    public const int MaxHistory = 50;
    public const int MaxOrderedFrom = 200;

    private MaterialRequestLine()
    {
    }

    public MaterialRequestLine(Guid id, Guid requestId, int position, Guid? catalogItemId, Guid? materialId, string? articleNumber, string description,
        decimal quantity, string unit, string? notes, DateOnly? neededBy = null, Guid? createdByUserId = null)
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
        RequestId = requestId;
        Position = position;
        CatalogItemId = catalogItemId;
        MaterialId = materialId;
        ArticleNumber = Text.Blank(articleNumber);
        Description = description.Trim();
        Quantity = quantity;
        Unit = unit.Trim();
        Notes = Text.Blank(notes);
        NeededBy = neededBy;
        CreatedByUserId = createdByUserId;
    }

    /// <summary>Lieferart und Foto setzen; <c>null</c> lässt den bisherigen Wert, <see cref="Guid.Empty"/> entfernt das Foto.</summary>
    internal bool SetLogistics(MaterialDeliveryMode? deliveryMode, Guid? photoFileId)
    {
        var mode = deliveryMode ?? DeliveryMode;
        var photo = photoFileId is null ? PhotoFileId : photoFileId == Guid.Empty ? null : photoFileId;
        if (mode == DeliveryMode && photo == PhotoFileId)
        {
            return false;
        }

        DeliveryMode = mode;
        PhotoFileId = photo;
        return true;
    }

    /// <summary>Verlauf ergänzen (höchstens <see cref="MaxHistory"/> Einträge, die ältesten entfallen außer dem ersten).</summary>
    internal void Track(MaterialRequestStatus status, DateTimeOffset at, Guid? userId, string? note = null)
    {
        History = [.. History, new MaterialLineEvent(status, at, userId, Text.Blank(note))];
        if (History.Count > MaxHistory)
        {
            History = [History[0], .. History.Skip(History.Count - MaxHistory + 1)];
        }
    }

    /// <summary>In der Einkaufsliste ändern (Artikel, Menge, Einheit, Bemerkung, Termin).</summary>
    internal void Edit(Guid? catalogItemId, Guid? materialId, string? articleNumber, string description, decimal quantity, string unit, string? notes,
        DateOnly? neededBy)
    {
        var check = new MaterialRequestLine(Id, RequestId, Position, catalogItemId, materialId, articleNumber, description, quantity, unit, notes, neededBy);
        CatalogItemId = check.CatalogItemId;
        MaterialId = check.MaterialId;
        ArticleNumber = check.ArticleNumber;
        Description = check.Description;
        Quantity = check.Quantity;
        Unit = check.Unit;
        Notes = check.Notes;
        NeededBy = check.NeededBy;
    }

    /// <summary>Entscheidung des Büros (Lager, erledigt, abgelehnt, zurück auf angefordert).</summary>
    public void Decide(MaterialRequestStatus status, string? note, Guid userId, DateTimeOffset at)
    {
        // Bestellt bzw. geliefert über eine Bestellung: Stand folgt der Bestellung (Wareneingang); abhaken als erledigt bleibt möglich.
        if (OrderId is not null && status is not MaterialRequestStatus.Done && status != Status)
        {
            throw new InvalidOperationException(
                $"„{Description}“ ist in einer Bestellung. Den Stand ändert der Wareneingang; zurücknehmen nur über die Bestellung (stornieren bzw. Position entfernen).");
        }

        if (status != Status)
        {
            Track(status, at, userId, note);
        }

        Status = status;
        DecisionNote = Text.Blank(note);
        DecidedByUserId = userId;
        DecidedAt = at;
        if (!IsOrdered)
        {
            OrderedFrom = null;
        }
    }

    private bool IsOrdered => Status is MaterialRequestStatus.Ordered or MaterialRequestStatus.Delivered or MaterialRequestStatus.Done;

    /// <summary>Händler vermerken; leer entfernt ihn. Ohne Wirkung, solange die Position nicht bestellt oder über eine Bestellung verknüpft ist.</summary>
    internal bool SetOrderedFrom(string? merchant)
    {
        var value = IsOrdered && OrderId is null ? Text.Blank(merchant) : null;
        if (value == OrderedFrom)
        {
            return false;
        }

        OrderedFrom = value;
        return true;
    }

    internal void LinkOrder(Guid orderId, Guid userId, DateTimeOffset at, string? orderNumber = null)
    {
        if (Status is not (MaterialRequestStatus.Requested or MaterialRequestStatus.Rejected))
        {
            throw new InvalidOperationException($"Position {Position} ({Description}) ist bereits disponiert.");
        }

        Track(MaterialRequestStatus.Ordered, at, userId, orderNumber is null ? null : $"Bestellung {orderNumber}");
        Status = MaterialRequestStatus.Ordered;
        OrderId = orderId;
        OrderedFrom = null;
        DecidedByUserId = userId;
        DecidedAt = at;
    }

    /// <summary>Stand aus der verknüpften Bestellung: bestellt, geliefert oder (storniert bzw. entfernt) wieder angefordert.</summary>
    internal bool FollowOrder(MaterialRequestStatus status, DateTimeOffset? at = null)
    {
        if (Status == status)
        {
            return false;
        }

        if (at is { } when)
        {
            Track(status, when, null);
        }

        Status = status;
        if (status == MaterialRequestStatus.Requested)
        {
            OrderId = null;
        }

        return true;
    }
}

internal sealed class MaterialRequestConfiguration : IEntityTypeConfiguration<MaterialRequest>
{
    public void Configure(EntityTypeBuilder<MaterialRequest> builder)
    {
        builder.ToTable("material_requests");
        builder.ConfigureVersioned();
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Notes).HasMaxLength(2000);
        builder.Property(r => r.Source).HasMaxLength(20);
        builder.Ignore(r => r.IsOpen);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.RequestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Lines).AutoInclude();
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(r => r.BauakteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => r.BauakteId);
    }
}

internal sealed class MaterialRequestLineConfiguration : IEntityTypeConfiguration<MaterialRequestLine>
{
    private static readonly System.Text.Json.JsonSerializerOptions HistoryJson = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase) },
    };

    public void Configure(EntityTypeBuilder<MaterialRequestLine> builder)
    {
        builder.ToTable("material_request_lines");
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.ArticleNumber).HasMaxLength(50);
        builder.Property(l => l.Description).HasMaxLength(300);
        builder.Property(l => l.Quantity).HasPrecision(12, 3);
        builder.Property(l => l.Unit).HasMaxLength(20);
        builder.Property(l => l.Notes).HasMaxLength(500);
        builder.Property(l => l.DecisionNote).HasMaxLength(500);
        builder.Property(l => l.OrderedFrom).HasMaxLength(MaterialRequestLine.MaxOrderedFrom);
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.DeliveryMode).HasConversion<string>().HasMaxLength(20).HasDefaultValue(MaterialDeliveryMode.Site).HasSentinel((MaterialDeliveryMode)(-1));
        builder.Property(l => l.History).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb").HasConversion(
            v => System.Text.Json.JsonSerializer.Serialize(v, HistoryJson),
            json => System.Text.Json.JsonSerializer.Deserialize<List<MaterialLineEvent>>(json, HistoryJson) ?? new List<MaterialLineEvent>(),
            new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<List<MaterialLineEvent>>(
                (a, b) => System.Text.Json.JsonSerializer.Serialize(a, HistoryJson) == System.Text.Json.JsonSerializer.Serialize(b, HistoryJson),
                v => System.Text.Json.JsonSerializer.Serialize(v, HistoryJson).GetHashCode(StringComparison.Ordinal), v => v.ToList()));
        builder.HasOne<Material>().WithMany().HasForeignKey(l => l.MaterialId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<MaterialOrder>().WithMany().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(l => new { l.Status, l.RequestId });
        builder.HasIndex(l => l.OrderId);
    }
}

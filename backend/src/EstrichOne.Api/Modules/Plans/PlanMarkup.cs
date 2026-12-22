using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Plans;

public enum PlanShapeKind
{
    Area,
    Length,
    Pin,
}

/// <param name="MetersPerUnit">Meter je Seiteneinheit (PDF: Punkt, Bild: Pixel).</param>
public sealed record PlanScale([property: Range(1, 10_000)] int Page, [property: Range(1e-9, 1_000)] double MetersPerUnit, [property: Required, MaxLength(60)] string Label);

/// <param name="Points">Eckpunkte als [x, y] in Seiteneinheiten, Ursprung oben links.</param>
public sealed record PlanShape(Guid Id, [property: Range(1, 10_000)] int Page, PlanShapeKind Kind,
    [property: Required, MaxLength(PlanMarkup.MaxPoints)] IReadOnlyList<double[]> Points, [property: Required, MaxLength(80)] string Name,
    [property: MaxLength(40)] string? Floor = null, [property: MaxLength(500)] string? Note = null,
    [property: RegularExpression("^#[0-9a-fA-F]{6}$")] string? Color = null);

public sealed record PlanData([property: Required, MaxLength(PlanMarkup.MaxScales)] IReadOnlyList<PlanScale> Scales,
    [property: Required, MaxLength(PlanMarkup.MaxShapes)] IReadOnlyList<PlanShape> Shapes)
{
    public static PlanData Empty { get; } = new([], []);
}

/// <summary>Messungen und Markierungen zu genau einer Fassung eines Dokuments.</summary>
public sealed class PlanMarkup : IVersionedEntity
{
    public const int MaxPoints = 500;
    public const int MaxShapes = 1000;
    public const int MaxScales = 200;

    /// <summary>Kennung der Datei (eine Fassung des Dokuments).</summary>
    public Guid FileId { get; private set; }
    public Guid BauakteId { get; private set; }
    public PlanData Data { get; private set; } = PlanData.Empty;
    public Guid UpdatedByUserId { get; private set; }
    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public static PlanMarkup Create(Guid fileId, Guid bauakteId) => new() { FileId = fileId, BauakteId = bauakteId };

    public void Replace(PlanData data, Guid by)
    {
        Data = data;
        UpdatedByUserId = by;
    }

    /// <summary>Fachliche Prüfung über die Feldgrenzen hinaus; <c>null</c>, wenn alles stimmt.</summary>
    public static string? Problem(PlanData data)
    {
        if (data.Scales.Select(s => s.Page).Distinct().Count() != data.Scales.Count)
        {
            return "Je Seite ist nur ein Maßstab möglich.";
        }

        if (data.Shapes.Select(s => s.Id).Distinct().Count() != data.Shapes.Count)
        {
            return "Eine Messung ist doppelt enthalten.";
        }

        foreach (var shape in data.Shapes)
        {
            var needed = shape.Kind switch { PlanShapeKind.Area => 3, PlanShapeKind.Length => 2, _ => 1 };
            if (shape.Points.Count < needed || (shape.Kind == PlanShapeKind.Pin && shape.Points.Count > 1)
                || shape.Points.Any(p => p is not { Length: 2 } || !double.IsFinite(p[0]) || !double.IsFinite(p[1])))
            {
                return $"Die Punkte von „{shape.Name}“ sind unvollständig.";
            }
        }

        return null;
    }
}

internal sealed class PlanMarkupConfiguration : IEntityTypeConfiguration<PlanMarkup>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    public void Configure(EntityTypeBuilder<PlanMarkup> builder)
    {
        builder.ToTable("plan_markups");
        builder.HasKey(m => m.FileId);
        builder.ConfigureVersioned();
        builder.Property(m => m.FileId).ValueGeneratedNever();
        builder.Property(m => m.Data).HasColumnType("jsonb").HasConversion(
            v => JsonSerializer.Serialize(v, Json), v => JsonSerializer.Deserialize<PlanData>(v, Json) ?? PlanData.Empty,
            new ValueComparer<PlanData>((a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json),
                v => JsonSerializer.Serialize(v, Json).GetHashCode(StringComparison.Ordinal), v => v));
        builder.HasIndex(m => m.BauakteId);
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(m => m.BauakteId).OnDelete(DeleteBehavior.Cascade);
    }
}

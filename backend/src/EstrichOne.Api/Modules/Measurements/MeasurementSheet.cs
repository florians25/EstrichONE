using System.Text.Json;
using System.Text.Json.Serialization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Measurements;

public enum MeasurementStatus
{
    Draft,

    /// <summary>Abgeschlossen: PDF in den Dokumenten der Bauakte, bis zum Wiederöffnen nicht änderbar.</summary>
    Final,
}

public enum MeasurementBasis
{
    /// <summary>Auf der Baustelle gemessen.</summary>
    Site,

    /// <summary>Aus Ausführungszeichnungen ermittelt.</summary>
    Plan,
}

/// <summary>Art einer Aufmaßzeile. Die Reihenfolge gilt für Zusammenstellung und Ausdruck.</summary>
public enum MeasurementKind
{
    /// <summary>Fläche in m².</summary>
    Area,

    /// <summary>Aussparung in m² (Stütze, Schacht, Podest); Abzug je Stück nach Regel.</summary>
    Opening,

    /// <summary>Randdämmstreifen in m.</summary>
    EdgeStrip,

    /// <summary>Bewegungsfuge in m.</summary>
    MovementJoint,

    /// <summary>Scheinfuge in m.</summary>
    ControlJoint,

    /// <summary>Profil oder Schiene in m.</summary>
    Profile,

    /// <summary>Kante, Sockel oder Kehle in m.</summary>
    Edge,

    /// <summary>Unterbrechung eines Längenmaßes in m; Abzug je Stück nach Regel (<see cref="MeasurementLine.Target"/>).</summary>
    Interruption,

    /// <summary>Stufe in Stück.</summary>
    Step,

    /// <summary>CM-Messstelle in Stück.</summary>
    MeasuringPoint,

    /// <summary>Durchführung oder Einbauteil in Stück.</summary>
    Fixture,
}

/// <summary>Zeile eines Aufmaßes: Anzahl mal Rechenansatz. Das Ergebnis berechnet immer der Server (<see cref="MeasurementCalculator"/>).</summary>
/// <param name="Target">Nur Unterbrechung: das Längenmaß, zu dem sie gehört.</param>
/// <param name="Perimeter">Nur Aussparung: Rechenansatz des Umfangs je Stück, falls die Aussparung kein Rechteck ist.</param>
public sealed record MeasurementLine(MeasurementKind Kind, string? Text, decimal Count, string Expression, MeasurementKind? Target = null, string? Perimeter = null);

/// <summary>Raum oder Teilfläche mit Aufbau und Zeilen.</summary>
/// <param name="RoomId">Verknüpfter Raum aus „Räume und Flächen“.</param>
/// <param name="ThicknessPoints">Gemessene Dicken in mm; ohne Messung gilt die Solldicke.</param>
public sealed record MeasurementArea(Guid Id, Guid? RoomId, string? Floor, string Name, string? ScreedType, int? ThicknessMillimeters, bool Heated,
    IReadOnlyList<int> ThicknessPoints, IReadOnlyList<MeasurementLine> Lines, string? Note = null);

/// <summary>Abrechnungsregeln, mit denen das Aufmaß gerechnet wird: fester Stand der gewählten Normausgabe.</summary>
public sealed record MeasurementRules(Guid? NormId, string Standard, string Edition, decimal OpeningLimit, decimal InterruptionLimit);

/// <summary>Aufmaß einer Bauakte.</summary>
public sealed class MeasurementSheet : IVersionedEntity, ISoftDeletable
{
    public const int MaxTitleLength = 200;
    public const int MaxNoteLength = 4_000;
    public const int MaxAreas = 300;
    public const int MaxLines = 200;

    public Guid Id { get; private set; }
    public Guid BauakteId { get; private set; }

    /// <summary>Laufende Nummer in der Bauakte.</summary>
    public int Number { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public DateOnly MeasuredOn { get; private set; }
    public MeasurementBasis Basis { get; private set; }
    public MeasurementStatus Status { get; private set; }
    public string? Note { get; private set; }
    public MeasurementRules Rules { get; private set; } = null!;
    public List<MeasurementArea> Areas { get; private set; } = [];

    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset? FinalizedAt { get; private set; }
    public Guid? FinalizedByUserId { get; private set; }

    /// <summary>PDF des letzten Abschlusses in den Dokumenten der Bauakte.</summary>
    public Guid? FileId { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    private MeasurementSheet()
    {
    }

    public static MeasurementSheet Create(Guid id, Guid bauakteId, int number, string title, DateOnly measuredOn, MeasurementBasis basis, MeasurementRules rules,
        IEnumerable<MeasurementArea> areas, Guid createdBy) => new()
        {
            Id = id, BauakteId = bauakteId, Number = number, Title = title.Trim(), MeasuredOn = measuredOn, Basis = basis, Rules = rules, Areas = [.. areas],
            CreatedByUserId = createdBy,
        };

    public void Update(string title, DateOnly measuredOn, MeasurementBasis basis, string? note, MeasurementRules rules, IEnumerable<MeasurementArea> areas)
    {
        if (Status == MeasurementStatus.Final)
        {
            throw new InvalidOperationException("Ein abgeschlossenes Aufmaß lässt sich nicht ändern.");
        }

        Title = title.Trim();
        MeasuredOn = measuredOn;
        Basis = basis;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Rules = rules;
        Areas = [.. areas];
    }

    /// <summary>Nach der Übernahme in „Räume und Flächen“: neue Räume verknüpfen.</summary>
    public void LinkRooms(IReadOnlyDictionary<Guid, Guid> roomByArea) =>
        Areas = [.. Areas.Select(a => roomByArea.TryGetValue(a.Id, out var room) ? a with { RoomId = room } : a)];

    public void Complete(Guid fileId, Guid by, DateTimeOffset at)
    {
        Status = MeasurementStatus.Final;
        FileId = fileId;
        FinalizedAt = at;
        FinalizedByUserId = by;
    }

    public void Reopen()
    {
        Status = MeasurementStatus.Draft;
        FinalizedAt = null;
        FinalizedByUserId = null;
    }

    public void Delete(DateTimeOffset at) => DeletedAt ??= at;
}

internal sealed class MeasurementSheetConfiguration : IEntityTypeConfiguration<MeasurementSheet>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    public void Configure(EntityTypeBuilder<MeasurementSheet> builder)
    {
        builder.ToTable("measurement_sheets");
        builder.ConfigureVersioned();
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Title).HasMaxLength(MeasurementSheet.MaxTitleLength);
        builder.Property(s => s.Note).HasMaxLength(MeasurementSheet.MaxNoteLength);
        builder.Property(s => s.Basis).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Rules).HasColumnType("jsonb").HasConversion(
            v => JsonSerializer.Serialize(v, Json), v => JsonSerializer.Deserialize<MeasurementRules>(v, Json)!);
        builder.Property(s => s.Areas).HasColumnType("jsonb").HasConversion(
            v => JsonSerializer.Serialize(v, Json), v => JsonSerializer.Deserialize<List<MeasurementArea>>(v, Json) ?? new List<MeasurementArea>(),
            new ValueComparer<List<MeasurementArea>>((a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json),
                v => JsonSerializer.Serialize(v, Json).GetHashCode(StringComparison.Ordinal),
                v => JsonSerializer.Deserialize<List<MeasurementArea>>(JsonSerializer.Serialize(v, Json), Json)!));
        builder.HasIndex(s => new { s.BauakteId, s.Number }).IsUnique();
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(s => s.BauakteId).OnDelete(DeleteBehavior.Cascade);
    }
}

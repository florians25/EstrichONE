using System.Text.RegularExpressions;
using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>
/// Interner Planbereich (Stammdaten): Ziel einer Einplanung ohne Baustelle, z. B. „VERW“ (Verwaltung, Büro), „LAGER“, „WERKST“
/// (Werkstatt) oder „SCHULUNG“. Personen werden darauf wie auf eine Baustelle geplant (<see cref="InternalAssignment"/>).
/// </summary>
public sealed partial class InternalArea : IVersionedEntity
{
    public const int MaxCodeLength = 6;

    public Guid Id { get; private set; }

    /// <summary>Kürzel in Großbuchstaben (1 bis 6 Zeichen), erscheint in Plantafel und Wochenplan.</summary>
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;

    /// <summary>Farbe #RRGGBB in Kalender und Planung (leer = Grau).</summary>
    public string? Color { get; private set; }
    public bool IsActive { get; private set; } = true;
    public int SortOrder { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private InternalArea()
    {
    }

    public static InternalArea Create(Guid id) => new() { Id = id };

    public void Update(string code, string name, string? color, bool isActive, int sortOrder)
    {
        var trimmed = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (!CodePattern().IsMatch(trimmed))
        {
            throw new ArgumentException($"Bitte ein Kürzel aus 1 bis {MaxCodeLength} Buchstaben oder Ziffern angeben (z. B. VERW).", nameof(code));
        }

        Code = trimmed;
        Name = PlanningText.Required(name, 60, "Bitte eine Bezeichnung angeben.");
        Color = PlanningText.Color(color);
        IsActive = isActive;
        SortOrder = Math.Clamp(sortOrder, 0, 999);
    }

    [GeneratedRegex("^[A-Z0-9ÄÖÜ]{1,6}$")]
    private static partial Regex CodePattern();
}

/// <summary>Standardbereich „VERW“ (feste ID; die Migration legt ihn in jeder Datenbank an, Tests nutzen denselben Wert).</summary>
public static class StandardInternalAreas
{
    public static readonly Guid Administration = Guid.Parse("01a20000-0000-7000-8000-000000000001");
    public const string AdministrationCode = "VERW";
    public const string AdministrationName = "Verwaltung";
    public const string AdministrationColor = "#5C6BC0";
}

/// <summary>
/// Einplanung auf einen internen Bereich: an einem Tag, ganztägig (ohne Uhrzeit) oder mit Zeit von bis, mit einer oder mehreren
/// Personen. Gegenstück zum <see cref="Assignment"/> (Baustelle); Konflikte (Doppelbelegung, Abwesenheit, Termin) gelten wie dort.
/// Mehrtägige Zeiträume sind mehrere Einträge (jeder Tag einzeln änderbar).
/// </summary>
public sealed class InternalAssignment : IVersionedEntity
{
    public Guid Id { get; private set; }
    public Guid AreaId { get; private set; }
    public DateOnly Day { get; private set; }

    /// <summary>Beginn; leer = ganztägig.</summary>
    public TimeOnly? StartTime { get; private set; }

    /// <summary>Ende (nur mit Beginn).</summary>
    public TimeOnly? EndTime { get; private set; }
    public List<Guid> UserIds { get; private set; } = [];
    public string? Notes { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private InternalAssignment()
    {
    }

    public static InternalAssignment Create(Guid id) => new() { Id = id };

    public void Update(Guid areaId, DateOnly day, TimeOnly? startTime, TimeOnly? endTime, IReadOnlyCollection<Guid> userIds, string? notes)
    {
        var people = userIds.Distinct().ToList();
        if (people.Count == 0)
        {
            throw new ArgumentException("Bitte mindestens eine Person auswählen.", nameof(userIds));
        }

        if (people.Count > 50)
        {
            throw new ArgumentException("Höchstens 50 Personen je Eintrag.", nameof(userIds));
        }

        if (startTime is null && endTime is not null)
        {
            throw new ArgumentException("Ein Ende braucht einen Beginn (ohne Uhrzeit gilt der ganze Tag).", nameof(endTime));
        }

        if (startTime is { } start && endTime is { } end && end <= start)
        {
            throw new ArgumentException("Das Ende muss nach dem Beginn liegen.", nameof(endTime));
        }

        AreaId = areaId;
        Day = day;
        StartTime = startTime;
        EndTime = endTime;
        UserIds = people;
        Notes = PlanningText.Optional(notes, 500);
    }

    /// <summary>Zeitraum am Tag für Überschneidungen (wie <see cref="Assignment.Span"/>).</summary>
    public (TimeOnly From, TimeOnly To) Span() =>
        StartTime is { } s ? (s, EndTime ?? TimeOnly.MaxValue) : (TimeOnly.MinValue, TimeOnly.MaxValue);
}

/// <summary>Interner Bereich für Auswahl und Stammdaten.</summary>
public sealed record InternalAreaView(Guid Id, string Code, string Name, string? Color, bool IsActive, int SortOrder, long Version)
{
    public static InternalAreaView Of(InternalArea a) => new(a.Id, a.Code, a.Name, a.Color, a.IsActive, a.SortOrder, a.Version);
}

/// <summary>Einplanung auf einen internen Bereich mit Konflikten (blockieren nicht, die Planung entscheidet).</summary>
/// <param name="StartTime">Leer = ganztägig.</param>
/// <param name="StandardRuleId">Eintrag aus dem Standard-Arbeitsplan (nicht gespeichert): Regel, aus der er stammt. Löschen über
/// <c>/planning/internal/{id}</c> nimmt nur diesen Tag heraus, Ändern legt für den Tag einen eigenen Eintrag an.</param>
public sealed record InternalAssignmentView(
    Guid Id, Guid AreaId, string AreaCode, string AreaName, string? AreaColor, DateOnly Day, TimeOnly? StartTime, TimeOnly? EndTime,
    IReadOnlyList<PersonRef> People, string? Notes, IReadOnlyList<string> Warnings, IReadOnlyList<StaffingConflict> Conflicts, long Version,
    Guid? StandardRuleId = null);

internal sealed class InternalAreaConfiguration : IEntityTypeConfiguration<InternalArea>
{
    public void Configure(EntityTypeBuilder<InternalArea> builder)
    {
        builder.ToTable("internal_areas");
        builder.ConfigureVersioned();
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Code).HasMaxLength(InternalArea.MaxCodeLength);
        builder.HasIndex(a => a.Code).IsUnique();
        builder.Property(a => a.Name).HasMaxLength(60);
        builder.Property(a => a.Color).HasMaxLength(7);
    }
}

internal sealed class InternalAssignmentConfiguration : IEntityTypeConfiguration<InternalAssignment>
{
    public void Configure(EntityTypeBuilder<InternalAssignment> builder)
    {
        builder.ToTable("internal_assignments", table => table.HasCheckConstraint("ck_internal_assignments_end", "end_time IS NULL OR start_time IS NOT NULL"));
        builder.ConfigureVersioned();
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.UserIds).HasColumnType("uuid[]");
        builder.Property(a => a.Notes).HasMaxLength(500);
        builder.HasOne<InternalArea>().WithMany().HasForeignKey(a => a.AreaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => a.Day);
        builder.HasIndex(a => a.UserIds).HasMethod("gin");
    }
}

using EstrichOne.Api.Infrastructure.Hosting;
using EstrichOne.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Measurements;

public enum NormStatus
{
    /// <summary>Gültige Ausgabe.</summary>
    Valid,

    /// <summary>Entwurf: nur zur Information, nie Grundlage eines Aufmaßes.</summary>
    Draft,

    /// <summary>Ersetzt oder zurückgezogen; bestehende Aufmaße behalten ihre Ausgabe.</summary>
    Withdrawn,
}

/// <summary>
/// Ausgabe einer Norm. Jede Ausgabe ist ein eigener Datensatz mit Stand und Quelle; neue Ausgaben ersetzen nie die Werte einer alten.
/// Abrechnungsregeln (<see cref="OpeningLimit"/>, <see cref="InterruptionLimit"/>) hat nur, wer sie braucht (ATV DIN 18353). Aufmaße
/// speichern Ausgabe und Werte als eigenen Stand (<see cref="MeasurementRules"/>).
/// </summary>
public sealed class NormEdition : IVersionedEntity
{
    public const int MaxStandardLength = 60;
    public const int MaxEditionLength = 20;
    public const int MaxTitleLength = 200;
    public const int MaxNoteLength = 1_000;

    public Guid Id { get; private set; }

    /// <summary>Norm, z. B. „ATV DIN 18353“.</summary>
    public string Standard { get; private set; } = string.Empty;

    /// <summary>Ausgabe als Jahr und Monat, z. B. „2023-09“.</summary>
    public string Edition { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public NormStatus Status { get; private set; }

    /// <summary>Quelle, Hinweise und eigene Anmerkungen.</summary>
    public string? Note { get; private set; }

    /// <summary>Einzelne Aussparungen bis einschließlich dieser Fläche (m²) werden nicht abgezogen.</summary>
    public decimal? OpeningLimit { get; private set; }

    /// <summary>Einzelne Unterbrechungen bis einschließlich dieser Länge (m) werden nicht abgezogen.</summary>
    public decimal? InterruptionLimit { get; private set; }

    /// <summary>Von EstrichONE mitgeliefert (Bezeichnung und Ausgabe fest, Stand und Hinweis änderbar).</summary>
    public bool BuiltIn { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private NormEdition()
    {
    }

    public static NormEdition Create(Guid id, string standard, string edition, string title, NormStatus status, string? note, decimal? openingLimit,
        decimal? interruptionLimit, bool builtIn = false) => new()
        {
            Id = id, Standard = standard.Trim(), Edition = edition.Trim(), Title = title.Trim(), Status = status,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), OpeningLimit = openingLimit, InterruptionLimit = interruptionLimit, BuiltIn = builtIn,
        };

    /// <summary>Grundlage für Aufmaße: gültig und mit Abrechnungsregeln.</summary>
    public bool IsBillingBasis => Status == NormStatus.Valid && OpeningLimit is not null && InterruptionLimit is not null;

    public void Update(string title, NormStatus status, string? note)
    {
        Title = title.Trim();
        Status = status;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    /// <summary>Grenzwerte ändern; nur bei selbst angelegten Ausgaben.</summary>
    public void ChangeLimits(decimal? openingLimit, decimal? interruptionLimit)
    {
        if (!BuiltIn)
        {
            OpeningLimit = openingLimit;
            InterruptionLimit = interruptionLimit;
        }
    }
}

internal sealed class NormEditionConfiguration : IEntityTypeConfiguration<NormEdition>
{
    public void Configure(EntityTypeBuilder<NormEdition> builder)
    {
        builder.ToTable("norm_editions");
        builder.ConfigureVersioned();
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Property(n => n.Standard).HasMaxLength(NormEdition.MaxStandardLength);
        builder.Property(n => n.Edition).HasMaxLength(NormEdition.MaxEditionLength);
        builder.Property(n => n.Title).HasMaxLength(NormEdition.MaxTitleLength);
        builder.Property(n => n.Note).HasMaxLength(NormEdition.MaxNoteLength);
        builder.Property(n => n.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(n => n.OpeningLimit).HasPrecision(8, 3);
        builder.Property(n => n.InterruptionLimit).HasPrecision(8, 3);
        builder.HasIndex(n => new { n.Standard, n.Edition, n.Status }).IsUnique();
    }
}

/// <summary>
/// Mitgelieferte Ausgaben: Fehlende werden ergänzt, vorhandene nie überschrieben (der Betrieb pflegt Stand und Hinweise selbst weiter).
/// </summary>
internal sealed class NormEditionSeed(EstrichOneDbContext db) : IDataInitializer
{
    public int Order => 25;

    internal static readonly (Guid Id, string Standard, string Edition, string Title, NormStatus Status, string Note, decimal? Opening, decimal? Interruption)[] BuiltIn =
    [
        (new("5d0b7f3e-6a51-4c0e-9d5e-183530202309"), "ATV DIN 18353", "2023-09", "VOB Teil C: Estricharbeiten", NormStatus.Valid,
            "Abschnitt 5, ergänzt durch ATV DIN 18299. Aussparungen bis einschließlich 0,10 m² und Unterbrechungen bis einschließlich 1,00 m werden nicht abgezogen, jeweils einzeln betrachtet. Fugen werden übermessen. Die Grenze von 2,50 m² anderer Gewerke gilt hier nicht.",
            0.10m, 1.00m),
        (new("5d0b7f3e-6a51-4c0e-9d5e-182020201907"), "DIN 18202", "2019-07", "Toleranzen im Hochbau: Bauwerke", NormStatus.Valid, "Geltende Ausgabe.", null, null),
        (new("5d0b7f3e-6a51-4c0e-9d5e-182020202608"), "DIN 18202", "2026-08", "Toleranzen im Hochbau: Bauwerke", NormStatus.Draft,
            "Entwurf. Nicht mit der geltenden Ausgabe 2019-07 gleichsetzen.", null, null),
        (new("5d0b7f3e-6a51-4c0e-9d5e-185600202208"), "DIN 18560-2", "2022-08", "Estriche im Bauwesen: Estriche und Heizestriche auf Dämmschichten", NormStatus.Valid,
            "Ausgabe bitte vor Verwendung prüfen.", null, null),
        (new("5d0b7f3e-6a51-4c0e-9d5e-185604201206"), "DIN 18560-4", "2012-06", "Estriche im Bauwesen: Estriche auf Trennschicht", NormStatus.Withdrawn,
            "Ersetzt durch die Ausgabe 2026-12.", null, null),
        (new("5d0b7f3e-6a51-4c0e-9d5e-185604202612"), "DIN 18560-4", "2026-12", "Estriche im Bauwesen: Estriche auf Trennschicht", NormStatus.Valid,
            "Neuausgabe Dezember 2026.", null, null),
    ];

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var known = await db.Set<NormEdition>().Select(n => new { n.Id, n.Standard, n.Edition, n.Status }).ToListAsync(cancellationToken);
        var missing = BuiltIn.Where(b => !known.Any(k => k.Id == b.Id || (k.Standard == b.Standard && k.Edition == b.Edition && k.Status == b.Status))).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        db.AddRange(missing.Select(b => NormEdition.Create(b.Id, b.Standard, b.Edition, b.Title, b.Status, b.Note, b.Opening, b.Interruption, builtIn: true)));
        await db.SaveChangesAsync(cancellationToken);
    }
}

using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Planning;

// Frühere Anbindung an einen externen Kalenderdienst (OAuth und laufender Abgleich). Sie ist entfernt: Termine kommen nur
// noch per einmaligem Import (.ics) herein und gehen per Abonnement (iCal) hinaus. Die Tabellen bleiben unverändert im
// Modell, damit vorhandene Daten erhalten bleiben und keine Migration etwas löscht; der Code liest und schreibt sie nicht mehr.

/// <summary>Nicht mehr verwendet: früherer OAuth-Zugang des Servers (Secret verschlüsselt).</summary>
public sealed class GoogleCalendarSettings
{
    public const int SingletonId = 1;

    public int Id { get; private set; } = SingletonId;
    public string? ClientId { get; set; }
    public string? ProtectedClientSecret { get; set; }
    public bool Enabled { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }

    public bool Configured => !string.IsNullOrWhiteSpace(ClientId) && ProtectedClientSecret is not null;
}

/// <summary>Nicht mehr verwendet: frühere Verbindung eines Benutzers (Refresh-Token verschlüsselt).</summary>
public sealed class GoogleCalendarConnection
{
    public Guid UserId { get; set; }
    public string? Email { get; set; }
    public string ProtectedRefreshToken { get; set; } = string.Empty;
    public DateTimeOffset ConnectedAt { get; set; }
    public DateTimeOffset? LastSyncAt { get; set; }
    public string? LastError { get; set; }
}

public enum GoogleSyncMode
{
    /// <summary>Nur von Google nach EstrichONE (Google bleibt führend).</summary>
    Import,

    /// <summary>In beide Richtungen: Änderungen in EstrichONE gehen auch nach Google.</summary>
    TwoWay,
}

/// <summary>Nicht mehr verwendet: früher abgeglichener externer Kalender.</summary>
public sealed class GoogleCalendarLink
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string GoogleCalendarId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Guid TargetCalendarId { get; set; }
    public GoogleSyncMode Mode { get; set; }
    public string? SyncToken { get; set; }
    public DateTimeOffset? LastSyncAt { get; set; }
    public string? LastError { get; set; }
    public int Imported { get; set; }
    public int Exported { get; set; }
}

/// <summary>Nicht mehr verwendet: vorgemerkte Löschung für den früheren beidseitigen Abgleich.</summary>
public sealed class GoogleCalendarDeletion
{
    public Guid Id { get; set; }
    public Guid LinkId { get; set; }
    public string GoogleEventId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class GoogleCalendarSettingsConfiguration : IEntityTypeConfiguration<GoogleCalendarSettings>
{
    public void Configure(EntityTypeBuilder<GoogleCalendarSettings> builder)
    {
        builder.ToTable("google_calendar_settings");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.ClientId).HasMaxLength(300);
        builder.Ignore(s => s.Configured);
    }
}

internal sealed class GoogleCalendarConnectionConfiguration : IEntityTypeConfiguration<GoogleCalendarConnection>
{
    public void Configure(EntityTypeBuilder<GoogleCalendarConnection> builder)
    {
        builder.ToTable("google_calendar_connections");
        builder.HasKey(c => c.UserId);
        builder.Property(c => c.Email).HasMaxLength(254);
        builder.Property(c => c.LastError).HasMaxLength(500);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class GoogleCalendarLinkConfiguration : IEntityTypeConfiguration<GoogleCalendarLink>
{
    public void Configure(EntityTypeBuilder<GoogleCalendarLink> builder)
    {
        builder.ToTable("google_calendar_links");
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.GoogleCalendarId).HasMaxLength(300);
        builder.Property(l => l.Name).HasMaxLength(200);
        builder.Property(l => l.Mode).HasConversion<string>().HasMaxLength(10);
        builder.Property(l => l.LastError).HasMaxLength(500);
        builder.HasOne<GoogleCalendarConnection>().WithMany().HasForeignKey(l => l.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Calendar>().WithMany().HasForeignKey(l => l.TargetCalendarId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(l => new { l.UserId, l.GoogleCalendarId }).IsUnique();
    }
}

internal sealed class GoogleCalendarDeletionConfiguration : IEntityTypeConfiguration<GoogleCalendarDeletion>
{
    public void Configure(EntityTypeBuilder<GoogleCalendarDeletion> builder)
    {
        builder.ToTable("google_calendar_deletions");
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.GoogleEventId).HasMaxLength(300);
        builder.HasOne<GoogleCalendarLink>().WithMany().HasForeignKey(d => d.LinkId).OnDelete(DeleteBehavior.Cascade);
    }
}

using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Planning;

/// <summary>Zugriff auf einen Kalender, aufsteigend.</summary>
public enum CalendarAccess
{
    None,

    /// <summary>Termine sehen.</summary>
    Read,

    /// <summary>Termine anlegen, ändern und löschen.</summary>
    Edit,

    /// <summary>Zusätzlich Name, Farbe, Freigaben und Löschen des Kalenders (Besitzer bzw. „Kalender verwalten“).</summary>
    Manage,
}

public enum CalendarPrincipalType
{
    User,
    Role,
    Crew,
}

/// <summary>Freigabe eines Kalenders für einen Benutzer, eine Rolle oder eine Kolonne (lesen oder bearbeiten).</summary>
public sealed class CalendarShare
{
    public Guid Id { get; private set; }
    public Guid CalendarId { get; private set; }
    public CalendarPrincipalType PrincipalType { get; private set; }
    public Guid PrincipalId { get; private set; }
    public CalendarAccess Access { get; private set; }

    private CalendarShare()
    {
    }

    public static CalendarShare Create(Guid calendarId, CalendarPrincipalType type, Guid principalId, CalendarAccess access) => new()
    {
        Id = Guid.CreateVersion7(), CalendarId = calendarId, PrincipalType = type, PrincipalId = principalId,
        Access = access is CalendarAccess.Read or CalendarAccess.Edit ? access : throw new ArgumentException("Freigabe nur zum Lesen oder Bearbeiten.", nameof(access)),
    };
}

/// <summary>
/// Persönliche Einstellung je Kalender bzw. Ebene: ausgeblendet, eigene Farbe, Filter (Ebene „Baustellenplanung“:
/// <c>mine</c>, <c>all</c> oder <c>crew:{id}</c>). Schlüssel: Kalender-ID oder <c>layer:planning</c> bzw. <c>layer:absences</c>.
/// Gilt auf allen Geräten des Benutzers.
/// </summary>
public sealed class CalendarUserSetting
{
    public Guid UserId { get; private set; }
    public string Key { get; private set; } = string.Empty;
    public bool Hidden { get; set; }
    public string? Color { get; set; }
    public string? Filter { get; set; }

    /// <summary>Nur Baustellenplanung: Farbe der Einsätze nach <c>bauakte</c>, <c>crew</c> oder <c>layer</c> (leer = Vorgabe).</summary>
    public string? ColorBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private CalendarUserSetting()
    {
    }

    public static CalendarUserSetting Create(Guid userId, string key) => new() { UserId = userId, Key = key };
}

public enum AttendeeResponse
{
    NeedsAction,
    Accepted,
    Tentative,
    Declined,
}

/// <summary>Antwort eines internen Teilnehmers (eigene Tabelle: Zu- und Absagen ändern den Termin und seine Version nicht).</summary>
public sealed class CalendarEventResponse
{
    public Guid EventId { get; private set; }
    public Guid UserId { get; private set; }
    public AttendeeResponse Status { get; set; }
    public string? Comment { get; set; }
    public DateTimeOffset RespondedAt { get; set; }

    private CalendarEventResponse()
    {
    }

    public static CalendarEventResponse Create(Guid eventId, Guid userId) => new() { EventId = eventId, UserId = userId };
}

/// <summary>
/// Abonnierbare Kalenderadresse (iCalendar, nur lesen) für Kalender-Apps wie Outlook oder Apple Kalender: ein oder mehrere
/// Kalender und auf Wunsch die eigenen Einsätze. Gespeichert ist nur der SHA-256 des geheimen Schlüssels; die Adresse
/// wird beim Erzeugen einmal angezeigt, kann jederzeit neu erzeugt (alte Adresse ungültig) oder widerrufen werden.
/// </summary>
public sealed class CalendarFeed
{
    public const string PlanningLayer = "planning";

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }

    /// <summary>Ältere Adressen: genau ein Kalender. Neue Adressen nutzen <see cref="CalendarIds"/>.</summary>
    public Guid? CalendarId { get; private set; }

    /// <summary>Ältere Adressen: <c>planning</c> für die eigenen Einsätze. Neue Adressen nutzen <see cref="IncludePlanning"/>.</summary>
    public string? Layer { get; private set; }

    /// <summary>Kalender des Abonnements (Rechte werden bei jedem Abruf neu geprüft).</summary>
    public List<Guid> CalendarIds { get; private set; } = [];

    /// <summary>Eigene Einsätze aus der Baustellenplanung einschließen.</summary>
    public bool IncludePlanning { get; private set; }

    /// <summary>Eigene Bezeichnung (z. B. „Handy“); ohne Angabe die Namen der Kalender.</summary>
    public string? Name { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? LastAccessAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Alle Kalender, auch aus älteren Adressen.</summary>
    public IReadOnlyList<Guid> AllCalendarIds => CalendarId is { } legacy && !CalendarIds.Contains(legacy) ? [legacy, .. CalendarIds] : CalendarIds;

    public bool Planning => IncludePlanning || Layer == PlanningLayer;

    private CalendarFeed()
    {
    }

    public static CalendarFeed Create(Guid userId, IReadOnlyCollection<Guid> calendarIds, bool includePlanning, string? name, string tokenHash,
        DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(), UserId = userId, CalendarIds = calendarIds.Distinct().ToList(), IncludePlanning = includePlanning,
        Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(), TokenHash = tokenHash, CreatedAt = now,
    };

    /// <summary>Neue Adresse: der alte Schlüssel gilt ab sofort nicht mehr.</summary>
    public void Rotate(string tokenHash)
    {
        TokenHash = tokenHash;
        LastAccessAt = null;
    }
}

/// <summary>Gesendete Erinnerung (je Termin, Vorkommen und Vorlauf genau einmal).</summary>
public sealed class CalendarReminderSent
{
    public Guid EventId { get; private set; }
    public DateTime OccurrenceStart { get; private set; }
    public int Minutes { get; private set; }
    public DateTimeOffset SentAt { get; private set; }

    private CalendarReminderSent()
    {
    }

    public static CalendarReminderSent Create(Guid eventId, DateTime occurrenceStart, int minutes, DateTimeOffset now) =>
        new() { EventId = eventId, OccurrenceStart = occurrenceStart, Minutes = minutes, SentAt = now };
}

internal sealed class CalendarShareConfiguration : IEntityTypeConfiguration<CalendarShare>
{
    public void Configure(EntityTypeBuilder<CalendarShare> builder)
    {
        builder.ToTable("calendar_shares");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.PrincipalType).HasConversion<string>().HasMaxLength(10);
        builder.Property(s => s.Access).HasConversion<string>().HasMaxLength(10);
        builder.HasOne<Calendar>().WithMany().HasForeignKey(s => s.CalendarId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(s => new { s.CalendarId, s.PrincipalType, s.PrincipalId }).IsUnique();
        builder.HasIndex(s => s.PrincipalId);
    }
}

internal sealed class CalendarUserSettingConfiguration : IEntityTypeConfiguration<CalendarUserSetting>
{
    public void Configure(EntityTypeBuilder<CalendarUserSetting> builder)
    {
        builder.ToTable("calendar_user_settings");
        builder.HasKey(s => new { s.UserId, s.Key });
        builder.Property(s => s.Key).HasMaxLength(60);
        builder.Property(s => s.Color).HasMaxLength(7);
        builder.Property(s => s.Filter).HasMaxLength(60);
        builder.Property(s => s.ColorBy).HasMaxLength(20);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CalendarEventResponseConfiguration : IEntityTypeConfiguration<CalendarEventResponse>
{
    public void Configure(EntityTypeBuilder<CalendarEventResponse> builder)
    {
        builder.ToTable("calendar_event_responses");
        builder.HasKey(r => new { r.EventId, r.UserId });
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Comment).HasMaxLength(300);
        builder.HasOne<CalendarEvent>().WithMany().HasForeignKey(r => r.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => r.UserId);
    }
}

internal sealed class CalendarFeedConfiguration : IEntityTypeConfiguration<CalendarFeed>
{
    public void Configure(EntityTypeBuilder<CalendarFeed> builder)
    {
        builder.ToTable("calendar_feeds");
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Layer).HasMaxLength(20);
        builder.Property(f => f.Name).HasMaxLength(100);
        builder.Property(f => f.CalendarIds).HasColumnType("uuid[]").HasDefaultValueSql("'{}'::uuid[]");
        builder.Ignore(f => f.AllCalendarIds);
        builder.Ignore(f => f.Planning);
        builder.Property(f => f.TokenHash).HasMaxLength(64);
        builder.HasIndex(f => f.TokenHash).IsUnique();
        builder.HasIndex(f => f.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Calendar>().WithMany().HasForeignKey(f => f.CalendarId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CalendarReminderSentConfiguration : IEntityTypeConfiguration<CalendarReminderSent>
{
    public void Configure(EntityTypeBuilder<CalendarReminderSent> builder)
    {
        builder.ToTable("calendar_reminders_sent");
        builder.HasKey(r => new { r.EventId, r.OccurrenceStart, r.Minutes });
        builder.Property(r => r.OccurrenceStart).HasColumnType("timestamp without time zone");
        builder.HasOne<CalendarEvent>().WithMany().HasForeignKey(r => r.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => r.SentAt);
    }
}

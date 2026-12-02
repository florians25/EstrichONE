using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Subcontractors;

/// <summary>
/// Subunternehmer (Firma) mit Zugängen zum Portal. Meist schon als Kontakt oder Lieferant vorhanden; die Verknüpfung
/// dient nur der Übernahme von Name und Kontaktdaten, Rechte hängen allein an den Freigaben.
/// </summary>
public sealed class Subcontractor : IVersionedEntity
{
    public const int MaxNameLength = 200;

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gewerk, z. B. „Fliesen“ oder „Bodenbelag“.</summary>
    public string? Trade { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }

    /// <summary>Interne Notiz des Büros, nie im Portal sichtbar.</summary>
    public string? Notes { get; private set; }
    public Guid? ContactId { get; private set; }
    public Guid? SupplierId { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>E-Mail an die Zugänge bei neuer Freigabe, neuen Dokumenten und Antworten des Büros.</summary>
    public bool NotifyByEmail { get; private set; } = true;

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private Subcontractor()
    {
    }

    public static Subcontractor Create(Guid id) => new() { Id = id };

    public void Update(string name, string? trade, string? email, string? phone, string? notes, Guid? contactId, Guid? supplierId)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Bitte einen Namen angeben.", nameof(name)) : name.Trim();
        Trade = Clean(trade);
        Email = Clean(email);
        Phone = Clean(phone);
        Notes = Clean(notes);
        ContactId = contactId;
        SupplierId = supplierId;
    }

    public void SetActive(bool active) => IsActive = active;

    public void SetNotifications(bool byEmail) => NotifyByEmail = byEmail;

    internal static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>Zugang (Benutzerkonto) eines Subunternehmers; ein Konto gehört genau zu einer Firma.</summary>
public sealed class SubcontractorAccount
{
    public Guid UserId { get; private set; }
    public Guid SubcontractorId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private SubcontractorAccount()
    {
    }

    public static SubcontractorAccount Create(Guid userId, Guid subcontractorId, DateTimeOffset at) =>
        new() { UserId = userId, SubcontractorId = subcontractorId, CreatedAt = at };
}

/// <summary>
/// Freigabe einer Bauakte für einen Subunternehmer: Zeitraum und sichtbare Bereiche. Ohne Freigabe (oder außerhalb des
/// Zeitraums) sieht der Subunternehmer von der Bauakte nichts.
/// </summary>
public sealed class SubcontractorShare : IVersionedEntity
{
    public const int MaxInfoLength = 3000;

    public Guid Id { get; private set; }
    public Guid SubcontractorId { get; private set; }
    public Guid BauakteId { get; private set; }

    /// <summary>Erster Tag mit Zugriff (leer: ab sofort).</summary>
    public DateOnly? ValidFrom { get; private set; }

    /// <summary>Letzter Tag mit Zugriff (leer: unbefristet).</summary>
    public DateOnly? ValidUntil { get; private set; }

    public bool ShowPlans { get; private set; } = true;
    public bool ShowDocuments { get; private set; }
    public bool ShowInfo { get; private set; } = true;
    public bool ShowAppointments { get; private set; } = true;
    public bool ShowPhotos { get; private set; }
    public bool AllowUpload { get; private set; } = true;
    public bool AllowMessages { get; private set; } = true;

    /// <summary>Hinweis des Büros an den Subunternehmer (z. B. Leistungsumfang, Besonderheiten).</summary>
    public string? Info { get; private set; }

    /// <summary>Einzeln freigegebene Dokumente der Bauakte (Bereich „Dokumente“).</summary>
    public List<Guid> DocumentFileIds { get; private set; } = [];
    public Guid CreatedByUserId { get; private set; }

    /// <summary>Stand der E-Mail „Neue Dokumente“: Dateien danach werden beim nächsten Lauf gemeldet.</summary>
    public DateTimeOffset? LastNotifiedAt { get; private set; }

    public void Notified(DateTimeOffset at) => LastNotifiedAt = at;

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private SubcontractorShare()
    {
    }

    public static SubcontractorShare Create(Guid id, Guid subcontractorId, Guid bauakteId, Guid createdBy) =>
        new() { Id = id, SubcontractorId = subcontractorId, BauakteId = bauakteId, CreatedByUserId = createdBy };

    public void Update(DateOnly? from, DateOnly? until, bool plans, bool documents, bool info, bool appointments, bool photos, bool upload,
        bool messages, string? text, IEnumerable<Guid> documentFileIds)
    {
        if (from is not null && until is not null && until < from)
        {
            throw new ArgumentException("Das Ende der Freigabe liegt vor dem Beginn.", nameof(until));
        }

        ValidFrom = from;
        ValidUntil = until;
        ShowPlans = plans;
        ShowDocuments = documents;
        ShowInfo = info;
        ShowAppointments = appointments;
        ShowPhotos = photos;
        AllowUpload = upload;
        AllowMessages = messages;
        Info = Subcontractor.Clean(text) is { } t && t.Length > MaxInfoLength ? t[..MaxInfoLength] : Subcontractor.Clean(text);
        DocumentFileIds = documentFileIds.Distinct().ToList();
    }

    /// <summary>Gilt die Freigabe am Tag <paramref name="today"/>?</summary>
    public bool IsActiveOn(DateOnly today) => (ValidFrom is null || ValidFrom <= today) && (ValidUntil is null || ValidUntil >= today);
}

/// <summary>Termin des Subunternehmers auf der Baustelle (vom Büro gepflegt, im Portal sichtbar).</summary>
public sealed class SubcontractorAppointment : IVersionedEntity
{
    public const int MaxTitleLength = 200;

    public Guid Id { get; private set; }
    public Guid ShareId { get; private set; }
    public DateOnly Date { get; private set; }
    public DateOnly? EndDate { get; private set; }
    public TimeOnly? StartTime { get; private set; }
    public TimeOnly? EndTime { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Note { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private SubcontractorAppointment()
    {
    }

    public static SubcontractorAppointment Create(Guid id, Guid shareId) => new() { Id = id, ShareId = shareId };

    public void Update(DateOnly date, DateOnly? endDate, TimeOnly? start, TimeOnly? end, string title, string? note)
    {
        if (endDate is not null && endDate < date)
        {
            throw new ArgumentException("Das Ende liegt vor dem Beginn.", nameof(endDate));
        }

        Date = date;
        EndDate = endDate == date ? null : endDate;
        StartTime = start;
        EndTime = end;
        Title = string.IsNullOrWhiteSpace(title) ? throw new ArgumentException("Bitte eine Bezeichnung angeben.", nameof(title)) : title.Trim();
        Note = Subcontractor.Clean(note);
    }
}

/// <summary>Nachricht zwischen Subunternehmer und Büro zu einer freigegebenen Bauakte.</summary>
public sealed class SubcontractorMessage
{
    public const int MaxTextLength = 4000;

    public Guid Id { get; private set; }
    public Guid ShareId { get; private set; }
    public Guid BauakteId { get; private set; }
    public Guid SubcontractorId { get; private set; }
    public Guid AuthorUserId { get; private set; }

    /// <summary>Antwort aus dem Büro (sonst vom Subunternehmer).</summary>
    public bool FromOffice { get; private set; }
    public string Text { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Vom Empfänger gelesen: Nachrichten des Subunternehmers vom Büro, Antworten des Büros vom Subunternehmer.</summary>
    public DateTimeOffset? ReadAt { get; private set; }

    private SubcontractorMessage()
    {
    }

    public static SubcontractorMessage Create(Guid id, SubcontractorShare share, Guid author, bool fromOffice, string text, DateTimeOffset at)
    {
        var clean = Subcontractor.Clean(text) ?? throw new ArgumentException("Bitte eine Nachricht eingeben.", nameof(text));
        return new SubcontractorMessage
        {
            Id = id, ShareId = share.Id, BauakteId = share.BauakteId, SubcontractorId = share.SubcontractorId, AuthorUserId = author,
            FromOffice = fromOffice, Text = clean.Length > MaxTextLength ? clean[..MaxTextLength] : clean, CreatedAt = at,
        };
    }

    public void MarkRead(DateTimeOffset at) => ReadAt ??= at;
}

/// <summary>Letzter Besuch einer Baustelle im Portal (je Zugang): Grundlage für „Neu seit letztem Besuch“.</summary>
public sealed class SubcontractorVisit
{
    public Guid UserId { get; private set; }
    public Guid BauakteId { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    private SubcontractorVisit()
    {
    }

    public static SubcontractorVisit Create(Guid userId, Guid bauakteId, DateTimeOffset at) => new() { UserId = userId, BauakteId = bauakteId, LastSeenAt = at };

    public void Seen(DateTimeOffset at) => LastSeenAt = at;
}

/// <summary>
/// „Passwort vergessen“ im Portal: einmaliger Link mit Ablauf. Gespeichert wird nur der SHA-256 des Schlüssels.
/// </summary>
public sealed class PortalPasswordReset
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(60);

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }

    private PortalPasswordReset()
    {
    }

    public static PortalPasswordReset Create(Guid userId, string tokenHash, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now), UserId = userId, TokenHash = tokenHash, CreatedAt = now, ExpiresAt = now + Lifetime,
    };

    public bool IsValid(DateTimeOffset now) => UsedAt is null && ExpiresAt > now;

    public void Use(DateTimeOffset now) => UsedAt = now;
}

internal sealed class SubcontractorVisitConfiguration : IEntityTypeConfiguration<SubcontractorVisit>
{
    public void Configure(EntityTypeBuilder<SubcontractorVisit> builder)
    {
        builder.ToTable("subcontractor_visits");
        builder.HasKey(v => new { v.UserId, v.BauakteId });
        builder.HasOne<User>().WithMany().HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(v => v.BauakteId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PortalPasswordResetConfiguration : IEntityTypeConfiguration<PortalPasswordReset>
{
    public void Configure(EntityTypeBuilder<PortalPasswordReset> builder)
    {
        builder.ToTable("portal_password_resets");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.TokenHash).HasMaxLength(64).IsFixedLength();
        builder.HasIndex(r => r.TokenHash).IsUnique();
        builder.HasIndex(r => r.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SubcontractorConfiguration : IEntityTypeConfiguration<Subcontractor>
{
    public void Configure(EntityTypeBuilder<Subcontractor> builder)
    {
        builder.ToTable("subcontractors");
        builder.ConfigureVersioned();
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(Subcontractor.MaxNameLength);
        builder.Property(s => s.Trade).HasMaxLength(100);
        builder.Property(s => s.Email).HasMaxLength(User.MaxEmailLength);
        builder.Property(s => s.Phone).HasMaxLength(50);
        builder.Property(s => s.Notes).HasMaxLength(2000);
        builder.HasIndex(s => s.Name);
    }
}

internal sealed class SubcontractorAccountConfiguration : IEntityTypeConfiguration<SubcontractorAccount>
{
    public void Configure(EntityTypeBuilder<SubcontractorAccount> builder)
    {
        builder.ToTable("subcontractor_accounts");
        builder.HasKey(a => a.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Subcontractor>().WithMany().HasForeignKey(a => a.SubcontractorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => a.SubcontractorId);
    }
}

internal sealed class SubcontractorShareConfiguration : IEntityTypeConfiguration<SubcontractorShare>
{
    public void Configure(EntityTypeBuilder<SubcontractorShare> builder)
    {
        builder.ToTable("subcontractor_shares");
        builder.ConfigureVersioned();
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Info).HasMaxLength(SubcontractorShare.MaxInfoLength);
        builder.Property(s => s.DocumentFileIds).HasColumnType("uuid[]");
        builder.HasOne<Subcontractor>().WithMany().HasForeignKey(s => s.SubcontractorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(s => s.BauakteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(s => new { s.SubcontractorId, s.BauakteId }).IsUnique();
        builder.HasIndex(s => s.BauakteId);
    }
}

internal sealed class SubcontractorAppointmentConfiguration : IEntityTypeConfiguration<SubcontractorAppointment>
{
    public void Configure(EntityTypeBuilder<SubcontractorAppointment> builder)
    {
        builder.ToTable("subcontractor_appointments");
        builder.ConfigureVersioned();
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Title).HasMaxLength(SubcontractorAppointment.MaxTitleLength);
        builder.Property(a => a.Note).HasMaxLength(2000);
        builder.HasOne<SubcontractorShare>().WithMany().HasForeignKey(a => a.ShareId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => new { a.ShareId, a.Date });
    }
}

internal sealed class SubcontractorMessageConfiguration : IEntityTypeConfiguration<SubcontractorMessage>
{
    public void Configure(EntityTypeBuilder<SubcontractorMessage> builder)
    {
        builder.ToTable("subcontractor_messages");
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Text).HasMaxLength(SubcontractorMessage.MaxTextLength);
        builder.HasOne<SubcontractorShare>().WithMany().HasForeignKey(m => m.ShareId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => new { m.ShareId, m.CreatedAt });
        builder.HasIndex(m => m.BauakteId);
    }
}

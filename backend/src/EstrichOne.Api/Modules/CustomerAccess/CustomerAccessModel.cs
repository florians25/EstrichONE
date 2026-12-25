using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.CustomerAccess;

/// <summary>
/// Zugang eines Kunden zum Kundenportal. Bewusst kein Benutzerkonto: Kunden haben keine Rollen und keine Rechte in EstrichONE und können sich
/// weder im Büro noch in den Apps anmelden.
/// </summary>
public sealed class CustomerAccount : IVersionedEntity
{
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 254;
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);
    public static readonly TimeSpan ResetLifetime = TimeSpan.FromHours(1);

    public Guid Id { get; private set; }
    public Guid ContactId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>Anmeldename in Kleinbuchstaben, im ganzen Betrieb eindeutig.</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>Leer, bis der Kunde über den Link ein Passwort gewählt hat.</summary>
    public string? PasswordHash { get; private set; }
    public bool IsActive { get; private set; } = true;
    public int FailedAttempts { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public DateTimeOffset? LastLoginAt { get; private set; }

    /// <summary>E-Mails über Neuigkeiten; der Kunde kann sie im Portal abbestellen.</summary>
    public bool MailUpdates { get; private set; } = true;

    /// <summary>SHA-256 des Links für Einladung oder neues Passwort; der Link selbst wird nie gespeichert.</summary>
    public string? LinkHash { get; private set; }
    public DateTimeOffset? LinkIssuedAt { get; private set; }
    public DateTimeOffset? LinkExpiresAt { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private CustomerAccount()
    {
    }

    public static CustomerAccount Create(Guid id, Guid contactId, string name, string email) =>
        new() { Id = id, ContactId = contactId, Name = name.Trim(), Email = Normalize(email) };

    public static string Normalize(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    public string IssueLink(DateTimeOffset now, TimeSpan lifetime)
    {
        var token = CustomerTokens.New();
        LinkHash = CustomerTokens.Hash(token);
        LinkIssuedAt = now;
        LinkExpiresAt = now + lifetime;
        return token;
    }

    public void SetPassword(string hash)
    {
        PasswordHash = hash;
        LinkHash = null;
        LinkExpiresAt = null;
        FailedAttempts = 0;
        LockedUntil = null;
    }

    public void Failed(DateTimeOffset now)
    {
        FailedAttempts++;
        if (FailedAttempts >= MaxFailedAttempts)
        {
            FailedAttempts = 0;
            LockedUntil = now + LockTime;
        }
    }

    public void SignedIn(DateTimeOffset now)
    {
        FailedAttempts = 0;
        LockedUntil = null;
        LastLoginAt = now;
    }

    public void SetMailUpdates(bool on) => MailUpdates = on;

    public void SetActive(bool active)
    {
        IsActive = active;
        LinkHash = null;
        LinkExpiresAt = null;
        FailedAttempts = 0;
        LockedUntil = null;
    }
}

/// <summary>Zufällige Kennungen (256 Bit) für Sitzung und Link; gespeichert wird nur der SHA-256.</summary>
internal static class CustomerTokens
{
    public static string New() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    public static bool LooksValid(string? token) => token is { Length: 64 } && token.All(char.IsAsciiHexDigitLower);

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}

/// <summary>Anmeldung eines Kunden in einem Browser.</summary>
public sealed class CustomerSession
{
    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    private CustomerSession()
    {
    }

    public static CustomerSession Create(Guid accountId, string token, DateTimeOffset now, TimeSpan lifetime) =>
        new() { Id = Guid.CreateVersion7(now), AccountId = accountId, TokenHash = CustomerTokens.Hash(token), CreatedAt = now, ExpiresAt = now + lifetime };
}

/// <summary>Termin, den der Kunde sieht. Vom Büro eingetragen; die interne Planung bleibt intern.</summary>
public sealed record CustomerAppointment(DateOnly Date, DateOnly? EndDate, TimeOnly? StartTime, TimeOnly? EndTime, string Title, string? Note);

/// <summary>
/// Freigabe einer Bauakte für ihren Kunden. Gilt nur, solange die Bauakte demselben Kunden gehört: Nach einem Wechsel des Kunden
/// muss das Büro neu freigeben.
/// </summary>
public sealed class CustomerShare : IVersionedEntity
{
    public const int MaxInfoLength = 4000;
    public const int MaxAppointments = 50;
    public const int MaxFiles = 500;

    public Guid BauakteId { get; private set; }
    public Guid ContactId { get; private set; }

    /// <summary>Hinweis des Büros an den Kunden.</summary>
    public string? Info { get; private set; }
    public bool AllowMessages { get; private set; } = true;

    /// <summary>Kunden bei Neuem von selbst per E-Mail informieren.</summary>
    public bool MailUpdates { get; private set; } = true;

    /// <summary>Einzeln freigegebene Dokumente und Fotos.</summary>
    public List<Guid> FileIds { get; private set; } = [];
    public List<CustomerAppointment> Appointments { get; private set; } = [];
    public Guid CreatedByUserId { get; private set; }

    /// <summary>Adresse des Portals beim letzten Speichern, für E-Mails ohne laufende Anfrage.</summary>
    public string? PortalUrl { get; private set; }

    /// <summary>Stand, den der Kunde kennt.</summary>
    public string? KnownStatus { get; private set; }

    /// <summary>Abweichender Stand, der erst nach kurzer Wartezeit gemeldet wird.</summary>
    public string? PendingStatus { get; private set; }
    public DateTimeOffset? PendingSince { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private CustomerShare()
    {
    }

    /// <summary>Beim Freigeben steht der Stand schon in der ersten Meldung.</summary>
    public void StatusKnown(string status)
    {
        KnownStatus = status;
        PendingStatus = null;
        PendingSince = null;
    }

    public static CustomerShare Create(Guid bauakteId, Guid createdBy) => new() { BauakteId = bauakteId, CreatedByUserId = createdBy };

    public void Update(Guid contactId, string? info, bool allowMessages, IEnumerable<Guid> fileIds, IEnumerable<CustomerAppointment> appointments, bool mailUpdates, string portalUrl)
    {
        ContactId = contactId;
        MailUpdates = mailUpdates;
        PortalUrl = portalUrl;
        Info = string.IsNullOrWhiteSpace(info) ? null : info.Trim();
        AllowMessages = allowMessages;
        FileIds = fileIds.Distinct().ToList();
        Appointments = appointments.OrderBy(a => a.Date).ThenBy(a => a.StartTime).ToList();
    }
}

/// <summary>Neuigkeit zu einer freigegebenen Bauakte, wie der Kunde sie im Portal liest.</summary>
public sealed class CustomerUpdate
{
    public const int MaxDetailLength = 4000;

    public Guid Id { get; private set; }
    public Guid BauakteId { get; private set; }
    public Guid ContactId { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string? Detail { get; private set; }

    /// <summary>Der Kunde wurde darüber per E-Mail informiert.</summary>
    public bool Mailed { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private CustomerUpdate()
    {
    }

    internal static CustomerUpdate Create(CustomerShare share, CustomerNewsItem item, bool mailed, DateTimeOffset at) => new()
    {
        Id = Guid.CreateVersion7(at), BauakteId = share.BauakteId, ContactId = share.ContactId, Kind = item.Kind,
        Title = item.Title.Length > 300 ? item.Title[..300] : item.Title, Detail = item.Detail is { Length: > MaxDetailLength } d ? d[..MaxDetailLength] : item.Detail,
        Mailed = mailed, CreatedAt = at,
    };
}

/// <summary>Nachricht zwischen Kunde und Büro zu einer Bauakte.</summary>
public sealed class CustomerMessage
{
    public const int MaxTextLength = 3000;

    public Guid Id { get; private set; }
    public Guid BauakteId { get; private set; }

    /// <summary>Kunde, mit dem die Unterhaltung geführt wird. Ein späterer Kunde derselben Bauakte sieht sie nicht.</summary>
    public Guid ContactId { get; private set; }
    public bool FromOffice { get; private set; }
    public string AuthorName { get; private set; } = string.Empty;
    public string Text { get; private set; } = string.Empty;

    /// <summary>Dateien des Kunden; sie liegen in der Bauakte.</summary>
    public List<Guid> FileIds { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Von der Gegenseite gelesen.</summary>
    public DateTimeOffset? ReadAt { get; private set; }

    private CustomerMessage()
    {
    }

    public static CustomerMessage Create(CustomerShare share, bool fromOffice, string author, string text, IEnumerable<Guid> fileIds, DateTimeOffset at) => new()
    {
        Id = Guid.CreateVersion7(at), BauakteId = share.BauakteId, ContactId = share.ContactId, FromOffice = fromOffice, AuthorName = author,
        Text = text.Trim(), FileIds = fileIds.ToList(), CreatedAt = at,
    };
}

internal sealed class CustomerAccountConfiguration : IEntityTypeConfiguration<CustomerAccount>
{
    public void Configure(EntityTypeBuilder<CustomerAccount> builder)
    {
        builder.ToTable("customer_accounts");
        builder.ConfigureVersioned();
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Name).HasMaxLength(CustomerAccount.MaxNameLength);
        builder.Property(a => a.Email).HasMaxLength(CustomerAccount.MaxEmailLength);
        builder.HasIndex(a => a.Email).IsUnique();
        builder.Property(a => a.PasswordHash).HasMaxLength(300);
        builder.Property(a => a.MailUpdates).HasDefaultValue(true).HasSentinel(true);
        builder.Property(a => a.LinkHash).HasMaxLength(64);
        builder.HasIndex(a => a.LinkHash).IsUnique().HasFilter("link_hash IS NOT NULL");
        builder.HasOne<Contact>().WithMany().HasForeignKey(a => a.ContactId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CustomerSessionConfiguration : IEntityTypeConfiguration<CustomerSession>
{
    public void Configure(EntityTypeBuilder<CustomerSession> builder)
    {
        builder.ToTable("customer_sessions");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.TokenHash).HasMaxLength(64);
        builder.HasIndex(s => s.TokenHash).IsUnique();
        builder.HasOne<CustomerAccount>().WithMany().HasForeignKey(s => s.AccountId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CustomerShareConfiguration : IEntityTypeConfiguration<CustomerShare>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<CustomerShare> builder)
    {
        builder.ToTable("customer_shares");
        builder.HasKey(s => s.BauakteId);
        builder.Property(s => s.BauakteId).ValueGeneratedNever();
        builder.ConfigureVersioned();
        builder.Property(s => s.Info).HasMaxLength(CustomerShare.MaxInfoLength);
        builder.Property(s => s.MailUpdates).HasDefaultValue(true).HasSentinel(true);
        builder.Property(s => s.PortalUrl).HasMaxLength(500);
        builder.Property(s => s.KnownStatus).HasMaxLength(60);
        builder.Property(s => s.PendingStatus).HasMaxLength(60);
        builder.Property(s => s.Appointments).HasColumnType("jsonb").HasConversion(
            list => JsonSerializer.Serialize(list, Json), json => JsonSerializer.Deserialize<List<CustomerAppointment>>(json, Json) ?? new List<CustomerAppointment>(),
            new ValueComparer<List<CustomerAppointment>>((a, b) => a!.SequenceEqual(b!), v => v.Count, v => v.ToList()));
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(s => s.BauakteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Contact>().WithMany().HasForeignKey(s => s.ContactId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CustomerUpdateConfiguration : IEntityTypeConfiguration<CustomerUpdate>
{
    public void Configure(EntityTypeBuilder<CustomerUpdate> builder)
    {
        builder.ToTable("customer_updates");
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Kind).HasMaxLength(20);
        builder.Property(u => u.Title).HasMaxLength(300);
        builder.Property(u => u.Detail).HasMaxLength(CustomerUpdate.MaxDetailLength);
        builder.HasIndex(u => new { u.BauakteId, u.ContactId, u.CreatedAt });
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(u => u.BauakteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Contact>().WithMany().HasForeignKey(u => u.ContactId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CustomerMessageConfiguration : IEntityTypeConfiguration<CustomerMessage>
{
    public void Configure(EntityTypeBuilder<CustomerMessage> builder)
    {
        builder.ToTable("customer_messages");
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.AuthorName).HasMaxLength(CustomerAccount.MaxNameLength);
        builder.Property(m => m.Text).HasMaxLength(CustomerMessage.MaxTextLength);
        builder.HasIndex(m => new { m.BauakteId, m.ContactId, m.CreatedAt });
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(m => m.BauakteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Contact>().WithMany().HasForeignKey(m => m.ContactId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Zugänge verhindern das Löschen eines Kunden nicht; sie verschwinden mit ihm, ebenso Freigaben und Nachrichten.</summary>
internal sealed class CustomerAccessReferences(EstrichOneDbContext db) : ICustomerReferenceSource
{
    public Task<IReadOnlyList<CustomerReference>> FindAsync(Guid contactId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CustomerReference>>([]);

    public async Task AnonymizeAsync(Guid contactId, string replacementName, CancellationToken cancellationToken)
    {
        db.RemoveRange(await db.Set<CustomerAccount>().Where(a => a.ContactId == contactId).ToListAsync(cancellationToken));
        db.RemoveRange(await db.Set<CustomerShare>().Where(s => s.ContactId == contactId).ToListAsync(cancellationToken));
        db.RemoveRange(await db.Set<CustomerMessage>().Where(m => m.ContactId == contactId).ToListAsync(cancellationToken));
        db.RemoveRange(await db.Set<CustomerUpdate>().Where(u => u.ContactId == contactId).ToListAsync(cancellationToken));
    }
}

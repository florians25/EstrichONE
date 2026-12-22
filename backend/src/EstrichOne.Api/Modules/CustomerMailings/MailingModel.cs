using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Contacts.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.CustomerMailings;

/// <summary>
/// Anlass eines Rundschreibens. Werbung geht nur an Kunden mit vermerkter Einwilligung (§ 7 UWG), sachliche Mitteilungen
/// (Betriebsferien, Terminhinweise) an alle ohne Sperrvermerk.
/// </summary>
public enum MailingPurpose
{
    Information,
    Advertising,
}

/// <summary>Vermerk am Kunden: darf Rundschreiben erhalten. Ohne Vermerk nur sachliche Mitteilungen.</summary>
public enum MailingConsentState
{
    /// <summary>Einwilligung in Werbung liegt vor (Nachweis in der Bemerkung).</summary>
    Allowed,

    /// <summary>Der Kunde möchte keine Rundschreiben.</summary>
    Blocked,
}

/// <summary>Einwilligung bzw. Sperre je Kunde mit Zeitpunkt und Person (Nachweis).</summary>
public sealed class MailingConsent
{
    public Guid ContactId { get; private set; }
    public MailingConsentState State { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public Guid RecordedByUserId { get; private set; }

    private MailingConsent()
    {
    }

    public MailingConsent(Guid contactId) => ContactId = contactId;

    public void Record(MailingConsentState state, string? note, Guid userId, DateTimeOffset at)
    {
        State = state;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RecordedByUserId = userId;
        RecordedAt = at;
    }
}

/// <summary>Textvorlage für Rundschreiben.</summary>
public sealed class MailingTemplate : IAuditedEntity
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public MailingPurpose Purpose { get; private set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private MailingTemplate()
    {
    }

    public MailingTemplate(Guid id) => Id = id;

    public void Update(string name, string subject, string body, MailingPurpose purpose)
    {
        Name = name.Trim();
        Subject = subject.Trim();
        Body = body.Trim();
        Purpose = purpose;
    }
}

/// <summary>Ein Rundschreiben: jeder Empfänger bekommt eine eigene E-Mail, die im Postausgang nachverfolgt wird.</summary>
public sealed class Mailing : IAuditedEntity
{
    public const int MaxRecipients = 500;

    public Guid Id { get; private set; }
    public string Subject { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public MailingPurpose Purpose { get; private set; }
    public string? SenderAddress { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private Mailing()
    {
    }

    public Mailing(Guid id, string subject, string body, MailingPurpose purpose, string? senderAddress, Guid userId)
    {
        Id = id;
        Subject = subject.Trim();
        Body = body.Trim();
        Purpose = purpose;
        SenderAddress = string.IsNullOrWhiteSpace(senderAddress) ? null : senderAddress.Trim();
        CreatedByUserId = userId;
    }
}

/// <summary>Empfänger eines Rundschreibens mit Verweis auf die einzelne E-Mail.</summary>
public sealed class MailingRecipient
{
    public Guid MailingId { get; private set; }
    public Guid ContactId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public Guid? MailId { get; private set; }

    /// <summary>Grund, falls keine E-Mail eingereiht wurde.</summary>
    public string? Problem { get; private set; }

    private MailingRecipient()
    {
    }

    public MailingRecipient(Guid mailingId, Guid contactId, string name, string address)
    {
        MailingId = mailingId;
        ContactId = contactId;
        Name = name;
        Address = address;
    }

    public void Queued(Guid mailId)
    {
        MailId = mailId;
        Problem = null;
    }

    public void Rejected(string? problem) => Problem = problem is { Length: > 500 } ? problem[..500] : problem ?? "Nicht gesendet";

    public void Anonymize(string name)
    {
        Name = name.Length > 200 ? name[..200] : name;
        Address = "anonymisiert";
    }
}

internal sealed class MailingConsentConfiguration : IEntityTypeConfiguration<MailingConsent>
{
    public void Configure(EntityTypeBuilder<MailingConsent> builder)
    {
        builder.ToTable("mailing_consents");
        builder.HasKey(c => c.ContactId);
        builder.Property(c => c.ContactId).ValueGeneratedNever();
        builder.Property(c => c.State).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Note).HasMaxLength(500);
        builder.HasOne<Contact>().WithMany().HasForeignKey(c => c.ContactId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MailingTemplateConfiguration : IEntityTypeConfiguration<MailingTemplate>
{
    public void Configure(EntityTypeBuilder<MailingTemplate> builder)
    {
        builder.ToTable("mailing_templates");
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Name).HasMaxLength(100);
        builder.Property(t => t.Subject).HasMaxLength(200);
        builder.Property(t => t.Body).HasMaxLength(20_000);
        builder.Property(t => t.Purpose).HasConversion<string>().HasMaxLength(20);
    }
}

internal sealed class MailingConfiguration : IEntityTypeConfiguration<Mailing>
{
    public void Configure(EntityTypeBuilder<Mailing> builder)
    {
        builder.ToTable("mailings");
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Subject).HasMaxLength(200);
        builder.Property(m => m.Body).HasMaxLength(20_000);
        builder.Property(m => m.Purpose).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.SenderAddress).HasMaxLength(254);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => m.CreatedAt);
    }
}

internal sealed class MailingRecipientConfiguration : IEntityTypeConfiguration<MailingRecipient>
{
    public void Configure(EntityTypeBuilder<MailingRecipient> builder)
    {
        builder.ToTable("mailing_recipients");
        builder.HasKey(r => new { r.MailingId, r.ContactId });
        builder.Property(r => r.Name).HasMaxLength(200);
        builder.Property(r => r.Address).HasMaxLength(254);
        builder.Property(r => r.Problem).HasMaxLength(500);
        builder.HasOne<Mailing>().WithMany().HasForeignKey(r => r.MailingId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Contact>().WithMany().HasForeignKey(r => r.ContactId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Rundschreiben hindern nicht am Löschen eines Kunden; Name, Adresse und Einwilligung werden entfernt.</summary>
internal sealed class MailingCustomerReferences(EstrichOneDbContext db) : ICustomerReferenceSource
{
    public Task<IReadOnlyList<CustomerReference>> FindAsync(Guid contactId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CustomerReference>>([]);

    public async Task AnonymizeAsync(Guid contactId, string replacementName, CancellationToken cancellationToken)
    {
        foreach (var recipient in await db.Set<MailingRecipient>().Where(r => r.ContactId == contactId).ToListAsync(cancellationToken))
        {
            recipient.Anonymize(replacementName);
        }

        if (await db.Set<MailingConsent>().SingleOrDefaultAsync(c => c.ContactId == contactId, cancellationToken) is { } consent)
        {
            db.Remove(consent);
        }
    }
}

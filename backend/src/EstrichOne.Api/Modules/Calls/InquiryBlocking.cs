using System.Security.Cryptography;
using System.Text;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Audit.Exports;
using EstrichOne.Api.Modules.Documentation.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using EstrichOne.Api.Modules.Mail.Exports;
using EstrichOne.Api.Modules.Notifications.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Calls;

/// <summary>
/// Gesperrter Absender von Webformularen. Gespeichert sind nur ein Prüfwert zum Wiedererkennen und eine gekürzte Anzeige,
/// nie die vollständige Adresse oder Nummer.
/// </summary>
public sealed class BlockedInquirySender
{
    public Guid Id { get; private set; }
    public string SenderHash { get; private set; } = string.Empty;

    /// <summary>Gekürzte Anzeige für das Büro, z. B. „pe***@example.org“.</summary>
    public string Hint { get; private set; } = string.Empty;
    public DateTimeOffset BlockedAt { get; private set; }
    public Guid? BlockedByUserId { get; private set; }

    /// <summary>Sperrt die E-Mail-Adresse, ohne sie die Telefonnummer; null, wenn beides fehlt.</summary>
    public static BlockedInquirySender? Create(string? email, string? phone, Guid userId, DateTimeOffset at) => Hash(email, phone) is not { } hash ? null
        : new BlockedInquirySender { Id = Guid.CreateVersion7(at), SenderHash = hash, Hint = Shorten(email, phone), BlockedAt = at, BlockedByUserId = userId };

    public static string? Hash(string? email, string? phone)
    {
        var digits = Digits(phone);
        var key = !string.IsNullOrWhiteSpace(email) ? $"mail:{email.Trim().ToLowerInvariant()}" : digits.Length >= 5 ? $"tel:{digits}" : null;
        return key is null ? null : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }

    private static string Shorten(string? email, string? phone)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return $"Telefon mit Endung {Digits(phone)[^3..]}";
        }

        var text = email.Trim().ToLowerInvariant();
        var at = text.LastIndexOf('@');
        var hint = at <= 0 ? "***" : $"{text[..Math.Min(2, at)]}***{text[at..]}";
        return hint.Length > 200 ? hint[..200] : hint;
    }

    /// <summary>Nur Ziffern, deutsche Vorwahl vereinheitlicht („+49 871“, „0049 871“ und „0871“ sind gleich).</summary>
    private static string Digits(string? phone)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return digits.StartsWith("0049", StringComparison.Ordinal) ? $"0{digits[4..].TrimStart('0')}"
            : phone?.TrimStart().StartsWith("+49", StringComparison.Ordinal) == true ? $"0{digits[2..].TrimStart('0')}" : digits;
    }
}

/// <summary>Spam: Absender sperren und alles zu seinen Anfragen endgültig löschen.</summary>
internal sealed class InquiryBlocking(EstrichOneDbContext db, IGeneratedDocuments documents, IMailService mail, INotifier notifier, IAuditLog audit, TimeProvider clock)
{
    public async Task<bool> IsBlockedAsync(string? email, string? phone, CancellationToken cancellationToken) =>
        BlockedInquirySender.Hash(email, phone) is { } hash && await db.Set<BlockedInquirySender>().AnyAsync(b => b.SenderHash == hash, cancellationToken);

    /// <summary>
    /// Löscht die Anfrage und weitere Anfragen desselben Absenders aus Webformularen (nicht umgewandelte, ohne zugeordneten Kunden) samt Verlauf,
    /// Dateien, E-Mails im Versandprotokoll und Hinweisen. Die Sperre gilt ab sofort. Liefert die Zahl gelöschter Anfragen und die Anzeige der Sperre.
    /// </summary>
    public async Task<(int Deleted, string? Hint)> ReportAsync(CallRecord call, Guid userId, CancellationToken cancellationToken)
    {
        var (email, phone) = (call.CallerEmail, call.CallerPhone);
        var sender = BlockedInquirySender.Create(email, phone, userId, clock.GetUtcNow());
        if (sender is not null && !await IsBlockedAsync(email, phone, cancellationToken))
        {
            db.Add(sender);
            await db.SaveChangesAsync(cancellationToken);
        }

        var hash = sender?.SenderHash;
        var ids = hash is null ? [] : (await db.Set<CallRecord>().IgnoreQueryFilters([QueryFilters.NotDeleted]).AsNoTracking()
                .Where(c => c.Kind == CallKind.Inquiry && c.FormId != null && c.ConvertedBauakteId == null && c.CustomerId == null)
                .Select(c => new { c.Id, c.CallerEmail, c.CallerPhone }).ToListAsync(cancellationToken))
            .Where(c => BlockedInquirySender.Hash(c.CallerEmail, c.CallerPhone) == hash).Select(c => c.Id).ToList();
        ids = ids.Append(call.Id).Distinct().ToList();

        var files = await db.Set<InquiryFile>().AsNoTracking().Where(f => ids.Contains(f.InquiryId)).Select(f => f.FileId).ToListAsync(cancellationToken);
        await mail.EraseAsync(ids.Select(id => $"inquiry:{id}").ToList(), email, CustomerMailCategories.Inquiry, cancellationToken);
        await notifier.RemoveAsync("inquiry", ids, cancellationToken);
        await documents.EraseLooseAsync(files, cancellationToken);

        // Verlauf und Dateibezüge gehen über den Fremdschlüssel mit. Zuletzt, damit sich ein abgebrochener Vorgang wiederholen lässt.
        var deleted = await db.Set<CallRecord>().IgnoreQueryFilters([QueryFilters.NotDeleted]).Where(c => ids.Contains(c.Id)).ExecuteDeleteAsync(cancellationToken);
        audit.Record("inquiry.spam", userId, "inquiry", null, new Dictionary<string, string?> { ["count"] = deleted.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        await db.SaveChangesAsync(cancellationToken);
        return (deleted, sender?.Hint);
    }
}

internal sealed class BlockedInquirySenderConfiguration : IEntityTypeConfiguration<BlockedInquirySender>
{
    public void Configure(EntityTypeBuilder<BlockedInquirySender> builder)
    {
        builder.ToTable("blocked_inquiry_senders");
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.SenderHash).HasMaxLength(64);
        builder.HasIndex(b => b.SenderHash).IsUnique();
        builder.Property(b => b.Hint).HasMaxLength(200);
        builder.HasOne<User>().WithMany().HasForeignKey(b => b.BlockedByUserId).OnDelete(DeleteBehavior.SetNull);
    }
}

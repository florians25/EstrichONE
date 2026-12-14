using System.Security.Cryptography;
using System.Text;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Confirmations;

public enum ConfirmationStatus
{
    /// <summary>Gesendet, wartet auf Antwort (abgelaufen, wenn <see cref="ConfirmationRequest.ExpiresAt"/> vorbei ist).</summary>
    Open,
    Confirmed,
    Rejected,

    /// <summary>Vom Büro widerrufen.</summary>
    Revoked,

    /// <summary>Das Dokument hat sich geändert oder ist nicht mehr vorhanden (Prüfsumme passt nicht mehr).</summary>
    Invalidated,
}

/// <summary>
/// Bitte um Bestätigung eines Dokuments per E-Mail (Sign and Confirm, docs/bestaetigungen.md). Gebunden an genau ein Dokument
/// der Bauakte (Datei-ID und SHA-256 der exakten Bytes), genau eine E-Mail-Adresse und einen Zeitraum. Der Link enthält ein
/// zufälliges Geheimnis mit 256 Bit; gespeichert ist nur dessen SHA-256. Jede Anfrage lässt sich genau einmal beantworten.
/// </summary>
public sealed class ConfirmationRequest : IVersionedEntity
{
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 320;
    public const int MaxMessageLength = 2_000;
    public const int MaxCodeAttempts = 5;
    public const int MaxCodesSent = 5;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);

    public Guid Id { get; private set; }
    public Guid BauakteId { get; private set; }
    public Guid FileId { get; private set; }
    public string DocumentName { get; private set; } = string.Empty;

    /// <summary>SHA-256 der Bytes, die der Empfänger sieht und bestätigt (Kleinbuchstaben-Hex).</summary>
    public string DocumentSha256 { get; private set; } = string.Empty;
    public long DocumentSize { get; private set; }

    public string RecipientEmail { get; private set; } = string.Empty;
    public string? RecipientName { get; private set; }
    public string? Message { get; private set; }

    public Guid RequestedByUserId { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>SHA-256 (Hex) des Link-Geheimnisses; das Geheimnis selbst steht nur in der E-Mail.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>Zusätzlich Bestätigungscode per E-Mail verlangt (Einstellung beim Senden).</summary>
    public bool RequireCode { get; private set; }
    public string? CodeHash { get; private set; }
    public DateTimeOffset? CodeExpiresAt { get; private set; }
    public int CodeAttempts { get; private set; }
    public int CodesSent { get; private set; }

    public ConfirmationStatus Status { get; private set; } = ConfirmationStatus.Open;
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? DecisionName { get; private set; }
    public string? DecisionComment { get; private set; }
    public string? DecisionIp { get; private set; }
    public string? DecisionUserAgent { get; private set; }
    public bool DecisionCodeVerified { get; private set; }

    /// <summary>Nachweis als PDF in den Dokumenten der Bauakte.</summary>
    public Guid? EvidenceFileId { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }
    public Guid? ClosedByUserId { get; private set; }

    public DateTimeOffset? FirstOpenedAt { get; private set; }
    public DateTimeOffset? LastOpenedAt { get; private set; }
    public int OpenCount { get; private set; }
    public int SendCount { get; private set; }
    public DateTimeOffset? LastSentAt { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private ConfirmationRequest()
    {
    }

    public static ConfirmationRequest Create(Guid id, Guid bauakteId, Guid fileId, string documentName, string sha256, long size, string email,
        string? name, string? message, Guid requestedBy, DateTimeOffset now, DateTimeOffset expiresAt, bool requireCode, string tokenHash)
    {
        if (expiresAt <= now)
        {
            throw new ArgumentException("Die Frist muss in der Zukunft liegen.", nameof(expiresAt));
        }

        return new ConfirmationRequest
        {
            Id = id, BauakteId = bauakteId, FileId = fileId, DocumentName = Limit(documentName, 300)!, DocumentSha256 = sha256, DocumentSize = size,
            RecipientEmail = email.Trim(), RecipientName = Limit(name, MaxNameLength), Message = Limit(message, MaxMessageLength),
            RequestedByUserId = requestedBy, RequestedAt = now, ExpiresAt = expiresAt, RequireCode = requireCode, TokenHash = tokenHash,
            SendCount = 1, LastSentAt = now,
        };
    }

    /// <summary>Beantwortbar: offen und nicht abgelaufen.</summary>
    public bool IsActive(DateTimeOffset now) => Status == ConfirmationStatus.Open && ExpiresAt > now;

    public void Opened(DateTimeOffset now)
    {
        FirstOpenedAt ??= now;
        LastOpenedAt = now;
        OpenCount++;
    }

    /// <summary>Neuer Link (der alte wird ungültig), etwa wenn die E-Mail nicht angekommen ist.</summary>
    public void Renew(string tokenHash, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        EnsureOpen();
        TokenHash = tokenHash;
        ExpiresAt = expiresAt > ExpiresAt ? expiresAt : ExpiresAt;
        CodeHash = null;
        CodeExpiresAt = null;
        CodeAttempts = 0;
        SendCount++;
        LastSentAt = now;
    }

    public void Revoke(Guid userId, DateTimeOffset now)
    {
        EnsureOpen();
        Status = ConfirmationStatus.Revoked;
        ClosedAt = now;
        ClosedByUserId = userId;
    }

    /// <summary>Das Dokument passt nicht mehr zur Prüfsumme oder fehlt: Die Anfrage ist endgültig ungültig.</summary>
    public void Invalidate(DateTimeOffset now)
    {
        if (Status == ConfirmationStatus.Open)
        {
            Status = ConfirmationStatus.Invalidated;
            ClosedAt = now;
        }
    }

    /// <summary>Neuen Code setzen; <c>false</c>, wenn schon zu viele Codes verschickt wurden.</summary>
    public bool IssueCode(string codeHash, DateTimeOffset now)
    {
        if (CodesSent >= MaxCodesSent)
        {
            return false;
        }

        CodeHash = codeHash;
        CodeExpiresAt = now + CodeLifetime;
        CodeAttempts = 0;
        CodesSent++;
        return true;
    }

    /// <summary>Code prüfen (zeitkonstanter Vergleich). Nach <see cref="MaxCodeAttempts"/> Fehlversuchen verfällt der Code.</summary>
    public bool CheckCode(string? code, DateTimeOffset now)
    {
        if (CodeHash is null || CodeExpiresAt is null || CodeExpiresAt <= now || CodeAttempts >= MaxCodeAttempts || string.IsNullOrWhiteSpace(code))
        {
            if (CodeHash is not null)
            {
                CodeAttempts++;
            }

            return false;
        }

        var ok = ConfirmationTokens.FixedTimeEqualsHex(CodeHash, ConfirmationTokens.Hash(code.Trim()));
        if (!ok)
        {
            CodeAttempts++;
            if (CodeAttempts >= MaxCodeAttempts)
            {
                CodeHash = null;
                CodeExpiresAt = null;
            }
        }

        return ok;
    }

    public void Decide(bool confirm, string name, string? comment, string? ip, string? userAgent, bool codeVerified, DateTimeOffset now)
    {
        EnsureOpen();
        if (ExpiresAt <= now)
        {
            throw new InvalidOperationException("Die Frist ist abgelaufen.");
        }

        var cleanName = Limit(name, MaxNameLength);
        if (cleanName is null)
        {
            throw new ArgumentException("Bitte geben Sie Ihren Namen an.", nameof(name));
        }

        var cleanComment = Limit(comment, MaxMessageLength);
        if (!confirm && cleanComment is null)
        {
            throw new ArgumentException("Bitte geben Sie einen Grund oder Ihre Rückfrage an.", nameof(comment));
        }

        Status = confirm ? ConfirmationStatus.Confirmed : ConfirmationStatus.Rejected;
        DecidedAt = now;
        DecisionName = cleanName;
        DecisionComment = cleanComment;
        DecisionIp = Limit(ip, 64);
        DecisionUserAgent = Limit(userAgent, 500);
        DecisionCodeVerified = codeVerified;
        ClosedAt = now;
        CodeHash = null;
        CodeExpiresAt = null;
    }

    public void AttachEvidence(Guid fileId) => EvidenceFileId = fileId;

    private void EnsureOpen()
    {
        if (Status != ConfirmationStatus.Open)
        {
            throw new InvalidOperationException("Die Anfrage ist bereits abgeschlossen.");
        }
    }

    private static string? Limit(string? value, int length)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > length ? trimmed[..length] : trimmed;
    }
}

/// <summary>
/// Protokoll jedes Zugriffs auf einen Bestätigungslink, auch abgelehnter Versuche mit unbekanntem Link (dann ohne Anfrage).
/// Gespeichert werden nie Link oder Code, nur Art, Zeit, Adresse und Browserkennung.
/// </summary>
public sealed class ConfirmationEvent
{
    public Guid Id { get; private set; }
    public Guid? RequestId { get; private set; }
    public DateTimeOffset At { get; private set; }

    /// <summary><see cref="ConfirmationEventKinds"/>.</summary>
    public string Kind { get; private set; } = string.Empty;
    public string? Ip { get; private set; }
    public string? UserAgent { get; private set; }
    public string? Detail { get; private set; }

    private ConfirmationEvent()
    {
    }

    public static ConfirmationEvent Create(Guid? requestId, string kind, string? ip, string? userAgent, DateTimeOffset at, string? detail = null) => new()
    {
        Id = Guid.CreateVersion7(at), RequestId = requestId, At = at, Kind = kind, Ip = Cut(ip, 64), UserAgent = Cut(userAgent, 500), Detail = Cut(detail, 300),
    };

    private static string? Cut(string? value, int length) => value is null ? null : value.Length > length ? value[..length] : value;
}

public static class ConfirmationEventKinds
{
    public const string Sent = "sent";
    public const string Resent = "resent";
    public const string Opened = "opened";
    public const string DocumentViewed = "document_viewed";
    public const string CodeSent = "code_sent";
    public const string CodeWrong = "code_wrong";
    public const string Confirmed = "confirmed";
    public const string Rejected = "rejected";
    public const string Revoked = "revoked";
    public const string Invalidated = "invalidated";

    /// <summary>Abgelehnter Zugriff (Detail: unknown, expired, closed, document_changed, module_off).</summary>
    public const string Denied = "denied";
}

/// <summary>Einstellungen des Moduls (eine Zeile).</summary>
public sealed class ConfirmationSettings
{
    public const int SingletonId = 1;

    public int Id { get; private set; } = SingletonId;

    /// <summary>Vor dem Bestätigen einen 6-stelligen Code per E-Mail verlangen (Besitz des Postfachs). Ab Werk aus.</summary>
    public bool RequireCode { get; private set; }

    /// <summary>Gültigkeit eines Links in Tagen (Vorgabe 14).</summary>
    public int ValidityDays { get; private set; } = 14;

    /// <summary>Dokument als PDF an die E-Mail anhängen (sonst nur über den Link abrufbar).</summary>
    public bool AttachDocument { get; private set; } = true;

    public DateTimeOffset UpdatedAt { get; private set; }

    public static ConfirmationSettings Default() => new();

    public void Update(bool requireCode, int validityDays, bool attachDocument, DateTimeOffset now)
    {
        RequireCode = requireCode;
        ValidityDays = Math.Clamp(validityDays, 1, 90);
        AttachDocument = attachDocument;
        UpdatedAt = now;
    }
}

/// <summary>Zufällige Geheimnisse und ihr Hash (nur der Hash wird gespeichert).</summary>
public static class ConfirmationTokens
{
    /// <summary>256 Bit aus dem kryptographischen Zufallsgenerator, Base64url ohne Auffüllung (43 Zeichen).</summary>
    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>6 Ziffern, gleichverteilt.</summary>
    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    public static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    /// <summary>Nur Zeichen, die ein erzeugter Link enthalten kann, und genau dessen Länge.</summary>
    public static bool LooksValid(string? token) =>
        token is { Length: 43 } && token.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_');

    public static bool FixedTimeEqualsHex(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));
}

internal sealed class ConfirmationRequestConfiguration : IEntityTypeConfiguration<ConfirmationRequest>
{
    public void Configure(EntityTypeBuilder<ConfirmationRequest> builder)
    {
        builder.ToTable("confirmation_requests");
        builder.ConfigureVersioned();
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.DocumentName).HasMaxLength(300);
        builder.Property(r => r.DocumentSha256).HasMaxLength(64).IsFixedLength();
        builder.Property(r => r.RecipientEmail).HasMaxLength(ConfirmationRequest.MaxEmailLength);
        builder.Property(r => r.RecipientName).HasMaxLength(ConfirmationRequest.MaxNameLength);
        builder.Property(r => r.Message).HasMaxLength(ConfirmationRequest.MaxMessageLength);
        builder.Property(r => r.TokenHash).HasMaxLength(64).IsFixedLength();
        builder.Property(r => r.CodeHash).HasMaxLength(64).IsFixedLength();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.DecisionName).HasMaxLength(ConfirmationRequest.MaxNameLength);
        builder.Property(r => r.DecisionComment).HasMaxLength(ConfirmationRequest.MaxMessageLength);
        builder.Property(r => r.DecisionIp).HasMaxLength(64);
        builder.Property(r => r.DecisionUserAgent).HasMaxLength(500);
        builder.HasIndex(r => r.TokenHash).IsUnique();
        builder.HasIndex(r => new { r.BauakteId, r.RequestedAt });
        builder.HasIndex(r => new { r.Status, r.ExpiresAt });
        builder.HasIndex(r => r.FileId);
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(r => r.BauakteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ConfirmationEventConfiguration : IEntityTypeConfiguration<ConfirmationEvent>
{
    public void Configure(EntityTypeBuilder<ConfirmationEvent> builder)
    {
        builder.ToTable("confirmation_events");
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Kind).HasMaxLength(40);
        builder.Property(e => e.Ip).HasMaxLength(64);
        builder.Property(e => e.UserAgent).HasMaxLength(500);
        builder.Property(e => e.Detail).HasMaxLength(300);
        builder.HasIndex(e => new { e.RequestId, e.At });
        builder.HasIndex(e => e.At);
        builder.HasOne<ConfirmationRequest>().WithMany().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ConfirmationSettingsConfiguration : IEntityTypeConfiguration<ConfirmationSettings>
{
    public void Configure(EntityTypeBuilder<ConfirmationSettings> builder)
    {
        builder.ToTable("confirmation_settings", table => table.HasCheckConstraint("ck_confirmation_settings_singleton", "id = 1"));
        builder.Property(s => s.Id).ValueGeneratedNever();
    }
}

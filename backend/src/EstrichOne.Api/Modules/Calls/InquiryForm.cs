using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace EstrichOne.Api.Modules.Calls;

public enum InquiryFieldKind
{
    Text,
    Textarea,
    Email,
    Phone,
    Number,
    Date,
    Select,
    Checkbox,
    Files,
}

/// <summary>Ein Feld eines Webformulars. Felder mit bekanntem Schlüssel füllen die Anfrage, alle anderen stehen dort als Zusatzangaben.</summary>
/// <param name="Half">Halbe Breite (zwei Felder nebeneinander).</param>
/// <param name="Placeholder">Beispiel im leeren Feld, z. B. „z. B. 120“.</param>
public sealed record InquiryFormField(string Key, string Label, InquiryFieldKind Kind, bool Required = false, string? Help = null,
    IReadOnlyList<string>? Options = null, bool Half = false, string? Placeholder = null);

/// <summary>Antwort auf ein eigenes Feld.</summary>
public sealed record InquiryAnswer(string Label, string Value);

/// <summary>Bekannte Schlüssel mit fester Art; sie landen in den Angaben der Anfrage.</summary>
public static class InquiryFieldKeys
{
    public const string Name = "name";

    /// <summary>Vorname als eigenes Feld; „name“ ist dann der Nachname. In der Anfrage steht beides zusammen.</summary>
    public const string FirstName = "firstName";
    public const string Company = "company";
    public const string Email = "email";
    public const string Phone = "phone";
    public const string Subject = "subject";
    public const string Message = "message";
    public const string SiteStreet = "siteStreet";
    public const string SitePostalCode = "sitePostalCode";
    public const string SiteCity = "siteCity";
    public const string Area = "areaSquareMeters";
    public const string ScreedType = "screedType";
    public const string DesiredStart = "desiredStart";
    public const string Files = "files";

    public static IReadOnlyDictionary<string, (InquiryFieldKind[] Kinds, int MaxLength)> Standard { get; } =
        new Dictionary<string, (InquiryFieldKind[], int)>(StringComparer.Ordinal)
        {
            [Name] = ([InquiryFieldKind.Text], 200),
            [FirstName] = ([InquiryFieldKind.Text], 80),
            [Company] = ([InquiryFieldKind.Text], 200),
            [Email] = ([InquiryFieldKind.Email], 254),
            [Phone] = ([InquiryFieldKind.Phone], 80),
            [Subject] = ([InquiryFieldKind.Text, InquiryFieldKind.Select], 300),
            [Message] = ([InquiryFieldKind.Textarea], 5000),
            [SiteStreet] = ([InquiryFieldKind.Text], 200),
            [SitePostalCode] = ([InquiryFieldKind.Text], 10),
            [SiteCity] = ([InquiryFieldKind.Text], 100),
            [Area] = ([InquiryFieldKind.Number], 20),
            [ScreedType] = ([InquiryFieldKind.Select, InquiryFieldKind.Text], 100),
            [DesiredStart] = ([InquiryFieldKind.Date], 10),
            [Files] = ([InquiryFieldKind.Files], 0),
        };
}

/// <summary>
/// Webformular für Anfragen: Der Betrieb stellt es im Büro zusammen und bindet es in seine Website ein oder verschickt den Link.
/// Eingaben legen eine Anfrage an; dazu E-Mail an den Betrieb und, wenn eingeschaltet, eine Bestätigung an den Kunden.
/// </summary>
public sealed partial class InquiryForm : IVersionedEntity, ISoftDeletable
{
    /// <summary>Hauptfarbe neuer Formulare und der Kundenseiten ohne Formular.</summary>
    public const string DefaultColor = "#0f62fe";
    public const int MaxFields = 40;
    public const int MaxOptions = 40;
    public const int MaxNotifyAddresses = 10;

    public Guid Id { get; private set; }

    /// <summary>Öffentlicher Schlüssel im Link; zufällig, damit sich Formulare nicht erraten lassen.</summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>Interner Name.</summary>
    public string Name { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string? Intro { get; private set; }
    public string SubmitText { get; private set; } = string.Empty;
    public string? ThanksText { get; private set; }

    /// <summary>Text neben dem Pflichtkästchen zum Datenschutz.</summary>
    public string ConsentText { get; private set; } = string.Empty;
    public string? PrivacyUrl { get; private set; }

    /// <summary>Hauptfarbe (#rrggbb).</summary>
    public string Color { get; private set; } = string.Empty;
    public bool ShowLogo { get; private set; }

    /// <summary>Längere Formulare in Schritten zeigen.</summary>
    public bool Steps { get; private set; }
    public bool Active { get; private set; }
    public List<InquiryFormField> Fields { get; private set; } = [];

    /// <summary>Websites (Herkunft, z. B. https://www.firma.example), die das Formular einbinden dürfen.</summary>
    public List<string> Sites { get; private set; } = [];

    /// <summary>E-Mail-Adressen des Betriebs, die jede Anfrage erhalten.</summary>
    public List<string> NotifyEmails { get; private set; } = [];

    /// <summary>Zuständig für neue Anfragen aus diesem Formular; null: Zentrale, nur <see cref="NotifyEmails"/> werden informiert.</summary>
    public Guid? ResponsibleUserId { get; private set; }

    /// <summary>Wer das Formular zuletzt gespeichert hat; gilt als Eigentümer der Dateien, solange niemand zuständig ist.</summary>
    public Guid EditedByUserId { get; private set; }

    /// <summary>Bestätigung an den Kunden (zusätzlich gilt der Schalter für automatische E-Mails).</summary>
    public bool ConfirmByMail { get; private set; }
    public string? ConfirmText { get; private set; }

    /// <summary>Kundenportal, in dem er den Stand sieht und Nachrichten schreiben kann.</summary>
    public bool StatusPage { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    private InquiryForm()
    {
    }

    public static InquiryForm Create(Guid id) => new() { Id = id, Key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12)) };

    /// <summary>Prüft und übernimmt alle Angaben; <see cref="ArgumentException"/> mit verständlichem Satz bei Fehlern.</summary>
    public void Update(InquiryFormDetails d)
    {
        ArgumentNullException.ThrowIfNull(d);
        Name = Need(d.Name, "Bitte einen Namen für das Formular angeben.");
        Title = Need(d.Title, "Bitte eine Überschrift angeben.");
        Intro = Blank(d.Intro);
        SubmitText = Blank(d.SubmitText) ?? "Anfrage senden";
        ThanksText = Blank(d.ThanksText);
        ConsentText = Blank(d.ConsentText) ?? "Ich bin einverstanden, dass meine Angaben zur Bearbeitung der Anfrage gespeichert werden.";
        PrivacyUrl = Blank(d.PrivacyUrl);
        if (PrivacyUrl is not null && !(Uri.TryCreate(PrivacyUrl, UriKind.Absolute, out var privacy) && privacy.Scheme is "https" or "http"))
        {
            throw new ArgumentException("Die Adresse der Datenschutzerklärung muss mit https:// beginnen.");
        }

        Color = Blank(d.Color)?.ToLowerInvariant() ?? DefaultColor;
        if (!HexColor().IsMatch(Color))
        {
            throw new ArgumentException("Die Farbe ist ungültig (Beispiel: #0f62fe).");
        }

        Fields = CheckFields(d.Fields);
        Sites = d.Sites.Select(Blank).OfType<string>().Select(Origin).Distinct(StringComparer.Ordinal).Take(20).ToList();
        NotifyEmails = d.NotifyEmails.Select(Blank).OfType<string>().DistinctBy(e => e.ToUpperInvariant()).ToList();
        if (NotifyEmails.Count > MaxNotifyAddresses)
        {
            throw new ArgumentException($"Höchstens {MaxNotifyAddresses} E-Mail-Adressen für die Benachrichtigung.");
        }

        if (NotifyEmails.FirstOrDefault(e => !InquiryText.IsEmail(e)) is { } wrong)
        {
            throw new ArgumentException($"Ungültige E-Mail-Adresse: {wrong}");
        }

        if (d.ResponsibleUserId is null && NotifyEmails.Count == 0)
        {
            throw new ArgumentException("Bitte eine E-Mail-Adresse für neue Anfragen angeben oder eine zuständige Person wählen.");
        }

        ResponsibleUserId = d.ResponsibleUserId;
        EditedByUserId = d.EditedByUserId;
        ShowLogo = d.ShowLogo;
        Steps = d.Steps;
        Active = d.Active;
        ConfirmByMail = d.ConfirmByMail;
        ConfirmText = Blank(d.ConfirmText);
        StatusPage = d.StatusPage;
        if ((ConfirmByMail || StatusPage) && Fields.All(f => f.Key != InquiryFieldKeys.Email))
        {
            throw new ArgumentException("Für Bestätigung und Kundenportal braucht das Formular das Feld „E-Mail“.");
        }
    }

    public void Delete(DateTimeOffset at)
    {
        Active = false;
        DeletedAt ??= at;
    }

    private static List<InquiryFormField> CheckFields(IReadOnlyList<InquiryFormField> fields)
    {
        if (fields.Count is 0 or > MaxFields)
        {
            throw new ArgumentException($"Ein Formular hat 1 bis {MaxFields} Felder.");
        }

        var result = new List<InquiryFormField>();
        foreach (var f in fields)
        {
            var label = Blank(f.Label) ?? throw new ArgumentException("Jedes Feld braucht eine Bezeichnung.");
            if (!FieldKey().IsMatch(f.Key ?? string.Empty) || result.Any(r => r.Key == f.Key))
            {
                throw new ArgumentException($"Das Feld „{label}“ ist doppelt oder ungültig.");
            }

            if (InquiryFieldKeys.Standard.TryGetValue(f.Key!, out var standard) && !standard.Kinds.Contains(f.Kind))
            {
                throw new ArgumentException($"Das Feld „{label}“ hat eine unpassende Art.");
            }

            if (f.Kind == InquiryFieldKind.Files && f.Key != InquiryFieldKeys.Files)
            {
                throw new ArgumentException("Dateien nimmt nur das Feld „Fotos und Pläne“ an.");
            }

            var options = (f.Options ?? []).Select(Blank).OfType<string>().Select(o => o.Length > 200 ? o[..200] : o).Distinct(StringComparer.Ordinal).ToList();
            if (f.Kind == InquiryFieldKind.Select && options.Count is 0 or > MaxOptions)
            {
                throw new ArgumentException($"Das Feld „{label}“ braucht 1 bis {MaxOptions} Auswahlmöglichkeiten.");
            }

            result.Add(new InquiryFormField(f.Key!, label.Length > 200 ? label[..200] : label, f.Kind, f.Required || f.Key == InquiryFieldKeys.Name,
                Blank(f.Help) is { Length: > 300 } help ? help[..300] : Blank(f.Help), f.Kind == InquiryFieldKind.Select ? options : null, f.Half,
                Blank(f.Placeholder) is { Length: > 100 } example ? example[..100] : Blank(f.Placeholder)));
        }

        if (result.All(f => f.Key != InquiryFieldKeys.Name) || !result.Any(f => f.Key is InquiryFieldKeys.Email or InquiryFieldKeys.Phone))
        {
            throw new ArgumentException("Das Formular braucht die Felder „Name“ und mindestens „E-Mail“ oder „Telefon“, damit Sie antworten können.");
        }

        return result;
    }

    /// <summary>Nur Schema und Host (mit Port) einer Website; ohne Schema gilt https.</summary>
    /// <summary>Darf diese Herkunft das Formular einbetten? „www.firma.de“ und „firma.de“ gelten immer zusammen.</summary>
    public bool Allows(string origin) => Framing().Any(site => string.Equals(site, origin, StringComparison.OrdinalIgnoreCase)
        || (site.StartsWith("http://", StringComparison.Ordinal) && string.Equals($"https{site[4..]}", origin, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Websites für die Freigabe im Browser, jeweils mit und ohne „www“.</summary>
    public IReadOnlyList<string> Framing() => Sites.SelectMany(site =>
    {
        var (scheme, host) = (site[..(site.IndexOf("://", StringComparison.Ordinal) + 3)], site[(site.IndexOf("://", StringComparison.Ordinal) + 3)..]);
        return new[] { site, scheme + (host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : $"www.{host}") };
    }).Distinct(StringComparer.Ordinal).ToList();

    private static string Origin(string site)
    {
        var text = site.Contains("://", StringComparison.Ordinal) ? site : $"https://{site}";
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http") || uri.Host.Length == 0 || !HostName().IsMatch(uri.IdnHost))
        {
            throw new ArgumentException($"Die Website „{site}“ ist ungültig (Beispiel: https://www.firma.de).");
        }

        return $"{uri.Scheme}://{uri.IdnHost}{(uri.IsDefaultPort ? string.Empty : $":{uri.Port.ToString(CultureInfo.InvariantCulture)}")}".ToLowerInvariant();
    }

    private static string Need(string? value, string message) => Blank(value) ?? throw new ArgumentException(message);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^#[0-9a-f]{6}$")]
    private static partial Regex HexColor();

    [GeneratedRegex("^[a-z][a-zA-Z0-9]{0,39}$")]
    private static partial Regex FieldKey();

    [GeneratedRegex("^[a-zA-Z0-9.-]+$")]
    private static partial Regex HostName();
}

public sealed record InquiryFormDetails(
    string Name, string Title, string? Intro, string? SubmitText, string? ThanksText, string? ConsentText, string? PrivacyUrl, string? Color, bool ShowLogo,
    bool Active, IReadOnlyList<InquiryFormField> Fields, IReadOnlyList<string> Sites, IReadOnlyList<string> NotifyEmails, Guid? ResponsibleUserId,
    bool ConfirmByMail, string? ConfirmText, bool StatusPage, bool Steps, Guid EditedByUserId);

public enum InquiryEntryKind
{
    /// <summary>Eingang (Webformular oder im Büro erfasst).</summary>
    Received,
    StatusChanged,

    /// <summary>Interne Notiz, für den Kunden nie sichtbar.</summary>
    Note,

    /// <summary>Nachricht des Betriebs, im Kundenportal sichtbar.</summary>
    MessageToCustomer,

    /// <summary>Nachricht des Kunden aus dem Kundenportal.</summary>
    CustomerMessage,

    /// <summary>E-Mail an den Kunden (Text nennt Anlass oder warum sie nicht gesendet wurde).</summary>
    Mail,
    Assigned,
    Converted,
}

/// <summary>Verlauf einer Anfrage.</summary>
public sealed class InquiryEntry
{
    public const int MaxText = 4000;

    public Guid Id { get; private set; }
    public Guid InquiryId { get; private set; }
    public InquiryEntryKind Kind { get; private set; }
    public string? Text { get; private set; }

    /// <summary>Neuer Status bei <see cref="InquiryEntryKind.StatusChanged"/>.</summary>
    public InquiryStatus? Status { get; private set; }
    public Guid? UserId { get; private set; }
    public DateTimeOffset At { get; private set; }

    private InquiryEntry()
    {
    }

    public static InquiryEntry Create(Guid inquiryId, InquiryEntryKind kind, string? text, Guid? userId, DateTimeOffset at, InquiryStatus? status = null) => new()
    {
        Id = Guid.CreateVersion7(at), InquiryId = inquiryId, Kind = kind, UserId = userId, At = at, Status = status,
        Text = string.IsNullOrWhiteSpace(text) ? null : text.Trim() is { Length: > MaxText } t ? t[..MaxText] : text.Trim(),
    };

    public void Anonymize() => Text = "(entfernt)";
}

/// <summary>Datei, die der Kunde mit der Anfrage geschickt hat.</summary>
public sealed class InquiryFile
{
    public Guid InquiryId { get; private set; }
    public Guid FileId { get; private set; }

    private InquiryFile()
    {
    }

    public InquiryFile(Guid inquiryId, Guid fileId)
    {
        InquiryId = inquiryId;
        FileId = fileId;
    }
}

/// <summary>Link zum Kundenportal: 256 Bit Zufall, gespeichert als Prüfsumme zum Finden und verschlüsselt zum erneuten Versenden.</summary>
internal static class InquiryTokens
{
    public static string New() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static bool LooksValid(string? token) => token is { Length: 43 } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}

internal static class InquiryText
{
    public static bool IsEmail(string? value) =>
        value is { Length: <= 254 } && value.All(c => !char.IsControl(c) && !char.IsWhiteSpace(c)) && value.IndexOf('@', StringComparison.Ordinal) > 0
        && MimeKit.MailboxAddress.TryParse(value, out var parsed) && parsed.Address == value
        && value[(value.LastIndexOf('@') + 1)..].Contains('.', StringComparison.Ordinal);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    public static ValueConverter<List<T>, string> Converter<T>() => new(
        list => JsonSerializer.Serialize(list, Json), json => JsonSerializer.Deserialize<List<T>>(json, Json) ?? new List<T>());

    public static ValueComparer<List<T>> Comparer<T>() => new(
        (a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json),
        v => JsonSerializer.Serialize(v, Json).GetHashCode(StringComparison.Ordinal), v => v.ToList());
}

internal sealed class InquiryFormConfiguration : IEntityTypeConfiguration<InquiryForm>
{
    public void Configure(EntityTypeBuilder<InquiryForm> builder)
    {
        builder.ToTable("inquiry_forms");
        builder.ConfigureVersioned();
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Key).HasMaxLength(40);
        builder.HasIndex(f => f.Key).IsUnique();
        builder.Property(f => f.Name).HasMaxLength(200);
        builder.Property(f => f.Title).HasMaxLength(200);
        builder.Property(f => f.Intro).HasMaxLength(4000);
        builder.Property(f => f.SubmitText).HasMaxLength(60);
        builder.Property(f => f.ThanksText).HasMaxLength(4000);
        builder.Property(f => f.ConsentText).HasMaxLength(2000);
        builder.Property(f => f.PrivacyUrl).HasMaxLength(500);
        builder.Property(f => f.Color).HasMaxLength(7);
        builder.Property(f => f.ConfirmText).HasMaxLength(4000);
        builder.Property(f => f.Fields).HasColumnType("jsonb").HasConversion(InquiryText.Converter<InquiryFormField>(), InquiryText.Comparer<InquiryFormField>());
        builder.Property(f => f.Sites).HasColumnType("jsonb").HasConversion(InquiryText.Converter<string>(), InquiryText.Comparer<string>());
        builder.Property(f => f.NotifyEmails).HasColumnType("jsonb").HasConversion(InquiryText.Converter<string>(), InquiryText.Comparer<string>());
        builder.HasOne<User>().WithMany().HasForeignKey(f => f.ResponsibleUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(f => f.EditedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InquiryEntryConfiguration : IEntityTypeConfiguration<InquiryEntry>
{
    public void Configure(EntityTypeBuilder<InquiryEntry> builder)
    {
        builder.ToTable("inquiry_entries");
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Text).HasMaxLength(InquiryEntry.MaxText);
        builder.HasOne<CallRecord>().WithMany().HasForeignKey(e => e.InquiryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(e => new { e.InquiryId, e.At });
    }
}

internal sealed class InquiryFileConfiguration : IEntityTypeConfiguration<InquiryFile>
{
    public void Configure(EntityTypeBuilder<InquiryFile> builder)
    {
        builder.ToTable("inquiry_files");
        builder.HasKey(f => new { f.InquiryId, f.FileId });
        builder.HasOne<CallRecord>().WithMany().HasForeignKey(f => f.InquiryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(f => f.FileId);
    }
}

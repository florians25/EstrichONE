using System.Text.Json;
using System.Text.Json.Serialization;
using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Documentation;

public enum DiaryWeather
{
    Sunny,
    Cloudy,
    Rain,
    Snow,
    Frost,
    Wind,
}

/// <summary>Niederschlag des Tages (Bautagebuch).</summary>
public enum DiaryPrecipitation
{
    None,
    Light,
    Moderate,
    Heavy,
}

/// <summary>Wind des Tages (Bautagebuch).</summary>
public enum DiaryWind
{
    Calm,
    Light,
    Strong,
    Storm,
}

/// <summary>Person vor Ort mit Stunden (aus der Tagesbesetzung vorbelegt, änderbar). Ohne Benutzer: Fremdpersonal, Subunternehmer.</summary>
public sealed record DiaryStaff(Guid? UserId, string Name, decimal? Hours = null, string? Role = null);

/// <summary>Ausgeführte Leistung: Raum oder Fläche mit m², Estrichart und Dicke (aus den Räumen der Bauakte vorbelegt).</summary>
public sealed record DiaryWork(Guid? RoomId, string Room, decimal? AreaSquareMeters = null, string? ScreedType = null, int? ThicknessMm = null,
    string? Note = null);

/// <summary>Materialeingang mit Lieferschein (optional mit Foto bzw. Scan des Lieferscheins aus der Bauakte).</summary>
public sealed record DiaryDelivery(string Material, decimal? Quantity = null, string? Unit = null, string? Supplier = null, string? DeliveryNote = null,
    Guid? FileId = null);

/// <summary>Unterschrift des Bauleiters (PNG) mit Name und Zeitpunkt.</summary>
public sealed record DiarySignature(byte[] Png, string Name, DateTimeOffset SignedAt);

/// <summary>
/// Angaben eines Bautagebuch-Tages nach VOB/B-Praxis (alle optional): Wetter, Raumklima, Personal mit Stunden, Geräte und Fahrzeuge,
/// ausgeführte Leistungen, Materialeingang, Behinderungen und Bedenken (mit Kennzeichen Behinderungsanzeige), besondere Vorkommnisse,
/// Anordnungen des Auftraggebers und Besucher.
/// </summary>
public sealed record DiaryJournal
{
    public const int MaxNoteLength = 4000;
    public const int MaxStaff = 60;
    public const int MaxEquipment = 40;
    public const int MaxWork = 100;
    public const int MaxDeliveries = 60;
    public const int MaxNameLength = 120;

    public int? TemperatureNoonCelsius { get; init; }
    public DiaryPrecipitation? Precipitation { get; init; }
    public DiaryWind? Wind { get; init; }
    public IReadOnlyList<DiaryStaff> Staff { get; init; } = [];
    public IReadOnlyList<string> Equipment { get; init; } = [];
    public IReadOnlyList<DiaryWork> Work { get; init; } = [];
    public IReadOnlyList<DiaryDelivery> Deliveries { get; init; } = [];
    public string? Hindrances { get; init; }

    /// <summary>Behinderung schriftlich angezeigt bzw. anzuzeigen (§ 6 Abs. 1 VOB/B).</summary>
    public bool HindranceNotice { get; init; }

    /// <summary>Bedenken gegen die vorgesehene Art der Ausführung oder Vorleistungen anderer (§ 4 Abs. 3 VOB/B).</summary>
    public string? Concerns { get; init; }
    public string? Incidents { get; init; }
    public string? Instructions { get; init; }
    public string? Visitors { get; init; }

    /// <summary>Tagesbericht: „Was ist noch zu tun?“ für den nächsten Tag oder Einsatz (zeigt die Bauakte der nächsten Kolonne).</summary>
    public string? OpenTasks { get; init; }

    /// <summary>Tagesbericht: „Sonstige Anmerkungen“.</summary>
    public string? Remarks { get; init; }

    /// <summary>Geprüfte und bereinigte Angaben (Texte gekürzt, leere Zeilen entfernt); ungültige Werte werfen <see cref="ArgumentException"/>.</summary>
    public DiaryJournal Normalize()
    {
        static string? Clean(string? value, string label, int max = MaxNoteLength)
        {
            var text = value?.Trim();
            if (text?.Length > max)
            {
                throw new ArgumentException($"{label} ist länger als {max} Zeichen.");
            }

            return string.IsNullOrEmpty(text) ? null : text;
        }

        static string Required(string? value, string label) => Clean(value, label, MaxNameLength) ?? throw new ArgumentException($"{label} fehlt.");

        if (TemperatureNoonCelsius is < -40 or > 60)
        {
            throw new ArgumentException("Die Temperatur muss zwischen -40 und 60 °C liegen.");
        }

        var staff = (Staff ?? []).Where(s => !string.IsNullOrWhiteSpace(s.Name)).ToList();
        var equipment = (Equipment ?? []).Select(e => e?.Trim()).Where(e => !string.IsNullOrEmpty(e)).Select(e => e!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var work = (Work ?? []).Where(w => !string.IsNullOrWhiteSpace(w.Room)).ToList();
        var deliveries = (Deliveries ?? []).Where(d => !string.IsNullOrWhiteSpace(d.Material)).ToList();
        if (staff.Count > MaxStaff || equipment.Count > MaxEquipment || work.Count > MaxWork || deliveries.Count > MaxDeliveries)
        {
            throw new ArgumentException("Zu viele Zeilen im Tagesbericht.");
        }

        if (staff.Any(s => s.Hours is < 0 or > 24))
        {
            throw new ArgumentException("Die Stunden je Person müssen zwischen 0 und 24 liegen.");
        }

        if (work.Any(w => w.AreaSquareMeters is < 0 or > 100_000 || w.ThicknessMm is < 0 or > 500))
        {
            throw new ArgumentException("Fläche oder Dicke einer Leistung ist ungültig.");
        }

        if (deliveries.Any(d => d.Quantity is < 0 or > 1_000_000))
        {
            throw new ArgumentException("Die Menge einer Lieferung ist ungültig.");
        }

        return this with
        {
            Staff = staff.Select(s => s with { Name = Required(s.Name, "Name"), Role = Clean(s.Role, "Funktion", MaxNameLength), Hours = s.Hours is { } h ? Math.Round(h, 2) : null }).ToList(),
            Equipment = equipment.Select(e => Required(e, "Gerät")).ToList(),
            Work = work.Select(w => w with
            {
                Room = Required(w.Room, "Raum"), ScreedType = Clean(w.ScreedType, "Estrichart", MaxNameLength), Note = Clean(w.Note, "Bemerkung", 500),
                AreaSquareMeters = w.AreaSquareMeters is { } a ? Math.Round(a, 2) : null,
            }).ToList(),
            Deliveries = deliveries.Select(d => d with
            {
                Material = Required(d.Material, "Material"), Unit = Clean(d.Unit, "Einheit", 20), Supplier = Clean(d.Supplier, "Lieferant", MaxNameLength),
                DeliveryNote = Clean(d.DeliveryNote, "Lieferschein", 60),
            }).ToList(),
            Hindrances = Clean(Hindrances, "Behinderungen"),
            Concerns = Clean(Concerns, "Bedenken"),
            Incidents = Clean(Incidents, "Besondere Vorkommnisse"),
            Instructions = Clean(Instructions, "Anordnungen des Auftraggebers"),
            Visitors = Clean(Visitors, "Besucher"),
            OpenTasks = Clean(OpenTasks, "Noch zu tun"),
            Remarks = Clean(Remarks, "Sonstige Anmerkungen"),
        };
    }

    /// <summary>Enthält der Tag Angaben über Wetter und Uhrzeiten hinaus (Personal, Leistungen, Lieferungen, Texte)?</summary>
    public bool HasContent => Staff.Count > 0 || Equipment.Count > 0 || Work.Count > 0 || Deliveries.Count > 0 || Hindrances is not null
        || Concerns is not null || Incidents is not null || Instructions is not null || Visitors is not null || OpenTasks is not null || Remarks is not null;
}

/// <summary>
/// Bautagebuch-Eintrag: was an einem Tag auf der Baustelle geschah. Einträge werden angefügt; ändern und löschen
/// darf nur der Verfasser (offline konfliktfrei, docs/reengineering/15, Abschnitt 2). Wetter ist optional.
/// </summary>
public sealed class DiaryEntry : IVersionedEntity, ISoftDeletable
{
    public const int MaxTextLength = 10_000;
    public const int MaxCrewLength = 100;
    public const int MaxPhotos = 50;
    public const int MaxVideos = 10;

    public Guid Id { get; private set; }
    public Guid BauakteId { get; private set; }
    public Guid AuthorUserId { get; private set; }
    public DateOnly Day { get; private set; }
    public string Text { get; private set; } = string.Empty;
    public DiaryWeather? Weather { get; private set; }
    public int? TemperatureCelsius { get; private set; }
    public int? WorkersPresent { get; private set; }

    /// <summary>Arbeitsbeginn und -ende auf der Baustelle (optional).</summary>
    public TimeOnly? StartTime { get; private set; }
    public TimeOnly? EndTime { get; private set; }

    /// <summary>Kolonne bzw. anwesende Mannschaft als Text, z. B. „Kolonne Nord (3 Pers.)“.</summary>
    public string? Crew { get; private set; }

    /// <summary>Verknüpfte Fotos der Bauakte (Nachweis des Tages).</summary>
    public List<Guid> PhotoFileIds { get; private set; } = [];

    /// <summary>
    /// Verknüpfte Videos der Bauakte. Getrennt von den Fotos, damit ältere Apps, die nur Fotos kennen, beim Bearbeiten
    /// eines Eintrags keine Videos verlieren und keine Videos als Fotos anzeigen.
    /// </summary>
    public List<Guid> VideoFileIds { get; private set; } = [];
    public DateTimeOffset? EditedAt { get; private set; }

    public int? TemperatureNoonCelsius { get; private set; }
    public DiaryPrecipitation? Precipitation { get; private set; }
    public DiaryWind? Wind { get; private set; }

    /// <summary>
    /// Werte der eigenen Felder aus dem Formular „Bautagebuch“ (Verwaltung › Stammdaten), z. B. Estrichtemperatur bei Einbau,
    /// Raumluftfeuchte oder „Fenster eingebaut“. Schlüssel wie im Formular; Fotofelder enthalten eine Liste von Datei-IDs.
    /// </summary>
    public Dictionary<string, JsonElement> Values { get; private set; } = [];
    public List<DiaryStaff> Staff { get; private set; } = [];
    public List<string> Equipment { get; private set; } = [];
    public List<DiaryWork> Work { get; private set; } = [];
    public List<DiaryDelivery> Deliveries { get; private set; } = [];
    public string? Hindrances { get; private set; }
    public bool HindranceNotice { get; private set; }
    public string? Concerns { get; private set; }
    public string? Incidents { get; private set; }
    public string? Instructions { get; private set; }
    public string? Visitors { get; private set; }

    /// <summary>„Was ist noch zu tun?“ (für den nächsten Tag oder Einsatz).</summary>
    public string? OpenTasks { get; private set; }

    /// <summary>„Sonstige Anmerkungen“.</summary>
    public string? Remarks { get; private set; }
    public byte[]? SignaturePng { get; private set; }
    public string? SignedByName { get; private set; }
    public DateTimeOffset? SignedAt { get; private set; }

    /// <summary>Zuletzt von einer anderen Person als dem Verfasser ergänzt (Büro oder Bauleitung im Web); <c>null</c>: nur vom Verfasser.</summary>
    public Guid? EditedByUserId { get; private set; }

    /// <summary>Vom Büro bzw. der Bauleitung geprüft (Zeitpunkt und Person); <c>null</c>: noch nicht geprüft.</summary>
    public DateTimeOffset? ReviewedAt { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }

    /// <summary>Angaben des Tages über Text, Wetter und Arbeitszeit hinaus.</summary>
    public DiaryJournal Journal => new()
    {
        TemperatureNoonCelsius = TemperatureNoonCelsius, Precipitation = Precipitation, Wind = Wind, Staff = Staff, Equipment = Equipment, Work = Work, Deliveries = Deliveries, Hindrances = Hindrances,
        HindranceNotice = HindranceNotice, Concerns = Concerns, Incidents = Incidents, Instructions = Instructions, Visitors = Visitors,
        OpenTasks = OpenTasks, Remarks = Remarks,
    };

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    private DiaryEntry()
    {
    }

    public static DiaryEntry Create(Guid id, Guid bauakteId, Guid authorUserId, DateOnly day, string text,
        DiaryWeather? weather, int? temperatureCelsius, int? workersPresent)
    {
        var entry = new DiaryEntry { Id = id, BauakteId = bauakteId, AuthorUserId = authorUserId, Day = day };
        entry.Apply(text, weather, temperatureCelsius, workersPresent);
        return entry;
    }

    public void Edit(string text, DiaryWeather? weather, int? temperatureCelsius, int? workersPresent, DateTimeOffset at)
    {
        Apply(text, weather, temperatureCelsius, workersPresent);
        EditedAt = at;
    }

    public void Delete(DateTimeOffset at) => DeletedAt ??= at;

    /// <summary>Ergänzung durch eine andere Person als den Verfasser vermerken (Büro oder Bauleitung).</summary>
    public void MarkEditedBy(Guid userId) => EditedByUserId = userId == AuthorUserId ? EditedByUserId : userId;

    /// <summary>Als geprüft vermerken bzw. (mit <c>null</c>) den Vermerk aufheben.</summary>
    public void Review(Guid? userId, DateTimeOffset at)
    {
        ReviewedByUserId = userId;
        ReviewedAt = userId is null ? null : at;
    }

    /// <summary>Angaben nach VOB/B-Praxis setzen (geprüft); ein Tag braucht Text oder mindestens eine solche Angabe.</summary>
    public void SetJournal(DiaryJournal journal)
    {
        var j = journal.Normalize();
        TemperatureNoonCelsius = j.TemperatureNoonCelsius;
        Precipitation = j.Precipitation;
        Wind = j.Wind;
        Staff = [.. j.Staff];
        Equipment = [.. j.Equipment];
        Work = [.. j.Work];
        Deliveries = [.. j.Deliveries];
        Hindrances = j.Hindrances;
        HindranceNotice = j.HindranceNotice;
        Concerns = j.Concerns;
        Incidents = j.Incidents;
        Instructions = j.Instructions;
        Visitors = j.Visitors;
        OpenTasks = j.OpenTasks;
        Remarks = j.Remarks;
        if (Text.Length == 0 && !j.HasContent && Values.Count == 0)
        {
            throw new ArgumentException("Der Eintrag ist leer.", nameof(journal));
        }
    }

    public const int MaxValues = 80;

    /// <summary>Werte der eigenen Felder setzen (leere Werte entfallen). Vor <see cref="SetJournal"/> aufrufen.</summary>
    public void SetValues(IReadOnlyDictionary<string, JsonElement>? values)
    {
        var cleaned = (values ?? new Dictionary<string, JsonElement>())
            .Where(v => v.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
                && !(v.Value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(v.Value.GetString())))
            .ToDictionary(v => v.Key, v => v.Value.Clone());
        if (cleaned.Count > MaxValues || cleaned.Keys.Any(k => k.Length is 0 or > 40))
        {
            throw new ArgumentException("Zu viele oder ungültige eigene Angaben im Tagesbericht.", nameof(values));
        }

        if (cleaned.Values.Any(v => v.GetRawText().Length > 4000))
        {
            throw new ArgumentException("Eine eigene Angabe ist zu lang.", nameof(values));
        }

        Values = cleaned;
    }

    /// <summary>Unterschrift des Bauleiters setzen oder (mit <c>null</c>) entfernen.</summary>
    public void Sign(DiarySignature? signature)
    {
        if (signature is not null)
        {
            if (signature.Png.Length is 0 or > AcceptanceProtocol.MaxSignatureBytes || !AcceptanceProtocol.IsPng(signature.Png))
            {
                throw new ArgumentException("Die Unterschrift ist kein gültiges Bild.", nameof(signature));
            }

            if (string.IsNullOrWhiteSpace(signature.Name) || signature.Name.Trim().Length > DiaryJournal.MaxNameLength)
            {
                throw new ArgumentException("Bitte den Namen zur Unterschrift angeben.", nameof(signature));
            }
        }

        SignaturePng = signature?.Png;
        SignedByName = signature?.Name.Trim();
        SignedAt = signature?.SignedAt;
    }

    /// <summary>
    /// Arbeitszeit, Kolonne, Fotos und Videos des Tages (zusätzliche Angaben, getrennt vom Text änderbar).
    /// <paramref name="videoFileIds"/> <c>null</c>: Videos bleiben unverändert (Clients ohne Videos).
    /// </summary>
    public void SetWorkDetails(TimeOnly? startTime, TimeOnly? endTime, string? crew, IReadOnlyCollection<Guid> photoFileIds,
        IReadOnlyCollection<Guid>? videoFileIds = null)
    {
        if (startTime is not null && endTime is not null && endTime <= startTime)
        {
            throw new ArgumentException("Das Arbeitsende muss nach dem Beginn liegen.", nameof(endTime));
        }

        var trimmed = crew?.Trim();
        if (trimmed?.Length > MaxCrewLength)
        {
            throw new ArgumentException($"Die Kolonne ist länger als {MaxCrewLength} Zeichen.", nameof(crew));
        }

        if (photoFileIds.Count > MaxPhotos)
        {
            throw new ArgumentException($"Höchstens {MaxPhotos} Fotos je Eintrag.", nameof(photoFileIds));
        }

        if (videoFileIds?.Count > MaxVideos)
        {
            throw new ArgumentException($"Höchstens {MaxVideos} Videos je Eintrag.", nameof(videoFileIds));
        }

        StartTime = startTime;
        EndTime = endTime;
        Crew = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        PhotoFileIds = photoFileIds.Distinct().ToList();
        if (videoFileIds is not null)
        {
            VideoFileIds = videoFileIds.Distinct().ToList();
        }
    }

    private void Apply(string text, DiaryWeather? weather, int? temperatureCelsius, int? workersPresent)
    {
        // Leerer Text ist erlaubt, wenn der Tag andere Angaben hat (Prüfung in SetJournal).
        var trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length > MaxTextLength)
        {
            throw new ArgumentException($"Der Eintrag ist länger als {MaxTextLength} Zeichen.", nameof(text));
        }

        if (temperatureCelsius is < -40 or > 60)
        {
            throw new ArgumentException("Die Temperatur muss zwischen -40 und 60 °C liegen.", nameof(temperatureCelsius));
        }

        if (workersPresent is < 0 or > 500)
        {
            throw new ArgumentException("Die Zahl der Anwesenden ist ungültig.", nameof(workersPresent));
        }

        Text = trimmed;
        Weather = weather;
        TemperatureCelsius = temperatureCelsius;
        WorkersPresent = workersPresent;
    }
}

internal sealed class DiaryEntryConfiguration : IEntityTypeConfiguration<DiaryEntry>
{
    public void Configure(EntityTypeBuilder<DiaryEntry> builder)
    {
        builder.ToTable("diary_entries");
        builder.ConfigureVersioned();
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.Text).HasMaxLength(DiaryEntry.MaxTextLength);
        builder.Property(entry => entry.Weather).HasConversion<string>().HasMaxLength(20);
        builder.Property(entry => entry.Crew).HasMaxLength(DiaryEntry.MaxCrewLength);
        builder.Property(entry => entry.PhotoFileIds).HasColumnType("uuid[]");
        builder.Property(entry => entry.VideoFileIds).HasColumnType("uuid[]");
        builder.Property(entry => entry.Precipitation).HasConversion<string>().HasMaxLength(20);
        builder.Property(entry => entry.Wind).HasConversion<string>().HasMaxLength(20);
        builder.Property(entry => entry.Equipment).HasColumnType("text[]");
        builder.Property(entry => entry.Values).HasColumnType("jsonb").HasConversion(
            v => JsonSerializer.Serialize(v, ListJson),
            json => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, ListJson) ?? new Dictionary<string, JsonElement>(),
            new ValueComparer<Dictionary<string, JsonElement>>((a, b) => JsonSerializer.Serialize(a, ListJson) == JsonSerializer.Serialize(b, ListJson),
                v => JsonSerializer.Serialize(v, ListJson).GetHashCode(StringComparison.Ordinal), v => new Dictionary<string, JsonElement>(v)));
        builder.Property(entry => entry.Hindrances).HasMaxLength(DiaryJournal.MaxNoteLength);
        builder.Property(entry => entry.Concerns).HasMaxLength(DiaryJournal.MaxNoteLength);
        builder.Property(entry => entry.Incidents).HasMaxLength(DiaryJournal.MaxNoteLength);
        builder.Property(entry => entry.Instructions).HasMaxLength(DiaryJournal.MaxNoteLength);
        builder.Property(entry => entry.Visitors).HasMaxLength(DiaryJournal.MaxNoteLength);
        builder.Property(entry => entry.OpenTasks).HasMaxLength(DiaryJournal.MaxNoteLength);
        builder.Property(entry => entry.Remarks).HasMaxLength(DiaryJournal.MaxNoteLength);
        builder.Property(entry => entry.SignedByName).HasMaxLength(DiaryJournal.MaxNameLength);
        builder.Property(entry => entry.Staff).HasColumnType("jsonb").HasConversion(Json<DiaryStaff>(), Comparer<DiaryStaff>());
        builder.Property(entry => entry.Work).HasColumnType("jsonb").HasConversion(Json<DiaryWork>(), Comparer<DiaryWork>());
        builder.Property(entry => entry.Deliveries).HasColumnType("jsonb").HasConversion(Json<DiaryDelivery>(), Comparer<DiaryDelivery>());
        builder.Ignore(entry => entry.Journal);
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(entry => entry.BauakteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(entry => entry.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entry => new { entry.BauakteId, entry.Day });
    }

    private static readonly JsonSerializerOptions ListJson = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private static ValueComparer<List<T>> Comparer<T>() => new(
        (a, b) => JsonSerializer.Serialize(a, ListJson) == JsonSerializer.Serialize(b, ListJson),
        v => JsonSerializer.Serialize(v, ListJson).GetHashCode(StringComparison.Ordinal), v => v.ToList());

    /// <summary>Zeilen als JSON-Array (jsonb), Vergleich über den serialisierten Inhalt.</summary>
    private static Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<List<T>, string> Json<T>() => new(
        list => JsonSerializer.Serialize(list, ListJson), json => JsonSerializer.Deserialize<List<T>>(json, ListJson) ?? new List<T>());
}

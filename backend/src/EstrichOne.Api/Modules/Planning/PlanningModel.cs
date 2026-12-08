using EstrichOne.Api.Infrastructure.Persistence;
using EstrichOne.Api.Modules.Bauakten.Exports;
using EstrichOne.Api.Modules.Identity.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstrichOne.Api.Modules.Planning;

public enum ResourceKind
{
    Vehicle,
    /// <summary>Estrichpumpe, Mischpumpe.</summary>
    Pump,
    Machine,
}

/// <summary>Fahrzeug, Pumpe oder Maschine, die einem Einsatz zugeordnet werden kann.</summary>
public sealed class Resource : IVersionedEntity
{
    public Guid Id { get; private set; }
    public ResourceKind Kind { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>Kennzeichen oder Seriennummer.</summary>
    public string? Identifier { get; private set; }

    /// <summary>Inventarnummer aus dem Nummernkreis „Maschinen und Fahrzeuge“ (Standard 20{NNN}).</summary>
    public string? InventoryNumber { get; private set; }
    public string? Notes { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>Typ bzw. Modell, z. B. „Sprinter 316 CDI“ oder „Estrichpumpe P 700“.</summary>
    public string? Model { get; private set; }

    /// <summary>Nötige Führerscheinklasse (Fahrzeuge), z. B. „C1E“.</summary>
    public string? LicenseClass { get; private set; }

    /// <summary>Nächste Hauptuntersuchung (TÜV) bzw. Prüfung (UVV, Maschinen).</summary>
    public DateOnly? InspectionDue { get; private set; }

    /// <summary>Nächste Wartung bzw. Inspektion.</summary>
    public DateOnly? ServiceDue { get; private set; }
    public Guid? ImageFileId { get; private set; }

    /// <summary>Dokumente (Fahrzeugschein, Prüfberichte, Rechnungen) – hochgeladene Dateien ohne Bauakte.</summary>
    public List<Guid> DocumentFileIds { get; private set; } = [];

    /// <summary>Feste Zuordnung zu einer Kolonne (wird in Planung und „Wer fährt wohin“ vorgeschlagen).</summary>
    public Guid? CrewId { get; private set; }

    /// <summary>Tankgröße in Litern (optional; Tankbelege warnen, wenn mehr getankt wurde).</summary>
    public decimal? TankCapacityLiters { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private Resource()
    {
    }

    public static Resource Create(Guid id, ResourceKind kind, string name)
    {
        var resource = new Resource { Id = id };
        resource.Update(kind, name, null, null, true);
        return resource;
    }

    public void Update(ResourceKind kind, string name, string? identifier, string? notes, bool isActive)
    {
        Kind = kind;
        Name = PlanningText.Required(name, 100, "Bitte einen Namen angeben.");
        Identifier = PlanningText.Optional(identifier, 50);
        Notes = PlanningText.Optional(notes, 2000);
        IsActive = isActive;
    }

    public void UpdateDetails(string? model, string? licenseClass, DateOnly? inspectionDue, DateOnly? serviceDue, Guid? imageFileId,
        IReadOnlyCollection<Guid> documentFileIds, Guid? crewId)
    {
        Model = PlanningText.Optional(model, 100);
        LicenseClass = PlanningText.Optional(licenseClass, 20);
        InspectionDue = inspectionDue;
        ServiceDue = serviceDue;
        ImageFileId = imageFileId;
        DocumentFileIds = documentFileIds.Distinct().Take(50).ToList();
        CrewId = crewId;
    }

    public void SetTankCapacity(decimal? liters) => TankCapacityLiters = liters switch
    {
        null => null,
        <= 0 or > 2000 => throw new ArgumentException("Die Tankgröße muss zwischen 1 und 2000 Litern liegen.", nameof(liters)),
        _ => Math.Round(liters.Value, 1),
    };

    public void SetInventoryNumber(string? number) => InventoryNumber = string.IsNullOrWhiteSpace(number) ? InventoryNumber : number.Trim();
}

/// <summary>
/// Kolonne: Planungszeile bzw. Fahrzeug- oder Geräteteam. Personen sind nicht fest zugeordnet, sondern werden je Tag und Einsatz
/// eingeteilt (Tagesbesetzung im Einsatz). <see cref="MemberUserIds"/> ist die optionale Stammbesetzung, die beim Einplanen
/// nur vorgeschlagen wird.
/// </summary>
public sealed class Crew : IVersionedEntity
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>Kolonnennummer aus dem Nummernkreis „Kolonnen“ (Standard K{NN}).</summary>
    public string? Number { get; private set; }
    /// <summary>Verantwortliche Person (optional, z. B. Fahrer oder Vorarbeiter); gehört zur Stammbesetzung.</summary>
    public Guid? LeaderUserId { get; private set; }

    /// <summary>Stammbesetzung (optional): Vorschlag beim Einplanen, keine feste Zuordnung.</summary>
    public List<Guid> MemberUserIds { get; private set; } = [];

    /// <summary>Farbe im Wochenplan (#RRGGBB), immer zusammen mit dem Namen angezeigt.</summary>
    public string? Color { get; private set; }
    public bool IsActive { get; private set; } = true;
    public int SortOrder { get; private set; }

    /// <summary>Mindestbesetzung (Personen, die an Arbeitstagen anwesend sein sollten); Hinweis bei Abwesenheiten, nicht blockierend.</summary>
    public int? MinimumStaff { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private Crew()
    {
    }

    public static Crew Create(Guid id, string name)
    {
        var crew = new Crew { Id = id };
        crew.Update(name, null, [], null, true, 0);
        return crew;
    }

    /// <summary>0 oder leer = keine Mindestbesetzung.</summary>
    public void SetMinimumStaff(int? minimumStaff)
    {
        if (minimumStaff is < 0 or > 100)
        {
            throw new ArgumentException("Die Mindestbesetzung liegt zwischen 0 und 100.", nameof(minimumStaff));
        }

        MinimumStaff = minimumStaff is null or 0 ? null : minimumStaff;
    }

    public void SetNumber(string? number) => Number = string.IsNullOrWhiteSpace(number) ? Number : number.Trim();

    public void Update(string name, Guid? leaderUserId, IReadOnlyCollection<Guid> memberUserIds, string? color, bool isActive, int sortOrder)
    {
        if (color is not null && !System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$"))
        {
            throw new ArgumentException("Die Farbe muss als #RRGGBB angegeben werden.", nameof(color));
        }

        Name = PlanningText.Required(name, 100, "Bitte einen Namen angeben.");
        LeaderUserId = leaderUserId;
        MemberUserIds = memberUserIds.Concat(leaderUserId is { } leader ? [leader] : []).Distinct().ToList();
        Color = color;
        IsActive = isActive;
        SortOrder = sortOrder;
    }
}

public enum AbsenceKind
{
    Vacation,
    Sick,
    Training,
    Other,

    /// <summary>Sonderurlaub (Hochzeit, Umzug, Todesfall …) – zählt nicht vom Urlaubsanspruch.</summary>
    SpecialLeave,

    /// <summary>Berufsschule (Auszubildende).</summary>
    School,
}

/// <summary>Abwesenheit eines Mitarbeiters (Tage einschließlich).</summary>
public sealed class Absence
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    public AbsenceKind Kind { get; private set; }
    public string? Note { get; private set; }

    /// <summary>Krankmeldung: AU-Bescheinigung (Datei ohne Bauakte, nur für die Personalverwaltung lesbar).</summary>
    public Guid? CertificateFileId { get; private set; }

    /// <summary>Aus einem genehmigten Urlaubsantrag entstanden.</summary>
    public Guid? RequestId { get; private set; }

    /// <summary>Krankheitsfall: ID der Erstmeldung; Folgebescheinigungen sind eigene Einträge im selben Fall.</summary>
    public Guid? CaseId { get; private set; }

    /// <summary>Erfasst am (Verlauf der Krankmeldungen; bei älteren Einträgen leer).</summary>
    public DateTimeOffset? RecordedAt { get; private set; }

    /// <summary>Konfigurierte Abwesenheitsart; leer bei älteren Einträgen (dann Standardart zu <see cref="Kind"/>).</summary>
    public Guid? TypeId { get; private set; }

    /// <summary>Erster Tag nur halb (Abwesenheit ab Mittag).</summary>
    public bool HalfDayStart { get; private set; }

    /// <summary>Letzter Tag nur halb (Abwesenheit bis Mittag).</summary>
    public bool HalfDayEnd { get; private set; }

    /// <summary>Aus Betriebsferien bzw. Brückentag entstanden (wird mit diesen geändert oder gelöscht).</summary>
    public Guid? ClosureId { get; private set; }

    /// <summary>Krankmeldung: elektronische AU (eAU) bei der Krankenkasse abgerufen am (ersetzt die Papierbescheinigung).</summary>
    public DateOnly? CertificateRetrievedOn { get; private set; }

    private Absence()
    {
    }

    public static Absence Create(Guid id, Guid userId, DateOnly from, DateOnly to, AbsenceKind kind, string? note, Guid? certificateFileId = null,
        Guid? requestId = null, Guid? caseId = null, DateTimeOffset? recordedAt = null)
    {
        if (to < from)
        {
            throw new ArgumentException("Das Ende liegt vor dem Beginn.", nameof(to));
        }

        if (to.DayNumber - from.DayNumber > 366)
        {
            throw new ArgumentException("Eine Abwesenheit dauert höchstens ein Jahr.", nameof(to));
        }

        return new Absence
        {
            Id = id, UserId = userId, From = from, To = to, Kind = kind, Note = PlanningText.Optional(note, 500),
            CertificateFileId = kind == AbsenceKind.Sick ? certificateFileId : null, RequestId = requestId,
            CaseId = kind == AbsenceKind.Sick ? caseId ?? id : null, RecordedAt = recordedAt,
        };
    }

    /// <summary>Art und halbe Tage festlegen (eintägig: beide Angaben bedeuten einen halben Tag).</summary>
    public Absence WithDetails(Guid? typeId, bool halfDayStart, bool halfDayEnd, Guid? closureId = null)
    {
        TypeId = typeId;
        HalfDayStart = halfDayStart;
        HalfDayEnd = halfDayEnd && (From != To || !halfDayStart);
        ClosureId = closureId;
        return this;
    }

    public bool Covers(DateOnly day) => From <= day && day <= To;

    /// <summary>eAU als abgerufen markieren (leer = nicht abgerufen); nur bei Krankmeldungen.</summary>
    public Absence WithRetrievedCertificate(DateOnly? retrievedOn)
    {
        CertificateRetrievedOn = Kind == AbsenceKind.Sick ? retrievedOn : null;
        return this;
    }

    /// <summary>Nachweis vorhanden: hochgeladene AU-Bescheinigung oder abgerufene eAU.</summary>
    public bool HasCertificate => CertificateFileId is not null || CertificateRetrievedOn is not null;
}

/// <summary>Art des Termins wie in Estrich Web (Tageseinteilung, Kalender).</summary>
public enum AssignmentKind
{
    /// <summary>Estrich einbringen bzw. Ausführung.</summary>
    Screed,
    InitialInspection,
    SecondInspection,
    CmMeasurement,
    Acceptance,
    /// <summary>Aufmaß.</summary>
    Survey,
    /// <summary>Kontrolle / Nacharbeit.</summary>
    Check,
    CustomerAppointment,
    Delivery,
    Other,
}

/// <summary>
/// Einsatz: an einem Tag auf einer Baustelle mit Tagesbesetzung (Personen), optional Kolonne (Planungszeile, Fahrzeugteam) und Geräten.
/// Mehrtägige Arbeiten sind mehrere Einsätze (jeder Tag einzeln verschiebbar).
/// </summary>
public sealed class Assignment : IVersionedEntity
{
    public Guid Id { get; private set; }
    public Guid BauakteId { get; private set; }
    public DateOnly Day { get; private set; }

    /// <summary>Beginn vor Ort (optional), z. B. 07:00.</summary>
    public TimeOnly? StartTime { get; private set; }

    /// <summary>Voraussichtliches Ende (optional).</summary>
    public TimeOnly? EndTime { get; private set; }
    public AssignmentKind Kind { get; private set; } = AssignmentKind.Screed;
    public string Activity { get; private set; } = string.Empty;
    /// <summary>Kolonne als Planungszeile bzw. Fahrzeug- und Geräteteam (optional, ohne feste Personen).</summary>
    public Guid? CrewId { get; private set; }

    /// <summary>Tagesbesetzung: alle Personen, die an diesem Tag bei diesem Einsatz eingeteilt sind.</summary>
    public List<Guid> UserIds { get; private set; } = [];

    /// <summary>
    /// Veraltet (bis Version 1.0.61: Kolonnenmitglieder, die nicht dabei waren). Seit der Tagesbesetzung steht in <see cref="UserIds"/>
    /// die vollständige Besetzung; die Spalte bleibt für ältere Clients leer bestehen.
    /// </summary>
    public List<Guid> ExcludedUserIds { get; private set; } = [];
    public List<Guid> ResourceIds { get; private set; } = [];
    public string? Notes { get; private set; }

    /// <summary>Fahrtreihenfolge innerhalb der Kolonne am Tag (1 = erste Baustelle; 0 = nach Uhrzeit).</summary>
    public int Sequence { get; private set; }

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    private Assignment()
    {
    }

    public static Assignment Create(Guid id, Guid bauakteId) => new() { Id = id, BauakteId = bauakteId };

    /// <param name="userIds">Tagesbesetzung: alle Personen, die bei diesem Einsatz dabei sind (vollständig, nicht nur Ergänzungen zur Kolonne).</param>
    public void Update(DateOnly day, TimeOnly? startTime, string activity, Guid? crewId, IReadOnlyCollection<Guid> userIds,
        IReadOnlyCollection<Guid> resourceIds, string? notes, AssignmentKind kind = AssignmentKind.Screed, TimeOnly? endTime = null)
    {
        if (crewId is null && userIds.Count == 0)
        {
            throw new ArgumentException("Bitte eine Kolonne oder mindestens einen Mitarbeiter einplanen.", nameof(userIds));
        }

        if (startTime is { } start && endTime is { } end && end <= start)
        {
            throw new ArgumentException("Das Ende muss nach dem Beginn liegen.", nameof(endTime));
        }

        if (userIds.Distinct().Count() > 50)
        {
            throw new ArgumentException("Höchstens 50 Personen je Einsatz.", nameof(userIds));
        }

        Day = day;
        StartTime = startTime;
        EndTime = endTime;
        Kind = kind;
        Activity = PlanningText.Required(activity, 200, "Bitte angeben, was zu tun ist (z. B. „Estrich einbringen EG“).");
        CrewId = crewId;
        UserIds = userIds.Distinct().ToList();
        ExcludedUserIds = [];
        ResourceIds = resourceIds.Distinct().ToList();
        Notes = PlanningText.Optional(notes, 2000);
    }

    /// <summary>Tagesbesetzung: wer bei diesem Einsatz dabei ist. Die Kolonne ist nur Planungszeile bzw. Fahrzeugteam.</summary>
    public IReadOnlyList<Guid> People => UserIds;

    /// <summary>Tagesbesetzung ersetzen (Übernahme vom Vortag, Tagesbesetzung der Kolonne).</summary>
    public void SetStaff(IEnumerable<Guid> userIds)
    {
        var list = userIds.Distinct().Take(50).ToList();
        if (CrewId is null && list.Count == 0)
        {
            throw new ArgumentException("Ein Einsatz ohne Kolonne braucht mindestens eine Person.", nameof(userIds));
        }

        UserIds = list;
        ExcludedUserIds = [];
    }

    /// <summary>Person einteilen oder herausnehmen.</summary>
    public void SetPerson(Guid userId, bool present)
    {
        UserIds = present ? UserIds.Append(userId).Distinct().ToList() : UserIds.Where(id => id != userId).ToList();
        ExcludedUserIds = [];
    }

    public void SetResource(Guid resourceId, bool present) =>
        ResourceIds = present ? ResourceIds.Append(resourceId).Distinct().ToList() : ResourceIds.Where(id => id != resourceId).ToList();

    /// <summary>Wer fährt wohin: Einsatz (mit Kolonne, Fahrzeugen, Tätigkeit) auf eine andere Baustelle verlegen.</summary>
    public void Relocate(Guid bauakteId) => BauakteId = bauakteId;

    /// <summary>Uhrzeit ändern (Teamplaner: Ziehen, Dauer ziehen).</summary>
    public void Reschedule(DateOnly day, TimeOnly? startTime, TimeOnly? endTime)
    {
        if (startTime is { } start && endTime is { } end && end <= start)
        {
            throw new ArgumentException("Das Ende muss nach dem Beginn liegen.", nameof(endTime));
        }

        Day = day;
        StartTime = startTime;
        EndTime = endTime;
    }

    /// <summary>Zeitraum am Tag für Überschneidungen; ohne Uhrzeit gilt der ganze Tag, ohne Ende der Rest des Tages.</summary>
    public (TimeOnly From, TimeOnly To) Span() =>
        StartTime is { } s ? (s, EndTime ?? TimeOnly.MaxValue) : (TimeOnly.MinValue, TimeOnly.MaxValue);

    public void MoveTo(Guid bauakteId) => BauakteId = bauakteId;

    public void SetSequence(int sequence) => Sequence = Math.Clamp(sequence, 0, 999);
}

internal static class PlanningText
{
    public static string Required(string? value, int max, string message)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        return trimmed.Length is > 0 && trimmed.Length <= max ? trimmed : throw new ArgumentException(message, nameof(value));
    }

    /// <summary>Farbe als #RRGGBB (leer = keine).</summary>
    public static string? Color(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return System.Text.RegularExpressions.Regex.IsMatch(trimmed, "^#[0-9A-Fa-f]{6}$")
            ? trimmed.ToUpperInvariant()
            : throw new ArgumentException("Die Farbe muss als #RRGGBB angegeben werden.", nameof(value));
    }

    public static string? Optional(string? value, int max)
    {
        var trimmed = value?.Trim();
        if (trimmed?.Length > max)
        {
            throw new ArgumentException($"Höchstens {max} Zeichen.", nameof(value));
        }

        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}

internal sealed class ResourceConfiguration : IEntityTypeConfiguration<Resource>
{
    public void Configure(EntityTypeBuilder<Resource> builder)
    {
        builder.ToTable("resources");
        builder.ConfigureVersioned();
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Name).HasMaxLength(100);
        builder.Property(r => r.Identifier).HasMaxLength(50);
        builder.Property(r => r.InventoryNumber).HasMaxLength(30);
        builder.HasIndex(r => r.InventoryNumber).IsUnique().HasFilter("inventory_number IS NOT NULL");
        builder.Property(r => r.Notes).HasMaxLength(2000);
        builder.Property(r => r.Model).HasMaxLength(100);
        builder.Property(r => r.LicenseClass).HasMaxLength(20);
        builder.Property(r => r.DocumentFileIds).HasColumnType("uuid[]");
        builder.Property(r => r.TankCapacityLiters).HasPrecision(7, 1);
        builder.HasOne<Crew>().WithMany().HasForeignKey(r => r.CrewId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class CrewConfiguration : IEntityTypeConfiguration<Crew>
{
    public void Configure(EntityTypeBuilder<Crew> builder)
    {
        builder.ToTable("crews");
        builder.ConfigureVersioned();
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(100);
        builder.Property(c => c.Color).HasMaxLength(7);
        builder.Property(c => c.Number).HasMaxLength(30);
        builder.HasIndex(c => c.Number).IsUnique().HasFilter("number IS NOT NULL");
        builder.Property(c => c.MemberUserIds).HasColumnType("uuid[]");
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.LeaderUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(c => c.MemberUserIds).HasMethod("gin");
    }
}

internal sealed class AbsenceConfiguration : IEntityTypeConfiguration<Absence>
{
    public void Configure(EntityTypeBuilder<Absence> builder)
    {
        builder.ToTable("absences", table => table.HasCheckConstraint("ck_absences_range", "\"to\" >= \"from\""));
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Note).HasMaxLength(500);
        builder.HasIndex(a => a.CertificateFileId);
        builder.HasIndex(a => a.CaseId);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => new { a.UserId, a.From, a.To });
        builder.HasIndex(a => a.ClosureId);
        builder.Ignore(a => a.HasCertificate);
    }
}

internal sealed class AssignmentConfiguration : IEntityTypeConfiguration<Assignment>
{
    public void Configure(EntityTypeBuilder<Assignment> builder)
    {
        builder.ToTable("assignments");
        builder.ConfigureVersioned();
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Activity).HasMaxLength(200);
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(30).HasDefaultValue(AssignmentKind.Screed).HasSentinel(AssignmentKind.Screed);
        builder.Property(a => a.Notes).HasMaxLength(2000);
        builder.Property(a => a.UserIds).HasColumnType("uuid[]");
        builder.Property(a => a.ExcludedUserIds).HasColumnType("uuid[]").HasDefaultValueSql("'{}'::uuid[]");
        builder.Property(a => a.ResourceIds).HasColumnType("uuid[]");
        builder.HasOne<Bauakte>().WithMany().HasForeignKey(a => a.BauakteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Crew>().WithMany().HasForeignKey(a => a.CrewId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(a => a.Day);
        builder.HasIndex(a => new { a.BauakteId, a.Day });
    }
}

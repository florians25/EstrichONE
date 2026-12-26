using EstrichOne.Api.Infrastructure.Persistence;

namespace EstrichOne.Api.Modules.Bauakten.Exports;

public enum BauakteStatus
{
    /// <summary>Anfrage / noch nicht beauftragt.</summary>
    Inquiry,
    Planned,
    InProgress,
    /// <summary>Estrich eingebracht, Trocknung bis zur Belegreife.</summary>
    Drying,
    Completed,
    Cancelled,
}

/// <summary>
/// Phase der Bauakte (feines Statusmodell, docs/bauakte-phasen.md). Führend für Web, neue Apps, Filter und Berichte;
/// <see cref="Bauakte.Status"/> bleibt als grobe Abbildung für ältere Apps und den Desktop-Client erhalten
/// (<see cref="BauaktePhases.ToStatus"/>). Reihenfolge = fachlicher Ablauf; Sonderphasen am Ende.
/// </summary>
public enum BauaktePhase
{
    /// <summary>Anfrage eingegangen, noch kein Angebot.</summary>
    Inquiry,

    /// <summary>Angebot erstellt bzw. an den Kunden gegangen.</summary>
    Quoted,

    /// <summary>Beauftragt: Angebot angenommen oder Auftragsbestätigung erstellt, noch kein Einsatz geplant.</summary>
    Ordered,

    /// <summary>Mindestens ein Einsatz geplant.</summary>
    Planned,

    /// <summary>Arbeiten auf der Baustelle laufen.</summary>
    InProgress,

    /// <summary>Estrich eingebracht, Trocknung bis zur Belegreife.</summary>
    Drying,

    /// <summary>Belegreif laut CM-Messung (Oberbelag kann folgen).</summary>
    ReadyForCovering,

    /// <summary>Abnahme unterschrieben.</summary>
    Accepted,

    /// <summary>Schlussrechnung gestellt.</summary>
    Invoiced,

    /// <summary>Alle Rechnungen bezahlt: im Büro prüfen und abschließen (ersetzt das frühere Merkmal).</summary>
    Review,

    /// <summary>Abgeschlossen (immer von Hand).</summary>
    Completed,

    /// <summary>Sonderphase: Angebot abgelehnt.</summary>
    Declined,

    /// <summary>Sonderphase: vorübergehend angehalten (z. B. Baustelle nicht frei).</summary>
    Paused,

    /// <summary>Sonderphase: storniert (mit Grund).</summary>
    Cancelled,
}

/// <summary>Abbildung zwischen <see cref="BauaktePhase"/> und dem groben <see cref="BauakteStatus"/> sowie Reihenfolge und Namen.</summary>
public static class BauaktePhases
{
    /// <summary>Grober Status für ältere Clients.</summary>
    public static BauakteStatus ToStatus(BauaktePhase phase) => phase switch
    {
        BauaktePhase.Inquiry or BauaktePhase.Quoted => BauakteStatus.Inquiry,
        BauaktePhase.Ordered or BauaktePhase.Planned or BauaktePhase.Paused => BauakteStatus.Planned,
        BauaktePhase.InProgress or BauaktePhase.Accepted or BauaktePhase.Invoiced or BauaktePhase.Review => BauakteStatus.InProgress,
        BauaktePhase.Drying or BauaktePhase.ReadyForCovering => BauakteStatus.Drying,
        BauaktePhase.Completed => BauakteStatus.Completed,
        _ => BauakteStatus.Cancelled,
    };

    /// <summary>Phase zu einem Status, den ein älterer Client schreibt.</summary>
    public static BauaktePhase FromStatus(BauakteStatus status) => status switch
    {
        BauakteStatus.Inquiry => BauaktePhase.Inquiry,
        BauakteStatus.Planned => BauaktePhase.Planned,
        BauakteStatus.InProgress => BauaktePhase.InProgress,
        BauakteStatus.Drying => BauaktePhase.Drying,
        BauakteStatus.Completed => BauaktePhase.Completed,
        _ => BauaktePhase.Cancelled,
    };

    /// <summary>Position im Ablauf (0 Anfrage bis 10 Abgeschlossen); Sonderphasen haben keine.</summary>
    public static int? Rank(BauaktePhase phase) => phase <= BauaktePhase.Completed ? (int)phase : null;

    /// <summary>Altakte: abgeschlossen, storniert oder Angebot abgelehnt.</summary>
    public static bool IsClosed(BauaktePhase phase) => phase is BauaktePhase.Completed or BauaktePhase.Cancelled or BauaktePhase.Declined;

    /// <summary>Phasen laufender Bauakten (ohne Altakten), z. B. für Listen „Laufend“.</summary>
    public static IReadOnlyList<BauaktePhase> Open { get; } = Enum.GetValues<BauaktePhase>().Where(p => !IsClosed(p)).ToArray();

    /// <summary>Phasen der Altakten.</summary>
    public static IReadOnlyList<BauaktePhase> Closed { get; } = [BauaktePhase.Completed, BauaktePhase.Cancelled, BauaktePhase.Declined];

    public static string Name(BauaktePhase phase) => phase switch
    {
        BauaktePhase.Inquiry => "Anfrage",
        BauaktePhase.Quoted => "Angebot erstellt",
        BauaktePhase.Ordered => "Beauftragt",
        BauaktePhase.Planned => "Geplant",
        BauaktePhase.InProgress => "In Ausführung",
        BauaktePhase.Drying => "Trocknung",
        BauaktePhase.ReadyForCovering => "Belegreif",
        BauaktePhase.Accepted => "Abgenommen",
        BauaktePhase.Invoiced => "Abgerechnet",
        BauaktePhase.Review => "Zur Abschlussprüfung",
        BauaktePhase.Completed => "Abgeschlossen",
        BauaktePhase.Declined => "Angebot abgelehnt",
        BauaktePhase.Paused => "Pausiert",
        _ => "Storniert",
    };

    /// <summary>Phase aus Text (JSON-Name wie „readyForCovering“ oder Enum-Name), sonst <c>null</c>.</summary>
    public static BauaktePhase? Parse(string? value) =>
        value is not null && !int.TryParse(value, out _) && Enum.TryParse<BauaktePhase>(value, ignoreCase: true, out var phase) ? phase : null;
}

/// <summary>
/// Bauakte = Bauvorhaben mit Baustellenadresse (ADR 0005). Einziges Pflichtfeld ist <see cref="Title"/>,
/// damit eine Bauakte auf der Baustelle in Sekunden angelegt werden kann (docs/reengineering/09).
/// Die <see cref="Number"/> vergibt ausschließlich der Server.
/// </summary>
public sealed class Bauakte : IVersionedEntity, ISoftDeletable
{
    public const int MaxTitleLength = 200;

    public Guid Id { get; private set; }

    /// <summary>Bauaktennummer <c>JJJJ-NNN</c>; <c>null</c>, solange eine offline angelegte Akte nicht übertragen ist.</summary>
    public string? Number { get; private set; }
    public string Title { get; private set; } = string.Empty;
    /// <summary>Grober Status für ältere Clients; folgt immer <see cref="Phase"/> (<see cref="BauaktePhases.ToStatus"/>).</summary>
    public BauakteStatus Status { get; private set; } = BauakteStatus.Planned;

    /// <summary>Phase der Bauakte (führend).</summary>
    public BauaktePhase Phase { get; private set; } = BauaktePhase.Ordered;

    /// <summary>
    /// Schon angewendete Regeln der automatischen Statuswechsel (kommagetrennt): Jede Regel greift je Bauakte höchstens einmal,
    /// damit eine von Hand zurückgesetzte Phase nicht erneut weitergeschaltet wird.
    /// </summary>
    public string? AutoPhaseRules { get; private set; }
    public string? Street { get; private set; }
    public string? PostalCode { get; private set; }
    public string? City { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }

    /// <summary>Herkunft des Standorts: von Hand oder aus der Adresse ermittelt.</summary>
    public BauakteLocationSource LocationSource { get; private set; }

    /// <summary>Automatische Standortermittlung aus der Baustellenadresse (Hintergrundauftrag).</summary>
    public BauakteGeocodeState GeocodeState { get; private set; }

    /// <summary>Fehlgeschlagene Versuche seit der letzten Adressänderung (für die Wartezeit bis zum nächsten Versuch).</summary>
    public int GeocodeAttempts { get; private set; }

    /// <summary>Frühester nächster Versuch nach einem Fehler des Kartendienstes.</summary>
    public DateTimeOffset? GeocodeRetryAt { get; private set; }
    public string? Description { get; private set; }
    public Guid? CustomerId { get; private set; }
    public string? TemplateKey { get; private set; }
    public Guid? ResponsibleUserId { get; private set; }
    public Guid CreatedByUserId { get; private set; }

    /// <summary>
    /// Anzeigename des Anlegenden zum Zeitpunkt der Anlage (für die Anzeige auch offline in den Apps; nur der Name, keine
    /// Kontaktdaten). Setzt <see cref="BauakteEditorInterceptor"/>.
    /// </summary>
    public string? CreatedByName { get; private set; }

    /// <summary>Wer die Bauakte zuletzt geändert hat (nur bei Änderungen durch angemeldete Benutzer, nicht durch Hintergrundaufträge).</summary>
    public Guid? UpdatedByUserId { get; private set; }

    /// <summary>Anzeigename zu <see cref="UpdatedByUserId"/> zum Zeitpunkt der Änderung.</summary>
    public string? UpdatedByName { get; private set; }

    /// <summary>Geplanter Beginn und geplantes Ende der Ausführung.</summary>
    public DateOnly? PlannedStart { get; private set; }
    public DateOnly? PlannedEnd { get; private set; }

    /// <summary>Ansprechpartner vor Ort (oft nicht der Kunde, z. B. Bauleiter des Generalunternehmers).</summary>
    public string? SiteContactName { get; private set; }
    public string? SiteContactPhone { get; private set; }
    public string? SiteContactEmail { get; private set; }

    /// <summary>Höchstlänge von „Hinweise und Zugang“ (<see cref="SiteNotes"/>).</summary>
    public const int MaxSiteNotesLength = 3000;

    /// <summary>
    /// Fester Hinweis zur Herkunft, z. B. „aus der Anfrage … übernommen“. Steht über den Bemerkungen, wird nur beim Anlegen gesetzt und
    /// lässt sich weder ändern noch entfernen.
    /// </summary>
    public string? OriginNote { get; private set; }

    public const int MaxOriginNoteLength = 300;

    /// <summary>
    /// Hinweise und Zugang: ein Freitext für Zufahrt, Schlüssel, Strom, Wasser, Pumpenstandort und Behinderungen, in allen
    /// Ansichten hervorgehoben. Enthält seit der Zusammenführung auch das frühere Feld „Zugang / Besonderheiten“
    /// (<c>project.siteAccess</c>).
    /// </summary>
    public string? SiteNotes { get; private set; }

    /// <summary>Begründung bei Status <see cref="BauakteStatus.Cancelled"/>.</summary>
    public string? CancellationReason { get; private set; }

    /// <summary>
    /// Vermerk „Erstbegehung nicht erforderlich“: Die Bauakte gilt dann nicht mehr als „Erstbegehung offen“
    /// (Hinweise, Berichte). Aufhebbar; wer und wann wird mitgeführt.
    /// </summary>
    public bool InitialInspectionWaived { get; private set; }
    public string? InitialInspectionWaivedReason { get; private set; }
    public Guid? InitialInspectionWaivedByUserId { get; private set; }

    /// <summary>Name zum Zeitpunkt des Vermerks, damit die Apps ihn auch offline anzeigen können.</summary>
    public string? InitialInspectionWaivedByName { get; private set; }
    public DateTimeOffset? InitialInspectionWaivedAt { get; private set; }

    public const int MaxWaiverReasonLength = 500;

    /// <summary>Kennwerte des Bauvorhabens (Fläche, Estrichart, Aufbau …).</summary>
    public BauakteProject Project { get; private set; } = BauakteProject.Empty;

    public List<BauakteSection> Sections { get; private set; } = [];
    public List<BauakteMember> Members { get; private set; } = [];

    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    private Bauakte()
    {
    }

    public static Bauakte Create(Guid id, string title, Guid createdByUserId)
    {
        var bauakte = new Bauakte { Id = id, CreatedByUserId = createdByUserId, ResponsibleUserId = createdByUserId };
        bauakte.Rename(title);
        bauakte.Members.Add(new BauakteMember(id, createdByUserId, BauakteMemberRole.Responsible));
        return bauakte;
    }

    internal void StampCreator(string? name)
    {
        CreatedByName = name;
        UpdatedByUserId = CreatedByUserId;
        UpdatedByName = name;
    }

    internal void StampEditor(Guid userId, string? name)
    {
        UpdatedByUserId = userId;
        UpdatedByName = name;
    }

    public void Rename(string title)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Das Bauvorhaben braucht eine Bezeichnung.", nameof(title));
        }

        Title = trimmed.Length > MaxTitleLength ? trimmed[..MaxTitleLength] : trimmed;
    }

    public void AssignNumber(string number)
    {
        if (Number is not null)
        {
            throw new InvalidOperationException($"Die Bauakte hat bereits die Nummer {Number}.");
        }

        Number = number;
    }

    /// <summary>
    /// Adresse und Standort setzen, wie sie Clients senden (alle Felder, bei der Synchronisation je Feld mit den übrigen
    /// aktuellen Werten). Weichen die Koordinaten vom gespeicherten Stand ab, hat sie jemand von Hand gesetzt: Sie gelten
    /// und werden nie automatisch überschrieben. Ändert sich nur die Adresse, folgt ein aus der Adresse ermittelter Standort
    /// (er wird verworfen und im Hintergrund neu ermittelt); ein von Hand gesetzter bleibt. Entfernte Koordinaten schalten
    /// zurück auf die Ermittlung aus der Adresse.
    /// </summary>
    public void ChangeAddress(string? street, string? postalCode, string? city, double? latitude, double? longitude)
    {
        var addressChanged = BauakteAddress.Key(Street, PostalCode, City) != BauakteAddress.Key(street, postalCode, city);
        var coordinatesChanged = latitude != Latitude || longitude != Longitude;
        Street = street;
        PostalCode = postalCode;
        City = city;
        if (coordinatesChanged && latitude is not null && longitude is not null)
        {
            SetManualLocation(latitude.Value, longitude.Value);
        }
        else if (coordinatesChanged)
        {
            // Standort entfernt (oder nur eine Koordinate): wieder aus der Adresse ermitteln.
            QueueGeocoding();
        }
        else if (addressChanged && LocationSource != BauakteLocationSource.Manual)
        {
            QueueGeocoding();
        }
    }

    private void SetManualLocation(double latitude, double longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
        LocationSource = BauakteLocationSource.Manual;
        GeocodeState = BauakteGeocodeState.None;
        GeocodeAttempts = 0;
        GeocodeRetryAt = null;
    }

    /// <summary>Standort aus der Adresse ermitteln lassen; ein bisheriger Standort aus der Adresse wird verworfen.</summary>
    public void QueueGeocoding()
    {
        Latitude = null;
        Longitude = null;
        LocationSource = BauakteLocationSource.None;
        GeocodeAttempts = 0;
        GeocodeRetryAt = null;
        GeocodeState = BauakteAddress.IsGeocodable(Street, PostalCode, City) ? BauakteGeocodeState.Pending : BauakteGeocodeState.None;
    }

    /// <summary>Ergebnis der Ermittlung übernehmen (auch auf Wunsch über einen von Hand gesetzten Standort hinweg).</summary>
    public void ApplyGeocodedLocation(double latitude, double longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
        LocationSource = BauakteLocationSource.Address;
        GeocodeState = BauakteGeocodeState.None;
        GeocodeAttempts = 0;
        GeocodeRetryAt = null;
    }

    /// <summary>Kartendienst nicht erreichbar: später erneut versuchen.</summary>
    public void GeocodingFailed(DateTimeOffset retryAt)
    {
        GeocodeState = BauakteGeocodeState.Failed;
        GeocodeAttempts++;
        GeocodeRetryAt = retryAt;
    }

    /// <summary>Adresse unbekannt: kein weiterer automatischer Versuch bis zur nächsten Adressänderung.</summary>
    public void GeocodingNotFound()
    {
        GeocodeState = BauakteGeocodeState.NotFound;
        GeocodeRetryAt = null;
    }

    /// <summary>Ermittlung ausgeschaltet: vormerken, damit sie beim Einschalten nachgeholt wird.</summary>
    public void GeocodingDisabled() => GeocodeState = BauakteGeocodeState.Disabled;

    /// <summary>
    /// Status setzen, wie ihn ältere Clients schreiben: Bleibt der grobe Status gleich, bleibt auch die Phase (z. B. „Belegreif“
    /// bei „Trocknung“); sonst gilt die passende Phase.
    /// </summary>
    public void ChangeStatus(BauakteStatus status)
    {
        if (status == Status)
        {
            return;
        }

        ChangePhase(BauaktePhases.FromStatus(status));
    }

    /// <summary>Phase setzen; Status, Stornogrund und Merkmal „Zur Abschlussprüfung“ folgen.</summary>
    public void ChangePhase(BauaktePhase phase, DateTimeOffset? at = null)
    {
        Phase = phase;
        Status = BauaktePhases.ToStatus(phase);
        if (phase != BauaktePhase.Cancelled)
        {
            CancellationReason = null;
        }

        if (phase == BauaktePhase.Review)
        {
            ReviewRequestedAt ??= at ?? DateTimeOffset.UtcNow;
        }
        else
        {
            ReviewRequestedAt = null;
            ReviewReason = null;
        }
    }

    /// <summary>Wurde die Regel <paramref name="rule"/> schon angewendet?</summary>
    public bool HasAutoRule(string rule) => AutoPhaseRules?.Split(',').Contains(rule, StringComparer.Ordinal) == true;

    /// <summary>Regel als angewendet vermerken.</summary>
    public void MarkAutoRule(string rule)
    {
        if (!HasAutoRule(rule))
        {
            AutoPhaseRules = AutoPhaseRules is { Length: > 0 } current ? $"{current},{rule}" : rule;
        }
    }

    public const int MaxReviewReasonLength = 300;

    /// <summary>
    /// Merkmal „Zur Abschlussprüfung“: gesetzt von einer Automatik (z. B. alle Rechnungen in Lexware Office bezahlt). Kein
    /// eigener Status, damit ältere Apps den Status weiter verstehen. Abgeschlossen wird immer von Hand.
    /// </summary>
    public DateTimeOffset? ReviewRequestedAt { get; private set; }

    /// <summary>Grund des Merkmals, z. B. „Rechnungen vollständig bezahlt, bitte prüfen und abschließen“.</summary>
    public string? ReviewReason { get; private set; }

    /// <summary>
    /// Stand, zu dem das Merkmal zuletzt gesetzt oder zurückgestellt wurde (z. B. bezahlte Rechnungen). Nach „Prüfung
    /// zurückstellen“ wird es erst bei einem anderen Stand erneut gesetzt.
    /// </summary>
    public string? ReviewStamp { get; private set; }

    /// <summary>
    /// Zur Abschlussprüfung stellen (Phase <see cref="BauaktePhase.Review"/>); liefert <c>false</c>, wenn nichts zu tun ist:
    /// schon zur Prüfung, gleicher Stand wie zuletzt, Sonderphase oder Ausführung noch nicht begonnen. Nur vorwärts.
    /// </summary>
    public bool RequestReview(string reason, string stamp, DateTimeOffset at)
    {
        if (BauaktePhases.Rank(Phase) is not { } rank || rank < (int)BauaktePhase.InProgress || rank >= (int)BauaktePhase.Review || ReviewStamp == stamp)
        {
            return false;
        }

        ChangePhase(BauaktePhase.Review, at);
        ReviewRequestedAt = at;
        ReviewReason = reason.Length > MaxReviewReasonLength ? reason[..MaxReviewReasonLength] : reason;
        ReviewStamp = stamp.Length > 1000 ? stamp[..1000] : stamp;
        return true;
    }

    /// <summary>„Prüfung zurückstellen“: zurück auf „Abgerechnet“, der Stand bleibt gemerkt.</summary>
    public bool DismissReview()
    {
        if (Phase != BauaktePhase.Review)
        {
            return false;
        }

        ChangePhase(BauaktePhase.Invoiced);
        return true;
    }

    /// <summary>Die Voraussetzung ist entfallen (z. B. neue offene Rechnung): Ein späterer gleicher Stand setzt das Merkmal wieder.</summary>
    public void ForgetReviewStamp()
    {
        if (ReviewRequestedAt is null)
        {
            ReviewStamp = null;
        }
    }

    /// <summary>Stornieren mit Begründung; die Bauakte bleibt mit Verlauf erhalten.</summary>
    public void Cancel(string reason)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Bitte einen Stornogrund angeben.", nameof(reason));
        }

        ChangePhase(BauaktePhase.Cancelled);
        CancellationReason = trimmed.Length > 500 ? trimmed[..500] : trimmed;
    }

    public void Schedule(DateOnly? start, DateOnly? end)
    {
        if (start is { } s && end is { } e && e < s)
        {
            throw new ArgumentException("Das Ende darf nicht vor dem Beginn liegen.", nameof(end));
        }

        PlannedStart = start;
        PlannedEnd = end;
    }

    public void ChangeSiteContact(string? name, string? phone, string? email)
    {
        SiteContactName = Blank(name);
        SiteContactPhone = Blank(phone);
        SiteContactEmail = Blank(email);
    }

    public void ChangeSiteNotes(string? notes)
    {
        var text = Blank(notes);
        if (text is { Length: > MaxSiteNotesLength })
        {
            throw new ArgumentException(SiteNotesTooLong, nameof(notes));
        }

        SiteNotes = text;
    }

    private const string SiteNotesTooLong = "Hinweise und Zugang: höchstens 3000 Zeichen.";

    /// <summary>
    /// Früheres Feld „Zugang / Besonderheiten“ an die Hinweise anhängen (mit Leerzeile). Steht der Text schon wortgleich in den
    /// Hinweisen, bleibt es dabei. Passt die Leerzeile nicht mehr in die Höchstlänge, wird enger getrennt; verloren geht nichts.
    /// </summary>
    public static string? MergeSiteAccess(string? notes, string? access)
    {
        var current = Blank(notes);
        var added = Blank(access);
        if (added is null || (current is not null && current.Contains(added, StringComparison.Ordinal)))
        {
            return current;
        }

        if (current is null)
        {
            return added;
        }

        var separator = current.Length + added.Length + 2 <= MaxSiteNotesLength ? "\n\n"
            : current.Length + added.Length + 1 <= MaxSiteNotesLength ? "\n" : string.Empty;
        return current + separator + added;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public void Describe(string? description) => Description = description;

    /// <summary>Hinweis zur Herkunft einmalig setzen; ein vorhandener bleibt.</summary>
    public void SetOrigin(string? note) => OriginNote ??= Blank(note);

    public void ChangeProject(BauakteProject project)
    {
        var normalized = project.Normalize();
        if (normalized.ValidateShape() is { } error)
        {
            throw new ArgumentException(error, nameof(project));
        }

        // Ältere Apps schreiben noch project.siteAccess: Der Text gehört seit der Zusammenführung in die Hinweise.
        if (normalized.SiteAccess is not null)
        {
            var merged = MergeSiteAccess(SiteNotes, normalized.SiteAccess);
            if (merged is { Length: > MaxSiteNotesLength })
            {
                throw new ArgumentException(SiteNotesTooLong, nameof(project));
            }

            SiteNotes = merged;
            normalized = normalized with { SiteAccess = null };
        }

        Project = normalized;
    }

    public void AssignCustomer(Guid? customerId) => CustomerId = customerId;

    public void ApplyTemplate(string? templateKey) => TemplateKey = templateKey;

    public void AssignResponsible(Guid? userId) => ResponsibleUserId = userId;

    /// <summary>„Erstbegehung nicht erforderlich“ vermerken (Begründung optional).</summary>
    public void WaiveInitialInspection(Guid userId, string? userName, DateTimeOffset at, string? reason)
    {
        var trimmed = Blank(reason);
        if (trimmed is { Length: > MaxWaiverReasonLength })
        {
            throw new ArgumentException($"Die Begründung ist länger als {MaxWaiverReasonLength} Zeichen.", nameof(reason));
        }

        if (!InitialInspectionWaived)
        {
            InitialInspectionWaivedByUserId = userId;
            InitialInspectionWaivedByName = userName;
            InitialInspectionWaivedAt = at;
        }

        InitialInspectionWaived = true;
        InitialInspectionWaivedReason = trimmed;
    }

    /// <summary>Vermerk aufheben: Die Erstbegehung gilt wieder als offen, solange keine erfasst ist.</summary>
    public void ResumeInitialInspection()
    {
        InitialInspectionWaived = false;
        InitialInspectionWaivedReason = null;
        InitialInspectionWaivedByUserId = null;
        InitialInspectionWaivedByName = null;
        InitialInspectionWaivedAt = null;
    }

    public void Delete(DateTimeOffset at) => DeletedAt ??= at;

    public void Restore() => DeletedAt = null;
}

/// <summary>Bauabschnitt innerhalb einer Bauakte (Haus A/B, Geschoss, Wohnung).</summary>
public sealed class BauakteSection
{
    public Guid Id { get; private set; }
    public Guid BauakteId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }

    private BauakteSection()
    {
    }

    public BauakteSection(Guid id, Guid bauakteId, string name, int sortOrder)
    {
        Id = id;
        BauakteId = bauakteId;
        Name = Validate(name);
        SortOrder = sortOrder;
    }

    public void Rename(string name) => Name = Validate(name);

    public void Move(int sortOrder) => SortOrder = sortOrder;

    private static string Validate(string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        return trimmed.Length is > 0 and <= 100 ? trimmed : throw new ArgumentException("Der Bereich braucht einen Namen (höchstens 100 Zeichen).", nameof(name));
    }
}

public enum BauakteMemberRole
{
    Responsible,
    Member,
}

/// <summary>Benutzer mit Zugriff auf eine Bauakte, auch ohne das Recht „alle Bauakten sehen“.</summary>
public sealed class BauakteMember(Guid bauakteId, Guid userId, BauakteMemberRole role)
{
    public Guid BauakteId { get; private set; } = bauakteId;
    public Guid UserId { get; private set; } = userId;
    public BauakteMemberRole Role { get; private set; } = role;
}

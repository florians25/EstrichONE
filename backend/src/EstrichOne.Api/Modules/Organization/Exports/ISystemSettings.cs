namespace EstrichOne.Api.Modules.Organization.Exports;

/// <summary>Einstellungen der Installation (Einstellungen → System). Fehlende Werte haben sinnvolle Standards.</summary>
public interface ISystemSettings
{
    Task<SystemSettings> GetAsync(CancellationToken cancellationToken);
}

public sealed record SystemSettings
{
    public SessionSettings Session { get; init; } = new();
    public MapSettings Map { get; init; } = new();
    public NumberingSettings Numbering { get; init; } = new();
    public BauakteDefaults Bauakte { get; init; } = new();
    public ApprovalSettings Approvals { get; init; } = new();
    public NotificationSettings Notifications { get; init; } = new();
    public AppearanceSettings Appearance { get; init; } = new();
    public PdfSettings Pdf { get; init; } = new();
    public ModuleSettings Modules { get; init; } = new();
    public MediaSettings Media { get; init; } = new();
    public AppUpdateSettings AppUpdates { get; init; } = new();
    public MonitoringSettings Monitoring { get; init; } = new();
    public MaterialSettings Materials { get; init; } = new();
    public CalendarSettings Calendar { get; init; } = new();

    /// <summary>Planung: Standard-Tagesarbeitszeit beim Einplanen.</summary>
    public PlanningSettings Planning { get; init; } = new();

    /// <summary>Lager (Hauptlager): Abholort der Kommissionierliste, Ziel „Lieferung ins Lager“, Ausgangspunkt auf den Karten.</summary>
    public WarehouseSettings Warehouse { get; init; } = new();

    /// <summary>Werte auf erlaubte Bereiche begrenzen (auch für alte oder von Hand geänderte Daten).</summary>
    public SystemSettings Normalize() => this with
    {
        Session = (Session ?? new()).Normalize(),
        Map = (Map ?? new()).Normalize(),
        Numbering = (Numbering ?? new()).Normalize(),
        Bauakte = (Bauakte ?? new()).Normalize(),
        Approvals = (Approvals ?? new()).Normalize(),
        Notifications = Notifications ?? new(),
        Appearance = (Appearance ?? new()).Normalize(),
        Pdf = (Pdf ?? new()).Normalize(),
        Modules = (Modules ?? new()).Normalize(),
        Media = (Media ?? new()).Normalize(),
        AppUpdates = (AppUpdates ?? new()).Normalize(),
        Monitoring = (Monitoring ?? new()).Normalize(),
        Materials = (Materials ?? new()) with { WarehouseName = null, WarehouseStreet = null, WarehousePostalCode = null, WarehouseCity = null },
        Calendar = Calendar ?? new(),
        Planning = (Planning ?? new()).Normalize(),
        Warehouse = WarehouseSettings.Upgrade(Warehouse, Materials).Normalize(),
    };

    internal static string? Text(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length > max ? value.Trim()[..max] : value.Trim();
}

/// <summary>
/// Web-Sitzung: gleitende Verlängerung bei Aktivität; „angemeldet bleiben“ hält länger.
/// Apps auf registrierten Geräten (iOS/Android): gleitende Gerätesitzung – erst nach <see cref="DeviceIdleDays"/> Tagen
/// ohne Nutzung ist wieder das Passwort nötig (Entsperren dazwischen per Face ID/Touch ID/Gerätecode bzw. Pool-PIN).
/// </summary>
public sealed record SessionSettings
{
    public int IdleHours { get; init; } = 12;
    public int RememberDays { get; init; } = 30;
    public int DeviceIdleDays { get; init; } = 90;

    /// <summary>
    /// Konten mit Verwaltungsrechten (Benutzer, Rollen, Einstellungen, Backup, Geräte, Protokoll, Archiv) erhalten diese
    /// Rechte erst mit eingerichteter Zwei-Faktor-Anmeldung. Anmelden und Einrichten bleibt immer möglich.
    /// </summary>
    public bool RequireTwoFactorForAdmins { get; init; }

    public SessionSettings Normalize() => this with
    {
        IdleHours = Math.Clamp(IdleHours, 1, 168),
        RememberDays = Math.Clamp(RememberDays, 1, 90),
        DeviceIdleDays = Math.Clamp(DeviceIdleDays is 0 ? 90 : DeviceIdleDays, 7, 365),
    };
}

/// <summary>Kartenkacheln. Der Standard ist der OpenStreetMap-Server (Nutzungsbedingungen beachten).</summary>
public sealed partial record MapSettings
{
    public const string DefaultTileUrl = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
    public const string DefaultAttribution = "© <a href=\"https://www.openstreetmap.org/copyright\">OpenStreetMap</a>-Mitwirkende";

    /// <summary>Standard der Standortermittlung: öffentlicher Nominatim-Dienst von OpenStreetMap (höchstens 1 Anfrage je Sekunde).</summary>
    public const string DefaultGeocoderUrl = "https://nominatim.openstreetmap.org";
    public const string DefaultGeocoderCountries = "de,at,ch";

    public string TileUrl { get; init; } = DefaultTileUrl;
    public string Attribution { get; init; } = DefaultAttribution;
    public int MaxZoom { get; init; } = 19;

    /// <summary>Standort neuer und geänderter Baustellenadressen automatisch ermitteln (Hintergrundauftrag des Servers).</summary>
    public bool GeocodingEnabled { get; init; } = true;

    /// <summary>
    /// Nominatim-kompatibler Dienst, z. B. ein eigener Nominatim-Server (HTTP nur im eigenen Netz sinnvoll).
    /// Leer oder ungültig: <see cref="DefaultGeocoderUrl"/>.
    /// </summary>
    public string GeocoderUrl { get; init; } = DefaultGeocoderUrl;

    /// <summary>Wetter von heute auf der Startseite der Apps (Deutscher Wetterdienst über Bright Sky, nur gerundete Koordinaten).</summary>
    public bool WeatherEnabled { get; init; } = true;

    /// <summary>Suche auf diese Länder begrenzen (ISO-Kürzel, kommagetrennt); leer: weltweit.</summary>
    public string? GeocoderCountries { get; init; } = DefaultGeocoderCountries;

    public MapSettings Normalize()
    {
        var url = SystemSettings.Text(TileUrl, 300);
        var valid = url is not null && url.StartsWith("https://", StringComparison.Ordinal)
            && url.Contains("{z}", StringComparison.Ordinal) && url.Contains("{x}", StringComparison.Ordinal) && url.Contains("{y}", StringComparison.Ordinal);
        var geocoder = SystemSettings.Text(GeocoderUrl, 300)?.TrimEnd('/');
        var geocoderValid = geocoder is not null && Uri.TryCreate(geocoder, UriKind.Absolute, out var parsed) && (parsed.Scheme == Uri.UriSchemeHttps || parsed.Scheme == Uri.UriSchemeHttp)
            && string.IsNullOrEmpty(parsed.Query) && string.IsNullOrEmpty(parsed.Fragment);
        var countries = string.Join(',', (GeocoderCountries ?? string.Empty).Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(c => c.ToLowerInvariant()).Where(c => c.Length == 2 && c.All(char.IsAsciiLetterLower)).Distinct().Take(20));
        return this with
        {
            TileUrl = valid ? url! : DefaultTileUrl,
            Attribution = SafeAttribution(SystemSettings.Text(Attribution, 300)) ?? DefaultAttribution,
            MaxZoom = Math.Clamp(MaxZoom, 10, 22),
            GeocoderUrl = geocoderValid ? geocoder! : DefaultGeocoderUrl,
            GeocoderCountries = countries.Length > 0 ? countries : null,
        };
    }

    /// <summary>
    /// Die Quellenangabe erscheint als HTML in der Karte (Leaflet). Erlaubt sind nur Text und Links
    /// <c>&lt;a href="https://…"&gt;…&lt;/a&gt;</c>; alles andere wird maskiert (kein gespeichertes XSS über die Einstellungen).
    /// Idempotent: bereits maskierte Zeichen bleiben unverändert.
    /// </summary>
    internal static string? SafeAttribution(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var builder = new System.Text.StringBuilder();
        var last = 0;
        foreach (System.Text.RegularExpressions.Match match in AttributionLink().Matches(value))
        {
            builder.Append(Escape(value[last..match.Index]));
            builder.Append("<a href=\"").Append(Escape(match.Groups[1].Value)).Append("\">").Append(Escape(match.Groups[2].Value)).Append("</a>");
            last = match.Index + match.Length;
        }

        builder.Append(Escape(value[last..]));
        return builder.ToString();
    }

    private static string Escape(string text) => EntityOrSpecial().Replace(text, m => m.Value switch
    {
        "<" => "&lt;",
        ">" => "&gt;",
        "\"" => "&quot;",
        "'" => "&#39;",
        "&" => "&amp;",
        _ => m.Value, // vorhandene Entität (&copy; &amp; &#169;) unverändert
    });

    [System.Text.RegularExpressions.GeneratedRegex("<a\\s+href=\"(https://[^\"<>\\s]+)\"\\s*>([^<>]*)</a>", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex AttributionLink();

    [System.Text.RegularExpressions.GeneratedRegex("&(#[0-9]{1,7}|#x[0-9a-fA-F]{1,6}|[a-zA-Z][a-zA-Z0-9]{1,31});|[<>\"'&]")]
    private static partial System.Text.RegularExpressions.Regex EntityOrSpecial();
}

/// <summary>
/// Aktualisierung der iOS- und Android-App (Systemeinstellungen › App-Updates, docs/app-updates.md). Die neueste
/// Android-App liefert der Server selbst aus (im Server-Update enthalten); iOS-Geräte aktualisieren über App Store,
/// TestFlight oder die Geräteverwaltung (MDM).
/// </summary>
public sealed record AppUpdateSettings
{
    /// <summary>Hinweis „Update verfügbar“ in den Apps, sobald eine neuere Version bereitsteht.</summary>
    public bool RecommendUpdates { get; init; } = true;

    /// <summary>Apps unter <see cref="MinimumVersion"/> sperren (Update-Bildschirm statt Arbeit mit veralteter App).</summary>
    public bool EnforceMinimum { get; init; }

    /// <summary>Mindestversion bei <see cref="EnforceMinimum"/>; leer = Version dieses Servers.</summary>
    public string? MinimumVersion { get; init; }

    /// <summary>Eigener Hinweis an die Benutzer, z. B. „Bitte bis Freitag aktualisieren“.</summary>
    public string? Message { get; init; }

    /// <summary>iOS: Link zu App Store, TestFlight oder MDM-Portal (https).</summary>
    public string? IosUpdateUrl { get; init; }

    /// <summary>iOS: Version, die über <see cref="IosUpdateUrl"/> bereitsteht; leer = Version dieses Servers.</summary>
    public string? IosLatestVersion { get; init; }

    /// <summary>Android: eigener Download (z. B. MDM) statt des vom Server ausgelieferten APK.</summary>
    public string? AndroidUpdateUrl { get; init; }

    public AppUpdateSettings Normalize() => this with
    {
        MinimumVersion = Version(MinimumVersion),
        Message = SystemSettings.Text(Message, 500),
        IosUpdateUrl = Url(IosUpdateUrl),
        IosLatestVersion = Version(IosLatestVersion),
        AndroidUpdateUrl = Url(AndroidUpdateUrl),
    };

    private static string? Version(string? value) =>
        SystemSettings.Text(value, 50) is { } text && Infrastructure.Hosting.VersionComparer.IsValid(text)
            ? Infrastructure.Hosting.VersionComparer.Normalize(text)
            : null;

    private static string? Url(string? value) =>
        SystemSettings.Text(value, 500) is { } text && Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? text
            : null;
}

/// <summary>Nummernkreis der Bauakten: {JJJJ} Jahr, {JJ} Jahr zweistellig, {N…} laufende Nummer mit Mindeststellen.</summary>
public sealed record NumberingSettings
{
    public const string DefaultPattern = "{JJJJ}-{NNN}";

    /// <summary>Muster der Kundennummern (eigener Nummernkreis, Zähler über alle Jahre): 600001 bis 609999.</summary>
    public const string DefaultCustomerPattern = "60{NNNN}";

    public string BauaktePattern { get; init; } = DefaultPattern;

    public string CustomerPattern { get; init; } = DefaultCustomerPattern;

    public NumberingSettings Normalize()
    {
        var pattern = SystemSettings.Text(BauaktePattern, 40);
        var customer = SystemSettings.Text(CustomerPattern, 30);
        return this with
        {
            BauaktePattern = pattern is not null && pattern.Contains("{N", StringComparison.Ordinal) ? pattern : DefaultPattern,
            CustomerPattern = customer is not null && System.Text.RegularExpressions.Regex.IsMatch(customer, "\\{N+\\}") ? customer : DefaultCustomerPattern,
        };
    }

    /// <summary>Höchster Zählerwert, der in die Stellen des Musters passt (z. B. 9999 bei „60{NNNN}“).</summary>
    public static long Capacity(string pattern)
    {
        var digits = System.Text.RegularExpressions.Regex.Matches(pattern, "\\{(N+)\\}").Select(m => m.Groups[1].Value.Length).DefaultIfEmpty(9).Min();
        return (long)Math.Pow(10, Math.Min(digits, 15)) - 1;
    }

    /// <summary>Nummer nach Muster: {JJJJ} Jahr, {JJ} zweistellig, {N…} laufende Nummer mit Mindeststellen.</summary>
    public static string Format(string pattern, int year, long number)
    {
        var text = pattern.Replace("{JJJJ}", year.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{JJ}", (year % 100).ToString("00", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        return System.Text.RegularExpressions.Regex.Replace(text, "\\{(N+)\\}",
            match => number.ToString(new string('0', match.Groups[1].Value.Length), System.Globalization.CultureInfo.InvariantCulture));
    }
}

public sealed record BauakteDefaults
{
    /// <summary>Neue Bauakten der anlegenden Person zuweisen.</summary>
    public bool AssignCreator { get; init; } = true;

    /// <summary>Hinweis im Kopf, solange die Erstbegehung fehlt.</summary>
    public bool WarnMissingInspection { get; init; } = true;

    /// <summary>
    /// Anlageprotokoll nach dem Anlegen erzeugen: Der Server legt kurz nach dem Anlegen einer Bauakte (Web, Apps, auch offline
    /// angelegt) ein PDF mit den erfassten Angaben unter Protokolle / Anlage ab. Vorgabe: an.
    /// </summary>
    public bool CreationProtocol { get; init; } = true;

    /// <summary>Vorgeschlagene Bauakten-Vorlage im Anlage-Assistenten (Stammdaten).</summary>
    public Guid? DefaultTemplateId { get; init; }

    /// <summary>
    /// Früher: „Geplant“ automatisch auf „In Ausführung“. Nur noch Ausgangswert für <see cref="AutoPhase"/>, wenn diese
    /// Einstellung noch nicht gespeichert ist (ältere Installationen).
    /// </summary>
    public AutoStartTrigger AutoStart { get; init; } = AutoStartTrigger.Both;

    /// <summary>Früher: nach Abnahme automatisch abschließen. Entfällt: Abschließen ist immer eine Handlung im Büro.</summary>
    public bool AutoCompleteAfterAcceptance { get; init; }

    /// <summary>Automatische Statuswechsel, je Regel schaltbar (docs/bauakte-phasen.md).</summary>
    public AutoPhaseSettings? AutoPhase { get; init; }

    /// <summary>Gültigkeit des Freigabelinks für Kunden (Abnahmeprotokoll) in Tagen.</summary>
    public int AcceptanceLinkDays { get; init; } = 14;

    /// <summary>
    /// Deaktivierte Status der Bauakte (Schlüssel wie <c>phase</c>, z. B. „quoted“). Leer bzw. fehlend: alle aktiviert (Vorgabe,
    /// ältere Einstellungen). Pflichtstatus (<see cref="BauaktePhaseKeys.Required"/>) und unbekannte Schlüssel werden beim
    /// Speichern entfernt. Auswahl, Statusfluss, Listen und Apps zeigen nur aktivierte Status; Bauakten in einem deaktivierten
    /// Status behalten ihn. Automatische Statuswechsel mit deaktiviertem Ziel schalten nicht.
    /// </summary>
    public IReadOnlyList<string>? DisabledPhases { get; init; }

    /// <summary>
    /// Auf diesem Server vorerst deaktivierte Status (Serverschalter <see cref="PhaseAvailabilityOptions"/>, z. B. „drying“ und
    /// „readyForCovering“). Vom Server gesetzt, nicht gespeichert und beim Speichern ohne Wirkung; die eigene Auswahl in
    /// <see cref="DisabledPhases"/> bleibt unverändert, damit die Status nach dem Freischalten wieder so sind wie vorher.
    /// </summary>
    public IReadOnlyList<string>? UnavailablePhases { get; init; }

    /// <summary>Aktivierte Status in Ablaufreihenfolge (berechnet, für Clients; beim Speichern ohne Wirkung).</summary>
    public IReadOnlyList<string> EnabledPhases => BauaktePhaseKeys.All.Where(PhaseEnabled).ToList();

    /// <summary>Status aktiviert? Unbekannte Schlüssel gelten als aktiviert; vom Server deaktivierte Status nie.</summary>
    public bool PhaseEnabled(string key) => DisabledPhases?.Contains(key) != true && UnavailablePhases?.Contains(key) != true;

    public BauakteDefaults Normalize() => this with
    {
        AcceptanceLinkDays = Math.Clamp(AcceptanceLinkDays, 1, 60),
        AutoPhase = AutoPhase ?? AutoPhaseSettings.FromLegacy(AutoStart),
        AutoCompleteAfterAcceptance = false,
        UnavailablePhases = null,
        DisabledPhases = (DisabledPhases ?? []).Where(k => BauaktePhaseKeys.All.Contains(k) && !BauaktePhaseKeys.Required.Contains(k)).Distinct()
            .OrderBy(k => BauaktePhaseKeys.All.ToList().IndexOf(k)).ToList(),
    };
}

/// <summary>
/// Schlüssel der Status (Phasen) der Bauakte für die Statuskonfiguration, gleich den JSON-Werten von <c>phase</c>, in
/// Ablaufreihenfolge mit den Sonderstatus am Ende.
/// </summary>
public static class BauaktePhaseKeys
{
    public static IReadOnlyList<string> All { get; } =
        ["inquiry", "quoted", "ordered", "planned", "inProgress", "drying", "readyForCovering", "accepted", "invoiced", "review", "completed",
            "declined", "paused", "cancelled"];

    /// <summary>
    /// Nicht abschaltbar: Beauftragt (Ziel von „Übernehmen“ und „Reaktivieren“, Standard für neue Aufträge), In Ausführung (grober
    /// Status vieler Phasen für ältere Apps, Ziel der Ausführungsregeln), Abgeschlossen (Abschließen und Archivieren) und
    /// Storniert (Stornieren mit Grund, Altakte).
    /// </summary>
    public static IReadOnlyList<string> Required { get; } = ["ordered", "inProgress", "completed", "cancelled"];

    /// <summary>Trocknung und Belegreif: hängen am Serverschalter <see cref="PhaseAvailabilityOptions.DryingPhases"/>.</summary>
    public static IReadOnlyList<string> Drying { get; } = ["drying", "readyForCovering"];
}

/// <summary>
/// Serverschalter zu Status der Bauakte (Abschnitt <c>EstrichOne:Bauakten</c>), Vorgabe für das Modul „Trocknung und Belegreife“
/// (Einstellungen › Module), solange dort nichts gespeichert ist. <see cref="DryingPhases"/> aus (Vorgabe): Die
/// Status „Trocknung“ und „Belegreif“ sind vorerst deaktiviert. Sie erscheinen nicht im Statusfluss, nicht als nächster Schritt
/// und nicht in Auswahl und Filtern; „In Ausführung“ führt direkt zu „Abgenommen“. Automatiken setzen sie nicht, Bauakten in
/// diesen Status kommen auf „In Ausführung“ (mit Vermerk im Verlauf). Messdaten (CM-Messungen, Räume) bleiben unverändert.
/// Umkehrbar: Mit <c>true</c> sind die Status wieder wie vorher wählbar; die Enum-Werte und Daten bleiben erhalten.
/// </summary>
public sealed class PhaseAvailabilityOptions
{
    public const string SectionName = "EstrichOne:Bauakten";

    /// <summary>Status „Trocknung“ und „Belegreif“ anbieten.</summary>
    public bool DryingPhases { get; set; }

    /// <summary>
    /// Vorgabe für das Modul „Erstbegehung“ (Einstellungen › Module), solange dort nichts gespeichert ist. Ab Werk aus: Neue
    /// Installationen beginnen ohne Erstbegehung; nach dem Anlegen einer Bauakte entsteht stattdessen das Anlageprotokoll.
    /// Einmal gespeichert gilt der Schalter der Installation.
    /// </summary>
    public bool InitialInspection { get; set; }

    /// <summary>Auf diesem Server nicht verfügbare Status (Schlüssel wie <c>phase</c>), ohne Modulschalter (nur Serverschalter).</summary>
    public IReadOnlyList<string> Unavailable => DryingPhases ? [] : BauaktePhaseKeys.Drying;

    /// <summary>
    /// Module „Trocknung und Belegreife“ und „Erstbegehung“ wirksam: der gespeicherte Schalter, sonst die Vorgabe dieses Serverschalters.
    /// Gespeicherte Schalter bleiben unverändert (bestehende Installationen behalten so ihren ausdrücklich gespeicherten Stand).
    /// </summary>
    public ModuleSettings Apply(ModuleSettings modules) => modules with
    {
        DryingPhases = modules.DryingPhases ?? DryingPhases,
        Inspections = modules.Inspections ?? InitialInspection,
    };

    /// <summary>Nicht verfügbare Status nach dem Modul „Trocknung und Belegreife“ (Einstellungen › Module).</summary>
    public IReadOnlyList<string> UnavailableFor(ModuleSettings modules) => (modules.DryingPhases ?? DryingPhases) ? [] : BauaktePhaseKeys.Drying;
}

/// <summary>
/// Automatische Statuswechsel der Bauakte, jede Regel einzeln. Vorgabe: an für alle eindeutig sicheren Regeln. Regeln zu
/// Angeboten, Auftragsbestätigungen und Rechnungen wirken nur mit dem Modul Lexware Office.
/// </summary>
public sealed record AutoPhaseSettings
{
    /// <summary>Angebot gesendet oder zugeordnet: Anfrage wird „Angebot erstellt“.</summary>
    public bool QuoteSent { get; init; } = true;

    /// <summary>Angebot angenommen oder Auftragsbestätigung erstellt bzw. zugeordnet: „Beauftragt“.</summary>
    public bool Ordered { get; init; } = true;

    /// <summary>Angebot abgelehnt (kein anderes offen oder angenommen): „Angebot abgelehnt“.</summary>
    public bool QuoteDeclined { get; init; } = true;

    /// <summary>Erster Einsatz eingeplant: „Beauftragt“ wird „Geplant“.</summary>
    public bool Scheduled { get; init; } = true;

    /// <summary>Erster Einsatz eingeplant: auch eine Anfrage bzw. „Angebot erstellt“ wird „Geplant“.</summary>
    public bool ScheduledFromInquiry { get; init; }

    /// <summary>Erster Einsatztag erreicht oder Bautagebuch geschrieben: „In Ausführung“.</summary>
    public bool Started { get; init; } = true;

    /// <summary>Erstes Foto oder Erstbegehung vor Ort: „In Ausführung“ (nicht eindeutig, daher zunächst aus).</summary>
    public bool SiteActivity { get; init; }

    /// <summary>Alle Räume eingebracht: „Trocknung“.</summary>
    public bool ScreedPlaced { get; init; } = true;

    /// <summary>CM-Messung belegreif oder alle Räume belegreif: „Belegreif“.</summary>
    public bool ReadyForCovering { get; init; } = true;

    /// <summary>Abnahme unterschrieben: „Abgenommen“.</summary>
    public bool Accepted { get; init; } = true;

    /// <summary>Schlussrechnung erstellt bzw. zugeordnet: „Abgerechnet“.</summary>
    public bool Invoiced { get; init; } = true;

    /// <summary>Alle Rechnungen bezahlt: „Zur Abschlussprüfung“.</summary>
    public bool Paid { get; init; } = true;

    /// <summary>Regel nach Schlüssel (wie <c>BauakteAutoRules.Key</c>) eingeschaltet?</summary>
    public bool IsOn(string key) => key switch
    {
        "quoteSent" => QuoteSent,
        "ordered" => Ordered,
        "quoteDeclined" => QuoteDeclined,
        "scheduled" => Scheduled,
        "started" => Started,
        "siteActivity" => SiteActivity,
        "screedPlaced" => ScreedPlaced,
        "readyForCovering" => ReadyForCovering,
        "accepted" => Accepted,
        "invoiced" => Invoiced,
        "paid" => Paid,
        _ => false,
    };

    /// <summary>Ausgangswerte aus der früheren Einstellung „Geplant → In Ausführung“.</summary>
    public static AutoPhaseSettings FromLegacy(AutoStartTrigger autoStart) => new()
    {
        Started = autoStart is AutoStartTrigger.Both or AutoStartTrigger.FirstAssignmentDay,
        SiteActivity = autoStart == AutoStartTrigger.FirstSiteActivity,
    };
}

/// <summary>
/// Materialstamm neben Lexware Office: Ist Lexware Office mit Artikelabgleich oder Verkauf aktiv, sind „Artikel und
/// Leistungen“ der Katalog und der Eintrag „Materialstamm“ ist in Web, Apps und Desktop ausgeblendet (Daten bleiben).
/// </summary>
/// <summary>
/// Planung: Standard-Tagesarbeitszeit (Vorgabe 06:30 bis 15:00 Uhr). Beim Einplanen in Cockpit, Kolonnenplanung und Apps wird sie
/// gesetzt, sofern nichts anderes angegeben ist. Die Pausen richten sich nach dem gesetzlichen Minimum (§ 4 ArbZG).
/// </summary>
public sealed record PlanningSettings
{
    public static readonly TimeOnly DefaultStart = new(6, 30);
    public static readonly TimeOnly DefaultEnd = new(15, 0);

    public TimeOnly DayStart { get; init; } = DefaultStart;
    public TimeOnly DayEnd { get; init; } = DefaultEnd;

    /// <summary>Pausenregel: derzeit nur „law“ (gesetzliches Minimum nach § 4 ArbZG).</summary>
    public string BreakRule { get; init; } = "law";

    public PlanningSettings Normalize()
    {
        var start = new TimeOnly(DayStart.Hour, DayStart.Minute - (DayStart.Minute % 5));
        var end = new TimeOnly(DayEnd.Hour, DayEnd.Minute - (DayEnd.Minute % 5));
        return end <= start ? this with { DayStart = DefaultStart, DayEnd = DefaultEnd, BreakRule = "law" } : this with { DayStart = start, DayEnd = end, BreakRule = "law" };
    }
}

/// <summary>Kalender der Installation.</summary>
public sealed record CalendarSettings
{
    /// <summary>
    /// Einladungen und Zusagen verwenden: Teilnehmer erhalten eine Einladung, antworten mit Zusage, Vielleicht oder Absage, und externe
    /// Teilnehmer können per E-Mail eingeladen werden. Standard aus: Teilnehmer sind dann zugeordnete Personen, die den Termin in ihrem
    /// Kalender sehen, ohne Antwortstatus und ohne Einladungs-E-Mails. Gespeicherte Antworten bleiben erhalten.
    /// </summary>
    public bool InvitationsEnabled { get; init; }
}

public sealed record MaterialSettings
{
    /// <summary>Materialstamm trotz Lexware Office in der Navigation zeigen.</summary>
    public bool ShowMaterialMasterWithLexware { get; init; }

    /// <summary>
    /// Material ausschließlich aus Lexware Office: Bestellpositionen kommen nur aus den abgeglichenen Artikeln
    /// („Artikel und Leistungen“), der Materialstamm ist in Bestellungen ausgeblendet. Wirkt nur mit Lexware Office und Artikelabgleich.
    /// </summary>
    public bool OrdersFromLexwareOnly { get; init; }

    /// <summary>Mit <see cref="OrdersFromLexwareOnly"/>: zusätzlich freie Positionen (ohne Artikel) erlauben.</summary>
    public bool AllowFreeOrderLines { get; init; }

    /// <summary>Frühere Lageradresse (bis 1.0.81); wird beim Lesen nach <see cref="SystemSettings.Warehouse"/> übernommen und nicht mehr gespeichert.</summary>
    public string? WarehouseName { get; init; }

    public string? WarehouseStreet { get; init; }
    public string? WarehousePostalCode { get; init; }
    public string? WarehouseCity { get; init; }

    /// <summary>Materialstamm ausblenden? (Lexware Office an und Artikelabgleich oder Verkauf an, nicht wieder eingeblendet.)</summary>
    public bool HideMaterialMaster(ModuleSettings modules) =>
        (!ShowMaterialMasterWithLexware && modules.Lexware && (modules.LexwareArticles || modules.Sales)) || LexwareOnly(modules);

    /// <summary>Wirkt „Material ausschließlich aus Lexware Office“? (Schalter an, Lexware Office und Artikelabgleich eingeschaltet.)</summary>
    public bool LexwareOnly(ModuleSettings modules) => OrdersFromLexwareOnly && modules.Lexware && modules.LexwareArticles;
}

/// <summary>
/// Lager (Hauptlager) des Betriebs. Es kann an einem anderen Ort liegen als der Firmensitz: Der Firmensitz bleibt für Briefkopf, Fußzeile und
/// Rechtliches, das Lager gilt für Abholung und Kommissionierung, „Lieferung ins Lager“ und als Ausgangspunkt auf den Karten. Standard: wie
/// Firmensitz (<see cref="UseCompanyAddress"/>), damit bestehende Installationen unverändert arbeiten.
/// </summary>
public sealed record WarehouseSettings
{
    /// <summary>Anschrift wie Firmensitz (Firmendaten). Aus: eigene Anschrift unten.</summary>
    public bool UseCompanyAddress { get; init; } = true;

    /// <summary>Bezeichnung, z. B. „Lager“ oder „Betriebshof“ (leer: „Lager“).</summary>
    public string? Name { get; init; }

    public string? Street { get; init; }
    public string? PostalCode { get; init; }
    public string? City { get; init; }
    public string? Phone { get; init; }

    /// <summary>Ansprechpartner im Lager (Name).</summary>
    public string? ContactName { get; init; }

    /// <summary>Öffnungs- und Ladezeiten als Text, z. B. „Mo bis Fr 6:30 bis 16:00 Uhr“.</summary>
    public string? Hours { get; init; }

    /// <summary>Standort (WGS 84) der wirksamen Lageranschrift, ermittelt wie bei Baustellen oder von Hand.</summary>
    public double? Latitude { get; init; }

    public double? Longitude { get; init; }

    public WarehouseSettings Normalize()
    {
        var located = Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180 && !(Latitude == 0 && Longitude == 0);
        return this with
        {
            Name = SystemSettings.Text(Name, 100),
            Street = SystemSettings.Text(Street, 200),
            PostalCode = SystemSettings.Text(PostalCode, 10),
            City = SystemSettings.Text(City, 100),
            Phone = SystemSettings.Text(Phone, 50),
            ContactName = SystemSettings.Text(ContactName, 100),
            Hours = SystemSettings.Text(Hours, 200),
            Latitude = located ? Math.Round(Latitude!.Value, 6) : null,
            Longitude = located ? Math.Round(Longitude!.Value, 6) : null,
        };
    }

    /// <summary>
    /// Übernahme der früheren Lageradresse aus <see cref="MaterialSettings"/>: Ist dort eine Straße oder ein Ort hinterlegt und das Lager selbst
    /// noch nicht gepflegt, gilt sie als eigene Lageranschrift; eine dort gepflegte Bezeichnung bleibt erhalten.
    /// </summary>
    internal static WarehouseSettings Upgrade(WarehouseSettings? warehouse, MaterialSettings? materials)
    {
        var current = warehouse ?? new();
        if (materials is null)
        {
            return current;
        }

        var pristine = current.UseCompanyAddress && current.Name is null && current.Street is null && current.City is null && current.PostalCode is null;
        if (!pristine)
        {
            return current;
        }

        var legacyAddress = !string.IsNullOrWhiteSpace(materials.WarehouseStreet) || !string.IsNullOrWhiteSpace(materials.WarehouseCity);
        return current with
        {
            Name = string.IsNullOrWhiteSpace(materials.WarehouseName) ? null : materials.WarehouseName,
            UseCompanyAddress = !legacyAddress,
            Street = legacyAddress ? materials.WarehouseStreet : null,
            PostalCode = legacyAddress ? materials.WarehousePostalCode : null,
            City = legacyAddress ? materials.WarehouseCity : null,
        };
    }
}

/// <summary>Wann eine geplante Bauakte automatisch „In Ausführung“ wird.</summary>
public enum AutoStartTrigger
{
    /// <summary>Nur von Hand.</summary>
    Manual,

    /// <summary>Am ersten Tag mit einem geplanten Einsatz.</summary>
    FirstAssignmentDay,

    /// <summary>Bei der ersten Aktivität vor Ort (Foto, Bautagebuch, Erstbegehung).</summary>
    FirstSiteActivity,

    /// <summary>Was zuerst eintritt.</summary>
    Both,
}

/// <summary>
/// Speicherschonende Ablage (docs/speicher.md): Fotos als JPEG (mozjpeg, Trellis-Quantisierung) mit begrenzter langer Kante,
/// EXIF-Ausrichtung angewendet, Aufnahmedaten und GPS bleiben erhalten; PDFs verlustfrei verdichtet. Gilt für Web und Apps.
/// </summary>
public sealed record MediaSettings
{
    /// <summary>JPEG-Qualität für Fotos (60–95). 82 ist am Bildschirm und im Ausdruck nicht vom Original zu unterscheiden.</summary>
    public int PhotoQuality { get; init; } = 82;

    /// <summary>Längste Kante gespeicherter Fotos in Pixeln (2048–8192); größere Fotos werden verkleinert.</summary>
    public int PhotoMaxEdge { get; init; } = 4096;

    /// <summary>Fotos unverändert speichern (keine Verkleinerung, keine Neukodierung).</summary>
    public bool KeepOriginalPhotos { get; init; }

    /// <summary>PDFs verlustfrei verdichten (Streams komprimieren, Unbenutztes entfernen; signierte PDFs bleiben unverändert).</summary>
    public bool OptimizePdfs { get; init; } = true;

    public MediaSettings Normalize() => this with { PhotoQuality = Math.Clamp(PhotoQuality, 60, 95), PhotoMaxEdge = Math.Clamp(PhotoMaxEdge, 2048, 8192) };
}

/// <summary>
/// Abschaltbare Module (Einstellungen › Module, Katalog in <see cref="AppModules"/>). Daten bleiben beim Abschalten erhalten;
/// die Endpunkte eines abgeschalteten Moduls antworten mit 409 <c>MODULE_DISABLED</c>, Clients blenden es aus.
/// Fehlende Werte (ältere Einstellungen) gelten als eingeschaltet.
/// </summary>
public sealed record ModuleSettings
{
    /// <summary>Anrufe und Anfragen.</summary>
    public bool Calls { get; init; } = true;

    /// <summary>Disposition und Kolonnenplanung (Cockpit, Kolonnenplanung, Kalender, Arbeitsplan, Kolonnen).</summary>
    public bool Planning { get; init; } = true;

    /// <summary>Kalender (gemeinsame und persönliche Kalender, Ebenen, Import und Abgleich). Vorgabe an.</summary>
    public bool Calendar { get; init; } = true;

    /// <summary>Maschinen und Fahrzeuge (Stammdaten der Geräte; setzt die Planung voraus).</summary>
    public bool Machines { get; init; } = true;

    /// <summary>Baustellenkarte.</summary>
    public bool Map { get; init; } = true;

    /// <summary>Material und Lieferanten.</summary>
    public bool Materials { get; init; } = true;

    /// <summary>Bestellungen (setzt Material voraus).</summary>
    public bool Orders { get; init; } = true;

    /// <summary>Personal (Mitarbeiter, Qualifikationen, Fristen).</summary>
    public bool Staff { get; init; } = true;

    /// <summary>Urlaub und Abwesenheit (setzt Personal voraus).</summary>
    public bool Absence { get; init; } = true;

    /// <summary>
    /// Erstbegehung und Prüfprotokolle (Modul „Erstbegehung“). Ab Werk aus: Nicht gespeichert (neue Installationen und solche, die den
    /// Schalter nie gespeichert haben) gilt die Vorgabe des Serverschalters <see cref="PhaseAvailabilityOptions.InitialInspection"/>
    /// (ab Werk aus); wirksam setzt sie <see cref="PhaseAvailabilityOptions.Apply"/>. Ein gespeicherter Schalter bleibt unverändert.
    /// </summary>
    public bool? Inspections { get; init; }

    /// <summary>Bautagebuch.</summary>
    public bool Diary { get; init; } = true;

    /// <summary>Abnahmen (Abnahmeprotokoll, Kundenfreigabe).</summary>
    public bool Acceptance { get; init; } = true;

    /// <summary>Aufgaben.</summary>
    public bool Tasks { get; init; } = true;

    /// <summary>Mängel.</summary>
    public bool Defects { get; init; } = true;

    /// <summary>Dokumentfreigaben.</summary>
    public bool Approvals { get; init; } = true;

    /// <summary>Aktenarchiv (abgeschlossene Bauakten als Archivakte).</summary>
    public bool Dossiers { get; init; } = true;

    /// <summary>Helpdesk (Supporttickets an die IT).</summary>
    public bool Helpdesk { get; init; } = true;

    /// <summary>Feedback (Fehlermeldungen und Funktionswünsche).</summary>
    public bool Feedback { get; init; } = true;

    /// <summary>Tankbelege (setzt Maschinen und Fahrzeuge voraus).</summary>
    public bool Fuel { get; init; } = true;

    /// <summary>Lexware Office (Kundenverknüpfung, Belegliste, Belegstatus). Anders als die übrigen Module zunächst aus.</summary>
    public bool Lexware { get; init; }

    /// <summary>Lexware Office: Artikelabgleich (setzt Lexware Office voraus). Zunächst aus.</summary>
    public bool LexwareArticles { get; init; }

    /// <summary>Angebote (Beta): Angebote vorbereiten und als Entwurf an Lexware Office senden (setzt Lexware Office voraus). Zunächst aus.</summary>
    public bool Quotations { get; init; }

    /// <summary>Verkauf (setzt Lexware Office voraus) und seine Untermodule. Zunächst aus.</summary>
    public bool Sales { get; init; }

    public bool SalesOrderConfirmations { get; init; }

    public bool SalesInvoices { get; init; }

    public bool SalesCreditNotes { get; init; }

    public bool SalesFinalize { get; init; }

    public bool SalesPayments { get; init; }

    /// <summary>Eingangsbelege aus Lexware Office (setzt Lexware Office voraus). Zunächst aus.</summary>
    public bool Purchases { get; init; }

    /// <summary>Eingangsbelege hochladen (setzt Eingangsbelege voraus). Vorgabe an, damit bisherige Nutzer es behalten.</summary>
    public bool PurchasesUpload { get; init; } = true;

    /// <summary>Lexware Office: Status der Bauakte automatisch aus Angebots- und Rechnungsstatus (setzt Lexware Office voraus). Zunächst aus.</summary>
    public bool LexwareStatus { get; init; }

    /// <summary>Subunternehmerportal: Zugänge für Subunternehmer mit Freigabe je Bauakte (Web und Apps). Zunächst aus.</summary>
    public bool Subcontractors { get; init; }

    /// <summary>Kundenportal mit Anmeldung: Zugänge für Kunden mit Freigabe je Bauakte. Zunächst aus.</summary>
    public bool CustomerPortal { get; init; }

    /// <summary>Stundenzettel (setzt Personal voraus). Zunächst aus.</summary>
    public bool Timesheets { get; init; }

    /// <summary>Bestätigungen per E-Mail: Kunden bestätigen Dokumente über einen persönlichen Link (einfache elektronische Signatur). Zunächst aus.</summary>
    public bool Confirmations { get; init; }

    /// <summary>Digitales Aufmaß.</summary>
    public bool Measurements { get; init; } = true;

    /// <summary>Digitale Baupläne.</summary>
    public bool Plans { get; init; } = true;

    /// <summary>Kundenmailings und gemeinsamer Postausgang.</summary>
    public bool Mailings { get; init; } = true;

    /// <summary>Automatisierungen (Regeln sind einzeln einzuschalten).</summary>
    public bool Automations { get; init; } = true;

    /// <summary>
    /// Status „Trocknung“ und „Belegreif“ (Modul „Trocknung und Belegreife“). Nicht gespeichert (ältere Installationen): Vorgabe des
    /// Serverschalters <see cref="PhaseAvailabilityOptions.DryingPhases"/> (ab Werk aus); wirksam setzt sie
    /// <see cref="PhaseAvailabilityOptions.Apply"/>.
    /// </summary>
    public bool? DryingPhases { get; init; }

    /// <summary>Eingeschaltet? Kernmodule und unbekannte Schlüssel gelten als eingeschaltet.</summary>
    public bool IsEnabled(string key) => key switch
    {
        AppModules.Calls => Calls,
        AppModules.Planning => Planning,
        AppModules.Calendar => Calendar,
        AppModules.Machines => Machines,
        AppModules.Map => Map,
        AppModules.Materials => Materials,
        AppModules.Orders => Orders,
        AppModules.Staff => Staff,
        AppModules.Absence => Absence,
        AppModules.Inspections => Inspections == true,
        AppModules.Diary => Diary,
        AppModules.Acceptance => Acceptance,
        AppModules.Tasks => Tasks,
        AppModules.Defects => Defects,
        AppModules.Approvals => Approvals,
        AppModules.Dossiers => Dossiers,
        AppModules.Helpdesk => Helpdesk,
        AppModules.Feedback => Feedback,
        AppModules.Fuel => Fuel,
        AppModules.Lexware => Lexware,
        AppModules.LexwareArticles => LexwareArticles,
        AppModules.Quotations => Quotations,
        AppModules.Sales => Sales,
        AppModules.SalesOrderConfirmations => SalesOrderConfirmations,
        AppModules.SalesInvoices => SalesInvoices,
        AppModules.SalesCreditNotes => SalesCreditNotes,
        AppModules.SalesFinalize => SalesFinalize,
        AppModules.SalesPayments => SalesPayments,
        AppModules.Purchases => Purchases,
        // Untermodul: wirkt nur mit „Eingangsbelege“; der eigene Schalter bleibt dabei gespeichert (Vorgabe an).
        AppModules.PurchasesUpload => Purchases && PurchasesUpload,
        AppModules.LexwareStatus => LexwareStatus,
        AppModules.Subcontractors => Subcontractors,
        AppModules.CustomerPortal => CustomerPortal,
        AppModules.Timesheets => Timesheets,
        AppModules.Confirmations => Confirmations,
        AppModules.Measurements => Measurements,
        AppModules.Plans => Plans,
        AppModules.Mailings => Mailings,
        AppModules.Automations => Automations,
        AppModules.DryingPhases => DryingPhases == true,
        _ => true,
    };

    /// <summary>Einen Schalter setzen (unbekannte Schlüssel und Kernmodule bleiben unverändert).</summary>
    public ModuleSettings With(string key, bool on) => key switch
    {
        AppModules.Calls => this with { Calls = on },
        AppModules.Planning => this with { Planning = on },
        AppModules.Calendar => this with { Calendar = on },
        AppModules.Machines => this with { Machines = on },
        AppModules.Map => this with { Map = on },
        AppModules.Materials => this with { Materials = on },
        AppModules.Orders => this with { Orders = on },
        AppModules.Staff => this with { Staff = on },
        AppModules.Absence => this with { Absence = on },
        AppModules.Inspections => this with { Inspections = on },
        AppModules.Diary => this with { Diary = on },
        AppModules.Acceptance => this with { Acceptance = on },
        AppModules.Tasks => this with { Tasks = on },
        AppModules.Defects => this with { Defects = on },
        AppModules.Approvals => this with { Approvals = on },
        AppModules.Dossiers => this with { Dossiers = on },
        AppModules.Helpdesk => this with { Helpdesk = on },
        AppModules.Feedback => this with { Feedback = on },
        AppModules.Fuel => this with { Fuel = on },
        AppModules.Lexware => this with { Lexware = on },
        AppModules.LexwareArticles => this with { LexwareArticles = on },
        AppModules.Quotations => this with { Quotations = on },
        AppModules.Sales => this with { Sales = on },
        AppModules.SalesOrderConfirmations => this with { SalesOrderConfirmations = on },
        AppModules.SalesInvoices => this with { SalesInvoices = on },
        AppModules.SalesCreditNotes => this with { SalesCreditNotes = on },
        AppModules.SalesFinalize => this with { SalesFinalize = on },
        AppModules.SalesPayments => this with { SalesPayments = on },
        AppModules.Purchases => this with { Purchases = on },
        AppModules.PurchasesUpload => this with { PurchasesUpload = on },
        AppModules.LexwareStatus => this with { LexwareStatus = on },
        AppModules.Subcontractors => this with { Subcontractors = on },
        AppModules.CustomerPortal => this with { CustomerPortal = on },
        AppModules.Timesheets => this with { Timesheets = on },
        AppModules.Confirmations => this with { Confirmations = on },
        AppModules.Measurements => this with { Measurements = on },
        AppModules.Plans => this with { Plans = on },
        AppModules.Mailings => this with { Mailings = on },
        AppModules.Automations => this with { Automations = on },
        AppModules.DryingPhases => this with { DryingPhases = on },
        _ => this,
    };

    /// <summary>
    /// Wirksamer Stand: Auf diesem Server nicht verfügbare Module (<see cref="ModuleAvailabilityOptions"/>) gelten als aus.
    /// Gespeichert bleibt der eigene Schalter, damit das Modul nach dem Freischalten wieder so ist wie vorher.
    /// </summary>
    public ModuleSettings Effective(IEnumerable<string> unavailable)
    {
        var result = this;
        foreach (var key in unavailable)
        {
            result = result.With(key, false);
        }

        return result;
    }

    /// <summary>
    /// Untermodul „Eingangsbelege: Hochladen“ beim Speichern: Solange „Eingangsbelege“ aus ist, bleibt sein gespeicherter Schalter
    /// (Oberflächen melden ihn dann als aus); wird „Eingangsbelege“ eingeschaltet, ist Hochladen wie bisher an, sofern nicht
    /// ausdrücklich anders gewählt (<paramref name="explicitUpload"/>).
    /// </summary>
    public ModuleSettings WithSubModuleDefaults(ModuleSettings stored, bool explicitUpload = false)
    {
        if (!Purchases)
        {
            return this with { PurchasesUpload = stored.PurchasesUpload };
        }

        return !stored.Purchases && !explicitUpload ? this with { PurchasesUpload = true } : this;
    }

    /// <summary>Gespeicherte Schalter nicht verfügbarer Module aus <paramref name="stored"/> übernehmen (beim Speichern).</summary>
    public ModuleSettings KeepUnavailable(ModuleSettings stored, IEnumerable<string> unavailable)
    {
        var result = this;
        foreach (var key in unavailable)
        {
            result = result.With(key, stored.IsEnabled(key));
        }

        return result;
    }

    /// <summary>Abhängigkeiten durchsetzen: Ist eine Voraussetzung aus, ist auch das abhängige Modul aus (z. B. Urlaub ohne Personal).</summary>
    public ModuleSettings Normalize()
    {
        var result = this;
        bool changed;
        do
        {
            changed = false;
            foreach (var module in AppModules.Switchable)
            {
                if (result.IsEnabled(module.Key) && module.Requires.Any(r => !result.IsEnabled(r)))
                {
                    result = result.With(module.Key, false);
                    changed = true;
                }
            }
        }
        while (changed);

        return result;
    }
}

public sealed record ApprovalSettings
{
    /// <summary>Vorgeschlagene Frist in Tagen (0 = keine).</summary>
    public int DefaultDueDays { get; init; } = 5;

    /// <summary>Vorgeschlagene Rolle für Freigaben.</summary>
    public Guid? DefaultRoleId { get; init; }

    /// <summary>Kommentar auch beim Freigeben verlangen.</summary>
    public bool RequireCommentOnApprove { get; init; }

    public ApprovalSettings Normalize() => this with { DefaultDueDays = Math.Clamp(DefaultDueDays, 0, 90) };
}

/// <summary>Benachrichtigungen per E-Mail (wirksam, sobald ein E-Mail-Konto eingerichtet ist).</summary>
public sealed record NotificationSettings
{
    public bool ApprovalRequested { get; init; } = true;
    public bool ApprovalDecided { get; init; } = true;
    public bool HelpdeskUpdates { get; init; } = true;
    public bool NewUserLetterByEmail { get; init; }
}

/// <summary>Überwachung von Archivserver und Backup-Zielen (Einstellungen › Benachrichtigungen).</summary>
public sealed record MonitoringSettings
{
    public const int DefaultOutageGraceMinutes = 3;

    /// <summary>
    /// Ein Ausfall von Archivserver bzw. Backup-Ziel wird erst gemeldet (Benachrichtigung, Banner, Warnstatus), wenn der Server
    /// ununterbrochen mindestens so viele Minuten nicht erreichbar ist (0 = sofort, höchstens 60). Kurze Aussetzer bleiben still.
    /// </summary>
    public int OutageGraceMinutes { get; init; } = DefaultOutageGraceMinutes;

    public MonitoringSettings Normalize() => this with { OutageGraceMinutes = Math.Clamp(OutageGraceMinutes, 0, 60) };
}

public sealed record AppearanceSettings
{
    /// <summary>
    /// Farbschema als Vorgabe für neue Benutzer (Web). „system“ (ab Werk) = Quartz hell oder dunkel nach dem Betriebssystem,
    /// „system-horizon“ = Horizon hell oder dunkel, sonst eine Theme-ID (z. B. „sap_fiori_3“, „sap_horizon“).
    /// </summary>
    public string DefaultTheme { get; init; } = "system";
    public string Density { get; init; } = "compact";
    public bool ShowCompanyLogo { get; init; } = true;

    public AppearanceSettings Normalize() => this with
    {
        DefaultTheme = SystemSettings.Text(DefaultTheme, 40) ?? "system",
        Density = Density is "cozy" ? "cozy" : "compact",
    };
}

/// <summary>Gestaltung der PDF-Ausdrucke (Bauakte, Planung, Benutzerbrief).</summary>
public sealed record PdfSettings
{
    public bool ShowCompanyLogo { get; init; } = true;
    /// <summary>Kleiner Texthinweis „Erstellt mit EstrichONE“ in der Fußzeile (kein Logo), nur auf Wunsch.</summary>
    public bool ShowEstrichOneLogo { get; init; }
    public string AccentColor { get; init; } = "#1F4E79";
    public string? FooterText { get; init; }
    public int PhotosPerRow { get; init; } = 2;

    /// <summary>Absenderzeile über der Anschrift in Briefen und Bestellungen (Rücksendeangabe).</summary>
    public bool ShowSenderLine { get; init; } = true;

    /// <summary>Strichcode mit Bauvorhaben- oder Bestellnummer auf Formularen (Code 128, zum Scannen im Lager und im Büro).</summary>
    public bool ShowBarcodes { get; init; } = true;

    /// <summary>Faxnummer für die Spalte „Kontakt“ der Fußzeile.</summary>
    public string? Fax { get; init; }

    /// <summary>Umsatzsteuer-Identifikationsnummer (Spalte „Steuerdaten“; ohne Steuerdaten entfällt die Spalte).</summary>
    public string? VatId { get; init; }

    public string? TaxNumber { get; init; }

    /// <summary>Bankverbindung (Spalte „Bankverbindung“; ohne Angaben entfällt die Spalte).</summary>
    public string? BankName { get; init; }

    public string? Iban { get; init; }

    public string? Bic { get; init; }

    /// <summary>Registergericht, z. B. „Amtsgericht Musterstadt“ (E-Mail-Signatur, Pflichtangaben).</summary>
    public string? RegisterCourt { get; init; }

    /// <summary>Registernummer, z. B. „HRB 12345“.</summary>
    public string? RegisterNumber { get; init; }

    /// <summary>Geschäftsführung (Namen, kommagetrennt).</summary>
    public string? ManagingDirectors { get; init; }

    public PdfSettings Normalize() => this with
    {
        RegisterCourt = SystemSettings.Text(RegisterCourt, 100),
        RegisterNumber = SystemSettings.Text(RegisterNumber, 50),
        ManagingDirectors = SystemSettings.Text(ManagingDirectors, 200),
        AccentColor = AccentColor is { Length: 7 } c && c[0] == '#' && c[1..].All(Uri.IsHexDigit) ? c.ToUpperInvariant() : "#1F4E79",
        FooterText = SystemSettings.Text(FooterText, 200),
        PhotosPerRow = Math.Clamp(PhotosPerRow, 1, 3),
        Fax = SystemSettings.Text(Fax, 50),
        VatId = SystemSettings.Text(VatId, 30),
        TaxNumber = SystemSettings.Text(TaxNumber, 30),
        BankName = SystemSettings.Text(BankName, 100),
        Iban = SystemSettings.Text(Iban, 42),
        Bic = SystemSettings.Text(Bic, 11),
    };
}

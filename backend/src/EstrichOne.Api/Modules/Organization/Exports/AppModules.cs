namespace EstrichOne.Api.Modules.Organization.Exports;

/// <summary>Ein Modul der Suite (Einstellungen › Module).</summary>
/// <param name="Key">Schlüssel, gleich dem Feld in <see cref="ModuleSettings"/> (camelCase).</param>
/// <param name="Area">Bereich für die Gruppierung: office, planning, material, hr, site, service, core.</param>
/// <param name="Requires">Module, die eingeschaltet sein müssen (z. B. Urlaub braucht Personal).</param>
/// <param name="Core">Kernmodul: immer eingeschaltet, nicht abschaltbar.</param>
/// <param name="NotificationEvents">Benachrichtigungen des Moduls; sie entfallen, solange das Modul aus ist.</param>
public sealed record AppModuleInfo(
    string Key,
    string Area,
    string Title,
    string Description,
    IReadOnlyList<string> Requires,
    bool Core = false,
    IReadOnlyList<string>? NotificationEvents = null);

/// <summary>
/// Katalog der Module. Abschaltbare Module haben einen Schalter in <see cref="ModuleSettings"/>; Kernmodule (Bauakten,
/// Kunden und Kontakte, Benutzer und Rechte, Einstellungen, Sicherung) bleiben immer an. Der Chat hat eigene Einstellungen
/// (Chat › Verwaltung) und ist deshalb nicht Teil dieses Katalogs.
/// </summary>
public static class AppModules
{
    public const string Calls = "calls";
    public const string Planning = "planning";

    /// <summary>Kalender: gemeinsame und persönliche Kalender, Einladungen, Baustellenplanung als Ebene, einmaliger Import und Abonnement (iCal).</summary>
    public const string Calendar = "calendar";
    public const string Machines = "machines";
    public const string Map = "map";
    public const string Materials = "materials";
    public const string Orders = "orders";
    public const string Staff = "staff";
    public const string Absence = "absence";

    /// <summary>Stundenzettel je Mitarbeiter und Monat (wie die bisherige Excel), Akkordpflege, PDF für den Steuerberater.</summary>
    public const string Timesheets = "timesheets";
    public const string Inspections = "inspections";

    /// <summary>
    /// Status „Trocknung“ und „Belegreif“ der Bauakte. Ab Werk aus (Vorgabe aus dem Serverschalter
    /// <see cref="PhaseAvailabilityOptions.DryingPhases"/>, solange nichts gespeichert ist).
    /// </summary>
    public const string DryingPhases = "dryingPhases";
    public const string Diary = "diary";
    public const string Acceptance = "acceptance";
    public const string Tasks = "tasks";
    public const string Defects = "defects";
    public const string Approvals = "approvals";
    public const string Dossiers = "dossiers";
    public const string Helpdesk = "helpdesk";
    public const string Feedback = "feedback";
    public const string Fuel = "fuel";
    public const string Lexware = "lexware";
    public const string LexwareArticles = "lexwareArticles";
    public const string Quotations = "quotations";
    public const string Sales = "sales";
    public const string SalesOrderConfirmations = "salesOrderConfirmations";
    public const string SalesInvoices = "salesInvoices";
    public const string SalesCreditNotes = "salesCreditNotes";
    public const string SalesFinalize = "salesFinalize";
    public const string SalesPayments = "salesPayments";
    public const string Purchases = "purchases";

    /// <summary>Subunternehmerportal (eigene Zugänge für Subunternehmer, Freigabe je Bauakte).</summary>
    public const string Subcontractors = "subcontractors";

    /// <summary>Kundenportal mit Anmeldung (eigene Zugänge für Kunden, Freigabe je Bauakte).</summary>
    public const string CustomerPortal = "customerPortal";

    /// <summary>Bestätigungen per E-Mail: Kunden bestätigen Dokumente der Bauakte über einen persönlichen Link (einfache elektronische Signatur).</summary>
    public const string Confirmations = "confirmations";

    /// <summary>Digitales Aufmaß mit Normenverzeichnis.</summary>
    public const string Measurements = "measurements";

    /// <summary>Digitale Baupläne: Messen und Markieren in Dokumenten der Bauakte.</summary>
    public const string Plans = "plans";

    /// <summary>Kundenmailings: Rundschreiben, Vorlagen, Einwilligungen und gemeinsamer Postausgang.</summary>
    public const string Mailings = "mailings";

    /// <summary>Automatisierungen: eigene Regeln aus Auslöser, Bedingung und Aktion.</summary>
    public const string Automations = "automations";

    /// <summary>Eingangsbelege hochladen und an Lexware Office übergeben (Belegeingang); setzt „Eingangsbelege“ voraus.</summary>
    public const string PurchasesUpload = "purchasesUpload";
    /// <summary>
    /// Früheres Modul „Lexware Office: Status der Bauakte automatisch“. Seit den automatischen Statuswechseln (Einstellungen ›
    /// Bauakten) nicht mehr schaltbar; der Schlüssel bleibt für gespeicherte Einstellungen und ältere Clients erhalten.
    /// </summary>
    public const string LexwareStatus = "lexwareStatus";

    /// <summary>
    /// Module, die Belege in EstrichONE erstellen und an Lexware Office übergeben: Verkauf mit allen Belegarten, Festschreiben,
    /// Zahlungen und das Hochladen von Eingangsbelegen. Solange der Serverschalter
    /// <see cref="ModuleAvailabilityOptions.VoucherCreation"/> aus ist, gelten sie als aus, erscheinen nicht in den
    /// Einstellungen und lassen sich nicht einschalten. Gespeicherte Schalter und Daten bleiben erhalten.
    /// </summary>
    public static IReadOnlyList<string> VoucherCreation { get; } =
        [Sales, Quotations, SalesOrderConfirmations, SalesInvoices, SalesCreditNotes, SalesFinalize, SalesPayments, PurchasesUpload];

    /// <summary>Fehlercode beim Versuch, ein auf diesem Server nicht verfügbares Modul einzuschalten.</summary>
    public const string UnavailableCode = "MODULE_UNAVAILABLE";

    /// <summary>Fehlercode der Endpunkte abgeschalteter Module.</summary>
    public const string DisabledCode = "MODULE_DISABLED";

    /// <summary>Reihenfolge: Voraussetzungen vor den abhängigen Modulen.</summary>
    public static IReadOnlyList<AppModuleInfo> All { get; } =
    [
        new("bauakten", "core", "Bauakten", "Bauakten mit Fotos, Dokumenten, Notizen und Team. Kernmodul von EstrichONE.", [], Core: true),
        new("contacts", "core", "Kunden und Kontakte", "Kundenkartei, Ansprechpartner und Beteiligte der Bauakten.", [], Core: true),
        new("access", "core", "Benutzer und Rechte", "Konten, Rollen, Geräte und Protokoll.", [], Core: true),
        new("settings", "core", "Einstellungen", "Firmendaten, Stammdaten, Systemeinstellungen und Hinweise.", [], Core: true),
        new("backup", "core", "Sicherung", "Backup Center, Überwachung und Wiederherstellung.", [], Core: true),

        new(Calls, "office", "Anrufe und Anfragen", "Telefonnotizen und Anfragen erfassen, nachverfolgen und in Bauakten übernehmen; Webformulare mit Kundenportal.", [],
            NotificationEvents: ["inquiry.received"]),
        new(Mailings, "office", "Kundenmailings",
            "Alle E-Mails an Kunden an einer Stelle: Postausgang mit Versandstand, Rundschreiben an ausgewählte Kunden, Vorlagen und Einwilligungen. Benötigt ein eingerichtetes E-Mail-Konto.",
            []),
        new(Automations, "office", "Automatisierungen",
            "Eigene Regeln: Bei einem Ereignis oder zu einem Zeitpunkt entstehen Aufgaben, Benachrichtigungen, Statuswechsel oder E-Mails an Kunden. Ab Werk ist keine Regel aktiv.",
            [], NotificationEvents: ["automation.rule"]),
        new(Map, "office", "Baustellenkarte", "Alle Baustellen auf der Karte (Web und Apps).", []),

        new(Planning, "planning", "Disposition und Kolonnenplanung",
            "Cockpit, Kolonnenplanung, Kalender, Arbeitsplan, Kolonnen und „Wer fährt wohin“ inklusive Planfreigabe und Push.", [],
            NotificationEvents: ["planning.released", "planning.changed"]),
        new(Calendar, "planning", "Kalender",
            "Gemeinsame und persönliche Kalender in Web und Apps: Termine mit Teilnehmern, Erinnerungen und Wiederholung, Freigaben, Baustellenplanung und Abwesenheiten als einblendbare Ebenen, einmaliger Import aus anderen Kalendern (iCalendar) und Abo-Adressen für andere Kalender-Apps.",
            [], NotificationEvents: ["calendar.invitation", "calendar.reminder", "calendar.response"]),
        new(Machines, "planning", "Maschinen und Fahrzeuge", "Fahrzeuge, Pumpen und Maschinen pflegen und Einsätzen zuordnen.", [Planning]),
        new(Fuel, "office", "Tankbelege",
            "Tankbelege in den Apps fotografieren und erfassen, im Büro prüfen, private Auslagen erstatten und für die Buchhaltung exportieren.",
            [Machines]),
        new(Lexware, "office", "Lexware Office",
            "Kunden mit Lexware Office verknüpfen und Rechnungen und Angebote aus Lexware Office an Kunden und Bauakten anzeigen. Benötigt einen API-Schlüssel (Verwaltung › Integrationen).",
            []),
        new(LexwareArticles, "office", "Lexware Office: Artikel",
            "Artikel und Leistungen mit den Artikeln in Lexware Office abgleichen (Vorgabe: Übernahme aus Lexware Office), regelmäßig im Hintergrund und auf Knopfdruck.",
            [Lexware]),
        new(Sales, "office", "Verkauf",
            "Angebote, Auftragsbestätigungen, Rechnungen und Gutschriften in EstrichONE erfassen, passend zur Bauakte, und an Lexware Office senden. Lexware Office bleibt Buchhaltung, Nummernkreis und Belegarchiv. Die Belegarten schalten Sie einzeln zu.",
            [Lexware]),
        new(Quotations, "office", "Verkauf: Angebote",
            "Angebote erfassen und als Entwurf an Lexware Office senden (früher „Angebote (Beta)“).", [Sales]),
        new(SalesOrderConfirmations, "office", "Verkauf: Auftragsbestätigungen", "Auftragsbestätigungen erfassen, auch aus einem Angebot.", [Sales]),
        new(SalesInvoices, "office", "Verkauf: Rechnungen",
            "Rechnungen erfassen, auch als Abschlags- und Schlussrechnung aus dem Rechnungsplan der Bauakte.", [Sales]),
        new(SalesCreditNotes, "office", "Verkauf: Gutschriften", "Gutschriften zu Rechnungen erfassen.", [Sales]),
        new(SalesFinalize, "office", "Verkauf: Festschreiben aus EstrichONE",
            "Belege beim Senden in Lexware Office festschreiben (Nummer wird vergeben, danach nicht mehr änderbar). Zusätzlich ist das Recht „festschreiben“ der Belegart nötig. Ohne dieses Modul entstehen nur Entwürfe.",
            [Sales]),
        new(SalesPayments, "office", "Verkauf: Zahlungen und Mahnstufe", "Offenen Betrag, Zahlstatus und Mahnstufe der Rechnungen aus Lexware Office anzeigen.",
            [SalesInvoices]),
        new(Purchases, "office", "Eingangsbelege",
            "Eingangsrechnungen und Gutschriften von Lieferanten aus Lexware Office anzeigen und Bauakten zuordnen (Kosten der Bauakte).",
            [Lexware]),
        new(PurchasesUpload, "office", "Eingangsbelege: Hochladen",
            "Neue Belege hochladen (PDF, Foto, XRechnung, ZUGFeRD), die an Lexware Office weitergegeben werden.", [Purchases]),

        new(Materials, "material", "Material und Lieferanten", "Materialstamm, Lieferanten und Materialhinweise in Bauakten.", []),
        new(Orders, "material", "Bestellungen", "Materialbestellungen mit Bestell-PDF und Lieferstatus.", [Materials]),

        new(Staff, "hr", "Personal", "Mitarbeiter, Qualifikationen, Ausstattung, Unterlagen und Fristen.", []),
        new(Absence, "hr", "Urlaub und Abwesenheit", "Urlaubskonten, Anträge mit Genehmigung, Krankmeldungen, Betriebsferien und Teamkalender.", [Staff],
            NotificationEvents: ["absence.decided", "absence.requested", "absence.cancelled"]),
        new(Timesheets, "hr", "Stundenzettel",
            "Monatliche Stundenzettel je Mitarbeiter im Aufbau der bisherigen Excel: Zeiten, Baustellen, Akkord, Urlaub, Krankheit und Lohnarten. Ablauf Büro, Akkordpflege und Abschluss, PDF und Excel für den Steuerberater.",
            [Staff], NotificationEvents: ["timesheet.handed_over", "timesheet.returned"]),

        new(Inspections, "site", "Erstbegehung",
            "Erstbegehung mit Prüfpunkten, Messwerten, CM-Messungen und Protokoll-PDF, Hinweis „Erstbegehung offen“ im Kopf der Bauakte und Termine der Art „Erstbegehung“ in der Planung.",
            []),
        new(DryingPhases, "site", "Trocknung und Belegreife",
            "Status „Trocknung“ und „Belegreif“ im Ablauf der Bauakte. Ausgeschaltet folgt auf „In Ausführung“ direkt „Abgenommen“; Bauakten in diesen Status kommen auf „In Ausführung“, Messwerte bleiben erhalten.",
            []),
        new(Diary, "site", "Bautagebuch", "Tägliche Einträge zu Wetter, Arbeiten und Personal je Bauakte.", []),
        new(Acceptance, "site", "Abnahmen", "Abnahmeprotokoll mit Unterschrift vor Ort oder Freigabelink für Kunden.", [],
            NotificationEvents: ["acceptance.signed"]),
        new(Tasks, "site", "Aufgaben", "Aufgaben mit Zuständigkeit und Frist, auch zu Bauakten.", [], NotificationEvents: ["work.assigned"]),
        new(Defects, "site", "Mängel", "Mängel erfassen, zuweisen und beheben (mit Fotos).", [], NotificationEvents: ["work.assigned"]),
        new(Approvals, "site", "Dokumentfreigaben", "Dokumente zur Genehmigung vorlegen und freigeben.", [],
            NotificationEvents: ["approval.requested", "approval.decided"]),
        new(Subcontractors, "site", "Subunternehmerportal",
            "Eigene Zugänge für Subunternehmer im Web und in den Apps: nur freigegebene Baustellen mit Plänen, Dokumenten, Hinweisen und Terminen, Foto-Upload und Rückmeldungen. Freigabe je Bauakte mit Zeitraum.",
            [], NotificationEvents: ["subcontractor.feedback"]),
        new(CustomerPortal, "site", "Kundenportal mit Anmeldung",
            "Eigene Zugänge für Kunden: Stand der Baustelle, Termine, freigegebene Unterlagen und Fotos, Nachrichten, offene Freigaben und Anfragen auf einer Seite. Freigabe je Bauakte, Zugänge auf der Kundenseite.",
            [], NotificationEvents: ["customerportal.message"]),
        new(Confirmations, "site", "Bestätigungen per E-Mail",
            "Dokumente der Bauakte (z. B. Protokolle, Berichte, Auftragsbestätigungen) per E-Mail an Kunden oder Beteiligte senden und über einen persönlichen Link bestätigen oder ablehnen lassen. Nachweis als PDF in der Bauakte (einfache elektronische Signatur). Benötigt ein eingerichtetes E-Mail-Konto.",
            [], NotificationEvents: ["confirmation.decided"]),
        new(Measurements, "site", "Digitales Aufmaß",
            "Aufmaß je Bauakte mit Flächen, Aussparungen, Fugen, Dicken und Stückzahlen. Rechnet nach der gewählten Ausgabe der ATV DIN 18353, legt das Aufmaßblatt als PDF in der Bauakte ab und gibt Excel aus. Mit Normenverzeichnis.",
            []),
        new(Plans, "site", "Digitale Baupläne",
            "Baupläne der Bauakte im Web öffnen, Maßstab festlegen, Flächen und Strecken messen, Markierungen setzen und gemessene Flächen in das Aufmaß übernehmen. Das Dokument bleibt unverändert.",
            []),
        new(Dossiers, "site", "Aktenarchiv", "Abgeschlossene Bauakten als unveränderliche Archivakte ablegen und abrufen.", []),

        new(Helpdesk, "service", "Helpdesk", "Supporttickets an die IT mit Diagnose und Anhängen.", [], NotificationEvents: ["ticket.updated", "ticket.created", "ticket.assigned", "ticket.mentioned", "ticket.overdue"]),
        new(Feedback, "service", "Feedback", "Fehlermeldungen und Funktionswünsche aus Web und Apps.", [],
            NotificationEvents: ["feedback.submitted", "feedback.updated"]),
    ];

    /// <summary>Bereich als Text (wie in Einstellungen › Module der Weboberfläche).</summary>
    public static string AreaTitle(string area) => area switch
    {
        "office" => "Büro",
        "planning" => "Planung",
        "material" => "Material",
        "hr" => "Personal",
        "site" => "Baustelle und Dokumentation",
        "service" => "Kommunikation und Service",
        "core" => "Immer aktiv",
        _ => area,
    };

    public static AppModuleInfo? Find(string key) => All.FirstOrDefault(m => m.Key == key);

    /// <summary>Abschaltbare Module.</summary>
    public static IEnumerable<AppModuleInfo> Switchable => All.Where(m => !m.Core);

    /// <summary>Module, die <paramref name="key"/> voraussetzen (direkt).</summary>
    public static IEnumerable<AppModuleInfo> Dependents(string key) => All.Where(m => m.Requires.Contains(key));

    /// <summary>
    /// Darf eine Benachrichtigung verschickt werden? Gehört das Ereignis zu Modulen und sind alle davon aus, entfällt sie
    /// (z. B. „work.assigned“ erst, wenn Aufgaben und Mängel aus sind).
    /// </summary>
    public static bool AllowsNotification(this ModuleSettings modules, string? eventCode)
    {
        if (eventCode is null)
        {
            return true;
        }

        var owners = All.Where(m => m.NotificationEvents?.Contains(eventCode) == true).ToList();
        return owners.Count == 0 || owners.Any(m => modules.IsEnabled(m.Key));
    }

    /// <summary>
    /// Endpunkt bzw. Gruppe gehört zu einem Modul: Ist es abgeschaltet, antwortet die API mit 409 <c>MODULE_DISABLED</c>.
    /// Mehrere Schlüssel: Es genügt, wenn eines der Module an ist (z. B. Aufgaben oder Mängel). Mehrfach angewendet
    /// (Gruppe und Endpunkt) müssen alle Bedingungen erfüllt sein.
    /// </summary>
    public static TBuilder RequireModule<TBuilder>(this TBuilder builder, params string[] anyOf)
        where TBuilder : IEndpointConventionBuilder => builder.WithMetadata(new ModuleRequirement(anyOf));
}

/// <summary>
/// Serverschalter zu Modulen (Abschnitt <c>EstrichOne:Lexware</c>). <see cref="VoucherCreation"/> aus (Vorgabe): Angebote,
/// Rechnungen und Eingangsbelege entstehen in Lexware Office; EstrichONE verknüpft nur Belege mit Bauakten und leitet daraus
/// Status und Zahlstand ab.
/// </summary>
public sealed class ModuleAvailabilityOptions
{
    public const string SectionName = "EstrichOne:Lexware";

    /// <summary>Belege in EstrichONE erstellen und an Lexware Office übergeben (Module in <see cref="AppModules.VoucherCreation"/>).</summary>
    public bool VoucherCreation { get; set; }

    /// <summary>Auf diesem Server nicht verfügbare Module.</summary>
    public IReadOnlyCollection<string> Unavailable => VoucherCreation ? [] : AppModules.VoucherCreation;

    public bool IsAvailable(string key) => !Unavailable.Contains(key);
}

/// <summary>Metadaten für <see cref="AppModules.RequireModule{TBuilder}"/>.</summary>
public sealed record ModuleRequirement(IReadOnlyList<string> AnyOf);

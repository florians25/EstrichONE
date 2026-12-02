namespace EstrichOne.Api.Modules.Access.Exports;

/// <summary>
/// Rechtekatalog. Rechte sind feste Codes im Programm; Rollen bündeln sie frei konfigurierbar.
/// Neue Rechte hier eintragen – die Administratorrolle erhält sie beim nächsten <c>migrate</c> automatisch.
/// </summary>
public static class Permissions
{
    public const string BauaktenRead = "bauakten.read";
    public const string BauaktenReadAll = "bauakten.read_all";
    public const string BauaktenCreate = "bauakten.create";
    public const string BauaktenEdit = "bauakten.edit";
    public const string BauaktenEditAll = "bauakten.edit_all";
    public const string BauaktenDelete = "bauakten.delete";
    public const string BauaktenAssign = "bauakten.assign";
    public const string ContactsRead = "contacts.read";
    public const string ContactsEdit = "contacts.edit";
    public const string ContactsDelete = "contacts.delete";
    public const string ContactsAnonymize = "contacts.anonymize";
    public const string FilesUpload = "files.upload";
    public const string FilesDelete = "files.delete";
    public const string DocumentsApprove = "documents.approve";
    public const string NotesWrite = "notes.write";
    public const string DiaryWrite = "diary.write";
    public const string InspectionsWrite = "inspections.write";
    public const string WorkRead = "work.read";
    public const string WorkEdit = "work.edit";
    public const string PlanningRead = "planning.read";
    public const string PlanningManage = "planning.manage";
    public const string HrRead = "hr.read";
    public const string HrManage = "hr.manage";
    public const string AbsenceRequest = "absence.request";
    public const string AbsenceApprove = "absence.approve";
    public const string MaterialsRead = "materials.read";
    public const string MaterialsManage = "materials.manage";

    /// <summary>Materialanforderung aus der Bauakte (Web und Apps): Material für sichtbare Bauakten anfordern; disponiert und bestellt das Büro.</summary>
    public const string MaterialsRequest = "materials.request";
    public const string FuelRecord = "fuel.record";
    public const string FuelManage = "fuel.manage";
    public const string FuelExport = "fuel.export";
    public const string TimesheetsOwn = "timesheets.own";
    public const string TimesheetsEdit = "timesheets.edit";
    public const string TimesheetsPiecework = "timesheets.piecework";
    public const string TimesheetsRelease = "timesheets.release";
    public const string InvoicesRead = "invoices.read";
    public const string InvoicesAssign = "invoices.assign";
    public const string QuotationsPrepare = "quotations.prepare";
    public const string QuotationsRead = "quotations.read";
    public const string QuotationsFinalize = "quotations.finalize";
    public const string OrderConfirmationsRead = "orderconfirmations.read";
    public const string OrderConfirmationsEdit = "orderconfirmations.edit";
    public const string OrderConfirmationsFinalize = "orderconfirmations.finalize";
    public const string SalesInvoicesRead = "salesinvoices.read";
    public const string SalesInvoicesEdit = "salesinvoices.edit";
    public const string SalesInvoicesFinalize = "salesinvoices.finalize";
    public const string CreditNotesRead = "creditnotes.read";
    public const string CreditNotesEdit = "creditnotes.edit";
    public const string CreditNotesFinalize = "creditnotes.finalize";
    public const string PurchasesRead = "purchases.read";
    public const string PurchasesEdit = "purchases.edit";
    public const string UsersManage = "users.manage";
    public const string RolesManage = "roles.manage";
    public const string DevicesRead = "devices.read";
    public const string DevicesManage = "devices.manage";
    public const string DevicesWipe = "devices.wipe";
    public const string DevicesSelfEnroll = "devices.self_enroll";
    public const string HelpdeskAgent = "helpdesk.agent";
    public const string HelpdeskManage = "helpdesk.manage";
    public const string FeedbackManage = "feedback.manage";
    public const string BackupManage = "backup.manage";
    public const string SettingsManage = "settings.manage";
    public const string SettingsIntegrations = "settings.integrations";
    public const string TeamsDelete = "teams.delete";
    public const string AuditRead = "audit.read";
    public const string ArchiveUnlock = "archive.unlock";
    public const string NotificationsSend = "notifications.send";
    public const string ChatUse = "chat.use";
    public const string ChatAdmin = "chat.admin";
    public const string SubcontractorsManage = "subcontractors.manage";

    public static IReadOnlyList<PermissionInfo> All { get; } =
    [
        new(BauaktenRead, "Bauakten", "Alle Bauakten sehen und sich selbst als Beteiligter eintragen (Handy und Tablet speichern nur zugeteilte offline)"),
        new(BauaktenReadAll, "Bauakten", "Alle Bauakten auf Handy und Tablet offline speichern (nicht nur zugeteilte)"),
        new(BauaktenCreate, "Bauakten", "Bauakten anlegen"),
        new(BauaktenEdit, "Bauakten", "Bauakten bearbeiten, denen man zugeteilt ist (zuständig, Beteiligter oder eingeplant)"),
        new(BauaktenEditAll, "Bauakten", "Alle Bauakten bearbeiten, auch ohne Zuteilung (Büro, Disposition)"),
        new(BauaktenDelete, "Bauakten", "Bauakten löschen und wiederherstellen"),
        new(BauaktenAssign, "Bauakten", "Kollegen einer Bauakte zuordnen"),
        new(ContactsRead, "Kontakte", "Kunden und Projektbeteiligte sehen"),
        new(ContactsEdit, "Kontakte", "Kunden und Projektbeteiligte bearbeiten, archivieren und reaktivieren"),
        new(ContactsDelete, "Kontakte", "Kunden ohne Bauakten, Anrufe und andere Bezüge endgültig löschen"),
        new(ContactsAnonymize, "Kontakte", "Kunden mit Altdaten anonymisieren (DSGVO: Name und Kontaktdaten werden unwiderruflich ersetzt)"),
        new(FilesUpload, "Dokumentation", "Fotos, Videos und Dokumente hochladen"),
        new(FilesDelete, "Dokumentation", "Fotos, Videos und Dokumente löschen"),
        new(DocumentsApprove, "Dokumentation", "Über alle Dokumentfreigaben entscheiden (auch fremde)"),
        new(NotesWrite, "Dokumentation", "Notizen schreiben"),
        new(DiaryWrite, "Dokumentation", "Bautagebuch führen"),
        new(InspectionsWrite, "Dokumentation", "Prüfungen erfassen (Erstbegehung, CM-Messung)"),
        new(WorkRead, "Aufgaben", "Aufgaben und Mängel sehen"),
        new(WorkEdit, "Aufgaben", "Aufgaben und Mängel anlegen und bearbeiten"),
        new(PlanningRead, "Planung", "Einsatzplanung sehen"),
        new(PlanningManage, "Planung", "Einsätze planen"),
        new(HrRead, "Personal", "Personalstamm, Urlaubsplan und Fristen sehen (ohne Stundensätze und Personalakte)"),
        new(HrManage, "Personal", "Personalstamm pflegen, Stundensätze, Mitarbeiterakte und Krankmeldungen (Datenschutz: nur Personalverwaltung)"),
        new(AbsenceRequest, "Personal", "Eigenen Urlaub beantragen"),
        new(AbsenceApprove, "Personal", "Urlaubsanträge genehmigen oder ablehnen und für andere beantragen"),
        new(MaterialsRead, "Material", "Material, Lieferanten und Bestellungen sehen"),
        new(MaterialsManage, "Material", "Materialstamm pflegen, Materialanforderungen disponieren und Material bestellen"),
        new(MaterialsRequest, "Material", "Material für Bauakten anfordern (Materialanforderung in Web und Apps; disponieren und bestellen nur mit „Material bestellen“)"),
        new(FuelRecord, "Tankbelege", "Eigene Tankbelege erfassen und sehen (Apps und Web; für das Belegfoto zusätzlich „Fotos, Videos und Dokumente hochladen“)"),
        new(FuelManage, "Tankbelege", "Alle Tankbelege sehen, prüfen, freigeben, ablehnen, als erstattet bzw. gebucht markieren; Summen je Mitarbeiter und Monat, Auswertung je Fahrzeug, Excel-Tankliste übernehmen"),
        new(FuelExport, "Tankbelege", "Tankbelege ausgeben: Tankliste als Excel, CSV und PDF sowie CSV für die Buchhaltung"),
        new(TimesheetsOwn, "Stundenzettel", "Eigene Stundenzettel ansehen und als PDF laden (Web und Apps)"),
        new(TimesheetsEdit, "Stundenzettel", "Stundenzettel erfassen und pflegen (Zeiten, Baustellen, Abwesenheiten, Lohnarten, Stundenlöhne) und an die Akkordpflege übergeben"),
        new(TimesheetsPiecework, "Stundenzettel", "Akkord pflegen: in übergebenen Stundenzetteln nur die Spalten Akkord, Anzahl Arbeiter und m² bearbeiten und zurück ans Büro geben"),
        new(TimesheetsRelease, "Stundenzettel", "Stundenzettel abschließen und wieder öffnen, PDF und Excel für den Steuerberater, Versand an den Steuerberater"),
        new(InvoicesRead, "Rechnungen", "Rechnungen und Angebote aus Lexware Office an Kunden und Bauakten sehen (wenn das Modul aktiv ist)"),
        new(InvoicesAssign, "Rechnungen", "Rechnungen und Angebote aus Lexware Office Bauakten zuordnen und Kunden mit Lexware Office verknüpfen"),
        new(QuotationsRead, "Verkauf", "Angebote im Verkauf ansehen (Module „Verkauf“ und „Verkauf: Angebote“)"),
        new(QuotationsPrepare, "Verkauf", "Angebote erfassen und als Entwurf an Lexware Office senden"),
        new(QuotationsFinalize, "Verkauf", "Angebote beim Senden in Lexware Office festschreiben (zusätzlich Modul „Verkauf: Festschreiben aus EstrichONE“)"),
        new(OrderConfirmationsRead, "Verkauf", "Auftragsbestätigungen im Verkauf ansehen"),
        new(OrderConfirmationsEdit, "Verkauf", "Auftragsbestätigungen erfassen und als Entwurf an Lexware Office senden"),
        new(OrderConfirmationsFinalize, "Verkauf", "Auftragsbestätigungen beim Senden festschreiben"),
        new(SalesInvoicesRead, "Verkauf", "Rechnungen im Verkauf und den Rechnungsplan der Bauakte ansehen"),
        new(SalesInvoicesEdit, "Verkauf", "Rechnungen, Abschlags- und Schlussrechnungen erfassen und als Entwurf an Lexware Office senden"),
        new(SalesInvoicesFinalize, "Verkauf", "Rechnungen beim Senden festschreiben"),
        new(CreditNotesRead, "Verkauf", "Gutschriften im Verkauf ansehen"),
        new(CreditNotesEdit, "Verkauf", "Gutschriften erfassen und als Entwurf an Lexware Office senden"),
        new(CreditNotesFinalize, "Verkauf", "Gutschriften beim Senden festschreiben"),
        new(PurchasesRead, "Eingangsbelege", "Eingangsbelege aus Lexware Office und die Kosten der Bauakte ansehen (Modul „Eingangsbelege“)"),
        new(PurchasesEdit, "Eingangsbelege", "Eingangsbelege hochladen, an Lexware Office weitergeben und Bauakten zuordnen; Lieferanten verknüpfen"),
        new(UsersManage, "Verwaltung", "Benutzer verwalten"),
        new(RolesManage, "Verwaltung", "Rollen und Rechte verwalten"),
        new(DevicesRead, "IT Center", "Geräte sehen"),
        new(DevicesManage, "IT Center", "Geräte freigeben, sperren, entfernen"),
        new(DevicesWipe, "IT Center", "EstrichONE-Daten auf Geräten löschen"),
        new(DevicesSelfEnroll, "IT Center", "Eigenes persönliches Gerät ohne Freigabe einrichten"),
        new(HelpdeskAgent, "IT Center", "Supporttickets bearbeiten"),
        new(HelpdeskManage, "IT Center", "Helpdesk einrichten: Reaktions- und Lösungsziele, Geschäftszeiten, Gruppen, Unterkategorien, Zuweisungsregeln"),
        new(FeedbackManage, "IT Center", "Fehlermeldungen und Funktionswünsche verwalten (Status, Priorität, Antworten, interne Notizen)"),
        new(NotificationsSend, "Verwaltung", "Nachrichten und Pushnachrichten an Benutzer, Rollen und Kolonnen senden"),
        new(ChatUse, "Chat", "Chat nutzen: Einzel- und Gruppenunterhaltungen mit Kollegen und Büro (wenn das Modul aktiv ist)"),
        new(ChatAdmin, "Chat", "Chat verwalten: Gruppen anlegen, Einstellungen, Export und Löschung für Betroffenenrechte"),
        new(SubcontractorsManage, "Subunternehmerportal", "Subunternehmer, ihre Zugänge und die Freigaben je Bauakte verwalten, Rückmeldungen lesen und beantworten (wenn das Modul aktiv ist)"),
        new(BackupManage, "System", "Backups verwalten"),
        new(SettingsManage, "System", "Firmendaten und Einstellungen ändern"),
        new(SettingsIntegrations, "System", "Integrationen einrichten: Microsoft Teams (App-Registrierung, Kontenzuordnung, Chat-Modus) und Lexware Office (API-Schlüssel, Kundenabgleich)"),
        new(TeamsDelete, "System", "Microsoft Teams: Kanäle und Gruppenchats von Bauakten in Teams archivieren und löschen"),
        new(AuditRead, "System", "Audit-Log einsehen"),
        new(ArchiveUnlock, "System", "Archivierte Bauakten zum Bearbeiten entsperren (mit Passwort)"),
    ];

    public static bool Exists(string code) => All.Any(permission => permission.Code == code);

    /// <summary>
    /// Verwaltungsrechte mit Zugriff auf Konten, Rechte, Geräte, Sicherungen und Systemeinstellungen. Ist in den
    /// Einstellungen „Zwei-Faktor-Anmeldung für Administratoren“ eingeschaltet, wirken sie erst mit eingerichteter
    /// Zwei-Faktor-Anmeldung.
    /// </summary>
    public static IReadOnlySet<string> Privileged { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        UsersManage, RolesManage, SettingsManage, SettingsIntegrations, TeamsDelete, BackupManage, DevicesManage, DevicesWipe, AuditRead, ArchiveUnlock,
    };
}

public sealed record PermissionInfo(string Code, string Group, string Description);

/// <summary>Rechte des angemeldeten Benutzers (je Anfrage einmal geladen).</summary>
public interface IUserPermissions
{
    Task<IReadOnlySet<string>> GetAsync(CancellationToken cancellationToken);

    async Task<bool> HasAsync(string permission, CancellationToken cancellationToken) =>
        (await GetAsync(cancellationToken)).Contains(permission);
}

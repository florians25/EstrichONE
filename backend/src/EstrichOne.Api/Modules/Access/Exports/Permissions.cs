namespace EstrichOne.Api.Modules.Access.Exports;

/// <summary>
/// Rechtekatalog. Rechte sind feste Codes im Programm; Rollen bündeln sie frei konfigurierbar.
/// Neue Rechte hier eintragen; die Administratorrolle erhält sie beim nächsten <c>migrate</c> automatisch.
/// </summary>
public static class Permissions
{
    public const string BauaktenRead = "bauakten.read";
    public const string BauaktenReadAll = "bauakten.read_all";

    /// <summary>
    /// Auch Bauakten ohne Zuteilung sehen (Liste, Suche, Karte, Dokumente) und sich selbst als Beteiligter eintragen. Ohne dieses
    /// Recht zeigt <see cref="BauaktenRead"/> nur zugeteilte Bauakten (zuständig, Beteiligter, eingeplant).
    /// </summary>
    public const string BauaktenReadUnassigned = "bauakten.read_unassigned";
    public const string BauaktenCreate = "bauakten.create";
    public const string BauaktenEdit = "bauakten.edit";
    public const string BauaktenEditAll = "bauakten.edit_all";
    public const string BauaktenDelete = "bauakten.delete";
    public const string BauaktenAssign = "bauakten.assign";
    public const string ContactsRead = "contacts.read";
    public const string ContactsEdit = "contacts.edit";
    public const string ContactsDelete = "contacts.delete";
    public const string ContactsAnonymize = "contacts.anonymize";

    /// <summary>E-Mails an Kunden und Beteiligte aus Bauakte, Kundenseite und Apps senden (mit Anhängen aus der Bauakte).</summary>
    public const string MailSendCustomer = "mail.send.customer";
    public const string FilesUpload = "files.upload";
    public const string FilesDelete = "files.delete";
    public const string DocumentsApprove = "documents.approve";

    /// <summary>Dokumente der Bauakte sehen (Pläne, Protokolle, Schriftverkehr). Fotos und Videos sieht jeder, der die Bauakte sieht.</summary>
    public const string DocumentsRead = "documents.read";
    public const string NotesWrite = "notes.write";
    public const string DiaryWrite = "diary.write";
    public const string InspectionsWrite = "inspections.write";
    public const string WorkRead = "work.read";
    public const string WorkEdit = "work.edit";
    public const string PlanningRead = "planning.read";
    public const string PlanningManage = "planning.manage";

    /// <summary>Nur eigene Einsätze („Meine Einsätze“, Heute), ohne die Planung der Kollegen (<see cref="PlanningRead"/>).</summary>
    public const string PlanningOwn = "planning.own";
    public const string CalendarRead = "calendar.read";
    public const string CalendarEdit = "calendar.edit";
    public const string CalendarAdmin = "calendar.admin";
    public const string HrRead = "hr.read";
    public const string HrManage = "hr.manage";
    public const string AbsenceRequest = "absence.request";
    public const string AbsenceApprove = "absence.approve";

    /// <summary>
    /// Art und Bemerkung fremder Abwesenheiten sehen (Urlaub, Sonderurlaub, Berufsschule …). Ohne dieses Recht erscheint jede fremde
    /// Abwesenheit nur als „Abwesend“. Krankheitsarten zusätzlich nur mit <see cref="HrManage"/>; die eigene Abwesenheit sieht jeder.
    /// </summary>
    public const string AbsenceReasons = "absence.reasons";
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

    /// <summary>Belegvorschläge prüfen; ab Werk nur in der Administratorrolle.</summary>
    public const string LexwareSuggestions = "lexware.suggestions";

    /// <summary>Lexware Office: Belege als PDF öffnen und herunterladen (zusätzlich zu <see cref="InvoicesRead"/>).</summary>
    public const string LexwareOpen = "lexware.open";

    /// <summary>Lexware Office: Kunden aus Lexware Office übernehmen (einzeln und gesammelt; zusätzlich <see cref="ContactsEdit"/>).</summary>
    public const string LexwareContacts = "lexware.contacts";

    /// <summary>Lexware Office: Material mit Artikeln in Lexware Office abgleichen, übernehmen, verknüpfen und Abweichungen entscheiden (zusätzlich <see cref="MaterialsManage"/>).</summary>
    public const string LexwareArticles = "lexware.articles";

    /// <summary>Lexware Office einrichten: API-Schlüssel, Abgleich, Kundenabgleich (früher Teil von <see cref="SettingsIntegrations"/>).</summary>
    public const string LexwareSettings = "lexware.settings";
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
    public const string CustomerPortalManage = "customerportal.manage";

    /// <summary>Bestätigungen per E-Mail anfordern, widerrufen und erneut senden (Modul „Bestätigungen per E-Mail“).</summary>
    public const string ConfirmationsRequest = "confirmations.request";

    /// <summary>Aufmaße ansehen und ausgeben (Modul „Digitales Aufmaß“).</summary>
    public const string MeasurementsRead = "measurements.read";

    /// <summary>Aufmaße anlegen, ändern, abschließen und in die Räume übernehmen.</summary>
    public const string MeasurementsEdit = "measurements.edit";

    /// <summary>In Bauplänen messen und markieren (Modul „Digitale Baupläne“).</summary>
    public const string PlansEdit = "plans.edit";

    /// <summary>Kundenmailings: Postausgang sehen, Rundschreiben senden, Vorlagen und Einwilligungen pflegen.</summary>
    public const string MailingsManage = "mailings.manage";

    /// <summary>Automatisierungen: Regeln anlegen, einschalten und das Laufprotokoll sehen.</summary>
    public const string AutomationsManage = "automations.manage";

    /// <summary>
    /// Bereiche der Rechtevergabe in der Reihenfolge der Verwaltung, je mit einer kurzen Erklärung.
    /// </summary>
    public static IReadOnlyList<PermissionGroupInfo> Groups { get; } =
    [
        new("Bauakten", "Welche Bauakten jemand sieht, anlegt und bearbeitet."),
        new("Kontakte", "Kunden und Projektbeteiligte."),
        new("Dokumentation", "Fotos, Dokumente, Notizen, Bautagebuch und Prüfungen auf der Baustelle."),
        new("Aufgaben", "Aufgaben und Mängel."),
        new("Planung", "Einsatzplanung und Disposition."),
        new("Kalender", "Gemeinsame und persönliche Kalender, Termine und Einladungen."),
        new("Personal", "Personalstamm, Urlaub und Abwesenheiten."),
        new("Stundenzettel", "Erfassung, Akkord und Abschluss der Stundenzettel."),
        new("Material", "Material, Anforderungen und Bestellungen."),
        new("Tankbelege", "Tankbelege erfassen, prüfen und ausgeben."),
        new("Lexware Office", "Belege, Beträge und Kunden aus Lexware Office. Für Mitarbeiter auf der Baustelle in der Regel nicht vergeben."),
        new("Verkauf", "Angebote, Auftragsbestätigungen, Rechnungen und Gutschriften in EstrichONE erfassen (Beträge)."),
        new("Eingangsbelege", "Eingangsbelege und Kosten der Bauakte (Beträge)."),
        new("Chat", "Unterhaltungen mit Kollegen und Büro."),
        new("Subunternehmerportal", "Zugänge und Freigaben für Subunternehmer."),
        new("Kundenportal", "Zugänge für Kunden, Freigaben je Bauakte und Nachrichten."),
        new("Verwaltung", "Benutzer, Rollen und Nachrichten."),
        new("IT Center", "Geräte, Support und Rückmeldungen."),
        new("System", "Firmendaten, Integrationen, Sicherungen und Protokoll."),
    ];

    public static IReadOnlyList<PermissionInfo> All { get; } =
    [
        new(BauaktenRead, "Bauakten", "Zugeteilte Bauakten sehen: zuständig, als Beteiligter eingetragen oder eingeplant (Einsätze der letzten 30 Tage und alle künftigen). Weitere Bauakten nur mit „Alle Bauakten sehen“", "Bauakten sehen"),
        new(BauaktenReadUnassigned, "Bauakten", "Auch Bauakten ohne Zuteilung sehen (Liste, Suche, Karte, Dokumentensuche) und sich selbst als Beteiligter eintragen (zusätzlich „Bauakten sehen“). Für Mitarbeiter auf der Baustelle in der Regel nicht vergeben", "Alle Bauakten sehen"),
        new(BauaktenReadAll, "Bauakten", "Alle Bauakten auf Handy und Tablet offline speichern (nicht nur zugeteilte; schließt „Alle Bauakten sehen“ ein)", "Alle Bauakten offline"),
        new(BauaktenCreate, "Bauakten", "Bauakten anlegen", "Bauakten anlegen"),
        new(BauaktenEdit, "Bauakten", "Bauakten bearbeiten, denen man zugeteilt ist (zuständig, Beteiligter oder eingeplant)", "Zugeteilte Bauakten bearbeiten"),
        new(BauaktenEditAll, "Bauakten", "Alle Bauakten bearbeiten, auch ohne Zuteilung (Büro, Disposition)", "Alle Bauakten bearbeiten"),
        new(BauaktenDelete, "Bauakten", "Bauakten löschen und wiederherstellen", "Bauakten löschen"),
        new(BauaktenAssign, "Bauakten", "Kollegen einer Bauakte zuordnen", "Kollegen zuordnen"),
        new(ContactsRead, "Kontakte", "Kunden und Projektbeteiligte sehen", "Kontakte sehen"),
        new(ContactsEdit, "Kontakte", "Kunden und Projektbeteiligte bearbeiten, archivieren und reaktivieren", "Kontakte bearbeiten"),
        new(ContactsDelete, "Kontakte", "Kunden ohne Bauakten, Anrufe und andere Bezüge endgültig löschen", "Kontakte löschen"),
        new(MailSendCustomer, "Kontakte", "E-Mails an Kunden und Beteiligte senden: aus der Bauakte (mit Protokollen und Dokumenten als Anhang), von der Kundenseite und aus den Apps. Gesendet wird über das E-Mail-Konto unter System › E-Mail", "E-Mails an Kunden senden"),
        new(ContactsAnonymize, "Kontakte", "Kunden mit Altdaten anonymisieren (DSGVO: Name und Kontaktdaten werden unwiderruflich ersetzt)", "Kontakte anonymisieren"),
        new(FilesUpload, "Dokumentation", "Fotos, Videos und Dokumente hochladen", "Dateien hochladen"),
        new(FilesDelete, "Dokumentation", "Fotos, Videos und Dokumente löschen", "Dateien löschen"),
        new(DocumentsRead, "Dokumentation", "Dokumente der Bauakte sehen und öffnen (Pläne, Protokolle, Schriftverkehr, Belege) sowie die Dokumentensuche. Fotos und Videos sieht jeder, der die Bauakte sieht; eigene Uploads immer", "Dokumente sehen"),
        new(DocumentsApprove, "Dokumentation", "Über alle Dokumentfreigaben entscheiden (auch fremde)", "Dokumente freigeben"),
        new(NotesWrite, "Dokumentation", "Notizen schreiben", "Notizen schreiben"),
        new(DiaryWrite, "Dokumentation", "Bautagebuch führen", "Bautagebuch führen"),
        new(InspectionsWrite, "Dokumentation", "Prüfungen erfassen (Erstbegehung, CM-Messung)", "Prüfungen erfassen"),
        new(WorkRead, "Aufgaben", "Aufgaben und Mängel sehen", "Aufgaben sehen"),
        new(WorkEdit, "Aufgaben", "Aufgaben und Mängel anlegen und bearbeiten", "Aufgaben bearbeiten"),
        new(PlanningOwn, "Planung", "Eigene Einsätze sehen (Heute, Meine Einsätze in Web und Apps), ohne die Einsätze der Kollegen", "Eigene Einsätze sehen"),
        new(PlanningRead, "Planung", "Einsatzplanung sehen (alle Einsätze, Plantafel, Disposition; schließt „Eigene Einsätze sehen“ ein)", "Planung sehen"),
        new(PlanningManage, "Planung", "Einsätze planen", "Einsätze planen"),
        new(CalendarRead, "Kalender", "Kalender nutzen: eigener Kalender, gemeinsame und freigegebene Kalender sehen, Einladungen beantworten, Baustellenplanung einblenden (alle Einsätze zusätzlich mit „Planung sehen“)", "Kalender nutzen"),
        new(CalendarEdit, "Kalender", "Termine in gemeinsamen Kalendern (Firma, Kolonnen, Fahrzeuge) anlegen, ändern und löschen", "Gemeinsame Termine bearbeiten"),
        new(CalendarAdmin, "Kalender", "Gemeinsame Kalender anlegen, Freigaben verwalten und Kategorien pflegen", "Kalender verwalten"),
        new(HrRead, "Personal", "Personalstamm, Urlaubsplan und Fristen sehen (ohne Stundensätze und Personalakte)", "Personal sehen"),
        new(HrManage, "Personal", "Personalstamm pflegen, Stundensätze, Mitarbeiterakte und Krankmeldungen (Datenschutz: nur Personalverwaltung)", "Personal verwalten"),
        new(AbsenceRequest, "Personal", "Eigenen Urlaub beantragen", "Urlaub beantragen"),
        new(AbsenceApprove, "Personal", "Urlaubsanträge genehmigen oder ablehnen und für andere beantragen", "Urlaub genehmigen"),
        new(AbsenceReasons, "Personal", "Art und Bemerkung der Abwesenheiten von Kollegen sehen (Urlaub, Sonderurlaub, Berufsschule usw.) in Teamkalender, Plantafel, Kalender, Heute und Ausdrucken. Ohne dieses Recht erscheinen fremde Abwesenheiten nur als „Abwesend“. Krankheit zusätzlich nur mit „Personal verwalten“ (Datenschutz)", "Abwesenheitsgründe sehen"),
        new(TimesheetsOwn, "Stundenzettel", "Eigene Stundenzettel ansehen und als PDF laden (Web und Apps)", "Eigene Stundenzettel"),
        new(TimesheetsEdit, "Stundenzettel", "Stundenzettel erfassen und pflegen (Zeiten, Baustellen, Abwesenheiten, Lohnarten, Stundenlöhne) und an die Akkordpflege übergeben", "Stundenzettel pflegen"),
        new(TimesheetsPiecework, "Stundenzettel", "Akkord pflegen: in übergebenen Stundenzetteln nur die Spalten Akkord, Anzahl Arbeiter und m² bearbeiten und zurück ans Büro geben", "Akkord pflegen"),
        new(TimesheetsRelease, "Stundenzettel", "Stundenzettel abschließen und wieder öffnen, PDF und Excel für den Steuerberater, Versand an den Steuerberater", "Stundenzettel abschließen"),
        new(MaterialsRead, "Material", "Material, Lieferanten und Bestellungen sehen", "Material sehen"),
        new(MaterialsManage, "Material", "Materialstamm pflegen, Materialanforderungen disponieren und Material bestellen", "Material bestellen"),
        new(MaterialsRequest, "Material", "Material für Bauakten anfordern (Materialanforderung in Web und Apps; disponieren und bestellen nur mit „Material bestellen“)", "Material anfordern"),
        new(FuelRecord, "Tankbelege", "Eigene Tankbelege erfassen und sehen (Apps und Web; für das Belegfoto zusätzlich „Dateien hochladen“)", "Eigene Tankbelege"),
        new(FuelManage, "Tankbelege", "Alle Tankbelege sehen, prüfen, freigeben, ablehnen, als erstattet bzw. gebucht markieren; Summen je Mitarbeiter und Monat, Auswertung je Fahrzeug, Excel-Tankliste übernehmen", "Tankbelege prüfen"),
        new(FuelExport, "Tankbelege", "Tankbelege ausgeben: Tankliste als Excel, CSV und PDF sowie CSV für die Buchhaltung", "Tankbelege ausgeben"),
        new(InvoicesRead, "Lexware Office", "Belege aus Lexware Office an Kunden und Bauakten mit Nummer, Status und Beträgen sehen, Rechnungsplan als Übersicht, Abschnitt Lexware Office im PDF der Bauakte (wenn das Modul aktiv ist). Ohne dieses Recht blenden Web und Apps Lexware Office vollständig aus", "Belege und Beträge sehen"),
        new(LexwareOpen, "Lexware Office", "Belege aus Lexware Office als PDF öffnen und herunterladen (zusätzlich „Belege und Beträge sehen“)", "Beleg-PDF öffnen"),
        new(InvoicesAssign, "Lexware Office", "Belege aus Lexware Office Bauakten zuordnen und Zuordnungen lösen, Kunden mit Lexware Office verknüpfen und Abweichungen entscheiden", "Belege zuordnen und Kunden verknüpfen"),
        new(LexwareSuggestions, "Lexware Office", "Belegvorschläge prüfen: Belege von Kunden mit offener Bauakte, deren Zuordnung nicht sicher ist, bestätigen oder ablehnen (zusätzlich „Belege und Beträge sehen“ und „Belege zuordnen“). Ab Werk nur für Administratoren", "Belegvorschläge prüfen"),
        new(LexwareContacts, "Lexware Office", "Kunden aus Lexware Office in EstrichONE übernehmen, einzeln oder gesammelt (zusätzlich „Kontakte bearbeiten“)", "Kunden aus Lexware übernehmen"),
        new(LexwareArticles, "Lexware Office", "Material aus Lexware Office übernehmen, mit Artikeln in Lexware Office verknüpfen, dort anlegen und Abweichungen entscheiden (zusätzlich „Material bestellen“)", "Material mit Lexware abgleichen"),
        new(LexwareSettings, "Lexware Office", "Lexware Office einrichten: API-Schlüssel, Verbindungstest, Abgleich, Kundenabgleich und Materialabgleich", "Lexware Office einrichten"),
        new(QuotationsRead, "Verkauf", "Angebote im Verkauf ansehen (Module „Verkauf“ und „Verkauf: Angebote“)", "Angebote sehen"),
        new(QuotationsPrepare, "Verkauf", "Angebote erfassen und als Entwurf an Lexware Office senden", "Angebote erfassen"),
        new(QuotationsFinalize, "Verkauf", "Angebote beim Senden in Lexware Office festschreiben (zusätzlich Modul „Verkauf: Festschreiben aus EstrichONE“)", "Angebote festschreiben"),
        new(OrderConfirmationsRead, "Verkauf", "Auftragsbestätigungen im Verkauf ansehen", "Auftragsbestätigungen sehen"),
        new(OrderConfirmationsEdit, "Verkauf", "Auftragsbestätigungen erfassen und als Entwurf an Lexware Office senden", "Auftragsbestätigungen erfassen"),
        new(OrderConfirmationsFinalize, "Verkauf", "Auftragsbestätigungen beim Senden festschreiben", "Auftragsbestätigungen festschreiben"),
        new(SalesInvoicesRead, "Verkauf", "Rechnungen im Verkauf und den Rechnungsplan der Bauakte ansehen", "Rechnungen und Rechnungsplan sehen"),
        new(SalesInvoicesEdit, "Verkauf", "Rechnungen, Abschlags- und Schlussrechnungen erfassen und als Entwurf an Lexware Office senden", "Rechnungen erfassen"),
        new(SalesInvoicesFinalize, "Verkauf", "Rechnungen beim Senden festschreiben", "Rechnungen festschreiben"),
        new(CreditNotesRead, "Verkauf", "Gutschriften im Verkauf ansehen", "Gutschriften sehen"),
        new(CreditNotesEdit, "Verkauf", "Gutschriften erfassen und als Entwurf an Lexware Office senden", "Gutschriften erfassen"),
        new(CreditNotesFinalize, "Verkauf", "Gutschriften beim Senden festschreiben", "Gutschriften festschreiben"),
        new(PurchasesRead, "Eingangsbelege", "Eingangsbelege aus Lexware Office und die Kosten der Bauakte ansehen (Modul „Eingangsbelege“)", "Eingangsbelege und Kosten sehen"),
        new(PurchasesEdit, "Eingangsbelege", "Eingangsbelege hochladen, an Lexware Office weitergeben und Bauakten zuordnen; Lieferanten verknüpfen", "Eingangsbelege bearbeiten"),
        new(ChatUse, "Chat", "Chat nutzen: Einzel- und Gruppenunterhaltungen mit Kollegen und Büro (wenn das Modul aktiv ist)", "Chat nutzen"),
        new(ChatAdmin, "Chat", "Chat verwalten: Gruppen anlegen, Einstellungen, Export und Löschung für Betroffenenrechte", "Chat verwalten"),
        new(SubcontractorsManage, "Subunternehmerportal", "Subunternehmer, ihre Zugänge und die Freigaben je Bauakte verwalten, Rückmeldungen lesen und beantworten (wenn das Modul aktiv ist)", "Subunternehmer verwalten"),
        new(CustomerPortalManage, "Kundenportal", "Zugänge für Kunden anlegen, einladen und sperren, Bauakten für Kunden freigeben und ihre Nachrichten beantworten (wenn das Modul „Kundenportal mit Anmeldung“ aktiv ist)", "Kundenportal verwalten"),
        new(ConfirmationsRequest, "Bauakten", "Dokumente der Bauakte per E-Mail zur Bestätigung an Kunden und Beteiligte senden, Anfragen widerrufen und erneut senden (wenn das Modul „Bestätigungen per E-Mail“ aktiv ist)", "Bestätigungen anfordern"),
        new(MeasurementsRead, "Dokumentation", "Aufmaße der Bauakte ansehen, als PDF und Excel ausgeben (wenn das Modul „Digitales Aufmaß“ aktiv ist)", "Aufmaß sehen"),
        new(MeasurementsEdit, "Dokumentation", "Aufmaße anlegen, ändern, abschließen, wieder öffnen und Flächen in die Räume übernehmen", "Aufmaß bearbeiten"),
        new(PlansEdit, "Dokumentation", "In Bauplänen den Maßstab festlegen, Flächen und Strecken messen und Markierungen setzen (wenn das Modul „Digitale Baupläne“ aktiv ist). Ansehen darf jeder mit „Dokumente sehen“", "In Bauplänen messen"),
        new(MailingsManage, "Kontakte", "Postausgang aller Kundenmails sehen, Rundschreiben senden, Vorlagen und Einwilligungen pflegen (wenn das Modul „Kundenmailings“ aktiv ist)", "Kundenmailings verwalten"),
        new(AutomationsManage, "Verwaltung", "Regeln für Aufgaben, Benachrichtigungen, Statuswechsel und Kundenmails anlegen und einschalten, Laufprotokoll sehen", "Automatisierungen verwalten"),
        new(UsersManage, "Verwaltung", "Benutzer anlegen, sperren und ihnen Rollen zuordnen", "Benutzer verwalten"),
        new(RolesManage, "Verwaltung", "Rollen anlegen und Rechte vergeben", "Rollen und Rechte verwalten"),
        new(NotificationsSend, "Verwaltung", "Nachrichten und Pushnachrichten an Benutzer, Rollen und Kolonnen senden", "Nachrichten senden"),
        new(DevicesRead, "IT Center", "Geräte sehen", "Geräte sehen"),
        new(DevicesManage, "IT Center", "Geräte freigeben, sperren, entfernen", "Geräte verwalten"),
        new(DevicesWipe, "IT Center", "EstrichONE-Daten auf Geräten löschen", "Gerätedaten löschen"),
        new(DevicesSelfEnroll, "IT Center", "Eigenes persönliches Gerät ohne Freigabe einrichten", "Eigenes Gerät einrichten"),
        new(HelpdeskAgent, "IT Center", "Supporttickets bearbeiten", "Supporttickets bearbeiten"),
        new(HelpdeskManage, "IT Center", "Helpdesk einrichten: Reaktions- und Lösungsziele, Geschäftszeiten, Gruppen, Unterkategorien, Zuweisungsregeln", "Helpdesk einrichten"),
        new(FeedbackManage, "IT Center", "Fehlermeldungen und Funktionswünsche verwalten (Status, Priorität, Antworten, interne Notizen)", "Rückmeldungen verwalten"),
        new(BackupManage, "System", "Backups verwalten", "Sicherungen verwalten"),
        new(SettingsManage, "System", "Firmendaten und Einstellungen ändern", "Einstellungen ändern"),
        new(SettingsIntegrations, "System", "Microsoft Teams einrichten: App-Registrierung, Kontenzuordnung, Chat-Modus (Lexware Office über „Lexware Office einrichten“)", "Microsoft Teams einrichten"),
        new(TeamsDelete, "System", "Microsoft Teams: Kanäle und Gruppenchats von Bauakten in Teams archivieren und löschen", "Teams-Kanäle löschen"),
        new(AuditRead, "System", "Audit-Log einsehen", "Protokoll einsehen"),
        new(ArchiveUnlock, "System", "Archivierte Bauakten zum Bearbeiten entsperren (mit Passwort)", "Archiv entsperren"),
    ];

    /// <summary>
    /// Rechte, die Beträge und Belege aus Lexware Office zeigen. Reine Baustellenrollen erhalten sie nicht
    /// (Migration <c>LexwareRechteFein</c>, Vorlagen in <see cref="RoleTemplates"/>).
    /// </summary>
    public static IReadOnlyList<string> LexwareData { get; } =
    [
        InvoicesRead, InvoicesAssign, LexwareSuggestions, LexwareOpen, LexwareContacts, LexwareArticles, LexwareSettings, QuotationsRead, QuotationsPrepare, QuotationsFinalize,
        OrderConfirmationsRead, OrderConfirmationsEdit, OrderConfirmationsFinalize, SalesInvoicesRead, SalesInvoicesEdit, SalesInvoicesFinalize,
        CreditNotesRead, CreditNotesEdit, CreditNotesFinalize, PurchasesRead, PurchasesEdit,
    ];

    public static bool Exists(string code) => All.Any(permission => permission.Code == code);

    /// <summary>
    /// Verwaltungsrechte mit Zugriff auf Konten, Rechte, Geräte, Sicherungen und Systemeinstellungen. Ist in den
    /// Einstellungen „Zwei-Faktor-Anmeldung für Administratoren“ eingeschaltet, wirken sie erst mit eingerichteter
    /// Zwei-Faktor-Anmeldung.
    /// </summary>
    public static IReadOnlySet<string> Privileged { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        UsersManage, RolesManage, SettingsManage, SettingsIntegrations, LexwareSettings, TeamsDelete, BackupManage, DevicesManage, DevicesWipe, AuditRead, ArchiveUnlock,
    };
}

/// <param name="Group">Bereich (siehe <see cref="Permissions.Groups"/>).</param>
/// <param name="Description">Erklärung, was das Recht erlaubt.</param>
/// <param name="Label">Kurzer Name für die Rechtevergabe.</param>
public sealed record PermissionInfo(string Code, string Group, string Description, string Label = "");

/// <summary>Bereich der Rechtevergabe mit kurzer Erklärung.</summary>
public sealed record PermissionGroupInfo(string Name, string Description);

/// <summary>Rechte des angemeldeten Benutzers (je Anfrage einmal geladen).</summary>
public interface IUserPermissions
{
    Task<IReadOnlySet<string>> GetAsync(CancellationToken cancellationToken);

    async Task<bool> HasAsync(string permission, CancellationToken cancellationToken) =>
        (await GetAsync(cancellationToken)).Contains(permission);
}

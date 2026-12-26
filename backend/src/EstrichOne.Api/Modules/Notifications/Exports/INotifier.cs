namespace EstrichOne.Api.Modules.Notifications.Exports;

/// <summary>Art einer Benachrichtigung (Filter im Postfach, Symbol in den Apps).</summary>
public enum NotificationCategory
{
    /// <summary>Nachricht aus dem Büro (von Hand gesendet).</summary>
    Message,

    /// <summary>Helpdesk: Antwort oder Statusänderung an einem Ticket.</summary>
    Ticket,

    /// <summary>Dokumentfreigabe angefordert oder entschieden.</summary>
    Approval,

    /// <summary>Einsatzplan freigegeben oder nach der Freigabe geändert.</summary>
    Planning,

    /// <summary>Zuweisung zu einer Bauakte.</summary>
    Bauakte,

    /// <summary>Frist (fällige Aufgabe).</summary>
    Deadline,

    /// <summary>System (Testnachricht, Wartung, Backup- und Archivstörung).</summary>
    System,

    /// <summary>Neue Chatnachricht (Modul Chat).</summary>
    Chat,

    /// <summary>Aufgabe oder Mangel zugewiesen.</summary>
    Work,

    /// <summary>Urlaubsantrag entschieden.</summary>
    Absence,

    /// <summary>Kalender: Einladung, Antwort eines Teilnehmers, Erinnerung.</summary>
    Calendar,
}

public enum NotificationUrgency
{
    Low,
    Normal,
    High,
}

/// <summary>
/// Eine Benachrichtigung für das Postfach. <paramref name="Title"/> und <paramref name="Body"/> erscheinen auch in der
/// Pushnachricht – deshalb keine sensiblen Inhalte (keine Kommentare, Preise, Gesundheitsdaten), nur Hinweis und Objekt.
/// </summary>
/// <param name="Link">Relativer Pfad der Weboberfläche, z. B. <c>/bauakten/{id}</c> (Apps leiten daraus den Deep Link ab).</param>
/// <param name="DedupKey">Gleicher Schlüssel für denselben Benutzer erzeugt keine zweite Benachrichtigung (z. B. Fristen).</param>
/// <param name="Event">Ereignis aus <see cref="NotificationEvents"/> – danach richtet sich, ob der Empfänger es abbestellt hat.</param>
/// <param name="ReplacePrevious">Ältere, schon zugestellte Einträge zum selben Objekt ersetzen (Chat: Postfach zeigt nur den neuesten je Unterhaltung).</param>
public sealed record NotificationRequest(
    NotificationCategory Category,
    string Title,
    string? Body = null,
    string? Link = null,
    string? ObjectType = null,
    Guid? ObjectId = null,
    NotificationUrgency Urgency = NotificationUrgency.Normal,
    string? DedupKey = null,
    string? Event = null,
    bool ReplacePrevious = false);

/// <summary>Benachrichtigungen ins Postfach legen und (falls eingerichtet) als Push zustellen.</summary>
public interface INotifier
{
    /// <summary>
    /// Legt je Empfänger einen Eintrag an und speichert sofort (eigene Transaktion nach der fachlichen Änderung).
    /// Die handelnde Person selbst wird nicht benachrichtigt. Fehler werden protokolliert, nie geworfen.
    /// </summary>
    Task NotifyAsync(IEnumerable<Guid> userIds, NotificationRequest notification, CancellationToken cancellationToken);

    /// <summary>Einträge aller Benutzer zu Objekten entfernen, die es nicht mehr gibt. Wirkt sofort.</summary>
    Task RemoveAsync(string objectType, IReadOnlyCollection<Guid> objectIds, CancellationToken cancellationToken);

    /// <summary>Einträge eines Benutzers zu einem Objekt als gelesen markieren (z. B. Chat gelesen → Hinweis gelesen).</summary>
    Task MarkReadAsync(Guid userId, string objectType, Guid objectId, CancellationToken cancellationToken);
}

/// <summary>Zustellung je Ereignis und Benutzer (Konto → Benachrichtigungen).</summary>
public enum NotificationDelivery
{
    /// <summary>Abbestellt: weder Postfach noch Push.</summary>
    Off,

    /// <summary>Nur im Postfach (Glocke), keine Pushnachricht.</summary>
    Inbox,

    /// <summary>Postfach und Pushnachricht.</summary>
    Push,
}

/// <param name="AdminOnly">Nur für Administratoren relevant (Backup, Archiv).</param>
/// <param name="Mandatory">Nicht abbestellbar (z. B. Wartung, Nachrichten aus dem Büro); nur Push lässt sich abschalten.</param>
public sealed record NotificationEventInfo(string Code, string Group, string Label, string Description, bool AdminOnly = false, bool Mandatory = false);

/// <summary>Ereigniskatalog. Jeder Benutzer kann je Ereignis „aus“, „nur Postfach“ oder „Postfach und Push“ wählen.</summary>
public static class NotificationEvents
{
    public const string BauakteAssigned = "bauakte.assigned";
    public const string BauakteComment = "bauakte.comment";
    public const string BauakteMemberJoined = "bauakte.member_joined";
    public const string WorkAssigned = "work.assigned";
    public const string Deadline = "deadline.due";
    public const string ApprovalRequested = "approval.requested";
    public const string ApprovalDecided = "approval.decided";
    public const string AcceptanceSigned = "acceptance.signed";
    /// <summary>Automatischer Statuswechsel der Bauakte (Schlüssel aus der Zeit der Lexware-Statusregeln, bleibt für gespeicherte Einstellungen).</summary>
    public const string BauakteLexwareStatus = "bauakte.lexware_status";
    public const string PlanReleased = "planning.released";
    public const string PlanChanged = "planning.changed";
    public const string AbsenceDecided = "absence.decided";
    public const string AbsenceRequested = "absence.requested";
    public const string AbsenceCancelled = "absence.cancelled";
    public const string AbsenceWarning = "absence.warning";
    public const string TimesheetHandedOver = "timesheet.handed_over";
    public const string TimesheetReturned = "timesheet.returned";
    public const string AbsencePlanningImpact = "absence.planning_impact";
    public const string TicketUpdated = "ticket.updated";
    public const string TicketCreated = "ticket.created";
    public const string TicketAssigned = "ticket.assigned";
    public const string TicketMentioned = "ticket.mentioned";
    public const string TicketOverdue = "ticket.overdue";
    public const string FeedbackSubmitted = "feedback.submitted";
    public const string FeedbackUpdated = "feedback.updated";
    public const string ChatMessage = "chat.message";
    public const string OfficeMessage = "office.message";
    public const string MaintenanceAnnounced = "system.maintenance";
    public const string BackupSucceeded = "backup.succeeded";
    public const string BackupFailed = "backup.failed";
    public const string BackupTargetDown = "backup.target_down";
    public const string ArchiveDown = "archive.down";
    public const string OffloadLowSpace = "storage.low_space";
    public const string OffloadCompleted = "storage.offloaded";
    public const string OffloadUnreachable = "storage.offload_unreachable";
    public const string PeerUpdateAvailable = "peer.update_available";
    public const string PeerUpdateSucceeded = "peer.update_succeeded";
    public const string PeerUpdateFailed = "peer.update_failed";
    public const string Test = "system.test";
    public const string LoginAttack = "security.login_attack";
    public const string NewLogin = "security.new_login";
    public const string AppUpdateRequested = "app.update_requested";
    public const string SubcontractorFeedback = "subcontractor.feedback";
    public const string CalendarInvitation = "calendar.invitation";
    public const string CalendarReminder = "calendar.reminder";
    public const string CalendarResponse = "calendar.response";
    public const string ConfirmationDecided = "confirmation.decided";
    public const string Automation = "automation.rule";
    public const string InquiryReceived = "inquiry.received";
    public const string CustomerPortalMessage = "customerportal.message";

    public static IReadOnlyList<NotificationEventInfo> All { get; } =
    [
        new(BauakteAssigned, "Bauakten", "Bauakte mir zugewiesen", "Sie wurden Mitglied oder zuständig für eine Bauakte."),
        new(BauakteMemberJoined, "Bauakten", "Kollege trägt sich ein", "Jemand hat sich selbst als Beteiligter in eine Bauakte eingetragen oder ausgetragen, die Sie leiten (Disposition: in jede Bauakte)."),
        new(BauakteComment, "Bauakten", "Notiz in meiner Bauakte", "Neue Notiz in einer Bauakte, in der Sie Mitglied oder zuständig sind."),
        new(AcceptanceSigned, "Bauakten", "Abnahme unterschrieben", "Ein Abnahmeprotokoll Ihrer Bauakte wurde unterschrieben."),
        new(BauakteLexwareStatus, "Bauakten", "Automatischer Statuswechsel",
            "Ihre Bauakte hat automatisch einen wichtigen Status erreicht, z. B. „Beauftragt“, „Angebot abgelehnt“, „Abgenommen“ oder „Zur Abschlussprüfung“."),
        new(SubcontractorFeedback, "Bauakten", "Rückmeldung eines Subunternehmers",
            "Ein Subunternehmer hat in Ihrer Bauakte Fotos oder Dokumente hochgeladen oder eine Nachricht geschrieben (Modul Subunternehmerportal)."),
        new(CalendarInvitation, "Kalender", "Einladung zu einem Termin", "Sie wurden zu einem Termin eingeladen oder ein Termin mit Ihnen wurde verschoben oder abgesagt."),
        new(CalendarResponse, "Kalender", "Zu- oder Absage", "Ein Teilnehmer hat einen Termin zugesagt, unter Vorbehalt angenommen oder abgesagt (nur für den Organisator)."),
        new(CalendarReminder, "Kalender", "Terminerinnerung", "Erinnerung vor Ihren Terminen (Zeitpunkt je Termin)."),
        new(ConfirmationDecided, "Bauakten", "Bestätigung per E-Mail beantwortet",
            "Ein Kunde oder Beteiligter hat ein Dokument bestätigt oder abgelehnt, das Sie zur Bestätigung gesendet haben (Modul Bestätigungen per E-Mail)."),
        new(Automation, "Bauakten", "Hinweis aus einer Automatisierung", "Eine im Büro eingerichtete Regel hat einen Hinweis zu einer Bauakte für Sie."),
        new(InquiryReceived, "Büro", "Neue Anfrage oder Antwort eines Kunden",
            "Über ein Webformular kam eine Anfrage, für die Sie zuständig sind, oder ein Kunde hat im Kundenportal geschrieben."),
        new(CustomerPortalMessage, "Bauakten", "Nachricht aus dem Kundenportal",
            "Ein Kunde hat in Ihrer Bauakte geschrieben oder Dateien gesendet (Modul Kundenportal mit Anmeldung)."),
        new(WorkAssigned, "Aufgaben", "Aufgabe oder Mangel mir zugewiesen", "Ihnen wurde eine Aufgabe oder ein Mangel zugewiesen."),
        new(Deadline, "Aufgaben", "Fristen", "Zugewiesene Aufgaben und Mängel sind heute oder morgen fällig oder überfällig."),
        new(ApprovalRequested, "Freigaben", "Dokument zur Genehmigung", "Ein Dokument wartet auf Ihre Freigabe."),
        new(ApprovalDecided, "Freigaben", "Genehmigung erteilt oder abgelehnt", "Über Ihre Freigabeanfrage wurde entschieden."),
        new(PlanReleased, "Planung", "Plan freigegeben", "Ihr Einsatzplan wurde freigegeben (eine Nachricht je Freigabe)."),
        new(PlanChanged, "Planung", "Planänderung für mich", "Nach der Freigabe haben sich Ihre Einsätze geändert."),
        new(AbsenceDecided, "Personal", "Urlaubsantrag genehmigt oder abgelehnt", "Ihr Urlaubsantrag wurde entschieden."),
        new(AbsenceRequested, "Personal", "Abwesenheitsantrag zur Genehmigung", "Ein Urlaubs- oder Abwesenheitsantrag wartet auf Ihre Genehmigung."),
        new(AbsenceCancelled, "Personal", "Abwesenheitsantrag storniert", "Ein Antrag, über den Sie entscheiden, wurde zurückgezogen, oder Ihr Antrag wurde vom Büro storniert."),
        new(AbsencePlanningImpact, "Personal", "Abwesenheit betrifft Einsätze (Disposition)",
            "Eine neue Abwesenheit betrifft geplante Einsätze oder Kolonnen (ohne Grund der Abwesenheit)."),
        new(AbsenceWarning, "Personal", "Hinweise zu Abwesenheiten (Personalverwaltung)",
            "Neue Abwesenheitsmeldung oder Hinweis zum Prüfen, z. B. fehlender Nachweis oder Frist. Einzelheiten nur in EstrichONE."),
        new(TimesheetHandedOver, "Personal", "Stundenzettel zur Akkordpflege", "Das Büro hat Ihnen einen Stundenzettel zur Akkordpflege übergeben (Modul Stundenzettel)."),
        new(TimesheetReturned, "Personal", "Akkord gepflegt", "Ein Stundenzettel kommt mit gepflegtem Akkord aus der Akkordpflege zurück ans Büro (Modul Stundenzettel)."),
        new(TicketUpdated, "Support", "Supportticket", "Antwort oder Statusänderung an Ihrem Ticket."),
        new(TicketCreated, "Support", "Neues Ticket (Bearbeitung)", "Ein neues Ticket für Ihre Gruppe oder ohne zuständige Person ist eingegangen."),
        new(TicketAssigned, "Support", "Ticket mir zugewiesen (Bearbeitung)", "Ihnen wurde ein Ticket zugewiesen."),
        new(TicketMentioned, "Support", "Im Ticket erwähnt (Bearbeitung)", "Eine Kollegin oder ein Kollege hat Sie in einer Notiz oder Antwort erwähnt."),
        new(TicketOverdue, "Support", "Ticketziel überschritten (Bearbeitung)", "Reaktions- oder Lösungsziel eines Ihrer Tickets ist überschritten."),
        new(FeedbackUpdated, "Support", "Meine Meldung (Fehler oder Wunsch)", "Antwort der IT oder Statusänderung an Ihrer Fehlermeldung bzw. Ihrem Funktionswunsch."),
        new(FeedbackSubmitted, "Support", "Neue Fehlermeldung oder neuer Funktionswunsch", "Neue Meldungen und Rückmeldungen der Einreicher (IT).", AdminOnly: true),
        new(ChatMessage, "Chat", "Neue Chatnachricht", "Neue Nachricht in einer Unterhaltung (stumm geschaltete Unterhaltungen ausgenommen)."),
        new(OfficeMessage, "Büro", "Nachricht aus dem Büro", "Vom Büro gesendete Nachrichten.", Mandatory: true),
        new(AppUpdateRequested, "System", "App aktualisieren", "Die IT bittet, die EstrichONE-App auf einem Ihrer Geräte zu aktualisieren.", Mandatory: true),
        new(MaintenanceAnnounced, "System", "Wartung angekündigt", "Eine Wartung wurde geplant oder beginnt.", Mandatory: true),
        new(BackupSucceeded, "System", "Backup erfolgreich", "Meldung nach jeder erfolgreichen Sicherung.", AdminOnly: true),
        new(BackupFailed, "System", "Backup fehlgeschlagen", "Eine Sicherung ist fehlgeschlagen.", AdminOnly: true, Mandatory: true),
        new(BackupTargetDown, "System", "Backup-Ziel nicht erreichbar", "Das Backup-Ziel ist nicht erreichbar oder die letzte Sicherung liegt zu lange zurück.", AdminOnly: true, Mandatory: true),
        new(ArchiveDown, "System", "Archivserver nicht erreichbar", "Der Archivserver ist nicht erreichbar.", AdminOnly: true, Mandatory: true),
        new(OffloadLowSpace, "System", "Speicher knapp", "Auf dem Server wird der Platz knapp (Schwelle der Speicher-Auslagerung unterschritten).", AdminOnly: true, Mandatory: true),
        new(OffloadCompleted, "System", "Dateien ausgelagert", "Originale wurden auf den Storage ausgelagert (geprüft und gesichert).", AdminOnly: true),
        new(OffloadUnreachable, "System", "Storage nicht erreichbar", "Der Storage der Speicher-Auslagerung ist nicht erreichbar oder ausgelagerte Originale fehlen.", AdminOnly: true, Mandatory: true),
        new(PeerUpdateAvailable, "System", "Zusatzserver aktualisieren", "Ein Backup-Ziel oder Archivserver hat eine ältere Version als dieser Server.", AdminOnly: true),
        new(PeerUpdateSucceeded, "System", "Zusatzserver aktualisiert", "Die Fernaktualisierung eines Backup-Ziels oder Archivservers war erfolgreich.", AdminOnly: true),
        new(PeerUpdateFailed, "System", "Aktualisierung eines Zusatzservers fehlgeschlagen", "Die Fernaktualisierung ist fehlgeschlagen oder wurde zurückgesetzt.", AdminOnly: true, Mandatory: true),
        new(NewLogin, "System", "Neue Anmeldung", "Ihr Konto wurde in einem Browser oder auf einem Gerät angemeldet, das Sie bisher nicht genutzt haben.", Mandatory: true),
        new(LoginAttack, "System", "Anmeldeangriff erkannt", "Wiederholte fehlerhafte Anmeldungen für ein Konto oder von einer Adresse. Die Anmeldung wurde vorübergehend gesperrt.", AdminOnly: true, Mandatory: true),
    ];

    public static NotificationEventInfo? Find(string? code) => code is null ? null : All.FirstOrDefault(e => e.Code == code);

    /// <summary>Ereignis für ältere Aufrufer ohne <see cref="NotificationRequest.Event"/>.</summary>
    public static string Default(NotificationCategory category) => category switch
    {
        NotificationCategory.Message => OfficeMessage,
        NotificationCategory.Ticket => TicketUpdated,
        NotificationCategory.Approval => ApprovalRequested,
        NotificationCategory.Planning => PlanReleased,
        NotificationCategory.Bauakte => BauakteAssigned,
        NotificationCategory.Deadline => Deadline,
        NotificationCategory.Chat => ChatMessage,
        NotificationCategory.Work => WorkAssigned,
        NotificationCategory.Absence => AbsenceDecided,
        NotificationCategory.Calendar => CalendarInvitation,
        _ => Test,
    };
}

/// <summary>Fälliges mit Frist (z. B. Aufgaben), das die Fristen-Prüfung einmal je Tag meldet.</summary>
public sealed record DeadlineItem(Guid UserId, string Key, DateOnly DueDate, string Title, string? Link, string? ObjectType, Guid? ObjectId);

/// <summary>Quelle für Fristen; Module registrieren eine Umsetzung.</summary>
public interface IDeadlineSource
{
    /// <summary>Offene Einträge mit Frist bis einschließlich <paramref name="until"/>.</summary>
    Task<IReadOnlyList<DeadlineItem>> DueAsync(DateOnly until, CancellationToken cancellationToken);
}

/// <summary>Mitglieder von Kolonnen (Empfängerauswahl „Kolonne“); umgesetzt von der Planung.</summary>
public interface INotificationAudience
{
    Task<IReadOnlyList<Guid>> CrewMembersAsync(IReadOnlyCollection<Guid> crewIds, CancellationToken cancellationToken);

    /// <summary>Aktive Kolonnen zur Auswahl.</summary>
    Task<IReadOnlyList<AudienceOption>> CrewsAsync(CancellationToken cancellationToken);
}

/// <summary>Auswahl für Empfänger (Rolle oder Kolonne) mit Anzahl der Personen.</summary>
public sealed record AudienceOption(Guid Id, string Name, int Members);

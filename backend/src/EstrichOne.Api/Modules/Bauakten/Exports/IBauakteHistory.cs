namespace EstrichOne.Api.Modules.Bauakten.Exports;

/// <summary>
/// Verlauf einer Bauakte (docs/reengineering/02: „aus dem Audit-Log abgeleitet“). Gespeichert wird nur, was
/// passiert ist und durch wen – nie Inhalte wie Notiztexte.
/// </summary>
public interface IBauakteHistory
{
    /// <summary>Wird mit dem nächsten <c>SaveChanges</c> gespeichert (gleiche Transaktion).</summary>
    void Record(Guid bauakteId, string action, IReadOnlyDictionary<string, string?>? details = null);

    /// <summary>Wie <see cref="Record"/>, aber ohne Benutzer, z. B. für Eingaben des Kunden im Kundenportal.</summary>
    void RecordExternal(Guid bauakteId, string action, IReadOnlyDictionary<string, string?>? details = null);
}

public static class BauakteHistoryActions
{
    public const string Created = "created";
    public const string Updated = "updated";
    public const string StatusChanged = "status_changed";
    public const string Deleted = "deleted";
    public const string NoteAdded = "note_added";
    public const string FileAdded = "file_added";
    public const string WorkItemCreated = "workitem_created";
    public const string WorkItemDone = "workitem_done";
    public const string DiaryAdded = "diary_added";
    public const string InspectionAdded = "inspection_added";
    public const string RoomAdded = "room_added";
    public const string MembersChanged = "members_changed";

    /// <summary>Selbst als Beteiligter eingetragen („Mich als Beteiligten eintragen“).</summary>
    public const string MemberJoined = "member_joined";

    /// <summary>Selbst als Beteiligter ausgetragen.</summary>
    public const string MemberLeft = "member_left";
    public const string PartiesChanged = "parties_changed";

    /// <summary>„Erstbegehung nicht erforderlich“ gesetzt (waived=true) oder aufgehoben.</summary>
    public const string InitialInspectionWaiver = "initial_inspection_waiver";

    /// <summary>Merkmal „Zur Abschlussprüfung“ automatisch gesetzt.</summary>
    public const string ReviewRequested = "review_requested";

    /// <summary>„Prüfung zurückstellen“: Merkmal von Hand entfernt.</summary>
    public const string ReviewDismissed = "review_dismissed";

    /// <summary>Subunternehmerportal: Bauakte für einen Subunternehmer freigegeben (Details: subcontractor, from, until, areas).</summary>
    public const string SubcontractorShared = "subcontractor_shared";

    /// <summary>Subunternehmerportal: Zeitraum oder Bereiche einer Freigabe geändert.</summary>
    public const string SubcontractorShareChanged = "subcontractor_share_changed";

    /// <summary>Subunternehmerportal: Freigabe beendet.</summary>
    public const string SubcontractorUnshared = "subcontractor_unshared";

    /// <summary>Subunternehmerportal: Foto oder Dokument vom Subunternehmer hochgeladen (Details: subcontractor, kind, file).</summary>
    public const string SubcontractorUpload = "subcontractor_upload";

    /// <summary>Subunternehmerportal: Nachricht des Subunternehmers (ohne Inhalt).</summary>
    public const string SubcontractorMessage = "subcontractor_message";

    /// <summary>Kundenportal: Bauakte für den Kunden freigegeben (Details: files, appointments).</summary>
    public const string CustomerPortalShared = "customer_portal_shared";
    public const string CustomerPortalChanged = "customer_portal_changed";
    public const string CustomerPortalUnshared = "customer_portal_unshared";

    /// <summary>Kundenportal: Nachricht des Kunden (Details: customer, files; ohne Inhalt).</summary>
    public const string CustomerPortalMessage = "customer_portal_message";
}

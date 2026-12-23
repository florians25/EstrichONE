import Foundation

/// Was die Oberfläche an einer Bauakte anbietet, abgeleitet aus den Rechten der Person. Der Server prüft dieselben
/// Rechte selbst (403 bzw. abgelehnte Änderung); die App blendet nur aus, was ohnehin nicht ginge.
///
/// Der Bauarbeiter (Standardrolle „Baustelle“) hat nur „Bauakten sehen“, „Tagesberichte schreiben“, „Dateien hochladen“,
/// „Material anfordern“ und „Eigene Einsätze sehen“: keine Stammdaten, Notizen, Aufgaben, Prüfungen, Dokumente,
/// Kunden oder Planung.
public struct BauakteRights: Equatable, Sendable {
    public let permissions: Set<String>

    public init(permissions: Set<String>) {
        self.permissions = permissions
    }

    /// Stammdaten, Status, Abschnitte und Baustellenadresse ändern.
    public var editsMasterData: Bool { has("bauakten.edit") || has("bauakten.edit_all") }
    /// Neue Baustellen (Bauakten) anlegen.
    public var createsBauakten: Bool { has("bauakten.create") }
    /// Tagesbericht (Bautagebuch) schreiben.
    public var writesDiary: Bool { has("diary.write") }
    /// Fotos und Videos aufnehmen (auch für den Tagesbericht).
    public var uploadsPhotos: Bool { has("files.upload") }
    /// Notizen schreiben.
    public var writesNotes: Bool { has("notes.write") }
    /// Aufgaben und Mängel anlegen und erledigen.
    public var editsWork: Bool { has("work.edit") }
    /// Prüfungen, Messungen und Abnahmen erfassen.
    public var writesInspections: Bool { has("inspections.write") }
    /// Dokumente (Pläne, Protokolle, Lieferscheine) sehen und scannen.
    public var seesDocuments: Bool { has("documents.read") }
    /// Kunde der Bauakte sehen.
    public var seesCustomer: Bool { has("contacts.read") }
    /// Auch Bauakten ohne Zuteilung sehen und sich selbst eintragen.
    public var seesUnassigned: Bool { has("bauakten.read_unassigned") || has("bauakten.read_all") }

    /// Rechte noch nicht geladen (erster Start ohne Verbindung): alles anbieten, der Server entscheidet beim Abgleich.
    public static func orUnknown(_ permissions: Set<String>) -> BauakteRights {
        BauakteRights(permissions: permissions.isEmpty ? everything : permissions)
    }

    static let everything: Set<String> = ["bauakten.create", "bauakten.edit", "diary.write", "files.upload", "notes.write", "work.edit", "inspections.write",
                                          "documents.read", "contacts.read", "bauakten.read_unassigned"]

    private func has(_ code: String) -> Bool { permissions.contains(code) }
}

import Foundation

/// Startseite (Telefon und Tablet): eine Kachel je Bereich der App, damit auch vor Ort beim Kunden alles ohne Suchen erreichbar
/// ist. Es erscheinen nur Bereiche, deren Modul eingeschaltet ist und für die der Nutzer Rechte hat. Keine Zeiterfassung, kein
/// Wetter (wie Web und Android).
public enum StartTile: String, CaseIterable, Identifiable, Sendable {
    case bauakten, jobs, calendar
    case photo, diary, material
    case chat, customers, dispatch
    case week, inquiries, tasks
    case timesheets, absences, fuel
    case newSite, helpdesk, settings

    public var id: String { rawValue }

    /// Beschriftung der Kachel (kurz und eindeutig).
    public var title: String {
        switch self {
        case .bauakten: "Baustellen"
        case .jobs: "Meine Einsätze"
        case .calendar: "Kalender"
        case .photo: "Fotos"
        case .diary: "Tagesbericht"
        case .material: "Material"
        case .chat: "Chat"
        case .customers: "Kunden"
        case .dispatch: "Disposition"
        case .week: "Meine Woche"
        case .inquiries: "Anfragen"
        case .tasks: "Aufgaben"
        case .timesheets: "Stundenzettel"
        case .absences: "Urlaub"
        case .fuel: "Tankbelege"
        case .newSite: "Neue Baustelle"
        case .helpdesk: "Helpdesk"
        case .settings: "Einstellungen"
        }
    }

    /// Zweck der Kachel für Bedienungshilfen.
    public var detail: String {
        switch self {
        case .bauakten: "Alle Bauakten"
        case .jobs: "Einsätze von heute"
        case .calendar: "Termine und Planung"
        case .photo: "Baustelle wählen und fotografieren"
        case .diary: "Baustelle wählen und schreiben"
        case .material: "Baustelle wählen und erfassen"
        case .chat: "Nachrichten im Team"
        case .customers: "Adressen und Kontakte"
        case .dispatch: "Wer fährt heute wohin"
        case .week: "Einsätze dieser Woche"
        case .inquiries: "Anfragen von Kunden"
        case .tasks: "Eigene Aufgaben und Mängel"
        case .timesheets: "Arbeitszeiten prüfen und freigeben"
        case .absences: "Urlaub und Abwesenheit"
        case .fuel: "Tankbelege erfassen"
        case .newSite: "Kunde, Adresse und Angaben erfassen"
        case .helpdesk: "Meldungen an die IT"
        case .settings: "Profil, Gerät und Sicherheit"
        }
    }

    /// Text für Bedienungshilfen (Titel und Zweck in einem Satz).
    public var accessibilityLabel: String { "\(title), \(detail)" }

    /// Kacheln in fester Reihenfolge.
    /// - Parameters:
    ///   - modules: Module der Suite (zuletzt bekannter Stand).
    ///   - permissions: eigene Rechte (zuletzt bekannter Stand).
    ///   - chatAvailable: Chat eingeschaltet und erlaubt.
    public static func available(modules: AppModules, permissions: Set<String>, chatAvailable: Bool) -> [StartTile] {
        // Bauarbeiter: keine Kunden; ohne geladene Rechte alles anbieten (der Server entscheidet).
        let rights = BauakteRights.orUnknown(permissions)
        return allCases.filter { tile in
            switch tile {
            case .bauakten, .settings: true
            case .jobs, .dispatch, .week: modules.isOn(AppModules.planning)
            case .calendar: modules.isOn(AppModules.calendar) && (permissions.contains("calendar.read") || permissions.contains("planning.read"))
            case .photo: rights.uploadsPhotos
            case .diary: modules.isOn(AppModules.diary) && rights.writesDiary
            case .material: MaterialAccess(modules: modules, permissions: permissions).offersRequest
                || MaterialOverview.isVisible(modules: modules, permissions: permissions)
            case .chat: chatAvailable
            case .customers: rights.seesCustomer
            case .inquiries: Inquiry.isVisible(modules: modules, permissions: permissions)
            case .tasks: modules.anyOn(AppModules.tasks, AppModules.defects)
            case .timesheets: TimesheetAccess(modules: modules, permissions: permissions).isVisible
            case .absences: modules.isOn(AppModules.absence)
            case .fuel: modules.isOn(AppModules.fuel) && permissions.contains("fuel.record")
            case .newSite: rights.createsBauakten
            case .helpdesk: modules.isOn(AppModules.helpdesk)
            }
        }
    }
}

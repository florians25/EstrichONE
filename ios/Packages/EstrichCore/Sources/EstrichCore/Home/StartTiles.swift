import Foundation

/// Startfläche (Reiter „Heute“ oben, Telefon und Tablet): große Kacheln für die Hauptbereiche der App, damit auch vor Ort beim
/// Kunden alles ohne Suchen erreichbar ist. Es erscheinen nur Bereiche, deren Modul eingeschaltet ist und für die der
/// Nutzer Rechte hat. Keine Zeiterfassung, kein Wetter (wie Web und Android).
public enum StartTile: String, CaseIterable, Identifiable, Sendable {
    case jobs, calendar, bauakten, chat, photo, diary, material, customers, newSite

    public var id: String { rawValue }

    /// Beschriftung der Kachel (kurz und eindeutig).
    public var title: String {
        switch self {
        case .jobs: "Meine Einsätze"
        case .bauakten: "Baustellen"
        case .photo: "Fotos erfassen"
        case .diary: "Tagesbericht"
        case .material: "Material"
        case .calendar: "Kalender"
        case .customers: "Kunden"
        case .chat: "Chat"
        case .newSite: "Neue Baustelle"
        }
    }

    /// Zweite Zeile: was sich hinter der Kachel verbirgt.
    public var detail: String {
        switch self {
        case .jobs: "Diese Woche"
        case .bauakten: "Alle Bauakten"
        case .photo: "Baustelle wählen und fotografieren"
        case .diary: "Baustelle wählen und schreiben"
        case .material: "Baustelle wählen und anfordern"
        case .calendar: "Termine und Planung"
        case .customers: "Adressen und Kontakte"
        case .chat: "Nachrichten im Team"
        case .newSite: "Kunde, Adresse und Angaben erfassen"
        }
    }

    /// Text für Bedienungshilfen (Titel und Zweck in einem Satz).
    public var accessibilityLabel: String { "\(title), \(detail)" }

    /// Kacheln in fester Reihenfolge: Einsätze, Kalender, Baustellen, Chat, danach das Erfassen; zuletzt „Neue Baustelle“ (über die ganze Breite).
    /// - Parameters:
    ///   - modules: Module der Suite (zuletzt bekannter Stand).
    ///   - permissions: eigene Rechte (zuletzt bekannter Stand).
    ///   - chatAvailable: Chat eingeschaltet und erlaubt.
    public static func available(modules: AppModules, permissions: Set<String>, chatAvailable: Bool) -> [StartTile] {
        // Bauarbeiter: keine Kunden; ohne geladene Rechte alles anbieten (der Server entscheidet).
        let rights = BauakteRights.orUnknown(permissions)
        return allCases.filter { tile in
            switch tile {
            case .jobs: modules.isOn(AppModules.planning)
            case .bauakten: true
            case .photo: rights.uploadsPhotos
            case .customers: rights.seesCustomer
            case .diary: modules.isOn(AppModules.diary) && rights.writesDiary
            case .material: MaterialAccess(modules: modules, permissions: permissions).offersRequest
            case .calendar: modules.isOn(AppModules.calendar) && (permissions.contains("calendar.read") || permissions.contains("planning.read"))
            case .chat: chatAvailable
            case .newSite: rights.createsBauakten
            }
        }
    }
}

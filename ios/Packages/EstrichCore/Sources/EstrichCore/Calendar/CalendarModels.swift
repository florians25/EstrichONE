import Foundation

/// Kalender (`CalendarResponse` des Servers): persönlich, Firma/Team, Kolonne, Ressource oder frei angelegt.
public struct CalendarInfo: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public let name: String
    public var description: String? = nil
    public let color: String
    /// `shared`, `personal`, `crew` oder `resource`.
    public let kind: String
    public var ownerUserId: UUID? = nil
    public var sortOrder: Int = 0
    public var isActive: Bool = true
    public let canEdit: Bool
    public var version: Int64 = 0
    /// `read`, `edit` oder `manage`.
    public var access: String? = nil
    /// Vom Benutzer ausgeblendet (gilt auf allen Geräten).
    public var hidden: Bool? = nil
    public var displayColor: String? = nil
    public var ownerName: String? = nil
    /// Nur persönliche Kalender: privat sieht ihn allein der Besitzer, sonst ist er für alle lesbar.
    public var isPrivate: Bool? = nil

    public var shownColor: String { displayColor ?? color }
    public var isHidden: Bool { hidden ?? false }
    public var isPrivateCalendar: Bool { isPrivate ?? false }

    public init(id: UUID, name: String, color: String, kind: String, canEdit: Bool, hidden: Bool = false, displayColor: String? = nil) {
        self.id = id
        self.name = name
        self.color = color
        self.kind = kind
        self.canEdit = canEdit
        self.hidden = hidden
        self.displayColor = displayColor
    }

    /// „Persönlich“, „Firma“, „Kolonne“, „Ressource“.
    public var kindText: String {
        switch kind {
        case "personal": isPrivateCalendar ? "Privat" : "Persönlich"
        case "crew": "Kolonne"
        case "resource": "Ressource"
        default: "Firma"
        }
    }
}

/// Person mit Namen (Teilnehmer, eingeteilte Mitarbeiter).
public struct CalendarPerson: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public let name: String

    public init(id: UUID, name: String) {
        self.id = id
        self.name = name
    }
}

/// Ein Vorkommen eines Termins im Zeitraum (`CalendarOccurrence`). Zeiten in Ortszeit ohne Zone (`2026-11-04T08:00:00`),
/// Ende exklusiv; ganztägig: Folgetag 00:00 nach dem letzten Tag.
public struct CalendarOccurrence: Codable, Equatable, Sendable {
    public let eventId: UUID
    public var occurrenceDate: String? = nil
    public let start: String
    public let end: String
    public let allDay: Bool
    public let title: String
    public var location: String? = nil
    public var description: String? = nil
    public var kind: String = "appointment"
    public var color: String? = nil
    public let calendarId: UUID
    public let calendarName: String
    public let calendarColor: String
    public var isRecurring: Bool = false
    public let canEdit: Bool
    public var participants: [CalendarPerson] = []
    public var people: [CalendarPerson] = []
    public var bauakteId: UUID? = nil
    public var bauakteNumber: String? = nil
    public var bauakteTitle: String? = nil
    public var version: Int64 = 0
    /// `needsAction`, `accepted`, `tentative`, `declined` (nur wenn eingeladen).
    public var myResponse: String? = nil
    public var externalAttendeeCount: Int? = nil
    public var reminderMinutes: [Int]? = nil
    public var categoryId: UUID? = nil
    public var categoryName: String? = nil
    public var categoryColor: String? = nil
    /// „Busy“ oder „Free“ (fehlt bei älteren Servern).
    public var showAs: String? = nil
    /// „Default“ oder „Private“.
    public var visibility: String? = nil
    /// Anzahl der Anhänge; die Anhänge selbst stehen im Termin (`CalendarEventDetail`).
    public var attachmentCount: Int? = nil
    /// Privater Termin eines anderen: nur „Beschäftigt“.
    public var masked: Bool? = nil

    public init(eventId: UUID, occurrenceDate: String? = nil, start: String, end: String, allDay: Bool, title: String, location: String? = nil,
                calendarId: UUID, calendarName: String, calendarColor: String, canEdit: Bool, color: String? = nil, isRecurring: Bool = false,
                version: Int64 = 1, myResponse: String? = nil) {
        self.eventId = eventId
        self.occurrenceDate = occurrenceDate
        self.start = start
        self.end = end
        self.allDay = allDay
        self.title = title
        self.location = location
        self.calendarId = calendarId
        self.calendarName = calendarName
        self.calendarColor = calendarColor
        self.canEdit = canEdit
        self.color = color
        self.isRecurring = isRecurring
        self.version = version
        self.myResponse = myResponse
    }
}

/// Ebene „Baustellenplanung“ bzw. „Abwesenheiten“ (`CalendarLayerResponse`).
public struct CalendarLayer: Codable, Equatable, Identifiable, Sendable {
    /// `planning` oder `absences`.
    public let key: String
    public let name: String
    public let color: String
    public let hidden: Bool
    /// Nur Baustellenplanung: `mine`, `all` oder `crew:{id}`.
    public var filter: String? = nil
    public let available: Bool
    public var canSeeAll: Bool = false
    public var hint: String? = nil
    /// Nur Baustellenplanung: Farbe der Einsätze nach `bauakte` (Vorgabe), `crew` oder `layer` (eine Farbe).
    public var colorBy: String? = nil
    /// Einsätze im Kalender anlegen und verschieben (Recht `planning.manage`).
    public var canPlan: Bool? = nil

    public var id: String { key }
    /// Schlüssel der Einstellung (`layer:planning`).
    public var preferenceKey: String { "layer:\(key)" }

    public init(key: String, name: String, color: String, hidden: Bool, filter: String? = nil, available: Bool = true, canSeeAll: Bool = false) {
        self.key = key
        self.name = name
        self.color = color
        self.hidden = hidden
        self.filter = filter
        self.available = available
        self.canSeeAll = canSeeAll
    }
}

/// Eintrag einer Ebene: Einsatz der Baustellenplanung oder Abwesenheit (`CalendarOverlayItem`). Einsätze mit `editable`
/// lassen sich mit Planungsrecht im Kalender verschieben (über die Outbox der Planung).
public struct CalendarOverlayItem: Codable, Equatable, Sendable, Identifiable {
    /// `planning` oder `absences`.
    public let layer: String
    public let id: UUID
    public let title: String
    public var subtitle: String? = nil
    public let day: String
    public let start: String
    public let end: String
    public let allDay: Bool
    public let color: String
    public var bauakteId: UUID? = nil
    public var bauakteNumber: String? = nil
    public var bauakteTitle: String? = nil
    public var address: String? = nil
    public var crewId: UUID? = nil
    public var crewName: String? = nil
    public var people: [CalendarPerson] = []
    public var resources: [String] = []
    public var activity: String? = nil
    public var kind: String? = nil
    public var mine: Bool = false
    public var warnings: [String] = []
    public var notes: String? = nil
    /// Einsatz: mit Planungsrecht im Kalender verschieben und bearbeiten.
    public var editable: Bool? = nil
    /// Einsatz: Beginn und Ende wie geplant (`HH:mm:ss`, leer = ganztägig bzw. ohne Ende).
    public var startTime: String? = nil
    public var endTime: String? = nil

    public init(layer: String, id: UUID, title: String, subtitle: String? = nil, day: String, start: String, end: String, allDay: Bool,
                color: String, bauakteId: UUID? = nil, crewName: String? = nil, people: [CalendarPerson] = [], mine: Bool = false) {
        self.layer = layer
        self.id = id
        self.title = title
        self.subtitle = subtitle
        self.day = day
        self.start = start
        self.end = end
        self.allDay = allDay
        self.color = color
        self.bauakteId = bauakteId
        self.crewName = crewName
        self.people = people
        self.mine = mine
    }
}

public struct CalendarHoliday: Codable, Equatable, Sendable {
    public let date: String
    public let name: String
}

/// `GET calendar/overlay`.
public struct CalendarOverlay: Codable, Equatable, Sendable {
    public let from: String
    public let to: String
    public var planningFilter: String = "mine"
    public var planningAvailable: Bool = false
    public var absencesAvailable: Bool = false
    public var items: [CalendarOverlayItem] = []
    public var holidays: [CalendarHoliday] = []
}

public struct CalendarRecurrence: Codable, Equatable, Sendable {
    /// `none`, `daily`, `weekly`, `monthly`, `yearly`.
    public var frequency: String
    public var interval: Int? = nil
    public var weekdays: [String]? = nil
    public var until: String? = nil
    public var count: Int? = nil

    public init(frequency: String, interval: Int? = nil, weekdays: [String]? = nil, until: String? = nil, count: Int? = nil) {
        self.frequency = frequency
        self.interval = interval
        self.weekdays = weekdays
        self.until = until
        self.count = count
    }

    public static let none = CalendarRecurrence(frequency: "none")
}

public struct CalendarAttendee: Codable, Equatable, Sendable {
    public let userId: UUID
    public let name: String
    public let response: String
}

/// Termin mit allen Angaben (`CalendarEventDetail`), Grundlage zum Bearbeiten.
public struct CalendarEventDetail: Codable, Equatable, Sendable {
    public let id: UUID
    public let calendarId: UUID
    public let title: String
    public var location: String? = nil
    public var description: String? = nil
    public var kind: String = "appointment"
    public var color: String? = nil
    public let allDay: Bool
    public let start: String
    public let end: String
    public var participantUserIds: [UUID] = []
    public var crewIds: [UUID] = []
    public var bauakteId: UUID? = nil
    public var recurrence: CalendarRecurrence? = nil
    public var seriesId: UUID? = nil
    public let canEdit: Bool
    public let version: Int64
    public var attendees: [CalendarAttendee]? = nil
    public var externalAttendees: [String]? = nil
    public var reminderMinutes: [Int]? = nil
    public var myResponse: String? = nil
    public var calendarName: String? = nil
    public var calendarColor: String? = nil
    public var bauakteNumber: String? = nil
    public var bauakteTitle: String? = nil
    public var notice: String? = nil
    public var categoryId: UUID? = nil
    public var categoryName: String? = nil
    public var categoryColor: String? = nil
    /// Beschreibung mit einfacher Formatierung (vom Server bereinigt); `description` ist derselbe Text ohne Formatierung.
    public var descriptionHtml: String? = nil
    /// Bis zu drei Anhänge (`CalendarEventDetail.Attachments`), Inhalt über `files/{id}/content`.
    public var attachments: [CalendarAttachment]? = nil
    /// „Busy“ oder „Free“.
    public var showAs: String? = nil
    /// „Default“ oder „Private“.
    public var visibility: String? = nil
    /// Privater Termin eines anderen: nur „Beschäftigt“, ohne Inhalt.
    public var masked: Bool? = nil
}

/// Anhang eines Termins (höchstens drei, ``CalendarAttachment/maximum``). Weitere Dokumente gehören in die Bauakte.
public struct CalendarAttachment: Codable, Equatable, Identifiable, Sendable {
    public static let maximum = 3
    public let id: UUID
    public let fileName: String
    public let contentType: String
    public let sizeBytes: Int64

    public init(id: UUID, fileName: String, contentType: String, sizeBytes: Int64) {
        self.id = id
        self.fileName = fileName
        self.contentType = contentType
        self.sizeBytes = sizeBytes
    }

    /// Pfad zum Laden des Inhalts (Datei-API, Rechte prüft der Server).
    public var contentPath: String { "files/\(id.uuidString.lowercased())/content" }
    /// Größe für die Anzeige, z. B. „1,2 MB“.
    public var sizeText: String { ByteCountFormatter.string(fromByteCount: sizeBytes, countStyle: .file) }
}

/// Kategorie eines Termins (`CalendarCategoryResponse`): gilt für alle, gepflegt mit „Kalender verwalten“. Die Farbe der
/// Kachel ist die eigene Terminfarbe, sonst die der Kategorie, sonst die des Kalenders.
public struct CalendarCategory: Codable, Equatable, Identifiable, Sendable {
    public let id: UUID
    public let name: String
    public let color: String
    public var sortOrder: Int? = nil
    public var isActive: Bool? = nil
    /// Vom Benutzer ausgeblendet (Filter, gilt auf allen Geräten).
    public var hidden: Bool? = nil

    public init(id: UUID, name: String, color: String, sortOrder: Int = 0, isActive: Bool = true, hidden: Bool = false) {
        self.id = id
        self.name = name
        self.color = color
        self.sortOrder = sortOrder
        self.isActive = isActive
        self.hidden = hidden
    }

    public var isHidden: Bool { hidden ?? false }
    public var active: Bool { isActive ?? true }
    /// Schlüssel der Einstellung (`category:{id}`).
    public var preferenceKey: String { "category:\(id.key)" }
}

extension CalendarEventDetail {
    /// Ersatz für einen noch nicht übertragenen Termin (nur auf dem Gerät): Angaben aus dem angezeigten Vorkommen.
    public init(occurrence: CalendarOccurrence) {
        self.init(id: occurrence.eventId, calendarId: occurrence.calendarId, title: occurrence.title, location: occurrence.location,
                  description: occurrence.description, kind: occurrence.kind, color: occurrence.color, allDay: occurrence.allDay,
                  start: occurrence.start, end: occurrence.end, bauakteId: occurrence.bauakteId, recurrence: nil, canEdit: occurrence.canEdit,
                  version: occurrence.version, reminderMinutes: occurrence.reminderMinutes, categoryId: occurrence.categoryId,
                  categoryName: occurrence.categoryName, categoryColor: occurrence.categoryColor)
    }
}

/// Antwort auf eine Einladung.
public enum CalendarResponseChoice: String, CaseIterable, Sendable {
    case accepted, tentative, declined

    public var title: String {
        switch self {
        case .accepted: "Zusagen"
        case .tentative: "Vielleicht"
        case .declined: "Absagen"
        }
    }

    public static func text(_ value: String?) -> String? {
        switch value {
        case "accepted": "Zugesagt"
        case "tentative": "Vielleicht"
        case "declined": "Abgesagt"
        case "needsAction": "Noch keine Antwort"
        default: nil
        }
    }
}

/// Bearbeitungsumfang bei Serienterminen.
public enum CalendarEditScope: String, Sendable {
    case series, occurrence, following
}

/// Erinnerungen wie in der Weboberfläche.
public enum CalendarReminderOption {
    public static let minutes = [0, 5, 10, 15, 30, 60, 120, 1440]

    public static func text(_ minutes: Int) -> String {
        switch minutes {
        case 0: "Zu Beginn"
        case 1440: "1 Tag vorher"
        case let value where value >= 60 && value % 60 == 0: value == 60 ? "1 Stunde vorher" : "\(value / 60) Stunden vorher"
        default: "\(minutes) Minuten vorher"
        }
    }
}

extension AuthorizedClient {
    public func calendars() async throws(APIError) -> [CalendarInfo] {
        try await get("calendar/calendars")
    }

    public func calendarEvents(from: String, to: String) async throws(APIError) -> [CalendarOccurrence] {
        try await get("calendar/events", query: [URLQueryItem(name: "from", value: from), URLQueryItem(name: "to", value: to)])
    }

    /// Terminsuche (Titel, Ort, Beschreibung) über ein halbes Jahr zurück und ein Jahr voraus.
    public func calendarSearch(_ query: String) async throws(APIError) -> [CalendarOccurrence] {
        try await get("calendar/search", query: [URLQueryItem(name: "q", value: query)])
    }

    /// Aktive Kategorien mit dem Filter des Benutzers.
    public func calendarCategories() async throws(APIError) -> [CalendarCategory] {
        try await get("calendar/categories")
    }

    public func calendarLayers() async throws(APIError) -> [CalendarLayer] {
        try await get("calendar/layers")
    }

    /// Ebenen unabhängig vom Ausblenden laden (die App blendet selbst aus, auch ohne Verbindung).
    public func calendarOverlay(from: String, to: String, planningFilter: String) async throws(APIError) -> CalendarOverlay {
        try await get("calendar/overlay", query: [
            URLQueryItem(name: "from", value: from), URLQueryItem(name: "to", value: to),
            URLQueryItem(name: "planning", value: planningFilter), URLQueryItem(name: "absences", value: "true"),
        ])
    }

    public func calendarEvent(_ id: UUID) async throws(APIError) -> CalendarEventDetail {
        try await get("calendar/events/\(id.key)")
    }

    /// Kalender oder Ebene ein- bzw. ausblenden, Filter der Baustellenplanung (`PUT calendar/preferences/{key}`).
    public func saveCalendarPreference(_ key: String, hidden: Bool? = nil, filter: String? = nil) async throws(APIError) {
        struct Body: Encodable, Sendable {
            let hidden: Bool?
            let filter: String?
        }
        let body: Data
        do {
            body = try JSONCoding.encoder.encode(Body(hidden: hidden, filter: filter))
        } catch {
            throw .invalidResponse
        }
        let _: NoContent = try await send(APIRequest(method: "PUT", path: "calendar/preferences/\(key)", body: body, contentType: "application/json"))
    }
}

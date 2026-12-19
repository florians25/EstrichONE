import Foundation

/// Kalender in den Apps: online vom Server, der zuletzt geladene Stand bleibt offline sichtbar (je Monat im verschlüsselten
/// Speicher). Anlegen, Ändern, Löschen und Zu- oder Absagen gehen über die Outbox (`calendarEvent.save`, `.delete`, `.respond`)
/// und erscheinen sofort, auch ohne Verbindung. Ein- und Ausblenden gilt auf allen Geräten des Benutzers.
public struct CalendarAgenda: Sendable {
    public let store: LocalStore
    private let now: @Sendable () -> Date

    public init(store: LocalStore, now: @escaping @Sendable () -> Date = Date.init) {
        self.store = store
        self.now = now
    }

    /// Stand eines Zeitraums.
    public struct Snapshot: Equatable, Sendable {
        public var calendars: [CalendarInfo]
        public var layers: [CalendarLayer]
        public var events: [CalendarOccurrence]
        public var overlay: CalendarOverlay?
        public var from: String
        public var to: String
        public var loadedAt: Date
        public var isCurrent: Bool
        /// Kategorien der Termine (aktive, mit dem Filter des Benutzers).
        public var categories: [CalendarCategory] = []
        /// Einladungen und Zusagen eingeschaltet (`settings.calendar.invitationsEnabled`, Standard aus). Aus: keine eigene
        /// Antwort (`myResponse` ist leer), Teilnehmer sind zugeordnete Personen.
        public var invitationsEnabled = false

        public func layer(_ key: String) -> CalendarLayer? { layers.first { $0.key == key } }

        /// Sichtbare Einträge (ausgeblendete Kalender und Ebenen weggelassen), sortiert.
        public func entries(calendar: Calendar = .current) -> [CalendarEntry] {
            let hidden = Set(calendars.filter(\.isHidden).map(\.id))
            let hiddenCategories = Set(categories.filter(\.isHidden).map(\.id))
            let colors = Dictionary(calendars.map { ($0.id, $0.shownColor) }, uniquingKeysWith: { first, _ in first })
            var result = events.filter { event in
                !hidden.contains(event.calendarId) && !(event.categoryId.map(hiddenCategories.contains) ?? false)
            }.compactMap { CalendarEntry($0, colors: colors, calendar: calendar) }
            let shownLayers = Set(layers.filter { $0.available && !$0.hidden }.map(\.key))
            let filter = layer("planning")?.filter ?? "mine"
            for item in overlay?.items ?? [] where shownLayers.contains(item.layer) {
                // Offline umgeschaltet: „Meine“ aus dem Stand „Alle“ herausfiltern.
                if item.layer == "planning", filter == "mine", !item.mine { continue }
                if item.layer == "planning", filter.hasPrefix("crew:"), item.crewId?.key != String(filter.dropFirst(5)).lowercased() { continue }
                if let entry = CalendarEntry(item, calendar: calendar) { result.append(entry) }
            }
            return CalendarDayLayout.sortedForDay(CalendarEntry.unique(result))
        }

        public func entries(on day: Date, calendar: Calendar = .current) -> [CalendarEntry] {
            entries(calendar: calendar).filter { $0.touches(day: day, calendar: calendar) }
        }

        public func holiday(on day: Date, calendar: Calendar = .current) -> String? {
            let key = CalendarDay.string(day, calendar: calendar)
            return overlay?.holidays.first { $0.date == key }?.name
        }

        /// Kalender, in die der Benutzer Termine eintragen darf (eigener persönlicher zuerst).
        public var writableCalendars: [CalendarInfo] {
            calendars.filter { $0.canEdit && $0.isActive }.sorted { ($0.kind == "personal" ? 0 : 1, $0.sortOrder) < ($1.kind == "personal" ? 0 : 1, $1.sortOrder) }
        }
    }

    /// Zeitraum laden (höchstens 62 Tage); ohne Verbindung der gespeicherte Stand des Zeitraums. Ungesendete Änderungen
    /// liegen jeweils darüber.
    public func load(from: Date, to: Date, using client: AuthorizedClient?, calendar: Calendar = .current) async -> Snapshot? {
        let fromText = CalendarDay.string(from, calendar: calendar)
        let toText = CalendarDay.string(to, calendar: calendar)
        if let client {
            do throws(APIError) {
                await sendPendingPreferences(using: client)
                await refreshInvitationSetting(using: client)
                let calendars = try await client.calendars()
                let layers = (try? await client.calendarLayers()) ?? []
                let events = try await client.calendarEvents(from: fromText, to: toText)
                let categories = (try? await client.calendarCategories()) ?? []
                let planning = layers.first { $0.key == "planning" }
                // Mit „Alle“ laden, wenn erlaubt: Umschalten auf „Meine“ geht dann auch ohne Verbindung.
                let filter = planning?.canSeeAll == true && planning?.filter?.hasPrefix("crew:") != true ? "all" : planning?.filter ?? "mine"
                var overlay: CalendarOverlay?
                if layers.contains(where: \.available) {
                    overlay = try? await client.calendarOverlay(from: fromText, to: toText, planningFilter: filter)
                }
                let snapshot = Snapshot(calendars: calendars, layers: layers, events: events, overlay: overlay, from: fromText, to: toText,
                                        loadedAt: now(), isCurrent: true, categories: categories)
                await save(snapshot)
                return await withLocalChanges(snapshot, calendar: calendar)
            } catch {
                // Offline oder Recht fehlt: gespeicherten Stand zeigen.
            }
        }
        guard var cached = await cached(from: fromText, to: toText) else { return nil }
        cached.isCurrent = false
        return await withLocalChanges(cached, calendar: calendar)
    }

    /// Sofort anzeigbarer Stand ohne Netz: gespeicherter Zeitraum mit ungesendeten Änderungen. Der Kalender zeigt ihn beim
    /// Öffnen, bevor `load` im Hintergrund den aktuellen Stand holt (kein Ladebildschirm, wenn Daten vorhanden sind).
    public func instant(from: Date, to: Date, calendar: Calendar = .current) async -> Snapshot? {
        guard var cached = await cached(from: CalendarDay.string(from, calendar: calendar), to: CalendarDay.string(to, calendar: calendar)) else { return nil }
        cached.isCurrent = false
        return await withLocalChanges(cached, calendar: calendar)
    }

    /// Gespeicherter Stand, der den Zeitraum abdeckt (oder der zuletzt geladene, gefiltert). Überlappende Zeiträume werden
    /// zusammengeführt; der neueste gewinnt, damit gelöschte oder verschobene Termine nicht aus älteren Monaten zurückkehren.
    public func cached(from: String, to: String) async -> Snapshot? {
        guard let text = (try? await store.meta(Self.metaKey)) ?? nil, let data = text.data(using: .utf8),
              let stored = try? JSONCoding.decoder.decode([Stored].self, from: data), let base = stored.first else { return nil }
        let matching = stored.filter { $0.from <= to && $0.to >= from }
        let snapshots = matching.map {
            Snapshot(calendars: base.calendars, layers: base.layers, events: $0.events, overlay: $0.overlay, from: $0.from, to: $0.to,
                     loadedAt: $0.loadedAt, isCurrent: false, categories: base.categories ?? [])
        }
        var result: Snapshot
        if let merged = CalendarPaging.merge(snapshots) {
            result = merged
        } else {
            var overlay = base.overlay
            overlay?.items = []
            overlay?.holidays = []
            result = Snapshot(calendars: base.calendars, layers: base.layers, events: [], overlay: overlay, from: from, to: to,
                              loadedAt: base.loadedAt, isCurrent: false, categories: base.categories ?? [])
        }
        result.from = from
        result.to = to
        result.isCurrent = false
        return result.applyingPreferences(await localPreferences())
    }

    /// Termin aus einer Benachrichtigung nachschlagen: gefunden, gelöscht bzw. nicht mehr sichtbar, oder ohne Verbindung nicht prüfbar.
    public func lookup(_ id: UUID, using client: AuthorizedClient?) async -> CalendarLookup {
        guard let client else { return .unavailable }
        let key = "calendar_event_\(id.key)"
        do throws(APIError) {
            let detail = try await client.calendarEvent(id)
            if let data = try? JSONCoding.encoder.encode(detail) { try? await store.setMeta(key, String(decoding: data, as: UTF8.self)) }
            return .found(detail)
        } catch {
            guard error.status == 404 || error.status == 403 else { return .unavailable }
            try? await store.setMeta(key, "")
            return .gone
        }
    }

    // MARK: Ein- und Ausblenden

    /// Kalender (`id`), Ebene (`layer:planning`) oder Kategorie (`category:{id}`) ein- bzw. ausblenden. Gilt sofort; ohne Verbindung wird es nachgeholt.
    public func setHidden(_ hidden: Bool, key: String, using client: AuthorizedClient?) async {
        var preferences = await localPreferences()
        preferences[key, default: Preference()].hidden = hidden
        await storePreferences(preferences)
        if let client { await sendPendingPreferences(using: client) }
    }

    /// Filter der Baustellenplanung: `mine`, `all` oder `crew:{id}`.
    public func setPlanningFilter(_ filter: String, using client: AuthorizedClient?) async {
        var preferences = await localPreferences()
        preferences["layer:planning", default: Preference()].filter = filter
        await storePreferences(preferences)
        if let client { await sendPendingPreferences(using: client) }
    }

    private func sendPendingPreferences(using client: AuthorizedClient) async {
        var preferences = await localPreferences()
        guard !preferences.isEmpty else { return }
        for (key, preference) in preferences {
            do throws(APIError) {
                try await client.saveCalendarPreference(key, hidden: preference.hidden, filter: preference.filter)
                preferences[key] = nil
            } catch {
                if let status = error.status, status < 500 { preferences[key] = nil }
            }
        }
        await storePreferences(preferences)
    }

    struct Preference: Codable, Equatable {
        var hidden: Bool?
        var filter: String?
    }

    func localPreferences() async -> [String: Preference] {
        guard let text = (try? await store.meta(Self.preferencesKey)) ?? nil, let data = text.data(using: .utf8) else { return [:] }
        return (try? JSONCoding.decoder.decode([String: Preference].self, from: data)) ?? [:]
    }

    private func storePreferences(_ preferences: [String: Preference]) async {
        if let data = try? JSONCoding.encoder.encode(preferences) {
            try? await store.setMeta(Self.preferencesKey, String(decoding: data, as: UTF8.self))
        }
    }

    // MARK: Termine bearbeiten (Outbox)

    /// Termin anlegen oder ändern. Bei Serien: `scope` `occurrence` legt eine Ausnahme als eigenen Termin an.
    @discardableResult
    public func save(_ draft: CalendarEventDraft) async throws(CalendarDraftError) -> UUID {
        if let error = draft.validate() { throw error }
        // Ein Vorkommen bzw. „dieser und alle folgenden“ wird ein eigener Termin mit Bezug zur Serie (neue Kennung).
        let id = draft.scope != .series && draft.seriesId != nil ? UUID.v7(now: now()) : draft.id
        do {
            try await store.save(.calendarEvent, id: id, payload: draft.payload())
        } catch {
            throw .storage
        }
        return id
    }

    /// Termin löschen; bei Serien nur dieses Vorkommen (`occurrence`) oder ab hier (`following`).
    public func delete(_ eventId: UUID, occurrence: String? = nil, scope: CalendarEditScope = .series) async throws {
        if let occurrence, scope != .series {
            try await store.enqueue("calendarEvent.delete", for: .calendarEvent, id: eventId,
                                    payload: ["occurrence": .string(occurrence), "scope": .string(scope.rawValue)])
        } else {
            try await store.delete(.calendarEvent, id: eventId)
        }
    }

    // MARK: Einstellung Einladungen

    static let invitationsKey = "calendar_invitations_enabled"

    private struct SettingsResponse: Decodable, Sendable {
        struct Settings: Decodable, Sendable {
            struct Calendar: Decodable, Sendable { let invitationsEnabled: Bool? }
            let calendar: Calendar?
        }
        let settings: Settings?
    }

    /// Einladungen und Zusagen eingeschaltet? Zuletzt geladener Stand, ohne Angabe aus (wie auf dem Server).
    public func invitationsEnabled() async -> Bool {
        ((try? await store.meta(Self.invitationsKey)) ?? nil) == "true"
    }

    /// Einstellung vom Server holen (`GET settings`) und zwischenspeichern; ohne Verbindung bleibt der gespeicherte Stand.
    @discardableResult
    public func refreshInvitationSetting(using client: AuthorizedClient?) async -> Bool {
        if let client, let response: SettingsResponse = try? await client.get("settings") {
            let enabled = response.settings?.calendar?.invitationsEnabled ?? false
            try? await store.setMeta(Self.invitationsKey, enabled ? "true" : "false")
            return enabled
        }
        return await invitationsEnabled()
    }

    /// Ohne Einladungen keine eigene Antwort (auch nicht aus älteren gespeicherten Ständen).
    static func applyingInvitations(_ events: [CalendarOccurrence], enabled: Bool) -> [CalendarOccurrence] {
        guard !enabled else { return events }
        return events.map { event in
            var event = event
            event.myResponse = nil
            return event
        }
    }

    /// Auf eine Einladung antworten.
    public func respond(_ eventId: UUID, _ response: CalendarResponseChoice, comment: String? = nil) async throws {
        var payload: [String: JSONValue] = ["response": .string(response.rawValue)]
        if let comment, !comment.isEmpty { payload["comment"] = .string(comment) }
        try await store.enqueue("calendarEvent.respond", for: .calendarEvent, id: eventId, payload: payload)
    }

    /// Termin mit allen Angaben (zum Bearbeiten); offline der zuletzt geladene.
    public func detail(_ id: UUID, using client: AuthorizedClient?) async -> CalendarEventDetail? {
        let key = "calendar_event_\(id.key)"
        if let client, let detail = try? await client.calendarEvent(id) {
            if let data = try? JSONCoding.encoder.encode(detail) { try? await store.setMeta(key, String(decoding: data, as: UTF8.self)) }
            return detail
        }
        guard let text = (try? await store.meta(key)) ?? nil, let data = text.data(using: .utf8) else { return nil }
        return try? JSONCoding.decoder.decode(CalendarEventDetail.self, from: data)
    }

    /// Ungesendete Änderungen über den Serverstand legen.
    func withLocalChanges(_ snapshot: Snapshot, calendar: Calendar) async -> Snapshot {
        let preferences = await localPreferences()
        var result = snapshot.applyingPreferences(preferences)
        let invitations = await invitationsEnabled()
        result.invitationsEnabled = invitations
        let operations = ((try? await store.operations()) ?? []).filter { $0.entityType == .calendarEvent && $0.state != .rejected }
        guard !operations.isEmpty else {
            result.events = Self.applyingInvitations(result.events, enabled: invitations)
            return result
        }
        let names = Dictionary(result.calendars.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        let categories = Dictionary(result.categories.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        for operation in operations {
            switch operation.type {
            case "calendarEvent.save":
                let payload = operation.payload
                let seriesId = payload["seriesId"]?.string.flatMap(UUID.init(uuidString:))
                let occurrenceDate = payload["occurrenceDate"]?.string
                result.events.removeAll { $0.eventId == operation.entityId }
                if let seriesId, let occurrenceDate {
                    // „Dieser und alle folgenden“: die alte Serie endet davor.
                    let following = payload["scope"]?.string == CalendarEditScope.following.rawValue
                    result.events.removeAll {
                        $0.eventId == seriesId && (following ? ($0.occurrenceDate ?? "") >= occurrenceDate : $0.occurrenceDate == occurrenceDate)
                    }
                }
                guard let calendarId = payload["calendarId"]?.string.flatMap(UUID.init(uuidString:)),
                      let start = payload["start"]?.string, let end = payload["end"]?.string else { continue }
                let info = names[calendarId]
                var occurrence = CalendarOccurrence(eventId: operation.entityId, start: start, end: end, allDay: payload["allDay"]?.bool ?? false,
                                                    title: payload["title"]?.string ?? "Termin", location: payload["location"]?.string,
                                                    calendarId: calendarId, calendarName: info?.name ?? "Kalender",
                                                    calendarColor: info?.shownColor ?? "#0A6ED1", canEdit: true, color: payload["color"]?.string,
                                                    version: Int64(payload["expectedVersion"]?.number ?? 0))
                occurrence.description = payload["description"]?.string
                occurrence.reminderMinutes = payload["reminderMinutes"]?.array?.compactMap { value in value.number.map { Int($0) } }
                occurrence.bauakteId = payload["bauakteId"]?.string.flatMap(UUID.init(uuidString:))
                if let categoryId = payload["categoryId"]?.string.flatMap(UUID.init(uuidString:)) {
                    occurrence.categoryId = categoryId
                    occurrence.categoryName = categories[categoryId]?.name
                    occurrence.categoryColor = categories[categoryId]?.color
                }
                result.events.append(occurrence)
            case "calendarEvent.delete":
                if let occurrence = operation.payload["occurrence"]?.string, operation.payload["scope"]?.string == "occurrence" {
                    result.events.removeAll { $0.eventId == operation.entityId && $0.occurrenceDate == occurrence }
                } else if let occurrence = operation.payload["occurrence"]?.string, operation.payload["scope"]?.string == "following" {
                    result.events.removeAll { $0.eventId == operation.entityId && ($0.occurrenceDate ?? "") >= occurrence }
                } else {
                    result.events.removeAll { $0.eventId == operation.entityId }
                }
            case "calendarEvent.respond":
                for index in result.events.indices where result.events[index].eventId == operation.entityId {
                    result.events[index].myResponse = operation.payload["response"]?.string
                }
            default:
                break
            }
        }
        result.events = Self.applyingInvitations(result.events, enabled: invitations)
        return result
    }

    /// Noch nicht übertragene Termine (für die Kennzeichnung „wird übertragen“).
    public func pendingEventIds() async -> Set<UUID> {
        Set(((try? await store.operations()) ?? []).filter { $0.entityType == .calendarEvent && $0.state != .rejected }.map(\.entityId))
    }

    // MARK: Speicher

    static let metaKey = "calendar_snapshots"
    static let preferencesKey = "calendar_preferences"
    /// Höchstens so viele Zeiträume behalten (etwa ein Jahr in Monaten; die Übersicht lädt monatsweise nach).
    static let keptRanges = 12

    struct Stored: Codable {
        let from: String
        let to: String
        let calendars: [CalendarInfo]
        let layers: [CalendarLayer]
        let events: [CalendarOccurrence]
        let overlay: CalendarOverlay?
        let loadedAt: Date
        var categories: [CalendarCategory]? = nil
    }

    private func save(_ snapshot: Snapshot) async {
        var stored: [Stored] = []
        if let text = (try? await store.meta(Self.metaKey)) ?? nil, let data = text.data(using: .utf8) {
            stored = (try? JSONCoding.decoder.decode([Stored].self, from: data)) ?? []
        }
        stored.removeAll { $0.from == snapshot.from && $0.to == snapshot.to }
        stored.insert(Stored(from: snapshot.from, to: snapshot.to, calendars: snapshot.calendars, layers: snapshot.layers, events: snapshot.events,
                             overlay: snapshot.overlay, loadedAt: snapshot.loadedAt, categories: snapshot.categories), at: 0)
        // Kalender und Ebenen gelten überall: in allen Zeiträumen den neuesten Stand.
        stored = stored.prefix(Self.keptRanges).map {
            Stored(from: $0.from, to: $0.to, calendars: snapshot.calendars, layers: snapshot.layers, events: $0.events, overlay: $0.overlay,
                   loadedAt: $0.loadedAt, categories: snapshot.categories)
        }
        if let data = try? JSONCoding.encoder.encode(stored) {
            try? await store.setMeta(Self.metaKey, String(decoding: data, as: UTF8.self))
        }
    }
}

/// Ergebnis von `CalendarAgenda.lookup`.
public enum CalendarLookup: Sendable {
    case found(CalendarEventDetail)
    /// Gelöscht oder für den Benutzer nicht mehr sichtbar.
    case gone
    /// Ohne Verbindung oder Serverfehler: nicht entscheidbar.
    case unavailable
}

/// Termin aus einer Benachrichtigung im Kalender finden (am angegebenen Tag, sonst das nächstgelegene Vorkommen).
public enum CalendarFocus {
    public static func entry(in entries: [CalendarEntry], eventId: UUID, day: Date?, calendar: Calendar = .current) -> CalendarEntry? {
        let matching = entries.filter { $0.occurrence?.eventId == eventId }
        if let day, let hit = matching.first(where: { $0.touches(day: day, calendar: calendar) }) { return hit }
        guard let day else { return matching.min { $0.start < $1.start } }
        return matching.min { abs($0.start.timeIntervalSince(day)) < abs($1.start.timeIntervalSince(day)) }
    }
}

extension CalendarAgenda.Snapshot {
    /// Noch nicht übertragene Einstellungen (offline umgeschaltet) darüberlegen.
    func applyingPreferences(_ preferences: [String: CalendarAgenda.Preference]) -> Self {
        guard !preferences.isEmpty else { return self }
        var copy = self
        copy.calendars = calendars.map { info in
            guard let hidden = preferences[info.id.key]?.hidden else { return info }
            var changed = info
            changed.hidden = hidden
            return changed
        }
        copy.layers = layers.map { layer in
            guard let preference = preferences[layer.preferenceKey] else { return layer }
            var changed = CalendarLayer(key: layer.key, name: layer.name, color: layer.color, hidden: preference.hidden ?? layer.hidden,
                                        filter: preference.filter ?? layer.filter, available: layer.available, canSeeAll: layer.canSeeAll)
            changed.hint = layer.hint
            return changed
        }
        copy.categories = categories.map { category in
            guard let hidden = preferences[category.preferenceKey]?.hidden else { return category }
            var changed = category
            changed.hidden = hidden
            return changed
        }
        return copy
    }
}

public enum CalendarDraftError: Error, Equatable, Sendable {
    case missingTitle
    case missingCalendar
    case endBeforeStart
    case storage

    public var message: String {
        switch self {
        case .missingTitle: "Bitte einen Titel eingeben."
        case .missingCalendar: "Bitte einen Kalender wählen."
        case .endBeforeStart: "Das Ende liegt vor dem Beginn."
        case .storage: "Der Termin konnte auf dem Gerät nicht gespeichert werden."
        }
    }
}

/// Eingaben zum Anlegen oder Ändern eines Termins (`calendarEvent.save`, wie `PUT calendar/events/{id}`).
public struct CalendarEventDraft: Equatable, Sendable {
    public var id: UUID
    public var calendarId: UUID?
    public var title = ""
    public var location = ""
    public var notes = ""
    public var allDay = false
    public var start: Date
    public var end: Date
    public var kind = "appointment"
    public var color: String?
    /// Kategorie (Farbe der Kachel ohne eigene Farbe).
    public var categoryId: UUID?
    public var reminderMinutes: [Int] = [15]
    public var bauakteId: UUID?
    /// Beim Ändern unverändert übernommen.
    public var participantUserIds: [UUID] = []
    public var crewIds: [UUID] = []
    public var externalAttendees: [String] = []
    public var recurrence: CalendarRecurrence?
    public var expectedVersion: Int64?
    public var seriesId: UUID?
    public var occurrenceDate: String?
    public var scope: CalendarEditScope = .series
    /// Ganze Serie aus einem späteren Vorkommen bearbeitet: Beginn dieses Vorkommens und erster Termin der Serie. Gespeichert
    /// wird der erste Termin, um dieselbe Änderung verschoben (wie im Web), damit frühere Termine der Serie erhalten bleiben.
    public var occurrenceStart: Date?
    public var seriesStart: Date?
    public var calendar: Calendar = .current

    public init(id: UUID = UUID.v7(), calendarId: UUID?, start: Date, end: Date, allDay: Bool = false, calendar: Calendar = .current) {
        self.id = id
        self.calendarId = calendarId
        self.start = start
        self.end = end
        self.allDay = allDay
        self.calendar = calendar
    }

    /// Bestehenden Termin bearbeiten (alle Angaben aus dem Detail, damit nichts verloren geht).
    public init(editing detail: CalendarEventDetail, occurrence: CalendarOccurrence? = nil, scope: CalendarEditScope = .series,
                calendar: Calendar = .current) {
        let start = LocalDateTime.date(occurrence?.start ?? detail.start, calendar: calendar) ?? Date()
        let end = LocalDateTime.date(occurrence?.end ?? detail.end, calendar: calendar) ?? start
        self.init(id: detail.id, calendarId: detail.calendarId, start: start,
                  end: detail.allDay ? calendar.date(byAdding: .day, value: -1, to: end) ?? end : end, allDay: detail.allDay, calendar: calendar)
        title = detail.title
        location = detail.location ?? ""
        notes = detail.description ?? ""
        kind = detail.kind
        color = detail.color
        categoryId = detail.categoryId
        reminderMinutes = detail.reminderMinutes ?? []
        bauakteId = detail.bauakteId
        participantUserIds = detail.participantUserIds
        crewIds = detail.crewIds
        externalAttendees = detail.externalAttendees ?? []
        recurrence = detail.recurrence
        expectedVersion = detail.version
        if let occurrence, occurrence.isRecurring, scope != .series {
            seriesId = detail.id
            occurrenceDate = occurrence.occurrenceDate
            self.scope = scope
            // Nur dieser Termin wiederholt sich nicht; „dieser und alle folgenden“ behält die Regel (änderbar).
            if scope == .occurrence { recurrence = nil }
        } else if let occurrence, occurrence.isRecurring, let first = LocalDateTime.date(detail.start, calendar: calendar), first != start {
            occurrenceStart = start
            seriesStart = first
        }
    }

    /// Beginn und Ende zum Speichern: bei der ganzen Serie aus einem späteren Vorkommen der erste Termin, um die Änderung
    /// verschoben (Tage und Uhrzeit), sonst unverändert.
    func seriesShifted() -> (start: Date, end: Date) {
        guard scope == .series, let occurrenceStart, let seriesStart else { return (start, end) }
        let days = calendar.dateComponents([.day], from: calendar.startOfDay(for: occurrenceStart), to: calendar.startOfDay(for: start)).day ?? 0
        let firstDay = calendar.date(byAdding: .day, value: days, to: calendar.startOfDay(for: seriesStart)) ?? seriesStart
        let time = calendar.dateComponents([.hour, .minute], from: start)
        let shiftedStart = calendar.date(bySettingHour: time.hour ?? 0, minute: time.minute ?? 0, second: 0, of: firstDay) ?? firstDay
        if allDay {
            let length = calendar.dateComponents([.day], from: calendar.startOfDay(for: start), to: calendar.startOfDay(for: end)).day ?? 0
            return (shiftedStart, calendar.date(byAdding: .day, value: length, to: shiftedStart) ?? shiftedStart)
        }
        return (shiftedStart, shiftedStart.addingTimeInterval(end.timeIntervalSince(start)))
    }

    public func validate() -> CalendarDraftError? {
        if title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { return .missingTitle }
        if calendarId == nil { return .missingCalendar }
        if allDay ? calendar.startOfDay(for: end) < calendar.startOfDay(for: start) : end < start { return .endBeforeStart }
        return nil
    }

    /// Nutzdaten der Operation. Ganztägig: Ende exklusiv am Folgetag 00:00.
    public func payload() -> [String: JSONValue] {
        let startText: String
        let endText: String
        let (start, end) = seriesShifted()
        if allDay {
            let first = calendar.startOfDay(for: start)
            let last = calendar.date(byAdding: .day, value: 1, to: calendar.startOfDay(for: end)) ?? first
            startText = LocalDateTime.string(first, calendar: calendar)
            endText = LocalDateTime.string(last, calendar: calendar)
        } else {
            startText = LocalDateTime.string(start, calendar: calendar)
            endText = LocalDateTime.string(end, calendar: calendar)
        }
        func text(_ value: String) -> JSONValue {
            let trimmed = value.trimmingCharacters(in: .whitespacesAndNewlines)
            return trimmed.isEmpty ? .null : .string(trimmed)
        }
        var payload: [String: JSONValue] = [
            "calendarId": JSONValue(calendarId), "title": .string(title.trimmingCharacters(in: .whitespacesAndNewlines)),
            "location": text(location), "description": text(notes), "kind": .string(kind), "color": JSONValue(color), "categoryId": JSONValue(categoryId),
            "allDay": .bool(allDay), "start": .string(startText), "end": .string(endText),
            "participantUserIds": .array(participantUserIds.map { JSONValue($0) }), "crewIds": .array(crewIds.map { JSONValue($0) }),
            "bauakteId": JSONValue(bauakteId), "externalAttendees": .array(externalAttendees.map(JSONValue.string)),
            "reminderMinutes": .array(reminderMinutes.sorted().map { .number(Double($0)) }), "scope": .string(scope.rawValue),
        ]
        if scope != .occurrence {
            // Immer mitsenden (auch „Nie“): sonst behielte „dieser und alle folgenden“ die alte Regel.
            let recurrence = recurrence ?? .none
            var rule: [String: JSONValue] = ["frequency": .string(recurrence.frequency), "interval": .number(Double(recurrence.interval ?? 1))]
            if recurrence.frequency != "none" {
                if let weekdays = recurrence.weekdays { rule["weekdays"] = .array(weekdays.map(JSONValue.string)) }
                if let until = recurrence.until { rule["until"] = .string(until) }
                if let count = recurrence.count { rule["count"] = .number(Double(count)) }
            }
            payload["recurrence"] = .object(rule)
        }
        if let expectedVersion, scope == .series { payload["expectedVersion"] = .number(Double(expectedVersion)) }
        if let seriesId { payload["seriesId"] = JSONValue(seriesId) }
        if let occurrenceDate { payload["occurrenceDate"] = .string(occurrenceDate) }
        return payload
    }
}

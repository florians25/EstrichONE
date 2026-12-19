import EstrichCore
import Foundation

/// Kalender im Demomodus: persönlicher Kalender, Firmenkalender, Kundentermine, Kolonne und Ressource mit Beispielterminen
/// rund um heute (heute fünf gleichzeitige Termine), dazu die Baustellenplanung und Abwesenheiten als Ebenen.
/// Änderungen aus der App (`calendarEvent.save`, `.delete`, `.respond`) erscheinen beim nächsten Laden.
final class DemoCalendar {
    private static func id(_ number: Int) -> String { String(format: "0193a1b2-ca00-7000-8000-00000000%04d", number) }

    /// Wert oder `null`.
    private static func value(_ text: String?) -> Any {
        if let text { return text }
        return NSNull()
    }

    private struct Info {
        let id: String
        let name: String
        let color: String
        let kind: String
        let canEdit: Bool
        var hidden = false
    }

    private var calendars: [Info] = [
        Info(id: id(1), name: "Mein Kalender", color: "#0A6ED1", kind: "personal", canEdit: true),
        Info(id: id(2), name: "Firmenkalender", color: "#188918", kind: "shared", canEdit: true),
        Info(id: id(3), name: "Kundentermine", color: "#C0399F", kind: "shared", canEdit: true),
        Info(id: id(4), name: "Kolonne Huber", color: "#6C32A9", kind: "crew", canEdit: true),
        Info(id: id(5), name: "Estrichpumpe 1", color: "#7A5B45", kind: "resource", canEdit: false),
    ]
    /// Kategorien wie ab Werk auf dem Server (Name, Farbe).
    private var categories: [(id: String, name: String, color: String, hidden: Bool)] = [
        (id(901), "Baustelle", "#188918", false), (id(902), "Besprechung", "#0064D9", false), (id(903), "Büro", "#5D6D7E", false),
        (id(904), "Kundentermin", "#E76500", false), (id(905), "Urlaub", "#00838F", false), (id(906), "Privat", "#7800A4", false),
    ]
    private var layerHidden = ["planning": false, "absences": true]
    private var planningFilter = "mine"
    private var events: [[String: Any]] = []
    private var counter = 100
    private let userId: String

    init(userId: String) {
        self.userId = userId
        let calendar = Calendar.current
        let today = calendar.startOfDay(for: .now)
        func at(_ offset: Int, _ hour: Int, _ minute: Int = 0) -> Date {
            let day = calendar.date(byAdding: .day, value: offset, to: today) ?? today
            return calendar.date(bySettingHour: hour, minute: minute, second: 0, of: day) ?? day
        }
        // Heute: fünf Termine zur selben Zeit (wie im Büro üblich), dazu Messe ganztägig über zwei Tage.
        add(1, "Baubesprechung Neubau Kindertagesstätte Sonnenhof mit Architekturbüro und Bauleitung", at(0, 8), at(0, 10), calendar: 2, location: "Baustelle Kita Sonnenhof")
        add(2, "Aufmaß Hallenboden Gewerbering einschließlich Feuchtemessung", at(0, 8, 30), at(0, 10), calendar: 1, location: "Gewerbering 3, Ergolding",
            bauakte: ("0193a1b2-0000-7000-8000-0000000b0001", "2026-090", "Halle Gewerbering"))
        add(3, "Kundentermin Musterhaus Familie Beispiel, Bemusterung Bodenaufbau", at(0, 9), at(0, 10), calendar: 3, location: "Musterstraße 12, Landshut",
            response: "needsAction", participants: ["Max Huber", "Anna Berger"],
            notes: "Muster für Fließestrich und Trittschalldämmung mitbringen. Bauherr wünscht Angebot bis Ende der Woche.")
        add(4, "Lieferung Fließestrich CA-F5 per Silozug für Bauabschnitt Nord", at(0, 9), at(0, 11), calendar: 5)
        add(5, "Telefonat Architekturbüro wegen Dehnungsfugen im Erdgeschoss", at(0, 9, 30), at(0, 10, 30), calendar: 1)
        add(10, "Rückruf Statiker zur Lastannahme im Dachgeschoss", at(0, 11, 30), at(0, 11, 45), calendar: 1)
        // Überlappung wie im Google Kalender: langer Termin, darin ein kurzer (daneben), dann ein späterer (eingerückt darüber).
        add(11, "Estrichabnahme Bürogebäude Nordring mit Bauherr und Sachverständigem", at(0, 12), at(0, 15), calendar: 2, location: "Nordring 8, Landshut")
        add(6, "Werkstatt Sprinter", at(0, 12, 30), at(0, 13, 30), calendar: 4)
        add(12, "Weihnachtsfeier Vorbereitung Kolonne Nord", at(0, 14, 5), at(0, 15, 5), calendar: 3)
        add(13, "Heizestrichverlegung Einfamilienhaus Hofmark", at(1, 8), at(1, 16), calendar: 5, location: "Hofmark 4, Altdorf")
        add(7, "Fachmesse Bodenbau", at(0, 0), at(2, 0), calendar: 2, allDay: true)
        add(8, "Angebot Wohnanlage besprechen", at(0, 15, 30), at(0, 16, 15), calendar: 2, response: "accepted")
        // Frühbesprechung als Serie an Werktagen.
        for offset in -40 ... 70 {
            let date = at(offset, 7, 15)
            let weekday = calendar.component(.weekday, from: date)
            guard weekday != 1, weekday != 7 else { continue }
            add(9, "Frühbesprechung", date, at(offset, 7, 45), calendar: 4, recurring: CalendarDay.string(date))
        }
        // Weitere Termine im Monat.
        let samples: [(Int, Int, Int, String, Int)] = [
            (1, 10, 11, "Bemusterung Bodenbelag", 3), (1, 14, 15, "Abnahme Estrich EG", 2), (2, 9, 10, "Zahnarzt", 1),
            (3, 8, 12, "Schulung Fließestrich", 2), (3, 13, 14, "Kundentermin Familie Berger", 3), (4, 11, 12, "Rückruf Lieferant", 1),
            (-1, 9, 10, "Baustellenbegehung Halle", 2), (-1, 14, 16, "Wartung Estrichpumpe", 5), (-2, 10, 11, "Kundentermin Weber", 3),
            (6, 9, 11, "Bauherrengespräch Neubau", 3), (7, 8, 9, "Feuchtemessung Wohnanlage", 2), (8, 13, 15, "Teambesprechung", 2),
            (10, 10, 11, "Kundentermin Schreinerei", 3), (13, 9, 10, "Jahresgespräch", 1), (15, 8, 16, "Fortbildung Heizestrich", 2),
            (-6, 9, 10, "Abnahme Kita", 2), (-8, 13, 14, "Kundentermin Huber", 3), (20, 10, 12, "Messe Nachbereitung", 2),
        ]
        for (index, sample) in samples.enumerated() {
            add(20 + index, sample.3, at(sample.0, sample.1), at(sample.0, sample.2), calendar: sample.4)
        }
        add(60, "Betriebsurlaub", at(24, 0), at(29, 0), calendar: 2, allDay: true)
    }

    private func add(_ number: Int, _ title: String, _ start: Date, _ end: Date, calendar: Int, location: String? = nil, allDay: Bool = false,
                     response: String? = nil, recurring: String? = nil, participants: [String] = [], notes: String? = nil,
                     bauakte: (id: String, number: String, title: String)? = nil) {
        let info = calendars[calendar - 1]
        // Kategorie nach dem Titel, wie man sie im Büro vergeben würde.
        let category: Int? = title.hasPrefix("Kundentermin") ? 3 : title.hasPrefix("Baubesprechung") || title.hasPrefix("Teambesprechung") ? 1
            : title.hasPrefix("Zahnarzt") ? 5 : nil
        events.append(categoryFields(category.map { categories[$0].id }).merging([
            "eventId": Self.id(1000 + number), "occurrenceDate": Self.value(recurring), "start": LocalDateTime.string(start),
            "end": LocalDateTime.string(end), "allDay": allDay, "title": title, "location": Self.value(location), "description": Self.value(notes),
            "kind": "appointment", "color": NSNull(), "calendarId": info.id, "calendarName": info.name, "calendarColor": info.color,
            "isRecurring": recurring != nil, "canEdit": info.canEdit,
            "participants": participants.enumerated().map { index, name in ["id": Self.id(700 + index), "name": name] } as [Any],
            "crews": [] as [Any], "people": [] as [Any],
            "bauakteId": Self.value(bauakte?.id), "bauakteNumber": Self.value(bauakte?.number), "bauakteTitle": Self.value(bauakte?.title),
            "version": 1, "myResponse": Self.value(response),
            "externalAttendeeCount": 0, "reminderMinutes": [15],
        ]) { _, new in new })
    }

    /// Kategorie eines Termins (`categoryId`, Name und Farbe) oder leer.
    private func categoryFields(_ id: String?) -> [String: Any] {
        guard let category = categories.first(where: { $0.id == id?.lowercased() }) else {
            return ["categoryId": NSNull(), "categoryName": NSNull(), "categoryColor": NSNull()]
        }
        return ["categoryId": category.id, "categoryName": category.name, "categoryColor": category.color]
    }

    /// `GET calendar/categories`.
    func categoryList() -> [[String: Any]] {
        categories.enumerated().map { index, category in
            ["id": category.id, "name": category.name, "color": category.color, "sortOrder": (index + 1) * 10, "isActive": true, "version": 1,
             "hidden": category.hidden, "usageCount": 0]
        }
    }

    func calendarList() -> [[String: Any]] {
        calendars.enumerated().map { index, info in
            ["id": info.id, "name": info.name, "description": NSNull(), "color": info.color, "kind": info.kind,
             "ownerUserId": Self.value(info.kind == "personal" ? userId : nil), "sortOrder": index, "isActive": true, "canEdit": info.canEdit, "version": 1,
             "access": info.canEdit ? "edit" : "read", "hidden": info.hidden, "displayColor": NSNull(), "ownerName": NSNull()]
        }
    }

    func layers() -> [[String: Any]] {
        [
            ["key": "planning", "name": "Baustellenplanung", "color": "#E9730C", "hidden": layerHidden["planning"] ?? false, "filter": planningFilter,
             "available": true, "canSeeAll": true, "hint": NSNull(), "colorBy": "bauakte", "canPlan": true],
            ["key": "absences", "name": "Abwesenheiten", "color": "#8396A8", "hidden": layerHidden["absences"] ?? true, "filter": NSNull(),
             "available": true, "canSeeAll": true, "hint": NSNull()],
        ]
    }

    func eventList() -> [[String: Any]] { events }

    // MARK: Abo-Adressen (iCal)

    private var feeds: [[String: Any]] = []

    /// Wie der Server: die Adresse nur in der Antwort auf Erzeugen und Neuerzeugen, in der Liste nie.
    func feedList() -> [[String: Any]] {
        feeds.map { feed in
            var listed = feed
            listed["url"] = NSNull()
            listed["webcalUrl"] = NSNull()
            return listed
        }
    }

    private func address() -> (url: String, webcal: String) {
        counter += 1
        let token = (UUID().uuidString + UUID().uuidString).replacingOccurrences(of: "-", with: "").prefix(43)
        let path = "estrichone.example/api/v1/public/calendar-feeds/\(token).ics"
        return ("https://\(path)", "webcal://\(path)")
    }

    func createFeed(_ body: [String: Any]) -> [String: Any] {
        let ids = (body["calendarIds"] as? [String] ?? []).map { $0.lowercased() }
        let planning = body["includePlanning"] as? Bool ?? false
        let names = calendars.filter { ids.contains($0.id) }.map(\.name)
        let label = (body["name"] as? String).flatMap { $0.isEmpty ? nil : $0 }
        let (url, webcal) = address()
        let feed: [String: Any] = [
            "id": Self.id(9000 + counter), "calendarId": Self.value(ids.first), "layer": NSNull(),
            "name": label ?? (names + (planning ? ["Meine Einsätze"] : [])).joined(separator: ", "),
            "createdAt": APIDate.format(Date()), "lastAccessAt": NSNull(), "url": url, "webcalUrl": webcal, "calendarIds": ids,
            "includePlanning": planning, "label": Self.value(label), "calendarNames": names,
        ]
        feeds.append(feed)
        return feed
    }

    func rotateFeed(_ id: String) -> [String: Any]? {
        guard let index = feeds.firstIndex(where: { $0["id"] as? String == id }) else { return nil }
        let (url, webcal) = address()
        feeds[index]["url"] = url
        feeds[index]["webcalUrl"] = webcal
        feeds[index]["lastAccessAt"] = NSNull()
        return feeds[index]
    }

    func revokeFeed(_ id: String) -> Bool {
        guard let index = feeds.firstIndex(where: { $0["id"] as? String == id }) else { return false }
        feeds.remove(at: index)
        return true
    }

    /// `GET calendar/search?q=`: Titel oder Ort enthält den Begriff, ohne Serientermine, nach Beginn.
    func search(_ query: String) -> [[String: Any]] {
        let needle = query.trimmingCharacters(in: .whitespaces).lowercased()
        guard needle.count >= 2 else { return [] }
        return events.filter { event in
            (event["isRecurring"] as? Bool) != true
                && [event["title"], event["location"]].contains { ($0 as? String)?.lowercased().contains(needle) == true }
        }
        .sorted { ($0["start"] as? String ?? "") < ($1["start"] as? String ?? "") }
    }

    func detail(_ id: String) -> [String: Any]? {
        guard let event = events.first(where: { ($0["eventId"] as? String) == id }) else { return nil }
        var detail = event
        detail["id"] = id
        detail["participantUserIds"] = [] as [Any]
        detail["crewIds"] = [] as [Any]
        // Frühbesprechung als Serie an Werktagen (Montag bis Freitag).
        detail["recurrence"] = (event["isRecurring"] as? Bool) == true
            ? ["frequency": "weekly", "interval": 1, "weekdays": ["monday", "tuesday", "wednesday", "thursday", "friday"]] as [String: Any]
            : ["frequency": "none", "interval": 1] as [String: Any]
        detail["exceptionDates"] = [] as [Any]
        detail["seriesId"] = NSNull()
        detail["attendees"] = [] as [Any]
        detail["externalAttendees"] = [] as [Any]
        return detail
    }

    func overlay() -> [String: Any] {
        let calendar = Calendar.current
        let today = calendar.startOfDay(for: .now)
        var items: [[String: Any]] = []
        for offset in -40 ... 70 {
            guard let day = calendar.date(byAdding: .day, value: offset, to: today) else { continue }
            let weekday = calendar.component(.weekday, from: day)
            guard weekday != 1, weekday != 7 else { continue }
            let key = CalendarDay.string(day)
            func time(_ hour: Int) -> String { LocalDateTime.string(calendar.date(bySettingHour: hour, minute: 0, second: 0, of: day) ?? day) }
            items.append(["layer": "planning", "id": Self.id(3000 + offset + 100), "title": "2026-090 Halle Gewerbering",
                          "subtitle": "Kolonne Huber, Fließestrich einbringen", "day": key, "start": time(7), "end": time(15), "allDay": false,
                          "color": "#0064D9", "bauakteId": "0193a1b2-0000-7000-8000-0000000b0001", "bauakteNumber": "2026-090",
                          "bauakteTitle": "Halle Gewerbering", "address": "Gewerbering 3, 84030 Ergolding", "crewId": NSNull(), "crewName": "Kolonne Huber",
                          "people": [["id": userId, "name": "Max Huber"], ["id": "0193a1b2-0000-7000-8000-00000000bbbb", "name": "Lukas Brandl"]],
                          "resources": ["Sprinter", "Estrichpumpe 1"], "activity": "Fließestrich einbringen", "kind": "screed", "mine": true,
                          "warnings": [] as [Any], "notes": NSNull(), "editable": true, "startTime": "07:00:00", "endTime": "15:00:00"])
            if offset % 2 == 0 {
                items.append(["layer": "planning", "id": Self.id(4000 + offset + 100), "title": "2026-094 Wohnanlage Am Bach",
                              "subtitle": "Kolonne Maier, Dämmung verlegen", "day": key, "start": time(7), "end": time(12), "allDay": false,
                              "color": "#188918", "bauakteId": NSNull(), "people": [] as [Any], "resources": [] as [Any], "mine": false,
                              "warnings": [] as [Any], "editable": true, "startTime": "07:00:00", "endTime": "12:00:00"])
            }
            if (0 ... 4).contains(offset) {
                items.append(["layer": "absences", "id": Self.id(5000 + offset + 100), "title": "Urlaub Lukas Brandl", "day": key,
                              "start": time(0), "end": LocalDateTime.string(calendar.date(byAdding: .day, value: 1, to: day) ?? day), "allDay": true,
                              "color": "#8396A8", "people": [] as [Any], "resources": [] as [Any], "mine": false, "warnings": [] as [Any]])
            }
        }
        let from = CalendarDay.string(calendar.date(byAdding: .day, value: -40, to: today) ?? today)
        let to = CalendarDay.string(calendar.date(byAdding: .day, value: 70, to: today) ?? today)
        return ["from": from, "to": to, "planningFilter": "all", "planningAvailable": true, "absencesAvailable": true, "items": items,
                "holidays": [] as [Any]]
    }

    /// `PUT calendar/preferences/{key}`.
    func savePreference(_ key: String, body: [String: Any]) {
        if key.hasPrefix("category:") {
            if let index = categories.firstIndex(where: { $0.id == key.dropFirst(9).lowercased() }), let hidden = body["hidden"] as? Bool {
                categories[index].hidden = hidden
            }
        } else if key.hasPrefix("layer:") {
            let layer = String(key.dropFirst(6))
            if let hidden = body["hidden"] as? Bool { layerHidden[layer] = hidden }
            if let filter = body["filter"] as? String, layer == "planning" { planningFilter = filter }
        } else if let index = calendars.firstIndex(where: { $0.id == key.lowercased() }), let hidden = body["hidden"] as? Bool {
            calendars[index].hidden = hidden
        }
    }

    /// Operationen der Synchronisation.
    func apply(type: String, id: String, payload: [String: Any]) -> [String: Any] {
        switch type {
        case "calendarEvent.save":
            events.removeAll { ($0["eventId"] as? String) == id && ($0["isRecurring"] as? Bool) != true }
            if let series = payload["seriesId"] as? String, let occurrence = payload["occurrenceDate"] as? String {
                events.removeAll { ($0["eventId"] as? String) == series && ($0["occurrenceDate"] as? String) == occurrence }
            }
            let info = calendars.first { $0.id == (payload["calendarId"] as? String)?.lowercased() } ?? calendars[0]
            var event: [String: Any] = [
                "eventId": id, "occurrenceDate": NSNull(), "start": payload["start"] ?? "", "end": payload["end"] ?? "",
                "allDay": payload["allDay"] ?? false, "title": payload["title"] ?? "Termin", "location": payload["location"] ?? NSNull(),
                "description": payload["description"] ?? NSNull(), "kind": payload["kind"] ?? "appointment", "color": NSNull(),
                "calendarId": info.id, "calendarName": info.name, "calendarColor": info.color, "isRecurring": false, "canEdit": true,
                "participants": [] as [Any], "crews": [] as [Any], "people": [] as [Any], "bauakteId": NSNull(), "bauakteNumber": NSNull(),
                "bauakteTitle": NSNull(), "myResponse": NSNull(), "externalAttendeeCount": 0, "reminderMinutes": payload["reminderMinutes"] ?? [] as [Any],
            ]
            event.merge(categoryFields(payload["categoryId"] as? String)) { _, new in new }
            counter += 1
            event["version"] = counter
            events.append(event)
            return detail(id) ?? event
        case "calendarEvent.delete":
            if let occurrence = payload["occurrence"] as? String, (payload["scope"] as? String) == "occurrence" {
                events.removeAll { ($0["eventId"] as? String) == id && ($0["occurrenceDate"] as? String) == occurrence }
            } else if let occurrence = payload["occurrence"] as? String, (payload["scope"] as? String) == "following" {
                events.removeAll { ($0["eventId"] as? String) == id && (($0["occurrenceDate"] as? String) ?? "") >= occurrence }
            } else {
                events.removeAll { ($0["eventId"] as? String) == id }
            }
            return [:]
        case "calendarEvent.respond":
            for index in events.indices where (events[index]["eventId"] as? String) == id {
                events[index]["myResponse"] = payload["response"] ?? NSNull()
            }
            return detail(id) ?? [:]
        default:
            return [:]
        }
    }
}

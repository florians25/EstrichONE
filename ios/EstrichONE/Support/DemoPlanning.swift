import EstrichCore
import Foundation

/// Planung im Demomodus: Kolonnen, Mitarbeiter, Fahrzeuge und Einsätze im Arbeitsspeicher. Beantwortet dieselben
/// Endpunkte wie der Server (`/planning/day`, `/planning/batch`, Reihenfolge, Tausch, Vorrat, Fahrzeuge), damit sich
/// „Wer fährt wohin“ und die Schnelldisposition ohne Server ausprobieren lassen. Aufruf nur unter der Sperre des FakeServers.
final class DemoPlanning {
    private struct Site {
        let number: String
        let title: String
        let address: String
        let latitude: Double?
        let longitude: Double?
        let contactName: String?
        let contactPhone: String?
        let city: String
        let area: Double
        let status: String
    }

    private struct Crew {
        let id: String
        let name: String
        let color: String
        let leader: String
        var members: [String]
        var vehicles: [String]
    }

    private struct Assignment {
        var day: String
        var crewId: String?
        let bauakteId: String
        var start: String?
        var end: String?
        var activity: String
        var notes: String?
        var sequence: Int
        var version: Int
        /// Tagesbesetzung des Einsatzes; `nil` = Besetzung der Kolonne an dem Tag (Vorbesetzung bzw. Stammbesetzung).
        var staff: [String]? = nil
    }

    private static func id(_ number: Int) -> String { String(format: "0193a1b2-de00-7000-8000-00000000%04d", number) }

    private let people: [String: String] = [
        DemoContent.userId: "Max Huber", id(4002): "Lukas Brandl", id(4003): "Anna Koller", id(4004): "Tobias Lang",
        id(4005): "Emre Kaya", id(4006): "Jonas Wirth", id(4007): "Felix Gruber", id(4008): "Stefan Moser",
    ]
    private let vehicles: [String: (name: String, kind: String, identifier: String?)] = [
        id(5001): ("Estrichpumpe 1", "machine", "Mixokret M3"), id(5002): ("Sprinter LA-EO 12", "vehicle", "LA-EO 12"),
        id(5003): ("Pritsche LA-EO 7", "vehicle", "LA-EO 7"), id(5004): ("Estrichpumpe 2", "machine", "Brinkmann 450"),
    ]
    private let sites: [String: Site] = [
        DemoContent.efh: Site(number: "2026-041", title: "EFH Schneider, Neubau", address: "Ahornweg 3, 84028 Landshut", latitude: 48.5372,
                              longitude: 12.1521, contactName: "Herr Schneider", contactPhone: "0171 2345678", city: "Landshut", area: 142.5,
                              status: "inProgress"),
        DemoContent.halle: Site(number: "2026-042", title: "Halle Gewerbering", address: "Gewerbering 3, 84030 Ergolding", latitude: nil,
                                longitude: nil, contactName: "Bauleitung Huber Bau", contactPhone: "0871 4711", city: "Ergolding", area: 860,
                                status: "planned"),
        DemoContent.praxis: Site(number: "2026-038", title: "Praxis Dr. Maier, Sanierung", address: "Altstadt 12, 84028 Landshut", latitude: nil,
                                 longitude: nil, contactName: "Dr. Maier", contactPhone: "0871 22 33 4", city: "Landshut", area: 96, status: "drying"),
        DemoContent.isarpark: Site(number: "2026-044", title: "MFH Isarpark, Haus B", address: "Am Isarpark 7, 84034 Landshut", latitude: nil,
                                   longitude: nil, contactName: nil, contactPhone: nil, city: "Landshut", area: 512, status: "planned"),
        DemoContent.weber: Site(number: "2026-047", title: "Anbau Weber", address: "Lindenstr. 8, 84137 Vilsbiburg", latitude: nil, longitude: nil,
                                contactName: "Thomas Weber", contactPhone: "0160 998877", city: "Vilsbiburg", area: 38, status: "inquiry"),
    ]
    private var crews: [Crew] = [
        Crew(id: id(6001), name: "Kolonne Huber", color: "#E07A1F", leader: DemoContent.userId, members: [DemoContent.userId, id(4002)],
             vehicles: [id(5001), id(5003)]),
        Crew(id: id(6002), name: "Kolonne Brandl", color: "#2F80ED", leader: id(4003), members: [id(4003), id(4004)], vehicles: [id(5002)]),
        Crew(id: id(6003), name: "Kolonne Kaya", color: "#3A9D6B", leader: id(4005), members: [id(4005), id(4006)], vehicles: [id(5004)]),
    ]
    /// Tagesbesetzung abweichend von der Stammbesetzung: „crewId|Tag“.
    private var rosters: [String: (members: [String], vehicles: [String])] = [:]
    private var assignments: [String: Assignment] = [:]
    /// Freigegebener Stand: Einsatz → Version (heute um 6:30 freigegeben).
    private var released: [String: Int] = [:]
    /// Freigegebene Tage: Zeitpunkt, von wem, Hinweis.
    private var releases: [String: (at: Date, by: String, note: String?)] = [:]
    private let today: String
    /// Interne Bereiche (Stammdaten) und Einplanungen darauf: Eintrag → (Bereich, Tag, Beginn, Ende, Personen).
    private let areas: [(id: String, code: String, name: String, color: String)] = [
        ("01a20000-0000-7000-8000-000000000001", "VERW", "Verwaltung", "#5C6BC0"), (id(7002), "LAGER", "Lager", "#8D6E63"),
    ]
    private var internalEntries: [String: (area: String, day: String, start: String?, end: String?, people: [String])] = [:]

    init(now: Date = Date()) {
        let calendar = Calendar.current
        func day(_ offset: Int) -> String { CalendarDay.string(calendar.date(byAdding: .day, value: offset, to: now) ?? now) }
        today = day(0)
        releases[today] = (calendar.date(bySettingHour: 6, minute: 30, second: 0, of: now) ?? now, "Sabine Wagner (Büro)", nil)
        func add(_ number: Int, _ offset: Int, _ crew: Int?, _ site: String, _ start: String?, _ end: String?, _ activity: String,
                 notes: String? = nil, sequence: Int) {
            assignments[Self.id(number)] = Assignment(day: day(offset), crewId: crew.map { Self.id($0) }, bauakteId: site, start: start,
                                                      end: end, activity: activity, notes: notes, sequence: sequence, version: 1)
        }
        add(3001, 0, 6001, DemoContent.efh, "07:00:00", "13:00:00", "Estrich einbringen OG", notes: "Pumpe vorher prüfen, Zufahrt über Hof", sequence: 1)
        add(3008, 0, 6001, DemoContent.praxis, "14:00:00", "15:30:00", "CM-Messung und Belegreife", sequence: 2)
        add(3002, 0, 6002, DemoContent.halle, "08:30:00", "09:30:00", "Erstbegehung", notes: "Zufahrt nur bis 7,5 t", sequence: 1)
        add(3004, 0, 6003, DemoContent.isarpark, "07:00:00", "16:00:00", "Randdämmung und Folie", sequence: 1)
        add(3003, 1, 6001, DemoContent.praxis, "07:30:00", "09:00:00", "CM-Messung und Belegreife", sequence: 1)
        add(3005, 1, 6001, DemoContent.efh, "10:30:00", "14:00:00", "Estrich OG nacharbeiten", sequence: 2)
        add(3009, 1, 6003, DemoContent.isarpark, "07:00:00", nil, "Estrich einbringen Haus B", sequence: 1)
        add(3006, 2, 6001, DemoContent.isarpark, "07:00:00", "09:00:00", "Erstbegehung", sequence: 1)
        add(3007, 3, 6002, DemoContent.halle, "06:30:00", nil, "Estrich einbringen", sequence: 1)
        // Ohne Kolonne und noch ohne Besetzung (Tagesbesetzung planen).
        add(3011, 0, nil, DemoContent.weber, "15:00:00", "16:00:00", "Aufmaß und Beratung", sequence: 1)
        assignments[Self.id(3011)]?.staff = []
        for (key, value) in assignments where value.day == today && key != Self.id(3008) { released[key] = value.version }
        // Freigegeben, danach im Büro entfernt (erscheint als „Entfallen“).
        released[Self.id(3010)] = 1
    }

    // MARK: Interne Bereiche

    /// `GET /planning/areas`
    func areaList() -> [[String: Any]] {
        areas.enumerated().map { index, area in
            ["id": area.id, "code": area.code, "name": area.name, "color": area.color, "isActive": true, "sortOrder": index, "version": 1]
        }
    }

    private func internalView(_ id: String) -> [String: Any]? {
        guard let entry = internalEntries[id], let area = areas.first(where: { $0.id == entry.area }) else { return nil }
        return ["id": id, "areaId": area.id, "areaCode": area.code, "areaName": area.name, "areaColor": area.color, "day": entry.day,
                "startTime": entry.start ?? NSNull(), "endTime": entry.end ?? NSNull(),
                "people": entry.people.map { ["id": $0, "name": people[$0] ?? ""] as [String: Any] }, "notes": NSNull(), "warnings": [String](),
                "conflicts": [Any](), "version": 1]
    }

    private func internalOn(_ day: String) -> [[String: Any]] {
        internalEntries.filter { $0.value.day == day }.sorted { ($0.value.start ?? "", $0.key) < ($1.value.start ?? "", $1.key) }
            .compactMap { internalView($0.key) }
    }

    /// `POST /planning/internal`: je Tag ein Eintrag (gleicher Bereich und gleiche Zeit werden ergänzt).
    func planInternal(_ body: [String: Any]) -> (Int, [String: Any]) {
        guard let area = body["areaId"] as? String, areas.contains(where: { $0.id == area.lowercased() || $0.id == area }),
              let users = body["userIds"] as? [String], !users.isEmpty, let days = body["days"] as? [String], !days.isEmpty else {
            return (422, ["status": 422, "title": "Ungültige Angaben", "detail": "Bereich, Personen und Tage angeben.", "code": "VALIDATION_FAILED"])
        }
        let start = body["startTime"] as? String
        let end = body["endTime"] as? String
        var items: [[String: Any]] = []
        for day in days {
            let key = internalEntries.first { $0.value.area == area && $0.value.day == day && $0.value.start == start && $0.value.end == end }?.key
                ?? UUID.v7().uuidString.lowercased()
            var entry = internalEntries[key] ?? (area: area, day: day, start: start, end: end, people: [String]())
            entry.people += users.filter { !entry.people.contains($0) }
            internalEntries[key] = entry
            if let view = internalView(key) { items.append(view) }
        }
        return (200, ["items": items, "warnings": [String](), "dryRun": false])
    }

    /// `PUT /planning/internal/{id}` (Personen ersetzen) bzw. `DELETE`.
    func saveInternal(_ id: String, _ body: [String: Any]?) -> (Int, [String: Any]) {
        guard var entry = internalEntries[id] else { return (404, ["status": 404, "title": "Nicht gefunden", "code": "NOT_FOUND"]) }
        guard let body else {
            internalEntries[id] = nil
            return (204, [:])
        }
        entry.people = body["userIds"] as? [String] ?? entry.people
        internalEntries[id] = entry
        return (200, internalView(id) ?? [:])
    }

    // MARK: Lesen

    private func absence(_ person: String, on day: String) -> String? {
        // Tobias Lang ist heute und morgen im Urlaub.
        guard person == Self.id(4004) else { return nil }
        let tomorrow = CalendarDay.string(Calendar.current.date(byAdding: .day, value: 1, to: CalendarDay.date(today) ?? Date()) ?? Date())
        return day == today || day == tomorrow ? "Urlaub" : nil
    }

    private func roster(_ crew: Crew, _ day: String) -> (members: [String], vehicles: [String], changed: Bool) {
        if let custom = rosters["\(crew.id)|\(day)"] { return (custom.members, custom.vehicles, true) }
        return (crew.members, crew.vehicles, false)
    }

    private func warnings(crew: Crew, day: String) -> [String] {
        let roster = roster(crew, day)
        var result = roster.members.compactMap { person in absence(person, on: day).map { "\(people[person] ?? "") ist im \($0)." } }
        let own = assignments.values.filter { $0.crewId == crew.id && $0.day == day }.sorted { ($0.start ?? "") < ($1.start ?? "") }
        for (first, second) in zip(own, own.dropFirst()) {
            if let end = first.end, let start = second.start, start < end {
                result.append("Überschneidung: \(sites[first.bauakteId]?.title ?? "") und \(sites[second.bauakteId]?.title ?? "").")
            }
        }
        return result
    }

    private func stop(_ id: String, _ a: Assignment, order: Int, crew: Crew?) -> [String: Any] {
        let site = sites[a.bauakteId]
        var change: Any = NSNull()
        if releases[a.day] != nil {
            if released[id] == nil { change = "new" } else if released[id] != a.version { change = "changed" }
        }
        let members = staff(of: a)
        let cars: [String] = crew.map { self.roster($0, a.day).vehicles } ?? []
        return [
            "assignmentId": id, "order": order, "sequence": a.sequence, "startTime": a.start ?? NSNull(), "endTime": a.end ?? NSNull(),
            "kind": "screed", "activity": a.activity, "bauakteId": a.bauakteId, "number": site?.number ?? NSNull(), "title": site?.title ?? "",
            "address": site?.address ?? NSNull(), "latitude": site?.latitude ?? NSNull(), "longitude": site?.longitude ?? NSNull(),
            "siteContactName": site?.contactName ?? NSNull(), "siteContactPhone": site?.contactPhone ?? NSNull(), "navigationUrl": NSNull(),
            "notes": a.notes ?? NSNull(),
            "people": members.map { ["id": $0, "name": people[$0] ?? ""] as [String: Any] },
            "resources": cars.map { ["id": $0, "name": vehicles[$0]?.name ?? "", "kind": vehicles[$0]?.kind ?? "vehicle"] as [String: Any] },
            "warnings": [String](), "change": change, "version": a.version,
        ]
    }

    func dayPlan(_ day: String) -> [String: Any] {
        let crewJSON: [[String: Any]] = crews.map { crew -> [String: Any] in
            let roster = roster(crew, day)
            let own = assignments.filter { $0.value.crewId == crew.id && $0.value.day == day }
                .sorted { ($0.value.sequence, $0.value.start ?? "") < ($1.value.sequence, $1.value.start ?? "") }
            return [
                "id": crew.id, "name": crew.name, "color": crew.color, "leaderName": people[crew.leader] ?? NSNull(),
                "members": roster.members.map { ["id": $0, "name": people[$0] ?? "", "absenceNote": absence($0, on: day) ?? NSNull()] as [String: Any] },
                "vehicles": roster.vehicles.map { ["id": $0, "name": vehicles[$0]?.name ?? "", "kind": vehicles[$0]?.kind ?? "vehicle"] as [String: Any] },
                "rosterChanged": roster.changed, "rosterNote": NSNull(), "isMine": roster.members.contains(DemoContent.userId),
                "stops": own.enumerated().map { index, entry in stop(entry.key, entry.value, order: index + 1, crew: crew) },
                "warnings": warnings(crew: crew, day: day),
            ]
        }
        let busy = Set(assignments.values.filter { $0.day == day }.flatMap { staff(of: $0) })
        let free = people.keys.filter { !busy.contains($0) && absence($0, on: day) == nil }.sorted { people[$0]! < people[$1]! }
        let single = assignments.filter { $0.value.crewId == nil && $0.value.day == day }
            .sorted { ($0.value.start ?? "99", $0.value.sequence) < ($1.value.start ?? "99", $1.value.sequence) }
        let absent = people.keys.filter { absence($0, on: day) != nil }
        let changed = assignments.filter { $0.value.day == day && released[$0.key] != $0.value.version }.count
        let removed: [[String: Any]] = day == today && releases[day] != nil
            ? released.keys.filter { assignments[$0] == nil }.map { ["assignmentId": $0, "version": 1, "title": "Anbau Weber", "crewName": "Kolonne Kaya",
                                                                   "activity": "Erstbegehung"] as [String: Any] }
            : []
        var release: Any = NSNull()
        if let info = releases[day] {
            release = ["day": day, "releasedAt": APIDate.format(info.at), "releasedByName": info.by, "note": info.note ?? NSNull(),
                       "changedCount": changed + removed.count, "removed": removed] as [String: Any]
        }
        return [
            "day": day, "holiday": NSNull(), "release": release, "canPlan": true,
            "myCrewIds": crews.filter { roster($0, day).members.contains(DemoContent.userId) }.map(\.id),
            "crews": crewJSON, "withoutCrew": single.enumerated().map { index, entry in stop(entry.key, entry.value, order: index + 1, crew: nil) },
            "absent": absent.map { ["id": $0, "name": people[$0] ?? "", "absenceNote": absence($0, on: day) ?? ""] as [String: Any] },
            "free": free.map { ["id": $0, "name": people[$0] ?? ""] as [String: Any] },
            "internal": internalOn(day),
        ]
    }

    func backlog() -> [[String: Any]] {
        sites.map { id, site -> [String: Any] in
            let upcoming = assignments.values.filter { $0.bauakteId == id && $0.day >= today }
            let parts = site.address.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }
            return [
                "bauakteId": id, "number": site.number, "title": site.title, "status": site.status, "street": parts.first ?? NSNull(),
                "postalCode": parts.last.map { String($0.prefix(5)) } ?? NSNull(), "city": site.city, "plannedStart": NSNull(),
                "plannedEnd": NSNull(), "customerName": NSNull(), "totalAreaSquareMeters": site.area, "screedTypes": [String](),
                "upcomingAssignments": upcoming.count, "nextAssignment": upcoming.map(\.day).min() ?? NSNull(),
            ]
        }
    }

    func resources() -> [[String: Any]] {
        vehicles.map { id, vehicle -> [String: Any] in
            ["id": id, "kind": vehicle.kind, "name": vehicle.name, "identifier": vehicle.identifier ?? NSNull(), "notes": NSNull(),
             "isActive": true, "version": 1]
        }
    }

    // MARK: Ändern

    /// `POST /planning/batch`: Upsert, Move, Delete; `dryRun` prüft nur.
    func batch(_ body: [String: Any]) -> (Int, [String: Any]) {
        let operations = body["operations"] as? [[String: Any]] ?? []
        let dryRun = body["dryRun"] as? Bool ?? false
        let backup = assignments
        var touched: [(crew: String?, day: String)] = []
        for operation in operations {
            guard let id = (operation["id"] as? String)?.lowercased() else { continue }
            switch operation["op"] as? String {
            case "upsert":
                let a = operation["assignment"] as? [String: Any] ?? [:]
                let day = a["day"] as? String ?? today
                let crew = (a["crewId"] as? String)?.lowercased()
                let sequence = (assignments.values.filter { $0.crewId == crew && $0.day == day }.map(\.sequence).max() ?? 0) + 1
                assignments[id] = Assignment(day: day, crewId: crew, bauakteId: (a["bauakteId"] as? String ?? "").lowercased(),
                                             start: a["startTime"] as? String, end: a["endTime"] as? String,
                                             activity: a["activity"] as? String ?? "Estrich einbringen", notes: a["notes"] as? String,
                                             sequence: sequence, version: 1)
                // Tagesbesetzung direkt beim Anlegen („Mitarbeiter einplanen“).
                if let staff = (a["staffUserIds"] as? [String]) ?? (crew == nil ? a["userIds"] as? [String] : nil) {
                    assignments[id]?.staff = staff.map { $0.lowercased() }
                }
                touched.append((crew, day))
            case "move":
                guard var a = assignments[id] else { return notFound(dryRun ? backup : nil) }
                if let day = operation["day"] as? String { a.day = day }
                if operation["changeCrew"] as? Bool == true { a.crewId = (operation["crewId"] as? String)?.lowercased() }
                if operation["setTime"] as? Bool == true {
                    a.start = operation["startTime"] as? String
                    a.end = operation["endTime"] as? String
                }
                if let staff = operation["staffUserIds"] as? [String] {
                    a.staff = staff.map { $0.lowercased() }
                    a.version += 1
                    assignments[id] = a
                    touched.append((a.crewId, a.day))
                    continue
                }
                a.sequence = 99
                a.version += 1
                assignments[id] = a
                touched.append((a.crewId, a.day))
            case "delete":
                guard assignments.removeValue(forKey: id) != nil else { return notFound(dryRun ? backup : nil) }
            default:
                break
            }
        }
        var found: [String] = []
        for operation in operations where operation["staffUserIds"] != nil || (operation["assignment"] as? [String: Any])?["staffUserIds"] != nil {
            if let id = (operation["id"] as? String)?.lowercased(), let a = assignments[id] {
                found += conflicts(id, a).compactMap { $0["text"] as? String }
            }
        }
        for (crewId, day) in touched {
            if let crew = crews.first(where: { $0.id == crewId }) { found += warnings(crew: crew, day: day) }
        }
        if dryRun { assignments = backup }
        return (200, ["assignments": [[String: Any]](), "deletedIds": [String](), "warnings": Array(Set(found)).sorted(), "dryRun": dryRun])
    }

    private func notFound(_ restore: [String: Assignment]?) -> (Int, [String: Any]) {
        if let restore { assignments = restore }
        return (404, ["status": 404, "title": "Nicht gefunden", "detail": "Der Einsatz existiert nicht (mehr).", "code": "NOT_FOUND"])
    }

    /// `PUT /planning/crews/{id}/days/{day}/order`.
    func order(crewId: String, day: String, body: [String: Any]) -> [String: Any] {
        let ids = (body["assignmentIds"] as? [String] ?? []).map { $0.lowercased() }
        let times = body["startTimes"] as? [Any]
        for (index, id) in ids.enumerated() {
            guard var a = assignments[id] else { continue }
            a.sequence = index + 1
            if let time = times?[safe: index] as? String, time != a.start {
                let duration = Self.minutes(a.end).map { $0 - (Self.minutes(a.start) ?? $0) }
                a.start = time
                a.end = duration.flatMap { minutes in Self.minutes(time).map { Self.time($0 + minutes) } } ?? a.end
                a.version += 1
            }
            assignments[id] = a
        }
        return dayPlan(day)
    }

    /// `POST /planning/crews/{id}/days/{day}/swap`: Person oder Fahrzeug für den Tag tauschen (mit Gegentausch).
    func swap(crewId: String, day: String, body: [String: Any]) -> [String: Any] {
        guard let crew = crews.first(where: { $0.id == crewId }) else { return dayPlan(day) }
        var current = roster(crew, day)
        func value(_ key: String) -> String? { (body[key] as? String)?.lowercased() }
        if value("fromUserId") != nil || value("toUserId") != nil {
            if let from = value("fromUserId") { current.members.removeAll { $0 == from } }
            if let to = value("toUserId") {
                if let other = crews.first(where: { $0.id != crewId && roster($0, day).members.contains(to) }) {
                    var theirs = roster(other, day)
                    theirs.members.removeAll { $0 == to }
                    if let from = value("fromUserId") { theirs.members.append(from) }
                    rosters["\(other.id)|\(day)"] = (theirs.members, theirs.vehicles)
                }
                current.members.append(to)
            }
        }
        if let from = value("fromResourceId") { current.vehicles.removeAll { $0 == from } }
        if let to = value("toResourceId") {
            for other in crews where other.id != crewId && roster(other, day).vehicles.contains(to) {
                var theirs = roster(other, day)
                theirs.vehicles.removeAll { $0 == to }
                if let from = value("fromResourceId") { theirs.vehicles.append(from) }
                rosters["\(other.id)|\(day)"] = (theirs.members, theirs.vehicles)
            }
            current.vehicles.append(to)
        }
        rosters["\(crewId)|\(day)"] = (current.members, current.vehicles)
        return dayPlan(day)
    }

    // MARK: Tagesbesetzung

    /// Wer im Einsatz eingeteilt ist: eigene Besetzung, sonst die Besetzung der Kolonne an dem Tag.
    private func staff(of a: Assignment) -> [String] {
        if let staff = a.staff { return staff }
        guard let crew = crews.first(where: { $0.id == a.crewId }) else { return [] }
        return roster(crew, a.day).members
    }

    /// Konflikte eines Einsatzes wie auf dem Server: abwesend, doppelt (andere Kolonne am selben Tag).
    private func conflicts(_ id: String, _ a: Assignment) -> [[String: Any]] {
        staff(of: a).flatMap { person -> [[String: Any]] in
            let name = people[person] ?? ""
            var list: [[String: Any]] = []
            if let note = absence(person, on: a.day) {
                list.append(["userId": person, "kind": "absence", "text": "\(name) ist im \(note).", "otherAssignmentId": NSNull()])
            }
            for (otherId, other) in assignments where otherId != id && other.day == a.day && staff(of: other).contains(person) {
                if let crew = other.crewId, crew == a.crewId { continue }
                list.append(["userId": person, "kind": "double", "text": "\(name) ist an diesem Tag mehrfach eingeplant.", "otherAssignmentId": otherId])
            }
            return list
        }
    }

    /// `GET /planning/today?day=`: Tagesübersicht mit Besetzung, Abwesenden und Personen ohne Einsatz (Planungsrecht).
    func today(_ day: String) -> [String: Any] {
        let jobs = assignments.filter { $0.value.day == day }
            .sorted { ($0.value.start ?? "99", $0.value.sequence) < ($1.value.start ?? "99", $1.value.sequence) }
        let items: [[String: Any]] = jobs.enumerated().map { index, entry in
            let (id, a) = entry
            let site = sites[a.bauakteId]
            let crew = crews.first { $0.id == a.crewId }
            let team = staff(of: a)
            let found = conflicts(id, a)
            var warnings = found.compactMap { $0["text"] as? String }
            if team.isEmpty { warnings.append("Noch niemand eingeteilt.") }
            return [
                "assignmentId": id, "day": day, "order": index + 1, "startTime": a.start ?? NSNull(), "endTime": a.end ?? NSNull(), "kind": "screed",
                "activity": a.activity, "bauakteId": a.bauakteId, "number": site?.number ?? NSNull(), "title": site?.title ?? "",
                "address": site?.address ?? NSNull(), "latitude": site?.latitude ?? NSNull(), "longitude": site?.longitude ?? NSNull(),
                "navigationUrl": NSNull(), "siteContactName": site?.contactName ?? NSNull(), "siteContactPhone": site?.contactPhone ?? NSNull(),
                "notes": a.notes ?? NSNull(), "people": team.map { ["id": $0, "name": people[$0] ?? ""] as [String: Any] },
                "resources": [[String: Any]](), "crewId": crew?.id ?? NSNull(), "crewName": crew?.name ?? NSNull(), "crewColor": crew?.color ?? NSNull(),
                "warnings": warnings, "conflicts": found, "change": NSNull(), "isMine": team.contains(DemoContent.userId), "version": a.version,
            ]
        }
        let inside = internalOn(day)
        let busy = Set(jobs.flatMap { staff(of: $0.value) } + internalEntries.values.filter { $0.day == day }.flatMap(\.people))
        let absent = people.keys.filter { absence($0, on: day) != nil }.sorted { people[$0]! < people[$1]! }
        let free = people.keys.filter { !busy.contains($0) && absence($0, on: day) == nil }.sorted { people[$0]! < people[$1]! }
        let overview: [String: Any] = [
            "assignments": items, "unstaffed": items.filter { ($0["people"] as? [Any])?.isEmpty == true }.count,
            "withConflicts": items.filter { ($0["conflicts"] as? [Any])?.isEmpty == false }.count,
            "absent": absent.map { ["id": $0, "name": people[$0] ?? "", "absenceNote": absence($0, on: day) ?? ""] as [String: Any] },
            "free": free.map { ["id": $0, "name": people[$0] ?? ""] as [String: Any] },
            "internal": inside,
        ]
        return ["day": day, "holiday": NSNull(), "released": releases[day] != nil, "myAbsence": NSNull(), "mine": [Any](), "upcoming": [Any](),
                "overview": overview, "canPlan": true]
    }

    /// `POST /planning/staffing/copy`: Besetzung der Kolonnen vom Quelltag auf ihre Einsätze am Zieltag übernehmen.
    func copyStaffing(_ body: [String: Any]) -> (Int, [String: Any]) {
        guard let sourceFrom = (body["sourceFrom"] as? String).flatMap({ CalendarDay.date($0) }),
              let targetFrom = (body["targetFrom"] as? String).flatMap({ CalendarDay.date($0) }) else {
            return (400, ["status": 400, "title": "Ungültiger Zeitraum", "detail": "Zeitraum prüfen.", "code": "INVALID_RANGE"])
        }
        let days = body["days"] as? Int ?? 1
        let overwrite = body["overwrite"] as? Bool ?? false
        let calendar = Calendar.current
        var (changed, skipped) = (0, 0)
        for offset in 0..<max(1, min(days, 14)) {
            let from = CalendarDay.string(calendar.date(byAdding: .day, value: offset, to: sourceFrom) ?? sourceFrom)
            let to = CalendarDay.string(calendar.date(byAdding: .day, value: offset, to: targetFrom) ?? targetFrom)
            for crew in crews {
                var seen = Set<String>()
                let source = assignments.values.filter { $0.crewId == crew.id && $0.day == from }.flatMap { staff(of: $0) }.filter { seen.insert($0).inserted }
                guard !source.isEmpty else { continue }
                for (id, var job) in assignments where job.crewId == crew.id && job.day == to {
                    if !staff(of: job).isEmpty && !overwrite {
                        skipped += 1
                        continue
                    }
                    job.staff = source
                    job.version += 1
                    assignments[id] = job
                    changed += 1
                }
            }
        }
        return (200, ["assignments": changed, "rosters": 0, "skipped": skipped])
    }

    // MARK: Freigabe, nächster freier Tag, Kolonnen tauschen

    /// `POST /planning/releases`: hält den Stand der Tage `from`…`to` fest.
    func release(_ body: [String: Any], by name: String) -> (Int, Any) {
        guard let from = (body["from"] as? String).flatMap({ CalendarDay.date($0) }), let to = (body["to"] as? String).flatMap({ CalendarDay.date($0) }),
              from <= to else {
            return (422, ["status": 422, "title": "Ungültige Angaben", "detail": "Zeitraum prüfen.", "code": "VALIDATION_FAILED"])
        }
        let note = (body["note"] as? String).flatMap { $0.isEmpty ? nil : $0 }
        var infos: [[String: Any]] = []
        var date = from
        while date <= to, infos.count < 62 {
            let day = CalendarDay.string(date)
            releases[day] = (Date(), name, note)
            for (key, value) in assignments where value.day == day { released[key] = value.version }
            if day == today { released.removeValue(forKey: Self.id(3010)) }
            infos.append(["day": day, "releasedAt": APIDate.format(Date()), "releasedByName": name, "note": note ?? NSNull(),
                          "changedCount": 0, "removed": [Any]()])
            date = Calendar.current.date(byAdding: .day, value: 1, to: date) ?? to.addingTimeInterval(86_400)
        }
        return (200, infos)
    }

    /// `DELETE /planning/releases/{day}`: Tag wieder als Entwurf.
    func withdrawRelease(_ day: String) {
        releases.removeValue(forKey: day)
    }

    /// `POST /planning/assignments/{id}/next-free-day`: nächster Arbeitstag (Mo–Fr), an dem die Kolonne nichts hat.
    func nextFreeDay(_ id: String) -> (Int, [String: Any]) {
        guard var a = assignments[id] else { return notFound(nil) }
        guard let crew = a.crewId else {
            return (422, ["status": 422, "title": "Ungültige Angaben", "detail": "Dieser Einsatz hat keine Kolonne.", "code": "VALIDATION_FAILED"])
        }
        let calendar = Calendar.current
        var date = CalendarDay.date(a.day) ?? Date()
        for _ in 0..<90 {
            date = calendar.date(byAdding: .day, value: 1, to: date) ?? date
            let day = CalendarDay.string(date)
            guard !calendar.isDateInWeekend(date), !assignments.values.contains(where: { $0.crewId == crew && $0.day == day }) else { continue }
            a.day = day
            a.sequence = 1
            a.version += 1
            assignments[id] = a
            return (200, ["id": id, "day": day, "bauakteId": a.bauakteId, "activity": a.activity, "crewId": crew, "version": a.version])
        }
        return (422, ["status": 422, "title": "Ungültige Angaben", "detail": "In den nächsten 90 Tagen ist kein Tag frei.", "code": "VALIDATION_FAILED"])
    }

    /// `POST /planning/days/{day}/swap-crews`: zwei Kolonnen tauschen am Tag ihre Baustellen.
    func swapCrews(day: String, body: [String: Any]) -> [String: Any] {
        let first = (body["crewA"] as? String)?.lowercased()
        let second = (body["crewB"] as? String)?.lowercased()
        for (key, var value) in assignments where value.day == day && (value.crewId == first || value.crewId == second) {
            value.crewId = value.crewId == first ? second : first
            value.version += 1
            assignments[key] = value
        }
        return dayPlan(day)
    }

    private static func minutes(_ time: String?) -> Int? {
        guard let parts = time?.split(separator: ":").compactMap({ Int($0) }), parts.count >= 2 else { return nil }
        return parts[0] * 60 + parts[1]
    }

    private static func time(_ minutes: Int) -> String { String(format: "%02d:%02d:00", min(23, minutes / 60), minutes % 60) }
}

private extension Array {
    subscript(safe index: Int) -> Element? { indices.contains(index) ? self[index] : nil }
}

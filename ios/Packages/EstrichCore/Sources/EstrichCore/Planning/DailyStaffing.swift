import Foundation

/// Konflikt in der Tagesbesetzung (`conflicts[]` eines Einsatzes, docs/planung-api.md): doppelt eingeteilt, abwesend, Termin.
public struct StaffingConflict: Codable, Equatable, Hashable, Sendable {
    public enum Kind: String, Codable, Sendable {
        case double, absence, appointment, other
    }

    public let userId: UUID?
    public let kind: Kind
    public let text: String
    /// Doppelbelegung: der andere Einsatz.
    public let otherAssignmentId: UUID?

    public init(userId: UUID?, kind: Kind, text: String, otherAssignmentId: UUID? = nil) {
        self.userId = userId
        self.kind = kind
        self.text = text
        self.otherAssignmentId = otherAssignmentId
    }

    public init(from decoder: any Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        userId = try c.decodeIfPresent(UUID.self, forKey: .userId)
        kind = Kind(rawValue: (try c.decodeIfPresent(String.self, forKey: .kind)) ?? "") ?? .other
        text = try c.decodeIfPresent(String.self, forKey: .text) ?? ""
        otherAssignmentId = try c.decodeIfPresent(UUID.self, forKey: .otherAssignmentId)
    }

    private enum CodingKeys: String, CodingKey {
        case userId, kind, text, otherAssignmentId
    }
}

/// Tagesbesetzung eines Tages für die Planung: alle Einsätze mit ihrer Besetzung, wer abwesend ist und wer noch ohne Einsatz ist.
/// Quelle ist `GET /planning/today?day=` (Teil `overview`, nur mit `planning.manage`), derselbe Stand wie im Web-Cockpit.
/// Personen sind nicht fest einer Kolonne zugeordnet; die Besetzung jedes Einsatzes wird mit `POST /planning/batch`
/// (`move` mit `staffUserIds`) vollständig gesetzt.
public struct StaffingDay: Codable, Equatable, Sendable {
    public struct Person: Codable, Equatable, Hashable, Sendable, Identifiable {
        public let id: UUID
        public let name: String

        public init(id: UUID, name: String) {
            self.id = id
            self.name = name
        }
    }

    public struct Absent: Codable, Equatable, Sendable, Identifiable {
        public let id: UUID
        public let name: String
        /// „Urlaub“, „abwesend“, „Termin: Kundentermin“ (Krankheit ohne Recht nur „abwesend“).
        public let absenceNote: String?

        public init(id: UUID, name: String, absenceNote: String?) {
            self.id = id
            self.name = name
            self.absenceNote = absenceNote
        }

        /// Termin statt Abwesenheit (Person ist nur zeitweise gebunden).
        public var isAppointment: Bool { absenceNote?.hasPrefix("Termin") == true }
    }

    /// Einsatz des Tages mit Tagesbesetzung.
    public struct Job: Codable, Equatable, Sendable, Identifiable {
        public let assignmentId: UUID
        /// Position am Tag (Uhrzeit, dann Fahrtreihenfolge).
        public let order: Int
        public let startTime: String?
        public let endTime: String?
        public let activity: String
        public let bauakteId: UUID
        public let number: String?
        public let title: String
        public let address: String?
        public let crewId: UUID?
        public let crewName: String?
        public let crewColor: String?
        public var people: [Person]
        /// Hinweise des Servers, die keine Personenkonflikte sind (z. B. Gerät belegt).
        public var notes: [String]
        public var conflicts: [StaffingConflict]

        public init(assignmentId: UUID, order: Int, startTime: String?, endTime: String?, activity: String, bauakteId: UUID, number: String?,
                    title: String, address: String?, crewId: UUID?, crewName: String?, crewColor: String?, people: [Person], notes: [String] = [],
                    conflicts: [StaffingConflict] = []) {
            self.assignmentId = assignmentId
            self.order = order
            self.startTime = startTime
            self.endTime = endTime
            self.activity = activity
            self.bauakteId = bauakteId
            self.number = number
            self.title = title
            self.address = address
            self.crewId = crewId
            self.crewName = crewName
            self.crewColor = crewColor
            self.people = people
            self.notes = notes
            self.conflicts = conflicts
        }

        public var id: UUID { assignmentId }
        public var startText: String? { startTime.map { String($0.prefix(5)) } }
        public var endText: String? { endTime.map { String($0.prefix(5)) } }
        /// „07:00 bis 13:00“, „ab 07:00“ oder „ganztägig“.
        public var timeText: String {
            switch (startText, endText) {
            case let (start?, end?): "\(start) bis \(end)"
            case let (start?, nil): "ab \(start)"
            default: "ganztägig"
            }
        }
        public var isUnstaffed: Bool { people.isEmpty }
        public func contains(_ person: UUID) -> Bool { people.contains { $0.id == person } }
        /// Konflikte einer Person in diesem Einsatz.
        public func conflicts(of person: UUID) -> [StaffingConflict] { conflicts.filter { $0.userId == person } }
    }

    public let day: String
    public let holiday: String?
    public var jobs: [Job]
    public var absent: [Absent]
    public var free: [Person]
    /// Einplanungen auf interne Bereiche (z. B. VERW Bürozeit); ältere Server und gespeicherte Stände liefern keine.
    public var internalSlots: [InternalSlot]

    public init(day: String, holiday: String? = nil, jobs: [Job], absent: [Absent], free: [Person], internalSlots: [InternalSlot] = []) {
        self.day = day
        self.holiday = holiday
        self.jobs = jobs
        self.absent = absent
        self.free = free
        self.internalSlots = internalSlots
    }

    public init(from decoder: any Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        day = try c.decode(String.self, forKey: .day)
        holiday = try c.decodeIfPresent(String.self, forKey: .holiday)
        jobs = try c.decodeIfPresent([Job].self, forKey: .jobs) ?? []
        absent = try c.decodeIfPresent([Absent].self, forKey: .absent) ?? []
        free = try c.decodeIfPresent([Person].self, forKey: .free) ?? []
        internalSlots = try c.decodeIfPresent([InternalSlot].self, forKey: .internalSlots) ?? []
    }

    private enum CodingKeys: String, CodingKey { case day, holiday, jobs, absent, free, internalSlots = "internal" }

    public func job(_ id: UUID) -> Job? { jobs.first { $0.assignmentId == id } }
}

// MARK: Antwort von GET /planning/today

/// `TodayPlan` des Servers; gebraucht wird nur die Tagesübersicht (`overview`).
struct TodayPlanWire: Decodable, Sendable {
    struct Overview: Decodable, Sendable {
        let assignments: [Item]
        let absent: [StaffingDay.Absent]
        let free: [StaffingDay.Person]
        let internalSlots: [InternalSlot]

        init(from decoder: any Decoder) throws {
            let c = try decoder.container(keyedBy: CodingKeys.self)
            assignments = try c.decodeIfPresent([Item].self, forKey: .assignments) ?? []
            absent = try c.decodeIfPresent([StaffingDay.Absent].self, forKey: .absent) ?? []
            free = try c.decodeIfPresent([StaffingDay.Person].self, forKey: .free) ?? []
            internalSlots = try c.decodeIfPresent([InternalSlot].self, forKey: .internalSlots) ?? []
        }

        private enum CodingKeys: String, CodingKey { case assignments, absent, free, internalSlots = "internal" }
    }

    struct Item: Decodable, Sendable {
        let assignmentId: UUID
        let order: Int
        let startTime: String?
        let endTime: String?
        let activity: String
        let bauakteId: UUID
        let number: String?
        let title: String
        let address: String?
        let crewId: UUID?
        let crewName: String?
        let crewColor: String?
        let people: [StaffingDay.Person]
        let warnings: [String]
        let conflicts: [StaffingConflict]

        init(from decoder: any Decoder) throws {
            let c = try decoder.container(keyedBy: CodingKeys.self)
            assignmentId = try c.decode(UUID.self, forKey: .assignmentId)
            order = try c.decodeIfPresent(Int.self, forKey: .order) ?? 0
            startTime = try c.decodeIfPresent(String.self, forKey: .startTime)
            endTime = try c.decodeIfPresent(String.self, forKey: .endTime)
            activity = try c.decodeIfPresent(String.self, forKey: .activity) ?? ""
            bauakteId = try c.decode(UUID.self, forKey: .bauakteId)
            number = try c.decodeIfPresent(String.self, forKey: .number)
            title = try c.decodeIfPresent(String.self, forKey: .title) ?? ""
            address = try c.decodeIfPresent(String.self, forKey: .address)
            crewId = try c.decodeIfPresent(UUID.self, forKey: .crewId)
            crewName = try c.decodeIfPresent(String.self, forKey: .crewName)
            crewColor = try c.decodeIfPresent(String.self, forKey: .crewColor)
            people = try c.decodeIfPresent([StaffingDay.Person].self, forKey: .people) ?? []
            warnings = try c.decodeIfPresent([String].self, forKey: .warnings) ?? []
            conflicts = try c.decodeIfPresent([StaffingConflict].self, forKey: .conflicts) ?? []
        }

        private enum CodingKeys: String, CodingKey {
            case assignmentId, order, startTime, endTime, activity, bauakteId, number, title, address, crewId, crewName, crewColor, people,
                 warnings, conflicts
        }

        var job: StaffingDay.Job {
            let personal = Set(conflicts.map(\.text))
            let noise: Set<String> = ["Noch niemand eingeteilt."]
            return StaffingDay.Job(assignmentId: assignmentId, order: order, startTime: startTime, endTime: endTime, activity: activity,
                                   bauakteId: bauakteId, number: number, title: title, address: address, crewId: crewId, crewName: crewName,
                                   crewColor: crewColor, people: people,
                                   notes: warnings.filter { !personal.contains($0) && !noise.contains($0) }, conflicts: conflicts)
        }
    }

    let day: String
    let holiday: String?
    let overview: Overview?

    init(from decoder: any Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        day = try c.decode(String.self, forKey: .day)
        holiday = try c.decodeIfPresent(String.self, forKey: .holiday)
        overview = try c.decodeIfPresent(Overview.self, forKey: .overview)
    }

    private enum CodingKeys: String, CodingKey { case day, holiday, overview }

    /// Tagesbesetzung; `nil` ohne Planungsrecht (der Server liefert dann keine Übersicht).
    var staffingDay: StaffingDay? {
        overview.map { overview in
            StaffingDay(day: day, holiday: holiday, jobs: overview.assignments.map(\.job), absent: overview.absent, free: overview.free,
                        internalSlots: overview.internalSlots)
        }
    }
}

/// Ergebnis von `POST /planning/staffing/copy`.
public struct StaffingCopyResult: Decodable, Equatable, Sendable {
    public let assignments: Int
    public let rosters: Int
    public let skipped: Int

    public init(assignments: Int, rosters: Int, skipped: Int) {
        self.assignments = assignments
        self.rosters = rosters
        self.skipped = skipped
    }

    /// Meldung nach der Übernahme (wie im Web-Cockpit).
    public var message: String {
        if assignments + rosters == 0 {
            return "Nichts übernommen" + (skipped > 0 ? ", \(skipped) bereits besetzt." : ".")
        }
        return "\(assignments) \(assignments == 1 ? "Einsatz" : "Einsätze") und \(rosters) \(rosters == 1 ? "Kolonnentag" : "Kolonnentage") besetzt"
            + (skipped > 0 ? ", \(skipped) unverändert." : ".")
    }
}

extension AuthorizedClient {
    /// Tagesbesetzung eines Tages (`GET /planning/today?day=`); ohne Planungsrecht `nil`.
    public func staffingDay(_ day: String) async throws(APIError) -> StaffingDay? {
        let plan: TodayPlanWire = try await get("planning/today", query: [URLQueryItem(name: "day", value: day)])
        return plan.staffingDay
    }

    /// Besetzung übernehmen (`POST /planning/staffing/copy`): nur mit Verbindung, wirkt auf den aktuellen Stand des Servers.
    public func copyStaffing(_ request: StaffingCopy.Request) async throws(APIError) -> StaffingCopyResult {
        try await post("planning/staffing/copy", body: request)
    }
}

// MARK: Logik

/// Status, Konflikte, Gruppierung und Änderungen der Tagesbesetzung (iPhone und iPad, ohne Oberfläche).
public enum DailyStaffing {
    /// Einsätze einer Kolonne (bzw. ohne Kolonne) am Tag.
    public struct Group: Identifiable, Equatable, Sendable {
        public let crewId: UUID?
        public let name: String
        public let color: String?
        public let jobs: [StaffingDay.Job]

        public var id: String { crewId?.uuidString ?? "ohne-kolonne" }
        /// Alle Personen der Kolonne am Tag (über alle Einsätze), ohne Wiederholung.
        public var people: [StaffingDay.Person] {
            var seen = Set<UUID>()
            return jobs.flatMap(\.people).filter { seen.insert($0.id).inserted }
        }
    }

    /// Kolonnen nach Namen, „Ohne Kolonne“ zuletzt; Einsätze je Gruppe in der Reihenfolge des Tages.
    public static func groups(_ day: StaffingDay) -> [Group] {
        let byCrew = Dictionary(grouping: day.jobs) { $0.crewId }
        let crews = byCrew.keys.compactMap { $0 }.compactMap { id -> Group? in
            guard let jobs = byCrew[id], let first = jobs.first else { return nil }
            return Group(crewId: id, name: first.crewName ?? "Kolonne", color: first.crewColor, jobs: jobs.sorted { $0.order < $1.order })
        }
        .sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
        let without = (byCrew[nil] ?? []).sorted { $0.order < $1.order }
        return without.isEmpty ? crews : crews + [Group(crewId: nil, name: "Ohne Kolonne", color: nil, jobs: without)]
    }

    /// Einsätze nach Beginn (ohne Uhrzeit zuletzt), bei gleichem Beginn nach Kolonne: die Reihenfolge der Disposition.
    public static func schedule(_ day: StaffingDay) -> [StaffingDay.Job] {
        groups(day).flatMap(\.jobs).enumerated()
            .sorted { ($0.element.startText ?? "99:99", $0.offset) < ($1.element.startText ?? "99:99", $1.offset) }
            .map(\.element)
    }

    /// Alle bekannten Personen des Tages (eingeteilt, abwesend, frei), nach Namen.
    public static func people(_ day: StaffingDay) -> [StaffingDay.Person] {
        var seen = Set<UUID>()
        let all = day.jobs.flatMap(\.people) + day.internalSlots.flatMap(\.people) + day.free
            + day.absent.map { StaffingDay.Person(id: $0.id, name: $0.name) }
        return all.filter { seen.insert($0.id).inserted }.sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
    }

    /// Wo eine Person am Tag steht.
    public struct Status: Equatable, Sendable {
        public enum Kind: Equatable, Sendable { case free, assigned, absent }

        /// Einsätze, in denen die Person eingeteilt ist.
        public let jobs: [StaffingDay.Job]
        /// Abwesenheit oder Termin.
        public let absence: String?
        /// Interne Bereiche (Kürzel), auf denen die Person am Tag eingeplant ist, z. B. „VERW“.
        public var areas: [String] = []

        public var kind: Kind { absence != nil ? .absent : (jobs.isEmpty && areas.isEmpty ? .free : .assigned) }

        /// „Frei“, „Eingeteilt: EFH Schneider“, „Urlaub“, „Termin: Kundentermin“ (abwesend und eingeteilt: beides).
        public var text: String {
            let places = jobs.map(\.title) + areas
            let assigned = places.isEmpty ? nil : "Eingeteilt: " + places.joined(separator: ", ")
            switch kind {
            case .free: return "Frei"
            case .assigned: return assigned ?? "Eingeteilt"
            case .absent:
                // Ohne Recht „Abwesenheitsgründe sehen“ liefert der Server nur „Abwesend“ (keine Art).
                let note = absence.map { $0.isEmpty || $0.lowercased() == "abwesend" ? "Abwesend" : ($0.hasPrefix("Termin") ? $0 : "Abwesend: \($0)") } ?? "Abwesend"
                return [note, assigned].compactMap { $0 }.joined(separator: ", ")
            }
        }
    }

    public static func status(of person: UUID, in day: StaffingDay) -> Status {
        Status(jobs: day.jobs.filter { $0.contains(person) }.sorted { $0.order < $1.order },
               absence: day.absent.first { $0.id == person }.map { $0.absenceNote ?? "" },
               areas: day.internalSlots.filter { $0.contains(person) }.map(\.areaCode))
    }

    /// Hinweise, bevor eine Person einem Einsatz zugeteilt wird: abwesend, Termin, schon bei einem anderen Einsatz
    /// (Einsätze derselben Kolonne am Tag gelten als Tour und nicht als Doppelbelegung, wie auf dem Server).
    public static func hints(adding person: StaffingDay.Person, to jobId: UUID, in day: StaffingDay) -> [StaffingConflict] {
        let target = day.job(jobId)
        var result: [StaffingConflict] = []
        if let absent = day.absent.first(where: { $0.id == person.id }) {
            result.append(absenceConflict(person.name, absent))
        }
        for other in day.jobs where other.assignmentId != jobId && other.contains(person.id) {
            if let crew = other.crewId, crew == target?.crewId { continue }
            result.append(StaffingConflict(userId: person.id, kind: .double, text: doubleText(person.name, other), otherAssignmentId: other.assignmentId))
        }
        return result
    }

    /// Personen zur Auswahl für einen Einsatz: ohne die schon Eingeteilten, freie zuerst, dann eingeteilte, dann abwesende;
    /// gefiltert nach dem Suchtext (Teil des Namens, ohne Groß/Klein und Akzente).
    public static func candidates(for jobId: UUID, in day: StaffingDay, search: String = "") -> [StaffingDay.Person] {
        let inJob = Set(day.job(jobId)?.people.map(\.id) ?? [])
        let query = search.trimmingCharacters(in: .whitespacesAndNewlines)
        func rank(_ person: StaffingDay.Person) -> Int {
            switch status(of: person.id, in: day).kind {
            case .free: 0
            case .assigned: 1
            case .absent: 2
            }
        }
        return people(day)
            .filter { !inJob.contains($0.id) && (query.isEmpty || $0.name.localizedStandardContains(query)) }
            .map { (person: $0, rank: rank($0)) }
            .sorted { ($0.rank, $0.person.name.lowercased()) < ($1.rank, $1.person.name.lowercased()) }
            .map(\.person)
    }

    // MARK: Änderungen

    /// Person einem Einsatz zuteilen (zusätzlich zu anderen Einsätzen des Tages).
    public static func adding(_ person: UUID, to jobId: UUID, in day: StaffingDay) -> [PlanChange.StaffAssignment] {
        guard let job = day.job(jobId), !job.contains(person) else { return [] }
        return [PlanChange.StaffAssignment(id: jobId, userIds: job.people.map(\.id) + [person])]
    }

    /// Person aus einem Einsatz nehmen.
    public static func removing(_ person: UUID, from jobId: UUID, in day: StaffingDay) -> [PlanChange.StaffAssignment] {
        guard let job = day.job(jobId), job.contains(person) else { return [] }
        return [PlanChange.StaffAssignment(id: jobId, userIds: job.people.map(\.id).filter { $0 != person })]
    }

    /// Person von einem Einsatz zu einem anderen umsetzen (beides in einem Schritt). Ohne Herkunft: aus allen anderen
    /// Einsätzen des Tages nehmen und dem Ziel zuteilen.
    public static func moving(_ person: UUID, from source: UUID?, to target: UUID, in day: StaffingDay) -> [PlanChange.StaffAssignment] {
        guard source != target, let goal = day.job(target) else { return [] }
        let origins = day.jobs.filter { $0.assignmentId != target && $0.contains(person) && (source == nil || $0.assignmentId == source) }
        var result = origins.map { PlanChange.StaffAssignment(id: $0.assignmentId, userIds: $0.people.map(\.id).filter { $0 != person }) }
        if !goal.contains(person) { result.append(PlanChange.StaffAssignment(id: target, userIds: goal.people.map(\.id) + [person])) }
        return result
    }

    /// Einsätze einer Person an diesem Tag festlegen: in die gewählten aufnehmen, aus allen übrigen herausnehmen.
    public static func placing(_ person: UUID, on jobIds: Set<UUID>, in day: StaffingDay) -> [PlanChange.StaffAssignment] {
        day.jobs.flatMap { job in
            jobIds.contains(job.assignmentId) ? adding(person, to: job.assignmentId, in: day) : removing(person, from: job.assignmentId, in: day)
        }
    }

    /// Besetzung eines Einsatzes in einem Schritt setzen (Mehrfachauswahl): Wer schon eingeteilt ist, behält seinen Platz, neue
    /// Personen folgen. Mit `movingOthers` werden neue Personen aus Einsätzen anderer Kolonnen herausgenommen (Einsätze derselben
    /// Kolonne bleiben, das ist die Tour des Tages).
    public static func setting(_ people: [UUID], on jobId: UUID, in day: StaffingDay, movingOthers: Bool) -> [PlanChange.StaffAssignment] {
        guard let job = day.job(jobId) else { return [] }
        let before = job.people.map(\.id)
        var seen = Set<UUID>()
        let wanted = people.filter { seen.insert($0).inserted }
        let ids = before.filter(seen.contains) + wanted.filter { !before.contains($0) }
        guard ids != before else { return [] }
        var result: [PlanChange.StaffAssignment] = []
        if movingOthers {
            let added = Set(ids).subtracting(before)
            for other in day.jobs where other.assignmentId != jobId && !(other.crewId != nil && other.crewId == job.crewId) {
                let rest = other.people.map(\.id).filter { !added.contains($0) }
                if rest.count < other.people.count { result.append(PlanChange.StaffAssignment(id: other.assignmentId, userIds: rest)) }
            }
        }
        return result + [PlanChange.StaffAssignment(id: jobId, userIds: ids)]
    }

    /// Einsätze anderer Kolonnen, aus denen `setting(…, movingOthers: true)` die neu gewählten Personen herausnimmt, je Person.
    public static func elsewhere(_ people: [UUID], besides jobId: UUID, in day: StaffingDay) -> [StaffingConflict] {
        let before = Set(day.job(jobId)?.people.map(\.id) ?? [])
        let known = Dictionary(self.people(day).map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        return people.filter { !before.contains($0) }.compactMap { known[$0] }
            .flatMap { hints(adding: $0, to: jobId, in: day) }.filter { $0.kind == .double }
    }

    /// Kurze Namen aller Personen des Tages („M. Huber“); gleiche Kurzformen stehen ausgeschrieben.
    public static func shortNames(_ day: StaffingDay) -> [UUID: String] {
        let list = people(day)
        return Dictionary(zip(list.map(\.id), PersonName.short(list.map(\.name))), uniquingKeysWith: { first, _ in first })
    }

    /// Änderungen sofort im angezeigten Stand: Besetzung setzen, „Ohne Einsatz“ und Konflikte neu bestimmen. Namen kommen
    /// aus dem Stand selbst (unbekannte Personen fallen weg).
    public static func applying(_ changes: [PlanChange.StaffAssignment], to day: StaffingDay) -> StaffingDay {
        guard !changes.isEmpty else { return day }
        let names = Dictionary(people(day).map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        var result = day
        for change in changes {
            guard let index = result.jobs.firstIndex(where: { $0.assignmentId == change.id }) else { continue }
            var seen = Set<UUID>()
            result.jobs[index].people = change.userIds.filter { seen.insert($0).inserted }.compactMap { names[$0] }
        }
        let busy = Set((result.jobs.flatMap(\.people) + result.internalSlots.flatMap(\.people)).map(\.id))
        let absentIds = Set(result.absent.map(\.id))
        result.free = names.values.filter { !busy.contains($0.id) && !absentIds.contains($0.id) }
            .sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
        result.jobs = result.jobs.map { job in
            var job = job
            job.conflicts = conflicts(of: job, in: result, previous: day.job(job.assignmentId)?.conflicts ?? [])
            return job
        }
        return result
    }

    /// Vorgemerkte Änderungen (ohne Verbindung) auf den angezeigten Stand des Tages anwenden.
    public static func applyingPending(_ pending: [PlanChange], to day: StaffingDay) -> StaffingDay {
        let changes = pending.flatMap { change -> [PlanChange.StaffAssignment] in
            if case let .staff(changeDay, assignments, _) = change, changeDay == day.day { return assignments }
            return []
        }
        return applying(changes, to: day)
    }

    /// Konflikte eines Einsatzes aus dem Stand des Tages; Texte des Servers bleiben, wo sie noch zutreffen.
    static func conflicts(of job: StaffingDay.Job, in day: StaffingDay, previous: [StaffingConflict]) -> [StaffingConflict] {
        job.people.flatMap { person -> [StaffingConflict] in
            var list: [StaffingConflict] = []
            if let absent = day.absent.first(where: { $0.id == person.id }) {
                let local = absenceConflict(person.name, absent)
                list.append(previous.first { $0.userId == person.id && $0.kind == local.kind } ?? local)
            }
            for other in day.jobs where other.assignmentId != job.assignmentId && other.contains(person.id) {
                if let crew = other.crewId, crew == job.crewId { continue }
                let server = previous.first { $0.userId == person.id && $0.kind == .double && $0.otherAssignmentId == other.assignmentId }
                list.append(server ?? StaffingConflict(userId: person.id, kind: .double, text: doubleText(person.name, other),
                                                       otherAssignmentId: other.assignmentId))
            }
            return list
        }
    }

    static func absenceConflict(_ name: String, _ absent: StaffingDay.Absent) -> StaffingConflict {
        let note = absent.absenceNote ?? ""
        if absent.isAppointment {
            let title = note.replacingOccurrences(of: "Termin:", with: "").trimmingCharacters(in: .whitespaces)
            return StaffingConflict(userId: absent.id, kind: .appointment,
                                    text: title.isEmpty ? "\(name) hat an diesem Tag einen Termin." : "\(name) hat an diesem Tag den Termin „\(title)“.")
        }
        return StaffingConflict(userId: absent.id, kind: .absence,
                                text: note.isEmpty || note == "abwesend" ? "\(name) ist an diesem Tag abwesend." : "\(name) ist an diesem Tag abwesend (\(note)).")
    }

    static func doubleText(_ name: String, _ other: StaffingDay.Job) -> String {
        "\(name) ist bereits eingeteilt: \(other.title)" + (other.crewName.map { " (\($0))" } ?? "") + "."
    }

    /// „2 Einsätze, 1 ohne Besetzung, 3 ohne Einsatz“ bzw. „Nichts eingeplant“.
    public static func summary(_ day: StaffingDay) -> String {
        guard !day.jobs.isEmpty else { return "Nichts eingeplant" }
        let unstaffed = day.jobs.filter(\.isUnstaffed).count
        let conflicted = day.jobs.filter { !$0.conflicts.isEmpty }.count
        return [
            day.jobs.count == 1 ? "1 Einsatz" : "\(day.jobs.count) Einsätze",
            unstaffed > 0 ? "\(unstaffed) ohne Besetzung" : nil,
            conflicted > 0 ? "\(conflicted) mit \(conflicted == 1 ? "Konflikt" : "Konflikten")" : nil,
            day.free.isEmpty ? nil : "\(day.free.count) ohne Einsatz",
        ].compactMap { $0 }.joined(separator: ", ")
    }
}

// MARK: Besetzung übernehmen

/// „Besetzung übernehmen“ wie im Web-Cockpit: vom vorherigen Arbeitstag auf den gewählten Tag oder aus der Vorwoche
/// auf die Woche des gewählten Tages (Montag bis Sonntag). „Nur leere“ lässt besetzte Einsätze unverändert.
public enum StaffingCopy {
    public enum Scope: String, CaseIterable, Sendable {
        case previousWorkday, previousWeek
    }

    public struct Request: Encodable, Equatable, Sendable {
        public let sourceFrom: String
        public let targetFrom: String
        public let days: Int
        public let overwrite: Bool
    }

    public static func request(_ scope: Scope, day: String, overwrite: Bool, calendar: Calendar = .current) -> Request? {
        guard let date = CalendarDay.date(day, calendar: calendar) else { return nil }
        switch scope {
        case .previousWorkday:
            var source = calendar.date(byAdding: .day, value: -1, to: date) ?? date
            while calendar.isDateInWeekend(source) { source = calendar.date(byAdding: .day, value: -1, to: source) ?? source }
            return Request(sourceFrom: CalendarDay.string(source, calendar: calendar), targetFrom: day, days: 1, overwrite: overwrite)
        case .previousWeek:
            let monday = mondayOf(date, calendar: calendar)
            let source = calendar.date(byAdding: .day, value: -7, to: monday) ?? monday
            return Request(sourceFrom: CalendarDay.string(source, calendar: calendar), targetFrom: CalendarDay.string(monday, calendar: calendar),
                           days: 7, overwrite: overwrite)
        }
    }

    /// Montag der Woche (ISO, Woche beginnt am Montag).
    public static func mondayOf(_ date: Date, calendar: Calendar = .current) -> Date {
        let weekday = calendar.component(.weekday, from: date)
        return calendar.date(byAdding: .day, value: -((weekday + 5) % 7), to: calendar.startOfDay(for: date)) ?? date
    }

    /// Menüeintrag.
    public static func title(_ scope: Scope) -> String {
        switch scope {
        case .previousWorkday: "Vom vorherigen Arbeitstag"
        case .previousWeek: "Aus der Vorwoche auf diese Woche"
        }
    }

    /// Rückfrage: „Tagesbesetzung vom Freitag, 4.12. auf Montag, 7.12. übernehmen?“
    public static func question(_ request: Request, calendar: Calendar = .current) -> String {
        if request.days == 1 {
            return "Tagesbesetzung vom \(longDay(request.sourceFrom, calendar: calendar)) auf \(longDay(request.targetFrom, calendar: calendar)) übernehmen?"
        }
        return "Tagesbesetzung der Woche ab \(shortDay(request.sourceFrom, calendar: calendar)) auf die Woche ab \(shortDay(request.targetFrom, calendar: calendar)) übernehmen?"
    }

    /// Erklärung unter der Rückfrage (wie im Web).
    public static let explanation = "Kolonnen bekommen die Besetzung des Quelltages, Einsätze ohne Kolonne die Besetzung derselben Baustelle. "
        + "„Nur leere“ lässt bereits besetzte Einsätze unverändert."

    static func longDay(_ day: String, calendar: Calendar) -> String { format(day, "EEEE, d.M.", calendar: calendar) }
    static func shortDay(_ day: String, calendar: Calendar) -> String { format(day, "EE d.M.", calendar: calendar) }

    private static func format(_ day: String, _ pattern: String, calendar: Calendar) -> String {
        guard let date = CalendarDay.date(day, calendar: calendar) else { return day }
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "de_DE")
        formatter.calendar = calendar
        formatter.timeZone = calendar.timeZone
        formatter.dateFormat = pattern
        return formatter.string(from: date)
    }
}

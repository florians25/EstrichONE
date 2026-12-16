import Foundation

/// Tablet-Ansicht „Bauakte vor Ort“: große Knöpfe oben (Status, Tagesbericht, Einsatz abschließen), die
/// Spalten „Zur Information“, „Zur Bearbeitung“ und „Dokumentieren“ sowie „Zusätzlich erfasst“. Hier steht nur die
/// Zusammenstellung (was offen ist, in welcher Reihenfolge); die Oberfläche bindet die bestehenden Editoren an.
/// Gleiche Regeln in Kotlin (`de.estrichone.core.OnSiteBoard`).
public enum OnSiteBoard {
    /// Zustand eines Schritts bzw. Punkts: erledigt, offen oder offen und dringlich (Mangel, überfällig, Erstbegehung fehlt).
    public enum State: String, Equatable, Sendable {
        case done, open, attention
    }

    /// Stand der Bauakte, soweit er für die offenen Punkte zählt.
    public enum Stage: String, Equatable, Sendable {
        case before, execution, drying, finished

        public init(_ status: BauakteStatus) {
            switch status {
            case .inquiry, .planned: self = .before
            case .inProgress: self = .execution
            case .drying: self = .drying
            case .completed, .cancelled: self = .finished
            }
        }
    }

    // MARK: Arbeitsschritte des Tages

    /// Status der Bauakte (Anzeige, Antippen öffnet den Statuswechsel), Tagesbericht, Einsatz abschließen.
    /// Keine Zeiterfassung: Der Abschluss merkt sich nur, dass der Einsatz heute abgeschlossen ist.
    public enum StepKind: String, CaseIterable, Sendable {
        case status, report, finish
    }

    public struct Step: Equatable, Sendable, Identifiable {
        public let kind: StepKind
        public let title: String
        public let detail: String
        public let state: State
        public var id: String { kind.rawValue }
    }

    /// Offener Punkt einer Bauakte (Aufgabe oder Mangel), unabhängig vom Speicherformat.
    public struct WorkPoint: Equatable, Sendable {
        public let id: String
        public let title: String
        public let isDefect: Bool
        /// Fälligkeit `yyyy-MM-dd`.
        public let dueDate: String?

        public init(id: String, title: String, isDefect: Bool, dueDate: String? = nil) {
            self.id = id
            self.title = title
            self.isDefect = isDefect
            self.dueDate = dueDate
        }
    }

    public struct Input: Sendable {
        /// Heutiger Kalendertag `yyyy-MM-dd`.
        public var today: String
        /// Bezeichnung des aktuellen Status („In Ausführung“).
        public var statusTitle: String
        /// Einsatz heute abgeschlossen (auf dem Gerät gemerkt, ohne Uhrzeit).
        public var finished: Bool
        /// Texte der heutigen Einträge im Bautagebuch (auch ältere Vermerke zu Ankunft und Abschluss).
        public var todayDiaryTexts: [String]
        public var stage: Stage
        public var diaryOn: Bool
        public var inspectionsOn: Bool
        public var acceptanceOn: Bool
        public var tasksOn: Bool
        public var initialInspection: InitialInspectionOverview.Status?
        public var acceptances: Int
        public var measurements: Int
        public var openWork: [WorkPoint]
        /// Nur ansehen (nicht zugeteilt): nichts zu bearbeiten.
        public var viewOnly: Bool

        public init(today: String, statusTitle: String = "", finished: Bool = false, todayDiaryTexts: [String] = [],
                    stage: Stage = .execution, diaryOn: Bool = true, inspectionsOn: Bool = true, acceptanceOn: Bool = true,
                    tasksOn: Bool = true, initialInspection: InitialInspectionOverview.Status? = nil, acceptances: Int = 0,
                    measurements: Int = 0, openWork: [WorkPoint] = [], viewOnly: Bool = false) {
            self.today = today
            self.statusTitle = statusTitle
            self.finished = finished
            self.todayDiaryTexts = todayDiaryTexts
            self.stage = stage
            self.diaryOn = diaryOn
            self.inspectionsOn = inspectionsOn
            self.acceptanceOn = acceptanceOn
            self.tasksOn = tasksOn
            self.initialInspection = initialInspection
            self.acceptances = acceptances
            self.measurements = measurements
            self.openWork = openWork
            self.viewOnly = viewOnly
        }
    }

    /// Vermerke zu Ankunft und Abschluss (iOS „Angekommen um …“, Android „Ankunft …“) zählen nicht als Tagesbericht.
    public static func isVisitNote(_ text: String) -> Bool {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        return ["Angekommen um ", "Fertig um "].contains { trimmed.hasPrefix($0) }
    }

    /// Ist heute schon ein Tagesbericht erfasst (ein Eintrag, der mehr ist als ein Vermerk zu Ankunft oder Abschluss)?
    public static func hasReport(_ input: Input) -> Bool {
        input.todayDiaryTexts.contains { !$0.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && !isVisitNote($0) }
    }

    /// Große Knöpfe oben: Status, Tagesbericht (nur mit Bautagebuch), Einsatz abschließen; nur ansehen: nur der Status.
    public static func steps(_ input: Input) -> [Step] {
        var list: [Step] = [Step(kind: .status, title: "Status", detail: input.statusTitle, state: .open)]
        guard !input.viewOnly else { return list }
        if input.diaryOn {
            let done = hasReport(input)
            list.append(Step(kind: .report, title: "Tagesbericht", detail: done ? "Heute erfasst" : "Noch offen", state: done ? .done : .open))
        }
        list.append(Step(kind: .finish, title: "Einsatz abschließen",
                         detail: input.finished ? "Heute abgeschlossen" : "Noch offen",
                         state: input.finished ? .done : .open))
        return list
    }

    // MARK: Zur Bearbeitung

    public enum TodoKind: Hashable, Sendable {
        case report, initialInspection, measurement, acceptance, work(String)
    }

    public struct Todo: Equatable, Sendable, Identifiable {
        public let kind: TodoKind
        public let title: String
        /// Stand in Worten („Offen“, „Erfasst“, „Mangel, fällig am 12.12.“).
        public let status: String
        public let state: State
        public var id: String {
            switch kind {
            case .report: "report"
            case .initialInspection: "initialInspection"
            case .measurement: "measurement"
            case .acceptance: "acceptance"
            case .work(let id): "work-\(id)"
            }
        }
    }

    /// Offene Punkte zuerst (Tagesbericht, Erstbegehung, CM-Messung, Abnahme, dann Mängel vor Aufgaben nach Fälligkeit),
    /// Erledigtes des Tages am Ende. Abgeschaltete Module erscheinen nicht.
    public static func todos(_ input: Input) -> [Todo] {
        guard !input.viewOnly else { return [] }
        var list: [Todo] = []
        if input.diaryOn {
            let done = hasReport(input)
            list.append(Todo(kind: .report, title: "Tagesbericht heute", status: done ? "Erfasst" : "Offen", state: done ? .done : .open))
        }
        if input.inspectionsOn, let status = input.initialInspection, status == .open || status == .planned {
            list.append(Todo(kind: .initialInspection, title: "Erstbegehung", status: status == .open ? "Offen, noch kein Termin" : "Geplant",
                             state: status == .open && input.stage != .before ? .attention : .open))
        }
        if input.inspectionsOn, input.stage == .drying {
            list.append(input.measurements == 0
                ? Todo(kind: .measurement, title: "CM-Messung", status: "Noch keine Messung", state: .open)
                : Todo(kind: .measurement, title: "CM-Messung", status: input.measurements == 1 ? "1 Messung erfasst" : "\(input.measurements) Messungen erfasst",
                       state: .done))
        }
        if input.acceptanceOn, input.stage == .execution || input.stage == .drying {
            list.append(input.acceptances == 0
                ? Todo(kind: .acceptance, title: "Abnahme", status: "Offen, mit Unterschrift", state: .open)
                : Todo(kind: .acceptance, title: "Abnahme", status: "Durchgeführt", state: .done))
        }
        if input.tasksOn {
            let sorted = input.openWork.enumerated().sorted { lhs, rhs in
                if lhs.element.isDefect != rhs.element.isDefect { return lhs.element.isDefect }
                let left = lhs.element.dueDate ?? "9999", right = rhs.element.dueDate ?? "9999"
                return left != right ? left < right : lhs.offset < rhs.offset
            }.map(\.element)
            for point in sorted {
                let overdue = point.dueDate.map { $0 < input.today } ?? false
                let kind = point.isDefect ? "Mangel" : "Aufgabe"
                let due = point.dueDate.map { overdue ? "überfällig seit \(dayText($0))" : "fällig am \(dayText($0))" }
                list.append(Todo(kind: .work(point.id), title: point.title.isEmpty ? kind : point.title,
                                 status: [kind, due].compactMap { $0 }.joined(separator: ", "),
                                 state: point.isDefect || overdue ? .attention : .open))
            }
        }
        // Offenes zuerst, die Reihenfolge innerhalb bleibt.
        return list.filter { $0.state != .done } + list.filter { $0.state == .done }
    }

    /// Anzahl der offenen Punkte (für die Überschrift „Zur Bearbeitung (3)“).
    public static func openCount(_ todos: [Todo]) -> Int {
        todos.filter { $0.state != .done }.count
    }

    /// „12.12.“ aus `yyyy-MM-dd`.
    static func dayText(_ day: String) -> String {
        let parts = day.split(separator: "-")
        guard parts.count == 3 else { return day }
        return "\(parts[2]).\(parts[1])."
    }

    // MARK: Zur Information

    public enum InfoBlock: String, CaseIterable, Sendable {
        case address, siteContact, hints, keyFacts, today, openTasks
    }

    /// Blöcke der Spalte „Zur Information“ in fester Reihenfolge; die Adresse steht immer da (sonst „Adresse fehlt“),
    /// die Kenndaten direkt danach, damit sie ohne Blättern sichtbar sind.
    public static func infoBlocks(hasSiteContact: Bool, hasHints: Bool, hasKeyFacts: Bool, hasToday: Bool, hasOpenTasks: Bool) -> [InfoBlock] {
        var list: [InfoBlock] = [.address]
        if hasKeyFacts { list.append(.keyFacts) }
        if hasSiteContact { list.append(.siteContact) }
        if hasHints { list.append(.hints) }
        if hasToday { list.append(.today) }
        if hasOpenTasks { list.append(.openTasks) }
        return list
    }

    /// Breite Darstellung: „Zur Information“ in zwei Spalten, damit alles Wichtige ohne Blättern zu sehen ist.
    /// Links der Ort (Adresse, Ansprechpartner, heutiger Einsatz), rechts die Baustelle (Kenndaten, Hinweise, Noch zu tun).
    public static func infoColumns(_ blocks: [InfoBlock]) -> (place: [InfoBlock], site: [InfoBlock]) {
        let place: Set<InfoBlock> = [.address, .siteContact, .today]
        return (blocks.filter { place.contains($0) }, blocks.filter { !place.contains($0) })
    }

    // MARK: Dokumentieren

    public enum Tile: String, CaseIterable, Sendable {
        case photo, video, note, signature, document, chat

        public var title: String {
            switch self {
            case .photo: "Foto"
            case .video: "Video"
            case .note: "Notiz"
            case .signature: "Unterschrift"
            case .document: "Dokument"
            case .chat: "Nachricht"
            }
        }
    }

    /// Kacheln „Dokumentieren“: Unterschrift nur mit Abnahme, Nachricht nur mit Chat; nur ansehen: nur die Nachricht.
    public static func tiles(acceptanceOn: Bool, chatOn: Bool, viewOnly: Bool) -> [Tile] {
        if viewOnly { return chatOn ? [.chat] : [] }
        return Tile.allCases.filter { tile in
            switch tile {
            case .signature: acceptanceOn
            case .chat: chatOn
            default: true
            }
        }
    }

    // MARK: Zusätzlich erfasst

    public enum CapturedKind: String, Sendable {
        case photo, video, document, note, diary
    }

    public struct Captured: Equatable, Sendable, Identifiable {
        public let id: String
        public let kind: CapturedKind
        public let title: String
        public let date: Date

        public init(id: String, kind: CapturedKind, title: String, date: Date) {
            self.id = id
            self.kind = kind
            self.title = title
            self.date = date
        }
    }

    /// Heute Erfasstes, neueste zuerst, höchstens `limit` Einträge.
    public static func capturedToday(_ items: [Captured], now: Date, calendar: Calendar = .current, limit: Int = 12) -> [Captured] {
        Array(items.filter { calendar.isDate($0.date, inSameDayAs: now) }
            .sorted { $0.date != $1.date ? $0.date > $1.date : $0.id < $1.id }
            .prefix(limit))
    }
}

/// Merkt auf dem Gerät, dass der Einsatz einer Bauakte heute abgeschlossen ist (Knopf „Einsatz abschließen“ der Ansicht
/// „Vor Ort“). Ohne Uhrzeit und getrennt von Ankunft und Abschluss auf „Heute“ (`SiteVisitStore`): keine Zeiterfassung.
public struct OnSiteFinishStore: Sendable {
    private let store: LocalStore

    public init(store: LocalStore) {
        self.store = store
    }

    static func key(_ bauakteId: UUID, day: String) -> String {
        "onsite.done.\(bauakteId.uuidString.lowercased()).\(day)"
    }

    public func isFinished(_ bauakteId: UUID, day: String) async -> Bool {
        (try? await store.meta(Self.key(bauakteId, day: day))) == "1"
    }

    public func markFinished(_ bauakteId: UUID, day: String) async {
        try? await store.setMeta(Self.key(bauakteId, day: day), "1")
    }
}

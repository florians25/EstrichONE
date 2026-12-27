import Foundation

/// Tablet-Ansicht „Bauakte vor Ort“: Schnellaktionen oben (Route starten, Ansprechpartner anrufen, Tagesbericht), die Spalten „Zur Information“
/// (zuerst Kenndaten, Standort, Hinweise und Zugang, Baustellenbedingungen und Bemerkungen), „Fotos und Videos“ als Vorschauleiste über
/// „Zur Bearbeitung“ (nur echte Aufgaben und Mängel) sowie „Zusätzlich erfasst“. Die Telefonansicht der Bauakte nutzt dieselben Punkte für
/// „Hinweise und Zugang“ und dieselben Zeilen der Baustellenbedingungen. Hier steht nur die Zusammenstellung;
/// die Oberfläche öffnet dieselben Formulare und dasselbe Menü „Erfassen“ wie auf dem Telefon.
/// Gleiche Regeln in Kotlin (`de.estrichone.core.OnSiteBoard`).
public enum OnSiteBoard {
    /// Zustand eines Knopfs bzw. Punkts: erledigt, offen oder offen und dringlich (Mangel, überfällig).
    public enum State: String, Equatable, Sendable {
        case done, open, attention
    }

    // MARK: Schnellaktionen oben

    /// Route starten (Karten-App), Ansprechpartner anrufen (bei mehreren mit Auswahl), Tagesbericht (einfaches Formular
    /// wie auf dem Telefon). Der Status steht als Kennzeichen im Kopf; keine Zeiterfassung, kein Abschluss des Einsatzes.
    public enum StepKind: String, CaseIterable, Sendable {
        case route, call, report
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
        /// Route möglich (Adresse oder Standort bekannt).
        public var hasRoute: Bool
        /// Namen der Ansprechpartner mit Telefonnummer (vor Ort, Kunde).
        public var callNames: [String]
        /// Texte der heutigen Einträge im Bautagebuch (auch ältere Vermerke zu Ankunft und Abschluss).
        public var todayDiaryTexts: [String]
        public var diaryOn: Bool
        public var tasksOn: Bool
        public var openWork: [WorkPoint]
        /// Nur ansehen (nicht zugeteilt): nichts zu bearbeiten.
        public var viewOnly: Bool

        public init(today: String, hasRoute: Bool = false, callNames: [String] = [], todayDiaryTexts: [String] = [], diaryOn: Bool = true, tasksOn: Bool = true,
                    openWork: [WorkPoint] = [], viewOnly: Bool = false) {
            self.today = today
            self.hasRoute = hasRoute
            self.callNames = callNames
            self.todayDiaryTexts = todayDiaryTexts
            self.diaryOn = diaryOn
            self.tasksOn = tasksOn
            self.openWork = openWork
            self.viewOnly = viewOnly
        }
    }

    /// Vermerke zu Ankunft und Abschluss (iOS „Angekommen um …“, „Fertig um …“) zählen nicht als Tagesbericht.
    public static func isVisitNote(_ text: String) -> Bool {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        return ["Angekommen um ", "Fertig um "].contains { trimmed.hasPrefix($0) }
    }

    /// Ist heute schon ein Tagesbericht erfasst (ein Eintrag, der mehr ist als ein Vermerk zu Ankunft oder Abschluss)?
    public static func hasReport(_ input: Input) -> Bool {
        input.todayDiaryTexts.contains { !$0.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && !isVisitNote($0) }
    }

    /// Schnellaktionen oben: Route starten (nur mit Adresse oder Standort), Ansprechpartner anrufen (nur mit Nummer),
    /// Tagesbericht (nur mit Bautagebuch, nicht beim reinen Ansehen). Was fehlt, wird ausgeblendet, nicht deaktiviert.
    public static func steps(_ input: Input) -> [Step] {
        var list: [Step] = []
        if input.hasRoute {
            list.append(Step(kind: .route, title: "Route starten", detail: "Navigation zur Baustelle", state: .open))
        }
        if let first = input.callNames.first {
            let detail = input.callNames.count == 1 ? first : "\(input.callNames.count) Kontakte zur Auswahl"
            list.append(Step(kind: .call, title: "Ansprechpartner anrufen", detail: detail, state: .open))
        }
        if input.diaryOn, !input.viewOnly {
            let done = hasReport(input)
            list.append(Step(kind: .report, title: "Tagesbericht", detail: done ? "Heute erfasst" : "Noch offen", state: done ? .done : .open))
        }
        return list
    }

    // MARK: Zur Bearbeitung

    /// Offene Aufgabe oder offener Mangel; `status` ist der Stand in Worten („Mangel, fällig am 12.12.“).
    public struct Todo: Equatable, Sendable, Identifiable {
        public let id: String
        public let title: String
        public let status: String
        public let state: State
    }

    /// Nur echte Aufgaben und Mängel: Mängel vor Aufgaben, jeweils nach Fälligkeit. Ohne Modul oder nur ansehen: nichts.
    public static func todos(_ input: Input) -> [Todo] {
        guard !input.viewOnly, input.tasksOn else { return [] }
        let sorted = input.openWork.enumerated().sorted { lhs, rhs in
            if lhs.element.isDefect != rhs.element.isDefect { return lhs.element.isDefect }
            let left = lhs.element.dueDate ?? "9999", right = rhs.element.dueDate ?? "9999"
            return left != right ? left < right : lhs.offset < rhs.offset
        }.map(\.element)
        return sorted.map { point in
            let overdue = point.dueDate.map { $0 < input.today } ?? false
            let kind = point.isDefect ? "Mangel" : "Aufgabe"
            let due = point.dueDate.map { overdue ? "überfällig seit \(dayText($0))" : "fällig am \(dayText($0))" }
            return Todo(id: point.id, title: point.title.isEmpty ? kind : point.title,
                        status: [kind, due].compactMap { $0 }.joined(separator: ", "),
                        state: point.isDefect || overdue ? .attention : .open)
        }
    }

    /// „12.12.“ aus `yyyy-MM-dd`.
    static func dayText(_ day: String) -> String {
        let parts = day.split(separator: "-")
        guard parts.count == 3 else { return day }
        return "\(parts[2]).\(parts[1])."
    }

    // MARK: Zur Information

    public enum InfoBlock: String, CaseIterable, Sendable {
        case keyFacts, address, siteNotes, conditions, remarks, siteContact, hints, today, openTasks
    }

    /// Blöcke der Spalte „Zur Information“ in fester Reihenfolge: zuerst die Kenndaten, dann der Standort (steht immer da,
    /// sonst „Adresse fehlt“), Hinweise und Zugang, die Baustellenbedingungen und die Bemerkungen, danach Ansprechpartner,
    /// weitere Hinweise, heutiger Einsatz und Noch zu tun. Leere Blöcke entfallen.
    public static func infoBlocks(hasSiteContact: Bool, hasHints: Bool, hasKeyFacts: Bool, hasToday: Bool, hasOpenTasks: Bool,
                                  hasSiteNotes: Bool = false, hasConditions: Bool = false, hasRemarks: Bool = false) -> [InfoBlock] {
        var list: [InfoBlock] = []
        if hasKeyFacts { list.append(.keyFacts) }
        list.append(.address)
        if hasSiteNotes { list.append(.siteNotes) }
        if hasConditions { list.append(.conditions) }
        if hasRemarks { list.append(.remarks) }
        if hasSiteContact { list.append(.siteContact) }
        if hasHints { list.append(.hints) }
        if hasToday { list.append(.today) }
        if hasOpenTasks { list.append(.openTasks) }
        return list
    }

    /// Breite Darstellung: „Zur Information“ in zwei Spalten, damit alles Wichtige ohne Blättern zu sehen ist. Zeilenweise
    /// gelesen: links Kenndaten, Hinweise und Zugang sowie Baustellenbedingungen, rechts Standort, Bemerkungen, Ansprechpartner,
    /// weitere Hinweise, heutiger Einsatz und Noch zu tun.
    public static func infoColumns(_ blocks: [InfoBlock]) -> (place: [InfoBlock], site: [InfoBlock]) {
        let left: Set<InfoBlock> = [.keyFacts, .siteNotes, .conditions]
        return (blocks.filter { left.contains($0) }, blocks.filter { !left.contains($0) })
    }

    /// Abschnitte der iPad-Ansicht unter Kopf und Kenndaten.
    public enum BoardSection: String, CaseIterable, Sendable {
        case today, siteNotes, hints, conditions, openTasks, address, media, work, siteContact, remarks, captured
    }

    /// Spalten nach der Breite des Inhalts: drei nur, wenn jede genug Platz für ganze Zeilen hat; hochkant und neben der Liste zwei.
    public static func boardColumnCount(width: Double, largeText: Bool) -> Int {
        if largeText || width < 640 { return 1 }
        return width >= 1080 ? 3 : 2
    }

    /// Verteilt die Abschnitte auf die Spalten: links, was vor Ort gilt (heutiger Einsatz, Hinweise, Bedingungen), daneben
    /// Standort, Fotos, offene Arbeit und Ansprechpartner. Leere Abschnitte entfallen; die Kenndaten stehen eigens darüber.
    public static func boardColumns(_ blocks: [InfoBlock], hasMedia: Bool, hasWork: Bool, hasCaptured: Bool, count: Int) -> [[BoardSection]] {
        var shown = Set(blocks.compactMap { BoardSection(rawValue: $0.rawValue) })
        if hasMedia { shown.insert(.media) }
        if hasWork { shown.insert(.work) }
        if hasCaptured { shown.insert(.captured) }
        let layout: [[BoardSection]] = switch count {
        case 3...: [[.today, .siteNotes, .conditions], [.address, .siteContact, .hints, .remarks, .openTasks], [.media, .work, .captured]]
        case 2: [[.today, .siteNotes, .hints, .conditions, .openTasks], [.address, .media, .work, .siteContact, .remarks, .captured]]
        default: [[.today, .siteNotes, .hints, .address, .work, .media, .conditions, .siteContact, .remarks, .openTasks, .captured]]
        }
        return layout.map { $0.filter(shown.contains) }.filter { !$0.isEmpty }
    }

    // MARK: Hinweise und Zugang, Baustellenbedingungen

    /// Punkt im Block „Hinweise und Zugang“ (ohne Bezeichnung) oder Zeile der Baustellenbedingungen mit Bezeichnung
    /// („Wasser vor Ort“: „Ja, Außenhahn an der Garage“).
    public struct ConditionPoint: Equatable, Sendable, Identifiable {
        public let id: String
        public let label: String?
        public let text: String
        /// „Nicht erfasst“: zurückhaltend darstellen.
        public let missing: Bool
        /// Kernaussage und Zusatz getrennt („Ja“ und „Unter dem Carport“), sonst `nil` (dann gilt `text`).
        public let status: String?
        public let note: String?
        public let available: Bool?
        /// SF Symbol der Angabe.
        public let symbol: String?

        public init(id: String, label: String?, text: String, missing: Bool = false, status: String? = nil, note: String? = nil,
                    available: Bool? = nil, symbol: String? = nil) {
            self.id = id
            self.label = label
            self.text = text
            self.missing = missing
            self.status = status
            self.note = note
            self.available = available
            self.symbol = symbol
        }
    }

    /// „Hinweise und Zugang“ als eigener Hinweisblock (Warnfarbe, Punkt für Punkt). Gleiche Punkte nur einmal.
    public static func siteNotePoints(_ siteNotes: String?) -> [ConditionPoint] {
        var seen = Set<String>()
        var list: [ConditionPoint] = []
        for (index, point) in FreeText.points(siteNotes).enumerated() where seen.insert(point.lowercased()).inserted {
            list.append(ConditionPoint(id: "note-\(index)", label: nil, text: point))
        }
        return list
    }

    /// Baustellenbedingungen als eigene, ruhige Karte (Bezeichnung über der Angabe): Zugang zum Gebäude, Anlieferung,
    /// Mischplatz, Wasser, Strom und Restsand. Was wörtlich schon unter „Hinweise und Zugang“ steht, entfällt hier.
    public static func conditionPoints(lines: [SiteCondition], siteNotes: String? = nil) -> [ConditionPoint] {
        let notes = Set(siteNotePoints(siteNotes).map { $0.text.lowercased() })
        return lines.filter { !notes.contains($0.value.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()) }.map { line in
            ConditionPoint(id: line.key.rawValue, label: line.label, text: line.value, missing: line.value == SiteConditions.notRecorded,
                           status: line.status, note: line.note, available: line.available, symbol: line.symbol)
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

    /// Vorschauleiste „Fotos und Videos“: die neuesten Aufnahmen (unabhängig vom Tag), höchstens `limit`.
    public static func mediaStrip(_ items: [Captured], limit: Int = 12) -> [Captured] {
        Array(items.filter { $0.kind == .photo || $0.kind == .video }
            .sorted { $0.date != $1.date ? $0.date > $1.date : $0.id < $1.id }
            .prefix(limit))
    }

    /// Heute Erfasstes ohne Fotos und Videos (die stehen schon in der Vorschauleiste), neueste zuerst, höchstens `limit` Einträge.
    public static func capturedToday(_ items: [Captured], now: Date, calendar: Calendar = .current, limit: Int = 12) -> [Captured] {
        Array(items.filter { $0.kind != .photo && $0.kind != .video && calendar.isDate($0.date, inSameDayAs: now) }
            .sorted { $0.date != $1.date ? $0.date > $1.date : $0.id < $1.id }
            .prefix(limit))
    }
}

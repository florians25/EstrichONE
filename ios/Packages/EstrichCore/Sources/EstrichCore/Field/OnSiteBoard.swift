import Foundation

/// Tablet-Ansicht „Bauakte vor Ort“: große Knöpfe oben (Status, Tagesbericht, Erfassen), die Spalten „Zur Information“
/// und „Zur Bearbeitung“ (nur echte Aufgaben und Mängel) sowie „Zusätzlich erfasst“. Hier steht nur die Zusammenstellung;
/// die Oberfläche öffnet dieselben Formulare und dasselbe Menü „Erfassen“ wie auf dem Telefon.
/// Gleiche Regeln in Kotlin (`de.estrichone.core.OnSiteBoard`).
public enum OnSiteBoard {
    /// Zustand eines Knopfs bzw. Punkts: erledigt, offen oder offen und dringlich (Mangel, überfällig).
    public enum State: String, Equatable, Sendable {
        case done, open, attention
    }

    // MARK: Knöpfe oben

    /// Status der Bauakte (Antippen öffnet den Statuswechsel), Tagesbericht (einfaches Formular wie auf dem Telefon),
    /// Erfassen (dasselbe Menü wie oben in der Bauakte). Keine Zeiterfassung, kein eigener Ablauf.
    public enum StepKind: String, CaseIterable, Sendable {
        case status, report, capture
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
        /// Texte der heutigen Einträge im Bautagebuch (auch ältere Vermerke zu Ankunft und Abschluss).
        public var todayDiaryTexts: [String]
        public var diaryOn: Bool
        public var tasksOn: Bool
        public var openWork: [WorkPoint]
        /// Nur ansehen (nicht zugeteilt): nichts zu bearbeiten.
        public var viewOnly: Bool

        public init(today: String, statusTitle: String = "", todayDiaryTexts: [String] = [], diaryOn: Bool = true, tasksOn: Bool = true,
                    openWork: [WorkPoint] = [], viewOnly: Bool = false) {
            self.today = today
            self.statusTitle = statusTitle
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

    /// Große Knöpfe oben: Status, Tagesbericht (nur mit Bautagebuch), Erfassen; nur ansehen: nur der Status.
    public static func steps(_ input: Input) -> [Step] {
        var list: [Step] = [Step(kind: .status, title: "Status", detail: input.statusTitle, state: .open)]
        guard !input.viewOnly else { return list }
        if input.diaryOn {
            let done = hasReport(input)
            list.append(Step(kind: .report, title: "Tagesbericht", detail: done ? "Heute erfasst" : "Noch offen", state: done ? .done : .open))
        }
        list.append(Step(kind: .capture, title: "Erfassen", detail: "Foto, Notiz, Mangel und mehr", state: .open))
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
}

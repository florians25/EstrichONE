import Foundation

/// Abschnitt „Hinweise“ auf „Heute“ nach den Einsätzen: was heute Aufmerksamkeit braucht, Wichtiges zuerst (offene Mängel,
/// dann Freigaben, Stundenzettel und Material, dann Aufgaben und Benachrichtigungen). Jede Zeile führt zu ihrer Liste.
public struct TodayHint: Equatable, Identifiable, Sendable {
    public enum Kind: String, Equatable, Sendable {
        case tasks, approvals, timesheets, material, messages
    }

    /// Rot für offene Mängel, Orange für Wartendes, sonst neutral.
    public enum Tone: Int, Equatable, Comparable, Sendable {
        case critical = 0, warning = 1, normal = 2

        public static func < (lhs: Tone, rhs: Tone) -> Bool { lhs.rawValue < rhs.rawValue }
    }

    public let kind: Kind
    public let title: String
    public let detail: String?
    /// Zahl rechts in der Zeile (leer, solange nicht geladen).
    public let value: String
    public let tone: Tone
    /// SF Symbol der Zeile.
    public let symbol: String

    public var id: String { kind.rawValue }
}

/// Stand für die Hinweise (lokal bzw. zuletzt geladen).
public struct TodayHintInput: Equatable, Sendable {
    /// Aufgaben und Mängel sichtbar (Module „Aufgaben“ bzw. „Mängel“).
    public var showsTasks: Bool
    /// Eigene Aufgaben geladen (sonst bleibt die Zahl leer).
    public var tasksLoaded: Bool
    public var openTasks: Int
    public var openDefects: Int
    public var pendingApprovals: Int
    /// Stundenzettel, die auf mich warten: in der Akkordpflege (Rolle Akkordpflege) bzw. mit gepflegtem Akkord zurück (Büro).
    public var timesheetsWaiting: Int
    public var timesheetsPiecework: Bool
    /// Offene Materialpositionen der heutigen Baustellen und die Baustelle mit den meisten.
    public var openMaterial: Int
    public var materialSite: String?
    public var unreadMessages: Int

    public init(showsTasks: Bool = true, tasksLoaded: Bool = true, openTasks: Int = 0, openDefects: Int = 0, pendingApprovals: Int = 0,
                timesheetsWaiting: Int = 0, timesheetsPiecework: Bool = false, openMaterial: Int = 0, materialSite: String? = nil,
                unreadMessages: Int = 0) {
        self.showsTasks = showsTasks
        self.tasksLoaded = tasksLoaded
        self.openTasks = openTasks
        self.openDefects = openDefects
        self.pendingApprovals = pendingApprovals
        self.timesheetsWaiting = timesheetsWaiting
        self.timesheetsPiecework = timesheetsPiecework
        self.openMaterial = openMaterial
        self.materialSite = materialSite
        self.unreadMessages = unreadMessages
    }
}

public enum TodayHints {
    /// Zeilen in der Reihenfolge der Dringlichkeit; bei gleicher Dringlichkeit in fester Reihenfolge.
    public static func make(_ input: TodayHintInput) -> [TodayHint] {
        var result: [TodayHint] = []
        if input.showsTasks {
            let defects = input.openDefects
            let detail: String? = defects > 0 ? (defects == 1 ? "davon 1 offener Mangel" : "davon \(defects) offene Mängel")
                : (input.tasksLoaded && input.openTasks == 0 ? "Alles erledigt" : nil)
            result.append(TodayHint(kind: .tasks, title: "Meine Aufgaben", detail: detail, value: input.tasksLoaded ? "\(input.openTasks)" : "",
                                    tone: defects > 0 ? .critical : .normal, symbol: defects > 0 ? "exclamationmark.triangle" : "checklist"))
        }
        if input.pendingApprovals > 0 {
            let count = input.pendingApprovals
            result.append(TodayHint(kind: .approvals, title: "Anträge genehmigen",
                                    detail: count == 1 ? "1 Antrag wartet auf Sie" : "\(count) Anträge warten auf Sie", value: "\(count)",
                                    tone: .warning, symbol: "checkmark.seal"))
        }
        if input.timesheetsWaiting > 0 {
            let count = input.timesheetsWaiting
            let detail = input.timesheetsPiecework
                ? (count == 1 ? "1 Stundenzettel zur Akkordpflege" : "\(count) Stundenzettel zur Akkordpflege")
                : (count == 1 ? "1 Stundenzettel mit gepflegtem Akkord" : "\(count) Stundenzettel mit gepflegtem Akkord")
            result.append(TodayHint(kind: .timesheets, title: "Stundenzettel", detail: detail, value: "\(count)", tone: .warning, symbol: "clock"))
        }
        if input.openMaterial > 0 {
            let count = input.openMaterial
            let positions = count == 1 ? "1 Position offen" : "\(count) Positionen offen"
            result.append(TodayHint(kind: .material, title: "Material", detail: input.materialSite.map { "\($0): \(positions)" } ?? positions,
                                    value: "\(count)", tone: .normal, symbol: "shippingbox"))
        }
        if input.unreadMessages > 0 {
            let count = input.unreadMessages
            result.append(TodayHint(kind: .messages, title: "Benachrichtigungen", detail: count == 1 ? "1 neue Benachrichtigung" : "\(count) neue Benachrichtigungen",
                                    value: "\(count)", tone: .normal, symbol: "bell"))
        }
        // Stabil sortieren: Dringlichkeit, dann die Reihenfolge oben.
        return result.enumerated().sorted { lhs, rhs in
            lhs.element.tone == rhs.element.tone ? lhs.offset < rhs.offset : lhs.element.tone < rhs.element.tone
        }.map(\.element)
    }

    /// Stundenzettel, die auf die Person warten: Akkordpflege sieht „zur Akkordpflege übergeben“, das Büro „Akkord gepflegt“.
    public static func waitingTimesheets(_ items: [TimesheetListItem], pieceworkOnly: Bool) -> Int {
        items.filter { $0.status == (pieceworkOnly ? .piecework : .pieceworkDone) }.count
    }

    /// Begrüßung nach Tageszeit mit Vornamen („Guten Morgen, Markus“); ohne Namen nur der Gruß.
    public static func greeting(name: String, hour: Int) -> String {
        let part = hour < 11 ? "Guten Morgen" : hour < 18 ? "Guten Tag" : "Guten Abend"
        let first = name.split(separator: " ").first.map(String.init) ?? ""
        return first.isEmpty ? part : "\(part), \(first)"
    }
}

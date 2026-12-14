import Foundation

/// Ein Eintrag im Kalender, gleich ob Termin oder Eintrag einer Ebene (Baustellenplanung, Abwesenheit).
public struct CalendarEntry: Equatable, Identifiable, Sendable {
    public enum Source: Equatable, Sendable {
        case event(CalendarOccurrence)
        case overlay(CalendarOverlayItem)
    }

    public let id: String
    public let title: String
    public let subtitle: String?
    public let start: Date
    /// Exklusiv.
    public let end: Date
    public let allDay: Bool
    /// `#RRGGBB`.
    public let color: String
    public let source: Source
    /// Noch nicht übertragen (lokal gespeichert).
    public var pending = false

    public var isOverlay: Bool { if case .overlay = source { true } else { false } }
    public var occurrence: CalendarOccurrence? { if case let .event(value) = source { value } else { nil } }
    public var overlayItem: CalendarOverlayItem? { if case let .overlay(value) = source { value } else { nil } }

    public init(id: String, title: String, subtitle: String?, start: Date, end: Date, allDay: Bool, color: String, source: Source) {
        self.id = id
        self.title = title
        self.subtitle = subtitle
        self.start = start
        self.end = max(end, start)
        self.allDay = allDay
        self.color = color
        self.source = source
    }

    public init?(_ occurrence: CalendarOccurrence, colors: [UUID: String] = [:], calendar: Calendar = .current) {
        guard let start = LocalDateTime.date(occurrence.start, calendar: calendar), let end = LocalDateTime.date(occurrence.end, calendar: calendar)
        else { return nil }
        let subtitle = [occurrence.location, occurrence.bauakteNumber].compactMap { $0?.isEmpty == false ? $0 : nil }.joined(separator: ", ")
        self.init(id: "e:\(occurrence.eventId.key):\(occurrence.occurrenceDate ?? "")", title: occurrence.title,
                  subtitle: subtitle.isEmpty ? nil : subtitle, start: start, end: end, allDay: occurrence.allDay,
                  color: occurrence.color ?? colors[occurrence.calendarId] ?? occurrence.calendarColor, source: .event(occurrence))
    }

    public init?(_ item: CalendarOverlayItem, calendar: Calendar = .current) {
        guard let start = LocalDateTime.date(item.start, calendar: calendar), let end = LocalDateTime.date(item.end, calendar: calendar) else { return nil }
        self.init(id: "o:\(item.layer):\(item.id.key):\(item.day)", title: item.title, subtitle: item.subtitle, start: start, end: end,
                  allDay: item.allDay, color: item.color, source: .overlay(item))
    }

    /// Liegt (teilweise) am Tag `day` (Beginn des Tages).
    public func touches(day: Date, calendar: Calendar = .current) -> Bool {
        let dayStart = calendar.startOfDay(for: day)
        guard let dayEnd = calendar.date(byAdding: .day, value: 1, to: dayStart) else { return false }
        if end <= start { return start >= dayStart && start < dayEnd }
        return start < dayEnd && end > dayStart
    }

    /// Ganztägig oder über Mitternacht hinweg: steht oben in der Tagesleiste statt im Zeitraster.
    public func isBanner(calendar: Calendar = .current) -> Bool {
        if allDay { return true }
        let startDay = calendar.startOfDay(for: start)
        guard let next = calendar.date(byAdding: .day, value: 1, to: startDay) else { return false }
        return end > next
    }

    /// Steht in der Kopfzeile statt im Zeitraster: ganztägig, mehrtägig oder Eintrag einer Ebene (Baustellenplanung,
    /// Abwesenheit). So bleiben gleichzeitige Termine im Raster breit genug, auch wenn ein Einsatz den ganzen Tag dauert.
    public func inHeader(calendar: Calendar = .current) -> Bool { isOverlay || isBanner(calendar: calendar) }
}

/// Ortszeit ohne Zone wie in der API (`2026-11-04T08:00:00`).
public enum LocalDateTime {
    public static func date(_ text: String, calendar: Calendar = .current) -> Date? {
        let halves = text.split(whereSeparator: { $0 == "T" || $0 == " " })
        guard let datePart = halves.first else { return nil }
        let day = datePart.split(separator: "-").compactMap { Int($0) }
        guard day.count == 3 else { return nil }
        let time = halves.count > 1 ? halves[1].split(separator: ":").prefix(2).compactMap { Int($0) } : []
        return calendar.date(from: DateComponents(year: day[0], month: day[1], day: day[2], hour: time.first ?? 0, minute: time.count > 1 ? time[1] : 0))
    }

    public static func string(_ date: Date, calendar: Calendar = .current) -> String {
        let parts = calendar.dateComponents([.year, .month, .day, .hour, .minute], from: date)
        return String(format: "%04d-%02d-%02dT%02d:%02d:00", parts.year ?? 0, parts.month ?? 0, parts.day ?? 0, parts.hour ?? 0, parts.minute ?? 0)
    }
}

/// Anordnung im Zeitraster wie im Google Kalender: Überschneidende Termine stehen nebeneinander, jeder so breit wie möglich.
public enum CalendarDayLayout {
    public struct Placement: Equatable, Sendable {
        public let id: String
        /// Minuten ab Tagesbeginn (auf den Tag begrenzt).
        public let startMinute: Int
        public let endMinute: Int
        /// Spalte (0 …) und Spaltenzahl der Gruppe; `span` Spalten breit.
        public let column: Int
        public let columns: Int
        public let span: Int

        public var leadingFraction: Double { Double(column) / Double(columns) }
        public var widthFraction: Double { Double(span) / Double(columns) }
    }

    /// Mindesthöhe in Minuten, damit kurze Termine lesbar bleiben.
    public static let minimumMinutes = 30

    public static func layout(_ entries: [CalendarEntry], day: Date, calendar: Calendar = .current) -> [Placement] {
        let dayStart = calendar.startOfDay(for: day)
        struct Item {
            let id: String
            let start: Int
            let end: Int
            let visualEnd: Int
        }
        let items: [Item] = entries.compactMap { entry in
            guard entry.touches(day: day, calendar: calendar), !entry.inHeader(calendar: calendar) else { return nil }
            let start = max(0, Int(entry.start.timeIntervalSince(dayStart) / 60))
            let end = min(24 * 60, max(start, Int(entry.end.timeIntervalSince(dayStart) / 60)))
            return Item(id: entry.id, start: start, end: end, visualEnd: min(24 * 60, max(end, start + minimumMinutes)))
        }.sorted { ($0.start, -$0.visualEnd, $0.id) < ($1.start, -$1.visualEnd, $1.id) }

        var result: [Placement] = []
        var cluster: [Item] = []
        var clusterEnd = -1

        func flush() {
            guard !cluster.isEmpty else { return }
            // Spalten der Reihe nach füllen: erste Spalte, deren letzter Termin schon zu Ende ist.
            var columnEnds: [Int] = []
            var assigned: [(Item, Int)] = []
            for item in cluster {
                if let index = columnEnds.firstIndex(where: { $0 <= item.start }) {
                    columnEnds[index] = item.visualEnd
                    assigned.append((item, index))
                } else {
                    columnEnds.append(item.visualEnd)
                    assigned.append((item, columnEnds.count - 1))
                }
            }
            let columns = columnEnds.count
            for (item, column) in assigned {
                // Nach rechts verbreitern, solange keine Spalte rechts davon zur selben Zeit belegt ist.
                var span = 1
                while column + span < columns {
                    let next = column + span
                    let blocked = assigned.contains { other, otherColumn in
                        otherColumn == next && other.start < item.visualEnd && other.visualEnd > item.start
                    }
                    if blocked { break }
                    span += 1
                }
                result.append(Placement(id: item.id, startMinute: item.start, endMinute: item.visualEnd, column: column, columns: columns, span: span))
            }
            cluster = []
            clusterEnd = -1
        }

        for item in items {
            if item.start >= clusterEnd { flush() }
            cluster.append(item)
            clusterEnd = max(clusterEnd, item.visualEnd)
        }
        flush()
        return result
    }

    /// Monatsansicht: höchstens `capacity` Einträge je Tag, der Rest als „+n weitere“.
    public static func monthCell(_ entries: [CalendarEntry], capacity: Int) -> (shown: [CalendarEntry], more: Int) {
        let sorted = sortedForDay(entries)
        guard sorted.count > capacity else { return (sorted, 0) }
        let shown = max(0, capacity - 1)
        return (Array(sorted.prefix(shown)), sorted.count - shown)
    }

    /// Tagesliste: ganztägige zuerst, dann nach Beginn, längere vor kürzeren.
    public static func sortedForDay(_ entries: [CalendarEntry]) -> [CalendarEntry] {
        entries.sorted { lhs, rhs in
            if lhs.allDay != rhs.allDay { return lhs.allDay }
            if lhs.start != rhs.start { return lhs.start < rhs.start }
            if lhs.end != rhs.end { return lhs.end > rhs.end }
            return lhs.title.localizedCompare(rhs.title) == .orderedAscending
        }
    }
}

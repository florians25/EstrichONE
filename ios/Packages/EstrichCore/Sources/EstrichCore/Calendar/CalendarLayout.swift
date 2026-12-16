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
                  color: occurrence.color ?? occurrence.categoryColor ?? colors[occurrence.calendarId] ?? occurrence.calendarColor,
                  source: .event(occurrence))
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

/// Anordnung im Zeitraster wie im Google Kalender: Fast gleichzeitig beginnende Termine stehen nebeneinander, deutlich
/// später beginnende werden eingerückt darübergelegt (Kaskade), zu viele parallele werden zu „+N“ zusammengefasst.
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
        /// Lage in der Tagesspalte (Anteile der Breite).
        public let leadingFraction: Double
        public let widthFraction: Double
        /// Kaskadenebene: höhere Ebenen liegen darüber.
        public var depth = 0
        /// Nicht leer: Sammelkachel „+N“ für Termine, die nicht mehr lesbar nebeneinander passen (Tippen zeigt sie alle).
        public var more: [String] = []

        public var isMore: Bool { !more.isEmpty }
    }

    /// Mindesthöhe in Minuten, damit immer eine Textzeile lesbar ist.
    public static let minimumMinutes = 30

    /// Mindestbreite einer Kachel in Punkten; schmaler wird nicht geteilt, sondern zu „+N“ zusammengefasst.
    public static let minimumTileWidth: Double = 48

    /// Unter dieser Breite (Punkte) zeigt eine Kachel nur noch die Farbe, der Text steht im Detail.
    public static let colorOnlyWidth: Double = 24

    /// Höchstens so viele Spalten nebeneinander (auch auf breiten Bildschirmen), danach „+N“ wie im Google Kalender.
    public static let maximumColumns = 4

    /// Beginnt ein Termin mindestens so viele Minuten nach den Terminen, mit denen er sich überschneidet, wird er leicht
    /// eingerückt darübergelegt statt daneben gestellt: Der Titel des unteren Termins bleibt oben sichtbar, der spätere bleibt breit.
    public static let cascadeMinutes = 45

    /// Einzug je Kaskadenebene als Anteil der Spaltenbreite; höchstens bis zur halben Breite.
    public static let cascadeIndent = 0.12
    static let maximumIndent = 0.5

    /// Spalten, die in eine Tagesspalte der Breite `width` lesbar passen (mindestens 2: eine Kachel und „+N“).
    public static func maxColumns(width: Double) -> Int {
        guard width.isFinite, width > 0 else { return 2 }
        return min(maximumColumns, max(2, Int(min(Double(maximumColumns), width / minimumTileWidth))))
    }

    /// Textzeilen einer Kachel nach Dauer: unter 45 Minuten eine Zeile („Titel, 9:00“), bis 90 Minuten Titel und Zeit, sonst auch der Ort.
    public static func textLines(minutes: Int) -> Int { minutes < 45 ? 1 : (minutes < 90 ? 2 : 3) }

    struct Item {
        let id: String
        let start: Int
        let end: Int
        let visualEnd: Int
    }

    final class Group {
        let left: Double
        let depth: Int
        var members: [(Item, Int)] = []
        var columnEnds: [Int] = []

        init(left: Double, depth: Int) {
            self.left = left
            self.depth = depth
        }

        func add(_ item: Item) {
            // Erste Spalte, deren letzter Termin schon zu Ende ist.
            if let index = columnEnds.firstIndex(where: { $0 <= item.start }) {
                columnEnds[index] = item.visualEnd
                members.append((item, index))
            } else {
                columnEnds.append(item.visualEnd)
                members.append((item, columnEnds.count - 1))
            }
        }
    }

    /// Ergebnis in Zeichenreihenfolge (Kaskaden zuletzt, also oben).
    public static func layout(_ entries: [CalendarEntry], day: Date, maxColumns: Int = .max, indent: Double = cascadeIndent,
                              calendar: Calendar = .current) -> [Placement] {
        let dayStart = calendar.startOfDay(for: day)
        let dayKey = Int(dayStart.timeIntervalSince1970)
        // Minuten nach der Uhr (Zeitumstellung), Ende nie vor dem Beginn; Lage wie die Beschriftung.
        let items: [Item] = CalendarEntry.unique(entries).compactMap { entry in
            guard entry.touches(day: day, calendar: calendar), !entry.inHeader(calendar: calendar) else { return nil }
            let span = CalendarGridMath.minutes(of: entry.start, entry.end, day: day, calendar: calendar)
            let start = span.start
            let end = span.end
            return Item(id: entry.id, start: start, end: end, visualEnd: min(24 * 60, max(end, start + minimumMinutes)))
        }.sorted { ($0.start, -$0.visualEnd, $0.id) < ($1.start, -$1.visualEnd, $1.id) }

        var groups: [Group] = []
        var placed: [(Item, Group)] = []
        for item in items {
            let active = placed.filter { $0.0.visualEnd > item.start }
            let recent = active.filter { item.start - $0.0.start < cascadeMinutes }
            let group: Group
            if active.isEmpty {
                group = Group(left: 0, depth: 0)
                groups.append(group)
            } else if let latest = recent.max(by: { ($0.0.start, $0.1.depth) < ($1.0.start, $1.1.depth) }) {
                group = latest.1
            } else {
                group = Group(left: min(maximumIndent, (active.map(\.1.left).max() ?? 0) + indent), depth: (active.map(\.1.depth).max() ?? 0) + 1)
                groups.append(group)
            }
            group.add(item)
            placed.append((item, group))
        }

        var result: [Placement] = []
        for (groupIndex, group) in groups.enumerated() {
            let groupWidth = 1 - group.left
            let needed = group.columnEnds.count
            let limit = maxColumns == .max ? Int.max : max(2, Int(Double(max(2, min(maxColumns, 64))) * groupWidth + 0.01))
            // Zu viele nebeneinander: die ersten Spalten bleiben lesbar, der Rest wird je Zeitabschnitt zu „+N“.
            let visibleColumns = needed > limit ? limit - 1 : needed
            let columns = max(1, needed > limit ? limit : needed)
            let shown = group.members.filter { $0.1 < visibleColumns }
            let hidden = group.members.filter { $0.1 >= visibleColumns }.map(\.0).sorted { $0.start < $1.start }
            var moreGroups: [[Item]] = []
            for item in hidden {
                if let last = moreGroups.last, item.start < (last.map(\.visualEnd).max() ?? 0) {
                    moreGroups[moreGroups.count - 1].append(item)
                } else {
                    moreGroups.append([item])
                }
            }
            let ranges = moreGroups.map { list in (list.map(\.start).min() ?? 0, list.map(\.visualEnd).max() ?? 0) }
            let unit = groupWidth / Double(columns)
            for (item, column) in shown {
                // Nach rechts verbreitern, solange keine Spalte rechts davon zur selben Zeit belegt ist.
                var span = 1
                while column + span < columns {
                    let next = column + span
                    let blocked = next >= visibleColumns
                        ? ranges.contains { $0.0 < item.visualEnd && $0.1 > item.start }
                        : shown.contains { other, otherColumn in otherColumn == next && other.start < item.visualEnd && other.visualEnd > item.start }
                    if blocked { break }
                    span += 1
                }
                result.append(Placement(id: item.id, startMinute: item.start, endMinute: item.visualEnd, column: column, columns: columns, span: span,
                                        leadingFraction: group.left + Double(column) * unit, widthFraction: Double(span) * unit, depth: group.depth))
            }
            for (index, list) in moreGroups.enumerated() {
                // Eindeutig je Tag, Gruppe und Abschnitt (zwei Kaskaden können zur selben Minute „+N“ zeigen).
                result.append(Placement(id: "more:\(dayKey):\(groupIndex):\(index):\(ranges[index].0)", startMinute: ranges[index].0,
                                        endMinute: ranges[index].1, column: visibleColumns, columns: columns, span: 1,
                                        leadingFraction: group.left + Double(visibleColumns) * unit, widthFraction: unit, depth: group.depth,
                                        more: list.map(\.id)))
            }
        }
        return result.sorted { ($0.depth, $0.startMinute) < ($1.depth, $1.startMinute) }
    }

    /// Balken in einer Reihe von Tagen (Woche im Monat, Kopfzeile von Tag, 3 Tage und Woche): `first` bis `last` sind
    /// Indizes in `days`, `lane` die Zeile. Mehrtägige Einträge laufen als ein Balken durch, Einzeltage stehen darunter.
    public struct Bar: Equatable, Sendable {
        public let id: String
        public let first: Int
        public let last: Int
        public let lane: Int

        public init(id: String, first: Int, last: Int, lane: Int) {
            self.id = id
            self.first = first
            self.last = last
            self.lane = lane
        }
    }

    public static func bars(_ entries: [CalendarEntry], days: [Date], calendar: Calendar = .current) -> [Bar] {
        let starts = days.map { calendar.startOfDay(for: $0) }
        let spans: [(entry: CalendarEntry, first: Int, last: Int)] = entries.compactMap { entry in
            let touched = starts.indices.filter { entry.touches(day: starts[$0], calendar: calendar) }
            guard let first = touched.first, let last = touched.last else { return nil }
            return (entry, first, last)
        }
        let sorted = spans.sorted { lhs, rhs in
            let left = (lhs.last - lhs.first, lhs.entry.allDay || lhs.entry.isBanner(calendar: calendar) ? 1 : 0)
            let right = (rhs.last - rhs.first, rhs.entry.allDay || rhs.entry.isBanner(calendar: calendar) ? 1 : 0)
            if left != right { return left > right }
            if lhs.first != rhs.first { return lhs.first < rhs.first }
            if lhs.entry.start != rhs.entry.start { return lhs.entry.start < rhs.entry.start }
            return lhs.entry.title.localizedCaseInsensitiveCompare(rhs.entry.title) == .orderedAscending
        }
        var lanes: [[ClosedRange<Int>]] = []
        var result: [Bar] = []
        for span in sorted {
            let range = span.first ... span.last
            let lane = lanes.firstIndex { taken in !taken.contains { $0.overlaps(range) } } ?? lanes.count
            if lane == lanes.count { lanes.append([]) }
            lanes[lane].append(range)
            result.append(Bar(id: span.entry.id, first: span.first, last: span.last, lane: lane))
        }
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

/// Schriftfarbe auf Kalenderfarben: die mit dem höheren Kontrast nach WCAG (dunkel oder weiß).
public enum CalendarContrast {
    static func luminance(_ hex: String) -> Double? {
        var text = hex.trimmingCharacters(in: .whitespaces)
        if text.hasPrefix("#") { text.removeFirst() }
        guard text.count == 6, let value = UInt32(text, radix: 16) else { return nil }
        func channel(_ shift: UInt32) -> Double {
            let c = Double((value >> shift) & 0xFF) / 255
            return c <= 0.03928 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4)
        }
        return 0.2126 * channel(16) + 0.7152 * channel(8) + 0.0722 * channel(0)
    }

    /// Kontrastverhältnis zweier Farben.
    public static func ratio(_ first: String, _ second: String) -> Double {
        guard let a = luminance(first), let b = luminance(second) else { return 1 }
        return (max(a, b) + 0.05) / (min(a, b) + 0.05)
    }

    /// Dunkle Schrift (`#1D1D1F`) statt Weiß, wenn sie auf `hex` besser lesbar ist.
    public static func prefersDarkText(_ hex: String) -> Bool { ratio(hex, "#1D1D1F") > ratio(hex, "#FFFFFF") }
}

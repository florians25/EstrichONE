import Foundation

/// Gleichzeitige Termine im Zeitraster nach dem Prinzip „Spalten mit Mindestbreite“: Termine, die sich (auch über andere)
/// überschneiden, bilden eine Gruppe; jeder bekommt die erste freie Spalte und wird nach rechts verbreitert, solange dort
/// zur selben Zeit nichts steht. Reicht die Breite nicht für alle Spalten in Mindestbreite, behalten die Kacheln die
/// Mindestbreite und liegen gestaffelt übereinander (die spätere Spalte oben), statt zu dünnen Streifen zu werden. So bleibt
/// jeder Termin sichtbar und antippbar; es gibt keine Sammelkachel.
public enum CalendarColumns {
    public struct Tile: Equatable, Sendable {
        public let id: String
        /// Minuten ab Tagesbeginn (auf den Tag begrenzt); `endMinute` mindestens `CalendarDayLayout.minimumMinutes` nach dem Beginn.
        public let startMinute: Int
        public let endMinute: Int
        /// Spalte und Spaltenzahl der Gruppe.
        public let column: Int
        public let columns: Int
        /// Lage und Breite in derselben Einheit wie die übergebene Breite (Punkte bzw. dp).
        public let leading: Double
        public let width: Double
        /// Liegt teilweise über einer anderen Kachel (gestaffelt): mit Rand in Hintergrundfarbe zeichnen.
        public let stacked: Bool
        /// Sichtbare Breite für den Text: gestaffelt bis zur nächsten darüberliegenden Kachel, sonst die volle Breite. So
        /// steht kein Text unter einer anderen Kachel und wird dort abgeschnitten.
        public let textWidth: Double
    }

    /// Mindestbreite einer Kachel: 64 (Platz für ein Wort), in schmalen Spalten (Woche am Telefon) 60 % der Spalte,
    /// mindestens 28 (gut antippbar), nie breiter als die Spalte.
    public static func minimumWidth(columnWidth: Double) -> Double {
        guard columnWidth.isFinite, columnWidth > 0 else { return 0 }
        return min(columnWidth, min(64, max(columnWidth * 3 / 5, 28)))
    }

    private struct Item {
        let id: String
        let start: Int
        let end: Int
    }

    /// Kacheln eines Tages in Zeichenreihenfolge (Spalte für Spalte, darin nach Beginn): spätere liegen oben.
    public static func layout(_ entries: [CalendarEntry], day: Date, width: Double, minimumWidth: Double,
                              calendar: Calendar = .current) -> [Tile] {
        let total = width.isFinite ? max(0, width) : 0
        let minimum = minimumWidth.isFinite ? max(0, min(total, minimumWidth)) : 0
        let items: [Item] = CalendarEntry.unique(entries).compactMap { entry in
            guard entry.touches(day: day, calendar: calendar), !entry.inHeader(calendar: calendar) else { return nil }
            let span = CalendarGridMath.minutes(of: entry.start, entry.end, day: day, calendar: calendar)
            let end = min(CalendarGridMath.minutesPerDay, max(span.end, span.start + CalendarDayLayout.minimumMinutes))
            return Item(id: entry.id, start: span.start, end: max(end, span.start + 1))
        }.sorted { ($0.start, -$0.end, $0.id) < ($1.start, -$1.end, $1.id) }

        // Gruppen: hängen über Überschneidungen zusammen (auch mittelbar).
        var groups: [[Item]] = []
        var groupEnd = Int.min
        for item in items {
            if groups.isEmpty || item.start >= groupEnd {
                groups.append([item])
                groupEnd = item.end
            } else {
                groups[groups.count - 1].append(item)
                groupEnd = max(groupEnd, item.end)
            }
        }

        var result: [Tile] = []
        for group in groups {
            var columnEnds: [Int] = []
            var assigned: [(Item, Int)] = []
            for item in group {
                if let index = columnEnds.firstIndex(where: { $0 <= item.start }) {
                    columnEnds[index] = item.end
                    assigned.append((item, index))
                } else {
                    columnEnds.append(item.end)
                    assigned.append((item, columnEnds.count - 1))
                }
            }
            let count = max(1, columnEnds.count)
            let unit = total / Double(count)
            let fits = count == 1 || unit >= minimum
            let tileWidth = fits ? unit : minimum
            let step = fits || count < 2 ? unit : (total - tileWidth) / Double(count - 1)
            for (item, column) in assigned {
                // Nach rechts verbreitern, solange keine Spalte rechts davon zur selben Zeit belegt ist.
                var span = 1
                while column + span < count {
                    let next = column + span
                    let blocked = assigned.contains { other, otherColumn in
                        otherColumn == next && other.start < item.end && other.end > item.start
                    }
                    if blocked { break }
                    span += 1
                }
                let leading = Double(column) * step
                let width = fits ? Double(span) * unit : min(total - leading, tileWidth + Double(span - 1) * step)
                let covered = !fits && column + span < count
                let visible = covered ? min(width, Double(span) * step) : width
                result.append(Tile(id: item.id, startMinute: item.start, endMinute: item.end, column: column, columns: count,
                                   leading: max(0, leading), width: max(0, width), stacked: !fits && column > 0,
                                   textWidth: max(0, visible)))
            }
        }
        return result.sorted { ($0.column, $0.startMinute, $0.id) < ($1.column, $1.startMinute, $1.id) }
    }
}

/// Text in Terminkacheln: nur ganze Wörter, nie mitten im Wort getrennt oder abgeschnitten. Die Wörter werden zeilenweise
/// umbrochen; die Schrift darf leicht kleiner werden (bis `minimumScale`). Passt schon das erste Wort nicht, zeigt die
/// Kachel nur ihre Farbe (der volle Titel steht im Detail und für VoiceOver). Passt ein späteres Wort nicht mehr, endet
/// der Text davor.
public enum CalendarTextFit {
    public enum Result: Equatable, Sendable {
        /// Zeilen aus ganzen Wörtern und Schriftfaktor (1 = Grundgröße).
        case lines([String], scale: Double)
        /// Kein Wort passt: nur die Farbe.
        case colorOnly

        public var lines: [String] { if case let .lines(value, _) = self { value } else { [] } }
    }

    public static let scales: [Double] = [1, 0.92, 0.85]

    /// `measure` misst einen Text in der Grundgröße (Breite in Punkten bzw. dp).
    public static func fit(_ text: String, available: Double, maxLines: Int, measure: (String) -> Double) -> Result {
        let words = text.split(whereSeparator: { $0 == " " || $0 == "\n" || $0 == "\t" }).map(String.init)
        guard !words.isEmpty, available.isFinite, available > 0, maxLines > 0 else { return .colorOnly }
        var best: (lines: [String], scale: Double, words: Int)?
        for scale in scales {
            let limit = available / scale
            let wrapped = wrap(words, limit: limit, maxLines: maxLines, measure: measure)
            guard !wrapped.lines.isEmpty else { continue }
            if wrapped.words == words.count { return .lines(wrapped.lines, scale: scale) }
            if best == nil || wrapped.words > best!.words { best = (wrapped.lines, scale, wrapped.words) }
        }
        guard let best else { return .colorOnly }
        return .lines(best.lines, scale: best.scale)
    }

    static func wrap(_ words: [String], limit: Double, maxLines: Int, measure: (String) -> Double) -> (lines: [String], words: Int) {
        var lines: [String] = []
        var current = ""
        var used = 0
        for word in words {
            let width = measure(word)
            guard width.isFinite, width <= limit else { break }
            if current.isEmpty {
                current = word
            } else {
                let joined = current + " " + word
                let size = measure(joined)
                if size.isFinite, size <= limit {
                    current = joined
                } else {
                    lines.append(current)
                    current = ""
                    if lines.count == maxLines { return (lines, used) }
                    current = word
                }
            }
            used += 1
        }
        if !current.isEmpty { lines.append(current) }
        return (lines, used)
    }
}

/// Monatsraster: so viele Wochenzeilen wie der Monat braucht (4 bis 6) und je Tag so viele Terminzeilen, wie in die
/// Zelle passen; der Rest steht als „+n“ in der letzten Zeile (`CalendarDayLayout.visibleBars`).
public enum CalendarMonthLayout {
    /// Wochenzeilen des Monats (Wochen ab `calendar.firstWeekday`).
    public static func weekCount(_ month: Date, calendar: Calendar = .current) -> Int {
        let first = CalendarPaging.page(containing: month, calendar: calendar)
        guard let days = calendar.range(of: .day, in: .month, for: first)?.count else { return 6 }
        let weekday = calendar.component(.weekday, from: first)
        let offset = (weekday - calendar.firstWeekday + 7) % 7
        return max(4, min(6, Int((Double(offset + days) / 7).rounded(.up))))
    }

    /// Tage des Rasters ab dem Wochenbeginn vor dem Monatsersten (`weekCount` Wochen).
    public static func days(_ month: Date, calendar: Calendar = .current) -> [Date] {
        let start = CalendarPaging.range(of: month, calendar: calendar).from
        return (0 ..< weekCount(month, calendar: calendar) * 7).compactMap { calendar.date(byAdding: .day, value: $0, to: start) }
    }

    /// Terminzeilen je Zelle (mindestens 1, höchstens 8).
    public static func lanes(cellHeight: Double, numberHeight: Double, laneHeight: Double) -> Int {
        guard cellHeight.isFinite, numberHeight.isFinite, laneHeight.isFinite, laneHeight > 0 else { return 1 }
        return max(1, min(8, Int(max(0, cellHeight - numberHeight) / laneHeight)))
    }
}

/// Einträge je Tag, einmal berechnet (statt je Zelle bzw. Spalte alle Einträge zu prüfen): Monat und Raster bleiben auch
/// mit Hunderten Terminen flüssig. Mehrtägige Einträge stehen an jedem berührten Tag; jede Kennung je Tag einmal.
public struct CalendarDayIndex: Sendable {
    private var byDay: [Date: [CalendarEntry]] = [:]
    private let calendar: Calendar

    public init(_ entries: [CalendarEntry], calendar: Calendar = .current) {
        self.calendar = calendar
        for entry in CalendarEntry.unique(entries) {
            var day = calendar.startOfDay(for: entry.start)
            var guardDays = 0
            while entry.touches(day: day, calendar: calendar), guardDays < 400 {
                byDay[day, default: []].append(entry)
                guard let next = calendar.date(byAdding: .day, value: 1, to: day) else { break }
                day = next
                guardDays += 1
            }
        }
        for key in byDay.keys { byDay[key] = CalendarDayLayout.sortedForDay(byDay[key] ?? []) }
    }

    /// Einträge des Tages, sortiert wie die Tagesliste (ganztägige zuerst, dann nach Beginn).
    public func entries(on day: Date) -> [CalendarEntry] { byDay[calendar.startOfDay(for: day)] ?? [] }

    /// Einträge, die mindestens einen der Tage berühren (jeder einmal, Reihenfolge der Tage).
    public func entries(touching days: [Date]) -> [CalendarEntry] {
        var seen = Set<String>()
        return days.flatMap { entries(on: $0) }.filter { seen.insert($0.id).inserted }
    }
}

extension CalendarGridMath {
    /// Wischen beim Blättern: 1 (weiter), -1 (zurück) oder 0 (zurückfedern). Ab einem Fünftel der Breite oder mit Schwung
    /// (vorhergesagt fast die halbe Breite).
    public static func pageDirection(translation: Double, predicted: Double, width: Double) -> Int {
        guard width.isFinite, width > 0, translation.isFinite else { return 0 }
        let fling = predicted.isFinite ? predicted : translation
        if translation < -width * 0.2 || fling < -width * 0.45 { return 1 }
        if translation > width * 0.2 || fling > width * 0.45 { return -1 }
        return 0
    }

    /// Antippen bzw. langes Drücken in freie Zeit: Beginn auf die Viertelstunde abgerundet (0 bis 23:45).
    public static func tapStart(minute: Double, step: Int = snapMinutes) -> Int {
        guard minute.isFinite, step > 0 else { return 0 }
        let value = max(0, min(Double(minutesPerDay - 1), minute))
        return Int(value) / step * step
    }

    /// Ganztägige Leiste: Zeilen, die zu sehen sind, und ob der Knopf zum Auf- und Zuklappen erscheint. Mehr als `collapsed`
    /// Zeilen lassen sich aufklappen (höchstens `expandedLimit`); zugeklappt steht in der letzten Zeile „+n“.
    public static func bannerRows(lanes: Int, expanded: Bool, collapsed: Int = 2, expandedLimit: Int = 6) -> (rows: Int, toggle: Bool) {
        let lanes = max(0, lanes)
        let collapsed = max(1, collapsed)
        guard lanes > collapsed else { return (lanes, false) }
        return (expanded ? min(lanes, max(collapsed, expandedLimit)) : collapsed, true)
    }

    /// Stundenbeschriftung: in schmaler Zeitspalte nur die Stunde („07“), sonst „07:00“.
    public static func hourLabel(_ hour: Int, compact: Bool) -> String {
        let value = max(0, min(23, hour))
        return compact ? String(format: "%02d", value) : String(format: "%02d:00", value)
    }
}

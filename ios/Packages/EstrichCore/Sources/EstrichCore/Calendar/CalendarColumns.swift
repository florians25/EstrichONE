import Foundation

/// Gleichzeitige Termine im Zeitraster nach dem Prinzip „Spalten mit Mindestbreite“: Termine, die sich (auch über andere)
/// überschneiden, bilden eine Gruppe; jeder bekommt die erste freie Spalte und wird nach rechts verbreitert, solange dort
/// zur selben Zeit nichts steht. Jede Kachel trägt Text: keine ist schmaler als die Mindestbreite der Ansicht
/// (`minimumWidth`, in der Woche am Telefon `narrowMinimumWidth` mit Titel in Wortstücken) und keine kürzer als eine
/// Textzeile (`CalendarDayLayout.minimumMinutes` bei kleinster Stundenhöhe). Passen nicht alle Spalten in Mindestbreite
/// nebeneinander, zeigt die Gruppe so viele Spalten wie neben der Sammelkachel passen und rechts daneben die
/// Sammelkachel mit Text („+3“), die nur die übrigen Termine zusammenfasst; Tippen darauf öffnet die Liste des Tages.
public enum CalendarColumns {
    public struct Tile: Equatable, Sendable {
        /// Kennung des Termins; bei einer Sammelkachel `more:` und die Kennung des ersten zusammengefassten Termins.
        public let id: String
        /// Minuten ab Tagesbeginn (auf den Tag begrenzt); `endMinute` mindestens `CalendarDayLayout.minimumMinutes` nach dem Beginn.
        public let startMinute: Int
        public let endMinute: Int
        /// Spalte und gezeigte Spaltenzahl der Gruppe (Sammelkachel eingerechnet).
        public let column: Int
        public let columns: Int
        /// Lage und Breite in derselben Einheit wie die übergebene Breite (Punkte bzw. dp).
        public let leading: Double
        public let width: Double
        /// Bei einer Sammelkachel die zusammengefassten Termine, sonst leer.
        public let hidden: [String]

        public var isMore: Bool { !hidden.isEmpty }
    }

    /// Kleinste Kachelbreite mit lesbarem Kurztitel in ganzen Wörtern bzw. „+3“ (Tag, 3 Tage, iPad).
    public static let textMinimumWidth = 40.0
    /// Woche am Telefon (Tagesspalte etwa 50): kleinste Kachelbreite mit Titel in Wortstücken, mindestens zwei Buchstaben
    /// je Zeile in 9 pt (`CalendarTextFit.pieces`). So stehen zwei Termine nebeneinander und daneben noch „+n“.
    public static let narrowMinimumWidth = 17.0
    /// Woche am Telefon: schmale Sammelkachel, „+“ und Zahl untereinander (`moreLines`).
    public static let narrowMoreWidth = 12.0
    /// Kleinste Kachelhöhe: eine Textzeile in der Rasterschrift.
    public static let textMinimumHeight = 16.0

    /// Mindestbreite je Spalte: Woche am Telefon `narrowMinimumWidth`, sonst in breiten Spalten (Tag) 56 und
    /// `textMinimumWidth`; nie breiter als die Spalte.
    public static func minimumWidth(columnWidth: Double, phoneWeek: Bool = false) -> Double {
        guard columnWidth.isFinite, columnWidth > 0 else { return 0 }
        if phoneWeek { return min(columnWidth, narrowMinimumWidth) }
        return min(columnWidth, columnWidth >= 200 ? 56 : textMinimumWidth)
    }

    /// Breite der Sammelkachel: Woche am Telefon `narrowMoreWidth`, sonst wie eine Spalte (`nil`).
    public static func moreWidth(phoneWeek: Bool) -> Double? { phoneWeek ? narrowMoreWidth : nil }

    /// Text der Sammelkachel: „+3 Termine“, wenn es passt, sonst „+3“.
    public static func moreText(_ count: Int, long: Bool) -> String { long ? "+\(count) " + (count == 1 ? "Termin" : "Termine") : "+\(count)" }

    /// Zeilen der Sammelkachel: „+3 Termine“, sonst „+3“, in schmaler Kachel „+“ über „3“ (wenn zwei Zeilen Platz haben).
    /// Immer mit Text.
    public static func moreLines(_ count: Int, available: Double, maxLines: Int, measure: (String) -> Double) -> [String] {
        let long = moreText(count, long: true)
        if available.isFinite, measure(long) <= available { return [long] }
        let short = moreText(count, long: false)
        if !available.isFinite || measure(short) <= available || maxLines < 2 { return [short] }
        return ["+", "\(count)"]
    }

    private struct Item {
        let id: String
        let start: Int
        let end: Int
    }

    /// Kacheln eines Tages, nach Spalte und Beginn sortiert; keine überdeckt eine andere.
    public static func layout(_ entries: [CalendarEntry], day: Date, width: Double, minimumWidth: Double, moreWidth: Double? = nil,
                              calendar: Calendar = .current) -> [Tile] {
        let items: [Item] = CalendarEntry.unique(entries).compactMap { entry in
            guard entry.touches(day: day, calendar: calendar), !entry.inHeader(calendar: calendar) else { return nil }
            let span = CalendarGridMath.minutes(of: entry.start, entry.end, day: day, calendar: calendar)
            let start = min(span.start, CalendarGridMath.minutesPerDay - CalendarDayLayout.minimumMinutes)
            let end = min(CalendarGridMath.minutesPerDay, max(span.end, start + CalendarDayLayout.minimumMinutes))
            return Item(id: entry.id, start: max(0, start), end: end)
        }
        return layout(items, width: width, minimumWidth: minimumWidth, moreWidth: moreWidth)
    }

    /// Kern der Anordnung ohne Kalender (für Tests): `items` als (Kennung, Beginn, Ende) in Minuten. `moreWidth`: Breite der
    /// Sammelkachel (`nil`: wie eine Spalte).
    public static func layout(spans: [(id: String, start: Int, end: Int)], width: Double, minimumWidth: Double,
                              moreWidth: Double? = nil) -> [Tile] {
        var seen = Set<String>()
        let items = spans.filter { seen.insert($0.id).inserted }.map { span -> Item in
            let start = max(0, min(span.start, CalendarGridMath.minutesPerDay - CalendarDayLayout.minimumMinutes))
            return Item(id: span.id, start: start, end: min(CalendarGridMath.minutesPerDay, max(span.end, start + CalendarDayLayout.minimumMinutes)))
        }
        return layout(items, width: width, minimumWidth: minimumWidth, moreWidth: moreWidth)
    }

    private static func layout(_ unsorted: [Item], width: Double, minimumWidth: Double, moreWidth: Double?) -> [Tile] {
        let total = width.isFinite ? max(0, width) : 0
        let minimum = minimumWidth.isFinite ? max(min(narrowMinimumWidth, total), min(total, minimumWidth)) : min(textMinimumWidth, total)
        let moreMinimum = moreWidth.map { $0.isFinite ? max(min(narrowMoreWidth, total), min(minimum, $0)) : minimum } ?? minimum
        let capacity = minimum > 0 ? max(1, Int((total / minimum).rounded(.down))) : 1
        let items = unsorted.sorted { ($0.start, -$0.end, $0.id) < ($1.start, -$1.end, $1.id) }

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
            // Passen alle Spalten, stehen sie nebeneinander; sonst so viele Spalten, wie neben der Sammelkachel
            // (`moreMinimum`) in Mindestbreite passen, und die Sammelkachel. Reicht der Platz, sind alle gleich breit.
            let visible: Int
            let unit: Double
            if count <= capacity {
                visible = count
                unit = total / Double(count)
            } else {
                visible = minimum > 0 ? max(0, min(count - 1, Int(((total - moreMinimum) / minimum).rounded(.down)))) : 0
                let equal = total / Double(visible + 1)
                unit = visible == 0 || (equal >= minimum && equal >= moreMinimum) ? equal : (total - moreMinimum) / Double(visible)
            }
            let shown = count <= capacity ? count : visible + 1
            var hidden: [Item] = []
            for (item, column) in assigned {
                guard column < visible else {
                    hidden.append(item)
                    continue
                }
                var span = 1
                while column + span < visible {
                    let next = column + span
                    let blocked = assigned.contains { other, otherColumn in
                        otherColumn == next && other.start < item.end && other.end > item.start
                    }
                    if blocked { break }
                    span += 1
                }
                result.append(Tile(id: item.id, startMinute: item.start, endMinute: item.end, column: column, columns: shown,
                                   leading: Double(column) * unit, width: Double(span) * unit, hidden: []))
            }
            // Sammelkacheln: verdeckte Termine, die sich (auch mittelbar) überschneiden, als eine Kachel mit Text.
            var clusters: [[Item]] = []
            var clusterEnd = Int.min
            for item in hidden.sorted(by: { ($0.start, $0.id) < ($1.start, $1.id) }) {
                if clusters.isEmpty || item.start >= clusterEnd {
                    clusters.append([item])
                    clusterEnd = item.end
                } else {
                    clusters[clusters.count - 1].append(item)
                    clusterEnd = max(clusterEnd, item.end)
                }
            }
            for cluster in clusters {
                let start = cluster.map(\.start).min() ?? 0
                let end = cluster.map(\.end).max() ?? start + CalendarDayLayout.minimumMinutes
                result.append(Tile(id: "more:" + cluster[0].id, startMinute: start, endMinute: end, column: visible, columns: shown,
                                   leading: Double(visible) * unit, width: total - Double(visible) * unit, hidden: cluster.map(\.id)))
            }
        }
        return result.sorted { ($0.column, $0.startMinute, $0.id) < ($1.column, $1.startMinute, $1.id) }
    }
}

/// Text in Terminkacheln: ganze Wörter, zeilenweise umbrochen; die Schrift darf leicht kleiner werden (bis 85 %). Passt
/// ein späteres Wort nicht mehr, endet der Text davor. Passt nicht einmal das erste Wort, wird es als Kurzform mit „…“
/// gezeigt: Jede Kachel trägt Text, nie nur ihre Farbe (der volle Titel steht im Detail und für VoiceOver).
public enum CalendarTextFit {
    public enum Result: Equatable, Sendable {
        /// Zeilen und Schriftfaktor (1 = Grundgröße).
        case lines([String], scale: Double)
        /// Kein Text vorhanden oder keine gültige Fläche.
        case colorOnly

        public var lines: [String] { if case let .lines(value, _) = self { value } else { [] } }
    }

    public static let scales: [Double] = [1, 0.92, 0.85]

    /// `measure` misst einen Text in der Grundgröße (Breite in Punkten bzw. dp). Mit `shorten: false` bleibt es bei ganzen
    /// Wörtern (`.colorOnly`, wenn keines passt), damit der Aufrufer zuerst einen kürzeren Titel versuchen kann.
    public static func fit(_ text: String, available: Double, maxLines: Int, shorten: Bool = true,
                           measure: (String) -> Double) -> Result {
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
        if let best { return .lines(best.lines, scale: best.scale) }
        guard shorten else { return .colorOnly }
        let scale = scales.last ?? 1
        return .lines([shortened(words[0], limit: available / scale, measure: measure)], scale: scale)
    }

    /// Titel für eine Kachel: der volle Titel, wenn er ganz passt; sonst der Kurztitel (ganz oder seine ersten Wörter);
    /// sonst die passenden Wörter des vollen Titels; erst zuletzt der gekürzte Kurztitel. Ergibt immer Text, wenn es einen gibt.
    public static func title(_ full: String, short: String, available: Double, maxLines: Int, measure: (String) -> Double) -> Result {
        func count(_ text: String) -> Int {
            text.split(whereSeparator: { $0 == " " || $0 == "\n" || $0 == "\t" }).count
        }
        func complete(_ result: Result, _ text: String) -> Bool {
            let lines = result.lines
            return !lines.isEmpty && count(lines.joined(separator: " ")) == count(text)
        }
        let whole = fit(full, available: available, maxLines: maxLines, shorten: false, measure: measure)
        if complete(whole, full) { return whole }
        let brief = fit(short, available: available, maxLines: maxLines, shorten: false, measure: measure)
        if complete(brief, short) { return brief }
        if !brief.lines.isEmpty { return brief }
        if !whole.lines.isEmpty { return whole }
        let shortest = short.split(separator: " ").isEmpty ? full : short
        return fit(shortest, available: available, maxLines: maxLines, measure: measure)
    }

    /// Schrift in schmalen Kacheln (Woche am Telefon): Grundgröße, notfalls etwas kleiner, damit je Zeile mindestens zwei
    /// Buchstaben stehen.
    public static let pieceScales: [Double] = [1, 0.9]

    /// Titel für eine schmale Kachel (Woche am Telefon): der volle Titel oder der Kurztitel, wenn er in ganzen Wörtern ganz
    /// passt; sonst der Kurztitel in Wortstücken (`pieces`). So bleiben in 15 bis 20 Punkten Breite mehrere Zeilen mit
    /// je zwei bis drei Buchstaben lesbar, etwa „Rü“, „ck“, „ruf“, statt eines einzelnen Buchstabens mit „…“.
    public static func narrowTitle(_ full: String, short: String, available: Double, maxLines: Int, measure: (String) -> Double) -> Result {
        func count(_ text: String) -> Int { text.split(whereSeparator: { $0 == " " || $0 == "\n" || $0 == "\t" }).count }
        for text in [full, short] where count(text) > 0 {
            let whole = fit(text, available: available, maxLines: maxLines, shorten: false, measure: measure)
            if count(whole.lines.joined(separator: " ")) == count(text) { return whole }
        }
        return pieces(count(short) > 0 ? short : full, available: available, maxLines: maxLines, measure: measure)
    }

    /// Text in Wortstücken: Wörter, die in eine Zeile passen, bleiben ganz; längere werden zeichenweise auf mehrere Zeilen
    /// verteilt. Höchstens `maxLines` Zeilen. Die Schrift wird nur kleiner (`pieceScales`), wenn sonst weniger als zwei
    /// Buchstaben in die erste Zeile passten. Ergibt immer Text, wenn es einen gibt (mindestens den ersten Buchstaben).
    public static func pieces(_ text: String, available: Double, maxLines: Int, measure: (String) -> Double) -> Result {
        let words = text.split(whereSeparator: { $0 == " " || $0 == "\n" || $0 == "\t" }).map(String.init)
        guard !words.isEmpty, available.isFinite, available > 0, maxLines > 0 else { return .colorOnly }
        let wanted = min(2, words[0].count)
        var first: [String] = []
        for scale in pieceScales {
            let lines = chunked(words, limit: available / scale, maxLines: maxLines, measure: measure)
            if first.isEmpty { first = lines }
            if (lines.first?.count ?? 0) >= wanted { return .lines(lines, scale: scale) }
        }
        return .lines(first, scale: 1)
    }

    static func chunked(_ words: [String], limit: Double, maxLines: Int, measure: (String) -> Double) -> [String] {
        func fits(_ value: String) -> Bool {
            let size = measure(value)
            return size.isFinite && size <= limit
        }
        var lines: [String] = []
        var current = ""
        for word in words {
            if lines.count >= maxLines { break }
            let joined = current.isEmpty ? word : current + " " + word
            if fits(joined) {
                current = joined
                continue
            }
            if !current.isEmpty {
                lines.append(current)
                current = ""
                if lines.count >= maxLines { break }
            }
            if fits(word) {
                current = word
                continue
            }
            // Zu langes Wort: in gleich lange Stücke, jede Zeile mit mindestens einem Zeichen.
            let parts = split(word, fits: fits)
            for (index, part) in parts.enumerated() {
                if index == parts.count - 1 {
                    current = part
                } else {
                    lines.append(part)
                    if lines.count >= maxLines { break }
                }
            }
            if lines.count >= maxLines {
                current = ""
                break
            }
        }
        if !current.isEmpty, lines.count < maxLines { lines.append(current) }
        return lines
    }

    /// Wort in Stücke, die je in eine Zeile passen: so wenige wie zeichenweise nötig, möglichst gleich lang („Nor“, „dri“,
    /// „ng“ statt „Nor“, „drin“, „g“).
    static func split(_ word: String, fits: (String) -> Bool) -> [String] {
        let characters = Array(word)
        var greedy: [String] = []
        var current = ""
        for character in characters {
            let next = current + String(character)
            if current.isEmpty || fits(next) {
                current = next
            } else {
                greedy.append(current)
                current = String(character)
            }
        }
        if !current.isEmpty { greedy.append(current) }
        let count = greedy.count
        guard count > 1 else { return greedy }
        var even: [String] = []
        var index = 0
        for part in 0 ..< count {
            let size = characters.count / count + (part < characters.count % count ? 1 : 0)
            even.append(String(characters[index ..< index + size]))
            index += size
        }
        return even.allSatisfy(fits) ? even : greedy
    }

    /// Längster Anfang des Wortes mit „…“, der in `limit` passt; mindestens der erste Buchstabe.
    static func shortened(_ word: String, limit: Double, measure: (String) -> Double) -> String {
        let characters = Array(word)
        var count = characters.count - 1
        while count > 1 {
            let candidate = String(characters[0 ..< count]) + "…"
            let size = measure(candidate)
            if size.isFinite, size <= limit { return candidate }
            count -= 1
        }
        return String(characters.first.map { [$0] } ?? [])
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

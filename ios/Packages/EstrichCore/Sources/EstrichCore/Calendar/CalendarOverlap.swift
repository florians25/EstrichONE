import Foundation

/// Gleichzeitige Termine im Zeitraster überlappend wie in gängigen Kalendern: Ein später beginnender Termin liegt leicht
/// eingerückt über dem früheren (mit Rand und Schatten), statt beide in schmale Spalten zu teilen. Der frühere behält
/// oben seine volle Titelzeile, denn ein darübergelegter Termin beginnt mindestens `titleMinutes` später. Termine, die fast
/// gleichzeitig beginnen (weniger als `titleMinutes` auseinander), würden sich die Titel verdecken und stehen deshalb
/// nebeneinander in einer Reihe.
///
/// Jede Kachel trägt Text: keine ist schmaler als `minimumWidth` (Einzug höchstens ein Viertel der Breite), keine kürzer als eine Textzeile
/// (`CalendarDayLayout.minimumMinutes`). Passen in einer Reihe nicht alle Termine in Mindestbreite nebeneinander, fasst
/// die letzte Kachel der Reihe die übrigen mit Text zusammen („+3“). `z` ist die Zeichenreihenfolge (größer liegt oben).
public enum CalendarOverlap {
    public struct Tile: Equatable, Sendable {
        /// Kennung des Termins; bei einer Sammelkachel `more:` und die Kennung des ersten zusammengefassten Termins.
        public let id: String
        /// Minuten ab Tagesbeginn (auf den Tag begrenzt), mindestens `CalendarDayLayout.minimumMinutes` lang.
        public let startMinute: Int
        public let endMinute: Int
        /// Lage und Breite in derselben Einheit wie die übergebene Breite (Punkte bzw. dp).
        public let leading: Double
        public let width: Double
        /// Einrückungsebene: 0 liegt unten, jede darübergelegte Reihe eine Ebene höher.
        public let depth: Int
        /// Zeichenreihenfolge: spätere Kacheln liegen über früheren.
        public let z: Int
        /// Bei einer Sammelkachel die zusammengefassten Termine, sonst leer.
        public let hidden: [String]

        public var isMore: Bool { !hidden.isEmpty }
        /// Liegt über einer anderen Kachel: mit Rand und Schatten zeichnen.
        public var isStacked: Bool { depth > 0 }
    }

    /// Höhe der Titelzeile einer Kachel samt Innenabstand (Punkte bzw. dp).
    public static let titleHeight = 20.0

    /// Minuten, die die Titelzeile bei dieser Stundenhöhe einnimmt (10 bis 60). Beginnt ein überlappender Termin früher als
    /// diese Spanne nach dem anderen, stehen beide nebeneinander.
    public static func titleMinutes(hourHeight: Double) -> Int {
        guard hourHeight.isFinite, hourHeight > 0 else { return 30 }
        return max(10, min(60, Int((titleHeight / hourHeight * 60).rounded(.up))))
    }

    /// Einzug je Ebene: ein Achtel der Spaltenbreite, mindestens 8 und höchstens 24.
    public static func indent(width: Double) -> Double {
        guard width.isFinite, width > 0 else { return 0 }
        return max(8, min(24, width * 0.125))
    }

    /// Größter Einzug: ein Viertel der Breite, damit auch tief gestapelte Kacheln in schmalen Spalten (Woche) breit
    /// genug für ihren Titel bleiben; nie mehr, als die Mindestbreite zulässt.
    public static func maximumIndent(total: Double, minimum: Double) -> Double {
        guard total.isFinite, total > 0 else { return 0 }
        return max(0, min(total * 0.25, total - max(0, minimum)))
    }

    private struct Item {
        let id: String
        let start: Int
        let end: Int
    }

    /// Reihe: Termine, die fast gleichzeitig beginnen, nebeneinander ab `base`.
    private final class Row {
        let base: Double
        let depth: Int
        var latestStart: Int
        var members: [(item: Item, column: Int)] = []
        var columnEnds: [Int] = []

        init(base: Double, depth: Int, start: Int) {
            self.base = base
            self.depth = depth
            latestStart = start
        }

        var end: Int { members.map(\.item.end).max() ?? 0 }

        func add(_ item: Item) {
            latestStart = max(latestStart, item.start)
            if let index = columnEnds.firstIndex(where: { $0 <= item.start }) {
                columnEnds[index] = item.end
                members.append((item, index))
            } else {
                columnEnds.append(item.end)
                members.append((item, columnEnds.count - 1))
            }
        }

        func active(at minute: Int) -> Bool { members.contains { $0.item.end > minute } }
    }

    /// Kacheln eines Tages in Zeichenreihenfolge (`z` aufsteigend).
    public static func layout(_ entries: [CalendarEntry], day: Date, width: Double, minimumWidth: Double, titleMinutes: Int,
                              calendar: Calendar = .current) -> [Tile] {
        let spans: [(id: String, start: Int, end: Int)] = CalendarEntry.unique(entries).compactMap { entry in
            guard entry.touches(day: day, calendar: calendar), !entry.inHeader(calendar: calendar) else { return nil }
            let span = CalendarGridMath.minutes(of: entry.start, entry.end, day: day, calendar: calendar)
            return (entry.id, span.start, span.end)
        }
        return layout(spans: spans, width: width, minimumWidth: minimumWidth, titleMinutes: titleMinutes)
    }

    /// Kern der Anordnung ohne Kalender (für Tests): Beginn und Ende in Minuten ab Tagesbeginn.
    public static func layout(spans: [(id: String, start: Int, end: Int)], width: Double, minimumWidth: Double, titleMinutes: Int) -> [Tile] {
        let total = width.isFinite ? max(0, width) : 0
        let minimum = minimumWidth.isFinite ? max(0, min(total, minimumWidth)) : min(total, CalendarColumns.textMinimumWidth)
        let title = max(1, titleMinutes)
        let step = indent(width: total)
        var seen = Set<String>()
        let items = spans.filter { seen.insert($0.id).inserted }.map { span -> Item in
            let start = max(0, min(span.start, CalendarGridMath.minutesPerDay - CalendarDayLayout.minimumMinutes))
            return Item(id: span.id, start: start, end: min(CalendarGridMath.minutesPerDay, max(span.end, start + CalendarDayLayout.minimumMinutes)))
        }.sorted { ($0.start, -$0.end, $0.id) < ($1.start, -$1.end, $1.id) }

        var rows: [Row] = []
        for item in items {
            let active = rows.filter { $0.active(at: item.start) }
            // Beginnt fast gleichzeitig mit einer laufenden Reihe: daneben (sonst verdeckte er deren Titel).
            if let row = active.last(where: { item.start - $0.latestStart < title }) {
                row.add(item)
                continue
            }
            let row: Row
            if let parent = active.last {
                // Darüberlegen: eine Ebene eingerückt, höchstens bis zu einem Viertel der Breite und nie schmaler als die
                // Mindestbreite (die Titelzeile der unteren bleibt ohnehin frei, weil die obere später beginnt).
                row = Row(base: min(parent.base + step, maximumIndent(total: total, minimum: minimum)), depth: parent.depth + 1, start: item.start)
            } else {
                row = Row(base: 0, depth: 0, start: item.start)
            }
            row.add(item)
            rows.append(row)
        }

        var result: [Tile] = []
        for row in rows {
            let available = max(0, total - row.base)
            let count = max(1, row.columnEnds.count)
            let capacity = minimum > 0 ? max(1, Int((available / minimum + 0.0001).rounded(.down))) : count
            let visible = count <= capacity ? count : capacity - 1
            let slots = count <= capacity ? count : capacity
            let unit = available / Double(slots)
            let shown = row.members.filter { $0.column < visible }
            let hidden = row.members.filter { $0.column >= visible }.map(\.item).sorted { ($0.start, $0.id) < ($1.start, $1.id) }
            // Zusammengefasste Termine: je zusammenhängendem Zeitabschnitt eine Kachel.
            var clusters: [[Item]] = []
            var clusterEnd = Int.min
            for item in hidden {
                if clusters.isEmpty || item.start >= clusterEnd {
                    clusters.append([item])
                    clusterEnd = item.end
                } else {
                    clusters[clusters.count - 1].append(item)
                    clusterEnd = max(clusterEnd, item.end)
                }
            }
            let ranges = clusters.map { ($0.map(\.start).min() ?? 0, $0.map(\.end).max() ?? 0) }
            for (item, column) in shown.sorted(by: { ($0.item.start, $0.column) < ($1.item.start, $1.column) }) {
                // Nach rechts verbreitern, solange dort zur selben Zeit nichts steht.
                var span = 1
                while column + span < slots {
                    let next = column + span
                    let blocked = next >= visible
                        ? ranges.contains { $0.0 < item.end && $0.1 > item.start }
                        : shown.contains { $0.column == next && $0.item.start < item.end && $0.item.end > item.start }
                    if blocked { break }
                    span += 1
                }
                result.append(Tile(id: item.id, startMinute: item.start, endMinute: item.end, leading: row.base + Double(column) * unit,
                                   width: Double(span) * unit, depth: row.depth, z: result.count, hidden: []))
            }
            for (index, cluster) in clusters.enumerated() {
                result.append(Tile(id: "more:" + cluster[0].id, startMinute: ranges[index].0, endMinute: ranges[index].1,
                                   leading: row.base + Double(visible) * unit, width: available - Double(visible) * unit, depth: row.depth,
                                   z: result.count, hidden: cluster.map(\.id)))
            }
        }
        return result
    }
}

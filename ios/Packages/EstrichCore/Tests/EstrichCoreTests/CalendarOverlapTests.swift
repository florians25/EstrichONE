import Foundation
import Testing
@testable import EstrichCore

/// Überlappende Kacheln im Zeitraster: Einzug, Zeichenreihenfolge, Mindestbreite mit Text und freie Titelzeile.
@Suite("Kalender: überlappende Kacheln")
struct CalendarOverlapTests {
    private let berlin: Calendar = {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        calendar.locale = Locale(identifier: "de_DE")
        calendar.firstWeekday = 2
        return calendar
    }()

    private func date(_ text: String) -> Date { LocalDateTime.date(text, calendar: berlin)! }

    private func entry(_ id: String, _ start: String, _ end: String, allDay: Bool = false) -> CalendarEntry {
        CalendarEntry(id: id, title: id, subtitle: nil, start: date(start), end: date(end), allDay: allDay, color: "#0A6ED1",
                      source: .event(CalendarOccurrence(eventId: UUID(), start: start, end: end, allDay: allDay, title: id, calendarId: UUID(),
                                                        calendarName: "Firmenkalender", calendarColor: "#0A6ED1", canEdit: true)))
    }

    private func span(_ id: String, _ start: String, _ end: String) -> (id: String, start: Int, end: Int) {
        func minutes(_ text: String) -> Int {
            let parts = text.split(separator: ":").compactMap { Int($0) }
            return parts[0] * 60 + parts[1]
        }
        return (id, minutes(start), minutes(end))
    }

    private func check(_ tiles: [CalendarOverlap.Tile], width: Double, minimum: Double, title: Int) {
        #expect(Set(tiles.map(\.id)).count == tiles.count)
        #expect(tiles.map(\.z) == Array(tiles.indices))
        for tile in tiles {
            #expect(tile.leading >= 0 && tile.width > 0)
            #expect(tile.leading + tile.width <= width + 0.01)
            // Keine Kachel ohne Text: nie schmaler als die Mindestbreite.
            #expect(tile.width >= minimum - 0.01)
            #expect(tile.startMinute >= 0 && tile.startMinute < tile.endMinute && tile.endMinute <= 24 * 60)
        }
        // Die Titelzeile jeder Kachel bleibt frei: Was darüber liegt und sich mit ihr überschneidet, beginnt mindestens eine
        // Titelzeile später.
        for lower in tiles {
            for upper in tiles where upper.z > lower.z {
                let sameTime = upper.startMinute < lower.endMinute && upper.endMinute > lower.startMinute
                let sameSpace = upper.leading < lower.leading + lower.width - 0.01 && upper.leading + upper.width > lower.leading + 0.01
                if sameTime && sameSpace { #expect(upper.startMinute - lower.startMinute >= title, "\(upper.id) verdeckt \(lower.id)") }
            }
        }
    }

    @Test("Titelzeile und Einzug nach Stundenhöhe bzw. Breite")
    func titleAndIndent() {
        #expect(CalendarOverlap.titleMinutes(hourHeight: 56) == 22)
        #expect(CalendarOverlap.titleMinutes(hourHeight: 200) == 10)
        #expect(CalendarOverlap.titleMinutes(hourHeight: 10) == 60)
        #expect(CalendarOverlap.titleMinutes(hourHeight: 0) == 30)
        #expect(CalendarOverlap.titleMinutes(hourHeight: .nan) == 30)
        #expect(CalendarOverlap.indent(width: 330) == 24)
        #expect(CalendarOverlap.indent(width: 100) == 12.5)
        #expect(CalendarOverlap.indent(width: 40) == 8)
        #expect(CalendarOverlap.indent(width: 0) == 0)
    }

    @Test("Allein volle Breite, später beginnender eingerückt darüber")
    func cascade() {
        let tiles = CalendarOverlap.layout(spans: [span("lang", "08:00", "12:00"), span("kurz", "09:00", "10:00"), span("allein", "14:00", "15:00")],
                                           width: 300, minimumWidth: 56, titleMinutes: 22)
        check(tiles, width: 300, minimum: 56, title: 22)
        let byId = Dictionary(uniqueKeysWithValues: tiles.map { ($0.id, $0) })
        #expect(byId["lang"]?.leading == 0)
        #expect(byId["lang"]?.width == 300)
        #expect(byId["lang"]?.depth == 0)
        #expect(byId["kurz"]?.leading == 24)
        #expect(byId["kurz"]?.width == 276)
        #expect(byId["kurz"]?.depth == 1)
        #expect(byId["kurz"]?.isStacked == true)
        #expect((byId["kurz"]?.z ?? 0) > (byId["lang"]?.z ?? 0))
        #expect(byId["allein"]?.width == 300)
        #expect(tiles.allSatisfy { !$0.isMore })
    }

    @Test("Fast gleichzeitig nebeneinander, danach eingerückt über beide")
    func rowThenCascade() {
        let tiles = CalendarOverlap.layout(spans: [span("a", "09:00", "11:00"), span("b", "09:10", "10:00"), span("c", "09:45", "10:30")],
                                           width: 300, minimumWidth: 56, titleMinutes: 22)
        check(tiles, width: 300, minimum: 56, title: 22)
        let byId = Dictionary(uniqueKeysWithValues: tiles.map { ($0.id, $0) })
        #expect(byId["a"]?.leading == 0)
        #expect(byId["a"]?.width == 150)
        #expect(byId["b"]?.leading == 150)
        #expect(byId["b"]?.depth == 0)
        #expect(byId["c"]?.leading == 24)
        #expect(byId["c"]?.depth == 1)
        #expect(tiles.map(\.id) == ["a", "b", "c"])
    }

    @Test("Zu viele gleichzeitige in schmaler Spalte: Sammelkachel mit Text")
    func collector() {
        let tiles = CalendarOverlap.layout(spans: (0 ..< 5).map { span("t\($0)", "09:00", "10:00") }, width: 100, minimumWidth: 40, titleMinutes: 22)
        check(tiles, width: 100, minimum: 40, title: 22)
        #expect(tiles.count == 2)
        #expect(tiles.first?.id == "t0")
        #expect(tiles.first?.width == 50)
        #expect(tiles.last?.isMore == true)
        #expect(tiles.last?.hidden == ["t1", "t2", "t3", "t4"])
        #expect(tiles.last?.leading == 50)
    }

    @Test("Viele Ebenen: Einzug endet bei einem Viertel der Breite bzw. an der Mindestbreite")
    func deepCascade() {
        let spans = (0 ..< 10).map { span("e\($0)", String(format: "%02d:%02d", 8 + $0 / 2, ($0 % 2) * 30), "20:00") }
        let tiles = CalendarOverlap.layout(spans: spans, width: 100, minimumWidth: 40, titleMinutes: 22)
        check(tiles, width: 100, minimum: 40, title: 22)
        #expect(tiles.count == 10)
        #expect(tiles.map(\.leading).max() == 25)
        #expect(tiles.map(\.width).min() == 75)
        #expect(tiles.map(\.depth) == Array(0 ..< 10))
        // Schmale Spalte: die Mindestbreite begrenzt stärker als das Viertel.
        #expect(CalendarOverlap.maximumIndent(total: 50, minimum: 40) == 10)
        #expect(CalendarOverlap.maximumIndent(total: 100, minimum: 40) == 25)
        #expect(CalendarOverlap.maximumIndent(total: .nan, minimum: 40) == 0)
    }

    @Test("Ungültige Werte ergeben gültige Kacheln")
    func invalid() {
        #expect(CalendarOverlap.layout(spans: [], width: 300, minimumWidth: 56, titleMinutes: 22).isEmpty)
        let tiles = CalendarOverlap.layout(spans: [span("a", "23:50", "23:55"), span("a", "09:00", "10:00")], width: .nan, minimumWidth: .nan, titleMinutes: 0)
        #expect(tiles.count == 1)
        #expect((tiles.first?.endMinute ?? 0) <= 24 * 60)
        #expect((tiles.first.map { $0.endMinute - $0.startMinute } ?? 0) >= CalendarDayLayout.minimumMinutes)
    }

    @Test("Zufällige Tage: jede Kachel mit Text und freier Titelzeile")
    func randomDays() {
        var generator = SeededGenerator(seed: 17)
        for _ in 0 ..< 300 {
            let width = [96.0, 110, 240, 330, 520].randomElement(using: &generator)!
            let minimum = CalendarColumns.minimumWidth(columnWidth: width)
            let title = [10, 22, 30, 45].randomElement(using: &generator)!
            let spans = (0 ..< Int.random(in: 1 ..< 14, using: &generator)).map { index -> (id: String, start: Int, end: Int) in
                let start = Int.random(in: 6 * 60 ..< 18 * 60, using: &generator) / 5 * 5
                return ("t\(index)", start, start + Int.random(in: 10 ..< 240, using: &generator))
            }
            check(CalendarOverlap.layout(spans: spans, width: width, minimumWidth: minimum, titleMinutes: title), width: width, minimum: minimum, title: title)
        }
    }

    @Test("Termine eines Tages aus Einträgen, ganztägige nicht im Raster")
    func fromEntries() {
        let day = date("2026-12-18T00:00:00")
        let tiles = CalendarOverlap.layout([entry("a", "2026-12-18T08:00:00", "2026-12-18T10:00:00"),
                                            entry("b", "2026-12-18T09:00:00", "2026-12-18T09:30:00"),
                                            entry("ganz", "2026-12-18T00:00:00", "2026-12-19T00:00:00", allDay: true),
                                            entry("morgen", "2026-12-19T08:00:00", "2026-12-19T09:00:00")],
                                           day: day, width: 300, minimumWidth: 56, titleMinutes: 22, calendar: berlin)
        #expect(tiles.map(\.id) == ["a", "b"])
        #expect(tiles.last?.depth == 1)
    }
}

/// Wiederholbare Zufallszahlen (SplitMix64) für die Prüfung vieler Tage.
private struct SeededGenerator: RandomNumberGenerator {
    private var state: UInt64
    init(seed: UInt64) { state = seed }
    mutating func next() -> UInt64 {
        state &+= 0x9E37_79B9_7F4A_7C15
        var value = state
        value = (value ^ (value >> 30)) &* 0xBF58_476D_1CE4_E5B9
        value = (value ^ (value >> 27)) &* 0x94D0_49BB_1331_11EB
        return value ^ (value >> 31)
    }
}

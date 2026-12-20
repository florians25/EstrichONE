import Foundation
import Testing
@testable import EstrichCore

/// Neukonzeption des Kalenders: parallele Termine in Spalten mit Mindestbreite, Text nur aus ganzen Wörtern, Monat mit
/// Terminzeilen, Index je Tag, Blättern, Antippen, ganztägige Leiste und Zoom.
@Suite("Kalender: Spalten, Text, Monat und Gesten")
struct CalendarColumnsTests {
    private let berlin: Calendar = {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        calendar.locale = Locale(identifier: "de_DE")
        calendar.firstWeekday = 2
        calendar.minimumDaysInFirstWeek = 4
        return calendar
    }()

    private func date(_ text: String) -> Date { LocalDateTime.date(text, calendar: berlin)! }

    private func entry(_ id: String, _ start: String, _ end: String, allDay: Bool = false) -> CalendarEntry {
        CalendarEntry(id: id, title: id, subtitle: nil, start: date(start), end: date(end), allDay: allDay, color: "#0A6ED1",
                      source: .event(CalendarOccurrence(eventId: UUID(), start: start, end: end, allDay: allDay, title: id, calendarId: UUID(),
                                                        calendarName: "Firmenkalender", calendarColor: "#0A6ED1", canEdit: true)))
    }

    private func check(_ tiles: [CalendarColumns.Tile], width: Double) {
        #expect(Set(tiles.map(\.id)).count == tiles.count)
        for tile in tiles {
            #expect(tile.leading.isFinite && tile.width.isFinite)
            #expect(tile.leading >= 0 && tile.width >= 0)
            #expect(tile.leading + tile.width <= width + 0.0001)
            #expect(tile.startMinute >= 0 && tile.endMinute <= 24 * 60 && tile.startMinute < tile.endMinute)
        }
    }

    @Test("Spalten: allein volle Breite, zwei nebeneinander, später freie Spalte wird mitgenutzt")
    func columnsSideBySide() {
        let day = date("2026-12-18T00:00:00")
        let entries = [
            entry("lang", "2026-12-18T08:00:00", "2026-12-18T12:00:00"),
            entry("kurz", "2026-12-18T09:00:00", "2026-12-18T10:00:00"),
            entry("später", "2026-12-18T10:30:00", "2026-12-18T11:00:00"),
            entry("allein", "2026-12-18T14:00:00", "2026-12-18T15:00:00"),
        ]
        let tiles = CalendarColumns.layout(entries, day: day, width: 300, minimumWidth: 64, calendar: berlin)
        check(tiles, width: 300)
        let byId = Dictionary(uniqueKeysWithValues: tiles.map { ($0.id, $0) })
        #expect(byId["allein"]?.width == 300)
        #expect(byId["lang"]?.width == 150)
        #expect(byId["kurz"]?.leading == 150)
        #expect(byId["später"]?.leading == 150)
        #expect(tiles.allSatisfy { !$0.isMore })
    }

    @Test("Spalten: fünf gleichzeitige in schmaler Spalte als Spalten mit Text und Sammelkachel statt Streifen")
    func columnsCollector() {
        let day = date("2026-12-18T00:00:00")
        let entries = (0 ..< 5).map { entry("t\($0)", "2026-12-18T09:00:00", "2026-12-18T10:00:00") }
        // Woche am Telefon: Spalte 50 breit, Platz für eine Kachel mit Text; alle fünf in einer Sammelkachel „+5“.
        let narrow = CalendarColumns.layout(entries, day: day, width: 50, minimumWidth: CalendarColumns.minimumWidth(columnWidth: 50), calendar: berlin)
        check(narrow, width: 50)
        #expect(narrow.count == 1)
        #expect(narrow.first?.hidden == ["t0", "t1", "t2", "t3", "t4"])
        #expect(narrow.first?.width == 50)
        // Drei Tage: Spalte 115, zwei Plätze: ein Termin und „+4“.
        let three = CalendarColumns.layout(entries, day: day, width: 115, minimumWidth: CalendarColumns.minimumWidth(columnWidth: 115), calendar: berlin)
        check(three, width: 115)
        #expect(three.map(\.id) == ["t0", "more:t1"])
        #expect(three.last?.hidden == ["t1", "t2", "t3", "t4"])
        #expect(three.allSatisfy { abs($0.width - 57.5) < 0.001 })
        // Tag: genug Platz, alle nebeneinander.
        let wide = CalendarColumns.layout(entries, day: day, width: 345, minimumWidth: CalendarColumns.minimumWidth(columnWidth: 345), calendar: berlin)
        #expect(wide.allSatisfy { !$0.isMore && abs($0.width - 69) < 0.001 })
        #expect(CalendarColumns.minimumWidth(columnWidth: 345) == 56)
        #expect(CalendarColumns.minimumWidth(columnWidth: 115) == 40)
        #expect(CalendarColumns.minimumWidth(columnWidth: 20) == 20)
        #expect(CalendarColumns.minimumWidth(columnWidth: .nan) == 0)
        #expect(CalendarColumns.moreText(3, long: true) == "+3 Termine")
        #expect(CalendarColumns.moreText(1, long: true) == "+1 Termin")
        #expect(CalendarColumns.moreText(3, long: false) == "+3")
    }

    @Test("Spalten: Sammelkachel nur über die verdeckten Termine, getrennt nach Zeit")
    func columnsCollectorClusters() {
        var spans: [(id: String, start: Int, end: Int)] = [(id: "lang", start: 480, end: 1020), (id: "früh", start: 540, end: 600),
                                                           (id: "spät", start: 900, end: 960)]
        let one = CalendarColumns.layout(spans: spans, width: 51, minimumWidth: CalendarColumns.minimumWidth(columnWidth: 51))
        check(one, width: 51)
        #expect(one.count == 1)
        #expect(one.first?.hidden.sorted() == ["früh", "lang", "spät"])
        spans.append((id: "dazu", start: 540, end: 600))
        let two = CalendarColumns.layout(spans: spans, width: 100, minimumWidth: 40)
        check(two, width: 100)
        let more = two.filter(\.isMore)
        #expect(more.count == 2)
        #expect(more.map(\.startMinute) == [540, 900])
        #expect(more.map(\.endMinute) == [600, 960])
    }

    @Test("Regel: keine Kachel schmaler oder kürzer als das Textminimum, jeder Termin erreichbar, keine Überdeckung")
    func columnsTextMinimum() {
        for width in stride(from: 40.0, through: 400, by: 3) {
            for parallel in 1 ... 8 {
                var spans: [(id: String, start: Int, end: Int)] = []
                for index in 0 ..< parallel {
                    let start: Int = 540 + index * 5
                    let length: Int = index % 2 == 0 ? 10 : 90
                    spans.append((id: "p\(index)", start: start, end: start + length))
                }
                spans.append((id: "kurz", start: 780, end: 780))
                spans.append((id: "nacht", start: 1435, end: 1440))
                let tiles = CalendarColumns.layout(spans: spans, width: width, minimumWidth: CalendarColumns.minimumWidth(columnWidth: width))
                check(tiles, width: width)
                let ids = tiles.flatMap { $0.isMore ? $0.hidden : [$0.id] }
                #expect(Set(ids) == Set(spans.map(\.id)))
                #expect(ids.count == Set(ids).count)
                for tile in tiles {
                    #expect(tile.width >= CalendarColumns.textMinimumWidth - 0.001, "Breite \(tile.width) bei \(width)/\(parallel)")
                    let height = Double(tile.endMinute - tile.startMinute) / 60 * CalendarGridMath.minimumHourHeight
                    #expect(height >= CalendarColumns.textMinimumHeight - 0.001)
                }
                for a in tiles {
                    for b in tiles where a.id != b.id && a.startMinute < b.endMinute && b.startMinute < a.endMinute {
                        #expect(a.leading + a.width <= b.leading + 0.001 || b.leading + b.width <= a.leading + 0.001)
                    }
                }
            }
        }
    }

    @Test("Woche am Telefon: zwei Titel nebeneinander, erst danach eine schmale Sammelkachel")
    func columnsPhoneWeek() {
        let day = date("2026-12-18T00:00:00")
        let five = (0 ..< 5).map { entry("t\($0)", "2026-12-18T09:00:00", "2026-12-18T10:00:00") }
        #expect(CalendarColumns.minimumWidth(columnWidth: 49, phoneWeek: true) == 17)
        #expect(CalendarColumns.minimumWidth(columnWidth: 10, phoneWeek: true) == 10)
        #expect(CalendarColumns.moreWidth(phoneWeek: true) == 12)
        #expect(CalendarColumns.moreWidth(phoneWeek: false) == nil)
        let tiles = CalendarColumns.layout(five, day: day, width: 49, minimumWidth: CalendarColumns.minimumWidth(columnWidth: 49, phoneWeek: true),
                                           moreWidth: CalendarColumns.moreWidth(phoneWeek: true), calendar: berlin)
        check(tiles, width: 49)
        #expect(tiles.map(\.id) == ["t0", "t1", "more:t2"])
        #expect(abs(tiles[0].width - 18.5) < 0.001 && abs(tiles[1].leading - 18.5) < 0.001)
        #expect(abs(tiles[2].leading - 37) < 0.001 && abs(tiles[2].width - 12) < 0.001)
        #expect(tiles[2].hidden == ["t2", "t3", "t4"])
        // Zwei gleichzeitige: je halbe Spalte, keine Sammelkachel.
        let two = CalendarColumns.layout(Array(five.prefix(2)), day: day, width: 49, minimumWidth: 17, moreWidth: 12, calendar: berlin)
        #expect(two.allSatisfy { !$0.isMore && abs($0.width - 24.5) < 0.001 })
        // Etwas breitere Spalte (Telefon quer): drei nebeneinander.
        let three = CalendarColumns.layout(Array(five.prefix(3)), day: day, width: 60, minimumWidth: 17, moreWidth: 12, calendar: berlin)
        #expect(three.allSatisfy { !$0.isMore && abs($0.width - 20) < 0.001 })
        // Ohne eigene Breite der Sammelkachel bleibt alles wie bisher (gleich breite Plätze).
        let classic = CalendarColumns.layout(five, day: day, width: 115, minimumWidth: 40, moreWidth: nil, calendar: berlin)
        #expect(classic.map(\.id) == ["t0", "more:t1"])
        #expect(classic.allSatisfy { abs($0.width - 57.5) < 0.001 })
        // Sammelkachel: „+3“ bzw. „+“ über „3“, immer Text.
        let measure: (String) -> Double = { Double($0.count) * 6.5 }
        #expect(CalendarColumns.moreLines(3, available: 100, maxLines: 2, measure: measure) == ["+3 Termine"])
        #expect(CalendarColumns.moreLines(3, available: 14, maxLines: 2, measure: measure) == ["+3"])
        #expect(CalendarColumns.moreLines(3, available: 10, maxLines: 2, measure: measure) == ["+", "3"])
        #expect(CalendarColumns.moreLines(3, available: 10, maxLines: 1, measure: measure) == ["+3"])
    }

    @Test("Regel Woche am Telefon: jede Kachel mit mindestens zwei Zeichen Text, jeder Termin genau einmal, keine Überdeckung")
    func columnsPhoneWeekRule() {
        // Rasterschrift 9 pt, breite Zeichen; in der Kachel 1 Punkt Abstand zum Nachbarn und je 1,5 Punkte Innenabstand.
        let measure: (String) -> Double = { Double($0.count) * 6.5 }
        let title = "Rückruf Lieferant"
        for width in stride(from: 34.0, through: 80, by: 1) {
            let minimum = CalendarColumns.minimumWidth(columnWidth: width, phoneWeek: true)
            for parallel in 1 ... 8 {
                var spans: [(id: String, start: Int, end: Int)] = []
                for index in 0 ..< parallel {
                    let start: Int = 540 + index * 5
                    let length: Int = index % 2 == 0 ? 10 : 90
                    spans.append((id: "p\(index)", start: start, end: start + length))
                }
                spans.append((id: "kurz", start: 780, end: 780))
                let tiles = CalendarColumns.layout(spans: spans, width: width, minimumWidth: minimum, moreWidth: CalendarColumns.moreWidth(phoneWeek: true))
                check(tiles, width: width)
                let ids = tiles.flatMap { $0.isMore ? $0.hidden : [$0.id] }
                #expect(Set(ids) == Set(spans.map(\.id)))
                #expect(ids.count == Set(ids).count)
                for tile in tiles {
                    let height = Double(tile.endMinute - tile.startMinute) / 60 * CalendarGridMath.minimumHourHeight
                    #expect(height >= CalendarColumns.textMinimumHeight - 0.001)
                    if tile.isMore {
                        #expect(tile.width >= CalendarColumns.narrowMoreWidth - 0.001, "Sammelkachel \(tile.width) bei \(width)/\(parallel)")
                        let lines = CalendarColumns.moreLines(tile.hidden.count, available: tile.width - 2, maxLines: 2, measure: measure)
                        #expect(lines.joined().count >= 2)
                    } else {
                        #expect(tile.width >= CalendarColumns.narrowMinimumWidth - 0.001, "Breite \(tile.width) bei \(width)/\(parallel)")
                        let fit = CalendarTextFit.narrowTitle(title, short: title, available: tile.width - 5, maxLines: 1, measure: measure)
                        #expect((fit.lines.first?.count ?? 0) >= 2, "Text \(fit.lines) bei \(tile.width)")
                    }
                }
                for a in tiles {
                    for b in tiles where a.id != b.id && a.startMinute < b.endMinute && b.startMinute < a.endMinute {
                        #expect(a.leading + a.width <= b.leading + 0.001 || b.leading + b.width <= a.leading + 0.001)
                    }
                }
            }
        }
    }

    @Test("Text in Wortstücken: ganze Wörter, wenn sie passen, sonst zeichenweise über mehrere Zeilen")
    func textPieces() {
        let measure: (String) -> Double = { Double($0.count) * 6 }
        #expect(CalendarTextFit.pieces("Rückruf Lieferant", available: 14, maxLines: 4, measure: measure).lines == ["Rü", "ck", "ru", "f"])
        #expect(CalendarTextFit.pieces("Rückruf Lieferant", available: 20, maxLines: 3, measure: measure).lines == ["Rüc", "kr", "uf"])
        #expect(CalendarTextFit.pieces("Abnahme EG", available: 20, maxLines: 4, measure: measure).lines == ["Abn", "ah", "me", "EG"])
        // Gleich lange Stücke statt eines einzelnen Buchstabens am Ende.
        #expect(CalendarTextFit.pieces("Nordring", available: 20, maxLines: 4, measure: measure).lines == ["Nor", "dri", "ng"])
        // Weniger als zwei Buchstaben in Grundgröße: etwas kleiner.
        if case let .lines(lines, scale) = CalendarTextFit.pieces("Wartung", available: 11, maxLines: 2, measure: measure) {
            #expect(lines == ["Wa", "rt"])
            #expect(scale < 1)
        } else {
            Issue.record("Wartung sollte in Stücken passen")
        }
        // Ganzer Titel bzw. Kurztitel, wenn er in ganzen Wörtern passt; sonst der Kurztitel in Stücken.
        #expect(CalendarTextFit.narrowTitle("Zahnarzt", short: "Zahnarzt", available: 50, maxLines: 2, measure: measure).lines == ["Zahnarzt"])
        #expect(CalendarTextFit.narrowTitle("Baubesprechung Kita", short: "Kita", available: 30, maxLines: 2, measure: measure).lines == ["Kita"])
        #expect(CalendarTextFit.narrowTitle("Rückruf Statiker", short: "Rückruf", available: 14, maxLines: 2, measure: measure).lines == ["Rü", "ck"])
        // Immer Text, auch bei einer Zeile und sehr wenig Platz.
        #expect(CalendarTextFit.pieces("Wartung", available: 2, maxLines: 1, measure: measure).lines == ["W"])
        #expect(CalendarTextFit.pieces("", available: 20, maxLines: 2, measure: measure) == .colorOnly)
        #expect(CalendarTextFit.pieces("Text", available: .nan, maxLines: 2, measure: measure) == .colorOnly)
    }

    @Test("Spalten: Randfälle ohne Absturz (Breite 0 oder NaN, doppelte Kennungen, 0 Minuten, kurz vor Mitternacht)")
    func columnsDegenerate() {
        let day = date("2026-12-18T00:00:00")
        let entries = [
            entry("a", "2026-12-18T09:00:00", "2026-12-18T09:00:00"),
            entry("a", "2026-12-18T09:00:00", "2026-12-18T10:00:00"),
            entry("spät", "2026-12-18T23:50:00", "2026-12-19T00:00:00"),
            entry("ganztägig", "2026-12-18T00:00:00", "2026-12-19T00:00:00", allDay: true),
        ]
        for width in [0, -10, .nan, .infinity, 300] as [Double] {
            let tiles = CalendarColumns.layout(entries, day: day, width: width, minimumWidth: 64, calendar: berlin)
            #expect(tiles.count == 2)
            #expect(tiles.allSatisfy { $0.leading.isFinite && $0.width.isFinite && $0.width >= 0 })
        }
        let late = CalendarColumns.layout(entries, day: day, width: 300, minimumWidth: 64, calendar: berlin).first { $0.id == "spät" }
        #expect(late?.endMinute == 24 * 60)
    }

    @Test("Text: ganze Wörter in Zeilen, im Notfall gekürzt, nie nur Farbe")
    func textFit() {
        let measure: (String) -> Double = { Double($0.count) * 6 }
        // „Baubesprechung“ (14 Zeichen = 84) passt nicht in 50: gekürzt mit „…“, nie nur Farbe.
        #expect(CalendarTextFit.fit("Baubesprechung Neubau Kita", available: 50, maxLines: 4, measure: measure).lines == ["Baubespr…"])
        #expect(CalendarTextFit.fit("Baubesprechung Neubau Kita", available: 50, maxLines: 4, shorten: false, measure: measure) == .colorOnly)
        #expect(CalendarTextFit.fit("Baubesprechung", available: 3, maxLines: 1, measure: measure).lines == ["B"])
        // Titel: voll, sonst Kurztitel, sonst passende Wörter, zuletzt gekürzt.
        #expect(CalendarTextFit.title("Abnahme EG", short: "Abnahme", available: 70, maxLines: 1, measure: measure).lines == ["Abnahme EG"])
        #expect(CalendarTextFit.title("Abnahme Halle Nord", short: "Abnahme", available: 50, maxLines: 1, measure: measure).lines == ["Abnahme"])
        #expect(CalendarTextFit.title("Kita Sonnenschein", short: "Baubesprechung", available: 40, maxLines: 1, measure: measure).lines == ["Kita"])
        #expect(CalendarTextFit.title("Baubesprechung Kita", short: "Baubesprechung", available: 26, maxLines: 1, measure: measure).lines == ["Baub…"])
        #expect(!CalendarTextFit.title("Text", short: "", available: 1, maxLines: 1, measure: measure).lines.isEmpty)
        // Bauakten-Nummer vorn: lieber der Kurztitel ohne Nummer als nur die Nummer.
        #expect(CalendarTextFit.title("2026-090 Halle Gewerbering", short: "Halle Gewerbering", available: 50, maxLines: 1, measure: measure).lines == ["Halle"])
        // Wörter einzeln umbrochen.
        #expect(CalendarTextFit.fit("Wartung Estrichpumpe", available: 72, maxLines: 3, measure: measure).lines == ["Wartung", "Estrichpumpe"])
        // Zeilen begrenzt: Text endet vor dem Wort, das keine Zeile mehr hat.
        #expect(CalendarTextFit.fit("Angebot Wohnanlage besprechen", available: 66, maxLines: 2, measure: measure).lines == ["Angebot", "Wohnanlage"])
        // Späteres Wort zu lang: Text endet davor.
        let cut = CalendarTextFit.fit("Halle Gewerbering", available: 40, maxLines: 3, measure: measure)
        #expect(cut.lines == ["Halle"])
        // Etwas kleinere Schrift, wenn dann alles passt.
        if case let .lines(lines, scale) = CalendarTextFit.fit("Zahnarzt", available: 44, maxLines: 1, measure: measure) {
            #expect(lines == ["Zahnarzt"])
            #expect(scale < 1 && scale >= 0.85)
        } else {
            Issue.record("Zahnarzt sollte verkleinert passen")
        }
        // Mehrere Wörter in einer Zeile.
        #expect(CalendarTextFit.fit("Abnahme EG", available: 200, maxLines: 1, measure: measure).lines == ["Abnahme EG"])
        // Ungültige Werte.
        #expect(CalendarTextFit.fit("", available: 100, maxLines: 2, measure: measure) == .colorOnly)
        #expect(CalendarTextFit.fit("Text", available: .nan, maxLines: 2, measure: measure) == .colorOnly)
        #expect(CalendarTextFit.fit("Text", available: 100, maxLines: 0, measure: measure) == .colorOnly)
        // Immer Text; ungekürzte Zeilen enthalten nur ganze Wörter.
        let title = "Estrichabnahme Bürogebäude Nordring mit Bauherr"
        let words = Set(title.split(separator: " ").map(String.init))
        for width in stride(from: 10.0, through: 200, by: 7) {
            let lines = CalendarTextFit.fit(title, available: width, maxLines: 3, measure: measure).lines
            #expect(!lines.isEmpty)
            for line in lines where !line.hasSuffix("…") && line.count > 1 {
                #expect(line.split(separator: " ").allSatisfy { words.contains(String($0)) })
                #expect(measure(line) * 0.85 <= width)
            }
        }
    }

    @Test("Monat: Wochenzeilen nach Bedarf, Terminzeilen je Zelle")
    func monthLayout() {
        // Februar 2027 beginnt am Montag und hat 28 Tage: vier Wochen. Dezember 2026: fünf. August 2027: sechs.
        #expect(CalendarMonthLayout.weekCount(date("2027-02-10T00:00:00"), calendar: berlin) == 4)
        #expect(CalendarMonthLayout.weekCount(date("2026-12-18T00:00:00"), calendar: berlin) == 5)
        #expect(CalendarMonthLayout.weekCount(date("2027-08-01T00:00:00"), calendar: berlin) == 6)
        let days = CalendarMonthLayout.days(date("2026-12-18T00:00:00"), calendar: berlin)
        #expect(days.count == 35)
        #expect(berlin.component(.day, from: days[0]) == 30)
        #expect(CalendarMonthLayout.lanes(cellHeight: 80, numberHeight: 22, laneHeight: 16) == 3)
        #expect(CalendarMonthLayout.lanes(cellHeight: 10, numberHeight: 22, laneHeight: 16) == 1)
        #expect(CalendarMonthLayout.lanes(cellHeight: .nan, numberHeight: 22, laneHeight: 16) == 1)
        #expect(CalendarMonthLayout.lanes(cellHeight: 900, numberHeight: 22, laneHeight: 16) == 8)
        // Chips mit „+n“: drei Zeilen, fünf Termine am Tag: zwei sichtbar, „+3“.
        let entries = (0 ..< 5).map { entry("m\($0)", "2026-12-18T0\($0 + 1):00:00", "2026-12-18T0\($0 + 2):00:00") }
        let week = (0 ..< 7).compactMap { berlin.date(byAdding: .day, value: $0, to: date("2026-12-14T00:00:00")) }
        let shown = CalendarDayLayout.visibleBars(CalendarDayLayout.bars(entries, days: week, calendar: berlin), dayCount: 7, capacity: 3)
        #expect(shown.visible.count == 2)
        #expect(shown.hidden[4] == 3)
    }

    @Test("Index je Tag: mehrtägige an jedem Tag, sortiert, jede Kennung einmal")
    func dayIndex() {
        let entries = [
            entry("spät", "2026-12-18T15:00:00", "2026-12-18T16:00:00"),
            entry("früh", "2026-12-18T08:00:00", "2026-12-18T09:00:00"),
            entry("früh", "2026-12-18T08:00:00", "2026-12-18T09:00:00"),
            entry("messe", "2026-12-18T00:00:00", "2026-12-20T00:00:00", allDay: true),
        ]
        let index = CalendarDayIndex(entries, calendar: berlin)
        #expect(index.entries(on: date("2026-12-18T12:00:00")).map(\.id) == ["messe", "früh", "spät"])
        #expect(index.entries(on: date("2026-12-19T00:00:00")).map(\.id) == ["messe"])
        #expect(index.entries(on: date("2026-12-20T00:00:00")).isEmpty)
        #expect(index.entries(touching: [date("2026-12-18T00:00:00"), date("2026-12-19T00:00:00")]).map(\.id) == ["messe", "früh", "spät"])
    }

    @Test("Blättern, Antippen, ganztägige Leiste, Stundenbeschriftung und Zoomgrenzen")
    func gestures() {
        #expect(CalendarGridMath.pageDirection(translation: -100, predicted: -100, width: 300) == 1)
        #expect(CalendarGridMath.pageDirection(translation: 100, predicted: 100, width: 300) == -1)
        #expect(CalendarGridMath.pageDirection(translation: -20, predicted: -200, width: 300) == 1)
        #expect(CalendarGridMath.pageDirection(translation: -20, predicted: -30, width: 300) == 0)
        #expect(CalendarGridMath.pageDirection(translation: .nan, predicted: 0, width: 300) == 0)
        #expect(CalendarGridMath.pageDirection(translation: -100, predicted: .nan, width: 300) == 1)
        #expect(CalendarGridMath.pageDirection(translation: -100, predicted: -100, width: 0) == 0)

        #expect(CalendarGridMath.tapStart(minute: 9 * 60 + 41) == 9 * 60 + 30)
        #expect(CalendarGridMath.tapStart(minute: -5) == 0)
        #expect(CalendarGridMath.tapStart(minute: 2000) == 23 * 60 + 45)
        #expect(CalendarGridMath.tapStart(minute: .nan) == 0)

        #expect(CalendarGridMath.bannerRows(lanes: 0, expanded: false) == (0, false))
        #expect(CalendarGridMath.bannerRows(lanes: 2, expanded: false) == (2, false))
        #expect(CalendarGridMath.bannerRows(lanes: 5, expanded: false) == (2, true))
        #expect(CalendarGridMath.bannerRows(lanes: 5, expanded: true) == (5, true))
        #expect(CalendarGridMath.bannerRows(lanes: 12, expanded: true) == (6, true))
        #expect(CalendarGridMath.bannerRows(lanes: -3, expanded: true) == (0, false))

        #expect(CalendarGridMath.hourLabel(7, compact: true) == "07")
        #expect(CalendarGridMath.hourLabel(7, compact: false) == "07:00")
        #expect(CalendarGridMath.hourLabel(99, compact: false) == "23:00")

        // Zoom bleibt in den Grenzen, auch mit NaN.
        #expect(CalendarGridMath.zoomed(base: 56, magnification: 10) == CalendarGridMath.maximumHourHeight)
        #expect(CalendarGridMath.zoomed(base: 56, magnification: 0.01) == CalendarGridMath.minimumHourHeight)
        #expect(CalendarGridMath.zoomed(base: .nan, magnification: .nan) == CalendarGridMath.defaultHourHeight)
    }
}

import Foundation
import Testing
@testable import EstrichCore

/// Randfälle des Zeitrasters (Woche, 3 Tage, Tag): nichts darf zu Indizes außerhalb des Bereichs, Division durch null,
/// `Int(NaN)` oder doppelten Kennungen führen.
@Suite("Kalender: Rechenwerk des Zeitrasters")
struct CalendarGridMathTests {
    private let berlin: Calendar = {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Europe/Berlin")!
        calendar.locale = Locale(identifier: "de_DE")
        calendar.firstWeekday = 2
        calendar.minimumDaysInFirstWeek = 4
        return calendar
    }()

    private func date(_ text: String) -> Date { LocalDateTime.date(text, calendar: berlin)! }

    private func occurrence(_ start: String, _ end: String, id: UUID = UUID(), allDay: Bool = false, title: String = "Termin",
                            occurrenceDate: String? = nil) -> CalendarOccurrence {
        CalendarOccurrence(eventId: id, occurrenceDate: occurrenceDate, start: start, end: end, allDay: allDay, title: title, calendarId: UUID(),
                           calendarName: "Firmenkalender", calendarColor: "#0A6ED1", canEdit: true)
    }

    private func entry(_ id: String, _ start: String, _ end: String, allDay: Bool = false) -> CalendarEntry {
        CalendarEntry(id: id, title: id, subtitle: nil, start: date(start), end: date(end), allDay: allDay, color: "#0A6ED1",
                      source: .event(occurrence(start, end, allDay: allDay, title: id)))
    }

    private func checkPlacements(_ placements: [CalendarDayLayout.Placement]) {
        #expect(Set(placements.map(\.id)).count == placements.count)
        for placement in placements {
            #expect(placement.startMinute >= 0)
            #expect(placement.endMinute <= 24 * 60)
            #expect(placement.startMinute <= placement.endMinute)
            #expect(placement.leadingFraction >= 0 && placement.leadingFraction < 1)
            #expect(placement.widthFraction > 0 && placement.leadingFraction + placement.widthFraction <= 1.0001)
            #expect(placement.leadingFraction.isFinite && placement.widthFraction.isFinite)
        }
    }

    @Test("Stundenhöhe und Zoom: Minimum, Maximum, 0, negativ, NaN und unendlich")
    func hourHeightAndZoom() {
        #expect(CalendarGridMath.clampedHourHeight(56) == 56)
        #expect(CalendarGridMath.clampedHourHeight(0) == CalendarGridMath.minimumHourHeight)
        #expect(CalendarGridMath.clampedHourHeight(-20) == CalendarGridMath.minimumHourHeight)
        #expect(CalendarGridMath.clampedHourHeight(500) == CalendarGridMath.maximumHourHeight)
        #expect(CalendarGridMath.clampedHourHeight(.nan) == CalendarGridMath.defaultHourHeight)
        #expect(CalendarGridMath.clampedHourHeight(.infinity) == CalendarGridMath.defaultHourHeight)
        #expect(CalendarGridMath.zoomed(base: 56, magnification: 10) == CalendarGridMath.maximumHourHeight)
        #expect(CalendarGridMath.zoomed(base: 56, magnification: 0.01) == CalendarGridMath.minimumHourHeight)
        #expect(CalendarGridMath.zoomed(base: 56, magnification: 0) == 56)
        #expect(CalendarGridMath.zoomed(base: 56, magnification: .nan) == 56)
        #expect(CalendarGridMath.zoomed(base: .nan, magnification: 2) == 112)
        #expect(CalendarGridMath.zoomed(base: 60, magnification: 1.5) == 90)
        // Umrechnung bleibt endlich, auch mit gespeicherter Höhe 0.
        #expect(CalendarGridMath.minutes(points: 28, hourHeight: 56) == 30)
        #expect(CalendarGridMath.minutes(points: 28, hourHeight: 0).isFinite)
        #expect(CalendarGridMath.minutes(points: .nan, hourHeight: 56) == 0)
        #expect(CalendarGridMath.points(minutes: 90, hourHeight: 40) == 60)
        #expect(CalendarGridMath.points(minutes: .infinity, hourHeight: 40) == 0)
    }

    @Test("Raster beim Ziehen: Runden, NaN, unendlich, große Werte")
    func snapping() {
        #expect(CalendarGridMath.snapped(minutes: 7.4) == 0)
        #expect(CalendarGridMath.snapped(minutes: 7.6) == 15)
        #expect(CalendarGridMath.snapped(minutes: -8) == -15)
        #expect(CalendarGridMath.snapped(minutes: .nan) == 0)
        #expect(CalendarGridMath.snapped(minutes: .infinity) == 0)
        #expect(CalendarGridMath.snapped(minutes: 1e30) == 2 * 24 * 60)
        #expect(CalendarGridMath.snapped(minutes: 20, step: 0) == 0)
        #expect(CalendarGridMath.snapped(points: 56, hourHeight: 56) == 60)
        #expect(CalendarGridMath.snapped(points: 10, hourHeight: 0) == 15)
    }

    @Test("Tage beim waagrechten Ziehen: nur innerhalb der Woche, Spaltenbreite 0 oder NaN")
    func dayShift() {
        #expect(CalendarGridMath.dayShift(translation: 120, column: 50, index: 2, count: 7) == 2)
        #expect(CalendarGridMath.dayShift(translation: 1000, column: 50, index: 5, count: 7) == 1)
        #expect(CalendarGridMath.dayShift(translation: -1000, column: 50, index: 2, count: 7) == -2)
        #expect(CalendarGridMath.dayShift(translation: 100, column: 0, index: 2, count: 7) == 0)
        #expect(CalendarGridMath.dayShift(translation: 100, column: .nan, index: 2, count: 7) == 0)
        #expect(CalendarGridMath.dayShift(translation: .infinity, column: 50, index: 2, count: 7) == 0)
        #expect(CalendarGridMath.dayShift(translation: 100, column: 50, index: 9, count: 7) == 0)
        #expect(CalendarGridMath.dayShift(translation: 100, column: 50, index: 0, count: 0) == 0)
        #expect(CalendarGridMath.dayShift(translation: 100, column: 50, index: 0, count: 1) == 0)
    }

    @Test("Minuten im Tag nach der Uhr: Zeitumstellung im Frühjahr und Herbst, über Mitternacht")
    func minutesOfDay() {
        // 29. März 2026: 02:00 wird 03:00 (Tag hat 23 Stunden). 10:00 steht trotzdem bei 10 Uhr.
        let spring = date("2026-03-29T00:00:00")
        #expect(CalendarGridMath.minuteOfDay(date("2026-03-29T10:00:00"), day: spring, calendar: berlin) == 600)
        // 25. Oktober 2026: 03:00 wird 02:00 (Tag hat 25 Stunden). 23:30 bleibt innerhalb des Tages.
        let autumn = date("2026-10-25T00:00:00")
        #expect(CalendarGridMath.minuteOfDay(date("2026-10-25T23:30:00"), day: autumn, calendar: berlin) == 1410)
        #expect(CalendarGridMath.minuteOfDay(date("2026-10-26T01:00:00"), day: autumn, calendar: berlin) == 1440)
        #expect(CalendarGridMath.minuteOfDay(date("2026-10-24T22:00:00"), day: autumn, calendar: berlin) == 0)
        // Über Mitternacht: am ersten Tag bis 24:00, am zweiten ab 0:00.
        let late = (date("2026-11-04T22:00:00"), date("2026-11-05T01:00:00"))
        let first = CalendarGridMath.minutes(of: late.0, late.1, day: date("2026-11-04T00:00:00"), calendar: berlin)
        #expect(first.start == 1320)
        #expect(first.end == 1440)
        let second = CalendarGridMath.minutes(of: late.0, late.1, day: date("2026-11-05T00:00:00"), calendar: berlin)
        #expect(second.start == 0)
        #expect(second.end == 60)
        // Ende vor Beginn: wie 0 Minuten.
        let backwards = CalendarGridMath.minutes(of: date("2026-11-04T10:00:00"), date("2026-11-04T09:00:00"), day: date("2026-11-04T00:00:00"),
                                                 calendar: berlin)
        #expect(backwards.start == 600)
        #expect(backwards.end == 600)

        let placements = CalendarDayLayout.layout([entry("Herbst", "2026-10-25T22:00:00", "2026-10-25T23:30:00"),
                                                   entry("Frühjahr", "2026-10-25T10:00:00", "2026-10-25T11:00:00")],
                                                  day: autumn, maxColumns: 2, calendar: berlin)
        #expect(placements.first { $0.id == "Herbst" }?.startMinute == 1320)
        #expect(placements.first { $0.id == "Herbst" }?.endMinute == 1410)
        #expect(placements.first { $0.id == "Frühjahr" }?.startMinute == 600)
        checkPlacements(placements)
        let springPlacements = CalendarDayLayout.layout([entry("früh", "2026-03-29T10:00:00", "2026-03-29T11:00:00")], day: spring, calendar: berlin)
        #expect(springPlacements.first?.startMinute == 600)
        #expect(springPlacements.first?.endMinute == 660)
    }

    @Test("Raster: 0 Minuten, Ende vor Beginn, kurz vor Mitternacht und doppelte Einträge")
    func degenerateEntries() {
        let day = date("2026-11-04T00:00:00")
        let zero = entry("null", "2026-11-04T09:00:00", "2026-11-04T09:00:00")
        let reversed = CalendarEntry(id: "verkehrt", title: "verkehrt", subtitle: nil, start: date("2026-11-04T12:00:00"),
                                     end: date("2026-11-04T11:00:00"), allDay: false, color: "#0A6ED1",
                                     source: .event(occurrence("2026-11-04T12:00:00", "2026-11-04T11:00:00")))
        #expect(reversed.end == reversed.start)
        let midnight = entry("spät", "2026-11-04T23:50:00", "2026-11-04T23:50:00")
        let placements = CalendarDayLayout.layout([zero, reversed, midnight, zero, zero], day: day, maxColumns: 2, calendar: berlin)
        checkPlacements(placements)
        #expect(placements.filter { $0.id == "null" }.count == 1)
        #expect(placements.first { $0.id == "null" }?.endMinute == 9 * 60 + CalendarDayLayout.minimumMinutes)
        #expect(placements.first { $0.id == "verkehrt" }?.startMinute == 12 * 60)
        #expect(placements.first { $0.id == "spät" }?.startMinute == 1430)
        #expect(placements.first { $0.id == "spät" }?.endMinute == 1440)
    }

    @Test("Viele parallele Termine: höchstens die erlaubten Spalten, Rest als „+N“, Kennungen eindeutig")
    func manyParallel() {
        let day = date("2026-11-04T00:00:00")
        var entries = (0 ..< 12).map { entry("p\($0)", "2026-11-04T08:00:00", "2026-11-04T10:00:00") }
        // Zwei Kaskaden mit eigenem „+N“ zur selben Zeit.
        entries += (0 ..< 6).map { entry("k\($0)", "2026-11-04T09:00:00", "2026-11-04T09:45:00") }
        for maxColumns in [1, 2, 3, 4, Int.max] {
            let placements = CalendarDayLayout.layout(entries, day: day, maxColumns: maxColumns, calendar: berlin)
            checkPlacements(placements)
            let shown = placements.filter { !$0.isMore }.map(\.id)
            let hidden = placements.flatMap(\.more)
            #expect(Set(shown + hidden).count == entries.count)
        }
        #expect(CalendarDayLayout.maxColumns(width: 50) == 2)
        #expect(CalendarDayLayout.maxColumns(width: 0) == 2)
        #expect(CalendarDayLayout.maxColumns(width: .nan) == 2)
        #expect(CalendarDayLayout.maxColumns(width: .infinity) == 2)
        #expect(CalendarDayLayout.maxColumns(width: 1e12) == CalendarDayLayout.maximumColumns)
    }

    @Test("Ganztägig über mehrere Tage: Balken, „+n“ je Tag, ungültige Balken ohne Absturz")
    func banners() {
        let days = (0 ..< 7).map { berlin.date(byAdding: .day, value: $0, to: date("2026-11-02T00:00:00"))! }
        let entries = [
            entry("Urlaub", "2026-11-02T00:00:00", "2026-11-07T00:00:00", allDay: true),
            entry("Messe", "2026-11-03T00:00:00", "2026-11-05T00:00:00", allDay: true),
            entry("Feier", "2026-11-04T00:00:00", "2026-11-05T00:00:00", allDay: true),
            entry("Nacht", "2026-11-04T22:00:00", "2026-11-05T02:00:00"),
            entry("davor", "2026-10-30T00:00:00", "2026-11-03T00:00:00", allDay: true),
        ]
        let bars = CalendarDayLayout.bars(entries, days: days, calendar: berlin)
        #expect(bars.allSatisfy { $0.first <= $0.last && $0.first >= 0 && $0.last < days.count })
        let result = CalendarDayLayout.visibleBars(bars, dayCount: days.count, capacity: 2)
        #expect(result.hidden.count == days.count)
        #expect(result.visible.allSatisfy { $0.lane < 2 })
        // Jeder Eintrag ist sichtbar oder als „+n“ gezählt.
        for index in days.indices {
            let total = bars.filter { $0.first <= index && $0.last >= index }.count
            let shown = result.visible.filter { $0.first <= index && $0.last >= index }.count
            #expect(shown + result.hidden[index] == total)
        }
        #expect(CalendarDayLayout.laneCount(bars, limit: 2) == 2)
        #expect(CalendarDayLayout.laneCount([], limit: 2) == 0)

        let broken = [CalendarDayLayout.Bar(id: "a", first: 5, last: 2, lane: 0), CalendarDayLayout.Bar(id: "b", first: -3, last: 30, lane: 4),
                      CalendarDayLayout.Bar(id: "c", first: 9, last: 12, lane: 0), CalendarDayLayout.Bar(id: "d", first: 0, last: 0, lane: -1)]
        let safe = CalendarDayLayout.visibleBars(broken, dayCount: 7, capacity: 0)
        #expect(safe.visible.allSatisfy { $0.first >= 0 && $0.last <= 6 && $0.first <= $0.last })
        #expect(!safe.visible.contains { $0.id == "c" })
        #expect(CalendarDayLayout.visibleBars(broken, dayCount: 0, capacity: 3).hidden.isEmpty)
    }

    @Test("Verschieben und Dauer: über Tage und Zeitumstellung, Mindestdauer")
    func moveAndResize() {
        // Freitag 10:00 auf Sonntag der Zeitumstellung: bleibt 10:00 und eine Stunde lang.
        let start = date("2026-03-27T10:00:00")
        let end = date("2026-03-27T11:00:00")
        let moved = CalendarGridMath.shifted(start: start, end: end, days: 2, minutes: 30, calendar: berlin)
        #expect(moved.map { LocalDateTime.string($0.start, calendar: berlin) } == "2026-03-29T10:30:00")
        #expect(moved.map { $0.end.timeIntervalSince($0.start) } == 3600)
        #expect(CalendarGridMath.shifted(start: start, end: end, days: 0, minutes: 0, calendar: berlin).map { _ in 1 } == nil)
        // Ende vor Beginn: Dauer 0.
        let reversed = CalendarGridMath.shifted(start: end, end: start, days: 0, minutes: 15, calendar: berlin)
        #expect(reversed.map { $0.end == $0.start } == true)

        #expect(CalendarGridMath.resizedEnd(start: start, end: end, minutes: 30) == end.addingTimeInterval(1800))
        #expect(CalendarGridMath.resizedEnd(start: start, end: end, minutes: -300) == start.addingTimeInterval(900))
        #expect(CalendarGridMath.resizedEnd(start: start, end: end, minutes: 0) == nil)
        #expect(CalendarGridMath.resizedEnd(start: start, end: start.addingTimeInterval(900), minutes: -15) == nil)
    }

    @Test("Erste Stunde, Spaltenbreite und Textzeilen")
    func startAndSizes() {
        let week = (0 ..< 7).map { berlin.date(byAdding: .day, value: $0, to: date("2026-12-14T00:00:00"))! }
        #expect(CalendarGridMath.startHour(days: week, now: date("2026-12-16T13:30:00"), calendar: berlin) == 7)
        #expect(CalendarGridMath.startHour(days: week, now: date("2026-12-16T06:30:00"), calendar: berlin) == 5)
        #expect(CalendarGridMath.startHour(days: week, now: date("2026-12-16T19:00:00"), calendar: berlin, visibleHours: 10) == 11)
        #expect(CalendarGridMath.startHour(days: week, now: date("2026-12-16T22:00:00"), calendar: berlin, visibleHours: 30) == 0)
        #expect(CalendarGridMath.startHour(days: week, now: date("2026-12-16T00:20:00"), calendar: berlin) == 0)
        #expect(CalendarGridMath.startHour(days: week, now: date("2026-12-16T23:30:00"), calendar: berlin) == 16)
        #expect(CalendarGridMath.startHour(days: week, now: date("2026-12-22T09:00:00"), calendar: berlin) == 7)
        #expect(CalendarGridMath.startHour(days: [], now: date("2026-12-22T09:00:00"), calendar: berlin) == 7)
        #expect(CalendarGridMath.columnWidth(total: 350, count: 7) == 50)
        #expect(CalendarGridMath.columnWidth(total: 350, count: 0) == 0)
        #expect(CalendarGridMath.columnWidth(total: .nan, count: 7) == 0)
        #expect(CalendarGridMath.columnWidth(total: -4, count: 7) == 0)
        #expect(CalendarGridMath.length(-3) == 0)
        #expect(CalendarGridMath.length(.nan, minimum: 18) == 18)
        #expect(CalendarGridMath.length(40, minimum: 18) == 40)
        #expect(CalendarGridMath.textRows(height: 60, lineHeight: 14) == 4)
        #expect(CalendarGridMath.textRows(height: 10, lineHeight: 14) == 1)
        #expect(CalendarGridMath.textRows(height: .nan, lineHeight: 14) == 1)
        #expect(CalendarGridMath.textRows(height: 60, lineHeight: 0) == 1)
        #expect(CalendarGridMath.isCompact(columnWidth: 50))
        #expect(!CalendarGridMath.isCompact(columnWidth: 110))
    }

    @Test("Auswahl: aktuelle Fassung nach dem Neuladen, Serie, Ebene, privater Termin, Anhänge")
    func selection() {
        let series = UUID()
        func seriesEntry(_ date: String, title: String) -> CalendarEntry {
            CalendarEntry(occurrence("\(date)T09:00:00", "\(date)T10:00:00", id: series, title: title, occurrenceDate: date), calendar: berlin)!
        }
        let tuesday = seriesEntry("2026-11-03", title: "alt")
        let reloaded = [seriesEntry("2026-11-03", title: "neu"), seriesEntry("2026-11-04", title: "neu")]
        #expect(CalendarSelection.current(tuesday, in: reloaded).title == "neu")
        #expect(CalendarSelection.current(tuesday, in: reloaded).occurrence?.occurrenceDate == "2026-11-03")
        // Nicht mehr vorhanden (gelöscht oder ausgeblendet): die bisherige Fassung bleibt, kein Absturz.
        #expect(CalendarSelection.current(tuesday, in: []).title == "alt")
        #expect(CalendarSelection.entry(id: "fehlt", in: reloaded) == nil)

        let item = CalendarOverlayItem(layer: "planning", id: UUID(), title: "Einsatz", subtitle: nil, day: "2026-11-04",
                                       start: "2026-11-04T07:00:00", end: "2026-11-04T15:00:00", allDay: false, color: "#5D6D7E")
        let overlay = CalendarEntry(item, calendar: berlin)!
        #expect(CalendarSelection.current(overlay, in: [overlay]).id == overlay.id)

        var masked = occurrence("2026-11-04T09:00:00", "2026-11-04T10:00:00", title: "  ")
        masked.masked = true
        masked.location = nil
        let busy = CalendarEntry(masked, calendar: berlin)!
        #expect(CalendarSelection.title(busy) == "Beschäftigt")
        #expect(busy.subtitle == nil)
        #expect(CalendarSelection.title(entry("Aufmaß", "2026-11-04T09:00:00", "2026-11-04T10:00:00")) == "Aufmaß")

        let file = CalendarAttachment(id: UUID(), fileName: "Plan.pdf", contentType: "application/pdf", sizeBytes: 10)
        let other = CalendarAttachment(id: UUID(), fileName: "Foto.jpg", contentType: "image/jpeg", sizeBytes: 10)
        #expect(CalendarSelection.attachments([file, file, other]).map(\.id) == [file.id, other.id])
        #expect(CalendarSelection.attachments(nil).isEmpty)
    }

    @Test("Gemeinsamer Schriftfaktor: passt, verkleinert bis 80 %, ungültige Werte")
    func fittedScale() {
        #expect(CalendarGridMath.fittedScale(widestWord: 40, available: 60) == 1)
        #expect(CalendarGridMath.fittedScale(widestWord: 50, available: 45) == 0.9)
        #expect(CalendarGridMath.fittedScale(widestWord: 100, available: 40) == 0.8)
        #expect(CalendarGridMath.fittedScale(widestWord: 0, available: 40) == 1)
        #expect(CalendarGridMath.fittedScale(widestWord: .nan, available: 40) == 1)
        #expect(CalendarGridMath.fittedScale(widestWord: 50, available: 0) == 1)
    }

    @Test("Uhrzeit in den Blöcken: nicht in der Woche auf dem Handy")
    func blockTimes() {
        #expect(!CalendarGridMath.showsTime(dayCount: 7, phone: true))
        #expect(!CalendarGridMath.showsTime(dayCount: 5, phone: true))
        #expect(CalendarGridMath.showsTime(dayCount: 3, phone: true))
        #expect(CalendarGridMath.showsTime(dayCount: 1, phone: true))
        #expect(CalendarGridMath.showsTime(dayCount: 7, phone: false))
    }

    @Test("Kurztitel für schmale Spalten: Bauakten-Nummer weglassen, Bezeichnung des Bauvorhabens zeigen")
    func shortTitle() {
        func planning(_ title: String, number: String? = nil, site: String? = nil) -> CalendarEntry {
            var item = CalendarOverlayItem(layer: "planning", id: UUID(), title: title, day: "2026-12-16", start: "2026-12-16T00:00:00",
                                           end: "2026-12-17T00:00:00", allDay: true, color: "#0064D9")
            item.bauakteNumber = number
            item.bauakteTitle = site
            return CalendarEntry(item, calendar: berlin)!
        }
        #expect(CalendarSelection.shortTitle(planning("2026-090 Halle Gewerbering", number: "2026-090")) == "Halle Gewerbering")
        #expect(CalendarSelection.shortTitle(planning("2026-090: Halle Gewerbering", number: "2026-090")) == "Halle Gewerbering")
        // Ohne Nummer in den Daten: führende Nummer im Titel erkennen.
        #expect(CalendarSelection.shortTitle(planning("2026-094 Wohnanlage Am Bach")) == "Wohnanlage Am Bach")
        // Nur die Nummer: Bezeichnung aus der Bauakte, sonst der volle Titel.
        #expect(CalendarSelection.shortTitle(planning("2026-090", number: "2026-090", site: "Halle Gewerbering")) == "Halle Gewerbering")
        #expect(CalendarSelection.shortTitle(planning("2026-090", number: "2026-090")) == "2026-090")
        // Titel ohne Nummer bleibt unverändert, ebenso leere Titel und normale Termine mit Zahlen.
        #expect(CalendarSelection.shortTitle(planning("Halle Gewerbering", number: "2026-090")) == "Halle Gewerbering")
        #expect(CalendarSelection.shortTitle(planning("  ", number: "2026-090")) == "Termin")
        #expect(CalendarSelection.shortTitle(entry("2026-12 Jahresabschluss", "2026-12-16T09:00:00", "2026-12-16T10:00:00")) == "2026-12 Jahresabschluss")
        var visit = occurrence("2026-12-16T09:00:00", "2026-12-16T10:00:00", title: "2026-041 Abnahme Estrich EG")
        visit.bauakteNumber = "2026-041"
        #expect(CalendarSelection.shortTitle(CalendarEntry(visit, calendar: berlin)!) == "Abnahme Estrich EG")
    }

    @Test("Doppelte Kennungen: verschobener Termin in zwei Seiten, doppelte Einträge im Stand")
    func duplicates() {
        let id = UUID()
        let older = CalendarAgenda.Snapshot(calendars: [], layers: [], events: [occurrence("2026-12-16T09:00:00", "2026-12-16T10:00:00", id: id, title: "vorher")],
                                            overlay: nil, from: "2026-11-30", to: "2027-01-10", loadedAt: Date(timeIntervalSince1970: 100), isCurrent: true)
        let newer = CalendarAgenda.Snapshot(calendars: [], layers: [], events: [occurrence("2026-12-17T11:00:00", "2026-12-17T12:00:00", id: id, title: "nachher")],
                                            overlay: nil, from: "2026-12-28", to: "2027-02-07", loadedAt: Date(timeIntervalSince1970: 200), isCurrent: true)
        let merged = CalendarPaging.merge([older, newer])
        #expect(merged?.events.count == 1)
        #expect(merged?.events.first?.title == "nachher")

        let doubled = CalendarAgenda.Snapshot(calendars: [], layers: [], events: [occurrence("2026-12-16T09:00:00", "2026-12-16T10:00:00", id: id),
                                                                                  occurrence("2026-12-17T09:00:00", "2026-12-17T10:00:00", id: id)],
                                              overlay: nil, from: "2026-11-30", to: "2027-01-10", loadedAt: .now, isCurrent: true)
        let entries = doubled.entries(calendar: berlin)
        #expect(entries.count == 1)
        #expect(Set(entries.map(\.id)).count == entries.count)
        let list = [entry("a", "2026-12-16T09:00:00", "2026-12-16T10:00:00"), entry("a", "2026-12-17T09:00:00", "2026-12-17T10:00:00"),
                    entry("b", "2026-12-16T09:00:00", "2026-12-16T10:00:00")]
        #expect(CalendarEntry.unique(list).map(\.id) == ["a", "b"])
    }
}

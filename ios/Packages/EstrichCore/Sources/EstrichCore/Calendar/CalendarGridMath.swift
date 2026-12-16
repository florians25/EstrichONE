import Foundation

/// Rechenwerk des Zeitrasters (Tag, 3 Tage, Woche): Stundenhöhe, Minuten im Tag, Raster beim Ziehen, Verschieben über Tage
/// und Zeitumstellung. Alle Werte sind begrenzt: keine Division durch null, kein `Int(NaN)`, keine negativen Größen.
public enum CalendarGridMath {
    public static let defaultHourHeight = 56.0
    public static let minimumHourHeight = 32.0
    public static let maximumHourHeight = 120.0
    public static let minutesPerDay = 24 * 60
    /// Raster beim Ziehen und Ändern der Dauer.
    public static let snapMinutes = 15

    /// Stundenhöhe aus dem Speicher oder der Geste, immer im erlaubten Bereich (auch bei 0, negativ oder NaN).
    public static func clampedHourHeight(_ value: Double) -> Double {
        guard value.isFinite else { return defaultHourHeight }
        return min(maximumHourHeight, max(minimumHourHeight, value))
    }

    /// Zwei Finger: neue Stundenhöhe aus der Höhe zu Beginn der Geste und dem Faktor.
    public static func zoomed(base: Double, magnification: Double) -> Double {
        let start = clampedHourHeight(base)
        guard magnification.isFinite, magnification > 0 else { return start }
        return clampedHourHeight(start * magnification)
    }

    /// Minuten ab Tagesbeginn nach der Uhr an der Wand (wie die Stundenbeschriftung), auf 0 bis 1440 begrenzt. An Tagen mit
    /// Zeitumstellung stimmt so die Lage mit der Beschriftung überein (10:00 steht bei 10 Uhr, nicht eine Stunde daneben).
    public static func minuteOfDay(_ date: Date, day: Date, calendar: Calendar = .current) -> Int {
        let start = calendar.startOfDay(for: day)
        if date <= start { return 0 }
        guard let next = calendar.date(byAdding: .day, value: 1, to: start) else { return minutesPerDay }
        if date >= next { return minutesPerDay }
        let parts = calendar.dateComponents([.hour, .minute], from: date)
        return max(0, min(minutesPerDay, (parts.hour ?? 0) * 60 + (parts.minute ?? 0)))
    }

    /// Lage eines Eintrags im Tag: Beginn und Ende in Minuten, Ende nie vor dem Beginn (auch bei Ende vor Beginn oder 0 Minuten).
    public static func minutes(of start: Date, _ end: Date, day: Date, calendar: Calendar = .current) -> (start: Int, end: Int) {
        let from = minuteOfDay(start, day: day, calendar: calendar)
        let to = minuteOfDay(max(start, end), day: day, calendar: calendar)
        return (from, max(from, to))
    }

    /// Punkte senkrecht in Minuten.
    public static func minutes(points: Double, hourHeight: Double) -> Double {
        guard points.isFinite else { return 0 }
        return points / clampedHourHeight(hourHeight) * 60
    }

    /// Minuten in Punkte (Lage und Höhe im Raster).
    public static func points(minutes: Double, hourHeight: Double) -> Double {
        guard minutes.isFinite else { return 0 }
        return minutes / 60 * clampedHourHeight(hourHeight)
    }

    /// Auf das Raster runden (höchstens zwei Tage in jede Richtung, damit nichts überläuft).
    public static func snapped(minutes: Double, step: Int = snapMinutes) -> Int {
        guard minutes.isFinite, step > 0 else { return 0 }
        let limit = Double(2 * minutesPerDay)
        let value = max(-limit, min(limit, minutes))
        return Int((value / Double(step)).rounded()) * step
    }

    /// Verschiebung in Rasterschritten aus Punkten.
    public static func snapped(points: Double, hourHeight: Double, step: Int = snapMinutes) -> Int {
        snapped(minutes: minutes(points: points, hourHeight: hourHeight), step: step)
    }

    /// Tage, um die ein Termin waagrecht gezogen wurde: nur innerhalb des Zeitraums (Index 0 bis `count - 1`).
    public static func dayShift(translation: Double, column: Double, index: Int, count: Int) -> Int {
        guard count > 0, index >= 0, index < count, translation.isFinite, column.isFinite, column > 0 else { return 0 }
        let raw = max(-Double(count), min(Double(count), (translation / column).rounded()))
        return max(-index, min(count - 1 - index, Int(raw)))
    }

    /// Termin verschieben: erst um Kalendertage (über die Zeitumstellung hinweg bleibt die Uhrzeit), dann um Minuten. Die Dauer
    /// bleibt erhalten; ein Ende vor dem Beginn wird als 0 Minuten behandelt.
    public static func shifted(start: Date, end: Date, days: Int, minutes: Int, calendar: Calendar = .current) -> (start: Date, end: Date)? {
        guard days != 0 || minutes != 0 else { return nil }
        let duration = max(0, end.timeIntervalSince(start))
        guard let day = calendar.date(byAdding: .day, value: days, to: start),
              let moved = calendar.date(byAdding: .minute, value: minutes, to: day) else { return nil }
        return (moved, moved.addingTimeInterval(duration))
    }

    /// Neue Dauer über den Griff: Ende um `minutes` verschoben, mindestens `minimum` Minuten nach dem Beginn. Ohne Änderung `nil`.
    public static func resizedEnd(start: Date, end: Date, minutes: Int, minimum: Int = snapMinutes) -> Date? {
        guard minutes != 0 else { return nil }
        let base = max(start, end)
        let candidate = base.addingTimeInterval(Double(minutes) * 60)
        let result = max(candidate, start.addingTimeInterval(Double(max(0, minimum)) * 60))
        return result == base ? nil : result
    }

    /// Erste sichtbare Stunde: ohne heute im Zeitraum 7 Uhr. Mit heute ab 7 Uhr (früh am Morgen eine Stunde vor jetzt), aber
    /// spät genug, dass die Jetzt-Linie mit zwei Stunden Abstand zum unteren Rand sichtbar bleibt (`visibleHours` Stunden passen).
    public static func startHour(days: [Date], now: Date, calendar: Calendar = .current, visibleHours: Int = 8) -> Int {
        guard days.contains(where: { calendar.isDate($0, inSameDayAs: now) }) else { return 7 }
        let visible = max(1, min(24, visibleHours))
        let hour = calendar.component(.hour, from: now)
        let preferred = max(min(7, hour - 1), hour - visible + 2)
        return max(0, min(24 - visible, preferred))
    }

    /// Breite einer Tagesspalte; 0 statt NaN oder unendlich.
    public static func columnWidth(total: Double, count: Int) -> Double {
        guard total.isFinite, total > 0, count > 0 else { return 0 }
        return total / Double(count)
    }

    /// Größe für einen Rahmen: nie negativ, nie NaN.
    public static func length(_ value: Double, minimum: Double = 0) -> Double {
        guard value.isFinite else { return max(0, minimum) }
        return max(max(0, minimum), value)
    }

    /// Ganze Textzeilen, die in eine Kachel der Höhe `height` passen (mindestens 1).
    public static func textRows(height: Double, lineHeight: Double, padding: Double = 4) -> Int {
        guard height.isFinite, lineHeight.isFinite, lineHeight > 0 else { return 1 }
        return max(1, min(40, Int(max(0, height - padding) / lineHeight)))
    }

    /// Kompakte Darstellung (iPhone hochkant): schmale Tagesspalten.
    /// Gemeinsamer Schriftfaktor für die Wörter eines Blocks: so weit verkleinern (höchstens bis `minimum`), dass das breiteste
    /// Wort passt; alle Wörter bleiben gleich groß. Ungültige Werte ergeben 1.
    public static func fittedScale(widestWord: Double, available: Double, minimum: Double = 0.8) -> Double {
        guard widestWord.isFinite, available.isFinite, widestWord > 0, available > 0 else { return 1 }
        return max(minimum, min(1, available / widestWord))
    }

    /// Uhrzeit in den Terminblöcken: in der Woche auf dem Handy nur der Titel (die Uhrzeit steht im Detail, in Tag und
    /// 3 Tagen sowie auf dem Tablet).
    public static func showsTime(dayCount: Int, phone: Bool) -> Bool { !(phone && dayCount > 3) }

    public static func isCompact(columnWidth: Double) -> Bool { columnWidth < 72 }
}

extension CalendarDayLayout {
    /// Balken einer Kopfzeile bzw. Woche mit höchstens `capacity` Zeilen: sichtbare Balken und je Tag die Zahl der ausgeblendeten
    /// („+n“). Balken außerhalb der Tage werden begrenzt bzw. weggelassen, es gibt keinen Zugriff außerhalb des Bereichs.
    public static func visibleBars(_ bars: [Bar], dayCount: Int, capacity: Int) -> (visible: [Bar], hidden: [Int]) {
        guard dayCount > 0 else { return ([], []) }
        let capacity = max(1, capacity)
        let valid: [Bar] = bars.compactMap { bar in
            let low = min(bar.first, bar.last)
            let high = max(bar.first, bar.last)
            guard high >= 0, low < dayCount else { return nil }
            return Bar(id: bar.id, first: max(0, low), last: min(dayCount - 1, high), lane: max(0, bar.lane))
        }
        let overflowing = (0 ..< dayCount).map { index in valid.contains { $0.first <= index && $0.last >= index && $0.lane >= capacity } }
        let visible = valid.filter { bar in
            bar.lane < capacity - 1 || (bar.lane == capacity - 1 && !(bar.first ... bar.last).contains { overflowing[$0] })
        }
        let hidden = (0 ..< dayCount).map { index in
            valid.filter { $0.first <= index && $0.last >= index }.count - visible.filter { $0.first <= index && $0.last >= index }.count
        }
        return (visible, hidden)
    }

    /// Zeilen der Kopfzeile (höchstens `limit`).
    public static func laneCount(_ bars: [Bar], limit: Int) -> Int {
        guard let top = bars.map(\.lane).max() else { return 0 }
        return min(max(1, limit), top + 1)
    }
}

extension CalendarEntry {
    /// Jede Kennung nur einmal (die erste gewinnt). Doppelte Kennungen bringen Listen und Raster durcheinander und führen in
    /// SwiftUI bzw. Compose zum Absturz; sie entstehen, wenn zwei gespeicherte Zeiträume denselben Termin in verschiedenen
    /// Fassungen enthalten (etwa vor und nach dem Verschieben).
    public static func unique(_ entries: [CalendarEntry]) -> [CalendarEntry] {
        var seen = Set<String>()
        return entries.filter { seen.insert($0.id).inserted }
    }
}

/// Auswahl eines Termins (Antippen im Raster, in der Liste oder in der Suche): Nach dem Neuladen oder Verschieben steht der
/// Termin unter derselben Kennung, bei Serien unter Serie und Datum des Vorkommens. Fehlt er, bleibt die bisherige Fassung.
public enum CalendarSelection {
    /// Aktuelle Fassung des gewählten Eintrags in `entries`.
    public static func current(_ selected: CalendarEntry, in entries: [CalendarEntry]) -> CalendarEntry {
        if let same = entries.first(where: { $0.id == selected.id }) { return same }
        if let occurrence = selected.occurrence {
            let date = occurrence.occurrenceDate
            if let match = entries.first(where: { $0.occurrence?.eventId == occurrence.eventId && $0.occurrence?.occurrenceDate == date }) {
                return match
            }
        }
        if let item = selected.overlayItem,
           let match = entries.first(where: { $0.overlayItem?.id == item.id && $0.overlayItem?.layer == item.layer && $0.overlayItem?.day == item.day }) {
            return match
        }
        return selected
    }

    /// Eintrag zu einer Kennung (etwa aus einer Kachel des Rasters); `nil`, wenn es ihn nicht mehr gibt.
    public static func entry(id: String, in entries: [CalendarEntry]) -> CalendarEntry? {
        entries.first { $0.id == id }
    }

    /// Ein Eintrag lässt sich öffnen: Titel vorhanden (sonst „Termin“), Zeiten gültig.
    public static func title(_ entry: CalendarEntry) -> String {
        let text = entry.title.trimmingCharacters(in: .whitespacesAndNewlines)
        if !text.isEmpty { return text }
        return entry.occurrence?.masked == true ? "Beschäftigt" : "Termin"
    }

    /// Kurztitel für schmale Spalten: Einsätze der Baustellenplanung heißen „2026-090 Halle Gewerbering“, in einer schmalen
    /// Spalte bliebe davon nur die Nummer. Ohne führende Bauakten-Nummer bleibt die Bezeichnung des Bauvorhabens; die Nummer
    /// steht im Detail und bei genügend Breite im vollen Titel.
    public static func shortTitle(_ entry: CalendarEntry) -> String {
        let full = title(entry)
        let number = (entry.overlayItem?.bauakteNumber ?? entry.occurrence?.bauakteNumber)?.trimmingCharacters(in: .whitespaces)
        let rest: String?
        if let number, !number.isEmpty, full.hasPrefix(number) {
            rest = String(full.dropFirst(number.count))
        } else if entry.overlayItem?.layer == "planning", let range = full.range(of: #"^\d{2,4}-\d{1,5}(?=[\s:,|/-])"#, options: .regularExpression) {
            rest = String(full[range.upperBound...])
        } else {
            rest = nil
        }
        guard let rest else { return full }
        let trimmed = rest.trimmingCharacters(in: CharacterSet.whitespaces.union(CharacterSet(charactersIn: ":,|/-")))
        if !trimmed.isEmpty { return trimmed }
        let site = (entry.overlayItem?.bauakteTitle ?? entry.occurrence?.bauakteTitle)?.trimmingCharacters(in: .whitespaces) ?? ""
        return site.isEmpty ? full : site
    }

    /// Anhänge ohne doppelte Kennungen (eine Liste mit doppelten Kennungen bringt die Darstellung zum Absturz), höchstens drei.
    public static func attachments(_ list: [CalendarAttachment]?) -> [CalendarAttachment] {
        var seen = Set<UUID>()
        return Array((list ?? []).filter { seen.insert($0.id).inserted }.prefix(CalendarAttachment.maximum))
    }
}

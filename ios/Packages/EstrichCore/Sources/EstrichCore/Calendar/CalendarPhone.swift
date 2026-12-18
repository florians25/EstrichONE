import Foundation

/// Ansichten des Kalenders. Am Telefon ist die Liste die Vorgabe, auf dem Tablet die Woche; die zuletzt gewählte Ansicht
/// bleibt gespeichert (gleiche Schlüssel auf iOS und Android).
public enum CalendarViewKind: String, CaseIterable, Sendable {
    case agenda, day, threeDays, week, month

    /// Gespeicherte Ansicht oder die Vorgabe des Geräts. Unbekannte oder leere Werte ergeben die Vorgabe; Groß- und
    /// Kleinschreibung spielt keine Rolle (ältere Android-Fassungen speicherten „Agenda“, „ThreeDays“ usw.).
    public static func restore(_ stored: String?, regular: Bool) -> CalendarViewKind {
        let text = (stored ?? "").trimmingCharacters(in: .whitespaces).lowercased()
        if let match = allCases.first(where: { $0.rawValue.lowercased() == text }) { return match }
        return regular ? .week : .agenda
    }

    /// Wert zum Speichern.
    public var stored: String { rawValue }
}

/// Bausteine der Telefonansichten: Tagesliste unter dem Monat, Markierungen je Tag im Monatsraster und die Zeitspalte der Liste.
public enum CalendarPhone {
    /// Termine eines Tages als Liste (Monat, „+n“): jeder Eintrag einmal, ganztägige zuerst, dann nach Beginn.
    public static func dayList(_ entries: [CalendarEntry], day: Date, calendar: Calendar = .current) -> [CalendarEntry] {
        CalendarDayLayout.sortedForDay(CalendarEntry.unique(entries).filter { $0.touches(day: day, calendar: calendar) })
    }

    /// Markierungen eines Tages im Monatsraster: höchstens `limit` farbige Balken, der Rest als Zahl („+n“). Gleiche Reihenfolge
    /// wie die Tagesliste darunter.
    public static func dayMarks(_ entries: [CalendarEntry], day: Date, limit: Int = 2, calendar: Calendar = .current) -> (shown: [CalendarEntry], more: Int) {
        let list = dayList(entries, day: day, calendar: calendar)
        let capacity = max(0, limit)
        guard list.count > capacity else { return (list, 0) }
        return (Array(list.prefix(capacity)), list.count - capacity)
    }

    /// Zeitspalte links in der Liste: Beginn und Ende untereinander; ganztägig bzw. mittlere Tage „ganztägig“, mehrtägige am
    /// ersten Tag „ab 18:00“ und am letzten „bis 10:00“.
    public static func timeColumn(_ entry: CalendarEntry, day: Date, calendar: Calendar = .current) -> (primary: String, secondary: String?) {
        if entry.allDay { return ("ganztägig", nil) }
        if entry.isBanner(calendar: calendar) {
            if calendar.isDate(entry.start, inSameDayAs: day) { return ("ab \(clock(entry.start, calendar: calendar))", nil) }
            if calendar.isDate(entry.end, inSameDayAs: day) { return ("bis \(clock(entry.end, calendar: calendar))", nil) }
            return ("ganztägig", nil)
        }
        return (clock(entry.start, calendar: calendar), clock(entry.end, calendar: calendar))
    }

    /// „07:05“ (24 Stunden, ohne Sprachabhängigkeit).
    public static func clock(_ date: Date, calendar: Calendar = .current) -> String {
        let parts = calendar.dateComponents([.hour, .minute], from: date)
        return String(format: "%02d:%02d", parts.hour ?? 0, parts.minute ?? 0)
    }
}

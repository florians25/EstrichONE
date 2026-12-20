import Foundation

/// Ansichten des Kalenders. Vorgabe ist überall die Liste; die zuletzt gewählte Ansicht bleibt gespeichert (gleiche Schlüssel
/// auf iOS und Android). Die Woche gibt es nur auf dem iPad bzw. Tablet (breite Ansicht): Am Telefon wären sieben Spalten zu
/// schmal für lesbare Termine, eine gespeicherte Woche öffnet dort als Liste.
public enum CalendarViewKind: String, CaseIterable, Sendable {
    case agenda, day, threeDays, week, month

    /// Ansichten, die das Gerät anbietet: am Telefon ohne Woche.
    public static func available(regular: Bool) -> [CalendarViewKind] {
        regular ? allCases : allCases.filter { $0 != .week }
    }

    /// Ansicht, die tatsächlich gezeigt wird: am Telefon wird die Woche zur Liste (etwa nach dem Wechsel in die geteilte
    /// Ansicht des iPad oder aus einem älteren gespeicherten Stand).
    public func shown(regular: Bool) -> CalendarViewKind {
        Self.available(regular: regular).contains(self) ? self : .agenda
    }

    /// Gespeicherte Ansicht oder die Liste. Unbekannte oder leere Werte ergeben die Liste; Groß- und Kleinschreibung spielt
    /// keine Rolle (ältere Android-Fassungen speicherten „Agenda“, „ThreeDays“ usw.). Am Telefon nie die Woche.
    public static func restore(_ stored: String?, regular: Bool) -> CalendarViewKind {
        let text = (stored ?? "").trimmingCharacters(in: .whitespaces).lowercased()
        guard let match = allCases.first(where: { $0.rawValue.lowercased() == text }) else { return .agenda }
        return match.shown(regular: regular)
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

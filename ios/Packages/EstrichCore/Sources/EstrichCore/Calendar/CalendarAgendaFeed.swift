import Foundation

/// Fortlaufende Terminübersicht: Zeilen nach Tagen gruppiert, Monatsüberschriften, leere Tage zusammengefasst
/// („Keine Termine bis 18. Dez.“). Heute steht immer als eigener Tag da, auch ohne Termine.
public enum CalendarAgendaFeed {
    public enum Row: Equatable, Identifiable, Sendable {
        /// Überschrift eines Monats (Monatserster).
        case month(Date)
        /// Tag mit seinen Einträgen (sortiert wie in der Tagesliste); leer nur für heute.
        case day(Date, [CalendarEntry])
        /// Aufeinanderfolgende leere Tage `from` bis `to` (je einschließlich, im selben Monat).
        case gap(from: Date, to: Date)

        public var id: String {
            switch self {
            case let .month(date): "m:\(Int(date.timeIntervalSince1970))"
            case let .day(date, _): "d:\(Int(date.timeIntervalSince1970))"
            case let .gap(from, _): "g:\(Int(from.timeIntervalSince1970))"
            }
        }

        /// Erster Tag der Zeile (für Titel und Sprung zu heute).
        public var day: Date {
            switch self {
            case let .month(date): date
            case let .day(date, _): date
            case let .gap(from, _): from
            }
        }
    }

    /// Zeilen von `from` bis `to` (je einschließlich). Einträge, die mehrere Tage berühren, stehen an jedem dieser Tage.
    public static func rows(_ entries: [CalendarEntry], from: Date, to: Date, today: Date, calendar: Calendar = .current) -> [Row] {
        let first = calendar.startOfDay(for: from)
        let last = calendar.startOfDay(for: to)
        let todayStart = calendar.startOfDay(for: today)
        guard first <= last else { return [] }
        // Einträge je Tag einmal verteilen statt je Tag alle Einträge zu prüfen (Hunderte Termine bleiben flüssig).
        var byDay: [Date: [CalendarEntry]] = [:]
        for entry in entries {
            var day = max(first, calendar.startOfDay(for: entry.start))
            while day <= last, entry.touches(day: day, calendar: calendar) {
                byDay[day, default: []].append(entry)
                guard let next = calendar.date(byAdding: .day, value: 1, to: day) else { break }
                day = next
            }
        }
        var result: [Row] = []
        var gapStart: Date?
        var gapEnd: Date?
        var currentMonth: Date?
        func closeGap() {
            if let start = gapStart, let end = gapEnd { result.append(.gap(from: start, to: end)) }
            gapStart = nil
            gapEnd = nil
        }
        var day = first
        while day <= last {
            let month = calendar.date(from: calendar.dateComponents([.year, .month], from: day)) ?? day
            if month != currentMonth {
                closeGap()
                result.append(.month(month))
                currentMonth = month
            }
            let items = byDay[day] ?? []
            if items.isEmpty, day != todayStart {
                if gapStart == nil { gapStart = day }
                gapEnd = day
            } else {
                closeGap()
                result.append(.day(day, CalendarDayLayout.sortedForDay(items)))
            }
            guard let next = calendar.date(byAdding: .day, value: 1, to: day) else { break }
            day = next
        }
        closeGap()
        return result
    }

    /// Text einer Lücke: „Keine Termine am 16. Dez.“ bzw. „Keine Termine bis 18. Dez.“
    public static func gapText(from: Date, to: Date, calendar: Calendar = .current) -> String {
        let format = Date.FormatStyle(locale: Locale(identifier: "de_DE"), calendar: calendar, timeZone: calendar.timeZone)
            .day().month(.abbreviated)
        if calendar.isDate(from, inSameDayAs: to) { return "Keine Termine am \(to.formatted(format))" }
        return "Keine Termine bis \(to.formatted(format))"
    }
}

/// Seiten des Kalenders: geladen wird monatsweise (sechs Wochen ab dem Montag vor dem Monatsersten, höchstens 62 Tage
/// je Abruf). Die Terminübersicht lädt beim Scrollen die angrenzenden Monate nach und führt sie zu einem Stand zusammen.
public enum CalendarPaging {
    /// Monatserster des Monats, in dem `day` liegt (Schlüssel einer Seite).
    public static func page(containing day: Date, calendar: Calendar = .current) -> Date {
        calendar.date(from: calendar.dateComponents([.year, .month], from: day)) ?? calendar.startOfDay(for: day)
    }

    /// Zeitraum einer Seite: Montag vor dem Monatsersten bis sechs Wochen später.
    public static func range(of page: Date, calendar: Calendar = .current) -> (from: Date, to: Date) {
        let first = self.page(containing: page, calendar: calendar)
        let weekStart = calendar.dateInterval(of: .weekOfYear, for: first)?.start ?? first
        return (weekStart, calendar.date(byAdding: .day, value: 41, to: weekStart) ?? weekStart)
    }

    public static func shift(_ page: Date, by months: Int, calendar: Calendar = .current) -> Date {
        calendar.date(byAdding: .month, value: months, to: self.page(containing: page, calendar: calendar)) ?? page
    }

    /// Seiten, die beim Öffnen geladen werden: der Monat von heute zuerst, dann der folgende und der vorige.
    public static func initialPages(today: Date, calendar: Calendar = .current) -> [Date] {
        let current = page(containing: today, calendar: calendar)
        return [current, shift(current, by: 1, calendar: calendar), shift(current, by: -1, calendar: calendar)]
    }

    /// Sichtbarer Bereich der Übersicht aus den geladenen Seiten: vom Monatsersten der ersten bis zum Monatsletzten der
    /// letzten Seite (ohne die Überhänge der Nachbarmonate, damit keine halben Monate erscheinen).
    public static func span(of pages: Set<Date>, calendar: Calendar = .current) -> (from: Date, to: Date)? {
        guard let first = pages.min(), let last = pages.max() else { return nil }
        let next = shift(last, by: 1, calendar: calendar)
        let end = calendar.date(byAdding: .day, value: -1, to: next) ?? last
        return (page(containing: first, calendar: calendar), end)
    }

    /// Mehrere geladene Seiten zu einem Stand zusammenführen: Termine, Einträge der Ebenen und Feiertage ohne Doppelte,
    /// Kalender, Ebenen und Kategorien aus dem neuesten Stand. Offline, sobald eine Seite nur gespeichert ist.
    public static func merge(_ snapshots: [CalendarAgenda.Snapshot]) -> CalendarAgenda.Snapshot? {
        guard let newest = snapshots.max(by: { $0.loadedAt < $1.loadedAt }) else { return nil }
        if snapshots.count == 1 { return newest }
        var events: [String: CalendarOccurrence] = [:]
        var order: [String] = []
        var items: [String: CalendarOverlayItem] = [:]
        var itemOrder: [String] = []
        var holidays: [String: CalendarHoliday] = [:]
        for snapshot in snapshots.sorted(by: { $0.loadedAt < $1.loadedAt }) {
            for event in snapshot.events {
                let key = "\(event.eventId.key)|\(event.occurrenceDate ?? event.start)"
                if events[key] == nil { order.append(key) }
                events[key] = event
            }
            for item in snapshot.overlay?.items ?? [] {
                let key = "\(item.layer)|\(item.id.key)|\(item.day)"
                if items[key] == nil { itemOrder.append(key) }
                items[key] = item
            }
            for holiday in snapshot.overlay?.holidays ?? [] { holidays[holiday.date] = holiday }
        }
        var overlay = newest.overlay ?? snapshots.compactMap(\.overlay).first
        overlay?.items = itemOrder.compactMap { items[$0] }
        overlay?.holidays = holidays.values.sorted { $0.date < $1.date }
        var merged = newest
        merged.events = order.compactMap { events[$0] }
        merged.overlay = overlay
        merged.from = snapshots.map(\.from).min() ?? newest.from
        merged.to = snapshots.map(\.to).max() ?? newest.to
        merged.isCurrent = snapshots.allSatisfy(\.isCurrent)
        return merged
    }
}

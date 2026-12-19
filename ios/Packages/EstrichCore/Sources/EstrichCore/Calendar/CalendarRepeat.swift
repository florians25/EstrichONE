import Foundation

/// Wiederholung eines Termins wie in der Weboberfläche (`web/webapp/util/calendarEventText.ts`, gleiche Texte): Vorlagen
/// passend zum Beginn („Nie“, „Täglich“, „Werktags (Mo bis Fr)“, „Wöchentlich am Dienstag“ …), welche Vorlage zu einer
/// gespeicherten Regel passt, die Regel als lesbarer Satz und die Zusammenfassung unter „Benutzerdefiniert“.
public enum CalendarRepeat {
    /// Auswahl „Wiederholen“.
    public enum Preset: String, CaseIterable, Sendable {
        case none, daily, workdays, weekly, monthly, yearly, custom
    }

    /// Eine Vorlage mit Text und Regel (`custom` ohne Regel: die Angaben darunter bestimmen sie).
    public struct Option: Equatable, Sendable {
        public let preset: Preset
        public let text: String
        public let rule: CalendarRecurrence?
    }

    /// Montag bis Sonntag, Schlüssel wie in der API.
    public static let weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"]
    public static let workdays = Array(weekdays.prefix(5))
    static let names: [String: String] = [
        "monday": "Montag", "tuesday": "Dienstag", "wednesday": "Mittwoch", "thursday": "Donnerstag", "friday": "Freitag",
        "saturday": "Samstag", "sunday": "Sonntag",
    ]
    static let shortNames: [String: String] = [
        "monday": "Mo", "tuesday": "Di", "wednesday": "Mi", "thursday": "Do", "friday": "Fr", "saturday": "Sa", "sunday": "So",
    ]
    static let months = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"]

    /// Ausgeschriebener Wochentag („Mittwoch“).
    public static func name(_ weekday: String) -> String { names[weekday] ?? weekday }
    /// Kurzer Wochentag für die Schalter („Mi“).
    public static func shortName(_ weekday: String) -> String { shortNames[weekday] ?? weekday }

    /// Wochentag eines Datums als API-Schlüssel.
    public static func weekday(of date: Date, calendar: Calendar = .current) -> String {
        ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"][calendar.component(.weekday, from: date) - 1]
    }

    /// Vorlagen passend zum ersten Termin; „Nie“ heißt ohne Wiederholung.
    public static func options(start: Date, calendar: Calendar = .current) -> [Option] {
        let weekday = weekday(of: start, calendar: calendar)
        let day = calendar.component(.day, from: start)
        let month = months[calendar.component(.month, from: start) - 1]
        return [
            Option(preset: .none, text: "Nie", rule: CalendarRecurrence(frequency: "none", interval: 1)),
            Option(preset: .daily, text: "Täglich", rule: CalendarRecurrence(frequency: "daily", interval: 1)),
            Option(preset: .workdays, text: "Werktags (Mo bis Fr)", rule: CalendarRecurrence(frequency: "weekly", interval: 1, weekdays: workdays)),
            Option(preset: .weekly, text: "Wöchentlich am \(name(weekday))", rule: CalendarRecurrence(frequency: "weekly", interval: 1, weekdays: [weekday])),
            Option(preset: .monthly, text: "Monatlich am \(day).", rule: CalendarRecurrence(frequency: "monthly", interval: 1)),
            Option(preset: .yearly, text: "Jährlich am \(day). \(month)", rule: CalendarRecurrence(frequency: "yearly", interval: 1)),
            Option(preset: .custom, text: "Benutzerdefiniert", rule: nil),
        ]
    }

    private static func sameDays(_ a: [String]?, _ b: [String]) -> Bool {
        guard let a else { return false }
        return Set(a) == Set(b) && a.count == b.count
    }

    /// Welche Vorlage passt zur Regel? Sonst „Benutzerdefiniert“ (Abstand, Ende oder andere Wochentage).
    public static func preset(of rule: CalendarRecurrence?, start: Date, calendar: Calendar = .current) -> Preset {
        guard let rule, rule.frequency != "none" else { return .none }
        if (rule.interval ?? 1) != 1 || rule.until != nil || rule.count != nil { return .custom }
        switch rule.frequency {
        case "weekly":
            if sameDays(rule.weekdays, workdays) { return .workdays }
            let days = rule.weekdays ?? []
            return days.isEmpty || sameDays(days, [weekday(of: start, calendar: calendar)]) ? .weekly : .custom
        case "daily": return .daily
        case "monthly": return .monthly
        case "yearly": return .yearly
        default: return .custom
        }
    }

    /// Regel einer Vorlage (`nil` bei „Nie“ und „Benutzerdefiniert“).
    public static func rule(of preset: Preset, start: Date, calendar: Calendar = .current) -> CalendarRecurrence? {
        guard preset != .none, preset != .custom else { return nil }
        return options(start: start, calendar: calendar).first { $0.preset == preset }?.rule
    }

    /// Wiederholung als Satz, z. B. „Alle 2 Wochen am Montag und Mittwoch, bis 31.03.2027“. Ohne Wiederholung leer.
    public static func text(_ rule: CalendarRecurrence?, start: Date, calendar: Calendar = .current) -> String {
        guard let rule, rule.frequency != "none" else { return "" }
        let n = max(1, rule.interval ?? 1)
        var plain = rule
        plain.until = nil
        plain.count = nil
        let chosen = preset(of: plain, start: start, calendar: calendar)
        var text: String
        let day = calendar.component(.day, from: start)
        let month = months[calendar.component(.month, from: start) - 1]
        if n == 1, chosen != .custom {
            text = options(start: start, calendar: calendar).first { $0.preset == chosen }?.text ?? ""
        } else {
            let days = ((rule.weekdays?.isEmpty ?? true) ? [weekday(of: start, calendar: calendar)] : rule.weekdays ?? [])
                .sorted { (weekdays.firstIndex(of: $0) ?? 7) < (weekdays.firstIndex(of: $1) ?? 7) }.map(name)
            let list = days.count > 1 ? "\(days.dropLast().joined(separator: ", ")) und \(days[days.count - 1])" : days.first ?? ""
            switch rule.frequency {
            case "daily": text = n == 1 ? "Täglich" : "Alle \(n) Tage"
            case "weekly": text = "\(n == 1 ? "Wöchentlich" : "Alle \(n) Wochen") am \(list)"
            case "monthly": text = "\(n == 1 ? "Monatlich" : "Alle \(n) Monate") am \(day)."
            case "yearly": text = "\(n == 1 ? "Jährlich" : "Alle \(n) Jahre") am \(day). \(month)"
            default: text = ""
            }
        }
        if let until = rule.until, let date = untilText(until) {
            text += ", bis \(date)"
        } else if let count = rule.count {
            text += ", \(count) Mal"
        }
        return text
    }

    /// Zusammenfassung unter „Benutzerdefiniert“ als ganzer Satz („Wöchentlich am Mittwoch, bis 28.04.2027.“).
    public static func summary(_ rule: CalendarRecurrence?, start: Date, calendar: Calendar = .current) -> String {
        let text = text(rule, start: start, calendar: calendar)
        return text.isEmpty ? "" : "\(text)."
    }

    /// „2027-04-28“ als „28.04.2027“.
    static func untilText(_ iso: String) -> String? {
        let parts = iso.prefix(10).split(separator: "-")
        guard parts.count == 3 else { return nil }
        return "\(parts[2]).\(parts[1]).\(parts[0])"
    }
}

/// Angaben unter „Benutzerdefiniert“ wie im Web: alle n Tage, Wochen, Monate oder Jahre, Wochentage, Ende (nie, am Datum,
/// nach n Terminen). Vorschläge kommen aus dem Beginn (wöchentlich am Wochentag des Beginns, Ende drei Monate später,
/// zehn Termine).
public struct CalendarRepeatCustom: Equatable, Sendable {
    public enum End: String, CaseIterable, Sendable {
        case never, until, count

        public var title: String {
            switch self {
            case .never: "Nie"
            case .until: "Am"
            case .count: "Nach"
            }
        }
    }

    public static let frequencies = ["daily", "weekly", "monthly", "yearly"]

    /// Einheit passend zur Zahl („Woche“ bzw. „Wochen“).
    public static func unit(_ frequency: String, interval: Int) -> String {
        let texts: [String: (String, String)] = ["daily": ("Tag", "Tage"), "weekly": ("Woche", "Wochen"), "monthly": ("Monat", "Monate"), "yearly": ("Jahr", "Jahre")]
        guard let pair = texts[frequency] else { return frequency }
        return interval == 1 ? pair.0 : pair.1
    }

    public var frequency: String
    public var interval: Int
    /// Gewählte Wochentage (nur wöchentlich, mindestens einer).
    public var weekdays: Set<String>
    public var end: End
    /// Letzter Tag (bei „Am“).
    public var until: Date
    /// Anzahl der Termine (bei „Nach“).
    public var count: Int

    /// Aus einer gespeicherten Regel lesen; ohne Regel Vorschläge aus dem Beginn.
    public init(rule: CalendarRecurrence?, start: Date, calendar: Calendar = .current) {
        let day = calendar.startOfDay(for: start)
        let suggested = calendar.date(byAdding: .month, value: 3, to: day) ?? day
        if let rule, rule.frequency != "none", Self.frequencies.contains(rule.frequency) {
            frequency = rule.frequency
            interval = max(1, rule.interval ?? 1)
            let days = Set(rule.weekdays ?? [])
            weekdays = days.isEmpty ? [CalendarRepeat.weekday(of: start, calendar: calendar)] : days
            if let until = rule.until {
                end = .until
                self.until = LocalDateTime.date("\(until.prefix(10))T00:00:00", calendar: calendar) ?? suggested
            } else {
                end = rule.count != nil ? .count : .never
                self.until = suggested
            }
            count = max(1, rule.count ?? 10)
        } else {
            frequency = "weekly"
            interval = 1
            weekdays = [CalendarRepeat.weekday(of: start, calendar: calendar)]
            end = .never
            until = suggested
            count = 10
        }
    }

    /// Wochentage Montag bis Sonntag in fester Reihenfolge.
    public var orderedWeekdays: [String] { CalendarRepeat.weekdays.filter(weekdays.contains) }

    /// Wochentag ein- oder ausschalten; der letzte bleibt gewählt.
    public mutating func toggle(_ weekday: String) {
        if weekdays.contains(weekday) {
            if weekdays.count > 1 { weekdays.remove(weekday) }
        } else {
            weekdays.insert(weekday)
        }
    }

    /// Beginn geändert: ein einzelner Wochentag folgt dem neuen Beginn (wie im Web).
    public mutating func follow(start: Date, calendar: Calendar = .current) {
        if weekdays.count == 1 { weekdays = [CalendarRepeat.weekday(of: start, calendar: calendar)] }
        if until < calendar.startOfDay(for: start) {
            until = calendar.date(byAdding: .month, value: 3, to: calendar.startOfDay(for: start)) ?? until
        }
    }

    /// Regel aus den Angaben.
    public func rule(calendar: Calendar = .current) -> CalendarRecurrence {
        CalendarRecurrence(frequency: frequency, interval: max(1, interval), weekdays: frequency == "weekly" ? orderedWeekdays : nil,
                           until: end == .until ? CalendarDay.string(until, calendar: calendar) : nil,
                           count: end == .count ? max(1, count) : nil)
    }
}

/// Auswahl „Wiederholen“ im Formular: Vorlage und Angaben unter „Benutzerdefiniert“ zusammen.
public struct CalendarRepeatChoice: Equatable, Sendable {
    public var preset: CalendarRepeat.Preset
    public var custom: CalendarRepeatCustom

    public init(rule: CalendarRecurrence?, start: Date, calendar: Calendar = .current) {
        preset = CalendarRepeat.preset(of: rule, start: start, calendar: calendar)
        custom = CalendarRepeatCustom(rule: rule, start: start, calendar: calendar)
    }

    /// Regel für den Termin; `nil` ohne Wiederholung.
    public func rule(start: Date, calendar: Calendar = .current) -> CalendarRecurrence? {
        switch preset {
        case .none: nil
        case .custom: custom.rule(calendar: calendar)
        default: CalendarRepeat.rule(of: preset, start: start, calendar: calendar)
        }
    }

    /// Zusammenfassung (nur bei „Benutzerdefiniert“ angezeigt).
    public func summary(start: Date, calendar: Calendar = .current) -> String {
        CalendarRepeat.summary(rule(start: start, calendar: calendar), start: start, calendar: calendar)
    }
}

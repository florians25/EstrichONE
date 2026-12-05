import Foundation

/// Art der letzten Nachricht für das Symbol in der Chat-Liste.
public enum ChatPreviewKind: String, Sendable, Equatable {
    case text, photo, document, location
}

/// Aufbau einer Zeile im Verlauf: Datums-Trenner davor, Beginn und Ende einer Folge desselben Absenders.
public struct ChatRowLayout: Sendable, Equatable {
    public let showsDay: Bool
    public let startsRun: Bool
    public let endsRun: Bool

    public init(showsDay: Bool, startsRun: Bool, endsRun: Bool) {
        self.showsDay = showsDay
        self.startsRun = startsRun
        self.endsRun = endsRun
    }
}

/// Darstellung des Chats im vertrauten Messenger-Muster (wie `ChatPresentation` auf Android): Zeitangabe der Liste,
/// Datums-Trenner, Gruppierung aufeinanderfolgender Nachrichten, Vorschau der letzten Nachricht, Farbe je Person.
public enum ChatPresentation {
    /// Folge desselben Absenders endet nach dieser Pause (Sekunden).
    public static let runGap: TimeInterval = 600

    private static let weekdays = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"]

    private static func formatter(_ format: String, _ calendar: Calendar) -> DateFormatter {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "de_DE")
        formatter.calendar = calendar
        formatter.timeZone = calendar.timeZone
        formatter.dateFormat = format
        return formatter
    }

    private static func days(from date: Date, to now: Date, _ calendar: Calendar) -> Int {
        calendar.dateComponents([.day], from: calendar.startOfDay(for: date), to: calendar.startOfDay(for: now)).day ?? 0
    }

    private static func weekday(_ date: Date, _ calendar: Calendar) -> String {
        weekdays[(calendar.component(.weekday, from: date) - 1 + 7) % 7]
    }

    /// Zeit rechts oben in der Liste: heute „14:05“, „Gestern“, innerhalb einer Woche der Wochentag, sonst „27.11.26“.
    public static func listTime(_ date: Date, now: Date = Date(), calendar: Calendar = .current) -> String {
        let days = days(from: date, to: now, calendar)
        if days <= 0 { return formatter("HH:mm", calendar).string(from: date) }
        if days == 1 { return "Gestern" }
        if days < 7 { return weekday(date, calendar) }
        return formatter("dd.MM.yy", calendar).string(from: date)
    }

    /// Datums-Trenner im Verlauf: „Heute“, „Gestern“, Wochentag der letzten Woche, sonst „Freitag, 27. November“ bzw. mit Jahr.
    public static func dayLabel(_ date: Date, now: Date = Date(), calendar: Calendar = .current) -> String {
        let days = days(from: date, to: now, calendar)
        if days == 0 { return "Heute" }
        if days == 1 { return "Gestern" }
        if (2...6).contains(days) { return weekday(date, calendar) }
        if calendar.component(.year, from: date) == calendar.component(.year, from: now) {
            return weekday(date, calendar) + ", " + formatter("d. MMMM", calendar).string(from: date)
        }
        return formatter("d. MMMM yyyy", calendar).string(from: date)
    }

    /// Datums-Trenner und Folgen für eine chronologisch sortierte Liste.
    public static func layout(_ messages: [ChatMessage], calendar: Calendar = .current) -> [ChatRowLayout] {
        guard !messages.isEmpty else { return [] }
        var showsDay = [Bool](repeating: false, count: messages.count)
        var starts = [Bool](repeating: true, count: messages.count)
        for index in messages.indices {
            guard index > 0 else {
                showsDay[index] = true
                continue
            }
            let previous = messages[index - 1], current = messages[index]
            showsDay[index] = !calendar.isDate(current.createdAt, inSameDayAs: previous.createdAt)
            starts[index] = showsDay[index] || previous.isSystem || current.isSystem || previous.senderId != current.senderId
                || current.createdAt.timeIntervalSince(previous.createdAt) >= runGap
        }
        return messages.indices.map { index in
            ChatRowLayout(showsDay: showsDay[index], startsRun: starts[index], endsRun: index == messages.count - 1 || starts[index + 1])
        }
    }

    /// Vorspann der Vorschau: „Sie: “ bei eigenen Nachrichten, in Gruppen der Vorname des Absenders, im Einzelchat nichts.
    public static func previewPrefix(mine: Bool, senderName: String?, isDirect: Bool, deleted: Bool = false) -> String {
        if mine { return "Sie: " }
        if isDirect || deleted { return "" }
        guard let first = senderName?.trimmingCharacters(in: .whitespaces).split(separator: " ").first, !first.isEmpty else { return "" }
        return "\(first): "
    }

    /// Stabile Farbe je Person (Index in eine Farbpalette der App), gleiche Berechnung wie auf Android.
    public static func colorIndex(_ key: String?, count: Int) -> Int {
        guard count > 0 else { return 0 }
        var hash: Int64 = 0
        for byte in (key ?? "").lowercased().utf8 { hash = (hash &* 31 &+ Int64(byte)) & 0x7FFF_FFFF }
        return Int(hash % Int64(count))
    }

    /// Ungelesen-Zähler der Liste: ab 1000 „999+“.
    public static func badge(_ count: Int) -> String? {
        if count <= 0 { return nil }
        return count > 999 ? "999+" : String(count)
    }
}

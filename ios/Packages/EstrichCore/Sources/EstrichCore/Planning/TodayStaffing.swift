import Foundation

/// „Heute“ nach der Tagesbesetzung: Personen sind nicht fest einer Kolonne zugeordnet, sondern je Tag und Einsatz eingeteilt.
/// Daraus ergeben sich „Meine Einsätze heute“ (mit den Mitarbeitenden im Einsatz), „Nächste Einsätze“ und für Planung und
/// Bauleitung die Übersicht aller Einsätze des Tages mit Besetzung. Nur aus Daten, die schon auf dem Gerät liegen.
public enum TodayStaffing {
    /// Mitarbeitende im Einsatz ohne die angemeldete Person: „mit B. Beispiel, C. Muster“ (mit `full` ausgeschrieben,
    /// zum Vorlesen), allein „allein eingeteilt“.
    public static func colleaguesText(_ people: [Assignment.Person], me: UUID?, full: Bool = false) -> String {
        let others = people.filter { $0.id != me }.map(\.name)
        return others.isEmpty ? "allein eingeteilt" : "mit " + (full ? others.joined(separator: ", ") : PersonName.list(others))
    }

    /// Nächste eigene Einsätze nach `today`, zeitlich sortiert, höchstens `limit`.
    public static func upcoming(_ assignments: [Assignment], after today: String, limit: Int = 5) -> [Assignment] {
        Array(assignments.filter { $0.day > today }
            .sorted { ($0.day, $0.startTime ?? "99") < ($1.day, $1.startTime ?? "99") }
            .prefix(limit))
    }

    /// „Morgen“, „Übermorgen“, sonst Wochentag und Datum („Do., 10.12.“).
    public static func dayLabel(_ day: String, today: String, calendar: Calendar = .current) -> String {
        guard let date = CalendarDay.date(day, calendar: calendar), let base = CalendarDay.date(today, calendar: calendar) else { return day }
        switch calendar.dateComponents([.day], from: base, to: date).day ?? 0 {
        case 0: return "Heute"
        case 1: return "Morgen"
        case 2: return "Übermorgen"
        default:
            let format = DateFormatter()
            format.locale = Locale(identifier: "de_DE")
            format.calendar = calendar
            format.timeZone = calendar.timeZone
            format.dateFormat = "EEE, dd.MM."
            return format.string(from: date)
        }
    }

    /// Ein Einsatz in der Tagesübersicht für Planung und Bauleitung.
    public struct Row: Identifiable, Equatable, Sendable {
        public let id: UUID
        public let bauakteId: UUID
        public let timeText: String
        public let title: String
        public let number: String?
        public let address: String?
        /// Kolonne bzw. Fahrzeugteam als Nebeninfo.
        public let crewName: String?
        public let crewColor: String?
        /// Tagesbesetzung des Einsatzes.
        public let people: [String]
        public let resources: [String]
        /// Hinweise der Disposition: doppelt eingeteilt, abwesend, Gerät belegt.
        public let warnings: [String]

        public var isUnstaffed: Bool { people.isEmpty }
        /// „A. Kraus, B. Beispiel“ bzw. „Niemand eingeteilt“.
        public var peopleText: String { people.isEmpty ? "Niemand eingeteilt" : PersonName.list(people) }
        /// Kolonne und Fahrzeuge als eine Zeile.
        public var sideText: String? {
            let parts = [crewName].compactMap { $0 } + resources
            return parts.isEmpty ? nil : parts.joined(separator: ", ")
        }
    }

    /// Alle Einsätze des Tages mit Besetzung, nach Uhrzeit (ganztägige zuerst), dann Fahrtreihenfolge.
    public static func overview(_ plan: DayPlan) -> [Row] {
        let stops = plan.crews.flatMap { crew in crew.stops.map { (stop: $0, crew: Optional(crew)) } }
            + plan.withoutCrew.map { (stop: $0, crew: DayPlan.Crew?.none) }
        let noise: Set<String> = ["Noch niemand eingeteilt."]
        return stops
            .sorted { ($0.stop.startTime ?? "", $0.stop.order) < ($1.stop.startTime ?? "", $1.stop.order) }
            .map { item in
                Row(id: item.stop.assignmentId, bauakteId: item.stop.bauakteId, timeText: item.stop.timeText, title: item.stop.title,
                    number: item.stop.number, address: item.stop.address, crewName: item.crew?.name, crewColor: item.crew?.color,
                    people: item.stop.people.map(\.name), resources: item.stop.resources.map(\.name),
                    warnings: item.stop.warnings.filter { !noise.contains($0) })
            }
    }

    /// „6 Einsätze, 1 ohne Besetzung, 2 mit Hinweisen“ bzw. „Nichts eingeplant“.
    public static func summary(_ rows: [Row]) -> String {
        guard !rows.isEmpty else { return "Nichts eingeplant" }
        let unstaffed = rows.filter(\.isUnstaffed).count
        let warned = rows.filter { !$0.warnings.isEmpty }.count
        return [
            rows.count == 1 ? "1 Einsatz" : "\(rows.count) Einsätze",
            unstaffed > 0 ? "\(unstaffed) ohne Besetzung" : nil,
            warned > 0 ? "\(warned) mit \(warned == 1 ? "Hinweis" : "Hinweisen")" : nil,
        ].compactMap { $0 }.joined(separator: ", ")
    }
}

import Foundation

/// Tagesarbeitszeit der Firma (Verwaltung › Firma › Planung, `settings.planning`): Vorgabe für Beginn und Ende, wenn beim Planen
/// keine eigene Uhrzeit gewählt wird. Mit den Einstellungen zwischengespeichert (`InspectionHintSetting.load`); ohne Angabe
/// 06:30 bis 15:00 Uhr wie auf dem Server.
public enum PlanningWorkday {
    public static let defaultStart = "06:30:00"
    public static let defaultEnd = "15:00:00"
    static let startKey = "eo.planning.dayStart"
    static let endKey = "eo.planning.dayEnd"

    public static var start: String { UserDefaults.standard.string(forKey: startKey) ?? defaultStart }
    public static var end: String { UserDefaults.standard.string(forKey: endKey) ?? defaultEnd }

    /// Uhrzeit als `HH:mm:ss` (Server liefert `HH:mm:ss`, ältere Formate `HH:mm`).
    static func normalized(_ text: String?) -> String? {
        guard let text else { return nil }
        let parts = text.split(separator: ":").compactMap { Int($0) }
        guard parts.count >= 2, (0..<24).contains(parts[0]), (0..<60).contains(parts[1]) else { return nil }
        return String(format: "%02d:%02d:00", parts[0], parts[1])
    }

    /// Übernimmt die Werte des Servers; ungültige oder fehlende Angaben setzen auf die Vorgabe zurück.
    public static func remember(start: String?, end: String?) {
        if let start = normalized(start), let end = normalized(end), start < end {
            UserDefaults.standard.set(start, forKey: startKey)
            UserDefaults.standard.set(end, forKey: endKey)
        } else {
            UserDefaults.standard.removeObject(forKey: startKey)
            UserDefaults.standard.removeObject(forKey: endKey)
        }
    }
}

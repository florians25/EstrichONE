import Foundation

/// Name des Bauvorhabens: Nachname des Kunden (bzw. Firma) und Ort, z. B. „Huber, Landshut“. Ohne Ort die Straße, ohne Kunde
/// Straße und Ort. Gleiche Regel wie im Web (`suggestedTitle`) und in der Android-App (`SiteTitle`).
public enum SiteTitle {
    public static func suggest(customer: String?, isCompany: Bool = false, street: String?, city: String?) -> String {
        let who = PersonName.surname(customer ?? "", isCompany: isCompany)
        let street = clean(street)
        let city = clean(city)
        let parts = who.isEmpty ? (street.isEmpty ? [] : [street, city]) : [who, city.isEmpty ? street : city]
        return String(parts.filter { !$0.isEmpty }.joined(separator: ", ").prefix(200))
    }

    private static func clean(_ text: String?) -> String { (text ?? "").trimmingCharacters(in: .whitespacesAndNewlines) }
}

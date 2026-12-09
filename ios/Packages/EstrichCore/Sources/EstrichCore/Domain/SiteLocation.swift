import Foundation

/// Herkunft des Kartenstandorts einer Bauakte (Server: `BauakteLocationSource`).
public enum SiteLocationSource: String, Sendable {
    case none, manual, address
}

/// Stand der automatischen Standortermittlung aus der Baustellenadresse (Server: `BauakteGeocodeState`).
public enum GeocodeState: String, Sendable {
    case none, pending, failed, notFound, disabled
}

/// Anzeige zum Standort einer Bauakte: Herkunft, Hinweis bei Problemen und ob „Standort aus Adresse übernehmen“ angeboten wird.
/// Gleicher Wortlaut wie im Web und in der Android-App.
public struct SiteLocationStatus: Equatable, Sendable {
    public enum Severity: Sendable { case info, warning }

    /// Kurze Zeile zur Herkunft oder zum Stand; `nil` ohne Angabe.
    public let text: String?
    /// Hinweis bei Problemen; `nil` ohne Hinweis.
    public let hint: String?
    public let severity: Severity
    /// Beschriftung der Aktion „Standort aus Adresse übernehmen“ bzw. „Erneut versuchen“; `nil` ohne Aktion.
    public let action: String?

    /// Wie der Server: Straße und PLZ oder Ort.
    public static func isGeocodable(street: String?, postalCode: String?, city: String?) -> Bool {
        func filled(_ value: String?) -> Bool { value?.trimmingCharacters(in: .whitespaces).isEmpty == false }
        return filled(street) && (filled(postalCode) || filled(city))
    }

    public init(_ bauakte: Bauakte, canEdit: Bool) {
        let offerable = canEdit && Self.isGeocodable(street: bauakte.street, postalCode: bauakte.postalCode, city: bauakte.city)
        switch bauakte.geocodeState {
        case .pending:
            self.init(text: "Standort wird aus der Adresse ermittelt.", hint: nil, severity: .info, action: nil)
        case .failed:
            self.init(text: nil, hint: "Der Standort konnte nicht aus der Adresse ermittelt werden, weil der Kartendienst nicht erreichbar war. "
                + "EstrichONE versucht es automatisch später erneut.", severity: .warning, action: offerable ? "Erneut versuchen" : nil)
        case .notFound:
            self.init(text: nil, hint: "Der Kartendienst hat die Baustellenadresse nicht gefunden. Bitte prüfen Sie die Adresse.",
                      severity: .warning, action: nil)
        case .disabled:
            self.init(text: nil, hint: "Die automatische Standortermittlung ist ausgeschaltet.", severity: .info, action: nil)
        case .none:
            if !bauakte.hasLocation {
                self.init(text: nil, hint: nil, severity: .info, action: nil)
            } else if bauakte.locationSource == .address {
                self.init(text: "Aus der Baustellenadresse ermittelt", hint: nil, severity: .info, action: nil)
            } else {
                // Von Hand gesetzt (auch ältere Server ohne Angabe zur Herkunft).
                self.init(text: "Von Hand festgelegt", hint: nil, severity: .info, action: offerable ? "Standort aus Adresse übernehmen" : nil)
            }
        }
    }

    public init(text: String?, hint: String?, severity: Severity, action: String?) {
        self.text = text
        self.hint = hint
        self.severity = severity
        self.action = action
    }

    /// Meldung zu einer abgelehnten Anfrage „Standort aus Adresse übernehmen“.
    public static func message(for error: APIError) -> String {
        switch error.code {
        case "ADDRESS_NOT_FOUND": "Der Kartendienst hat die Adresse nicht gefunden. Bitte prüfen Sie die Adresse."
        case "ADDRESS_INCOMPLETE": "Für den Standort braucht die Baustellenadresse Straße und PLZ oder Ort."
        case "GEOCODING_DISABLED": "Die automatische Standortermittlung ist ausgeschaltet."
        case "GEOCODER_UNAVAILABLE": "Der Kartendienst ist gerade nicht erreichbar. Bitte später erneut versuchen."
        default: error == .offline ? "Ohne Verbindung nicht möglich. Bitte später erneut versuchen." : error.message
        }
    }
}

extension AuthorizedClient {
    /// „Standort aus Adresse übernehmen“: Der Server ermittelt den Standort sofort (online). Danach abgleichen.
    public func locationFromAddress(_ bauakteId: UUID) async throws(APIError) {
        let _: JSONValue = try await post("bauakten/\(bauakteId.key)/location/from-address")
    }
}

import Foundation
import Testing
@testable import EstrichCore

@Suite("Standort aus der Baustellenadresse")
struct SiteLocationTests {
    private func bauakte(_ extra: [String: JSONValue]) -> Bauakte {
        var data: [String: JSONValue] = ["title": "EFH Ahornweg", "street": "Ahornweg 3", "postalCode": "84028", "city": "Landshut"]
        data.merge(extra) { _, new in new }
        return Bauakte(LocalEntity(type: .bauakte, id: UUID.v7(), data: .object(data), syncState: .synced))
    }

    @Test("Herkunft lesen; ältere Server ohne Felder")
    func decodes() {
        let located = bauakte(["latitude": 48.5, "longitude": 12.1, "locationSource": "address", "geocodeState": "none"])
        #expect(located.locationSource == .address)
        #expect(located.geocodeState == GeocodeState.none)
        let legacy = bauakte(["latitude": 48.5, "longitude": 12.1])
        #expect(legacy.locationSource == nil)
        #expect(SiteLocationStatus(legacy, canEdit: true).text == "Von Hand festgelegt")
    }

    @Test("Von Hand gesetzt: Übernahme aus der Adresse anbieten, nur mit Bearbeitungsrecht und vollständiger Adresse")
    func offersAddress() {
        let manual = bauakte(["latitude": 48.5, "longitude": 12.1, "locationSource": "manual"])
        #expect(SiteLocationStatus(manual, canEdit: true).action == "Standort aus Adresse übernehmen")
        #expect(SiteLocationStatus(manual, canEdit: false).action == nil)
        #expect(SiteLocationStatus(bauakte(["street": .null, "latitude": 48.5, "longitude": 12.1, "locationSource": "manual"]), canEdit: true).action == nil)
        #expect(SiteLocationStatus(bauakte(["latitude": 48.5, "longitude": 12.1, "locationSource": "address"]), canEdit: true)
            == SiteLocationStatus(text: "Aus der Baustellenadresse ermittelt", hint: nil, severity: .info, action: nil))
    }

    @Test("Laufend, Fehler mit späterem Versuch, unbekannte Adresse, ausgeschaltet")
    func states() {
        #expect(SiteLocationStatus(bauakte(["geocodeState": "pending"]), canEdit: true).text == "Standort wird aus der Adresse ermittelt.")
        let failed = SiteLocationStatus(bauakte(["geocodeState": "failed"]), canEdit: true)
        #expect(failed.severity == .warning)
        #expect(failed.hint?.contains("später erneut") == true)
        #expect(failed.action == "Erneut versuchen")
        #expect(SiteLocationStatus(bauakte(["geocodeState": "notFound"]), canEdit: true).hint?.contains("nicht gefunden") == true)
        #expect(SiteLocationStatus(bauakte(["geocodeState": "disabled"]), canEdit: true).hint?.contains("ausgeschaltet") == true)
        #expect(SiteLocationStatus.isGeocodable(street: "Ahornweg 3", postalCode: nil, city: "Landshut"))
        #expect(!SiteLocationStatus.isGeocodable(street: " ", postalCode: "84028", city: nil))
    }

    @Test("Meldungen zu abgelehnten Anfragen")
    func messages() {
        #expect(SiteLocationStatus.message(for: .server(status: 422, code: "ADDRESS_NOT_FOUND", message: nil)).contains("nicht gefunden"))
        #expect(SiteLocationStatus.message(for: .offline).contains("Ohne Verbindung"))
    }
}

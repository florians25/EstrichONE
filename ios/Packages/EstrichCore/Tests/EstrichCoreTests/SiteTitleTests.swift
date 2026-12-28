import Testing
@testable import EstrichCore

@Suite("Name des Bauvorhabens")
struct SiteTitleTests {
    @Test("Nachname und Ort, gleiche Regel wie im Web und auf Android", arguments: [
        ("Markus Huber", false, "Huber, Landshut"), ("Frau Dr. Anna von der Heide", false, "von der Heide, Landshut"),
        ("Huber, Markus", false, "Huber, Landshut"), ("Familie Huber", false, "Huber, Landshut"),
        ("Wohnbau Süd", true, "Wohnbau Süd, Landshut"), ("Wohnbau Süd GmbH", false, "Wohnbau Süd GmbH, Landshut"),
        ("", false, "Birkenweg 14, Landshut"),
    ])
    func rule(name: String, isCompany: Bool, expected: String) {
        #expect(SiteTitle.suggest(customer: name, isCompany: isCompany, street: " Birkenweg 14 ", city: "Landshut") == expected)
    }

    @Test("Fehlende Angaben")
    func missing() {
        #expect(SiteTitle.suggest(customer: "Markus Huber", street: "Birkenweg 14", city: nil) == "Huber, Birkenweg 14")
        #expect(SiteTitle.suggest(customer: "Markus Huber", street: nil, city: nil) == "Huber")
        #expect(SiteTitle.suggest(customer: nil, street: nil, city: "Landshut").isEmpty)
    }
}

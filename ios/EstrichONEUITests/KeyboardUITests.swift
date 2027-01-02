import XCTest

/// Anlage einer Bauakte: Die Bildschirmtastatur öffnet sich nicht von selbst, verdeckt weder das Feld noch die Treffer der
/// Kundensuche und schließt sich über „Fertig“ und beim Antippen einer Kachel. Demomodus ohne Server.
final class KeyboardUITests: XCTestCase {
    @MainActor
    private func openNewBauakte() -> XCUIApplication {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchEnvironment = ["ESTRICHONE_UITEST": "1", "ESTRICHONE_UITEST_KEEP": "0"]
        app.launch()
        XCTAssertTrue(app.element("welcomeTitle").waitForExistence(timeout: 20))
        app.tap("tryDemoButton")
        XCTAssertTrue(app.element("startGreeting").waitForExistence(timeout: 30), app.debugDescription)
        app.tapElement(app.element("tab-Baustellen"), "Reiter Baustellen")
        app.tap("createMenu")
        app.tap("create-newSite")
        app.tap("startManual", timeout: 15)
        XCTAssertTrue(app.element("customerModeSearch").waitForExistence(timeout: 15), app.debugDescription)
        return app
    }

    /// Element liegt ganz über der Tastatur (samt Leiste mit „Fertig“).
    @MainActor
    private func assertAboveKeyboard(_ element: XCUIElement, _ name: String, in app: XCUIApplication,
                                     file: StaticString = #filePath, line: UInt = #line) {
        XCTAssertTrue(app.keyboards.firstMatch.waitForExistence(timeout: 5), "Tastatur fehlt", file: file, line: line)
        let done = app.element("keyboardDone")
        XCTAssertTrue(done.waitForExistence(timeout: 5), "Fertig fehlt", file: file, line: line)
        // Rollen und Einblenden abwarten.
        let deadline = Date.now.addingTimeInterval(4)
        while Date.now < deadline, element.frame.maxY > done.frame.minY { RunLoop.current.run(until: Date.now.addingTimeInterval(0.25)) }
        XCTAssertLessThanOrEqual(element.frame.maxY, done.frame.minY, "\(name) liegt hinter der Tastatur", file: file, line: line)
        XCTAssertTrue(element.isHittable, "\(name) ist verdeckt", file: file, line: line)
    }

    @MainActor
    func testCustomerSearchAndAddressStayAboveKeyboard() {
        let app = openNewBauakte()
        XCTAssertFalse(app.keyboards.firstMatch.exists, "Tastatur öffnet sich von selbst")

        // Suche: Treffer stehen über der Tastatur, die Leiste mit „Weiter“ macht Platz.
        app.type("a", into: "customerSearchField")
        let result = app.element("customerResult")
        XCTAssertTrue(result.waitForExistence(timeout: 15), app.debugDescription)
        assertAboveKeyboard(result, "Treffer", in: app)
        XCTAssertFalse(app.element("wizardNextButton").exists, "Leiste steht über der Tastatur")
        result.tap()
        XCTAssertTrue(app.element("removeCustomerButton").waitForExistence(timeout: 10), app.debugDescription)

        // Adresse: keine Tastatur von selbst, das unterste Feld bleibt sichtbar, „Fertig“ bringt die Leiste zurück.
        XCTAssertTrue(app.element("newStreetField").waitForExistence(timeout: 10))
        // Die Anschrift des Kunden aus der Kartei steht gleich als Adresse der Baustelle da.
        XCTAssertNotEqual(app.element("newCityField").value as? String, "Ort", "Adresse des Kunden fehlt")
        XCTAssertFalse(app.keyboards.firstMatch.waitForExistence(timeout: 1), "Tastatur öffnet sich von selbst")
        app.tapElement(app.reveal("newCityField"), "Ort")
        assertAboveKeyboard(app.element("newCityField"), "Ort", in: app)
        app.tap("keyboardDone")
        XCTAssertTrue(app.keyboards.firstMatch.waitForNonExistence(timeout: 5))
        XCTAssertTrue(app.element("wizardNextButton").waitForExistence(timeout: 5))
    }

    @MainActor
    func testTileClosesKeyboard() {
        let app = openNewBauakte()
        app.tap("customerModeNew")
        app.type("Beispiel", into: "customerNameField")
        assertAboveKeyboard(app.element("customerNameField"), "Name", in: app)
        app.tapElement(app.reveal("customerKindCompany"), "Firma")
        XCTAssertTrue(app.keyboards.firstMatch.waitForNonExistence(timeout: 5), "Kachel lässt die Tastatur offen")
    }

    /// Die lange Seite „Bauakte bearbeiten“ öffnet zügig und zeigt die gespeicherten Werte. Sie stand schon
    /// einmal mit leeren Feldern still.
    @MainActor
    func testEditPageOpensWithSavedValues() {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchEnvironment = ["ESTRICHONE_UITEST": "1", "ESTRICHONE_UITEST_KEEP": "0"]
        app.launch()
        XCTAssertTrue(app.element("welcomeTitle").waitForExistence(timeout: 20))
        app.tap("tryDemoButton")
        XCTAssertTrue(app.element("startGreeting").waitForExistence(timeout: 30), app.debugDescription)
        app.tapElement(app.element("tab-Baustellen"), "Reiter Baustellen")
        let site = app.staticTexts["EFH Schneider, Neubau"].firstMatch
        XCTAssertTrue(site.waitForExistence(timeout: 20), app.debugDescription)
        app.tapElement(site, "EFH Schneider")
        XCTAssertTrue(app.element("bauakteTitle").waitForExistence(timeout: 15), app.debugDescription)
        app.tap("bauakteMoreMenu")
        app.tapElement(app.buttons["Bauakte bearbeiten"].firstMatch, "Bauakte bearbeiten")
        let opened = Date.now
        let access = app.element("schemaField-buildingAccess")
        XCTAssertTrue(access.waitForExistence(timeout: 15), app.debugDescription)
        XCTAssertTrue((access.value as? String ?? "").contains("Garage"), "Gespeicherter Wert fehlt: \(String(describing: access.value))")
        XCTAssertTrue(app.element("basicsAddress").isHittable, "Die Seite beginnt nicht oben")
        XCTAssertLessThan(Date.now.timeIntervalSince(opened), 20, "Die Seite öffnet zu langsam")
    }
}

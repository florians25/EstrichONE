import XCTest

/// Kalender: Öffnen bei heute, Ansicht wechseln, freies Feld antippen (Platzhalter und kurzes Anlegen), Wischen zum nächsten
/// Tag und Termin durch langes Drücken verschieben (mit „Rückgängig“). Gegen den Testserver im App-Prozess.
final class CalendarUITests: XCTestCase {
    /// Persönliches Gerät einrichten, anmelden und den Kalender unter „Mehr“ öffnen.
    @MainActor
    private func launchCalendar() -> XCUIApplication {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchEnvironment = ["ESTRICHONE_UITEST": "1", "ESTRICHONE_UITEST_KEEP": "0"]
        app.launch()
        XCTAssertTrue(app.element("welcomeTitle").waitForExistence(timeout: 20))
        app.tap("enterAddressButton")
        app.type("estrichone.example.com", into: "serverAddressField")
        app.tap("checkConnectionButton")
        app.tap("useServerButton")
        app.tap("kindPersonal")
        app.tap("deviceKindContinue")
        app.type("m.huber", into: "loginField")
        app.type("Richtig-2026", into: "passwordField")
        app.tap("signInButton")
        app.dismissSavePasswordPrompt()
        XCTAssertTrue(app.element("todayDate").waitForExistence(timeout: 20))
        app.terminate()
        app.launchEnvironment["ESTRICHONE_UITEST_KEEP"] = "1"
        app.launch()
        XCTAssertTrue(app.element("todayDate").waitForExistence(timeout: 20))
        app.tapElement(app.tabBars.buttons["Mehr"].firstMatch, "Reiter Mehr")
        app.tapElement(app.reveal("calendarRow"), "Kalender")
        XCTAssertTrue(app.element("calendarTitle").waitForExistence(timeout: 15))
        return app
    }

    /// Ansicht über das Menü wählen (Terminübersicht, Tag, 3 Tage, Woche, Monat).
    @MainActor
    private func choose(_ mode: String, in app: XCUIApplication) {
        app.tap("calendarModeMenu")
        app.tapElement(app.buttons[mode].firstMatch, mode)
    }

    /// Erstes sichtbares Element, dessen Bezeichnung so beginnt.
    @MainActor
    private func hittable(_ prefix: String, in app: XCUIApplication, timeout: TimeInterval = 10) -> Bool {
        let match = app.descendants(matching: .any).matching(NSPredicate(format: "label BEGINSWITH %@", prefix))
        let deadline = Date.now.addingTimeInterval(timeout)
        while Date.now < deadline {
            if match.allElementsBoundByIndex.contains(where: { $0.exists && $0.isHittable }) { return true }
            RunLoop.current.run(until: Date.now.addingTimeInterval(0.25))
        }
        return false
    }

    @MainActor
    func testOpensAtTodayInAgenda() {
        let app = launchCalendar()
        choose("Terminübersicht", in: app)
        XCTAssertTrue(app.element("calendarTodayRow").waitForExistence(timeout: 15), app.debugDescription)
        // „Heute“ springt zurück, auch nach dem Blättern in der Übersicht.
        app.element("calendarAgendaList").swipeUp()
        app.element("calendarAgendaList").swipeUp()
        app.tap("calendarToday")
        XCTAssertTrue(app.waitUntilHittable(app.element("calendarTodayRow"), timeout: 10), app.debugDescription)
    }

    @MainActor
    func testTapEmptySlotShowsPlaceholderAndQuickCreate() {
        let app = launchCalendar()
        choose("Tag", in: app)
        let grid = app.element("calendarTimeGrid")
        XCTAssertTrue(grid.waitForExistence(timeout: 15))
        grid.coordinate(withNormalizedOffset: CGVector(dx: 0.6, dy: 0.55)).tap()
        XCTAssertTrue(app.element("calendarPlaceholder").waitForExistence(timeout: 5), app.debugDescription)
        let title = app.element("calendarQuickTitle")
        XCTAssertTrue(title.waitForExistence(timeout: 5))
        title.tap()
        title.typeText("Aufmaß Testobjekt")
        app.tap("calendarQuickSave")
        XCTAssertTrue(app.wait(for: app.element("calendarPlaceholder"), "exists == false", timeout: 5))
        XCTAssertTrue(app.text(containing: "Aufmaß Testobjekt").waitForExistence(timeout: 10), app.debugDescription)
    }

    @MainActor
    func testSwipeMovesToNextDay() {
        let app = launchCalendar()
        choose("Tag", in: app)
        let grid = app.element("calendarTimeGrid")
        XCTAssertTrue(grid.waitForExistence(timeout: 15))
        XCTAssertTrue(hittable("Heute,", in: app), app.debugDescription)
        grid.swipeLeft()
        XCTAssertTrue(hittable("Morgen,", in: app), app.debugDescription)
        app.tap("calendarToday")
        XCTAssertTrue(hittable("Heute,", in: app), app.debugDescription)
    }

    @MainActor
    func testLongPressDragMovesEventWithUndo() {
        let app = launchCalendar()
        choose("Tag", in: app)
        let grid = app.element("calendarTimeGrid")
        XCTAssertTrue(grid.waitForExistence(timeout: 15))
        // Eigenen Termin anlegen (sicher verschiebbar), dann eine Stunde nach unten ziehen.
        grid.coordinate(withNormalizedOffset: CGVector(dx: 0.6, dy: 0.3)).tap()
        let title = app.element("calendarQuickTitle")
        XCTAssertTrue(title.waitForExistence(timeout: 5))
        title.tap()
        title.typeText("Verschiebetest")
        app.tap("calendarQuickSave")
        let block = app.descendants(matching: .any).matching(identifier: "calendarEventBlock")
            .matching(NSPredicate(format: "label BEGINSWITH %@", "Verschiebetest")).firstMatch
        XCTAssertTrue(block.waitForExistence(timeout: 10), app.debugDescription)
        // Nach dem Übertragen lässt er sich ziehen; bis dahin erneut versuchen.
        let undo = app.element("calendarUndoBar")
        for _ in 0 ..< 4 where !undo.exists {
            let start = block.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.3))
            start.press(forDuration: 0.6, thenDragTo: start.withOffset(CGVector(dx: 0, dy: 80)))
            _ = undo.waitForExistence(timeout: 4)
        }
        XCTAssertTrue(undo.exists, app.debugDescription)
        app.tap("calendarUndoButton")
        XCTAssertTrue(app.wait(for: undo, "exists == false", timeout: 5))
    }
}

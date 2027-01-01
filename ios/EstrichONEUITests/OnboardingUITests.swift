import XCTest

/// Hauptabläufe der Einrichtung (10, Schritt 1–5; 11) gegen den Testserver im App-Prozess (UITestSupport).
/// Der echte Server wird separat gegen EstrichCore getestet (ios/scripts/test-core-against-server.sh).
final class OnboardingUITests: XCTestCase {
    private let password = "Richtig-2026"

    @MainActor
    private func launch(serverStatus: Int = 200, serverBody: String? = nil, keepState: Bool = false) -> XCUIApplication {
        continueAfterFailure = false
        let app = XCUIApplication()
        var environment = [
            "ESTRICHONE_UITEST": "1",
            "ESTRICHONE_UITEST_KEEP": keepState ? "1" : "0",
            "ESTRICHONE_UITEST_SERVER_STATUS": String(serverStatus),
        ]
        environment["ESTRICHONE_UITEST_SERVER_BODY"] = serverBody
        app.launchEnvironment = environment
        app.launch()
        return app
    }

    @MainActor
    private func element(_ identifier: String, in app: XCUIApplication) -> XCUIElement {
        app.element(identifier)
    }

    /// Angemeldete Person: Der Name steht unter „Einstellungen“ (Heute zeigt keinen Namen mehr).
    @MainActor
    private func currentUser(in app: XCUIApplication) -> XCUIElement {
        let tab = app.element("startTile-settings")
        if tab.waitForExistence(timeout: 15) { tab.tap() }
        return element("currentUserName", in: app)
    }

    @MainActor
    private func tap(_ identifier: String, in app: XCUIApplication, timeout: TimeInterval = 15,
                     file: StaticString = #filePath, line: UInt = #line) {
        app.tap(identifier, timeout: timeout, file: file, line: line)
    }

    @MainActor
    private func type(_ text: String, into identifier: String, in app: XCUIApplication,
                      file: StaticString = #filePath, line: UInt = #line) {
        app.type(text, into: identifier, file: file, line: line)
    }

    @MainActor
    private func enterAddress(_ address: String, in app: XCUIApplication) {
        XCTAssertTrue(element("welcomeTitle", in: app).waitForExistence(timeout: 20))
        tap("enterAddressButton", in: app)
        type(address, into: "serverAddressField", in: app)
        tap("checkConnectionButton", in: app)
    }

    @MainActor
    private func signIn(_ login: String, in app: XCUIApplication) {
        type(login, into: "loginField", in: app)
        type(password, into: "passwordField", in: app)
        tap("signInButton", in: app)
        app.dismissSavePasswordPrompt()
    }

    @MainActor
    private func enterPIN(_ pin: String, in app: XCUIApplication) {
        // Die Systemtastatur der Anmeldung darf die PIN-Tasten nicht verdecken.
        XCTAssertTrue(app.keyboards.firstMatch.waitForNonExistence(timeout: 10), "Tastatur bleibt sichtbar")
        for digit in pin {
            tap("pinKey\(digit)", in: app)
        }
    }

    // MARK: Schritt 1–2

    @MainActor
    func testForeignServerIsRejected() {
        let app = launch(serverStatus: 404, serverBody: "<html>Not Found</html>")
        enterAddress("www.example.com", in: app)

        let error = element("serverError", in: app)
        XCTAssertTrue(error.waitForExistence(timeout: 15))
        XCTAssertTrue(error.label.contains("Unter dieser Adresse läuft kein EstrichONE-Server."), error.label)
        XCTAssertFalse(element("useServerButton", in: app).exists)
    }

    @MainActor
    func testUnencryptedAddressIsRejected() {
        let app = launch()
        enterAddress("http://estrichone.example.com", in: app)

        let error = element("serverError", in: app)
        XCTAssertTrue(error.waitForExistence(timeout: 15))
        XCTAssertTrue(error.label.contains("keine verschlüsselte Verbindung"), error.label)
    }

    // MARK: Persönliches Gerät

    @MainActor
    func testPersonalDeviceSetupAndRestart() {
        var app = launch()
        enterAddress("estrichone.example.com", in: app)
        let name = element("confirmServerName", in: app)
        XCTAssertTrue(name.waitForExistence(timeout: 15))
        XCTAssertEqual(name.label, "Estrichbau Beispiel GmbH")
        tap("useServerButton", in: app)

        tap("kindPersonal", in: app)
        tap("deviceKindContinue", in: app)
        type("m.huber", into: "loginField", in: app)
        type("falsch", into: "passwordField", in: app)
        tap("signInButton", in: app)
        XCTAssertTrue(element("signInError", in: app).waitForExistence(timeout: 15))

        type(password, into: "passwordField", in: app)
        tap("signInButton", in: app)
        app.dismissSavePasswordPrompt()
        let user = currentUser(in: app)
        XCTAssertTrue(user.waitForExistence(timeout: 15))
        XCTAssertEqual(user.label, "Max Huber")

        // Nach einem Neustart ist die App eingerichtet und gesperrt; Entsperren öffnet die eigene Sitzung.
        app.terminate()
        app = launch(keepState: true)
        XCTAssertTrue(currentUser(in: app).waitForExistence(timeout: 15))
        XCTAssertFalse(element("welcomeTitle", in: app).exists)
    }

    // MARK: Poolgerät

    @MainActor
    func testPoolDeviceWithEnrollmentLinkAndTwoPeople() {
        let app = launch()
        XCTAssertTrue(element("welcomeTitle", in: app).waitForExistence(timeout: 20))

        // QR-Code aus dem IT Center, hier als Link geöffnet: Verbindungsprüfung startet sofort.
        app.open(URL(string: "estrichone://enroll?v=1&server=https://estrichone.example.com&code=K7QX-M2PA&type=pool")!)
        tap("useServerButton", in: app, timeout: 15)

        signIn("m.huber", in: app)
        XCTAssertTrue(element("choosePINTitle", in: app).waitForExistence(timeout: 15))
        enterPIN("123456", in: app)
        XCTAssertTrue(element("pinError", in: app).waitForExistence(timeout: 15), "Triviale PIN wird abgelehnt\n\(app.debugDescription)")
        enterPIN("482913", in: app)
        enterPIN("482913", in: app)
        XCTAssertTrue(currentUser(in: app).waitForExistence(timeout: 15))
        XCTAssertEqual(currentUser(in: app).label, "Max Huber")

        // Benutzerwechsel: Auswahl statt Fortsetzung der letzten Sitzung (11, AK-2).
        tap("switchUserButton", in: app)
        XCTAssertTrue(element("userPickerTitle", in: app).waitForExistence(timeout: 15))
        tap("addPersonButton", in: app)
        signIn("lukas", in: app)
        enterPIN("573920", in: app)
        enterPIN("573920", in: app)
        XCTAssertTrue(currentUser(in: app).waitForExistence(timeout: 15))
        XCTAssertEqual(currentUser(in: app).label, "Lukas Brandl")

        // Zurück zu Max: falsche PIN wird abgelehnt, richtige öffnet nur seinen Tresor.
        tap("switchUserButton", in: app)
        tap("userTile-m.huber", in: app)
        enterPIN("573920", in: app)
        XCTAssertTrue(element("pinError", in: app).waitForExistence(timeout: 15))
        enterPIN("482913", in: app)
        XCTAssertTrue(currentUser(in: app).waitForExistence(timeout: 15))
        XCTAssertEqual(currentUser(in: app).label, "Max Huber")
    }

    /// Zwei-Faktor-Anmeldung beim Benutzerwechsel am Poolgerät: Code-Abfrage nach dem Passwort, falscher Code wird
    /// angezeigt, Wiederherstellungscode über den Umschalter.
    @MainActor
    func testTwoFactorSignInOnPoolDevice() {
        let app = launch()
        XCTAssertTrue(element("welcomeTitle", in: app).waitForExistence(timeout: 20))
        app.open(URL(string: "estrichone://enroll?v=1&server=https://estrichone.example.com&code=K7QX-M2PA&type=pool")!)
        tap("useServerButton", in: app, timeout: 15)
        signIn("m.huber", in: app)
        enterPIN("482913", in: app)
        enterPIN("482913", in: app)
        XCTAssertTrue(currentUser(in: app).waitForExistence(timeout: 15))

        tap("switchUserButton", in: app)
        tap("addPersonButton", in: app)
        signIn("s.berger", in: app)
        let codeField = element("twoFactorCodeField", in: app)
        XCTAssertTrue(codeField.waitForExistence(timeout: 15), "Keine Code-Abfrage\n\(app.debugDescription)")
        XCTAssertTrue(element("twoFactorHint", in: app).label.contains("Authenticator-App"))
        // Sechs Ziffern werden sofort geprüft.
        type("111111", into: "twoFactorCodeField", in: app)
        let error = element("signInError", in: app)
        XCTAssertTrue(error.waitForExistence(timeout: 15))
        XCTAssertTrue(error.label.contains("falsch oder abgelaufen"), error.label)

        tap("twoFactorModeButton", in: app)
        XCTAssertTrue(element("twoFactorHint", in: app).label.contains("Wiederherstellungscode"))
        type("abcde-23456", into: "twoFactorCodeField", in: app)
        tap("signInButton", in: app)
        XCTAssertTrue(element("choosePINTitle", in: app).waitForExistence(timeout: 15))
        enterPIN("573920", in: app)
        enterPIN("573920", in: app)
        XCTAssertTrue(currentUser(in: app).waitForExistence(timeout: 15))
        XCTAssertEqual(currentUser(in: app).label, "Sabine Berger")
    }

    @MainActor
    func testPoolDeviceWithoutCodeWaitsForApproval() {
        let app = launch()
        enterAddress("estrichone.example.com", in: app)
        tap("useServerButton", in: app)
        tap("kindPool", in: app)
        tap("deviceKindContinue", in: app)
        signIn("m.huber", in: app)
        enterPIN("482913", in: app)
        enterPIN("482913", in: app)

        XCTAssertTrue(element("waitingTitle", in: app).waitForExistence(timeout: 15))
    }
}

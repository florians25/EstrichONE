import Testing
@testable import EstrichCore

@Suite("Rückmeldungen: Art, Text, erneut versuchen")
struct FeedbackTests {
    @Test("Anmeldefehler: falsches Passwort, gesperrt, offline, Zertifikat")
    func signIn() {
        let wrong = Feedback.signIn(.server(status: 401, code: "INVALID_CREDENTIALS", message: "Anmeldename oder Passwort ist nicht korrekt."))
        #expect(wrong == Feedback(kind: .error, text: "Anmeldename oder Passwort ist nicht korrekt."))
        let locked = Feedback.signIn(.server(status: 429, code: "LOGIN_LOCKED", message: "Die Anmeldung ist vorübergehend gesperrt."))
        #expect(locked.kind == .error)
        #expect(locked.text.contains("vorübergehend gesperrt"))
        #expect(locked.text.contains("entsperren"))
        #expect(!locked.retryable)
        let offline = Feedback.signIn(.offline)
        #expect(offline.retryable)
        #expect(offline.text.contains("Server nicht erreichbar"))
        let certificate = Feedback.signIn(.certificateInvalid)
        #expect(!certificate.retryable)
        #expect(certificate.text.contains("Sicherheitszertifikat"))
    }

    @Test("Serverfehler ab 500 lassen sich wiederholen, Ablehnungen nicht")
    func retry() {
        #expect(Feedback.of(.server(status: 503, code: nil, message: nil)).retryable)
        #expect(!Feedback.of(.server(status: 422, code: "INVALID", message: "Ungültig")).retryable)
        #expect(Feedback.of(.invalidResponse).retryable)
    }

    @Test("Erfolg blendet aus, Fehler bleiben stehen")
    func dismissal() {
        #expect(Feedback.autoDismissSeconds(for: .success) == 4)
        #expect(Feedback.autoDismissSeconds(for: .info) == 4)
        #expect(Feedback.autoDismissSeconds(for: .error) == nil)
        #expect(Feedback.autoDismissSeconds(for: .warning) == nil)
    }
}

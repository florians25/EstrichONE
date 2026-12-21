import Foundation
import Testing
@testable import EstrichCore

@Suite("Per E-Mail senden")
struct CustomerMailTests {
    private let compose = CustomerMailCompose(
        configured: true, senderAddress: "buero@firma.example",
        recipients: [
            CustomerMailRecipientOption(name: "Erika Muster", address: "erika.muster@example.org", source: "Kunde", preselected: true),
            CustomerMailRecipientOption(name: "Architekturbüro Beispiel", address: "planung@example.org", source: "Architekt", preselected: false),
        ],
        attachments: [
            CustomerMailAttachmentOption(key: "report:bauakte", name: "Bauakte.pdf", group: "Berichte"),
            CustomerMailAttachmentOption(key: "file:1", name: "Abnahmeprotokoll.pdf", group: "Protokolle"),
        ],
        templates: [
            CustomerMailTemplate(key: "customer.message", name: "Nachricht", subject: "EFH Muster", body: "Sehr geehrte Frau Muster,"),
            CustomerMailTemplate(key: "customer.documents", name: "Unterlagen", subject: "Unterlagen EFH Muster", body: "anbei {{dokumente}}"),
        ],
        defaultTemplateKey: "customer.message", userEmail: "bauleitung@firma.example",
        senders: [
            MailSenderOption(address: "technik@firma.example", name: "Estrichbau Muster GmbH", kind: "account", sendAs: true, replyTo: "info@firma.example"),
            MailSenderOption(address: "buero@firma.example", name: "Estrichbau Muster GmbH", replyTo: "buero@firma.example", isDefault: true),
        ],
        defaultSender: "buero@firma.example")

    @Test("Senden als: Standard-Absender vorgewählt, Antwortadresse sichtbar, Auswahl geht mit in die Anfrage")
    func sender() throws {
        var draft = CustomerMailDraft(compose: compose)
        #expect(draft.senderAddress == "buero@firma.example")
        #expect(draft.sender(in: compose)?.replyTo == "buero@firma.example")
        #expect(draft.sender(in: compose)?.label == "Estrichbau Muster GmbH <buero@firma.example>")
        draft.senderAddress = "technik@firma.example"
        let request = draft.request(options: compose.recipients, attachmentOrder: compose.attachments)
        #expect(request.senderAddress == "technik@firma.example")
    }

    @Test("Vorauswahl: Kunde gewählt, Standardvorlage; mit Dokument Vorlage „Unterlagen“ und Anhang")
    func preselection() {
        let plain = CustomerMailDraft(compose: compose)
        #expect(plain.selected == ["erika.muster@example.org"])
        #expect(plain.templateKey == "customer.message")
        #expect(plain.attachments.isEmpty)

        let withDocument = CustomerMailDraft(compose: compose, attachment: "file:1")
        #expect(withDocument.templateKey == "customer.documents")
        #expect(withDocument.subject == "Unterlagen EFH Muster")
        #expect(withDocument.attachments == ["file:1"])

        // Unbekannter Schlüssel (Dokument inzwischen entfernt): kein Anhang.
        #expect(CustomerMailDraft(compose: compose, attachment: "file:2").attachments.isEmpty)
    }

    @Test("Adressen prüfen: weitere Adressen, Doppelte, ungültige Eingaben und Kopfzeilen-Tricks")
    func addresses() {
        #expect(CustomerMailDraft.isValidAddress("a.b@example.org"))
        #expect(!CustomerMailDraft.isValidAddress("kein-mail"))
        #expect(!CustomerMailDraft.isValidAddress("a@example.org\r\nBcc: x@example.org"))
        #expect(!CustomerMailDraft.isValidAddress("<a@example.org>"))
        #expect(!CustomerMailDraft.isValidAddress("a@@example.org"))

        var draft = CustomerMailDraft(compose: compose)
        draft.extra = "Erika.Muster@example.org; neu@example.org,\nneu@example.org"
        #expect(draft.recipients(from: compose.recipients).map(\.address) == ["erika.muster@example.org", "neu@example.org"])
        #expect(draft.problem(options: compose.recipients) == nil)

        draft.extra = "falsch"
        #expect(draft.problem(options: compose.recipients) == "„falsch“ ist keine gültige E-Mail-Adresse.")
        draft.extra = ""
        draft.selected = []
        #expect(draft.problem(options: compose.recipients) == "Bitte mindestens einen Empfänger wählen.")
    }

    @Test("Anfrage: Anhänge in Reihenfolge der Liste, Betreff ohne Zeilenumbruch")
    func request() throws {
        var draft = CustomerMailDraft(compose: compose, attachment: "file:1")
        draft.attachments.insert("report:bauakte")
        draft.subject = "Unterlagen\r\nBcc: x@example.org"
        draft.copyToMe = true
        let request = draft.request(options: compose.recipients, attachmentOrder: compose.attachments)
        #expect(request.attachments == ["report:bauakte", "file:1"])
        #expect(!request.subject.contains("\n"))
        #expect(request.templateKey == "customer.documents")
        let json = try #require(String(data: JSONEncoder().encode(request), encoding: .utf8))
        #expect(json.contains("\"copyToMe\":true"))
    }

    @Test("Antwort des Servers lesen")
    func decode() throws {
        let data = Data("""
        {"configured":false,"transport":null,"senderAddress":null,"hint":"Kein E-Mail-Konto eingerichtet.","recipients":[],
         "attachments":[{"key":"report:bauakte","name":"Bauakte.pdf","group":"Berichte","sizeBytes":null,"createdAt":null}],
         "templates":[],"defaultTemplateKey":"customer.message","userEmail":null,"canEditOwnSignature":true}
        """.utf8)
        let decoded = try JSONDecoder().decode(CustomerMailCompose.self, from: data)
        #expect(!decoded.configured)
        #expect(decoded.hint == "Kein E-Mail-Konto eingerichtet.")
        #expect(decoded.attachments.first?.key == "report:bauakte")
    }
}

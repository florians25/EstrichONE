import Foundation
import Testing
@testable import EstrichCore

@Suite("Lexware Office am Kunden")
struct CustomerLexwareTests {
    private let state = """
    {"contactId":"0193a1b2-de00-7000-8000-0000000c0001","canEdit":true,"syncEnabled":true,"neuesFeld":1,
     "link":{"lexwareContactId":"l1","name":"Familie Schneider","number":"10088","url":"https://app.lexware.de/permalink/contacts/view/l1",
       "origin":"createdInLexware","linkedAt":"2026-09-01T08:00:00Z"},
     "sync":{"state":"deviations","syncedAt":"2026-11-26T10:00:00Z","error":null,
       "deviations":[{"field":"email","label":"E-Mail-Adresse","estrichOne":"schneider@example.com","lexware":"rechnung@schneider.example"}]},
     "creation":null}
    """

    private let vouchers = """
    {"linked":true,"loadedAt":"2026-12-01T09:00:00Z","vouchers":[
      {"lexwareId":"x1","type":"invoice","number":"RE1042","voucherDate":"2026-10-01","dueDate":"2026-10-15","grossAmount":1190.0,"currency":"EUR",
       "status":"overdue","contactName":"Familie Schneider","url":"https://app.lexware.de/x1","assignedBauakteId":"b1","assignedBauakte":"2026-041","suggested":false,"score":0},
      {"lexwareId":"x2","type":"invoice","number":"RE1001","voucherDate":"2026-09-01","grossAmount":500.0,"status":"paid","url":""},
      {"lexwareId":"x3","type":"invoice","number":null,"grossAmount":300.0,"status":"draft","url":""},
      {"lexwareId":"x4","type":"quotation","number":"AG7","dueDate":"2026-12-31","grossAmount":2000.0,"status":"accepted","url":""},
      {"lexwareId":"x5","type":"quotation","number":"AG8","dueDate":"2026-12-31","grossAmount":100.0,"status":"open","url":""},
      {"lexwareId":"x6","type":"deliverynote","number":"LS1","status":"open","url":""}]}
    """

    private func decodeState() throws -> CustomerLexware {
        try JSONCoding.decoder.decode(CustomerLexware.self, from: Data(state.utf8))
    }

    private func decodeVouchers() throws -> CustomerLexwareVouchers {
        try JSONCoding.decoder.decode(CustomerLexwareVouchers.self, from: Data(vouchers.utf8))
    }

    @Test("Verknüpfung, Abgleich und Abweichungen werden gelesen und beschrieben")
    func linked() throws {
        let data = try decodeState()
        let link = try #require(data.link)
        #expect(CustomerLexwarePresentation.linkText(link).text == "Verknüpft")
        #expect(CustomerLexwarePresentation.originText(link.origin) == "Aus EstrichONE in Lexware Office angelegt")
        #expect(CustomerLexwarePresentation.syncSwitch(syncEnabled: data.syncOn, linked: true).text == "Abgleich eingeschaltet")
        let change = CustomerLexwarePresentation.change(data.sync)
        #expect(change.text == "1 Abweichung offen")
        #expect(change.tone == .warning)
        #expect(change.hint == "Letzter Abgleich: 26.11.2026. Beide Seiten haben unterschiedliche Angaben. Es wurde nichts überschrieben.")
        #expect(data.sync?.deviations?.first?.label == "E-Mail-Adresse")
        #expect(CustomerLexwarePresentation.canRunSync(data))
        #expect(CustomerLexwarePresentation.canUnlink(data))
        let readOnly = CustomerLexware(contactId: data.contactId, link: data.link, canEdit: false, syncEnabled: true, sync: data.sync)
        #expect(!CustomerLexwarePresentation.canRunSync(readOnly))
        #expect(!CustomerLexwarePresentation.canUnlink(readOnly))
        #expect(CustomerLexwarePresentation.creation(data).text.isEmpty)
        #expect(!CustomerLexwarePresentation.showsLinkHint(data))
    }

    @Test("Ohne Verknüpfung: Abgleich, Anlage und Hinweis wie im Web")
    func unlinked() {
        let off = CustomerLexware(contactId: "k1", link: nil, canEdit: true, syncEnabled: false)
        #expect(CustomerLexwarePresentation.linkText(nil).text == "Nicht verknüpft")
        #expect(CustomerLexwarePresentation.syncSwitch(syncEnabled: false, linked: false).text == "Nur in EstrichONE")
        #expect(CustomerLexwarePresentation.syncSwitch(syncEnabled: false, linked: true).tone == .warning)
        #expect(!CustomerLexwarePresentation.showsLinkHint(off))
        let on = CustomerLexware(contactId: "k1", link: nil, canEdit: true, syncEnabled: true)
        #expect(CustomerLexwarePresentation.showsLinkHint(on))
        let failed = CustomerLexware(contactId: "k1", link: nil, canEdit: true, syncEnabled: true,
                                     creation: LexwareCreationState(state: "failed", error: "Lexware Office antwortet nicht."))
        let creation = CustomerLexwarePresentation.creation(failed)
        #expect(creation.text == "Anlage in Lexware Office fehlgeschlagen")
        #expect(creation.hint == "Lexware Office antwortet nicht. EstrichONE versucht es später erneut.")
        #expect(creation.retry)
        #expect(!CustomerLexwarePresentation.showsLinkHint(failed))
        let pending = CustomerLexware(contactId: "k1", link: nil, canEdit: false, syncEnabled: true, creation: LexwareCreationState(state: "pending"))
        #expect(CustomerLexwarePresentation.creation(pending).text == "Anlage in Lexware Office ausstehend")
        #expect(CustomerLexwarePresentation.change(LexwareSyncState(state: "disabled")).text.isEmpty)
        #expect(CustomerLexwarePresentation.change(LexwareSyncState(state: "pending")).hint == "Noch nicht abgeglichen. Der Abgleich läuft in Kürze im Hintergrund.")
        #expect(!CustomerLexwarePresentation.canRunSync(off))
    }

    @Test("Belege mit Fälligkeit, Bauakte und Summen wie im Web")
    func voucherRows() throws {
        let list = try decodeVouchers().vouchers
        #expect(CustomerLexwarePresentation.detail(list[0]) == "01.10.2026, 1.190,00 €, fällig 15.10.2026, Bauakte 2026-041")
        #expect(CustomerLexwarePresentation.dueText(list[1]).isEmpty)
        #expect(CustomerLexwarePresentation.dueText(list[4]) == "gültig bis 31.12.2026")
        #expect(CustomerLexwarePresentation.dueText(list[5]).isEmpty)
        #expect(Lexware.title(list[0].asVoucher) == "Rechnung RE1042")
        #expect(CustomerLexwarePresentation.fileName(list[0]) == "Rechnung-RE1042.pdf")
        #expect(CustomerLexwarePresentation.summary(list)
            == "3 Rechnungen: offen 1.190,00 €, davon überfällig 1.190,00 €, bezahlt 500,00 €, 1 im Entwurf. 2 Angebote: 1 offen, angenommen 2.000,00 €. 1 weiterer Beleg")
        #expect(CustomerLexwarePresentation.summary([]).isEmpty)
    }

    @Test("Sichtbar nur mit Modul, Leserecht und eingerichteter Anbindung; PDF nur mit eigenem Recht")
    func visibility() throws {
        let on = AppModules(states: [AppModules.lexware: true])
        let read: Set<String> = ["invoices.read"]
        #expect(CustomerLexwarePresentation.visible(modules: on, permissions: read, configured: nil))
        #expect(CustomerLexwarePresentation.visible(modules: on, permissions: read, configured: true))
        #expect(!CustomerLexwarePresentation.visible(modules: on, permissions: read, configured: false))
        #expect(!CustomerLexwarePresentation.visible(modules: on, permissions: [], configured: true))
        #expect(!CustomerLexwarePresentation.visible(modules: AppModules(states: [AppModules.lexware: false]), permissions: read, configured: true))
        #expect(!CustomerLexwarePresentation.canOpenPdf(read))
        #expect(CustomerLexwarePresentation.canOpenPdf(read.union(["lexware.open"])))
        let id = try #require(UUID(uuidString: "0193A1B2-DE00-7000-8000-0000000C0001"))
        #expect(CustomerLexwarePresentation.pdfPath(id, lexwareId: "x1") == "lexware/customers/0193a1b2-de00-7000-8000-0000000c0001/vouchers/x1/document")
        #expect(CustomerLexwarePresentation.cacheKey(id) == "lexware_customer_0193a1b2-de00-7000-8000-0000000c0001")
    }

    @Test("Zwischengespeicherter Stand übersteht Speichern und Laden; Hinweis ohne Verbindung")
    func snapshot() throws {
        let snapshot = CustomerLexwareSnapshot(state: try decodeState(), vouchers: try decodeVouchers(), savedAt: "2026-12-08T13:30:00Z")
        let data = try JSONCoding.encoder.encode(snapshot)
        #expect(try JSONCoding.decoder.decode(CustomerLexwareSnapshot.self, from: data) == snapshot)
        let utc = try #require(TimeZone(identifier: "UTC"))
        #expect(CustomerLexwarePresentation.offlineText(snapshot.savedAt, timeZone: utc)
            == "Ohne Verbindung zum Server. Angezeigt wird der Stand vom 08.12.2026, 13:30.")
        #expect(CustomerLexwarePresentation.offlineText(nil) == "Ohne Verbindung zum Server. Angezeigt wird der zuletzt geladene Stand.")
    }
}

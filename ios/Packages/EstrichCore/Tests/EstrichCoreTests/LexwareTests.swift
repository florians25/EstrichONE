import Foundation
import Testing
@testable import EstrichCore

@Suite("Lexware Office in der App")
struct LexwareTests {
    private let response = """
    {"bauakteId":"b1","configured":true,"canAssign":false,"syncError":null,"neuesFeld":1,
     "customer":{"id":"k1","name":"Huber","lexwareContactId":"l1","syncEnabled":true},
     "contact":{"lexwareContactId":"l1","name":"HUBER BAU GMBH","number":"10001","url":"https://app.lexware.de/permalink/contacts/view/l1",
       "street":"Postfach 7","postalCode":"83001","city":"Rosenheim","email":"rechnung@huber.example","differingFields":["name","email"],
       "sync":{"state":"deviations","syncedAt":"2026-11-26T10:00:00Z","error":null,
         "deviations":[{"field":"name","label":"Name","estrichOne":"Huber Bau GmbH","lexware":"HUBER BAU GMBH"},
                       {"field":"email","label":"E-Mail-Adresse","estrichOne":null,"lexware":"rechnung@huber.example"}]}},
     "summary":"1 Rechnung: offen 1.190,00 €",
     "vouchers":[{"id":"v1","lexwareId":"x1","type":"invoice","number":"RE1042","title":null,"voucherDate":"2026-10-01","dueDate":"2026-10-15",
       "netAmount":1000.0,"grossAmount":1190.0,"currency":"EUR","status":"overdue","contactName":"Huber","url":"https://app.lexware.de/x","syncedAt":null,"syncError":null},
       {"id":"v2","lexwareId":"x2","type":"quotation","number":null,"voucherDate":null,"grossAmount":null,"status":"draft","url":""}]}
    """

    @Test("liest Kontakt, Abgleichstand und Belege der Bauakte")
    func decodes() throws {
        let data = try JSONCoding.decoder.decode(BauakteLexware.self, from: Data(response.utf8))
        let contact = try #require(data.contact)
        #expect(contact.name == "HUBER BAU GMBH")
        #expect(Lexware.address(contact) == "Postfach 7, 83001 Rosenheim")
        #expect(Lexware.differs(contact, "email"))
        #expect(!Lexware.differs(contact, "street", "postalCode", "city"))
        #expect(Lexware.syncText(contact.sync) == "2 Abweichungen offen")
        #expect(Lexware.syncTone(contact.sync) == .warning)
        #expect(Lexware.syncedAt(contact.sync) == "Zuletzt abgeglichen: 26.11.2026")
        #expect(data.summary == "1 Rechnung: offen 1.190,00 €")
        #expect(data.vouchers.count == 2)
    }

    @Test("Belegzeile mit Art, Nummer, Datum, Betrag und Status; für Entwürfe kein PDF")
    func vouchers() throws {
        let data = try JSONCoding.decoder.decode(BauakteLexware.self, from: Data(response.utf8))
        let invoice = data.vouchers[0]
        let draft = data.vouchers[1]
        #expect(Lexware.title(invoice) == "Rechnung RE1042")
        #expect(Lexware.detail(invoice) == "01.10.2026, 1.190,00 €")
        #expect(Lexware.statusText(invoice.status) == "Überfällig")
        #expect(Lexware.statusTone(invoice.status) == .danger)
        #expect(Lexware.fileName(invoice) == "Rechnung-RE1042.pdf")
        #expect(Lexware.pdfAvailable(invoice))
        #expect(Lexware.title(draft) == "Angebot wird automatisch vergeben")
        #expect(!Lexware.pdfAvailable(draft))
        #expect(Lexware.draftHint == "Für Entwürfe stellt Lexware Office kein PDF bereit.")
        #expect(Lexware.statusText("paidoff") == "Bezahlt")
        #expect(Lexware.statusTone("accepted") == .success)
        #expect(Lexware.typeText("creditnote") == "Gutschrift")
        // Auftragsbestätigung und Lieferschein: festgeschrieben heißt „Erstellt“, nie „Offen“ mit Zahlungsbedeutung.
        #expect(Lexware.statusText("open", type: "orderconfirmation") == "Erstellt")
        #expect(Lexware.statusTone("open", type: "orderconfirmation") == .neutral)
        #expect(Lexware.statusText("open", type: "deliverynote") == "Erstellt")
        #expect(Lexware.typeText("deliverynote") == "Lieferschein")
        #expect(Lexware.statusText("voided", type: "deliverynote") == "Storniert")
        #expect(Lexware.statusText("open", type: "invoice") == "Offen")
        #expect(Lexware.statusText("open", type: "quotation") == "Offen")
        #expect(Lexware.statusText("irgendwas", type: "invoice") == "Unbekannt")
        // Rechnungsplan (Verkauf): Anteil berechnet für den schlichten Balken.
        #expect(SalesPlan(orderNet: 10000, invoicedNet: 6500, text: "", progressPercent: 40).billedFraction == 0.65)
        #expect(SalesPlan(orderNet: nil, invoicedNet: 0, text: "", progressPercent: nil).billedFraction == nil)
        #expect(SalesPlan(orderNet: 1000, invoicedNet: 1500, text: "", progressPercent: nil).billedFraction == 1)
        #expect(Lexware.euro(15767.5) == "15.767,50 €")
        #expect(Lexware.euro(1234567.05) == "1.234.567,05 €")
        #expect(Lexware.euro(nil) == "")
    }

    @Test("Prüfung beim Anlegen eines Kunden: Anfrage, Warnung und Wege")
    func check() throws {
        #expect(Lexware.checkRequest(name: "Hu", company: true) == nil)
        let request = try #require(Lexware.checkRequest(name: " Huber Bau ", company: true, postalCode: "83022"))
        #expect(request.name == "Huber Bau")
        #expect(request.kind == "company")
        #expect(request.postalCode == "83022")
        #expect(request.street == nil)
        #expect(Lexware.checkRequest(name: "Anna Kraus", company: false)?.kind == "person")
        #expect(Lexware.existsWarning == "Achtung: Dieser Kunde ist bereits in Lexware Office vorhanden.")

        let json = """
        {"checked":true,"message":null,"canImport":true,"candidates":[
          {"contact":{"id":"l1","name":"HUBER BAU GMBH","isCompany":true,"customerNumber":"10001","street":"Am Anger 7","postalCode":"83022","city":"Rosenheim",
            "email":null,"phone":null,"url":"https://app.lexware.de/x","linkedContactId":null,"linkedContactName":null},"score":80,"reasons":["gleicher Name und PLZ"],"strong":false},
          {"contact":{"id":"l2","name":"Huber Verwaltung","isCompany":true,"customerNumber":null,"street":null,"postalCode":null,"city":null,
            "email":null,"phone":null,"url":"","linkedContactId":"k9","linkedContactName":"Huber"},"score":60,"reasons":["ähnlicher Name"],"strong":false}]}
        """
        let result = try JSONCoding.decoder.decode(LexwareContactCheck.self, from: Data(json.utf8))
        #expect(result.candidates.count == 2)
        #expect(Lexware.candidateLine(result.candidates[0]) == "Kundennummer 10001, Am Anger 7, 83022 Rosenheim, gleicher Name und PLZ")
        #expect(Lexware.candidateLine(result.candidates[1]) == "ohne Kundennummer, ähnlicher Name")
        #expect(Lexware.canImport(result, result.candidates[0]))
        #expect(!Lexware.canImport(result, result.candidates[1]), "schon mit einem Kunden verknüpft")
    }

    @Test("Eingangsbeleg hochladen: Modul nur mit Lexware, Größe geprüft, Meldung nach dem Hochladen")
    func purchaseUpload() throws {
        #expect(!AppModules(states: ["purchases": true]).purchasesOn, "ohne Lexware Office aus")
        #expect(AppModules(states: ["lexware": true, "purchases": true]).purchasesOn)
        #expect(!AppModules(states: ["lexware": true]).purchasesOn, "ältere Server kennen das Modul nicht")
        #expect(AppModules(states: ["lexware": true, "purchases": true]).purchasesUploadOn, "ältere Server: Hochladen an")
        #expect(!AppModules(states: ["lexware": true, "purchases": true, "purchasesUpload": false]).purchasesUploadOn, "Belege in Lexware Office")
        #expect(Lexware.purchaseUploadProblem(byteCount: 0) == "Die Datei ist leer.")
        #expect(Lexware.purchaseUploadProblem(byteCount: 6 * 1024 * 1024)?.contains("5 MB") == true)
        #expect(Lexware.purchaseUploadProblem(byteCount: 1000) == nil)

        let json = """
        {"document":{"id":"0193a1b2-0000-7000-8000-000000000001","fileName":"foto.jpg","formatName":"Datei ohne E-Rechnung","problemCount":0,
          "state":"uploaded"},"note":null,"data":{"format":"none","problems":[]},"canEdit":true,"duplicate":false}
        """
        let result = try JSONCoding.decoder.decode(PurchaseUploadResult.self, from: Data(json.utf8))
        #expect(Lexware.purchaseUploadText(result) == "Beleg hochgeladen (Datei ohne E-Rechnung). Das Büro gibt ihn an Lexware Office weiter.")
        let doc = PurchaseUploadResult.Document(id: UUID(), fileName: "r.xml", formatName: "XRechnung (UBL)", problemCount: 2)
        #expect(Lexware.purchaseUploadText(PurchaseUploadResult(document: doc, duplicate: false)).hasSuffix("das Büro prüft sie."))
        #expect(Lexware.purchaseUploadText(PurchaseUploadResult(document: doc, duplicate: true)).hasPrefix("Diesen Beleg gibt es schon."))
    }

    @Test("Rechnungsplan: Belege in Auftragsreihenfolge, Fälligkeit, Summen")
    func salesPlanPresentation() throws {
        let json = """
        {"bauakteId":"b1","orderNet":20000,"orderGross":23800,"invoicedNet":12000,"paidGross":7140,"openGross":7140,"notBilledNet":8000,
         "downPaymentsNet":12000,"downPaymentCount":2,"finalInvoiceExists":false,"progressPercent":60,"text":"Plan","hints":["lang"],"neu":1,
         "vouchers":[
          {"id":null,"lexwareId":"r2","type":"invoice","typeName":"Abschlagsrechnung","number":"RE-1043","title":"2. Abschlagsrechnung",
           "voucherDate":"2026-11-20","dueDate":"2026-12-04","net":6000,"gross":7140,"openAmount":7140,"status":"overdue","lexwareUrl":"https://app.lexware.de/v/r2"},
          {"id":null,"lexwareId":"a1","type":"orderconfirmation","typeName":"Auftragsbestätigung","number":"AB-77","title":null,
           "voucherDate":"2026-10-01","dueDate":null,"net":20000,"gross":23800,"openAmount":null,"status":"open","lexwareUrl":null},
          {"id":null,"lexwareId":"r1","type":"invoice","typeName":"Abschlagsrechnung","number":"RE-1042","title":"1. Abschlagsrechnung",
           "voucherDate":"2026-11-03","dueDate":"2026-11-17","net":6000,"gross":7140,"openAmount":0,"status":"paid","lexwareUrl":null},
          {"id":null,"lexwareId":"q1","type":"quotation","typeName":"Angebot","number":"AN-5","title":null,
           "voucherDate":"2026-09-01","dueDate":null,"net":21000,"gross":24990,"openAmount":null,"status":"open","lexwareUrl":null},
          {"id":null,"lexwareId":"x1","type":"invoice","typeName":"Rechnung","number":"RE-9","title":null,
           "voucherDate":"2026-11-01","dueDate":null,"net":10,"gross":11.9,"openAmount":0,"status":"voided","lexwareUrl":null},
          {"id":"6f1c2a52-8a43-4c3e-9a55-1d2b8c0e7a10","lexwareId":null,"type":"invoice","typeName":"Rechnung","number":null,"title":null,
           "voucherDate":null,"dueDate":null,"net":5,"gross":5.95,"openAmount":null,"status":"local","lexwareUrl":null}]}
        """
        let plan = try JSONCoding.decoder.decode(SalesPlan.self, from: Data(json.utf8))
        let rows = SalesPlanPresentation.rows(plan)
        // Offenes Angebot, Storno und Beleg ohne Lexware-ID zählen nicht; Auftragsbestätigung zuerst, Rechnungen nach Datum.
        #expect(rows.map(\.id) == ["a1", "r1", "r2"])
        #expect(rows[0].title == "Auftragsbestätigung")
        #expect(rows[0].status == "Erstellt")
        #expect(rows[0].due.isEmpty)
        #expect(rows[1].title == "1. Abschlagsrechnung")
        #expect(rows[1].detail == "RE-1042 vom 03.11.2026")
        #expect(rows[1].due.isEmpty)
        #expect(rows[1].status == "Bezahlt")
        #expect(rows[2].amount == "7.140,00 €")
        #expect(rows[2].due == "fällig 04.12.2026")
        #expect(rows[2].tone == .danger)
        #expect(rows[2].lexwareURL?.host() == "app.lexware.de")
        let totals = SalesPlanPresentation.totals(plan)
        #expect(totals.map(\.label) == ["Auftragssumme netto", "Berechnet netto", "Noch nicht berechnet", "Bezahlt brutto", "Offen brutto"])
        #expect(totals.last?.amount == "7.140,00 €")
        #expect(totals.last?.emphasized == true)
        #expect(SalesPlanPresentation.summary(plan) == "60 % berechnet, 2 Abschläge")
        // Älterer Server: nur Text und Summe.
        let old = SalesPlan(orderNet: nil, invoicedNet: 0, text: "", progressPercent: nil)
        #expect(SalesPlanPresentation.rows(old).isEmpty)
        #expect(SalesPlanPresentation.totals(old).map(\.label) == ["Berechnet netto"])
        #expect(SalesPlanPresentation.summary(old) == "Noch nichts berechnet")
    }
}

@Suite("Lexware Office: Belege zuordnen in der App")
struct LexwareAssignmentTests {
    private let candidates = """
    {"customerLinked":false,"vouchers":[
      {"lexwareId":"a","type":"invoice","number":"RE1","voucherDate":"2026-11-02","grossAmount":1190.0,"currency":"EUR","status":"open","contactName":"Bautraeger Beispiel AG",
       "url":"https://app.lexware.de/a","assignedBauakteId":null,"assignedBauakte":null,"suggested":true,"suggestionReason":"Adresse stimmt überein","score":60},
      {"lexwareId":"b","type":"quotation","number":"AG2","voucherDate":null,"grossAmount":null,"currency":"EUR","status":"draft","contactName":null,
       "url":"","assignedBauakteId":null,"assignedBauakte":null,"suggested":true},
      {"lexwareId":"c","type":"invoice","number":"RE3","status":"paid","url":"","suggested":false,"neuesFeld":1}]}
    """

    @Test("liest Vorschläge mit Grund, auch von älteren Servern")
    func decodesAndSplits() throws {
        let data = try JSONCoding.decoder.decode(BauakteVoucherCandidates.self, from: Data(candidates.utf8))
        #expect(!data.customerLinked)
        let split = LexwareAssignment.split(data.vouchers, searched: false)
        #expect(split.suggestions.map(\.id) == ["a", "b"])
        #expect(split.others.map(\.id) == ["c"])
        #expect(LexwareAssignment.reason(split.suggestions[0]) == "Adresse stimmt überein")
        #expect(LexwareAssignment.reason(split.suggestions[1]) == "Nennt diese Bauakte")
        #expect(LexwareAssignment.reason(split.others[0]) == nil)
        #expect(LexwareAssignment.split(data.vouchers, searched: true).suggestions.isEmpty)
        #expect(split.suggestions[0].asVoucher.number == "RE1")
    }

    @Test("nennt bereits zugeordnete Belege und leere Ergebnisse verständlich")
    func texts() {
        let here = UUID()
        let taken = LexwareVoucherCandidate(lexwareId: "x", type: "invoice", number: "RE9", voucherDate: nil, grossAmount: nil, status: "open",
                                            contactName: nil, assignedBauakteId: "b-1", assignedBauakte: "2026-007 Halle")
        #expect(LexwareAssignment.takenText(taken, bauakteId: here) == "Bereits zugeordnet: 2026-007 Halle")
        let same = LexwareVoucherCandidate(lexwareId: "y", type: "invoice", number: nil, voucherDate: nil, grossAmount: nil, status: "draft",
                                           contactName: nil, assignedBauakteId: here.uuidString)
        #expect(LexwareAssignment.takenText(same, bauakteId: here) == "Dieser Bauakte bereits zugeordnet")
        #expect(LexwareAssignment.emptyText(customerLinked: false, searched: true).hasPrefix("Kein Beleg mit dieser Nummer"))
        #expect(LexwareAssignment.emptyText(customerLinked: false, searched: false).contains("über seine Nummer"))
    }

    @Test("Antwort der Bauakte nennt das Recht zum Zuordnen")
    func canAssign() throws {
        let json = #"{"vouchers":[],"canAssign":true}"#
        #expect(try JSONCoding.decoder.decode(BauakteLexware.self, from: Data(json.utf8)).canAssign == true)
        #expect(try JSONCoding.decoder.decode(BauakteLexware.self, from: Data(#"{"vouchers":[]}"#.utf8)).canAssign == nil)
    }

    @Test("Ohne Recht „Belege und Beträge sehen“ ausgeblendet, PDF nur mit „Beleg-PDF öffnen“")
    func permissions() throws {
        let on = AppModules(states: ["lexware": true])
        #expect(!Lexware.visible(modules: on, permissions: ["bauakten.read", "diary.write"]), "Mitarbeiter Baustelle: ausgeblendet")
        #expect(!Lexware.visible(modules: AppModules(states: ["lexware": false]), permissions: ["invoices.read"]))
        #expect(Lexware.visible(modules: on, permissions: ["invoices.read"]))
        let legacy = try JSONCoding.decoder.decode(BauakteLexware.self, from: Data(#"{"vouchers":[]}"#.utf8))
        #expect(Lexware.canOpen(legacy), "ältere Server ohne Angabe: der Server prüft beim Öffnen")
        let denied = try JSONCoding.decoder.decode(BauakteLexware.self, from: Data(#"{"vouchers":[],"canOpen":false}"#.utf8))
        #expect(!Lexware.canOpen(denied))
        #expect(!Lexware.noPdfPermission.contains("–"))
    }
}

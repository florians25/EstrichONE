import Foundation
import Testing
@testable import EstrichCore

@Suite("Anfragen")
struct InquiryTests {
    private static let id = "01a00000-0000-7000-8000-000000000001"

    private func inquiry(_ number: Int, name: String = "Petra Lang", waiting: Bool = false, at: String = "2026-12-01T08:00:00Z") -> String {
        """
        {"id":"01a00000-0000-7000-8000-00000000000\(number)","number":"A-2026-000\(number)","kind":"inquiry","source":"website","formName":"Website",
         "callerName":"\(name)","company":" ","subject":"Heizestrich","inquiryStatus":"inProgress","areaSquareMeters":142.5,
         "siteStreet":"Birkenweg 4","sitePostalCode":"84034","siteCity":"Landshut","calledAt":"\(at)","awaitingReply":\(waiting)}
        """
    }

    private func detail(statusUrl: String, canMail: Bool) throws -> InquiryDetail {
        try JSONCoding.decoder.decode(InquiryDetail.self, from: Data("""
        {"inquiry":\(inquiry(1)),"answers":[{"label":"Projektart","value":"Neubau"}],
         "entries":[{"id":"01a00000-0000-7000-8000-0000000000a2","kind":"statusChanged","text":null,"status":"cancelled","userName":"Anna","at":"2026-12-02T08:00:00Z"},
                    {"id":"01a00000-0000-7000-8000-0000000000a1","kind":"received","text":null,"status":null,"userName":null,"at":"2026-12-01T08:00:00Z"},
                    {"id":"01a00000-0000-7000-8000-0000000000a3","kind":"customerMessage","text":"Passt","status":null,"userName":null,"at":"2026-12-03T08:00:00Z"}],
         "files":[{"id":"\(Self.id)","name":"Plan.pdf","contentType":"application/pdf","sizeBytes":12}],
         "statusUrl":\(statusUrl),"canMail":\(canMail),"updateMails":"on"}
        """.utf8))
    }

    @Test("Liste: wartende Kunden zuerst, dann die neuesten; Suche in Name und Ort")
    func sorting() throws {
        let json = "[\(inquiry(1)),\(inquiry(2, name: "Markus Huber", at: "2026-12-05T08:00:00Z")),\(inquiry(3, waiting: true))]"
        let items = try JSONCoding.decoder.decode([Inquiry].self, from: Data(json.utf8))
        #expect(Inquiry.sorted(items).map(\.number) == ["A-2026-0003", "A-2026-0002", "A-2026-0001"])
        #expect(Inquiry.sorted(items, search: " huber").map(\.number) == ["A-2026-0002"])
        #expect(items[0].title == "Petra Lang")
        #expect(items[0].summary == "Heizestrich, Landshut, 142,5 m²")
        #expect(items[0].address == "Birkenweg 4\n84034 Landshut")
        #expect(items[0].sourceTitle == "Webformular Website")
    }

    @Test("Verlauf nach Zeit, Ereignisse als Text, Dateien über die Datei-Schnittstelle")
    func history() throws {
        let value = try detail(statusUrl: "\"https://a.example/anfrage/x\"", canMail: true)
        #expect(value.history.map(\.kind) == ["received", "statusChanged", "customerMessage"])
        #expect(value.history[1].eventText == "Status: Abgebrochen")
        #expect(value.history[2].isFromCustomer)
        #expect(value.files.first?.contentPath == "files/\(Self.id)/content")
        #expect(value.notifiesCustomer)
    }

    @Test("Ohne E-Mail und Kundenportal nur Notizen")
    func reach() throws {
        #expect(try !detail(statusUrl: "null", canMail: false).canReply)
        #expect(try detail(statusUrl: "null", canMail: true).replyHint == "Der Kunde bekommt eine E-Mail.")
        #expect(try detail(statusUrl: "\"x\"", canMail: false).replyHint.contains("nur im Kundenportal"))
    }

    @Test("Reiter, Gruppen nach Eingang und Zeile der Liste")
    func groups() throws {
        var calendar = Calendar(identifier: .iso8601)
        calendar.timeZone = try #require(TimeZone(identifier: "Europe/Berlin"))
        let now = try #require(ISO8601DateFormatter().date(from: "2026-12-05T12:00:00Z"))
        let json = "[\(inquiry(1, at: "2026-11-01T08:00:00Z")),\(inquiry(2, at: "2026-12-05T08:00:00Z")),\(inquiry(3, at: "2026-12-01T08:00:00Z"))]"
        let items = try JSONCoding.decoder.decode([Inquiry].self, from: Data(json.utf8))
        let groups = Inquiry.grouped(items, now: now, calendar: calendar)
        #expect(groups.map(\.title) == ["Heute", "Diese Woche", "Früher"])
        #expect(groups.flatMap { $0.items.map(\.number) } == ["A-2026-0002", "A-2026-0003", "A-2026-0001"])
        #expect(items[0].wish == "Heizestrich, 142,5 m², 84034 Landshut")
        #expect(InquiryFilter.inProgress.contains(items[0].inquiryStatus) && !InquiryFilter.open.contains(items[0].inquiryStatus))
    }

    @Test("Bauakte anlegen: Angaben vorbelegt, ungültige E-Mail verhindert das Anlegen")
    func conversion() throws {
        var input = InquiryConversion(try detail(statusUrl: "null", canMail: true))
        #expect(input.title == "Lang, Landshut" && input.siteStreet == "Birkenweg 4" && input.notifyCustomer)
        #expect(input.isValid)
        input.email = "ohne Adresse"
        #expect(!input.isValid)
        input.email = ""
        input.title = " "
        #expect(!input.isValid)
    }

    @Test("Sichtbar nur mit Modul und Recht; Benachrichtigung öffnet die Anfrage")
    func access() throws {
        #expect(Inquiry.isVisible(modules: .allOn, permissions: ["contacts.read"]))
        #expect(!Inquiry.isVisible(modules: .allOn, permissions: ["bauakten.read"]))
        #expect(!Inquiry.isVisible(modules: AppModules(states: [AppModules.calls: false]), permissions: ["contacts.read"]))
        let id = try #require(UUID(uuidString: Self.id))
        #expect(NotificationRoute(link: "/anfragen/\(Self.id)", objectType: "inquiry", objectId: id) == .inquiry(id))
        #expect(NotificationRoute(link: nil, objectType: "inquiry", objectId: id) == .inquiry(id))
    }
}

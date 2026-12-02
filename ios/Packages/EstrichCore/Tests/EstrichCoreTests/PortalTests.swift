import Foundation
import Testing
@testable import EstrichCore

@Suite("Subunternehmerportal")
struct PortalTests {
    static let detailJSON = """
    {"site":{"id":"01a00000-0000-7000-8000-000000000001","number":"2026-014","title":"EFH Muster","street":"Hauptstraße 1","postalCode":"84028",
     "city":"Landshut","latitude":48.53,"longitude":12.15,"validFrom":"2026-12-01","validUntil":null,
     "areas":{"plans":true,"documents":false,"info":true,"appointments":true,"photos":false,"upload":true,"messages":true},
     "nextAppointment":{"id":"01a00000-0000-7000-8000-000000000002","date":"2026-12-07","endDate":null,"startTime":"07:30:00","endTime":"16:00:00",
     "title":"Fliesen Bad EG","note":null},"newFiles":2,"unreadMessages":1,"endsInDays":3},
     "contacts":[{"role":"Bauleitung","name":"Anna Admin","phone":"0871 1","email":null}],
     "siteNotes":"Schlüssel beim Hausmeister","info":null,
     "appointments":[{"id":"01a00000-0000-7000-8000-000000000002","date":"2026-12-07","endDate":null,"startTime":"07:30:00","endTime":"16:00:00",
     "title":"Fliesen Bad EG","note":null}],
     "plans":[{"id":"01a00000-0000-7000-8000-000000000003","kind":"document","name":"Grundriss.pdf","contentType":"application/pdf","sizeBytes":1234,
     "caption":null,"folder":null,"createdAt":"2026-12-01T08:00:00.0000000+00:00","hasPreview":false,"own":false,"category":"plan","group":"Pläne","isNew":true}],
     "documents":[],"photos":[],"uploads":[],"lastVisitAt":"2026-11-30T08:00:00.0000000+00:00",
     "messages":[{"id":"01a00000-0000-7000-8000-000000000004","fromOffice":true,"authorName":"Anna Admin","text":"Danke",
     "createdAt":"2026-12-01T09:00:00.0000000+00:00","readAt":null}]}
    """

    @Test("liest eine Baustelle des Portals")
    func decodesDetail() throws {
        let detail = try JSONCoding.decoder.decode(PortalSiteDetail.self, from: Data(Self.detailJSON.utf8))
        #expect(detail.site.heading == "2026-014 EFH Muster")
        #expect(detail.site.address == "Hauptstraße 1, 84028 Landshut")
        #expect(detail.site.period == "ab 01.12.2026")
        #expect(detail.site.areas.upload)
        #expect(!detail.site.areas.photos)
        #expect(detail.plans.first?.name == "Grundriss.pdf")
        #expect(detail.messages.first?.fromOffice == true)
        #expect(detail.plans.first?.isNewSinceVisit == true)
        #expect(detail.plans.first?.isPDF == true)
        #expect(detail.lastVisitAt != nil)
        #expect(detail.site.badges.map(\.text) == ["2 neue Dateien", "1 neue Antwort", "Freigabe endet in 3 Tagen"])
        #expect(detail.messages.first?.status == "gesendet")
    }

    @Test("ältere Server ohne Kennzeichen")
    func olderServer() throws {
        let json = Self.detailJSON.replacingOccurrences(of: #","newFiles":2,"unreadMessages":1,"endsInDays":3"#, with: "")
        let detail = try JSONCoding.decoder.decode(PortalSiteDetail.self, from: Data(json.utf8))
        #expect(detail.site.badges.isEmpty)
    }

    @Test("Kennzeichen, Begrüßung, Gruppen, Agenda und Kalender wie im Web")
    func webTexts() throws {
        #expect(Portal.badges(newFiles: 1, unreadMessages: 0, endsInDays: 0).map(\.text) == ["1 neue Datei", "Freigabe endet heute"])
        #expect(Portal.badges(newFiles: 0, unreadMessages: 2, endsInDays: 1).map(\.text) == ["2 neue Antworten", "Freigabe endet morgen"])
        #expect(Portal.greeting("Paul Kachel", hour: 8) == "Guten Morgen, Paul Kachel")
        #expect(Portal.greeting("Paul Kachel", hour: 14) == "Guten Tag, Paul Kachel")
        #expect(Portal.greeting("Paul Kachel", hour: 20) == "Guten Abend, Paul Kachel")
        #expect(Portal.agendaDay("2026-12-02", today: "2026-12-02") == "Heute, 02.12.2026")
        #expect(Portal.agendaDay("2026-12-03", today: "2026-12-02") == "Morgen, 03.12.2026")
        #expect(Portal.agendaDay("2026-12-07", today: "2026-12-02") == "Mo. 07.12.2026")
        #expect(Portal.agendaDay("2027-01-01", today: "2026-12-31") == "Morgen, 01.01.2027")
        let a = PortalAppointment(id: UUID(), date: "2026-12-07", endDate: "2026-12-09", startTime: nil, endTime: nil, title: "x", note: nil)
        #expect(Portal.appointmentTime(a) == "ganztägig (bis 09.12.2026)")
        #expect(Portal.calendarPath() == "portal/appointments.ics")
        #expect(Portal.calendarPath(site: UUID(uuidString: "01A00000-0000-7000-8000-000000000001")!)
            == "portal/sites/01a00000-0000-7000-8000-000000000001/appointments.ics")

        let detail = try JSONCoding.decoder.decode(PortalSiteDetail.self, from: Data(Self.detailJSON.utf8))
        let groups = Portal.groupFiles(detail.allDocuments)
        #expect(groups.map(\.name) == ["Pläne"])
        #expect(Portal.matches(detail.plans[0], "grund"))
        #expect(Portal.matches(detail.plans[0], "PLÄNE"))
        #expect(!Portal.matches(detail.plans[0], "Dach"))
    }

    @Test("Zeitraum, Termine und Adresse wie im Web")
    func texts() {
        #expect(Portal.periodText(from: nil, until: nil) == "unbefristet")
        #expect(Portal.periodText(from: "2026-12-01", until: "2027-01-31") == "01.12.2026 bis 31.01.2027")
        #expect(Portal.periodText(from: nil, until: "2027-01-31") == "bis 31.01.2027")
        let single = PortalAppointment(id: UUID(), date: "2026-12-07", endDate: nil, startTime: "07:30:00", endTime: "16:00:00", title: "x", note: nil)
        #expect(single.text == "Mo. 07.12.2026, 07:30 bis 16:00 Uhr")
        let multi = PortalAppointment(id: UUID(), date: "2026-12-07", endDate: "2026-12-09", startTime: "07:30:00", endTime: nil, title: "x", note: nil)
        #expect(multi.text == "07.12.2026 bis 09.12.2026, ab 07:30 Uhr")
        #expect(multi.isUpcoming(today: "2026-12-09"))
        #expect(!multi.isUpcoming(today: "2026-12-10"))
        #expect(Portal.address(street: nil, postalCode: "84028", city: "Landshut") == "84028 Landshut")
        #expect(Portal.filePath(site: UUID(uuidString: "01A00000-0000-7000-8000-000000000001")!, file: UUID(uuidString: "01A00000-0000-7000-8000-000000000003")!)
            == "portal/sites/01a00000-0000-7000-8000-000000000001/files/01a00000-0000-7000-8000-000000000003/content")
    }

    @Test("Pushnachricht des Portals öffnet die Baustelle")
    func pushLink() {
        let id = UUID(uuidString: "01A00000-0000-7000-8000-000000000001")!
        #expect(NotificationRoute(link: "/portal/baustellen/01a00000-0000-7000-8000-000000000001", objectType: "portalSite", objectId: id) == .bauakte(id))
        #expect(NotificationRoute(link: "/portal") == .inbox)
    }

    @Test("Portalkonto aus der Anmeldung, ältere Server ohne Feld")
    func portalUser() throws {
        let old = try JSONCoding.decoder.decode(UserSummary.self, from: Data(#"{"id":"01a00000-0000-7000-8000-000000000001","displayName":"a","userName":"a","email":null}"#.utf8))
        #expect(!old.isPortal)
        let portal = try JSONCoding.decoder.decode(UserSummary.self, from: Data(
            #"{"id":"01a00000-0000-7000-8000-000000000001","displayName":"a","userName":"a","email":null,"isPortalUser":true}"#.utf8))
        #expect(portal.isPortal)
    }
}

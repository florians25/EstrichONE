import EstrichCore
import Foundation

/// Subunternehmerportal im Demomodus (nur für die Screenshots „portal“ und „portal-baustelle“): eine Firma, zwei freigegebene
/// Baustellen, Pläne, Termine und Rückmeldungen. Erfundene Beispieldaten.
enum DemoPortal {
    static let siteId = "0193a1b2-fe00-7000-8000-000000000001"
    static let secondSiteId = "0193a1b2-fe00-7000-8000-000000000002"

    private static func day(_ offset: Int) -> String {
        Portal.today(Date().addingTimeInterval(Double(offset) * 86_400))
    }

    static var profile: String {
        #"{"companyName":"Estrichbau Muster GmbH","subcontractorName":"Fliesen Beispiel GmbH","trade":"Fliesen","displayName":"Paul Kachel","#
            + #""map":{"tileUrl":"https://tile.openstreetmap.org/{z}/{x}/{y}.png","attribution":"OpenStreetMap","maxZoom":19},"hasLogo":false}"#
    }

    private static func appointment(_ id: String, offset: Int, title: String, note: String?) -> String {
        let noteJSON = note.map { "\"\($0)\"" } ?? "null"
        return #"{"id":"\#(id)","date":"\#(day(offset))","endDate":null,"startTime":"07:30:00","endTime":"16:00:00","title":"\#(title)","note":\#(noteJSON)}"#
    }

    private static func site(_ id: String, number: String, title: String, street: String, city: String, lat: Double, lon: Double,
                             next: String, newFiles: Int = 0, unread: Int = 0, endsInDays: Int? = nil) -> String {
        #"{"id":"\#(id)","number":"\#(number)","title":"\#(title)","street":"\#(street)","postalCode":"84028","city":"\#(city)","#
            + #""latitude":\#(lat),"longitude":\#(lon),"validFrom":"\#(day(-3))","validUntil":"\#(day(30))","#
            + #""areas":{"plans":true,"documents":true,"info":true,"appointments":true,"photos":false,"upload":true,"messages":true},"#
            + #""nextAppointment":\#(next),"newFiles":\#(newFiles),"unreadMessages":\#(unread),"endsInDays":\#(endsInDays.map(String.init) ?? "null")}"#
    }

    static var sites: String {
        "[" + site(siteId, number: "2026-014", title: "EFH Sonnenweg", street: "Sonnenweg 4", city: "Landshut", lat: 48.537, lon: 12.152,
                   next: appointment("0193a1b2-fe00-7000-8000-0000000000a1", offset: 2, title: "Fliesen Bad EG", note: nil), newFiles: 2, unread: 1)
            + "," + site(secondSiteId, number: "2026-019", title: "MFH Isarpark", street: "Am Isarpark 12", city: "Landshut", lat: 48.545, lon: 12.139,
                         next: appointment("0193a1b2-fe00-7000-8000-0000000000a2", offset: 9, title: "Fliesen Treppenhaus", note: nil), endsInDays: 5) + "]"
    }

    static var detail: String {
        let next = appointment("0193a1b2-fe00-7000-8000-0000000000a1", offset: 2, title: "Fliesen Bad EG", note: "Material liegt in der Garage.")
        let later = appointment("0193a1b2-fe00-7000-8000-0000000000a3", offset: 3, title: "Fugen und Silikon", note: nil)
        let now = APIDate.format(Date().addingTimeInterval(-3_600))
        let earlier = APIDate.format(Date().addingTimeInterval(-26 * 3_600))
        return #"{"site":\#(site(siteId, number: "2026-014", title: "EFH Sonnenweg", street: "Sonnenweg 4", city: "Landshut", lat: 48.537, lon: 12.152, next: next, newFiles: 2, unread: 1)),"#
            + #""contacts":[{"role":"Bauleitung","name":"Anna Admin","phone":"0871 5550","email":"bauleitung@example.org"},"#
            + #"{"role":"Ansprechpartner vor Ort","name":"Bauleiter GU","phone":"0871 5551","email":null}],"#
            + #""siteNotes":"Zufahrt über die Gartenstraße. Schlüssel beim Nachbarn Hausnummer 6. Strom im Keller.","#
            + #""info":"Fliesen Bad und WC im EG. Bitte vor Beginn die Belegreife abwarten.","#
            + #""appointments":[\#(next),\#(later)],"#
            + #""plans":[{"id":"0193a1b2-fe00-7000-8000-0000000000f1","kind":"document","name":"Grundriss EG.pdf","contentType":"application/pdf","#
            + #""sizeBytes":182000,"caption":null,"folder":"Pläne","createdAt":"\#(now)","hasPreview":false,"own":false,"category":"plan","group":"Pläne","isNew":true}],"#
            + #""documents":[{"id":"0193a1b2-fe00-7000-8000-0000000000f2","kind":"document","name":"Fliesenspiegel Bad.pdf","contentType":"application/pdf","#
            + #""sizeBytes":96000,"caption":null,"folder":null,"createdAt":"\#(now)","hasPreview":false,"own":false,"category":"other","group":"Fliesen","isNew":true}],"#
            + #""photos":[],"uploads":[{"id":"0193a1b2-fe00-7000-8000-0000000000f3","kind":"document","name":"Aufmaß Bad.pdf","contentType":"application/pdf","#
            + #""sizeBytes":54000,"caption":null,"folder":"Subunternehmer/Fliesen Beispiel GmbH","createdAt":"\#(now)","hasPreview":false,"own":true,"group":"Meine Uploads","isNew":false}],"#
            + #""messages":[{"id":"0193a1b2-fe00-7000-8000-0000000000e1","fromOffice":false,"authorName":"Paul Kachel","text":"Estrich ist belegreif, wir beginnen wie geplant.","createdAt":"\#(earlier)","readAt":"\#(now)"},"#
            + #"{"id":"0193a1b2-fe00-7000-8000-0000000000e2","fromOffice":true,"authorName":"Anna Admin","text":"Danke, Schlüssel liegt bereit.","createdAt":"\#(now)","readAt":null}],"lastVisitAt":"\#(earlier)"}"#
    }

    static var message: String {
        #"{"id":"\#(UUID().uuidString.lowercased())","fromOffice":false,"authorName":"Paul Kachel","text":"Gesendet","createdAt":"\#(APIDate.format(Date()))"}"#
    }

    static var uploaded: String {
        #"{"id":"\#(UUID().uuidString.lowercased())","kind":"photo","name":"Foto.jpg","contentType":"image/jpeg","sizeBytes":1000,"caption":null,"#
            + #""folder":null,"createdAt":"\#(APIDate.format(Date()))","hasPreview":false,"own":true}"#
    }
}

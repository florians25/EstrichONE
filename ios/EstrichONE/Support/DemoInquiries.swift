import EstrichCore
import Foundation

/// Anfragen im Demomodus: ansehen, antworten, Notiz und Status. Aufruf nur unter der Sperre des FakeServers.
final class DemoInquiries {
    private struct Item {
        let id: String
        let number: String
        let name: String
        let subject: String
        let street: String
        let postalCode: String
        let area: Double
        let notes: String
        let received: Date
        var status: String
        var waiting: Bool
        let answers: [(String, String)]
        let files: [[String: Any]]
        var entries: [[String: Any]]
    }

    static let waiting = "0193a1b2-de00-7000-8000-00000000e201"
    static let new = "0193a1b2-de00-7000-8000-00000000e202"

    private var items: [Item]

    init() {
        let now = Date()
        func ago(_ minutes: Double) -> Date { now.addingTimeInterval(-minutes * 60) }
        items = [
            Item(id: Self.waiting, number: "A-2026-0018", name: "Petra Lang", subject: "Heizestrich Neubau", street: "Birkenweg 4", postalCode: "84034", area: 142,
                 notes: "Wir bauen ein Einfamilienhaus und brauchen Estrich für Erd- und Obergeschoss. Die Fußbodenheizung wird im März verlegt.",
                 received: ago(60 * 26), status: "inProgress", waiting: true,
                 answers: [("Projektart", "Neubau"), ("Fußbodenheizung", "Ja"), ("Stockwerk", "Erdgeschoss und Obergeschoss")],
                 files: [["id": "0193a1b2-de00-7000-8000-00000000e2f1", "name": "Grundriss.pdf", "contentType": "application/pdf", "sizeBytes": 412_000]],
                 entries: [
                    Self.entry("received", at: ago(60 * 26)),
                    Self.entry("statusChanged", status: "inProgress", user: "Sabine Wagner", at: ago(60 * 5)),
                    Self.entry("note", text: "Preis erst nach der Besichtigung nennen.", user: "Sabine Wagner", at: ago(60 * 5 - 1)),
                    Self.entry("messageToCustomer", text: "Vielen Dank für Ihre Anfrage. Passt Ihnen ein Termin vor Ort am Dienstag um 10 Uhr?", user: "Sabine Wagner", at: ago(60 * 4)),
                    Self.entry("customerMessage", text: "Dienstag um 10 Uhr passt gut. Der Bauleiter ist auch da.", at: ago(25)),
                 ]),
            Item(id: Self.new, number: "A-2026-0019", name: "Markus Huber", subject: "Estrich Garage", street: "Am Anger 12", postalCode: "84028", area: 38.5,
                 notes: "Zementestrich für eine Doppelgarage mit Gefälle zum Tor.", received: ago(42), status: "open", waiting: false,
                 answers: [("Projektart", "Anbau")], files: [], entries: [Self.entry("received", at: ago(42))]),
        ]
    }

    /// `path` ohne `/api/v1/`, z. B. `calls`, `inquiries/{id}/messages`; `nil` = nicht gefunden.
    func handle(_ path: String, body: [String: Any], userName: String) -> Any? {
        let parts = path.split(separator: "/").map(String.init)
        if parts.count == 1 { return items.map(summary) }
        guard let index = items.firstIndex(where: { $0.id == parts[1].lowercased() }) else { return nil }
        let text = body["text"] as? String
        switch parts.count > 2 ? parts[2] : "" {
        case "messages":
            items[index].waiting = false
            items[index].entries.append(Self.entry("messageToCustomer", text: text, user: userName, at: .now))
        case "notes":
            items[index].entries.append(Self.entry("note", text: text, user: userName, at: .now))
        case "convert":
            items[index].status = "converted"
            items[index].entries.append(Self.entry("converted", user: userName, at: .now))
            return ["inquiry": summary(items[index]), "bauakteId": UUID().uuidString.lowercased(), "filesFailed": 0] as [String: Any]
        case "status":
            items[index].status = body["status"] as? String ?? items[index].status
            items[index].entries.append(Self.entry("statusChanged", status: items[index].status, user: userName, at: .now))
            return summary(items[index])
        default: break
        }
        let item = items[index]
        return ["inquiry": summary(item), "answers": item.answers.map { ["label": $0.0, "value": $0.1] }, "entries": item.entries, "files": item.files,
                "statusUrl": "https://estrichone.example/anfrage/demo", "canMail": true, "updateMails": "on"] as [String: Any]
    }

    private func summary(_ item: Item) -> [String: Any] {
        ["id": item.id, "number": item.number, "kind": "inquiry", "source": "website", "formName": "Website", "callerName": item.name,
         "callerPhone": "0871 555 0199", "callerEmail": "kunde@example.org", "subject": item.subject, "notes": item.notes, "inquiryStatus": item.status,
         "areaSquareMeters": item.area, "desiredStart": CalendarDay.string(Date.now.addingTimeInterval(42 * 86_400)), "siteStreet": item.street,
         "sitePostalCode": item.postalCode, "siteCity": "Landshut", "handledByName": "Sabine Wagner", "calledAt": Self.stamp(item.received),
         "awaitingReply": item.waiting]
    }

    private static func entry(_ kind: String, text: String? = nil, status: String? = nil, user: String? = nil, at: Date) -> [String: Any] {
        var result: [String: Any] = ["id": UUID().uuidString.lowercased(), "kind": kind, "at": stamp(at)]
        if let text { result["text"] = text }
        if let status { result["status"] = status }
        if let user { result["userName"] = user }
        return result
    }

    private static func stamp(_ date: Date) -> String { date.formatted(.iso8601) }
}

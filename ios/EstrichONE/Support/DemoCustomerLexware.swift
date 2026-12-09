import EstrichCore
import Foundation

/// Lexware Office am Kunden im Demomodus (wie DemoData.customerLexware auf Android): Familie Schneider ist verknüpft (eine
/// offene Abweichung bei der E-Mail-Adresse), Huber Bau ist verknüpft und abgeglichen, die Praxis Dr. Maier wurde wegen
/// eines ähnlichen Kontakts nicht automatisch angelegt; alle anderen Kunden bleiben nur in EstrichONE. Aktionen ändern nichts.
enum DemoCustomerLexware {
    private static let schneider = "0193a1b2-de00-7000-8000-0000000c0001"
    private static let huberBau = "0193a1b2-de00-7000-8000-0000000c0002"
    private static let maier = "0193a1b2-de00-7000-8000-0000000c0003"

    /// `lexware/customers/{id}`, `…/vouchers`, `…/vouchers/{lexwareId}/document` (nur Entwurf, sonst PDF), `…/sync/run`,
    /// `…/create/retry` und `…/link`.
    static func route(_ path: String) -> (Int, String) {
        let parts = path.split(separator: "/").map(String.init)
        guard parts.count >= 5 else { return problem(404, "NOT_FOUND", "Nicht gefunden") }
        let id = parts[4].lowercased()
        switch parts.count {
        case 5:
            return json(200, state(id))
        case 6 where parts[5] == "vouchers":
            return json(200, vouchers(id))
        case 6 where parts[5] == "link":
            return (204, "")
        case 7 where parts[5] == "sync" || parts[5] == "create":
            return json(200, state(id))
        case 8 where parts[7] == "document":
            return problem(409, "LEXWARE_NO_DOCUMENT", Lexware.draftHint)
        default:
            return problem(404, "NOT_FOUND", "Nicht gefunden")
        }
    }

    private static func state(_ id: String) -> [String: Any] {
        let now = Date()
        func link(_ lexwareId: String, _ name: String, _ number: String, _ origin: String, days: Double) -> [String: Any] {
            ["lexwareContactId": lexwareId, "name": name, "number": number, "url": "https://app.lexware.de/permalink/contacts/view/\(lexwareId)",
             "origin": origin, "linkedAt": APIDate.format(now.addingTimeInterval(-86_400 * days))]
        }
        switch id {
        case schneider:
            let deviation: [String: Any] = ["field": "email", "label": "E-Mail-Adresse", "estrichOne": "schneider@example.com",
                                            "lexware": "rechnung@schneider-landshut.example"]
            return ["contactId": id, "canEdit": true, "syncEnabled": true, "link": link("lx-kontakt-1", "Familie Schneider", "10088", "createdInLexware", days: 96),
                    "sync": ["state": "deviations", "syncedAt": APIDate.format(now.addingTimeInterval(-5400)), "deviations": [deviation]] as [String: Any]]
        case huberBau:
            return ["contactId": id, "canEdit": true, "syncEnabled": true, "link": link("lx-kontakt-2", "Huber Bau GmbH", "10042", "linked", days: 240),
                    "sync": ["state": "synced", "syncedAt": APIDate.format(now.addingTimeInterval(-3600)), "deviations": [Any]()] as [String: Any]]
        case maier:
            return ["contactId": id, "canEdit": true, "syncEnabled": true,
                    "creation": ["state": "duplicates", "at": APIDate.format(now.addingTimeInterval(-86_400))] as [String: Any]]
        default:
            return ["contactId": id, "canEdit": true, "syncEnabled": false]
        }
    }

    private static func vouchers(_ id: String) -> [String: Any] {
        func voucher(_ lexwareId: String, _ type: String, _ number: String?, _ date: String, _ due: String?, _ gross: Double, _ status: String,
                     bauakte: String?) -> [String: Any] {
            var item: [String: Any] = ["lexwareId": lexwareId, "type": type, "voucherDate": date, "grossAmount": gross, "currency": "EUR",
                                       "status": status, "url": "https://app.lexware.de/permalink/invoices/view/\(lexwareId)"]
            if let number { item["number"] = number }
            if let due { item["dueDate"] = due }
            if let bauakte {
                item["assignedBauakteId"] = DemoContent.efh
                item["assignedBauakte"] = bauakte
            }
            return item
        }
        let list: [[String: Any]]
        switch id {
        case schneider:
            list = [
                voucher("lx-k1-entwurf", "invoice", nil, "2026-11-26", nil, 14415.48, "draft", bauakte: "2026-041"),
                voucher("lx-k1-0903", "invoice", "RE2026-0903", "2026-10-06", "2026-10-20", 5176.5, "overdue", bauakte: "2026-041"),
                voucher("lx-k1-0871", "invoice", "RE2026-0871", "2026-09-18", "2026-10-02", 7378.0, "paid", bauakte: "2026-041"),
                voucher("lx-k1-0311", "quotation", "AG2026-0311", "2026-08-04", "2026-09-03", 25585.0, "accepted", bauakte: "2026-041"),
            ]
        case huberBau:
            list = [
                voucher("lx-k2-0915", "invoice", "RE2026-0915", "2026-10-14", "2026-11-13", 18240.0, "open", bauakte: nil),
                voucher("lx-k2-0402", "quotation", "AG2026-0402", "2026-11-20", "2026-12-20", 9870.0, "open", bauakte: nil),
            ]
        default:
            return ["linked": false, "vouchers": [Any]()]
        }
        return ["linked": true, "vouchers": list, "loadedAt": APIDate.format(Date())]
    }

    private static func json(_ status: Int, _ object: Any) -> (Int, String) {
        let data = (try? JSONSerialization.data(withJSONObject: object)) ?? Data("{}".utf8)
        return (status, String(decoding: data, as: UTF8.self))
    }

    private static func problem(_ status: Int, _ code: String, _ detail: String) -> (Int, String) {
        (status, #"{"status":\#(status),"title":"Fehler","detail":"\#(detail)","code":"\#(code)"}"#)
    }
}

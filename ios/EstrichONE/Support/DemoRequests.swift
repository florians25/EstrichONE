import EstrichCore
import UIKit

/// Materialanforderungen im Demomodus: Artikel (Materialstamm und Lexware Office), eine Anforderung am Einfamilienhaus mit
/// Positionen in verschiedenen Ständen, neue Anforderungen aus der App (`materialRequest.create`) und die Materialliste als PDF.
final class DemoRequests {
    private static func id(_ number: Int) -> String { String(format: "0193a1b2-de00-7000-8000-0000000d%04d", number) }

    private var requests: [[String: Any]]

    init() {
        let calendar = Calendar.current
        let day = CalendarDay.string(calendar.date(byAdding: .day, value: 2, to: Date()) ?? Date())
        requests = [[
            "id": Self.id(101), "bauakteId": DemoContent.efh, "bauakteNumber": "2026-014", "bauakteTitle": "Einfamilienhaus Schneider",
            "requestedByUserId": DemoContent.userId, "requestedByName": "Max Huber", "requestedAt": APIDate.format(Date().addingTimeInterval(-86_400)),
            "neededBy": day, "notes": "Für den Heizestrich im EG", "source": "ios", "canEdit": false, "version": 2,
            "lines": [
                Self.line(201, 1, "Zementestrich CT-C25-F4 Sackware 40 kg", "ZE-2540", 60, "Sack", "ordered", "Bestellt", order: "B-2026-0012", delivery: day),
                Self.line(202, 2, "Randdämmstreifen 10 mm", "RD-10", 8, "Rolle", "fromStock", "Aus Lager bereitgestellt", note: "Regal 4"),
                Self.line(203, 3, "PE-Folie 0,2 mm", "PE-02", 2, "Rolle", "requested", "Angefordert"),
            ],
        ]]
    }

    private static func line(_ n: Int, _ position: Int, _ description: String, _ number: String?, _ quantity: Double, _ unit: String, _ status: String,
                             _ statusText: String, order: String? = nil, delivery: String? = nil, note: String? = nil) -> [String: Any] {
        ["id": id(n), "position": position, "catalogItemId": NSNull(), "materialId": NSNull(), "articleNumber": number ?? NSNull(), "description": description,
         "quantity": quantity, "unit": unit, "notes": NSNull(), "status": status, "statusText": statusText, "source": "lexware",
         "orderId": order == nil ? NSNull() : id(401), "orderNumber": order ?? NSNull(), "orderStatus": order == nil ? NSNull() : "ordered",
         "deliveryDate": delivery ?? NSNull(), "decisionNote": note ?? NSNull(), "supplierName": order == nil ? NSNull() : "Baustoffhandel Isartal KG"]
    }

    /// `GET material-orders/catalog` (in der App nur die Artikel).
    func catalog() -> [String: Any] {
        func article(_ n: Int, _ source: String, _ name: String, _ number: String, _ unit: String, _ supplier: String?) -> [String: Any] {
            ["id": Self.id(300 + n), "source": source, "name": name, "articleNumber": number, "description": NSNull(), "unit": unit, "price": NSNull(),
             "supplierId": NSNull(), "supplierName": supplier ?? NSNull()]
        }
        return [
            "source": "both", "allowFreeLines": true, "lexwareOnlyRequested": false, "mailConfigured": true, "canManage": false, "shippingMethods": [] as [Any],
            "suppliers": [] as [Any], "warehouse": ["name": "Lager", "street": "Industriestraße 4", "postalCode": "84030", "city": "Ergolding"],
            "articles": [
                article(1, "lexware", "Zementestrich CT-C25-F4 Sackware 40 kg", "ZE-2540", "Sack", "Baustoffhandel Isartal KG"),
                article(2, "lexware", "Randdämmstreifen 10 mm", "RD-10", "Rolle", "Baustoffhandel Isartal KG"),
                article(3, "lexware", "PE-Folie 0,2 mm", "PE-02", "Rolle", nil),
                article(4, "material", "EPS 035 DEO 40 mm", "EPS-40", "m²", "Dämmstoffe Süd GmbH"),
                article(5, "material", "Fließestrich CA-C30-F6 lose", "FE-30", "t", "Baustoffhandel Isartal KG"),
            ],
        ]
    }

    /// Anforderungen der Bauakte; die Beispielanforderung erscheint in jeder Bauakte (Bildschirmfotos zeigen die erste laufende).
    func list(bauakteId: String?) -> [[String: Any]] {
        let own = requests.filter { ($0["bauakteId"] as? String)?.lowercased() == bauakteId?.lowercased() && $0["id"] as? String != Self.id(101) }
        guard let bauakteId, var seed = requests.first(where: { $0["id"] as? String == Self.id(101) }) else { return own }
        seed["bauakteId"] = bauakteId.lowercased()
        return own + [seed]
    }

    /// Neue Anforderung aus der App (Outbox); Stand wie beim Server.
    func add(id: String, payload: [String: Any]) -> [String: Any] {
        let lines = (payload["lines"] as? [[String: Any]] ?? []).enumerated().map { index, line -> [String: Any] in
            var copy = Self.line(900 + index, index + 1, line["description"] as? String ?? "", line["articleNumber"] as? String, line["quantity"] as? Double ?? 0,
                                 line["unit"] as? String ?? "Stk", "requested", "Angefordert")
            copy["id"] = line["id"] ?? copy["id"]
            copy["notes"] = line["notes"] ?? NSNull()
            return copy
        }
        let request: [String: Any] = [
            "id": id.lowercased(), "bauakteId": (payload["bauakteId"] as? String ?? DemoContent.efh).lowercased(), "bauakteNumber": NSNull(), "bauakteTitle": NSNull(),
            "requestedByUserId": DemoContent.userId, "requestedByName": "Max Huber", "requestedAt": APIDate.format(Date()), "neededBy": payload["neededBy"] ?? NSNull(),
            "notes": payload["notes"] ?? NSNull(), "source": "ios", "canEdit": true, "version": 1, "lines": lines,
        ]
        requests.insert(request, at: 0)
        return request
    }

    /// Materialliste im Briefstil (Logo rechts oben, Informationsblock, Positionstabelle mit Stand und Quelle).
    func pdf(bauakteId: String) -> Data {
        let lines = list(bauakteId: bauakteId).flatMap { $0["lines"] as? [[String: Any]] ?? [] }
        let page = CGRect(x: 0, y: 0, width: 595, height: 842)
        let mm: CGFloat = 595 / 210
        return UIGraphicsPDFRenderer(bounds: page).pdfData { context in
            context.beginPage()
            func text(_ value: String, _ x: CGFloat, _ y: CGFloat, size: CGFloat = 9.5, bold: Bool = false, color: UIColor = .black, width: CGFloat = 300) {
                let font = bold ? UIFont.boldSystemFont(ofSize: size) : UIFont.systemFont(ofSize: size)
                (value as NSString).draw(in: CGRect(x: x * mm, y: y * mm, width: width, height: 200), withAttributes: [.font: font, .foregroundColor: color])
            }
            let navy = UIColor(red: 0.12, green: 0.31, blue: 0.47, alpha: 1)
            text("Estrichbau Huber GmbH", 140, 12, size: 15, bold: true, color: navy, width: 160)
            text("Materialliste", 125, 31, size: 15, bold: true)
            navy.setFill()
            UIRectFill(CGRect(x: 125 * mm, y: 38.5 * mm, width: 65 * mm, height: 1))
            text("Estrichbau Huber GmbH, Gewerbering 8, 84028 Landshut", 20, 45, size: 7, color: .darkGray)
            text("Bauvorhaben\n2026-014 Einfamilienhaus Schneider\nAhornweg 3\n84028 Landshut", 20, 52, size: 10)
            text("Stand", 125, 43, size: 7, bold: true, color: .darkGray)
            text(Date().formatted(date: .numeric, time: .omitted), 125, 46.2)
            text("Positionen", 125, 51, size: 7, bold: true, color: .darkGray)
            text("\(lines.count)", 125, 54.2)
            text("Materialliste Bauvorhaben 2026-014 Einfamilienhaus Schneider", 25, 100, size: 11.5, bold: true, width: 470)
            UIColor.black.setFill()
            UIRectFill(CGRect(x: 25 * mm, y: 112 * mm, width: 165 * mm, height: 0.8))
            text("Pos.   Bezeichnung                                          Menge   Einheit   Stand", 25, 113.5, size: 8, bold: true, width: 470)
            UIRectFill(CGRect(x: 25 * mm, y: 119 * mm, width: 165 * mm, height: 0.8))
            for (index, line) in lines.enumerated() {
                let y = 121 + CGFloat(index) * 7
                text("\(index + 1)", 26, y, size: 9)
                text(line["description"] as? String ?? "", 35, y, size: 9, bold: true, width: 220)
                text(MaterialRequestDraft.text(line["quantity"] as? Double ?? 0), 118, y, size: 9)
                text(line["unit"] as? String ?? "", 134, y, size: 9)
                text(line["statusText"] as? String ?? "", 150, y, size: 9, width: 120)
            }
            text("Estrichbau Huber GmbH, Gewerbering 8, 84028 Landshut, Telefon 0871 123 45", 25, 280, size: 7, color: .darkGray, width: 470)
        }
    }
}

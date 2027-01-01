import EstrichCore
import Foundation

/// Digitales Aufmaß im Demomodus: anlegen, erfassen, rechnen. Aufruf nur unter der Sperre des FakeServers.
final class DemoTakeOffs {
    static let first = "0193a1b2-de00-7000-8000-00000000f101"

    private var items: [[String: Any]]

    init() {
        let day = CalendarDay.string(.now)
        items = [[
            "id": Self.first, "bauakteId": DemoContent.efh, "number": 1, "title": "Aufmaß Erdgeschoss", "measuredOn": day, "basis": "site", "status": "draft",
            "note": NSNull(), "version": 1, "areas": [
                Self.area(1, "EG", "Wohnen und Essen", [Self.line("area", "7,40 * 5,20"), Self.line("opening", "0,90 * 0,80", "Schacht"),
                                                        Self.line("edgeStrip", "2 * (7,40 + 5,20)"), Self.line("movementJoint", "5,20", "Tür zum Flur"),
                                                        Self.line("measuringPoint", "2")], points: [64, 66, 65]),
                Self.area(2, "EG", "Küche", [Self.line("area", "4,20 * 3,38"), Self.line("edgeStrip", "2 * (4,20 + 3,38)"), Self.line("measuringPoint", "1")]),
                Self.area(3, "EG", "Bad", [Self.line("area", "3,10 * 2,45"), Self.line("opening", "0,25 * 0,30", "Abfluss"), Self.line("edgeStrip", "2 * (3,10 + 2,45)")]),
                Self.area(4, "EG", "Flur", [Self.line("area", "5,60 * 1,55"), Self.line("edgeStrip", "2 * (5,60 + 1,55)")]),
            ],
        ]]
    }

    private static func line(_ kind: String, _ expression: String, _ text: String? = nil) -> [String: Any] {
        ["kind": kind, "text": text ?? NSNull(), "count": 1, "expression": expression, "target": NSNull(), "perimeter": NSNull()]
    }

    private static func area(_ number: Int, _ floor: String, _ name: String, _ lines: [[String: Any]], points: [Int] = []) -> [String: Any] {
        ["id": "0193a1b2-de00-7000-8000-00000000f20\(number)", "roomId": NSNull(), "floor": floor, "name": name, "screedType": "Zementestrich CT",
         "thicknessMillimeters": 65, "heated": true, "thicknessPoints": points, "lines": lines, "note": NSNull()]
    }

    /// `path` ohne `/api/v1/`; `nil` = nicht gefunden.
    func handle(_ path: String, method: String, body: [String: Any]) -> (Int, Any)? {
        let parts = path.split(separator: "/").map(String.init)
        if parts.first == "bauakten", parts.count == 3 {
            let bauakte = parts[1].lowercased()
            let own = items.filter { $0["bauakteId"] as? String == bauakte }
            guard method == "POST" else { return (200, own.map(summary)) }
            let item: [String: Any] = [
                "id": (body["id"] as? String ?? UUID.v7().uuidString).lowercased(), "bauakteId": bauakte, "number": own.count + 1,
                "title": body["title"] as? String ?? "Aufmaß \(own.count + 1)", "measuredOn": CalendarDay.string(.now), "basis": body["basis"] ?? "site",
                "status": "draft", "note": NSNull(), "version": 1, "areas": [] as [Any],
            ]
            items.append(item)
            return (201, full(item))
        }
        guard parts.count > 1, let index = items.firstIndex(where: { $0["id"] as? String == parts[1].lowercased() }) else { return nil }
        switch (method, parts.count > 2 ? parts[2] : "") {
        case ("DELETE", _):
            items.remove(at: index)
            return (200, [String: Any]())
        case ("PUT", _):
            for key in ["title", "measuredOn", "basis", "areas"] { if let value = body[key] { items[index][key] = value } }
            items[index]["note"] = body["note"] ?? NSNull()
            items[index]["version"] = (items[index]["version"] as? Int ?? 1) + 1
        case (_, "finalize"): items[index]["status"] = "final"
        case (_, "reopen"): items[index]["status"] = "draft"
        default: break
        }
        return (200, full(items[index]))
    }

    private func summary(_ item: [String: Any]) -> [String: Any] {
        let result = Self.calculate(item)
        var data = item.filter { ["id", "number", "title", "measuredOn", "status", "version"].contains($0.key) }
        data["net"] = result["net"]
        data["volume"] = result["volume"]
        data["areaCount"] = (item["areas"] as? [Any])?.count ?? 0
        return data
    }

    private func full(_ item: [String: Any]) -> [String: Any] {
        var data = item
        data["rules"] = ["normId": NSNull(), "standard": "ATV DIN 18353", "edition": "2023-09", "openingLimit": 0.1, "interruptionLimit": 1.0] as [String: Any]
        data["result"] = Self.calculate(item)
        return data
    }

    // MARK: Rechnen (vereinfacht wie der Server)

    private static func round(_ value: Double) -> Double { (value * 100).rounded() / 100 }

    private static func calculate(_ item: [String: Any]) -> [String: Any] {
        var areas: [[String: Any]] = []
        var totals: [(String, Double)] = []
        var net = 0.0, volume = 0.0, deducted = 0.0, overmeasured = 0.0, working = 0.0, problems = false
        for area in item["areas"] as? [[String: Any]] ?? [] {
            var lines: [[String: Any]] = []
            var gross = 0.0, minus = 0.0
            for line in area["lines"] as? [[String: Any]] ?? [] {
                let kind = line["kind"] as? String ?? "area"
                let count = (line["count"] as? NSNumber)?.doubleValue ?? 1
                let expression = line["expression"] as? String ?? ""
                guard let one = Formula.value(expression) else {
                    problems = true
                    lines.append(["problem": "Der Rechenansatz ist nicht lesbar."])
                    continue
                }
                let quantity = one * count
                var result: [String: Any] = ["quantity": round(quantity)]
                switch kind {
                case "area": gross += quantity
                case "opening" where one <= 0.1:
                    result["deducted"] = false
                    overmeasured += quantity
                case "opening":
                    result["deducted"] = true
                    minus += quantity
                    let sides = expression.split(separator: "*").compactMap { Formula.value(String($0)) }
                    if let around = Formula.value(line["perimeter"] as? String ?? "") ?? (sides.count == 2 ? 2 * (sides[0] + sides[1]) : nil) {
                        result["workingLength"] = round(around * count)
                        working += around * count
                    } else {
                        problems = true
                        result["problem"] = "Bitte den Umfang der Aussparung angeben (Anarbeiten)."
                    }
                case "interruption": result["deducted"] = one > 1
                default:
                    if let known = totals.firstIndex(where: { $0.0 == kind }) { totals[known].1 += quantity } else { totals.append((kind, quantity)) }
                }
                lines.append(result)
            }
            let points = area["thicknessPoints"] as? [Int] ?? []
            let average = points.isEmpty ? (area["thicknessMillimeters"] as? Int).map(Double.init) : Double(points.reduce(0, +)) / Double(points.count)
            let areaNet = round(gross - minus)
            let areaVolume = round(areaNet * (average ?? 0) / 1000)
            areas.append(["id": area["id"] ?? "", "lines": lines, "gross": round(gross), "deduction": round(minus), "net": areaNet,
                          "averageThickness": average ?? NSNull(), "volume": areaVolume])
            net += areaNet
            volume += areaVolume
            deducted += minus
        }
        return ["areas": areas, "deduction": round(deducted), "overmeasured": round(overmeasured), "net": round(net), "volume": round(volume),
                "workingLength": round(working), "totals": totals.map { ["kind": $0.0, "quantity": round($0.1)] as [String: Any] }, "hasProblems": problems]
    }
}

/// Rechenansatz wie „2 * (7,40 + 5,20)“.
private struct Formula {
    private var rest: Substring

    static func value(_ text: String) -> Double? {
        let clean = text.replacingOccurrences(of: ",", with: ".").replacingOccurrences(of: "x", with: "*").replacingOccurrences(of: "×", with: "*")
            .replacingOccurrences(of: ":", with: "/").filter { !$0.isWhitespace }
        guard !clean.isEmpty else { return nil }
        var formula = Formula(rest: clean[...])
        guard let value = formula.sum(), formula.rest.isEmpty, value.isFinite else { return nil }
        return value
    }

    private mutating func sum() -> Double? {
        guard var value = product() else { return nil }
        while let sign = rest.first, sign == "+" || sign == "-" {
            rest.removeFirst()
            guard let next = product() else { return nil }
            value += sign == "+" ? next : -next
        }
        return value
    }

    private mutating func product() -> Double? {
        guard var value = factor() else { return nil }
        while let sign = rest.first, sign == "*" || sign == "/" {
            rest.removeFirst()
            guard let next = factor() else { return nil }
            value = sign == "*" ? value * next : value / next
        }
        return value
    }

    private mutating func factor() -> Double? {
        if rest.first == "(" {
            rest.removeFirst()
            guard let value = sum(), rest.first == ")" else { return nil }
            rest.removeFirst()
            return value
        }
        let number = rest.prefix { $0.isNumber || $0 == "." }
        rest = rest.dropFirst(number.count)
        return Double(number)
    }
}

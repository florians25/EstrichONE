import EstrichCore
import Foundation
import UIKit

/// Server im App-Prozess – ohne Netzwerk: für UI-Tests und für den Demomodus (App-Prüfung durch Apple, Ausprobieren).
/// Beantwortet die Endpunkte wie der echte Server; alles bleibt im Arbeitsspeicher, nichts verlässt das Gerät.
/// Der echte Server wird in der CI separat gegen EstrichCore getestet (ios/scripts/test-core-against-server.sh).
final class FakeServer: HTTPTransport, @unchecked Sendable {
    static let defaultServerInfo = """
    {"product":"EstrichONE","serverName":"Estrichbau Beispiel GmbH","serverVersion":"0.2.0","apiVersions":["v1"],
     "minClientVersion":"0.1.0","authMethods":["local"],"instanceEpoch":"0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b","setupRequired":false}
    """

    private let serverInfoStatus: Int
    private let serverInfoBody: String
    private let password: String
    private let newDeviceStatus: String
    private let lock = NSLock()
    private var deviceKind = "personal"
    private var deviceName = "iPhone"
    /// Status des registrierten Geräts, wie ihn der echte Server bei /devices/me meldet.
    private var deviceStatus = "active"
    private var counter = 0
    /// Angekündigte Dateien: Größe und empfangene Bytes.
    private var files: [String: (size: Int, received: Int)] = [:]
    /// Im Demomodus hochgeladene Inhalte (Anhänge im Helpdesk), damit die App sie wieder anzeigen kann.
    private var uploaded: [String: Data] = [:]
    /// Zuletzt gemeldeter Stand je Datensatz, damit Änderungen (`*.update`) zusammengeführt zurückkommen.
    private var entities: [String: [String: Any]] = [:]
    private var currentUserId = "0193a1b2-0000-7000-8000-00000000aaaa"

    /// Beispieldaten im Demomodus (`nil` in UI-Tests).
    private let demo: DemoContent?
    /// Typ der Beispieldatensätze (für den ersten Abgleich).
    private var demoTypes: [String: String] = [:]
    /// Planung im Demomodus (Wer fährt wohin, Schnelldisposition).
    private lazy var planning = DemoPlanning()
    /// Meldungen im Demomodus (Helpdesk).
    private lazy var helpdesk = DemoHelpdesk(userId: currentUserId)
    /// Anfragen im Demomodus.
    private lazy var inquiries = DemoInquiries()
    private lazy var takeOffs = DemoTakeOffs()
    /// Postfach im Demomodus (Benachrichtigungen).
    private lazy var notifications = DemoNotifications()
    /// Chat im Demomodus.
    private lazy var chat = DemoChat(userId: currentUserId)
    /// Urlaub und Abwesenheiten im Demomodus.
    private lazy var absences = DemoAbsences(userId: currentUserId)
    /// Tankbelege im Demomodus.
    private lazy var fuel = DemoFuel()
    /// Materialanforderungen im Demomodus.
    private lazy var requests = DemoRequests()
    /// Stundenzettel im Demomodus.
    private lazy var timesheets = DemoTimesheets()
    /// Kalender im Demomodus.
    private lazy var calendarDemo = DemoCalendar(userId: currentUserId)

    init(serverInfoStatus: Int, serverInfoBody: String, password: String, newDeviceStatus: String, demo: DemoContent? = nil) {
        self.serverInfoStatus = serverInfoStatus
        self.serverInfoBody = serverInfoBody
        self.password = password
        self.newDeviceStatus = newDeviceStatus
        self.demo = demo
        for change in demo?.changes() ?? [] {
            guard let id = (change["id"] as? String)?.lowercased(), let type = change["entityType"] as? String,
                  let data = change["data"] as? [String: Any] else { continue }
            entities[id] = data
            demoTypes[id] = type
        }
    }

    func send(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
        try await Task.sleep(for: .milliseconds(150))
        let path = request.url?.path() ?? ""
        if demo != nil, let interrupted = try demoDisruption(path, request: request) { return interrupted }
        let body = request.httpBody.flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: Any] } ?? [:]
        if let demo, path.hasPrefix("/api/v1/chat/") {
            // Chat im Demomodus: alle Endpunkte (docs/chat.md), Inhalte der Anhänge roh.
            let query = request.url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false) }?.queryItems ?? []
            let method = request.httpMethod ?? "GET"
            let (status, object, raw) = lock.withLock {
                chat.handle(method: method, path: String(path.dropFirst("/api/v1/chat/".count)), query: query, body: body, raw: request.httpBody, demo: demo)
            }
            let response = HTTPURLResponse(url: request.url!, statusCode: status, httpVersion: "HTTP/1.1", headerFields: nil)!
            if let raw { return (raw, response) }
            let data = object.flatMap { try? JSONSerialization.data(withJSONObject: $0) } ?? Data()
            return (data, response)
        }
        if demo != nil, let archived = try await demoArchive(path, request: request) { return archived }
        if let raw = demoFile(path, method: request.httpMethod ?? "GET") {
            let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: "HTTP/1.1", headerFields: nil)!
            return (raw, response)
        }
        if demo != nil, request.httpMethod == "PUT", path.hasPrefix("/api/v1/files/"), path.hasSuffix("/content"), let content = request.httpBody {
            let id = String(path.split(separator: "/")[3]).lowercased()
            lock.withLock { uploaded[id] = content }
        }
        if demo != nil, path == "/api/v1/timesheets" || path.hasPrefix("/api/v1/timesheets/") {
            let query = request.url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false) }?.queryItems ?? []
            let method = request.httpMethod ?? "GET"
            let (status, data) = lock.withLock {
                timesheets.handle(method: method, path: String(path.dropFirst("/api/v1/timesheets".count)), query: query, body: request.httpBody)
            }
            let headers = status >= 400 ? ["Content-Type": "application/problem+json"] : ["Content-Type": "application/json"]
            return (data, HTTPURLResponse(url: request.url!, statusCode: status, httpVersion: "HTTP/1.1", headerFields: headers)!)
        }
        if demo != nil, path.hasPrefix("/api/v1/material-") {
            return demoRequests(path, request: request)
        }
        if demo != nil, path == "/api/v1/tickets", (request.httpMethod ?? "GET") == "GET" {
            // Ansichten der Bearbeitung (filter=…).
            let filter = request.url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false) }?.queryItems?.first { $0.name == "filter" }?.value
            let list = lock.withLock { helpdesk.list(filter: filter) }
            let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: "HTTP/1.1", headerFields: nil)!
            return ((try? JSONSerialization.data(withJSONObject: list)) ?? Data("[]".utf8), response)
        }
        if demo != nil, path == "/api/v1/calendar/search" {
            // Terminsuche: Titel und Ort enthalten den Suchbegriff.
            let q = request.url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false) }?.queryItems?.first { $0.name == "q" }?.value ?? ""
            let list = lock.withLock { calendarDemo.search(q) }
            let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: "HTTP/1.1", headerFields: nil)!
            return ((try? JSONSerialization.data(withJSONObject: list)) ?? Data("[]".utf8), response)
        }
        if demo != nil, path == "/api/v1/planning/today" {
            // Tagesbesetzung (Planung): Tag aus der Abfrage, sonst heute.
            let day = request.url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false) }?.queryItems?.first { $0.name == "day" }?.value
            let object = lock.withLock { planning.today(day.flatMap { CalendarDay.date($0) == nil ? nil : $0 } ?? CalendarDay.string(.now)) }
            let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: "HTTP/1.1", headerFields: nil)!
            return ((try? JSONSerialization.data(withJSONObject: object)) ?? Data("{}".utf8), response)
        }
        let cursor = request.url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false) }?
            .queryItems?.first { $0.name == "cursor" }?.value
        let (status, json) = lock.withLock {
            path.hasPrefix("/api/v1/files/") ? routeFile(path, method: request.httpMethod ?? "GET", bytes: request.httpBody?.count ?? 0)
                                             : route(path, method: request.httpMethod ?? "GET", body: body, cursor: cursor)
        }
        let response = HTTPURLResponse(url: request.url!, statusCode: status, httpVersion: "HTTP/1.1", headerFields: nil)!
        return (Data(json.utf8), response)
    }

    /// Vorgeführte Störungen (Menü „Demo“): Server nicht erreichbar bzw. Wartung (503 `MAINTENANCE`, wie MaintenanceGate).
    private func demoDisruption(_ path: String, request: URLRequest) throws -> (Data, HTTPURLResponse)? {
        let switches = DemoSwitches.shared
        if switches.outage { throw URLError(.cannotConnectToHost) }
        guard switches.maintenance else { return nil }
        let open = ["/api/v1/system/notices", "/api/v1/server-info", "/api/v1/auth"]
        guard !open.contains(where: { path.hasPrefix($0) }) else { return nil }
        let body = #"{"status":503,"title":"Wartungsarbeiten","detail":"Update auf Version 0.2. EstrichONE ist in Kürze wieder verfügbar.","code":"MAINTENANCE","endsAt":"\#(APIDate.format(switches.maintenanceEndsAt))"}"#
        let response = HTTPURLResponse(url: request.url!, statusCode: 503, httpVersion: "HTTP/1.1", headerFields: ["Content-Type": "application/problem+json"])!
        return (Data(body.utf8), response)
    }

    /// Archivierte Dateien im Demomodus: Vorschaustufen sofort, das Original nach kurzer Wartezeit „vom Archivserver“.
    /// Ist der Archivserver laut Menü „Demo“ ausgefallen, antwortet der Server wie in Betrieb mit 503 `ARCHIVE_UNAVAILABLE`.
    private func demoArchive(_ path: String, request: URLRequest) async throws -> (Data, HTTPURLResponse)? {
        guard let demo, (request.httpMethod ?? "GET") == "GET" else { return nil }
        let parts = path.split(separator: "/")
        guard parts.count >= 5, parts[2] == "files", parts.last == "content", demo.archivedFileIds.contains(String(parts[3]).lowercased()) else { return nil }
        let query = request.url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false) }?.queryItems ?? []
        guard !query.contains(where: { $0.name == "variant" }) else { return nil }
        let switches = DemoSwitches.shared
        try await Task.sleep(for: switches.archiveDelay)
        guard switches.archiveDown else { return nil }
        let body = #"{"status":503,"title":"Archiv nicht erreichbar","detail":"Die Datei liegt im Archiv. Der Archivserver ist gerade nicht erreichbar. Es gehen keine Daten verloren. Bitte versuchen Sie es später erneut.","code":"ARCHIVE_UNAVAILABLE"}"#
        let response = HTTPURLResponse(url: request.url!, statusCode: 503, httpVersion: "HTTP/1.1", headerFields: ["Content-Type": "application/problem+json"])!
        return (Data(body.utf8), response)
    }

    /// Inhalte der Beispieldateien und das Bauakte-PDF im Demomodus.
    private func demoFile(_ path: String, method: String) -> Data? {
        guard let demo, method == "GET" else { return nil }
        if path.hasPrefix("/api/v1/bauakten/"), path.hasSuffix("/report.pdf") { return demo.pdf }
        // Stundenzettel als PDF: Beispiel-PDF.
        if path.hasPrefix("/api/v1/timesheets/"), path.hasSuffix("/pdf") { return demo.pdf }
        // Beleg-PDF aus Lexware Office im Demomodus; für den Entwurf gibt es keines (Meldung in demoLexware).
        if path.hasPrefix("/api/v1/bauakten/"), path.contains("/lexware/vouchers/"), path.hasSuffix("/document"), !path.contains("-entwurf/") {
            return demo.pdf
        }
        if path.hasPrefix("/api/v1/lexware/customers/"), path.hasSuffix("/document"), !path.contains("-entwurf/") {
            return demo.pdf
        }
        // Subunternehmerportal (Screenshots): alle Dateien als Beispiel-PDF.
        if path.hasPrefix("/api/v1/portal/sites/"), path.hasSuffix("/content") { return demo.pdf }
        // Aufmaßblatt.
        if path.hasPrefix("/api/v1/measurements/"), path.hasSuffix("/sheet.pdf") { return demo.pdf }
        // Anhang der Beispielanfrage.
        if path == "/api/v1/files/0193a1b2-de00-7000-8000-00000000e2f1/content" { return demo.pdf }
        let parts = path.split(separator: "/")
        guard parts.count >= 5, parts[2] == "files", parts.last == "content" else { return nil }
        let id = String(parts[3]).lowercased()
        return demo.content(of: id) ?? lock.withLock { uploaded[id] }
    }

    private func route(_ path: String, method: String, body: [String: Any], cursor: String?) -> (Int, String) {
        counter += 1
        if demo != nil, let lexware = demoLexware(path, body: body) { return lexware }
        switch path {
        case "/api/v1/portal/me" where demo != nil:
            return (200, DemoPortal.profile)
        case "/api/v1/portal/sites" where demo != nil:
            return (200, DemoPortal.sites)
        case let portalPath where demo != nil && portalPath.hasPrefix("/api/v1/portal/sites/") && portalPath.hasSuffix("/messages"):
            return (201, DemoPortal.message)
        case let portalPath where demo != nil && portalPath.hasPrefix("/api/v1/portal/sites/") && portalPath.hasSuffix("/files"):
            return (201, DemoPortal.uploaded)
        case let portalPath where demo != nil && portalPath.hasPrefix("/api/v1/portal/sites/"):
            return (200, DemoPortal.detail)
        case "/api/v1/server-info":
            return (serverInfoStatus, serverInfoBody)
        case "/api/v1/auth/login":
            guard body["password"] as? String == password else {
                return problem(401, "INVALID_CREDENTIALS", "Anmeldename oder Passwort ist nicht korrekt.")
            }
            let login = (body["login"] as? String ?? "").lowercased()
            // Konto mit Zwei-Faktor-Anmeldung (Demo und UI-Tests): Code 246810 oder Wiederherstellungscode abcde-23456.
            if login.contains("berger") {
                let code = (body["twoFactorCode"] as? String ?? "").replacingOccurrences(of: "-", with: "").lowercased()
                if code.isEmpty {
                    return problem(401, "TWO_FACTOR_REQUIRED", "Bitte den 6-stelligen Code aus der Authenticator-App oder einen Wiederherstellungscode eingeben.")
                }
                guard code == "246810" || code == "abcde23456" else {
                    return problem(401, "TWO_FACTOR_INVALID", "Der Bestätigungscode ist falsch oder abgelaufen. Bitte den aktuellen Code aus der App eingeben.")
                }
                currentUserId = "0193a1b2-0000-7000-8000-00000000cccc"
                return (200, tokens(userId: currentUserId, name: "Sabine Berger", userName: login))
            }
            let name = login.contains("lukas") ? "Lukas Brandl" : "Max Huber"
            let id = login.contains("lukas") ? "0193a1b2-0000-7000-8000-00000000bbbb" : "0193a1b2-0000-7000-8000-00000000aaaa"
            currentUserId = id
            return (200, tokens(userId: id, name: name, userName: login))
        case "/api/v1/auth/refresh":
            return (200, """
            {"accessToken":"eo1_\(counter)","accessTokenExpiresAt":"\(APIDate.format(Date().addingTimeInterval(600)))",
             "refreshToken":"eor1_\(counter)","refreshTokenExpiresAt":"\(APIDate.format(Date().addingTimeInterval(86400)))"}
            """)
        case "/api/v1/auth/logout":
            return (204, "")
        case "/api/v1/devices/register":
            if let code = body["enrollmentCode"] as? String {
                guard code == "K7QX-M2PA" else {
                    return problem(422, "ENROLLMENT_CODE_INVALID", "Der Einrichtungscode ist abgelaufen oder wurde bereits verwendet.")
                }
                deviceKind = "pool"
                deviceName = "Fahrzeug 3"
                deviceStatus = "active"
                return (201, device(status: deviceStatus))
            }
            deviceKind = body["kind"] as? String ?? "personal"
            deviceName = body["name"] as? String ?? "iPhone"
            deviceStatus = deviceKind == "pool" ? "pending" : newDeviceStatus
            return (201, device(status: deviceStatus))
        case "/api/v1/devices/attach", "/api/v1/devices/me":
            return (200, device(status: deviceStatus))
        case "/api/v1/sync/push":
            // Nimmt jede Operation an und meldet den Datensatz so zurück, wie der Client ihn gesendet hat.
            let operations = body["operations"] as? [[String: Any]] ?? []
            let results = operations.map { operation -> [String: Any] in
                let type = operation["type"] as? String ?? ""
                let entityId = (operation["entityId"] as? String ?? "").lowercased()
                if type.hasSuffix(".setStatus") {
                    var entity = entities[entityId] ?? ["id": entityId]
                    let payload = operation["payload"] as? [String: Any] ?? [:]
                    entity["status"] = payload["status"]
                    entity["cancellationReason"] = payload["status"] as? String == "cancelled" ? payload["reason"] : NSNull()
                    entity["version"] = ((entity["version"] as? Int) ?? 1) + 1
                    entities[entityId] = entity
                    return ["opId": operation["opId"] ?? "", "status": "applied", "version": entity["version"] ?? 2, "entity": entity]
                }
                if type.hasSuffix(".update") {
                    var entity = entities[entityId] ?? ["id": entityId]
                    let changes = (operation["payload"] as? [String: Any])?["changes"] as? [String: Any] ?? [:]
                    entity.merge(changes) { _, new in new }
                    // Wie der Server: „Erstbegehung nicht erforderlich“ mit Name und Zeitpunkt.
                    if type == "bauakte.update", let waived = changes["initialInspectionWaived"] as? Bool {
                        entity["initialInspectionWaivedByName"] = waived ? "Max Huber" : NSNull()
                        entity["initialInspectionWaivedAt"] = waived ? APIDate.format(Date()) : NSNull()
                        if !waived { entity["initialInspectionWaivedReason"] = NSNull() }
                    }
                    entity["version"] = ((entity["version"] as? Int) ?? 1) + 1
                    entities[entityId] = entity
                    return ["opId": operation["opId"] ?? "", "status": "applied", "version": entity["version"] ?? 2, "entity": entity]
                }
                var entity = operation["payload"] as? [String: Any] ?? [:]
                entity["id"] = operation["entityId"]
                entity["version"] = type.hasSuffix(".save") ? ((entities[entityId]?["version"] as? Int) ?? 0) + 1 : 1
                if type == "workitem.create" {
                    entity["status"] = "open"
                    entity["createdByUserId"] = currentUserId
                }
                if type == "ticket.create", demo != nil {
                    helpdesk.add(id: entityId, payload: entity)
                }
                if type == "fuelReceipt.create", demo != nil {
                    entity = fuel.add(id: entityId, payload: entity)
                }
                if type.hasPrefix("calendarEvent."), demo != nil {
                    let result = calendarDemo.apply(type: type, id: entityId, payload: operation["payload"] as? [String: Any] ?? [:])
                    var reply: [String: Any] = ["opId": operation["opId"] ?? "", "status": "applied", "version": 1]
                    if !result.isEmpty { reply["entity"] = result }
                    return reply
                }
                if type.hasPrefix("materialRequestLine."), demo != nil {
                    requests.apply(type: type, id: entityId, payload: entity)
                    return ["opId": operation["opId"] ?? "", "status": "applied", "version": 1]
                }
                if type == "note.create" {
                    entity["authorUserId"] = currentUserId
                    entity["isPinned"] = false
                    entity["createdAt"] = APIDate.format(Date())
                }
                if type == "acceptance.create" {
                    // Wie der Server: Unterschriften nur als Kennzeichen; beide vorhanden → abgeschlossen (ohne PDF im Demomodus).
                    let client = (entity["clientSignature"] as? [String: Any])?["png"] is String
                    let contractor = (entity["contractorSignature"] as? [String: Any])?["png"] is String
                    entity["clientSignature"] = nil
                    entity["contractorSignature"] = nil
                    entity["hasClientSignature"] = client
                    entity["hasContractorSignature"] = contractor
                    entity["performedByUserId"] = currentUserId
                    entity["state"] = client && contractor ? "completed" : "recorded"
                }
                if (operation["type"] as? String) == "bauakte.create" {
                    entity["number"] = "2026-0\(10 + counter)"
                    entity["status"] = "planned"
                }
                if (operation["type"] as? String) == "file.announce", let id = operation["entityId"] as? String {
                    files[id.lowercased()] = ((entity["sizeBytes"] as? Int) ?? 0, 0)
                    entity["state"] = "awaitingUpload"
                }
                entities[entityId] = entity
                return ["opId": operation["opId"] ?? "", "status": "applied", "version": 1, "entity": entity]
            }
            let json = (try? JSONSerialization.data(withJSONObject: ["results": results])).map { String(decoding: $0, as: UTF8.self) }
            return (200, json ?? #"{"results":[]}"#)
        case "/api/v1/sync/pull" where demo != nil:
            // Demomodus: beim ersten Abgleich alle Beispieldatensätze im aktuellen Stand, danach nur noch Bestätigungen.
            guard cursor == nil else { return (200, #"{"changes":[],"cursor":"demo:1","hasMore":false,"visibleBauakteIds":null}"#) }
            let changes = demoTypes.compactMap { id, type -> [String: Any]? in
                entities[id].map { ["entityType": type, "id": id, "deleted": false, "data": $0] }
            }
            let page: [String: Any] = ["changes": changes, "cursor": "demo:1", "hasMore": false, "visibleBauakteIds": NSNull()]
            let json = (try? JSONSerialization.data(withJSONObject: page)).map { String(decoding: $0, as: UTF8.self) }
            return (200, json ?? #"{"changes":[],"cursor":"demo:1","hasMore":false,"visibleBauakteIds":null}"#)
        case let dayPath where demo != nil && dayPath.hasPrefix("/api/v1/planning/day/"):
            return json(200, planning.dayPlan(String(dayPath.dropFirst("/api/v1/planning/day/".count))))
        case "/api/v1/planning/staffing/copy" where demo != nil:
            let (status, result) = planning.copyStaffing(body)
            return json(status, result)
        case "/api/v1/planning/areas" where demo != nil:
            return json(200, planning.areaList())
        case "/api/v1/planning/internal" where demo != nil && method == "POST":
            let (status, result) = planning.planInternal(body)
            return json(status, result)
        case let internalPath where demo != nil && internalPath.hasPrefix("/api/v1/planning/internal/"):
            let (status, result) = planning.saveInternal(String(internalPath.dropFirst("/api/v1/planning/internal/".count)), method == "DELETE" ? nil : body)
            return status == 204 ? (204, "") : json(status, result)
        case "/api/v1/planning/batch" where demo != nil:
            let (status, result) = planning.batch(body)
            return json(status, result)
        case "/api/v1/planning/releases" where demo != nil && method == "POST":
            let (status, result) = planning.release(body, by: "Max Huber")
            return json(status, result)
        case let releasePath where demo != nil && method == "DELETE" && releasePath.hasPrefix("/api/v1/planning/releases/"):
            planning.withdrawRelease(String(releasePath.dropFirst("/api/v1/planning/releases/".count)))
            return (204, "")
        case let movePath where demo != nil && movePath.hasPrefix("/api/v1/planning/assignments/") && movePath.hasSuffix("/next-free-day"):
            let (status, result) = planning.nextFreeDay(movePath.split(separator: "/").map(String.init)[4].lowercased())
            return json(status, result)
        case let swapPath where demo != nil && swapPath.hasPrefix("/api/v1/planning/days/") && swapPath.hasSuffix("/swap-crews"):
            return json(200, planning.swapCrews(day: swapPath.split(separator: "/").map(String.init)[4], body: body))
        case "/api/v1/release-notes/whats-new" where demo != nil:
            return (200, #"{"serverVersion":"1.0.0","lastSeenVersion":"1.0.0","notes":[]}"#)
        case "/api/v1/release-notes" where demo != nil:
            return (200, #"[{"version":"1.0.0","title":"EstrichONE 1.0.0","sections":[{"title":"Apps","items":["**Demo:** Beispieldaten zum Ausprobieren, nichts wird gesendet."]}]}]"#)
        case "/api/v1/release-notes/seen" where demo != nil:
            return (204, "")
        case "/api/v1/system/health-banner" where demo != nil:
            return json(200, DemoSwitches.shared.health())
        case "/api/v1/system/notices" where demo != nil && DemoSwitches.shared.maintenance:
            let end = APIDate.format(DemoSwitches.shared.maintenanceEndsAt)
            return (200, #"{"announcements":[],"maintenance":{"active":true,"message":"Update auf Version 0.2. EstrichONE ist in Kürze wieder verfügbar.","startsAt":"\#(APIDate.format(Date()))","endsAt":"\#(end)","adminsMayWork":true},"serverTime":"\#(APIDate.format(Date()))"}"#)
        case "/api/v1/notifications" where demo != nil:
            return json(200, notifications.inbox())
        case "/api/v1/notifications/preferences" where demo != nil:
            return json(200, method == "PUT" ? notifications.savePreferences(body) : notifications.preferenceList())
        case "/api/v1/notifications/read-all" where demo != nil:
            notifications.markAllRead()
            return (204, "")
        case let notificationPath where demo != nil && notificationPath.hasPrefix("/api/v1/notifications/devices"):
            return (204, "")
        case let notificationPath where demo != nil && notificationPath.hasPrefix("/api/v1/notifications/") && notificationPath.hasSuffix("/read"):
            notifications.markRead(notificationPath.split(separator: "/").map(String.init)[3].lowercased())
            return (204, "")
        case let notificationPath where demo != nil && notificationPath.hasPrefix("/api/v1/notifications/") && notificationPath.hasSuffix("/unread"):
            notifications.markRead(notificationPath.split(separator: "/").map(String.init)[3].lowercased(), read: false)
            return (204, "")
        case let notificationPath where demo != nil && method == "DELETE" && notificationPath.hasPrefix("/api/v1/notifications/")
            && notificationPath.split(separator: "/").count == 4:
            notifications.delete(notificationPath.split(separator: "/").map(String.init)[3].lowercased())
            return (204, "")
        case "/api/v1/planning/backlog" where demo != nil:
            return json(200, planning.backlog())
        case "/api/v1/planning/resources" where demo != nil:
            return json(200, planning.resources())
        case let crewPath where demo != nil && crewPath.hasPrefix("/api/v1/planning/crews/"):
            // /api/v1/planning/crews/{id}/days/{day}/order|swap
            let parts = crewPath.split(separator: "/").map(String.init)
            guard parts.count == 8 else { return problem(404, "NOT_FOUND", "Nicht gefunden") }
            return json(200, parts[7] == "order" ? planning.order(crewId: parts[4].lowercased(), day: parts[6], body: body)
                                                 : planning.swap(crewId: parts[4].lowercased(), day: parts[6], body: body))
        case "/api/v1/settings" where demo != nil:
            // Einstellungen wie der Server (nur der Teil, den die App liest).
            // Einladungen und Zusagen wie ab Werk aus: Teilnehmer sind zugeordnete Personen.
            return json(200, ["settings": ["bauakte": ["warnMissingInspection": true], "calendar": ["invitationsEnabled": false]], "version": 1])
        case "/api/v1/access/me/permissions" where demo != nil:
            // Bildschirme „…-bauarbeiter“: nur die Rechte der Standardrolle „Baustelle“.
            if DemoSwitches.shared.siteWorker { return json(200, DemoRoles.siteWorker) }
            // Demo als Bauleiter mit Planung und IT-Bearbeitung, damit alle Funktionen sichtbar sind.
            return json(200, ["bauakten.read", "bauakten.edit", "bauakten.create", "diary.write", "contacts.read", "contacts.edit", "planning.read", "planning.manage",
                              "helpdesk.agent", "absence.request", "absence.approve", "files.upload", "fuel.record", "materials.request", "materials.read", "materials.manage",
                              "timesheets.edit", "timesheets.release", "timesheets.piecework", "invoices.read", "lexware.open", "mail.send.customer", "calendar.read", "calendar.edit",
                              TakeOffSheet.readPermission, TakeOffSheet.editPermission])
        case "/api/v1/files" where demo != nil:
            // Eigene Datei ohne Bauakte ankündigen (Anhang einer Antwort im Helpdesk).
            if let id = (body["id"] as? String)?.lowercased() { files[id] = ((body["sizeBytes"] as? Int) ?? 0, 0) }
            return json(200, body)
        case let path where demo != nil && (path.hasPrefix("/api/v1/measurements/") || (path.hasPrefix("/api/v1/bauakten/") && path.hasSuffix("/measurements"))):
            return takeOffs.handle(String(path.dropFirst("/api/v1/".count)), method: method, body: body).map { json($0.0, $0.1) }
                ?? problem(404, "NOT_FOUND", "Nicht gefunden")
        case let path where demo != nil && (path == "/api/v1/calls" || path.hasPrefix("/api/v1/calls/") || path.hasPrefix("/api/v1/inquiries/")):
            return inquiries.handle(String(path.dropFirst("/api/v1/".count)), body: body, userName: "Max Huber").map { json(200, $0) }
                ?? problem(404, "NOT_FOUND", "Nicht gefunden")
        case "/api/v1/tickets" where demo != nil:
            return json(200, helpdesk.list(all: true))
        case "/api/v1/helpdesk/options" where demo != nil:
            return json(200, helpdesk.options())
        case "/api/v1/helpdesk/agents" where demo != nil:
            return json(200, helpdesk.agents())
        case "/api/v1/helpdesk/groups" where demo != nil:
            return json(200, helpdesk.groupList())
        case "/api/v1/helpdesk/responses" where demo != nil:
            return json(200, helpdesk.responses())
        case "/api/v1/helpdesk/reporters" where demo != nil:
            return json(200, helpdesk.reporters(nil))
        case let articlePath where demo != nil && articlePath.hasPrefix("/api/v1/helpdesk/articles/"):
            return helpdesk.article(String(articlePath.split(separator: "/").last ?? "").lowercased()).map { json(200, $0) }
                ?? problem(404, "NOT_FOUND", "Nicht gefunden")
        case let ticketPath where demo != nil && ticketPath.hasPrefix("/api/v1/tickets/"):
            let parts = ticketPath.split(separator: "/").map(String.init)
            switch (parts.count, parts.last) {
            case (4, "mine"): return json(200, helpdesk.list(all: false))
            case (4, "device"): return (200, #"{"number":"T-2026-0001"}"#)
            case (4, "on-behalf"): return json(201, helpdesk.record(body))
            case (4, _) where method == "PATCH":
                return helpdesk.update(parts[3].lowercased(), body: body).map { json(200, $0) } ?? problem(404, "NOT_FOUND", "Nicht gefunden")
            case (4, _): return helpdesk.detail(parts[3].lowercased()).map { json(200, $0) } ?? problem(404, "NOT_FOUND", "Nicht gefunden")
            case (5, "comments"): return helpdesk.comment(parts[3].lowercased(), body: body).map { json(200, $0) } ?? problem(404, "NOT_FOUND", "Nicht gefunden")
            case (5, "reopen"): return helpdesk.update(parts[3].lowercased(), body: ["status": "inProgress"]).map { json(200, $0) }
                ?? problem(404, "NOT_FOUND", "Nicht gefunden")
            case (5, "rating"): return helpdesk.rate(parts[3].lowercased(), body: body).map { json(200, $0) } ?? problem(404, "NOT_FOUND", "Nicht gefunden")
            default: return problem(404, "NOT_FOUND", "Nicht gefunden")
            }
        case "/api/v1/calendar/calendars" where demo != nil:
            return json(200, calendarDemo.calendarList())
        case "/api/v1/calendar/categories" where demo != nil:
            return json(200, calendarDemo.categoryList())
        case "/api/v1/calendar/layers" where demo != nil:
            return json(200, calendarDemo.layers())
        case "/api/v1/calendar/events" where demo != nil:
            return json(200, calendarDemo.eventList())
        case "/api/v1/calendar/overlay" where demo != nil:
            return json(200, calendarDemo.overlay())
        case let preferencePath where demo != nil && preferencePath.hasPrefix("/api/v1/calendar/preferences/"):
            calendarDemo.savePreference(String(preferencePath.dropFirst("/api/v1/calendar/preferences/".count)), body: body)
            return (204, "")
        case "/api/v1/calendar/feeds" where demo != nil:
            return method == "POST" ? json(200, calendarDemo.createFeed(body)) : json(200, calendarDemo.feedList())
        case let feedPath where demo != nil && feedPath.hasPrefix("/api/v1/calendar/feeds/"):
            // /api/v1/calendar/feeds/{id}[/rotate]
            let parts = feedPath.split(separator: "/").map(String.init)
            let id = parts.count > 4 ? parts[4].lowercased() : ""
            if method == "DELETE" { return calendarDemo.revokeFeed(id) ? (204, "") : problem(404, "NOT_FOUND", "Adresse nicht gefunden") }
            return calendarDemo.rotateFeed(id).map { json(200, $0) } ?? problem(404, "NOT_FOUND", "Adresse nicht gefunden")
        case let eventPath where demo != nil && method == "GET" && eventPath.hasPrefix("/api/v1/calendar/events/"):
            return calendarDemo.detail(String(eventPath.dropFirst("/api/v1/calendar/events/".count)).lowercased()).map { json(200, $0) }
                ?? problem(404, "NOT_FOUND", "Termin nicht gefunden")
        case "/api/v1/fuel-receipts/options" where demo != nil:
            return json(200, fuel.options())
        case "/api/v1/fuel-receipts/mine" where demo != nil:
            return json(200, fuel.mine())
        case "/api/v1/hr/me" where demo != nil:
            return json(200, absences.mine())
        case "/api/v1/hr/absence-requests" where demo != nil:
            return json(200, absences.list(scope: "pending"))
        case "/api/v1/hr/absence-requests/preview" where demo != nil:
            return json(200, absences.preview(body))
        case let hrPath where demo != nil && hrPath.hasPrefix("/api/v1/hr/absence-requests/"):
            // /api/v1/hr/absence-requests/{id}[/decision|/cancel]
            let parts = hrPath.split(separator: "/").map(String.init)
            let id = parts.count > 4 ? parts[4].lowercased() : ""
            switch (parts.count, parts.last) {
            case (5, _): return json(200, absences.save(id: id, body: body))
            case (6, "decision"): return absences.decide(id: id, body: body).map { json(200, $0) } ?? problem(404, "NOT_FOUND", "Antrag nicht gefunden")
            case (6, "cancel"): return absences.cancel(id: id).map { json(200, $0) } ?? problem(404, "NOT_FOUND", "Antrag nicht gefunden")
            default: return problem(404, "NOT_FOUND", "Nicht gefunden")
            }
        case let demoPath where demo != nil && demoPath.hasPrefix("/api/v1/planning/dispatch/"):
            return (200, demo?.dispatchBoard(day: CalendarDay.string(Date())) ?? "{}")
        case "/api/v1/planning/mine" where demo != nil, "/api/v1/planning/range" where demo != nil:
            return (200, demo?.myPlanning(day: CalendarDay.string(Date())) ?? "{}")
        case "/api/v1/sync/pull":
            // Ein Bestandskunde für die Kundensuche der Schnellanlage.
            return (200, """
            {"changes":[{"entityType":"contact","id":"0193a1b2-0000-7000-8000-0000000c0001","deleted":false,
              "data":{"id":"0193a1b2-0000-7000-8000-0000000c0001","kind":"company","name":"Huber Bau GmbH","customerNumber":"K-1042",
                      "street":"Industriestr. 1","postalCode":"84028","city":"Landshut","phone":"0871 4711",
                      "email":"info@huber.example","notes":null,"version":1}}],
             "cursor":"1:0","hasMore":false,"visibleBauakteIds":null}
            """)
        case "/api/v1/planning/range", "/api/v1/planning/mine":
            let today = CalendarDay.string(Date())
            return (200, """
            {"from":"\(today)","to":"\(today)","assignments":[{"id":"0193a1b2-0000-7000-8000-0000000a0001","day":"\(today)",
              "startTime":"07:00:00","activity":"Estrich einbringen","bauakteId":"0193a1b2-0000-7000-8000-0000000b0001",
              "bauakteNumber":"2026-090","bauakteTitle":"Halle Gewerbering","bauakteAddress":"Gewerbering 3, 84030 Ergolding",
              "crewName":"Kolonne Huber","people":[{"id":"\(currentUserId)","name":"Max Huber"}],"resources":[],"notes":null,"warnings":[]}],
             "absences":[]}
            """)
        case let dispatchPath where dispatchPath.hasPrefix("/api/v1/planning/dispatch/"):
            let today = CalendarDay.string(Date())
            return (200, """
            {"day":"\(today)","canPlan":false,"mySiteIds":["0193a1b2-0000-7000-8000-0000000b0001"],
             "sites":[{"bauakteId":"0193a1b2-0000-7000-8000-0000000b0001","number":"2026-090","title":"Halle Gewerbering",
               "address":"Gewerbering 3, 84030 Ergolding","latitude":null,"longitude":null,"siteContactName":null,"siteContactPhone":null,
               "startTime":"07:00:00","navigationUrl":null,"warnings":[],
               "jobs":[{"assignmentId":"0193a1b2-0000-7000-8000-0000000a0001","kind":"screed","activity":"Estrich einbringen",
                 "startTime":"07:00:00","endTime":null,"crewId":null,"crewName":"Kolonne Huber","crewColor":null,"notes":null}],
               "people":[{"id":"\(currentUserId)","name":"Max Huber"}],"vehicles":[]}],
             "people":[{"id":"\(currentUserId)","name":"Max Huber","crewId":null,"crewName":"Kolonne Huber","crewColor":null,
               "siteIds":["0193a1b2-0000-7000-8000-0000000b0001"],"note":null}],
             "vehicles":[],"appointments":[]}
            """)
        case "/api/v1/sync/snapshot":
            return (200, #"{"changes":[],"missing":[]}"#)
        case "/api/v1/system/notices":
            return (200, """
            {"announcements":[{"id":"uitest-1","title":"Neue App-Version","text":"Dokumente lassen sich in der App scannen.",
              "severity":"info","startsAt":null,"endsAt":null}],
             "maintenance":null,"serverTime":"\(APIDate.format(Date()))"}
            """)
        case "/api/v1/tickets/mine":
            return (200, "[]")
        case "/api/v1/tickets/device":
            return (200, #"{"number":"T-2026-0001"}"#)
        case "/api/v1/company" where demo != nil:
            return json(200, ["name": "Estrichbau Muster GmbH", "phone": "0871 555 0100"])
        case "/api/v1/directory/users" where demo != nil:
            let people = [["id": currentUserId, "displayName": "Max Huber", "isActive": true] as [String: Any]]
                + DemoAbsences.colleagues.map { ["id": $0.id, "displayName": $0.name, "isActive": true] as [String: Any] }
            return json(200, people)
        case "/api/v1/directory/users":
            return (200, """
            [{"id":"0193a1b2-0000-7000-8000-00000000bbbb","displayName":"Lukas Brandl","isActive":true},
             {"id":"0193a1b2-0000-7000-8000-00000000aaaa","displayName":"Max Huber","isActive":true}]
            """)
        case "/api/v1/weather/today":
            return (200, #"{"condition":"partlyCloudy","text":"Teils bewölkt","temperature":7,"low":3,"high":9,"rainChance":30,"place":"Landshut"}"#)
        case "/api/v1/bauakten/mine":
            return (200, #"{"ids":[]}"#)
        case let historyPath where historyPath.hasPrefix("/api/v1/bauakten/") && historyPath.hasSuffix("/history"):
            return (200, """
            [{"at":"\(APIDate.format(Date()))","action":"bauakte.created","actorUserId":"\(currentUserId)","actorName":"Max Huber",
              "text":"Max Huber hat die Bauakte angelegt."}]
            """)
        default:
            return problem(404, "NOT_FOUND", "Nicht gefunden")
        }
    }

    /// `GET /files/{id}/upload-status` und `PUT /files/{id}/content`.
    private func routeFile(_ path: String, method: String, bytes: Int) -> (Int, String) {
        let parts = path.split(separator: "/")
        guard parts.count >= 5 else { return problem(404, "NOT_FOUND", "Nicht gefunden") }
        let id = String(parts[3]).lowercased()
        guard var file = files[id] else { return problem(404, "FILE_NOT_FOUND", "Datei unbekannt") }
        if method == "PUT" {
            file.received += bytes
            files[id] = file
        }
        let state = file.received >= file.size ? "stored" : "awaitingUpload"
        return (200, #"{"id":"\#(id)","receivedBytes":\#(file.received),"sizeBytes":\#(file.size),"state":"\#(state)"}"#)
    }

    private func tokens(userId: String, name: String, userName: String) -> String {
        """
        {"accessToken":"eo1_\(counter)","accessTokenExpiresAt":"\(APIDate.format(Date().addingTimeInterval(600)))",
         "refreshToken":"eor1_\(counter)","refreshTokenExpiresAt":"\(APIDate.format(Date().addingTimeInterval(86400)))",
         "user":{"id":"\(userId)","displayName":"\(name)","userName":"\(userName)","email":null},"mustChangePassword":false}
        """
    }

    private func device(status: String) -> String {
        """
        {"id":"0193a1b2-0000-7000-8000-00000000dddd","name":"\(deviceName)","platform":"ios","kind":"\(deviceKind)",
         "status":"\(status)","model":null,"osVersion":null,"appVersion":null,"assignedUserId":null,
         "registeredAt":"2026-10-20T06:10:24.7660538+00:00","approvedAt":null,"lastSeenAt":null,"version":1}
        """
    }

    /// Lexware Office im Demomodus (nur lesend): Modul eingeschaltet, Daten und Belege der Beispielbauakte, Prüfung beim Anlegen.
    private func demoLexware(_ path: String, body: [String: Any]) -> (Int, String)? {
        if path == "/api/v1/settings/modules" {
            let modules: [[String: Any]] = ["lexware", "measurements"].map { ["key": $0, "enabled": true, "core": false] }
            let response: [String: Any] = ["version": 1, "lexwareSyncDefault": true, "modules": modules]
            return json(200, response)
        }
        if path == "/api/v1/lexware/contacts/check" {
            let name = (body["name"] as? String ?? "").lowercased()
            var candidates: [[String: Any]] = []
            if name.contains("huber") {
                let contact: [String: Any] = ["id": "lx-kontakt-7", "name": "Huber Wohnbau GmbH & Co. KG", "isCompany": true, "customerNumber": "10001",
                                              "street": "Am Anger 7", "postalCode": "83022", "city": "Rosenheim"]
                candidates = [["contact": contact, "score": 80, "reasons": ["gleicher Name und PLZ"], "strong": false]]
            }
            let response: [String: Any] = ["checked": true, "canImport": true, "candidates": candidates]
            return json(200, response)
        }
        if path == "/api/v1/lexware/status" {
            let status: [String: Any] = ["enabled": true, "configured": true, "canRead": true, "canAssign": true, "canManage": false,
                                         "syncDefault": true, "canOpen": true, "canImport": false]
            return json(200, status)
        }
        if path.hasPrefix("/api/v1/lexware/customers/") {
            return DemoCustomerLexware.route(path)
        }
        guard path.hasPrefix("/api/v1/bauakten/") else { return nil }
        if path.contains("/lexware/vouchers/"), path.hasSuffix("/document") {
            return problem(409, "LEXWARE_NO_DOCUMENT", "Für Entwürfe stellt Lexware Office kein PDF bereit.")
        }
        if path.hasSuffix("/lexware/plan") {
            return demoSalesPlan(path)
        }
        if path.hasSuffix("/mail/compose") {
            return demoMailCompose()
        }
        if path.hasSuffix("/mail") {
            // Die Demo sendet nichts.
            return json(200, ["outcome": "queued", "mailId": UUID().uuidString.lowercased(), "message": NSNull()])
        }
        if path.hasSuffix("/lexware/candidates") {
            return demoVoucherCandidates()
        }
        guard path.hasSuffix("/lexware") else { return nil }
        let parts = path.split(separator: "/")
        guard parts.count == 5, String(parts[3]).lowercased() == DemoContent.efh else {
            let empty: [String: Any] = ["vouchers": [[String: Any]]()]
            return json(200, empty)
        }
        func voucher(_ id: String, _ type: String, _ number: String?, _ date: String, _ gross: Double, _ status: String) -> [String: Any] {
            var item: [String: Any] = ["id": id, "type": type, "voucherDate": date, "grossAmount": gross, "status": status]
            if let number { item["number"] = number }
            return item
        }
        let deviation: [String: Any] = ["field": "email", "label": "E-Mail-Adresse", "estrichOne": "mueller@example.org",
                                        "lexware": "rechnung@familie-mueller.example"]
        let sync: [String: Any] = ["state": "deviations", "syncedAt": APIDate.format(Date().addingTimeInterval(-5400)), "deviations": [deviation]]
        let contact: [String: Any] = ["lexwareContactId": "lx-kontakt-1", "name": "Familie Müller", "number": "10042",
                                      "url": "https://app.lexware.de/permalink/contacts/view/lx-kontakt-1", "street": "Lindenweg 12",
                                      "postalCode": "83022", "city": "Rosenheim", "email": "rechnung@familie-mueller.example",
                                      "differingFields": ["email"], "sync": sync]
        let vouchers: [[String: Any]] = [
            voucher("0193a1b2-de00-7000-8000-00000000e003-entwurf", "invoice", nil, "2026-11-26", 14415.48, "draft"),
            voucher("0193a1b2-de00-7000-8000-00000000e002", "invoice", "RE2026-0903", "2026-10-06", 5176.5, "overdue"),
            voucher("0193a1b2-de00-7000-8000-00000000e001", "invoice", "RE2026-0871", "2026-09-18", 7378.0, "paid"),
            voucher("0193a1b2-de00-7000-8000-00000000e000", "quotation", "AG2026-0311", "2026-08-04", 25585.0, "accepted"),
        ]
        let response: [String: Any] = ["contact": contact, "vouchers": vouchers, "canAssign": Self.demoCanAssign,
                                       "summary": "2 Rechnungen: offen 5.176,50 €, bezahlt 7.378,00 €, 1 im Entwurf. 1 Angebot: angenommen 25.585,00 €"]
        return json(200, response)
    }

    /// Belege zuordnen zeigt der Demomodus nur für die Aufnahme „lexware-zuordnen“ (die Demo ändert nichts).
    private static var demoCanAssign: Bool {
        #if DEBUG
        UserDefaults.standard.string(forKey: "EstrichShots")?.contains("lexware-zuordnen") == true
        #else
        false
        #endif
    }

    /// Vorschläge für „Beleg zuordnen“ im Demomodus (nur Aufnahme): zwei passende Belege mit Grund, ein weiterer des Kunden.
    private func demoVoucherCandidates() -> (Int, String) {
        func candidate(_ id: String, _ number: String, _ date: String, _ gross: Double, _ status: String, _ reason: String?) -> [String: Any] {
            var item: [String: Any] = ["lexwareId": id, "type": "invoice", "number": number, "voucherDate": date, "grossAmount": gross,
                                       "status": status, "contactName": "Familie Müller", "suggested": reason != nil]
            if let reason { item["suggestionReason"] = reason }
            return item
        }
        let vouchers: [[String: Any]] = [
            candidate("lx-demo-k1", "RE2026-0958", "2026-11-12", 3180.4, "open", "Adresse stimmt überein, Kunde stimmt überein"),
            candidate("lx-demo-k2", "RE2026-0944", "2026-11-03", 912.0, "paid", "Bauvorhaben im Text, Kunde stimmt überein"),
            candidate("lx-demo-k3", "RE2026-0702", "2026-06-17", 1460.0, "paid", nil),
        ]
        let response: [String: Any] = ["customerLinked": true, "vouchers": vouchers]
        return json(200, response)
    }

    /// Rechnungsplan im Demomodus (Beispielbauakte): Angebot, zwei Abschläge (bezahlt, überfällig), Schlussrechnung im Entwurf.
    private func demoSalesPlan(_ path: String) -> (Int, String) {
        let parts = path.split(separator: "/")
        guard parts.count == 6, String(parts[3]).lowercased() == DemoContent.efh else {
            return problem(404, "NOT_FOUND", "Kein Rechnungsplan.")
        }
        func voucher(_ id: String, _ type: String, _ typeName: String, _ number: String?, _ title: String?, _ date: String, _ due: String?,
                     _ net: Double, _ gross: Double, _ open: Double?, _ status: String) -> [String: Any] {
            var item: [String: Any] = ["lexwareId": id, "type": type, "typeName": typeName, "voucherDate": date, "net": net, "gross": gross,
                                       "status": status, "lexwareUrl": "https://app.lexware.de/permalink/invoices/view/\(id)"]
            if let number { item["number"] = number }
            if let title { item["title"] = title }
            if let due { item["dueDate"] = due }
            if let open { item["openAmount"] = open }
            return item
        }
        let vouchers: [[String: Any]] = [
            voucher("lx-e000", "quotation", "Angebot", "AG2026-0311", nil, "2026-08-04", nil, 21_500, 25_585, nil, "accepted"),
            voucher("lx-e001", "invoice", "Abschlagsrechnung", "RE2026-0871", "1. Abschlagsrechnung", "2026-09-18", "2026-10-02", 6200, 7378, 0, "paid"),
            voucher("lx-e002", "invoice", "Abschlagsrechnung", "RE2026-0903", "2. Abschlagsrechnung", "2026-10-06", "2026-10-20", 4350, 5176.5, 5176.5, "overdue"),
            voucher("lx-e003", "invoice", "Schlussrechnung", nil, "Schlussrechnung", "2026-11-26", nil, 12_114.69, 14_415.48, nil, "draft"),
        ]
        let response: [String: Any] = [
            "bauakteId": DemoContent.efh, "customerLinked": true, "orderNet": 21_500, "orderGross": 25_585, "downPaymentsNet": 10_550,
            "downPaymentCount": 2, "invoicedNet": 10_550, "paidGross": 7378, "openGross": 5176.5, "notBilledNet": 10_950,
            "progressPercent": 49, "finalInvoiceExists": false, "voucherCreation": false, "hints": [String](),
            "text": "Auftrag 21.500,00 € netto, berechnet 10.550,00 €, offen 5.176,50 €.", "vouchers": vouchers,
        ]
        return json(200, response)
    }

    /// Materialanforderungen im Demomodus: Artikel, Anforderungen je Bauakte, Materialliste als PDF.
    private func demoRequests(_ path: String, request: URLRequest) -> (Data, HTTPURLResponse) {
        let query = request.url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false) }?.queryItems ?? []
        let bauakte = query.first { $0.name == "bauakteId" }?.value
        let pdf = path.hasSuffix("/list.pdf")
        let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: "HTTP/1.1",
                                       headerFields: ["Content-Type": pdf ? "application/pdf" : "application/json"])!
        if pdf {
            return (lock.withLock { requests.pdf(bauakteId: bauakte ?? "") }, response)
        }
        let payload: Any = lock.withLock { () -> Any in
            if path.hasSuffix("/lines/decide") { return requests.decide(request.httpBody) }
            if path.hasSuffix("/merchants") { return DemoRequests.merchants }
            if path.hasSuffix("/lines") { return requests.overview(status: query.first { $0.name == "status" }?.value) }
            return path.hasSuffix("/catalog") ? requests.catalog() : requests.list(bauakteId: bauakte)
        }
        return ((try? JSONSerialization.data(withJSONObject: payload, options: .fragmentsAllowed)) ?? Data("[]".utf8), response)
    }

    /// „Per E-Mail senden“ in der Demo: Kunde, Beteiligte, Vorlagen und Anhänge wie vom Server (Beispieldaten).
    private func demoMailCompose() -> (Int, String) {
        let body = "Sehr geehrte Frau Schneider,\n\nanbei erhalten Sie die Unterlagen zum Bauvorhaben EFH Schneider, Neubau:\n\n{{dokumente}}\n\n"
            + "Bei Fragen erreichen Sie uns gerne.\n\nMit freundlichen Grüßen"
        return json(200, [
            "configured": true, "transport": "graph", "senderAddress": "buero@estrichbau-demo.example", "hint": NSNull(),
            "recipients": [
                ["name": "Sabine Schneider", "address": "s.schneider@example.org", "source": "Kunde", "preselected": true],
                ["name": "Anna Lechner", "address": "lechner@architekten.example", "source": "Architektin", "preselected": false],
                ["name": "Thomas Weber", "address": "weber@haustechnik.example", "source": "Heizungsbauer", "preselected": false],
            ],
            "attachments": [
                ["key": "report:bauakte", "name": "Bauakte als PDF (aktueller Stand, mit Fotos)", "group": "Neu erzeugen", "sizeBytes": NSNull()],
                ["key": "report:diary", "name": "Bautagebuch-Bericht (aktueller Stand)", "group": "Neu erzeugen", "sizeBytes": NSNull()],
                ["key": "file:demo-abnahme", "name": "Abnahmeprotokoll EG.pdf", "group": "Protokolle", "sizeBytes": 248_000],
                ["key": "file:demo-plan", "name": "Grundriss EG.pdf", "group": "Pläne", "sizeBytes": 1_240_000],
            ],
            "templates": [
                ["key": "customer.documents", "name": "Unterlagen zum Bauvorhaben", "subject": "Unterlagen zum Bauvorhaben EFH Schneider, Neubau", "body": body],
                ["key": "customer.message", "name": "Nachricht zum Bauvorhaben", "subject": "Bauvorhaben EFH Schneider, Neubau",
                 "body": "Sehr geehrte Frau Schneider,\n\n\n\nMit freundlichen Grüßen"],
            ],
            "defaultTemplateKey": "customer.documents", "userEmail": "m.huber@estrichbau-demo.example", "canEditOwnSignature": true,
            "senders": [
                ["address": "buero@estrichbau-demo.example", "name": "Estrichbau Demo GmbH", "kind": "account", "sendAs": true,
                 "replyTo": "info@estrichbau-demo.example", "isDefault": false],
                ["address": "info@estrichbau-demo.example", "name": "Estrichbau Demo GmbH", "kind": "list", "sendAs": false,
                 "replyTo": "info@estrichbau-demo.example", "isDefault": true],
            ],
            "defaultSender": "info@estrichbau-demo.example",
        ])
    }

    private func json(_ status: Int, _ object: Any) -> (Int, String) {
        let data = (try? JSONSerialization.data(withJSONObject: object)) ?? Data("{}".utf8)
        return (status, String(decoding: data, as: UTF8.self))
    }

    private func problem(_ status: Int, _ code: String, _ detail: String) -> (Int, String) {
        (status, #"{"status":\#(status),"title":"Fehler","detail":"\#(detail)","code":"\#(code)"}"#)
    }
}

/// Rechte der Demo-Rollen (wie die Standardrollen des Servers).
enum DemoRoles {
    /// Bauarbeiter (Standardrolle „Baustelle“): eingeplante Bauakten lesen, Tagesbericht mit Fotos, Material erfassen, Chat.
    static let siteWorker = ["bauakten.read", "diary.write", "files.upload", "materials.request", "planning.own", "chat.use", "devices.self_enroll"]
}

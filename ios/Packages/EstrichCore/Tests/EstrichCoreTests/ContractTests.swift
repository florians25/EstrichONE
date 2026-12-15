import Foundation
import Testing
@testable import EstrichCore

/// Prüft die handgeschriebenen API-Typen gegen contracts/openapi/v1.json (ADR 0012).
@Suite("API-Vertrag")
struct ContractTests {
    private let schemas: [String: [String: Any]]

    init() throws {
        let url = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appending(path: "contracts/openapi/v1.json")
        let document = try #require(try JSONSerialization.jsonObject(with: Data(contentsOf: url)) as? [String: Any])
        let components = try #require(document["components"] as? [String: Any])
        schemas = try #require(components["schemas"] as? [String: [String: Any]])
    }

    /// Eigenschaften eines Beispielwerts: Name → optional?
    private func fields(of value: Any) -> [String: Bool] {
        Dictionary(uniqueKeysWithValues: Mirror(reflecting: value).children.compactMap { child in
            child.label.map { ($0, Mirror(reflecting: child.value).displayStyle == .optional) }
        })
    }

    private func schema(_ name: String) throws -> (properties: [String: [String: Any]], required: Set<String>) {
        let schema = try #require(schemas[name], "Schema \(name) fehlt im Vertrag")
        return (schema["properties"] as? [String: [String: Any]] ?? [:], Set(schema["required"] as? [String] ?? []))
    }

    private func isNullable(_ property: [String: Any]) -> Bool {
        if let types = property["type"] as? [String] { return types.contains("null") }
        return property["nullable"] as? Bool ?? false
    }

    /// Antworttypen: Jedes Swift-Feld existiert; nicht-optionale Felder sind im Vertrag Pflicht und nie `null`.
    private func checkResponse(_ name: String, sample: Any) throws {
        let (properties, required) = try schema(name)
        for (field, optional) in fields(of: sample) {
            let property = try #require(properties[field], "\(name).\(field) fehlt im Vertrag")
            if !optional {
                #expect(required.contains(field) && !isNullable(property), "\(name).\(field) kann laut Vertrag fehlen oder null sein")
            }
        }
    }

    /// Anfragetypen: Jedes Swift-Feld existiert; jedes Pflichtfeld, das nicht `null` sein darf, wird immer gesendet.
    private func checkRequest(_ name: String, sample: Any) throws {
        let (properties, required) = try schema(name)
        let swiftFields = fields(of: sample)
        for field in swiftFields.keys {
            #expect(properties[field] != nil, "\(name).\(field) fehlt im Vertrag")
        }
        for field in required where !isNullable(properties[field] ?? [:]) {
            #expect(swiftFields[field] == false, "Pflichtfeld \(name).\(field) wird nicht immer gesendet")
        }
    }

    @Test("Tagesbesetzung: Übernahme, Konflikte und Anfrage")
    func staffing() throws {
        try checkResponse("StaffingCopyResult", sample: StaffingCopyResult(assignments: 1, rosters: 0, skipped: 0))
        try checkResponse("StaffingConflict", sample: StaffingConflict(userId: UUID(), kind: .double, text: "x", otherAssignmentId: UUID()))
        try checkRequest("StaffingCopyRequest", sample: try #require(StaffingCopy.request(.previousWeek, day: "2026-12-09", overwrite: false)))
    }

    @Test("Kalender: Kalender, Termine, Ebenen, Detail")
    func calendar() throws {
        let id = UUID()
        try checkResponse("CalendarResponse", sample: CalendarInfo(id: id, name: "Firma", color: "#0A6ED1", kind: "shared", canEdit: true))
        try checkResponse("CalendarOccurrence", sample: CalendarOccurrence(eventId: id, start: "2026-11-04T08:00:00", end: "2026-11-04T09:00:00",
                                                                           allDay: false, title: "x", calendarId: id, calendarName: "Firma",
                                                                           calendarColor: "#0A6ED1", canEdit: true))
        try checkResponse("PersonRef", sample: CalendarPerson(id: id, name: "x"))
        try checkResponse("CalendarLayerResponse", sample: CalendarLayer(key: "planning", name: "Baustellenplanung", color: "#E9730C", hidden: false))
        let item = CalendarOverlayItem(layer: "planning", id: id, title: "x", day: "2026-11-04", start: "2026-11-04T07:00:00", end: "2026-11-04T15:00:00",
                                       allDay: false, color: "#E9730C")
        try checkResponse("CalendarOverlayItem", sample: item)
        try checkResponse("CalendarOverlayResponse", sample: CalendarOverlay(from: "2026-11-01", to: "2026-11-30", items: [item]))
        try checkResponse("Holiday", sample: CalendarHoliday(date: "2026-11-01", name: "Allerheiligen"))
        let detail = CalendarEventDetail(id: id, calendarId: id, title: "x", allDay: false, start: "2026-11-04T08:00:00", end: "2026-11-04T09:00:00",
                                         recurrence: .none, canEdit: true, version: 1)
        try checkResponse("CalendarEventDetail", sample: detail)
        try checkResponse("RecurrenceRule", sample: CalendarRecurrence.none)
        try checkResponse("CalendarAttendee", sample: CalendarAttendee(userId: id, name: "x", response: "accepted"))
        try checkResponse("CalendarCategoryResponse", sample: CalendarCategory(id: id, name: "Besprechung", color: "#0064D9"))
    }

    @Test("Antworttypen")
    func responses() throws {
        let tokens = Samples.tokens()
        try checkResponse("TokenResponse", sample: tokens)
        try checkResponse("UserSummary", sample: tokens.user)
        try checkResponse("RefreshResponse", sample: try JSONCoding.decoder.decode(RefreshResponse.self, from: Data(Samples.refreshJSON(access: "a", refresh: "b").utf8)))
        try checkResponse("DeviceResponse", sample: try JSONCoding.decoder.decode(DeviceResponse.self, from: Data(Samples.deviceJSON(kind: "pool", status: "active").utf8)))
        try checkResponse("EnrollmentCodeResponse", sample: EnrollmentCodeResponse(code: "A", kind: .pool, deviceName: nil, expiresAt: Date(), link: nil))
        try checkResponse("ServerInfo", sample: ServerInfo(product: "EstrichONE", serverName: "x", serverVersion: "1", apiVersions: [],
                                                           minClientVersion: "1", authMethods: [], instanceEpoch: UUID(), setupRequired: false))
        try checkResponse("ModuleStateResponse", sample: AppModules.Response.Module(key: "calls", enabled: true, core: false))
        let ticket = try JSONCoding.decoder.decode(TicketDetail.self, from: Data("""
            {"summary":{"id":"01a00000-0000-7000-8000-000000000001","number":"T-2026-0001","title":"x","category":"sync","priority":"normal",
             "status":"new","reporterBlocked":false,"assigneeName":null,"createdAt":"2026-10-20T07:00:00Z","lastActivityAt":"2026-10-20T07:00:00Z"},
             "description":null,"resolution":null,"comments":[{"id":"01a00000-0000-7000-8000-000000000002","authorUserId":"01a00000-0000-7000-8000-000000000003",
             "authorName":null,"text":"x","isInternal":false,"createdAt":"2026-10-20T07:00:00Z"}]}
            """.utf8))
        try checkResponse("TicketDetail", sample: ticket)
        try checkResponse("TicketSummary", sample: ticket.summary)
        try checkResponse("TicketCommentDto", sample: ticket.comments[0])
        try checkResponse("DirectoryUser", sample: DirectoryUser(id: UUID(), displayName: "a", isActive: true))
        let teamsLink = TeamsLink(kind: "channel", displayName: nil, webUrl: "https://teams.microsoft.com/l/channel/x", appUrl: "msteams:/l/channel/x")
        try checkResponse("TeamsLinkResponse", sample: teamsLink)
        try checkResponse("BauakteTeamsResponse", sample: BauakteTeamsResponse(chatMode: .teams, link: teamsLink, canManage: true))
        let references = try JSONCoding.decoder.decode(CustomerReferences.self, from: Data("""
            {"id":"01a00000-0000-7000-8000-000000000001","name":"x","customerNumber":null,"deletable":true,"confirmText":"x","archived":false,
             "anonymized":false,"references":[{"kind":"bauakten","label":"Bauakte","count":1,"link":null,"items":[{"id":"01a00000-0000-7000-8000-000000000002","text":"x","link":null}]}]}
            """.utf8))
        try checkResponse("CustomerReferencesResponse", sample: references)
        try checkResponse("CustomerReference", sample: references.references[0])
        try checkResponse("CustomerReferenceItem", sample: references.references[0].items[0])
        let portal = try JSONCoding.decoder.decode(PortalSiteDetail.self, from: Data(PortalTests.detailJSON.utf8))
        try checkResponse("PortalSiteDetail", sample: portal)
        try checkResponse("PortalSite", sample: portal.site)
        try checkResponse("PortalAreas", sample: portal.site.areas)
        try checkResponse("PortalAppointment", sample: portal.appointments[0])
        try checkResponse("PortalContact", sample: portal.contacts[0])
        try checkResponse("PortalFile", sample: portal.plans[0])
        try checkResponse("PortalMessage", sample: portal.messages[0])
        try checkResponse("PortalProfile", sample: try JSONCoding.decoder.decode(PortalProfile.self, from: Data(
            #"{"companyName":"a","subcontractorName":"b","trade":null,"displayName":"c","map":{"tileUrl":"t","attribution":"a","maxZoom":19},"hasLogo":true}"#.utf8)))
        try checkResponse("UserSummary", sample: UserSummary(id: UUID(), displayName: "a", userName: "a", email: nil, isPortalUser: true))
        try checkResponse("BauakteHistoryEntry", sample: try JSONCoding.decoder.decode(BauakteHistoryEntry.self, from: Data("""
            {"at":"2026-10-20T07:00:00.0000000+00:00","action":"bauakte.created","actorUserId":null,"actorName":null,"text":"x"}
            """.utf8)))
        // Materialanforderungen und Artikelauswahl.
        let request = try JSONCoding.decoder.decode(MaterialRequest.self, from: Data(MaterialRequestTests.requestJSON.utf8))
        try checkResponse("MaterialRequestResponse", sample: request)
        try checkResponse("MaterialRequestLineResponse", sample: request.lines[0])
        let catalog = try JSONCoding.decoder.decode(OrderCatalog.self, from: Data(MaterialRequestTests.catalogJSON.utf8))
        try checkResponse("OrderCatalogResponse", sample: catalog)
        try checkResponse("OrderSupplierOption", sample: OrderSupplier(id: UUID(), name: "x"))
        try checkResponse("OrderArticle", sample: catalog.articles[0])
    }

    @Test("Anfragetypen")
    func requests() throws {
        try checkRequest("LoginRequest", sample: LoginRequest(login: "a", password: "b", client: "ios", clientName: nil, twoFactorCode: "123456"))
        try checkRequest("RefreshRequest", sample: RefreshRequest(refreshToken: "a", deviceSignature: nil))
        try checkRequest("ChangePasswordRequest", sample: ChangePasswordRequest(currentPassword: "a", newPassword: "b"))
        try checkRequest("RegisterDeviceRequest", sample: RegisterDeviceRequest(name: "a", platform: "ios", kind: .pool, publicKey: "k",
                                                                                model: nil, osVersion: nil, appVersion: nil, enrollmentCode: nil))
        try checkRequest("CreateEnrollmentCodeRequest", sample: CreateEnrollmentCodeRequest(kind: .pool, deviceName: nil))
        try checkRequest("PortalMessageRequest", sample: PortalMessageRequest(text: "x"))
        try checkRequest("AttachDeviceRequest", sample: AttachDeviceRequest(deviceId: UUID(), signature: "s"))
    }

    @Test("Aufzählungswerte stimmen mit dem Vertrag überein")
    func enums() throws {
        let kinds = try #require(schemas["DeviceKind"]?["enum"] as? [String])
        #expect(Set(kinds) == Set(DeviceKind.allCases.map(\.rawValue)))
        let statuses = try #require(schemas["DeviceStatus"]?["enum"] as? [String])
        #expect(Set(statuses) == ["pending", "active", "locked", "retired"])
        let ticketStatus = try #require(schemas["TicketStatus"]?["enum"] as? [String])
        #expect(Set(ticketStatus) == Set(TicketStatus.allCases.map(\.rawValue)))
        let ticketCategory = try #require(schemas["TicketCategory"]?["enum"] as? [String])
        #expect(Set(ticketCategory) == Set(TicketCategory.allCases.map(\.rawValue)))
        let bauakteStatus = try #require(schemas["BauakteStatus"]?["enum"] as? [String])
        #expect(Set(bauakteStatus) == Set(BauakteStatus.allCases.map(\.rawValue)))
        let bauaktePhase = try #require(schemas["BauaktePhase"]?["enum"] as? [String])
        #expect(Set(bauaktePhase) == Set(BauaktePhase.allCases.map(\.rawValue)))
        let fuelKinds = try #require(schemas["FuelItemKind"]?["enum"] as? [String])
        #expect(Set(fuelKinds) == Set(FuelItemKind.allCases.map(\.rawValue)))
        let fuelUses = try #require(schemas["FuelItemUse"]?["enum"] as? [String])
        #expect(Set(fuelUses) == Set(FuelItemUse.allCases.map(\.rawValue)))
        // Aufgaben und Mängel laufen nur über den Sync (kein REST-Schema); ihre Werte prüft der Live-Test.
    }
}

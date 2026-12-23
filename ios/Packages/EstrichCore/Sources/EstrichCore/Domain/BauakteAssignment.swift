import Foundation

/// Bauakte aus einer Serverantwort (`GET bauakten`, `GET bauakten/{id}`) mit der Angabe, ob man ihr zugeteilt ist.
/// Alle sehen alle Bauakten; auf dem Gerät liegen aber nur die zugeteilten (Datenmenge, Offline-Speicher) – die übrigen
/// zeigt die App online als Kopf mit „Mich als Beteiligten eintragen“.
public struct RemoteBauakte: Identifiable, Equatable, Sendable {
    public let bauakte: Bauakte
    /// Zuständig, als Beteiligter eingetragen oder eingeplant (Einsatz, Kolonne).
    public let isAssigned: Bool
    /// Darf ändern (zugeteilt oder „Alle Bauakten bearbeiten“). Ältere Server ohne Angabe: `true`.
    public let canEdit: Bool

    public var id: UUID { bauakte.id }

    public init?(remote data: JSONValue) {
        guard let id = data["id"]?.string.flatMap(UUID.init(uuidString:)) else { return nil }
        bauakte = Bauakte(LocalEntity(type: .bauakte, id: id, data: data, syncState: .synced))
        isAssigned = data["isAssigned"]?.bool ?? false
        canEdit = data["canEdit"]?.bool ?? true
    }
}

/// Hinweis-Streifen „Nur ansehen“ – gleicher Wortlaut auf allen Plattformen.
public enum BauakteViewOnly {
    public static let banner = "Nur ansehen: Tragen Sie sich als Beteiligter ein, um zu bearbeiten."
    public static let join = "Mich als Beteiligten eintragen"
    public static let leave = "Als Beteiligter austragen"

    /// Verständliche Meldung zu einer abgelehnten Operation bzw. Antwort mit Code BAUAKTE_NOT_ASSIGNED.
    public static func message(forCode code: String?) -> String? {
        code == BauakteNotAssignedError.code
            ? "Nicht übertragen: Sie sind dieser Bauakte nicht (mehr) zugeteilt. Tragen Sie sich als Beteiligter ein und senden Sie die Änderung erneut."
            : nil
    }
}

/// „Meine Baustellen“: Bauakten, für die man zuständig oder als Beteiligter eingetragen ist. Die Zuständigkeit steht in der Bauakte
/// selbst, die Beteiligung liefert der Server; der letzte Stand liegt für unterwegs auf dem Gerät.
public struct MySites: Sendable {
    static let key = "my_bauakten"
    public let store: LocalStore

    public init(store: LocalStore) { self.store = store }

    public func cached() async -> Set<UUID> {
        guard let value = (try? await store.meta(Self.key)) ?? nil else { return [] }
        return Set(value.split(separator: ",").compactMap { UUID(uuidString: String($0)) })
    }

    /// Frisch vom Server; ohne Verbindung und bei älteren Servern der letzte Stand.
    public func load(using client: AuthorizedClient?) async -> Set<UUID> {
        guard let client, let ids = try? await client.myBauakteIds() else { return await cached() }
        try? await store.setMeta(Self.key, ids.map(\.key).joined(separator: ","))
        return Set(ids)
    }

    public static func contains(_ bauakte: Bauakte, userId: UUID?, memberOf: Set<UUID>) -> Bool {
        (userId != nil && bauakte.responsibleUserId == userId) || memberOf.contains(bauakte.id)
    }
}

extension AuthorizedClient {
    /// IDs der Bauakten, für die man zuständig oder als Beteiligter eingetragen ist.
    public func myBauakteIds() async throws(APIError) -> [UUID] {
        let data: JSONValue = try await get("bauakten/mine")
        return (data["ids"]?.array ?? []).compactMap { $0.string.flatMap(UUID.init(uuidString:)) }
    }

    /// Alle sichtbaren Bauakten ohne Suche, seitenweise geladen (höchstens 2.000).
    public func allOnlineBauakten(includeOld: Bool) async throws(APIError) -> [RemoteBauakte] {
        var items: [RemoteBauakte] = []
        var cursor: String?
        for _ in 0..<20 {
            var query = [URLQueryItem(name: "limit", value: "100"), URLQueryItem(name: "status", value: includeOld ? "all" : "active")]
            if let cursor { query.append(URLQueryItem(name: "cursor", value: cursor)) }
            let page: JSONValue = try await get("bauakten", query: query)
            items += (page["items"]?.array ?? []).compactMap(RemoteBauakte.init(remote:))
            cursor = page["nextCursor"]?.string
            if cursor == nil { break }
        }
        return items
    }

    /// Suche über alle sichtbaren Bauakten (auch nicht zugeteilte), neueste Änderung zuerst.
    public func onlineBauakten(search: String?, includeOld: Bool = false, limit: Int = 50) async throws(APIError) -> [RemoteBauakte] {
        var query = [URLQueryItem(name: "limit", value: String(limit)), URLQueryItem(name: "status", value: includeOld ? "all" : "active")]
        if let search = search?.trimmingCharacters(in: .whitespaces), !search.isEmpty {
            query.append(URLQueryItem(name: "search", value: search))
        }
        let page: JSONValue = try await get("bauakten", query: query)
        return (page["items"]?.array ?? []).compactMap(RemoteBauakte.init(remote:))
    }

    /// Kopf einer Bauakte online (auch wenn sie nicht auf dem Gerät liegt).
    public func onlineBauakte(_ id: UUID) async throws(APIError) -> RemoteBauakte? {
        let data: JSONValue = try await get("bauakten/\(id.key)")
        return RemoteBauakte(remote: data)
    }

    /// „Als Beteiligter austragen“ (nicht als zuständige Person). Danach mit `SyncEngine.synchronize(includeScope: true)` abgleichen.
    public func leaveBauakte(_ bauakteId: UUID) async throws(APIError) {
        let _: JSONValue = try await send(APIRequest(method: "DELETE", path: "bauakten/\(bauakteId.key)/members/me"))
    }
}

import Foundation

/// Eingaben der Schnellanlage (09). Pflicht ist nur die Bezeichnung.
public struct NewBauakte: Sendable {
    public var title: String
    public var street: String?
    public var postalCode: String?
    public var city: String?
    public var latitude: Double?
    public var longitude: Double?
    public var description: String?
    /// „Hinweise und Zugang“ (höchstens 3000 Zeichen).
    public var siteNotes: String?
    public var customerId: UUID?
    public var template: BauakteTemplate
    /// Werte des Bauvorhabens (Fläche, Estrichart, Aufbau …).
    public var project: BauakteProject
    /// Geplanter Zeitraum im Format `JJJJ-MM-TT`.
    public var plannedStart: String?
    public var plannedEnd: String?
    /// Werte aus dem Formular-Schema (inkl. `custom`); hat Vorrang vor `project`.
    public var projectData: [String: JSONValue]?

    public init(title: String, street: String? = nil, postalCode: String? = nil, city: String? = nil, latitude: Double? = nil,
                longitude: Double? = nil, description: String? = nil, customerId: UUID? = nil, template: BauakteTemplate = .standard,
                project: BauakteProject = BauakteProject(), plannedStart: String? = nil, plannedEnd: String? = nil,
                projectData: [String: JSONValue]? = nil, siteNotes: String? = nil) {
        self.siteNotes = siteNotes
        self.projectData = projectData
        self.project = project
        self.plannedStart = plannedStart
        self.plannedEnd = plannedEnd
        self.title = title
        self.street = street
        self.postalCode = postalCode
        self.city = city
        self.latitude = latitude
        self.longitude = longitude
        self.description = description
        self.customerId = customerId
        self.template = template
    }
}

/// Neuer Kunde, direkt bei der Anlage einer Bauakte erfasst (offline möglich, `contact.create`).
public struct NewCustomer: Sendable, Equatable {
    public var name: String
    public var isCompany: Bool
    public var phone: String?
    public var email: String?
    public var street: String?
    public var postalCode: String?
    public var city: String?

    public init(name: String = "", isCompany: Bool = false, phone: String? = nil, email: String? = nil, street: String? = nil,
                postalCode: String? = nil, city: String? = nil) {
        self.name = name
        self.isCompany = isCompany
        self.phone = phone
        self.email = email
        self.street = street
        self.postalCode = postalCode
        self.city = city
    }

    /// Prüft die Eingaben wie der Server, damit nichts erst bei der Übertragung abgelehnt wird.
    public func validate() throws(BauakteError) {
        let name = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !name.isEmpty else { throw .customerNameRequired }
        guard name.count <= 200 else { throw .tooLong("Name") }
        if let email = email?.trimmingCharacters(in: .whitespacesAndNewlines), !email.isEmpty {
            let parts = email.split(separator: "@", omittingEmptySubsequences: false)
            guard parts.count == 2, !parts[0].isEmpty, parts[1].contains("."), !email.contains(" "), email.count <= 320 else {
                throw .invalidEmail
            }
        }
        if let phone, phone.count > 50 { throw .tooLong("Telefon") }
        if let street, street.count > 200 { throw .tooLong("Straße") }
        if let postalCode, postalCode.count > 10 { throw .tooLong("PLZ") }
        if let city, city.count > 100 { throw .tooLong("Ort") }
    }
}

public enum BauakteError: Error, Equatable, Sendable {
    case titleRequired
    case textRequired
    case customerNameRequired
    case nameRequired
    case invalidEmail
    case tooLong(String)
    case cancellationReasonRequired
    case invalidPeriod
    case storage
    /// „Nur Ansicht“: Server länger nicht erreichbar, Ändern gesperrt.
    case readOnly
    /// Bauakte nicht zugeteilt: nur ansehen.
    case notAssigned

    /// Fehler beim lokalen Speichern: „Nur Ansicht“ verständlich melden, sonst allgemein.
    public static func from(_ error: any Error) -> BauakteError {
        if let error = error as? BauakteError { return error }
        if error is BauakteNotAssignedError { return .notAssigned }
        return error is ReadOnlyModeError ? .readOnly : .storage
    }

    public var message: String {
        switch self {
        case .titleRequired: "Bitte eine Bezeichnung eingeben."
        case .invalidPeriod: "Das geplante Ende liegt vor dem Beginn."
        case .textRequired: "Bitte einen Text eingeben."
        case .customerNameRequired: "Bitte den Namen des Kunden eingeben."
        case .nameRequired: "Bitte einen Namen eingeben."
        case .invalidEmail: "Die E-Mail-Adresse ist ungültig."
        case let .tooLong(field): "Die Angabe „\(field)“ ist zu lang."
        case .cancellationReasonRequired: "Bitte einen Stornogrund angeben."
        case .storage: "Die Daten konnten auf diesem Gerät nicht gespeichert werden."
        case .readOnly: ReadOnlyModeError.message
        case .notAssigned: BauakteNotAssignedError.message
        }
    }
}

/// Fachliche Aktionen der App auf dem lokalen Stand (lokal zuerst, Synchronisation folgt).
public struct BauakteService: Sendable {
    public let store: LocalStore
    public let files: FileVault
    public let userId: UUID
    private let now: @Sendable () -> Date

    /// Aktuelle Zeit (im Test steuerbar); auch für Erweiterungen in anderen Dateien.
    func currentDate() -> Date { now() }

    public init(store: LocalStore, files: FileVault, userId: UUID, now: @escaping @Sendable () -> Date = Date.init) {
        self.store = store
        self.files = files
        self.userId = userId
        self.now = now
    }

    // MARK: Bauakten

    /// Bauakten, optional gefiltert: Nummer, Bauvorhaben, Adresse und zusätzlich der Kunde (Name, Kundennummer, Ort),
    /// damit die Suche nach „K-1088“ oder „Schneider“ auch die Baustellen des Kunden findet.
    public func bauakten(search: String? = nil) async throws -> [Bauakte] {
        let direct = try await store.entities(.bauakte, search: search).map(Bauakte.init)
        guard let term = search?.trimmingCharacters(in: .whitespaces), !term.isEmpty else { return direct }
        let customers = Set(try await store.entities(.contact, search: term).map(\.id))
        guard !customers.isEmpty else { return direct }
        let found = Set(direct.map(\.id))
        let viaCustomer = try await store.entities(.bauakte).map(Bauakte.init)
            .filter { bauakte in bauakte.customerId.map(customers.contains) == true && !found.contains(bauakte.id) }
        return direct + viaCustomer
    }

    public func bauakte(_ id: UUID) async throws -> Bauakte? {
        try await store.entity(.bauakte, id).map(Bauakte.init)
    }

    /// Legt eine Bauakte lokal an (eine Transaktion: Datensatz + Outbox). Die Nummer vergibt der Server.
    /// Mit `newCustomer` wird zuerst der Kunde angelegt und verknüpft; seine Anlage steht in der Outbox vor der Bauakte.
    @discardableResult
    public func create(_ input: NewBauakte, newCustomer: NewCustomer? = nil) async throws(BauakteError) -> UUID {
        let title = input.title.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !title.isEmpty else { throw .titleRequired }
        if let start = input.plannedStart, let end = input.plannedEnd, end < start { throw .invalidPeriod }
        var input = input
        if let newCustomer {
            input.customerId = try await createCustomer(newCustomer)
        }
        let id = UUID.v7(now: now())
        func clean(_ text: String?) -> JSONValue {
            JSONValue(text.flatMap { $0.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? nil : $0.trimmingCharacters(in: .whitespacesAndNewlines) })
        }
        let payload: [String: JSONValue] = [
            "title": .string(title), "street": clean(input.street), "postalCode": clean(input.postalCode), "city": clean(input.city),
            "latitude": JSONValue(input.latitude), "longitude": JSONValue(input.longitude), "description": clean(input.description),
            "customerId": JSONValue(input.customerId), "templateKey": .string(input.template.rawValue),
            "project": input.projectData.map { JSONValue.object($0) } ?? (input.project.isEmpty ? .null : input.project.json),
            "plannedStart": JSONValue(input.plannedStart), "plannedEnd": JSONValue(input.plannedEnd),
            "siteNotes": JSONValue(FreeText.clean(input.siteNotes).map { String($0.prefix(Bauakte.maxSiteNotesLength)) }),
        ]
        let timestamp = JSONValue.string(APIDate.format(now()))
        let local = JSONValue.object(payload).merging([
            "id": JSONValue(id), "number": .null, "status": .string(BauakteStatus.planned.rawValue),
            "responsibleUserId": JSONValue(userId), "createdByUserId": JSONValue(userId), "createdAt": timestamp, "updatedAt": timestamp,
            "version": 0,
        ])
        do {
            try await store.create(.bauakte, id: id, data: local, payload: payload)
            try await markOpened(id)
            if let customer = input.customerId {
                try await remember(customer, key: "recent_customers")
            }
        } catch {
            throw .from(error)
        }
        return id
    }

    /// Status ändern über den groben Status (älterer Weg); setzt die passende Phase.
    public func changeStatus(_ status: BauakteStatus, reason: String? = nil, of id: UUID) async throws(BauakteError) {
        try await changePhase(BauaktePhase(status: status), reason: reason, of: id)
    }

    /// Phase ändern; Stornieren verlangt eine Begründung (wie im Büro). Offline möglich, der Server prüft Konflikte. Der grobe
    /// Status geht mit, damit ein älterer Server die Änderung ebenfalls versteht.
    public func changePhase(_ phase: BauaktePhase, reason: String? = nil, of id: UUID) async throws(BauakteError) {
        let reason = reason?.trimmingCharacters(in: .whitespacesAndNewlines)
        if phase == .cancelled, reason?.isEmpty ?? true { throw .cancellationReasonRequired }
        do {
            try await store.setStatus(phase.status.rawValue, phase: phase.rawValue,
                                      reason: phase == .cancelled ? reason.map { String($0.prefix(500)) } : nil, of: id)
        } catch {
            throw .from(error)
        }
    }

    /// Werte des Bauvorhabens ändern (`bauakte.update` mit dem ganzen Objekt `project`).
    public func updateProject(_ project: BauakteProject, of id: UUID) async throws(BauakteError) {
        do {
            try await store.update(.bauakte, id: id, changes: ["project": project.json])
        } catch {
            throw .from(error)
        }
    }

    /// Basisdaten in einem Vorgang ändern: „Hinweise und Zugang“ (`siteNotes`) und, falls geändert, die Werte des
    /// Bauvorhabens (`project` als ganzes Objekt, sonst `nil`). Wird der Text geändert, entfällt ein noch getrennt
    /// gespeichertes „Zugang / Besonderheiten“ (ältere Server), damit nichts doppelt steht. Ohne Änderung geschieht
    /// nichts (Ergebnis `false`).
    @discardableResult
    /// `remarks`: Bemerkungen (Feld `description`); `nil` lässt sie unverändert, ein leerer Text löscht sie.
    public func updateBasics(of bauakte: Bauakte, siteNotes: String?, project: JSONValue? = nil, remarks: String? = nil) async throws(BauakteError) -> Bool {
        let notes = FreeText.clean(siteNotes).map { String($0.prefix(Bauakte.maxSiteNotesLength)) }
        var changes: [String: JSONValue] = [:]
        if let project { changes["project"] = project }
        if let remarks {
            let cleaned = FreeText.clean(remarks).map { String($0.prefix(Bauakte.maxRemarksLength)) }
            if cleaned != FreeText.clean(bauakte.description) { changes["description"] = JSONValue(cleaned) }
        }
        if notes != bauakte.siteNotesAndAccess {
            changes["siteNotes"] = JSONValue(notes)
            if bauakte.project.siteAccess != nil {
                var data = (project ?? .object(bauakte.projectData)).object ?? [:]
                data["siteAccess"] = .null
                changes["project"] = .object(data)
            }
        }
        guard !changes.isEmpty else { return false }
        do {
            try await store.update(.bauakte, id: bauakte.id, changes: changes)
        } catch {
            throw .from(error)
        }
        return true
    }

    /// „Erstbegehung nicht erforderlich“ vermerken (Begründung optional, höchstens 500 Zeichen). Offline möglich;
    /// Name und Zeitpunkt setzt der Server bei der Übertragung.
    public func waiveInitialInspection(of id: UUID, reason: String? = nil) async throws(BauakteError) {
        let reason = reason?.trimmingCharacters(in: .whitespacesAndNewlines)
        if let reason, reason.count > 500 { throw .tooLong("Begründung") }
        do {
            try await store.update(.bauakte, id: id, changes: [
                "initialInspectionWaived": true, "initialInspectionWaivedReason": JSONValue(reason?.isEmpty == false ? reason : nil),
            ])
        } catch {
            throw .from(error)
        }
    }

    /// Vermerk aufheben: Die Erstbegehung gilt wieder als offen.
    public func resumeInitialInspection(of id: UUID) async throws(BauakteError) {
        do {
            try await store.update(.bauakte, id: id, changes: ["initialInspectionWaived": false, "initialInspectionWaivedReason": .null])
        } catch {
            throw .from(error)
        }
    }

    public func update(_ id: UUID, changes: [String: JSONValue]) async throws {
        try await store.update(.bauakte, id: id, changes: changes)
    }

    public func similar(to candidate: DuplicateFinder.Candidate) async throws -> [Bauakte] {
        DuplicateFinder.matches(candidate, in: try await bauakten())
    }

    // MARK: Kunden

    public func contacts(search: String? = nil) async throws -> [Contact] {
        try await store.entities(.contact, search: search).map(Contact.init).sorted { $0.name.localizedCompare($1.name) == .orderedAscending }
    }

    /// Aktive Kunden für Auswahllisten (Bauaktenanlage, Kundensuche); archivierte nur in der Kartei auf Wunsch.
    public func activeContacts(search: String? = nil) async throws -> [Contact] {
        try await contacts(search: search).filter { !$0.isArchived }
    }

    public func contact(_ id: UUID) async throws -> Contact? {
        try await store.entity(.contact, id).map(Contact.init)
    }

    /// Legt einen Kunden lokal an (`contact.create`). Die Kundennummer vergibt später das Büro.
    @discardableResult
    public func createCustomer(_ input: NewCustomer) async throws(BauakteError) -> UUID {
        try input.validate()
        func clean(_ text: String?) -> JSONValue {
            let trimmed = text?.trimmingCharacters(in: .whitespacesAndNewlines)
            return JSONValue(trimmed?.isEmpty == false ? trimmed : nil)
        }
        let id = UUID.v7(now: now())
        let payload: [String: JSONValue] = [
            "name": .string(input.name.trimmingCharacters(in: .whitespacesAndNewlines)), "kind": .string(input.isCompany ? "company" : "person"),
            "phone": clean(input.phone), "email": clean(input.email), "street": clean(input.street),
            "postalCode": clean(input.postalCode), "city": clean(input.city),
        ]
        let local = JSONValue.object(payload).merging(["id": JSONValue(id), "customerNumber": .null, "notes": .null, "version": 0])
        do {
            try await store.create(.contact, id: id, data: local, payload: payload)
            try await remember(id, key: "recent_customers")
        } catch {
            throw .from(error)
        }
        return id
    }

    /// Ordnet einer bestehenden Bauakte einen Kunden zu (feldweise Änderung `customerId`).
    public func assignCustomer(_ customerId: UUID?, to bauakteId: UUID) async throws {
        try await store.update(.bauakte, id: bauakteId, changes: ["customerId": JSONValue(customerId)])
        if let customerId { try await remember(customerId, key: "recent_customers") }
    }

    /// Mögliche Dubletten beim Erfassen eines neuen Kunden: gleicher Name (ohne Groß-/Kleinschreibung, Leerzeichen),
    /// gleiche Telefonnummer oder E-Mail.
    public func similarCustomers(to input: NewCustomer) async throws -> [Contact] {
        func normalized(_ text: String?) -> String {
            (text ?? "").lowercased().split(whereSeparator: { $0 == " " }).joined(separator: " ")
        }
        func digits(_ text: String?) -> String { (text ?? "").filter(\.isNumber) }
        let name = normalized(input.name)
        let phone = digits(input.phone)
        let email = normalized(input.email)
        guard name.count >= 3 || phone.count >= 6 || !email.isEmpty else { return [] }
        return try await contacts().filter { contact in
            (name.count >= 3 && (normalized(contact.name) == name || normalized(contact.name).contains(name)))
                || (phone.count >= 6 && digits(contact.phone).hasSuffix(phone))
                || (!email.isEmpty && normalized(contact.email) == email)
        }
    }

    /// Die drei zuletzt bei einer Anlage gewählten Kunden (09, Abschnitt 2: Chips „Zuletzt“).
    public func recentCustomers() async throws -> [Contact] {
        var result: [Contact] = []
        for id in try await ids(forKey: "recent_customers") {
            if let contact = try await contact(id) { result.append(contact) }
        }
        return Array(result.prefix(3))
    }

    // MARK: Zuletzt geöffnet (Startseite „Heute“)

    public func markOpened(_ id: UUID) async throws {
        try await remember(id, key: "recent_bauakten")
    }

    public func recentBauakten(limit: Int = 5) async throws -> [Bauakte] {
        var result: [Bauakte] = []
        for id in try await ids(forKey: "recent_bauakten") {
            if let bauakte = try await bauakte(id) { result.append(bauakte) }
            if result.count == limit { break }
        }
        return result
    }

    private func ids(forKey key: String) async throws -> [UUID] {
        guard let text = try await store.meta(key), case let .array(values) = try JSONValue.decode(text) else { return [] }
        return values.compactMap { $0.string.flatMap(UUID.init(uuidString:)) }
    }

    func remember(_ id: UUID, key: String) async throws {
        var ids = try await ids(forKey: key).filter { $0 != id }
        ids.insert(id, at: 0)
        try await store.setMeta(key, try JSONValue.array(ids.prefix(10).map { JSONValue($0) }).encoded())
    }

    // MARK: Notizen

    public func notes(of bauakteId: UUID) async throws -> [Note] {
        try await store.entities(.note, parent: bauakteId).map(Note.init)
            .sorted { ($0.isPinned ? 1 : 0, $0.createdAt ?? .distantPast) > ($1.isPinned ? 1 : 0, $1.createdAt ?? .distantPast) }
    }

    @discardableResult
    public func addNote(_ text: String, to bauakteId: UUID) async throws(BauakteError) -> UUID {
        let text = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { throw .textRequired }
        let id = UUID.v7(now: now())
        let payload: [String: JSONValue] = ["bauakteId": JSONValue(bauakteId), "text": .string(text)]
        let local = JSONValue.object(payload).merging([
            "id": JSONValue(id), "authorUserId": JSONValue(userId), "isPinned": false, "color": .null,
            "createdAt": .string(APIDate.format(now())), "editedAt": .null, "version": 0,
        ])
        do {
            try await store.create(.note, id: id, data: local, payload: payload)
        } catch {
            throw .from(error)
        }
        return id
    }

    // MARK: Aufgaben und Mängel

    public func workItems(of bauakteId: UUID) async throws -> [WorkItem] {
        Self.ordered(try await store.entities(.workItem, parent: bauakteId).map(WorkItem.init))
    }

    /// Reiter „Aufgaben“: mir zugewiesen oder von mir angelegt und ohne Zuständigen.
    public func myWorkItems(includeDone: Bool = false) async throws -> [WorkItem] {
        Self.ordered(try await store.entities(.workItem).map(WorkItem.init).filter { item in
            (includeDone || !item.isDone)
                && (item.assigneeUserId == userId || (item.assigneeUserId == nil && item.createdByUserId == userId))
        })
    }

    /// Offen vor erledigt, dann nach Fälligkeit (ohne Datum zuletzt), dann Titel.
    static func ordered(_ items: [WorkItem]) -> [WorkItem] {
        items.sorted { a, b in
            if a.isDone != b.isDone { return !a.isDone }
            switch (a.dueDate, b.dueDate) {
            case let (x?, y?) where x != y: return x < y
            case (_?, nil): return true
            case (nil, _?): return false
            default: return a.title.localizedCompare(b.title) == .orderedAscending
            }
        }
    }

    @discardableResult
    public func addWorkItem(_ input: NewWorkItem) async throws(BauakteError) -> UUID {
        let title = input.title.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !title.isEmpty else { throw .titleRequired }
        let id = UUID.v7(now: now())
        let description = input.description?.trimmingCharacters(in: .whitespacesAndNewlines)
        let payload: [String: JSONValue] = [
            "bauakteId": JSONValue(input.bauakteId), "kind": .string(input.kind.rawValue), "title": .string(title),
            "description": JSONValue(description?.isEmpty == false ? description : nil), "dueDate": JSONValue(input.dueDate),
            "assigneeUserId": JSONValue(input.assigneeUserId),
        ]
        let timestamp = JSONValue.string(APIDate.format(now()))
        let local = JSONValue.object(payload).merging([
            "id": JSONValue(id), "status": .string(WorkItemStatus.open.rawValue), "createdByUserId": JSONValue(userId),
            "completedAt": .null, "updatedAt": timestamp, "version": 0,
        ])
        do {
            try await store.create(.workItem, id: id, data: local, payload: payload)
        } catch {
            throw .from(error)
        }
        return id
    }

    public func setStatus(_ status: WorkItemStatus, of itemId: UUID) async throws {
        try await store.update(.workItem, id: itemId, changes: ["status": .string(status.rawValue)])
    }

    // MARK: Verzeichnis (für Namen offline zwischengespeichert)

    public func cachedDirectory() async throws -> [DirectoryUser] {
        guard let text = try await store.meta("directory") else { return [] }
        let users = (try? JSONCoding.decoder.decode([DirectoryUser].self, from: Data(text.utf8))) ?? []
        PersonName.register(users.map(\.displayName))
        return users
    }

    public func saveDirectory(_ users: [DirectoryUser]) async throws {
        PersonName.register(users.map(\.displayName))
        let data = try JSONCoding.encoder.encode(users)
        try await store.setMeta("directory", String(decoding: data, as: UTF8.self))
    }

    // MARK: Fotos

    public func files(of bauakteId: UUID) async throws -> [FileItem] {
        try await store.entities(.file, parent: bauakteId).map(FileItem.init)
    }

    /// Speichert ein Foto **zuerst** verschlüsselt auf dem Gerät, dann Ankündigung und Upload-Warteschlange
    /// (09, Abschnitt 5, Schritt 3). Erst danach gilt es als gespeichert.
    @discardableResult
    public func addPhoto(_ jpeg: Data, to bauakteId: UUID?, capturedAt: Date, latitude: Double? = nil, longitude: Double? = nil,
                         contentType: String = "image/jpeg", caption: String? = nil) async throws -> UUID {
        let fileExtension = contentType == "image/png" ? "png" : (contentType == "image/heic" ? "heic" : "jpg")
        return try await addMedia(jpeg, kind: "photo", prefix: "Foto", fileExtension: fileExtension, to: bauakteId, capturedAt: capturedAt,
                                  latitude: latitude, longitude: longitude, contentType: contentType, caption: caption)
    }

    /// Video (MP4 oder QuickTime): wie Fotos zuerst verschlüsselt auf dem Gerät, dann Ankündigung und Upload in Teilen.
    @discardableResult
    public func addVideo(_ movie: Data, to bauakteId: UUID?, capturedAt: Date, contentType: String = "video/mp4",
                         caption: String? = nil, durationSeconds: Double? = nil) async throws -> UUID {
        try await addMedia(movie, kind: "video", prefix: "Video", fileExtension: contentType == "video/quicktime" ? "mov" : "mp4",
                           to: bauakteId, capturedAt: capturedAt, latitude: nil, longitude: nil, contentType: contentType, caption: caption,
                           durationSeconds: durationSeconds)
    }

    private func addMedia(_ content: Data, kind: String, prefix: String, fileExtension: String, to bauakteId: UUID?, capturedAt: Date,
                          latitude: Double?, longitude: Double?, contentType: String, caption: String?,
                          durationSeconds: Double? = nil) async throws -> UUID {
        let id = UUID.v7(now: now())
        let sha = try files.store(content, for: id)
        let stamp = Self.fileNameFormatter.string(from: capturedAt)
        var payload: [String: JSONValue] = [
            "bauakteId": JSONValue(bauakteId), "kind": .string(kind), "originalName": .string("\(prefix)_\(stamp).\(fileExtension)"),
            "contentType": .string(contentType), "sizeBytes": .number(Double(content.count)), "sha256": .string(sha),
            "capturedAt": .string(APIDate.format(capturedAt)), "latitude": JSONValue(latitude), "longitude": JSONValue(longitude),
            "caption": JSONValue(Self.cleanCaption(caption)),
        ]
        // Videolänge (Sekunden) für Anzeige und Bauakte-PDF; ältere Server ignorieren die Angabe.
        if let durationSeconds, durationSeconds > 0 { payload["durationSeconds"] = .number(durationSeconds.rounded()) }
        let local = JSONValue.object(payload).merging([
            "id": JSONValue(id), "state": "awaitingUpload", "uploadedByUserId": JSONValue(userId),
            "createdAt": .string(APIDate.format(now())), "version": 0,
        ])
        do {
            try await store.create(.file, id: id, data: local, payload: payload, operation: "file.announce")
            try await store.enqueueUpload(fileId: id, size: Int64(content.count), sha256: sha, contentType: contentType)
        } catch {
            files.remove(id)
            throw error
        }
        return id
    }

    /// Legt ein Dokument (z. B. einen Scan als PDF) zuerst verschlüsselt auf dem Gerät ab, dann Ankündigung mit Titel
    /// und Dokumentart und Upload wie bei Fotos – offline möglich.
    @discardableResult
    public func addDocument(_ content: Data, title: String, category: DocumentCategory, to bauakteId: UUID,
                            contentType: String = "application/pdf") async throws(BauakteError) -> UUID {
        let title = title.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !title.isEmpty else { throw .titleRequired }
        guard title.count <= 500 else { throw .tooLong("Titel") }
        let id = UUID.v7(now: now())
        let sha: String
        do {
            sha = try files.store(content, for: id)
        } catch {
            throw .from(error)
        }
        let fileExtension = contentType == "application/pdf" ? "pdf" : (contentType == "image/png" ? "png" : "jpg")
        let payload: [String: JSONValue] = [
            "bauakteId": JSONValue(bauakteId), "kind": "document", "originalName": .string("\(Self.fileName(for: title)).\(fileExtension)"),
            "contentType": .string(contentType), "sizeBytes": .number(Double(content.count)), "sha256": .string(sha),
            "capturedAt": .string(APIDate.format(now())), "caption": .string(title), "category": .string(category.rawValue),
        ]
        let local = JSONValue.object(payload).merging([
            "id": JSONValue(id), "state": "awaitingUpload", "uploadedByUserId": JSONValue(userId),
            "createdAt": .string(APIDate.format(now())), "version": 0,
        ])
        do {
            try await store.create(.file, id: id, data: local, payload: payload, operation: "file.announce")
            try await store.enqueueUpload(fileId: id, size: Int64(content.count), sha256: sha, contentType: contentType)
        } catch {
            files.remove(id)
            throw .from(error)
        }
        return id
    }

    /// Beschriftung eines Fotos oder Titel eines Dokuments ändern. Vor der Übertragung fließt sie in die Ankündigung ein,
    /// danach als `file.update`.
    public func setCaption(_ caption: String?, of fileId: UUID) async throws {
        try await store.update(.file, id: fileId, changes: ["caption": JSONValue(Self.cleanCaption(caption))])
    }

    public func setCategory(_ category: DocumentCategory, of fileId: UUID) async throws {
        try await store.update(.file, id: fileId, changes: ["category": .string(category.rawValue)])
    }

    /// Noch nicht übertragene eigene Aufnahme verwerfen (z. B. verwackelt). Übertragene Dateien löscht das Büro.
    /// - Returns: `false`, wenn die Datei bereits beim Server ist.
    @discardableResult
    public func discardUnsentFile(_ fileId: UUID) async throws -> Bool {
        guard try await store.entity(.file, fileId)?.syncState == .pending,
              try await store.operations().contains(where: { $0.entityId == fileId && $0.type == "file.announce" && $0.state == .pending })
        else { return false }
        try await store.delete(.file, id: fileId)
        files.remove(fileId)
        return true
    }

    /// Foto oder Datei löschen: noch nicht übertragene sofort (nur auf dem Gerät), übertragene über `file.delete`
    /// (Recht `files.delete`, prüft der Server).
    public func deleteFile(_ fileId: UUID) async throws {
        if try await discardUnsentFile(fileId) { return }
        try await store.delete(.file, id: fileId)
        files.remove(fileId)
    }

    /// Dokumente der Bauakte, neueste zuerst.
    public func documents(of bauakteId: UUID) async throws -> [FileItem] {
        try await files(of: bauakteId).filter(\.isDocument)
            .sorted { ($0.createdAt ?? .distantPast) > ($1.createdAt ?? .distantPast) }
    }

    static func cleanCaption(_ caption: String?) -> String? {
        guard let trimmed = caption?.trimmingCharacters(in: .whitespacesAndNewlines), !trimmed.isEmpty else { return nil }
        return String(trimmed.prefix(500))
    }

    /// Dateiname aus einem Titel: ohne Pfadzeichen, höchstens 80 Zeichen.
    static func fileName(for title: String) -> String {
        let forbidden = CharacterSet(charactersIn: "/\\:*?\"<>|").union(.newlines).union(.controlCharacters)
        let cleaned = title.unicodeScalars.map { forbidden.contains($0) ? "_" : String($0) }.joined()
            .trimmingCharacters(in: .whitespaces)
        return cleaned.isEmpty ? "Dokument" : String(cleaned.prefix(80))
    }

    /// Inhalt eines Fotos, solange es auf dem Gerät liegt (eigene Aufnahmen, 7 Tage nach dem Upload).
    public func localContent(of fileId: UUID) -> Data? {
        files.contains(fileId) ? try? files.read(fileId) : nil
    }

    private static let fileNameFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = "yyyyMMdd_HHmmss"
        return formatter
    }()
}

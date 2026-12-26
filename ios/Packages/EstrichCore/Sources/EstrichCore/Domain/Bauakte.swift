import Foundation

/// Status einer Bauakte (Server: `BauakteStatus`, docs/reengineering/05, Abschnitt 2.3).
public enum BauakteStatus: String, CaseIterable, Sendable {
    case inquiry
    case planned
    case inProgress
    case drying
    case completed
    case cancelled

    public var title: String {
        switch self {
        case .inquiry: "Anfrage"
        case .planned: "Geplant"
        case .inProgress: "In Ausführung"
        case .drying: "Belegreif / Trocknung"
        case .completed: "Abgeschlossen"
        case .cancelled: "Storniert"
        }
    }
}

/// Gruppe der Phasen in der Auswahl (wie im Web).
public enum BauaktePhaseGroup: String, CaseIterable, Sendable {
    case sales, execution, closing, special

    public var title: String {
        switch self {
        case .sales: "Vor dem Auftrag"
        case .execution: "Ausführung"
        case .closing: "Abschluss"
        case .special: "Sonderstatus"
        }
    }
}

/// Phase der Bauakte (feines Statusmodell, docs/bauakte-phasen.md). Der Server führt sie zusätzlich zum groben
/// `BauakteStatus`; ältere Server liefern sie nicht, dann gilt `init(status:)`. `status` ist die Abbildung für ältere Clients.
public enum BauaktePhase: String, CaseIterable, Sendable {
    case inquiry, quoted, ordered, planned, inProgress, drying, readyForCovering, accepted, invoiced, review, completed, declined, paused, cancelled

    public var title: String {
        switch self {
        case .inquiry: "Anfrage"
        case .quoted: "Angebot erstellt"
        case .ordered: "Beauftragt"
        case .planned: "Geplant"
        case .inProgress: "In Ausführung"
        case .drying: "Trocknung"
        case .readyForCovering: "Belegreif"
        case .accepted: "Abgenommen"
        case .invoiced: "Abgerechnet"
        case .review: "Zur Abschlussprüfung"
        case .completed: "Abgeschlossen"
        case .declined: "Angebot abgelehnt"
        case .paused: "Pausiert"
        case .cancelled: "Storniert"
        }
    }

    public var group: BauaktePhaseGroup {
        switch self {
        case .inquiry, .quoted, .ordered: .sales
        case .planned, .inProgress, .drying, .readyForCovering: .execution
        case .accepted, .invoiced, .review, .completed: .closing
        case .declined, .paused, .cancelled: .special
        }
    }

    /// Grober Status für ältere Server und Clients.
    public var status: BauakteStatus {
        switch self {
        case .inquiry, .quoted: .inquiry
        case .ordered, .planned, .paused: .planned
        case .inProgress, .accepted, .invoiced, .review: .inProgress
        case .drying, .readyForCovering: .drying
        case .completed: .completed
        case .declined, .cancelled: .cancelled
        }
    }

    /// Altakte: abgeschlossen, storniert oder Angebot abgelehnt.
    public var isClosed: Bool { self == .completed || self == .cancelled || self == .declined }

    /// Rückfall für ältere Server ohne Phase.
    public init(status: BauakteStatus) {
        switch status {
        case .inquiry: self = .inquiry
        case .planned: self = .planned
        case .inProgress: self = .inProgress
        case .drying: self = .drying
        case .completed: self = .completed
        case .cancelled: self = .cancelled
        }
    }
}

/// Art der Bauakte bei der Schnellanlage (09, Abschnitt 2). Wird als `templateKey` gespeichert.
public enum BauakteTemplate: String, CaseIterable, Sendable {
    case standard
    case newBuild = "neubau"
    case renovation = "sanierung"
    case commercial = "gewerbe"

    public var title: String {
        switch self {
        case .standard: "Standard"
        case .newBuild: "Neubau"
        case .renovation: "Sanierung"
        case .commercial: "Gewerbe"
        }
    }
}

/// Bauakte für die Anzeige, gelesen aus dem lokalen Stand.
public struct Bauakte: Identifiable, Equatable, Sendable {
    public let id: UUID
    /// Vergibt der Server bei der Synchronisation; vorher `nil` („Neu · noch ohne Nummer“).
    public let number: String?
    public let title: String
    public let status: BauakteStatus
    /// Phase (führend); ältere Server ohne „phase“: aus dem Status abgeleitet, unbekannte Werte ebenso.
    public let phase: BauaktePhase
    public let street: String?
    public let postalCode: String?
    public let city: String?
    public let latitude: Double?
    public let longitude: Double?
    /// Herkunft des Standorts (von Hand oder aus der Adresse); ältere Server liefern das Feld nicht.
    public let locationSource: SiteLocationSource?
    /// Stand der automatischen Standortermittlung aus der Baustellenadresse (Server).
    public let geocodeState: GeocodeState
    public let description: String?
    /// Fester Hinweis zur Herkunft (aus Anfrage übernommen), über den Bemerkungen, nicht änderbar; ältere Server ohne Feld.
    public let originNote: String?
    public let customerId: UUID?
    /// Zuständige Person im Betrieb.
    public let responsibleUserId: UUID?
    public let templateKey: String?
    /// Ansprechpartner vor Ort (z. B. Polier), vom Büro gepflegt.
    public let siteContactName: String?
    public let siteContactPhone: String?
    /// „Hinweise und Zugang“ (Sync-Feld `siteNotes`): Zufahrt, Schlüssel, Strom, Wasser, Pumpenstandort, Behinderungen.
    public let siteNotes: String?
    /// Begründung, falls storniert.
    public let cancellationReason: String?
    /// Werte des Bauvorhabens (Fläche, Estrichart, Aufbau …).
    public let project: BauakteProject
    /// `project` unverändert (auch eigene Felder unter `custom`) für das Formular aus dem Schema.
    public let projectData: [String: JSONValue]
    /// Geplanter Zeitraum (`JJJJ-MM-TT`).
    public let plannedStart: String?
    public let plannedEnd: String?
    public let updatedAt: Date?
    /// Angelegt am (Server) und von wem (Anzeigename zum Zeitpunkt der Anlage; ältere Server und ältere Bauakten ohne Namen).
    public let createdAt: Date?
    public let createdByName: String?
    /// Zuletzt geändert von (nur Änderungen durch Benutzer; Zeitpunkt ist `updatedAt`).
    public let updatedByName: String?
    /// „Erstbegehung nicht erforderlich“ (Sync-Felder `initialInspectionWaived`, `initialInspectionWaivedReason`;
    /// wer und wann setzt der Server).
    public let initialInspectionWaived: Bool
    public let initialInspectionWaivedReason: String?
    public let initialInspectionWaivedByName: String?
    public let initialInspectionWaivedAt: Date?
    /// Kennzeichen „Zur Abschlussprüfung“ (z. B. alle Rechnungen in Lexware Office bezahlt). Kein eigener Status; ältere
    /// Server liefern die Felder nicht. Abgeschlossen wird im Büro.
    public let reviewRequestedAt: Date?
    public let reviewReason: String?
    public let syncState: SyncState

    public init(_ entity: LocalEntity) {
        let data = entity.data
        id = entity.id
        number = data["number"]?.string
        title = data["title"]?.string ?? ""
        status = data["status"]?.string.flatMap(BauakteStatus.init(rawValue:)) ?? .planned
        phase = data["phase"]?.string.flatMap(BauaktePhase.init(rawValue:)) ?? BauaktePhase(status: status)
        street = data["street"]?.string
        postalCode = data["postalCode"]?.string
        city = data["city"]?.string
        latitude = data["latitude"]?.number
        longitude = data["longitude"]?.number
        locationSource = data["locationSource"]?.string.flatMap(SiteLocationSource.init(rawValue:))
        geocodeState = data["geocodeState"]?.string.flatMap(GeocodeState.init(rawValue:)) ?? GeocodeState.none
        description = data["description"]?.string
        originNote = FreeText.clean(data["originNote"]?.string)
        responsibleUserId = data["responsibleUserId"]?.string.flatMap(UUID.init(uuidString:))
        customerId = data["customerId"]?.string.flatMap(UUID.init(uuidString:))
        templateKey = data["templateKey"]?.string
        siteContactName = data["siteContactName"]?.string
        siteContactPhone = data["siteContactPhone"]?.string
        siteNotes = data["siteNotes"]?.string
        cancellationReason = data["cancellationReason"]?.string
        project = BauakteProject(data["project"])
        projectData = data["project"]?.object ?? [:]
        plannedStart = data["plannedStart"]?.string
        plannedEnd = data["plannedEnd"]?.string
        updatedAt = data["updatedAt"]?.string.flatMap(APIDate.parse)
        createdAt = data["createdAt"]?.string.flatMap(APIDate.parse)
        createdByName = FreeText.clean(data["createdByName"]?.string)
        updatedByName = FreeText.clean(data["updatedByName"]?.string)
        initialInspectionWaived = data["initialInspectionWaived"]?.bool ?? false
        initialInspectionWaivedReason = data["initialInspectionWaivedReason"]?.string
        initialInspectionWaivedByName = data["initialInspectionWaivedByName"]?.string
        initialInspectionWaivedAt = data["initialInspectionWaivedAt"]?.string.flatMap(APIDate.parse)
        reviewRequestedAt = data["reviewRequestedAt"]?.string.flatMap(APIDate.parse)
        reviewReason = data["reviewReason"]?.string
        syncState = entity.syncState
    }

    /// „Musterstr. 12, 84028 Landshut“ – nur vorhandene Teile.
    public var addressLine: String? {
        let place = [postalCode, city].compactMap { $0?.isEmpty == false ? $0 : nil }.joined(separator: " ")
        let parts = [street, place].compactMap { $0?.isEmpty == false ? $0 : nil }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    public var hasLocation: Bool { latitude != nil && longitude != nil }

    /// Höchstlänge von „Hinweise und Zugang“ (wie auf dem Server).
    public static let maxSiteNotesLength = 3000

    /// Höchstlänge der Bemerkungen (`description`, wie auf dem Server).
    public static let maxRemarksLength = 4000

    /// Text des einen Blocks „Hinweise und Zugang“. Ältere Server liefern „Zugang / Besonderheiten“ noch getrennt
    /// (`project.siteAccess`); dann stehen beide Texte zusammen, ohne Doppelung.
    public var siteNotesAndAccess: String? { FreeText.merged(siteNotes, project.siteAccess) }

    /// „Angelegt am 18.12.2026 um 09:41 von A. Admin“; ohne bekannten Anlegenden ohne „von“, ohne Zeitpunkt `nil`.
    public func createdText(timeZone: TimeZone = .current) -> String? {
        guard let createdAt else { return nil }
        return Self.stampText("Angelegt", createdAt, createdByName, timeZone)
    }

    /// „Zuletzt geändert am 19.12.2026 um 08:12 von M. Huber“; `nil`, solange seit der Anlage nichts geändert wurde.
    public func updatedText(timeZone: TimeZone = .current) -> String? {
        guard let updatedAt else { return nil }
        if let createdAt, abs(updatedAt.timeIntervalSince(createdAt)) < 60 { return nil }
        return Self.stampText("Zuletzt geändert", updatedAt, updatedByName, timeZone)
    }

    static func stampText(_ prefix: String, _ date: Date, _ name: String?, _ timeZone: TimeZone) -> String {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "de_DE")
        formatter.timeZone = timeZone
        formatter.dateFormat = "dd.MM.yyyy 'um' HH:mm"
        let text = "\(prefix) am \(formatter.string(from: date))"
        return name.map { "\(text) von \(PersonName.short($0))" } ?? text
    }

    /// „Keine Erstbegehung erforderlich (Max Huber, 10.11.2026, Bestandsgebäude)“ – leere Angaben entfallen; `nil` ohne Vermerk.
    public var initialInspectionWaiverText: String? {
        guard initialInspectionWaived else { return nil }
        let parts = [initialInspectionWaivedByName, initialInspectionWaivedAt.map(InitialInspectionState.dayText), initialInspectionWaivedReason]
            .compactMap { $0?.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty }
        return parts.isEmpty ? InitialInspectionState.waivedTitle : "\(InitialInspectionState.waivedTitle) (\(parts.joined(separator: ", ")))"
    }
}

/// Stand der Erstbegehung einer Bauakte: erfasst, als nicht erforderlich vermerkt oder offen.
public enum InitialInspectionState: Equatable, Sendable {
    case done
    case waived
    case open

    /// Schaltfläche (gleicher Text wie im Büro).
    public static let waiveButtonTitle = "Erstbegehung nicht erforderlich"
    public static let waivedTitle = "Keine Erstbegehung erforderlich"
    public static let undoTitle = "Rückgängig"
    public static let missingText = "Erstbegehung noch nicht ausgeführt"
    public static let confirmMessage =
        "Für diese Bauakte wird keine Erstbegehung durchgeführt. Sie wird danach nicht mehr als offen angezeigt. Der Vermerk lässt sich jederzeit rückgängig machen."

    /// Eine erfasste Erstbegehung hat Vorrang vor dem Vermerk.
    public init(bauakte: Bauakte, inspections: [Inspection]) {
        if inspections.contains(where: { $0.kind == .initialInspection }) {
            self = .done
        } else {
            self = bauakte.initialInspectionWaived ? .waived : .open
        }
    }

    /// Hinweis „Erstbegehung fehlt“ wie auf dem Server: nur bei geplanten und laufenden Bauakten und eingeschalteter
    /// Einstellung „Hinweis Erstbegehung fehlt“ (`enabled`).
    public static func showsMissingHint(bauakte: Bauakte, inspections: [Inspection], enabled: Bool = true) -> Bool {
        enabled && [.planned, .inProgress].contains(bauakte.status) && InitialInspectionState(bauakte: bauakte, inspections: inspections) == .open
    }

    static func dayText(_ date: Date) -> String {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "de_DE")
        formatter.dateFormat = "dd.MM.yyyy"
        return formatter.string(from: date)
    }
}

/// Kunde bzw. Kontakt (nur mit Recht `contacts.read` auf dem Gerät).
public struct Contact: Identifiable, Equatable, Sendable {
    public let id: UUID
    public let name: String
    public let isCompany: Bool
    public let customerNumber: String?
    public let street: String?
    public let postalCode: String?
    public let city: String?
    public let phone: String?
    public let email: String?
    /// Alle Telefonnummern bzw. E-Mail-Adressen mit Art (erweiterte Kundendaten); ältere Stände: aus `phone`/`email`.
    public let phones: [ContactPhone]
    public let emails: [ContactEmail]
    public let notes: String?
    public let salutation: String?
    public let title: String?
    public let preferredChannel: ContactChannel?
    public let website: String?
    public let billingAddress: ContactAddress?
    public let deliveryAddress: ContactAddress?
    public let version: Int64?
    public let syncState: SyncState
    /// Archiviert (inaktiv): bleibt an Bauakten erhalten, erscheint aber nicht in Auswahllisten und standardmäßig nicht in der Kartei.
    public let archivedAt: Date?
    /// Anonymisiert (DSGVO): Name und Kontaktdaten wurden im Büro ersetzt.
    public let anonymizedAt: Date?
    /// „Mit Lexware Office abgleichen“; aus = der Kunde bleibt nur in EstrichONE (wirksam bei eingeschaltetem Modul).
    public let lexwareSync: Bool

    public var isArchived: Bool { archivedAt != nil }

    public init(_ entity: LocalEntity) {
        let data = entity.data
        id = entity.id
        name = data["name"]?.string ?? ""
        isCompany = data["kind"]?.string == "company"
        customerNumber = data["customerNumber"]?.string
        street = data["street"]?.string
        postalCode = data["postalCode"]?.string
        city = data["city"]?.string
        let phones = (data["phones"]?.array ?? []).compactMap(ContactPhone.init(json:))
        self.phones = phones.isEmpty ? (data["phone"]?.string).map { [ContactPhone(kind: .landline, number: $0)] } ?? [] : phones
        let emails = (data["emails"]?.array ?? []).compactMap(ContactEmail.init(json:))
        self.emails = emails.isEmpty ? (data["email"]?.string).map { [ContactEmail(address: $0)] } ?? [] : emails
        // Erste Nummer bzw. Adresse (wie der Server sie ableitet).
        phone = self.phones.first?.number
        email = self.emails.first?.address
        notes = data["notes"]?.string
        salutation = data["salutation"]?.string
        title = data["title"]?.string
        preferredChannel = data["preferredChannel"]?.string.flatMap(ContactChannel.init(rawValue:))
        website = data["website"]?.string
        billingAddress = ContactAddress(json: data["billingAddress"])
        deliveryAddress = ContactAddress(json: data["deliveryAddress"])
        version = data["version"]?.number.map { Int64($0) }
        syncState = entity.syncState
        archivedAt = data["archivedAt"]?.string.flatMap(APIDate.parse)
        anonymizedAt = data["anonymizedAt"]?.string.flatMap(APIDate.parse)
        lexwareSync = data["lexwareSync"]?.bool ?? false
    }

    /// Kontakt aus einer Serverantwort (`ContactResponse`); `nil` ohne gültige ID.
    public init?(remote data: JSONValue) {
        guard let id = data["id"]?.string.flatMap(UUID.init(uuidString:)) else { return nil }
        self.init(LocalEntity(type: .contact, id: id, data: data, syncState: .synced))
    }

    /// „Ahornweg 3, 84028 Landshut“ – nur vorhandene Teile.
    public var addressLine: String? {
        let place = [postalCode, city].compactMap { $0?.isEmpty == false ? $0 : nil }.joined(separator: " ")
        let parts = [street, place].compactMap { $0?.isEmpty == false ? $0 : nil }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    /// Kurzinfo für Listen: Kundennummer · Ort (oder „Neu“, solange das Büro noch keine Nummer vergeben hat).
    public var subtitle: String {
        [customerNumber, city].compactMap { $0?.isEmpty == false ? $0 : nil }.joined(separator: ", ")
    }
}

/// Dokumentarten wie im Büro (Server: `DocumentCategories`).
public enum DocumentCategory: String, CaseIterable, Sendable, Identifiable {
    case delivery
    case acceptance
    case plan
    case order
    case offer
    case invoice
    case customer
    case office
    case other

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .offer: "Angebot"
        case .order: "Auftrag"
        case .invoice: "Rechnung"
        case .plan: "Plan"
        case .delivery: "Lieferschein"
        case .acceptance: "Abnahme"
        case .customer: "Kundenunterlagen"
        case .office: "Büro"
        case .other: "Sonstiges"
        }
    }

    public var symbol: String {
        switch self {
        case .offer: "doc.text"
        case .order: "doc.badge.gearshape"
        case .invoice: "eurosign.circle"
        case .plan: "ruler"
        case .delivery: "shippingbox"
        case .acceptance: "checkmark.seal"
        case .customer: "person.text.rectangle"
        case .office: "building.2"
        case .other: "doc"
        }
    }
}

/// Foto, Video oder Dokument einer Bauakte.
public struct FileItem: Identifiable, Equatable, Sendable {
    public let id: UUID
    public let bauakteId: UUID?
    public let kind: String
    public let originalName: String
    public let contentType: String
    public let sizeBytes: Int64
    public let caption: String?
    /// Nur bei Dokumenten (`DocumentCategory`).
    public let category: DocumentCategory?
    public let capturedAt: Date?
    public let createdAt: Date?
    /// `stored`, sobald der Server den Inhalt vollständig hat.
    public let isStoredOnServer: Bool
    /// Die Akte ist ausgelagert: Das Original liegt auf dem Archivserver, Vorschaubilder bleiben auf dem Server.
    /// Beim Öffnen holt der Server das Original aus dem Archiv (dauert etwas länger, braucht den Archivserver).
    public let isArchived: Bool
    /// Länge eines Videos in Sekunden (falls bekannt).
    public let durationSeconds: Int?
    public let syncState: SyncState

    public init(_ entity: LocalEntity) {
        let data = entity.data
        id = entity.id
        bauakteId = data["bauakteId"]?.string.flatMap(UUID.init(uuidString:))
        durationSeconds = data["durationSeconds"]?.number.map { Int($0.rounded()) }
        kind = data["kind"]?.string ?? "photo"
        originalName = data["originalName"]?.string ?? ""
        contentType = data["contentType"]?.string ?? "application/octet-stream"
        sizeBytes = Int64(data["sizeBytes"]?.number ?? 0)
        caption = data["caption"]?.string
        category = data["category"]?.string.flatMap(DocumentCategory.init(rawValue:))
        capturedAt = data["capturedAt"]?.string.flatMap(APIDate.parse)
        createdAt = data["createdAt"]?.string.flatMap(APIDate.parse)
        isStoredOnServer = data["state"]?.string == "stored"
        isArchived = data["archived"]?.bool == true
        syncState = entity.syncState
    }

    public var isPhoto: Bool { kind == "photo" }
    public var isDocument: Bool { kind == "document" }
    public var isVideo: Bool { kind == "video" }
    public var isPDF: Bool { contentType == "application/pdf" || originalName.lowercased().hasSuffix(".pdf") }

    /// Anzeigename: Beschriftung, sonst Dateiname ohne Endung.
    public var displayName: String {
        if let caption, !caption.isEmpty { return caption }
        let name = Self.splitName(originalName).base
        return name.isEmpty ? "Datei" : name
    }

    /// Endung für eine temporäre Kopie (Vorschau, Teilen).
    public var fileExtension: String {
        let ext = Self.splitName(originalName).ext.lowercased()
        if !ext.isEmpty { return ext }
        return Self.fileExtension(forContentType: contentType)
    }

    /// Endung der Kopie zum Ansehen und Teilen: Videos immer mit Videoendung (mp4, mov, m4v), damit Messenger wie WhatsApp
    /// sie als Video annehmen und nicht als unbekannte Datei.
    public var shareExtension: String { Self.shareExtension(isVideo: isVideo, fileExtension: fileExtension, contentType: contentType) }

    static func shareExtension(isVideo: Bool, fileExtension: String, contentType: String) -> String {
        let videos = ["mp4", "mov", "m4v"]
        guard isVideo, !videos.contains(fileExtension) else { return fileExtension }
        let byType = Self.fileExtension(forContentType: contentType)
        return videos.contains(byType) ? byType : "mp4"
    }

    /// Endung zum Inhaltstyp (ohne Endung im Namen erkennt QuickLook die Datei sonst nicht).
    static func fileExtension(forContentType contentType: String) -> String {
        switch contentType.lowercased().split(separator: ";").first.map(String.init) ?? "" {
        case "application/pdf": return "pdf"
        case "image/png": return "png"
        case "image/heic", "image/heif": return "heic"
        case "image/webp": return "webp"
        case "image/gif": return "gif"
        case "image/tiff": return "tiff"
        case "video/mp4": return "mp4"
        case "video/quicktime": return "mov"
        case "text/plain": return "txt"
        case "text/csv": return "csv"
        case "application/vnd.openxmlformats-officedocument.wordprocessingml.document": return "docx"
        case "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet": return "xlsx"
        case "application/msword": return "doc"
        case "application/vnd.ms-excel": return "xls"
        default: return contentType.hasPrefix("video/") ? "mp4" : (contentType.hasPrefix("image/") ? "jpg" : "bin")
        }
    }

    /// „Aufmaß EG.pdf“ → („Aufmaß EG“, „pdf“).
    static func splitName(_ name: String) -> (base: String, ext: String) {
        guard let dot = name.lastIndex(of: "."), dot != name.startIndex else { return (name, "") }
        return (String(name[..<dot]), String(name[name.index(after: dot)...]))
    }
}

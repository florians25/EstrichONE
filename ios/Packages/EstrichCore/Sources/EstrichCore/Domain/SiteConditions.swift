import Foundation

/// Eine Baustellenbedingung zum Lesen, z. B. „Wasser vor Ort“: „Ja, Außenhahn an der Garage“.
public struct SiteCondition: Equatable, Sendable, Identifiable {
    public enum Key: String, Sendable, CaseIterable {
        case buildingAccess, delivery, mixingSite, water, power, residualSand
    }

    public let key: Key
    public let label: String
    public let value: String
    /// Kernaussage („Ja“, „Nein“, „Sattelzug möglich“); bei reinem Freitext `nil`.
    public let status: String?
    /// Zusatz zur Kernaussage (Ort, Hinweis zur Anlieferung), damit er in einer eigenen Zeile stehen kann.
    public let note: String?
    /// Vorhanden bzw. möglich (`true`), nicht vorhanden (`false`), ohne Ja/Nein-Angabe `nil`.
    public let available: Bool?
    public var id: String { key.rawValue }

    /// SF Symbol für Listen (Bauakte, Heute).
    public var symbol: String {
        switch key {
        case .buildingAccess: "door.left.hand.open"
        case .delivery: "truck.box"
        case .mixingSite: "shippingbox"
        case .water: "drop"
        case .power: "bolt"
        case .residualSand: "trash"
        }
    }

    public init(key: Key, label: String, value: String, status: String? = nil, note: String? = nil, available: Bool? = nil) {
        self.key = key
        self.label = label
        self.value = value
        self.status = status
        self.note = note
        self.available = available
    }
}

/// Baustellenbedingungen der Bauakte als lesbare Zeilen, inhaltlich gleich wie auf dem Server (SiteConditions.cs), im Web und in Android:
/// Zugang zum Gebäude, Anlieferung (Sattelzug), Mischplatz, Wasser, Strom, Restsand. Leere Angaben entfallen; „Nicht erfasst“ nur bei
/// Wasser und Strom und nur, wenn sonst etwas erfasst ist. Werte beginnen groß („Ja, Unter dem Carport“, „Nein“), wie jede Angabe
/// in den Detailansichten.
public enum SiteConditions {
    public static let notRecorded = "Nicht erfasst"

    /// Für die Kolonne auf „Heute“: Zugang, Wasser, Strom, Restsand.
    public static let crewKeys: Set<SiteCondition.Key> = [.buildingAccess, .water, .power, .residualSand]

    /// Formularfelder, die im Block „Baustellenbedingungen“ stehen (nicht noch einmal in der Liste der Basisdaten).
    public static let fieldKeys: Set<String> = ["buildingAccess", "mixingSite", "semiTrailerAccess", "semiTrailerNote", "waterOnSite",
                                                "waterOnSiteLocation", "powerOnSite", "powerOnSiteLocation", "residualSand"]

    private static let residualSandDefaults = ["container": "Container", "bigPack": "BigPack", "staysOnSite": "Bleibt vor Ort"]

    public static func lines(_ project: BauakteProject, lists: ValueLists? = nil) -> [SiteCondition] {
        func text(_ value: String?) -> String? {
            let trimmed = value?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            return trimmed.isEmpty ? nil : trimmed
        }
        func join(_ first: String?, _ second: String?) -> String? {
            let parts = [text(first), text(second)].compactMap { $0 }
            return parts.isEmpty ? nil : parts.joined(separator: ", ")
        }
        func supply(_ onSite: Bool?, _ location: String?) -> String? {
            switch onSite {
            case true?: join("Ja", location)
            case false?: "Nein"
            case nil: nil
            }
        }

        var result: [SiteCondition] = []
        func add(_ key: SiteCondition.Key, _ label: String, _ value: String?, status: String? = nil, note: String? = nil, available: Bool? = nil) {
            guard let value = text(value) else { return }
            result.append(SiteCondition(key: key, label: label, value: value, status: status, note: status == nil ? nil : text(note), available: available))
        }
        func addSupply(_ key: SiteCondition.Key, _ label: String, _ value: String?, _ onSite: Bool?, _ location: String?) {
            add(key, label, value, status: onSite.map { $0 ? "Ja" : "Nein" }, note: onSite == true ? location : nil, available: onSite)
        }
        add(.buildingAccess, "Zugang zum Gebäude", project.buildingAccess)
        let trailer: String? = switch project.semiTrailerAccess {
        case true?: "Sattelzug möglich"
        case false?: "Kein Sattelzug"
        case nil: nil
        }
        add(.delivery, "Anlieferung", join(trailer, project.semiTrailerNote), status: trailer, note: project.semiTrailerNote,
            available: project.semiTrailerAccess)
        let photos = project.mixingSitePhotoIds.count
        add(.mixingSite, "Mischplatz", text(project.mixingSite) ?? (photos == 0 ? nil : photos == 1 ? "1 Foto" : "\(photos) Fotos"))
        let water = supply(project.waterOnSite, project.waterOnSiteLocation)
        let power = supply(project.powerOnSite, project.powerOnSiteLocation)
        let sand = text(project.residualSand).map { key in lists?.label("residualSand", key) ?? residualSandDefaults[key] ?? key }
        let any = !result.isEmpty || water != nil || power != nil || sand != nil
        addSupply(.water, "Wasser vor Ort", water ?? (any ? notRecorded : nil), project.waterOnSite, project.waterOnSiteLocation)
        addSupply(.power, "Strom vor Ort", power ?? (any ? notRecorded : nil), project.powerOnSite, project.powerOnSiteLocation)
        add(.residualSand, "Restsand", sand)
        return result
    }

    /// Alle Baustellenbedingungen in fester Reihenfolge; was fehlt, steht als „Nicht erfasst“ da (Übersicht der Bauakte).
    public static func allLines(_ project: BauakteProject, lists: ValueLists? = nil) -> [SiteCondition] {
        let recorded = lines(project, lists: lists)
        let all: [(SiteCondition.Key, String)] = [
            (.buildingAccess, "Zugang zum Gebäude"), (.delivery, "Anlieferung"), (.mixingSite, "Mischplatz"),
            (.water, "Wasser vor Ort"), (.power, "Strom vor Ort"), (.residualSand, "Restsand")
        ]
        return all.map { key, label in
            recorded.first { $0.key == key } ?? SiteCondition(key: key, label: label, value: notRecorded)
        }
    }

    /// Wunschtermin lesbar („15.03.2027“), sonst `nil`.
    public static func desiredDateText(_ project: BauakteProject) -> String? {
        guard let raw = project.desiredDate, raw.count >= 10 else { return nil }
        let parts = raw.prefix(10).split(separator: "-")
        guard parts.count == 3 else { return nil }
        return "\(parts[2]).\(parts[1]).\(parts[0])"
    }
}

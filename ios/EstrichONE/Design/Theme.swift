import SwiftUI
import UIKit

/// Design-Tokens von EstrichONE. Grundlage sind die Farben des App-Symbols (docs/corporate-design.md): Markenblau für alles
/// Bedienbare, Hellblau für das Pluszeichen und „Sichern“ in der Kopfzeile, dazu vier Akzentfarben mit fester Bedeutung (`Tone`).
///
/// Kontrast: Texte erfüllen mindestens 4,5 : 1 (auch Nebentexte, Baustelle und Sonnenlicht), Bedienelemente 3 : 1.
/// Alle Farben haben eine Variante für den Dunkelmodus. Maße folgen einem 4-/8-Punkt-Raster.
enum Theme {
    // MARK: Marke

    /// Nachtblau.
    static let navy = Color(hex: 0x06173A)
    /// Markenblau.
    static let navyLight = Color(hex: 0x0B4BAB)
    /// Eisblau.
    static let ice = Color(hex: 0xE6F1FD)
    /// Verlauf der Kopfzeilen.
    static let headerTop = Color.dynamic(light: 0x0C51AE, dark: 0x0B3A80)
    static let headerBottom = Color.dynamic(light: 0x082F6C, dark: 0x06204C)
    /// Dieselben Farben fest je Erscheinungsbild: In der Navigationsleiste gilt immer das dunkle, dynamische Farben wären dort falsch.
    static func header(_ scheme: ColorScheme) -> (top: Color, bottom: Color) {
        scheme == .dark ? (Color(hex: 0x0B3A80), Color(hex: 0x06204C)) : (Color(hex: 0x0C51AE), Color(hex: 0x082F6C))
    }
    /// Hauptaktion: Markenblau mit weißer Schrift.
    static let brand = Color.dynamic(light: 0x0B4BAB, dark: 0x2468D8)
    static let brandPressed = Color.dynamic(light: 0x083A86, dark: 0x1C55B4)
    static let onBrand = Color.white
    /// Hellblau mit dunkler Schrift: Pluszeichen und „Sichern“ auf der blauen Kopfzeile.
    static let sky = Color(hex: 0x4CA4FF)
    static let onSky = Color(hex: 0x06173A)
    /// Anrufen.
    static let call = Color.dynamic(light: 0x1B7F4B, dark: 0x1F8A53)

    // MARK: Flächen (von hinten nach vorn)

    /// Seitenhintergrund.
    static let canvas = Color.dynamic(light: 0xF2F4F8, dark: 0x0A1224)
    /// Karten und Listenzeilen.
    static let surface = Color.dynamic(light: 0xFFFFFF, dark: 0x16213A)
    /// Flächen auf Karten: Kacheln, Chips, Eingaben.
    static let fill = Color.dynamic(light: 0xEFF3F9, dark: 0x1F2C49)
    /// Gedrückt bzw. kräftiger.
    static let fillStrong = Color.dynamic(light: 0xDDE6F3, dark: 0x2C3B5E)
    /// Linien und Trenner.
    static let separator = Color.dynamic(light: 0xE1E5EE, dark: 0x26344F)
    /// Rand von Eingabefeldern und Auswahlknöpfen.
    static let fieldBorder = Color.dynamic(light: 0xCFDBEA, dark: 0x3A4B70)

    // MARK: Text

    static let textPrimary = Color.dynamic(light: 0x1D2B45, dark: 0xEEF3FB)
    /// Nebentext.
    static let textSecondary = Color.dynamic(light: 0x55647F, dark: 0xA3B2CC)
    /// Beschriftungen und Hinweise (mindestens 4,5 : 1).
    static let textTertiary = Color.dynamic(light: 0x5F6E89, dark: 0x93A3C0)

    // MARK: Akzent (Markenblau)

    /// Schrift, Symbole und Steuerelemente in Akzentfarbe.
    static let accent = Color.dynamic(light: 0x0B4BAB, dark: 0x7DBCFF)
    /// Gefüllte Auswahl, eigene Nachrichten (weiße Schrift).
    static let accentFill = brand
    static let accentPressed = brandPressed
    /// Zart getönte Fläche für Nebenaktionen und Symbole.
    static let accentSoft = Color.dynamic(light: 0xE6F1FD, dark: 0x1B3259)
    static let onAccent = Color.white

    // MARK: Status

    static let success = Color.dynamic(light: 0x17693F, dark: 0x7FDBA6)
    static let successSoft = Color.dynamic(light: 0xDAF2E4, dark: 0x153D2B)
    static let warning = Color.dynamic(light: 0x874A00, dark: 0xFFC766)
    static let warningSoft = Color.dynamic(light: 0xFFF1D6, dark: 0x3A2E14)
    /// Hinweise zur Baustelle.
    static let hint = Color.dynamic(light: 0xFFF6E4, dark: 0x2E2717)
    static let hintBorder = Color.dynamic(light: 0xF4D9A6, dark: 0x574722)
    static let danger = Color.dynamic(light: 0xB02A25, dark: 0xFF9A94)
    static let dangerSoft = Color.dynamic(light: 0xFDE0DD, dark: 0x4A2024)
    /// Zähler (Glocke, ungelesen): weiße Ziffern auf Koralle.
    static let badge = Color(hex: 0xD02F29)
}

/// Farbton einer Kachel oder eines Symbols. Jede Farbe steht überall für dasselbe: Türkis für Planung, Bernstein fürs Erfassen,
/// Grün für Personal und Erledigtes, Koralle für Dringendes, Blau für Baustellen, Kunden und Nachrichten, Grau für Verwaltung.
enum Tone: String, CaseIterable, Sendable {
    case blue, turquoise, amber, green, coral, grey

    /// Fläche hinter dem Symbol.
    var soft: Color {
        switch self {
        case .blue: Theme.accentSoft
        case .turquoise: Color.dynamic(light: 0xD5F2F0, dark: 0x123C42)
        case .amber: Color.dynamic(light: 0xFFE7BD, dark: 0x47340F)
        case .green: Theme.successSoft
        case .coral: Theme.dangerSoft
        case .grey: Color.dynamic(light: 0xE9ECF2, dark: 0x26344F)
        }
    }

    /// Symbol und Schrift.
    var ink: Color {
        switch self {
        case .blue: Theme.accent
        case .turquoise: Color.dynamic(light: 0x0A6B6B, dark: 0x6FDCD6)
        case .amber: Theme.warning
        case .green: Theme.success
        case .coral: Theme.danger
        case .grey: Color.dynamic(light: 0x45536E, dark: 0xB9C6DC)
        }
    }

    /// Ton eines Namens (Initialen), unverändert über Starts und Geräte.
    static func of(name: String) -> Tone {
        let tones: [Tone] = [.blue, .turquoise, .green, .amber]
        return tones[name.unicodeScalars.reduce(0) { ($0 &* 31 &+ Int($1.value)) & 0xFFFF } % tones.count]
    }

    /// Ton eines Symbols nach seiner Bedeutung, damit dasselbe Symbol überall dieselbe Farbe hat.
    static func of(symbol: String) -> Tone {
        let groups: [(Tone, [String])] = [
            (.turquoise, ["calendar", "clock", "key", "door", "person.2.badge", "person.3", "person.badge.plus", "sun.max"]),
            (.amber, ["camera", "photo", "video", "shippingbox", "square.and.pencil", "book", "checklist", "list.clipboard", "bolt", "ruler",
                      "signature", "mountain", "triangle", "scribble", "exclamationmark.bubble", "wrench", "doc.text.image", "trash.slash"]),
            (.green, ["phone", "checkmark", "eurosign", "fuelpump", "beach", "stopwatch", "timer", "doc.text.magnifyingglass", "link"]),
            (.coral, ["exclamationmark", "checkmark.square", "trash", "xmark"]),
            (.grey, ["gear", "slider", "questionmark", "lifepreserver", "ipad", "iphone", "lock"]),
        ]
        // Die längste passende Vorsilbe entscheidet („checkmark.square“ vor „checkmark“).
        let hit = groups.flatMap { tone, prefixes in prefixes.filter { symbol.hasPrefix($0) }.map { (tone, $0.count) } }.max { $0.1 < $1.1 }
        return hit?.0 ?? .blue
    }
}

/// Abstände im 4-/8-Punkt-Raster.
enum Space {
    static let xxs: CGFloat = 2
    static let xs: CGFloat = 4
    static let s: CGFloat = 8
    static let m: CGFloat = 12
    static let l: CGFloat = 16
    static let xl: CGFloat = 24
    static let xxl: CGFloat = 32
    /// Abstand zwischen Abschnitten einer Seite.
    static let section: CGFloat = 28
}

/// Eckradien (immer `.continuous`).
enum Radius {
    static let xs: CGFloat = 6
    /// Kennzeichen (Status, Zähler mit Text).
    static let chip: CGFloat = 8
    static let s: CGFloat = 10
    static let m: CGFloat = 12
    static let l: CGFloat = 14
    /// Karten.
    static let xl: CGFloat = 14
}

/// Feste Größen: Tippflächen nie unter 44 pt; Schaltflächen sind Systemschaltflächen (`EstrichButtonStyle`).
enum Size {
    static let minTap: CGFloat = 44
    /// Schnellaktion (Symbol über Beschriftung).
    static let tile: CGFloat = 48
    static let row: CGFloat = 56
    static let iconBadge: CGFloat = 32
    /// Breite des Inhalts auf großen Bildschirmen.
    static let readableWidth: CGFloat = 1180
}

extension Color {
    init(hex: UInt32) {
        self.init(uiColor: UIColor(hex: hex))
    }

    /// Farbe aus `#RRGGBB` (z. B. Kolonnenfarbe aus der Planung); ungültige Angaben ergeben `nil`.
    init?(hexString: String?) {
        guard var text = hexString?.trimmingCharacters(in: .whitespaces), !text.isEmpty else { return nil }
        if text.hasPrefix("#") { text.removeFirst() }
        guard text.count == 6, let value = UInt32(text, radix: 16) else { return nil }
        self.init(hex: value)
    }

    static func dynamic(light: UInt32, dark: UInt32) -> Color {
        Color(uiColor: UIColor { traits in
            UIColor(hex: traits.userInterfaceStyle == .dark ? dark : light)
        })
    }
}

extension UIColor {
    convenience init(hex: UInt32) {
        self.init(
            red: CGFloat((hex >> 16) & 0xFF) / 255,
            green: CGFloat((hex >> 8) & 0xFF) / 255,
            blue: CGFloat(hex & 0xFF) / 255,
            alpha: 1)
    }
}

extension String {
    /// Für die Anzeige: ohne Leerzeichen und Leerzeilen am Anfang und Ende, höchstens eine Leerzeile am Stück;
    /// `nil`, wenn nichts übrig bleibt (dann wird kein Platz reserviert).
    var compactText: String? {
        var text = trimmingCharacters(in: .whitespacesAndNewlines)
        while text.contains("\n\n\n") { text = text.replacingOccurrences(of: "\n\n\n", with: "\n\n") }
        return text.isEmpty ? nil : text
    }
}

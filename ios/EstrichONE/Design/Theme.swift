import SwiftUI
import UIKit

/// Design-Tokens von EstrichONE: dunkelblaue Kopfzeilen, heller Hintergrund mit weißen Karten, Dunkelblau für alles Bedienbare
/// und Gelb allein für die Hauptaktion. Gedämpfte Statusfarben nur dort, wo sie etwas bedeuten.
///
/// Kontrast: Texte erfüllen mindestens 4,5 : 1 (auch Nebentexte – Baustelle, Sonnenlicht), Bedienelemente 3 : 1.
/// Alle Farben haben eine Variante für den Dunkelmodus. Maße folgen einem 4-/8-Punkt-Raster.
enum Theme {
    // MARK: Marke

    static let navy = Color(hex: 0x07174F)
    static let navyLight = Color(hex: 0x0B2A9C)
    static let ice = Color(hex: 0xCFE5FF)
    /// Verlauf der Kopfzeilen.
    static let headerTop = Color.dynamic(light: 0x0B2A9C, dark: 0x0B1F6B)
    /// Dieselben Farben fest je Erscheinungsbild: In der Navigationsleiste gilt immer das dunkle, dynamische Farben wären dort falsch.
    static func header(_ scheme: ColorScheme) -> (top: Color, bottom: Color) {
        scheme == .dark ? (Color(hex: 0x0B1F6B), Color(hex: 0x050D2E)) : (Color(hex: 0x0B2A9C), Color(hex: 0x07174F))
    }
    static let headerBottom = Color.dynamic(light: 0x07174F, dark: 0x050D2E)
    /// Hauptaktion (gelb) mit dunkelblauer Schrift.
    static let brand = Color(hex: 0xF5C800)
    static let brandPressed = Color(hex: 0xDDB400)
    static let onBrand = Color(hex: 0x0B1645)
    /// Anrufen.
    static let call = Color.dynamic(light: 0x1F7A4D, dark: 0x2A8F5C)

    // MARK: Flächen (von hinten nach vorn)

    /// Seitenhintergrund.
    static let canvas = Color.dynamic(light: 0xE9F0FB, dark: 0x090F20)
    /// Karten und Listenzeilen.
    static let surface = Color(uiColor: .secondarySystemGroupedBackground)
    /// Flächen auf Karten: Kacheln, Chips, Eingaben.
    static let fill = Color.dynamic(light: 0xEEF3FC, dark: 0x2A2D38)
    /// Gedrückt bzw. kräftiger.
    static let fillStrong = Color.dynamic(light: 0xDDE6F7, dark: 0x3A3E4C)
    /// Linien und Trenner.
    static let separator = Color.dynamic(light: 0xD9E1EF, dark: 0x3A3E4A)

    // MARK: Text

    static let textPrimary = Color.dynamic(light: 0x0E1A45, dark: 0xF2F4FB)
    /// Nebentext mit hohem Kontrast (7 : 1 hell, 9 : 1 dunkel).
    static let textSecondary = Color.dynamic(light: 0x4B5678, dark: 0xAFBAD6)
    /// Beschriftungen und Hinweise (≥ 4,5 : 1).
    static let textTertiary = Color.dynamic(light: 0x5D688A, dark: 0x97A2C0)

    // MARK: Akzent (Dunkelblau)

    /// Schrift, Symbole und Steuerelemente in Akzentfarbe.
    static let accent = Color.dynamic(light: 0x0B2A8F, dark: 0x9DB8FF)
    /// Gefüllte Auswahl, eigene Nachrichten (weiße Schrift).
    static let accentFill = Color.dynamic(light: 0x0B2A8F, dark: 0x2F52C8)
    static let accentPressed = Color.dynamic(light: 0x081F6B, dark: 0x2745AC)
    /// Zart getönte Fläche für Nebenaktionen und Symbole.
    static let accentSoft = Color.dynamic(light: 0xE6EDFC, dark: 0x1C2A52)
    static let onAccent = Color.white

    // MARK: Status (gedämpft)

    static let success = Color.dynamic(light: 0x1C7A45, dark: 0x5FCF8C)
    static let successSoft = Color.dynamic(light: 0xE5F4EB, dark: 0x13291C)
    static let warning = Color.dynamic(light: 0x9A5800, dark: 0xF3B54A)
    static let warningSoft = Color.dynamic(light: 0xFFF3DD, dark: 0x2E2410)
    static let danger = Color.dynamic(light: 0xC0262D, dark: 0xFF7B7B)
    static let dangerSoft = Color.dynamic(light: 0xFDECEC, dark: 0x351617)
    /// Zähler (Glocke, ungelesen): weiße Ziffern mit mindestens 4,5 : 1 Kontrast, hell wie dunkel.
    static let badge = Color.dynamic(light: 0xD70015, dark: 0xE0353F)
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
    static let s: CGFloat = 10
    static let m: CGFloat = 14
    static let l: CGFloat = 18
    /// Karten.
    static let xl: CGFloat = 22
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

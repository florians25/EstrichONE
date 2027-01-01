import SwiftUI

/// Liste mit dem Hintergrund und den Kartenfarben von EstrichONE. Ersetzt in der App die Systemliste: Im Dunkelmodus wären deren
/// Karten sonst grau statt dunkelblau. Hell bleibt die Zeile bei der Systemfarbe, damit sie beim Antippen hinterlegt wird.
/// Eigene Hintergründe einzelner Zeilen gehen vor.
struct List<Content: View>: View {
    @Environment(\.colorScheme) private var scheme
    private let content: Content

    init(@ViewBuilder content: () -> Content) {
        self.content = content()
    }

    var body: some View {
        SwiftUI.List {
            content.listRowBackground(scheme == .dark ? Theme.surface : nil)
        }
        .scrollContentBackground(.hidden)
        .background(Theme.canvas)
    }
}

/// Formular in denselben Farben wie `List`.
struct Form<Content: View>: View {
    @Environment(\.colorScheme) private var scheme
    private let content: Content

    init(@ViewBuilder content: () -> Content) {
        self.content = content()
    }

    var body: some View {
        SwiftUI.Form {
            content.listRowBackground(scheme == .dark ? Theme.surface : nil)
        }
        .scrollContentBackground(.hidden)
        .background(Theme.canvas)
    }
}

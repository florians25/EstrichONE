import SwiftUI

extension View {
    /// Suche über einer Liste: Das Feld steht auf der Seite unter der blauen Kopfzeile und bleibt beim Blättern sichtbar.
    /// Vor `pageTitle` aufrufen, sonst deckt der Hintergrund des Feldes die blaue Kopfzeile zu.
    func listSearch(text: Binding<String>, isPresented: Binding<Bool> = .constant(false), prompt: String) -> some View {
        // Abstand zum ersten Abschnitt: nur der aus der Liste, sonst klafft unter dem Feld eine Lücke.
        contentMargins(.top, 0, for: .scrollContent)
        .safeAreaInset(edge: .top, spacing: 0) {
            PageSearchField(text: text, prompt: prompt, isPresented: isPresented)
                .padding(.horizontal, Space.l)
                .padding(.top, Space.m)
                .padding(.bottom, Space.xxs)
                .background(Theme.canvas)
        }
    }
}

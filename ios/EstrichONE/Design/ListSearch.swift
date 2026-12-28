import SwiftUI

/// Suche über einer Liste. Auf dem iPad steht das Feld als helle Zeile direkt über der Liste: Die blauen Kopfzeilen nebeneinander
/// bleiben so gleich hoch. Auf dem iPhone gehört es wie gewohnt zur Navigationsleiste.
private struct ListSearch: ViewModifier {
    @Binding var text: String
    let prompt: String
    let placement: SearchFieldPlacement
    @Environment(\.hasPadRail) private var rail

    func body(content: Content) -> some View {
        if rail {
            content.safeAreaInset(edge: .top, spacing: 0) { field }
        } else {
            content.searchable(text: $text, placement: placement, prompt: Text(prompt))
        }
    }

    private var field: some View {
        HStack(spacing: Space.s) {
            Image(systemName: "magnifyingglass")
                .foregroundStyle(Theme.textSecondary)
                .accessibilityHidden(true)
            TextField(prompt, text: $text)
                .submitLabel(.search)
                .autocorrectionDisabled()
                .accessibilityIdentifier("listSearch")
            if !text.isEmpty {
                Button { text = "" } label: {
                    Image(systemName: "xmark.circle.fill").foregroundStyle(Theme.textSecondary)
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Suche leeren")
            }
        }
        .padding(.horizontal, Space.m)
        .frame(minHeight: Size.minTap)
        .background(Theme.surface, in: Capsule())
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.s)
        .background(Theme.canvas)
    }
}

extension View {
    /// Suche über einer Liste, passend zu iPhone und iPad.
    func listSearch(text: Binding<String>, prompt: String, placement: SearchFieldPlacement = .automatic) -> some View {
        modifier(ListSearch(text: text, prompt: prompt, placement: placement))
    }
}

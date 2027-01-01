import SwiftUI

/// Suchfeld auf der Seite (Baustellen, Kunden, Chat): steht immer sichtbar über der Liste.
struct PageSearchField: View {
    @Binding var text: String
    let prompt: String
    /// Setzt von außen die Eingabe ins Feld („Suchen“ auf der Startseite).
    var isPresented: Binding<Bool> = .constant(false)
    @FocusState private var isFocused: Bool

    var body: some View {
        HStack(spacing: Space.s) {
            Image(systemName: "magnifyingglass")
                .foregroundStyle(Theme.textSecondary)
                .accessibilityHidden(true)
            TextField("", text: $text, prompt: Text(prompt).foregroundStyle(Theme.textTertiary))
                .focused($isFocused)
                .submitLabel(.search)
                .autocorrectionDisabled()
                .accessibilityLabel(prompt)
                .accessibilityIdentifier("pageSearch")
            if !text.isEmpty {
                Button { text = "" } label: {
                    Image(systemName: "xmark.circle.fill")
                        .foregroundStyle(Theme.textTertiary)
                        .frame(width: 32, height: Size.minTap)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("Suche löschen")
            }
        }
        .font(Typo.body)
        .padding(.horizontal, Space.m)
        .frame(minHeight: 46)
        .background(Theme.surface, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
            .strokeBorder(isFocused ? Theme.accentFill : Theme.fieldBorder, lineWidth: isFocused ? 2 : 1))
        .contentShape(Rectangle())
        .onTapGesture { isFocused = true }
        .onChange(of: isPresented.wrappedValue, initial: true) { _, new in
            guard new else { return }
            isFocused = true
            isPresented.wrappedValue = false
        }
    }
}

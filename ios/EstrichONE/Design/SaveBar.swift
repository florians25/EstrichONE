import SwiftUI

/// Abschließen einer Eingabemaske. Auf dem iPhone ein großer Knopf am unteren Rand, gut mit dem Daumen erreichbar; solange die
/// Tastatur offen ist, steht er in der Leiste darüber. Auf dem iPad oben rechts in der Kopfzeile.
struct SaveBar: ViewModifier {
    let title: String
    var isDisabled = false
    var isBusy = false
    let identifier: String
    let action: () -> Void
    @Environment(\.horizontalSizeClass) private var sizeClass
    @State private var isTyping = false

    private var isCompact: Bool { sizeClass != .regular }

    func body(content: Content) -> some View {
        content
            .safeAreaInset(edge: .bottom, spacing: 0) {
                if isCompact, !isTyping {
                    Button(action: action) { ActionLabel(LocalizedStringKey(title), isBusy: isBusy) }
                        .primaryActionStyle()
                        .controlSize(.large)
                        .disabled(isDisabled || isBusy)
                        .accessibilityIdentifier(identifier)
                        .padding(.horizontal, Space.l)
                        .padding(.top, Space.s)
                        .padding(.bottom, Space.m)
                        .background(Theme.surface.ignoresSafeArea(edges: .bottom))
                        .overlay(alignment: .top) { Theme.separator.frame(height: 1) }
                }
            }
            .toolbar {
                if !isCompact {
                    ToolbarItem(placement: .confirmationAction) {
                        if isBusy {
                            ProgressView()
                        } else {
                            Button(title, action: action)
                                .disabled(isDisabled)
                                .accessibilityIdentifier(identifier)
                        }
                    }
                }
            }
            .formKeyboard(isTyping: $isTyping, save: isCompact ? KeyboardSave(title: title, isDisabled: isDisabled || isBusy,
                                                                             identifier: identifier, action: action) : nil)
    }
}

/// „Sichern“ in der Leiste über der Tastatur.
struct KeyboardSave {
    let title: String
    let isDisabled: Bool
    let identifier: String
    let action: () -> Void
}

extension View {
    /// Knopf zum Abschließen einer Eingabemaske (`SaveBar`).
    func saveBar(_ title: String = "Sichern", disabled: Bool = false, busy: Bool = false, id: String, action: @escaping () -> Void) -> some View {
        modifier(SaveBar(title: title, isDisabled: disabled, isBusy: busy, identifier: id, action: action))
    }
}

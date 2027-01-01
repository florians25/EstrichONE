import SwiftUI
import UIKit

/// Bildschirmtastatur in Formularen: schließen und das Feld mit dem Fokus sichtbar halten.
@MainActor
enum Keyboard {
    static func dismiss() {
        UIApplication.shared.sendAction(#selector(UIResponder.resignFirstResponder), to: nil, from: nil, for: nil)
    }

    /// Rückt das Feld, in dem gerade geschrieben wird, in den sichtbaren Bereich über der Tastatur (z. B. wenn darüber
    /// Hinweise erscheinen und es nach unten schieben). Bei langen Texten zählt die Schreibmarke.
    static func revealInput() {
        let windows = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.flatMap(\.windows)
        guard let input = windows.lazy.compactMap({ firstResponder(in: $0) }).first else { return }
        var parent = input.superview
        while let view = parent, view is UITextView || !(view is UIScrollView) { parent = view.superview }
        guard let scroll = parent as? UIScrollView else { return }
        var area = input.bounds
        if area.height > 120, let text = input as? UITextInput, let selection = text.selectedTextRange {
            let caret = text.caretRect(for: selection.end)
            if caret.minY.isFinite, caret.height > 0 { area = CGRect(x: 0, y: caret.minY, width: 1, height: caret.height) }
        }
        scroll.scrollRectToVisible(input.convert(area, to: scroll).insetBy(dx: 0, dy: -Space.m), animated: true)
    }

    private static func firstResponder(in view: UIView) -> UIView? {
        if view.isFirstResponder { return view }
        for child in view.subviews {
            if let found = firstResponder(in: child) { return found }
        }
        return nil
    }

    /// Höhe, die die Tastatur vom Bildschirm verdeckt; nur die schmale Leiste einer angeschlossenen Tastatur zählt nicht.
    fileprivate static func covers(_ notification: Notification) -> Bool {
        guard let frame = notification.userInfo?[UIResponder.keyboardFrameEndUserInfoKey] as? CGRect,
              let screen = notification.object as? UIScreen ?? windowScreen else { return false }
        return screen.bounds.maxY - frame.minY > 160
    }

    private static var windowScreen: UIScreen? {
        UIApplication.shared.connectedScenes.compactMap { ($0 as? UIWindowScene)?.screen }.first
    }
}

private struct FormKeyboard: ViewModifier {
    @Binding var isTyping: Bool
    var save: KeyboardSave?
    @State private var isOpen = false

    func body(content: Content) -> some View {
        content
            .scrollDismissesKeyboard(.interactively)
            // Die Leiste mit „Fertig“ schwebt über der Tastatur und zählt nicht zum sicheren Bereich: Platz dafür freihalten,
            // sonst endet das Feld mit dem Fokus hinter ihr.
            .safeAreaInset(edge: .bottom, spacing: 0) {
                if isOpen { Color.clear.frame(height: 56) }
            }
            .toolbar {
                ToolbarItemGroup(placement: .keyboard) {
                    if let save {
                        Button("Fertig") { Keyboard.dismiss() }
                            .accessibilityIdentifier("keyboardDone")
                        Spacer()
                        Button(save.title) {
                            Keyboard.dismiss()
                            save.action()
                        }
                        .fontWeight(.semibold)
                        .disabled(save.isDisabled)
                        .accessibilityIdentifier(save.identifier)
                    } else {
                        Spacer()
                        Button("Fertig") { Keyboard.dismiss() }
                            .fontWeight(.semibold)
                            .accessibilityIdentifier("keyboardDone")
                    }
                }
            }
            .onReceive(NotificationCenter.default.publisher(for: UIResponder.keyboardWillChangeFrameNotification)) { update(Keyboard.covers($0)) }
            .onReceive(NotificationCenter.default.publisher(for: UIResponder.keyboardWillHideNotification)) { _ in update(false) }
            .onReceive(NotificationCenter.default.publisher(for: UIResponder.keyboardDidShowNotification)) { _ in Keyboard.revealInput() }
    }

    private func update(_ open: Bool) {
        isOpen = open
        isTyping = open
    }
}

extension View {
    /// Formular, in dem die Tastatur nichts verdeckt: Wischen und „Fertig“ schließen sie, das Feld mit dem Fokus bleibt sichtbar.
    /// `isTyping` meldet die offene Tastatur, damit eine Leiste am unteren Rand solange Platz macht.
    /// `save` zeigt das Sichern in der Leiste über der Tastatur.
    func formKeyboard(isTyping: Binding<Bool> = .constant(false), save: KeyboardSave? = nil) -> some View {
        modifier(FormKeyboard(isTyping: isTyping, save: save))
    }
}

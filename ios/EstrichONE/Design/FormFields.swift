import SwiftUI

/// Bausteine aller Eingabemasken: Beschriftung über dem Feld, große Felder, Auswahl zum Antippen. Zuerst steht nur, was
/// gebraucht wird; seltene Angaben klappt `MoreFields` auf.

/// Eingabe mit Beschriftung darüber und kurzem Hinweis darunter.
struct FieldBox<Content: View>: View {
    private let title: String
    private let required: Bool
    private let hint: String?
    private let content: Content

    init(_ title: String, required: Bool = false, hint: String? = nil, @ViewBuilder content: () -> Content) {
        self.title = title
        self.required = required
        self.hint = hint
        self.content = content()
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            BasicsInputLabel(title: title, required: required)
            content
            if let hint {
                Text(hint)
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .padding(.vertical, Space.xs)
        .listRowSeparator(.hidden)
    }
}

/// Textfeld mit Beschriftung; mehrzeilig und mit Mikrofon im Feld, wenn gewünscht.
struct FormTextField: View {
    let title: String
    @Binding var text: String
    var prompt = ""
    var required = false
    var lines: ClosedRange<Int> = 1...3
    var dictation = false
    var hint: String?
    let identifier: String

    var body: some View {
        FieldBox(title, required: required, hint: hint) {
            PadTextInput(prompt: prompt, label: title, text: $text, lines: lines, dictation: dictation, identifier: identifier)
        }
    }
}

/// Zahl mit Einheit, große Ziffern und Ziffernblock.
struct FormNumberField: View {
    let title: String
    @Binding var text: String
    var unit: String?
    var prompt = "0"
    var required = false
    var decimals = true
    var hint: String?
    let identifier: String

    var body: some View {
        FieldBox(title, required: required, hint: hint) {
            HStack(spacing: Space.s) {
                TextField(prompt, text: $text)
                    .keyboardType(decimals ? .decimalPad : .numberPad)
                    .monospacedDigit()
                    .accessibilityLabel(title)
                    .accessibilityIdentifier(identifier)
                if let unit {
                    Text(unit).foregroundStyle(Theme.textSecondary)
                }
            }
            .basicsTextInput()
        }
    }
}

/// Auswahl weniger Möglichkeiten: gleich große Schaltflächen, die gewählte in Markenblau.
struct FormChoice<Value: Hashable>: View {
    let values: [Value]
    @Binding var selection: Value
    /// Kleinste Breite einer Schaltfläche; danach richtet sich, wie viele nebeneinander stehen.
    var minWidth: CGFloat = 104
    var identifier = "formChoice"
    let label: (Value) -> String
    @State private var width: CGFloat = 320

    /// So viele nebeneinander, wie lesbar passen; wenige teilen sich die ganze Breite.
    private var columns: [GridItem] {
        let fitting = Int((width + Space.s) / (minWidth + Space.s))
        return Array(repeating: GridItem(.flexible(), spacing: Space.s), count: max(1, min(values.count, fitting)))
    }

    var body: some View {
        LazyVGrid(columns: columns, spacing: Space.s) {
            ForEach(values, id: \.self) { value in
                PadChoice(title: label(value), isSelected: selection == value) { selection = value }
            }
        }
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier(identifier)
    }
}

/// „Weitere Angaben“: zugeklappt, bis jemand sie braucht oder schon etwas darin steht.
struct MoreFields<Content: View>: View {
    private let detail: String?
    private let isFilled: Bool
    private let content: () -> Content
    @State private var isOpen = false

    init(_ detail: String? = nil, isFilled: Bool = false, @ViewBuilder content: @escaping () -> Content) {
        self.detail = detail
        self.isFilled = isFilled
        self.content = content
    }

    var body: some View {
        Section {
            Button {
                withAnimation { isOpen.toggle() }
            } label: {
                HStack(spacing: Space.m) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Weitere Angaben")
                            .font(Typo.bodyStrong)
                            .foregroundStyle(Theme.accent)
                        if let detail, !isOpen {
                            Text(detail)
                                .font(Typo.meta)
                                .foregroundStyle(Theme.textSecondary)
                                .multilineTextAlignment(.leading)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }
                    Spacer(minLength: 0)
                    Image(systemName: "chevron.down")
                        .font(Typo.subheadStrong)
                        .foregroundStyle(Theme.accent)
                        .rotationEffect(.degrees(isOpen ? 180 : 0))
                        .accessibilityHidden(true)
                }
                .frame(minHeight: Size.minTap)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityValue(isOpen ? "aufgeklappt" : "zugeklappt")
            .accessibilityIdentifier("moreFields")
            .onChange(of: isFilled, initial: true) { _, filled in
                if filled { isOpen = true }
            }
        }
        if isOpen { content() }
    }
}

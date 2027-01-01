import SwiftUI

/// Umschalter zwischen wenigen Ansichten: eine weiße Leiste mit Rand, das gewählte Feld in Markenblau. Schreibweise wie `Picker`.
struct SegmentPicker<Value: Hashable, Content: View>: View {
    private let title: String
    @Binding private var selection: Value
    private let content: Content

    init(_ title: String, selection: Binding<Value>, @ViewBuilder content: () -> Content) {
        self.title = title
        _selection = selection
        self.content = content()
    }

    var body: some View {
        if #available(iOS 18.0, *) {
            segments
        } else {
            Picker(title, selection: $selection) { content }
                .pickerStyle(.segmented)
                .labelsHidden()
                .freeRow()
        }
    }

    @available(iOS 18.0, *)
    private var segments: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
        return Group(subviews: content) { items in
            HStack(spacing: 0) {
                ForEach(items) { item in
                    let value = item.containerValues.tag(for: Value.self)
                    segment(item, value: value, isSelected: value == selection)
                }
            }
        }
        .frame(height: 42)
        .background(Theme.surface)
        .clipShape(shape)
        .overlay(shape.strokeBorder(Theme.fieldBorder, lineWidth: 1))
        .accessibilityElement(children: .contain)
        .accessibilityLabel(title)
        .freeRow()
    }

    private func segment(_ label: some View, value: Value?, isSelected: Bool) -> some View {
        Button { if let value { selection = value } } label: {
            label
                .font(Typo.subheadStrong)
                .lineLimit(1)
                .minimumScaleFactor(0.75)
                .padding(.horizontal, Space.xs)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .foregroundStyle(isSelected ? Theme.onAccent : Theme.accent)
                .background(isSelected ? Theme.accentFill : Color.clear)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }
}

/// Auswahl aus einer Liste als Eingabefeld: Beschriftung darüber, im Feld der gewählte Wert und ein Pfeil. Schreibweise wie `Picker`.
struct FormPicker<Value: Hashable, Content: View>: View {
    private let title: String
    @Binding private var selection: Value
    private let content: Content

    init(_ title: String, selection: Binding<Value>, @ViewBuilder content: () -> Content) {
        self.title = title
        _selection = selection
        self.content = content()
    }

    var body: some View {
        if #available(iOS 18.0, *) {
            FieldBox(title) { menu }
        } else {
            Picker(title, selection: $selection) { content }
        }
    }

    @available(iOS 18.0, *)
    private var menu: some View {
        Menu {
            Picker(title, selection: $selection) { content }.pickerStyle(.inline)
        } label: {
            HStack(spacing: Space.s) {
                Group(subviews: content) { items in
                    if let item = items.first(where: { $0.containerValues.tag(for: Value.self) == selection }) {
                        item
                    } else {
                        Text("Bitte wählen").foregroundStyle(Theme.textTertiary)
                    }
                }
                .lineLimit(1)
                .frame(maxWidth: .infinity, alignment: .leading)
                FieldMark(symbol: "chevron.down")
            }
            .formField()
        }
        .buttonStyle(.plain)
        .accessibilityLabel(title)
    }
}

/// Datum oder Uhrzeit als Eingabefeld; Antippen klappt die Auswahl darunter auf. Schreibweise wie `DatePicker`.
struct FormDate: View {
    private enum Limit {
        case none, from(Date), upTo(Date), between(ClosedRange<Date>)
    }

    private let title: String
    @Binding private var selection: Date
    private let limit: Limit
    private let parts: DatePickerComponents
    @State private var isOpen = false

    init(_ title: String, selection: Binding<Date>, displayedComponents: DatePickerComponents = [.date, .hourAndMinute]) {
        self.init(title, selection, .none, displayedComponents)
    }

    init(_ title: String, selection: Binding<Date>, in range: PartialRangeFrom<Date>,
         displayedComponents: DatePickerComponents = [.date, .hourAndMinute]) {
        self.init(title, selection, .from(range.lowerBound), displayedComponents)
    }

    init(_ title: String, selection: Binding<Date>, in range: PartialRangeThrough<Date>,
         displayedComponents: DatePickerComponents = [.date, .hourAndMinute]) {
        self.init(title, selection, .upTo(range.upperBound), displayedComponents)
    }

    init(_ title: String, selection: Binding<Date>, in range: ClosedRange<Date>,
         displayedComponents: DatePickerComponents = [.date, .hourAndMinute]) {
        self.init(title, selection, .between(range), displayedComponents)
    }

    private init(_ title: String, _ selection: Binding<Date>, _ limit: Limit, _ parts: DatePickerComponents) {
        self.title = title
        _selection = selection
        self.limit = limit
        self.parts = parts
    }

    private var isTime: Bool { parts == .hourAndMinute }

    private var text: String {
        let day = selection.formatted(.dateTime.weekday(.abbreviated).day(.twoDigits).month(.twoDigits).year())
        let time = selection.formatted(.dateTime.hour().minute())
        if isTime { return time }
        return parts.contains(.hourAndMinute) ? "\(day), \(time)" : day
    }

    var body: some View {
        FieldBox(title) {
            VStack(spacing: 0) {
                Button {
                    Keyboard.dismiss()
                    withAnimation(.snappy) { isOpen.toggle() }
                } label: {
                    HStack(spacing: Space.s) {
                        Text(text).monospacedDigit().frame(maxWidth: .infinity, alignment: .leading)
                        FieldMark(symbol: isTime ? "clock" : "calendar")
                    }
                    .padding(.horizontal, Space.l)
                    .padding(.vertical, Space.s)
                    .frame(minHeight: PadEditor.control)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(title)
                .accessibilityValue(text)
                .accessibilityHint(isOpen ? "Auswahl schließen" : "Auswahl öffnen")
                if isOpen {
                    picker
                        .labelsHidden()
                        .tint(Theme.accentFill)
                        .padding(.horizontal, Space.s)
                        .padding(.bottom, Space.s)
                }
            }
            .font(Typo.body)
            .foregroundStyle(Theme.textPrimary)
            .fieldFrame(isFocused: isOpen)
        }
    }

    @ViewBuilder
    private var picker: some View {
        if isTime {
            control.datePickerStyle(.wheel)
        } else {
            control.datePickerStyle(.graphical)
        }
    }

    @ViewBuilder
    private var control: some View {
        switch limit {
        case .none: DatePicker(title, selection: $selection, displayedComponents: parts)
        case .from(let first): DatePicker(title, selection: $selection, in: first..., displayedComponents: parts)
        case .upTo(let last): DatePicker(title, selection: $selection, in: ...last, displayedComponents: parts)
        case .between(let range): DatePicker(title, selection: $selection, in: range, displayedComponents: parts)
        }
    }
}

/// Blaues Zeichen rechts in einem Eingabefeld.
private struct FieldMark: View {
    let symbol: String

    var body: some View {
        Image(systemName: symbol)
            .font(.subheadline.weight(.semibold))
            .foregroundStyle(Theme.accent)
            .accessibilityHidden(true)
    }
}

private extension View {
    func formField() -> some View {
        font(Typo.body)
            .foregroundStyle(Theme.textPrimary)
            .padding(.horizontal, Space.l)
            .padding(.vertical, Space.s)
            .frame(minHeight: PadEditor.control)
            .contentShape(Rectangle())
            .fieldFrame()
    }
}

extension View {
    /// Nach links wischen löscht die Zeile.
    func deletable(_ action: @escaping () -> Void) -> some View {
        swipeActions(edge: .trailing) {
            Button("Löschen", systemImage: "trash", role: .destructive, action: action)
        }
    }
}

import EstrichCore
import SwiftUI

/// Maße der Bearbeitung auf dem iPad.
enum PadEditor {
    /// Ab dieser Breite stehen die Eingaben zweispaltig, darunter gilt das Formular des iPhones.
    static let minWidth: CGFloat = 560
    /// Ab dieser Breite (Querformat) stehen zwei Karten nebeneinander.
    static let twoCards: CGFloat = 980
    /// Rand der Seite, bündig mit dem Kopf.
    static let edge: CGFloat = Space.l
    /// Innenabstand der Karten und Abstand der Felder.
    static let margin: CGFloat = 20
    /// Alle Eingaben gleich hoch.
    static let control: CGFloat = 52
}

/// „Bauakte bearbeiten“ auf dem iPad: oben Bauvorhaben mit „Sichern“, darunter fünf gleich breite Register mit ihrem Stand,
/// dann die Angaben des gewählten Registers in Karten. Kurze Eingaben stehen paarweise nebeneinander, alle gleich hoch.
struct PadBasicsEditor: View {
    let bauakte: Bauakte
    let schema: FormSchema
    let lists: ValueLists
    let parties: [BauakteParty]
    let restoredAt: Date?
    let saving: Bool
    @Binding var step: BasicsStep
    @Binding var values: [String: JSONValue]
    @Binding var siteNotes: String
    @Binding var remarks: String
    let discardDraft: () -> Void
    /// Beteiligten ändern, ohne Angabe neu anlegen.
    let editParty: (BauakteParty?) -> Void
    let capture: (FormSchema.Field) -> Void
    let save: () -> Void

    @State private var width: CGFloat = 0
    @State private var editsAddress = false

    private var guide: BasicsGuide { BasicsGuide(schema: schema) }
    private var hasTwoCards: Bool { width >= PadEditor.twoCards }

    var body: some View {
        VStack(spacing: 0) {
            header
            tabs
                .padding(.horizontal, PadEditor.edge)
                .padding(.vertical, Space.l)
            ScrollView {
                VStack(alignment: .leading, spacing: Space.l) {
                    if let restoredAt { DraftRestoredNotice(savedAt: restoredAt, discard: discardDraft) }
                    content
                    stepButtons
                }
                .padding(.horizontal, PadEditor.edge)
                .padding(.bottom, Space.xl)
            }
            // Jedes Register beginnt oben.
            .id(step)
        }
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
        .largeSheet(isPresented: $editsAddress) {
            SiteAddressEditView(bauakte: bauakte) { _ in editsAddress = false }
        }
    }

    // MARK: Kopf und Register

    private var header: some View {
        BrandHeader {
            Button(action: save) {
                ActionLabel("Sichern", systemImage: "checkmark", isBusy: saving)
                    .frame(minWidth: 120)
            }
            .buttonStyle(HeaderSaveStyle())
            .fixedSize()
            .disabled(saving)
            .accessibilityIdentifier("saveProjectButton")
        } detail: {
            VStack(alignment: .leading, spacing: Space.xxs) {
                Text(bauakte.title)
                    .font(Typo.title)
                    .lineLimit(2)
                    .accessibilityAddTraits(.isHeader)
                if let number = bauakte.number {
                    Text(number)
                        .font(Typo.subhead)
                        .foregroundStyle(.white.opacity(0.85))
                }
            }
        } below: {
            EmptyView()
        }
    }

    private var tabs: some View {
        HStack(spacing: Space.s) {
            ForEach(BasicsStep.allCases) { item in
                Button { step = item } label: { tab(item) }
                    .buttonStyle(TileButtonStyle())
                    .accessibilityLabel("\(item.title), \(status(item))")
                    .accessibilityAddTraits(item == step ? .isSelected : [])
                    .accessibilityIdentifier("basicsStep-\(item.rawValue)")
            }
        }
    }

    private func tab(_ item: BasicsStep) -> some View {
        let isSelected = item == step
        let isMarked = guide.state(item, values: values).isMarked
        return VStack(spacing: Space.xs) {
            Image(systemName: item.symbol)
                .font(.title3.weight(SymbolWeight.control))
                .foregroundStyle(isSelected ? Theme.onAccent : Theme.accent)
                .frame(height: 26)
            Text(item.shortTitle)
                .font(Typo.subheadStrong)
                .foregroundStyle(isSelected ? Theme.onAccent : Theme.textPrimary)
            Text(status(item))
                .font(isMarked ? Typo.labelStrong : Typo.label)
                .foregroundStyle(isSelected ? Theme.onAccent.opacity(0.9) : (isMarked ? Theme.warning : Theme.textSecondary))
        }
        .lineLimit(1)
        .minimumScaleFactor(0.7)
        .padding(.horizontal, Space.xs)
        .padding(.vertical, Space.m)
        .frame(maxWidth: .infinity)
        .background(isSelected ? Theme.accentFill : Theme.surface, in: RoundedRectangle(cornerRadius: Radius.l, style: .continuous))
        .contentShape(RoundedRectangle(cornerRadius: Radius.l, style: .continuous))
    }

    /// Kurzer Stand im Register: „2 offen“, „8 von 9“, „4 erfasst“.
    private func status(_ item: BasicsStep) -> String {
        let state = guide.state(item, values: values)
        switch item {
        case .parties:
            return parties.isEmpty ? "Keine" : "\(parties.count) erfasst"
        case .texts:
            let count = [siteNotes, remarks].filter { !$0.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }.count + state.filled
            return count == 0 ? "Keine" : "\(count) erfasst"
        default:
            if state.isMarked { return "\(state.missing.count) offen" }
            return state.total == 0 ? "Keine Felder" : "\(state.filled) von \(state.total)"
        }
    }

    // MARK: Inhalt

    @ViewBuilder
    private var content: some View {
        switch step {
        case .object:
            addressCard
            fieldCards
        case .conditions, .schedule:
            fieldCards
        case .parties:
            partiesCard
        case .texts:
            textCards
            if !guide.groups(.texts).isEmpty { fieldCards }
        }
    }

    private var addressCard: some View {
        PadCard(title: "Baustelle", symbol: "mappin.and.ellipse") {
            Text(bauakte.addressLine ?? "Noch keine Adresse erfasst")
                .font(Typo.body)
                .foregroundStyle(bauakte.addressLine == nil ? Theme.textSecondary : Theme.textPrimary)
                .fixedSize(horizontal: false, vertical: true)
        } trailing: {
            Button { editsAddress = true } label: { Label("Adresse ändern", systemImage: "pencil") }
                .estrichButton(.secondary)
                .accessibilityIdentifier("basicsAddress")
        }
    }

    @ViewBuilder
    private var fieldCards: some View {
        let groups = guide.groups(step)
        if groups.isEmpty {
            PadCard(title: step.title, symbol: step.symbol) {
                Text("Für diesen Schritt sind im Formular Ihres Betriebs keine Felder vorgesehen.")
                    .foregroundStyle(Theme.textSecondary)
            }
        } else if hasTwoCards, groups.count > 1 {
            HStack(alignment: .top, spacing: Space.l) {
                ForEach(0..<2, id: \.self) { column in
                    VStack(spacing: Space.l) {
                        ForEach(groups.enumerated().filter { $0.offset % 2 == column }.map(\.element)) { card($0) }
                    }
                    .frame(maxWidth: .infinity)
                }
            }
        } else {
            ForEach(groups) { card($0) }
        }
    }

    private func card(_ group: FormSchema.Group) -> some View {
        PadCard(title: group.label, symbol: Self.symbol(group, step: step)) {
            PadFieldGrid(fields: group.fields, schema: schema, lists: lists, values: $values, bauakteId: bauakte.id, onCamera: capture)
        }
    }

    private static func symbol(_ group: FormSchema.Group, step: BasicsStep) -> String {
        group.key == "estrich" ? "square.3.layers.3d" : step.symbol
    }

    private var textCards: some View {
        let layout = hasTwoCards ? AnyLayout(HStackLayout(alignment: .top, spacing: Space.l)) : AnyLayout(VStackLayout(spacing: Space.l))
        return layout {
            PadCard(title: "Hinweise und Zugang", symbol: "exclamationmark.bubble") {
                PadTextInput(prompt: "Zufahrt, Schlüssel, Pumpenstandort, Behinderungen", label: "Hinweise und Zugang", text: $siteNotes,
                             lines: 7...20, dictation: true, identifier: "siteNotesField")
                Text("Für alle in der Bauakte und auf Heute hervorgehoben.")
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
            }
            PadCard(title: "Bemerkungen", symbol: "text.bubble") {
                PadTextInput(prompt: "Absprachen, Besonderheiten, Hinweise für Büro und Kolonne", label: "Bemerkungen", text: $remarks,
                             lines: 7...20, dictation: true, identifier: "remarksField")
                Text("Für alle in der Bauakte sichtbar.")
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
            }
        }
    }

    private var partiesCard: some View {
        PadCard(title: "Beteiligte", symbol: "person.2") {
            if parties.isEmpty {
                Text("Noch keine Beteiligten erfasst.")
                    .foregroundStyle(Theme.textSecondary)
            }
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 300), spacing: Space.m, alignment: .top)], spacing: Space.m) {
                ForEach(parties) { party in
                    Button { editParty(party) } label: { partyTile(party) }
                        .buttonStyle(TileButtonStyle())
                        .accessibilityIdentifier("basicsParty")
                }
            }
            Text("Beteiligte werden gleich gespeichert, auch ohne Verbindung.")
                .font(Typo.meta)
                .foregroundStyle(Theme.textSecondary)
        } trailing: {
            Button { editParty(nil) } label: { Label("Hinzufügen", systemImage: "person.badge.plus") }
                .estrichButton(.secondary)
                .accessibilityIdentifier("basicsAddParty")
        }
    }

    private func partyTile(_ party: BauakteParty) -> some View {
        HStack(spacing: Space.m) {
            Avatar(name: party.name, size: 44)
            VStack(alignment: .leading, spacing: Space.xxs) {
                Text(party.name)
                    .font(Typo.bodyStrong)
                    .foregroundStyle(Theme.textPrimary)
                    .lineLimit(1)
                Text(party.isPrimary ? "\(party.role.title), Hauptkontakt" : party.role.title)
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .lineLimit(1)
                Text(party.phone ?? party.mobile ?? "Keine Telefonnummer")
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .lineLimit(1)
            }
            Spacer(minLength: Space.s)
            Image(systemName: "pencil")
                .font(Typo.subheadStrong)
                .foregroundStyle(Theme.accent)
                .accessibilityHidden(true)
        }
        .padding(Space.m)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Theme.fill, in: RoundedRectangle(cornerRadius: Radius.l, style: .continuous))
    }

    /// Am Ende der Angaben: zum vorigen und nächsten Register, ohne nach oben zu müssen.
    private var stepButtons: some View {
        HStack(spacing: Space.m) {
            if let previous = step.previous {
                Button { step = previous } label: { Label(previous.title, systemImage: "chevron.left") }
                    .estrichButton(.secondary, size: .regular)
                    .accessibilityIdentifier("basicsBack")
            }
            Spacer(minLength: 0)
            if let next = step.next {
                Button { step = next } label: {
                    HStack(spacing: Space.s) {
                        Text("Weiter: \(next.title)")
                        Image(systemName: "chevron.right").imageScale(.medium).accessibilityHidden(true)
                    }
                }
                    .estrichButton(.secondary, size: .regular)
                    .accessibilityIdentifier("basicsNext")
            }
        }
    }
}

/// Karte der Bearbeitung: Symbol und Titel oben, rechts auf Wunsch eine Aktion, darunter der Inhalt.
struct PadCard<Content: View, Trailing: View>: View {
    /// Ohne Titel (das Fenster nennt ihn schon) entfällt die Überschrift.
    let title: String?
    let symbol: String
    @ViewBuilder let content: () -> Content
    @ViewBuilder let trailing: () -> Trailing

    var body: some View {
        VStack(alignment: .leading, spacing: Space.l) {
            if let title {
                HStack(spacing: Space.m) {
                    IconBadge(symbol: symbol)
                    Text(title)
                        .font(Typo.section)
                        .foregroundStyle(Theme.textPrimary)
                        .accessibilityAddTraits(.isHeader)
                    Spacer(minLength: Space.s)
                    trailing()
                }
            }
            content()
        }
        .padding(PadEditor.margin)
        .frame(maxWidth: .infinity, alignment: .leading)
        .card()
    }
}

extension PadCard where Trailing == EmptyView {
    init(title: String?, symbol: String = "", @ViewBuilder content: @escaping () -> Content) {
        self.init(title: title, symbol: symbol, content: content, trailing: { EmptyView() })
    }
}

/// Felder in zwei gleich breiten Spalten; Aufteilung nach ``BasicsGuide/rows(_:values:lists:)``.
struct PadFieldGrid: View {
    let fields: [FormSchema.Field]
    let schema: FormSchema
    let lists: ValueLists
    @Binding var values: [String: JSONValue]
    let bauakteId: UUID
    let onCamera: (FormSchema.Field) -> Void

    var body: some View {
        let guide = BasicsGuide(schema: schema)
        let rows = guide.rows(fields, values: values, lists: lists)
        VStack(alignment: .leading, spacing: PadEditor.margin) {
            if rows.isEmpty {
                Text("Für diesen Abschnitt sind im Formular Ihres Betriebs keine Felder vorgesehen.")
                    .foregroundStyle(Theme.textSecondary)
            }
            ForEach(rows, id: \.first?.id) { row in
                HStack(alignment: .top, spacing: PadEditor.margin) {
                    ForEach(row) { field in
                        PadFieldInput(field: field, schema: schema, lists: lists, values: $values,
                                      important: guide.importantKeys.contains(field.key), dictation: guide.offersDictation(field),
                                      bauakteId: bauakteId, onCamera: { onCamera(field) })
                    }
                    // Einzelne kurze Eingabe (Zahl, Auswahl) bleibt in ihrer Spalte; Texte nutzen die ganze Breite.
                    if row.count == 1, let field = row.first, field.type != .text, !BasicsGuide.isWideInput(field, values: values, lists: lists) {
                        Color.clear.frame(maxWidth: .infinity, maxHeight: 1)
                    }
                }
            }
        }
    }
}

/// Ein Feld der Bearbeitung auf dem iPad: Bezeichnung oben, darunter die Eingabe in einheitlicher Höhe.
struct PadFieldInput: View {
    let field: FormSchema.Field
    let schema: FormSchema
    let lists: ValueLists
    @Binding var values: [String: JSONValue]
    let important: Bool
    let dictation: Bool
    let bauakteId: UUID
    let onCamera: () -> Void

    private var current: JSONValue { FormSchema.value(field, in: values) }
    private var isEmpty: Bool { FormSchema.isEmpty(current) }
    private var text: Binding<String> {
        Binding { current.string ?? "" } set: { set($0.isEmpty ? .null : .string($0)) }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            HStack(spacing: Space.s) {
                Text(field.required ? "\(field.label) *" : field.label)
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.textSecondary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
                if isEmpty, field.required || important {
                    Chip(text: field.required ? "Pflicht" : "Offen", tone: .warning)
                        .accessibilityIdentifier("basicsMissing-\(field.key)")
                }
            }
            // Gleiche Höhe mit und ohne Hinweis: Die Eingaben einer Zeile stehen auf einer Linie.
            .frame(minHeight: 26, alignment: .leading)
            input
            if field.photoKey != nil {
                FieldPhotosEditor(bauakteId: bauakteId, field: field, values: $values, isWide: true, onCamera: onCamera)
            }
        }
        .frame(maxWidth: .infinity, alignment: .topLeading)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("basicsField-\(field.key)")
    }

    @ViewBuilder
    private var input: some View {
        switch BasicsGuide.input(for: field, lists: lists, current: current.string) {
        case .tiles:
            let options = lists.options(field.list ?? "", keeping: current.string)
            if BasicsGuide.tilesAsRows(options.map(\.label)) { menu(options) } else { choices(options) }
        case .list:
            menu(lists.options(field.list ?? "", keeping: current.string))
        case .yesNo:
            HStack(spacing: Space.s) {
                PadChoice(title: "Ja", isSelected: current.bool == true) { set(current.bool == true ? .null : .bool(true)) }
                    .accessibilityIdentifier("basicsYes-\(field.key)")
                PadChoice(title: "Nein", isSelected: current.bool == false) { set(current.bool == false ? .null : .bool(false)) }
                    .accessibilityIdentifier("basicsNo-\(field.key)")
            }
        case .stepper:
            BasicsNumberInput(field: field, value: Binding { current.number } set: { set($0.map { JSONValue.number($0) } ?? .null) })
        case .date:
            date
        case .floors:
            FloorMultiChips(title: "Antippen, mehrere möglich",
                            text: Binding { current.string } set: { set($0.map { JSONValue.string($0) } ?? .null) })
        case .text:
            PadTextInput(prompt: field.help ?? "Keine Angabe", label: field.label, text: text, lines: 1...4, dictation: dictation,
                         identifier: "schemaField-\(field.key)")
        case .longText:
            PadTextInput(prompt: field.help ?? "Keine Angabe", label: field.label, text: text, lines: 5...16, dictation: dictation,
                         identifier: "schemaField-\(field.key)")
        }
    }

    private func set(_ value: JSONValue) {
        values = schema.clearingHidden(FormSchema.setting(value, for: field, in: values))
    }

    private func choices(_ options: [ValueListItem]) -> some View {
        ChoiceGrid(field: field, options: options, selection: current.string) { set($0.map { JSONValue.string($0) } ?? .null) }
    }

    /// Lange Listen und lange Bezeichnungen als Auswahl, die an Ort und Stelle aufklappt.
    private func menu(_ options: [ValueListItem]) -> some View {
        FieldMenu(field: field, options: options, selection: current.string) { set($0.map { JSONValue.string($0) } ?? .null) }
    }

    @ViewBuilder
    private var date: some View {
        if let day = current.string.flatMap({ CalendarDay.date($0) }) {
            HStack(spacing: Space.s) {
                Image(systemName: "calendar")
                    .foregroundStyle(Theme.accent)
                    .accessibilityHidden(true)
                DatePicker(field.label, selection: Binding { day } set: { set(.string(CalendarDay.string($0))) }, displayedComponents: .date)
                    .datePickerStyle(.compact)
                    .labelsHidden()
                Spacer(minLength: Space.s)
                Button { set(.null) } label: {
                    Image(systemName: "xmark.circle.fill")
                        .foregroundStyle(Theme.textTertiary)
                        .frame(width: Size.minTap, height: Size.minTap)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("\(field.label) entfernen")
            }
            .padControl(trailing: Space.xs)
        } else {
            Button {
                set(.string(CalendarDay.string(Calendar.current.date(byAdding: .day, value: 14, to: .now) ?? .now)))
            } label: {
                HStack(spacing: Space.s) {
                    Image(systemName: "calendar.badge.plus")
                        .accessibilityHidden(true)
                    Text("Termin wählen")
                    Spacer(minLength: 0)
                }
                .font(Typo.body)
                .foregroundStyle(Theme.accent)
                .padControl()
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier("basicsDate-\(field.key)")
        }
    }
}

/// Auswahlliste eines Felds, klappt an Ort und Stelle auf (iPhone und iPad).
struct FieldMenu: View {
    let field: FormSchema.Field
    let options: [ValueListItem]
    let selection: String?
    let onSelect: (String?) -> Void

    var body: some View {
        let selected = options.first { $0.key == selection }
        Menu {
            Picker(field.label, selection: Binding { selection ?? "" } set: { onSelect($0.isEmpty ? nil : $0) }) {
                Text("Keine Angabe").tag("")
                ForEach(options) { item in
                    Text(item.isActive ? item.label : "\(item.label) (nicht mehr verwendet)").tag(item.key)
                }
            }
            .pickerStyle(.inline)
        } label: {
            HStack(spacing: Space.s) {
                Text(selected?.label ?? "Bitte wählen")
                    .font(Typo.body)
                    .foregroundStyle(selected == nil ? Theme.textSecondary : Theme.textPrimary)
                    .lineLimit(2)
                    .multilineTextAlignment(.leading)
                    .minimumScaleFactor(0.8)
                Spacer(minLength: 0)
                Image(systemName: "chevron.down")
                    .font(Typo.metaStrong)
                    .foregroundStyle(Theme.accent)
                    .accessibilityHidden(true)
            }
            // Schmal genug, dass „Zementestrich“ auch neben einem zweiten Feld nicht getrennt wird.
            .padControl(trailing: Space.m)
        }
        .buttonStyle(.plain)
        .accessibilityLabel("\(field.label), \(selected?.label ?? "Keine Angabe")")
        .accessibilityIdentifier("basicsList-\(field.key)")
    }
}

/// Wenige kurze Werte als gleich große Knöpfe; nochmaliges Antippen nimmt die Auswahl zurück.
struct ChoiceGrid: View {
    let field: FormSchema.Field
    let options: [ValueListItem]
    let selection: String?
    let onSelect: (String?) -> Void

    var body: some View {
        // Kurze Werte wie „C25-F4“ brauchen weniger Platz, dann passen drei nebeneinander.
        EvenColumns(minimum: options.allSatisfy { $0.label.count <= 10 } ? 100 : 136, spacing: Space.s) {
            ForEach(options) { item in
                let isSelected = selection == item.key
                PadChoice(title: item.label, isSelected: isSelected) { onSelect(isSelected ? nil : item.key) }
                    .accessibilityIdentifier("basicsOption-\(field.key)-\(item.key)")
            }
        }
    }
}

/// Gleich breite Spalten, die die Zeile ausfüllen und sich gleichmäßig verteilen (sechs Werte: 3 und 3 statt 5 und 1). Rechnet allein
/// mit der angebotenen Breite. Ein nachladendes Raster, das seine Breite selbst misst, brachte lange Formulare zum Stehen.
private struct EvenColumns: Layout {
    let minimum: CGFloat
    let spacing: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = Self.usable(proposal.width)
        let heights = rowHeights(width: width, subviews: subviews)
        return CGSize(width: width, height: heights.reduce(0, +) + spacing * CGFloat(max(0, heights.count - 1)))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let count = columns(subviews.count, width: bounds.width)
        let cell = cellWidth(bounds.width, columns: count)
        var y = bounds.minY
        for (row, height) in rowHeights(width: bounds.width, subviews: subviews).enumerated() {
            for (column, index) in (row * count ..< min(subviews.count, (row + 1) * count)).enumerated() {
                subviews[index].place(at: CGPoint(x: bounds.minX + CGFloat(column) * (cell + spacing), y: y),
                                      proposal: ProposedViewSize(width: cell, height: height))
            }
            y += height + spacing
        }
    }

    /// Ohne brauchbare Vorgabe die Breite eines Felds auf dem iPhone.
    private static func usable(_ width: CGFloat?) -> CGFloat {
        guard let width, width.isFinite else { return 340 }
        return max(0, width)
    }

    private func cellWidth(_ width: CGFloat, columns: Int) -> CGFloat {
        max(0, (width - spacing * CGFloat(columns - 1)) / CGFloat(columns))
    }

    private func rowHeights(width: CGFloat, subviews: Subviews) -> [CGFloat] {
        let count = columns(subviews.count, width: width)
        let cell = ProposedViewSize(width: cellWidth(width, columns: count), height: nil)
        return stride(from: 0, to: subviews.count, by: count).map { first in
            subviews[first ..< min(subviews.count, first + count)].map { $0.sizeThatFits(cell).height }.max() ?? 0
        }
    }

    private func columns(_ count: Int, width: CGFloat) -> Int {
        let fitting = max(1, Int((width + spacing) / (minimum + spacing)))
        guard count > fitting else { return max(1, count) }
        let rows = (count + fitting - 1) / fitting
        return (count + rows - 1) / rows
    }
}

/// Auswahl als Zeilen untereinander mit Haken, für lange Listen und lange Bezeichnungen. Zugeklappt steht nur der gewählte Wert da;
/// Antippen klappt die Liste am Feld auf, die Wahl klappt sie wieder zu. `alwaysOpen` beim Ändern einer einzelnen Angabe.
struct ChoiceList: View {
    let field: FormSchema.Field
    let options: [ValueListItem]
    let selection: String?
    var alwaysOpen = false
    let onSelect: (String?) -> Void
    @State private var isOpen = false

    var body: some View {
        let selected = options.first { $0.key == selection }
        let open = alwaysOpen || isOpen
        VStack(spacing: 0) {
            if !alwaysOpen {
                Button {
                    Keyboard.dismiss()
                    withAnimation(.snappy(duration: 0.2)) { isOpen.toggle() }
                } label: {
                    HStack(spacing: Space.s) {
                        Text(selected?.label ?? "Bitte wählen")
                            .font(selected == nil ? Typo.body : Typo.bodyStrong)
                            .foregroundStyle(selected == nil ? Theme.textSecondary : Theme.textPrimary)
                            .multilineTextAlignment(.leading)
                            .fixedSize(horizontal: false, vertical: true)
                        Spacer(minLength: 0)
                        Image(systemName: open ? "chevron.up" : "chevron.down")
                            .font(Typo.metaStrong)
                            .foregroundStyle(Theme.accent)
                            .accessibilityHidden(true)
                    }
                    .padding(.horizontal, Space.l)
                    .padding(.vertical, Space.s)
                    .frame(maxWidth: .infinity, minHeight: PadEditor.control)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("\(field.label), \(selected?.label ?? "Keine Angabe")")
                .accessibilityHint(open ? "Auswahl zuklappen" : "Auswahl aufklappen")
                .accessibilityIdentifier("basicsList-\(field.key)")
            }
            if open {
                ForEach(Array(options.enumerated()), id: \.element.id) { index, item in
                    if index > 0 || !alwaysOpen { Theme.separator.frame(height: 1) }
                    row(item.isActive ? item.label : "\(item.label) (nicht mehr verwendet)", isSelected: item.key == selection) { choose(item.key) }
                        .accessibilityIdentifier("basicsOption-\(field.key)-\(item.key)")
                }
                Theme.separator.frame(height: 1)
                row("Keine Angabe", isSelected: selected == nil, isQuiet: true) { choose(nil) }
                    .accessibilityIdentifier("basicsOption-\(field.key)-none")
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
        .fieldFrame()
        .sensoryFeedback(.selection, trigger: selection)
    }

    private func choose(_ key: String?) {
        onSelect(key)
        withAnimation(.snappy(duration: 0.2)) { isOpen = false }
    }

    private func row(_ title: String, isSelected: Bool, isQuiet: Bool = false, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: Space.m) {
                Text(title)
                    .font(isSelected ? Typo.bodyStrong : Typo.body)
                    .foregroundStyle(isQuiet ? Theme.textSecondary : Theme.textPrimary)
                    .multilineTextAlignment(.leading)
                    .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: 0)
                Image(systemName: isSelected ? "checkmark.circle.fill" : "circle")
                    .font(.title3)
                    .foregroundStyle(isSelected ? Theme.accent : Theme.fieldBorder)
                    .accessibilityHidden(true)
            }
            .padding(.horizontal, Space.l)
            .padding(.vertical, Space.s)
            .frame(maxWidth: .infinity, minHeight: 48)
            .background(isSelected && !isQuiet ? Theme.accentSoft : Color.clear)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(isSelected ? .isSelected : [])
    }
}

/// Auswahl in einheitlicher Höhe; die gewählte Möglichkeit ist in der Markenfarbe gefüllt.
struct PadChoice: View {
    let title: String
    let isSelected: Bool
    let action: () -> Void

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
        Button {
            Keyboard.dismiss()
            action()
        } label: {
            // Der Haken zeigt die Wahl auch ohne Farbe; ist es zu eng dafür, steht nur der Text da.
            ViewThatFits(in: .horizontal) {
                if isSelected {
                    HStack(spacing: 6) {
                        Image(systemName: "checkmark").font(.footnote.weight(.bold)).accessibilityHidden(true)
                        Text(title).font(Typo.subheadStrong).lineLimit(1)
                    }
                }
                Text(title)
                    .font(Typo.subheadStrong)
                    .multilineTextAlignment(.center)
                    .lineLimit(2)
                    .minimumScaleFactor(0.8)
            }
            .foregroundStyle(isSelected ? Theme.onAccent : Theme.textPrimary)
            .padding(.horizontal, Space.s)
            .frame(maxWidth: .infinity, minHeight: PadEditor.control)
            .background(isSelected ? Theme.accentFill : Theme.surface, in: shape)
            .overlay(shape.strokeBorder(isSelected ? .clear : Theme.fieldBorder, lineWidth: 1))
            .contentShape(shape)
        }
        .buttonStyle(TileButtonStyle())
        .accessibilityAddTraits(isSelected ? .isSelected : [])
        .sensoryFeedback(.selection, trigger: isSelected)
    }
}

/// Textfeld in einheitlicher Höhe, wächst mit dem Text; das Mikrofon rechts im Feld diktiert hinein. Tonaufnahmen werden nie
/// gespeichert oder gesendet; die Erkennung läuft, wo das Gerät es kann, auf dem Gerät.
struct PadTextInput: View {
    let prompt: String
    let label: String
    @Binding var text: String
    let lines: ClosedRange<Int>
    let dictation: Bool
    let identifier: String

    @Environment(\.shotScene) private var shotScene
    @State private var speech = Dictation()
    @State private var base = ""
    @FocusState private var isFocused: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack(alignment: .top, spacing: Space.xs) {
                TextField(prompt, text: $text, axis: .vertical)
                    .focused($isFocused)
                    .lineLimit(lines)
                    .font(Typo.body)
                    .padding(.vertical, Space.m)
                    .frame(minHeight: PadEditor.control)
                    .accessibilityLabel(label)
                    .accessibilityIdentifier(identifier)
                if dictation, speech.isSupported {
                    Button(action: toggle) {
                        Image(systemName: speech.isActive ? "stop.circle.fill" : "mic")
                            .font(.body.weight(SymbolWeight.control))
                            .foregroundStyle(speech.isActive ? Theme.danger : Theme.accent)
                            .frame(width: Size.minTap, height: PadEditor.control)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel(speech.isActive ? "Diktat beenden" : "\(label) diktieren")
                    .accessibilityIdentifier("dictate-\(identifier)")
                }
            }
            .padControl(trailing: Space.xs, isFocused: isFocused)
            if let note {
                Text(note)
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .onAppear {
            speech.onTranscript = { transcript in text = base + transcript }
            #if DEBUG
            // Screenshot-Modus: laufendes Diktat vorführen (im Simulator gibt es kein Mikrofon).
            if shotScene == "tagebuch-diktat", identifier == "diaryTextField", !speech.isActive {
                base = ""
                speech.simulateListening("Estrich im Erdgeschoss eingebracht, 65 Millimeter. Randdämmstreifen im Bad nachgesetzt.")
            }
            #endif
        }
        .onDisappear { if speech.isActive { speech.stop() } }
    }

    private var note: String? {
        guard speech.isActive else { return speech.problem }
        return speech.onDevice ? "Bitte sprechen. Die Erkennung läuft auf dem Gerät, es wird nichts aufgezeichnet."
                               : "Bitte sprechen. Es wird nichts aufgezeichnet."
    }

    private func toggle() {
        if speech.isActive {
            speech.stop()
            return
        }
        let trimmed = text.trimmingCharacters(in: .whitespaces)
        base = trimmed.isEmpty ? "" : (text.hasSuffix(" ") || text.hasSuffix("\n") ? text : text + " ")
        Keyboard.dismiss()
        speech.toggle()
    }
}

extension View {
    /// Hinterlegtes Eingabefeld in einheitlicher Höhe.
    func padControl(trailing: CGFloat = Space.l, isFocused: Bool = false) -> some View {
        padding(.leading, Space.l)
            .padding(.trailing, trailing)
            .frame(maxWidth: .infinity, minHeight: PadEditor.control, alignment: .leading)
            .fieldFrame(isFocused: isFocused)
            .contentShape(RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
    }
}

import EstrichCore
import MapKit
import PhotosUI
import SwiftUI

/// Bausteine der Anlage einer Baustelle (`NewBauakteView`): Beschriftung mit Herkunft, Felder mit Zeichen, Karte, Fotos, Hinweise.

/// Beschriftung über einer Eingabe; rechts in Grün, woher der Wert stammt („aus dem Standort“, „automatisch“).
struct WizardField<Content: View>: View {
    let title: String
    var origin: String?
    @ViewBuilder let content: () -> Content

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            HStack(alignment: .firstTextBaseline, spacing: Space.xs) {
                Text(title)
                    .font(Typo.metaStrong)
                    .foregroundStyle(Theme.textSecondary)
                    .lineLimit(1)
                    .layoutPriority(1)
                Spacer(minLength: Space.xs)
                if let origin {
                    HStack(spacing: 3) {
                        Image(systemName: "checkmark").imageScale(.small).accessibilityHidden(true)
                        Text(origin)
                    }
                    .font(Typo.label)
                    .foregroundStyle(Theme.success)
                    .lineLimit(1)
                }
            }
            .minimumScaleFactor(0.75)
            .padding(.horizontal, 2)
            content()
        }
        .frame(maxWidth: .infinity, alignment: .topLeading)
    }
}

/// Frage eines Schritts mit kurzer Erklärung.
struct WizardQuestion: View {
    let title: String
    let hint: String

    var body: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(title)
                .font(Typo.title)
                .foregroundStyle(Theme.textPrimary)
                .accessibilityAddTraits(.isHeader)
            Text(hint)
                .font(Typo.subhead)
                .foregroundStyle(Theme.textSecondary)
                .fixedSize(horizontal: false, vertical: true)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.horizontal, 2)
    }
}

/// Zeile mit Symbol, Titel und Erklärung; rechts Pfeil, Kennzeichen oder Schalter.
struct WizardRow<Trailing: View>: View {
    var symbol: String?
    var tone: Tone = .blue
    let title: String
    let detail: String
    @ViewBuilder let trailing: () -> Trailing

    var body: some View {
        HStack(spacing: Space.m) {
            if let symbol { IconBadge(symbol: symbol, tone: tone, size: 36) }
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary)
                Text(detail).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
            .multilineTextAlignment(.leading)
            .fixedSize(horizontal: false, vertical: true)
            .frame(maxWidth: .infinity, alignment: .leading)
            trailing()
        }
        .contentShape(Rectangle())
    }
}

/// Textfeld mit einem Zeichen rechts, das auf Wunsch etwas auslöst (Standort, Stift).
struct WizardTextField: View {
    let prompt: String
    let label: String
    @Binding var text: String
    var contentType: UITextContentType?
    var keyboard: UIKeyboardType = .default
    var symbol: String?
    var symbolLabel = ""
    var symbolIdentifier = ""
    var isBusy = false
    let identifier: String
    var action: (() -> Void)?
    @FocusState private var isFocused: Bool

    var body: some View {
        HStack(spacing: Space.xs) {
            TextField(prompt, text: $text)
                .font(Typo.body)
                .foregroundStyle(Theme.textPrimary)
                .textContentType(contentType)
                .keyboardType(keyboard)
                .focused($isFocused)
                .submitLabel(.done)
                .frame(minHeight: PadEditor.control)
                .accessibilityLabel(label)
                .accessibilityIdentifier(identifier)
            if isBusy {
                ProgressView().frame(width: Size.minTap)
            } else if let symbol {
                Button {
                    action?()
                    if symbol == "pencil" { isFocused = true }
                } label: {
                    Image(systemName: symbol)
                        .font(.body.weight(SymbolWeight.content))
                        .foregroundStyle(Theme.accent)
                        .frame(width: Size.minTap, height: PadEditor.control)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.borderless)
                .accessibilityLabel(symbolLabel)
                .accessibilityIdentifier(symbolIdentifier)
            }
        }
        .padControl(trailing: symbol == nil && !isBusy ? Space.l : Space.xs, isFocused: isFocused)
    }
}

/// Zahl mit Einheit rechts im Feld.
struct WizardNumberField: View {
    let field: FormSchema.Field
    @Binding var value: Double?
    @State private var text = ""
    @FocusState private var isFocused: Bool

    var body: some View {
        HStack(spacing: Space.s) {
            TextField("Keine Angabe", text: $text)
                .font(Typo.body.monospacedDigit())
                .foregroundStyle(Theme.textPrimary)
                .keyboardType(field.type == .integer ? .numberPad : .decimalPad)
                .focused($isFocused)
                .frame(minHeight: PadEditor.control)
                .accessibilityLabel(field.label)
                .accessibilityIdentifier("basicsNumber-\(field.key)")
            if let unit = field.unit {
                Text(unit).font(Typo.subhead).foregroundStyle(Theme.textSecondary)
            }
        }
        .padControl(isFocused: isFocused)
        .onAppear { text = BasicsNumberInput.format(value, field: field) }
        .onChange(of: text) { _, newText in
            let number = Self.number(newText)
            if newText.trimmingCharacters(in: .whitespaces).isEmpty {
                if value != nil { value = nil }
            } else if let number, number != value {
                value = field.type == .integer ? number.rounded() : number
            }
        }
        .onChange(of: value) { _, newValue in
            if Self.number(text) != newValue { text = BasicsNumberInput.format(newValue, field: field) }
        }
    }

    private static func number(_ text: String) -> Double? {
        Double(text.replacingOccurrences(of: ",", with: ".").trimmingCharacters(in: .whitespaces))
    }
}

/// Auswahl aus üblichen Texten (Dämmung) mit der Möglichkeit, etwas anderes einzutragen.
struct WizardTextMenu: View {
    let label: String
    let options: [String]
    /// Anzeige, wenn sie vom Wert abweicht („EPS 035 DEO, 40 mm“).
    var shown: String?
    let value: String?
    let identifier: String
    let onSelect: (String?) -> Void
    @State private var isEditing = false
    @State private var draft = ""

    var body: some View {
        Menu {
            Button("Keine Angabe") { onSelect(nil) }
            ForEach(options, id: \.self) { option in
                Button { onSelect(option) } label: {
                    if option == value { Label(option, systemImage: "checkmark") } else { Text(option) }
                }
            }
            Divider()
            Button("Andere Angabe", systemImage: "pencil") {
                draft = value ?? ""
                isEditing = true
            }
        } label: {
            HStack(spacing: Space.s) {
                Text(shown ?? value ?? "Bitte wählen")
                    .font(Typo.body)
                    .foregroundStyle(value == nil ? Theme.textSecondary : Theme.textPrimary)
                    .lineLimit(2)
                    .multilineTextAlignment(.leading)
                    .minimumScaleFactor(0.8)
                Spacer(minLength: Space.s)
                Image(systemName: "chevron.down")
                    .font(Typo.metaStrong)
                    .foregroundStyle(Theme.accent)
                    .accessibilityHidden(true)
            }
            .padControl()
        }
        .buttonStyle(.plain)
        .accessibilityLabel("\(label), \(value ?? "Keine Angabe")")
        .accessibilityIdentifier(identifier)
        .alert(label, isPresented: $isEditing) {
            TextField("z. B. EPS 035 DEO", text: $draft)
            Button("Übernehmen") {
                let text = draft.trimmingCharacters(in: .whitespacesAndNewlines)
                onSelect(text.isEmpty ? nil : text)
            }
            Button("Abbrechen", role: .cancel) {}
        }
    }
}

/// Termin im Feld, der Kalender klappt beim Antippen darunter auf.
struct WizardDateField: View {
    let label: String
    /// `JJJJ-MM-TT`.
    @Binding var day: String?
    @State private var isOpen = false

    private var date: Date? { day.flatMap { CalendarDay.date($0) } }
    private var text: String {
        date?.formatted(.dateTime.weekday(.wide).day().month(.wide).year().locale(Locale(identifier: "de_DE"))) ?? "Termin wählen"
    }

    var body: some View {
        VStack(spacing: 0) {
            Button {
                Keyboard.dismiss()
                withAnimation(.snappy) { isOpen.toggle() }
            } label: {
                HStack(spacing: Space.s) {
                    Text(text)
                        .foregroundStyle(date == nil ? Theme.textSecondary : Theme.textPrimary)
                        .lineLimit(1)
                        .minimumScaleFactor(0.8)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    Image(systemName: "calendar")
                        .font(.body.weight(SymbolWeight.content))
                        .foregroundStyle(Theme.accent)
                        .accessibilityHidden(true)
                }
                .padding(.horizontal, Space.l)
                .frame(minHeight: PadEditor.control)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityLabel(label)
            .accessibilityValue(text)
            .accessibilityIdentifier("basicsDate-desiredDate")
            if isOpen {
                DatePicker(label, selection: Binding { date ?? .now } set: { day = CalendarDay.string($0) }, displayedComponents: .date)
                    .datePickerStyle(.graphical)
                    .labelsHidden()
                    .tint(Theme.accentFill)
                    .padding(.horizontal, Space.s)
                if day != nil {
                    Button("Termin entfernen", role: .destructive) {
                        day = nil
                        isOpen = false
                    }
                    .buttonStyle(.borderless)
                    .frame(minHeight: Size.minTap)
                }
            }
        }
        .font(Typo.body)
        .fieldFrame(isFocused: isOpen)
    }
}

/// Karte mit dem Standort der Baustelle.
struct WizardMap: View {
    let latitude: Double
    let longitude: Double

    var body: some View {
        let point = CLLocationCoordinate2D(latitude: latitude, longitude: longitude)
        let shape = RoundedRectangle(cornerRadius: Radius.l, style: .continuous)
        Map(initialPosition: .region(MKCoordinateRegion(center: point, latitudinalMeters: 420, longitudinalMeters: 420)), interactionModes: []) {
            Marker("", coordinate: point).tint(Theme.accentFill)
        }
        .mapStyle(.standard(pointsOfInterest: .excludingAll))
        .id("\(latitude),\(longitude)")
        .allowsHitTesting(false)
        .frame(height: 104)
        .clipShape(shape)
        .overlay(shape.strokeBorder(Theme.separator, lineWidth: 1))
        .accessibilityLabel("Karte der Baustelle")
        .accessibilityIdentifier("newSiteMap")
    }
}

/// Hinweis in einer farbigen Fläche: grün alles in Ordnung, blau Berechnung, bernstein noch offen.
struct WizardNote: View {
    enum Kind { case good, info, open }
    let kind: Kind
    var title: String?
    let text: String

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.l, style: .continuous)
        VStack(alignment: .leading, spacing: 2) {
            if let title { Text(title).font(Typo.subheadStrong) }
            Text(text).font(Typo.subhead).fixedSize(horizontal: false, vertical: true)
        }
        .foregroundStyle(Theme.textPrimary)
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.m)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(fill, in: shape)
        .overlay(shape.strokeBorder(border, lineWidth: 1))
        .accessibilityElement(children: .combine)
    }

    private var fill: Color {
        switch kind {
        case .good: Theme.successSoft
        case .info: Theme.accentSoft
        case .open: Theme.hint
        }
    }

    private var border: Color {
        switch kind {
        case .good: Color.dynamic(light: 0xB5DFC6, dark: 0x2B5F45)
        case .info: Color.dynamic(light: 0xC5DCF7, dark: 0x31507F)
        case .open: Theme.hintBorder
        }
    }
}

/// Fotos zum Mischplatz als Kacheln, am Ende die Kamera (Aufnehmen oder aus der Mediathek).
struct WizardPhotoStrip: View {
    @Binding var photos: [Data]
    let onCamera: () -> Void
    @State private var picking = false
    @State private var picked: [PhotosPickerItem] = []
    private let side: CGFloat = 74

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: Space.s + 1) {
                ForEach(Array(photos.enumerated()), id: \.offset) { index, data in
                    Menu {
                        Button("Foto entfernen", systemImage: "trash", role: .destructive) { photos.remove(at: index) }
                    } label: {
                        DraftPhotoThumbnail(data: data).frame(width: side, height: side).clipShape(shape)
                    }
                    .accessibilityLabel("Foto \(index + 1)")
                }
                if photos.count < FieldPhotos.max {
                    Menu {
                        Button("Foto aufnehmen", systemImage: "camera", action: onCamera)
                        Button("Aus der Mediathek", systemImage: "photo.on.rectangle") { picking = true }
                    } label: {
                        Image(systemName: "camera")
                            .font(.title3.weight(SymbolWeight.content))
                            .foregroundStyle(Theme.accent)
                            .frame(width: side, height: side)
                            .background(Theme.accentSoft, in: shape)
                    }
                    .accessibilityLabel("Foto hinzufügen")
                    .accessibilityIdentifier("fieldPhotosCamera")
                }
            }
        }
        .photosPicker(isPresented: $picking, selection: $picked, maxSelectionCount: max(1, FieldPhotos.max - photos.count), matching: .images)
        .onChange(of: picked) { _, items in
            guard !items.isEmpty else { return }
            Task {
                for item in items {
                    guard let data = try? await item.loadTransferable(type: Data.self), UIImage(data: data) != nil else { continue }
                    let prepared = await Task.detached(priority: .userInitiated) { PhotoCompressor.prepare(data) }.value
                    if photos.count < FieldPhotos.max { photos.append(prepared) }
                }
                picked = []
            }
        }
    }
}

/// Schritte links auf dem iPad; jeder Schritt ist jederzeit erreichbar.
struct WizardSteps: View {
    struct Item: Identifiable {
        let id: Int
        let title: String
        let symbol: String
        let isDone: Bool
    }

    let items: [Item]
    let current: Int
    let select: (Int) -> Void

    var body: some View {
        VStack(spacing: Space.xs) {
            ForEach(items) { item in
                let isCurrent = item.id == current
                let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
                Button { select(item.id) } label: {
                    HStack(spacing: Space.m) {
                        Image(systemName: item.symbol)
                            .font(.body.weight(SymbolWeight.content))
                            .foregroundStyle(isCurrent ? Theme.onAccent : Theme.accent)
                            .frame(width: 24)
                            .accessibilityHidden(true)
                        Text(item.title)
                            .font(Typo.bodyStrong)
                            .foregroundStyle(isCurrent ? Theme.onAccent : Theme.textPrimary)
                        Spacer(minLength: Space.s)
                        if !isCurrent {
                            Text(item.isDone ? "fertig" : "offen").font(Typo.meta).foregroundStyle(Theme.textSecondary)
                        }
                    }
                    .padding(.horizontal, Space.l)
                    .frame(minHeight: 60)
                    .background(isCurrent ? Theme.accentFill : Color.clear, in: shape)
                    .contentShape(shape)
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(isCurrent ? .isSelected : [])
                .accessibilityIdentifier("wizardStep-\(item.id + 1)")
            }
            Spacer(minLength: 0)
        }
        .padding(.horizontal, Space.m + 2)
        .padding(.vertical, Space.l + 2)
        .background(Theme.surface.ignoresSafeArea(edges: [.bottom, .leading]))
        .overlay(alignment: .trailing) { Theme.separator.frame(width: 1).ignoresSafeArea(edges: .bottom) }
    }
}

/// Offene Anfrage für eine neue Baustelle wählen.
struct WizardInquiryPicker: View {
    let items: [Inquiry]
    let onSelect: (Inquiry) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var search = ""

    var body: some View {
        let shown = Inquiry.sorted(items, search: search)
        NavigationStack {
            List {
                if shown.isEmpty {
                    EmptyStateView(symbol: "envelope.open", title: "Keine offenen Anfragen", message: "Neue Anfragen erscheinen hier von selbst.")
                }
                ForEach(shown) { item in
                    Button { onSelect(item) } label: { WizardInquiryRow(item: item) }
                        .buttonStyle(.plain)
                        .accessibilityIdentifier("newFromInquiryRow")
                }
            }
            .listSearch(text: $search, prompt: "Name, Ort oder Nummer suchen")
            .pageTitle("Anfrage wählen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } } }
        }
    }
}

struct WizardInquiryRow: View {
    let item: Inquiry

    var body: some View {
        WizardRow(title: item.title, detail: item.wish.isEmpty ? item.sourceTitle : item.wish) {
            Chip(text: "Übernehmen", tone: .accent)
        }
    }
}

/// Vorhandene Baustelle wählen, deren Aufbau übernommen wird.
struct WizardSitePicker: View {
    let sites: [Bauakte]
    let lists: ValueLists
    let onSelect: (Bauakte) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var search = ""

    private var shown: [Bauakte] {
        let text = search.trimmingCharacters(in: .whitespaces)
        let filled = sites.filter { !SiteSetup.copied(from: $0.projectData).isEmpty }
        guard !text.isEmpty else { return Array(filled.prefix(100)) }
        return filled.filter { "\($0.number ?? "") \($0.title) \($0.addressLine ?? "")".localizedCaseInsensitiveContains(text) }
    }

    var body: some View {
        NavigationStack {
            List {
                if shown.isEmpty {
                    EmptyStateView(symbol: "magnifyingglass", title: "Nichts gefunden", message: "Es gibt keine passende Baustelle mit Angaben zum Aufbau.")
                }
                ForEach(shown) { site in
                    Button { onSelect(site) } label: {
                        WizardRow(title: [site.number, site.title].compactMap { $0 }.joined(separator: ", "),
                                  detail: SiteSetup.buildUpText(site.projectData, lists: lists) ?? site.addressLine ?? "Aufbau übernehmen") { Chevron() }
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("newFromSiteRow")
                }
            }
            .listSearch(text: $search, prompt: "Nummer, Name oder Ort suchen")
            .pageTitle("Ähnliche Baustelle")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } } }
        }
    }
}

/// Stand nach dem Anlegen: was die App erledigt hat, was der Nutzer noch kurz prüft und was fehlt.
struct SiteCreation: Equatable {
    enum Progress: Equatable {
        case running
        case done(String)
        case failed(String)
    }

    /// Vorgeschlagener Einsatz; gesendet wird er erst nach „Bestätigen“.
    struct Suggestion: Equatable {
        let day: String
        let crewId: UUID
        let crewName: String
        let start: String
        var progress: Progress?
    }

    let id: UUID
    var title: String
    var number: String?
    var photos = 0
    /// Chat der Baustelle; `nil`: nicht gewünscht.
    var chat: Progress?
    var plan: Suggestion?
    var materials = 0
    /// E-Mail an den Kunden vorbereiten (Versand erst nach Prüfung).
    var mail = false
    var missing: [String] = []

    var photoText: String {
        switch photos {
        case 0: "Angaben gespeichert"
        case 1: "1 Foto abgelegt"
        default: "\(photos) Fotos abgelegt"
        }
    }
}

struct SiteCreationView: View {
    let creation: SiteCreation
    let confirmPlan: () -> Void
    let showMaterials: () -> Void
    let showMail: () -> Void
    let open: () -> Void

    var body: some View {
        List {
            Section {
                WizardRow(symbol: "checkmark", tone: .green, title: "Baustelle ist angelegt",
                          detail: [creation.number, creation.title].compactMap { $0 }.joined(separator: ", ")) { EmptyView() }
                    .accessibilityElement(children: .combine)
                    .accessibilityIdentifier("siteCreated")
            }
            Section("Automatisch erledigt") {
                WizardRow(symbol: "folder", tone: .blue, title: "Bauakte", detail: creation.photoText) { Chip(text: "Erledigt", tone: .success) }
                if let chat = creation.chat { chatRow(chat) }
            }
            if creation.plan != nil || creation.materials > 0 || creation.mail {
                Section("Bitte kurz prüfen") {
                    if let plan = creation.plan { planRow(plan) }
                    if creation.materials > 0 {
                        Button(action: showMaterials) {
                            WizardRow(symbol: "shippingbox", tone: .amber, title: "Materialliste",
                                      detail: creation.materials == 1 ? "1 Position vorgeschlagen" : "\(creation.materials) Positionen vorgeschlagen") {
                                Chip(text: "Ansehen", tone: .accent)
                            }
                        }
                        .buttonStyle(.plain)
                        .accessibilityIdentifier("reviewMaterials")
                    }
                    if creation.mail {
                        Button(action: showMail) {
                            WizardRow(symbol: "envelope", tone: .blue, title: "E-Mail an den Kunden", detail: "Versand erst nach Ihrer Prüfung") {
                                Chip(text: "Ansehen", tone: .accent)
                            }
                        }
                        .buttonStyle(.plain)
                        .accessibilityIdentifier("reviewMail")
                    }
                }
            }
            if !creation.missing.isEmpty {
                Section("Noch offen") {
                    WizardNote(kind: .open, title: creation.missing.joined(separator: ", "), text: "Kann später in der Bauakte ergänzt werden.").freeRow()
                }
            }
            Section {
                Button(action: open) { Text("Bauakte öffnen").frame(maxWidth: .infinity) }
                    .estrichButton(.primary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("openCreatedBauakte")
                    .freeRow()
            }
        }
        .accessibilityIdentifier("siteCreation")
    }

    private func chatRow(_ progress: SiteCreation.Progress) -> some View {
        let detail = switch progress {
        case .running: "Wird eröffnet"
        case .done(let text), .failed(let text): text
        }
        return WizardRow(symbol: "message", tone: .blue, title: "Chat", detail: detail) {
            switch progress {
            case .running: ProgressView()
            case .done: Chip(text: "Erledigt", tone: .success)
            case .failed: Chip(text: "Offen", tone: .warning)
            }
        }
    }

    @ViewBuilder
    private func planRow(_ plan: SiteCreation.Suggestion) -> some View {
        let day = CalendarDay.date(plan.day)?.formatted(.dateTime.day().month(.wide).locale(Locale(identifier: "de_DE"))) ?? plan.day
        let detail = switch plan.progress {
        case .done(let text)?, .failed(let text)?: text
        default: "\(plan.crewName), \(plan.start.prefix(5))"
        }
        Button(action: confirmPlan) {
            WizardRow(symbol: "calendar", tone: .turquoise, title: "Einsatz am \(day)", detail: detail) {
                switch plan.progress {
                case .running?: ProgressView()
                case .done?: Chip(text: "Erledigt", tone: .success)
                case .failed?: Chip(text: "Erneut versuchen", tone: .warning)
                case nil: Chip(text: "Bestätigen", tone: .accent)
                }
            }
        }
        .buttonStyle(.plain)
        .disabled(isSettled(plan.progress))
        .accessibilityIdentifier("confirmSuggestedPlan")
    }

    private func isSettled(_ progress: SiteCreation.Progress?) -> Bool {
        switch progress {
        case .running?, .done?: true
        default: false
        }
    }
}

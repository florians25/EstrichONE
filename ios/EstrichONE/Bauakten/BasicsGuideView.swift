import EstrichCore
import SwiftUI

/// „Basisdaten erfassen“ so angenehm wie die Erstbegehung: ein Thema je Schritt in der Reihenfolge von Web und Anlage
/// (Objekt und Estrich, Baustellenbedingungen, Termine, Beteiligte, Freitexte), Fortschritt mit markierten Lücken, große
/// Kacheln für Wertelisten und Ja/Nein, Plus und Minus für Zahlen, Fotos zum Mischplatz direkt im Schritt (Kamera oder
/// Mediathek), Diktat bei Texten. Eingaben werden laufend als Entwurf gesichert; gesichert wird offline über den Abgleich.
/// Abbrechen fragt nach, wenn etwas geändert wurde. iPad: Schritte links, der Schritt rechts in lesbarer Breite.
struct BasicsGuideView: View {
    let bauakte: Bauakte
    let schema: FormSchema
    var lists = ValueLists([])
    /// Einstieg im Schritt des angetippten Blocks; ohne Angabe der erste Schritt mit Lücken.
    var start: BasicsStep?
    /// `true`, wenn gesichert wurde.
    let onDone: (Bool) -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.horizontalSizeClass) private var sizeClass
    @Environment(\.shotScene) private var shotScene
    @SwiftUI.AppStorage("basicsMode") private var mode: NewBauakteView.Mode = .wizard
    @State private var step: BasicsStep = .object
    @State private var values: [String: JSONValue] = [:]
    @State private var siteNotes = ""
    @State private var remarks = ""
    @State private var keeper = DraftKeeper<BasicsDraft>(kind: DraftKind.basics)
    @State private var restoredAt: Date?
    @State private var started = false
    @State private var error: String?
    @State private var saving = false
    @State private var confirmsCancel = false
    @State private var parties: [BauakteParty] = []
    @State private var editingParty: PartyEditing?
    @State private var capturingFor: FormSchema.Field?
    @State private var captureStarted = Date.now
    /// Bildschirmtastatur offen: Die Leiste unten macht solange Platz.
    @State private var isTyping = false

    private var guide: BasicsGuide { BasicsGuide(schema: schema) }

    private var draft: BasicsDraft {
        BasicsDraft(values: values, siteNotes: siteNotes, remarks: remarks, step: step, baseValues: bauakte.projectData,
                    baseSiteNotes: bauakte.siteNotesAndAccess ?? "", baseRemarks: bauakte.description ?? "")
    }

    private var isWide: Bool { sizeClass == .regular }

    var body: some View {
        NavigationStack {
            Group {
                if mode == .form {
                    allOnOnePage
                } else if isWide {
                    HStack(spacing: 0) {
                        stepList
                            .frame(width: 300)
                        Divider()
                        stepForm(showsProgress: false)
                    }
                } else {
                    stepForm(showsProgress: true)
                }
            }
            .safeAreaInset(edge: .bottom) { if !isTyping { bottomBar } }
            .formKeyboard(isTyping: $isTyping)
            .errorBanner($error, identifier: "basicsError")
            .navigationTitle("Basisdaten erfassen")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Abbrechen") { cancel() }
                        .accessibilityIdentifier("basicsCancel")
                }
                ToolbarItem(placement: .primaryAction) {
                    Menu {
                        Picker("Darstellung", selection: $mode) {
                            Label("Schritt für Schritt", systemImage: "list.number").tag(NewBauakteView.Mode.wizard)
                            Label("Alles auf einer Seite", systemImage: "list.bullet").tag(NewBauakteView.Mode.form)
                        }
                    } label: {
                        Label("Darstellung", systemImage: "slider.horizontal.3")
                    }
                    .accessibilityIdentifier("basicsModePicker")
                }
            }
            .confirmationDialog("Änderungen verwerfen?", isPresented: $confirmsCancel, titleVisibility: .visible) {
                Button("Änderungen verwerfen", role: .destructive) {
                    Task {
                        await keeper.finish()
                        onDone(false)
                    }
                }
                Button("Als Entwurf behalten") {
                    keeper.flush()
                    onDone(false)
                }
                Button("Weiter bearbeiten", role: .cancel) {}
            } message: {
                Text("Der Entwurf bleibt auf diesem Gerät und wird beim nächsten Öffnen angeboten, wenn Sie ihn behalten.")
            }
            .largeSheet(item: $editingParty) { editing in
                PartyEditView(bauakteId: bauakte.id, party: editing.party) { _ in
                    editingParty = nil
                    Task { await loadParties() }
                }
            }
            .fullScreenCover(item: $capturingFor) { field in
                CameraView(bauakte: bauakte, allowsChangingBauakte: false, caption: field.label) { _ in
                    capturingFor = nil
                    Task { await collectPhotos(for: field) }
                }
            }
            .onChange(of: siteNotes) { _, text in
                if text.count > Bauakte.maxSiteNotesLength { siteNotes = String(text.prefix(Bauakte.maxSiteNotesLength)) }
            }
            .onChange(of: remarks) { _, text in
                if text.count > Bauakte.maxRemarksLength { remarks = String(text.prefix(Bauakte.maxRemarksLength)) }
            }
            .onChange(of: step) {
                Keyboard.dismiss()
                error = nil
            }
            .autosavesDraft(keeper, value: draft)
            .sensoryFeedback(.selection, trigger: step)
            .keepsScreenAwake()
            .task { await begin() }
            .onChange(of: shotScene) { resetForShot() }
            .onChange(of: bauakte.projectData) { resetForShot() }
        }
        // Nicht versehentlich wegwischen: Schließen über „Abbrechen“ (mit Rückfrage) oder „Sichern“.
        .interactiveDismissDisabled()
    }

    // MARK: Aufbau

    /// iPad: alle Schritte mit Stand, antippen springt dorthin.
    private var stepList: some View {
        List {
            Section {
                VStack(alignment: .leading, spacing: Space.xxs) {
                    Text(bauakte.title)
                        .font(Typo.headline)
                        .foregroundStyle(Theme.textPrimary)
                        .fixedSize(horizontal: false, vertical: true)
                    Text("Schritt \(step.number) von \(BasicsStep.allCases.count)")
                        .font(Typo.meta)
                        .foregroundStyle(Theme.textSecondary)
                }
                .padding(.vertical, Space.xxs)
            }
            Section {
                ForEach(BasicsStep.allCases) { item in
                    Button {
                        withAnimation { step = item }
                    } label: {
                        stepRow(item)
                    }
                    .buttonStyle(.plain)
                    .listRowBackground(item == step ? Theme.accentSoft : nil)
                    .accessibilityAddTraits(item == step ? .isSelected : [])
                    .accessibilityIdentifier("basicsStep-\(item.rawValue)")
                }
            }
        }
        .listStyle(.insetGrouped)
    }

    private func stepRow(_ item: BasicsStep) -> some View {
        let state = guide.state(item, values: values)
        return HStack(spacing: Space.m) {
            Image(systemName: item.symbol)
                .font(.body.weight(.semibold))
                .foregroundStyle(Theme.accent)
                .frame(width: 28)
            VStack(alignment: .leading, spacing: 2) {
                Text(item.title)
                    .font(Typo.bodyStrong)
                    .foregroundStyle(Theme.textPrimary)
                Text(summary(item, state: state))
                    .font(Typo.meta)
                    .foregroundStyle(state.isMarked ? Theme.warning : Theme.textSecondary)
                    .lineLimit(2)
            }
            Spacer(minLength: Space.s)
            if state.isMarked {
                Image(systemName: "exclamationmark.circle.fill")
                    .foregroundStyle(Theme.warning)
                    .accessibilityLabel("Angaben fehlen")
            } else if state.total > 0, state.filled == state.total {
                Image(systemName: "checkmark.circle.fill")
                    .foregroundStyle(Theme.success)
                    .accessibilityLabel("Vollständig")
            }
        }
        .frame(maxWidth: .infinity, minHeight: Size.row, alignment: .leading)
        .contentShape(Rectangle())
    }

    private func summary(_ item: BasicsStep, state: BasicsStepState) -> String {
        switch item {
        case .parties:
            return parties.isEmpty ? "Noch keine Beteiligten" : (parties.count == 1 ? "1 Beteiligter" : "\(parties.count) Beteiligte")
        case .texts:
            let count = [siteNotes, remarks].filter { !$0.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }.count + state.filled
            return count == 0 ? "Noch keine Freitexte" : (count == 1 ? "1 Freitext" : "\(count) Freitexte")
        default:
            return state.openText ?? (state.total == 0 ? "Keine Felder" : "\(state.filled) von \(state.total) erfasst")
        }
    }

    /// Fortschritt auf dem Telefon: fünf Balken, Schritte mit Lücken in Warnfarbe, antippen springt dorthin.
    private var progress: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            HStack(alignment: .firstTextBaseline) {
                Text("Schritt \(step.number) von \(BasicsStep.allCases.count)")
                    .font(Typo.metaStrong)
                    .foregroundStyle(Theme.accent)
                Spacer()
                Text(step.shortTitle)
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
            }
            HStack(spacing: 4) {
                ForEach(BasicsStep.allCases) { item in
                    let marked = guide.state(item, values: values).isMarked
                    Button {
                        withAnimation { step = item }
                    } label: {
                        VStack(spacing: 3) {
                            Capsule()
                                .fill(item == step ? Theme.accent : (marked ? Theme.warning : (item.number < step.number ? Theme.accent.opacity(0.45) : Theme.fillStrong)))
                                .frame(height: item == step ? 6 : 4)
                            Image(systemName: marked ? "exclamationmark.circle.fill" : "circle.fill")
                                .font(.system(size: marked ? 11 : 4))
                                .foregroundStyle(marked ? Theme.warning : .clear)
                        }
                        .frame(maxWidth: .infinity, minHeight: 28)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel("\(item.title)\(marked ? ", Angaben fehlen" : "")")
                    .accessibilityIdentifier("basicsProgress-\(item.rawValue)")
                }
            }
            let others = BasicsStep.allCases.filter { $0 != step && guide.state($0, values: values).isMarked }
            if !others.isEmpty {
                Text("Auch offen: \(others.map(\.shortTitle).joined(separator: ", "))")
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
            }
        }
        .animation(.easeOut(duration: 0.25), value: step)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("basicsProgress")
    }

    private func stepForm(showsProgress: Bool) -> some View {
        ScrollViewReader { proxy in
            Form {
                if let restoredAt {
                    DraftRestoredNotice(savedAt: restoredAt) { discardDraft() }
                }
                Section {
                    VStack(alignment: .leading, spacing: Space.m) {
                        if showsProgress { progress }
                        VStack(alignment: .leading, spacing: Space.xs) {
                            Text(step.question)
                                .font(Typo.title)
                                .foregroundStyle(Theme.textPrimary)
                                .accessibilityAddTraits(.isHeader)
                            Text(step.hint)
                                .font(Typo.subhead)
                                .foregroundStyle(Theme.textSecondary)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                        if let open = guide.state(step, values: values).openText {
                            Label(open, systemImage: "exclamationmark.circle.fill")
                                .font(Typo.subheadStrong)
                                .foregroundStyle(Theme.warning)
                                .fixedSize(horizontal: false, vertical: true)
                                .accessibilityIdentifier("basicsOpen")
                        }
                    }
                    .listRowBackground(Color.clear)
                    .listRowInsets(EdgeInsets(top: Space.s, leading: Space.xs, bottom: Space.s, trailing: Space.xs))
                }
                content(of: step)
            }
            // iPad: lesbare Breite statt über die ganze Fläche gezogener Felder.
            .frame(maxWidth: isWide ? 760 : .infinity)
            .frame(maxWidth: .infinity)
            .task(id: shotScene) {
                // Screenshot-Modus: „basisdaten-heizung“ zeigt die Auswahl mit langen Werten (Art der Fußbodenheizung).
                guard shotScene?.hasPrefix("basisdaten-heizung") == true else { return }
                try? await Task.sleep(for: .milliseconds(700))
                proxy.scrollTo("heatingType", anchor: .center)
            }
        }
    }

    /// „Alles auf einer Seite“: alle Schritte untereinander (wie das bisherige Formular, mit denselben Eingaben).
    private var allOnOnePage: some View {
        Form {
            if let restoredAt {
                DraftRestoredNotice(savedAt: restoredAt) { discardDraft() }
            }
            ForEach(BasicsStep.allCases) { item in
                Section {
                    Label(item.title, systemImage: item.symbol)
                        .font(Typo.section)
                        .foregroundStyle(Theme.textPrimary)
                        .listRowBackground(Color.clear)
                }
                content(of: item)
            }
        }
        .frame(maxWidth: isWide ? 760 : .infinity)
        .frame(maxWidth: .infinity)
    }

    @ViewBuilder
    private func content(of item: BasicsStep) -> some View {
        switch item {
        case .parties:
            partiesSection
        case .texts:
            textSections
        default:
            let groups = guide.groups(item)
            if groups.isEmpty {
                Section {
                    Text("Für diesen Schritt sind im Formular Ihres Betriebs keine Felder vorgesehen.")
                        .foregroundStyle(Theme.textSecondary)
                }
            }
            ForEach(groups) { group in
                Section {
                    ForEach(group.fields.filter { schema.isShown($0, in: values) }) { field in
                        fieldInput(field)
                    }
                } header: {
                    Text(group.label)
                }
            }
        }
    }

    private func fieldInput(_ field: FormSchema.Field) -> some View {
        BasicsFieldInput(field: field, schema: schema, lists: lists, values: $values,
                         important: guide.importantKeys.contains(field.key), dictation: guide.offersDictation(field),
                         bauakteId: bauakte.id, onCamera: field.photoKey == nil ? nil : { capture(field) })
            .id(field.key)
    }

    @ViewBuilder
    private var textSections: some View {
        Section {
            FreeTextEditor(title: "Hinweise und Zugang", prompt: "Zufahrt, Schlüssel, Pumpenstandort, Behinderungen", text: $siteNotes,
                           minLines: 3, identifier: "siteNotesField")
            DictationRow(text: $siteNotes, identifier: "dictateSiteNotes")
        } footer: {
            Text("Für alle in der Bauakte und auf Heute farbig hervorgehoben.")
        }
        Section {
            FreeTextEditor(title: "Bemerkungen", prompt: "Absprachen, Besonderheiten, Hinweise für Büro und Kolonne", text: $remarks,
                           minLines: 3, identifier: "remarksField")
            DictationRow(text: $remarks, identifier: "dictateRemarks")
        }
        ForEach(guide.groups(.texts)) { group in
            Section {
                ForEach(group.fields.filter { schema.isShown($0, in: values) }) { field in
                    fieldInput(field)
                }
            } header: {
                Text(group.label)
            }
        }
    }

    private var partiesSection: some View {
        Section {
            if parties.isEmpty {
                Text("Noch keine Beteiligten erfasst.")
                    .foregroundStyle(Theme.textSecondary)
                    .frame(minHeight: Size.minTap, alignment: .leading)
            }
            ForEach(parties) { party in
                Button {
                    editingParty = PartyEditing(party: party)
                } label: {
                    HStack(spacing: Space.m) {
                        Avatar(name: party.name, size: 40)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(party.name)
                                .font(Typo.bodyStrong)
                                .foregroundStyle(Theme.textPrimary)
                            Text([party.isPrimary ? "\(party.role.title), Hauptkontakt" : party.role.title, party.phone ?? party.mobile]
                                .compactMap { $0 }.joined(separator: ", "))
                                .font(Typo.meta)
                                .foregroundStyle(Theme.textSecondary)
                                .lineLimit(2)
                        }
                        Spacer(minLength: Space.s)
                        Image(systemName: "chevron.right")
                            .font(.footnote.weight(.semibold))
                            .foregroundStyle(Theme.textTertiary)
                    }
                    .frame(maxWidth: .infinity, minHeight: Size.row, alignment: .leading)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("basicsParty")
            }
            Button {
                editingParty = PartyEditing()
            } label: {
                Label("Beteiligten hinzufügen", systemImage: "person.badge.plus")
                    .frame(maxWidth: .infinity, minHeight: Size.minTap, alignment: .leading)
            }
            .accessibilityIdentifier("basicsAddParty")
        } header: {
            Text("Beteiligte")
        } footer: {
            Text("Beteiligte werden gleich gespeichert, auch ohne Verbindung.")
        }
    }

    /// Unten: Zurück und Weiter, im letzten Schritt und auf einer Seite „Sichern“; Sichern geht aus jedem Schritt.
    private var bottomBar: some View {
        HStack(spacing: 10) {
            if mode == .wizard, let previous = step.previous {
                Button { withAnimation { step = previous } } label: { Label("Zurück", systemImage: "chevron.left") }
                    .estrichButton(.secondary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("basicsBack")
            }
            if mode == .wizard, let next = step.next {
                Button { withAnimation { step = next } } label: { Label("Weiter", systemImage: "chevron.right") }
                    .estrichButton(.primary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("basicsNext")
            }
            Button { Task { await save() } } label: {
                ActionLabel("Sichern", systemImage: "checkmark", isBusy: saving)
            }
            .estrichButton(mode == .wizard && step.next != nil ? .secondary : .primary, size: .regular, fullWidth: true)
            .disabled(saving)
            .accessibilityIdentifier("saveProjectButton")
        }
        .lineLimit(1)
        .minimumScaleFactor(0.8)
        .frame(maxWidth: isWide ? 760 : .infinity)
        .padding(.horizontal, Space.l)
        .padding(.top, Space.m)
        .padding(.bottom, Space.s)
        .frame(maxWidth: .infinity)
        .background(.bar)
    }

    // MARK: Ablauf

    private func begin() async {
        // Nur beim ersten Erscheinen: Nach der Kamera (Vollbild) erscheint die Ansicht erneut.
        guard !started else { return }
        started = true
        values = bauakte.projectData
        siteNotes = bauakte.siteNotesAndAccess ?? ""
        remarks = bauakte.description ?? ""
        step = start ?? guide.firstOpenStep(values: values)
        if shotScene == nil, let stored = await keeper.restore(scope: bauakte.id, model: model), stored.value.hasChanges {
            values = stored.value.values
            siteNotes = stored.value.siteNotes
            remarks = stored.value.remarks
            if start == nil { step = stored.value.currentStep }
            restoredAt = stored.savedAt
        } else if shotScene != nil {
            // Screenshot-Modus: Beispielangaben, kein Entwurf (der Keeper bleibt ohne Speicher).
            resetForShot()
        }
        await loadParties()
    }

    /// Screenshot-Modus: Szenen folgen direkt aufeinander, das Blatt kann aus der vorigen Szene stehen bleiben und die
    /// Bauakte wird nachgeladen. Deshalb bei jedem Wechsel von Szene oder Daten neu aufsetzen.
    private func resetForShot() {
        guard shotScene != nil else { return }
        values = bauakte.projectData
        siteNotes = bauakte.siteNotesAndAccess ?? ""
        remarks = bauakte.description ?? ""
        step = start ?? guide.firstOpenStep(values: values)
        applyShotScene()
    }

    /// Screenshot-Modus: „basisdaten-bedingungen“ mit Beispielangaben, „basisdaten-neu“ mit einer Lücke im Estrich.
    private func applyShotScene() {
        guard let shotScene else { return }
        if shotScene.hasPrefix("basisdaten-neu") {
            if let field = guide.fields(.object).first(where: { $0.key == "nominalThicknessMm" }) {
                values = FormSchema.setting(.null, for: field, in: values)
            }
            step = .object
        }
        if shotScene.hasPrefix("basisdaten-bedingungen") {
            values["buildingAccess"] = .string("Über die Garage, Schlüssel beim Nachbarn")
            values["mixingSite"] = .string("Hofeinfahrt links, befestigt")
            values["waterOnSite"] = .bool(true)
            values["waterOnSiteLocation"] = .string("Außenhahn an der Garage")
            values["powerOnSite"] = .bool(false)
            values["residualSand"] = .string("bigPack")
            step = .conditions
        }
        if shotScene.hasPrefix("basisdaten-beteiligte") { step = .parties }
        if shotScene.hasPrefix("basisdaten-heizung") {
            values["underfloorHeating"] = .bool(true)
            values["heatingType"] = .string("thinLayer")
            step = .object
        }
    }

    private func loadParties() async {
        parties = (try? await model.active?.service?.parties(of: bauakte.id)) ?? []
    }

    private func cancel() {
        if draft.hasChanges { confirmsCancel = true } else { onDone(false) }
    }

    private func discardDraft() {
        values = bauakte.projectData
        siteNotes = bauakte.siteNotesAndAccess ?? ""
        remarks = bauakte.description ?? ""
        restoredAt = nil
        Task { await keeper.discardRestored() }
    }

    private func capture(_ field: FormSchema.Field) {
        captureStarted = .now
        capturingFor = field
    }

    /// Fotos, die seit dem Öffnen der Kamera zu dieser Bauakte gespeichert wurden, gehören zum Feld (z. B. Mischplatz).
    private func collectPhotos(for field: FormSchema.Field) async {
        guard let service = model.active?.service, let key = field.photoKey else { return }
        let files = (try? await service.files(of: bauakte.id)) ?? []
        let new = files.filter { $0.isPhoto && ($0.capturedAt ?? .distantPast) >= captureStarted.addingTimeInterval(-1) }.map(\.id)
        guard !new.isEmpty else { return }
        let ids = FieldPhotos.ids(in: values, key: key)
        values = FieldPhotos.setting(Array((ids + new.filter { !ids.contains($0) }).prefix(FieldPhotos.max)), key: key, in: values)
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        let cleaned = schema.clearingHidden(values)
        if let missingStep = guide.firstStepMissingRequired(values: cleaned) {
            let missing = guide.state(missingStep, values: cleaned).missingRequired
            withAnimation { step = missingStep }
            if mode == .form { mode = .wizard }
            error = "Bitte noch angeben: \(missing.joined(separator: ", "))."
            return
        }
        saving = true
        defer { saving = false }
        do throws(BauakteError) {
            let changedProject = BasicsDraft.normalized(cleaned) != BasicsDraft.normalized(bauakte.projectData)
            if try await service.updateBasics(of: bauakte, siteNotes: siteNotes, project: changedProject ? .object(cleaned) : nil, remarks: remarks) {
                model.active?.sync?.localChangeMade()
            }
            await keeper.finish()
            onDone(true)
        } catch {
            self.error = error.message
        }
    }
}

/// Ein Feld der Basisdaten in der geführten Erfassung: Bezeichnung mit Hinweis „Pflicht“ bzw. „Wichtig“, wenn es fehlt, und
/// die passende große Eingabe (`BasicsGuide.input`); Fotos zum Feld direkt darunter.
struct BasicsFieldInput: View {
    let field: FormSchema.Field
    let schema: FormSchema
    let lists: ValueLists
    @Binding var values: [String: JSONValue]
    var important = false
    var dictation = false
    var bauakteId: UUID?
    var onCamera: (() -> Void)?
    /// Auswahl als Kacheln mit eigener Kachel „Keine Angabe“ (Schnelländerung, z. B. Art der Fußbodenheizung unter „Ja“).
    var offersNone = false

    @Environment(\.dynamicTypeSize) private var dynamicTypeSize

    private var current: JSONValue { FormSchema.value(field, in: values) }
    private var isEmpty: Bool { FormSchema.isEmpty(current) }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                Text(field.required ? "\(field.label) *" : field.label)
                    .font(Typo.bodyStrong)
                    .foregroundStyle(Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: Space.s)
                if isEmpty, field.required || important {
                    Chip(text: field.required ? "Pflicht" : "Wichtig", symbol: "exclamationmark.circle.fill", tone: .warning)
                        .accessibilityIdentifier("basicsMissing-\(field.key)")
                }
            }
            input
            if field.photoKey != nil, let bauakteId {
                FieldPhotosEditor(bauakteId: bauakteId, field: field, values: $values)
                if let onCamera {
                    Button(action: onCamera) {
                        Label("Foto aufnehmen", systemImage: "camera")
                    }
                    .estrichButton(.secondary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("basicsCamera-\(field.key)")
                }
            }
            if let help = field.help, field.type != .text, field.type != .textarea {
                Text(help)
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .padding(.vertical, Space.xs)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("basicsField-\(field.key)")
    }

    @ViewBuilder
    private var input: some View {
        switch BasicsGuide.input(for: field, lists: lists, current: current.string) {
        case .tiles: tiles
        case .list: listPicker
        case .yesNo: yesNo
        case .stepper: BasicsNumberInput(field: field, value: Binding { current.number } set: { set($0.map { JSONValue.number($0) } ?? .null) })
        case .date: date
        case .floors:
            FloorMultiChips(title: "Antippen, mehrere möglich", text: Binding { current.string } set: { set($0.map { JSONValue.string($0) } ?? .null) })
        case .text: textInput(lines: 1...4)
        case .longText: textInput(lines: 4...14)
        }
    }

    private func set(_ value: JSONValue) {
        values = schema.clearingHidden(FormSchema.setting(value, for: field, in: values))
    }

    /// Kurze Werte als Kacheln nebeneinander; lange Werte (z. B. Produktnamen) und große Schrift als Zeilen untereinander
    /// (auf dem iPad zwei Spalten), damit keine Bezeichnung abgeschnitten wird.
    private var tiles: some View {
        let options = lists.options(field.list ?? "", keeping: current.string)
        let rows = dynamicTypeSize.isAccessibilitySize || BasicsGuide.tilesAsRows(options.map(\.label))
        let columns = rows ? [GridItem(.adaptive(minimum: 300), spacing: Space.s, alignment: .top)]
                           : [GridItem(.adaptive(minimum: 132), spacing: Space.s, alignment: .top)]
        return LazyVGrid(columns: columns, spacing: Space.s) {
            ForEach(options) { item in
                let selected = current.string == item.key
                ChoiceButton(title: item.label, symbol: selected ? "checkmark.circle.fill" : "circle", isSelected: selected,
                             layout: rows ? .row : .tile) {
                    set(selected ? .null : .string(item.key))
                }
                .accessibilityIdentifier("basicsOption-\(field.key)-\(item.key)")
            }
            if offersNone {
                ChoiceButton(title: "Keine Angabe", symbol: isEmpty ? "checkmark.circle.fill" : "circle", isSelected: isEmpty, tone: .neutral,
                             layout: rows ? .row : .tile) {
                    set(.null)
                }
                .accessibilityIdentifier("basicsOption-\(field.key)-none")
            }
        }
    }

    private var listPicker: some View {
        Picker(selection: Binding<String> {
            current.string ?? ""
        } set: { set($0.isEmpty ? .null : .string($0)) }) {
            Text("Keine Angabe").tag("")
            ForEach(lists.options(field.list ?? "", keeping: current.string)) { item in
                Text(item.isActive ? item.label : "\(item.label) (nicht mehr verwendet)").tag(item.key)
            }
        } label: {
            // Der gewählte Wert steht rechts (Picker), links nur die Aufforderung: nichts doppelt.
            Text("Auswahl")
                .foregroundStyle(Theme.textSecondary)
        }
        .pickerStyle(.navigationLink)
        .frame(minHeight: Size.minTap)
        .accessibilityIdentifier("basicsList-\(field.key)")
    }

    private var yesNo: some View {
        let flag = current.bool
        return HStack(spacing: Space.s) {
            ChoiceButton(title: "Ja", symbol: "checkmark.circle.fill", isSelected: flag == true, tone: .success) {
                set(flag == true ? .null : .bool(true))
            }
            .accessibilityIdentifier("basicsYes-\(field.key)")
            ChoiceButton(title: "Nein", symbol: "xmark.circle.fill", isSelected: flag == false, tone: .accent) {
                set(flag == false ? .null : .bool(false))
            }
            .accessibilityIdentifier("basicsNo-\(field.key)")
            ChoiceButton(title: "Keine Angabe", symbol: "minus.circle", isSelected: flag == nil, tone: .neutral) {
                set(.null)
            }
        }
    }

    @ViewBuilder
    private var date: some View {
        if let day = current.string.flatMap({ CalendarDay.date($0) }) {
            DatePicker(field.label, selection: Binding { day } set: { set(.string(CalendarDay.string($0))) }, displayedComponents: .date)
                .datePickerStyle(.graphical)
                .labelsHidden()
            Button(role: .destructive) { set(.null) } label: {
                Label("Termin entfernen", systemImage: "xmark.circle")
                    .frame(minHeight: Size.minTap)
            }
            .buttonStyle(.borderless)
        } else {
            Button {
                set(.string(CalendarDay.string(Calendar.current.date(byAdding: .day, value: 14, to: .now) ?? .now)))
            } label: {
                Label("Termin wählen", systemImage: "calendar.badge.plus")
            }
            .estrichButton(.secondary, size: .regular, fullWidth: true)
            .accessibilityIdentifier("basicsDate-\(field.key)")
        }
    }

    @ViewBuilder
    private func textInput(lines: ClosedRange<Int>) -> some View {
        let text = Binding<String> {
            current.string ?? ""
        } set: { set($0.isEmpty ? .null : .string($0)) }
        TextField(field.help ?? "Keine Angabe", text: text, axis: .vertical)
            .lineLimit(lines)
            .basicsTextInput()
            .accessibilityLabel(field.label)
            .accessibilityIdentifier("schemaField-\(field.key)")
        if dictation {
            DictationRow(text: text, identifier: "dictate-\(field.key)")
        }
    }
}

extension View {
    /// Großes, hinterlegtes Textfeld der geführten Erfassung (Basisdaten, Anlage, Abschnitte der Bauakte).
    func basicsTextInput() -> some View {
        font(Typo.body)
            .padding(Space.m)
            .frame(minHeight: Size.minTap)
            .background(Theme.fill, in: RoundedRectangle(cornerRadius: Radius.s, style: .continuous))
    }
}

/// Bezeichnung über einer Eingabe der geführten Erfassung (wie bei den Feldern der Basisdaten), Pflicht mit Stern.
struct BasicsInputLabel: View {
    let title: String
    var required = false

    var body: some View {
        Text(required ? "\(title) *" : title)
            .font(Typo.bodyStrong)
            .foregroundStyle(Theme.textPrimary)
            .fixedSize(horizontal: false, vertical: true)
    }
}

/// Zahl mit großem Minus und Plus (Schrittweite nach `BasicsGuide.stepSize`) und Ziffernblock; Komma erlaubt.
struct BasicsNumberInput: View {
    let field: FormSchema.Field
    @Binding var value: Double?
    @State private var text = ""

    var body: some View {
        HStack(spacing: Space.s) {
            stepButton("minus", label: "\(field.label) verringern", delta: -1)
                .disabled((value ?? 0) <= 0)
            HStack(spacing: Space.xs) {
                TextField("0", text: $text)
                    .keyboardType(field.type == .integer ? .numberPad : .decimalPad)
                    .multilineTextAlignment(.center)
                    .font(.title2.weight(.semibold).monospacedDigit())
                    .accessibilityLabel(field.label)
                    .accessibilityIdentifier("basicsNumber-\(field.key)")
                if let unit = field.unit {
                    Text(unit)
                        .font(Typo.bodyStrong)
                        .foregroundStyle(Theme.textSecondary)
                }
            }
            .padding(.horizontal, Space.m)
            .frame(maxWidth: .infinity, minHeight: 52)
            .background(Theme.fill, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
            stepButton("plus", label: "\(field.label) erhöhen", delta: 1)
        }
        .onAppear { text = Self.format(value, field: field) }
        .onChange(of: text) { _, newText in
            let cleaned = newText.replacingOccurrences(of: ",", with: ".").trimmingCharacters(in: .whitespaces)
            if cleaned.isEmpty {
                if value != nil { value = nil }
            } else if let number = Double(cleaned), number != value {
                value = field.type == .integer ? number.rounded() : number
            }
        }
        .onChange(of: value) { _, newValue in
            // Von außen geändert (Plus, Minus): Text nachziehen, beim Tippen nicht dazwischenfunken.
            let typed = Double(text.replacingOccurrences(of: ",", with: ".").trimmingCharacters(in: .whitespaces))
            if typed != newValue { text = Self.format(newValue, field: field) }
        }
    }

    private func stepButton(_ symbol: String, label: String, delta: Double) -> some View {
        Button {
            Keyboard.dismiss()
            value = BasicsGuide.stepped(value, by: delta, field: field)
        } label: {
            Image(systemName: symbol)
                .font(.title3.weight(.bold))
                .frame(width: 52, height: 52)
                .foregroundStyle(Theme.accent)
                .background(Theme.accentSoft, in: RoundedRectangle(cornerRadius: Radius.m, style: .continuous))
                .contentShape(Rectangle())
        }
        .buttonStyle(.borderless)
        .accessibilityLabel(label)
        .sensoryFeedback(.selection, trigger: value)
    }

    static func format(_ value: Double?, field: FormSchema.Field) -> String {
        guard let value else { return "" }
        if field.type == .integer || value == value.rounded() { return String(Int(value.rounded())) }
        return value.formatted(.number.grouping(.never).precision(.fractionLength(0...2)).locale(Locale(identifier: "de_DE")))
    }
}

/// Einzelnes Feld schnell ändern (Tippen auf eine Zeile der Wichtigsten Angaben): dieselbe Eingabe wie in der geführten
/// Erfassung, Sichern speichert sofort (offline über den Abgleich). Von hier geht es auch in die geführte Erfassung.
struct QuickFieldEditView: View {
    let bauakte: Bauakte
    let schema: FormSchema
    let field: FormSchema.Field
    var lists = ValueLists([])
    /// Geführte Erfassung im Schritt dieses Felds öffnen.
    let openGuide: (BasicsStep) -> Void
    let onDone: (String?) -> Void

    @Environment(AppModel.self) private var model
    @State private var values: [String: JSONValue] = [:]
    @State private var loaded = false
    @State private var saving = false
    @State private var error: String?

    private var guide: BasicsGuide { BasicsGuide(schema: schema) }

    /// Felder „nur bei Ja“ zu diesem Ja/Nein-Feld, solange es auf „Ja“ steht.
    private var dependents: [FormSchema.Field] {
        schema.fields.filter { $0.showIf == field.key && schema.isShown($0, in: values) }
    }

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    BasicsFieldInput(field: field, schema: schema, lists: lists, values: $values,
                                     important: guide.importantKeys.contains(field.key), dictation: guide.offersDictation(field),
                                     bauakteId: bauakte.id)
                    // Felder „nur bei Ja“ direkt darunter, z. B. bei Fußbodenheizung „Ja“ die Art der Fußbodenheizung.
                    ForEach(dependents, id: \.key) { dependent in
                        BasicsFieldInput(field: dependent, schema: schema, lists: lists, values: $values,
                                         important: guide.importantKeys.contains(dependent.key), dictation: guide.offersDictation(dependent),
                                         bauakteId: bauakte.id, offersNone: !dependent.required)
                    }
                } footer: {
                    Text("Wird gleich gespeichert und übertragen, sobald eine Verbindung besteht.")
                }
                if let step = guide.step(containing: field.key) {
                    Section {
                        Button {
                            openGuide(step)
                        } label: {
                            Label("\(step.title) Schritt für Schritt", systemImage: "list.number")
                                .frame(minHeight: Size.minTap)
                        }
                        .accessibilityIdentifier("quickFieldOpenGuide")
                    }
                }
            }
            .errorBanner($error)
            .formKeyboard()
            .animation(.default, value: dependents.map(\.key))
            .navigationTitle(field.label)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                // Titel zwischen „Abbrechen“ und „Sichern“ ganz lesbar: einzeilig, bei Bedarf etwas kleiner statt abgeschnitten.
                ToolbarItem(placement: .principal) {
                    Text(field.label)
                        .font(Typo.headline)
                        .lineLimit(1)
                        .minimumScaleFactor(0.7)
                        .accessibilityAddTraits(.isHeader)
                }
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { onDone(nil) } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Sichern") { Task { await save() } }
                        .disabled(saving)
                        .accessibilityIdentifier("quickFieldSave")
                }
            }
            .onAppear {
                if !loaded {
                    values = bauakte.projectData
                    loaded = true
                }
            }
        }
        .fullEditSheet()
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        let cleaned = schema.clearingHidden(values)
        if field.required, FormSchema.isEmpty(FormSchema.value(field, in: cleaned)) {
            error = "Bitte noch angeben: \(field.label)."
            return
        }
        saving = true
        defer { saving = false }
        do throws(BauakteError) {
            if BasicsDraft.normalized(cleaned) != BasicsDraft.normalized(bauakte.projectData),
               try await service.updateBasics(of: bauakte, siteNotes: bauakte.siteNotesAndAccess, project: .object(cleaned)) {
                model.active?.sync?.localChangeMade()
                onDone("\(field.label) gespeichert")
            } else {
                onDone(nil)
            }
        } catch {
            self.error = error.message
        }
    }
}

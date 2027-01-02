import EstrichCore
import SwiftUI

/// „Basisdaten erfassen“ so angenehm wie die Erstbegehung: ein Thema je Schritt in der Reihenfolge von Web und Anlage
/// (Objekt und Estrich, Baustellenbedingungen, Termine, Beteiligte, Freitexte), Fortschritt mit markierten Lücken, große
/// Kacheln für Wertelisten und Ja/Nein, Plus und Minus für Zahlen, Fotos zum Mischplatz direkt im Schritt (Kamera oder
/// Mediathek), Diktat bei Texten. Eingaben werden laufend als Entwurf gesichert; gesichert wird offline über den Abgleich.
/// Abbrechen fragt nach, wenn etwas geändert wurde. iPad: „Bauakte bearbeiten“ mit Registern oben, Angaben zweispaltig in Karten.
struct BasicsGuideView: View {
    let bauakte: Bauakte
    let schema: FormSchema
    var lists = ValueLists([])
    /// Einstieg im Schritt des angetippten Blocks; ohne Angabe der erste Schritt mit Lücken.
    var start: BasicsStep?
    /// „Bearbeiten“: alle Angaben auf einer Seite, gleich an der Stelle von `start`; sonst Schritt für Schritt.
    var onePage = false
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
    @State private var editsAddress = false
    @State private var capturingFor: FormSchema.Field?
    @State private var captureStarted = Date.now
    /// Bildschirmtastatur offen: Die Leiste unten macht solange Platz.
    @State private var isTyping = false

    /// Die Angaben stehen von Anfang an in den Feldern, nicht erst nach dem ersten Aufbau.
    init(bauakte: Bauakte, schema: FormSchema, lists: ValueLists = ValueLists([]), start: BasicsStep? = nil, onePage: Bool = false,
         onDone: @escaping (Bool) -> Void) {
        self.bauakte = bauakte
        self.schema = schema
        self.lists = lists
        self.start = start
        self.onePage = onePage
        self.onDone = onDone
        _values = State(initialValue: bauakte.projectData)
        _siteNotes = State(initialValue: bauakte.siteNotesAndAccess ?? "")
        _remarks = State(initialValue: bauakte.description ?? "")
        _step = State(initialValue: start ?? BasicsGuide(schema: schema).firstOpenStep(values: bauakte.projectData))
    }

    private var guide: BasicsGuide { BasicsGuide(schema: schema) }

    private var draft: BasicsDraft {
        BasicsDraft(values: values, siteNotes: siteNotes, remarks: remarks, step: step, baseValues: bauakte.projectData,
                    baseSiteNotes: bauakte.siteNotesAndAccess ?? "", baseRemarks: bauakte.description ?? "")
    }

    /// iPhone: alles untereinander statt Schritt für Schritt.
    private var showsAll: Bool { onePage || mode == .form }

    private var isWide: Bool { sizeClass == .regular && BauakteAction.isPad }

    var body: some View {
        NavigationStack {
            Group {
                if isWide { padEditor } else { phoneForm }
            }
            .errorBanner($error, identifier: "basicsError")
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Abbrechen") { cancel() }
                        .accessibilityIdentifier("basicsCancel")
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
        // Bildschirmfüllend über der Bauakte: ohne den Knopf für die Liste der Baustellen.
        .environment(\.splitState, nil)
        // Nicht versehentlich wegwischen: Schließen über „Abbrechen“ (mit Rückfrage) oder „Sichern“.
        .interactiveDismissDisabled()
    }

    // MARK: Aufbau

    /// iPhone: ein Schritt nach dem anderen oder alles auf einer Seite, „Weiter“ und „Sichern“ unten.
    private var phoneForm: some View {
        Group {
            if showsAll { allOnOnePage } else { stepForm }
        }
        .safeAreaInset(edge: .bottom) { if !isTyping { bottomBar } }
        .formKeyboard(isTyping: $isTyping)
        .pageTitle(onePage ? "Bauakte bearbeiten" : "Basisdaten erfassen")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            if !onePage {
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
        }
        .largeSheet(isPresented: $editsAddress) {
            SiteAddressEditView(bauakte: bauakte) { _ in editsAddress = false }
        }
    }

    /// iPad: Kopf mit Bauvorhaben und „Sichern“, Register mit Stand, darunter die Angaben in Karten.
    private var padEditor: some View {
        PadBasicsEditor(bauakte: bauakte, schema: schema, lists: lists, parties: parties, restoredAt: restoredAt, saving: saving,
                        step: $step, values: $values, siteNotes: $siteNotes, remarks: $remarks,
                        discardDraft: discardDraft, editParty: { editingParty = PartyEditing(party: $0) },
                        capture: capture, save: { Task { await save() } })
            .formKeyboard()
            .pageTitle("Bauakte bearbeiten", joinsHeader: true)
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
            HStack(alignment: .top, spacing: 4) {
                ForEach(BasicsStep.allCases) { item in
                    let marked = guide.state(item, values: values).isMarked
                    Button {
                        step = item
                    } label: {
                        VStack(spacing: 3) {
                            Capsule()
                                .fill(item == step ? Theme.accent : (marked ? Theme.warning : (item.number < step.number ? Theme.accent.opacity(0.45) : Theme.fillStrong)))
                                .frame(height: item == step ? 6 : 4)
                                .frame(height: 6)
                            Image(systemName: marked ? "exclamationmark.circle.fill" : "circle.fill")
                                .font(.system(size: marked ? 11 : 4))
                                .foregroundStyle(marked ? Theme.warning : .clear)
                        }
                        .frame(maxWidth: .infinity, minHeight: 28, alignment: .top)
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
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("basicsProgress")
    }

    private var stepForm: some View {
        ScrollViewReader { proxy in
            StackForm {
                if let restoredAt {
                    DraftRestoredNotice(savedAt: restoredAt) { discardDraft() }
                }
                Section {
                    VStack(alignment: .leading, spacing: Space.m) {
                        progress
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
                    .freeRow()
                    .rowInsets(EdgeInsets(top: Space.s, leading: Space.xs, bottom: Space.s, trailing: Space.xs))
                }
                content(of: step)
            }
            .contentMargins(.top, Space.s, for: .scrollContent)
            .task(id: shotScene) {
                // Screenshot-Modus: „basisdaten-heizung“ zeigt die Auswahl mit langen Werten (Art der Fußbodenheizung).
                guard shotScene?.hasPrefix("basisdaten-heizung") == true else { return }
                try? await Task.sleep(for: .milliseconds(700))
                proxy.scrollTo("heatingType", anchor: .center)
            }
        }
    }

    /// „Alles auf einer Seite“: Adresse und alle Schritte untereinander, mit denselben Eingaben; beginnt an der Stelle von `start`.
    private var allOnOnePage: some View {
        ScrollViewReader { proxy in
            StackPages {
                StackPart {
                    if let restoredAt {
                        DraftRestoredNotice(savedAt: restoredAt) { discardDraft() }
                    }
                    Section("Baustelle") {
                        Button { editsAddress = true } label: {
                            HStack(spacing: Space.m) {
                                Text(bauakte.addressLine ?? "Adresse erfassen")
                                    .foregroundStyle(Theme.textPrimary)
                                    .multilineTextAlignment(.leading)
                                    .frame(maxWidth: .infinity, alignment: .leading)
                                Image(systemName: "chevron.right")
                                    .font(.footnote.weight(.semibold))
                                    .foregroundStyle(Theme.textTertiary)
                                    .accessibilityHidden(true)
                            }
                            .frame(minHeight: Size.minTap)
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                        .accessibilityHint("Adresse ändern")
                        .accessibilityIdentifier("basicsAddress")
                    }
                }
                ForEach(BasicsStep.allCases) { item in
                    StackPart {
                        Section {
                            Text(item.title)
                                .font(Typo.section)
                                .foregroundStyle(Theme.textPrimary)
                                .accessibilityAddTraits(.isHeader)
                                .freeRow()
                        }
                        content(of: item)
                    }
                    .id(item)
                }
            }
            .task {
                guard let start, start != .object else { return }
                // Erst nach dem Aufbau des Formulars springen.
                try? await Task.sleep(for: .milliseconds(350))
                proxy.scrollTo(start, anchor: .top)
            }
            .onChange(of: step) { _, item in
                // Pflichtangabe fehlt beim Sichern: dorthin springen.
                withAnimation { proxy.scrollTo(item, anchor: .top) }
            }
        }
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
                    // Auf einer Seite steht der Titel des Schritts schon groß darüber.
                    if !(showsAll && group.label == item.title) { Text(group.label) }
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
        } footer: {
            Text("Für alle in der Bauakte und auf Heute farbig hervorgehoben.")
        }
        Section {
            FreeTextEditor(title: "Bemerkungen", prompt: "Absprachen, Besonderheiten, Hinweise für Büro und Kolonne", text: $remarks,
                           minLines: 3, identifier: "remarksField")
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
                .freeRow()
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
            if !showsAll, let previous = step.previous {
                Button { step = previous } label: { Label("Zurück", systemImage: "chevron.left") }
                    .estrichButton(.secondary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("basicsBack")
            }
            if !showsAll, let next = step.next {
                Button { step = next } label: {
                    HStack(spacing: Space.s) {
                        Text("Weiter")
                        Image(systemName: "chevron.right").imageScale(.medium).accessibilityHidden(true)
                    }
                }
                    .estrichButton(.primary, size: .regular, fullWidth: true)
                    .accessibilityIdentifier("basicsNext")
            }
            Button { Task { await save() } } label: {
                ActionLabel("Sichern", systemImage: "checkmark", isBusy: saving)
            }
            .estrichButton(!showsAll && step.next != nil ? .secondary : .primary, size: .regular, fullWidth: true)
            .disabled(saving)
            .accessibilityIdentifier("saveProjectButton")
        }
        .lineLimit(1)
        .minimumScaleFactor(0.8)
        .padding(.horizontal, Space.l)
        .padding(.top, Space.m)
        .padding(.bottom, Space.s)
        .frame(maxWidth: .infinity)
        .background(Theme.surface.ignoresSafeArea(edges: .bottom))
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
            step = missingStep
            if mode == .form, !onePage { mode = .wizard }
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
    /// Einzelne Angabe im eigenen Fenster: Die Bezeichnung steht schon im Titel, alle Werte sind gleich zu sehen.
    var isSingle = false

    @Environment(\.dynamicTypeSize) private var dynamicTypeSize

    private var current: JSONValue { FormSchema.value(field, in: values) }
    private var isEmpty: Bool { FormSchema.isEmpty(current) }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            if !isSingle || (isEmpty && (field.required || important)) {
                HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                    if !isSingle {
                        Text(field.required ? "\(field.label) *" : field.label)
                            .font(Typo.subheadStrong)
                            .foregroundStyle(Theme.textSecondary)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    Spacer(minLength: Space.s)
                    if isEmpty, field.required || important {
                        Chip(text: field.required ? "Pflicht" : "Wichtig", symbol: "exclamationmark.circle.fill", tone: .warning)
                            .accessibilityIdentifier("basicsMissing-\(field.key)")
                    }
                }
            }
            input
            if field.photoKey != nil, let bauakteId {
                FieldPhotosEditor(bauakteId: bauakteId, field: field, values: $values, onCamera: onCamera)
            }
            if let help = field.help, field.type != .text, field.type != .textarea {
                Text(help)
                    .font(Typo.meta)
                    .foregroundStyle(Theme.textSecondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .padding(.vertical, Space.xs)
        .freeRow()
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("basicsField-\(field.key)")
    }

    @ViewBuilder
    private var input: some View {
        switch BasicsGuide.input(for: field, lists: lists, current: current.string) {
        case .tiles: if showsAsList || isSingle { listPicker } else { tiles }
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

    /// Wenige kurze Werte nebeneinander; nochmaliges Antippen nimmt die Auswahl zurück.
    private var tiles: some View {
        ChoiceGrid(field: field, options: lists.options(field.list ?? "", keeping: current.string), selection: current.string) {
            set($0.map { JSONValue.string($0) } ?? .null)
        }
    }

    /// Lange Werte (z. B. Produktnamen) und sehr große Schrift: als Auswahlfeld statt als Schaltflächen.
    private var showsAsList: Bool {
        dynamicTypeSize.isAccessibilitySize || BasicsGuide.tilesAsRows(lists.options(field.list ?? "", keeping: current.string).map(\.label))
    }

    /// Lange Listen klappen am Feld auf, der gewählte Wert steht im Feld.
    private var listPicker: some View {
        ChoiceList(field: field, options: lists.options(field.list ?? "", keeping: current.string), selection: current.string, alwaysOpen: isSingle) {
            set($0.map { JSONValue.string($0) } ?? .null)
        }
    }

    private var yesNo: some View {
        let flag = current.bool
        return HStack(spacing: Space.s) {
            PadChoice(title: "Ja", isSelected: flag == true) {
                set(flag == true ? .null : .bool(true))
            }
            .accessibilityIdentifier("basicsYes-\(field.key)")
            PadChoice(title: "Nein", isSelected: flag == false) {
                set(flag == false ? .null : .bool(false))
            }
            .accessibilityIdentifier("basicsNo-\(field.key)")
        }
    }

    @ViewBuilder
    private var date: some View {
        if let day = current.string.flatMap({ CalendarDay.date($0) }) {
            FormDate(field.label, selection: Binding { day } set: { set(.string(CalendarDay.string($0))) }, displayedComponents: .date)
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

    private func textInput(lines: ClosedRange<Int>) -> some View {
        let text = Binding<String> {
            current.string ?? ""
        } set: { set($0.isEmpty ? .null : .string($0)) }
        // Das Mikrofon sitzt im Feld, eine eigene Zeile zum Diktieren entfällt.
        return PadTextInput(prompt: field.help ?? "Keine Angabe", label: field.label, text: text, lines: lines, dictation: dictation,
                            identifier: "schemaField-\(field.key)")
    }
}

extension View {
    /// Großes, hinterlegtes Textfeld der geführten Erfassung (Basisdaten, Anlage, Abschnitte der Bauakte).
    func basicsTextInput() -> some View {
        font(Typo.body)
            .padding(.horizontal, Space.l)
            .padding(.vertical, Space.m)
            .frame(minHeight: PadEditor.control)
            .modifier(FocusedField())
            .freeRow()
    }

    /// Rahmen aller Eingabefelder: weiß mit feiner Linie, beim Schreiben in Markenblau.
    func fieldFrame(isFocused: Bool = false) -> some View {
        let shape = RoundedRectangle(cornerRadius: Radius.m, style: .continuous)
        return background(Theme.surface, in: shape)
            .overlay(shape.strokeBorder(isFocused ? Theme.accent : Theme.fieldBorder, lineWidth: isFocused ? 2 : 1))
    }
}

/// Hebt das Feld hervor, in dem gerade geschrieben wird.
private struct FocusedField: ViewModifier {
    @FocusState private var isFocused: Bool

    func body(content: Content) -> some View {
        content.focused($isFocused).fieldFrame(isFocused: isFocused)
    }
}

/// Bezeichnung über einer Eingabe der geführten Erfassung (wie bei den Feldern der Basisdaten), Pflicht mit Stern.
struct BasicsInputLabel: View {
    let title: String
    var required = false

    var body: some View {
        Text(required ? "\(title) *" : title)
            .font(Typo.subheadStrong)
            .foregroundStyle(Theme.textSecondary)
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
                    .font(.headline.monospacedDigit())
                    .accessibilityLabel(field.label)
                    .accessibilityIdentifier("basicsNumber-\(field.key)")
                if let unit = field.unit {
                    Text(unit)
                        .font(Typo.bodyStrong)
                        .foregroundStyle(Theme.textSecondary)
                }
            }
            .padding(.horizontal, 6)
            .frame(maxWidth: .infinity, minHeight: 52)
            .fieldFrame()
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
                .frame(width: 46, height: 52)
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

extension View {
    /// Blatt für ein einzelnes Feld der Basisdaten; von dort geht es auch in die geführte Erfassung (`action`).
    func quickFieldEdit(_ field: Binding<FormSchema.Field?>, bauakte: Bauakte, schema: FormSchema?, lists: ValueLists,
                        action: Binding<BauakteAction?>, onDone: @escaping (String?) -> Void) -> some View {
        largeSheet(item: field) { item in
            if let schema {
                QuickFieldEditView(bauakte: bauakte, schema: schema, field: item, lists: lists) { step in
                    field.wrappedValue = nil
                    // Erst das Blatt schließen, dann die geführte Erfassung im passenden Schritt öffnen.
                    Task {
                        try? await Task.sleep(for: .milliseconds(450))
                        action.wrappedValue = .basics(step)
                    }
                } onDone: { message in
                    field.wrappedValue = nil
                    onDone(message)
                }
            }
        }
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
    @State private var capturing = false
    @State private var captureStarted = Date.now

    private var guide: BasicsGuide { BasicsGuide(schema: schema) }

    /// Felder „nur bei Ja“ zu diesem Ja/Nein-Feld, solange es auf „Ja“ steht, und der Hinweis zur Anlieferung.
    private var dependents: [FormSchema.Field] {
        schema.fields.filter {
            ($0.showIf == field.key && schema.isShown($0, in: values)) || (field.key == "semiTrailerAccess" && $0.key == "semiTrailerNote")
        }
    }

    var body: some View {
        NavigationStack {
            StackForm {
                Section {
                    BasicsFieldInput(field: field, schema: schema, lists: lists, values: $values,
                                     important: guide.importantKeys.contains(field.key), dictation: guide.offersDictation(field),
                                     bauakteId: bauakte.id, onCamera: field.photoKey == nil ? nil : {
                                         captureStarted = .now
                                         capturing = true
                                     }, isSingle: true)
                    // Felder „nur bei Ja“ direkt darunter, z. B. bei Fußbodenheizung „Ja“ die Art der Fußbodenheizung.
                    ForEach(dependents, id: \.key) { dependent in
                        BasicsFieldInput(field: dependent, schema: schema, lists: lists, values: $values,
                                         important: guide.importantKeys.contains(dependent.key), dictation: guide.offersDictation(dependent),
                                         bauakteId: bauakte.id)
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
            .fullScreenCover(isPresented: $capturing) {
                CameraView(bauakte: bauakte, allowsChangingBauakte: false, caption: field.label) { _ in
                    capturing = false
                    Task { await collectPhotos() }
                }
            }
            .animation(.default, value: dependents.map(\.key))
            .pageTitle(field.label)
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
            }
            .saveBar(disabled: saving, id: "quickFieldSave") { Task { await save() } }
            .onAppear {
                if !loaded {
                    values = bauakte.projectData
                    loaded = true
                }
            }
        }
        .fullEditSheet()
    }

    /// Fotos, die seit dem Öffnen der Kamera zu dieser Bauakte gespeichert wurden, gehören zum Feld (z. B. Mischplatz).
    private func collectPhotos() async {
        guard let service = model.active?.service, let key = field.photoKey else { return }
        let files = (try? await service.files(of: bauakte.id)) ?? []
        let ids = FieldPhotos.ids(in: values, key: key)
        let new = files.filter { $0.isPhoto && ($0.capturedAt ?? .distantPast) >= captureStarted.addingTimeInterval(-1) }.map(\.id)
            .filter { !ids.contains($0) }
        guard !new.isEmpty else { return }
        values = FieldPhotos.setting(Array((ids + new).prefix(FieldPhotos.max)), key: key, in: values)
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

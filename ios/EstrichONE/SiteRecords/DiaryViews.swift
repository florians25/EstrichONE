import EstrichCore
import SwiftUI

/// Tagesbericht in unter einer Minute auf einem Bildschirm (wie Web und Android): „Was wurde gemacht?“ (Pflicht) mit Fotos und
/// Videos, „Was ist noch zu tun?“ für den nächsten Tag oder Einsatz, „Sonstige Anmerkungen“ und darunter höchstens drei
/// Kurzfragen aus den Stammdaten (Formular „Bautagebuch“). Welche Felder erscheinen, ihre Beschriftungen und die Textbausteine
/// legt Stammdaten › Tagesbericht fest; Personal mit Stunden, Behinderungen und Wetter sind dort zuschaltbar. Textbausteine und
/// Diktat beschleunigen die Eingabe, alles wird laufend als Entwurf gesichert und nach einem Abbruch oder Neustart wieder angeboten.
struct NewDiaryEntryView: View {
    let bauakteId: UUID
    /// Vorschlag für den Text (z. B. „Angekommen um 07:42 Uhr.“); ein gespeicherter Entwurf hat Vorrang.
    var suggestedText = ""
    let onDone: () -> Void

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var keeper = DraftKeeper<DiaryDraft>(kind: DraftKind.diary)
    @State private var restoredAt: Date?
    @State private var started = false
    @State private var day = Date.now
    @State private var text = ""
    @State private var openTasks = ""
    @State private var remarks = ""
    @State private var hindrances = ""
    @State private var staff: [DiaryStaff] = []
    @State private var weather: DiaryWeather?
    /// Antworten auf die Kurzfragen (Schlüssel aus dem Formular).
    @State private var values: [String: JSONValue] = [:]
    /// Formular aus den Stammdaten (ohne Abgleich: keine Kurzfragen).
    @State private var form = DiaryForm.standard
    @State private var lists = ValueLists([])
    /// Verknüpfte Fotos und Videos (bereits in der Bauakte gesichert).
    @State private var media: [UUID] = []
    /// Letzter Bericht vor dem gewählten Tag (Vorlage für das Personal).
    @State private var previous: DiaryEntry?
    @State private var error: String?
    @FocusState private var focused: Bool

    private var canSave: Bool { !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
    /// Felder und Textbausteine aus Stammdaten › Tagesbericht.
    private var report: DailyReport { form.dailyReport }

    private func header(_ key: DailyReport.Key) -> String {
        let field = report.field(key)
        return field.required ? "\(field.label) *" : field.label
    }

    var body: some View {
        NavigationStack {
            ScrollViewReader { proxy in
                Form {
                    if let restoredAt {
                        DraftRestoredNotice(savedAt: restoredAt) { discardDraft() }
                    }
                    Section {
                        TextField(report.field(.text).placeholder ?? "", text: $text, axis: .vertical)
                            .lineLimit(4...12)
                            .focused($focused)
                            .accessibilityLabel(report.field(.text).label)
                            .accessibilityIdentifier("diaryTextField")
                        DictationRow(text: $text)
                        // Alle Textbausteine auf einen Blick (umbrechend statt seitlich zu wischen), groß genug für Handschuhe.
                        if !report.phrases.isEmpty {
                            ChipFlow(spacing: Space.s) {
                                ForEach(report.phrases, id: \.self) { phrase in
                                    Button { append(phrase) } label: {
                                        SelectableChipLabel(title: phrase, symbol: "plus", isSelected: false)
                                    }
                                    .buttonStyle(.plain)
                                }
                            }
                            .padding(.vertical, Space.xs)
                            .accessibilityIdentifier("diaryPhrases")
                        }
                    } header: {
                        Text(header(.text)).id("section-text")
                    }
                    if report.isVisible(.media) {
                        DiaryMediaSection(bauakteId: bauakteId, attached: $media, error: $error, title: header(.media))
                            .id("diaryMedia")
                    }
                    if report.isVisible(.openTasks) {
                        Section {
                            TextField(report.field(.openTasks).placeholder ?? "", text: $openTasks, axis: .vertical)
                                .lineLimit(3...10)
                                .accessibilityLabel(report.field(.openTasks).label)
                                .accessibilityIdentifier("diaryOpenTasks")
                            DictationRow(text: $openTasks, identifier: "dictateOpenTasks")
                        } header: {
                            Text(header(.openTasks))
                        }
                    }
                    if report.isVisible(.remarks) {
                        Section {
                            TextField(report.field(.remarks).placeholder ?? "", text: $remarks, axis: .vertical)
                                .lineLimit(2...8)
                                .accessibilityLabel(report.field(.remarks).label)
                                .accessibilityIdentifier("diaryRemarks")
                        } header: {
                            Text(header(.remarks))
                        }
                    }
                    if report.isVisible(.staff) {
                        Section {
                            ForEach($staff) { $person in
                                HStack(spacing: Space.s) {
                                    TextField("Name", text: $person.name)
                                    TextField("Std.", value: $person.hours, format: FloatingPointFormatStyle<Double>.number)
                                        .keyboardType(.decimalPad)
                                        .multilineTextAlignment(.trailing)
                                        .frame(width: 72)
                                        .accessibilityLabel("Stunden")
                                }
                            }
                            .onDelete { staff.remove(atOffsets: $0) }
                            Button { staff.append(DiaryStaff(name: "")) } label: { Label("Person hinzufügen", systemImage: "plus") }
                                .accessibilityIdentifier("diaryAddStaff")
                            if let previous, !previous.journal.staff.isEmpty {
                                Button {
                                    var journal = DiaryJournal()
                                    journal.staff = staff.filter { !$0.name.trimmingCharacters(in: .whitespaces).isEmpty }
                                    withAnimation { staff = DiaryDetail.template(from: previous, into: journal).staff }
                                } label: {
                                    Label("Wie im letzten Bericht (\(DiaryReportTable.dayText(previous.day)))", systemImage: "doc.on.doc")
                                }
                                .accessibilityIdentifier("diaryTemplate")
                            }
                        } header: {
                            Text(header(.staff))
                        }
                    }
                    if report.isVisible(.hindrances) {
                        Section {
                            TextField(report.field(.hindrances).placeholder ?? "", text: $hindrances, axis: .vertical)
                                .lineLimit(2...8)
                                .accessibilityLabel(report.field(.hindrances).label)
                                .accessibilityIdentifier("diaryHindrances")
                        } header: {
                            Text(header(.hindrances))
                        }
                    }
                    if report.isVisible(.weather) {
                        Section {
                            Picker(report.field(.weather).label, selection: $weather) {
                                Text("Keine Angabe").tag(DiaryWeather?.none)
                                ForEach(DiaryWeather.allCases) { item in
                                    Label(item.title, systemImage: item.symbol).tag(DiaryWeather?.some(item))
                                }
                            }
                            .accessibilityIdentifier("diaryWeather")
                        } header: {
                            Text(header(.weather))
                        }
                    }
                    if !form.questions.isEmpty {
                        Section {
                            ForEach(form.questions) { question in
                                questionRows(question)
                            }
                        } header: {
                            Text("Kurzfragen").id("diaryQuestions")
                        }
                    }
                    Section {
                        DatePicker("Tag", selection: $day, in: ...Date.now, displayedComponents: .date)
                    }
                }
                .task(id: media.count) {
                    // Screenshot „tagebuch-medien“: bis zu den Fotos und Videos scrollen.
                    guard shotScene == "tagebuch-medien", !media.isEmpty else { return }
                    try? await Task.sleep(for: .milliseconds(600))
                    withAnimation { proxy.scrollTo("diaryMedia", anchor: .bottom) }
                }
                .task(id: form) {
                    // Screenshot „tagebuch-werte“: zu den Kurzfragen.
                    guard shotScene == "tagebuch-werte", !form.questions.isEmpty else { return }
                    try? await Task.sleep(for: .milliseconds(700))
                    withAnimation { proxy.scrollTo("diaryQuestions", anchor: .top) }
                }
            }
            .errorBanner($error)
            .navigationTitle("Tagesbericht")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen", action: onDone) }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Sichern") { Task { await save() } }
                        .disabled(!canSave)
                        .accessibilityIdentifier("saveDiaryButton")
                }
            }
            .task {
                // Nur beim ersten Erscheinen: Nach der Kamera (Vollbild) erscheint das Formular erneut, der Entwurf
                // überschriebe dann die eben aufgenommenen Fotos und Videos.
                guard !started else { return }
                started = true
                await loadContext()
                await restoreDraft()
                // Mit wiederhergestelltem Entwurf bleibt die Tastatur zu, damit der Hinweis zu sehen ist.
                focused = restoredAt == nil && shotScene == nil
            }
            .autosavesDraft(keeper, value: draft)
            .keepsScreenAwake()
        }
    }

    // MARK: Kurzfragen

    @ViewBuilder
    private func questionRows(_ question: DiaryForm.Question) -> some View {
        fieldInput(question.field)
        if values[question.field.key]?.bool == true {
            ForEach(question.followUps) { field in
                fieldInput(field)
            }
        }
    }

    @ViewBuilder
    private func fieldInput(_ field: DiaryForm.Field) -> some View {
        if let schemaField = Self.schemaField(field) {
            BasicsFieldInput(field: schemaField, schema: valuesSchema, lists: lists, values: $values)
                .id("field-\(field.key)")
                .accessibilityIdentifier("diaryQuestion-\(field.key)")
        }
    }

    /// Kurzfragen als Formular der Basisdaten (Kacheln, Ja und Nein, Plus und Minus).
    private var valuesSchema: FormSchema {
        FormSchema(key: "bautagebuch", version: 0, groups: [FormSchema.Group(key: "kurzfragen", label: "Kurzfragen",
                                                                             fields: form.fields.compactMap(Self.schemaField))])
    }

    static func schemaField(_ field: DiaryForm.Field) -> FormSchema.Field? {
        let type: FormSchema.FieldType
        switch field.type {
        case .text: type = .text
        case .textarea: type = .textarea
        case .number: type = .number
        case .integer: type = .integer
        case .boolean: type = .boolean
        case .select: type = .select
        case .date: type = .date
        case .time, .photo: return nil
        }
        return FormSchema.Field(key: field.key, label: field.label, type: type, list: field.list, path: field.key, required: field.required,
                                unit: field.unit, help: field.help)
    }

    // MARK: Hilfen

    static func number(_ value: Double) -> String {
        value.formatted(.number.precision(.fractionLength(0...2)).locale(Locale(identifier: "de_DE")))
    }

    /// Antworten ohne Nachfragen, deren Frage nicht mit „Ja“ beantwortet ist.
    private var answers: [String: JSONValue] {
        values.filter { key, _ in
            !form.questions.contains { q in q.followUps.contains { $0.key == key } && values[q.field.key]?.bool != true }
        }
    }

    private var currentJournal: DiaryJournal {
        var result = DiaryJournal()
        if report.isVisible(.openTasks) { result.openTasks = openTasks }
        if report.isVisible(.remarks) { result.remarks = remarks }
        if report.isVisible(.staff) { result.staff = staff }
        if report.isVisible(.hindrances) { result.hindrances = hindrances }
        result.values = answers
        return result
    }

    private var draft: DiaryDraft {
        DiaryDraft(day: CalendarDay.string(day), text: text, media: media.isEmpty ? nil : media, journal: currentJournal)
    }

    /// Formular und Wertelisten (offline aus dem gespeicherten Stand).
    private func loadContext() async {
        guard let service = model.active?.service else { return }
        let bauakte = try? await service.bauakte(bauakteId)
        form = await service.diaryForm(objectType: bauakte?.project.objectType?.rawValue, using: model.active?.client)
        lists = await service.valueLists()
        previous = DiaryDetail.previous((try? await service.diary(of: bauakteId)) ?? [], before: CalendarDay.string(day))
    }

    private func restoreDraft() async {
        let stored = await keeper.restore(scope: bauakteId, model: model)
        #if DEBUG
        if shotScene == "tagebuch-entwurf" {
            text = "Estrich im EG eingebracht, 65 mm.\nRanddämmstreifen im Bad nachgesetzt."
            restoredAt = Date.now.addingTimeInterval(-25 * 60)
            return
        }
        if shotScene == "tagebuch-medien" {
            // Zwei Demofotos des Einfamilienhauses als bereits aufgenommene Medien.
            text = "Estrich im OG eingebracht, Randstreifen nachgesetzt."
            media = ["0193a1b2-de00-7000-8000-00000000a003", "0193a1b2-de00-7000-8000-00000000a005"].compactMap(UUID.init(uuidString:))
            return
        }
        if shotScene == "tagebuch-erweitert" || shotScene == "tagebuch-werte" || shotScene == "tagebuch-wetter" {
            text = "Estrich im OG eingebracht, 65 mm, Randstreifen gesetzt."
            openTasks = "Bad OG: Folie verlegen.\nFenster im OG schließen lassen."
            remarks = "Bauherr war um 10 Uhr vor Ort."
            values = ["besenrein": .bool(true), "behinderung": .bool(false)]
            return
        }
        if shotScene != nil { return }
        #endif
        guard let stored, !stored.value.isEmpty else {
            if text.isEmpty { text = suggestedText }
            return
        }
        text = stored.value.text
        day = CalendarDay.date(stored.value.day) ?? day
        media = stored.value.media ?? []
        if let saved = stored.value.journal {
            openTasks = saved.openTasks ?? ""
            remarks = saved.remarks ?? ""
            hindrances = saved.hindrances ?? ""
            staff = saved.staff
            values = saved.values
        }
        restoredAt = stored.savedAt
    }

    private func discardDraft() {
        text = suggestedText
        openTasks = ""
        remarks = ""
        hindrances = ""
        staff = []
        weather = nil
        values = [:]
        media = []
        day = .now
        restoredAt = nil
        Task { await keeper.discardRestored() }
    }

    /// Textbaustein anfügen: neuer Satz bzw. neue Zeile, falls schon Text da ist.
    private func append(_ phrase: String) {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        text = trimmed.isEmpty ? phrase : "\(trimmed)\n\(phrase)"
    }

    private func save() async {
        guard let service = model.active?.service else { return }
        let entryJournal = currentJournal
        let asked: [DiaryForm.Field] = form.questions.flatMap { q -> [DiaryForm.Field] in
            values[q.field.key]?.bool == true ? [q.field] + q.followUps : [q.field]
        }
        let answered = entryJournal.cleaned.values
        let missing: [String] = report.missingRequired(text: text, mediaCount: media.count, journal: entryJournal, weather: weather) + asked.filter { $0.required && answered[$0.key] == nil }.map(\.label)
        if !missing.isEmpty {
            error = "Bitte noch angeben: \(missing.joined(separator: ", "))."
            return
        }
        do throws(SiteRecordError) {
            let videos = Set((try? await service.files(of: bauakteId))?.filter(\.isVideo).map(\.id) ?? [])
            var input = NewDiaryEntry(day: CalendarDay.string(day), text: text, weather: report.isVisible(.weather) ? weather : nil, temperatureCelsius: nil, workersPresent: nil,
                                      photoFileIds: media.filter { !videos.contains($0) },
                                      videoFileIds: media.filter { videos.contains($0) })
            input.journal = entryJournal
            try await service.addDiaryEntry(input, to: bauakteId)
            model.active?.sync?.localChangeMade()
            await keeper.finish()
            onDone()
        } catch {
            self.error = error.message
        }
    }
}

struct DiaryRow: View {
    let entry: DiaryEntry
    var authorName: String?
    /// Datum in der Zeile, wenn kein Abschnittskopf es zeigt.
    var showsDate = false
    /// Verknüpfte Fotos und Videos (soweit auf dem Gerät bekannt), als Miniaturen unter dem Text.
    var media: [FileItem] = []
    var onOpenMedia: ((FileItem) -> Void)?

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            summary
            if !media.isEmpty {
                DiaryMediaStrip(files: media, onOpen: onOpenMedia)
            }
        }
        .padding(.vertical, Space.xs)
    }

    private var summary: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            HStack(spacing: Space.s) {
                if showsDate {
                    Text(Self.dayTitle(entry.day)).font(Typo.subheadStrong).foregroundStyle(Theme.textSecondary)
                }
                if entry.hasHindrance {
                    Chip(text: entry.journal.hindranceNotice ? "Behinderungsanzeige" : "Behinderung", symbol: "exclamationmark.triangle.fill", tone: .warning)
                }
                Spacer(minLength: 0)
                SyncStateBadge(state: entry.syncState)
            }
            if !entry.text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                Text(entry.text.trimmingCharacters(in: .whitespacesAndNewlines))
                    .font(Typo.body)
                    .foregroundStyle(Theme.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            if let open = DiaryJournal.clean(entry.journal.openTasks) {
                VStack(alignment: .leading, spacing: Space.xxs) {
                    Text("Noch zu tun").font(Typo.subheadStrong).foregroundStyle(Theme.warning)
                    Text(open).font(Typo.subhead).foregroundStyle(Theme.textPrimary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            if let remarks = DiaryJournal.clean(entry.journal.remarks) {
                Text("Anmerkungen: \(remarks)").font(Typo.subhead).foregroundStyle(Theme.textSecondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            if let facts = Self.facts(entry) {
                Text(facts).font(Typo.subhead).foregroundStyle(Theme.textPrimary)
            }
            if let hindrance = DiaryJournal.clean(entry.journal.hindrances) {
                Text("Behinderung: \(hindrance)").font(Typo.subhead).foregroundStyle(Theme.warning)
                    .fixedSize(horizontal: false, vertical: true)
            }
            let people = entry.journal.staff.isEmpty ? entry.workersPresent.map { "\($0) \($0 == 1 ? "Person" : "Personen") vor Ort" } : nil
            let signed = entry.hasSignature ? "unterschrieben von \(entry.signedByName ?? "Bauleitung")" : nil
            let meta = [authorName, people, signed].compactMap { $0 }
            if !meta.isEmpty {
                Text(meta.joined(separator: ", ")).font(Typo.meta).foregroundStyle(Theme.textSecondary)
            }
        }
        .accessibilityElement(children: .combine)
    }

    /// Kurzinfo: Personal mit Stunden, ausgeführte Fläche, Geräte (Materialeingang und Wetter nur im Eintrag und im Bericht).
    static func facts(_ entry: DiaryEntry) -> String? {
        let journal = entry.journal
        var parts: [String] = []
        if !journal.staff.isEmpty {
            let people = journal.staff.count == 1 ? "1 Person" : "\(journal.staff.count) Personen"
            parts.append(journal.totalHours > 0 ? "\(people), \(NewDiaryEntryView.number(journal.totalHours)) Std." : people)
        }
        if journal.totalArea > 0 {
            parts.append("\(NewDiaryEntryView.number(journal.totalArea)) m² ausgeführt")
        } else if !journal.work.isEmpty {
            parts.append(journal.work.count == 1 ? "1 Leistung" : "\(journal.work.count) Leistungen")
        }
        if !journal.equipment.isEmpty { parts.append(journal.equipment.joined(separator: ", ")) }
        return parts.isEmpty ? nil : parts.joined(separator: ", ")
    }

    /// „Heute · Montag, 26. Oktober“, „Gestern · …“, sonst „Freitag, 23. Oktober“ (Jahr nur, wenn nicht das laufende).
    static func dayTitle(_ day: String, now: Date = .now) -> String {
        guard let date = CalendarDay.date(day) else { return day }
        let calendar = Calendar.current
        let sameYear = calendar.component(.year, from: date) == calendar.component(.year, from: now)
        let text = sameYear ? date.formatted(.dateTime.weekday(.wide).day().month(.wide))
                            : date.formatted(.dateTime.weekday(.wide).day().month(.wide).year())
        if calendar.isDateInToday(date) { return "Heute, \(text)" }
        if calendar.isDateInYesterday(date) { return "Gestern, \(text)" }
        return text
    }
}

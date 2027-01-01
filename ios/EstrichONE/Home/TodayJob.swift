import EstrichCore
import SwiftUI

/// Ein Einsatz von heute, zusammengeführt aus meiner Planung (Tagesbesetzung), „Wer fährt wohin“ und der lokalen Akte.
struct TodayJob: Identifiable {
    let id: UUID
    let bauakteId: UUID
    let startText: String?
    let endText: String?
    let activity: String
    let number: String?
    let title: String
    let address: String?
    let crewName: String?
    let crewColor: Color?
    /// Personen des Einsatzes (Tagesbesetzung).
    let people: [String]
    /// Fahrzeuge und Geräte.
    let resources: [String]
    let warnings: [String]
    let notes: String?
    let contactName: String?
    let phone: URL?
    /// Telefonnummer zum Lesen („0171 2345678“).
    let phoneText: String?
    let route: URL?
    /// Phase der Bauakte (wie in Liste und Bauakte), falls die Bauakte auf dem Gerät liegt.
    let phase: BauaktePhase?
    /// Koordinaten der Baustelle (für die Entfernung), falls bekannt.
    var latitude: Double?
    var longitude: Double?
    /// Mitarbeitende im Einsatz ohne mich („mit Ben Beispiel“, „allein eingeteilt“).
    var colleagues: String?

    var timeText: String {
        switch (startText, endText) {
        case let (start?, end?): "\(start) bis \(end)"
        case let (start?, nil): "ab \(start)"
        default: "ganztägig"
        }
    }

    static func make(assignments: [Assignment], board: DispatchBoard?, bauakten: [UUID: Bauakte], me: UUID? = nil) -> [TodayJob] {
        let sites = Dictionary((board?.sites ?? []).map { ($0.bauakteId, $0) }, uniquingKeysWith: { first, _ in first })
        let named = (board?.crews ?? []).map { ($0.name, $0.color) } + (board?.sites ?? []).flatMap(\.crews).map { ($0.name, $0.color) }
        let crewColors = Dictionary(named.compactMap { name, color in Color(hexString: color).map { (name, $0) } },
                                    uniquingKeysWith: { first, _ in first })
        func color(_ job: DispatchBoard.Job?, crewName: String?) -> Color? {
            Color(hexString: job?.crewColor) ?? crewName.flatMap { crewColors[$0] }
        }
        func links(_ site: DispatchBoard.Site?, _ bauakte: Bauakte?, address: String?) -> (String?, URL?, String?, URL?) {
            let name = site?.siteContactName ?? bauakte?.siteContactName
            let number = (site?.siteContactPhone ?? bauakte?.siteContactPhone)?.trimmingCharacters(in: .whitespaces)
            let phone = ContactLink.phone(number)
            let route = bauakte.flatMap(MapsLink.url(for:)) ?? MapsLink.url(address: address) ?? MapsLink.url(address: site?.address)
            return (name, phone, phone == nil ? nil : number, route)
        }

        if !assignments.isEmpty {
            return assignments.sorted { ($0.startTime ?? "99") < ($1.startTime ?? "99") }.map { assignment in
                let site = sites[assignment.bauakteId]
                let job = site?.jobs.first { $0.assignmentId == assignment.id }
                let bauakte = bauakten[assignment.bauakteId]
                let address = assignment.bauakteAddress ?? site?.address
                let (name, phone, phoneText, route) = links(site, bauakte, address: address)
                return TodayJob(
                    id: assignment.id, bauakteId: assignment.bauakteId,
                    startText: assignment.startText ?? job?.startText, endText: job?.endText,
                    activity: assignment.activity, number: assignment.bauakteNumber, title: assignment.bauakteTitle,
                    address: address, crewName: assignment.crewName ?? job?.crewName,
                    crewColor: color(job, crewName: assignment.crewName ?? job?.crewName),
                    people: assignment.people.map(\.name), resources: assignment.resources.map(\.name),
                    warnings: assignment.warnings + (site?.warnings ?? []).filter { !assignment.warnings.contains($0) },
                    notes: assignment.notes ?? job?.notes, contactName: name, phone: phone, phoneText: phoneText, route: route,
                    phase: bauakte?.phase, latitude: bauakte?.latitude, longitude: bauakte?.longitude,
                    colleagues: TodayStaffing.colleaguesText(assignment.people, me: me, full: true))
            }
        }
        // Ohne eigene Einsätze (älterer Stand): Baustellen, auf denen ich laut „Wer fährt wohin“ heute eingeteilt bin.
        let mine = (board?.sortedSites ?? []).filter { board?.mySiteIds.contains($0.bauakteId) == true }
        return mine.flatMap { site -> [TodayJob] in
            let bauakte = bauakten[site.bauakteId]
            let (name, phone, phoneText, route) = links(site, bauakte, address: site.address)
            return site.jobs.map { job in
                TodayJob(
                    id: job.assignmentId, bauakteId: site.bauakteId, startText: job.startText ?? site.startText, endText: job.endText,
                    activity: job.activity, number: site.number, title: site.title, address: site.address,
                    crewName: job.crewName, crewColor: color(job, crewName: job.crewName),
                    people: site.people.map(\.name), resources: site.vehicles.map(\.name), warnings: site.warnings, notes: job.notes,
                    contactName: name, phone: phone, phoneText: phoneText, route: route, phase: bauakte?.phase,
                    latitude: bauakte?.latitude, longitude: bauakte?.longitude)
            }
        }
    }
}

/// Aktionen zu einem Einsatz auf „Heute“.
enum TodayJobAction {
    case open, photo, diary, defect, route, call, chat
    /// Materialbedarf der Baustelle im Vollbild („Material erfassen“).
    case material
    /// Ankunft bzw. Abschluss mit Uhrzeit festhalten (als Eintrag im Bautagebuch).
    case arrived, finished
}

/// Alle Aktionen eines Einsatzes für das Kontextmenü.
struct TodayJobMenu: View {
    let job: TodayJob
    var canCapture = true
    var chatAvailable = true
    var requestsMaterial = false
    let perform: (TodayJobAction) -> Void

    var body: some View {
        Section {
            if job.route != nil {
                Button("Route starten", systemImage: "arrow.triangle.turn.up.right.diamond") { perform(.route) }
            }
            if job.phone != nil {
                Button(job.contactName.map { "\($0) anrufen" } ?? "Anrufen", systemImage: "phone") { perform(.call) }
            }
            if chatAvailable {
                Button("Chat der Baustelle", systemImage: "bubble.left.and.bubble.right") { perform(.chat) }
            }
        }
        if canCapture {
            Section {
                Button("Foto aufnehmen", systemImage: "camera") { perform(.photo) }
                Button("Bautagebuch-Eintrag", systemImage: "book") { perform(.diary) }
                Button("Mangel melden", systemImage: "exclamationmark.triangle") { perform(.defect) }
                if requestsMaterial {
                    Button(SiteTask.material.title, systemImage: SiteTask.material.symbol) { perform(.material) }
                }
            }
        }
        Button("Bauakte öffnen", systemImage: "folder") { perform(.open) }
            .accessibilityIdentifier("todayJobOpen")
    }
}

/// Einsatz des Tages als kompakte Listenzeile wie in Kalender und Erinnerungen: links Beginn und Ende (bzw. „Jetzt“,
/// „in 25 Min.“), rechts das Bauvorhaben, darunter Adresse mit Entfernung und eine Zeile mit Tätigkeit (Farbpunkt der
/// Kolonne) und kleinen Symbolen für das Wichtigste (Hinweise, Strom, Wasser, neue Nachrichten). Jede Zeile höchstens
/// einzeilig; alle Angaben stehen vollständig in der Bauakte und im Bedienungshilfen-Text.
struct TodayJobRow: View {
    let job: TodayJob
    var phase: TodayGlance.Phase = .unknown
    var distance: String?
    /// Baustellenbedingungen für die Kolonne; Strom und Wasser werden vorgelesen, zu sehen sind sie in der Bauakte.
    var conditions: [SiteCondition] = []
    /// Neue Nachrichten im Chat der Baustelle.
    var unread = 0
    @Environment(\.dynamicTypeSize) private var typeSize

    private var large: Bool { typeSize.isAccessibilitySize }

    var body: some View {
        let layout = large ? AnyLayout(VStackLayout(alignment: .leading, spacing: 2))
                           : AnyLayout(HStackLayout(alignment: .center, spacing: Space.m))
        layout {
            timeColumn
            VStack(alignment: .leading, spacing: 2) {
                Text(job.title)
                    .font(.headline)
                    .foregroundStyle(phase == .finished ? Theme.textSecondary : Theme.textPrimary)
                    .lineLimit(large ? 3 : 1)
                if let address = job.address {
                    Text(address)
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                        .lineLimit(large ? 3 : 1)
                }
                statusLine
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.vertical, 2)
        .contentShape(Rectangle())
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(spokenText)
        .accessibilityHint("Öffnet die Bauakte")
    }

    /// Beginn in Markenblau, mittig neben den Angaben; bei sehr großer Schrift darüber.
    private var timeColumn: some View {
        Text(large ? job.timeText : job.startText ?? "ganztägig")
            .font(.headline.weight(.bold).monospacedDigit())
            .foregroundStyle(phase == .finished ? Theme.textSecondary : Theme.accent)
            .lineLimit(1)
            .frame(minWidth: large ? 0 : 58, alignment: .leading)
    }

    /// Adresse mit Entfernung („Ahornweg 3, 84028 Landshut, 1,7 km“).
    private var placeText: String? {
        job.address.map { [$0, distance].compactMap { $0 }.joined(separator: ", ") }
    }

    private var activityText: String {
        [job.activity, job.crewName].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: ", ")
    }

    /// Tätigkeit und Zahl der Personen, dahinter nur, was Aufmerksamkeit braucht: Hinweise und neue Nachrichten.
    private var statusLine: some View {
        HStack(alignment: .firstTextBaseline, spacing: 6) {
            Text([job.activity, job.people.count > 1 ? "\(job.people.count) Personen" : ""].filter { !$0.isEmpty }.joined(separator: ", "))
                .foregroundStyle(Theme.textSecondary)
                .lineLimit(large ? 3 : 1)
            Spacer(minLength: 0)
            HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                if !job.warnings.isEmpty {
                    badge("exclamationmark.triangle.fill", count: job.warnings.count > 1 ? job.warnings.count : nil, tint: Theme.warning)
                }
                if unread > 0 {
                    badge("bubble.left.fill", count: unread, tint: Theme.accent)
                }
            }
            .fixedSize()
        }
        .font(Typo.subhead)
    }

    private func badge(_ symbol: String, count: Int? = nil, tint: Color) -> some View {
        HStack(spacing: 2) {
            Image(systemName: symbol).imageScale(.small)
            if let count { Text("\(count)").monospacedDigit() }
        }
        .foregroundStyle(tint)
    }

    /// Alles zum Vorlesen, auch was die Zeile kürzt oder nur als Symbol zeigt.
    private var spokenText: String {
        var parts: [String] = []
        if phase == .running { parts.append("Läuft jetzt") } else if let text = phase.text, phase != .finished { parts.append("Beginnt \(text)") }
        parts.append(job.timeText)
        parts.append(job.title)
        if let number = job.number { parts.append(number) }
        if let bauaktePhase = job.phase { parts.append(bauaktePhase.title) }
        if !activityText.isEmpty { parts.append(activityText) }
        if let placeText { parts.append(placeText) }
        if let colleagues = job.colleagues { parts.append(colleagues) }
        parts += job.warnings.map { "Hinweis: \($0)" }
        parts += conditions.filter { $0.key == .power || $0.key == .water }.map { "\($0.label): \($0.value)" }
        if unread > 0 { parts.append(unread == 1 ? "1 neue Nachricht im Chat" : "\(unread) neue Nachrichten im Chat") }
        return parts.joined(separator: ". ")
    }

    /// Platzhalter beim ersten Laden.
    static var placeholder: some View {
        HStack(alignment: .top, spacing: Space.m) {
            SkeletonBar(width: 44, height: 16)
            VStack(alignment: .leading, spacing: Space.s) {
                SkeletonBar(width: 200, height: 16)
                SkeletonBar(width: 150, height: 12)
                SkeletonBar(width: 180, height: 12)
            }
        }
        .padding(.vertical, Space.xs)
        .pulsing()
        .accessibilityHidden(true)
    }
}

/// Zeilen unter dem laufenden bzw. nächsten Einsatz, bewusst knapp: Schnellaktionen (Route, Anrufen, Chat) und
/// Hinweise der Disposition (keine Zeiterfassung, kein Abschluss des Einsatzes). Besetzung, Leistung, Ansprechpartner, Zugang und Baustellenbedingungen stehen in
/// der Bauakte (ein Tipp auf den Einsatz).
struct TodayJobDetails: View {
    let job: TodayJob
    var chatAvailable = true
    /// Neuester Tagesbericht der Baustelle mit „Noch zu tun“ (Übergabe an diesen Einsatz).
    var openTasks: DiaryEntry?
    let perform: (TodayJobAction) -> Void
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        actions.rowLink(.joined).rowInsets(EdgeInsets(top: 0, leading: 12, bottom: 12, trailing: 12))
        ForEach(job.warnings, id: \.self) { warning in
            Label(warning, systemImage: "exclamationmark.triangle.fill")
                .font(.subheadline)
                .foregroundStyle(Theme.warning)
                .lineLimit(typeSize.isAccessibilitySize ? 4 : 2)
        }
        if let entry = openTasks, let open = DiaryJournal.clean(entry.journal.openTasks) {
            Label {
                VStack(alignment: .leading, spacing: Space.xxs) {
                    Text("Noch zu tun").font(.subheadline.weight(.semibold)).foregroundStyle(Theme.warning)
                    Text(open).font(.subheadline).foregroundStyle(.primary)
                        .lineLimit(typeSize.isAccessibilitySize ? 8 : 4)
                    Text("Aus dem Tagesbericht vom \(CalendarDay.date(entry.day).map { $0.formatted(date: .numeric, time: .omitted) } ?? entry.day)")
                        .font(.caption).foregroundStyle(Theme.textSecondary)
                }
            } icon: {
                Image(systemName: "checklist").foregroundStyle(Theme.warning)
            }
            .accessibilityElement(children: .combine)
            .accessibilityIdentifier("todayOpenTasks")
        }
        if let notes = job.notes?.compactText {
            Label {
                Text(notes).foregroundStyle(Theme.textSecondary)
            } icon: {
                Image(systemName: "text.bubble").foregroundStyle(Theme.textSecondary)
            }
            .font(.subheadline)
            .lineLimit(typeSize.isAccessibilitySize ? 4 : 2)
            .accessibilityLabel("Hinweis der Disposition: \(notes)")
        }
    }

    /// Route, Anrufen und Chat als gleich große Knöpfe, Symbol über der Beschriftung; bei sehr großer Schrift untereinander. Alles
    /// Weitere steht im Menü beim langen Drücken auf den Einsatz und in der Bauakte.
    private var actions: some View {
        let columns = Array(repeating: GridItem(.flexible(), spacing: Space.s), count: typeSize.isAccessibilitySize ? 1 : 3)
        return LazyVGrid(columns: columns, spacing: Space.s) {
            Button { perform(.route) } label: { Label("Route", systemImage: "location") }
                .disabled(job.route == nil)
                .accessibilityIdentifier("todayJobRoute")
            Button { perform(.call) } label: { Label("Anrufen", systemImage: "phone") }
                .disabled(job.phone == nil)
                .accessibilityLabel(job.contactName.map { "\($0) anrufen" } ?? "Anrufen")
                .accessibilityIdentifier("todayJobCall")
            Button { perform(.chat) } label: { Label("Chat", systemImage: "bubble.left") }
                .disabled(!chatAvailable)
                .accessibilityLabel("Chat der Baustelle")
                .accessibilityIdentifier("todayJobChatButton")
        }
        .buttonStyle(ActionTileStyle())
    }
}

/// Zeile im Abschnitt „Hinweise“: Symbol in der Farbe der Dringlichkeit, Titel mit Erläuterung, rechts die Zahl.
struct TodayHintRow: View {
    let hint: TodayHint

    private var tint: Color {
        switch hint.tone {
        case .critical: Theme.danger
        case .warning: Theme.warning
        case .normal: .accentColor
        }
    }

    var body: some View {
        // Zahl immer rechts in derselben Zeile, auch in der schmalen Spalte auf dem iPad.
        HStack(spacing: Space.s) {
            Label {
                VStack(alignment: .leading, spacing: 2) {
                    Text(hint.title)
                    if let detail = hint.detail {
                        Text(detail)
                            .font(.subheadline)
                            .foregroundStyle(hint.tone == .normal ? Theme.textSecondary : tint)
                    }
                }
            } icon: {
                Image(systemName: hint.symbol).foregroundStyle(tint)
            }
            Spacer(minLength: Space.s)
            Text(hint.value).monospacedDigit().foregroundStyle(Theme.textSecondary)
        }
        .accessibilityElement(children: .combine)
    }
}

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
            let route = site?.navigationUrl.flatMap(URL.init(string:))
                ?? bauakte.flatMap(MapsLink.url(for:))
                ?? MapsLink.url(address: address)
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
                    colleagues: TodayStaffing.colleaguesText(assignment.people, me: me))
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
    /// Materialbedarf der Baustelle im Vollbild („Material anfordern“).
    case material
    /// Ankunft bzw. Abschluss mit Uhrzeit festhalten (als Eintrag im Bautagebuch).
    case arrived, finished
}

/// Alle Aktionen eines Einsatzes für Kontextmenü und das Menü „Mehr“.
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

/// Einsatz des Tages als Listenzeile wie in Kalender und Erinnerungen: links die Uhrzeit (mit „Jetzt“), rechts Bauvorhaben,
/// Tätigkeit mit Kolonne (Farbpunkt) und Adresse mit Entfernung. Der ausgeklappte Einsatz zeigt Nummer und Phase der Akte.
struct TodayJobRow: View {
    let job: TodayJob
    var phase: TodayGlance.Phase = .unknown
    var distance: String?
    /// Laufender bzw. nächster Einsatz: etwas mehr Angaben.
    var expanded = false
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        let layout = typeSize.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .leading, spacing: Space.xs))
                                                  : AnyLayout(HStackLayout(alignment: .firstTextBaseline, spacing: Space.m))
        layout {
            VStack(alignment: .leading, spacing: 2) {
                Text(job.startText ?? "ganztägig")
                    .font(.headline.monospacedDigit())
                    .foregroundStyle(phase == .finished ? Color.secondary : Color.primary)
                if let end = job.endText {
                    Text(end)
                        .font(.subheadline.monospacedDigit())
                        .foregroundStyle(.secondary)
                }
            }
            .frame(minWidth: 56, alignment: .leading)
            VStack(alignment: .leading, spacing: 3) {
                if let text = phase.text {
                    Text(phase == .running ? "Läuft jetzt" : text)
                        .font(.caption.weight(.semibold))
                        .foregroundStyle(phase == .running ? Color.accentColor : Color.secondary)
                }
                Text(job.title)
                    .font(.headline)
                    .multilineTextAlignment(.leading)
                    .fixedSize(horizontal: false, vertical: true)
                if expanded, job.number != nil || job.phase != nil {
                    HStack(spacing: Space.s) {
                        if let number = job.number {
                            Text(number).font(.subheadline.monospacedDigit()).foregroundStyle(.secondary)
                        }
                        if let phase = job.phase { BauaktePhaseBadge(phase: phase) }
                    }
                }
                HStack(alignment: .firstTextBaseline, spacing: 6) {
                    if job.crewName != nil {
                        Circle()
                            .fill(job.crewColor ?? Color.accentColor)
                            .frame(width: 8, height: 8)
                            .accessibilityHidden(true)
                    }
                    Text([job.activity, job.crewName].compactMap { $0 }.joined(separator: ", "))
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
                if let address = job.address {
                    Text([address, distance].compactMap { $0 }.joined(separator: ", "))
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                        .lineLimit(expanded ? 2 : 1)
                }
                if let colleagues = job.colleagues {
                    Label(colleagues, systemImage: "person.2")
                        .labelStyle(TightLabelStyle())
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.vertical, 2)
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
        .accessibilityHint("Öffnet die Bauakte")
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

/// Zeilen unter dem laufenden bzw. nächsten Einsatz: Schnellaktionen (Route, Anrufen, Chat, Mehr), Ankunft und Abschluss,
/// Hinweise der Disposition, Kolonne, Ansprechpartner, Kennzahlen der Baustelle, Zugang, angeheftete Notiz und Chat.
struct TodayJobDetails: View {
    let job: TodayJob
    var glance: SiteGlance?
    var extras: TodaySiteExtras?
    var distance: String?
    /// Bauakte liegt auf dem Gerät (sonst nur Öffnen, das lädt sie nach).
    var canCapture = true
    var chatAvailable = true
    /// Heute festgehaltene Ankunft und Abschluss; `nil` blendet die beiden Schaltflächen aus (z. B. ohne Bautagebuch).
    var visit: SiteVisit?
    var requestsMaterial = false
    let perform: (TodayJobAction) -> Void
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        actions
        if let visit { visitRow(visit) }
        ForEach(job.warnings, id: \.self) { warning in
            Label(warning, systemImage: "exclamationmark.triangle.fill")
                .font(.subheadline)
                .foregroundStyle(Color.orange)
                .fixedSize(horizontal: false, vertical: true)
        }
        if job.crewName != nil || !job.people.isEmpty || !job.resources.isEmpty {
            crewRow
        }
        if let facts = extras?.facts {
            detailRow(symbol: "hammer", title: "Leistung", text: facts)
        }
        if let contact = job.contactName ?? (job.phoneText == nil ? nil : "Ansprechpartner vor Ort") {
            Button { perform(.call) } label: {
                detailRow(symbol: "person.crop.circle", title: "Vor Ort", text: contact, detail: job.phoneText)
            }
            .buttonStyle(.plain)
            .disabled(job.phone == nil)
            .accessibilityHint("Ruft an")
        }
        if let glance, !glance.isEmpty {
            GlanceChips(glance: glance)
                .accessibilityIdentifier("todayJobGlance")
        }
        if let access = extras?.access {
            detailRow(symbol: "key", title: "Hinweise und Zugang", text: access, limit: 3)
        }
        // Baustellenbedingungen für die Kolonne: Zugang zum Gebäude, Wasser und Strom mit Ort, Restsand.
        ForEach(extras?.conditions ?? []) { condition in
            detailRow(symbol: condition.symbol, title: condition.label, text: condition.value, limit: 3)
                .accessibilityIdentifier("todayJobCondition-\(condition.key.rawValue)")
        }
        if let notes = job.notes?.compactText {
            detailRow(symbol: "text.bubble", title: "Hinweis der Disposition", text: notes, limit: 2)
        }
        if let note = extras?.pinned.first {
            detailRow(symbol: "pin", title: "Angeheftete Notiz", text: note, limit: 2)
        }
        if let chat = extras?.chat {
            chatRow(chat)
        }
    }

    /// Route, Anrufen, Chat und „Mehr“ als gleich breite Schaltflächen wie in Karten und Kontakte; bei sehr großer Schrift zwei je Zeile.
    private var actions: some View {
        let columns = Array(repeating: GridItem(.flexible(), spacing: Space.s), count: typeSize.isAccessibilitySize ? 2 : 4)
        return LazyVGrid(columns: columns, spacing: Space.s) {
            actionButton("Route", symbol: "arrow.triangle.turn.up.right.diamond.fill", prominent: true) { perform(.route) }
                .disabled(job.route == nil)
                .accessibilityIdentifier("todayJobRoute")
            actionButton("Anrufen", symbol: "phone.fill") { perform(.call) }
                .disabled(job.phone == nil)
                .accessibilityLabel(job.contactName.map { "\($0) anrufen" } ?? "Anrufen")
                .accessibilityIdentifier("todayJobCall")
            actionButton("Chat", symbol: "bubble.left.and.bubble.right.fill") { perform(.chat) }
                .disabled(!chatAvailable)
                .accessibilityLabel("Chat der Baustelle")
                .accessibilityIdentifier("todayJobChatButton")
            Menu {
                TodayJobMenu(job: job, canCapture: canCapture, chatAvailable: chatAvailable, requestsMaterial: requestsMaterial, perform: perform)
            } label: {
                actionLabel("Mehr", symbol: "ellipsis")
            }
            .menuStyle(.button)
            .buttonStyle(.bordered)
            .accessibilityLabel("Weitere Aktionen")
            .accessibilityIdentifier("todayJobMore")
        }
        .padding(.vertical, 2)
    }

    @ViewBuilder
    private func actionButton(_ title: String, symbol: String, prominent: Bool = false, action: @escaping () -> Void) -> some View {
        if prominent {
            Button(action: action) { actionLabel(title, symbol: symbol) }
                .buttonStyle(.borderedProminent)
        } else {
            Button(action: action) { actionLabel(title, symbol: symbol) }
                .buttonStyle(.bordered)
        }
    }

    private func actionLabel(_ title: String, symbol: String) -> some View {
        VStack(spacing: 4) {
            Image(systemName: symbol)
                .font(.body.weight(.semibold))
            Text(title)
                .font(.caption.weight(.medium))
                .lineLimit(1)
                .minimumScaleFactor(0.8)
        }
        .frame(maxWidth: .infinity, minHeight: 44)
    }

    /// „Angekommen“ und „Fertig“ mit Uhrzeit; nach dem Festhalten mit Haken und Uhrzeit.
    private func visitRow(_ visit: SiteVisit) -> some View {
        HStack(spacing: Space.s) {
            Button { perform(.arrived) } label: {
                Label(visit.arrivedAt.map { "Angekommen \(SiteVisitLog.clock($0))" } ?? "Angekommen",
                      systemImage: visit.arrivedAt == nil ? "mappin.and.ellipse" : "checkmark.circle.fill")
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
                    .frame(maxWidth: .infinity, minHeight: 32)
            }
            .accessibilityIdentifier("todayJobArrived")
            Button { perform(.finished) } label: {
                Label(visit.finishedAt.map { "Fertig \(SiteVisitLog.clock($0))" } ?? "Fertig",
                      systemImage: visit.finishedAt == nil ? "flag.checkered" : "checkmark.circle.fill")
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
                    .frame(maxWidth: .infinity, minHeight: 32)
            }
            .accessibilityIdentifier("todayJobFinished")
        }
        .buttonStyle(.bordered)
        .font(.subheadline.weight(.medium))
        .padding(.vertical, 2)
    }

    private var crewRow: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
            Image(systemName: "person.3")
                .foregroundStyle(.secondary)
                .frame(width: 26)
                .accessibilityHidden(true)
            // Tagesbesetzung zuerst (wer heute mit im Einsatz ist), Kolonne bzw. Fahrzeugteam als Nebeninfo.
            VStack(alignment: .leading, spacing: 2) {
                Text("Im Einsatz").font(.subheadline.weight(.semibold))
                Text(job.people.isEmpty ? "Niemand eingeteilt" : job.people.joined(separator: ", "))
                    .font(.subheadline)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                if let crew = job.crewName {
                    Text(crew)
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                }
                if !job.resources.isEmpty {
                    Label(job.resources.joined(separator: ", "), systemImage: "truck.box")
                        .labelStyle(TightLabelStyle())
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
        }
        .accessibilityElement(children: .combine)
    }

    /// Letzte Nachricht im Chat der Baustelle; Tipp öffnet die Unterhaltung im Reiter „Chat“.
    private func chatRow(_ chat: ChatConversation) -> some View {
        Button { perform(.chat) } label: {
            HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                Image(systemName: chat.unreadCount > 0 ? "bubble.left.fill" : "bubble.left")
                    .foregroundStyle(chat.unreadCount > 0 ? Color.accentColor : Color.secondary)
                    .frame(width: 26)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    HStack(spacing: Space.xs) {
                        Text(chat.unreadCount > 0 ? "Chat, \(chat.unreadCount) neu" : "Chat der Baustelle")
                            .font(.footnote.weight(.semibold))
                            .foregroundStyle(chat.unreadCount > 0 ? Color.accentColor : Color.secondary)
                        if let at = chat.lastMessageAt {
                            Text(at.shortStamp).font(.footnote).foregroundStyle(.secondary)
                        }
                    }
                    Text([chat.lastMessageSender.map { "\($0):" }, chat.lastMessageText].compactMap { $0 }.joined(separator: " "))
                        .font(.subheadline)
                        .lineLimit(2)
                        .multilineTextAlignment(.leading)
                        .fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 0)
                Chevron()
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityElement(children: .combine)
        .accessibilityHint("Öffnet den Chat der Baustelle")
        .accessibilityIdentifier("todayJobLastMessage")
    }

    private func detailRow(symbol: String, title: String, text: String, detail: String? = nil, limit: Int? = nil) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
            Image(systemName: symbol)
                .foregroundStyle(.secondary)
                .frame(width: 26)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(.footnote)
                    .foregroundStyle(.secondary)
                Text(text)
                    .font(.subheadline)
                    .lineLimit(limit)
                    .fixedSize(horizontal: false, vertical: true)
                if let detail {
                    Text(detail)
                        .font(.subheadline.monospacedDigit())
                        .foregroundStyle(Color.accentColor)
                }
            }
            Spacer(minLength: 0)
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
    }
}

/// Zeile im Abschnitt „Hinweise“: Symbol in der Farbe der Dringlichkeit, Titel mit Erläuterung, rechts die Zahl.
struct TodayHintRow: View {
    let hint: TodayHint

    private var tint: Color {
        switch hint.tone {
        case .critical: .red
        case .warning: .orange
        case .normal: .accentColor
        }
    }

    var body: some View {
        LabeledContent {
            Text(hint.value).monospacedDigit()
        } label: {
            Label {
                VStack(alignment: .leading, spacing: 2) {
                    Text(hint.title)
                    if let detail = hint.detail {
                        Text(detail)
                            .font(.subheadline)
                            .foregroundStyle(hint.tone == .normal ? Color.secondary : tint)
                    }
                }
            } icon: {
                Image(systemName: hint.symbol).foregroundStyle(tint)
            }
        }
        .accessibilityElement(children: .combine)
    }
}

/// Kennzahlen der Baustelle als kleine Kapseln: offene Mängel (rot), Aufgaben, Belegreife, Wetter laut Tagebuch.
private struct GlanceChips: View {
    let glance: SiteGlance

    var body: some View {
        ChipFlow(spacing: 6) {
            if let defects = glance.defectsText {
                chip(defects, symbol: "exclamationmark.triangle.fill", foreground: .red)
            }
            if let tasks = glance.tasksText {
                chip(tasks, symbol: "checklist", foreground: .secondary)
            }
            if let readiness = glance.readiness {
                switch readiness {
                case .ready:
                    chip(readiness.text, symbol: "checkmark.seal.fill", foreground: .green)
                case .notReady:
                    chip(readiness.text, symbol: "hourglass", foreground: .orange)
                case .rooms, .laid:
                    chip(readiness.text, symbol: readiness.isReady ? "checkmark.seal" : "square.split.2x2",
                         foreground: readiness.isReady ? .green : .secondary)
                }
            }
            if let weather = glance.weatherText {
                chip(weather, symbol: glance.weather?.symbol ?? "thermometer.medium", foreground: .secondary)
            }
        }
        .padding(.vertical, 2)
        .accessibilityElement(children: .combine)
    }

    private func chip(_ text: String, symbol: String, foreground: Color) -> some View {
        HStack(spacing: 5) {
            Image(systemName: symbol).imageScale(.small).accessibilityHidden(true)
            Text(text).lineLimit(2).fixedSize(horizontal: false, vertical: true)
        }
        .font(.footnote.weight(.medium))
        .foregroundStyle(foreground)
        .padding(.horizontal, 9)
        .padding(.vertical, 3)
        .frame(minHeight: 26)
        .background(foreground.opacity(0.12), in: Capsule())
    }
}

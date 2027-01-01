import EstrichCore
import SwiftUI
import UIKit

/// Postfach wie die Mitteilungszentrale bzw. Mail: Filter (Alle, Ungelesen, je Art), Suche, Abschnitte nach Zeit
/// (Heute, Gestern, Diese Woche, Älter) oder nach Art, kompakte Zeilen mit Symbol in der Farbe der Art, zwei Zeilen
/// Text, Zeit und Ungelesen-Punkt. Tippen öffnet das Ziel (Bauakte, Chat, Meldung, Planung, Aufgaben) bzw. – ohne Ziel in
/// der App – die Einzelansicht. Wischen: gelesen/ungelesen, löschen. Mitteilungseinstellungen über das Menü und unten.
struct NotificationInboxView: View {
    @Environment(AppModel.self) private var model
    @Environment(\.openURL) private var openURL
    @Environment(\.shotScene) private var shotScene
    @State private var push = PushCenter.shared
    @State private var items: [InboxNotification] = []
    @State private var loaded = false
    @State private var offline = false
    @State private var hasMore = false
    @State private var loadingMore = false
    @State private var filter = NotificationFilter()
    @State private var grouping = NotificationGrouping(rawValue: UserDefaults.standard.string(forKey: Self.groupingKey) ?? "") ?? .time
    @State private var target: NotificationRoute?
    @State private var detail: UUID?
    @State private var showsPreferences = false
    @State private var toast: BannerMessage?
    @State private var width: CGFloat = 0

    private static let groupingKey = "inboxGrouping"
    private static let pageSize = 100

    private var unreadTotal: Int { max(push.unreadCount, items.filter { !$0.isRead }.count) }
    private var visible: [InboxNotification] { NotificationFeed.filter(items, filter) }
    private var sections: [NotificationSection] { NotificationFeed.sections(visible, grouping: grouping) }
    /// Breite Fenster (iPad): Liste mittig in lesbarer Breite statt über die ganze Fläche.
    private var sideMargin: CGFloat { max(0, (width - 860) / 2) }

    var body: some View {
        List {
            if showsPushStatus {
                Section { pushStatus }
                    .freeCardRow()
            }
            if loaded, !items.isEmpty {
                Section {
                    SegmentPicker("Anzeige", selection: $filter.unreadOnly) {
                        Text("Alle").tag(false)
                        Text(unreadTotal > 0 ? "Ungelesen \(unreadTotal)" : "Ungelesen").tag(true)
                    }
                    .accessibilityIdentifier("filterUnread")
                    if let kind = filter.kind {
                        ListFilterCaption(text: kind.title) { filter.kind = nil }
                    }
                }
                .freeCardRow()
            }
            if loaded, visible.isEmpty {
                Section { emptyState }
            }
            ForEach(sections) { section in
                Section {
                    ForEach(section.items) { item in row(item) }
                } header: {
                    sectionHeader(section)
                }
            }
            if hasMore, !visible.isEmpty {
                Section {
                    Button { Task { await loadMore() } } label: {
                        HStack {
                            Label("Ältere laden", systemImage: "clock.arrow.circlepath")
                            Spacer()
                            if loadingMore { ProgressView() }
                        }
                    }
                    .disabled(loadingMore)
                }
            }
            if loaded {
                Section {
                    Button { showsPreferences = true } label: {
                        HStack(spacing: Space.m) {
                            IconBadge(symbol: "slider.horizontal.3", size: 36)
                            Text("Mitteilungseinstellungen").font(Typo.subheadStrong).foregroundStyle(Theme.textPrimary)
                            Spacer(minLength: Space.s)
                            Chevron()
                        }
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                } footer: {
                    Text("Welche Ereignisse ins Postfach kommen und welche zusätzlich als Pushnachricht.")
                }
            }
        }
        .listStyle(.insetGrouped)
        // Nur auf breiten Fenstern eigene Ränder; sonst die üblichen der gruppierten Liste.
        .contentMargins(.horizontal, sideMargin > 0 ? sideMargin : nil, for: .scrollContent)
        .listSectionSpacing(.compact)
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
        .overlay { if !loaded { ListSkeleton() } }
        .animation(.snappy, value: filter)
        .animation(.snappy, value: grouping)
        .listSearch(text: $filter.query, prompt: "Mitteilungen durchsuchen")
        .pageTitle("Mitteilungen")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            if unreadTotal > 0 {
                ToolbarItem(placement: .primaryAction) {
                    // Als Symbol, damit der Titel in der Leiste nicht abgeschnitten wird.
                    Button { Task { await markAllRead() } } label: {
                        Label("Alle als gelesen markieren", systemImage: "checkmark.circle")
                    }
                    .accessibilityIdentifier("markAllRead")
                }
            }
            ToolbarItem(placement: .primaryAction) { optionsMenu }
        }
        .navigationDestination(item: $target) { route in NotificationTargetView(route: route) }
        .navigationDestination(item: $detail) { id in
            if let item = items.first(where: { $0.id == id }) {
                NotificationDetailView(item: item, webURL: webURL(for: item),
                                       open: { route in detail = nil; Task { try? await Task.sleep(for: .milliseconds(350)); target = route } },
                                       toggleRead: { Task { await setRead(item, read: !item.isRead) } },
                                       delete: { detail = nil; Task { await delete(item) } })
            }
        }
        .navigationDestination(isPresented: $showsPreferences) { NotificationPreferencesView() }
        .task { push.refreshPermission() }
        .task(id: model.active?.sync?.revision) { await load() }
        .refreshable { await load() }
        .onChange(of: grouping) { _, new in
            if shotScene == nil { UserDefaults.standard.set(new.rawValue, forKey: Self.groupingKey) }
        }
        .toast($toast)
    }

    // MARK: Teile

    private var optionsMenu: some View {
        Menu {
            Menu("Art", systemImage: "line.3.horizontal.decrease.circle") {
                Picker("Art", selection: $filter.kind) {
                    Text("Alle Arten").tag(NotificationKind?.none)
                    ForEach(NotificationFeed.kinds(in: items)) { kind in
                        Label(kind.title, systemImage: kind.symbol).tag(NotificationKind?.some(kind))
                    }
                }
            }
            Picker("Gruppieren", selection: $grouping) {
                ForEach(NotificationGrouping.allCases) { option in
                    Label(option.title, systemImage: option == .time ? "clock" : "square.grid.2x2").tag(option)
                }
            }
            Section {
                Button { Task { await markAllRead() } } label: { Label("Alle als gelesen markieren", systemImage: "checkmark.circle") }
                    .disabled(unreadTotal == 0)
                if filter.isActive {
                    Button { filter = NotificationFilter() } label: { Label("Filter zurücksetzen", systemImage: "line.3.horizontal.decrease.circle") }
                }
            }
            Section {
                Button { showsPreferences = true } label: { Label("Mitteilungseinstellungen", systemImage: "slider.horizontal.3") }
                    .accessibilityIdentifier("notificationPreferences")
                if model.isDemo, push.permission == .allowed {
                    Button { sendDemo() } label: { Label("Beispiel-Pushnachricht senden", systemImage: "bell.badge") }
                }
            }
        } label: {
            Label { Text("Optionen") } icon: { Image.moreVertical }
        }
        .accessibilityIdentifier("inboxOptions")
    }

    private func sectionHeader(_ section: NotificationSection) -> some View {
        HStack(spacing: Space.s) {
            if let symbol = section.symbol {
                Image(systemName: symbol).imageScale(.small).accessibilityHidden(true)
            }
            Text(section.title)
            Spacer()
            if section.unreadCount > 0 {
                Text("\(section.unreadCount) neu")
                    .font(Typo.metaStrong)
                    .foregroundStyle(Theme.accent)
                    .textCase(nil)
            }
        }
        .accessibilityElement(children: .combine)
    }

    private func row(_ item: InboxNotification) -> some View {
        Button { open(item) } label: { NotificationRow(item: item) }
            .buttonStyle(.plain)
            .accessibilityIdentifier("notification-\(item.id.uuidString.lowercased())")
            .accessibilityHint(item.hasTarget ? "Öffnet das Objekt" : "Zeigt die Benachrichtigung")
            .swipeActions(edge: .leading, allowsFullSwipe: true) {
                Button { Task { await setRead(item, read: !item.isRead) } } label: {
                    Label(item.isRead ? "Ungelesen" : "Gelesen", systemImage: item.isRead ? "envelope.badge" : "envelope.open")
                }
                .tint(Theme.accentFill)
            }
            .swipeActions(edge: .trailing, allowsFullSwipe: true) {
                Button(role: .destructive) { Task { await delete(item) } } label: { Label("Löschen", systemImage: "trash") }
            }
            .contextMenu {
                if item.hasTarget, let route = item.route {
                    Button { Task { await setRead(item, read: true) }; target = route } label: { Label("Öffnen", systemImage: "arrow.up.forward.app") }
                }
                Button { detail = item.id } label: { Label("Details", systemImage: "text.alignleft") }
                Button { Task { await setRead(item, read: !item.isRead) } } label: {
                    Label(item.isRead ? "Als ungelesen markieren" : "Als gelesen markieren", systemImage: item.isRead ? "envelope.badge" : "envelope.open")
                }
                if filter.kind != item.kind {
                    Button { filter.kind = item.kind } label: { Label("Nur „\(item.kind.title)“ zeigen", systemImage: item.kind.symbol) }
                }
                Divider()
                Button(role: .destructive) { Task { await delete(item) } } label: { Label("Löschen", systemImage: "trash") }
            }
    }

    @ViewBuilder
    private var emptyState: some View {
        let text = offline && items.isEmpty
            ? (title: "Ohne Verbindung", message: "Das Postfach wird geladen, sobald wieder Verbindung besteht.")
            : NotificationFeed.emptyMessage(filter)
        if filter.isActive {
            EmptyStateView(symbol: filter.unreadOnly ? "checkmark.circle" : "magnifyingglass", title: text.title, message: text.message,
                           actionTitle: "Filter zurücksetzen", actionSymbol: "line.3.horizontal.decrease.circle") { filter = NotificationFilter() }
        } else {
            EmptyStateView(symbol: offline ? "wifi.slash" : "bell", title: text.title, message: text.message)
        }
    }

    /// Push-Zustand nur, wenn etwas zu tun ist (nicht erlaubt, nicht gefragt, Fehler) – sonst bleibt das Postfach ruhig.
    private var showsPushStatus: Bool {
        switch push.permission {
        case .allowed: push.registrationError != nil && !model.isDemo
        case .denied, .notDetermined: true
        case .unknown: false
        }
    }

    @ViewBuilder
    private var pushStatus: some View {
        switch push.permission {
        case .allowed:
            if let error = push.registrationError {
                NoticeLine(tone: .warning, text: "Pushnachrichten aktiv, Registrierung bei Apple fehlgeschlagen: \(error)", symbol: "bell.badge")
            }
        case .denied:
            NoticeLine(tone: .neutral, text: "Pushnachrichten deaktiviert. Benachrichtigungen nur im Postfach.",
                       symbol: "bell.slash", actionTitle: "Einstellungen") {
                if let url = URL(string: UIApplication.openNotificationSettingsURLString) { openURL(url) }
            }
        case .notDetermined:
            // Knapp in einer Zeile, damit die Benachrichtigungen selbst oben bleiben.
            NoticeLine(tone: .info, text: "Pushnachrichten für Planfreigaben und Nachrichten aus dem Büro", symbol: "bell.badge",
                       actionTitle: "Aktivieren") { push.requestPermission() }
        case .unknown:
            EmptyView()
        }
    }

    // MARK: Aktionen

    private func webURL(for item: InboxNotification) -> URL? {
        guard !model.isDemo, let path = item.webPath, let base = model.server?.address.baseURL else { return nil }
        return URL(string: path, relativeTo: base)?.absoluteURL
    }

    private func sendDemo() {
        push.scheduleDemoNotification()
        toast = .info("Beispiel kommt in wenigen Sekunden")
    }

    private func load() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            let inbox = try await client.notifications(limit: Self.pageSize)
            items = inbox.items.sorted { $0.createdAt > $1.createdAt }
            hasMore = inbox.items.count >= Self.pageSize
            push.setUnread(inbox: inbox)
            offline = false
        } catch {
            offline = error == .offline
            if !offline, error.status != 404 { toast = .error(error.serverMessage ?? error.message) }
        }
        if !loaded { applyShotScene() }
        loaded = true
    }

    private func loadMore() async {
        guard let client = model.active?.client, let oldest = items.last?.createdAt else { return }
        loadingMore = true
        defer { loadingMore = false }
        do throws(APIError) {
            let page = try await client.notifications(limit: Self.pageSize, before: oldest)
            let known = Set(items.map(\.id))
            items += page.items.filter { !known.contains($0.id) }.sorted { $0.createdAt > $1.createdAt }
            hasMore = page.items.count >= Self.pageSize
        } catch {
            toast = .error(error.serverMessage ?? error.message)
        }
    }

    private func open(_ item: InboxNotification) {
        Task { await setRead(item, read: true) }
        if item.hasTarget, let route = item.route {
            target = route
        } else {
            detail = item.id
        }
    }

    private func setRead(_ item: InboxNotification, read: Bool) async {
        guard let index = items.firstIndex(where: { $0.id == item.id }), items[index].isRead != read else { return }
        items[index].readAt = read ? .now : nil
        push.setUnread(max(0, push.unreadCount + (read ? -1 : 1)))
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            if read { try await client.markNotificationRead(item.id) } else { try await client.markNotificationUnread(item.id) }
        } catch {
            if error != .offline { toast = .error(error.serverMessage ?? error.message) }
        }
    }

    private func delete(_ item: InboxNotification) async {
        guard let index = items.firstIndex(where: { $0.id == item.id }) else { return }
        let removed = items.remove(at: index)
        if !removed.isRead { push.setUnread(max(0, push.unreadCount - 1)) }
        do throws(APIError) {
            try await model.active?.client.deleteNotification(item.id)
        } catch {
            // Nicht gelöscht (z. B. offline): wieder einsortieren.
            if error.status != 404 {
                items.insert(removed, at: min(index, items.count))
                if !removed.isRead { push.setUnread(push.unreadCount + 1) }
                toast = .error(error == .offline ? "Nicht gelöscht, keine Verbindung" : (error.serverMessage ?? error.message))
            }
        }
    }

    private func markAllRead() async {
        for index in items.indices where items[index].readAt == nil { items[index].readAt = .now }
        push.setUnread(0)
        try? await model.active?.client.markAllNotificationsRead()
    }

    /// Screenshot-Modus: Filter, Gruppierung oder Einzelansicht zeigen.
    private func applyShotScene() {
        switch shotScene {
        case "postfach-ungelesen": filter.unreadOnly = true
        case "postfach-art": grouping = .kind
        case "postfach-suche": filter.query = "Praxis"
        case "postfach-detail": detail = items.first { !$0.hasTarget && $0.body != nil }?.id
        case let scene? where scene.hasPrefix("postfach"): grouping = .time
        default: break
        }
    }
}

/// Filter-Chip im Postfach: Symbol, Name und – falls vorhanden – Zahl der ungelesenen.
extension NotificationKind {
    /// Farbton der Kachel in der Liste.
    var tone: Tone { Tone.of(symbol: symbol) }

    /// Farbe der Art (Symbol in der Zeile, Chip) – Systemfarben, hell und dunkel passend.
    var tint: Color {
        switch self {
        case .planning: Theme.accent
        case .bauakte: Color(uiColor: .systemTeal)
        case .work: Color(uiColor: .systemOrange)
        case .chat: Color(uiColor: .systemGreen)
        case .ticket: Color(uiColor: .systemPurple)
        case .office: Color(uiColor: .systemIndigo)
        case .personal: Color(uiColor: .systemPink)
        case .system: Color(uiColor: .systemGray)
        }
    }
}

/// Eintrag im Postfach (wie Mail): Ungelesen-Punkt, Symbol in der Farbe der Art, Titel (fett, solange ungelesen),
/// Zeit, zwei Zeilen Text, darunter Art bzw. Absender und „Dringend“.
struct NotificationRow: View {
    let item: InboxNotification
    @Environment(\.dynamicTypeSize) private var typeSize

    var body: some View {
        HStack(spacing: Space.m) {
            IconBadge(symbol: NotificationKind.symbol(for: item.category), tone: item.isUrgent ? .coral : item.kind.tone, size: 36)
            VStack(alignment: .leading, spacing: 3) {
                Text(item.title)
                    .font(Typo.subheadStrong)
                    .foregroundStyle(Theme.textPrimary)
                    .lineLimit(typeSize.isAccessibilitySize ? 4 : 2)
                if let body = item.body, !body.isEmpty {
                    Text(body).lineLimit(typeSize.isAccessibilitySize ? 4 : 2)
                }
                Text([NotificationFeed.timeText(item.createdAt), item.senderName].compactMap { $0 }.joined(separator: ", "))
            }
            .font(Typo.meta)
            .foregroundStyle(Theme.textSecondary)
            .frame(maxWidth: .infinity, alignment: .leading)
            if item.isUrgent { Chip(text: "Dringend", tone: .danger) }
            if !item.isRead { StatusDot(color: Theme.accent, size: 8) }
        }
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
        .accessibilityValue([item.isRead ? nil : "ungelesen", item.isUrgent ? "dringend" : nil].compactMap { $0 }.joined(separator: ", "))
    }
}

/// Einzelansicht: ganzer Text, Art, Absender, Zeitpunkt; Öffnen, im Browser öffnen, gelesen/ungelesen, löschen.
struct NotificationDetailView: View {
    let item: InboxNotification
    let webURL: URL?
    let open: (NotificationRoute) -> Void
    let toggleRead: () -> Void
    let delete: () -> Void
    @Environment(\.openURL) private var openURL
    @State private var confirmDelete = false

    var body: some View {
        List {
            Section {
                VStack(alignment: .leading, spacing: Space.m) {
                    HStack(spacing: Space.m) {
                        IconBadge(symbol: NotificationKind.symbol(for: item.category), tint: item.kind.tint,
                                  background: item.kind.tint.opacity(0.14), size: 44)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(item.kind.title).font(Typo.subheadStrong).foregroundStyle(item.kind.tint)
                            Text(NotificationFeed.fullTimeText(item.createdAt)).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                        }
                    }
                    Text(item.title)
                        .font(Typo.title)
                        .foregroundStyle(Theme.textPrimary)
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityAddTraits(.isHeader)
                    if let body = item.body, !body.isEmpty {
                        Text(body)
                            .font(Typo.body)
                            .foregroundStyle(Theme.textPrimary)
                            .textSelection(.enabled)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    HStack(spacing: Space.s) {
                        if let sender = item.senderName { Chip(text: sender, symbol: "person.fill") }
                        if item.isUrgent { Chip(text: "Dringend", symbol: "exclamationmark", tone: .warning) }
                        Chip(text: item.isRead ? "Gelesen" : "Ungelesen", symbol: item.isRead ? "envelope.open" : "envelope.badge",
                             tone: item.isRead ? .neutral : .accent)
                    }
                }
                .padding(.vertical, Space.xs)
            }
            Section {
                if item.hasTarget, let route = item.route {
                    Button { open(route) } label: { Label(Self.openTitle(route), systemImage: "arrow.up.forward.app") }
                }
                if let webURL {
                    Button { openURL(webURL) } label: { Label("Im Browser öffnen", systemImage: "safari") }
                }
                Button(action: toggleRead) {
                    Label(item.isRead ? "Als ungelesen markieren" : "Als gelesen markieren", systemImage: item.isRead ? "envelope.badge" : "envelope.open")
                }
                Button(role: .destructive) { confirmDelete = true } label: { Label("Löschen", systemImage: "trash") }
            } footer: {
                if !item.hasTarget, webURL == nil {
                    Text("Zu dieser Benachrichtigung gibt es in der App keine eigene Seite.")
                }
            }
        }
        .listStyle(.insetGrouped)
        .pageTitle(item.kind.title)
        .navigationBarTitleDisplayMode(.inline)
        .confirmationDialog("Benachrichtigung löschen?", isPresented: $confirmDelete, titleVisibility: .visible) {
            Button("Löschen", role: .destructive, action: delete)
        }
        .accessibilityIdentifier("notificationDetail")
    }

    static func openTitle(_ route: NotificationRoute) -> String {
        switch route {
        case .bauakte: "Bauakte öffnen"
        case .ticket: "Meldung öffnen"
        case .inquiry: "Anfrage öffnen"
        case .planning: "Planung öffnen"
        case .tasks: "Aufgaben öffnen"
        case .workItem(_, bauakteId: .some(_)): "Aufgabe öffnen"
        case .workItem(_, bauakteId: nil): "Aufgaben öffnen"
        case .approval: "Dokumente öffnen"
        case .absences(_, approvals: true): "Anträge öffnen"
        case .absences: "Abwesenheiten öffnen"
        case .chat: "Chat öffnen"
        case .calendar(eventId: .some(_), _): "Termin öffnen"
        case .calendar(eventId: nil, _): "Kalender öffnen"
        case .inbox: "Postfach öffnen"
        }
    }
}

/// Ziel einer Benachrichtigung: Bauakte, Meldung, Planung des Tages, Aufgaben, Termin im Kalender oder Postfach.
struct NotificationTargetView: View {
    let route: NotificationRoute

    var body: some View {
        switch route {
        case let .bauakte(id): BauakteDetailView(bauakteId: id)
        case let .ticket(id): TicketDetailView(ticketId: id)
        case let .inquiry(id): InquiryDetailView(inquiryId: id)
        case let .planning(day): DispatchView(initialDay: Self.date(day))
        case .tasks: MyTasksView()
        case let .workItem(_, bauakteId?): BauakteDetailView(bauakteId: bauakteId, initialArea: .work)
        case .workItem(_, bauakteId: nil): MyTasksView()
        case let .approval(bauakteId): BauakteDetailView(bauakteId: bauakteId, initialArea: .media)
        case let .absences(request, approvals): AbsenceOverviewView(focusRequestId: request, opensApprovals: approvals)
        case let .chat(id?): ChatConversationView(conversationId: id)
        case .chat(nil): ChatListView()
        case let .calendar(eventId, day): CalendarView(openEventId: eventId, openDay: day.flatMap { CalendarDay.date($0) })
        case .inbox: NotificationInboxView()
        }
    }

    static func date(_ text: String?) -> Date {
        let today = Calendar.current.startOfDay(for: .now)
        switch text?.lowercased() {
        case nil, "heute": return today
        case "morgen": return Calendar.current.date(byAdding: .day, value: 1, to: today) ?? today
        case let value?: return CalendarDay.date(value) ?? today
        }
    }
}

/// Glocke mit Zahl der ungelesenen Benachrichtigungen (Werkzeugleiste der Heute-Seite).
///
/// Der Zähler sitzt innerhalb der Schaltfläche (oben rechts an der Glocke), damit ihn die Werkzeugleiste nicht
/// abschneidet: rund bei einer Ziffer, Kapsel bei „9+“, mit Rand in Hintergrundfarbe für Kontrast hell
/// und dunkel. Gleiche Zahl wie am App-Symbol (`PushCenter.setUnread`).
struct NotificationBell: View {
    let count: Int
    let action: () -> Void

    /// Zähler im runden Knopf: ab zehn „9+“, längere Zahlen zögen den Knopf in die Breite. Die genaue Zahl nennen die Liste
    /// und die Ansage.
    private var badge: String? { count > 9 ? "9+" : UnreadBadge.text(count) }

    var body: some View {
        Button(action: action) {
            if #available(iOS 26, *) {
                Image(systemName: "bell")
            } else {
                olderBell
            }
        }
        // Ab iOS 26 setzt die Leiste den Zähler außen an den Knopf.
        .badge(toolbarBadge)
        .accessibilityLabel(count > 0 ? UnreadBadge.accessibilityLabel(count) : "Benachrichtigungen")
        .accessibilityHint("Öffnet das Postfach")
        .accessibilityIdentifier("notificationBell")
    }

    private var toolbarBadge: Text? {
        guard #available(iOS 26, *), let badge else { return nil }
        return Text(badge)
    }

    /// Alles innerhalb von 22 pt Höhe: Die Werkzeugleiste beschneidet höhere Inhalte.
    private var olderBell: some View {
        ZStack(alignment: .topTrailing) {
            Image(systemName: "bell")
                .font(.system(size: 16, weight: .medium))
                .foregroundStyle(.white)
                .frame(width: 20, height: 20)
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: count > 0 ? .bottomLeading : .center)
            if let badge { CountBadge(text: badge) }
        }
        .frame(width: count > 0 ? BarSymbol.maxWidth : 22, height: 22)
        .contentShape(Rectangle())
    }
}

/// Runder Zähler (Glocke, Listen): weiße Ziffern auf kräftigem Rot, Rand in Hintergrundfarbe, feste Größe auch bei
/// großer Schrift (die Zahl steht zusätzlich im Bedienungshilfen-Label).
struct CountBadge: View {
    let text: String

    var body: some View {
        Text(text)
            .font(.system(size: 9.5, weight: .bold, design: .rounded).monospacedDigit())
            .foregroundStyle(.white)
            .lineLimit(1)
            .fixedSize()
            .padding(.horizontal, text.count > 1 ? 3.5 : 0)
            .frame(minWidth: 15, minHeight: 15)
            .background(Capsule().fill(Theme.badge))
            .overlay(Capsule().strokeBorder(Color(uiColor: .systemBackground), lineWidth: 1.2).padding(-1.2))
            .accessibilityHidden(true)
            .transition(.scale.combined(with: .opacity))
    }
}

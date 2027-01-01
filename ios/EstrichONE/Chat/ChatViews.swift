import EstrichCore
import SwiftUI
import UIKit

/// Chat des Betriebs (Modul „Chat“) – vertraut wie ein Messenger, ruhig wie die übrige App: Unterhaltungen mit Bild,
/// letzter Nachricht, Entwurf, Stummschaltung und Erwähnungen; Suche über alle Chats; neue Einzelchats und Gruppen.
/// Der Verlauf kommt direkt vom Server und bleibt nur im Arbeitsspeicher.
struct ChatListView: View {
    /// Unterhaltung für die rechte Spalte des iPads.
    struct Target: Hashable {
        let id: UUID
        var title: String?
        var kind: ChatKind?
        var message: UUID?
    }

    /// iPad: gewählte Unterhaltung steht rechts neben der Liste statt als nächste Seite.
    var target: Binding<Target?>?
    /// Startseite des Reiters „Chat“ (großer Titel, öffnet Unterhaltungen aus „Heute“ und Mitteilungen).
    var isTab = false

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @State private var conversations: [ChatConversation] = []
    @State private var drafts: [UUID: String] = [:]
    @State private var loaded = false
    @State private var failure: String?
    @State private var open: ChatConversation?
    @State private var startsChat = false
    @State private var search = ""
    @State private var hits: [ChatSearchHit] = []
    @State private var searching = false
    @State private var showsPrivacy = false
    @State private var startsTeamsChat = false
    @State private var openHit: ChatSearchHit?
    /// Aus „Heute“ oder einer Mitteilung angefordert.
    @State private var openById: UUID?
    @State private var navigation = ChatNavigation.shared
    @State private var handledRequest = 0

    private var chat: ChatCenter? { model.active?.chat }
    private var status: ChatStatus? { model.active?.sync?.chat }
    /// Modus „Microsoft Teams“: Chat-Archiv (nur lesen).
    private var archive: Bool { status?.readOnly == true }
    private var teams: TeamsStatus? { model.active?.sync?.teams }

    var body: some View {
        conversationList
        // Bild, Name, letzte Nachricht, rechts Zeit und Zähler.
        .listStyle(.insetGrouped)
        .contentMargins(.top, Space.xs, for: .scrollContent)
        .overlay { if !loaded { ListSkeleton() } }
        // Vor dem Seitentitel: Das Feld steht unter der blauen Kopfzeile, nicht zwischen ihr und ihrer Kante.
        .listSearch(text: $search, prompt: "In allen Chats suchen")
        .pageTitle(archive ? "Chat-Archiv" : "Chat")
        .navigationBarTitleDisplayMode(.inline)
        .task(id: search) { await runSearch() }
        .navigationDestination(item: target == nil ? $open : .constant(nil)) { conversation in
            ChatConversationView(conversationId: conversation.id, title: conversation.title, kind: conversation.chatKind)
        }
        .navigationDestination(item: target == nil ? $openHit : .constant(nil)) { hit in
            ChatConversationView(conversationId: hit.conversationId, title: hit.conversationTitle, focusMessage: hit.message.id)
        }
        .navigationDestination(item: target == nil ? $openById : .constant(nil)) { id in
            ChatConversationView(conversationId: id)
        }
        .onChange(of: open) { _, new in
            guard let target, let new else { return }
            target.wrappedValue = Target(id: new.id, title: new.title, kind: new.chatKind)
            open = nil
        }
        .onChange(of: openHit) { _, new in
            guard let target, let new else { return }
            target.wrappedValue = Target(id: new.conversationId, title: new.conversationTitle, message: new.message.id)
            openHit = nil
        }
        .onChange(of: openById) { _, new in
            guard let target, let new else { return }
            target.wrappedValue = Target(id: new)
            openById = nil
        }
        .task(id: isTab ? navigation.request : 0) {
            guard isTab, navigation.request > handledRequest else { return }
            handledRequest = navigation.request
            let requested = navigation.pendingConversation
            navigation.pendingConversation = nil
            open = nil
            openHit = nil
            openById = nil
            guard let requested else { return }
            // Erst nach dem Zurücksetzen öffnen, damit die Navigation sicher wechselt.
            try? await Task.sleep(for: .milliseconds(250))
            openById = requested
        }
        .toolbar {
            if let teams, teams.available {
                ToolbarItem(placement: .primaryAction) {
                    OpenInTeamsButton(targets: teams.homeTargets, inBar: true)
                }
            }
            if !archive {
                ToolbarItem(placement: .primaryAction) {
                    Button("Neuer Chat", systemImage: "square.and.pencil") { startsChat = true }
                        .accessibilityIdentifier("newChatButton")
                }
            } else if teams?.canStartChats == true {
                // Modus „Microsoft Teams“: neuer Chat direkt in der Teams-App.
                ToolbarItem(placement: .primaryAction) {
                    Button("Neuer Chat in Teams", systemImage: "square.and.pencil") { startsTeamsChat = true }
                        .accessibilityIdentifier("newTeamsChatButton")
                }
            }
            // Eigenes Menü statt `.secondaryAction`: Den Überlaufknopf des Systems kann die Kopfzeile nicht färben.
            ToolbarItem(placement: .primaryAction) {
                Menu {
                    Button("Hinweise zum Chat", systemImage: "info.circle") { showsPrivacy = true }
                } label: {
                    Label("Weitere Aktionen", systemImage: "ellipsis")
                }
            }
        }
        .largeSheet(isPresented: $startsTeamsChat) {
            TeamsPeopleSheet()
        }
        .largeSheet(isPresented: $startsChat) {
            NewChatSheet(canCreateGroups: status?.canAdmin == true) { conversation in
                startsChat = false
                Task {
                    await load()
                    open = conversation
                }
            }
        }
        .largeSheet(isPresented: $showsPrivacy) {
            ChatPrivacyNotice(retentionDays: status?.retentionDays) {
                ChatPrivacyNotice.acknowledge(userId: model.active?.user.id, version: status?.privacyNoticeVersion ?? 1)
                showsPrivacy = false
                if let client = model.active?.client, let version = status?.privacyNoticeVersion {
                    Task { try? await client.acknowledgeChatPrivacy(version: version) }
                }
            }
            .interactiveDismissDisabled()
            .presentationDetents([.large])
        }
        .task(id: model.active?.sync?.revision) { await load() }
        .onChange(of: chat?.eventCount) { _, _ in Task { await load() } }
        .task(id: chat?.isLive) {
            // Sicherheitsnetz: selten mit Echtzeit-Kanal, sonst alle 15 Sekunden.
            while !Task.isCancelled {
                try? await Task.sleep(for: ChatPolling.listInterval(live: chat?.isLive == true))
                await load()
            }
        }
        .onAppear {
            if shotScene == nil, status?.privacyAccepted != true, !ChatPrivacyNotice.isAcknowledged(userId: model.active?.user.id, version: status?.privacyNoticeVersion ?? 1) {
                showsPrivacy = true
            }
        }
        .refreshable { await load() }
    }

    private var conversationList: some View {
        List {
            if archive {
                Section {
                    ChatArchiveNotice(targets: teams?.homeTargets)
                }
            }
            if let failure {
                Section {
                    NoticeLine(tone: .neutral, text: failure, symbol: "wifi.slash")
                        .freeCardRow()
                }
            }
            if !search.isEmpty {
                searchResults
            } else {
                Section {
                    ForEach(conversations) { conversation in
                        Button { open = conversation } label: {
                            ConversationRow(conversation: conversation, draft: drafts[conversation.id],
                                            typing: chat?.typingName(in: conversation.id))
                        }
                        .buttonStyle(.plain)
                        .accessibilityIdentifier("chatConversation")
                        .listRowBackground(target?.wrappedValue?.id == conversation.id ? Theme.accentSoft : Theme.surface)
                        .swipeActions(edge: .trailing) {
                            muteButton(conversation)
                        }
                        .swipeActions(edge: .leading) {
                            if conversation.unreadCount > 0 {
                                Button("Gelesen", systemImage: "checkmark.bubble") { Task { await markRead(conversation) } }
                                    .tint(Theme.accentFill)
                            }
                        }
                        .contextMenu { muteMenu(conversation) }
                    }
                }
            }
        }
        .overlay {
            // Leere Liste wie in Nachrichten: nur ein Systemhinweis, keine Erklärtexte darunter.
            if loaded, search.isEmpty, conversations.isEmpty, failure == nil {
                ContentUnavailableView {
                    Label("Keine Unterhaltungen", systemImage: "bubble.left.and.bubble.right")
                } description: {
                    Text("Neue Nachrichten erscheinen hier.")
                } actions: {
                    if !archive {
                        Button("Neuer Chat") { startsChat = true }
                    }
                }
            }
        }
    }

    @ViewBuilder
    private var searchResults: some View {
        let term = search.trimmingCharacters(in: .whitespaces).lowercased()
        let titleMatches = conversations.filter { $0.title.lowercased().contains(term) }
        if !titleMatches.isEmpty {
            Section("Chats") {
                ForEach(titleMatches) { conversation in
                    Button { open = conversation } label: { ConversationRow(conversation: conversation, draft: drafts[conversation.id], typing: nil) }
                        .buttonStyle(.plain)
                }
            }
        }
        if searching, hits.isEmpty {
            HStack { Spacer(); ProgressView(); Spacer() }
                .listRowSeparator(.hidden)
        } else if hits.isEmpty, titleMatches.isEmpty, term.count >= 2 {
            ContentUnavailableView.search(text: search)
                .listRowSeparator(.hidden)
        }
        if !hits.isEmpty {
            Section("Nachrichten") {
                ForEach(hits) { hit in
                    Button { openHit = hit } label: {
                        VStack(alignment: .leading, spacing: 2) {
                            HStack {
                                Text(hit.conversationTitle).font(Typo.bodyStrong).foregroundStyle(Theme.textPrimary).lineLimit(1)
                                Spacer()
                                Text(ChatTime.short(hit.message.createdAt)).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                            }
                            Text(highlighted(hit.message.summary, term: term))
                                .font(Typo.subhead)
                                .foregroundStyle(Theme.textSecondary)
                                .lineLimit(2)
                        }
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                }
            }
        }
    }

    private func highlighted(_ text: String, term: String) -> AttributedString {
        var attributed = AttributedString(text)
        if !term.isEmpty, let range = attributed.range(of: term, options: .caseInsensitive) {
            attributed[range].foregroundColor = Theme.textPrimary
            attributed[range].font = Typo.subheadStrong
        }
        return attributed
    }

    @ViewBuilder
    private func muteButton(_ conversation: ChatConversation) -> some View {
        if conversation.isMuted() {
            Button("Ton an", systemImage: "bell") { Task { await mute(conversation, nil, on: false) } }
                .tint(Theme.textSecondary)
        } else {
            Button("Stumm", systemImage: "bell.slash") { Task { await mute(conversation, .eightHours, on: true) } }
                .tint(Theme.textSecondary)
        }
    }

    @ViewBuilder
    private func muteMenu(_ conversation: ChatConversation) -> some View {
        if conversation.isMuted() {
            Button("Stummschaltung aufheben", systemImage: "bell") { Task { await mute(conversation, nil, on: false) } }
        } else {
            Menu("Stummschalten", systemImage: "bell.slash") {
                ForEach(ChatMuteOption.allCases) { option in
                    Button(option.title) { Task { await mute(conversation, option, on: true) } }
                }
            }
        }
        if conversation.unreadCount > 0 {
            Button("Als gelesen markieren", systemImage: "checkmark.bubble") { Task { await markRead(conversation) } }
        }
    }

    private func mute(_ conversation: ChatConversation, _ option: ChatMuteOption?, on: Bool) async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            try await client.muteChat(conversation.id, muted: on, until: option?.until())
            if let index = conversations.firstIndex(where: { $0.id == conversation.id }) {
                conversations[index].mutedUntil = on ? (option?.until() ?? .distantFuture) : nil
            }
        } catch {
            failure = error.serverMessage ?? error.message
        }
    }

    private func markRead(_ conversation: ChatConversation) async {
        guard let client = model.active?.client else { return }
        try? await client.markChatRead(conversation.id)
        if let index = conversations.firstIndex(where: { $0.id == conversation.id }) { conversations[index].unreadCount = 0 }
        await model.active?.sync?.refreshChat()
    }

    private func runSearch() async {
        let term = search.trimmingCharacters(in: .whitespaces)
        guard term.count >= 2, let client = model.active?.client else {
            hits = []
            return
        }
        searching = true
        try? await Task.sleep(for: .milliseconds(300))
        guard !Task.isCancelled else { return }
        do throws(APIError) {
            hits = try await client.searchChat(term)
        } catch {
            hits = []
        }
        searching = false
    }

    /// Zuletzt geladene Liste (verschlüsselt auf dem Gerät); „Heute“ liest daraus die letzte Nachricht je Baustelle.
    static let cacheKey = "chat_conversations"

    private static func sorted(_ list: [ChatConversation]) -> [ChatConversation] {
        list.sorted { lhs, rhs in
            if lhs.pinned != rhs.pinned { return lhs.pinned }
            return (lhs.lastMessageAt ?? .distantPast) > (rhs.lastMessageAt ?? .distantPast)
        }
    }

    private func load() async {
        guard let client = model.active?.client else { return }
        let store = model.active?.sync?.store
        // Zuletzt geladene Liste sofort zeigen (verschlüsselt auf dem Gerät), dann frisch laden.
        if !loaded, conversations.isEmpty, let store, let text = try? await store.meta(Self.cacheKey),
           let cached = ChatConversation.decodeList(Data(text.utf8)), !cached.isEmpty {
            conversations = Self.sorted(cached)
            loaded = true
        }
        do throws(APIError) {
            let (list, data) = try await client.chatConversationsWithData()
            conversations = Self.sorted(list)
            if let store { try? await store.setMeta(Self.cacheKey, String(decoding: data, as: UTF8.self)) }
            failure = nil
            applyShotScene()
        } catch {
            failure = error == .offline
                ? (conversations.isEmpty ? "Keine Verbindung. Der Chat wird geladen, sobald der Server erreichbar ist. Neue Nachrichten werden dann gesendet."
                                         : "Keine Verbindung. Angezeigt wird der zuletzt geladene Stand; neue Nachrichten werden gesendet, sobald der Server erreichbar ist.")
                                        : (error.serverMessage ?? error.message)
        }
        if let chat { drafts = await chat.outbox.allDrafts() }
        loaded = true
    }

    private func applyShotScene() {
        guard let shotScene, open == nil else { return }
        switch shotScene {
        case "chat-verlauf", "chat-anhang", "chat-diktat":
            open = conversations.first { $0.chatKind == .site } ?? conversations.first
        case "chat-gruppe":
            open = conversations.first { $0.chatKind == .crew } ?? conversations.first
        default: break
        }
    }
}

/// Zeile einer Unterhaltung im Messenger-Muster: rundes Bild, Name fett, darunter die letzte Nachricht einzeilig grau
/// (mit „Sie:“ bzw. Absender in Gruppen, Häkchen der eigenen Nachricht und Symbol für Foto, Dokument oder Standort);
/// rechts oben die Zeit (Uhrzeit, „Gestern“, Wochentag, Datum), rechts unten der runde Zähler in Akzentfarbe,
/// Stummschaltung, Anheften und Erwähnung.
private struct ConversationRow: View {
    let conversation: ChatConversation
    let draft: String?
    let typing: String?

    private var unread: Bool { conversation.unreadCount > 0 }
    private var highlightsUnread: Bool { unread && !conversation.isMuted() }

    var body: some View {
        HStack(spacing: Space.m) {
            ChatAvatar(title: conversation.title, kind: conversation.chatKind, conversationId: conversation.id, imageVersion: conversation.imageUpdatedAt, size: 52)
            VStack(alignment: .leading, spacing: 3) {
                HStack(alignment: .firstTextBaseline, spacing: Space.xs) {
                    Text(conversation.title)
                        .font(Typo.bodyStrong)
                        .foregroundStyle(Theme.textPrimary)
                        .lineLimit(1)
                    if conversation.chatKind == .announcement {
                        Image(systemName: "megaphone.fill").font(.caption2).foregroundStyle(Theme.textTertiary).accessibilityHidden(true)
                    }
                    Spacer(minLength: Space.s)
                    if let at = conversation.lastMessageAt {
                        Text(ChatPresentation.listTime(at))
                            .font(highlightsUnread ? Typo.metaStrong : Typo.meta)
                            .monospacedDigit()
                            .foregroundStyle(highlightsUnread ? Theme.accent : Theme.textSecondary)
                    }
                }
                HStack(alignment: .center, spacing: Space.xs) {
                    preview
                        .font(Typo.subhead)
                        .lineLimit(1)
                    Spacer(minLength: Space.s)
                    if conversation.pinned {
                        Image(systemName: "pin.fill").font(.caption).foregroundStyle(Theme.textTertiary).accessibilityLabel("angeheftet")
                    }
                    if conversation.isMuted() {
                        Image(systemName: "bell.slash.fill").font(.caption).foregroundStyle(Theme.textTertiary).accessibilityLabel("stumm")
                    }
                    if conversation.mentioned, unread {
                        Text("@")
                            .font(.caption.weight(.bold))
                            .foregroundStyle(.white)
                            .frame(width: 22, height: 22)
                            .background(Circle().fill(Theme.accentFill))
                            .accessibilityLabel("Sie wurden erwähnt")
                    }
                    if let badge = ChatPresentation.badge(conversation.unreadCount) {
                        Text(badge)
                            .font(.caption.weight(.bold).monospacedDigit())
                            .foregroundStyle(.white)
                            .padding(.horizontal, 6)
                            .frame(minWidth: 22, minHeight: 22)
                            .background(Capsule().fill(conversation.isMuted() ? Theme.textTertiary : Theme.badge))
                    }
                }
            }
        }
        .padding(.vertical, 4)
        .contentShape(Rectangle())
        .accessibilityElement(children: .combine)
        .accessibilityValue(unread ? "\(conversation.unreadCount) ungelesen" : "")
    }

    @ViewBuilder
    private var preview: some View {
        if let typing {
            Text("\(typing) schreibt …").foregroundStyle(Theme.accent)
        } else if let draft, !draft.isEmpty {
            (Text("Entwurf: ").foregroundStyle(Theme.danger) + Text(draft).foregroundStyle(Theme.textSecondary))
        } else if let text = conversation.lastMessageText, !text.isEmpty {
            HStack(spacing: 3) {
                if let state = conversation.lastMessageState { ListReceipt(state: state) }
                if let symbol = kindSymbol {
                    Image(systemName: symbol).font(.footnote).foregroundStyle(Theme.textTertiary).accessibilityHidden(true)
                }
                Text(conversation.lastMessagePrefix + text)
                    .italic(conversation.lastMessageDeleted)
                    .foregroundStyle(Theme.textSecondary)
            }
        } else {
            Text("Noch keine Nachrichten").foregroundStyle(Theme.textSecondary)
        }
    }

    private var kindSymbol: String? {
        if conversation.lastMessageDeleted { return "nosign" }
        switch conversation.lastMessageKind {
        case .photo: return "camera.fill"
        case .document: return "doc.fill"
        case .location: return "mappin.and.ellipse"
        case .text: return nil
        }
    }
}

/// Häkchen der eigenen letzten Nachricht in der Chat-Liste (gelesen in Akzentfarbe).
private struct ListReceipt: View {
    let state: ChatMessage.State

    var body: some View {
        Group {
            switch state {
            case .queued, .sending: Image(systemName: "clock")
            case .sent: Image(systemName: "checkmark")
            case .delivered: DoubleCheck()
            case .read: DoubleCheck().foregroundStyle(Theme.accent)
            case .failed: Image(systemName: "exclamationmark.circle").foregroundStyle(Theme.danger)
            }
        }
        .font(.caption.weight(.semibold))
        .foregroundStyle(Theme.textTertiary)
        .accessibilityLabel(label)
    }

    private var label: String {
        switch state {
        case .queued: "wartet auf Verbindung"
        case .sending: "wird gesendet"
        case .sent: "gesendet"
        case .delivered: "zugestellt"
        case .read: "gelesen"
        case .failed: "nicht gesendet"
        }
    }
}

/// Bild einer Unterhaltung: Gruppenbild, sonst Symbol der Art bzw. Initialen.
struct ChatAvatar: View {
    let title: String
    let kind: ChatKind
    var conversationId: UUID?
    /// Stand des Gruppenbilds; `nil` = kein Bild.
    var imageVersion: Date?
    var size: CGFloat = 40
    @Environment(AppModel.self) private var model
    @State private var image: UIImage?

    var body: some View {
        ZStack {
            Rectangle().fill(tone.soft)
            if let image {
                Image(uiImage: image).resizable().scaledToFill()
            } else if kind == .direct {
                Text(LocalUser.initials(of: title.filter { $0.isLetter || $0 == " " }))
                    .font(.system(size: size * 0.36, weight: .semibold, design: .rounded))
            } else {
                Image(systemName: kind.symbol).font(.system(size: size * 0.36, weight: .semibold))
            }
        }
        .foregroundStyle(tone.ink)
        .frame(width: size, height: size)
        .clipShape(RoundedRectangle(cornerRadius: size * 0.28, style: .continuous))
        .accessibilityHidden(true)
        .task(id: imageVersion) {
            guard let conversationId, let imageVersion, kind != .direct, let chat = model.active?.chat else {
                image = nil
                return
            }
            image = await chat.groupImage(conversationId, version: imageVersion)
        }
    }

    private var tone: Tone {
        switch kind {
        case .direct: Tone.of(name: title)
        case .announcement: .amber
        case .crew: .turquoise
        default: .blue
        }
    }
}

enum ChatTime {
    /// Heute: Uhrzeit, gestern: „Gestern“, innerhalb einer Woche der Wochentag, sonst Datum (wie die Chat-Liste).
    static func short(_ date: Date) -> String { ChatPresentation.listTime(date) }

    static func day(_ date: Date) -> String { ChatPresentation.dayLabel(date) }
}

/// Sprechblasen-Symbol mit Zähler für die Werkzeugleiste (nur wenn das Modul aktiv ist).
struct ChatToolbarButton: View {
    let count: Int
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            ZStack(alignment: .topTrailing) {
                Image(systemName: "bubble.left.and.bubble.right")
                    .font(.system(size: 15, weight: .medium))
                    .foregroundStyle(Theme.accent)
                    .frame(width: 24, height: 20)
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: count > 0 ? .bottomLeading : .center)
                if let text = UnreadBadge.text(count) { CountBadge(text: text) }
            }
            .frame(width: count > 0 ? 34 : 26, height: 22)
            .contentShape(Rectangle())
        }
        .accessibilityLabel(count > 0 ? "Chat, \(count) ungelesen" : "Chat")
        .accessibilityIdentifier("chatButton")
    }
}

/// Datenschutzhinweis beim ersten Öffnen (und nach einer Änderung des Hinweises).
struct ChatPrivacyNotice: View {
    let retentionDays: Int?
    let accept: () -> Void

    static func key(_ userId: UUID?) -> String { "chat.privacyNotice.\(userId?.uuidString.lowercased() ?? "-")" }

    static func isAcknowledged(userId: UUID?, version: Int) -> Bool {
        UserDefaults.standard.integer(forKey: key(userId)) >= version
    }

    static func acknowledge(userId: UUID?, version: Int) {
        UserDefaults.standard.set(version, forKey: key(userId))
    }

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: Space.l) {
                    Image(systemName: "lock.shield")
                        .font(.system(size: 44, weight: .regular))
                        .foregroundStyle(Theme.accent)
                        .frame(maxWidth: .infinity)
                        .padding(.top, Space.l)
                    Text("Chat im Betrieb").font(.title2.weight(.semibold)).frame(maxWidth: .infinity)
                    point("server.rack", "Auf dem Server Ihres Betriebs", "Nachrichten, Fotos und Dokumente liegen verschlüsselt auf dem eigenen Server und nicht bei einem Messenger-Anbieter.")
                    point("calendar.badge.clock", "Löschfrist",
                          retentionDays.map { "Inhalte werden nach \($0) Tagen automatisch endgültig gelöscht." } ?? "Inhalte werden nach der im Betrieb eingestellten Frist automatisch gelöscht.")
                    point("bell.badge", "Pushnachrichten", "Mitteilungen zeigen Absender und Chat. Der Text erscheint nur, wenn der Betrieb und Sie die Vorschau erlauben.")
                    point("mic.slash", "Keine Sprachnachrichten", "Das Mikrofon dient nur dem Diktat: Die Erkennung läuft auf dem Gerät, die Aufnahme wird nie gespeichert oder gesendet.")
                    point("person.badge.shield.checkmark", "Ihre Rechte", "Auskunft und Löschung Ihrer Chatdaten über die Verwaltung. Der Chat dient der Arbeit, nicht der Leistungs- oder Verhaltenskontrolle (Betriebsvereinbarung).")
                }
                .padding(.horizontal, Space.xl)
                .padding(.bottom, Space.xl)
                .frame(maxWidth: 560)
                .frame(maxWidth: .infinity)
            }
            .safeAreaInset(edge: .bottom) {
                Button("Verstanden", action: accept)
                    .buttonStyle(EstrichButtonStyle(rank: .primary, fullWidth: true))
                    .padding(.horizontal, Space.xl)
                    .padding(.vertical, Space.m)
                    .frame(maxWidth: 560)
                    .accessibilityIdentifier("chatPrivacyAccept")
            }
        }
    }

    private func point(_ symbol: String, _ title: String, _ text: String) -> some View {
        HStack(alignment: .top, spacing: Space.m) {
            Image(systemName: symbol).font(.title3).foregroundStyle(Theme.accent).frame(width: 30)
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(Typo.bodyStrong)
                Text(text).font(Typo.subhead).foregroundStyle(Theme.textSecondary).fixedSize(horizontal: false, vertical: true)
            }
        }
    }
}

/// Neuer Chat: Person wählen (nur Betriebsangehörige mit Chat-Recht) oder – mit `chat.admin` – eine Gruppe anlegen.
private struct NewChatSheet: View {
    let canCreateGroups: Bool
    let opened: (ChatConversation) -> Void
    @Environment(AppModel.self) private var model
    @Environment(\.dismiss) private var dismiss
    @State private var contacts: [ChatMember] = []
    @State private var search = ""
    @State private var loaded = false
    @State private var failure: String?
    @State private var busy: UUID?
    @State private var createsGroup = false

    var body: some View {
        NavigationStack {
            List {
                if let failure {
                    NoticeLine(tone: .danger, text: failure)
                        .freeCardRow()
                }
                if canCreateGroups, search.isEmpty {
                    Section {
                        Button { createsGroup = true } label: {
                            Label("Neue Gruppe", systemImage: "person.3")
                                .font(Typo.bodyStrong)
                                .foregroundStyle(Theme.accent)
                        }
                        .accessibilityIdentifier("newGroupButton")
                    } footer: {
                        Text("Mitglieder wählen Sie aus der Liste aus.")
                    }
                }
                Section {
                    ForEach(filtered) { person in
                        Button {
                            Task { await start(person) }
                        } label: {
                            HStack(spacing: Space.m) {
                                Avatar(name: person.displayName, size: 34)
                                VStack(alignment: .leading, spacing: 0) {
                                    Text(person.displayName).font(Typo.body).foregroundStyle(Theme.textPrimary)
                                    if let role = person.role { Text(role).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
                                }
                                Spacer()
                                if busy == person.id { ProgressView() }
                            }
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                        .disabled(busy != nil)
                    }
                    if loaded, filtered.isEmpty, failure == nil {
                        Text(search.isEmpty ? "Keine Personen verfügbar." : "Keine Treffer.")
                            .font(Typo.subhead)
                            .foregroundStyle(Theme.textSecondary)
                    }
                }
            }
            .overlay { if !loaded { ListSkeleton() } }
            .searchable(text: $search, prompt: "Person suchen")
            .pageTitle("Neuer Chat")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Abbrechen") { dismiss() } }
            }
            .navigationDestination(isPresented: $createsGroup) {
                ChatGroupEditor(mode: .create) { conversation in
                    if let conversation { opened(conversation) }
                }
            }
            .task { await load() }
        }
    }

    private var filtered: [ChatMember] {
        let term = search.trimmingCharacters(in: .whitespaces)
        let list = contacts.filter { $0.id != model.active?.user.id }
        return term.isEmpty ? list : list.filter { $0.displayName.localizedCaseInsensitiveContains(term) }
    }

    private func load() async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            contacts = try await client.chatContacts().sorted { $0.displayName.localizedCompare($1.displayName) == .orderedAscending }
        } catch {
            failure = error.serverMessage ?? error.message
        }
        loaded = true
    }

    private func start(_ person: ChatMember) async {
        guard let client = model.active?.client else { return }
        busy = person.id
        do throws(APIError) {
            opened(try await client.startDirectChat(with: person.id))
        } catch {
            failure = error.serverMessage ?? error.message
        }
        busy = nil
    }
}

import CoreLocation
import EstrichCore
import SwiftUI
import UIKit

/// Verlauf einer Unterhaltung mit Eingabezeile wie in Apples App Nachrichten: eigene Nachrichten rechts in Akzentfarbe
/// mit weißer Schrift, andere links in Systemgrau, Folgen desselben Absenders gruppiert, Datums-Trenner in der Mitte; je
/// Nachricht Uhrzeit und Zustand (wartet, gesendet ✓, zugestellt ✓✓, gelesen ✓✓ hell). Neues kommt über den
/// Echtzeit-Kanal, sonst alle 5 Sekunden. Ältere Nachrichten lädt das Hochscrollen nach.
struct ChatConversationView: View {
    let conversationId: UUID
    var title: String?
    var kind: ChatKind?
    /// Aus der Suche: zu dieser Nachricht springen.
    var focusMessage: UUID?

    @Environment(AppModel.self) private var model
    @Environment(\.shotScene) private var shotScene
    @Environment(\.openURL) private var openURL
    @Environment(\.colorScheme) private var colorScheme
    @State private var messages: [ChatMessage] = []
    @State private var hasMore = false
    @State private var loadingOlder = false
    @State private var detail: ChatConversationDetail?
    @State private var loaded = false
    @State private var failure: String?
    @State private var draft = ""
    @State private var draftReady = false
    @State private var replyTo: ChatMessage?
    @State private var editing: ChatMessage?
    @State private var location: ChatLocation?
    /// Verknüpfte Teams-Unterhaltung der Bauakte (Ziel des Hinweises „Für Datei- und Fotoaustausch …“).
    @State private var teamsLink: TeamsLink?
    @State private var choosesBauakteAddress = false
    @State private var locating = false
    @State private var forwarding: ChatMessage?
    @State private var saving: SaveTarget?
    @State private var receipts: ChatMessage?
    @State private var viewing: ViewedAttachment?
    @State private var deleting: ChatMessage?
    @State private var showsInfo = false
    @State private var highlight: UUID?
    @State private var scrollTarget: UUID?
    @State private var toast: BannerMessage?
    @State private var confirmsOverride = false
    @State private var dictation = Dictation()
    @State private var dictationBase = ""
    @FocusState private var focused: Bool

    private var chat: ChatCenter? { model.active?.chat }
    private var userId: UUID? { model.active?.user.id }
    private var sync: SyncController? { model.active?.sync }
    private var isReadOnly: Bool { sync?.isReadOnly == true }
    private var effectiveKind: ChatKind { detail?.chatKind ?? kind ?? .direct }
    private var isGroup: Bool { effectiveKind != .direct }
    private var canWrite: Bool { detail?.canWrite ?? true }
    private var editWindow: Int { sync?.chat?.editWindowMinutes ?? 15 }
    private var isAdmin: Bool { detail?.canManage == true || sync?.chat?.canAdmin == true }

    /// Verlauf plus wartende Nachrichten aus der Warteschlange.
    private var all: [ChatMessage] {
        let known = Set(messages.compactMap(\.clientMessageId)).union(messages.map(\.id))
        let waiting = (chat?.queued(in: conversationId) ?? [])
            .filter { !known.contains($0.id) }
            .map { $0.preview(senderId: userId, senderName: model.active?.user.displayName, sending: chat?.sending.contains($0.id) == true) }
        return messages + waiting
    }

    private var pinnedMessage: ChatMessage? { messages.last { $0.pinned && !$0.deleted } ?? detail?.pinned.last { !$0.deleted } }

    var body: some View {
        presenting(configured(scrollArea))
    }

    private var scrollArea: some View {
        ScrollViewReader { proxy in
            ScrollView { messageStack(proxy: proxy) }
            .scrollDismissesKeyboard(.interactively)
            .background(ChatColors.background)
            .overlay { if !loaded { ProgressView() } }
            .safeAreaInset(edge: .top, spacing: 0) { topBanners(proxy: proxy) }
            .safeAreaInset(edge: .bottom, spacing: 0) { composer }
            .onChange(of: all.count) { old, new in
                guard new > old, !loadingOlder else { return }
                withAnimation(.snappy) { proxy.scrollTo("end", anchor: .bottom) }
            }
            .onChange(of: scrollTarget) { _, target in
                guard let target else { return }
                withAnimation(.snappy) { proxy.scrollTo(target, anchor: .center) }
                flash(target)
                scrollTarget = nil
            }
            .task {
                await load(full: true)
                if let focusMessage {
                    await reveal(focusMessage)
                } else {
                    proxy.scrollTo("end", anchor: .bottom)
                }
            }
            .task(id: chat?.isLive) {
                // Sicherheitsnetz: mit Echtzeit-Kanal alle 30 Sekunden, sonst alle 5 Sekunden; jede 6. Runde vollständig
                // (Zustell-/Lesestand, Bearbeitungen, Reaktionen).
                var round = 0
                while !Task.isCancelled {
                    try? await Task.sleep(for: ChatPolling.conversationInterval(live: chat?.isLive == true))
                    round += 1
                    await load(full: round % 6 == 0)
                }
            }
        }
    }

    private func messageStack(proxy: ScrollViewProxy) -> some View {
        LazyVStack(spacing: 2) {
            if hasMore {
                ProgressView()
                    .padding(.vertical, Space.m)
                    .onAppear { Task { await loadOlder(proxy: proxy) } }
            }
            if loaded, all.isEmpty {
                Text(canWrite ? "Schreiben Sie die erste Nachricht." : "Noch keine Ankündigungen.")
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
                    .padding(.top, Space.xxl)
            }
            let list = all
            let rows = ChatPresentation.layout(list)
            ForEach(Array(list.enumerated()), id: \.element.id) { index, message in
                let row = rows[index]
                if row.showsDay {
                    ChatDayChip(date: message.createdAt)
                }
                bubble(message, startsRun: row.startsRun, endsRun: row.endsRun)
                    .padding(.top, row.startsRun && !row.showsDay ? Space.s - 2 : 0)
                    .id(message.id)
            }
            if let name = chat?.typingName(in: conversationId) {
                TypingIndicator(name: name)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.top, Space.xs)
            }
            Color.clear.frame(height: 1).id("end")
        }
        // Knapp: der Streifen für das Schwänzchen gehört zur Blase.
        .padding(.horizontal, Space.s)
        .padding(.vertical, Space.s)
        .frame(maxWidth: 760)
        .frame(maxWidth: .infinity)
    }

    private func configured<Content: View>(_ content: Content) -> some View {
        content
        .navigationTitle("")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .principal) {
                header
                    .environment(\.colorScheme, colorScheme)
                    .contentShape(Rectangle())
                    .onTapGesture { showsInfo = true }
                    .accessibilityElement(children: .combine)
                    .accessibilityAddTraits(.isButton)
                    .accessibilityIdentifier("chatInfoButton")
                    .accessibilityHint("Info zur Unterhaltung")
            }
            ToolbarItem(placement: .primaryAction) {
                Button("Info", systemImage: "info.circle") { showsInfo = true }
            }
        }
        .navigationDestination(isPresented: $showsInfo) {
            ChatInfoView(conversationId: conversationId, fallbackTitle: title ?? "Chat", kind: effectiveKind) { target in
                showsInfo = false
                Task { await reveal(target) }
            } changed: {
                Task { await loadDetail() }
            }
        }
        .task { await loadDetail() }
        .task { await restoreDraft() }
        .onAppear {
            chat?.visibleConversation = conversationId
            dictation.onTranscript = { text in applyDictation(text) }
            applyShotScene()
        }
        .onDisappear {
            if chat?.visibleConversation == conversationId { chat?.visibleConversation = nil }
            dictation.stop()
            chat?.saveDraft(editing == nil ? draft : "", for: conversationId)
        }
        .onChange(of: draft) { _, text in
            guard draftReady, editing == nil else { return }
            chat?.saveDraft(text, for: conversationId)
            if !text.isEmpty, !dictation.isActive { chat?.reportTyping(in: conversationId) }
        }
        .onChange(of: chat?.eventCount) { _, _ in
            guard let event = chat?.lastEvent else { return }
            if event.conversationId == nil || event.conversationId == conversationId {
                if event.kind == .messageChanged, let id = event.messageId {
                    // Bearbeitet, gelöscht, Reaktion, angeheftet: nur diese Nachricht neu holen.
                    Task { await refreshMessage(id) }
                } else {
                    Task { await load(full: event.kind != .message) }
                }
            }
            if event.kind == .conversation, event.conversationId == conversationId { Task { await loadDetail() } }
        }
    }

    private func presenting<Content: View>(_ content: Content) -> some View {
        content
        .sheet(isPresented: $choosesBauakteAddress) {
            BauaktePickerSheet(title: "Baustellenadresse teilen", preferred: detail?.bauakteId) { bauakte in
                choosesBauakteAddress = false
                Task { await shareAddress(of: bauakte) }
            }
        }
        .sheet(item: $forwarding) { message in
            ChatForwardSheet(message: message, excluding: conversationId) { count in
                forwarding = nil
                toast = count == 1 ? "Weitergeleitet" : "An \(count) Chats weitergeleitet"
            }
        }
        .sheet(item: $saving) { target in
            BauaktePickerSheet(title: target.attachment.isPhoto ? "Foto in Bauakte übernehmen" : "Dokument in Bauakte übernehmen",
                               preferred: detail?.bauakteId) { bauakte in
                saving = nil
                Task { await save(target, to: bauakte) }
            }
        }
        .sheet(item: $receipts) { message in
            ChatReadReceiptsSheet(message: message, members: detail?.members ?? [], readReceipts: detail?.readReceipts ?? true, userId: userId)
                .presentationDetents([.medium, .large])
        }
        .fullScreenCover(item: $viewing) { viewed in
            ChatAttachmentViewer(attachment: viewed.attachment, message: viewed.message,
                                 canSaveToBauakte: model.active?.service != nil && !isReadOnly) {
                viewing = nil
                saving = SaveTarget(message: viewed.message, attachment: viewed.attachment)
            }
        }
        .confirmationDialog("Für alle löschen?", isPresented: Binding(get: { deleting != nil }, set: { if !$0 { deleting = nil } }),
                            titleVisibility: .visible, presenting: deleting) { message in
            Button("Für alle löschen", role: .destructive) { Task { await delete(message) } }
            Button("Abbrechen", role: .cancel) {}
        } message: { _ in
            Text("Die Nachricht wird bei allen Mitgliedern durch „Nachricht gelöscht“ ersetzt. Anhänge werden vom Server entfernt.")
        }
        .readOnlyOverrideDialog(isPresented: $confirmsOverride, sync: sync)
        .toast($toast)
    }

    // MARK: Kopf und Hinweise

    private var header: some View {
        HStack(spacing: Space.s) {
            ChatAvatar(title: detail?.title ?? title ?? "Chat", kind: effectiveKind, conversationId: conversationId, imageVersion: detail?.imageUpdatedAt, size: 30)
            VStack(alignment: .leading, spacing: 0) {
                // Feste Farben: Inhalte in der Werkzeugleiste passen sich sonst dem Hintergrund unter dem Glas an.
                Text(detail?.title ?? title ?? "Chat")
                    .font(Typo.subheadStrong)
                    .foregroundStyle(colorScheme == .dark ? Color.white : Color.black)
                    .lineLimit(1)
                Text(subtitle)
                    .font(.caption2)
                    .foregroundStyle(chat?.typingName(in: conversationId) != nil ? Theme.accent
                                     : (colorScheme == .dark ? Color(hex: 0xAEB5C0) : Color(hex: 0x4A5361)))
                    .lineLimit(1)
            }
        }
        .frame(maxWidth: 260)
    }

    private var subtitle: String {
        if let name = chat?.typingName(in: conversationId) { return isGroup ? "\(name) schreibt …" : "schreibt …" }
        guard let detail else { return isGroup ? effectiveKind.title : "Details anzeigen" }
        if detail.mutedUntil.map({ $0 > Date() }) == true { return "Stummgeschaltet" }
        if isGroup { return detail.members.map { $0.displayName.split(separator: " ").first.map(String.init) ?? $0.displayName }.joined(separator: ", ") }
        return "Details anzeigen"
    }

    @ViewBuilder
    private func topBanners(proxy: ScrollViewProxy) -> some View {
        VStack(spacing: 0) {
            if let failure {
                NoticeLine(tone: .neutral, text: failure, symbol: "wifi.slash")
                    .padding(.horizontal, Space.m)
                    .padding(.vertical, Space.xs)
            }
            if let pinned = pinnedMessage {
                Button { scrollTarget = pinned.id } label: {
                    HStack(spacing: Space.s) {
                        Image(systemName: "pin.fill").foregroundStyle(Theme.accent)
                        VStack(alignment: .leading, spacing: 0) {
                            Text("Angeheftet").font(Typo.labelStrong).foregroundStyle(Theme.accent)
                            Text(pinned.summary).font(Typo.meta).foregroundStyle(Theme.textPrimary).lineLimit(1)
                        }
                        Spacer(minLength: 0)
                    }
                    .padding(.horizontal, Space.l)
                    .padding(.vertical, Space.s)
                    .background(.bar)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("chatPinnedBanner")
                Divider()
            }
        }
    }

    private func bubble(_ message: ChatMessage, startsRun: Bool, endsRun: Bool) -> some View {
        let mine = message.isMine(userId: userId)
        var actions = ChatBubbleActions()
        actions.reply = { message in startReply(message) }
        actions.react = { message, emoji in Task { await react(message, emoji) } }
        actions.edit = { message in startEditing(message) }
        actions.delete = { message in deleting = message }
        actions.pin = { message in Task { await pin(message) } }
        actions.forward = { message in forwarding = message }
        if model.active?.service != nil {
            actions.saveToBauakte = { message, attachment in saving = SaveTarget(message: message, attachment: attachment) }
        }
        actions.readReceipts = { message in receipts = message }
        actions.openAttachment = { message, attachment in viewing = ViewedAttachment(message: message, attachment: attachment) }
        actions.openQuote = { id in Task { await reveal(id) } }
        actions.retry = { message in Task { await chat?.retry(message.id) } }
        actions.discard = { message in Task { await chat?.discard(message.id) } }
        return MessageBubble(message: message, isMine: mine, isGroup: isGroup,
                             showsSender: isGroup && !mine && startsRun, endsRun: endsRun, highlighted: highlight == message.id,
                             members: detail?.members ?? [],
                             canEdit: message.canEdit(userId: userId, windowMinutes: editWindow),
                             canDelete: mine || isAdmin, canPin: canWrite || isAdmin, readOnly: isReadOnly || !canWriteNow,
                             actions: actions)
    }

    private var canWriteNow: Bool { canWrite }

    // MARK: Eingabe

    @ViewBuilder
    private var composer: some View {
        VStack(spacing: 0) {
            Divider()
            if model.active?.sync?.chat?.readOnly == true {
                // Modus „Microsoft Teams“: Archiv, Schreiben nur noch in Teams.
                VStack(spacing: Space.s) {
                    Label("Chat-Archiv: nur lesen. Neue Nachrichten bitte in Microsoft Teams schreiben.", systemImage: "archivebox")
                        .font(Typo.subhead)
                        .foregroundStyle(Theme.textSecondary)
                    if let teams = model.active?.sync?.teams, teams.available {
                        OpenInTeamsButton(targets: teams.homeTargets)
                    }
                }
                .frame(maxWidth: .infinity)
                .padding(Space.l)
            } else if isReadOnly {
                NoticeLine(tone: .warning, text: "Nur Ansicht: Der Server ist seit über 5 Minuten nicht erreichbar. Schreiben ist gesperrt, bis die Verbindung wiederhergestellt ist.",
                           symbol: "lock", actionTitle: "Trotzdem", action: { confirmsOverride = true })
                    .padding(Space.m)
            } else if !canWrite {
                Label("Nur Admins können in dieser Gruppe schreiben.", systemImage: "megaphone")
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
                    .frame(maxWidth: .infinity)
                    .padding(Space.l)
            } else {
                composerContent
            }
        }
        .background(.bar)
    }

    @ViewBuilder
    private var composerContent: some View {
        VStack(spacing: Space.s) {
            if let editing {
                ComposerBanner(symbol: "pencil", title: "Nachricht bearbeiten", text: editing.text) { cancelEditing() }
            } else if let replyTo {
                ComposerBanner(symbol: "arrowshape.turn.up.left.fill", title: replyTo.isMine(userId: userId) ? "Antwort an mich" : "Antwort an \(replyTo.senderName ?? "")",
                               text: replyTo.summary) { self.replyTo = nil }
            }
            if location != nil { attachmentStrip }
            if let query = ChatMentions.pendingQuery(in: draft), isGroup {
                let suggestions = ChatMentions.suggestions(for: query, members: detail?.members ?? [], excluding: userId)
                if !suggestions.isEmpty {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: Space.s) {
                            ForEach(suggestions) { member in
                                Button { draft = ChatMentions.complete(draft, with: member) } label: {
                                    HStack(spacing: Space.xs) {
                                        Avatar(name: member.displayName, size: 22)
                                        Text(member.displayName).font(Typo.subheadStrong)
                                    }
                                    .padding(.horizontal, Space.s)
                                    .padding(.vertical, 5)
                                    .background(Theme.surface, in: Capsule())
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                }
            }
            if dictation.isActive {
                HStack(spacing: Space.s) {
                    Image(systemName: "waveform").symbolEffect(.variableColor.iterative, isActive: dictation.phase == .listening)
                        .foregroundStyle(Theme.danger)
                    Text(dictation.onDevice ? "Diktat läuft. Erkennung auf dem Gerät, keine Aufzeichnung" : "Diktat läuft, keine Aufzeichnung")
                        .font(Typo.label)
                        .foregroundStyle(Theme.textSecondary)
                    Spacer()
                    Button("Fertig") { dictation.stop() }.font(Typo.subheadStrong)
                }
                .accessibilityIdentifier("dictationActive")
            } else if let problem = dictation.problem {
                NoticeLine(tone: .neutral, text: problem, symbol: "mic.slash")
            }
            // Wie in Nachrichten: Plus links (Standort teilen), abgerundetes Feld, darin rechts der runde Senden-Pfeil,
            // ohne Text das Mikrofon für das Diktat.
            HStack(alignment: .bottom, spacing: Space.s) {
                if editing == nil { shareMenu }
                HStack(alignment: .bottom, spacing: 0) {
                    TextField(editing == nil ? "Nachricht" : "Text", text: $draft, axis: .vertical)
                        .lineLimit(1...6)
                        .font(Typo.body)
                        .focused($focused)
                        .padding(.leading, Space.m)
                        .padding(.vertical, 7)
                        .accessibilityIdentifier("chatInput")
                    if showsDictationButton {
                        Button { toggleDictation() } label: {
                            Image(systemName: dictation.isActive ? "stop.circle.fill" : "mic")
                                .font(.system(size: dictation.isActive ? 26 : 18, weight: .medium))
                                .foregroundStyle(dictation.isActive ? Theme.danger : Theme.textSecondary)
                                .frame(width: 34, height: 34)
                                .contentShape(Rectangle())
                        }
                        .accessibilityLabel(dictation.isActive ? "Diktat beenden" : "Diktieren")
                        .accessibilityIdentifier("dictationButton")
                    } else {
                        Button {
                            Task { await send() }
                        } label: {
                            Image(systemName: editing == nil ? "arrow.up.circle.fill" : "checkmark.circle.fill")
                                .font(.system(size: 28, weight: .semibold))
                                .symbolRenderingMode(.palette)
                                .foregroundStyle(Color.white, canSend ? Theme.accentFill : Theme.fillStrong)
                                .frame(width: 34, height: 34)
                        }
                        .disabled(!canSend)
                        .accessibilityLabel(editing == nil ? "Senden" : "Änderung sichern")
                        .accessibilityIdentifier("chatSend")
                    }
                }
                .padding(.trailing, 2)
                .background(Color(uiColor: .systemBackground), in: RoundedRectangle(cornerRadius: 18, style: .continuous))
                .overlay(RoundedRectangle(cornerRadius: 18, style: .continuous)
                    .strokeBorder(dictation.isActive ? Theme.danger.opacity(0.6) : Color(uiColor: .separator), lineWidth: dictation.isActive ? 1 : 0.5))
            }
            if editing == nil { ChatFileExchangeHint(targets: ChatComposerPolicy.teamsTargets(link: teamsLink, status: sync?.teams)) }
        }
        .padding(.horizontal, Space.m)
        .padding(.vertical, Space.s)
    }

    /// Ohne Text: Mikrofon (Diktat) statt Senden, wie im Messenger. Keine Sprachnachrichten: das Diktat schreibt Text.
    private var showsDictationButton: Bool {
        editing == nil && dictation.isSupported && !canSend
    }

    private var canSend: Bool {
        if editing != nil { return ChatLimits.clean(draft) != nil && ChatLimits.clean(draft) != editing?.text }
        return ChatLimits.clean(draft) != nil || location != nil
    }

    /// Plus links neben dem Eingabefeld (wie in Nachrichten): Standort und Baustellenadresse teilen. Keine Kamera, Fotos oder Dokumente
    /// (`ChatComposerPolicy`): dafür der Weg zu Microsoft Teams.
    private var shareMenu: some View {
        Menu {
            Section("Teilen") {
                Button("Mein Standort", systemImage: "location") { Task { await shareCurrentLocation() } }
                Button("Baustellenadresse", systemImage: "building.2") {
                    if let id = detail?.bauakteId {
                        Task { await shareAddress(ofId: id) }
                    } else {
                        choosesBauakteAddress = true
                    }
                }
                .disabled(model.active?.service == nil)
            }
            Section(ChatComposerPolicy.fileExchangeHint) {
                if let targets = ChatComposerPolicy.teamsTargets(link: teamsLink, status: sync?.teams), !targets.candidates.isEmpty {
                    Button("In Teams öffnen", systemImage: "arrow.up.forward.app") { Task { await TeamsOpener.open(targets) } }
                }
            }
        } label: {
            Group {
                if locating {
                    ProgressView()
                } else {
                    Image(systemName: "plus")
                        .font(.system(size: 17, weight: .semibold))
                        .foregroundStyle(Theme.textSecondary)
                        .frame(width: 34, height: 34)
                        .background(Circle().fill(Color(uiColor: .secondarySystemFill)))
                }
            }
            .frame(width: 36, height: 36)
            .contentShape(Rectangle())
        }
        .accessibilityLabel("Teilen: Standort")
        .accessibilityIdentifier("chatShareLocationButton")
    }

    private var attachmentStrip: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: Space.s) {
                if let location {
                    ZStack(alignment: .topTrailing) {
                        VStack(spacing: 2) {
                            Image(systemName: "mappin.circle.fill").font(.title2).foregroundStyle(Theme.accent)
                            Text(location.label ?? "Standort").font(.caption2).lineLimit(2).multilineTextAlignment(.center)
                        }
                        .padding(4)
                        .frame(width: 96, height: 72)
                        .background(Theme.fill, in: RoundedRectangle(cornerRadius: 10, style: .continuous))
                        Button { self.location = nil } label: {
                            Image(systemName: "xmark.circle.fill").font(.system(size: 20)).foregroundStyle(.white, .black.opacity(0.6))
                        }
                        .offset(x: 6, y: -6)
                        .accessibilityLabel("Standort entfernen")
                    }
                }
            }
            .padding(.top, 6)
            .padding(.trailing, 6)
        }
    }

    private func toggleDictation() {
        if dictation.isActive {
            dictation.stop()
        } else {
            let trimmed = draft.trimmingCharacters(in: .whitespaces)
            dictationBase = trimmed.isEmpty ? "" : (draft.hasSuffix(" ") || draft.hasSuffix("\n") ? draft : draft + " ")
            focused = false
            dictation.toggle()
        }
    }

    private func applyDictation(_ text: String) {
        draft = String((dictationBase + text).prefix(ChatLimits.maxLength))
    }

    private func startReply(_ message: ChatMessage) {
        editing = nil
        replyTo = message
        focused = true
    }

    private func startEditing(_ message: ChatMessage) {
        replyTo = nil
        if editing == nil { chat?.saveDraft(draft, for: conversationId) }
        editing = message
        draft = message.text
        focused = true
    }

    private func cancelEditing() {
        editing = nil
        Task { await restoreDraft() }
    }

    private func restoreDraft() async {
        guard let chat else {
            draftReady = true
            return
        }
        if let pendingReply = PushCenter.shared.takePendingReply(for: conversationId) {
            draft = pendingReply
        } else if shotScene == nil || shotScene == "chat-diktat" {
            draft = await chat.draft(for: conversationId)
        }
        draftReady = true
    }

    // MARK: Standort

    private func shareCurrentLocation() async {
        locating = true
        defer { locating = false }
        let provider = LocationProvider()
        do throws(LocationProvider.Failure) {
            let current = try await provider.currentLocation()
            let address = await provider.address(for: current)
            let line = [address?.street, [address?.postalCode, address?.city].compactMap { $0 }.joined(separator: " ")]
                .compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: ", ")
            location = ChatLocation(latitude: current.coordinate.latitude, longitude: current.coordinate.longitude, label: "Mein Standort",
                                    address: line.isEmpty ? nil : line)
        } catch {
            toast = .error(error == .denied ? "Standort nicht erlaubt (Einstellungen › EstrichONE › Standort)." : "Standort gerade nicht verfügbar.")
        }
    }

    private func shareAddress(ofId id: UUID) async {
        guard let bauakte = try? await model.active?.service?.bauakte(id) else {
            choosesBauakteAddress = true
            return
        }
        await shareAddress(of: bauakte)
    }

    private func shareAddress(of bauakte: Bauakte) async {
        locating = true
        defer { locating = false }
        var latitude = bauakte.latitude, longitude = bauakte.longitude
        if latitude == nil || longitude == nil, let line = bauakte.addressLine,
           let placemark = try? await CLGeocoder().geocodeAddressString(line, in: nil, preferredLocale: Locale(identifier: "de_DE")).first,
           let coordinate = placemark.location?.coordinate {
            latitude = coordinate.latitude
            longitude = coordinate.longitude
        }
        guard let latitude, let longitude else {
            toast = .error("Für diese Baustelle ist keine Adresse mit Kartenposition hinterlegt.")
            return
        }
        location = ChatLocation(latitude: latitude, longitude: longitude, label: bauakte.title, address: bauakte.addressLine)
    }

    // MARK: Laden

    private func loadDetail() async {
        guard let client = model.active?.client else { return }
        if let fresh = try? await client.chatConversation(conversationId) { detail = fresh }
        await loadTeamsLink()
    }

    /// Teams-Verknüpfung der Bauakte zum Hinweis an der Eingabe (nur mit Teams-Anbindung und online; sonst Team „Baustellen“ bzw. nur Text).
    private func loadTeamsLink() async {
        guard teamsLink == nil, let bauakteId = detail?.bauakteId, let active = model.active, active.sync?.teams?.available == true else { return }
        teamsLink = try? await active.client.bauakteTeams(bauakteId).link
    }

    private func load(full: Bool) async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            let after = full ? nil : messages.last { $0.state != .queued }?.createdAt
            let page = try await client.chatPage(conversationId, limit: full ? max(50, min(messages.count, 200)) : 50, after: after)
            let hadUnread = page.items.contains { !$0.isMine(userId: userId) && !messages.map(\.id).contains($0.id) }
            if full {
                // Bereits nachgeladene ältere Nachrichten behalten.
                let oldest = page.items.first?.createdAt ?? .distantFuture
                let older = messages.filter { $0.createdAt < oldest }
                messages = older + page.items
                if older.isEmpty { hasMore = page.hasMore }
            } else {
                merge(page.items)
            }
            merge(chat?.confirmed.filter { $0.conversationId == conversationId || $0.conversationId == nil } ?? [])
            failure = nil
            if hadUnread || !loaded {
                try? await client.markChatRead(conversationId)
                await sync?.refreshChat()
            }
        } catch {
            if !loaded || error != .offline {
                failure = error == .offline ? "Keine Verbindung. Neue Nachrichten werden gesendet, sobald der Server erreichbar ist."
                                            : (error.serverMessage ?? error.message)
            }
        }
        loaded = true
    }

    private func merge(_ fresh: [ChatMessage]) {
        for message in fresh {
            if let index = messages.firstIndex(where: { $0.id == message.id }) {
                messages[index] = message
            } else {
                messages.append(message)
            }
        }
        messages.sort { $0.createdAt < $1.createdAt }
    }

    private func refreshMessage(_ id: UUID) async {
        guard let client = model.active?.client else { return }
        if let fresh = try? await client.chatMessage(id) {
            merge([fresh])
            if fresh.pinned != (detail?.pinned.contains { $0.id == id } ?? false) { await loadDetail() }
        }
    }

    private func loadOlder(proxy: ScrollViewProxy) async {
        guard hasMore, !loadingOlder, let client = model.active?.client, let first = messages.first else { return }
        loadingOlder = true
        defer { loadingOlder = false }
        do throws(APIError) {
            let page = try await client.chatPage(conversationId, limit: 50, before: first.createdAt)
            let known = Set(messages.map(\.id))
            messages = page.items.filter { !known.contains($0.id) } + messages
            hasMore = page.hasMore && !page.items.isEmpty
            proxy.scrollTo(first.id, anchor: .top)
        } catch {
            hasMore = false
            failure = error.serverMessage ?? error.message
        }
    }

    /// Zu einer Nachricht springen (Zitat, Suche, angeheftet) – ältere Seiten werden dafür nachgeladen.
    private func reveal(_ id: UUID) async {
        var rounds = 0
        while !messages.contains(where: { $0.id == id }), hasMore, rounds < 10, let client = model.active?.client, let first = messages.first {
            rounds += 1
            guard let page = try? await client.chatPage(conversationId, limit: 100, before: first.createdAt) else { break }
            let known = Set(messages.map(\.id))
            messages = page.items.filter { !known.contains($0.id) } + messages
            hasMore = page.hasMore && !page.items.isEmpty
        }
        if messages.contains(where: { $0.id == id }) {
            scrollTarget = id
        } else {
            toast = .error("Die Nachricht ist nicht mehr vorhanden.")
        }
    }

    private func flash(_ id: UUID) {
        highlight = id
        Task {
            try? await Task.sleep(for: .seconds(1.6))
            if highlight == id { withAnimation { highlight = nil } }
        }
    }

    // MARK: Senden und Ändern

    private func send() async {
        guard let chat, canSend else { return }
        if let editing {
            await saveEdit(editing)
            return
        }
        let text = ChatLimits.clean(draft) ?? ""
        dictation.stop()
        // Keine Anhänge mehr aus der App (ChatComposerPolicy); nur Text und ggf. Standort.
        let item = ChatOutboxItem(conversationId: conversationId, text: text, replyToId: replyTo?.id,
                                  replyToSender: replyTo?.senderName, replyToText: replyTo?.summary,
                                  mentionUserIds: ChatMentions.mentioned(in: text, members: detail?.members ?? []), location: location)
        draft = ""
        location = nil
        replyTo = nil
        chat.saveDraft("", for: conversationId)
        do {
            try await chat.enqueue(item, contents: [:])
            if let confirmed = chat.confirmed.last(where: { $0.clientMessageId == item.id }) { merge([confirmed]) }
            if chat.queued.contains(where: { $0.id == item.id && $0.failure == nil }) {
                failure = "Keine Verbindung. Die Nachricht wird gesendet, sobald der Server erreichbar ist."
            }
        } catch {
            toast = .error("Die Nachricht konnte auf dem Gerät nicht abgelegt werden.")
        }
    }

    private func saveEdit(_ message: ChatMessage) async {
        guard let client = model.active?.client, let text = ChatLimits.clean(draft) else { return }
        do throws(APIError) {
            let updated = try await client.editChatMessage(message.id, text: text)
            merge([updated])
            editing = nil
            draft = ""
            await restoreDraft()
        } catch {
            toast = .error(error.code == "EDIT_WINDOW_EXPIRED" || error.status == 409
                ? "Bearbeiten ist nur \(editWindow) Minuten nach dem Senden möglich." : (error.serverMessage ?? error.message))
        }
    }

    private func react(_ message: ChatMessage, _ emoji: String) async {
        guard let client = model.active?.client else { return }
        let isMine = message.reactions.first { $0.emoji == emoji }?.mine == true
        do throws(APIError) {
            merge([try await client.reactToChatMessage(message.id, emoji: isMine ? nil : emoji)])
        } catch {
            toast = .error(error.serverMessage ?? error.message)
        }
    }

    private func pin(_ message: ChatMessage) async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            merge([try await client.pinChatMessage(message.id, pinned: !message.pinned)])
            toast = message.pinned ? "Gelöst" : "Angeheftet"
        } catch {
            toast = .error(error.serverMessage ?? error.message)
        }
    }

    private func delete(_ message: ChatMessage) async {
        guard let client = model.active?.client else { return }
        do throws(APIError) {
            try await client.deleteChatMessage(message.id)
            await load(full: true)
        } catch {
            toast = .error(error.serverMessage ?? error.message)
        }
    }

    /// „Foto in Bauakte übernehmen“: Inhalt laden und wie ein eigenes Foto bzw. Dokument der Bauakte ablegen (verschlüsselt
    /// auf dem Gerät, Upload über die normale Synchronisation – auch offline).
    private func save(_ target: SaveTarget, to bauakte: Bauakte) async {
        guard let chat, let service = model.active?.service else { return }
        // Online: der Server übernimmt Foto bzw. Dokument direkt (mit Vorschauen, Kategorie „Chat“).
        if let client = model.active?.client {
            do throws(APIError) {
                try await client.copyChatAttachmentToBauakte(target.attachment.id, bauakteId: bauakte.id,
                                                             caption: target.message.text.isEmpty ? nil : target.message.text)
                sync?.localChangeMade()
                toast = "In „\(bauakte.title)“ übernommen"
                return
            } catch where error != .offline {
                toast = .error("Übernehmen nicht möglich: \(error.serverMessage ?? error.message)")
                return
            } catch {
                // Ohne Verbindung: auf dem Gerät ablegen, der Abgleich lädt später hoch.
            }
        }
        do {
            let data = try await chat.content(of: target.attachment)
            let sender = target.message.senderName.map { " von \($0)" } ?? ""
            if target.attachment.isPhoto {
                try await service.addPhoto(data, to: bauakte.id, capturedAt: target.message.createdAt,
                                           contentType: target.attachment.contentType == "image/png" ? "image/png" : "image/jpeg",
                                           caption: target.message.text.isEmpty ? "Aus dem Chat\(sender)" : target.message.text)
            } else {
                let name = (target.attachment.name as NSString).deletingPathExtension
                try await service.addDocument(data, title: name.isEmpty ? "Dokument aus dem Chat" : name, category: .other, to: bauakte.id,
                                              contentType: target.attachment.contentType)
            }
            sync?.localChangeMade()
            toast = "In „\(bauakte.title)“ übernommen"
        } catch {
            toast = .error("Übernehmen nicht möglich: \((error as? APIError)?.message ?? error.localizedDescription)")
        }
    }

    // MARK: Screenshot-Modus

    private func applyShotScene() {
        #if DEBUG
        switch shotScene {
        case "chat-verlauf":
            draft = "Passt, ich bringe die Rolle mit."
        case "chat-anhang":
            // Früher: Foto und PDF in der Eingabe. Jetzt: Hinweis auf Teams statt Anhang, Standort bleibt.
            location = ChatLocation(latitude: 48.3705, longitude: 10.8978, label: "Praxis Dr. Maier, Sanierung", address: "Altstadt 12, Augsburg")
            draft = "Zufahrt für morgen"
        case "chat-gruppe":
            Task {
                try? await Task.sleep(for: .milliseconds(600))
                showsInfo = true
            }
        case "chat-diktat":
            Task {
                try? await Task.sleep(for: .milliseconds(700))
                dictationBase = ""
                dictation.simulateListening("Estrich im Behandlungsraum zwei ist begehbar, CM-Messung mache ich morgen früh")
            }
        default: break
        }
        #endif
    }
}

struct SaveTarget: Identifiable {
    let message: ChatMessage
    let attachment: ChatAttachment
    var id: UUID { attachment.id }
}

struct ViewedAttachment: Identifiable {
    let message: ChatMessage
    let attachment: ChatAttachment
    var id: UUID { attachment.id }
}

/// Zitat bzw. Bearbeitung über dem Eingabefeld.
private struct ComposerBanner: View {
    let symbol: String
    let title: String
    let text: String
    let cancel: () -> Void

    var body: some View {
        HStack(spacing: Space.s) {
            RoundedRectangle(cornerRadius: 2).fill(Theme.accent).frame(width: 3)
            Image(systemName: symbol).foregroundStyle(Theme.accent)
            VStack(alignment: .leading, spacing: 0) {
                Text(title).font(Typo.labelStrong).foregroundStyle(Theme.accent)
                Text(text).font(Typo.meta).foregroundStyle(Theme.textSecondary).lineLimit(1)
            }
            Spacer()
            Button(action: cancel) { Image(systemName: "xmark.circle.fill").font(.title3).foregroundStyle(Theme.textTertiary) }
                .accessibilityLabel("Abbrechen")
        }
        .padding(.vertical, 2)
    }
}

/// „… schreibt“ mit drei ruhigen Punkten.
private struct TypingIndicator: View {
    let name: String

    var body: some View {
        HStack(spacing: Space.s) {
            HStack(spacing: 3) {
                ForEach(0..<3, id: \.self) { _ in Circle().fill(Theme.textTertiary).frame(width: 6, height: 6) }
            }
            .padding(.horizontal, Space.m)
            .padding(.vertical, 10)
            .background(Theme.surface, in: Capsule())
            .symbolEffect(.pulse)
            Text("\(name) schreibt …").font(Typo.label).foregroundStyle(Theme.textSecondary)
        }
        .accessibilityElement(children: .combine)
    }
}

import EstrichCore
import SwiftUI
import UIKit

/// Kalender abonnieren (iCal): geheime Abo-Adresse für einen oder mehrere sichtbare Kalender und auf Wunsch die eigenen
/// Einsätze. Andere Kalender-Apps (Apple Kalender, Outlook, Android) zeigen die Termine nur lesend. Die Adresse zeigt der
/// Server nur direkt nach dem Erzeugen; sie lässt sich teilen, kopieren, neu erzeugen und widerrufen.
struct CalendarFeedsView: View {
    let calendars: [CalendarInfo]
    let planningAvailable: Bool

    @Environment(AppModel.self) private var model
    @State private var feeds: [CalendarFeed] = []
    @State private var loading = true
    @State private var selected: Set<UUID> = []
    @State private var includePlanning = false
    @State private var label = ""
    @State private var fresh: CalendarFeed?
    @State private var error: String?
    @State private var busy = false
    @State private var rotating: CalendarFeed?
    @State private var revoking: CalendarFeed?

    var body: some View {
        List {
            Section {
                Text("Mit einer Abo-Adresse zeigt die Kalender-App auf dem Gerät (oder Outlook am Rechner) Ihre Termine an: nur lesend, mit etwas Verzögerung, drei Monate zurück und zwölf Monate voraus. Wer die Adresse kennt, sieht die Termine.")
                    .font(Typo.subhead)
                    .foregroundStyle(Theme.textSecondary)
            }
            if let error {
                Section {
                    Label(error, systemImage: "exclamationmark.triangle.fill").foregroundStyle(Theme.danger)
                }
            }
            if let fresh, let url = fresh.shareURL {
                Section {
                    Text(url.absoluteString)
                        .font(.footnote.monospaced())
                        .textSelection(.enabled)
                        .accessibilityIdentifier("calendarFeedUrl")
                    ShareLink(item: url, subject: Text("Kalender-Abo"), message: Text("Abo-Adresse für \(fresh.name)")) {
                        Label("Teilen", systemImage: "square.and.arrow.up")
                    }
                    .accessibilityIdentifier("calendarFeedShare")
                    Button {
                        UIPasteboard.general.string = url.absoluteString
                        error = nil
                    } label: {
                        Label("Adresse kopieren", systemImage: "doc.on.doc")
                    }
                    .accessibilityIdentifier("calendarFeedCopy")
                    if let subscribe = fresh.subscribeURL {
                        Link(destination: subscribe) { Label("In der Kalender-App abonnieren", systemImage: "calendar.badge.plus") }
                    }
                } header: {
                    Text("Neue Adresse für \(fresh.name)")
                } footer: {
                    Text("Die Adresse ist nur jetzt sichtbar. Bitte teilen oder kopieren und nicht an andere weitergeben.")
                }
            }
            Section {
                ForEach(calendars.filter(\.isActive)) { info in
                    Toggle(isOn: Binding(get: { selected.contains(info.id) }, set: { on in
                        if on { selected.insert(info.id) } else { selected.remove(info.id) }
                    })) {
                        VStack(alignment: .leading, spacing: 1) {
                            Text(info.name)
                            Text(info.kindText).font(Typo.meta).foregroundStyle(Theme.textSecondary)
                        }
                    }
                    .tint(Color(hexString: info.shownColor) ?? Theme.accent)
                }
                if planningAvailable {
                    Toggle("Meine Einsätze (Baustellenplanung)", isOn: $includePlanning)
                        .accessibilityIdentifier("calendarFeedPlanning")
                }
                FormTextField(title: "Bezeichnung", text: $label, prompt: "z. B. Handy", identifier: "calendarFeedLabel")
                Button {
                    Task { await create() }
                } label: {
                    Label("Adresse erzeugen", systemImage: "link.badge.plus")
                }
                .disabled(busy || !request.isValid)
                .accessibilityIdentifier("calendarFeedCreate")
            } header: {
                Text("Neue Abo-Adresse")
            }
            Section {
                if feeds.isEmpty, !loading {
                    Text("Noch keine Abo-Adresse angelegt.").foregroundStyle(Theme.textSecondary)
                }
                ForEach(feeds) { feed in
                    VStack(alignment: .leading, spacing: 2) {
                        Text(feed.name).font(Typo.bodyStrong)
                        if feed.label != nil { Text(feed.contents).font(Typo.meta).foregroundStyle(Theme.textSecondary) }
                        Text(feed.lastAccessAt.map { "Zuletzt abgerufen \($0.shortStamp)" } ?? "Noch nicht abgerufen")
                            .font(Typo.meta).foregroundStyle(Theme.textSecondary)
                    }
                    .swipeActions(edge: .trailing) {
                        Button("Widerrufen", role: .destructive) { revoking = feed }
                        Button("Neue Adresse") { rotating = feed }.tint(Theme.accent)
                    }
                    .contextMenu {
                        Button("Neue Adresse erzeugen", systemImage: "arrow.clockwise") { rotating = feed }
                        Button("Widerrufen", systemImage: "trash", role: .destructive) { revoking = feed }
                    }
                }
            } header: {
                Text("Ihre Abo-Adressen")
            } footer: {
                Text("Neue Adresse: die bisherige gilt sofort nicht mehr. Widerrufen: Abonnements erhalten keine Termine mehr.")
            }
        }
        .listStyle(.insetGrouped)
        .pageTitle("Kalender abonnieren")
        .navigationBarTitleDisplayMode(.inline)
        .overlay { if loading { ProgressView() } }
        .task { await load() }
        .refreshable { await load() }
        .confirmationDialog("Neue Adresse erzeugen?", isPresented: Binding(get: { rotating != nil }, set: { if !$0 { rotating = nil } }),
                            titleVisibility: .visible, presenting: rotating) { feed in
            Button("Neu erzeugen") { Task { await rotate(feed) } }
        } message: { feed in
            Text("Die bisherige Adresse für \(feed.name) gilt sofort nicht mehr. Abonnements müssen mit der neuen Adresse neu eingerichtet werden.")
        }
        .confirmationDialog("Adresse widerrufen?", isPresented: Binding(get: { revoking != nil }, set: { if !$0 { revoking = nil } }),
                            titleVisibility: .visible, presenting: revoking) { feed in
            Button("Widerrufen", role: .destructive) { Task { await revoke(feed) } }
        } message: { feed in
            Text("Abonnements von \(feed.name) erhalten danach keine Termine mehr.")
        }
        .onAppear {
            if selected.isEmpty, let own = calendars.first(where: { $0.kind == "personal" && $0.access == "manage" }) { selected = [own.id] }
        }
    }

    private var request: CalendarFeedRequest {
        CalendarFeedRequest(calendarIds: calendars.filter { selected.contains($0.id) }.map(\.id), includePlanning: planningAvailable && includePlanning,
                            name: label)
    }

    private func load() async {
        guard let client = model.active?.client else { return }
        do {
            feeds = try await client.calendarFeeds()
            error = nil
        } catch {
            self.error = error.message
        }
        loading = false
    }

    private func create() async {
        guard let client = model.active?.client, request.isValid else { return }
        busy = true
        defer { busy = false }
        do {
            fresh = try await client.createCalendarFeed(request)
            label = ""
            error = nil
            await load()
        } catch {
            self.error = error.message
        }
    }

    private func rotate(_ feed: CalendarFeed) async {
        guard let client = model.active?.client else { return }
        do {
            fresh = try await client.rotateCalendarFeed(feed.id)
            await load()
        } catch {
            self.error = error.message
        }
    }

    private func revoke(_ feed: CalendarFeed) async {
        guard let client = model.active?.client else { return }
        do {
            try await client.revokeCalendarFeed(feed.id)
            if fresh?.id == feed.id { fresh = nil }
            await load()
        } catch {
            self.error = error.message
        }
    }
}

import EstrichCore
import SwiftUI

/// Bereich „Planung“ auf dem iPad: Disposition und Meine Woche unter einem Dach, Wechsel in der Kopfzeile.
struct PadPlanningView: View {
    enum Mode: Hashable {
        case dispatch, week
    }

    let canPlan: Bool
    @Environment(\.shotScene) private var shotScene
    @State private var chosen: Mode?

    private var mode: Mode {
        if let chosen { return chosen }
        return shotScene == "woche" ? .week : .dispatch
    }

    var body: some View {
        NavigationStack {
            Group {
                switch mode {
                case .dispatch: DispatchView(isPadRoot: canPlan)
                case .week: MyWeekView()
                }
            }
            .toolbar {
                // Wer plant, findet „Meine Woche“ als Kachel auf der Startseite.
                if !canPlan { ToolbarItem(placement: .principal) {
                    SegmentPicker("Planung", selection: Binding(get: { mode }, set: { chosen = $0 })) {
                        Text(canPlan ? "Disposition" : "Wer fährt wohin").tag(Mode.dispatch)
                        Text("Meine Woche").tag(Mode.week)
                    }
                    .frame(width: 300)
                    .accessibilityIdentifier("planningMode")
                } }
            }
            .navigationDestination(for: HomeRoute.self) { HomeRoutePage(route: $0) }
        }
    }
}

/// Liste links, gewählte Unterhaltung rechts.
struct PadChatView: View {
    @State private var target: ChatListView.Target?

    var body: some View {
        PadSplit(selection: $target) {
            NavigationStack {
                ChatListView(target: $target, isTab: true)
                    .rootToolbar()
            }
        } detail: {
            NavigationStack {
                if let target {
                    ChatConversationView(conversationId: target.id, title: target.title, kind: target.kind, focusMessage: target.message)
                } else {
                    ContentUnavailableView("Unterhaltung wählen", systemImage: "bubble.left.and.bubble.right",
                                           description: Text("Links eine Unterhaltung antippen."))
                        .pageTitle("")
                }
            }
            .id(target)
        }
    }
}

/// Liste links, gewählte Anfrage rechts.
struct PadInquiryView: View {
    @State private var target: UUID?

    var body: some View {
        PadSplit(selection: $target) {
            NavigationStack { InquiryListView(target: $target) }
        } detail: {
            NavigationStack {
                if let target {
                    InquiryDetailView(inquiryId: target)
                } else {
                    ContentUnavailableView("Anfrage wählen", systemImage: "envelope.open", description: Text("Links eine Anfrage antippen."))
                        .pageTitle("")
                }
            }
            .id(target)
        }
    }
}

/// Seite zu einem Ziel aus „Start“, „Heute“ und „Planung“.
struct HomeRoutePage: View {
    let route: HomeRoute
    @Environment(AppModel.self) private var model

    var body: some View {
        switch route {
        case let .bauakte(id): BauakteDetailView(bauakteId: id)
        case .tasks: MyTasksView()
        case .week: MyWeekView()
        case .sync: if let sync = model.active?.sync { SyncView(sync: sync) }
        case .dispatch: DispatchView()
        case .inbox: NotificationInboxView()
        case .chat: ChatListView()
        case .approvals: AbsenceOverviewView(opensApprovals: true)
        case .timesheets: TimesheetAreaView()
        case .calendar: CalendarView()
        case .material: MaterialOverviewView()
        case .inquiries: InquiryListView()
        case .absences: AbsenceOverviewView()
        case .fuel: FuelReceiptsView()
        case .tickets: MyTicketsView()
        }
    }
}

import EstrichCore
import SwiftUI

/// Arbeitsbeginn bzw. Abschluss im Bautagebuch festhalten (zuerst auf dem Gerät) und die Uhrzeit merken; für „Heute“.
enum SiteVisitRecorder {
    /// Gemerkter Besuch (bei Erfolg) und Rückmeldung; ohne Sitzung beides `nil`.
    @MainActor
    static func record(_ proposal: VisitProposal, model: AppModel) async -> (visit: SiteVisit?, banner: BannerMessage?) {
        guard let service = model.active?.service, let store = model.active?.sync?.store else { return (nil, nil) }
        do throws(SiteRecordError) {
            try await service.addDiaryEntry(NewDiaryEntry(day: CalendarDay.string(proposal.time), text: proposal.text), to: proposal.bauakteId)
        } catch {
            return (nil, BannerMessage.error(error.message))
        }
        let visitStore = SiteVisitStore(store: store)
        let visit = proposal.isArrival ? await visitStore.markArrived(proposal.bauakteId, at: proposal.time)
                                       : await visitStore.markFinished(proposal.bauakteId, at: proposal.time)
        model.active?.sync?.localChangeMade()
        return (visit, BannerMessage.success("Im Bautagebuch festgehalten"))
    }
}

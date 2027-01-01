import EstrichCore
import SwiftUI

/// Daten der Akkordpflege: alle übergebenen und gepflegten Stundenzettel eines Monats. Gespeichert wird nacheinander und immer auf den
/// neuesten Stand eines Stundenzettels, damit schnelle Eingaben auf dem iPad sich nicht überholen.
@Observable
@MainActor
final class PieceworkModel {
    var month = TimesheetMonth.standard(today: .now)
    private(set) var sheets: [Timesheet] = []
    private(set) var failure: APIError?
    private(set) var isLoaded = false
    private(set) var isSaving = false
    var toast: BannerMessage?

    /// Eingebaute Fläche laut Tagesbericht, Schlüssel „Bauakte|Tag“.
    private var reportedAreas: [String: Double] = [:]
    @ObservationIgnored private var client: AuthorizedClient?
    @ObservationIgnored private var service: BauakteService?
    @ObservationIgnored private var last: Task<Bool, Never>?

    // MARK: Listen

    /// Liegt in der Akkordpflege und darf von dieser Person bearbeitet werden.
    var open: [Timesheet] { sheets.filter { $0.status == .piecework } }
    var done: [Timesheet] { sheets.filter { $0.status == .pieceworkDone } }
    var siteDays: [PieceworkSiteDay] { PieceworkCare.siteDays(open) }

    func sheet(_ id: UUID) -> Timesheet? { sheets.first { $0.id == id } }

    func siteDay(_ id: String) -> PieceworkSiteDay? { siteDays.first { $0.id == id } }

    func rows(_ sheet: Timesheet) -> [TimesheetRow] { TimesheetEditing.rows(sheet) }

    func summary(_ sheet: Timesheet) -> PieceworkSummary { PieceworkCare.summary(rows(sheet), rate: sheet.pieceRate) }

    /// Kolleginnen und Kollegen auf derselben Baustelle am selben Tag.
    func colleagues(of sheet: Timesheet, on row: TimesheetRow) -> [Timesheet] {
        guard let key = PieceworkCare.siteKey(row) else { return [] }
        return open.filter { other in
            other.id != sheet.id && rows(other).contains { $0.date == row.date && $0.minutes > 0 && PieceworkCare.siteKey($0) == key }
        }
    }

    func reportedArea(_ row: TimesheetRow) -> Double? {
        row.bauakteId.flatMap { reportedAreas[Self.reportKey($0, row.date)] }
    }

    // MARK: Laden

    func load(using app: AppModel) async {
        client = app.active?.client
        service = app.active?.service
        guard let client else {
            failure = .offline
            return
        }
        let wanted = month
        do throws(APIError) {
            let items = try await client.timesheets(wanted).filter { $0.status == .piecework || $0.status == .pieceworkDone }
            let ids = items.compactMap(\.timesheetId)
            let loaded = await withTaskGroup(of: Timesheet?.self) { group in
                for id in ids { group.addTask { try? await client.timesheet(id) } }
                var result: [Timesheet] = []
                for await sheet in group { if let sheet { result.append(sheet) } }
                return result
            }
            // Inzwischen ein anderer Monat gewählt: Ergebnis verwerfen.
            guard wanted == month, !Task.isCancelled else { return }
            sheets = loaded.sorted { $0.employeeName.localizedStandardCompare($1.employeeName) == .orderedAscending }
            failure = nil
            isLoaded = true
            if loaded.count < ids.count { toast = .warning("Einige Stundenzettel konnten nicht geladen werden. Bitte laden Sie die Seite neu.") }
        } catch {
            guard wanted == month, !Task.isCancelled else { return }
            if isLoaded { toast = .error(error.message) } else { failure = error }
            return
        }
        // Eigenständig: Ein schneller Wechsel zur nächsten Seite soll das Nachladen nicht abbrechen.
        Task { await loadReports() }
    }

    func change(to month: TimesheetMonth) {
        self.month = month
        sheets = []
        isLoaded = false
        failure = nil
    }

    private func loadReports() async {
        guard let service else { return }
        var areas: [String: Double] = [:]
        let ids = Set(open.flatMap { $0.days.compactMap(\.bauakteId) })
        for id in ids {
            guard let entries = try? await service.diary(of: id) else { continue }
            for entry in entries {
                let area = entry.journal.work.compactMap(\.areaSquareMeters).reduce(0, +)
                if area > 0 { areas[Self.reportKey(id, entry.day), default: 0] += area }
            }
        }
        reportedAreas = areas
    }

    private static func reportKey(_ bauakteId: UUID, _ day: String) -> String { "\(bauakteId.uuidString)|\(day)" }

    // MARK: Sichern

    /// Tage eines Stundenzettels sichern; `rate` setzt den Akkordsatz des Monats.
    @discardableResult
    func save(_ id: UUID, entries: [String: PieceworkEntry], rate: Double? = nil) async -> Bool {
        let previous = last
        let task = Task { () -> Bool in
            _ = await previous?.value
            return await self.store(id, entries: entries, rate: rate)
        }
        last = task
        return await task.value
    }

    private func store(_ id: UUID, entries: [String: PieceworkEntry], rate: Double?) async -> Bool {
        guard let client, let sheet = sheet(id) else { return false }
        isSaving = true
        defer { isSaving = false }
        let rows = PieceworkCare.apply(entries, to: TimesheetEditing.rows(sheet))
        let request: TimesheetSaveRequest
        do throws(TimesheetInputError) {
            request = try TimesheetEditing.saveRequest(sheet, rows: rows, pieceRateText: rate.map { TimesheetMath.number($0) })
        } catch {
            toast = .error(error.message)
            return false
        }
        do throws(APIError) {
            replace(try await client.saveTimesheet(id, request))
            return true
        } catch {
            toast = .error(error == .offline ? "Keine Verbindung zum Server. Bitte sichern Sie, sobald eine Verbindung besteht." : error.message)
            // Neuer Stand vom Server, damit ein zweiter Versuch gelingt.
            if let fresh = try? await client.timesheet(id) { replace(fresh) }
            return false
        }
    }

    /// Dieselben Angaben bei mehreren Personen sichern; `true` nur, wenn alle gespeichert sind.
    func saveAll(date: String, entries: [(id: UUID, entry: PieceworkEntry)]) async -> Bool {
        var complete = true
        for item in entries {
            let isSaved = await save(item.id, entries: [date: item.entry])
            if !isSaved { complete = false }
        }
        return complete
    }

    /// Fertig: zurück an das Büro.
    func finish(_ id: UUID) async -> Bool {
        _ = await last?.value
        guard let client else { return false }
        isSaving = true
        defer { isSaving = false }
        do throws(APIError) {
            replace(try await client.timesheetWorkflow(id, action: .return))
            toast = BannerMessage(kind: .success, text: TimesheetAction.return.doneText)
            return true
        } catch {
            toast = .error(error.message)
            return false
        }
    }

    private func replace(_ sheet: Timesheet) {
        if let index = sheets.firstIndex(where: { $0.id == sheet.id }) { sheets[index] = sheet }
    }
}

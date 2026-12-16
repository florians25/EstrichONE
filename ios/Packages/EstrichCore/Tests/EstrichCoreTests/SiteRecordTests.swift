import Foundation
#if canImport(CryptoKit)
import CryptoKit
#else
import Crypto
#endif
import Testing
@testable import EstrichCore

@Suite("Bautagebuch und Prüfungen", .serialized)
struct SiteRecordTests {
    private let userId = UUID.v7()

    private func makeService(server: SimulatedSyncServer) throws -> (BauakteService, SyncEngine) {
        let directory = FileManager.default.temporaryDirectory.appending(path: "site-\(UUID().uuidString)")
        let key = SymmetricKey(size: .bits256)
        let store = LocalStore(database: try EncryptedDatabase(url: directory.appending(path: "data.sealed"), key: key, migrations: LocalStore.schema))
        let files = FileVault(directory: directory.appending(path: "files"), key: key)
        return (BauakteService(store: store, files: files, userId: userId), SyncEngine(store: store, transport: server, files: files))
    }

    @Test("Bautagebuch: offline erfasst, neuester Tag zuerst, Operation diary.create")
    func diary() async throws {
        let server = SimulatedSyncServer()
        let (service, engine) = try makeService(server: server)
        let bauakte = try await service.create(NewBauakte(title: "Halle"))

        await #expect(throws: SiteRecordError.textRequired) { try await service.addDiaryEntry(NewDiaryEntry(day: "2026-10-20", text: " "), to: bauakte) }
        let older = try await service.addDiaryEntry(NewDiaryEntry(day: "2026-10-19", text: "Randdämmung gestellt"), to: bauakte)
        let newer = try await service.addDiaryEntry(NewDiaryEntry(day: "2026-10-20", text: "Estrich eingebracht", weather: .rain,
                                                                  temperatureCelsius: 9, workersPresent: 3), to: bauakte)

        let entries = try await service.diary(of: bauakte)
        #expect(entries.map(\.id) == [newer, older])
        #expect(entries.first?.weather == .rain && entries.first?.temperatureCelsius == 9 && entries.first?.workersPresent == 3)
        #expect(try await service.store.operations().filter { $0.entityType == .diaryEntry }.map(\.type) == ["diary.create", "diary.create"])

        _ = await engine.synchronize()
        #expect(server.entity(newer)?["temperatureCelsius"]?.number == 9)
    }

    @Test("Bautagebuch mit Fotos und Videos: Verknüpfung lokal und im Auftrag an den Server, Obergrenze")
    func diaryWithMedia() async throws {
        let server = SimulatedSyncServer()
        let (service, engine) = try makeService(server: server)
        let bauakte = try await service.create(NewBauakte(title: "Halle"))
        let photo = UUID(), video = UUID()
        let id = try await service.addDiaryEntry(NewDiaryEntry(day: "2026-10-20", text: "Estrich eingebracht",
                                                               photoFileIds: [photo, photo], videoFileIds: [video]), to: bauakte)
        let local = try #require(try await service.diary(of: bauakte).first { $0.id == id })
        #expect(local.photoFileIds == [photo] && local.videoFileIds == [video])
        _ = await engine.synchronize()
        #expect(server.entity(id)?["videoFileIds"]?.array?.compactMap { $0.string?.lowercased() } == [video.uuidString.lowercased()])

        let plain = try await service.addDiaryEntry(NewDiaryEntry(day: "2026-10-21", text: "Folie verlegt"), to: bauakte)
        let payload = try #require(try await service.store.operations().first { $0.entityId == plain }?.payload)
        #expect(payload["videoFileIds"] == nil && payload["photoFileIds"] == nil, "ohne Medien keine neuen Felder (ältere Server)")

        await #expect(throws: SiteRecordError.tooManyMedia) {
            try await service.addDiaryEntry(NewDiaryEntry(day: "2026-10-21", text: "Zu viele Videos",
                                                          videoFileIds: (0...NewDiaryEntry.maxVideos).map { _ in UUID() }), to: bauakte)
        }
    }

    @Test("Bautagebuch erweitert: Personal, Leistungen, Behinderung, Baustellenwerte, Unterschrift; ohne Text erlaubt")
    func diaryJournal() async throws {
        let server = SimulatedSyncServer()
        let (service, engine) = try makeService(server: server)
        let bauakte = try await service.create(NewBauakte(title: "EFH"))
        var input = NewDiaryEntry(day: "2026-12-10", text: "")
        input.journal.staff = [DiaryStaff(name: "Max Demo", hours: 8.5), DiaryStaff(name: "  ")]
        input.journal.work = [DiaryWork(room: "Wohnen EG", areaSquareMeters: 32.5, screedType: "CT-C25-F4", thicknessMm: 65)]
        input.journal.hindrances = "Fenster im OG offen"
        input.journal.hindranceNotice = true
        input.journal.precipitation = .light
        input.journal.values = ["estrichTemperatur": .number(12.5), "leer": .string(" ")]
        input.signaturePng = Data([0x89, 0x50, 0x4E, 0x47])
        input.signerName = "Max Demo"
        let id = try await service.addDiaryEntry(input, to: bauakte)

        let payload = try #require(try await service.store.operations().first { $0.entityId == id }?.payload)
        #expect(payload["staff"]?.array?.count == 1, "Zeilen ohne Namen entfallen")
        #expect(payload["work"]?.array?.first?["areaSquareMeters"]?.number == 32.5)
        #expect(payload["hindranceNotice"]?.bool == true && payload["precipitation"]?.string == "light")
        #expect(payload["values"]?.object?.keys.sorted() == ["estrichTemperatur"])
        #expect(payload["signature"]?["name"]?.string == "Max Demo" && payload["signature"]?["png"]?.string == "iVBORw==")

        let local = try #require(try await service.diary(of: bauakte).first { $0.id == id })
        #expect(local.journal.staff.map(\.name) == ["Max Demo"] && local.journal.totalArea == 32.5)
        #expect(local.hasHindrance && local.hasSignature && local.signedByName == "Max Demo")
        _ = await engine.synchronize()
        #expect(server.entity(id)?["hindrances"]?.string == "Fenster im OG offen")

        let empty = NewDiaryEntry(day: "2026-12-10", text: " ")
        await #expect(throws: SiteRecordError.textRequired) { try await service.addDiaryEntry(empty, to: bauakte) }
    }

    @Test("Tagesbericht: drei Texte, höchstens drei Kurzfragen mit Nachfrage bei Ja, neuestes Noch zu tun")
    func quickDiaryReport() async throws {
        let schema: JSONValue = .object(["key": "bautagebuch", "keyFields": .array(["besenrein", "fehlt", "behinderung", "notiz", "menge", "auswahl"]),
                                         "groups": .array([
            .object(["key": "kurzfragen", "label": "Kurzfragen", "fields": .array([
                .object(["key": "besenrein", "label": "Besenrein?", "type": "boolean"]),
                .object(["key": "behinderung", "label": "Behinderungen?", "type": "boolean"]),
                .object(["key": "behinderungText", "label": "Welche?", "type": "text", "showIf": "behinderung"]),
                .object(["key": "notiz", "label": "Notiz", "type": "textarea"]),
                .object(["key": "menge", "label": "Menge", "type": "number"]),
                .object(["key": "auswahl", "label": "Auswahl", "type": "select"]),
            ])]),
        ])])
        let form = try #require(DiaryForm(schema, objectType: nil))
        #expect(form.questions.map(\.field.key) == ["besenrein", "behinderung", "menge"])
        #expect(form.questions[1].followUps.map(\.key) == ["behinderungText"])
        #expect(DiaryForm.standard.questions.isEmpty)

        let server = SimulatedSyncServer()
        let (service, _) = try makeService(server: server)
        let bauakte = try await service.create(NewBauakte(title: "EFH"))
        var input = NewDiaryEntry(day: "2026-12-09", text: "Estrich EG")
        input.journal.openTasks = "OG vorbereiten"
        input.journal.remarks = "Bauherr vor Ort"
        let id = try await service.addDiaryEntry(input, to: bauakte)
        let payload = try #require(try await service.store.operations().first { $0.entityId == id }?.payload)
        #expect(payload["openTasks"]?.string == "OG vorbereiten" && payload["remarks"]?.string == "Bauherr vor Ort")
        #expect(DiaryEntry.latestOpenTasks(try await service.diary(of: bauakte))?.id == id)
        _ = try await service.addDiaryEntry(NewDiaryEntry(day: "2026-12-10", text: "Estrich OG"), to: bauakte)
        #expect(DiaryEntry.latestOpenTasks(try await service.diary(of: bauakte)) == nil)
    }

    @Test("Tagesbericht: Felder, Beschriftungen und Textbausteine aus den Stammdaten, ohne Einstellung die Vorgabe")
    func dailyReportConfig() throws {
        // Ohne Einstellung (älterer Server): drei Texte mit Fotos und Videos, die bisherigen Textbausteine.
        let standard = DailyReport.standard
        #expect(DiaryForm.standard.dailyReport == standard)
        #expect(DailyReport.Key.allCases.filter(standard.isVisible) == [.text, .media, .openTasks, .remarks])
        #expect(standard.field(.text).label == "Was wurde gemacht?" && standard.field(.text).required)
        #expect(standard.phrases == DailyReport.defaultPhrases)
        #expect(DailyReport(.object([:])) == standard)

        let schema: JSONValue = .object(["key": "bautagebuch", "groups": .array([]), "dailyReport": .object([
            "fields": .array([
                .object(["key": "text", "visible": false, "required": false, "label": "Tätigkeiten heute", "placeholder": "Kurz und knapp"]),
                .object(["key": "media", "visible": true, "required": true, "label": "Fotos"]),
                .object(["key": "remarks", "visible": false, "required": true, "label": "Sonstiges"]),
                .object(["key": "hindrances", "visible": true, "required": true, "label": "  "]),
                .object(["key": "unbekannt", "visible": true, "required": true, "label": "Neu"]),
            ]),
            "phrases": .array(["Folie verlegt", " ", "folie verlegt", "Heizestrich eingebracht"]),
        ])])
        let report = try #require(DiaryForm(schema, objectType: nil)).dailyReport
        // „Was wurde gemacht?“ bleibt sichtbar und Pflicht, ausgeblendete Felder sind nie Pflicht, leere Beschriftung = Vorgabe.
        #expect(report.field(.text) == DailyReport.Field(key: .text, visible: true, required: true, label: "Tätigkeiten heute", placeholder: "Kurz und knapp"))
        #expect(report.field(.remarks).visible == false && report.field(.remarks).required == false)
        #expect(report.field(.hindrances).label == "Behinderungen" && report.field(.hindrances).visible)
        #expect(report.field(.openTasks) == standard.field(.openTasks))
        #expect(report.phrases == ["Folie verlegt", "Heizestrich eingebracht"])
        #expect(DailyReport(.object(["phrases": .array([])])).phrases.isEmpty)

        var journal = DiaryJournal()
        journal.hindrances = "  "
        #expect(report.missingRequired(text: " ", mediaCount: 0, journal: journal, weather: nil) == ["Tätigkeiten heute", "Fotos", "Behinderungen"])
        journal.hindrances = "Zufahrt gesperrt"
        #expect(report.missingRequired(text: "Estrich EG", mediaCount: 2, journal: journal, weather: nil).isEmpty)
    }

    @Test("Bautagebuch: Formular aus den Stammdaten (aktiv, Objektart), Vorbelegung aus der Planung, Stunden mit Pause")
    func diaryFormAndPrefill() throws {
        let schema: JSONValue = .object(["key": "bautagebuch", "groups": .array([
            .object(["key": "tag", "label": "Tag", "fields": .array([
                .object(["key": "weather", "label": "Wetter", "type": "section", "required": true]),
                .object(["key": "visitors", "label": "Besucher", "type": "section", "inactive": true]),
            ])]),
            .object(["key": "werte", "label": "Baustellenwerte", "fields": .array([
                .object(["key": "estrichTemperatur", "label": "Estrichtemperatur", "type": "number", "unit": "°C"]),
                .object(["key": "fenster", "label": "Fenster eingebaut", "type": "boolean", "objectTypes": .array(["efh"])]),
                .object(["key": "unbekannt", "label": "Neu", "type": "signaturePad"]),
            ])]),
        ])])
        let form = try #require(DiaryForm(schema, objectType: "mfh"))
        #expect(form.sections == [.weather])
        #expect(form.fields.map(\.key) == ["estrichTemperatur"])
        #expect(try #require(DiaryForm(schema, objectType: "efh")).fields.map(\.key) == ["estrichTemperatur", "fenster"])
        #expect(form.missingRequired(text: "", weather: nil, journal: DiaryJournal(), hasSignature: false) == ["Wetter"])
        // Vorgabe ohne Formular: Materialeingang und Wetter haben geringe Priorität und stehen als eigene Gruppen am Ende.
        #expect(DiaryForm.standard.groups.suffix(2).map(\.key) == ["material", "wetter"])
        #expect(DiaryForm.standard.groups.first?.items.count == 1)

        #expect(DiaryJournal.workHours(start: "07:00:00", end: "16:00:00") == 8.5)
        #expect(DiaryJournal.workHours(start: "06:30", end: "16:00") == 8.75)
        #expect(DiaryJournal.workHours(start: "07:00", end: "12:00") == 5)
        #expect(DiaryJournal.workHours(start: "16:00", end: "07:00") == nil)

        let site = UUID(), other = UUID(), max = UUID()
        let json = """
        {"from":"2026-12-10","to":"2026-12-10","assignments":[
          {"id":"\(UUID())","day":"2026-12-10","startTime":"07:00:00","endTime":"16:00:00","activity":"Estrich","bauakteId":"\(site)",
           "bauakteNumber":null,"bauakteTitle":"EFH","bauakteAddress":null,"crewName":"Kolonne Nord",
           "people":[{"id":"\(max)","name":"Max Demo"}],"resources":[{"id":"\(UUID())","name":"Estrichpumpe","kind":"machine"}],"notes":null,"warnings":[]},
          {"id":"\(UUID())","day":"2026-12-10","startTime":"13:00:00","activity":"CM","bauakteId":"\(other)",
           "bauakteNumber":null,"bauakteTitle":"Halle","bauakteAddress":null,"crewName":null,
           "people":[{"id":"\(UUID())","name":"Andere Baustelle"}],"resources":[],"notes":null,"warnings":[]}]}
        """
        let range = try JSONCoding.decoder.decode(PlanningRange.self, from: Data(json.utf8))
        let prefill = DiaryJournal.prefill(from: range.assignments, day: "2026-12-10", bauakteId: site)
        #expect(prefill.staff.map(\.name) == ["Max Demo"] && prefill.staff.first?.hours == 8.5 && prefill.staff.first?.userId == max)
        #expect(prefill.equipment == ["Estrichpumpe"] && prefill.crew == "Kolonne Nord" && prefill.startTime == "07:00:00")
    }

    @Test("CM-Messung: Belegreife sofort lokal, Grenzwerte wie auf dem Server")
    func cmMeasurement() async throws {
        let (service, _) = try makeService(server: SimulatedSyncServer())
        let bauakte = try await service.create(NewBauakte(title: "EFH"))

        await #expect(throws: SiteRecordError.locationRequired) {
            try await service.addCmMeasurement(to: bauakte, location: " ", binder: .cement, heated: false, thicknessMm: 65, measuredCmPercent: 1.5)
        }
        await #expect(throws: SiteRecordError.invalidMeasurement) {
            try await service.addCmMeasurement(to: bauakte, location: "Bad", binder: .cement, heated: false, thicknessMm: 65, measuredCmPercent: 25)
        }
        try await service.addCmMeasurement(to: bauakte, location: "Bad", binder: .cement, heated: true, thicknessMm: 65, measuredCmPercent: 1.9)

        let measurement = try #require(try await service.inspections(of: bauakte).first)
        #expect(measurement.kind == .cmMeasurement)
        #expect(measurement.limitCmPercent == 1.8)
        #expect(measurement.isReadyForCovering == false)
        #expect(ScreedBinderKind.calciumSulfate.limit(heated: false) == 0.5)
    }

    @Test("Erstbegehung: „nicht notwendig“ nur mit Begründung; Prüfpunkte und Fotos werden gesendet")
    func initialInspection() async throws {
        let server = SimulatedSyncServer()
        let (service, engine) = try makeService(server: server)
        let bauakte = try await service.create(NewBauakte(title: "EFH"))

        await #expect(throws: SiteRecordError.reasonRequired) {
            try await service.addInitialInspection(to: bauakte, notRequired: true, checks: [:], photoFileIds: [], remarks: nil)
        }
        await #expect(throws: SiteRecordError.checksRequired) {
            try await service.addInitialInspection(to: bauakte, notRequired: false, checks: [:], photoFileIds: [], remarks: nil)
        }
        let photo = UUID.v7()
        let id = try await service.addInitialInspection(to: bauakte, notRequired: false,
                                                        checks: [.substrate: .ok, .edgeInsulation: .notOk], photoFileIds: [photo],
                                                        remarks: "Randdämmung fehlt im Bad",
                                                        notes: "  Heizkreis Bad undicht.\nKunde informiert, Termin Installateur Mo.  ")
        let local = try #require(try await service.inspections(of: bauakte).first)
        #expect(local.hasDefects)
        #expect(local.notes == "Heizkreis Bad undicht.\nKunde informiert, Termin Installateur Mo.")
        #expect(local.photoFileIds == [photo])

        _ = await engine.synchronize()
        #expect(server.entity(id)?["checks"]?["edgeInsulation"]?.string == "notOk")
        #expect(server.entity(id)?["kind"]?.string == "initialInspection")
        #expect(server.entity(id)?["notes"]?.string?.contains("\n") == true)
    }

    @Test("Bereich Erstbegehung: offen, geplant (Einsatz „Erstbegehung“), durchgeführt mit Protokollen und Fotos")
    func initialInspectionOverview() async throws {
        let (service, _) = try makeService(server: SimulatedSyncServer())
        let id = try await service.create(NewBauakte(title: "EFH Termin"))
        let bauakte = try #require(try await service.bauakte(id))
        func assignment(_ kind: String?, day: String, activity: String = "Erstbegehung", of akte: UUID? = nil) throws -> Assignment {
            var json: [String: Any] = [
                "id": UUID.v7().uuidString, "day": day, "startTime": "08:00:00", "activity": activity, "bauakteId": (akte ?? id).uuidString,
                "bauakteTitle": "EFH Termin", "crewName": "Kolonne Nord", "people": [["id": UUID.v7().uuidString, "name": "Max Huber"]],
                "resources": [], "warnings": [],
            ]
            if let kind { json["kind"] = kind }
            return try JSONDecoder().decode(Assignment.self, from: JSONSerialization.data(withJSONObject: json))
        }
        let screed = try assignment("screed", day: "2026-11-20", activity: "Estrich einbringen")
        let past = try assignment("initialInspection", day: "2026-11-01")
        let other = try assignment("initialInspection", day: "2026-11-18", of: UUID.v7())
        #expect(InitialInspectionOverview(bauakte: bauakte, inspections: [], assignments: [screed, past, other], today: "2026-11-12").status == .open)

        let planned = try assignment("initialInspection", day: "2026-11-19")
        let overview = InitialInspectionOverview(bauakte: bauakte, inspections: [], assignments: [screed, planned], today: "2026-11-12")
        #expect(overview.status == .planned && overview.status.title == "Geplant")
        #expect(overview.appointment?.id == planned.id)
        let text = InitialInspectionOverview.appointmentText(planned)
        #expect(text.contains("19.11.2026, 08:00, Kolonne Nord, Max Huber"), "\(text)")
        // Ältere Server ohne Terminart: Tätigkeit „Erstbegehung“ zählt.
        #expect(try assignment(nil, day: "2026-11-19").isInitialInspection)
        #expect(try !assignment(nil, day: "2026-11-19", activity: "Estrich").isInitialInspection)

        let photo = UUID.v7()
        _ = try await service.addInitialInspection(to: id, notRequired: false, checks: [.substrate: .ok], photoFileIds: [photo], remarks: nil)
        let done = InitialInspectionOverview(bauakte: bauakte, inspections: try await service.inspections(of: id), assignments: [planned],
                                             today: "2026-11-12")
        #expect(done.status == .done && done.status.title == "Durchgeführt")
        #expect(done.protocols.count == 1 && done.photoIds == [photo])
        #expect(InitialInspectionOverview.Status.waived.title == "Nicht erforderlich")
    }

    @Test("Abnahme: Ergebnis Pflicht, Vorbehalt nur mit Mangel oder Notiz, Mängel als Aufgaben mit Frist vor dem Protokoll gesendet")
    func acceptance() async throws {
        let server = SimulatedSyncServer()
        let (service, engine) = try makeService(server: server)
        let bauakte = try await service.create(NewBauakte(title: "EFH"))
        let png = Data([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) + Data(repeating: 0, count: 32)

        await #expect(throws: AcceptanceError.resultRequired) {
            try await service.addAcceptance(NewAcceptance(), to: bauakte)
        }
        await #expect(throws: AcceptanceError.reservationsRequired) {
            try await service.addAcceptance(NewAcceptance(result: .acceptedWithReservations, defects: [AcceptanceDefect(title: "  ")]), to: bauakte)
        }
        await #expect(throws: AcceptanceError.invalidSignature) {
            try await service.addAcceptance(NewAcceptance(result: .accepted, clientSignature: Data("kein png".utf8)), to: bauakte)
        }

        let id = try await service.addAcceptance(NewAcceptance(
            location: "Ahornweg 3", clientName: "Herr Schneider", contractorName: "Huber Estrich", scope: "Zementestrich EG und OG",
            result: .acceptedWithReservations, notes: "Restarbeiten Treppe", photoFileIds: [],
            defects: [AcceptanceDefect(title: "Fuge Bad nacharbeiten", dueDate: "2026-11-15")],
            clientSignature: png, contractorSignature: png), to: bauakte)
        let local = try #require(try await service.acceptances(of: bauakte).first)
        #expect(local.id == id && local.result == .acceptedWithReservations && local.isSigned)
        #expect(local.defectWorkItemIds.count == 1)
        let defect = try #require(try await service.workItems(of: bauakte).first)
        #expect(defect.kind == .defect && defect.dueDate == "2026-11-15" && local.defectWorkItemIds == [defect.id])

        _ = await engine.synchronize()
        let sent = try #require(server.entity(id))
        #expect(sent["result"]?.string == "acceptedWithReservations")
        #expect(sent["clientSignature"]?["png"]?.string == png.base64EncodedString())
        #expect(sent["defectWorkItemIds"]?.array?.first?.string == defect.id.key)
        #expect(server.entity(defect.id)?["kind"]?.string == "defect")
        #expect(try await service.acceptances(of: bauakte).first?.syncState == .synced)
    }

    @Test("Erstbegehung nach Schema: Pflichtfelder, Werte, Bemerkungen und Fotos je Prüfpunkt werden gesendet")
    func schemaInspection() async throws {
        let server = SimulatedSyncServer()
        let (service, engine) = try makeService(server: server)
        let bauakte = try await service.create(NewBauakte(title: "EFH"))
        let schema = FormSchema(key: "erstbegehung", version: 2, groups: [
            FormSchema.Group(key: "pruef", label: "Prüfpunkte", fields: [
                FormSchema.Field(key: "substrate", label: "Untergrund", type: .check, path: "substrate", required: true, photos: true),
                FormSchema.Field(key: "kellerfenster", label: "Kellerfenster dicht", type: .check, path: "kellerfenster"),
            ]),
            FormSchema.Group(key: "werte", label: "Messwerte", fields: [
                FormSchema.Field(key: "measuredArea", label: "Fläche", type: .number, path: "measuredArea", required: true, unit: "m²",
                                 target: "project.totalArea"),
            ]),
        ])
        await #expect(throws: SiteRecordError.fieldRequired("Untergrund")) {
            try await service.addSchemaInspection(to: bauakte, schema: schema, notRequired: false, checks: ["kellerfenster": .ok],
                                                  values: [:], checkRemarks: [:], checkPhotos: [:], photoFileIds: [], remarks: nil)
        }
        let photo = UUID.v7()
        let id = try await service.addSchemaInspection(
            to: bauakte, schema: schema, notRequired: false, checks: ["substrate": .notOk, "kellerfenster": .ok],
            values: ["measuredArea": .number(118.5)], checkRemarks: ["substrate": " Risse im Flur ", "kellerfenster": " "],
            checkPhotos: ["substrate": [photo]], photoFileIds: [], remarks: nil)
        let local = try #require(try await service.inspections(of: bauakte).first)
        #expect(local.hasDefects && local.checkResults["kellerfenster"] == .ok && local.schemaVersion == 2)
        #expect(local.checkRemarks == ["substrate": "Risse im Flur"] && local.checkPhotos["substrate"] == [photo])
        #expect(local.photoFileIds == [photo] && local.values["measuredArea"]?.number == 118.5)
        _ = await engine.synchronize()
        #expect(server.entity(id)?["values"]?["measuredArea"]?.number == 118.5)
        #expect(server.entity(id)?["checks"]?["kellerfenster"]?.string == "ok")
    }
}


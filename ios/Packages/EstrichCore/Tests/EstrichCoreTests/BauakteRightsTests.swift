import EstrichCore
import Testing

struct BauakteRightsTests {
    static let siteWorker: Set<String> = ["bauakten.read", "diary.write", "files.upload", "materials.request", "planning.own", "chat.use", "devices.self_enroll"]

    @Test func siteWorker_writesDiaryAndPhotos_noMasterDataNotesWorkInspectionsDocuments() {
        let rights = BauakteRights(permissions: Self.siteWorker)
        #expect(rights.writesDiary)
        #expect(rights.uploadsPhotos)
        #expect(!rights.editsMasterData)
        #expect(!rights.writesNotes)
        #expect(!rights.editsWork)
        #expect(!rights.writesInspections)
        #expect(!rights.seesDocuments)
        #expect(!rights.seesCustomer)
        #expect(!rights.seesUnassigned)
    }

    @Test func office_editsAll() {
        let rights = BauakteRights(permissions: ["bauakten.read", "bauakten.read_all", "bauakten.edit_all", "notes.write", "work.edit",
                                                 "inspections.write", "documents.read", "contacts.read"])
        #expect(rights.editsMasterData)
        #expect(rights.writesNotes)
        #expect(rights.editsWork)
        #expect(rights.writesInspections)
        #expect(rights.seesDocuments)
        #expect(rights.seesCustomer)
        #expect(rights.seesUnassigned)
    }

    @Test func notYetLoaded_offersEverything_serverDecides() {
        let rights = BauakteRights.orUnknown([])
        #expect(rights.writesNotes && rights.editsWork && rights.writesDiary && rights.seesDocuments)
        #expect(!BauakteRights.orUnknown(Self.siteWorker).writesNotes)
    }

    @Test func material_siteWorkerMayRequest() {
        let access = MaterialAccess(modules: .allOn, permissions: Self.siteWorker)
        #expect(access.offersRequest)
    }
}

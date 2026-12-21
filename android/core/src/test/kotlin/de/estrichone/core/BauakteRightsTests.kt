package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

@DisplayName("Rechte an der Bauakte: Bauarbeiter nur Tagesbericht, Fotos und Material")
class BauakteRightsTests {
    private val siteWorker = setOf("bauakten.read", "diary.write", "files.upload", "materials.request", "planning.own", "chat.use", "devices.self_enroll")

    @Test
    fun siteWorker_writesDiaryAndPhotos_noMasterDataNotesWorkInspectionsDocuments() {
        val rights = BauakteRights(siteWorker)
        assertTrue(rights.writesDiary)
        assertTrue(rights.uploadsPhotos)
        assertFalse(rights.editsMasterData)
        assertFalse(rights.writesNotes)
        assertFalse(rights.editsWork)
        assertFalse(rights.writesInspections)
        assertFalse(rights.seesDocuments)
        assertFalse(rights.seesCustomer)
        assertFalse(rights.seesUnassigned)
    }

    @Test
    fun office_editsAll() {
        val rights = BauakteRights(setOf("bauakten.read", "bauakten.read_all", "bauakten.edit_all", "notes.write", "work.edit",
            "inspections.write", "documents.read", "contacts.read"))
        assertTrue(rights.editsMasterData && rights.writesNotes && rights.editsWork && rights.writesInspections)
        assertTrue(rights.seesDocuments && rights.seesCustomer && rights.seesUnassigned)
    }

    @Test
    fun notYetLoaded_offersEverything_serverDecides() {
        val rights = BauakteRights.orUnknown(emptySet())
        assertTrue(rights.writesNotes && rights.editsWork && rights.writesDiary && rights.seesDocuments)
        assertFalse(BauakteRights.orUnknown(siteWorker).writesNotes)
    }

    @Test
    fun material_siteWorkerMayRequest() {
        assertTrue(MaterialAccess.of(AppModules.ALL_ON, siteWorker).offersRequest)
    }
}

package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

/** Phase der Bauakte: Anzeige und Setzen, Rückfall auf den groben Status bei älteren Servern, Filter je Phase. */
class PhaseTests {
    private fun store(vararg fields: Pair<String, Any?>): LocalStore {
        val store = LocalStore(MemoryStorage())
        store.applyPage(listOf(SyncChange(EntityTypes.BAUAKTE, "b1", false, json("id" to "b1", "title" to "A", *fields))), "c", null)
        return store
    }

    @Test
    @DisplayName("Phase vom Server; ohne Phase (älterer Server) aus dem Status, unbekannte Werte nicht still auf Geplant")
    fun phaseWithFallback() {
        val service = BauakteService(store("status" to "drying", "phase" to "readyForCovering"), MemoryFileVault()) { "u" }
        assertEquals(BauaktePhase.ReadyForCovering, service.bauakte("b1")!!.phase)
        assertEquals(BauakteStatus.Drying, service.bauakte("b1")!!.status)
        val old = BauakteService(store("status" to "inquiry"), MemoryFileVault()) { "u" }
        assertEquals(BauaktePhase.Inquiry, old.bauakte("b1")!!.phase)
        val future = BauakteService(store("status" to "inProgress", "phase" to "irgendwas"), MemoryFileVault()) { "u" }
        assertEquals(BauaktePhase.InProgress, future.bauakte("b1")!!.phase)
        assertNull(BauaktePhase.of("irgendwas"))
    }

    @Test
    @DisplayName("Statuskonfiguration: ohne Angabe alle aktiviert, Pflichtstatus immer, Filter nur für aktivierte Status")
    fun enabledPhases() {
        assertTrue(BauaktePhase.Drying.enabledIn(null))
        val enabled = setOf("inquiry", "inProgress", "accepted")
        assertFalse(BauaktePhase.Drying.enabledIn(enabled))
        assertTrue(BauaktePhase.Ordered.enabledIn(enabled))
        assertTrue(BauaktePhase.Cancelled.enabledIn(enabled))
        assertFalse(SiteList.enabled(SiteList.Filter.Drying, enabled))
        assertTrue(SiteList.enabled(SiteList.Filter.Running, enabled))
        assertTrue(SiteList.enabled(SiteList.Filter.Done, enabled))
    }

    @Test
    @DisplayName("Phase setzen: phase und basePhase mit grobem Status für ältere Server, Vorschau lokal")
    fun setPhase() {
        val store = store("status" to "planned", "phase" to "ordered")
        val service = BauakteService(store, MemoryFileVault()) { "u" }
        assertThrows<IllegalArgumentException> { service.setPhase("b1", BauaktePhase.Cancelled) }
        service.setPhase("b1", BauaktePhase.Paused)
        val op = store.backend.outbox().single()
        assertEquals("bauakte.setStatus", op.type)
        assertEquals("paused", op.payload.str("phase"))
        assertEquals("ordered", op.payload.str("basePhase"))
        assertEquals("planned", op.payload.str("status"))
        assertEquals("planned", op.payload.str("baseStatus"))
        assertEquals(BauaktePhase.Paused, service.bauakte("b1")!!.phase)
        assertEquals(BauakteStatus.Planned, service.bauakte("b1")!!.status)
    }

    @Test
    @DisplayName("Jede Phase hat Bezeichnung und groben Status; Filter je Phase und Altakten")
    fun mappingAndFilters() {
        assertEquals(14, BauaktePhase.entries.size)
        BauaktePhase.entries.forEach { phase ->
            assertTrue(phase.label.isNotBlank())
            assertFalse(phase.label.contains('–') || phase.label.contains('—'))
            assertEquals(phase, BauaktePhase.of(phase.raw))
        }
        assertEquals(BauakteStatus.Inquiry, BauaktePhase.Quoted.status)
        assertEquals(BauakteStatus.Drying, BauaktePhase.ReadyForCovering.status)
        assertEquals(BauakteStatus.Cancelled, BauaktePhase.Declined.status)
        assertTrue(SiteList.matches(SiteList.Filter.Ready, BauaktePhase.ReadyForCovering, isToday = false))
        assertFalse(SiteList.matches(SiteList.Filter.Drying, BauaktePhase.ReadyForCovering, isToday = false))
        assertTrue(SiteList.matches(SiteList.Filter.Done, BauaktePhase.Declined, isToday = false))
        assertFalse(SiteList.matches(SiteList.Filter.Running, BauaktePhase.Declined, isToday = false))
        assertTrue(SiteList.matches(SiteList.Filter.Running, BauaktePhase.Paused, isToday = false))
        assertTrue(SiteList.Filter.Running.always)
        assertFalse(SiteList.Filter.Review.always)
    }
}

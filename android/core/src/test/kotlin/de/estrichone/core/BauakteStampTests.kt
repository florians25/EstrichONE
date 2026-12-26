package de.estrichone.core

import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.BeforeEach
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.ZoneId

class BauakteStampTests {
    private val previous = Dates.zone

    @BeforeEach
    fun berlin() { Dates.zone = ZoneId.of("Europe/Berlin") }

    @AfterEach
    fun reset() { Dates.zone = previous }

    private fun bauakte(vararg fields: Pair<String, String>) = Bauakte(LocalEntity(EntityTypes.BAUAKTE, "0193a1b2-0000-7000-8000-000000000001",
        JsonObject(fields.associate { (k, v) -> k to JsonPrimitive(v) } + ("title" to JsonPrimitive("Garage"))), SyncState.Synced))

    @Test
    @DisplayName("Angelegt und zuletzt geändert mit Datum, Uhrzeit und Name")
    fun withNames() {
        val b = bauakte("createdAt" to "2026-12-18T08:41:00Z", "createdByName" to "Anna Admin",
            "updatedAt" to "2026-12-19T07:12:00Z", "updatedByName" to "Max Huber")
        assertEquals("Angelegt am 18.12.2026 um 09:41 von A.\u00A0Admin", b.createdText)
        assertEquals("Zuletzt geändert am 19.12.2026 um 08:12 von M.\u00A0Huber", b.updatedText)
    }

    @Test
    @DisplayName("Fester Hinweis zur Herkunft aus einer Anfrage; ältere Server ohne Feld")
    fun originNote() {
        val note = "Diese Bauakte wurde aus der Anfrage A-2026-0012 vom 02.12.2026 übernommen."
        assertEquals(note, bauakte("originNote" to note).originNote)
        assertNull(bauakte("originNote" to " ").originNote)
        assertNull(bauakte().originNote)
    }

    @Test
    @DisplayName("Ohne bekannten Anlegenden ohne „von“; unverändert seit der Anlage ohne zweite Zeile")
    fun unknownCreator() {
        val b = bauakte("createdAt" to "2026-12-18T08:41:00Z", "updatedAt" to "2026-12-18T08:41:00Z")
        assertEquals("Angelegt am 18.12.2026 um 09:41", b.createdText)
        assertNull(b.updatedText)
        assertNull(bauakte().createdText)
    }
}

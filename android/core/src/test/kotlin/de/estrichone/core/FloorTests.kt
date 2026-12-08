package de.estrichone.core

import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class FloorTests {
    @Test
    @DisplayName("Schreibweisen werden vereinheitlicht: eg, 1.og, Erdgeschoss, Keller; Unbekanntes bleibt")
    fun normalize() {
        assertEquals("EG", Floors.normalize(" eg "))
        assertEquals("1. OG", Floors.normalize("1.og"))
        assertEquals("2. OG", Floors.normalize("2 . OG"))
        assertEquals("EG", Floors.normalize("Erdgeschoss"))
        assertEquals("KG", Floors.normalize("Keller"))
        assertEquals("Tiefgarage", Floors.normalize("TG"))
        assertEquals("Spitzboden", Floors.normalize("spitzboden"))
        assertEquals("Haus B", Floors.normalize("  Haus   B "))
        assertNull(Floors.normalize("   "))
    }

    @Test
    @DisplayName("Reihenfolge des Baus: Tiefgarage, KG, EG, Garage, OG, 1. OG, 2. OG, DG, Spitzboden, Außenbereich, Unbekanntes, ohne Angabe")
    fun rank() {
        val sorted = listOf("DG", null, "Haus B", "Außenbereich", "2. OG", "EG", "OG", "1. OG", "Spitzboden", "KG", "Tiefgarage", "Garage").sortedBy(Floors::rank)
        assertEquals(listOf("Tiefgarage", "KG", "EG", "Garage", "OG", "1. OG", "2. OG", "DG", "Spitzboden", "Außenbereich", "Haus B", null), sorted)
        assertTrue(Floors.rank("3. OG") < Floors.rank("DG"))
    }

    @Test
    @DisplayName("Formularfeld Geschosse: Listen und Bereiche wie „EG bis 3. OG“ werden zerlegt")
    fun parse() {
        assertEquals(listOf("KG", "EG", "OG"), Floors.parse("KG, EG, OG"))
        assertEquals(listOf("EG", "OG", "DG"), Floors.parse("eg/og und dg"))
        assertEquals(listOf("EG", "1. OG", "2. OG", "3. OG"), Floors.parse("EG bis 3. OG"))
        assertEquals(listOf("EG"), Floors.parse("EG; eg"))
        assertEquals(emptyList<String>(), Floors.parse(null))
    }

    @Test
    @DisplayName("Auswahl: Geschosse der Bauakte zuerst (sortiert), dann die übliche Liste, freie Werte bleiben")
    fun choices() {
        val choices = Floors.choices("EG, OG", listOf<String?>("KG", "og", null), current = "Haus B")
        assertEquals(listOf("KG", "EG", "OG", "Haus B", "1. OG", "2. OG", "3. OG", "DG", "Spitzboden", "Tiefgarage", "Garage", "Außenbereich"), choices)
        assertEquals(Floors.standard, Floors.choices(null as String?, emptyList<String?>()))
        val bauakte = Bauakte(LocalEntity(EntityTypes.BAUAKTE, "b", JsonObject(mapOf("project" to JsonObject(mapOf("floors" to JsonPrimitive("DG, EG"))))), SyncState.Synced))
        assertEquals(listOf("EG", "DG"), Floors.choices(bauakte, emptyList()).take(2))
    }

    @Test
    @DisplayName("Mehrfachauswahl im Feld Geschosse: hinzufügen und entfernen, sortiert")
    fun toggle() {
        assertEquals("KG, EG", Floors.toggle("KG", "EG"))
        assertEquals("EG", Floors.toggle("og", "EG, OG"))
        assertNull(Floors.toggle("EG", "EG"))
    }

    @Test
    @DisplayName("Räume eines Geschosses und Ort „Bad OG“ hin und zurück")
    fun roomsAndLocation() {
        val rooms = listOf<Pair<String, String?>>("Bad" to "OG", "Küche" to "EG", "Flur" to "og", "Bad" to "OG", "Keller" to null)
        assertEquals(listOf("Bad", "Flur"), Floors.roomNames(rooms, "OG"))
        assertEquals(emptyList<String>(), Floors.roomNames(rooms, null))
        assertEquals("Bad OG", Floors.location("OG", "Bad"))
        assertEquals("Bad OG", Floors.location("og", "Bad OG"))
        assertEquals("EG", Floors.location("EG", " "))
        assertEquals("Flur", Floors.location(null, "Flur"))
        assertNull(Floors.location(null, null))
        assertEquals("Bad OG: Riss an der Tür", Floors.titled(" Riss an der Tür ", "OG", "Bad"))
        assertEquals("Bad OG: Riss", Floors.titled("Bad OG: Riss", "OG", "Bad"))
        assertEquals("Riss", Floors.titled("Riss", "", ""))
        val choices = Floors.choices(null as String?, emptyList<String?>())
        assertEquals("1. OG" to "Bad", Floors.split("Bad 1. OG", choices))
        assertEquals("EG" to null, Floors.split("eg", choices))
        assertEquals(null to "Abstellraum", Floors.split("Abstellraum", choices))
        assertEquals("Garage" to null, Floors.split("Garage", choices))
    }

    @Test
    @DisplayName("Letzte Auswahl je Bauakte wird gemerkt und kann gelöscht werden")
    fun memory() {
        val backend = MemoryStorage()
        val memory = FloorMemory(backend)
        assertNull(memory.last("A"))
        memory.remember("A", "og", "Bad")
        memory.remember("B", "EG")
        assertEquals("OG" to "Bad", FloorMemory(backend).last("a"))
        assertEquals("EG" to null, memory.last("B"))
        memory.remember("A", null)
        assertNull(memory.last("A"))
    }
}

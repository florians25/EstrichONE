package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows
import java.time.LocalDate
import java.time.ZoneOffset

@DisplayName("Bautagebuch in der App: Vorschau, Detail, Filter, Rechte, Nachtrag, Vorlage (wie iOS)")
class DiaryDetailTests {
    private fun entry(day: String, author: String?, text: String = "", vararg extra: Pair<String, Any?>) = DiaryEntry(
        LocalEntity(EntityTypes.DIARY, Ids.v7(), json("day" to day, "text" to text, "authorUserId" to author, *extra), SyncState.Synced))

    @Test
    fun `Vorschau mit Tätigkeit, Personen und Stunden, Medien`() {
        val item = entry("2026-12-21", "u1", "Estrich im EG eingebracht\nZweite Zeile",
            "staff" to listOf(mapOf("name" to "Max Demo", "hours" to 8), mapOf("name" to "Erika Demo", "hours" to 7.5)),
            "photoFileIds" to listOf("f1"), "videoFileIds" to listOf("v1"))
        assertEquals("Estrich im EG eingebracht", DiaryDetail.activity(item))
        assertTrue(DiaryDetail.previewFacts(item)!!.startsWith("2 Personen, 15,5 Std."))
        assertTrue(DiaryDetail.previewFacts(item)!!.contains("1 Foto"))
        assertEquals("Leistung: Wohnen EG", DiaryDetail.activity(entry("2026-12-21", "u1", "", "work" to listOf(mapOf("room" to "Wohnen EG")))))
        assertNull(DiaryDetail.previewFacts(entry("2026-12-21", null)))
    }

    @Test
    fun `Detail als Fließtext ohne Aufzählungspunkte, Wetter und Lieferungen dezent`() {
        val item = entry("2026-12-21", "u1", "• Estrich eingebracht\n- Randstreifen gestellt", "startTime" to "07:00:00", "endTime" to "15:30:00",
            "crew" to "Kolonne 1", "staff" to listOf(mapOf("name" to "Max Demo", "hours" to 8, "role" to "Vorarbeiter")),
            "work" to listOf(mapOf("room" to "Wohnen EG", "areaSquareMeters" to 32.5, "screedType" to "CT-C25-F4", "thicknessMm" to 65)),
            "equipment" to listOf("Estrichpumpe"), "hindrances" to "Fenster offen", "hindranceNotice" to true, "openTasks" to "Fugen schneiden",
            "remarks" to "Abnahme morgen", "weather" to "rain", "temperatureCelsius" to 9, "precipitation" to "light",
            "deliveries" to listOf(mapOf("material" to "Zement", "quantity" to 60, "unit" to "Sack", "deliveryNote" to "LS-4711")))
        val blocks = DiaryDetail.blocks(item)
        assertEquals(listOf("text", "time", "staff", "work", "equipment", "hindrances", "openTasks", "remarks"), blocks.map { it.key })
        assertEquals("Estrich eingebracht\nRandstreifen gestellt", blocks[0].text)
        assertEquals("07:00 bis 15:30 Uhr, Kolonne 1", blocks[1].text)
        assertEquals("Max Demo, Vorarbeiter, 8 Std.", blocks[2].text)
        assertEquals("Wohnen EG, 32,5 m², CT-C25-F4, 65 mm", blocks[3].text)
        assertTrue(blocks[5].isWarning && blocks[5].title == "Behinderung (Behinderungsanzeige)")
        assertEquals("Regen, 9 °C, Niederschlag leicht", DiaryDetail.weatherText(item))
        assertEquals("Zement, 60 Sack, Lieferschein LS-4711", DiaryDetail.deliveriesText(item))
        blocks.forEach { assertFalse(Regex("[–—·]").containsMatchIn(it.title)) }
    }

    @Test
    fun `Rechte eigener Eintrag am selben Tag bearbeiten, später nur ergänzen, Büro immer`() {
        val today = LocalDate.of(2026, 12, 21)
        val own = entry("2026-12-21", "u1")
        assertEquals(DiaryDetail.Abilities(edit = true, amend = true), DiaryDetail.abilities(own, "u1", true, false, today))
        assertEquals(DiaryDetail.Abilities(edit = false, amend = true), DiaryDetail.abilities(entry("2026-12-20", "u1"), "u1", true, false, today))
        assertEquals(DiaryDetail.Abilities(edit = false, amend = false), DiaryDetail.abilities(entry("2026-12-21", "u2"), "u1", true, false, today))
        assertEquals(DiaryDetail.Abilities(edit = true, amend = true), DiaryDetail.abilities(entry("2026-12-21", "u2"), "u1", false, true, today))
        assertEquals(DiaryDetail.Abilities(edit = false, amend = false), DiaryDetail.abilities(own, "u1", false, false, today))
    }

    @Test
    fun `Filter nach Verfasser und Zeitraum, Vorlage aus dem letzten Bericht`() {
        val today = LocalDate.of(2026, 12, 21)
        val entries = listOf(entry("2026-12-21", "u1"), entry("2026-12-10", "u2"), entry("2026-10-01", "u1"))
        assertEquals(3, DiaryDetail.Filter().apply(entries, today).size)
        assertEquals(listOf("2026-12-21", "2026-10-01"), DiaryDetail.Filter(author = "u1").apply(entries, today).map { it.day.toString() })
        assertEquals(1, DiaryDetail.Filter(period = DiaryDetail.Period.Week).apply(entries, today).size)
        assertEquals(2, DiaryDetail.Filter(period = DiaryDetail.Period.Month).apply(entries, today).size)
        assertEquals(listOf("Erika Demo", "Max Demo"), DiaryDetail.authors(entries, mapOf("u1" to "Max Demo", "u2" to "Erika Demo")).map { it.name })

        val previous = entry("2026-12-18", "u1", "Estrich eingebracht", "hindrances" to "Fenster offen",
            "staff" to listOf(mapOf("name" to "Max Demo", "hours" to 8), mapOf("name" to "Erika Demo", "hours" to 8)), "equipment" to listOf("Estrichpumpe"))
        val filled = DiaryDetail.template(previous, DiaryJournal(staff = listOf(DiaryStaff("Max Demo", 6.0))))
        assertEquals(listOf("Max Demo", "Erika Demo"), filled.staff.map { it.name })
        assertEquals(6.0, filled.staff.first().hours)
        assertEquals(listOf("Estrichpumpe"), filled.equipment)
        assertNull(filled.hindrances)
        assertEquals("2026-12-18", DiaryDetail.previous(entries + previous, today)?.day.toString())
        assertNull(DiaryDetail.previous(entries, LocalDate.of(2026, 10, 1)))
    }

    @Test
    fun `Nachtrag Notiz an die Anmerkungen, Fotos verknüpft, Operation diary update`() {
        val store = LocalStore(MemoryStorage())
        val service = BauakteService(store, MemoryFileVault()) { "u" }
        val id = service.addDiary("b1", LocalDate.of(2026, 12, 21), "Estrich eingebracht", null, null, null, journal = DiaryJournal(remarks = "Abnahme morgen"))
        val saved = service.diary("b1").single { it.id == id }
        val at = LocalDate.of(2026, 12, 21).atTime(16, 5).toInstant(ZoneOffset.UTC)
        service.amendDiary(saved, " Fugen geschnitten ", listOf("F1"), at)
        val operation = store.backend.outbox().last { it.entityId == id }
        assertEquals("diary.update", operation.type)
        val remarks = operation.payload.obj("changes")!!.str("remarks")!!
        assertTrue(remarks.startsWith("Abnahme morgen\nNachtrag "))
        assertTrue(remarks.endsWith(": Fugen geschnitten"))
        assertEquals(listOf("f1"), service.diary("b1").single { it.id == id }.photoFileIds)
        assertThrows<IllegalArgumentException> { service.amendDiary(saved, "  ") }
    }
}

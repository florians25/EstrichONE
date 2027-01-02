package de.estrichone.core

import kotlinx.serialization.json.JsonPrimitive
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.util.UUID

class TabletStartTests {
    @Test
    @DisplayName("Startkacheln nur für eingeschaltete Module und vorhandene Rechte, feste Reihenfolge")
    fun tiles() {
        val all = StartTile.available(AppModules.ALL_ON, setOf("calendar.read", "materials.request", "files.upload", "diary.write", "contacts.read", "bauakten.create",
            "calls.read", "fuel.record", "timesheets.edit"), chatAvailable = true)
        assertEquals(StartTile.entries.toList(), all)
        assertEquals(listOf("Baustellen", "Meine Einsätze", "Kalender", "Fotos", "Tagesbericht", "Material", "Chat", "Kunden", "Disposition", "Meine Woche", "Anfragen",
            "Aufgaben", "Stundenzettel", "Urlaub", "Tankbelege", "Neue Baustelle", "Helpdesk", "Einstellungen"), all.map { it.title })

        val off = AppModules(listOf(AppModules.PLANNING, AppModules.DIARY, AppModules.TASKS, AppModules.DEFECTS, AppModules.ABSENCE, AppModules.HELPDESK, AppModules.ORDERS)
            .associateWith { false })
        assertEquals(listOf(StartTile.Bauakten, StartTile.Photo, StartTile.Customers, StartTile.NewSite, StartTile.Settings),
            StartTile.available(off, emptySet(), chatAvailable = false))

        // Bauarbeiter: Tagesbericht, Fotos und Material, keine Kunden, kein Kalender, keine Anfragen und keine neue Baustelle.
        val worker = setOf("bauakten.read", "diary.write", "files.upload", "materials.request", "planning.own")
        assertEquals(listOf(StartTile.Bauakten, StartTile.Jobs, StartTile.Photo, StartTile.Diary, StartTile.Material, StartTile.Dispatch, StartTile.Week, StartTile.Tasks,
            StartTile.Absences, StartTile.Helpdesk, StartTile.Settings), StartTile.available(AppModules.ALL_ON, worker, chatAvailable = false))

        assertTrue(StartTile.Calendar in StartTile.available(AppModules.ALL_ON, setOf("planning.read"), false))
        assertFalse(StartTile.Calendar in StartTile.available(AppModules(mapOf(AppModules.CALENDAR to false)), setOf("calendar.read"), false))
        // Wer das Material aller Baustellen sehen darf, kommt über die Kachel zur Liste.
        assertTrue(StartTile.Material in StartTile.available(AppModules.ALL_ON, setOf("materials.read"), false))
        assertFalse(StartTile.Material in StartTile.available(AppModules(mapOf(AppModules.ORDERS to false)), setOf("materials.manage"), false))
        StartTile.entries.forEach { tile ->
            assertFalse(tile.title.startsWith("Zeit") || tile.title.contains("Wetter"))
            assertFalse(tile.accessibilityLabel.contains('–') || tile.accessibilityLabel.contains('—'))
        }
    }

    private fun entry(day: String, text: String = "Estrich eingebracht.", author: String? = null, created: String? = null, photos: Int = 0,
                      videos: Int = 0, openTasks: String? = null, remarks: String? = null, values: Map<String, Any?> = emptyMap(),
                      signed: Boolean = false, state: SyncState = SyncState.Synced) = DiaryEntry(LocalEntity(EntityTypes.DIARY, UUID.randomUUID().toString(), json(
        "day" to day, "text" to text, "authorUserId" to author, "createdAt" to created, "hasSignature" to signed,
        "photoFileIds" to List(photos) { UUID.randomUUID().toString() }, "videoFileIds" to List(videos) { UUID.randomUUID().toString() },
        "openTasks" to openTasks, "remarks" to remarks, "values" to values,
    ), state))

    @Test
    @DisplayName("Tagesberichte: neuester oben, Erfasst von, Medien, Noch zu tun und Status")
    fun rows() {
        val max = "0193A1B2-0000-7000-8000-00000000AAAA"
        val entries = listOf(
            entry("2026-12-14", author = max, photos = 3, videos = 1, openTasks = "Bad OG: Folie verlegen.", signed = true),
            entry("2026-12-15", text = "Früh", author = max, created = "2026-12-15T07:00:00Z"),
            entry("2026-12-15", text = "Spät", author = "unbekannt", created = "2026-12-15T15:00:00Z", photos = 1, openTasks = "  ", state = SyncState.Pending),
            entry("2026-12-10", state = SyncState.Problem),
        )
        val rows = DiaryReportList.rows(entries, mapOf(max.lowercase() to "Max Huber"), emptyList())
        assertEquals(listOf("2026-12-15", "2026-12-15", "2026-12-14", "2026-12-10"), rows.map { it.day.toString() })
        assertEquals("Spät", rows[0].done)
        assertEquals(DiaryReportList.UNKNOWN_AUTHOR, rows[0].author)
        assertEquals("1 Foto", rows[0].mediaText)
        assertEquals("Nein", rows[0].openTasksText)
        assertEquals(DiaryReportList.Status.Waiting, rows[0].status)
        assertEquals("Max Huber", rows[1].author)
        assertEquals("Keine", rows[1].mediaText)
        assertEquals(DiaryReportList.Status.Transferred, rows[1].status)
        assertEquals("3 Fotos, 1 Video", rows[2].mediaText)
        assertEquals(4, rows[2].mediaIds.size)
        assertEquals("Ja", rows[2].openTasksText)
        assertEquals(DiaryReportList.Status.Signed, rows[2].status)
        assertEquals("Bitte prüfen", rows[3].status.title)
    }

    @Test
    @DisplayName("Kurzfragen mit Antworten: Ja und Nein, Zahlen mit Komma und Einheit, Nachfragen nur bei Ja")
    fun answers() {
        val tidy = DiaryForm.Item("besenrein", "Baustelle besenrein hinterlassen?", "boolean", null)
        val hindrance = DiaryForm.Item("behinderung", "Behinderungen?", "boolean", null)
        val which = DiaryForm.Item("behinderungText", "Welche Behinderung?", "text", null, showIf = "behinderung")
        val humidity = DiaryForm.Item("feuchte", "Raumluftfeuchte", "number", null, unit = "%")
        val questions = listOf(DiaryForm.Question(tidy, emptyList()), DiaryForm.Question(hindrance, listOf(which)), DiaryForm.Question(humidity, emptyList()))

        val yes = DiaryReportList.answers(mapOf("besenrein" to JsonPrimitive(true), "behinderung" to JsonPrimitive(true),
            "behinderungText" to JsonPrimitive("Zufahrt gesperrt"), "feuchte" to JsonPrimitive(62.5)), questions)
        assertEquals(listOf("Baustelle besenrein hinterlassen?", "Behinderungen?", "Welche Behinderung?", "Raumluftfeuchte"), yes.map { it.question })
        assertEquals(listOf("Ja", "Ja", "Zufahrt gesperrt", "62,5 %"), yes.map { it.answer })

        val no = DiaryReportList.answers(mapOf("besenrein" to JsonPrimitive(false), "behinderung" to JsonPrimitive(false),
            "behinderungText" to JsonPrimitive("alt")), questions)
        assertEquals(listOf("Nein", "Nein"), no.map { it.answer })
        assertTrue(DiaryReportList.answers(emptyMap(), questions).isEmpty())

        val row = DiaryReportList.rows(listOf(entry("2026-12-15", remarks = " Bauherr vor Ort. ", values = mapOf("feuchte" to 68))), emptyMap(), questions).single()
        assertEquals("Bauherr vor Ort.", row.remarks)
        assertEquals(listOf("68 %"), row.answers.map { it.answer })
    }

    @Test
    fun weatherText() {
        val day = WeatherToday("rain", "Regen", 4, low = 1, high = 6, rainChance = 70)
        assertEquals("4\u00A0°C", day.temperatureText)
        assertEquals("1 bis 6\u00A0°C, Regen 70\u00A0%", day.detailText)
        assertEquals(null, WeatherToday("sunny", "Klar", 20, rainChance = 10).detailText)
    }
}

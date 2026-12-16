package de.estrichone.core

import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows
import java.time.LocalDate

class DiaryJournalTests {
    @Test
    @DisplayName("Bautagebuch erweitert: Personal, Leistungen, Behinderung, Baustellenwerte, Unterschrift; ohne Text erlaubt")
    fun journal() {
        val store = LocalStore(MemoryStorage())
        val service = BauakteService(store, MemoryFileVault()) { "u" }
        val journal = DiaryJournal(
            staff = listOf(DiaryStaff("Max Demo", 8.5), DiaryStaff(" ")), work = listOf(DiaryWork("Wohnen EG", 32.5, "CT-C25-F4", 65)),
            hindrances = "Fenster im OG offen", hindranceNotice = true, precipitation = DiaryPrecipitation.Light,
            values = mapOf("estrichTemperatur" to JsonPrimitive(12.5), "leer" to JsonPrimitive(" ")),
        )
        val id = service.addDiary("b1", LocalDate.of(2026, 12, 10), "", null, null, null, journal = journal,
            signaturePng = byteArrayOf(0x89.toByte(), 0x50, 0x4E, 0x47), signerName = "Max Demo")
        val data = store.entity(EntityTypes.DIARY, id)!!.data
        assertEquals(1, (data["staff"] as JsonArray).size)
        assertEquals("light", data.str("precipitation"))
        assertEquals(setOf("estrichTemperatur"), data.obj("values")!!.keys)
        val entry = service.diary("b1").single()
        assertEquals(32.5, entry.journal.totalArea)
        assertTrue(entry.journal.hasHindrance && entry.hasSignature)
        assertEquals("Max Demo", entry.signedByName)
        assertThrows<IllegalArgumentException> { service.addDiary("b1", LocalDate.of(2026, 12, 10), " ", null, null, null) }
    }

    @Test
    @DisplayName("Formular aus den Stammdaten (aktiv, Objektart), Vorbelegung aus der Planung, Stunden mit Pause")
    fun formAndPrefill() {
        fun field(key: String, type: String, vararg extra: Pair<String, Any?>) = json("key" to key, "label" to key, "type" to type, *extra)
        val schema = json("key" to "bautagebuch", "groups" to listOf(
            json("key" to "tag", "label" to "Tag", "fields" to listOf(field("weather", "section", "required" to true), field("visitors", "section", "inactive" to true))),
            json("key" to "werte", "label" to "Werte", "fields" to listOf(field("estrichTemperatur", "number", "unit" to "°C"),
                field("fenster", "boolean", "objectTypes" to listOf("efh")), field("neu", "signaturePad"))),
        ))
        val form = DiaryForm.from(schema, "mfh")
        assertEquals(setOf(DiarySection.Weather), form.sections)
        assertEquals(listOf("estrichTemperatur"), form.fields.map { it.key })
        assertEquals(listOf("estrichTemperatur", "fenster"), DiaryForm.from(schema, "efh").fields.map { it.key })
        assertEquals(listOf("weather"), form.missingRequired("", null, DiaryJournal(), false))
        // Vorgabe: Materialeingang und Wetter haben geringe Priorität und stehen als eigene Gruppen am Ende.
        assertEquals(listOf("material", "wetter"), DiaryForm.STANDARD.groups.takeLast(2).map { it.key })
        assertEquals(listOf("staff", "equipment", "work"), DiaryForm.STANDARD.groups.first { it.key == "einsatz" }.items.map { it.key })
        assertEquals(listOf("worktime"), DiaryForm.STANDARD.groups.first().items.map { it.key })
        assertEquals("12,5 °C", DiaryForm.display(form.fields.first(), JsonPrimitive(12.5)))

        assertEquals(8.5, DiaryJournal.workHours("07:00:00", "16:00:00"))
        assertEquals(8.75, DiaryJournal.workHours("06:30", "16:00"))
        assertEquals(null, DiaryJournal.workHours("16:00", "07:00"))
        val jobs = listOf(
            PlannedJob("a", "2026-12-10", "07:00:00", "16:00:00", "Estrich", "B1", bauakteTitle = "EFH", crewName = "Kolonne Nord",
                people = listOf(PersonRef("P1", "Max Demo")), resources = listOf(ResourceRef("r", "Estrichpumpe"))),
            PlannedJob("b", "2026-12-10", "13:00:00", null, "CM", "b2", bauakteTitle = "Halle", people = listOf(PersonRef("p2", "Andere"))),
        )
        val prefill = DiaryJournal.prefill(jobs, "2026-12-10", "b1")
        assertEquals(listOf(DiaryStaff("Max Demo", 8.5, userId = "p1")), prefill.staff)
        assertEquals(listOf("Estrichpumpe"), prefill.equipment)
        assertEquals("Kolonne Nord", prefill.crew)
        assertEquals(JsonObject(DiaryJournal(hindranceNotice = true).payload()), DiaryJournal.from(JsonObject(mapOf("hindranceNotice" to JsonPrimitive(true)))).toJson())
    }

    @Test
    @DisplayName("Tagesbericht: drei Texte, höchstens drei Kurzfragen mit Nachfrage bei Ja, neuestes Noch zu tun")
    fun quickReport() {
        fun field(key: String, type: String, vararg extra: Pair<String, Any?>) = json("key" to key, "label" to key, "type" to type, *extra)
        val schema = json("key" to "bautagebuch", "keyFields" to listOf("besenrein", "fehlt", "behinderung", "notiz", "menge", "auswahl"), "groups" to listOf(
            json("key" to "kurzfragen", "label" to "Kurzfragen", "fields" to listOf(field("besenrein", "boolean"), field("behinderung", "boolean"),
                field("behinderungText", "text", "showIf" to "behinderung"), field("notiz", "textarea"), field("menge", "number"), field("auswahl", "select"))),
        ))
        val form = DiaryForm.from(schema, null)
        assertEquals(listOf("besenrein", "behinderung", "menge"), form.questions.map { it.item.key })
        assertEquals(listOf("behinderungText"), form.questions[1].followUps.map { it.key })
        assertTrue(DiaryForm.from(json("groups" to emptyList<Any>()), null).questions.isEmpty())

        val store = LocalStore(MemoryStorage())
        val service = BauakteService(store, MemoryFileVault()) { "u" }
        service.addDiary("b1", LocalDate.of(2026, 12, 9), "Estrich EG", null, null, null,
            journal = DiaryJournal(openTasks = "OG vorbereiten", remarks = "Bauherr vor Ort"))
        val entry = service.diary("b1").single()
        assertEquals("OG vorbereiten", entry.journal.openTasks)
        assertEquals("Bauherr vor Ort", entry.journal.remarks)
        assertEquals(entry.id, DiaryJournal.latestOpenTasks(service.diary("b1"))?.id)
        service.addDiary("b1", LocalDate.of(2026, 12, 10), "Estrich OG", null, null, null)
        assertEquals(null, DiaryJournal.latestOpenTasks(service.diary("b1")))
    }

    @Test
    @DisplayName("Tagesbericht: Felder, Beschriftungen und Textbausteine aus den Stammdaten, ohne Einstellung die Vorgabe")
    fun dailyReport() {
        val standard = DailyReport.STANDARD
        assertEquals(standard, DiaryForm.STANDARD.dailyReport)
        assertEquals(standard, DiaryForm.from(JsonObject(mapOf("groups" to JsonArray(emptyList()))), null).dailyReport)
        assertEquals(standard, DailyReport.from(JsonObject(emptyMap())))
        assertEquals(listOf(DailyReport.Key.Text, DailyReport.Key.Media, DailyReport.Key.OpenTasks, DailyReport.Key.Remarks),
            DailyReport.Key.entries.filter(standard::visible))
        assertEquals("Was wurde gemacht? *", standard.header(DailyReport.Key.Text))
        assertEquals(DailyReport.DEFAULT_PHRASES, standard.phrases)

        fun field(vararg pairs: Pair<String, Any>) = JsonObject(pairs.associate { (k, v) ->
            k to when (v) { is Boolean -> JsonPrimitive(v); else -> JsonPrimitive(v.toString()) }
        })
        val schema = JsonObject(mapOf("groups" to JsonArray(emptyList()), "dailyReport" to JsonObject(mapOf(
            "fields" to JsonArray(listOf(
                field("key" to "text", "visible" to false, "required" to false, "label" to "Tätigkeiten heute", "placeholder" to "Kurz und knapp"),
                field("key" to "media", "visible" to true, "required" to true, "label" to "Fotos"),
                field("key" to "remarks", "visible" to false, "required" to true, "label" to "Sonstiges"),
                field("key" to "hindrances", "visible" to true, "required" to true, "label" to "  "),
                field("key" to "unbekannt", "visible" to true, "required" to true, "label" to "Neu"),
            )),
            "phrases" to JsonArray(listOf("Folie verlegt", " ", "folie verlegt", "Heizestrich eingebracht").map(::JsonPrimitive)),
        ))))
        val report = DiaryForm.from(schema, null).dailyReport
        assertEquals(DailyReport.Field(DailyReport.Key.Text, true, true, "Tätigkeiten heute", "Kurz und knapp"), report.field(DailyReport.Key.Text))
        assertEquals(false, report.visible(DailyReport.Key.Remarks))
        assertEquals(false, report.field(DailyReport.Key.Remarks).required)
        assertEquals("Behinderungen *", report.header(DailyReport.Key.Hindrances))
        assertEquals(standard.field(DailyReport.Key.OpenTasks), report.field(DailyReport.Key.OpenTasks))
        assertEquals(listOf("Folie verlegt", "Heizestrich eingebracht"), report.phrases)
        assertTrue(DailyReport.from(JsonObject(mapOf("phrases" to JsonArray(emptyList())))).phrases.isEmpty())

        assertEquals(listOf("Tätigkeiten heute", "Fotos", "Behinderungen"),
            report.missingRequired(" ", 0, DiaryJournal(hindrances = "  "), null))
        assertTrue(report.missingRequired("Estrich EG", 2, DiaryJournal(hindrances = "Zufahrt gesperrt"), null).isEmpty())
    }
}

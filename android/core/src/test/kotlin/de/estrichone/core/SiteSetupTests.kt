package de.estrichone.core

import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonPrimitive
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

@DisplayName("Hilfen beim Anlegen einer Baustelle")
class SiteSetupTests {
    private fun field(key: String, type: String) = FormField(key, key, type, if (type == "select") key else null, null, null, false, "project.$key", null, false)
    private val schema = FormSchema("bauakte", 1, listOf(FormGroup("estrich", "Estrich",
        listOf(field("totalArea", "number"), field("desiredDate", "date"), field("screedType", "select")))))

    private fun item(list: String, key: String, label: String, short: String? = null) = ValueListItem(list, key, label, short, 0, true)
    private val lists = ValueLists(listOf(
        item("screedType", "ct", "Zementestrich (CT)", "CT"), item("screedType", "caf", "Calciumsulfat-Fließestrich (CAF)", "CAF"),
        item("baseLeveling", "cement", "Zementärer Ausgleich"), item("strengthClass", "C25-F4", "C25-F4"),
    ))

    private fun project(vararg values: Pair<String, Any>): Map<String, JsonElement> = values.associate { (key, value) ->
        key to when (value) {
            is Number -> JsonPrimitive(value)
            is Boolean -> JsonPrimitive(value)
            else -> JsonPrimitive(value.toString())
        }
    }

    @Test
    fun `Menge und Materialvorschlag`() {
        val project = project("totalArea" to 142.5, "nominalThicknessMm" to 65, "screedType" to "ct", "underfloorHeating" to true, "construction" to "heated",
            "insulation" to "EPS 035 DEO", "insulationThicknessMm" to 40)
        assertEquals("Ungefähr 9,3 m³ Estrich", SiteSetup.volumeText(project))
        val lines = SiteSetup.materials(project, lists, "2027-01-11")
        assertEquals(listOf("Estrichsand", "Zement", "EPS 035 DEO, 40 mm", "Randdämmstreifen", "PE-Folie", "Estrichzusatz für Heizestrich", "Fugenprofil"), lines.map { it.description })
        assertEquals(listOf(16.5, 112.0, 150.0, 143.0, 157.0, 1.0, 4.0), lines.map { it.quantity })
        assertTrue(lines.all { it.draft && it.neededBy == "2027-01-11" })
        assertEquals("Calciumsulfat-Fließestrich (CAF)", SiteSetup.materials(project + project("screedType" to "caf"), lists).first().description)
        assertTrue(SiteSetup.materials(emptyMap(), lists).isEmpty())
        assertNull(SiteSetup.volumeText(project("totalArea" to 10)))
    }

    @Test
    fun `Übersicht, Aufbau und Fläche in einem Satz`() {
        val project = project("totalArea" to 142.5, "nominalThicknessMm" to 65, "screedType" to "ct", "strengthClass" to "C25-F4", "floors" to "EG, OG", "underfloorHeating" to true)
        assertEquals("Heizestrich CT-C25-F4, 65 mm", SiteSetup.buildUpText(project, lists))
        assertEquals("142,5 m², EG und OG", SiteSetup.areaText(project))
        assertEquals("KG, EG und OG", SiteSetup.areaText(project("floors" to "KG, EG, OG")))
        assertNull(SiteSetup.buildUpText(emptyMap(), lists))
        assertNull(SiteSetup.areaText(emptyMap()))
        assertEquals("Zementärer Ausgleich", SiteSetup.buildUpText(project("baseLeveling" to "cement"), lists))
        assertEquals("Heizestrich CA-C25-F4", SiteSetup.buildUpText(project("strengthClass" to "CA-C25-F4", "screedType" to "caf", "construction" to "heated"), lists))
    }

    @Test
    fun `Ähnliche Baustelle, Aufbau ja, Termine, Fläche und Ortsangaben nein`() {
        val source = project("screedType" to "ct", "totalArea" to 100, "desiredDate" to "2026-01-01", "buildingAccess" to "Hof", "mixingSitePhotoIds" to "x") + ("insulation" to JsonNull)
        assertEquals(setOf("screedType"), SiteSetup.copied(source).keys)
    }

    @Test
    fun `Freie Kolonne, die eigene zuerst, nur besetzte ohne Einsatz`() {
        val plan = EstrichOneApi.json.decodeFromString(DayPlan.serializer(), """{"day":"2027-01-11","crews":[
            {"id":"a","name":"A","members":[{"id":"1","name":"X","absenceNote":"Urlaub"}]},
            {"id":"b","name":"B","members":[{"id":"2","name":"Y"}]},
            {"id":"c","name":"C","isMine":true,"members":[{"id":"3","name":"Z"}]}]}""")
        assertEquals("C", SiteSetup.freeCrew(plan)?.name)
        assertEquals("B", SiteSetup.freeCrew(plan.copy(crews = plan.crews.dropLast(1)))?.name)
        assertNull(SiteSetup.freeCrew(DayPlan("2027-01-11")))
    }

    @Test
    fun `Kunde und Bauakte zur Adresse, unabhängig von der Schreibweise`() {
        fun entity(type: String, id: String, vararg data: Pair<String, Any?>) = LocalEntity(type, id, json(*data), SyncState.Synced)
        val contact = Contact(entity(EntityTypes.CONTACT, "k1", "name" to "Markus Huber", "street" to "Musterstr. 12", "city" to "Landshut"))
        val site = Bauakte(entity(EntityTypes.BAUAKTE, "b1", "title" to "Huber", "street" to "Am Anger 3", "city" to "Landshut", "customerId" to "k1"))
        assertEquals("k1", SiteSetup.customer("Musterstraße 12", "landshut", listOf(contact), emptyList())?.id)
        assertEquals("k1", SiteSetup.customer("am anger 3", "Landshut", listOf(contact), listOf(site))?.id)
        assertNull(SiteSetup.customer("Musterstraße 13", "Landshut", listOf(contact), listOf(site)))
        assertNull(SiteSetup.customer("Musterstraße 12", "", listOf(contact), listOf(site)))
        assertEquals(listOf("b1"), SiteSetup.sameAddress("Am Anger 3", "Landshut", listOf(site)).map { it.id })
    }

    @Test
    fun `Anlieferung, Auswahl und eigener Hinweis`() {
        val rigid = SiteDelivery.Rigid.set(project("semiTrailerNote" to "Zufahrt eng"))
        assertEquals(project("semiTrailerNote" to "Nur Solofahrzeug, Zufahrt eng", "semiTrailerAccess" to false), rigid)
        assertEquals(SiteDelivery.Rigid, SiteDelivery.of(rigid))
        val van = SiteDelivery.Van.set(rigid)
        assertEquals(JsonPrimitive("Nur Transporter, Zufahrt eng"), van["semiTrailerNote"])
        assertEquals(SiteDelivery.Van, SiteDelivery.of(van))
        assertEquals(JsonPrimitive("Zufahrt eng"), SiteDelivery.SemiTrailer.set(van)["semiTrailerNote"])
        assertNull(SiteDelivery.of(emptyMap()))
    }

    @Test
    fun `Anfrage, Fläche, Estrichart nach Bezeichnung und Wunschtermin`() {
        val inquiry = Inquiry(id = "e1", calledAt = "2027-01-02T08:00:00Z", areaSquareMeters = 120.0, screedType = "zementestrich (ct)", desiredStart = "2027-03-01")
        assertEquals(project("totalArea" to 120.0, "screedType" to "ct", "desiredDate" to "2027-03-01"), SiteSetup.project(inquiry, schema, lists))
        val conversion = InquiryConversion.of(InquiryDetail(inquiry.copy(callerName = "Markus Huber", siteStreet = "Am Anger 3", siteCity = "Landshut"), updateMails = "on"))
        assertEquals("Huber, Landshut", conversion.title)
        assertTrue(conversion.createCustomer && conversion.notifyCustomer && conversion.copyFiles)
    }
}

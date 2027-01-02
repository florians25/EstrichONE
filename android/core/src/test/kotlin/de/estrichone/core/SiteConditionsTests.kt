package de.estrichone.core

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.jsonObject
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class SiteConditionsTests {
    private val schema: FormSchema = run {
        val data = Json.parseToJsonElement("""
            {"key":"bauakte","version":5,"groups":[
             {"key":"bauvorhaben","label":"Bauvorhaben","fields":[
              {"key":"objectType","label":"Objektart","type":"select","list":"objectType","path":"project.objectType"},
              {"key":"desiredDate","label":"Wunschtermin","type":"date","path":"project.desiredDate"},
              {"key":"plannedStart","label":"Ausführung von","type":"date","path":"plannedStart"},
              {"key":"plannedEnd","label":"Ausführung bis","type":"date","path":"plannedEnd"},
              {"key":"priority","label":"Priorität","type":"select","list":"priority","path":"project.priority"}]},
             {"key":"baustelle","label":"Baustelle","fields":[
              {"key":"buildingAccess","label":"Zugang zum Gebäude","type":"text","path":"project.buildingAccess"},
              {"key":"mixingSite","label":"Mischplatz","type":"text","path":"project.mixingSite","photos":true},
              {"key":"waterOnSite","label":"Wasser vor Ort","type":"boolean","path":"project.waterOnSite"},
              {"key":"waterOnSiteLocation","label":"Ort Wasseranschluss","type":"text","path":"project.waterOnSiteLocation","showIf":"waterOnSite"},
              {"key":"residualSand","label":"Restsand","type":"select","list":"residualSand","path":"project.residualSand"}]},
             {"key":"eigene","label":"Eigene Felder","fields":[
              {"key":"kran","label":"Kranstellplatz","type":"text","path":"project.custom.kran"},
              {"key":"anfahrt","label":"Anfahrt","type":"textarea","path":"project.custom.anfahrt"}]}]}
        """.trimIndent()).jsonObject
        FormSchema.from(LocalEntity(EntityTypes.FORM_SCHEMA, "0193a1b2-0000-7000-8000-0000000000f2", data, SyncState.Synced))
    }

    @Test
    @DisplayName("Übersicht der Bauakte zeigt alle Bedingungen, fehlende als „Nicht erfasst“")
    fun allLinesWithMissing() {
        val project = Json.parseToJsonElement("""{"waterOnSite":true,"waterOnSiteLocation":"Außenhahn Garage"}""").jsonObject
        val lines = SiteConditionLines.allLines(project)
        assertEquals(listOf("buildingAccess", "delivery", "mixingSite", "water", "power", "residualSand"), lines.map { it.key })
        assertEquals(listOf("Nicht erfasst", "Nicht erfasst", "Nicht erfasst", "Ja, Außenhahn Garage", "Nicht erfasst", "Nicht erfasst"), lines.map { it.value })
        assertEquals(listOf("buildingAccess", "semiTrailerAccess", "mixingSite", "waterOnSite", "powerOnSite", "residualSand"),
            lines.map { SiteConditionLines.fieldKey(it.key) })
    }

    @Test
    @DisplayName("Ort des Wasseranschlusses nur bei „ja“, bei „nein“ geleert")
    fun showIf() {
        val location = schema.fields.first { it.key == "waterOnSiteLocation" }
        assertEquals("waterOnSite", location.showIf)
        assertFalse(schema.isShown(location, emptyMap()))
        assertTrue(schema.isShown(location, mapOf("waterOnSite" to JsonPrimitive(true))))
        assertEquals(JsonNull, schema.clearingHidden(mapOf("waterOnSite" to JsonPrimitive(false), "waterOnSiteLocation" to JsonPrimitive("Außenhahn")))["waterOnSiteLocation"])
        assertEquals(JsonPrimitive("Außenhahn"),
            schema.clearingHidden(mapOf("waterOnSite" to JsonPrimitive(true), "waterOnSiteLocation" to JsonPrimitive("Außenhahn")))["waterOnSiteLocation"])
    }

    @Test
    @DisplayName("Schritte der Anlage: Objekt, Bedingungen, Termine ohne Ausführung von/bis, Freitexte zuletzt")
    fun creationParts() {
        val parts = schema.creationParts()
        assertEquals(listOf("bauvorhaben", "eigene"), parts.objectGroups.map { it.key })
        assertEquals(listOf("objectType", "kran"), parts.objectGroups.flatMap { it.fields }.map { it.key })
        assertEquals(listOf("buildingAccess", "mixingSite", "waterOnSite", "waterOnSiteLocation", "residualSand"), parts.conditions.map { it.key })
        assertEquals(listOf("desiredDate", "priority"), parts.schedule.map { it.key })
        assertEquals(listOf("anfahrt"), parts.texts.map { it.key })
    }

    @Test
    @DisplayName("Fotos zum Mischplatz unter mixingSitePhotoIds; eigene Felder ohne")
    fun photoKey() {
        assertEquals("mixingSitePhotoIds", schema.fields.first { it.key == "mixingSite" }.photoKey)
        assertNull(schema.fields.first { it.key == "buildingAccess" }.photoKey)
        assertNull(schema.fields.first { it.key == "kran" }.copy(photos = true).photoKey)
    }
}

class SiteConditionLinesTests {
    private fun project(json: String) = Json.parseToJsonElement(json).jsonObject
    private fun texts(json: String, lists: ValueLists? = null) = SiteConditionLines.lines(project(json), lists).map { "${it.label}: ${it.value}" }

    @Test
    @DisplayName("Alle Angaben in fester Reihenfolge wie Server, Web und iOS; Wunschtermin lesbar")
    fun allLines() {
        val json = """{"buildingAccess":" Schlüssel beim Nachbarn ","semiTrailerAccess":false,"semiTrailerNote":"Zufahrt nur bis 7,5 t",
            "mixingSite":"Hofeinfahrt links","waterOnSite":true,"waterOnSiteLocation":"Außenhahn Garage","powerOnSite":true,
            "powerOnSiteLocation":"Baustromverteiler Einfahrt","residualSand":"bigPack","desiredDate":"2027-03-15"}"""
        assertEquals(listOf("Zugang zum Gebäude: Schlüssel beim Nachbarn", "Anlieferung: Kein Sattelzug, Zufahrt nur bis 7,5 t", "Mischplatz: Hofeinfahrt links",
            "Wasser vor Ort: Ja, Außenhahn Garage", "Strom vor Ort: Ja, Baustromverteiler Einfahrt", "Restsand: BigPack"), texts(json))
        assertEquals("15.03.2027", SiteConditionLines.desiredDateText(project(json)))
        assertEquals(listOf("Zugang zum Gebäude", "Wasser vor Ort", "Strom vor Ort", "Restsand"),
            SiteConditionLines.lines(project(json)).filter { it.key in SiteConditionLines.CREW_KEYS }.map { it.label })
    }

    @Test
    @DisplayName("Werteliste, Fotos ohne Text und „nicht erfasst“ nur, wenn sonst etwas erfasst ist")
    fun missingAndLists() {
        val lists = ValueLists(listOf(ValueListItem("residualSand", "silo", "Silo", null, 0, true)))
        assertEquals(listOf("Anlieferung: Sattelzug möglich", "Mischplatz: 2 Fotos", "Wasser vor Ort: Nicht erfasst", "Strom vor Ort: Nicht erfasst", "Restsand: Silo"),
            texts("""{"semiTrailerAccess":true,"mixingSitePhotoIds":["a","b"],"residualSand":"silo"}""", lists))
        assertEquals(listOf("Wasser vor Ort: Nicht erfasst", "Strom vor Ort: Nein"), texts("""{"powerOnSite":false}"""))
        assertEquals(emptyList<String>(), texts("""{"screedType":"ct","waterOnSiteLocation":"  "}"""))
        assertNull(SiteConditionLines.desiredDateText(project("{}")))
    }
}

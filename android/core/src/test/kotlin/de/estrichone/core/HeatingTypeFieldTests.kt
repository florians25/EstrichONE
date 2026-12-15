package de.estrichone.core

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.jsonObject
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class HeatingTypeFieldTests {
    private fun schema(key: String, json: String): FormSchema {
        val data = Json.parseToJsonElement(json).jsonObject
        return FormSchema.from(LocalEntity(EntityTypes.FORM_SCHEMA, "0193a1b2-0000-7000-8000-00000000${key}", data, SyncState.Synced))
    }

    private val bauakte = schema("00f3", """
        {"key":"bauakte","version":6,"groups":[{"key":"estrich","label":"Estrich","fields":[
          {"key":"underfloorHeating","label":"Fußbodenheizung","type":"boolean","path":"project.underfloorHeating"},
          {"key":"heatingType","label":"Art der Fußbodenheizung","type":"select","list":"heatingType","path":"project.heatingType","showIf":"underfloorHeating"},
          {"key":"waterOnSite","label":"Wasser vor Ort","type":"boolean","path":"project.waterOnSite"},
          {"key":"waterOnSiteLocation","label":"Ort Wasseranschluss","type":"text","path":"project.waterOnSiteLocation","showIf":"waterOnSite"}]}]}
    """.trimIndent())

    @Test
    @DisplayName("Art der Fußbodenheizung nur bei „ja“; bei „nein“ bleibt der Wert gespeichert, der Ort des Wasseranschlusses nicht")
    fun basics() {
        val type = bauakte.fields.first { it.key == "heatingType" }
        assertEquals(listOf("underfloorHeating", "heatingType"), bauakte.fields.take(2).map { it.key })
        assertFalse(bauakte.isShown(type, emptyMap()))
        assertFalse(bauakte.isShown(type, mapOf("underfloorHeating" to JsonPrimitive(false))))
        assertTrue(bauakte.isShown(type, mapOf("underfloorHeating" to JsonPrimitive(true))))
        val cleaned = bauakte.clearingHidden(mapOf("underfloorHeating" to JsonPrimitive(false), "heatingType" to JsonPrimitive("water"),
            "waterOnSite" to JsonPrimitive(false), "waterOnSiteLocation" to JsonPrimitive("Außenhahn")))
        assertEquals(JsonPrimitive("water"), cleaned["heatingType"])
        assertEquals(kotlinx.serialization.json.JsonNull, cleaned["waterOnSiteLocation"])
    }

    @Test
    @DisplayName("Erstbegehung: Art der Fußbodenheizung erst bei Fußbodenheizung „ja“")
    fun inspection() {
        val inspection = schema("00f4", """
            {"key":"erstbegehung","version":2,"groups":[{"key":"messwerte","label":"Messwerte und Aufbau","fields":[
              {"key":"underfloorHeating","label":"Fußbodenheizung","type":"boolean","target":"project.underfloorHeating"},
              {"key":"heatingType","label":"Art der Fußbodenheizung","type":"select","list":"heatingType","target":"project.heatingType","showIf":"underfloorHeating"},
              {"key":"water","label":"Wasser vor Ort","type":"boolean","target":"project.waterOnSite"}]}]}
        """.trimIndent())
        val type = inspection.fields.first { it.key == "heatingType" }
        val water = inspection.fields.first { it.key == "water" }
        assertFalse(inspection.isShownFlat(type) { false })
        assertTrue(inspection.isShownFlat(type) { it == "underfloorHeating" })
        assertTrue(inspection.isShownFlat(water) { false })
    }
}

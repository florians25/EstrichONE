package de.estrichone.core

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.jsonObject
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class KeyFieldsTests {
    private fun schema(keyFields: String?): FormSchema {
        val extra = keyFields?.let { ""","keyFields":$it""" } ?: ""
        val data = Json.parseToJsonElement("""
            {"key":"bauakte","version":4,"groups":[
             {"key":"bauvorhaben","label":"Bauvorhaben","fields":[
              {"key":"objectType","label":"Objektart","type":"select","list":"objectType","path":"project.objectType"},
              {"key":"totalArea","label":"Gesamtfläche","type":"number","unit":"m²","path":"project.totalArea"},
              {"key":"plannedStart","label":"Ausführung von","type":"date","path":"plannedStart"},
              {"key":"desiredDate","label":"Wunschtermin","type":"date","path":"project.desiredDate"}]},
             {"key":"estrich","label":"Estrich","fields":[
              {"key":"screedType","label":"Estrichart","type":"select","list":"screedType","path":"project.screedType"},
              {"key":"nominalThicknessMm","label":"Nenndicke","type":"integer","unit":"mm","path":"project.nominalThicknessMm"},
              {"key":"notizen","label":"Notizen","type":"textarea","path":"project.custom.notizen"}]}]$extra}
        """.trimIndent()).jsonObject
        return FormSchema.from(LocalEntity(EntityTypes.FORM_SCHEMA, "0193a1b2-0000-7000-8000-0000000000f1", data, SyncState.Synced))
    }

    @Test
    @DisplayName("Wichtigste Angaben: Auswahl des Büros in ihrer Reihenfolge, ohne Freitexte, unbekannte und doppelte Felder")
    fun configured() {
        assertEquals(listOf("totalArea", "screedType"),
            schema("""["totalArea","notizen","gibtEsNicht","screedType","totalArea"]""").keyFieldList().map { it.key })
        assertTrue(schema("[]").keyFieldList().isEmpty())
    }

    @Test
    @DisplayName("Wichtigste Angaben: ältere Server ohne Auswahl nutzen die Vorgabe mit Projektart und Estrichdaten")
    fun fallback() {
        val older = schema(null)
        assertNull(older.keyFields)
        assertTrue(FormSchema.DEFAULT_KEY_FIELDS.size <= FormSchema.MAX_KEY_FIELDS)
        assertEquals(listOf("projectType", "screedType", "baseLeveling"), FormSchema.DEFAULT_KEY_FIELDS.take(3))
        assertEquals(listOf("screedType", "nominalThicknessMm", "totalArea", "desiredDate"), older.keyFieldList().map { it.key })
        assertEquals(5, schema("""["objectType","totalArea","plannedStart","screedType","nominalThicknessMm"]""").keyFieldList().size)
    }

    @Test
    @DisplayName("Datum der Basisdaten lesbar, Bemerkungen stehen nicht bei den Hinweisen")
    fun dateAndRemarks() {
        val start = schema(null).fields.first { it.key == "plannedStart" }
        assertEquals("10.12.2026", start.display(JsonPrimitive("2026-12-10"), ValueLists(emptyList())))
        val b = Bauakte(LocalEntity(EntityTypes.BAUAKTE, "0193a1b2-0000-7000-8000-000000000001", JsonObject(mapOf(
            "title" to JsonPrimitive("EFH"), "description" to JsonPrimitive("Estrich erst nach Freigabe"), "siteNotes" to JsonPrimitive("Hund im Hof"))), SyncState.Synced))
        assertEquals(listOf("siteNotes"), FreeText.blocks(b, schema(null)).map { it.key })
        assertEquals("Bemerkungen", FreeText.REMARKS_LABEL)
        assertEquals("Keine Bemerkungen", FreeText.REMARKS_EMPTY)
    }
}

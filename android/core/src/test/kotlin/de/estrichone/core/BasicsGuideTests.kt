package de.estrichone.core

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.jsonObject
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

/** Geführte Erfassung der Basisdaten (wie iOS BasicsGuideTests), erfundene Werte. */
class BasicsGuideTests {
    private fun schema(keyFields: String = """["screedType","nominalThicknessMm","totalArea","underfloorHeating","desiredDate"]"""): FormSchema {
        val data = Json.parseToJsonElement("""
            {"key":"bauakte","version":7,"keyFields":$keyFields,"groups":[
             {"key":"bauvorhaben","label":"Bauvorhaben","fields":[
              {"key":"objectType","label":"Objektart","type":"select","list":"objectType","path":"project.objectType"},
              {"key":"totalArea","label":"Gesamtfläche","type":"number","unit":"m²","path":"project.totalArea"},
              {"key":"floors","label":"Geschosse","type":"text","path":"project.floors"},
              {"key":"plannedStart","label":"Ausführung von","type":"date","path":"plannedStart"},
              {"key":"desiredDate","label":"Wunschtermin","type":"date","path":"project.desiredDate"},
              {"key":"priority","label":"Priorität","type":"select","list":"priority","path":"project.priority"}]},
             {"key":"estrich","label":"Estrich","fields":[
              {"key":"screedType","label":"Estrichart","type":"select","list":"screedType","path":"project.screedType","required":true},
              {"key":"nominalThicknessMm","label":"Nenndicke","type":"integer","unit":"mm","path":"project.nominalThicknessMm"},
              {"key":"underfloorHeating","label":"Fußbodenheizung","type":"boolean","path":"project.underfloorHeating"}]},
             {"key":"baustelle","label":"Baustelle","fields":[
              {"key":"buildingAccess","label":"Zugang zum Gebäude","type":"text","path":"project.buildingAccess"},
              {"key":"mixingSite","label":"Mischplatz","type":"text","path":"project.mixingSite","photos":true},
              {"key":"waterOnSite","label":"Wasser vor Ort","type":"boolean","path":"project.waterOnSite"},
              {"key":"waterOnSiteLocation","label":"Wo?","type":"text","path":"project.waterOnSiteLocation","showIf":"waterOnSite"},
              {"key":"residualSand","label":"Restsand","type":"select","list":"residualSand","path":"project.residualSand"}]},
             {"key":"eigene","label":"Eigene Angaben","fields":[
              {"key":"fliesen","label":"Fliesenleger","type":"text","path":"project.custom.fliesen"},
              {"key":"notizen","label":"Notizen Kolonne","type":"textarea","path":"project.custom.notizen"}]}]}
        """.trimIndent()).jsonObject
        return FormSchema.from(LocalEntity(EntityTypes.FORM_SCHEMA, "0193a1b2-0000-7000-8000-0000000000f7", data, SyncState.Synced))
    }

    @Test
    @DisplayName("Schritte in der Reihenfolge von Web und Anlage, Felder je Schritt")
    fun steps() {
        val guide = BasicsGuide(schema())
        assertEquals(listOf("Objekt und Estrich", "Baustellenbedingungen", "Termine", "Beteiligte", "Freitexte"), BasicsStep.entries.map { it.title })
        assertEquals(listOf("objectType", "totalArea", "floors", "screedType", "nominalThicknessMm", "underfloorHeating", "fliesen"),
            guide.fields(BasicsStep.Object).map { it.key })
        assertEquals(listOf("buildingAccess", "mixingSite", "waterOnSite", "waterOnSiteLocation", "residualSand"), guide.fields(BasicsStep.Conditions).map { it.key })
        assertEquals(listOf("desiredDate", "priority"), guide.fields(BasicsStep.Schedule).map { it.key })
        assertTrue(guide.fields(BasicsStep.Parties).isEmpty())
        assertEquals(listOf("notizen"), guide.fields(BasicsStep.Texts).map { it.key })
        assertNull(guide.stepContaining("plannedStart"))
        assertEquals(BasicsStep.Conditions, guide.stepContaining("residualSand"))
        assertEquals(BasicsStep.Conditions, BasicsStep.Object.next)
        assertNull(BasicsStep.Texts.next)
        assertEquals(4, BasicsStep.Parties.number)
        assertEquals(BasicsStep.Schedule, BasicsStep.of("schedule"))
        assertTrue(schema().fields.first { it.key == "screedType" }.required)
    }

    @Test
    @DisplayName("Markierung: fehlende Pflicht- und wichtige Angaben je Schritt, ausgeblendete zählen nicht")
    fun completeness() {
        val guide = BasicsGuide(schema())
        val values = mutableMapOf<String, kotlinx.serialization.json.JsonElement>("totalArea" to JsonPrimitive(142.5), "waterOnSite" to JsonPrimitive(false))
        val objectState = guide.state(BasicsStep.Object, values)
        assertEquals(listOf("Estrichart"), objectState.missingRequired)
        assertEquals(listOf("Nenndicke", "Fußbodenheizung"), objectState.missingImportant)
        assertEquals("Noch offen: Estrichart, Nenndicke, Fußbodenheizung", objectState.openText)
        assertEquals(1, objectState.filled)
        assertEquals(7, objectState.total)
        val conditions = guide.state(BasicsStep.Conditions, values)
        assertEquals(4, conditions.total)
        assertFalse(conditions.isMarked)
        assertEquals(listOf("Wunschtermin"), guide.state(BasicsStep.Schedule, values).missingImportant)
        assertEquals(BasicsStep.Object, guide.firstOpenStep(values))
        assertEquals(BasicsStep.Object, guide.firstStepMissingRequired(values))

        values["screedType"] = JsonPrimitive("ct")
        values["nominalThicknessMm"] = JsonPrimitive(65)
        values["underfloorHeating"] = JsonPrimitive(true)
        values["desiredDate"] = JsonPrimitive("2027-03-15")
        assertFalse(guide.state(BasicsStep.Object, values).isMarked)
        assertNull(guide.firstStepMissingRequired(values))
        values["screedType"] = JsonPrimitive("  ")
        assertEquals(listOf("Estrichart"), guide.state(BasicsStep.Object, values).missingRequired)
        assertEquals(setOf("totalArea"), BasicsGuide(schema("""["totalArea"]""")).importantKeys)
    }

    @Test
    @DisplayName("Eingabe je Feld: Kacheln für kurze Listen und Ja/Nein, Plus und Minus für Zahlen, Diktat bei Texten vor Ort")
    fun inputs() {
        val schema = schema()
        val guide = BasicsGuide(schema)
        val lists = ValueLists(listOf("container" to "Container", "bigPack" to "BigPack", "staysOnSite" to "Bleibt vor Ort")
            .mapIndexed { i, (k, l) -> ValueListItem("residualSand", k, l, null, i, true) } +
            (1..8).map { ValueListItem("screedType", "s$it", "Estrich $it", null, it, true) })
        fun field(key: String) = schema.fields.first { it.key == key }
        assertEquals(BasicsInput.Tiles, BasicsGuide.input(field("residualSand"), lists))
        assertEquals(BasicsInput.List, BasicsGuide.input(field("screedType"), lists))
        assertEquals(BasicsInput.YesNo, BasicsGuide.input(field("underfloorHeating"), lists))
        assertEquals(BasicsInput.Stepper, BasicsGuide.input(field("nominalThicknessMm"), lists))
        assertEquals(BasicsInput.Floors, BasicsGuide.input(field("floors"), lists))
        assertEquals(BasicsInput.Date, BasicsGuide.input(field("desiredDate"), lists))
        assertEquals(BasicsInput.LongText, BasicsGuide.input(field("notizen"), lists))
        assertTrue(guide.offersDictation(field("buildingAccess")))
        assertTrue(guide.offersDictation(field("notizen")))
        assertFalse(guide.offersDictation(field("fliesen")))
        // Lange Werte (z. B. Produktnamen) als Zeilen untereinander statt abgeschnitten in schmalen Kacheln.
        assertFalse(BasicsGuide.tilesAsRows(listOf("Container", "BigPack", "Bleibt vor Ort")))
        assertTrue(BasicsGuide.tilesAsRows(listOf("Keine", "Trockenbausystem Dünnschicht 14 mm")))

        val thickness = field("nominalThicknessMm")
        assertEquals(5.0, BasicsGuide.stepSize(thickness))
        assertEquals(5.0, BasicsGuide.stepped(null, 1, thickness))
        assertEquals(65.0, BasicsGuide.stepped(63.0, 1, thickness))
        assertEquals(60.0, BasicsGuide.stepped(63.0, -1, thickness))
        assertEquals(0.0, BasicsGuide.stepped(0.0, -1, thickness))
        val area = field("totalArea")
        assertEquals(143.0, BasicsGuide.stepped(142.5, 1, area))
        assertEquals(142.0, BasicsGuide.stepped(142.5, -1, area))
        assertEquals("65", BasicsGuide.numberText(65.0))
        assertEquals("142,5", BasicsGuide.numberText(142.5))
        assertEquals("", BasicsGuide.numberText(null))
    }

    @Test
    @DisplayName("Entwurf: leer ohne Änderung, Rückweg auf den alten Wert ist keine Änderung, Speichern und Laden über die Entwürfe")
    fun draft() {
        val base = mapOf("screedType" to JsonPrimitive("ct"), "nominalThicknessMm" to JsonPrimitive(65),
            "custom" to JsonObject(mapOf("fliesen" to JsonPrimitive("Fa. Beispiel"))))
        val unchanged = BasicsDraft(base + ("residualSand" to JsonNull) + ("nominalThicknessMm" to JsonPrimitive(65.0)), "Schlüssel beim Nachbarn ", "",
            BasicsStep.Conditions, base, "Schlüssel beim Nachbarn", "")
        assertFalse(unchanged.hasChanges)
        assertTrue(unchanged.fields().isEmpty())

        val changed = unchanged.copy(values = base + ("residualSand" to JsonPrimitive("bigPack")) +
            ("custom" to JsonObject(mapOf("fliesen" to JsonPrimitive("Fa. Muster")))), remarks = "Pumpe am Straßenrand")
        assertTrue(changed.hasChanges)
        assertEquals(listOf("custom.fliesen", "residualSand"), changed.changedKeys)

        val drafts = Drafts(MemoryStorage())
        val akte = "0193a1b2-0000-7000-8000-0000000000a1"
        drafts.save(BasicsDraft.FORM, akte, changed.fields())
        val restored = BasicsDraft.from(drafts.load(BasicsDraft.FORM, akte))!!
        assertEquals(BasicsStep.Conditions, restored.step)
        assertEquals("Pumpe am Straßenrand", restored.remarks)
        assertEquals(JsonPrimitive("bigPack"), restored.values["residualSand"])
        assertTrue(restored.hasChanges)
        assertEquals(changed.changedKeys, restored.changedKeys)
        drafts.clear(BasicsDraft.FORM, akte)
        assertNull(BasicsDraft.from(drafts.load(BasicsDraft.FORM, akte)))
    }

    @Test
    @DisplayName("Wert setzen: eigene Felder unter custom, andere eigene Angaben bleiben; allFields auch ohne Änderung")
    fun setting() {
        val schema = schema()
        val guide = BasicsGuide(schema)
        val base = mapOf<String, kotlinx.serialization.json.JsonElement>("custom" to JsonObject(mapOf("notizen" to JsonPrimitive("Pumpe links"))))
        val fliesen = schema.fields.first { it.key == "fliesen" }
        val set = BasicsGuide.setting(fliesen, JsonPrimitive("Fa. Beispiel"), base)
        assertEquals(JsonPrimitive("Fa. Beispiel"), schema.valueOf(fliesen, set))
        assertEquals(JsonPrimitive("Pumpe links"), (set["custom"] as JsonObject)["notizen"])
        val thickness = schema.fields.first { it.key == "nominalThicknessMm" }
        val withThickness = BasicsGuide.setting(thickness, JsonPrimitive(65), set)
        assertEquals(1, guide.state(BasicsStep.Object, withThickness).missingRequired.size)
        val cleared = BasicsGuide.setting(thickness, null, withThickness)
        assertTrue(BasicsGuide.isEmpty(schema.valueOf(thickness, cleared)))

        val draft = BasicsDraft(base, "", "", BasicsStep.Conditions, base, "", "")
        assertTrue(draft.fields().isEmpty())
        assertEquals(BasicsStep.Conditions, BasicsDraft.from(draft.allFields())!!.step)
    }
}

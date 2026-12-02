package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

@DisplayName("Materialanforderungen: anfordern offline, Prüfung, Artikelsuche, Antwort des Servers")
class MaterialRequestTests {
    private val catalog = OrderCatalog("lexware", false, listOf(
        OrderArticle("0193a1b2-0000-7000-8000-0000000d0301", "lexware", "Zementestrich CT-C25-F4", "ZE-2540", "Sack", "Baustoffhandel Isartal KG"),
        OrderArticle("0193a1b2-0000-7000-8000-0000000d0302", "material", "EPS 035 DEO 40 mm", "EPS-40", "m²", "Dämmstoffe Süd GmbH"),
    ))

    @Test
    fun `Artikelsuche nach Bezeichnung, Artikelnummer und Lieferant`() {
        assertEquals(listOf("ZE-2540"), catalog.search("ze-25").map { it.articleNumber })
        assertEquals(listOf("EPS 035 DEO 40 mm"), catalog.search("dämmstoffe").map { it.name })
        assertEquals(2, catalog.search("").size)
        assertTrue(catalog.sourceHint.contains("ausschließlich aus Lexware Office"))
    }

    @Test
    fun `Prüfung und Nutzdaten ohne Lieferant`() {
        var draft = MaterialRequestDraft()
        assertEquals("Bitte mindestens einen Artikel mit Menge erfassen.", draft.validate())
        draft = draft.add(catalog.articles[0]).add(catalog.articles[0])
        assertEquals(1, draft.lines.size)
        assertEquals("Position 1: Bitte eine Menge größer als 0 angeben.", draft.validate())
        draft = draft.copy(lines = draft.lines.map { it.copy(quantity = "2,5", notes = " auf Palette ") })
        assertNull(draft.validate())
        val payload = draft.payload("b1")
        assertFalse(payload.containsKey("supplierId"))
        val line = payload.arr("lines")!!.first() as kotlinx.serialization.json.JsonObject
        assertEquals(catalog.articles[0].id, line.str("catalogItemId"))
        assertNull(line.str("materialId"))
        assertEquals(2.5, line.num("quantity"))
        assertEquals("auf Palette", line.str("notes"))
        assertEquals("60", MaterialRequestDraft.text(60.0))
    }

    @Test
    fun `Anforderung geht offline in die Outbox`() {
        val store = LocalStore(MemoryStorage())
        val recorder = MaterialRequestRecorder(store)
        assertThrows<IllegalArgumentException> { recorder.record(MaterialRequestDraft(), "b1") }
        val draft = MaterialRequestDraft().add(catalog.articles[1]).let { d -> d.copy(lines = d.lines.map { it.copy(quantity = "120") }) }
        val id = recorder.record(draft, "b1")
        val ops = store.backend.outbox()
        assertEquals(listOf("materialRequest.create"), ops.map { it.type })
        assertEquals("b1", ops[0].payload.str("bauakteId"))
        assertEquals("android", ops[0].payload.str("source"))
        val pending = recorder.pending("b1")
        assertEquals(listOf(id), pending.map { it.id })
        assertEquals("120 m² EPS 035 DEO 40 mm", pending[0].summary)
        recorder.rememberCatalog(catalog)
        assertEquals(2, recorder.cachedCatalog()?.articles?.size)
    }

    @Test
    fun `Antwort des Servers mit Stand und Quelle`() {
        val json = """
            [{"id":"r1","bauakteId":"b1","requestedByName":"Max Huber","requestedAt":"2026-12-02T08:00:00+00:00","neededBy":"2026-12-07","notes":null,
              "canEdit":false,"source":"ios","version":2,"bauakteNumber":null,"bauakteTitle":null,"requestedByUserId":"u",
              "lines":[{"id":"l1","position":1,"description":"Zementestrich","quantity":60,"unit":"Sack","status":"ordered","statusText":"Bestellt",
                "orderNumber":"B-2026-0012","deliveryDate":"2026-12-07","source":"lexware","catalogItemId":null,"materialId":null,"articleNumber":null,
                "notes":null,"orderId":null,"orderStatus":"ordered","decisionNote":null,"supplierName":"Baustoffhandel Isartal KG"},
               {"id":"l2","position":2,"description":"PE-Folie","quantity":2,"unit":"Rolle","status":"fromStock","decisionNote":"Regal 4"}]}]
        """.trimIndent()
        val requests = EstrichOneApi.json.decodeFromString(kotlinx.serialization.builtins.ListSerializer(MaterialRequest.serializer()), json)
        assertEquals(MaterialRequestStatus.Ordered, requests[0].lines[0].status)
        assertEquals("Bestellung B-2026-0012, Lieferung 07.12.2026", requests[0].lines[0].sourceText)
        assertEquals("Lager, Regal 4", requests[0].lines[1].sourceText)
        assertTrue(requests[0].neededText.startsWith("benötigt bis"))
        MaterialRequestStatus.entries.forEach { assertFalse(Regex("[–—·]").containsMatchIn(it.title)) }
    }
}

package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

@DisplayName("Einkaufsliste: offline über die Outbox, Abhaken, Artikelsuche, Antwort des Servers")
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
    fun `Einkaufsliste Menge mit Plus und Minus, Abhaken, Nutzdaten`() {
        var line = ShoppingLine.of(catalog.articles[0], "")
        assertEquals("Zementestrich CT-C25-F4", line.description)
        assertEquals("Sack", line.unit)
        line = line.step(1.0).step(1.0)
        assertEquals(3.0, line.quantity)
        assertEquals(1.0, line.step(-5.0).quantity)
        line = line.copy(status = MaterialRequestStatus.FromStock)
        assertTrue(line.isChecked)
        assertEquals("Auf Lager", line.statusText)
        val payload = line.payload("b1")
        assertEquals("fromStock", payload.str("status"))
        assertEquals(catalog.articles[0].id, payload.str("catalogItemId"))
        assertFalse(payload.containsKey("supplierId"))
        assertEquals("Kantenschutz", ShoppingLine.of(null, "  Kantenschutz ").description)
        assertEquals("2,5", ShoppingLine.text(2.5))
    }

    @Test
    fun `Einkaufsliste offline anlegen, ändern, entfernen und mit dem Serverstand zusammenführen`() {
        val store = LocalStore(MemoryStorage())
        val recorder = ShoppingListRecorder(store)
        assertThrows<IllegalArgumentException> { recorder.save(ShoppingLine(description = " "), "b1") }
        val server = listOf(MaterialRequest("r1", "b1", lines = listOf(
            MaterialRequestLine("l1", 1, description = "Zementestrich", quantity = 60.0, unit = "Sack", status = MaterialRequestStatus.Ordered, orderId = "o1",
                orderNumber = "B-2026-0012"),
            MaterialRequestLine("l2", 2, description = "PE-Folie", quantity = 2.0, unit = "Rolle"),
        )))
        recorder.remember(server, "b1")
        val line = ShoppingLine.of(null, "Kantenschutz")
        recorder.save(line, "b1")
        recorder.save(line.step(1.0), "b1")
        recorder.save(ShoppingLine.of(server[0].lines[1]).copy(status = MaterialRequestStatus.Delivered), "b1")
        recorder.delete("l1")
        val shown = recorder.lines("b1")
        assertEquals(listOf("Kantenschutz", "PE-Folie"), shown.map { it.description }.sorted())
        assertEquals(2.0, shown.first { it.description == "Kantenschutz" }.quantity)
        assertTrue(shown.first { it.description == "Kantenschutz" }.pending)
        assertEquals(MaterialRequestStatus.Delivered, shown.first { it.description == "PE-Folie" }.status)
        assertTrue(store.backend.outbox().all { it.type == "materialRequestLine.save" || it.type == "materialRequestLine.delete" })
        assertEquals("android", store.backend.outbox().first().payload.str("source"))
        assertTrue(ShoppingLine.of(server[0].lines[0]).locked)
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

    @Test
    fun `Material anfordern nur mit Modul Bestellungen und Recht, mit Leserecht nur Ansicht`() {
        val on = AppModules()
        val off = AppModules(mapOf(AppModules.ORDERS to false))
        val request = MaterialAccess.of(on, setOf("materials.request"))
        assertTrue(request.canSee && request.canRequest && request.offersRequest)
        assertFalse(request.canManage)
        val manage = MaterialAccess.of(on, setOf("materials.manage"))
        assertTrue(manage.offersRequest && manage.canManage)
        val read = MaterialAccess.of(on, setOf("materials.read"))
        assertTrue(read.canSee)
        assertFalse(read.offersRequest)
        val none = MaterialAccess.of(on, setOf("bauakten.read"))
        assertFalse(none.canSee || none.offersRequest)
        val moduleOff = MaterialAccess.of(off, setOf("materials.manage", "materials.read"))
        assertFalse(moduleOff.canSee || moduleOff.offersRequest || moduleOff.canManage)
        val cancelled = MaterialAccess.of(on, setOf("materials.request"), cancelled = true)
        assertTrue(cancelled.canSee)
        assertFalse(cancelled.offersRequest)
    }

    @Test
    fun `Eingabezeile mit Menge, Einheit und Artikelsuche`() {
        var draft = ShoppingDraft()
        assertFalse(draft.canAdd)
        assertNull(draft.line())
        draft = draft.typed("Randdämmstreifen").step(1.0).step(1.0).withUnit("Rolle")
        assertEquals(3.0, draft.quantity)
        assertEquals(1.0, draft.step(-9.0).quantity)
        val line = draft.line()!!
        assertEquals("Randdämmstreifen", line.description)
        assertEquals(3.0, line.quantity)
        assertEquals("Rolle", line.unit)
        assertNull(line.catalogItemId)
        assertEquals("Rolle", draft.cleared().unit)
        assertEquals("", draft.cleared().text)
        assertEquals(1.0, draft.cleared().quantity)
        assertEquals(2.5, draft.withQuantity("2,5").quantity)
        assertEquals(3.0, draft.withQuantity("0").quantity)

        val picked = ShoppingDraft().picked(catalog.articles[0]).step(1.0)
        assertEquals("Sack", picked.unit)
        val fromArticle = picked.line()!!
        assertEquals(catalog.articles[0].id, fromArticle.catalogItemId)
        assertEquals("ZE-2540", fromArticle.articleNumber)
        assertEquals(2.0, fromArticle.quantity)
        assertEquals("Stk", picked.cleared().unit)
        // Freitext weicht ab: wieder freie Zeile ohne Artikel.
        assertNull(picked.typed("Zementestrich lose").line()!!.catalogItemId)
    }

    @Test
    fun `Kurzfassung in der Bauakte zeigt offene Zeilen und den Stand`() {
        assertEquals("Noch nichts angefordert", ShoppingOverview.summary(emptyList()))
        val lines = listOf(
            ShoppingLine(description = "Kantenschutz", status = MaterialRequestStatus.Ordered),
            ShoppingLine(description = "Estrichzusatz"),
            ShoppingLine(description = "Folie", status = MaterialRequestStatus.Done),
            ShoppingLine(description = "Abgelehnt", status = MaterialRequestStatus.Rejected),
        )
        assertEquals(listOf("Estrichzusatz", "Kantenschutz"), ShoppingOverview.open(lines).map { it.description })
        assertEquals("2 offen, 1 erledigt", ShoppingOverview.summary(lines))
        assertEquals("1 offen", ShoppingOverview.summary(lines.take(1)))
    }

    @Test
    fun `Liste nach Stand gruppiert, Abhaken per Kreis, kurze Zusatzzeile`() {
        val lines = listOf(
            ShoppingLine(description = "kantenschutz", quantity = 4.0),
            ShoppingLine(description = "Estrichzusatz", quantity = 2.5, unit = "Eimer"),
            ShoppingLine(description = "Zementestrich", quantity = 60.0, unit = "Sack", articleNumber = "ZE-2540", status = MaterialRequestStatus.Ordered,
                orderNumber = "B-2026-0012", locked = true),
            ShoppingLine(description = "PE-Folie", unit = "Rolle", status = MaterialRequestStatus.FromStock),
            ShoppingLine(description = "Dübel", status = MaterialRequestStatus.Delivered, pending = true, notes = " 8 mm "),
            ShoppingLine(description = "Gold", status = MaterialRequestStatus.Rejected),
        )
        val sections = ShoppingOverview.sections(lines)
        assertEquals(listOf(ShoppingGroup.Open, ShoppingGroup.Ordered, ShoppingGroup.Done, ShoppingGroup.Rejected), sections.map { it.group })
        assertEquals(listOf("Estrichzusatz", "kantenschutz"), sections[0].lines.map { it.description })
        assertEquals(listOf("Dübel", "PE-Folie"), sections[2].lines.map { it.description })
        assertEquals("Offen (2)", sections[0].title)
        assertEquals(listOf(ShoppingGroup.Open), ShoppingOverview.sections(lines.take(2)).map { it.group })
        assertTrue(ShoppingOverview.sections(emptyList()).isEmpty())

        assertEquals("2,5 Eimer", lines[1].quantityText)
        assertNull(lines[0].metaText)
        assertEquals("Art.-Nr. ZE-2540, Bestellung B-2026-0012", lines[2].metaText)
        assertEquals("8 mm, wird übertragen", lines[4].metaText)

        assertEquals(MaterialRequestStatus.Delivered, lines[0].toggled().status)
        assertEquals(MaterialRequestStatus.Requested, lines[0].toggled().toggled().status)
        assertEquals(MaterialRequestStatus.Delivered, lines[2].toggled().status)
        assertEquals(MaterialRequestStatus.Ordered, lines[2].toggled().toggled().status)
        assertEquals(MaterialRequestStatus.Requested, lines[3].toggled().status)
        assertEquals(MaterialRequestStatus.Requested, lines[5].toggled().status)
    }
}

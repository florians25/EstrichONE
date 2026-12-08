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

        // Offene Positionen liegen nur auf dem Gerät, „Anfordern“ legt sie in die Outbox.
        assertTrue(recorder.basket("b1").isEmpty)
        recorder.setBasket(ShoppingBasket().added(ShoppingSuggestion.of("Estrichzusatz", "Eimer"), "EG"), "b1")
        val screed = recorder.basket("b1").lines.single()
        assertTrue(recorder.lines("b1").first { it.id == screed.id }.draft)
        val before = store.backend.outbox().size
        assertEquals(1, recorder.request("b1"))
        assertEquals(before + 1, store.backend.outbox().size)
        assertTrue(recorder.basket("b1").isEmpty)
        val requested = recorder.lines("b1").first { it.id == screed.id }
        assertTrue(!requested.draft && requested.status == MaterialRequestStatus.Requested && requested.pending)
        assertEquals("EG", requested.floor)
        assertEquals("EG", store.backend.outbox().last().payload.str("notes"))

        recorder.rememberRecent(ShoppingSuggestion.of("Estrichzusatz", "Eimer"))
        recorder.rememberRecent(ShoppingSuggestion.of("Kantenschutz"))
        assertEquals(listOf("Kantenschutz", "Estrichzusatz"), recorder.recents().map { it.name })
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
    fun `Vorschläge zuletzt verwendet oben, Artikel nach Anfang der Bezeichnung, Suchtext als freie Position`() {
        val recent = ShoppingSuggestion.of("Kantenschutz")
        val empty = ShoppingSuggestions.list("", catalog, listOf(recent))
        assertEquals(listOf("Kantenschutz", "EPS 035 DEO 40 mm", "Zementestrich CT-C25-F4"), empty.map { it.name })
        assertTrue(empty[0].recent && !empty[1].recent)
        assertEquals("Art.-Nr. EPS-40, je m², Dämmstoffe Süd GmbH", empty[1].detail)
        assertEquals("Freie Position, je Stk", empty[0].detail)

        val zement = ShoppingSuggestions.list("zem", catalog, listOf(recent))
        assertEquals(listOf("Zementestrich CT-C25-F4", "zem"), zement.map { it.name })
        assertTrue(zement[1].isFree)
        assertEquals(listOf("PE-Folie"), ShoppingSuggestions.list("PE-Folie", catalog, listOf(recent)).map { it.name })
        val byNumber = ShoppingSuggestions.list("eps-40", catalog, emptyList())
        assertEquals("eps-40", byNumber.first().name)
        assertTrue(byNumber.any { it.articleNumber == "EPS-40" })
        assertFalse(ShoppingSuggestions.list("zementestrich ct-c25-f4", catalog, emptyList()).any { it.isFree })

        assertEquals(catalog.articles[0].id, ShoppingSuggestions.best("zementestrich ct-c25-f4", catalog, emptyList())?.catalogItemId)
        assertEquals("ZE-2540", ShoppingSuggestions.best("Isartal", catalog, emptyList())?.articleNumber)
        assertEquals(true, ShoppingSuggestions.best("Kies", catalog, emptyList())?.isFree)
        assertNull(ShoppingSuggestions.best("  ", catalog, emptyList()))
        assertEquals(catalog.articles[1].id, ShoppingSuggestion.of(catalog.articles[1]).materialId)

        var list = emptyList<ShoppingSuggestion>()
        repeat(10) { list = ShoppingSuggestions.remember(ShoppingSuggestion.of("Material $it"), list) }
        list = ShoppingSuggestions.remember(ShoppingSuggestion.of("material 5"), list)
        assertEquals(ShoppingSuggestions.RECENT_LIMIT, list.size)
        assertEquals("material 5", list.first().name)
        assertEquals(1, list.count { it.id == "frei:material 5" })
    }

    @Test
    fun `Offene Positionen gleicher Vorschlag erhöht die Menge, Geschoss steht in der Bemerkung`() {
        val zement = ShoppingSuggestion.of(catalog.articles[0])
        var basket = ShoppingBasket().added(zement, "og").added(zement, "OG")
        assertEquals(1, basket.count)
        val again = basket.lines[0]
        assertEquals(2.0, again.quantity)
        assertEquals("Sack", again.unit)
        assertEquals(catalog.articles[0].id, again.catalogItemId)
        assertEquals("OG", again.floor)
        assertTrue(again.draft && again.group == ShoppingGroup.Open)
        basket = basket.added(zement, "EG").added(ShoppingSuggestion.of("Kantenschutz"), null)
        assertEquals(3, basket.count)

        val line = basket.lines[2].withNote("1.og", " Breite 4 m ").copy(quantity = 4.0)
        basket = basket.updated(line)
        assertEquals("1. OG: Breite 4 m", basket.lines[2].notes)
        assertEquals("1. OG, Breite 4 m", basket.lines[2].metaText)
        assertEquals(basket.lines[2], basket.lines[2].toggled())
        basket = basket.removed(line.id)
        assertEquals(2, basket.count)

        val requested = basket.lines[0].requested()
        assertTrue(!requested.draft && requested.status == MaterialRequestStatus.Requested && requested.group == ShoppingGroup.Requested)
        assertEquals("OG", requested.payload("b1").str("notes"))

        assertEquals("OG" to "Breite 4 m", ShoppingNote.split("OG: Breite 4 m"))
        assertEquals("KG" to "", ShoppingNote.split("Keller"))
        assertEquals("2. OG" to "", ShoppingNote.split("2. OG"))
        assertEquals(null to "Achtung: dünn", ShoppingNote.split("Achtung: dünn"))
        assertEquals("Haus B" to "Folie", ShoppingNote.split("Haus B: Folie", listOf("Haus B")))
        assertEquals("x", ShoppingNote.compose(null, " x "))
        assertEquals("DG", ShoppingNote.compose("dg", ""))
        assertEquals("Bund", ShoppingUnits.choices("Bund").first())
        assertEquals(ShoppingUnits.all, ShoppingUnits.choices("Sack"))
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
        assertEquals("1 angefordert, 1 bestellt, 1 geliefert, 1 abgelehnt", ShoppingOverview.summary(lines))
        assertEquals("1 bestellt", ShoppingOverview.summary(lines.take(1)))
        val draft = ShoppingLine(description = "Folie", draft = true)
        assertEquals("1 offen, 1 angefordert, 1 bestellt", ShoppingOverview.summary(listOf(draft) + lines.take(2)))
        assertTrue(ShoppingOverview.open(listOf(draft) + lines).first().draft)
        assertEquals(1, ShoppingOverview.draftCount(listOf(draft) + lines))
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
        assertEquals(listOf(ShoppingGroup.Requested, ShoppingGroup.Ordered, ShoppingGroup.Delivered, ShoppingGroup.Rejected), sections.map { it.group })
        assertEquals(listOf("Estrichzusatz", "kantenschutz"), sections[0].lines.map { it.description })
        assertEquals(listOf("Dübel", "PE-Folie"), sections[2].lines.map { it.description })
        assertEquals("Angefordert (2)", sections[0].title)
        assertEquals(listOf(ShoppingGroup.Requested), ShoppingOverview.sections(lines.take(2)).map { it.group })
        val drafts = listOf(ShoppingLine(description = "Zement", draft = true), ShoppingLine(description = "Abdeckband", draft = true))
        val withDrafts = ShoppingOverview.sections(drafts + lines)
        assertEquals("Offen (2)", withDrafts.first().title)
        assertEquals(listOf("Zement", "Abdeckband"), withDrafts.first().lines.map { it.description })
        assertEquals(listOf("Offen", "Angefordert", "Bestellt", "Geliefert", "Abgelehnt"), ShoppingGroup.entries.map { it.title })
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

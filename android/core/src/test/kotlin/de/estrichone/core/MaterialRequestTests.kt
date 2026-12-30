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
        assertFalse(line.isChecked, "Im Lager bereitgestellt ist noch nicht auf der Baustelle")
        assertEquals("Aus Lager", line.statusText)
        assertEquals(ShoppingGroup.InProgress, line.group)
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
        assertEquals("1 offen, 1 bestellt, 1 geliefert, 1 abgelehnt", ShoppingOverview.summary(lines))
        assertEquals("1 bestellt", ShoppingOverview.summary(lines.take(1)))
        assertEquals("1 aus Lager", ShoppingOverview.summary(listOf(ShoppingLine(description = "Folie", status = MaterialRequestStatus.FromStock))))
        val draft = ShoppingLine(description = "Folie", draft = true)
        assertEquals("1 noch nicht angefordert, 1 offen, 1 bestellt", ShoppingOverview.summary(listOf(draft) + lines.take(2)))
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
        assertEquals(listOf(ShoppingGroup.Requested, ShoppingGroup.InProgress, ShoppingGroup.Ordered, ShoppingGroup.Delivered, ShoppingGroup.Rejected),
            sections.map { it.group })
        assertEquals(listOf("Estrichzusatz", "kantenschutz"), sections[0].lines.map { it.description })
        assertEquals(listOf("PE-Folie"), sections[1].lines.map { it.description })
        assertEquals(listOf("Dübel"), sections[3].lines.map { it.description })
        assertEquals("Offen (2)", sections[0].title)
        assertEquals(listOf(ShoppingGroup.Requested), ShoppingOverview.sections(lines.take(2)).map { it.group })
        val drafts = listOf(ShoppingLine(description = "Zement", draft = true), ShoppingLine(description = "Abdeckband", draft = true))
        val withDrafts = ShoppingOverview.sections(drafts + lines)
        assertEquals("Noch nicht angefordert (2)", withDrafts.first().title)
        assertEquals(listOf("Zement", "Abdeckband"), withDrafts.first().lines.map { it.description })
        assertEquals(listOf("Noch nicht angefordert", "Offen", "Aus Lager", "Bestellt", "Geliefert", "Abgelehnt"), ShoppingGroup.entries.map { it.title })
        assertTrue(ShoppingOverview.sections(emptyList()).isEmpty())

        assertEquals("2,5 Eimer", lines[1].quantityText)
        assertNull(lines[0].metaText)
        assertEquals("Art.-Nr. ZE-2540, Bestellung B-2026-0012", lines[2].metaText)
        assertEquals("8 mm, wird übertragen", lines[4].metaText)

        assertEquals(MaterialRequestStatus.Ordered, lines[0].toggled().status, "Bestellt ist erledigt")
        assertTrue(lines[0].toggled().isChecked)
        assertEquals(MaterialRequestStatus.Requested, lines[0].toggled().toggled().status)
        assertEquals(lines[2], lines[2].toggled(), "In einer Bestellung beim Lieferanten")
        assertEquals(MaterialRequestStatus.Ordered, lines[3].toggled().status)
        assertEquals(MaterialRequestStatus.Requested, lines[4].toggled().status)
        assertEquals(MaterialRequestStatus.Requested, lines[5].toggled().status)
        // Nach der Entscheidung ändert nur noch das Büro.
        assertEquals(listOf(true, true, false, false, false, false), lines.map { it.canChange(manages = false) })
        assertEquals(listOf(true, true, false, false, false, false), lines.map { it.canRemove(manages = false) })
        assertEquals(listOf(true, true, false, true, true, true), lines.map { it.canRemove(manages = true) })
    }

    @Test
    fun `Lieferart, Foto, Verlauf, Zurückziehen und erneut anfordern`() {
        val json = """
            {"id":"l3","position":3,"description":"Randstreifen","quantity":5,"unit":"Rolle","status":"ordered","statusText":"Bestellt",
             "orderNumber":"B-2026-0013","deliveryMode":"pickup","photoFileId":"0193a1b2-0000-7000-8000-0000000f0001",
             "history":[{"status":"requested","statusText":"Angefordert","at":"2026-12-02T08:00:00+00:00","byName":"Max Huber","note":null},
                        {"status":"fromStock","statusText":"Aus Lager bereitgestellt","at":"2026-12-02T09:00:00+00:00","byName":"Büro","note":"Regal 4"},
                        {"status":"ordered","statusText":"Bestellt","at":"2026-12-02T10:00:00+00:00","byName":null,"note":"Bestellung B-2026-0013"}]}
        """.trimIndent()
        val line = ShoppingLine.of(EstrichOneApi.json.decodeFromString(MaterialRequestLine.serializer(), json))
        assertEquals(MaterialDeliveryMode.Pickup, line.delivery)
        assertTrue(line.metaText!!.contains("Abholung im Lager"))
        assertTrue(line.metaText!!.contains("mit Foto"))
        val steps = line.timeline
        assertEquals(listOf("Offen", "Aus Lager", "Bestellt"), steps.map { it.title })
        assertEquals("Büro, Regal 4", steps[1].detail)
        assertTrue(steps.all { it.at != null })
        assertFalse(line.canWithdraw)
        val payload = line.payload("b1")
        assertEquals("pickup", payload.str("deliveryMode"))
        assertEquals("0193a1b2-0000-7000-8000-0000000f0001", payload.str("photoFileId"))
        val site = ShoppingLine(description = "Folie")
        assertEquals("site", site.payload("b1").str("deliveryMode"))
        assertEquals(ShoppingLine.NO_PHOTO, site.payload("b1").str("photoFileId"))
        assertTrue(site.canWithdraw)
        assertFalse(ShoppingLine(description = "Folie", draft = true).canWithdraw)
        assertFalse(ShoppingLine(description = "Folie", locked = true).canWithdraw)
        assertEquals(listOf("Offen"), site.timeline.map { it.title })

        val copy = line.copyForRequest()
        assertTrue(copy.draft && copy.id != line.id && copy.photoFileId == null && copy.history == null && copy.orderNumber == null)
        assertEquals(MaterialDeliveryMode.Pickup, copy.delivery)
        assertEquals(listOf("Randstreifen"), ShoppingBasket().appended(copy).lines.map { it.description })
        MaterialRequestStatus.entries.forEach { assertFalse(Regex("[–—·]").containsMatchIn(it.siteTitle)) }
    }

    @Test
    fun `Häufig angeforderte Artikel stehen ganz oben in den Vorschlägen`() {
        val zement = catalog.articles[0]
        val lines = listOf(
            ShoppingLine(description = "Randstreifen", unit = "Rolle"),
            ShoppingLine(catalogItemId = zement.id, description = zement.name, unit = "Sack", status = MaterialRequestStatus.Delivered),
            ShoppingLine(catalogItemId = zement.id, description = zement.name, unit = "Sack", status = MaterialRequestStatus.Ordered),
            ShoppingLine(description = "Entwurf", draft = true),
        )
        val frequent = ShoppingSuggestions.frequent(lines)
        assertEquals(listOf(zement.name, "Randstreifen"), frequent.map { it.name })
        assertEquals(2, frequent.first().frequentCount)
        val list = ShoppingSuggestions.list("", catalog, emptyList(), frequent = frequent)
        assertEquals(listOf(zement.name, "Randstreifen"), list.take(2).map { it.name })
        assertEquals(1, list.count { it.name == zement.name })
        assertEquals("Randstreifen", ShoppingSuggestions.list("rand", catalog, emptyList(), frequent = frequent).first().name)
        assertFalse(ShoppingSuggestions.remember(frequent[0], emptyList()).first().isFrequent)
    }

    @Test
    fun basketOptionsAndLastRequest() {
        fun line(name: String, at: String?) = ShoppingLine(description = name, quantity = 2.0, unit = "Sack", status = MaterialRequestStatus.Requested,
            history = at?.let { listOf(MaterialLineEvent("requested", at = it)) }).copy(draft = false)
        val lines = listOf(line("Alt", "2026-12-01T08:00:00+00:00"), line("Neu A", "2026-12-02T08:00:00+00:00"), line("Neu B", "2026-12-02T14:00:00+00:00"), line("Ohne", null))
        assertEquals(listOf("Neu A", "Neu B"), ShoppingOverview.lastRequest(lines).map { it.description })
        assertEquals(emptyList<String>(), ShoppingOverview.lastRequest(lines.takeLast(1)).map { it.description })
        val basket = lines.fold(ShoppingBasket()) { all, l -> all.appended(l.copyForRequest()) }.withDelivery(MaterialDeliveryMode.Pickup).withNeededBy("2026-12-07")
        assertTrue(basket.lines.size == 4 && basket.lines.all { it.draft && it.deliveryMode == MaterialDeliveryMode.Pickup && it.neededBy == "2026-12-07" })
        assertTrue(basket.withNeededBy(null).lines.all { it.neededBy == null })
    }

    @Test
    fun quickTilesShowSameNameOnce() {
        val used = listOf(ShoppingSuggestion(name = "PE-Folie 0,2 mm", unit = "Rolle"), ShoppingSuggestion(name = "PE-Folie 0,2 mm", unit = "m²", materialId = "m1"))
        val again = ShoppingSuggestion(name = "pe-folie 0,2 mm", unit = "Rolle", catalogItemId = "a1")
        assertEquals(used.map { it.unit }, ShoppingSuggestions.list("", null, listOf(again), frequent = used).map { it.unit })
        // In der Suche bleiben beide wählbar.
        assertEquals(2, ShoppingSuggestions.list("folie", null, listOf(again), frequent = used.take(1)).count { !it.name.equals("folie", true) })
    }

    @Test
    fun tileNameKeepsNumberAndUnitTogether() {
        assertEquals("Randdämmstreifen 10\u00A0mm", ShoppingSuggestion(name = "Randdämmstreifen 10 mm").tileName)
        assertEquals("PE-Folie 0,2\u00A0mm, 50\u00A0m²", ShoppingSuggestion(name = "PE-Folie 0,2 mm, 50 m²").tileName)
        assertEquals("Profil 3 mal", ShoppingSuggestion(name = "Profil 3 mal").tileName)
    }
}

package de.estrichone.core

import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class CustomerLexwareTests {
    private val state = """
        {"contactId":"0193a1b2-de00-7000-8000-0000000c0001","canEdit":true,"syncEnabled":true,"neuesFeld":1,
         "link":{"lexwareContactId":"l1","name":"Familie Schneider","number":"10088","url":"https://app.lexware.de/permalink/contacts/view/l1",
           "origin":"createdInLexware","linkedAt":"2026-09-01T08:00:00Z"},
         "sync":{"state":"deviations","syncedAt":"2026-11-26T10:00:00Z","error":null,
           "deviations":[{"field":"email","label":"E-Mail-Adresse","estrichOne":"schneider@example.com","lexware":"rechnung@schneider.example"}]},
         "creation":null}
    """.trimIndent()

    private val vouchers = """
        {"linked":true,"loadedAt":"2026-12-01T09:00:00Z","vouchers":[
          {"lexwareId":"x1","type":"invoice","number":"RE1042","voucherDate":"2026-10-01","dueDate":"2026-10-15","grossAmount":1190.0,"currency":"EUR",
           "status":"overdue","contactName":"Familie Schneider","url":"https://app.lexware.de/x1","assignedBauakteId":"b1","assignedBauakte":"2026-041","suggested":false,"score":0},
          {"lexwareId":"x2","type":"invoice","number":"RE1001","voucherDate":"2026-09-01","grossAmount":500.0,"status":"paid","url":""},
          {"lexwareId":"x3","type":"invoice","number":null,"grossAmount":300.0,"status":"draft","url":""},
          {"lexwareId":"x4","type":"quotation","number":"AG7","dueDate":"2026-12-31","grossAmount":2000.0,"status":"accepted","url":""},
          {"lexwareId":"x5","type":"quotation","number":"AG8","dueDate":"2026-12-31","grossAmount":100.0,"status":"open","url":""},
          {"lexwareId":"x6","type":"deliverynote","number":"LS1","status":"open","url":""}]}
    """.trimIndent()

    @Test
    @DisplayName("Kunde: Verknüpfung, Abgleich und Abweichungen werden gelesen und beschrieben")
    fun state() {
        val data = EstrichOneApi.json.decodeFromString(CustomerLexware.serializer(), state)
        assertEquals("Verknüpft", CustomerLexwarePresentation.linkText(data.link).text)
        assertEquals("Aus EstrichONE in Lexware Office angelegt", CustomerLexwarePresentation.originText(data.link!!.origin))
        assertEquals("Abgleich eingeschaltet", CustomerLexwarePresentation.syncSwitch(data.syncEnabled, true).text)
        val change = CustomerLexwarePresentation.change(data.sync)
        assertEquals("1 Abweichung offen", change.text)
        assertEquals(LexwareTone.Warning, change.tone)
        assertEquals("Letzter Abgleich: 26.11.2026. Beide Seiten haben unterschiedliche Angaben. Es wurde nichts überschrieben.", change.hint)
        assertTrue(CustomerLexwarePresentation.canRunSync(data))
        assertTrue(CustomerLexwarePresentation.canUnlink(data))
        assertFalse(CustomerLexwarePresentation.canRunSync(data.copy(canEdit = false)))
        assertFalse(CustomerLexwarePresentation.canUnlink(data.copy(canEdit = false)))
        assertEquals("", CustomerLexwarePresentation.creation(data).text)
        assertFalse(CustomerLexwarePresentation.showsLinkHint(data))
    }

    @Test
    @DisplayName("Kunde: ohne Verknüpfung Abgleich, Anlage und Hinweis wie im Web")
    fun unlinked() {
        val off = CustomerLexware(contactId = "k1", syncEnabled = false)
        assertEquals("Nicht verknüpft", CustomerLexwarePresentation.linkText(null).text)
        assertEquals("Nur in EstrichONE", CustomerLexwarePresentation.syncSwitch(false, false).text)
        assertEquals("Abgleich ausgeschaltet", CustomerLexwarePresentation.syncSwitch(false, true).text)
        assertEquals(LexwareTone.Warning, CustomerLexwarePresentation.syncSwitch(false, true).tone)
        assertFalse(CustomerLexwarePresentation.showsLinkHint(off))
        assertTrue(CustomerLexwarePresentation.showsLinkHint(off.copy(syncEnabled = true)))
        val failed = off.copy(syncEnabled = true, canEdit = true, creation = LexwareCreationState("failed", "Lexware Office antwortet nicht."))
        val creation = CustomerLexwarePresentation.creation(failed)
        assertEquals("Anlage in Lexware Office fehlgeschlagen", creation.text)
        assertEquals("Lexware Office antwortet nicht. EstrichONE versucht es später erneut.", creation.hint)
        assertTrue(creation.retry)
        assertFalse(CustomerLexwarePresentation.creation(failed.copy(canEdit = false)).retry)
        assertFalse(CustomerLexwarePresentation.showsLinkHint(failed))
        assertEquals("Anlage in Lexware Office ausstehend", CustomerLexwarePresentation.creation(off.copy(creation = LexwareCreationState("pending"))).text)
        assertEquals("", CustomerLexwarePresentation.change(LexwareSyncState("disabled")).text)
        assertEquals("Noch nicht abgeglichen. Der Abgleich läuft in Kürze im Hintergrund.", CustomerLexwarePresentation.change(LexwareSyncState("pending")).hint)
        assertFalse(CustomerLexwarePresentation.canRunSync(off))
    }

    @Test
    @DisplayName("Kunde: Belege mit Fälligkeit, Bauakte und Summen wie im Web")
    fun vouchers() {
        val list = EstrichOneApi.json.decodeFromString(CustomerLexwareVouchers.serializer(), vouchers).vouchers
        assertEquals("01.10.2026, 1.190,00 €, fällig 15.10.2026, Bauakte 2026-041", CustomerLexwarePresentation.detail(list[0]))
        assertEquals("", CustomerLexwarePresentation.dueText(list[1]))
        assertEquals("gültig bis 31.12.2026", CustomerLexwarePresentation.dueText(list[4]))
        assertEquals("", CustomerLexwarePresentation.dueText(list[5]))
        assertEquals("Rechnung RE1042", Lexware.title(list[0].asVoucher))
        assertEquals(
            "3 Rechnungen: offen 1.190,00 €, davon überfällig 1.190,00 €, bezahlt 500,00 €, 1 im Entwurf. " +
                "2 Angebote: 1 offen, angenommen 2.000,00 €. 1 weiterer Beleg",
            CustomerLexwarePresentation.summary(list))
        assertEquals("", CustomerLexwarePresentation.summary(emptyList()))
    }

    @Test
    @DisplayName("Kunde: sichtbar nur mit Modul, Leserecht und eingerichteter Anbindung; PDF nur mit eigenem Recht")
    fun visibility() {
        val on = AppModules(mapOf(AppModules.LEXWARE to true))
        val read = setOf("invoices.read")
        assertTrue(CustomerLexwarePresentation.visible(on, read, null))
        assertTrue(CustomerLexwarePresentation.visible(on, read, true))
        assertFalse(CustomerLexwarePresentation.visible(on, read, false))
        assertFalse(CustomerLexwarePresentation.visible(on, emptySet(), true))
        assertFalse(CustomerLexwarePresentation.visible(AppModules(mapOf(AppModules.LEXWARE to false)), read, true))
        assertFalse(CustomerLexwarePresentation.canOpenPdf(read))
        assertTrue(CustomerLexwarePresentation.canOpenPdf(read + "lexware.open"))
        assertEquals("lexware/customers/k1/vouchers/a%20b%2Fc/document", CustomerLexwarePresentation.pdfPath("K1", "a b/c"))
        assertEquals("lexware_customer_k1", CustomerLexwarePresentation.cacheKey("K1"))
    }

    @Test
    @DisplayName("Kunde: zwischengespeicherter Stand übersteht Speichern und Laden; Hinweis ohne Verbindung")
    fun snapshot() {
        val snapshot = CustomerLexwareSnapshot(EstrichOneApi.json.decodeFromString(CustomerLexware.serializer(), state),
            EstrichOneApi.json.decodeFromString(CustomerLexwareVouchers.serializer(), vouchers), "2026-12-08T13:30:00Z")
        val text = EstrichOneApi.json.encodeToString(CustomerLexwareSnapshot.serializer(), snapshot)
        assertEquals(snapshot, EstrichOneApi.json.decodeFromString(CustomerLexwareSnapshot.serializer(), text))
        assertTrue(CustomerLexwarePresentation.offlineText(snapshot.savedAt).startsWith("Ohne Verbindung zum Server. Angezeigt wird der Stand vom 08.12.2026"))
        assertEquals("Ohne Verbindung zum Server. Angezeigt wird der zuletzt geladene Stand.", CustomerLexwarePresentation.offlineText(null))
    }

    @Test
    @DisplayName("Kunde im Demomodus: Stand, Verknüpfung, Belege, PDF, Entwurf ohne PDF und Aktionen")
    fun demo() = runBlocking {
        val api = EstrichOneApi("https://demo.invalid", MemorySessionStore(), SoftwareDeviceKeys(),
            DemoServer { id -> if (id == DemoData.PDF) "%PDF-1.4 Demo".toByteArray() else null }.client())
        api.signIn("m.huber", "demo", "Test")
        assertTrue(api.lexwareStatus().configured)
        assertTrue("lexware.open" in api.myPermissions())
        val schneider = "0193a1b2-de00-7000-8000-0000000c0001"
        val linked = api.customerLexware(schneider)
        assertNotNull(linked.link)
        assertEquals("1 Abweichung offen", CustomerLexwarePresentation.change(linked.sync).text)
        val vouchers = api.customerLexwareVouchers(schneider).vouchers
        assertEquals(4, vouchers.size)
        val paid = vouchers.first { it.status == "paid" }
        assertEquals("%PDF", String(api.customerVoucherPdf(schneider, paid.lexwareId)!!.copyOfRange(0, 4)))
        val draft = vouchers.first { it.status == "draft" }
        val error = assertThrows(ApiException::class.java) { runBlocking { api.customerVoucherPdf(schneider, draft.lexwareId) } }
        assertEquals(Lexware.DRAFT_HINT, error.message)
        assertNotNull(api.runCustomerLexwareSync(schneider).link)
        api.unlinkCustomerLexware(schneider)
        val other = api.customerLexware("0193a1b2-de00-7000-8000-0000000c0005")
        assertNull(other.link)
        assertFalse(other.syncEnabled)
        assertFalse(api.customerLexwareVouchers("0193a1b2-de00-7000-8000-0000000c0005").linked)
        assertEquals("duplicates", api.customerLexware("0193a1b2-de00-7000-8000-0000000c0003").creation?.state)
    }
}

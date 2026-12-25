package de.estrichone.core

import kotlinx.serialization.builtins.ListSerializer
import kotlinx.serialization.json.JsonElement
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class InquiryTests {
    private val demo = DemoInquiries()

    private fun json(method: String, path: String, body: Pair<String, Any?>? = null, query: Map<String, String?> = emptyMap()): JsonElement {
        val result = demo.handle(method, path.split("/"), query, if (body == null) json() else json(body)).second
        return if (result is List<*>) json("list" to result)["list"]!! else result as JsonElement
    }

    private fun list(open: Boolean = false) = EstrichOneApi.json.decodeFromJsonElement(ListSerializer(Inquiry.serializer()),
        json("GET", "calls", query = mapOf("open" to open.toString())))

    private fun detail(element: JsonElement) = EstrichOneApi.json.decodeFromJsonElement(InquiryDetail.serializer(), element)

    @Test
    @DisplayName("Liste: wartende Kunden zuerst, Suche in Name und Ort, Angaben in einer Zeile")
    fun listing() {
        val all = Inquiry.sorted(list())
        assertEquals(DemoInquiries.WAITING, all.first().id)
        assertEquals("Heizestrich Neubau, Landshut, 142 m²", all.first().summary)
        assertEquals("Birkenweg 4\n84034 Landshut", all.first().address)
        assertEquals(listOf(DemoInquiries.NEW), Inquiry.sorted(all, "huber").map { it.id })
        assertTrue(Inquiry.sorted(all, "gibt es nicht").isEmpty())
    }

    @Test
    @DisplayName("Antworten, Notiz und Status: Verlauf wächst, erledigte Anfragen verlassen die offene Liste")
    fun answering() {
        val start = detail(json("GET", "inquiries/${DemoInquiries.WAITING}"))
        assertEquals("received", start.history.first().kind)
        assertTrue(start.history.last().isFromCustomer)
        assertTrue(start.canReply && start.notifiesCustomer)
        assertEquals("Grundriss.pdf", start.files.single().name)

        val answered = detail(json("POST", "inquiries/${DemoInquiries.WAITING}/messages", "text" to "Bis Dienstag."))
        assertFalse(answered.inquiry.awaitingReply)
        assertEquals("Bis Dienstag.", answered.history.last().text)
        assertTrue(detail(json("POST", "inquiries/${DemoInquiries.WAITING}/notes", "text" to "Kran nötig")).history.last().isNote)

        json("POST", "calls/${DemoInquiries.WAITING}/status", "status" to "cancelled")
        assertEquals(listOf(DemoInquiries.NEW), list(open = true).map { it.id })
        assertEquals("Status: Abgebrochen", detail(json("GET", "inquiries/${DemoInquiries.WAITING}")).history.last().eventText)
    }

    @Test
    @DisplayName("Ohne E-Mail und Kundenportal nur Notizen; Hinweis nennt den Weg zum Kunden")
    fun reach() {
        val inquiry = Inquiry(id = "1", calledAt = "2026-01-05T08:00:00Z")
        assertFalse(InquiryDetail(inquiry).canReply)
        assertEquals("Ohne Namen", inquiry.title)
        assertNull(inquiry.address)
        assertTrue(InquiryDetail(inquiry, statusUrl = "https://a.example").replyHint.contains("nur im Kundenportal"))
        assertEquals("Der Kunde bekommt eine E-Mail.", InquiryDetail(inquiry, canMail = true).replyHint)
    }

    @Test
    @DisplayName("Sichtbar nur mit Modul und Recht; Benachrichtigung öffnet die Anfrage")
    fun access() {
        assertTrue(Inquiry.visible(AppModules(), setOf("contacts.read")))
        assertFalse(Inquiry.visible(AppModules(), setOf("bauakten.read")))
        assertEquals(NotificationRoute.Inquiry(DemoInquiries.NEW), NotificationRoute.from("/anfragen/${DemoInquiries.NEW}", "inquiry", DemoInquiries.NEW))
        assertEquals(NotificationRoute.Inquiry(DemoInquiries.NEW), NotificationRoute.from(null, "inquiry", DemoInquiries.NEW))
    }
}

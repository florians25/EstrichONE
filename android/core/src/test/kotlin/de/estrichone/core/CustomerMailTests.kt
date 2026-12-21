package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class CustomerMailTests {
    private val compose = EstrichOneApi.json.decodeFromJsonElement(CustomerMailCompose.serializer(), DemoData.mailCompose())

    @Test
    @DisplayName("Antwort des Servers lesen; Vorauswahl: Kunde und Standardvorlage, mit Dokument Vorlage „Unterlagen“")
    fun preselection() {
        assertTrue(compose.configured)
        assertEquals(3, compose.recipients.size)
        val plain = CustomerMailDraft.start(compose)
        assertEquals(setOf("s.schneider@example.org"), plain.selected)
        assertEquals("customer.documents", plain.templateKey)
        assertEquals("customer.message", CustomerMailDraft.start(compose.copy(defaultTemplateKey = "customer.message")).templateKey)
        assertTrue(plain.attachments.isEmpty())

        val withDocument = CustomerMailDraft.start(compose, "file:demo-abnahme")
        assertEquals("customer.documents", withDocument.templateKey)
        assertEquals(setOf("file:demo-abnahme"), withDocument.attachments)
        assertTrue(CustomerMailDraft.start(compose, "file:entfernt").attachments.isEmpty())
    }

    @Test
    @DisplayName("Adressen prüfen: weitere Adressen, Doppelte, ungültige Eingaben und Kopfzeilen-Tricks")
    fun addresses() {
        assertTrue(CustomerMailDraft.isValidAddress("a.b@example.org"))
        assertFalse(CustomerMailDraft.isValidAddress("kein-mail"))
        assertFalse(CustomerMailDraft.isValidAddress("a@example.org\r\nBcc: x@example.org"))
        assertFalse(CustomerMailDraft.isValidAddress("<a@example.org>"))

        var draft = CustomerMailDraft.start(compose).copy(extra = "S.Schneider@example.org; neu@example.org,\nneu@example.org")
        assertEquals(listOf("s.schneider@example.org", "neu@example.org"), draft.recipients(compose.recipients).map { it.address })
        assertNull(draft.problem(compose.recipients))
        draft = draft.copy(extra = "falsch")
        assertEquals("„falsch“ ist keine gültige E-Mail-Adresse.", draft.problem(compose.recipients))
        draft = draft.copy(extra = "", selected = emptySet())
        assertEquals("Bitte mindestens einen Empfänger wählen.", draft.problem(compose.recipients))
    }

    @Test
    @DisplayName("Anfrage: Anhänge in Reihenfolge der Liste, Betreff ohne Zeilenumbruch")
    fun request() {
        val draft = CustomerMailDraft.start(compose, "file:demo-abnahme")
            .let { it.copy(attachments = it.attachments + "report:bauakte", subject = "Unterlagen\r\nBcc: x@example.org", copyToMe = true) }
        val request = draft.request(compose.recipients, compose.attachments)
        assertEquals(listOf("report:bauakte", "file:demo-abnahme"), request.attachments)
        assertFalse(request.subject.contains('\n'))
        assertEquals("customer.documents", request.templateKey)
        assertTrue(EstrichOneApi.json.encodeToString(CustomerMailSendRequest.serializer(), request).contains("\"copyToMe\":true"))
    }

    @Test
    @DisplayName("Senden als: Standard-Absender vorgewählt, Antwortadresse sichtbar, Auswahl geht mit in die Anfrage")
    fun sender() {
        val draft = CustomerMailDraft.start(compose)
        assertEquals("info@estrichbau-demo.example", draft.senderAddress)
        assertEquals("info@estrichbau-demo.example", draft.sender(compose)?.replyTo)
        assertEquals("Estrichbau Demo GmbH <info@estrichbau-demo.example>", draft.sender(compose)?.label)
        val other = draft.copy(senderAddress = "buero@estrichbau-demo.example")
        assertEquals("buero@estrichbau-demo.example", other.request(compose.recipients, compose.attachments).senderAddress)
    }
}

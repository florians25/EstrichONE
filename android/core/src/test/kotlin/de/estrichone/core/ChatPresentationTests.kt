package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId

class ChatPresentationTests {
    private val zone = ZoneId.of("Europe/Berlin")

    /** Samstag, 5. Dezember 2026, 15:00 Uhr in Berlin. */
    private val now = Instant.parse("2026-12-05T14:00:00Z")

    private fun at(text: String) = Instant.parse(text)

    @Test
    @DisplayName("Chat-Liste: heute Uhrzeit, gestern, Wochentag, sonst Datum")
    fun listTime() {
        assertEquals("09:41", ChatPresentation.listTime(at("2026-12-05T08:41:00Z"), now, zone))
        assertEquals("00:05", ChatPresentation.listTime(at("2026-12-04T23:05:00Z"), now, zone))
        assertEquals("Gestern", ChatPresentation.listTime(at("2026-12-04T22:30:00Z"), now, zone))
        assertEquals("Dienstag", ChatPresentation.listTime(at("2026-12-01T10:00:00Z"), now, zone))
        assertEquals("Sonntag", ChatPresentation.listTime(at("2026-11-29T10:00:00Z"), now, zone))
        assertEquals("28.11.26", ChatPresentation.listTime(at("2026-11-28T10:00:00Z"), now, zone))
        assertEquals("15.06.25", ChatPresentation.listTime(at("2025-06-15T10:00:00Z"), now, zone))
    }

    @Test
    @DisplayName("Verlauf: Datums-Trenner Heute, Gestern, Wochentag, Datum")
    fun dayLabel() {
        val today = LocalDate.of(2026, 12, 5)
        assertEquals("Heute", ChatPresentation.dayLabel(today, today))
        assertEquals("Gestern", ChatPresentation.dayLabel(today.minusDays(1), today))
        assertEquals("Montag", ChatPresentation.dayLabel(today.minusDays(5), today))
        assertEquals("Samstag, 28. November", ChatPresentation.dayLabel(today.minusDays(7), today))
        assertEquals("24. Dezember 2025", ChatPresentation.dayLabel(LocalDate.of(2025, 12, 24), today))
    }

    private fun message(id: String, sender: String?, time: String, mine: Boolean = false) =
        ChatMessage(id = id, senderUserId = sender, senderName = sender, text = "Text $id", createdAt = time, mine = mine)

    @Test
    @DisplayName("Verlauf: Nachrichten desselben Absenders werden gruppiert, Tag, Pause und Systemhinweis trennen")
    fun layout() {
        val list = listOf(
            message("1", "anna", "2026-12-04T16:00:00Z"),
            message("2", "anna", "2026-12-05T07:00:00Z"),
            message("3", "anna", "2026-12-05T07:04:00Z"),
            message("4", "max", "2026-12-05T07:05:00Z", mine = true),
            message("5", "max", "2026-12-05T07:06:00Z", mine = true),
            message("6", "max", "2026-12-05T07:30:00Z", mine = true),
            message("7", null, "2026-12-05T07:31:00Z"),
            message("8", "anna", "2026-12-05T07:32:00Z"),
        )
        val rows = ChatPresentation.layout(list, zone)
        assertEquals(listOf(true, true, false, false, false, false, false, false), rows.map { it.showsDay })
        assertEquals(listOf(true, true, false, true, false, true, true, true), rows.map { it.startsRun })
        assertEquals(listOf(true, false, true, false, true, true, true, true), rows.map { it.endsRun })
        assertTrue(ChatPresentation.layout(emptyList(), zone).isEmpty())
    }

    @Test
    @DisplayName("Chat-Liste: Vorschau mit „Sie:“, Absender in Gruppen, Symbol und Häkchen aus der Serverantwort")
    fun preview() {
        val json = EstrichOneApi.json
        val photo = json.decodeFromString(ChatLastMessage.serializer(), """
            {"id":"m1","senderUserId":"u2","senderName":"Anna Lechner","text":null,"createdAt":"2026-12-05T08:00:00Z","mine":false,"deleted":false,
             "attachment":"photo","location":false,"status":null}
        """.trimIndent())
        assertEquals(ChatPreviewKind.Photo, photo.kind)
        assertEquals("Foto", photo.summary)
        assertEquals("Anna: ", ChatPresentation.previewPrefix(photo, isDirect = false))
        assertEquals("", ChatPresentation.previewPrefix(photo, isDirect = true))
        assertNull(photo.receipt)

        val own = json.decodeFromString(ChatLastMessage.serializer(), """
            {"id":"m2","senderUserId":"u1","senderName":"Max Huber","text":"Bin  da\nbis gleich","createdAt":"2026-12-05T08:00:00Z","mine":true,
             "deleted":false,"location":false,"status":"delivered"}
        """.trimIndent())
        assertEquals("Sie: ", ChatPresentation.previewPrefix(own, isDirect = false))
        assertEquals("Bin da bis gleich", own.summary)
        assertEquals(ChatReceipt.Delivered, own.receipt)
        assertEquals(ChatPreviewKind.Text, own.kind)

        val place = json.decodeFromString(ChatLastMessage.serializer(), """{"id":"m3","mine":true,"location":true}""")
        assertEquals(ChatPreviewKind.Location, place.kind)
        assertEquals("Standort", place.summary)
        assertEquals(ChatReceipt.Sent, place.receipt)

        // Demoserver: volle Nachricht mit Standort-Objekt.
        val demo = json.decodeFromString(ChatLastMessage.serializer(), """{"id":"m4","location":{"latitude":48.1,"longitude":11.5,"label":"Silo"}}""")
        assertEquals(ChatPreviewKind.Location, demo.kind)

        val conversation = json.decodeFromString(ChatConversation.serializer(), """
            {"id":"c1","kind":"group","title":"Kolonne","lastMessage":{"id":"m5","senderName":"Lukas Brandl","text":"Pumpe","mine":false,
             "deleted":false,"attachment":"document","location":false},"unreadCount":3}
        """.trimIndent())
        assertEquals(ChatPreviewKind.Document, conversation.lastMessage?.kind)
        assertEquals("Pumpe", conversation.lastMessage?.summary)
    }

    @Test
    @DisplayName("Chat: Farbe je Person stabil, Zähler gekürzt, Häkchen im Verlauf")
    fun colorsAndBadges() {
        val first = ChatPresentation.colorIndex("0193a1b2-de00-7000-8000-00000000a0a4", 6)
        assertEquals(first, ChatPresentation.colorIndex("0193A1B2-DE00-7000-8000-00000000A0A4", 6))
        assertTrue(first in 0 until 6)
        assertEquals(0, ChatPresentation.colorIndex(null, 0))
        assertEquals(ChatPresentation.colorIndex("abc", 7), ChatPresentation.colorIndex("abc", 7))
        assertEquals(((97 * 31 + 98) * 31 + 99) % 7, ChatPresentation.colorIndex("abc", 7))
        assertNull(ChatPresentation.badge(0))
        assertEquals("12", ChatPresentation.badge(12))
        assertEquals("999+", ChatPresentation.badge(1200))

        val read = ChatMessage(id = "1", createdAt = "2026-12-05T08:00:00Z", mine = true, status = "read")
        assertEquals(ChatReceipt.Read, read.receipt)
        assertEquals(ChatReceipt.Delivered, read.copy(status = "delivered").receipt)
        assertEquals(ChatReceipt.Read, read.copy(status = "sent", readBy = 2, recipients = 2).receipt)
        assertEquals(ChatReceipt.Pending, read.copy(localState = "sending").receipt)
        assertEquals(ChatReceipt.Failed, read.copy(localState = "failed").receipt)
    }
}

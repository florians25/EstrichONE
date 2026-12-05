package de.estrichone.core

import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.time.temporal.ChronoUnit

/** Art der letzten Nachricht für das Symbol in der Chat-Liste. */
enum class ChatPreviewKind { Text, Photo, Document, Location }

/** Häkchen einer eigenen Nachricht: wartet bzw. wird gesendet, gesendet (✓), zugestellt (✓✓), gelesen (✓✓ in Akzentfarbe), fehlgeschlagen. */
enum class ChatReceipt { Pending, Sent, Delivered, Read, Failed }

/** Aufbau einer Zeile im Verlauf: Datums-Trenner davor, Beginn und Ende einer Folge desselben Absenders. */
data class ChatRowLayout(val showsDay: Boolean, val startsRun: Boolean, val endsRun: Boolean)

/**
 * Darstellung des Chats im vertrauten Messenger-Muster (wie ChatPresentation.swift auf iOS): Zeitangabe der Liste,
 * Datums-Trenner, Gruppierung aufeinanderfolgender Nachrichten, Vorschau der letzten Nachricht, Farbe je Person.
 */
object ChatPresentation {
    /** Folge desselben Absenders endet nach dieser Pause. */
    const val RUN_GAP_MINUTES = 10L

    private val clock = DateTimeFormatter.ofPattern("HH:mm", Dates.german)
    private val listDate = DateTimeFormatter.ofPattern("dd.MM.yy", Dates.german)
    private val dayInYear = DateTimeFormatter.ofPattern("EEEE, d. MMMM", Dates.german)
    private val dayWithYear = DateTimeFormatter.ofPattern("d. MMMM yyyy", Dates.german)

    /** Zeit rechts oben in der Liste: heute „14:05“, „Gestern“, innerhalb einer Woche der Wochentag, sonst „27.11.26“. */
    fun listTime(at: Instant, now: Instant = Instant.now(), zone: ZoneId = Dates.zone): String {
        val day = at.atZone(zone).toLocalDate()
        val days = ChronoUnit.DAYS.between(day, now.atZone(zone).toLocalDate())
        return when {
            days <= 0L -> at.atZone(zone).format(clock)
            days == 1L -> "Gestern"
            days < 7L -> Dates.weekdayName(day)
            else -> day.format(listDate)
        }
    }

    /** Datums-Trenner im Verlauf: „Heute“, „Gestern“, Wochentag der letzten Woche, sonst „Freitag, 27. November“ bzw. mit Jahr. */
    fun dayLabel(day: LocalDate, today: LocalDate = LocalDate.now(Dates.zone)): String {
        val days = ChronoUnit.DAYS.between(day, today)
        return when {
            days == 0L -> "Heute"
            days == 1L -> "Gestern"
            days in 2L..6L -> Dates.weekdayName(day)
            day.year == today.year -> day.format(dayInYear)
            else -> day.format(dayWithYear)
        }
    }

    /** Datums-Trenner und Folgen für eine chronologisch sortierte Liste. */
    fun layout(messages: List<ChatMessage>, zone: ZoneId = Dates.zone): List<ChatRowLayout> {
        val days = messages.map { it.created.atZone(zone).toLocalDate() }
        val starts = messages.indices.map { index ->
            if (index == 0) return@map true
            val previous = messages[index - 1]
            val current = messages[index]
            days[index] != days[index - 1] || previous.isSystem || current.isSystem || previous.senderUserId != current.senderUserId ||
                ChronoUnit.MINUTES.between(previous.created, current.created) >= RUN_GAP_MINUTES
        }
        return messages.indices.map { index ->
            ChatRowLayout(showsDay = index == 0 || days[index] != days[index - 1], startsRun = starts[index], endsRun = index == messages.lastIndex || starts[index + 1])
        }
    }

    /** Vorspann der Vorschau: „Sie: “ bei eigenen Nachrichten, in Gruppen der Vorname des Absenders, im Einzelchat nichts. */
    fun previewPrefix(last: ChatLastMessage, isDirect: Boolean): String = when {
        last.deleted && !last.mine -> ""
        last.mine -> "Sie: "
        isDirect -> ""
        else -> last.senderName?.trim()?.substringBefore(' ')?.takeIf { it.isNotEmpty() }?.let { "$it: " } ?: ""
    }

    /** Stabile Farbe je Person (Index in eine Farbpalette der App), gleiche Berechnung wie auf iOS. */
    fun colorIndex(key: String?, count: Int): Int {
        if (count <= 0) return 0
        var hash = 0L
        for (byte in (key ?: "").lowercase().toByteArray(Charsets.UTF_8)) hash = (hash * 31 + (byte.toInt() and 0xFF)) and 0x7FFFFFFF
        return (hash % count).toInt()
    }

    /** Ungelesen-Zähler der Liste: ab 1000 „999+“. */
    fun badge(count: Int): String? = when {
        count <= 0 -> null
        count > 999 -> "999+"
        else -> count.toString()
    }
}

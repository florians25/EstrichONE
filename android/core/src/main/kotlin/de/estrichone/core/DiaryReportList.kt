package de.estrichone.core

import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.doubleOrNull
import java.time.LocalDate

/**
 * Tagesberichte einer Bauakte als Liste (Tablet): je Bericht eine Zeile mit Datum, Erfasst von, Anzahl Fotos und Videos,
 * „Noch zu tun“ ja oder nein und Status; aufgeklappt Was wurde gemacht, Noch zu tun, Anmerkungen, Kurzfragen mit Antworten
 * und die Fotos. Neuester Bericht oben. Wetter und Arbeitszeiten gehören nicht in die Übersicht (wie iOS).
 */
object DiaryReportList {
    /** Status eines Berichts in Worten (Übertragung und Unterschrift). */
    enum class Status(val title: String) {
        Problem("Bitte prüfen"), Waiting("Wartet auf Übertragung"), Signed("Unterschrieben"), Transferred("Übertragen"),
    }

    /** Kurzfrage mit Antwort („Baustelle besenrein hinterlassen?“, „Ja“). */
    data class Answer(val key: String, val question: String, val answer: String)

    data class Row(
        val id: String,
        val day: LocalDate?,
        val author: String,
        val photoCount: Int,
        val videoCount: Int,
        val hasOpenTasks: Boolean,
        val status: Status,
        /** „Was wurde gemacht?“ */
        val done: String?,
        val openTasks: String?,
        val remarks: String?,
        val answers: List<Answer>,
        /** Fotos und Videos des Berichts (Reihenfolge wie erfasst). */
        val mediaIds: List<String>,
    ) {
        /** „3 Fotos, 1 Video“, ohne Medien „Keine“. */
        val mediaText: String get() = mediaText(photoCount, videoCount)
        /** Spalte „Noch zu tun“. */
        val openTasksText: String get() = if (hasOpenTasks) "Ja" else "Nein"
    }

    /** Ohne bekannten Namen (z. B. Verzeichnis noch nicht geladen). */
    const val UNKNOWN_AUTHOR = "Nicht bekannt"

    /** Zeilen, neuester Bericht oben (Tag, dann Zeitpunkt der Erfassung); [names]: Anzeigenamen je Benutzer (Kleinschreibung). */
    fun rows(entries: List<DiaryEntry>, names: Map<String, String>, questions: List<DiaryForm.Question>): List<Row> =
        entries.sortedWith(compareByDescending<DiaryEntry> { it.day }.thenByDescending { it.createdAt ?: "" }).map { entry ->
            val open = entry.journal.openTasks.clean()
            Row(
                id = entry.id, day = entry.day,
                author = entry.authorUserId?.let { names[it.lowercase()] }.clean() ?: UNKNOWN_AUTHOR,
                photoCount = entry.photoFileIds.size, videoCount = entry.videoFileIds.size,
                hasOpenTasks = open != null, status = status(entry),
                done = entry.text.clean(), openTasks = open, remarks = entry.journal.remarks.clean(),
                answers = answers(entry.journal.values, questions),
                mediaIds = entry.photoFileIds + entry.videoFileIds,
            )
        }

    /** Übertragungsproblem vor „wartet“, danach Unterschrift, sonst übertragen. */
    fun status(entry: DiaryEntry): Status = when (entry.syncState) {
        SyncState.Problem -> Status.Problem
        SyncState.Pending -> Status.Waiting
        SyncState.Synced -> if (entry.hasSignature) Status.Signed else Status.Transferred
    }

    fun mediaText(photos: Int, videos: Int): String {
        val parts = listOfNotNull(
            photos.takeIf { it > 0 }?.let { if (it == 1) "1 Foto" else "$it Fotos" },
            videos.takeIf { it > 0 }?.let { if (it == 1) "1 Video" else "$it Videos" },
        )
        return if (parts.isEmpty()) "Keine" else parts.joinToString(", ")
    }

    /** Beantwortete Kurzfragen in der Reihenfolge der Stammdaten; Nachfragen nur, wenn die Frage mit „Ja“ beantwortet ist. */
    fun answers(values: Map<String, JsonElement>, questions: List<DiaryForm.Question>): List<Answer> = questions.flatMap { q ->
        val own = answerText(q.item, values[q.item.key])?.let { Answer(q.item.key, q.item.label, it) }
        val yes = (values[q.item.key] as? JsonPrimitive)?.takeIf { !it.isString }?.booleanOrNull == true
        val followUps = if (yes) q.followUps.mapNotNull { f -> answerText(f, values[f.key])?.let { Answer(f.key, f.label, it) } } else emptyList()
        listOfNotNull(own) + followUps
    }

    /** Antwort in Worten: „Ja“ bzw. „Nein“, Zahlen mit Komma und Einheit, Text wie erfasst. */
    fun answerText(item: DiaryForm.Item, value: JsonElement?): String? {
        val primitive = value as? JsonPrimitive ?: return null
        if (primitive is JsonNull) return null
        val unit = item.unit.clean()
        if (!primitive.isString) {
            primitive.booleanOrNull?.let { return if (it) "Ja" else "Nein" }
            return primitive.doubleOrNull?.let { listOfNotNull(formatNumber(it), unit).joinToString(" ") }
        }
        return primitive.contentOrNull.clean()?.let { listOfNotNull(it, unit).joinToString(" ") }
    }

    private fun String?.clean(): String? = this?.trim()?.takeIf { it.isNotEmpty() }
}

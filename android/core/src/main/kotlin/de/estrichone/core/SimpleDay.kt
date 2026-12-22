package de.estrichone.core

import kotlinx.serialization.Serializable

/** „Einfache Ansicht“: Der Tag in ganzen, kurzen Sätzen, zum Lesen in großer Schrift und zum Vorlesen. Gleich in beiden Apps. */
object SimpleDay {
    data class Job(
        val title: String, val start: String? = null, val end: String? = null, val address: String? = null, val activity: String,
        /** „mit Ben Beispiel“ bzw. „allein eingeteilt“. */
        val colleagues: String? = null, val openTasks: String? = null, val notes: String? = null, val warnings: List<String> = emptyList(),
    )

    /** „Von 7:00 bis 13:00 Uhr“, „Ab 7:00 Uhr“, „Den ganzen Tag“. */
    fun timeText(start: String?, end: String?): String {
        val from = clock(start) ?: return "Den ganzen Tag"
        return clock(end)?.let { "Von $from bis $it Uhr" } ?: "Ab $from Uhr"
    }

    /** „Sie arbeiten mit Ben Beispiel.“ bzw. „Sie arbeiten heute allein.“; ohne Angabe nichts. */
    fun colleaguesText(colleagues: String?): String? = when {
        colleagues.isNullOrEmpty() -> null
        colleagues.startsWith("mit ") -> "Sie arbeiten $colleagues."
        else -> "Sie arbeiten heute allein."
    }

    /** Text zum Vorlesen: alle Angaben eines Einsatzes in ganzen Sätzen. */
    fun spokenText(job: Job): String = buildList {
        add("Ihre Baustelle: ${job.title}")
        add(timeText(job.start, job.end))
        clean(job.address)?.let { add("Adresse: $it") }
        clean(job.activity)?.let { add("Arbeit: $it") }
        colleaguesText(job.colleagues)?.let { add(it) }
        job.warnings.mapNotNull { clean(it) }.forEach { add("Achtung: $it") }
        clean(job.openTasks)?.let { add("Noch zu tun: $it") }
        clean(job.notes)?.let { add("Hinweis vom Büro: $it") }
    }.joinToString(" ") { if (it.last() in ".!?") it else "$it." }

    /** Führende Null weg: „07:00“ wird „7:00“. */
    private fun clock(value: String?): String? = clean(value)?.take(5)?.removePrefix("0")

    private fun clean(value: String?): String? = value?.trim()?.replace(Regex("\\s+"), " ")?.takeIf { it.isNotEmpty() }
}

/** Firmendaten (`GET /company`), hier für „Büro anrufen“. */
@Serializable
data class CompanyContact(val name: String = "", val phone: String? = null)

package de.estrichone.core

import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale

/** Vorschau, Filter, Detailabschnitte, Rechte zum Bearbeiten und Vorlage für das Bautagebuch in der App (wie iOS `DiaryDetail`). */
object DiaryDetail {
    /** Ein Abschnitt der Detailansicht: Überschrift und Fließtext (Zeilen mit Zeilenumbruch, ohne Aufzählungspunkte). */
    data class Block(val key: String, val title: String, val text: String, val isWarning: Boolean = false)

    /** Tätigkeit in einer Zeile: erster Absatz des Textes, sonst die ausgeführten Leistungen. */
    fun activity(entry: DiaryEntry, limit: Int = 140): String? {
        val first = entry.text.trim().lines().map { it.trim() }.firstOrNull { it.isNotEmpty() }
        if (first != null) return if (first.length > limit) first.take(limit - 1).trim() + "…" else first
        val rooms = entry.journal.work.mapNotNull { it.room.trim().ifEmpty { null } }
        return if (rooms.isEmpty()) null else "Leistung: " + rooms.joinToString(", ")
    }

    /** „3 Personen, 24 Std., 4 Fotos, 1 Video“ (Personen aus dem Personal, sonst die Anzahl vor Ort). */
    fun previewFacts(entry: DiaryEntry): String? {
        val parts = mutableListOf<String>()
        val journal = entry.journal
        if (journal.staff.isNotEmpty()) {
            val people = if (journal.staff.size == 1) "1 Person" else "${journal.staff.size} Personen"
            parts += if (journal.totalHours > 0) "$people, ${formatNumber(journal.totalHours)} Std." else people
        } else entry.workers?.takeIf { it > 0 }?.let { parts += if (it == 1) "1 Person" else "$it Personen" }
        if (entry.photoFileIds.isNotEmpty() || entry.videoFileIds.isNotEmpty()) {
            parts += DiaryReportList.mediaText(entry.photoFileIds.size, entry.videoFileIds.size)
        }
        return parts.joinToString(", ").ifEmpty { null }
    }

    /** Alle Textangaben des Tages in fester Reihenfolge; leere entfallen. Wetter und Lieferungen stehen separat (dezent). */
    fun blocks(entry: DiaryEntry): List<Block> {
        val j = entry.journal
        val result = mutableListOf<Block>()
        fun add(key: String, title: String, text: String?, warning: Boolean = false) {
            text?.let { FreeText.withoutBullets(it).trim() }?.takeIf { it.isNotEmpty() }?.let { result += Block(key, title, it, warning) }
        }
        add("text", "Was wurde gemacht?", entry.text)
        val time = listOfNotNull(entry.startTime?.let(::clock), entry.endTime?.let(::clock))
        val span = when (time.size) {
            2 -> "${time[0]} bis ${time[1]} Uhr"
            1 -> "ab ${time[0]} Uhr"
            else -> null
        }
        add("time", "Arbeitszeit und Kolonne", listOfNotNull(span, entry.crew?.trim()?.ifEmpty { null }).joinToString(", "))
        add("staff", "Personal", j.staff.joinToString("\n") { p ->
            listOfNotNull(p.name, p.role?.trim()?.ifEmpty { null }, p.hours?.let { "${formatNumber(it)} Std." }).joinToString(", ")
        })
        add("work", "Leistungen", j.work.joinToString("\n") { w ->
            listOfNotNull(w.room, w.areaSquareMeters?.let { "${formatNumber(it)} m²" }, w.screedType?.trim()?.ifEmpty { null },
                w.thicknessMm?.let { "$it mm" }, w.note?.trim()?.ifEmpty { null }).joinToString(", ")
        })
        add("equipment", "Geräte und Fahrzeuge", j.equipment.joinToString(", "))
        add("hindrances", if (j.hindranceNotice) "Behinderung (Behinderungsanzeige)" else "Behinderungen", j.hindrances, warning = true)
        add("concerns", "Bedenken", j.concerns, warning = true)
        add("incidents", "Besondere Vorkommnisse", j.incidents, warning = true)
        add("instructions", "Anordnungen", j.instructions)
        add("visitors", "Besucher", j.visitors)
        add("openTasks", "Noch zu tun", j.openTasks, warning = true)
        add("remarks", "Anmerkungen", j.remarks)
        return result
    }

    /** Wetter dezent in einer Zeile: „Regen, 9 °C, mittags 12 °C, Niederschlag leicht, Wind schwach“. */
    fun weatherText(entry: DiaryEntry): String? {
        val j = entry.journal
        return listOfNotNull(entry.weather?.label, entry.temperature?.let { "$it °C" }, j.temperatureNoon?.let { "mittags $it °C" },
            j.precipitation?.let { "Niederschlag ${it.label}" }, j.wind?.let { "Wind ${it.label}" }).joinToString(", ").ifEmpty { null }
    }

    /** Materialeingang dezent: je Lieferung eine Zeile mit Menge, Lieferant und Lieferschein. */
    fun deliveriesText(entry: DiaryEntry): String? = entry.journal.deliveries.joinToString("\n") { d ->
        listOfNotNull(d.material, d.quantity?.let { listOfNotNull(formatNumber(it), d.unit).joinToString(" ") }, d.supplier?.trim()?.ifEmpty { null },
            d.deliveryNote?.trim()?.ifEmpty { null }?.let { "Lieferschein $it" }).joinToString(", ")
    }.ifEmpty { null }

    /** Wer was am Eintrag darf (der Server prüft dasselbe: nur Verfasser oder „Alle Bauakten bearbeiten“). */
    data class Abilities(val edit: Boolean, val amend: Boolean)

    fun abilities(entry: DiaryEntry, userId: String?, canWriteDiary: Boolean, canEditAll: Boolean, today: LocalDate): Abilities {
        if (!canWriteDiary && !canEditAll) return Abilities(edit = false, amend = false)
        val own = userId != null && entry.authorUserId.equals(userId, ignoreCase = true)
        return Abilities(edit = canEditAll || (own && entry.day == today), amend = canEditAll || own)
    }

    /** Nachtrag an die Anmerkungen anhängen: „Nachtrag 21.12.2026, 16:05: Text“. */
    fun appendingNote(note: String, remarks: String?, at: Instant, zone: ZoneId = ZoneId.systemDefault()): String? {
        val text = note.trim().ifEmpty { return remarks }
        val stamp = DateTimeFormatter.ofPattern("dd.MM.yyyy, HH:mm", Locale.GERMANY).withZone(zone).format(at)
        val line = "Nachtrag $stamp: $text"
        val old = remarks?.trim()?.ifEmpty { null } ?: return line
        return "$old\n$line"
    }

    enum class Period(val title: String, val days: Long?) {
        All("Alle Tage", null), Week("Letzte 7 Tage", 7), Month("Letzte 30 Tage", 30),
    }

    /** Filter nach Verfasser (`null` = alle) und Zeitraum. */
    data class Filter(val author: String? = null, val period: Period = Period.All) {
        val isActive: Boolean get() = author != null || period != Period.All

        fun apply(entries: List<DiaryEntry>, today: LocalDate = LocalDate.now()): List<DiaryEntry> {
            val start = period.days?.let { today.minusDays(it - 1) }
            return entries.filter { e ->
                (author == null || e.authorUserId.equals(author, ignoreCase = true)) && (start == null || (e.day != null && !e.day.isBefore(start)))
            }
        }
    }

    data class Author(val id: String, val name: String)

    /** Verfasser für den Filter, nach Name sortiert; unbekannte Namen entfallen. */
    fun authors(entries: List<DiaryEntry>, names: Map<String, String>): List<Author> =
        entries.mapNotNull { it.authorUserId?.lowercase() }.distinct().mapNotNull { id -> names[id]?.let { Author(id, it) } }
            .sortedWith(compareBy(String.CASE_INSENSITIVE_ORDER) { it.name })

    /**
     * „Wie im letzten Bericht“: Personal mit Stunden und Geräte des letzten Eintrags. Text, Behinderungen, Lieferungen, Fotos und
     * Unterschrift gehören zum Tag und werden nicht übernommen.
     */
    fun template(previous: DiaryEntry, journal: DiaryJournal): DiaryJournal {
        val staff = journal.staff + previous.journal.staff.filter { p ->
            journal.staff.none { (it.userId != null && it.userId.equals(p.userId, ignoreCase = true)) || it.name == p.name }
        }
        return journal.copy(staff = staff, equipment = (journal.equipment + previous.journal.equipment).distinct())
    }

    /** Letzter Eintrag vor dem Tag (für die Vorlage), sonst `null`. */
    fun previous(entries: List<DiaryEntry>, before: LocalDate): DiaryEntry? =
        entries.filter { it.day != null && it.day.isBefore(before) }.maxWithOrNull(compareBy<DiaryEntry>({ it.day }, { it.createdAt ?: "" }))

    /** „07:30:00“ wird „07:30“. */
    internal fun clock(text: String): String = text.split(":").let { if (it.size >= 2) "${it[0]}:${it[1]}" else text }
}

/** Eintrag ändern (feldweise, `diary.update`); der Server lässt nur den Verfasser oder Büro und Bauleitung zu. */
fun BauakteService.updateDiary(id: String, changes: Map<String, Any?>) {
    if (changes.isEmpty()) return
    store.update(EntityTypes.DIARY, id, changes.mapValues { toJson(it.value) })
}

/** Nachtrag: Fotos verknüpfen und eine Notiz an die Anmerkungen anhängen. */
fun BauakteService.amendDiary(entry: DiaryEntry, note: String, photoFileIds: List<String> = emptyList(), at: Instant = Instant.now()) {
    val changes = mutableMapOf<String, Any?>()
    val photos = (entry.photoFileIds + photoFileIds.map { it.lowercase() }).distinct()
    require(photos.size <= DiaryEntry.MAX_PHOTOS) { "Höchstens ${DiaryEntry.MAX_PHOTOS} Fotos je Eintrag." }
    if (photoFileIds.isNotEmpty()) changes["photoFileIds"] = photos
    if (note.isNotBlank()) changes["remarks"] = DiaryDetail.appendingNote(note, entry.journal.remarks, at)
    require(changes.isNotEmpty()) { "Bitte eine Notiz schreiben oder ein Foto wählen." }
    updateDiary(entry.id, changes)
}

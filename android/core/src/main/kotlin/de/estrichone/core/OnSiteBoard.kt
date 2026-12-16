package de.estrichone.core

import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId

/**
 * Tablet-Ansicht „Bauakte vor Ort“: große Knöpfe oben (Status, Tagesbericht, Einsatz abschließen), die
 * Spalten „Zur Information“, „Zur Bearbeitung“ und „Dokumentieren“ sowie „Zusätzlich erfasst“. Hier steht nur die
 * Zusammenstellung (was offen ist, in welcher Reihenfolge); die Oberfläche bindet die bestehenden Editoren an.
 * Gleiche Regeln wie auf iOS (`EstrichCore.OnSiteBoard`).
 */
object OnSiteBoard {
    /** Zustand eines Schritts bzw. Punkts: erledigt, offen oder offen und dringlich (Mangel, überfällig, Erstbegehung fehlt). */
    enum class State { Done, Open, Attention }

    /** Stand der Bauakte, soweit er für die offenen Punkte zählt. */
    enum class Stage {
        Before, Execution, Drying, Finished;

        companion object {
            fun of(status: BauakteStatus): Stage = when (status) {
                BauakteStatus.Inquiry, BauakteStatus.Planned -> Before
                BauakteStatus.InProgress -> Execution
                BauakteStatus.Drying -> Drying
                BauakteStatus.Completed, BauakteStatus.Cancelled -> Finished
            }
        }
    }

    /**
     * Status der Bauakte (Anzeige, Antippen öffnet den Statuswechsel), Tagesbericht, Einsatz abschließen.
     * Keine Zeiterfassung: Der Abschluss merkt sich nur, dass der Einsatz heute abgeschlossen ist.
     */
    enum class StepKind { Status, Report, Finish }

    data class Step(val kind: StepKind, val title: String, val detail: String, val state: State)

    /** Offener Punkt einer Bauakte (Aufgabe oder Mangel), unabhängig vom Speicherformat. Fälligkeit `yyyy-MM-dd`. */
    data class WorkPoint(val id: String, val title: String, val isDefect: Boolean, val dueDate: String? = null)

    data class Input(
        /** Heutiger Kalendertag `yyyy-MM-dd`. */
        val today: String,
        /** Bezeichnung des aktuellen Status („In Ausführung“). */
        val statusTitle: String = "",
        /** Einsatz heute abgeschlossen (auf dem Gerät gemerkt, ohne Uhrzeit). */
        val finished: Boolean = false,
        /** Texte der heutigen Einträge im Bautagebuch (auch ältere Vermerke zu Ankunft und Abschluss). */
        val todayDiaryTexts: List<String> = emptyList(),
        val stage: Stage = Stage.Execution,
        val diaryOn: Boolean = true,
        val inspectionsOn: Boolean = true,
        val acceptanceOn: Boolean = true,
        val tasksOn: Boolean = true,
        val initialInspection: InitialInspectionStatus? = null,
        val acceptances: Int = 0,
        val measurements: Int = 0,
        val openWork: List<WorkPoint> = emptyList(),
        /** Nur ansehen (nicht zugeteilt): nichts zu bearbeiten. */
        val viewOnly: Boolean = false,
    )

    /** Vermerke zu Ankunft und Abschluss (iOS „Angekommen um …“) zählen nicht als Tagesbericht. */
    fun isVisitNote(text: String): Boolean {
        val trimmed = text.trim()
        return trimmed.startsWith("Angekommen um ") || trimmed.startsWith("Fertig um ")
    }

    /** Ist heute schon ein Tagesbericht erfasst (ein Eintrag, der mehr ist als ein Vermerk zu Ankunft oder Abschluss)? */
    fun hasReport(input: Input): Boolean = input.todayDiaryTexts.any { it.isNotBlank() && !isVisitNote(it) }

    /** Große Knöpfe oben: Status, Tagesbericht (nur mit Bautagebuch), Einsatz abschließen; nur ansehen: nur der Status. */
    fun steps(input: Input): List<Step> {
        val list = mutableListOf(Step(StepKind.Status, "Status", input.statusTitle, State.Open))
        if (input.viewOnly) return list
        if (input.diaryOn) {
            val done = hasReport(input)
            list += Step(StepKind.Report, "Tagesbericht", if (done) "Heute erfasst" else "Noch offen", if (done) State.Done else State.Open)
        }
        list += Step(StepKind.Finish, "Einsatz abschließen", if (input.finished) "Heute abgeschlossen" else "Noch offen",
            if (input.finished) State.Done else State.Open)
        return list
    }

    sealed interface TodoKind {
        data object Report : TodoKind
        data object InitialInspection : TodoKind
        data object Measurement : TodoKind
        data object Acceptance : TodoKind
        data class Work(val id: String) : TodoKind
    }

    /** Punkt der Spalte „Zur Bearbeitung“; [status] ist der Stand in Worten („Offen“, „Mangel, fällig am 12.12.“). */
    data class Todo(val kind: TodoKind, val title: String, val status: String, val state: State) {
        val id: String
            get() = when (kind) {
                TodoKind.Report -> "report"
                TodoKind.InitialInspection -> "initialInspection"
                TodoKind.Measurement -> "measurement"
                TodoKind.Acceptance -> "acceptance"
                is TodoKind.Work -> "work-${kind.id}"
            }
    }

    /**
     * Offene Punkte zuerst (Tagesbericht, Erstbegehung, CM-Messung, Abnahme, dann Mängel vor Aufgaben nach Fälligkeit),
     * Erledigtes des Tages am Ende. Abgeschaltete Module erscheinen nicht.
     */
    fun todos(input: Input): List<Todo> {
        if (input.viewOnly) return emptyList()
        val list = mutableListOf<Todo>()
        if (input.diaryOn) {
            val done = hasReport(input)
            list += Todo(TodoKind.Report, "Tagesbericht heute", if (done) "Erfasst" else "Offen", if (done) State.Done else State.Open)
        }
        val inspection = input.initialInspection
        if (input.inspectionsOn && (inspection == InitialInspectionStatus.Open || inspection == InitialInspectionStatus.Planned)) {
            val open = inspection == InitialInspectionStatus.Open
            list += Todo(TodoKind.InitialInspection, "Erstbegehung", if (open) "Offen, noch kein Termin" else "Geplant",
                if (open && input.stage != Stage.Before) State.Attention else State.Open)
        }
        if (input.inspectionsOn && input.stage == Stage.Drying) {
            list += if (input.measurements == 0) {
                Todo(TodoKind.Measurement, "CM-Messung", "Noch keine Messung", State.Open)
            } else {
                Todo(TodoKind.Measurement, "CM-Messung",
                    if (input.measurements == 1) "1 Messung erfasst" else "${input.measurements} Messungen erfasst", State.Done)
            }
        }
        if (input.acceptanceOn && (input.stage == Stage.Execution || input.stage == Stage.Drying)) {
            list += if (input.acceptances == 0) {
                Todo(TodoKind.Acceptance, "Abnahme", "Offen, mit Unterschrift", State.Open)
            } else {
                Todo(TodoKind.Acceptance, "Abnahme", "Durchgeführt", State.Done)
            }
        }
        if (input.tasksOn) {
            // Stabil sortiert: Mängel vor Aufgaben, dann nach Fälligkeit (ohne Datum zuletzt).
            val sorted = input.openWork.sortedWith(compareBy<WorkPoint> { !it.isDefect }.thenBy { it.dueDate ?: "9999" })
            for (point in sorted) {
                val overdue = point.dueDate?.let { it < input.today } ?: false
                val kind = if (point.isDefect) "Mangel" else "Aufgabe"
                val due = point.dueDate?.let { if (overdue) "überfällig seit ${dayText(it)}" else "fällig am ${dayText(it)}" }
                list += Todo(TodoKind.Work(point.id), point.title.ifBlank { kind }, listOfNotNull(kind, due).joinToString(", "),
                    if (point.isDefect || overdue) State.Attention else State.Open)
            }
        }
        return list.filter { it.state != State.Done } + list.filter { it.state == State.Done }
    }

    /** Anzahl der offenen Punkte (für die Überschrift „Zur Bearbeitung (3)“). */
    fun openCount(todos: List<Todo>): Int = todos.count { it.state != State.Done }

    /** „12.12.“ aus `yyyy-MM-dd`. */
    fun dayText(day: String): String {
        val parts = day.split('-')
        return if (parts.size == 3) "${parts[2]}.${parts[1]}." else day
    }

    enum class InfoBlock { Address, SiteContact, Hints, KeyFacts, Today, OpenTasks }

    /** Blöcke der Spalte „Zur Information“ in fester Reihenfolge; die Adresse steht immer da (sonst „Adresse fehlt“). */
    fun infoBlocks(hasSiteContact: Boolean, hasHints: Boolean, hasKeyFacts: Boolean, hasToday: Boolean, hasOpenTasks: Boolean): List<InfoBlock> =
        buildList {
            add(InfoBlock.Address)
            // Kenndaten direkt nach der Adresse, damit sie ohne Blättern sichtbar sind.
            if (hasKeyFacts) add(InfoBlock.KeyFacts)
            if (hasSiteContact) add(InfoBlock.SiteContact)
            if (hasHints) add(InfoBlock.Hints)
            if (hasToday) add(InfoBlock.Today)
            if (hasOpenTasks) add(InfoBlock.OpenTasks)
        }

    /**
     * Breite Darstellung: „Zur Information“ in zwei Spalten, damit alles Wichtige ohne Blättern zu sehen ist.
     * Links der Ort (Adresse, Ansprechpartner, heutiger Einsatz), rechts die Baustelle (Kenndaten, Hinweise, Noch zu tun).
     */
    fun infoColumns(blocks: List<InfoBlock>): Pair<List<InfoBlock>, List<InfoBlock>> {
        val place = setOf(InfoBlock.Address, InfoBlock.SiteContact, InfoBlock.Today)
        return blocks.partition { it in place }
    }

    enum class Tile(val title: String) {
        Photo("Foto"), Video("Video"), Note("Notiz"), Signature("Unterschrift"), Document("Dokument"), Chat("Nachricht")
    }

    /** Kacheln „Dokumentieren“: Unterschrift nur mit Abnahme, Nachricht nur mit Chat; nur ansehen: nur die Nachricht. */
    fun tiles(acceptanceOn: Boolean, chatOn: Boolean, viewOnly: Boolean): List<Tile> {
        if (viewOnly) return if (chatOn) listOf(Tile.Chat) else emptyList()
        return Tile.entries.filter {
            when (it) {
                Tile.Signature -> acceptanceOn
                Tile.Chat -> chatOn
                else -> true
            }
        }
    }

    enum class CapturedKind { Photo, Video, Document, Note, Diary }

    data class Captured(val id: String, val kind: CapturedKind, val title: String, val at: Instant)

    /** Heute Erfasstes, neueste zuerst, höchstens [limit] Einträge. */
    fun capturedToday(items: List<Captured>, today: LocalDate, zone: ZoneId, limit: Int = 12): List<Captured> =
        items.filter { it.at.atZone(zone).toLocalDate() == today }
            .sortedWith(compareByDescending<Captured> { it.at }.thenBy { it.id })
            .take(limit)

    private fun finishKey(bauakteId: String, day: String) = "onsite:done:$day:${bauakteId.lowercase()}"

    /**
     * Einsatz einer Bauakte heute abgeschlossen (Knopf „Einsatz abschließen“)? Auf dem Gerät gemerkt, ohne Uhrzeit und getrennt
     * von Ankunft und Abschluss auf „Heute“ ([SiteVisit]): keine Zeiterfassung.
     */
    fun isFinished(backend: StorageBackend, bauakteId: String, day: String): Boolean = backend.meta(finishKey(bauakteId, day)) == "1"

    fun markFinished(backend: StorageBackend, bauakteId: String, day: String) {
        backend.transaction { backend.setMeta(finishKey(bauakteId, day), "1") }
    }
}

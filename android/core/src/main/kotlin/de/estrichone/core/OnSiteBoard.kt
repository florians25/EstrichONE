package de.estrichone.core

import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId

/**
 * Tablet-Ansicht „Bauakte vor Ort“: Schnellaktionen oben (Route starten, Ansprechpartner anrufen, Tagesbericht), die Spalten „Zur Information“
 * und „Zur Bearbeitung“ (nur echte Aufgaben und Mängel) sowie „Zusätzlich erfasst“. Hier steht nur die Zusammenstellung;
 * die Oberfläche öffnet dieselben Formulare und dasselbe Menü „Erfassen“ wie auf dem Telefon.
 * Gleiche Regeln wie auf iOS (`EstrichCore.OnSiteBoard`).
 */
object OnSiteBoard {
    /** Zustand eines Knopfs bzw. Punkts: erledigt, offen oder offen und dringlich (Mangel, überfällig). */
    enum class State { Done, Open, Attention }

    /**
     * Route starten (Karten-App), Ansprechpartner anrufen (bei mehreren mit Auswahl), Tagesbericht (einfaches Formular
     * wie auf dem Telefon). Der Status steht als Kennzeichen im Kopf; keine Zeiterfassung, kein Abschluss des Einsatzes.
     */
    enum class StepKind { Route, Call, Report }

    data class Step(val kind: StepKind, val title: String, val detail: String, val state: State)

    /** Offener Punkt einer Bauakte (Aufgabe oder Mangel), unabhängig vom Speicherformat. Fälligkeit `yyyy-MM-dd`. */
    data class WorkPoint(val id: String, val title: String, val isDefect: Boolean, val dueDate: String? = null)

    data class Input(
        /** Heutiger Kalendertag `yyyy-MM-dd`. */
        val today: String,
        /** Route möglich (Adresse oder Standort bekannt). */
        val hasRoute: Boolean = false,
        /** Namen der Ansprechpartner mit Telefonnummer (vor Ort, Kunde). */
        val callNames: List<String> = emptyList(),
        /** Texte der heutigen Einträge im Bautagebuch (auch ältere Vermerke zu Ankunft und Abschluss). */
        val todayDiaryTexts: List<String> = emptyList(),
        val diaryOn: Boolean = true,
        val tasksOn: Boolean = true,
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

    /**
     * Schnellaktionen oben: Route starten (nur mit Adresse oder Standort), Ansprechpartner anrufen (nur mit Nummer),
     * Tagesbericht (nur mit Bautagebuch, nicht beim reinen Ansehen). Was fehlt, wird ausgeblendet, nicht deaktiviert.
     */
    fun steps(input: Input): List<Step> {
        val list = mutableListOf<Step>()
        if (input.hasRoute) list += Step(StepKind.Route, "Route starten", "Navigation zur Baustelle", State.Open)
        input.callNames.firstOrNull()?.let { first ->
            val detail = if (input.callNames.size == 1) first else "${input.callNames.size} Kontakte zur Auswahl"
            list += Step(StepKind.Call, "Ansprechpartner anrufen", detail, State.Open)
        }
        if (input.diaryOn && !input.viewOnly) {
            val done = hasReport(input)
            list += Step(StepKind.Report, "Tagesbericht", if (done) "Heute erfasst" else "Noch offen", if (done) State.Done else State.Open)
        }
        return list
    }

    /** Offene Aufgabe oder offener Mangel; [status] ist der Stand in Worten („Mangel, fällig am 12.12.“). */
    data class Todo(val id: String, val title: String, val status: String, val state: State)

    /** Nur echte Aufgaben und Mängel: Mängel vor Aufgaben, jeweils nach Fälligkeit. Ohne Modul oder nur ansehen: nichts. */
    fun todos(input: Input): List<Todo> {
        if (input.viewOnly || !input.tasksOn) return emptyList()
        val sorted = input.openWork.withIndex().sortedWith(
            compareBy<IndexedValue<WorkPoint>> { if (it.value.isDefect) 0 else 1 }
                .thenBy { it.value.dueDate ?: "9999" }
                .thenBy { it.index },
        ).map { it.value }
        return sorted.map { point ->
            val overdue = point.dueDate?.let { it < input.today } ?: false
            val kind = if (point.isDefect) "Mangel" else "Aufgabe"
            val due = point.dueDate?.let { if (overdue) "überfällig seit ${dayText(it)}" else "fällig am ${dayText(it)}" }
            Todo(point.id, point.title.ifBlank { kind }, listOfNotNull(kind, due).joinToString(", "),
                if (point.isDefect || overdue) State.Attention else State.Open)
        }
    }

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

    enum class CapturedKind { Photo, Video, Document, Note, Diary }

    data class Captured(val id: String, val kind: CapturedKind, val title: String, val at: Instant)

    /** Heute Erfasstes, neueste zuerst, höchstens [limit] Einträge. */
    fun capturedToday(items: List<Captured>, today: LocalDate, zone: ZoneId, limit: Int = 12): List<Captured> =
        items.filter { it.at.atZone(zone).toLocalDate() == today }
            .sortedWith(compareByDescending<Captured> { it.at }.thenBy { it.id })
            .take(limit)
}

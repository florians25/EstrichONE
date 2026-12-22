package de.estrichone.core

import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId

/**
 * Tablet-Ansicht „Bauakte vor Ort“: Schnellaktionen oben (Route starten, Ansprechpartner anrufen, Tagesbericht), die Spalten „Zur Information“
 * (zuerst Kenndaten, Standort, Hinweise und Zugang, Baustellenbedingungen und Bemerkungen), „Fotos und Videos“ als Vorschauleiste über
 * „Zur Bearbeitung“ (nur echte Aufgaben und Mängel) sowie „Zusätzlich erfasst“. Die Telefonansicht der Bauakte nutzt dieselben Punkte für
 * „Hinweise und Zugang“ und dieselben Zeilen der Baustellenbedingungen. Hier steht nur die Zusammenstellung;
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

    enum class InfoBlock { KeyFacts, Address, SiteNotes, Conditions, Remarks, SiteContact, Hints, Today, OpenTasks }

    /**
     * Blöcke der Spalte „Zur Information“ in fester Reihenfolge: zuerst die Kenndaten, dann der Standort (steht immer da,
     * sonst „Adresse fehlt“), Hinweise und Zugang, die Baustellenbedingungen und die Bemerkungen, danach Ansprechpartner,
     * weitere Hinweise, heutiger Einsatz und Noch zu tun. Leere Blöcke entfallen.
     */
    fun infoBlocks(
        hasSiteContact: Boolean, hasHints: Boolean, hasKeyFacts: Boolean, hasToday: Boolean, hasOpenTasks: Boolean,
        hasSiteNotes: Boolean = false, hasConditions: Boolean = false, hasRemarks: Boolean = false,
    ): List<InfoBlock> = buildList {
        if (hasKeyFacts) add(InfoBlock.KeyFacts)
        add(InfoBlock.Address)
        if (hasSiteNotes) add(InfoBlock.SiteNotes)
        if (hasConditions) add(InfoBlock.Conditions)
        if (hasRemarks) add(InfoBlock.Remarks)
        if (hasSiteContact) add(InfoBlock.SiteContact)
        if (hasHints) add(InfoBlock.Hints)
        if (hasToday) add(InfoBlock.Today)
        if (hasOpenTasks) add(InfoBlock.OpenTasks)
    }

    /**
     * Breite Darstellung: „Zur Information“ in zwei Spalten, damit alles Wichtige ohne Blättern zu sehen ist. Zeilenweise
     * gelesen: links Kenndaten, Hinweise und Zugang sowie Baustellenbedingungen, rechts Standort, Bemerkungen, Ansprechpartner,
     * weitere Hinweise, heutiger Einsatz und Noch zu tun.
     */
    fun infoColumns(blocks: List<InfoBlock>): Pair<List<InfoBlock>, List<InfoBlock>> {
        val left = setOf(InfoBlock.KeyFacts, InfoBlock.SiteNotes, InfoBlock.Conditions)
        return blocks.partition { it in left }
    }

    /**
     * Punkt im Block „Hinweise und Zugang“ (ohne Bezeichnung) oder Zeile der Baustellenbedingungen mit Bezeichnung
     * („Wasser vor Ort“: „Ja, Außenhahn an der Garage“); [missing] bei „Nicht erfasst“ (zurückhaltend darstellen).
     */
    data class ConditionPoint(
        val id: String,
        val label: String?,
        val text: String,
        val missing: Boolean = false,
        /** Kernaussage und Zusatz getrennt („Ja“ und „Unter dem Carport“), sonst `null` (dann gilt [text]). */
        val status: String? = null,
        val note: String? = null,
        val available: Boolean? = null,
    )

    /** „Hinweise und Zugang“ als eigener Hinweisblock (Warnfarbe, Punkt für Punkt). Gleiche Punkte nur einmal. */
    fun siteNotePoints(siteNotes: String?): List<ConditionPoint> {
        val seen = mutableSetOf<String>()
        return FreeText.points(siteNotes).withIndex().filter { seen.add(it.value.lowercase()) }
            .map { ConditionPoint("note-${it.index}", null, it.value) }
    }

    /**
     * Baustellenbedingungen als eigene, ruhige Karte (Bezeichnung über der Angabe): Zugang zum Gebäude, Anlieferung,
     * Mischplatz, Wasser, Strom und Restsand. Was wörtlich schon unter „Hinweise und Zugang“ steht, entfällt hier.
     */
    fun conditionPoints(lines: List<SiteCondition>, siteNotes: String? = null): List<ConditionPoint> {
        val notes = siteNotePoints(siteNotes).map { it.text.lowercase() }.toSet()
        return lines.filter { it.value.trim().lowercase() !in notes }
            .map { ConditionPoint(it.key, it.label, it.value, it.value == SiteConditionLines.NOT_RECORDED, it.status, it.note, it.available) }
    }

    /** Zeilen der Karte: Wasser und Strom stehen nebeneinander, alles andere über die ganze Breite. */
    fun conditionRows(points: List<ConditionPoint>): List<List<ConditionPoint>> {
        val rows = mutableListOf<List<ConditionPoint>>()
        points.forEach { point ->
            if (point.id == "power" && rows.lastOrNull()?.singleOrNull()?.id == "water") rows[rows.lastIndex] = rows.last() + point
            else rows += listOf(point)
        }
        return rows
    }

    enum class CapturedKind { Photo, Video, Document, Note, Diary }

    data class Captured(val id: String, val kind: CapturedKind, val title: String, val at: Instant)

    /** Vorschauleiste „Fotos und Videos“: die neuesten Aufnahmen (unabhängig vom Tag), höchstens [limit]. */
    fun mediaStrip(items: List<Captured>, limit: Int = 12): List<Captured> =
        items.filter { it.kind == CapturedKind.Photo || it.kind == CapturedKind.Video }
            .sortedWith(compareByDescending<Captured> { it.at }.thenBy { it.id })
            .take(limit)

    /** Heute Erfasstes ohne Fotos und Videos (die stehen schon in der Vorschauleiste), neueste zuerst, höchstens [limit] Einträge. */
    fun capturedToday(items: List<Captured>, today: LocalDate, zone: ZoneId, limit: Int = 12): List<Captured> =
        items.filter { it.kind != CapturedKind.Photo && it.kind != CapturedKind.Video && it.at.atZone(zone).toLocalDate() == today }
            .sortedWith(compareByDescending<Captured> { it.at }.thenBy { it.id })
            .take(limit)
}

package de.estrichone.core

/**
 * Abschnitt „Hinweise“ auf „Heute“ nach den Einsätzen (wie TodayHints.swift): was heute Aufmerksamkeit braucht, Wichtiges zuerst.
 * Jede Zeile führt zu ihrer Liste.
 */
data class TodayHint(val kind: Kind, val title: String, val detail: String?, /** Zahl rechts, leer solange nicht geladen. */ val value: String, val tone: Tone) {
    enum class Kind { Tasks, Approvals, Timesheets, Material, Messages }

    /** Rot für offene Mängel, Orange für Wartendes, sonst neutral. */
    enum class Tone { Critical, Warning, Normal }
}

/** Stand für die Hinweise (lokal bzw. zuletzt geladen). */
data class TodayHintInput(
    val showsTasks: Boolean = true,
    val tasksLoaded: Boolean = true,
    val openTasks: Int = 0,
    val openDefects: Int = 0,
    val pendingApprovals: Int = 0,
    /** Stundenzettel, die auf mich warten: in der Akkordpflege bzw. mit gepflegtem Akkord zurück (Büro). */
    val timesheetsWaiting: Int = 0,
    val timesheetsPiecework: Boolean = false,
    /** Offene Materialpositionen der heutigen Baustellen und die Baustelle mit den meisten. */
    val openMaterial: Int = 0,
    val materialSite: String? = null,
    val unreadMessages: Int = 0,
)

object TodayHints {
    private fun count(number: Int, one: String, many: String) = if (number == 1) "1 $one" else "$number $many"

    /** Zeilen nach Dringlichkeit; bei gleicher Dringlichkeit in fester Reihenfolge. */
    fun make(input: TodayHintInput): List<TodayHint> = buildList {
        if (input.showsTasks) add(TodayHint(TodayHint.Kind.Tasks, "Meine Aufgaben", when {
            input.openDefects > 0 -> "davon ${count(input.openDefects, "offener Mangel", "offene Mängel")}"
            input.tasksLoaded && input.openTasks == 0 -> "Alles erledigt"
            else -> null
        }, if (input.tasksLoaded) "${input.openTasks}" else "", if (input.openDefects > 0) TodayHint.Tone.Critical else TodayHint.Tone.Normal))
        if (input.pendingApprovals > 0) add(TodayHint(TodayHint.Kind.Approvals, "Anträge genehmigen",
            count(input.pendingApprovals, "Antrag wartet auf Sie", "Anträge warten auf Sie"), "${input.pendingApprovals}", TodayHint.Tone.Warning))
        if (input.timesheetsWaiting > 0) add(TodayHint(TodayHint.Kind.Timesheets, "Stundenzettel",
            if (input.timesheetsPiecework) "Zur Akkordpflege übergeben" else "Akkord gepflegt, bitte abschließen", "${input.timesheetsWaiting}", TodayHint.Tone.Warning))
        if (input.openMaterial > 0) {
            val positions = count(input.openMaterial, "Position offen", "Positionen offen")
            add(TodayHint(TodayHint.Kind.Material, "Material", input.materialSite?.let { "$it: $positions" } ?: positions, "${input.openMaterial}", TodayHint.Tone.Normal))
        }
        if (input.unreadMessages > 0) add(TodayHint(TodayHint.Kind.Messages, "Benachrichtigungen",
            count(input.unreadMessages, "neue Benachrichtigung", "neue Benachrichtigungen"), "${input.unreadMessages}", TodayHint.Tone.Normal))
    }.sortedBy { it.tone }

    /** Stundenzettel, die auf die Person warten: Akkordpflege sieht „zur Akkordpflege übergeben“, das Büro „Akkord gepflegt“. */
    fun waitingTimesheets(items: List<TimesheetListItem>, pieceworkOnly: Boolean): Int =
        items.count { it.status == if (pieceworkOnly) TimesheetStatus.Piecework else TimesheetStatus.PieceworkDone }
}

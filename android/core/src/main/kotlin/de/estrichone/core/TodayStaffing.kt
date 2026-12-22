package de.estrichone.core

/**
 * „Heute“ nach der Tagesbesetzung (wie EstrichCore Planning/TodayStaffing.swift): Personen sind nicht fest einer Kolonne
 * zugeordnet, sondern je Tag und Einsatz eingeteilt. Daraus ergeben sich „Meine Einsätze heute“ mit den Mitarbeitenden im
 * Einsatz, „Nächste Einsätze“ und für Planung und Bauleitung die Übersicht aller Einsätze des Tages mit Besetzung.
 */
object TodayStaffing {
    /** Mitarbeitende im Einsatz ohne die angemeldete Person: „mit B. Beispiel, C. Muster“ (mit [full] ausgeschrieben, zum Vorlesen), allein „allein eingeteilt“. */
    fun colleaguesText(people: List<PersonRef>, me: String?, full: Boolean = false): String {
        val others = people.filter { it.id != me }.map { it.name }
        return if (others.isEmpty()) "allein eingeteilt" else "mit " + if (full) others.joinToString(", ") else PersonName.list(others)
    }

    /** Nächste eigene Einsätze nach [today] (`yyyy-MM-dd`), zeitlich sortiert, höchstens [limit]. */
    fun upcoming(jobs: List<PlannedJob>, today: String, limit: Int = 5): List<PlannedJob> =
        jobs.filter { it.day > today }.sortedWith(compareBy({ it.day }, { it.startTime ?: "99" })).take(limit)

    /** Ein Einsatz in der Tagesübersicht für Planung und Bauleitung. */
    data class Row(
        val assignmentId: String,
        val bauakteId: String,
        val timeText: String,
        val title: String,
        val number: String?,
        val address: String?,
        /** Kolonne bzw. Fahrzeugteam als Nebeninfo. */
        val crewName: String?,
        val crewColor: String?,
        /** Tagesbesetzung des Einsatzes. */
        val people: List<String>,
        val resources: List<String>,
        /** Hinweise der Disposition: doppelt eingeteilt, abwesend, Gerät belegt. */
        val warnings: List<String>,
    ) {
        val isUnstaffed: Boolean get() = people.isEmpty()

        /** „A. Kraus, B. Beispiel“ bzw. „Niemand eingeteilt“. */
        val peopleText: String get() = if (people.isEmpty()) "Niemand eingeteilt" else PersonName.list(people)

        /** Kolonne und Fahrzeuge als eine Zeile. */
        val sideText: String? get() = (listOfNotNull(crewName) + resources).joinToString(", ").ifEmpty { null }
    }

    private val noise = setOf("Noch niemand eingeteilt.")

    /** Alle Einsätze des Tages mit Besetzung, nach Uhrzeit (ganztägige zuerst), dann Fahrtreihenfolge. */
    fun overview(plan: DayPlan): List<Row> {
        val stops: List<Pair<DayPlanStop, DayPlanCrew?>> = plan.crews.flatMap { crew -> crew.stops.map { it to crew } } + plan.withoutCrew.map { it to null }
        return stops.sortedWith(compareBy({ it.first.startTime ?: "" }, { it.first.order })).map { (stop, crew) ->
            Row(stop.assignmentId, stop.bauakteId, stop.timeText, stop.title, stop.number, stop.address, crew?.name, crew?.color,
                stop.people.map { it.name }, stop.resources.map { it.name }, stop.warnings.filterNot { it in noise })
        }
    }

    /** „6 Einsätze, 1 ohne Besetzung, 2 mit Hinweisen“ bzw. „Nichts eingeplant“. */
    fun summary(rows: List<Row>): String {
        if (rows.isEmpty()) return "Nichts eingeplant"
        val unstaffed = rows.count { it.isUnstaffed }
        val warned = rows.count { it.warnings.isNotEmpty() }
        return listOfNotNull(
            if (rows.size == 1) "1 Einsatz" else "${rows.size} Einsätze",
            if (unstaffed > 0) "$unstaffed ohne Besetzung" else null,
            if (warned > 0) "$warned mit ${if (warned == 1) "Hinweis" else "Hinweisen"}" else null,
        ).joinToString(", ")
    }
}

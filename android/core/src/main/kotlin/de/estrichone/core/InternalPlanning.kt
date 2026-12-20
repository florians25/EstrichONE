package de.estrichone.core

import kotlinx.serialization.Serializable

// Interne Planbereiche (wie EstrichCore Planning/InternalPlanning.swift): Stammdaten der Firma wie „VERW Verwaltung“ für
// Bürozeit, „LAGER“ oder „WERKST“. Personen werden dort wie auf einer Baustelle eingeplant, nur ohne Bauakte, Adresse und
// Route (`GET /planning/areas`, `POST /planning/internal`, `PUT|DELETE /planning/internal/{id}`).

/** Interner Planbereich (Stammdaten). */
@Serializable
data class InternalArea(
    val id: String,
    val code: String,
    val name: String = "",
    val color: String? = null,
    val isActive: Boolean = true,
    val sortOrder: Int = 0,
) {
    /** „VERW Verwaltung“ */
    val label: String get() = if (name.isBlank()) code else "$code $name"
}

/** Einplanung auf einen internen Bereich an einem Tag; ohne Uhrzeit ganztägig. */
@Serializable
data class InternalSlot(
    val id: String,
    val areaId: String,
    val areaCode: String = "",
    val areaName: String = "",
    val areaColor: String? = null,
    val day: String,
    val startTime: String? = null,
    val endTime: String? = null,
    val people: List<StaffingDay.Person> = emptyList(),
    val notes: String? = null,
    val warnings: List<String> = emptyList(),
    /** Aus dem Standard-Arbeitsplan (wiederkehrend, ohne Speichern); sonst `null`. */
    val standardRuleId: String? = null,
) {
    /** „Interner Bereich“ bzw. „Standard-Arbeitsplan“ (wiederkehrend) */
    val kindText: String get() = if (standardRuleId == null) "Interner Bereich" else "Standard-Arbeitsplan"

    /** „VERW Verwaltung“ */
    val label: String get() = if (areaName.isBlank()) areaCode else "$areaCode $areaName"

    /** „ganztags“, „08:00 bis 12:00“, „ab 08:00“ */
    val timeText: String
        get() {
            val start = Dates.clock(startTime)
            val end = Dates.clock(endTime)
            return when {
                start != null && end != null -> "$start bis $end"
                start != null -> "ab $start"
                else -> "ganztags"
            }
        }

    fun contains(person: String): Boolean = people.any { it.id.equals(person, ignoreCase = true) }
}

/** Antwort von `POST /planning/internal`. */
@Serializable
data class InternalPlanResult(val items: List<InternalSlot> = emptyList(), val warnings: List<String> = emptyList())

object InternalPlanning {
    /** Bestätigung: „Max Huber auf VERW eingeplant“, „2 Personen für 3 Tage auf VERW eingeplant“. */
    fun confirmation(people: List<StaffingDay.Person>, area: String, days: Int): String =
        StaffingQuickPlan.peopleText(people) + (if (days > 1) " für $days Tage" else "") + " auf $area eingeplant"

    /** „Max Huber ist für VERW eingeplant (ganztags).“ */
    fun text(name: String, slot: InternalSlot): String = "$name ist für ${slot.areaCode} eingeplant (${slot.timeText})."
}

/** Aktive interne Bereiche, sortiert wie in den Stammdaten. */
suspend fun EstrichOneApi.internalAreas(): List<InternalArea> =
    send<List<InternalArea>>("GET", "planning/areas", null).filter { it.isActive }.sortedWith(compareBy({ it.sortOrder }, { it.code }))

/** Personen auf einen Bereich planen (nur mit Verbindung); je Tag ein Eintrag, Personen werden ergänzt. */
suspend fun EstrichOneApi.planInternal(areaId: String, userIds: List<String>, days: List<String>, startTime: String?, endTime: String?): InternalPlanResult =
    send("POST", "planning/internal", json("areaId" to areaId, "userIds" to userIds, "days" to days, "startTime" to startTime, "endTime" to endTime))

/** Person aus einem Eintrag nehmen; war sie die letzte, wird der Eintrag gelöscht. */
suspend fun EstrichOneApi.removeFromInternal(slot: InternalSlot, person: String) {
    val rest = slot.people.map { it.id }.filter { !it.equals(person, ignoreCase = true) }
    if (rest.isEmpty()) {
        send<Unit>("DELETE", "planning/internal/${slot.id}", null)
    } else {
        send<Unit>("PUT", "planning/internal/${slot.id}", json("areaId" to slot.areaId, "day" to slot.day, "startTime" to slot.startTime,
            "endTime" to slot.endTime, "userIds" to rest, "notes" to slot.notes))
    }
}

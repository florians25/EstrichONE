package de.estrichone.core

import kotlinx.serialization.Serializable
import java.text.Collator
import java.text.Normalizer
import java.time.DayOfWeek
import java.time.Instant
import java.time.LocalDate
import java.time.format.DateTimeFormatter

// Tagesbesetzung planen (wie EstrichCore Planning/DailyStaffing.swift): Personen sind nicht fest einer Kolonne zugeordnet,
// sondern werden je Tag den Einsätzen zugeteilt. Quelle ist `GET /planning/today?day=` (Teil `overview`, nur mit
// `planning.manage`), derselbe Stand wie im Web-Cockpit. Die Besetzung eines Einsatzes wird mit `POST /planning/batch`
// (`move` mit `staffUserIds`) vollständig gesetzt, „Besetzung übernehmen“ mit `POST /planning/staffing/copy`.

/** Konflikt in der Tagesbesetzung (`conflicts[]` eines Einsatzes): doppelt eingeteilt, abwesend, Termin. */
@Serializable
data class StaffingConflict(val userId: String? = null, val kind: String = KIND_OTHER, val text: String = "", val otherAssignmentId: String? = null) {
    val isDouble: Boolean get() = kind == KIND_DOUBLE

    companion object {
        const val KIND_DOUBLE = "double"
        const val KIND_ABSENCE = "absence"
        const val KIND_APPOINTMENT = "appointment"
        const val KIND_OTHER = "other"
    }
}

/** Tagesbesetzung eines Tages: alle Einsätze mit ihrer Besetzung, wer abwesend ist und wer noch ohne Einsatz ist. */
@Serializable
data class StaffingDay(
    val day: String,
    val holiday: String? = null,
    val jobs: List<Job> = emptyList(),
    val absent: List<Absent> = emptyList(),
    val free: List<Person> = emptyList(),
    /** Einplanungen auf interne Bereiche (z. B. VERW Bürozeit); ältere Server und gespeicherte Stände liefern keine. */
    @kotlinx.serialization.SerialName("internal") val internalSlots: List<InternalSlot> = emptyList(),
) {
    @Serializable
    data class Person(val id: String, val name: String = "")

    /** Abwesend oder mit Termin; [absenceNote] „Urlaub“, „abwesend“, „Termin: Kundentermin“. */
    @Serializable
    data class Absent(val id: String, val name: String = "", val absenceNote: String? = null) {
        /** Termin statt Abwesenheit (Person ist nur zeitweise gebunden). */
        val isAppointment: Boolean get() = absenceNote?.startsWith("Termin") == true
    }

    /** Einsatz des Tages mit Tagesbesetzung. */
    @Serializable
    data class Job(
        val assignmentId: String,
        /** Position am Tag (Uhrzeit, dann Fahrtreihenfolge). */
        val order: Int = 0,
        val startTime: String? = null,
        val endTime: String? = null,
        val activity: String = "",
        val bauakteId: String = "",
        val number: String? = null,
        val title: String = "",
        val address: String? = null,
        val crewId: String? = null,
        val crewName: String? = null,
        val crewColor: String? = null,
        val people: List<Person> = emptyList(),
        /** Hinweise des Servers, die keine Personenkonflikte sind (z. B. Gerät belegt). */
        val notes: List<String> = emptyList(),
        val conflicts: List<StaffingConflict> = emptyList(),
    ) {
        val startText: String? get() = Dates.clock(startTime)
        val endText: String? get() = Dates.clock(endTime)

        /** „07:00 bis 13:00“, „ab 07:00“ oder „ganztägig“. */
        val timeText: String
            get() = when {
                startText != null && endText != null -> "$startText bis $endText"
                startText != null -> "ab $startText"
                else -> "ganztägig"
            }

        val isUnstaffed: Boolean get() = people.isEmpty()

        /** „Kolonne Huber, EFH Schneider“ (Auswahl eines Einsatzes). */
        val label: String get() = listOfNotNull(crewName, title.takeIf { it.isNotBlank() }).joinToString(", ")

        fun contains(person: String): Boolean = people.any { it.id == person }

        /** Konflikte einer Person in diesem Einsatz. */
        fun conflictsOf(person: String): List<StaffingConflict> = conflicts.filter { it.userId == person }
    }

    fun job(id: String?): Job? = jobs.firstOrNull { it.assignmentId == id }
}

/** Ergebnis von `POST /planning/staffing/copy`. */
@Serializable
data class StaffingCopyResult(val assignments: Int = 0, val rosters: Int = 0, val skipped: Int = 0) {
    /** Meldung nach der Übernahme (wie im Web-Cockpit). */
    val message: String
        get() {
            if (assignments + rosters == 0) return "Nichts übernommen" + if (skipped > 0) ", $skipped bereits besetzt." else "."
            return "$assignments ${if (assignments == 1) "Einsatz" else "Einsätze"} und $rosters ${if (rosters == 1) "Kolonnentag" else "Kolonnentage"} besetzt" +
                if (skipped > 0) ", $skipped unverändert." else "."
        }
}

// Antwort von GET /planning/today (nur der Teil, den die Tagesbesetzung braucht)

@Serializable
internal data class TodayPlanWire(val day: String, val holiday: String? = null, val overview: Overview? = null) {
    @Serializable
    data class Overview(
        val assignments: List<Item> = emptyList(),
        val absent: List<StaffingDay.Absent> = emptyList(),
        val free: List<StaffingDay.Person> = emptyList(),
        @kotlinx.serialization.SerialName("internal") val internalSlots: List<InternalSlot> = emptyList(),
    )

    @Serializable
    data class Item(
        val assignmentId: String,
        val order: Int = 0,
        val startTime: String? = null,
        val endTime: String? = null,
        val activity: String = "",
        val bauakteId: String = "",
        val number: String? = null,
        val title: String = "",
        val address: String? = null,
        val crewId: String? = null,
        val crewName: String? = null,
        val crewColor: String? = null,
        val people: List<StaffingDay.Person> = emptyList(),
        val warnings: List<String> = emptyList(),
        val conflicts: List<StaffingConflict> = emptyList(),
    ) {
        fun job(): StaffingDay.Job {
            val personal = conflicts.map { it.text }.toSet()
            return StaffingDay.Job(assignmentId, order, startTime, endTime, activity, bauakteId, number, title, address, crewId, crewName, crewColor,
                people, warnings.filter { it !in personal && it != UNSTAFFED_NOTE }, conflicts)
        }
    }

    /** Tagesbesetzung; `null` ohne Planungsrecht (der Server liefert dann keine Übersicht). */
    fun staffingDay(): StaffingDay? =
        overview?.let { StaffingDay(day.take(10), holiday, it.assignments.map(Item::job), it.absent, it.free, it.internalSlots) }

    companion object {
        const val UNSTAFFED_NOTE = "Noch niemand eingeteilt."
    }
}

/** Tagesbesetzung eines Tages (`GET /planning/today?day=`); ohne Planungsrecht `null`. */
suspend fun EstrichOneApi.staffingDay(day: String): StaffingDay? =
    send<TodayPlanWire>("GET", "planning/today", null, query = mapOf("day" to day)).staffingDay()

/** Besetzung übernehmen (`POST /planning/staffing/copy`): nur mit Verbindung, wirkt auf den aktuellen Stand des Servers. */
suspend fun EstrichOneApi.copyStaffing(request: StaffingCopy.Request): StaffingCopyResult =
    send("POST", "planning/staffing/copy", json("sourceFrom" to request.sourceFrom, "targetFrom" to request.targetFrom, "days" to request.days,
        "overwrite" to request.overwrite))

// Logik

/** Status, Konflikte, Gruppierung und Änderungen der Tagesbesetzung (Telefon und Tablet, ohne Oberfläche). */
object DailyStaffing {
    private val collator: Collator = Collator.getInstance(Dates.german).apply { strength = Collator.SECONDARY }
    private val byName = Comparator<String> { a, b -> collator.compare(a, b) }

    /** Einsätze einer Kolonne (bzw. ohne Kolonne) am Tag. */
    data class Group(val crewId: String?, val name: String, val color: String?, val jobs: List<StaffingDay.Job>) {
        val id: String get() = crewId ?: "ohne-kolonne"

        /** Alle Personen der Kolonne am Tag (über alle Einsätze), ohne Wiederholung. */
        val people: List<StaffingDay.Person> get() = jobs.flatMap { it.people }.distinctBy { it.id }

        /** „1 Person“, „3 Personen“. */
        val peopleText: String get() = if (people.size == 1) "1 Person" else "${people.size} Personen"
    }

    /** Kolonnen nach Namen, „Ohne Kolonne“ zuletzt; Einsätze je Gruppe in der Reihenfolge des Tages. */
    fun groups(day: StaffingDay): List<Group> {
        val crews = day.jobs.filter { it.crewId != null }.groupBy { it.crewId!! }
            .map { (id, jobs) -> Group(id, jobs.first().crewName ?: "Kolonne", jobs.first().crewColor, jobs.sortedBy { it.order }) }
            .sortedWith(compareBy(byName) { it.name })
        val without = day.jobs.filter { it.crewId == null }.sortedBy { it.order }
        return if (without.isEmpty()) crews else crews + Group(null, "Ohne Kolonne", null, without)
    }

    /** Einsätze nach Beginn (ohne Uhrzeit zuletzt), bei gleichem Beginn nach Kolonne: die Reihenfolge der Disposition. */
    fun schedule(day: StaffingDay): List<StaffingDay.Job> = groups(day).flatMap { it.jobs }.sortedBy { it.startText ?: "99:99" }

    /** Alle bekannten Personen des Tages (eingeteilt, abwesend, frei), nach Namen. */
    fun people(day: StaffingDay): List<StaffingDay.Person> =
        (day.jobs.flatMap { it.people } + day.internalSlots.flatMap { it.people } + day.free + day.absent.map { StaffingDay.Person(it.id, it.name) })
            .distinctBy { it.id }.sortedWith(compareBy(byName) { it.name })

    /** Wo eine Person am Tag steht. */
    enum class Kind { Free, Assigned, Absent }

    data class Status(
        /** Einsätze, in denen die Person eingeteilt ist. */
        val jobs: List<StaffingDay.Job>,
        /** Abwesenheit oder Termin (leer = abwesend ohne Angabe), `null` = verfügbar. */
        val absence: String?,
        /** Interne Bereiche (Kürzel), auf denen die Person am Tag eingeplant ist, z. B. „VERW“. */
        val areas: List<String> = emptyList(),
    ) {
        val kind: Kind get() = if (absence != null) Kind.Absent else if (jobs.isEmpty() && areas.isEmpty()) Kind.Free else Kind.Assigned

        /** „Frei“, „Eingeteilt: EFH Schneider“, „Abwesend: Urlaub“, „Termin: Kundentermin“ (abwesend und eingeteilt: beides). */
        val text: String
            get() {
                val places = jobs.map { it.title } + areas
                val assigned = if (places.isEmpty()) null else "Eingeteilt: " + places.joinToString(", ")
                return when (kind) {
                    Kind.Free -> "Frei"
                    Kind.Assigned -> assigned ?: "Eingeteilt"
                    Kind.Absent -> {
                        // Ohne Recht „Abwesenheitsgründe sehen“ liefert der Server nur „Abwesend“ (keine Art).
                        val note = absence.orEmpty().let {
                            if (it.isEmpty() || it.equals("Abwesend", ignoreCase = true)) "Abwesend" else if (it.startsWith("Termin")) it else "Abwesend: $it"
                        }
                        listOfNotNull(note, assigned).joinToString(", ")
                    }
                }
            }
    }

    fun status(person: String, day: StaffingDay): Status =
        Status(day.jobs.filter { it.contains(person) }.sortedBy { it.order }, day.absent.firstOrNull { it.id == person }?.let { it.absenceNote ?: "" },
            day.internalSlots.filter { it.contains(person) }.map { it.areaCode })

    /**
     * Hinweise, bevor eine Person einem Einsatz zugeteilt wird: abwesend, Termin, schon bei einem anderen Einsatz (Einsätze
     * derselben Kolonne am Tag gelten als Tour und nicht als Doppelbelegung, wie auf dem Server).
     */
    fun hints(person: StaffingDay.Person, jobId: String, day: StaffingDay): List<StaffingConflict> {
        val target = day.job(jobId)
        val result = mutableListOf<StaffingConflict>()
        day.absent.firstOrNull { it.id == person.id }?.let { result += absenceConflict(person.name, it) }
        day.jobs.filter { it.assignmentId != jobId && it.contains(person.id) }.forEach { other ->
            if (other.crewId != null && other.crewId == target?.crewId) return@forEach
            result += StaffingConflict(person.id, StaffingConflict.KIND_DOUBLE, doubleText(person.name, other), other.assignmentId)
        }
        return result
    }

    /** Einsätze, bei denen die Person schon ist und die beim Einteilen in [jobId] als Doppelbelegung zählen. */
    fun otherJobs(person: StaffingDay.Person, jobId: String, day: StaffingDay): List<StaffingDay.Job> =
        hints(person, jobId, day).filter { it.isDouble }.mapNotNull { day.job(it.otherAssignmentId) }

    /**
     * Personen zur Auswahl für einen Einsatz: ohne die schon Eingeteilten, freie zuerst, dann eingeteilte, dann abwesende;
     * gefiltert nach dem Suchtext (Teil des Namens, ohne Groß/Klein und Akzente).
     */
    fun candidates(jobId: String, day: StaffingDay, search: String = ""): List<StaffingDay.Person> {
        val inJob = day.job(jobId)?.people?.map { it.id }?.toSet().orEmpty()
        val query = fold(search.trim())
        return people(day)
            .filter { it.id !in inJob && (query.isEmpty() || fold(it.name).contains(query)) }
            .sortedWith(compareBy<StaffingDay.Person> { status(it.id, day).kind.ordinal }.thenBy(byName) { it.name })
    }

    /** Kleinbuchstaben ohne Akzente („Müller“ findet „muller“ und „MÜL“). */
    fun fold(text: String): String =
        Normalizer.normalize(text.lowercase(Dates.german), Normalizer.Form.NFD).replace(Regex("\\p{Mn}+"), "")

    // Änderungen

    /** Person einem Einsatz zuteilen (zusätzlich zu anderen Einsätzen des Tages). */
    fun adding(person: String, jobId: String, day: StaffingDay): List<PlanChange.StaffAssignment> {
        val job = day.job(jobId) ?: return emptyList()
        if (job.contains(person)) return emptyList()
        return listOf(PlanChange.StaffAssignment(jobId, job.people.map { it.id } + person))
    }

    /** Person aus einem Einsatz nehmen. */
    fun removing(person: String, jobId: String, day: StaffingDay): List<PlanChange.StaffAssignment> {
        val job = day.job(jobId) ?: return emptyList()
        if (!job.contains(person)) return emptyList()
        return listOf(PlanChange.StaffAssignment(jobId, job.people.map { it.id }.filter { it != person }))
    }

    /**
     * Person von einem Einsatz zu einem anderen umsetzen (beides in einem Schritt). Ohne Herkunft: aus allen anderen
     * Einsätzen des Tages nehmen und dem Ziel zuteilen.
     */
    fun moving(person: String, source: String?, target: String, day: StaffingDay): List<PlanChange.StaffAssignment> {
        if (source == target) return emptyList()
        val goal = day.job(target) ?: return emptyList()
        val origins = day.jobs.filter { it.assignmentId != target && it.contains(person) && (source == null || it.assignmentId == source) }
        val result = origins.map { PlanChange.StaffAssignment(it.assignmentId, it.people.map { p -> p.id }.filter { id -> id != person }) }.toMutableList()
        if (!goal.contains(person)) result += PlanChange.StaffAssignment(target, goal.people.map { it.id } + person)
        return result
    }

    /**
     * Besetzung eines Einsatzes in einem Schritt setzen (Mehrfachauswahl): Wer schon eingeteilt ist, behält seinen Platz, neue
     * Personen folgen. Mit [movingOthers] werden neue Personen aus Einsätzen anderer Kolonnen herausgenommen (Einsätze
     * derselben Kolonne bleiben, das ist die Tour des Tages).
     */
    fun setting(people: List<String>, jobId: String, day: StaffingDay, movingOthers: Boolean): List<PlanChange.StaffAssignment> {
        val job = day.job(jobId) ?: return emptyList()
        val before = job.people.map { it.id }
        val wanted = people.distinct()
        val ids = before.filter { it in wanted } + wanted.filter { it !in before }
        if (ids == before) return emptyList()
        val result = mutableListOf<PlanChange.StaffAssignment>()
        if (movingOthers) {
            val added = ids.toSet() - before.toSet()
            day.jobs.filter { it.assignmentId != jobId && !(it.crewId != null && it.crewId == job.crewId) }.forEach { other ->
                val rest = other.people.map { it.id }.filter { it !in added }
                if (rest.size < other.people.size) result += PlanChange.StaffAssignment(other.assignmentId, rest)
            }
        }
        return result + PlanChange.StaffAssignment(jobId, ids)
    }

    /** Einsätze anderer Kolonnen, aus denen [setting] mit `movingOthers` die neu gewählten Personen herausnimmt, je Person. */
    fun elsewhere(people: List<String>, jobId: String, day: StaffingDay): List<StaffingConflict> {
        val before = day.job(jobId)?.people?.map { it.id }?.toSet().orEmpty()
        val known = people(day).associateBy { it.id }
        return people.filter { it !in before }.mapNotNull { known[it] }.flatMap { hints(it, jobId, day) }.filter { it.isDouble }
    }

    /** Kurze Namen aller Personen des Tages („M. Huber“); gleiche Kurzformen stehen ausgeschrieben. */
    fun shortNames(day: StaffingDay): Map<String, String> {
        val list = people(day)
        return list.map { it.id }.zip(PersonName.short(list.map { it.name })).toMap()
    }

    /**
     * Änderungen sofort im angezeigten Stand: Besetzung setzen, „Ohne Einsatz“ und Konflikte neu bestimmen. Namen kommen aus
     * dem Stand selbst (unbekannte Personen fallen weg).
     */
    fun applying(changes: List<PlanChange.StaffAssignment>, day: StaffingDay): StaffingDay {
        if (changes.isEmpty()) return day
        val names = people(day).associateBy { it.id }
        var jobs = day.jobs
        changes.forEach { change ->
            jobs = jobs.map { job ->
                if (job.assignmentId != change.id) job else job.copy(people = change.userIds.distinct().mapNotNull { names[it] })
            }
        }
        val busy = (jobs.flatMap { it.people } + day.internalSlots.flatMap { it.people }).map { it.id }.toSet()
        val absentIds = day.absent.map { it.id }.toSet()
        val free = names.values.filter { it.id !in busy && it.id !in absentIds }.sortedWith(compareBy(byName) { it.name })
        val staged = day.copy(jobs = jobs, free = free)
        return staged.copy(jobs = jobs.map { job -> job.copy(conflicts = conflicts(job, staged, day.job(job.assignmentId)?.conflicts.orEmpty())) })
    }

    /** Vorgemerkte Änderungen (ohne Verbindung) auf den angezeigten Stand des Tages anwenden. */
    fun applyingPending(pending: List<PlanChange>, day: StaffingDay): StaffingDay =
        applying(pending.filterIsInstance<PlanChange.Staff>().filter { it.day == day.day }.flatMap { it.assignments }, day)

    /** Konflikte eines Einsatzes aus dem Stand des Tages; Texte des Servers bleiben, wo sie noch zutreffen. */
    internal fun conflicts(job: StaffingDay.Job, day: StaffingDay, previous: List<StaffingConflict>): List<StaffingConflict> =
        job.people.flatMap { person ->
            val list = mutableListOf<StaffingConflict>()
            day.absent.firstOrNull { it.id == person.id }?.let { absent ->
                val local = absenceConflict(person.name, absent)
                list += previous.firstOrNull { it.userId == person.id && it.kind == local.kind } ?: local
            }
            day.jobs.filter { it.assignmentId != job.assignmentId && it.contains(person.id) }.forEach { other ->
                if (other.crewId != null && other.crewId == job.crewId) return@forEach
                list += previous.firstOrNull { it.userId == person.id && it.isDouble && it.otherAssignmentId == other.assignmentId }
                    ?: StaffingConflict(person.id, StaffingConflict.KIND_DOUBLE, doubleText(person.name, other), other.assignmentId)
            }
            list
        }

    internal fun absenceConflict(name: String, absent: StaffingDay.Absent): StaffingConflict {
        val note = absent.absenceNote.orEmpty()
        if (absent.isAppointment) {
            val title = note.removePrefix("Termin").trimStart(':').trim()
            return StaffingConflict(absent.id, StaffingConflict.KIND_APPOINTMENT,
                if (title.isEmpty()) "$name hat an diesem Tag einen Termin." else "$name hat an diesem Tag den Termin „$title“.")
        }
        return StaffingConflict(absent.id, StaffingConflict.KIND_ABSENCE,
            if (note.isEmpty() || note == "abwesend") "$name ist an diesem Tag abwesend." else "$name ist an diesem Tag abwesend ($note).")
    }

    internal fun doubleText(name: String, other: StaffingDay.Job): String =
        "$name ist bereits eingeteilt: ${other.title}" + (other.crewName?.let { " ($it)" } ?: "") + "."

    /** „2 Einsätze, 1 ohne Besetzung, 1 mit Konflikt, 3 ohne Einsatz“ bzw. „Nichts eingeplant“. */
    fun summary(day: StaffingDay): String {
        if (day.jobs.isEmpty()) return "Nichts eingeplant"
        val unstaffed = day.jobs.count { it.isUnstaffed }
        val conflicted = day.jobs.count { it.conflicts.isNotEmpty() }
        return listOfNotNull(
            if (day.jobs.size == 1) "1 Einsatz" else "${day.jobs.size} Einsätze",
            if (unstaffed > 0) "$unstaffed ohne Besetzung" else null,
            if (conflicted > 0) "$conflicted mit ${if (conflicted == 1) "Konflikt" else "Konflikten"}" else null,
            if (day.free.isEmpty()) null else "${day.free.size} ohne Einsatz",
        ).joinToString(", ")
    }

    /** Kopfzeile des Tages: „Heute“, „Morgen“, „Gestern“, sonst „Wochenende“ bzw. „Kalenderwoche 50“. */
    fun dayCaption(day: LocalDate, today: LocalDate): String = when (day) {
        today -> "Heute"
        today.plusDays(1) -> "Morgen"
        today.minusDays(1) -> "Gestern"
        else -> if (day.dayOfWeek == DayOfWeek.SATURDAY || day.dayOfWeek == DayOfWeek.SUNDAY) "Wochenende"
        else "Kalenderwoche ${day.get(java.time.temporal.IsoFields.WEEK_OF_WEEK_BASED_YEAR)}"
    }
}

// Besetzung übernehmen

/**
 * „Besetzung übernehmen“ wie im Web-Cockpit: vom vorherigen Arbeitstag auf den gewählten Tag oder aus der Vorwoche auf die
 * Woche des gewählten Tages (Montag bis Sonntag). „Nur leere“ lässt besetzte Einsätze unverändert.
 */
object StaffingCopy {
    enum class Scope { PreviousWorkday, PreviousWeek }

    data class Request(val sourceFrom: String, val targetFrom: String, val days: Int, val overwrite: Boolean)

    fun request(scope: Scope, day: LocalDate, overwrite: Boolean): Request = when (scope) {
        Scope.PreviousWorkday -> {
            var source = day.minusDays(1)
            while (source.dayOfWeek == DayOfWeek.SATURDAY || source.dayOfWeek == DayOfWeek.SUNDAY) source = source.minusDays(1)
            Request(source.toString(), day.toString(), 1, overwrite)
        }
        Scope.PreviousWeek -> {
            val monday = mondayOf(day)
            Request(monday.minusDays(7).toString(), monday.toString(), 7, overwrite)
        }
    }

    /** Montag der Woche (ISO, Woche beginnt am Montag). */
    fun mondayOf(day: LocalDate): LocalDate = day.minusDays((day.dayOfWeek.value - 1).toLong())

    /** Menüeintrag. */
    fun title(scope: Scope): String = when (scope) {
        Scope.PreviousWorkday -> "Vom vorherigen Arbeitstag"
        Scope.PreviousWeek -> "Aus der Vorwoche auf diese Woche"
    }

    /** Rückfrage: „Tagesbesetzung vom Freitag, 4.12. auf Montag, 7.12. übernehmen?“ */
    fun question(request: Request): String {
        val source = LocalDate.parse(request.sourceFrom)
        val target = LocalDate.parse(request.targetFrom)
        return if (request.days == 1) "Tagesbesetzung vom ${longDay(source)} auf ${longDay(target)} übernehmen?"
        else "Tagesbesetzung der Woche ab ${shortDay(source)} auf die Woche ab ${shortDay(target)} übernehmen?"
    }

    /** Erklärung unter der Rückfrage (wie im Web). */
    const val EXPLANATION = "Kolonnen bekommen die Besetzung des Quelltages, Einsätze ohne Kolonne die Besetzung derselben Baustelle. " +
        "„Nur leere“ lässt bereits besetzte Einsätze unverändert."

    const val ONLINE_ONLY = "Besetzung übernehmen geht nur mit Verbindung."

    private val dayMonth = DateTimeFormatter.ofPattern("d.M.", Dates.german)

    private fun longDay(day: LocalDate) = "${Dates.weekdayName(day)}, ${day.format(dayMonth)}"
    private fun shortDay(day: LocalDate) = "${Dates.weekdayShort(day)} ${day.format(dayMonth)}"
}

// Laden und Ändern

/** Tagesbesetzung mit Stand: [isCurrent] = frisch vom Server, sonst der zuletzt gespeicherte; [message] statt Stand (Recht, offline). */
data class StaffingState(val day: StaffingDay?, val loadedAt: Instant?, val isCurrent: Boolean, val message: String? = null)

/**
 * Tagesbesetzung laden (offline der zuletzt geladene Stand des Tages, vorgemerkte Änderungen eingerechnet) und ändern.
 * Änderungen laufen über die Schnelldisposition ([DispatchDesk]): online sofort, ohne Verbindung vorgemerkt. Übernehmen geht
 * nur online.
 */
class StaffingDesk(val api: EstrichOneApi, private val backend: StorageBackend, private val now: () -> Instant = Instant::now) {
    val dispatch = DispatchDesk(api, backend, now)
    val outbox: PlanningOutbox get() = dispatch.outbox

    @Serializable
    private data class Stored(val day: StaffingDay, val loadedAt: String)

    private fun key(day: String) = "staffing_day_$day"

    /** Zuletzt gespeicherter Stand des Tages (mit vorgemerkten Änderungen), ohne Netz. */
    fun cached(day: String): StaffingState? = backend.meta(key(day))
        ?.let { runCatching { EstrichOneApi.json.decodeFromString(Stored.serializer(), it) }.getOrNull() }
        ?.let { StaffingState(withPending(it.day), ApiDate.parse(it.loadedAt), isCurrent = false) }

    private fun withPending(day: StaffingDay): StaffingDay = DailyStaffing.applyingPending(outbox.entries().filter { it.error == null }.map { it.change }, day)

    suspend fun load(day: String): StaffingState = try {
        val fresh = api.staffingDay(day)
        if (fresh == null) {
            StaffingState(null, null, isCurrent = true, message = DispatchDesk.NO_PERMISSION)
        } else {
            val at = now()
            backend.transaction { backend.setMeta(key(day), EstrichOneApi.json.encodeToString(Stored.serializer(), Stored(fresh, ApiDate.format(at)))) }
            StaffingState(withPending(fresh), at, isCurrent = true)
        }
    } catch (e: ApiException) {
        when {
            e.status == 403 -> StaffingState(null, null, isCurrent = true, message = DispatchDesk.NO_PERMISSION)
            else -> cached(day) ?: StaffingState(null, null, isCurrent = false, message = if (e.isOffline) OFFLINE_UNAVAILABLE else e.message)
        }
    }

    /** Vorgemerkte Änderungen senden (vor dem Laden). */
    suspend fun flush(): PlanningOutbox.FlushResult = dispatch.flush()

    /** Besetzung setzen: online sofort, ohne Verbindung vormerken. */
    suspend fun perform(day: String, changes: List<PlanChange.StaffAssignment>, text: String): PlanOutcome =
        if (changes.isEmpty()) PlanOutcome.Failed("Nichts zu ändern.") else dispatch.perform(PlanChange.Staff(day, changes, text))

    /** Besetzung übernehmen; nur online. */
    suspend fun copy(request: StaffingCopy.Request): PlanOutcome = try {
        PlanOutcome.Applied(api.copyStaffing(request).message)
    } catch (e: ApiException) {
        PlanOutcome.Failed(if (e.isOffline) StaffingCopy.ONLINE_ONLY else e.message ?: "Übernehmen nicht möglich.")
    }

    companion object {
        const val OFFLINE_UNAVAILABLE = "Ohne Verbindung ist die Tagesbesetzung für diesen Tag nicht verfügbar. Öffnen Sie den Tag einmal mit " +
            "Verbindung, dann bleibt er auf dem Gerät."
    }
}

/**
 * „Mitarbeiter einplanen“ aus der Bauakte (wie StaffingQuickPlan.swift): je Tag den vorhandenen Einsatz der Baustelle um die
 * gewählten Personen ergänzen ([PlanChange.Staff]), sonst einen Einsatz ohne Kolonne mit dieser Besetzung anlegen
 * ([PlanChange.StaffNew]). Dieselben Endpunkte wie die Tagesbesetzung; ohne Verbindung vorgemerkt.
 */
object StaffingQuickPlan {
    /** Vorhandener Einsatz der Baustelle am Tag (der erste in der Reihenfolge des Tages). */
    fun existingJob(bauakteId: String, day: StaffingDay?): StaffingDay.Job? =
        day?.jobs?.filter { it.bauakteId.equals(bauakteId, ignoreCase = true) }?.minByOrNull { it.order }

    /**
     * Änderung für einen Tag; `null`, wenn niemand gewählt ist oder alle dort schon eingeteilt sind. Mit [allowsEmpty] entsteht
     * auch ohne Personen ein Einsatz (Besetzung folgt später).
     */
    fun change(
        bauakteId: String, title: String, day: String, staffing: StaffingDay?, people: List<StaffingDay.Person>, activity: String,
        startTime: String?, endTime: String?, crewId: String? = null, allowsEmpty: Boolean = false, newId: String = Ids.v7(),
    ): PlanChange? {
        if (people.isEmpty() && !allowsEmpty) return null
        val job = existingJob(bauakteId, staffing)
        if (job != null) {
            val added = people.filter { !job.contains(it.id) }
            if (added.isEmpty()) return null
            return PlanChange.Staff(day, listOf(PlanChange.StaffAssignment(job.assignmentId, job.people.map { it.id } + added.map { it.id })),
                "${peopleText(added)} bei $title einteilen (${PlanChange.dayText(day)})")
        }
        return PlanChange.StaffNew(newId, bauakteId, title, day, activity.trim().ifEmpty { PlanChoices.activities.first() }, startTime, endTime,
            people.map { it.id }.distinct(),
            if (people.isEmpty()) "$title einplanen (${PlanChange.dayText(day)})" else "${peopleText(people)} bei $title einplanen (${PlanChange.dayText(day)})", crewId)
    }

    /** Personen zur Auswahl: frei zuerst, dann eingeteilt, dann abwesend; je Gruppe nach Namen. */
    fun candidates(day: StaffingDay): List<StaffingDay.Person> =
        DailyStaffing.people(day).sortedBy { DailyStaffing.status(it.id, day).kind.ordinal }

    /**
     * Hinweise zu den gewählten Personen: abwesend, Termin, schon bei einer anderen Baustelle oder auf einem internen Bereich
     * (z. B. VERW). Ziel ist eine Baustelle ([bauakteId]) oder ein interner Bereich ([areaId]).
     */
    fun hints(people: List<StaffingDay.Person>, bauakteId: String?, day: StaffingDay, areaId: String? = null): List<String> = people.flatMap { person ->
        val list = mutableListOf<String>()
        day.absent.firstOrNull { it.id == person.id }?.let { list += DailyStaffing.absenceConflict(person.name, it).text }
        day.jobs.filter { !it.bauakteId.equals(bauakteId, ignoreCase = true) && it.contains(person.id) }
            .forEach { list += DailyStaffing.doubleText(person.name, it) }
        day.internalSlots.filter { !it.areaId.equals(areaId, ignoreCase = true) && it.contains(person.id) }
            .forEach { list += InternalPlanning.text(person.name, it) }
        list
    }

    /** „Max Huber“, „Max Huber und Anna Koller“, „3 Personen“. */
    fun peopleText(people: List<StaffingDay.Person>): String = when (people.size) {
        0 -> "Niemand"
        1 -> PersonName.short(people[0].name)
        2 -> PersonName.short(people.map { it.name }).joinToString(" und ")
        else -> "${people.size} Personen"
    }

    /** „2 Personen eingeplant“, „Einsatz ohne Besetzung angelegt“. */
    fun confirmation(people: Int): String = when (people) {
        0 -> "Einsatz ohne Besetzung angelegt"
        1 -> "1 Person eingeplant"
        else -> "$people Personen eingeplant"
    }
}

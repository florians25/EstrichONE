package de.estrichone.core

import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import okhttp3.OkHttpClient
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.io.IOException
import java.time.LocalDate

@DisplayName("Tagesbesetzung planen: Status, Konflikte, Gruppierung, Änderungen, Übernehmen, Vormerken")
class DailyStaffingTests {
    private val huber = "c1"
    private val kaya = "c2"
    private val efh = "a1"
    private val halle = "a2"
    private val praxis = "a3"
    private val single = "a4"
    private val max = "u1"
    private val lukas = "u2"
    private val tobias = "u3"
    private val jonas = "u4"
    private val anna = "u5"
    private val emre = "u6"

    private fun person(id: String, name: String) = """{"id":"$id","name":"$name"}"""

    private fun item(id: String, order: Int, start: String?, title: String, crew: String?, crewName: String?, people: List<String>,
                     warnings: List<String> = emptyList(), conflicts: String = "[]") = """
        {"assignmentId":"$id","day":"2026-12-09","order":$order,"startTime":${start?.let { "\"$it\"" } ?: "null"},"endTime":null,"kind":"screed",
         "activity":"Estrich einbringen","bauakteId":"b$id","number":"2026-00$order","title":"$title","address":"Ahornweg 3, 84028 Landshut",
         "people":[${people.joinToString(",")}],"resources":[],"crewId":${crew?.let { "\"$it\"" } ?: "null"},
         "crewName":${crewName?.let { "\"$it\"" } ?: "null"},"crewColor":null,"warnings":[${warnings.joinToString(",") { "\"$it\"" }}],
         "conflicts":$conflicts,"change":null,"isMine":false,"version":1}
    """.trimIndent()

    /**
     * Kolonne Huber mit zwei Einsätzen (Tour), Kolonne Kaya mit einem, ein Einsatz ohne Kolonne. Lukas ist bei Huber und zusätzlich
     * bei Kaya (doppelt), Tobias im Urlaub, Anna hat einen Termin, Jonas und Emre sind frei.
     */
    private val json: String
        get() {
            val doubleText = "Lukas Brandl ist an diesem Tag mehrfach eingeplant."
            val items = listOf(
                item(efh, 1, "07:00:00", "EFH Schneider", huber, "Kolonne Huber", listOf(person(max, "Max Huber"), person(lukas, "Lukas Brandl")),
                    listOf(doubleText, "Pumpe doppelt belegt."),
                    """[{"userId":"$lukas","kind":"double","text":"$doubleText","otherAssignmentId":"$halle"}]"""),
                item(halle, 2, "08:30:00", "Halle Gewerbering", kaya, "Kolonne Kaya", listOf(person(lukas, "Lukas Brandl")), listOf(doubleText),
                    """[{"userId":"$lukas","kind":"double","text":"$doubleText","otherAssignmentId":"$efh"}]"""),
                item(praxis, 3, "14:00:00", "Praxis Dr. Maier", huber, "Kolonne Huber", listOf(person(max, "Max Huber"))),
                item(single, 4, null, "Anbau Weber", null, null, emptyList(), listOf("Noch niemand eingeteilt.")),
            )
            return """
                {"day":"2026-12-09","holiday":null,"released":true,"myAbsence":null,"mine":[],"upcoming":[],"canPlan":true,
                 "overview":{"assignments":[${items.joinToString(",")}],"unstaffed":1,"withConflicts":2,
                   "absent":[{"id":"$tobias","name":"Tobias Lang","absenceNote":"Urlaub"},{"id":"$anna","name":"Anna Koller","absenceNote":"Termin: Arbeitsmedizin"}],
                   "free":[${person(jonas, "Jonas Wirth")},${person(emre, "Emre Kaya")}]}}
            """.trimIndent()
        }

    private fun day(): StaffingDay = EstrichOneApi.json.decodeFromString(TodayPlanWire.serializer(), json).staffingDay()!!

    @Test
    fun `Antwort von planning today, Konflikte, Hinweise ohne Personenkonflikte, ohne Recht keine Übersicht`() {
        val day = day()
        assertEquals("2026-12-09", day.day)
        assertEquals(4, day.jobs.size)
        val first = day.job(efh)!!
        assertEquals(listOf("Max Huber", "Lukas Brandl"), first.people.map { it.name })
        assertEquals("ab 07:00", first.timeText)
        assertEquals(listOf("Pumpe doppelt belegt."), first.notes)
        assertTrue(first.conflictsOf(lukas).single().isDouble)
        assertTrue(day.job(single)!!.notes.isEmpty())
        assertEquals("ganztägig", day.job(single)!!.timeText)
        assertEquals("Kolonne Huber, EFH Schneider", first.label)
        assertEquals("Anbau Weber", day.job(single)!!.label)
        assertEquals(listOf("Jonas Wirth", "Emre Kaya"), day.free.map { it.name })
        assertEquals(2, day.absent.size)
        assertNull(EstrichOneApi.json.decodeFromString(TodayPlanWire.serializer(), """{"day":"2026-12-09","mine":[],"overview":null}""").staffingDay())
        // Unbekannte Konfliktart bleibt lesbar.
        val odd = EstrichOneApi.json.decodeFromString(StaffingConflict.serializer(), """{"userId":null,"kind":"vehicle","text":"Gerät belegt."}""")
        assertEquals("Gerät belegt.", odd.text)
        assertFalse(odd.isDouble)
        // Zwischenspeicher: derselbe Stand nach dem Speichern.
        assertEquals(day, EstrichOneApi.json.decodeFromString(StaffingDay.serializer(), EstrichOneApi.json.encodeToString(StaffingDay.serializer(), day)))
    }

    @Test
    fun `Gruppierung nach Kolonne, Einsätze in Tagesreihenfolge, ohne Kolonne zuletzt, alle Personen des Tages`() {
        val day = day()
        val groups = DailyStaffing.groups(day)
        assertEquals(listOf("Kolonne Huber", "Kolonne Kaya", "Ohne Kolonne"), groups.map { it.name })
        assertEquals(listOf("EFH Schneider", "Praxis Dr. Maier"), groups[0].jobs.map { it.title })
        assertEquals(listOf("Max Huber", "Lukas Brandl"), groups[0].people.map { it.name })
        assertEquals("2 Personen", groups[0].peopleText)
        assertEquals("1 Person", groups[1].peopleText)
        assertNull(groups[2].crewId)
        assertEquals("ohne-kolonne", groups[2].id)
        // Disposition: nach Beginn, ohne Uhrzeit zuletzt.
        assertEquals(listOf("EFH Schneider", "Halle Gewerbering", "Praxis Dr. Maier", "Anbau Weber"), DailyStaffing.schedule(day()).map { it.title })
        assertEquals(listOf("Anna Koller", "Emre Kaya", "Jonas Wirth", "Lukas Brandl", "Max Huber", "Tobias Lang"), DailyStaffing.people(day).map { it.name })
        assertEquals("4 Einsätze, 1 ohne Besetzung, 2 mit Konflikten, 2 ohne Einsatz", DailyStaffing.summary(day))
        assertEquals("Nichts eingeplant", DailyStaffing.summary(StaffingDay("2026-12-10")))
    }

    @Test
    fun `Status frei, eingeteilt mit Baustellen, abwesend, Termin`() {
        val day = day()
        assertEquals(DailyStaffing.Kind.Free, DailyStaffing.status(jonas, day).kind)
        assertEquals("Frei", DailyStaffing.status(jonas, day).text)
        val status = DailyStaffing.status(lukas, day)
        assertEquals(DailyStaffing.Kind.Assigned, status.kind)
        assertEquals("Eingeteilt: EFH Schneider, Halle Gewerbering", status.text)
        assertEquals(DailyStaffing.Kind.Absent, DailyStaffing.status(tobias, day).kind)
        assertEquals("Abwesend: Urlaub", DailyStaffing.status(tobias, day).text)
        assertEquals("Termin: Arbeitsmedizin", DailyStaffing.status(anna, day).text)
        // Abwesend und trotzdem eingeteilt: beides.
        val absentAssigned = DailyStaffing.applying(DailyStaffing.adding(tobias, praxis, day), day)
        assertEquals("Abwesend: Urlaub, Eingeteilt: Praxis Dr. Maier", DailyStaffing.status(tobias, absentAssigned).text)
    }

    @Test
    fun `Konflikthinweise vor dem Einteilen, doppelt nicht in der Tour derselben Kolonne, abwesend, Termin`() {
        val day = day()
        // Lukas zur Praxis (Kolonne Huber): EFH ist dieselbe Kolonne (Tour), Halle ist eine andere Kolonne.
        val hints = DailyStaffing.hints(StaffingDay.Person(lukas, "Lukas Brandl"), praxis, day)
        assertEquals(listOf(StaffingConflict.KIND_DOUBLE), hints.map { it.kind })
        assertEquals("Lukas Brandl ist bereits eingeteilt: Halle Gewerbering (Kolonne Kaya).", hints.single().text)
        assertEquals(halle, hints.single().otherAssignmentId)
        assertEquals(listOf("Halle Gewerbering"), DailyStaffing.otherJobs(StaffingDay.Person(lukas, "Lukas Brandl"), praxis, day).map { it.title })
        // Max zur Halle: beide Einsätze der Kolonne Huber zählen.
        assertEquals(2, DailyStaffing.hints(StaffingDay.Person(max, "Max Huber"), halle, day).size)
        val absent = DailyStaffing.hints(StaffingDay.Person(tobias, "Tobias Lang"), praxis, day).single()
        assertEquals(StaffingConflict.KIND_ABSENCE, absent.kind)
        assertEquals("Tobias Lang ist an diesem Tag abwesend (Urlaub).", absent.text)
        val appointment = DailyStaffing.hints(StaffingDay.Person(anna, "Anna Koller"), praxis, day).single()
        assertEquals(StaffingConflict.KIND_APPOINTMENT, appointment.kind)
        assertEquals("Anna Koller hat an diesem Tag den Termin „Arbeitsmedizin“.", appointment.text)
        assertTrue(DailyStaffing.hints(StaffingDay.Person(jonas, "Jonas Wirth"), praxis, day).isEmpty())
        val sick = DailyStaffing.absenceConflict("Ben Beispiel", StaffingDay.Absent("u9", "Ben Beispiel", "abwesend"))
        assertEquals("Ben Beispiel ist an diesem Tag abwesend.", sick.text)
    }

    @Test
    fun `Auswahl ohne Eingeteilte, frei vor eingeteilt vor abwesend, Suche ohne Groß-Klein und Akzente`() {
        val day = day()
        assertEquals(listOf("Emre Kaya", "Jonas Wirth", "Lukas Brandl", "Anna Koller", "Tobias Lang"), DailyStaffing.candidates(praxis, day).map { it.name })
        assertEquals(listOf("Jonas Wirth"), DailyStaffing.candidates(praxis, day, "  wIrTh ").map { it.name })
        assertTrue(DailyStaffing.candidates(praxis, day, "Huber").isEmpty())
        val accents = day.copy(free = day.free + StaffingDay.Person("u7", "Jürgen Müller"))
        assertEquals(listOf("Jürgen Müller"), DailyStaffing.candidates(praxis, accents, "mull").map { it.name })
        assertEquals(listOf("Jürgen Müller"), DailyStaffing.candidates(praxis, accents, "MÜL").map { it.name })
    }

    @Test
    fun `Einteilen, herausnehmen, umsetzen mit vollständiger Besetzung, sofort sichtbar mit neuem Stand`() {
        val day = day()
        val add = DailyStaffing.adding(jonas, single, day)
        assertEquals(listOf(PlanChange.StaffAssignment(single, listOf(jonas))), add)
        assertTrue(DailyStaffing.adding(max, efh, day).isEmpty())
        val added = DailyStaffing.applying(add, day)
        assertEquals(listOf("Jonas Wirth"), added.job(single)!!.people.map { it.name })
        assertEquals(listOf("Emre Kaya"), added.free.map { it.name })

        // Lukas aus der Halle nehmen: Doppelbelegung verschwindet in beiden Einsätzen.
        val remove = DailyStaffing.removing(lukas, halle, day)
        assertEquals(listOf(PlanChange.StaffAssignment(halle, emptyList())), remove)
        assertTrue(DailyStaffing.removing(jonas, halle, day).isEmpty())
        val removed = DailyStaffing.applying(remove, day)
        assertTrue(removed.job(efh)!!.conflicts.isEmpty())
        assertTrue(removed.job(halle)!!.isUnstaffed)
        assertEquals(listOf("Emre Kaya", "Jonas Wirth"), removed.free.map { it.name })

        // Max von der Praxis zur Halle umsetzen: Konflikt mit dem EFH (andere Kolonne), Text lokal erzeugt.
        val move = DailyStaffing.moving(max, praxis, halle, day)
        assertEquals(listOf(PlanChange.StaffAssignment(praxis, emptyList()), PlanChange.StaffAssignment(halle, listOf(lukas, max))), move)
        val moved = DailyStaffing.applying(move, day)
        assertTrue(moved.job(praxis)!!.isUnstaffed)
        assertEquals(listOf("Max Huber ist bereits eingeteilt: EFH Schneider (Kolonne Huber)."), moved.job(halle)!!.conflictsOf(max).map { it.text })
        // Server-Text bleibt, solange der Konflikt besteht.
        assertEquals("Lukas Brandl ist an diesem Tag mehrfach eingeplant.", moved.job(halle)!!.conflictsOf(lukas).first().text)

        // Ohne Herkunft: aus allen anderen Einsätzen des Tages nehmen.
        val all = DailyStaffing.moving(lukas, null, single, day)
        assertEquals(setOf(efh, halle, single), all.map { it.id }.toSet())
        val solo = DailyStaffing.applying(all, day)
        assertEquals(listOf("Anbau Weber"), DailyStaffing.status(lukas, solo).jobs.map { it.title })
        assertTrue(DailyStaffing.moving(lukas, halle, halle, day).isEmpty())
        assertTrue(DailyStaffing.moving(lukas, halle, "fehlt", day).isEmpty())

        // Abwesend eingeteilt: Konflikt „abwesend“, nicht mehr „ohne Einsatz“.
        val absent = DailyStaffing.applying(DailyStaffing.adding(tobias, praxis, day), day)
        assertEquals(listOf(StaffingConflict.KIND_ABSENCE), absent.job(praxis)!!.conflictsOf(tobias).map { it.kind })
        assertFalse(absent.free.any { it.id == tobias })
    }

    @Test
    fun `Mehrfachauswahl, Eingeteilte behalten den Platz, Neue auf Wunsch aus anderen Kolonnen herausnehmen`() {
        val day = day()
        // Unverändert (auch in anderer Reihenfolge): nichts zu senden.
        assertTrue(DailyStaffing.setting(listOf(lukas, max), efh, day, movingOthers = true).isEmpty())
        // Max bleibt vorn, Lukas fällt weg, Jonas kommt dazu; Jonas ist frei, also nur dieser Einsatz.
        assertEquals(listOf(PlanChange.StaffAssignment(efh, listOf(max, jonas))),
            DailyStaffing.setting(listOf(jonas, max, jonas), efh, day, movingOthers = true))
        // Lukas zum Einsatz ohne Kolonne: aus beiden bisherigen Einsätzen herausnehmen, der gewählte Einsatz steht zuletzt.
        assertEquals(listOf(PlanChange.StaffAssignment(efh, listOf(max)), PlanChange.StaffAssignment(halle, emptyList()),
            PlanChange.StaffAssignment(single, listOf(lukas))), DailyStaffing.setting(listOf(lukas), single, day, movingOthers = true))
        assertEquals(listOf(single), DailyStaffing.setting(listOf(lukas), single, day, movingOthers = false).map { it.id })
        // Tour derselben Kolonne: Lukas zur Praxis nimmt ihn nur aus der Halle, nicht aus dem EFH.
        assertEquals(listOf(halle, praxis), DailyStaffing.setting(listOf(max, lukas), praxis, day, movingOthers = true).map { it.id })
        assertEquals(listOf(halle), DailyStaffing.elsewhere(listOf(max, lukas), praxis, day).map { it.otherAssignmentId })
        assertTrue(DailyStaffing.elsewhere(listOf(jonas), praxis, day).isEmpty())
        // Alle herausnehmen; unbekannter Einsatz.
        assertEquals(listOf(PlanChange.StaffAssignment(efh, emptyList())), DailyStaffing.setting(emptyList(), efh, day, movingOthers = true))
        assertTrue(DailyStaffing.setting(listOf(max), "fehlt", day, movingOthers = true).isEmpty())
        // Kurze Namen des Tages; gleiche Kurzformen stehen ausgeschrieben.
        assertEquals("J.\u00A0Wirth", DailyStaffing.shortNames(day)[jonas])
        val twins = StaffingDay("2026-12-09", free = listOf(StaffingDay.Person(max, "Max Muster"), StaffingDay.Person(lukas, "Moritz Muster")))
        assertEquals("Max Muster", DailyStaffing.shortNames(twins)[max])
    }

    @Test
    fun `Einsatz für eine Kolonne, auch ohne Personen, früher Vorgemerktes ohne Kolonne bleibt lesbar`() {
        val change = StaffingQuickPlan.change("b9", "Anbau Weber", "2026-12-10", null, emptyList(), "", null, null, crewId = huber, allowsEmpty = true)
        assertNotNull(change)
        assertTrue(change!!.summary.startsWith("Anbau Weber einplanen"))
        val assignment = change.batchOperations!!.single()["assignment"] as JsonObject
        assertEquals(JsonPrimitive(huber), assignment["crewId"])
        assertEquals(JsonArray(emptyList()), assignment["staffUserIds"])
        // Ohne Personen nur auf Wunsch; besteht der Einsatz schon, ist nichts zu tun.
        assertNull(StaffingQuickPlan.change("b9", "Anbau Weber", "2026-12-10", null, emptyList(), "", null, null))
        val day = day()
        assertNull(StaffingQuickPlan.change("b$efh", "EFH", day.day, day, emptyList(), "", null, null, allowsEmpty = true))
        assertEquals("Einsatz ohne Besetzung angelegt", StaffingQuickPlan.confirmation(0))
        // Ältere Warteschlange: ohne Feld crewId.
        val old = """{"type":"staffNew","id":"n1","bauakteId":"b9","title":"Anbau Weber","day":"2026-12-10","activity":"Estrich","userIds":[],"text":"alt"}"""
        val decoded = EstrichOneApi.json.decodeFromString(PlanChange.serializer(), old) as PlanChange.StaffNew
        assertEquals("alt", decoded.text)
        assertNull(decoded.crewId)
    }

    @Test
    fun `Vorgemerkte Änderungen erscheinen im Stand des Tages, andere Tage bleiben unberührt, Batch wie im Web`() {
        val day = day()
        val change = PlanChange.Staff("2026-12-09", DailyStaffing.adding(emre, single, day), "Emre Kaya bei Anbau Weber einteilen")
        val other = PlanChange.Staff("2026-12-10", listOf(PlanChange.StaffAssignment(single, emptyList())), "Anderer Tag")
        val shown = DailyStaffing.applyingPending(listOf(change, other, PlanChange.Remove(single, "x")), day)
        assertEquals(listOf("Emre Kaya"), shown.job(single)!!.people.map { it.name })
        assertEquals("Emre Kaya bei Anbau Weber einteilen", change.summary)
        assertEquals("2026-12-09", change.targetDay)
        assertEquals("Besetzung geändert", change.doneText)
        // Für die Warteschlange serialisierbar.
        val encoded = EstrichOneApi.json.encodeToString(PlanChange.serializer(), change)
        assertEquals(change, EstrichOneApi.json.decodeFromString(PlanChange.serializer(), encoded))
        // `move` nur mit `staffUserIds`, ohne Tag, Kolonne oder Uhrzeit.
        val ops = DailyStaffing.moving(max, praxis, halle, day).let { PlanChange.Staff(day.day, it, "x").batchOperations!! }
        assertEquals(2, ops.size)
        assertEquals(setOf("op", "id", "staffUserIds"), ops[1].keys)
        assertEquals(JsonPrimitive("move"), ops[1]["op"])
        assertEquals(JsonArray(listOf(JsonPrimitive(lukas), JsonPrimitive(max))), ops[1]["staffUserIds"])
        assertEquals(JsonArray(emptyList()), ops[0]["staffUserIds"])
    }

    @Test
    fun `Besetzung übernehmen vom vorherigen Arbeitstag über das Wochenende, Vorwoche ab Montag, Texte wie im Web`() {
        // Montag, 7.12.2026: Quelle ist Freitag, 4.12.
        val monday = StaffingCopy.request(StaffingCopy.Scope.PreviousWorkday, LocalDate.parse("2026-12-07"), overwrite = false)
        assertEquals(StaffingCopy.Request("2026-12-04", "2026-12-07", 1, false), monday)
        val wednesday = StaffingCopy.request(StaffingCopy.Scope.PreviousWorkday, LocalDate.parse("2026-12-09"), overwrite = true)
        assertEquals("2026-12-08", wednesday.sourceFrom)
        assertTrue(wednesday.overwrite)
        // Woche des Mittwochs 9.12.: Montag 7.12., Quelle Montag 30.11., sieben Tage.
        val week = StaffingCopy.request(StaffingCopy.Scope.PreviousWeek, LocalDate.parse("2026-12-09"), overwrite = false)
        assertEquals(StaffingCopy.Request("2026-11-30", "2026-12-07", 7, false), week)
        // Sonntag gehört zur Woche ab dem Montag davor.
        assertEquals("2026-12-07", StaffingCopy.request(StaffingCopy.Scope.PreviousWeek, LocalDate.parse("2026-12-13"), false).targetFrom)
        assertEquals("Tagesbesetzung vom Freitag, 4.12. auf Montag, 7.12. übernehmen?", StaffingCopy.question(monday))
        assertEquals("Tagesbesetzung der Woche ab Mo. 30.11. auf die Woche ab Mo. 7.12. übernehmen?", StaffingCopy.question(week))
        assertEquals("Vom vorherigen Arbeitstag", StaffingCopy.title(StaffingCopy.Scope.PreviousWorkday))
        assertEquals("Nichts übernommen, 2 bereits besetzt.", StaffingCopyResult(0, 0, 2).message)
        assertEquals("Nichts übernommen.", StaffingCopyResult(0, 0, 0).message)
        assertEquals("1 Einsatz und 2 Kolonnentage besetzt, 1 unverändert.", StaffingCopyResult(1, 2, 1).message)
        assertEquals("3 Einsätze und 1 Kolonnentag besetzt.", StaffingCopyResult(3, 1, 0).message)
        assertEquals("Heute", DailyStaffing.dayCaption(LocalDate.parse("2026-12-09"), LocalDate.parse("2026-12-09")))
        assertEquals("Gestern", DailyStaffing.dayCaption(LocalDate.parse("2026-12-08"), LocalDate.parse("2026-12-09")))
        assertEquals("Wochenende", DailyStaffing.dayCaption(LocalDate.parse("2026-12-12"), LocalDate.parse("2026-12-09")))
        assertEquals("Kalenderwoche 51", DailyStaffing.dayCaption(LocalDate.parse("2026-12-16"), LocalDate.parse("2026-12-09")))
    }

    @Test
    fun `Demoserver wie der Server, laden, einteilen, umsetzen, übernehmen, ohne Verbindung vorgemerkt`() = runBlocking {
        val server = DemoServer()
        var offline = false
        val http = OkHttpClient.Builder().addInterceptor { chain -> if (offline) throw IOException("offline") else server.intercept(chain) }.build()
        val api = EstrichOneApi("https://demo.invalid", MemorySessionStore(), SoftwareDeviceKeys(), http)
        api.signIn("m.huber", "demo", "Test")
        val storage = MemoryStorage()
        val desk = StaffingDesk(api, storage)
        val today = LocalDate.now(Dates.zone).toString()

        val loaded = desk.load(today)
        assertTrue(loaded.isCurrent)
        val day = loaded.day!!
        assertEquals(listOf("Kolonne Brandl", "Kolonne Huber", "Kolonne Kaya", "Ohne Kolonne"), DailyStaffing.groups(day).map { it.name })
        val unstaffed = day.jobs.single { it.crewId == null }
        assertTrue(unstaffed.isUnstaffed)
        // Tobias Lang ist im Urlaub, aber in der Stammbesetzung von Kolonne Brandl.
        val brandl = day.jobs.single { it.crewName == "Kolonne Brandl" }
        assertEquals(StaffingConflict.KIND_ABSENCE, brandl.conflicts.single().kind)
        assertEquals(listOf("Felix Gruber", "Stefan Moser"), day.free.map { it.name })

        val felix = day.free.first()
        val outcome = desk.perform(today, DailyStaffing.adding(felix.id, unstaffed.assignmentId, day), "Felix Gruber einteilen")
        assertTrue(outcome is PlanOutcome.Applied)
        val after = desk.load(today).day!!
        assertEquals(listOf("Felix Gruber"), after.job(unstaffed.assignmentId)!!.people.map { it.name })
        assertEquals(listOf("Stefan Moser"), after.free.map { it.name })
        // Der Tagesplan der Disposition zeigt dieselbe Besetzung.
        assertEquals(listOf("Felix Gruber"), desk.dispatch.load(today).plan!!.withoutCrew.single().people.map { it.name })

        // Umsetzen in eine andere Kolonne: Doppelbelegung meldet der Server, die Einteilung bleibt.
        val kaya = after.jobs.single { it.crewName == "Kolonne Kaya" }
        val moved = desk.perform(today, DailyStaffing.adding(felix.id, kaya.assignmentId, after), "Felix Gruber zusätzlich") as PlanOutcome.Applied
        assertTrue(moved.warnings.any { it.contains("mehrfach") }, moved.warnings.toString())

        // Übernehmen auf morgen (online): der Server meldet das Ergebnis.
        val copy = desk.copy(StaffingCopy.request(StaffingCopy.Scope.PreviousWorkday, LocalDate.now(Dates.zone).plusDays(1), overwrite = true))
        assertTrue(copy is PlanOutcome.Applied, copy.toString())

        // Ohne Verbindung: letzter Stand mit vorgemerkter Änderung, Übernehmen nur online.
        offline = true
        val current = desk.load(today)
        assertFalse(current.isCurrent)
        assertNotNull(current.loadedAt)
        val stefan = current.day!!.free.single()
        assertEquals(PlanOutcome.Queued, desk.perform(today, DailyStaffing.moving(stefan.id, null, unstaffed.assignmentId, current.day!!), "Stefan Moser einteilen"))
        val shown = desk.load(today).day!!
        assertEquals(listOf("Felix Gruber", "Stefan Moser"), shown.job(unstaffed.assignmentId)!!.people.map { it.name })
        assertTrue(shown.free.isEmpty())
        assertEquals(StaffingCopy.ONLINE_ONLY, (desk.copy(StaffingCopy.request(StaffingCopy.Scope.PreviousWeek, LocalDate.now(Dates.zone), false)) as PlanOutcome.Failed).message)
        assertEquals(StaffingDesk.OFFLINE_UNAVAILABLE, desk.load(LocalDate.now(Dates.zone).plusDays(40).toString()).message)

        offline = false
        assertEquals(1, desk.flush().sent)
        assertEquals(listOf("Felix Gruber", "Stefan Moser"), desk.load(today).day!!.job(unstaffed.assignmentId)!!.people.map { it.name })
        assertTrue(desk.outbox.entries().isEmpty())
        Unit
    }

    @Test
    fun `Übernehmen im Demoserver, nur leere oder alle ersetzen`() = runBlocking {
        val api = EstrichOneApi("https://demo.invalid", MemorySessionStore(), SoftwareDeviceKeys(), DemoServer().client())
        api.signIn("m.huber", "demo", "Test")
        val desk = StaffingDesk(api, MemoryStorage())
        val today = LocalDate.now(Dates.zone)
        val tomorrow = today.plusDays(1).toString()
        val before = desk.load(tomorrow).day!!
        val huber = before.jobs.filter { it.crewName == "Kolonne Huber" }
        // Huber morgen leeren, dann nur leere von heute übernehmen.
        val cleared = huber.map { PlanChange.StaffAssignment(it.assignmentId, emptyList()) }
        assertTrue(desk.perform(tomorrow, cleared, "leeren") is PlanOutcome.Applied)
        val request = StaffingCopy.Request(today.toString(), tomorrow, 1, overwrite = false)
        val result = api.copyStaffing(request)
        assertEquals(huber.size, result.assignments)
        assertTrue(result.skipped > 0)
        assertEquals(huber.map { it.people.map { p -> p.name } }, desk.load(tomorrow).day!!.jobs.filter { it.crewName == "Kolonne Huber" }.map { it.people.map { p -> p.name } })
        assertEquals(0, api.copyStaffing(request).assignments)
        assertTrue(api.copyStaffing(request.copy(overwrite = true)).assignments > 0)
        Unit
    }

    @Test
    fun `Mitarbeiter einplanen, vorhandenen Einsatz ergänzen, sonst neuer Einsatz ohne Kolonne mit Besetzung`() {
        val day = day()
        val jonasP = StaffingDay.Person(jonas, "Jonas Wirth")
        val maxP = StaffingDay.Person(max, "Max Huber")
        val staff = StaffingQuickPlan.change("b$efh", "EFH Schneider", day.day, day, listOf(jonasP, maxP), "Estrich einbringen", "07:00:00", null)
        assertTrue(staff is PlanChange.Staff)
        staff as PlanChange.Staff
        assertEquals(listOf(max, lukas, jonas), staff.assignments.single().userIds)
        assertTrue(staff.text.startsWith("J.\u00A0Wirth bei EFH Schneider einteilen"))
        assertNull(StaffingQuickPlan.change("b$efh", "EFH Schneider", day.day, day, listOf(maxP), "", null, null))
        val created = StaffingQuickPlan.change("neu", "Anbau Weber", "2026-12-10", null, listOf(jonasP, StaffingDay.Person(emre, "Emre Kaya")), " ",
            "07:30:00", null, newId = "n1")
        assertTrue(created is PlanChange.StaffNew)
        val op = created!!.batchOperations!!.single()
        assertEquals(JsonPrimitive("upsert"), op["op"])
        val assignment = op["assignment"] as JsonObject
        assertEquals(JsonArray(listOf(JsonPrimitive(jonas), JsonPrimitive(emre))), assignment["staffUserIds"])
        assertEquals(JsonPrimitive("Estrich einbringen"), assignment["activity"])
        assertEquals(kotlinx.serialization.json.JsonNull, assignment["crewId"])
        assertEquals("2026-12-10", created.targetDay)
        // Vormerken: dieselbe Änderung nach dem Speichern.
        assertEquals(created, EstrichOneApi.json.decodeFromString(PlanChange.serializer(), EstrichOneApi.json.encodeToString(PlanChange.serializer(), created)))
        val hints = StaffingQuickPlan.hints(listOf(StaffingDay.Person(tobias, "Tobias Lang"), StaffingDay.Person(lukas, "Lukas Brandl")), "b$single", day)
        assertEquals(3, hints.size)
        assertEquals(setOf(jonas, emre), StaffingQuickPlan.candidates(day).take(2).map { it.id }.toSet())
        assertEquals("2 Personen eingeplant", StaffingQuickPlan.confirmation(2))
    }
}

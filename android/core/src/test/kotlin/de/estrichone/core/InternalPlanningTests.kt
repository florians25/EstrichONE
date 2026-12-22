package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

@DisplayName("Interne Bereiche (VERW): Tagesbesetzung, Hinweise, Meine Woche, Demoserver")
class InternalPlanningTests {
    private val vera = "01a20000-0000-7000-8000-0000000000a1"
    private val verw = "01a20000-0000-7000-8000-000000000001"
    private val slot = """
        {"id":"01a20000-0000-7000-8000-0000000000b1","areaId":"$verw","areaCode":"VERW","areaName":"Verwaltung","areaColor":"#5C6BC0",
         "day":"2026-12-09","startTime":null,"endTime":null,"people":[{"id":"$vera","name":"Vera Verwaltung"}],"notes":null,"warnings":[],
         "conflicts":[],"version":1}
    """.trimIndent()

    @Test
    fun `Person auf VERW gilt als eingeteilt, bleibt in der Liste und gibt einen Hinweis bei einer Baustelle`() {
        val wire = """{"day":"2026-12-09","overview":{"assignments":[],"absent":[],"free":[],"internal":[$slot]}}"""
        val day = EstrichOneApi.json.decodeFromString(TodayPlanWire.serializer(), wire).staffingDay()!!
        assertEquals(1, day.internalSlots.size)
        assertEquals("ganztags", day.internalSlots[0].timeText)
        assertEquals("VERW Verwaltung", day.internalSlots[0].label)
        assertEquals(listOf("Vera Verwaltung"), DailyStaffing.people(day).map { it.name })
        val status = DailyStaffing.status(vera, day)
        assertEquals(DailyStaffing.Kind.Assigned, status.kind)
        assertEquals("Eingeteilt: VERW", status.text)
        val person = StaffingDay.Person(vera, "Vera Verwaltung")
        assertEquals(listOf("Vera Verwaltung ist für VERW eingeplant (ganztags)."), StaffingQuickPlan.hints(listOf(person), "a1", day))
        assertTrue(StaffingQuickPlan.hints(listOf(person), null, day, verw).isEmpty())
        // Gespeicherter Stand ohne Feld (ältere App-Version) liest sich weiter.
        val old = EstrichOneApi.json.decodeFromString(StaffingDay.serializer(), """{"day":"2026-12-09","jobs":[],"absent":[],"free":[]}""")
        assertTrue(old.internalSlots.isEmpty())
        assertEquals("V.\u00A0Verwaltung für 3 Tage auf VERW eingeplant", InternalPlanning.confirmation(listOf(person), "VERW", 3))
    }

    @Test
    fun `Meine Woche liest eigene interne Einträge je Tag`() {
        val plan = EstrichOneApi.json.decodeFromString(MyPlanning.serializer(),
            """{"from":"2026-12-09","to":"2026-12-15","assignments":[],"absences":[],"internal":[$slot]}""")
        assertEquals(listOf("VERW"), plan.internalOn("2026-12-09").map { it.areaCode })
        assertTrue(plan.internalOn("2026-12-10").isEmpty())
        val slotWithTime = plan.internalSlots[0].copy(startTime = "08:00:00", endTime = "12:30:00")
        assertEquals("08:00 bis 12:30", slotWithTime.timeText)
    }

    @Test
    fun `Demoserver plant auf VERW und nimmt wieder heraus`() {
        val demo = DemoPlanning()
        val (status, areas) = demo.handle("GET", listOf("planning", "areas"), json())!!
        assertEquals(200, status)
        assertEquals("VERW", ((areas as List<*>).first() as Map<*, *>)["code"])
        val day = java.time.LocalDate.now(Dates.zone).plusDays(3).toString()
        val (planned, result) = demo.handle("POST", listOf("planning", "internal"),
            json("areaId" to verw, "userIds" to listOf(DemoPlanning.id(4002)), "days" to listOf(day)))!!
        assertEquals(200, planned)
        val item = ((result as Map<*, *>)["items"] as List<*>).first() as Map<*, *>
        val people = { (EstrichOneApi.json.decodeFromString(TodayPlanWire.serializer(), demo.today(day).toString()).staffingDay()!!) }
        assertEquals(listOf("Lukas Brandl"), people().internalSlots.flatMap { s -> s.people.map { it.name } })
        assertTrue(people().free.none { it.id == DemoPlanning.id(4002) })
        demo.handle("DELETE", listOf("planning", "internal", item["id"] as String), json())
        assertTrue(people().internalSlots.isEmpty())
    }
}

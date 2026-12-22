package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

@DisplayName("Heute nach der Tagesbesetzung")
class TodayStaffingTests {
    private fun job(day: String, start: String?, title: String) =
        PlannedJob(id = title, day = day, startTime = start, activity = "Estrich", bauakteId = "b-$title", bauakteTitle = title)

    @Test
    fun `Mitarbeitende im Einsatz ohne die angemeldete Person`() {
        val people = listOf(PersonRef("me", "Ich"), PersonRef("u2", "Ben Beispiel"))
        assertEquals("mit B.\u00A0Beispiel", TodayStaffing.colleaguesText(people, "me"))
        assertEquals("mit Ben Beispiel", TodayStaffing.colleaguesText(people, "me", full = true))
        assertEquals("allein eingeteilt", TodayStaffing.colleaguesText(listOf(PersonRef("me", "Ich")), "me"))
    }

    @Test
    fun `Nächste Einsätze nach heute, zeitlich, begrenzt`() {
        val list = listOf(job("2026-12-10", "07:00:00", "C"), job("2026-12-08", "07:00:00", "heute"),
            job("2026-12-09", "10:00:00", "B"), job("2026-12-09", "06:30:00", "A"))
        assertEquals(listOf("A", "B", "C"), TodayStaffing.upcoming(list, "2026-12-08").map { it.bauakteTitle })
        assertEquals(listOf("A"), TodayStaffing.upcoming(list, "2026-12-08", limit = 1).map { it.bauakteTitle })
    }

    @Test
    fun `Tagesübersicht mit Besetzung, unbesetzte erkennbar`() {
        val plan = EstrichOneApi.json.decodeFromString(DayPlan.serializer(), """
            {"day":"2026-12-08","crews":[
             {"id":"c1","name":"Fahrzeugteam 1","stops":[
              {"assignmentId":"a1","order":1,"startTime":"09:00:00","bauakteId":"b1","title":"Halle Nord",
               "people":[{"id":"u2","name":"Ben Beispiel"}],"resources":[{"id":"v1","name":"Sprinter 2","kind":"vehicle"}],
               "warnings":["Ben Beispiel ist am selben Tag doppelt eingeteilt."]}]}],
             "withoutCrew":[{"assignmentId":"a2","order":0,"startTime":"07:00:00","bauakteId":"b2","title":"Wohnhaus Süd",
               "warnings":["Noch niemand eingeteilt."]}]}
            """.trimIndent())
        val rows = TodayStaffing.overview(plan)
        assertEquals(listOf("Wohnhaus Süd", "Halle Nord"), rows.map { it.title })
        assertTrue(rows[0].isUnstaffed && rows[0].warnings.isEmpty())
        assertEquals("Niemand eingeteilt", rows[0].peopleText)
        assertEquals("B.\u00A0Beispiel", rows[1].peopleText)
        assertEquals("Fahrzeugteam 1, Sprinter 2", rows[1].sideText)
        assertEquals("2 Einsätze, 1 ohne Besetzung, 1 mit Hinweis", TodayStaffing.summary(rows))
        assertEquals("Nichts eingeplant", TodayStaffing.summary(emptyList()))
    }
}

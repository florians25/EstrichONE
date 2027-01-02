package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

@DisplayName("Heute: Hinweise")
class TodayHintsTests {
    @Test
    fun `Offene Mängel zuerst, dann Wartendes, dann Aufgaben und Benachrichtigungen`() {
        val hints = TodayHints.make(TodayHintInput(openTasks = 5, openDefects = 2, pendingApprovals = 1, timesheetsWaiting = 3, timesheetsPiecework = true,
            openMaterial = 4, materialSite = "EFH Beispiel", unreadMessages = 7))
        assertEquals(listOf(TodayHint.Kind.Tasks, TodayHint.Kind.Approvals, TodayHint.Kind.Timesheets, TodayHint.Kind.Material, TodayHint.Kind.Messages), hints.map { it.kind })
        assertEquals(TodayHint.Tone.Critical, hints[0].tone)
        assertEquals(listOf("davon 2 offene Mängel", "1 Antrag wartet auf Sie", "Zur Akkordpflege übergeben", "EFH Beispiel: 4 Positionen offen", "7 neue Benachrichtigungen"), hints.map { it.detail })
        assertEquals("5", hints[0].value)

        val calm = TodayHints.make(TodayHintInput(openTasks = 2, pendingApprovals = 2, timesheetsWaiting = 1))
        assertEquals(listOf(TodayHint.Kind.Approvals, TodayHint.Kind.Timesheets, TodayHint.Kind.Tasks), calm.map { it.kind })
        assertEquals("Akkord gepflegt, bitte abschließen", calm[1].detail)
        assertNull(calm[2].detail)
    }

    @Test
    fun `Ohne Aufgabenmodul keine Zeile, nichts geladen ohne Zahl, sonst alles erledigt`() {
        assertTrue(TodayHints.make(TodayHintInput(showsTasks = false)).isEmpty())
        val loading = TodayHints.make(TodayHintInput(tasksLoaded = false)).first()
        assertEquals("", loading.value)
        assertNull(loading.detail)
        assertEquals("Alles erledigt", TodayHints.make(TodayHintInput()).first().detail)
        assertEquals("1 Position offen", TodayHints.make(TodayHintInput(openMaterial = 1)).last().detail)
    }

    @Test
    fun `Wartende Stundenzettel je Rolle`() {
        val items = listOf(TimesheetStatus.Draft, TimesheetStatus.Piecework, TimesheetStatus.Piecework, TimesheetStatus.PieceworkDone, TimesheetStatus.Closed, null)
            .mapIndexed { index, status -> TimesheetListItem("e$index", "Beispiel", null, status?.let { "t$index" }, status, "", 0.0, 0.0, null) }
        assertEquals(2, TodayHints.waitingTimesheets(items, pieceworkOnly = true))
        assertEquals(1, TodayHints.waitingTimesheets(items, pieceworkOnly = false))
    }
}

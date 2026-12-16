package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.LocalDate
import java.time.ZoneId
import java.time.ZonedDateTime

class OnSiteBoardTests {
    private val today = "2026-12-15"

    @Test
    @DisplayName("Schnellaktionen: Route, Anrufen, Tagesbericht; fehlende ausgeblendet; ohne Zeiterfassung; alte Vermerke sind kein Tagesbericht")
    fun steps() {
        val all = OnSiteBoard.steps(OnSiteBoard.Input(today, hasRoute = true, callNames = listOf("Max Muster")))
        assertEquals(listOf(OnSiteBoard.StepKind.Route, OnSiteBoard.StepKind.Call, OnSiteBoard.StepKind.Report), all.map { it.kind })
        assertEquals(listOf("Route starten", "Ansprechpartner anrufen", "Tagesbericht"), all.map { it.title })
        assertEquals("Max Muster", all[1].detail)
        assertEquals(OnSiteBoard.State.Open, all[2].state)
        assertTrue(all.none { it.detail.contains("Uhr") })

        val several = OnSiteBoard.steps(OnSiteBoard.Input(today, hasRoute = true, callNames = listOf("Max Muster", "Erika Beispiel")))
        assertEquals("2 Kontakte zur Auswahl", several[1].detail)

        // Ohne Adresse und ohne Telefonnummer: nur der Tagesbericht.
        assertEquals(listOf(OnSiteBoard.StepKind.Report), OnSiteBoard.steps(OnSiteBoard.Input(today)).map { it.kind })

        assertEquals(OnSiteBoard.State.Open,
            OnSiteBoard.steps(OnSiteBoard.Input(today, todayDiaryTexts = listOf("Angekommen um 07:42 Uhr.")))[0].state)
        val done = OnSiteBoard.steps(OnSiteBoard.Input(today, todayDiaryTexts = listOf("Estrich im EG eingebracht.")))
        assertEquals(OnSiteBoard.State.Done, done[0].state)
        assertEquals("Heute erfasst", done[0].detail)

        assertEquals(listOf(OnSiteBoard.StepKind.Route),
            OnSiteBoard.steps(OnSiteBoard.Input(today, hasRoute = true, diaryOn = false)).map { it.kind })
        assertEquals(listOf(OnSiteBoard.StepKind.Route, OnSiteBoard.StepKind.Call),
            OnSiteBoard.steps(OnSiteBoard.Input(today, hasRoute = true, callNames = listOf("Max Muster"), viewOnly = true)).map { it.kind })
    }

    @Test
    @DisplayName("Zur Bearbeitung: nur Aufgaben und Mängel, Mängel zuerst nach Fälligkeit, keine Ablaufschritte")
    fun todos() {
        val work = listOf(
            OnSiteBoard.WorkPoint("a", "Randstreifen kürzen", isDefect = false, dueDate = "2026-12-20"),
            OnSiteBoard.WorkPoint("b", "Riss im Flur", isDefect = true, dueDate = "2026-12-10"),
            OnSiteBoard.WorkPoint("c", "Fenster abkleben", isDefect = false, dueDate = "2026-12-14"),
            OnSiteBoard.WorkPoint("d", "", isDefect = false),
        )
        val todos = OnSiteBoard.todos(OnSiteBoard.Input(today, openWork = work))
        assertEquals(listOf("b", "c", "a", "d"), todos.map { it.id })
        assertEquals("Mangel, überfällig seit 10.12.", todos[0].status)
        assertEquals(OnSiteBoard.State.Attention, todos[0].state)
        assertEquals("Aufgabe, überfällig seit 14.12.", todos[1].status)
        assertEquals(OnSiteBoard.State.Attention, todos[1].state)
        assertEquals("Aufgabe, fällig am 20.12.", todos[2].status)
        assertEquals(OnSiteBoard.State.Open, todos[2].state)
        assertEquals("Aufgabe", todos[3].title)

        assertTrue(OnSiteBoard.todos(OnSiteBoard.Input(today)).isEmpty())
        assertTrue(OnSiteBoard.todos(OnSiteBoard.Input(today, tasksOn = false, openWork = work)).isEmpty())
        assertTrue(OnSiteBoard.todos(OnSiteBoard.Input(today, openWork = work, viewOnly = true)).isEmpty())
    }

    @Test
    @DisplayName("Spalte Zur Information: Reihenfolge und Aufteilung in zwei Spalten")
    fun columns() {
        assertEquals(listOf(OnSiteBoard.InfoBlock.Address), OnSiteBoard.infoBlocks(false, false, false, false, false))
        val all = OnSiteBoard.infoBlocks(true, true, true, true, true)
        assertEquals(
            listOf(OnSiteBoard.InfoBlock.Address, OnSiteBoard.InfoBlock.KeyFacts, OnSiteBoard.InfoBlock.SiteContact, OnSiteBoard.InfoBlock.Hints,
                OnSiteBoard.InfoBlock.Today, OnSiteBoard.InfoBlock.OpenTasks), all)
        val (place, site) = OnSiteBoard.infoColumns(all)
        assertEquals(listOf(OnSiteBoard.InfoBlock.Address, OnSiteBoard.InfoBlock.SiteContact, OnSiteBoard.InfoBlock.Today), place)
        assertEquals(listOf(OnSiteBoard.InfoBlock.KeyFacts, OnSiteBoard.InfoBlock.Hints, OnSiteBoard.InfoBlock.OpenTasks), site)
    }

    @Test
    @DisplayName("Zusätzlich erfasst: nur heute, neueste zuerst, begrenzt")
    fun captured() {
        val zone = ZoneId.of("Europe/Berlin")
        val noon = ZonedDateTime.of(2026, 12, 15, 12, 0, 0, 0, zone).toInstant()
        val items = listOf(
            OnSiteBoard.Captured("1", OnSiteBoard.CapturedKind.Photo, "Foto", noon.minusSeconds(3600)),
            OnSiteBoard.Captured("2", OnSiteBoard.CapturedKind.Note, "Notiz", noon.minusSeconds(60)),
            OnSiteBoard.Captured("3", OnSiteBoard.CapturedKind.Document, "Lieferschein", noon.minusSeconds(86_400)),
        )
        val day = LocalDate.of(2026, 12, 15)
        assertEquals(listOf("2", "1"), OnSiteBoard.capturedToday(items, day, zone).map { it.id })
        assertEquals(listOf("2"), OnSiteBoard.capturedToday(items, day, zone, limit = 1).map { it.id })
    }
}

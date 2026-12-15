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
    @DisplayName("Arbeitsschritte: offen, dann mit Uhrzeit erledigt; Vermerke zu Ankunft und Abschluss sind kein Tagesbericht")
    fun steps() {
        val open = OnSiteBoard.steps(OnSiteBoard.Input(today))
        assertEquals(listOf(OnSiteBoard.StepKind.Arrival, OnSiteBoard.StepKind.Report, OnSiteBoard.StepKind.Finish), open.map { it.kind })
        assertTrue(open.all { it.state == OnSiteBoard.State.Open })
        assertEquals(listOf("Arbeitsbeginn", "Tagesbericht", "Einsatz abschließen"), open.map { it.title })

        val afterArrival = OnSiteBoard.steps(OnSiteBoard.Input(today, arrivedAt = "07:42", todayDiaryTexts = listOf("Angekommen um 07:42 Uhr.")))
        assertEquals(OnSiteBoard.State.Done, afterArrival[0].state)
        assertEquals("07:42 Uhr", afterArrival[0].detail)
        assertEquals(OnSiteBoard.State.Open, afterArrival[1].state)

        val done = OnSiteBoard.steps(OnSiteBoard.Input(today, arrivedAt = "07:42", finishedAt = "15:10",
            todayDiaryTexts = listOf("Angekommen um 07:42 Uhr.", "Estrich im EG eingebracht.")))
        assertTrue(done.all { it.state == OnSiteBoard.State.Done })
        assertEquals("Fertig 15:10 Uhr", done[2].detail)

        assertEquals(listOf(OnSiteBoard.StepKind.Arrival, OnSiteBoard.StepKind.Finish),
            OnSiteBoard.steps(OnSiteBoard.Input(today, diaryOn = false)).map { it.kind })
    }

    @Test
    @DisplayName("Zur Bearbeitung: Offenes zuerst, Mängel vor Aufgaben nach Fälligkeit, Erledigtes am Ende")
    fun todos() {
        val input = OnSiteBoard.Input(today, todayDiaryTexts = listOf("Estrich eingebracht."), stage = OnSiteBoard.Stage.Drying,
            initialInspection = InitialInspectionStatus.Open,
            openWork = listOf(
                OnSiteBoard.WorkPoint("a", "Randstreifen kürzen", isDefect = false, dueDate = "2026-12-20"),
                OnSiteBoard.WorkPoint("b", "Riss im Flur", isDefect = true, dueDate = "2026-12-10"),
                OnSiteBoard.WorkPoint("c", "Fenster abkleben", isDefect = false, dueDate = "2026-12-16"),
            ))
        val todos = OnSiteBoard.todos(input)
        assertEquals(listOf("initialInspection", "measurement", "acceptance", "work-b", "work-c", "work-a", "report"), todos.map { it.id })
        assertEquals(OnSiteBoard.State.Attention, todos[0].state)
        assertEquals("Mangel, überfällig seit 10.12.", todos[3].status)
        assertEquals(OnSiteBoard.State.Attention, todos[3].state)
        assertEquals("Aufgabe, fällig am 16.12.", todos[4].status)
        assertEquals(OnSiteBoard.State.Open, todos[4].state)
        assertEquals("Erfasst", todos.last().status)
        assertEquals(6, OnSiteBoard.openCount(todos))
    }

    @Test
    @DisplayName("Zur Bearbeitung: Module aus, vor der Ausführung, nur ansehen")
    fun todosFiltered() {
        val before = OnSiteBoard.todos(OnSiteBoard.Input(today, stage = OnSiteBoard.Stage.Before, initialInspection = InitialInspectionStatus.Planned))
        assertEquals(listOf("report", "initialInspection"), before.map { it.id })
        assertEquals("Geplant", before[1].status)
        assertEquals(OnSiteBoard.State.Open, before[1].state)

        val off = OnSiteBoard.todos(OnSiteBoard.Input(today, diaryOn = false, inspectionsOn = false, acceptanceOn = false, tasksOn = false,
            initialInspection = InitialInspectionStatus.Open, openWork = listOf(OnSiteBoard.WorkPoint("x", "", isDefect = true))))
        assertTrue(off.isEmpty())

        val accepted = OnSiteBoard.todos(OnSiteBoard.Input(today, initialInspection = InitialInspectionStatus.Done, acceptances = 1))
        assertEquals(listOf("report", "acceptance"), accepted.map { it.id })
        assertEquals(OnSiteBoard.State.Done, accepted[1].state)

        assertTrue(OnSiteBoard.todos(OnSiteBoard.Input(today, viewOnly = true)).isEmpty())
        assertEquals("Mangel", OnSiteBoard.todos(OnSiteBoard.Input(today, diaryOn = false, acceptanceOn = false,
            openWork = listOf(OnSiteBoard.WorkPoint("x", " ", isDefect = true)))).single().title)
    }

    @Test
    @DisplayName("Spalte Zur Information und Kacheln Dokumentieren")
    fun columns() {
        assertEquals(listOf(OnSiteBoard.InfoBlock.Address), OnSiteBoard.infoBlocks(false, false, false, false, false))
        assertEquals(OnSiteBoard.InfoBlock.entries.toList(), OnSiteBoard.infoBlocks(true, true, true, true, true))
        assertEquals(OnSiteBoard.Tile.entries.toList(), OnSiteBoard.tiles(acceptanceOn = true, chatOn = true, viewOnly = false))
        assertEquals(listOf(OnSiteBoard.Tile.Photo, OnSiteBoard.Tile.Video, OnSiteBoard.Tile.Note, OnSiteBoard.Tile.Document),
            OnSiteBoard.tiles(acceptanceOn = false, chatOn = false, viewOnly = false))
        assertEquals(listOf(OnSiteBoard.Tile.Chat), OnSiteBoard.tiles(acceptanceOn = true, chatOn = true, viewOnly = true))
        assertEquals(OnSiteBoard.Stage.Drying, OnSiteBoard.Stage.of(BauakteStatus.Drying))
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

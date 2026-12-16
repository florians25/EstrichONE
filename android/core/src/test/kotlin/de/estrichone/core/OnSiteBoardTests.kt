package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.LocalDate
import java.time.ZoneId
import java.time.ZonedDateTime

class OnSiteBoardTests {
    private val today = "2026-12-15"

    @Test
    @DisplayName("Knöpfe oben: Status, Tagesbericht, Abschluss ohne Uhrzeit; alte Vermerke zu Ankunft und Abschluss sind kein Tagesbericht")
    fun steps() {
        val open = OnSiteBoard.steps(OnSiteBoard.Input(today, statusTitle = "In Ausführung"))
        assertEquals(listOf(OnSiteBoard.StepKind.Status, OnSiteBoard.StepKind.Report, OnSiteBoard.StepKind.Finish), open.map { it.kind })
        assertTrue(open.all { it.state == OnSiteBoard.State.Open })
        assertEquals(listOf("Status", "Tagesbericht", "Einsatz abschließen"), open.map { it.title })
        assertEquals("In Ausführung", open[0].detail)

        val visitOnly = OnSiteBoard.steps(OnSiteBoard.Input(today, todayDiaryTexts = listOf("Angekommen um 07:42 Uhr.")))
        assertEquals(OnSiteBoard.State.Open, visitOnly[1].state)

        val done = OnSiteBoard.steps(OnSiteBoard.Input(today, statusTitle = "Trocknung", finished = true,
            todayDiaryTexts = listOf("Estrich im EG eingebracht.")))
        assertEquals(OnSiteBoard.State.Done, done[1].state)
        assertEquals(OnSiteBoard.State.Done, done[2].state)
        assertEquals("Heute abgeschlossen", done[2].detail)
        assertTrue(done.none { it.detail.contains("Uhr") })

        assertEquals(listOf(OnSiteBoard.StepKind.Status, OnSiteBoard.StepKind.Finish),
            OnSiteBoard.steps(OnSiteBoard.Input(today, diaryOn = false)).map { it.kind })
        assertEquals(listOf(OnSiteBoard.StepKind.Status),
            OnSiteBoard.steps(OnSiteBoard.Input(today, statusTitle = "Geplant", viewOnly = true)).map { it.kind })
    }

    @Test
    @DisplayName("Einsatz abschließen wird je Bauakte und Tag ohne Uhrzeit gemerkt und lässt „Heute“ unberührt")
    fun finishMarker() {
        val backend = MemoryStorage()
        assertFalse(OnSiteBoard.isFinished(backend, "B1", today))
        OnSiteBoard.markFinished(backend, "B1", today)
        assertTrue(OnSiteBoard.isFinished(backend, "b1", today))
        assertFalse(OnSiteBoard.isFinished(backend, "b1", "2026-12-16"))
        assertFalse(OnSiteBoard.isFinished(backend, "b2", today))
        assertEquals(SiteVisit(), SiteVisit.load(backend, "b1", today))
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
        assertEquals(
            listOf(OnSiteBoard.InfoBlock.Address, OnSiteBoard.InfoBlock.KeyFacts, OnSiteBoard.InfoBlock.SiteContact, OnSiteBoard.InfoBlock.Hints,
                OnSiteBoard.InfoBlock.Today, OnSiteBoard.InfoBlock.OpenTasks),
            OnSiteBoard.infoBlocks(true, true, true, true, true))
        val (place, site) = OnSiteBoard.infoColumns(OnSiteBoard.infoBlocks(true, true, true, true, true))
        assertEquals(listOf(OnSiteBoard.InfoBlock.Address, OnSiteBoard.InfoBlock.SiteContact, OnSiteBoard.InfoBlock.Today), place)
        assertEquals(listOf(OnSiteBoard.InfoBlock.KeyFacts, OnSiteBoard.InfoBlock.Hints, OnSiteBoard.InfoBlock.OpenTasks), site)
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

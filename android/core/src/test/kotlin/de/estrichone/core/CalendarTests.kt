package de.estrichone.core

import kotlinx.coroutines.runBlocking
import okhttp3.OkHttpClient
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows
import java.io.IOException
import java.time.LocalDate
import java.time.LocalDateTime

@DisplayName("Kalender: Anordnung, Monatsraster, Eingaben, Ebenen und Outbox")
class CalendarTests {
    private val day = LocalDate.of(2026, 12, 14)

    private fun entry(id: String, from: String, to: String, allDay: Boolean = false, endDay: LocalDate = day) = CalendarEntry(
        id, id, null, day.atTime(java.time.LocalTime.parse(from)), endDay.atTime(java.time.LocalTime.parse(to)), allDay, "#0A6ED1",
    )

    @Test
    fun `Fünf gleichzeitige Termine nebeneinander, kurze mit Mindesthöhe`() {
        val five = (1..5).map { entry("t$it", "09:00", "10:00") }
        val short = entry("kurz", "13:00", "13:10")
        // Einsatz der Baustellenplanung über den ganzen Tag: Kopfzeile, nimmt im Raster keine Spalte weg.
        val site = entry("einsatz", "07:00", "15:00").copy(overlay = CalendarOverlayItem("planning", "p1", day = day.toString(), start = "x", end = "x"))
        assertTrue(site.inHeader)
        val placements = CalendarDayLayout.layout(five + short + site, day).associateBy { it.id }
        assertNull(placements["einsatz"])
        assertEquals((0..4).toSet(), five.map { placements[it.id]!!.column }.toSet())
        assertTrue(five.all { placements[it.id]!!.columns == 5 && placements[it.id]!!.widthFraction == 0.2f })
        val kurz = placements["kurz"]!!
        assertEquals(1, kurz.columns)
        assertEquals(13 * 60, kurz.startMinute)
        assertEquals(13 * 60 + CalendarDayLayout.MINIMUM_MINUTES, kurz.endMinute)
    }

    @Test
    fun `Termine werden nach rechts so breit wie möglich`() {
        val placements = CalendarDayLayout.layout(
            listOf(entry("lang", "08:00", "12:00"), entry("a", "08:00", "09:00"), entry("b", "08:00", "09:00"), entry("c", "08:15", "09:30")), day,
        ).associateBy { it.id }
        assertEquals(0, placements["lang"]!!.column)
        assertEquals(4, placements["c"]!!.columns)
        assertEquals(3, placements["c"]!!.column)
        assertEquals(1, placements["a"]!!.span)
    }

    @Test
    fun `Später beginnende Termine werden wie im Google Kalender eingerückt darübergelegt`() {
        // Langer Termin 12 bis 15 Uhr, darin ein kurzer ab 12:30 (daneben) und ein späterer ab 14:05 (Kaskade über dem langen).
        val placements = CalendarDayLayout.layout(
            listOf(entry("lang", "12:00", "15:00"), entry("kurz", "12:30", "13:30"), entry("spaet", "14:05", "15:05")), day,
        )
        val byId = placements.associateBy { it.id }
        assertEquals(0f, byId["lang"]!!.leadingFraction)
        assertEquals(0.5f, byId["lang"]!!.widthFraction)
        assertEquals(0.5f, byId["kurz"]!!.leadingFraction)
        val spaet = byId["spaet"]!!
        assertEquals(1, spaet.depth)
        assertEquals(CalendarDayLayout.CASCADE_INDENT, spaet.leadingFraction)
        assertEquals(1f - CalendarDayLayout.CASCADE_INDENT, spaet.widthFraction, 0.0001f)
        // Zeichenreihenfolge: die Kaskade liegt oben.
        assertEquals("spaet", placements.last().id)
    }

    @Test
    fun `Zu viele parallele Termine werden zu plus N zusammengefasst`() {
        val five = (1..5).map { entry("t$it", "09:00", "10:00") }
        val placements = CalendarDayLayout.layout(five, day, maxColumns = 3)
        val tiles = placements.filter { !it.isMore }
        val more = placements.single { it.isMore }
        assertEquals(2, tiles.size)
        assertEquals(3, more.more.size)
        assertEquals(2, more.column)
        assertTrue(placements.all { it.widthFraction >= 1f / 3 - 0.0001f })
        assertEquals(3, CalendarDayLayout.maxColumns(150f))
        assertEquals(2, CalendarDayLayout.maxColumns(40f))
        assertEquals(1, CalendarDayLayout.textLines(30))
        assertEquals(3, CalendarDayLayout.textLines(120))
    }

    @Test
    fun `Mehrtägige Balken laufen durch, Einzeltage darunter, Schrift mit Kontrast`() {
        val week = CalendarDayLayout.week(day)
        val trip = entry("messe", "00:00", "00:00", allDay = true, endDay = day.plusDays(3))
        val single = entry("urlaub", "00:00", "00:00", allDay = true, endDay = day.plusDays(1))
        val later = CalendarEntry("spaeter", "spaeter", null, day.plusDays(4).atStartOfDay(), day.plusDays(5).atStartOfDay(), true, "#0A6ED1")
        val bars = CalendarDayLayout.bars(listOf(single, trip, later), week).associateBy { it.id }
        assertEquals(CalendarDayLayout.Bar("messe", 0, 2, 0), bars["messe"])
        assertEquals(1, bars["urlaub"]!!.lane)
        assertEquals(0, bars["spaeter"]!!.lane)
        assertTrue(CalendarContrast.prefersDarkText("#F5C518"))
        assertFalse(CalendarContrast.prefersDarkText("#0A6ED1"))
        assertTrue(CalendarContrast.ratio("#FFFFFF", "#000000") > 20)
    }

    @Test
    fun `Monatsraster mit plus n weitere und ganztägige zuerst`() {
        val entries = listOf(entry("c", "11:00", "12:00"), entry("a", "08:00", "09:00"), entry("ganz", "00:00", "00:00", allDay = true, endDay = day.plusDays(1)),
            entry("b", "09:00", "10:00"), entry("d", "15:00", "16:00"))
        val (shown, more) = CalendarDayLayout.monthCell(entries, 3)
        assertEquals(listOf("ganz", "a"), shown.map { it.id })
        assertEquals(3, more)
        assertEquals(5 to 0, CalendarDayLayout.monthCell(entries, 5).let { it.first.size to it.second })
    }

    @Test
    fun `Mehrtägige Termine stehen in der Tagesleiste`() {
        val night = CalendarEntry("n", "Nachtschicht", null, day.atTime(20, 0), day.plusDays(1).atTime(6, 0), false, "#0A6ED1")
        assertTrue(night.isBanner)
        assertTrue(night.touches(day) && night.touches(day.plusDays(1)))
        assertFalse(night.touches(day.plusDays(2)))
        assertEquals("ab 20:00", night.timeText(day))
        assertEquals("bis 06:00", night.timeText(day.plusDays(1)))
        assertTrue(CalendarDayLayout.layout(listOf(night), day).isEmpty())
        assertEquals(LocalDate.of(2026, 11, 30) to LocalDate.of(2027, 1, 10), CalendarDayLayout.window(day))
    }

    @Test
    fun `Eingaben prüfen und ganztägig mit exklusivem Ende senden`() {
        val start = LocalDateTime.of(2026, 12, 14, 9, 0)
        val draft = CalendarEventDraft(calendarId = "k1", title = " Messe ", allDay = true, start = start, end = start.plusDays(1),
            recurrence = CalendarRecurrence("weekly"), expectedVersion = 3)
        assertNull(draft.validate())
        val payload = draft.payload()
        assertEquals("Messe", payload.str("title"))
        assertEquals("2026-12-14T00:00:00", payload.str("start"))
        assertEquals("2026-12-16T00:00:00", payload.str("end"))
        assertEquals("weekly", payload.obj("recurrence")?.str("frequency"))
        assertEquals(3L, payload.long("expectedVersion"))
        val single = draft.copy(scope = CalendarEditScope.Occurrence, seriesId = "s1", occurrenceDate = "2026-12-14").payload()
        assertNull(single["recurrence"])
        assertNull(single["expectedVersion"])
        assertEquals("s1", single.str("seriesId"))
        assertEquals("Bitte einen Titel eingeben.", draft.copy(title = " ").validate())
        assertEquals("Bitte einen Kalender wählen.", draft.copy(calendarId = null).validate())
        assertEquals("Das Ende liegt vor dem Beginn.", draft.copy(allDay = false, end = start.minusHours(1)).validate())
        assertEquals("1 Tag vorher", CalendarReminders.text(1440))
    }

    @Test
    fun `Demoserver laden, ein- und ausblenden, offline anlegen und später senden`() = runBlocking {
        val server = DemoServer()
        var offline = false
        val http = OkHttpClient.Builder().addInterceptor { chain -> if (offline) throw IOException("offline") else server.intercept(chain) }.build()
        val api = EstrichOneApi("https://demo.invalid", MemorySessionStore(), SoftwareDeviceKeys(), http)
        api.signIn("m.huber", "demo", "Test")
        val store = LocalStore(MemoryStorage())
        val agenda = CalendarAgenda(store, api)
        val today = LocalDate.now(Dates.zone)
        val (from, to) = CalendarDayLayout.window(today)

        val loaded = agenda.load(from, to)!!
        assertTrue(loaded.isCurrent)
        // Einladungen wie ab Werk aus: keine eigene Antwort, auch wenn der Stand eine enthielte.
        assertFalse(loaded.invitationsEnabled)
        assertTrue(loaded.events.all { it.myResponse == null })
        store.backend.setMeta(CalendarAgenda.INVITATIONS, "true")
        assertTrue(agenda.withLocalChanges(loaded.copy(events = loaded.events.take(1).map { it.copy(myResponse = "needsAction") })).let {
            it.invitationsEnabled && it.events.single().myResponse == "needsAction"
        })
        store.backend.setMeta(CalendarAgenda.INVITATIONS, "false")
        assertEquals("Mein Kalender", loaded.writableCalendars.first().name)
        val todays = loaded.entries().filter { it.touches(today) }
        val titles = todays.map { it.title }
        assertTrue(titles.containsAll(listOf("Baubesprechung Neubau Kindertagesstätte Sonnenhof mit Architekturbüro und Bauleitung", "Aufmaß Hallenboden Gewerbering einschließlich Feuchtemessung", "Kundentermin Musterhaus Familie Beispiel, Bemusterung Bodenaufbau", "Lieferung Fließestrich CA-F5 per Silozug für Bauabschnitt Nord",
            "Telefonat Architekturbüro wegen Dehnungsfugen im Erdgeschoss", "Fachmesse Bodenbau")))
        assertTrue(CalendarDayLayout.layout(todays, today).first { it.id.contains("1005") }.columns == 5)
        // Ebenen: Abwesenheiten ausgeblendet, Baustellenplanung nur eigene Einsätze.
        assertFalse(loaded.entries().any { it.overlay?.layer == "absences" })
        assertFalse(loaded.entries().any { it.title == "2026-094 Wohnanlage Am Bach" })

        offline = true
        agenda.setPlanningFilter("all")
        agenda.setHidden(false, "layer:absences")
        agenda.setHidden(true, "0193a1b2-ca00-7000-8000-000000000003")
        val cached = agenda.load(from, to)!!
        assertFalse(cached.isCurrent)
        assertTrue(cached.entries().any { it.title == "2026-094 Wohnanlage Am Bach" })
        assertTrue(cached.entries().any { it.overlay?.layer == "absences" })
        assertFalse(cached.entries().any { it.title == "Kundentermin Musterhaus Familie Beispiel, Bemusterung Bodenaufbau" })
        assertEquals(3, agenda.preferences().size)

        val start = today.atTime(18, 0)
        assertThrows<CalendarDraftException> { agenda.save(CalendarEventDraft(calendarId = null, title = "x", start = start, end = start)) }
        val id = agenda.save(CalendarEventDraft(calendarId = "0193a1b2-ca00-7000-8000-000000000001", title = "Elternabend", start = start,
            end = start.plusHours(1)))
        agenda.delete("0193a1b2-ca00-7000-8000-000000001006")
        val local = agenda.load(from, to)!!
        assertTrue(local.entries().any { it.title == "Elternabend" })
        assertFalse(local.entries().any { it.title == "Werkstatt Sprinter" })
        assertEquals(setOf(id.lowercase(), "0193a1b2-ca00-7000-8000-000000001006"), agenda.pendingEventIds())
        assertEquals("Elternabend", CalendarEventDetail.of(local.events.first { it.eventId == id.lowercase() }).title)

        offline = false
        assertEquals(SyncOutcome.Completed, SyncEngine(store, ApiSyncTransport(api), MemoryFileVault()).synchronize())
        assertTrue(agenda.pendingEventIds().isEmpty())
        val synced = agenda.load(from, to)!!
        assertTrue(synced.isCurrent)
        assertTrue(agenda.preferences().isEmpty())
        assertTrue(synced.entries().any { it.title == "Elternabend" && it.occurrence?.canEdit == true })
        assertFalse(synced.entries().any { it.title == "Werkstatt Sprinter" })
        assertFalse(synced.entries().any { it.title == "Kundentermin Musterhaus Familie Beispiel, Bemusterung Bodenaufbau" })
        assertTrue(synced.entries().any { it.overlay?.layer == "absences" })
        assertNotNull(agenda.detail(id))
    }

    @Test
    fun `Sofort aus dem Speicher öffnen, Einsätze mit Planungsrecht verschiebbar und farbig je Bauakte`() = runBlocking {
        val server = DemoServer()
        val http = OkHttpClient.Builder().addInterceptor { chain -> server.intercept(chain) }.build()
        val api = EstrichOneApi("https://demo.invalid", MemorySessionStore(), SoftwareDeviceKeys(), http)
        api.signIn("m.huber", "demo", "Test")
        val agenda = CalendarAgenda(LocalStore(MemoryStorage()), api)
        val today = LocalDate.now(Dates.zone)
        val (from, to) = CalendarDayLayout.window(today)
        // Noch nie geladen: nichts zum sofort Zeigen.
        assertNull(agenda.instant(from, to))

        val loaded = agenda.load(from, to)!!
        assertTrue(loaded.layer("planning")!!.canPlan)
        assertEquals("bauakte", loaded.layer("planning")!!.colorBy)

        // Beim nächsten Öffnen sofort da (ohne Netz), mit allen Angaben zum Verschieben.
        val instant = agenda.instant(from, to)!!
        assertFalse(instant.isCurrent)
        val item = instant.entries().mapNotNull { it.overlay }.first { it.layer == "planning" }
        assertTrue(item.editable)
        assertEquals("07:00:00", item.startTime)
        assertNotNull(item.endTime)
        val move = PlanChange.Move(item.id, item.title, day = today.plusDays(1).toString(), startTime = "08:00:00", endTime = null, setTime = true)
        assertEquals("\"move\"", move.batchOperations!!.single()["op"].toString())
    }

    @Test
    fun `Kategorien mit Farbe eigene vor Kategorie vor Kalender, Filter offline, Kategorie im Entwurf, privater Kalender`() = runBlocking {
        val server = DemoServer()
        var offline = false
        val http = OkHttpClient.Builder().addInterceptor { chain -> if (offline) throw IOException("offline") else server.intercept(chain) }.build()
        val api = EstrichOneApi("https://demo.invalid", MemorySessionStore(), SoftwareDeviceKeys(), http)
        api.signIn("m.huber", "demo", "Test")
        val store = LocalStore(MemoryStorage())
        val agenda = CalendarAgenda(store, api)
        val today = LocalDate.now(Dates.zone)
        val (from, to) = CalendarDayLayout.window(today)

        val loaded = agenda.load(from, to)!!
        assertEquals(listOf("Baustelle", "Besprechung", "Büro", "Kundentermin", "Urlaub", "Privat"), loaded.categories.map { it.name })
        val customer = loaded.categories.first { it.name == "Kundentermin" }
        assertEquals("category:${customer.id}", customer.preferenceKey)
        // Kundentermine-Kalender ist Magenta, die Kategorie Orange: die Kategorie gewinnt.
        val visit = loaded.entries().first { it.title.startsWith("Kundentermin Musterhaus") }
        assertEquals(customer.id, visit.occurrence?.categoryId)
        assertEquals("#E76500", visit.color)
        // Ohne Kategorie: Farbe des Kalenders.
        assertEquals("#188918", loaded.entries().first { it.title == "Fachmesse Bodenbau" }.color)
        // Eigene Farbe vor Kategorie.
        val own = CalendarEntry.of(visit.occurrence!!.copy(color = "#C0399F"))!!
        assertEquals("#C0399F", own.color)

        // Kategorie ausblenden, auch ohne Verbindung; Termine ohne Kategorie bleiben.
        offline = true
        agenda.setHidden(true, customer.preferenceKey)
        val filtered = agenda.load(from, to)!!
        assertTrue(filtered.categories.first { it.id == customer.id }.hidden)
        assertFalse(filtered.entries().any { it.title.startsWith("Kundentermin") })
        assertTrue(filtered.entries().any { it.title == "Fachmesse Bodenbau" })

        // Termin mit Kategorie: sofort in der Farbe der Kategorie, nach dem Senden vom Server bestätigt.
        val meeting = loaded.categories.first { it.name == "Besprechung" }
        val start = today.atTime(17, 0)
        val draft = CalendarEventDraft(calendarId = "0193a1b2-ca00-7000-8000-000000000001", title = "Jour fixe", start = start, end = start.plusHours(1),
            categoryId = meeting.id)
        assertEquals(meeting.id, draft.payload().str("categoryId"))
        assertNull(draft.copy(categoryId = null).payload().str("categoryId"))
        agenda.save(draft)
        val local = agenda.load(from, to)!!
        assertEquals("#0064D9", local.entries().first { it.title == "Jour fixe" }.color)
        offline = false
        assertEquals(SyncOutcome.Completed, SyncEngine(store, ApiSyncTransport(api), MemoryFileVault()).synchronize())
        val synced = agenda.load(from, to)!!
        val saved = synced.events.first { it.title == "Jour fixe" }
        assertEquals("Besprechung", saved.categoryName)
        assertEquals(meeting.id, CalendarEventDraft.editing(CalendarEventDetail.of(saved)).categoryId)
        assertFalse(synced.entries().any { it.title.startsWith("Kundentermin") })

        assertEquals("Privat", CalendarInfo(id = "x", name = "Privat Anna", kind = "personal", isPrivate = true).kindText)
        assertEquals("Persönlich", CalendarInfo(id = "x", name = "Anna", kind = "personal").kindText)
    }

    @Test
    fun `Abo-Adresse erzeugen, nur einmal sichtbar, neu erzeugen und widerrufen`() = runBlocking {
        val api = EstrichOneApi("https://demo.invalid", MemorySessionStore(), SoftwareDeviceKeys(), DemoServer().client())
        api.signIn("m.huber", "demo", "Test")
        assertFalse(CalendarFeedRequest(emptyList(), includePlanning = false, name = null).isValid)
        val calendars = api.calendars()
        val own = calendars.first { it.kind == "personal" }
        val request = CalendarFeedRequest(listOf(own.id), includePlanning = true, name = " ")
        assertTrue(request.isValid)
        assertEquals(kotlinx.serialization.json.JsonNull, request.payload()["name"])

        val created = api.createCalendarFeed(request)
        assertTrue(created.url!!.startsWith("https://") && created.url!!.endsWith(".ics"))
        assertTrue(created.subscribeUrl!!.startsWith("webcal://"))
        assertEquals("${own.name}, Meine Einsätze", created.contents)

        val listed = api.calendarFeeds().single()
        assertNull(listed.url)
        assertEquals(created.id, listed.id)

        val rotated = api.rotateCalendarFeed(created.id)
        assertNotNull(rotated.url)
        assertTrue(rotated.url != created.url)
        api.revokeCalendarFeed(created.id)
        assertTrue(api.calendarFeeds().isEmpty())
        assertThrows<ApiException> { runBlocking { api.rotateCalendarFeed(created.id) } }
        Unit
    }

    @Test
    @DisplayName("Termin mit Anhängen, Sichtbarkeit und formatierter Beschreibung: Felder kommen an, Pfad zum Inhalt stimmt")
    fun eventAttachments() {
        val detail = EstrichOneApi.json.decodeFromString(CalendarEventDetail.serializer(), """
            {"id":"e1","calendarId":"c1","title":"Baubesprechung","start":"2026-11-04T08:00:00","end":"2026-11-04T09:00:00",
             "description":"Bitte Schlüssel mitbringen","descriptionHtml":"Bitte <b>Schlüssel</b> mitbringen","showAs":"Free",
             "visibility":"Private","masked":false,
             "attachments":[{"id":"0193A1B2-CA00-7000-8000-0000000000F1","fileName":"Plan EG.pdf","contentType":"application/pdf","sizeBytes":2048}]}
        """.trimIndent())
        assertEquals(1, detail.attachments.size)
        assertEquals("files/0193a1b2-ca00-7000-8000-0000000000f1/content", detail.attachments[0].contentPath)
        assertEquals("2 KB", detail.attachments[0].sizeText)
        assertEquals("1,5 MB", CalendarAttachment("x", sizeBytes = 1_572_864).sizeText)
        assertEquals("Free", detail.showAs)
        assertEquals(3, CalendarAttachment.MAXIMUM)
        val older = EstrichOneApi.json.decodeFromString(CalendarOccurrence.serializer(), """
            {"eventId":"e1","start":"2026-11-04T08:00:00","end":"2026-11-04T09:00:00","calendarId":"c1","attachmentCount":2}
        """.trimIndent())
        assertEquals(2, older.attachmentCount)
        assertNull(older.showAs)
        assertFalse(older.masked)
    }
}

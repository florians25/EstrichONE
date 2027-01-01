package de.estrichone.core

import kotlinx.coroutines.runBlocking
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

class SyncTests {
    private fun demo(): Triple<EstrichOneApi, LocalStore, BauakteService> {
        val server = DemoServer { id -> if (id == DemoData.PDF) "%PDF-1.4".toByteArray() else byteArrayOf(1, 2, 3) }
        val api = EstrichOneApi("https://demo.estrichone.invalid", MemorySessionStore(), SoftwareDeviceKeys(), server.client())
        val store = LocalStore(MemoryStorage())
        return Triple(api, store, BauakteService(store, MemoryFileVault()) { DemoData.USER_ID })
    }

    @Test
    @DisplayName("Demoserver: Anmelden, Erstabgleich liefert Bauakten, Kunden, Schema und Inhalte")
    fun firstSync() = runBlocking {
        val (api, store, service) = demo()
        api.signIn("m.huber", "demo", "Test")
        api.bindDevice(DeviceKind.Personal, null, DeviceDescription("Test", null, null, null))
        val engine = SyncEngine(store, ApiSyncTransport(api), MemoryFileVault())

        assertEquals(SyncOutcome.Completed, engine.synchronize(includeScope = true))
        val list = service.bauakten()
        assertEquals(6, list.size)
        assertEquals(BauakteStatus.InProgress, list.first().status)
        val efh = service.bauakte(DemoData.EFH)!!
        assertEquals("Familie Schneider", service.contact(efh.customerId)!!.name)
        assertEquals(listOf("Neubau", "EFH", "142,5 m²", "CT", "EPS-Estrich WLG 075", "65 mm", "Fußbodenheizung"), service.badges(efh))
        assertTrue(service.notes(efh.id).first().isPinned)
        assertEquals(5, service.photos(efh.id).size)
        assertEquals(11, service.rooms(efh.id).size)
        assertEquals("EG", service.rooms(efh.id).first().floor)
        assertEquals(PartyRole.SiteManager, service.parties(efh.id).first().role)
        assertEquals(WorkItemKind.Defect, service.tasks(efh.id).first().kind)
        assertTrue(store.summary().isSettled)
    }

    @Test
    @DisplayName("Offline angelegt: Bauakte mit neuem Kunden, Notiz und Foto – beim Abgleich übertragen, Nummer vom Server")
    fun offlineCreateThenSync() = runBlocking {
        val (api, store, service) = demo()
        api.signIn("m.huber", "demo", "Test")
        val files = MemoryFileVault()
        val local = BauakteService(store, files) { DemoData.USER_ID }
        val id = local.createBauakte("Garage Huber", "Hauptstr. 1", "84028", "Landshut", BauakteTemplate.NewBuild,
            newCustomer = NewCustomer("Huber, Josef", phone = "0171 1"))
        local.addNote(id, "Schlüssel beim Nachbarn", pinned = true)
        val fileId = local.addFile(id, "photo", byteArrayOf(9, 9, 9), "Foto.jpg", "image/jpeg", caption = "Einfahrt")

        assertNull(local.bauakte(id)!!.number)
        assertEquals("Neu", local.bauakte(id)!!.numberText)
        val ops = store.backend.outbox().map { it.type }
        assertEquals(listOf("contact.create", "bauakte.create", "note.create", "file.announce"), ops)
        assertEquals(1, store.summary().pendingUploads)

        val engine = SyncEngine(store, ApiSyncTransport(api), files)
        assertEquals(SyncOutcome.Completed, engine.synchronize())
        assertNotNull(local.bauakte(id)!!.number)
        assertEquals(SyncState.Synced, local.bauakte(id)!!.syncState)
        assertTrue(local.notes(id).single().isPinned)
        assertTrue(local.file(fileId)!!.isStoredOnServer)
        assertTrue(store.summary().isSettled)
        assertNotNull(service)
    }

    @Test
    @DisplayName("Erstbegehung nicht erforderlich: offline vermerken, Hinweis entfällt, Server setzt Name und Datum, rückgängig")
    fun initialInspectionWaiver() = runBlocking {
        val (api, store, service) = demo()
        api.signIn("m.huber", "demo", "Test")
        val engine = SyncEngine(store, ApiSyncTransport(api), MemoryFileVault())
        assertEquals(SyncOutcome.Completed, engine.synchronize(includeScope = true))

        // Demodaten: Praxis Dr. Maier ist als „keine Erstbegehung erforderlich“ vermerkt.
        assertTrue(service.bauakte(DemoData.PRAXIS)!!.initialInspectionWaiverText!!.startsWith("Keine Erstbegehung erforderlich (Max Huber, "))
        val isarpark = service.bauakte(DemoData.ISARPARK)!!
        assertEquals(InitialInspectionState.Open, InitialInspection.state(isarpark, service.inspections(isarpark.id)))
        assertTrue(InitialInspection.showsMissingHint(isarpark, service.inspections(isarpark.id)))
        // Einstellung „Hinweis Erstbegehung fehlt“ des Büros: ausgeschaltet → kein Hinweis.
        assertTrue(api.warnMissingInspection())
        assertFalse(InitialInspection.showsMissingHint(isarpark, service.inspections(isarpark.id), enabled = false))

        assertThrows<IllegalArgumentException> { service.waiveInitialInspection(isarpark.id, "x".repeat(501)) }
        service.waiveInitialInspection(isarpark.id, "  Bestandsgebäude ")
        val local = service.bauakte(isarpark.id)!!
        assertEquals("Keine Erstbegehung erforderlich (Bestandsgebäude)", local.initialInspectionWaiverText)
        assertFalse(InitialInspection.showsMissingHint(local, emptyList()))
        val op = store.backend.outbox().single()
        assertEquals("bauakte.update", op.type)
        assertEquals(JsonPrimitive(true), op.payload.obj("changes")!!["initialInspectionWaived"])

        assertEquals(SyncOutcome.Completed, engine.synchronize())
        val synced = service.bauakte(isarpark.id)!!
        assertEquals("Max Huber", synced.initialInspectionWaivedByName)
        assertTrue(synced.initialInspectionWaiverText!!.endsWith(", Bestandsgebäude)"))

        service.resumeInitialInspection(isarpark.id)
        assertFalse(service.bauakte(isarpark.id)!!.initialInspectionWaived)
        assertEquals(SyncOutcome.Completed, engine.synchronize())
        val resumed = service.bauakte(isarpark.id)!!
        assertNull(resumed.initialInspectionWaiverText)
        assertNull(resumed.initialInspectionWaivedByName)
        assertTrue(InitialInspection.showsMissingHint(resumed, emptyList()))
    }

    @Test
    @DisplayName("Feldweise Änderungen: ungesendete Änderungen werden zusammengefasst, ältester base-Wert bleibt")
    fun mergeUpdates() {
        val store = LocalStore(MemoryStorage())
        store.applyPage(listOf(SyncChange(EntityTypes.BAUAKTE, "b1", false, json("id" to "b1", "title" to "Alt", "city" to "Landshut", "version" to 4))), "c1", null)
        val service = BauakteService(store, MemoryFileVault()) { "u" }
        service.updateBauakte("b1", mapOf("city" to "Ergolding"))
        service.updateBauakte("b1", mapOf("city" to "Altdorf", "title" to "Neu"))

        val op = store.backend.outbox().single()
        assertEquals("bauakte.update", op.type)
        assertEquals(4L, op.baseVersion)
        assertEquals(JsonPrimitive("Altdorf"), op.payload.obj("changes")!!["city"])
        assertEquals(JsonPrimitive("Landshut"), op.payload.obj("base")!!["city"])
        assertEquals(JsonPrimitive("Alt"), op.payload.obj("base")!!["title"])
        assertEquals("Altdorf", service.bauakte("b1")!!.city)
        assertEquals(SyncState.Pending, service.bauakte("b1")!!.syncState)

        // Eine Feedseite überschreibt ungesendete lokale Änderungen nicht.
        store.applyPage(listOf(SyncChange(EntityTypes.BAUAKTE, "b1", false, json("id" to "b1", "title" to "Server", "version" to 5))), "c2", null)
        assertEquals("Neu", service.bauakte("b1")!!.title)
    }

    @Test
    @DisplayName("Abgelehnte Operation wird markiert, RETRY_LATER bleibt in der Warteschlange")
    fun rejectedAndRetry() {
        val store = LocalStore(MemoryStorage())
        val service = BauakteService(store, MemoryFileVault()) { "u" }
        val a = service.addTask(null, WorkItemKind.Task, "Eins")
        service.addTask(null, WorkItemKind.Task, "Zwei")
        val sent = store.takeOperations(10)
        val retry = store.applyResults(listOf(
            PushResult(sent[0].opId, "rejected", code = "VALIDATION_FAILED", message = "Titel zu lang"),
            PushResult(sent[1].opId, "rejected", code = "RETRY_LATER"),
        ), sent)
        assertTrue(retry)
        assertEquals(1, store.rejected().size)
        assertEquals(SyncState.Problem, store.entity(EntityTypes.WORK_ITEM, a)!!.syncState)
        assertEquals(1, store.summary().pendingOperations)
        assertTrue(store.summary().hasProblems)
    }

    @Test
    @DisplayName("Sichtbarkeit: nicht mehr sichtbare Bauakten verschwinden samt Inhalt")
    fun scopeRemovesBauakten() {
        val store = LocalStore(MemoryStorage())
        store.applyPage(listOf(
            SyncChange(EntityTypes.BAUAKTE, "b1", false, json("id" to "b1", "title" to "A")),
            SyncChange(EntityTypes.BAUAKTE, "b2", false, json("id" to "b2", "title" to "B")),
            SyncChange(EntityTypes.NOTE, "n1", false, json("id" to "n1", "bauakteId" to "b2", "text" to "x")),
        ), "c", listOf("b1", "b2"))
        store.applyPage(emptyList(), "d", listOf("b1"))
        assertEquals(setOf("b1"), store.knownBauakteIds())
        assertNull(store.entity(EntityTypes.NOTE, "n1"))
    }

    @Test
    @DisplayName("Status: Storno nur mit Begründung, setStatus mit baseStatus")
    fun statusChange() {
        val store = LocalStore(MemoryStorage())
        store.applyPage(listOf(SyncChange(EntityTypes.BAUAKTE, "b1", false, json("id" to "b1", "title" to "A", "status" to "planned"))), "c", null)
        val service = BauakteService(store, MemoryFileVault()) { "u" }
        assertThrows<IllegalArgumentException> { service.setStatus("b1", BauakteStatus.Cancelled) }
        service.setStatus("b1", BauakteStatus.InProgress)
        val op = store.backend.outbox().single()
        assertEquals("bauakte.setStatus", op.type)
        assertEquals("planned", op.payload.str("baseStatus"))
        assertEquals(BauakteStatus.InProgress, service.bauakte("b1")!!.status)
    }

    @Test
    @DisplayName("Protokolle: CM-Messung bewertet Belegreife, Erstbegehung verlangt Bemerkung bei Mangel")
    fun siteRecords() {
        val store = LocalStore(MemoryStorage())
        val service = BauakteService(store, MemoryFileVault()) { "u" }
        val cm = service.addCmMeasurement("b1", "Bad", ScreedBinder.Cement, heated = true, thicknessMm = 65, measured = 1.6)
        val inspection = Inspection(store.entity(EntityTypes.INSPECTION, cm)!!)
        assertEquals(true, inspection.isReady)
        assertEquals(1.8, inspection.limit)
        assertThrows<IllegalArgumentException> {
            service.addInitialInspection("b1", mapOf("access" to CheckResult.NotOk), emptyMap(), emptyMap(), null, null)
        }
        val diary = service.addDiary("b1", java.time.LocalDate.of(2026, 11, 6), "Estrich eingebracht", DiaryWeather.Sunny, 12, 3)
        assertEquals(DiaryWeather.Sunny, service.diary("b1").single { it.id == diary }.weather)
    }

    @Test
    @DisplayName("Bautagebuch mit Fotos und Videos: Verknüpfung, Videolänge, Obergrenze, ohne Videos kein neues Feld")
    fun diaryWithMedia() {
        val store = LocalStore(MemoryStorage())
        val service = BauakteService(store, MemoryFileVault()) { "u" }
        val photo = service.addFile("b1", "photo", byteArrayOf(1, 2, 3), "Foto.jpg", "image/jpeg")
        val video = service.addFile("b1", "video", byteArrayOf(4, 5, 6), "Video.mp4", "video/mp4", durationSeconds = 95)
        assertEquals(95, service.files("b1").first { it.id == video }.durationSeconds)
        assertEquals("1:35", videoLength(95))
        assertEquals("1:02:05", videoLength(3725))
        assertEquals(null, videoLength(0))
        val entry = service.addDiary("b1", java.time.LocalDate.of(2026, 11, 6), "Estrich eingebracht", null, null, null,
            photoFileIds = listOf(photo, photo), videoFileIds = listOf(video))
        val saved = service.diary("b1").single { it.id == entry }
        assertEquals(listOf(photo), saved.photoFileIds)
        assertEquals(listOf(video), saved.videoFileIds)
        val plain = service.addDiary("b1", java.time.LocalDate.of(2026, 11, 7), "Folie verlegt", null, null, null)
        assertFalse(store.entity(EntityTypes.DIARY, plain)!!.data.containsKey("videoFileIds"))
        assertThrows<IllegalArgumentException> {
            service.addDiary("b1", java.time.LocalDate.of(2026, 11, 7), "Zu viele", null, null, null,
                videoFileIds = (0..DiaryEntry.MAX_VIDEOS).map { "v$it" })
        }
    }

    @Test
    @DisplayName("Benutzer-ID v7: Version und Variante, zeitlich sortierbar")
    fun uuidV7() {
        val a = Ids.v7(1_700_000_000_000)
        val b = Ids.v7(1_700_000_000_001)
        assertEquals('7', a[14])
        assertTrue(a[19] in "89ab")
        assertTrue(a < b)
        assertFalse(a.any { it.isUpperCase() })
        assertTrue(JsonObject(emptyMap()).compact().isEmpty())
    }

    @Test
    @DisplayName("Fehlgeschlagene Uploads erneut einreihen, fehlende Datei bleibt fehlgeschlagen")
    fun retryFailedUploads() {
        val store = LocalStore(MemoryStorage())
        store.backend.putUpload(PendingUpload("a", 10, "x", "image/jpeg", uploadedBytes = 4, state = UploadState.Failed, errorCode = "PAYLOAD_TOO_LARGE"))
        store.backend.putUpload(PendingUpload("b", 10, "x", "image/jpeg", state = UploadState.Failed, errorCode = "LOCAL_FILE_MISSING"))
        assertEquals(2, store.summary().failedUploads)
        val before = store.revision.value
        assertEquals(1, store.retryFailedUploads())
        assertTrue(store.revision.value > before)
        assertEquals(1, store.summary().failedUploads)
        val retried = store.upload("a")!!
        assertEquals(UploadState.Waiting, retried.state)
        assertEquals(0, retried.uploadedBytes)
        assertNull(retried.errorCode)
        assertEquals(0, store.retryFailedUploads())
    }

    @Test
    @DisplayName("Kunde: „Mit Lexware Office abgleichen“ wird offline mitgetragen, ohne Angabe nicht gesendet")
    fun customerLexwareSync() {
        val (_, store, service) = demo()
        val plain = service.createContact(NewCustomer("Ohne Angabe"))
        val oneSided = service.createContact(NewCustomer("Einseitiger Kunde", lexwareSync = false))
        val withSync = service.createContact(NewCustomer("Abgeglichener Kunde", lexwareSync = true))
        val payloads = store.backend.outbox().filter { it.type == "contact.create" }.associate { it.entityId.lowercase() to it.payload }
        // Ohne Angabe (Modul aus oder älterer Server) fehlt das Feld: Der Server setzt seine Vorgabe.
        assertFalse(payloads.getValue(plain.lowercase()).containsKey("lexwareSync"))
        assertEquals(JsonPrimitive(false), payloads.getValue(oneSided.lowercase())["lexwareSync"])
        assertEquals(JsonPrimitive(true), payloads.getValue(withSync.lowercase())["lexwareSync"])
        assertFalse(service.contact(plain)!!.lexwareSync)
        assertFalse(service.contact(oneSided)!!.lexwareSync)
        assertTrue(service.contact(withSync)!!.lexwareSync, "sofort lokal sichtbar")

        // Bearbeiten: Umschalten erzeugt eine Änderung mit altem und neuem Wert; unveränderte Felder werden nicht gesendet.
        service.updateContact(service.contact(oneSided)!!, mapOf("name" to "Einseitiger Kunde", "lexwareSync" to true))
        assertTrue(service.contact(oneSided)!!.lexwareSync)
        val update = store.backend.outbox().single { it.type == "contact.update" }
        assertEquals(JsonObject(mapOf("lexwareSync" to JsonPrimitive(true))), update.payload["changes"])
        assertEquals(JsonObject(mapOf("lexwareSync" to JsonPrimitive(false))), update.payload["base"])
    }
}

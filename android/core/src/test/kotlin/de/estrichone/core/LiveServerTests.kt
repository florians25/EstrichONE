package de.estrichone.core

import kotlinx.coroutines.runBlocking
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.RequestBody.Companion.toRequestBody
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Assumptions.assumeTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

/**
 * Gegen einen echten EstrichONE-Server (scripts/test-core-against-server.sh). Ohne ESTRICHONE_LIVE_SERVER übersprungen;
 * das Skript prüft, dass sie wirklich gelaufen sind.
 */
class LiveServerTests {
    private val server = System.getenv("ESTRICHONE_LIVE_SERVER")
    private val login = System.getenv("ESTRICHONE_LIVE_LOGIN") ?: "admin"
    private val password = System.getenv("ESTRICHONE_LIVE_PASSWORD") ?: ""
    private val phone = DeviceDescription("Testtelefon", "Pixel Test", "16", "0.1.0")

    @Test
    @DisplayName("Echter Server: Anmelden, Gerät binden, Bauakte dokumentieren, Erneuern mit Gerätesignatur")
    fun liveSignInBindDocumentRefresh() = runBlocking {
        assumeTrue(server != null, "ESTRICHONE_LIVE_SERVER nicht gesetzt")
        val store = MemorySessionStore()
        val keys = SoftwareDeviceKeys()
        val api = EstrichOneApi(server!!, store, keys)

        val info = api.serverInfo()
        api.signIn(login, password, "Testtelefon")
        val device = api.bindDevice(DeviceKind.Personal, null, phone)
        val created = api.createBauakte(CreateBauakteRequest(EstrichOneApi.newId(), "Android-Test ${System.nanoTime()}", city = "Landshut"))
        val note = api.addNote(created.id, "Fotos folgen")
        val task = api.addWorkItem(created.id, WorkItemKind.Defect, "Randdämmstreifen fehlt")
        val done = api.setWorkItemStatus(task.id, WorkItemStatus.Done)
        val found = api.bauakten(search = created.title)

        assertEquals("EstrichONE", info.product)
        assertEquals(DeviceStatus.Active, device.status)
        assertEquals(DeviceStatus.Active, api.myDevice().status)
        assertEquals("Fotos folgen", note.text)
        assertEquals(WorkItemStatus.Done, done.status)
        assertEquals(created.id, found.items.single().id)
        // Hinweise abrufbar; ob einer erscheint, hängt von den Einstellungen ab (Erstbegehung ab Werk aus, kein Hinweis „fehlt“).
        api.hints(created.id)

        // Neuer Start: nur Refresh-Token und Geräteschlüssel – die Signatur muss der Server akzeptieren.
        val restarted = EstrichOneApi(server, store, keys)
        assertTrue(restarted.restore())
        assertEquals(created.title, restarted.bauakte(created.id).title)
        assertEquals(1, restarted.notes(created.id).size)

        // Mit einem fremden Schlüssel schlägt das Erneuern fehl und die Anmeldung wird verworfen.
        val stolen = EstrichOneApi(server, MemorySessionStore().also { it.refreshToken = store.refreshToken; it.deviceId = store.deviceId }, SoftwareDeviceKeys())
        assertEquals(false, stolen.restore())
    }

    @Test
    @DisplayName("Echter Server: Einmalpasswort wechseln, Zwei-Faktor-Anmeldung mit Code und Wiederherstellungscode")
    fun liveOneTimePasswordAndTwoFactor() = runBlocking {
        assumeTrue(server != null, "ESTRICHONE_LIVE_SERVER nicht gesetzt")
        // Administrator legt eine Person an (Einmalpasswort), über die Web-Schnittstelle der API.
        val admin = EstrichOneApi(server!!, MemorySessionStore(), SoftwareDeviceKeys())
        val adminTokens = admin.signIn(login, password, "Testtelefon", null)
        admin.bindDevice(DeviceKind.Personal, null, phone) // Apps brauchen ein gebundenes, freigegebenes Gerät
        val userName = "zf.android.${System.nanoTime() % 100000}"
        val created = Live.post(server, "users", adminTokens.accessToken,
            """{"displayName":"Zwei Faktor Android","userName":"$userName","roleIds":["01a00000-0000-7000-8000-000000000002"]}""")
        val oneTime = Live.string(created, "oneTimePassword")

        val api = EstrichOneApi(server, MemorySessionStore(), SoftwareDeviceKeys())
        assertTrue(api.signIn(userName, oneTime, "Testtelefon").mustChangePassword)
        val blocked = assertThrows<ApiException> { runBlocking { api.bindDevice(DeviceKind.Personal, null, phone) } }
        assertEquals("PASSWORD_CHANGE_REQUIRED", blocked.code)
        val newPassword = "Zwei-Faktor-Android-2026!"
        api.changePassword(oneTime, newPassword)

        val first = api.signIn(userName, newPassword, "Testtelefon")
        val setup = Live.post(server, "auth/two-factor/setup", first.accessToken, """{"currentPassword":"$newPassword"}""")
        val secret = Live.base32(Live.string(setup, "secret"))
        val step = System.currentTimeMillis() / 1000 / 30
        val enabled = Live.post(server, "auth/two-factor/enable", first.accessToken, """{"code":"${Live.totp(secret, step)}"}""")
        val recovery = Live.firstRecoveryCode(enabled)

        val required = assertThrows<ApiException> { runBlocking { api.signIn(userName, newPassword, "Testtelefon") } }
        assertTrue(required.requiresTwoFactorCode)
        val invalid = assertThrows<ApiException> { runBlocking { api.signIn(userName, newPassword, "Testtelefon", Live.totp(secret, step + 5)) } }
        assertTrue(invalid.isInvalidTwoFactorCode)
        api.signIn(userName, newPassword, "Testtelefon", Live.totp(secret, step + 1))
        api.bindDevice(DeviceKind.Personal, null, phone)
        // Erneuern braucht keinen Code.
        assertTrue(api.restore())
        api.signIn(userName, newPassword, "Testtelefon", recovery.uppercase())
        val reused = assertThrows<ApiException> { runBlocking { api.signIn(userName, newPassword, "Testtelefon", recovery) } }
        assertTrue(reused.isInvalidTwoFactorCode)
    }

    @Test
    @DisplayName("Echter Server: Offline erfassen, synchronisieren (Push, Foto-Upload, Pull) und auf zweitem Gerät sehen")
    fun liveOfflineSync() = runBlocking {
        assumeTrue(server != null, "ESTRICHONE_LIVE_SERVER nicht gesetzt")
        val api = EstrichOneApi(server!!, MemorySessionStore(), SoftwareDeviceKeys())
        api.signIn(login, password, "Testtelefon")
        api.bindDevice(DeviceKind.Personal, null, phone)
        val store = LocalStore(MemoryStorage())
        val files = MemoryFileVault()
        val service = BauakteService(store, files) { api.user?.id }
        val engine = SyncEngine(store, ApiSyncTransport(api), files)
        assertEquals(SyncOutcome.Completed, engine.synchronize(includeScope = true))

        val id = service.createBauakte("Android-Sync ${System.nanoTime()}", "Ahornweg 3", "84028", "Landshut", BauakteTemplate.NewBuild,
            newCustomer = NewCustomer("Familie Android", phone = "0171 1"))
        service.addNote(id, "Schlüssel beim Nachbarn", pinned = true)
        service.addTask(id, WorkItemKind.Defect, "Riss im Flur")
        service.saveRoom(id, null, "Wohnen", "EG", 41.2, 65, 40, true, RoomStatus.Planned, null)
        val image = java.awt.image.BufferedImage(64, 48, java.awt.image.BufferedImage.TYPE_INT_RGB)
        val jpeg = java.io.ByteArrayOutputStream().also { javax.imageio.ImageIO.write(image, "jpg", it) }.toByteArray()
        val fileId = service.addFile(id, "photo", jpeg, "Foto.jpg", "image/jpeg", caption = "Einfahrt")
        // Video des Tages im Bautagebuch (Kopf einer MP4-Datei genügt dem Server), Länge für Anzeige und PDF.
        val movie = byteArrayOf(0, 0, 0, 0x18) + "ftypisom".toByteArray() + ByteArray(2048)
        val videoId = service.addFile(id, "video", movie, "Video.mp4", "video/mp4", durationSeconds = 42)
        service.addDiary(id, java.time.LocalDate.now(), "Randdämmstreifen gesetzt", DiaryWeather.Sunny, 12, 3,
            photoFileIds = listOf(fileId), videoFileIds = listOf(videoId))
        service.updateBauakte(id, mapOf("city" to "Ergolding"))

        assertEquals(SyncOutcome.Completed, engine.synchronize())
        assertTrue(store.rejected().isEmpty(), store.rejected().joinToString { "${it.type}: ${it.errorMessage}" })
        assertTrue(store.summary().isSettled)
        val synced = service.bauakte(id)!!
        assertNotNull(synced.number)
        assertEquals("Ergolding", synced.city)
        assertEquals("Familie Android", service.contact(synced.customerId)!!.name)
        assertTrue(service.file(fileId)!!.isStoredOnServer)
        assertEquals(42, service.file(videoId)!!.durationSeconds)
        assertEquals(listOf(videoId.lowercase()), service.diary(id).single().videoFileIds)

        // Zweites Gerät desselben Benutzers: Erstabgleich bringt alles mit.
        val other = EstrichOneApi(server, MemorySessionStore(), SoftwareDeviceKeys())
        other.signIn(login, password, "Zweitgerät")
        other.bindDevice(DeviceKind.Personal, null, phone)
        val otherStore = LocalStore(MemoryStorage())
        val otherService = BauakteService(otherStore, MemoryFileVault()) { other.user?.id }
        assertEquals(SyncOutcome.Completed, SyncEngine(otherStore, ApiSyncTransport(other), MemoryFileVault()).synchronize(includeScope = true))
        assertEquals(synced.number, otherService.bauakte(id)!!.number)
        assertTrue(otherService.notes(id).single().isPinned)
        assertEquals("Riss im Flur", otherService.tasks(id).single().title)
        assertEquals(1, otherService.diary(id).size)
        assertEquals("Wohnen", otherService.rooms(id).single().name)
        assertEquals("Einfahrt", otherService.photos(id).single { it.isPhoto }.caption)
        assertEquals(listOf(fileId.lowercase()), otherService.diary(id).single().photoFileIds)
        assertTrue(other.bytes("files/$fileId/content")!!.isNotEmpty())
        assertNotNull(other.systemNotices())
        assertNotNull(other.notifications())
    }

    @Test
    @DisplayName("Echter Server: Schnelldisposition mit Konfliktprüfung, Reihenfolge, Uhrzeit, Freigabe, nächstem freien Tag")
    fun liveDispatch() = runBlocking {
        assumeTrue(server != null, "ESTRICHONE_LIVE_SERVER nicht gesetzt")
        val api = EstrichOneApi(server!!, MemorySessionStore(), SoftwareDeviceKeys())
        val tokens = api.signIn(login, password, "Testtelefon")
        api.bindDevice(DeviceKind.Personal, null, phone)
        val crewId = Ids.v7()
        api.send<kotlinx.serialization.json.JsonObject>("PUT", "planning/crews/$crewId", json("name" to "Kolonne Android ${System.nanoTime() % 100000}",
            "leaderUserId" to tokens.user.id, "memberUserIds" to listOf(tokens.user.id), "color" to "#2F80ED"))
        val first = api.createBauakte(CreateBauakteRequest(EstrichOneApi.newId(), "Dispo A ${System.nanoTime()}", city = "Landshut"))
        val second = api.createBauakte(CreateBauakteRequest(EstrichOneApi.newId(), "Dispo B ${System.nanoTime()}", city = "Ergolding"))
        val desk = DispatchDesk(api, MemoryStorage())
        val day = java.time.LocalDate.now(Dates.zone).plusDays(21).toString()

        val plan = desk.load(day).plan!!
        assertTrue(plan.canPlan)
        assertNotNull(plan.crew(crewId))
        val assignA = PlanChange.Assign(Ids.v7(), first.id, first.title, crewId, day, "Erstbegehung", "07:00:00", "09:00:00")
        assertNotNull(desk.check(assignA))
        assertTrue(desk.perform(assignA) is PlanOutcome.Applied)
        val assignB = PlanChange.Assign(Ids.v7(), second.id, second.title, crewId, day, "Estrich einbringen", "10:00:00", null)
        assertTrue(desk.perform(assignB) is PlanOutcome.Applied)
        val crew = desk.load(day).plan!!.crew(crewId)!!
        assertEquals(listOf(assignA.id, assignB.id), crew.stops.map { it.assignmentId })

        val order = PlanOrder.change(crew, day, PlanOrder.move(crew.stops.map { it.assignmentId }, 1, 0))!!
        val ordered = (desk.perform(order) as PlanOutcome.Applied).plan!!.crew(crewId)!!
        assertEquals(listOf(assignB.id, assignA.id), ordered.stops.map { it.assignmentId })
        assertEquals("07:00", ordered.stops.first().startText)

        val time = PlanChange.Move(assignA.id, first.title, startTime = "13:00:00", endTime = "14:30:00", setTime = true)
        assertTrue(desk.perform(time) is PlanOutcome.Applied, "Uhrzeit")
        assertEquals("13:00 bis 14:30", desk.load(day).plan!!.crew(crewId)!!.stops.first { it.assignmentId == assignA.id }.timeText)

        assertEquals("Plan freigegeben", (desk.release(java.time.LocalDate.parse(day), java.time.LocalDate.parse(day), "Test") as PlanOutcome.Applied).message)
        assertEquals(0, desk.load(day).plan!!.release!!.changedCount)
        assertTrue(desk.perform(PlanChange.Remove(assignA.id, first.title)) is PlanOutcome.Applied)
        assertTrue(desk.load(day).plan!!.release!!.changedCount >= 1)
        assertTrue(desk.withdraw(java.time.LocalDate.parse(day)) is PlanOutcome.Applied)
        assertEquals(null, desk.load(day).plan!!.release)

        val next = desk.perform(PlanChange.NextFreeDay(assignB.id, second.title)) as PlanOutcome.Applied
        assertTrue(next.message.startsWith("Verschoben auf "), next.message)
        api.planningBacklog()
        api.planningResources()
        // Rückgabe Unit: JUnit führt Testmethoden mit Rückgabewert sonst stillschweigend nicht aus.
        Unit
    }

    @Test
    @DisplayName("Echter Server: Tagesbesetzung laden, Person herausnehmen und wieder einteilen, Besetzung übernehmen")
    fun liveDailyStaffing() = runBlocking {
        assumeTrue(server != null, "ESTRICHONE_LIVE_SERVER nicht gesetzt")
        val api = EstrichOneApi(server!!, MemorySessionStore(), SoftwareDeviceKeys())
        val tokens = api.signIn(login, password, "Testtelefon")
        api.bindDevice(DeviceKind.Personal, null, phone)
        val me = tokens.user.id
        val crewId = Ids.v7()
        api.send<kotlinx.serialization.json.JsonObject>("PUT", "planning/crews/$crewId", json("name" to "Kolonne Besetzung ${System.nanoTime() % 100000}",
            "leaderUserId" to me, "memberUserIds" to listOf(me), "color" to "#3A9D6B"))
        val site = api.createBauakte(CreateBauakteRequest(EstrichOneApi.newId(), "Besetzung ${System.nanoTime()}", city = "Landshut"))
        val day = java.time.LocalDate.now(Dates.zone).plusDays(23).toString()
        val desk = StaffingDesk(api, MemoryStorage())
        val assign = PlanChange.Assign(Ids.v7(), site.id, site.title, crewId, day, "Estrich einbringen", "07:00:00", "12:00:00")
        assertTrue(desk.dispatch.perform(assign) is PlanOutcome.Applied)

        val loaded = desk.load(day)
        assertTrue(loaded.isCurrent, loaded.message ?: "")
        val job = loaded.day!!.job(assign.id)!!
        assertEquals(crewId, job.crewId)
        assertTrue(job.contains(me), "Stammbesetzung als Vorschlag")
        assertTrue(DailyStaffing.groups(loaded.day!!).any { it.crewId == crewId })

        assertTrue(desk.perform(day, DailyStaffing.removing(me, assign.id, loaded.day!!), "herausnehmen") is PlanOutcome.Applied)
        val empty = desk.load(day).day!!
        assertTrue(empty.job(assign.id)!!.isUnstaffed)
        assertTrue(desk.perform(day, DailyStaffing.adding(me, assign.id, empty), "einteilen") is PlanOutcome.Applied)
        assertTrue(desk.load(day).day!!.job(assign.id)!!.contains(me))

        val next = java.time.LocalDate.parse(day).plusDays(1).toString()
        val copied = desk.copy(StaffingCopy.Request(day, next, 1, overwrite = false))
        assertTrue(copied is PlanOutcome.Applied, copied.toString())
        assertTrue(desk.dispatch.perform(PlanChange.Remove(assign.id, site.title)) is PlanOutcome.Applied)
    }

    @Test
    @DisplayName("Echter Server: falsches Passwort und Problem melden")
    fun liveWrongPasswordAndReportProblem() = runBlocking {
        assumeTrue(server != null, "ESTRICHONE_LIVE_SERVER nicht gesetzt")
        val api = EstrichOneApi(server!!, MemorySessionStore(), SoftwareDeviceKeys())

        val error = assertThrows<ApiException> { runBlocking { api.signIn(login, "falsch-falsch-falsch", "Testtelefon") } }
        api.signIn(login, password, "Testtelefon")
        api.bindDevice(DeviceKind.Personal, null, phone)
        val ticket = api.reportProblem("Kamera startet nicht", null, blocked = false, appVersion = "0.1.0", osVersion = "16")

        assertEquals(401, error.status)
        assertEquals("Anmeldename oder Passwort ist nicht korrekt.", error.message)
        assertNotNull(ticket.summary.number)
    }
}

/** Hilfen nur für den Live-Test: rohe Aufrufe der Verwaltung und TOTP wie eine Authenticator-App (RFC 6238). */
private object Live {
    private val http = okhttp3.OkHttpClient()

    fun post(server: String, path: String, token: String, json: String): kotlinx.serialization.json.JsonObject {
        val url = EstrichOneApi.normalize(server).newBuilder().addPathSegments("api/v1/$path").build()
        val request = okhttp3.Request.Builder().url(url).header("Authorization", "Bearer $token")
            .post(json.toRequestBody("application/json".toMediaType()))
            .build()
        http.newCall(request).execute().use { response ->
            val body = response.body?.string().orEmpty()
            check(response.isSuccessful) { "$path: ${response.code} $body" }
            return kotlinx.serialization.json.Json.parseToJsonElement(body) as kotlinx.serialization.json.JsonObject
        }
    }

    fun string(json: kotlinx.serialization.json.JsonObject, key: String): String =
        (json[key] as kotlinx.serialization.json.JsonPrimitive).content

    fun firstRecoveryCode(json: kotlinx.serialization.json.JsonObject): String =
        ((json["recoveryCodes"] as kotlinx.serialization.json.JsonArray)[0] as kotlinx.serialization.json.JsonPrimitive).content

    fun base32(text: String): ByteArray {
        val alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"
        var buffer = 0L
        var bits = 0
        val out = java.io.ByteArrayOutputStream()
        for (c in text.uppercase()) {
            if (c == '=' || c == ' ') continue
            buffer = (buffer shl 5) or alphabet.indexOf(c).toLong()
            bits += 5
            if (bits >= 8) {
                bits -= 8
                out.write(((buffer shr bits) and 0xFF).toInt())
            }
        }
        return out.toByteArray()
    }

    fun totp(secret: ByteArray, step: Long): String {
        val mac = javax.crypto.Mac.getInstance("HmacSHA1")
        mac.init(javax.crypto.spec.SecretKeySpec(secret, "HmacSHA1"))
        val hash = mac.doFinal(java.nio.ByteBuffer.allocate(8).putLong(step).array())
        val offset = hash[hash.size - 1].toInt() and 0x0F
        val binary = ((hash[offset].toInt() and 0x7F) shl 24) or ((hash[offset + 1].toInt() and 0xFF) shl 16) or
            ((hash[offset + 2].toInt() and 0xFF) shl 8) or (hash[offset + 3].toInt() and 0xFF)
        return "%06d".format(binary % 1_000_000)
    }
}

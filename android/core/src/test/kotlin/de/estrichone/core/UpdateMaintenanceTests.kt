package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test
import java.time.Instant

class UpdateMaintenanceTests {
    private val now = Instant.parse("2026-11-12T10:00:00Z")
    private fun at(seconds: Long) = now.plusSeconds(seconds).toString()
    private fun state(phase: String, from: Long, to: Long?, message: String? = null) =
        UpdateMaintenance("u1", phase, "1.0.15", "1.0.16", at(-120), at(from), to?.let { at(it) }, message)

    @Test
    @DisplayName("Update: Feld update in /system/notices wird gelesen, unbekannte Phasen ignoriert")
    fun decode() {
        val json = """{"announcements":[],"maintenance":null,"serverTime":"2026-11-12T10:00:00Z",
            "update":{"id":"u1","phase":"announce","fromVersion":"1.0.15","targetVersion":"1.0.16","startedAt":"2026-11-12T10:00:00Z",
            "phaseStartedAt":"2026-11-12T10:00:00Z","phaseEndsAt":"2026-11-12T10:01:00Z","expiresAt":"2026-11-12T16:00:00Z","source":"update.sh"}}"""
        val notices = EstrichOneApi.json.decodeFromString(SystemNotices.serializer(), json)
        assertEquals("announce", notices.activeUpdate?.phase)
        assertEquals("1.0.16", notices.activeUpdate?.targetVersion)
        val unknown = EstrichOneApi.json.decodeFromString(SystemNotices.serializer(), """{"update":{"id":"x","phase":"bunt"}}""")
        assertNull(unknown.activeUpdate)
        assertNull(EstrichOneApi.json.decodeFromString(SystemNotices.serializer(), "{}").activeUpdate)
    }

    @Test
    @DisplayName("Update: Ankündigung mit Countdown, danach Wartungsbildschirm")
    fun announce() {
        assertEquals("0:59", UpdatePresentation.clock(59.0))
        assertEquals("1:00", UpdatePresentation.clock(59.2))
        assertEquals("0:00", UpdatePresentation.clock(-4.0))
        val view = UpdatePresentation.screen(state("announce", -1, 59), now)
        assertTrue(view.banner)
        assertFalse(view.page)
        assertEquals("Update auf Version 1.0.16 beginnt in 0:59. Bitte speichern Sie Ihre Arbeit. Offene Änderungen werden jetzt übertragen.", view.bannerText)
        assertEquals(listOf("now", "todo", "todo"), view.steps.map { it.second })
        val late = UpdatePresentation.screen(state("announce", -61, -1), now)
        assertTrue(late.page)
        assertEquals("Update wird eingespielt", late.title)
    }

    @Test
    @DisplayName("Update: Phasen, Fortschritt, Rücknahme und Fehlschlag")
    fun phases() {
        val update = UpdatePresentation.screen(state("update", -30, 30), now)
        assertEquals("Mindestens noch", update.countdownLabel)
        assertEquals("0:30", update.countdown)
        assertEquals(0.5f, update.progress, 0.01f)
        assertEquals(listOf("done", "now", "todo"), update.steps.map { it.second })
        val finish = UpdatePresentation.screen(state("finish", -15, 45), now)
        assertEquals("Update wird abgeschlossen", finish.title)
        assertEquals("Freigabe in", finish.countdownLabel)
        assertEquals("0:45", finish.countdown)
        assertEquals("Rücknahme", UpdatePresentation.screen(state("rollback", 0, null), now).steps[2].first)
        val failed = UpdatePresentation.screen(state("failed", 0, null, "Datenbank startet nicht."), now)
        assertTrue(failed.failed)
        assertEquals("Datenbank startet nicht. Der Administrator ist informiert.", failed.text)
        assertEquals("Gesperrt, bis das Problem behoben ist", failed.countdownLabel)
        assertEquals("EstrichONE wurde auf Version 1.0.16 aktualisiert. Bitte erneut anmelden.", UpdatePresentation.doneText("1.0.16", false))
    }

    private fun notices(maintenance: String, update: String = "null") = EstrichOneApi.json.decodeFromString(SystemNotices.serializer(),
        """{"announcements":[],"maintenance":$maintenance,"update":$update}""")

    @Test
    fun appSperreNachSchalterUndBeimUpdateImmer() {
        fun window(active: Boolean, extra: String = "") = """{"active":$active,"startsAt":"${at(-60)}"$extra}"""
        val rejected = SyncOutcome.Maintenance("Umzug")
        fun locks(outcome: SyncOutcome?, notices: SystemNotices?) = AppLockRule.maintenanceLocks(outcome, notices, now)
        assertFalse(locks(rejected, notices(window(true, ",\"lockApps\":false"))))
        assertTrue(locks(rejected, notices(window(true, ",\"lockApps\":true"))))
        // Älterer Server ohne Angabe, Wartung am Server ohne Hinweise, noch geplante Wartung.
        assertTrue(locks(rejected, notices(window(true))))
        assertTrue(locks(rejected, null))
        assertTrue(locks(rejected, notices(window(false, ",\"lockApps\":false"))))
        // Administratoren arbeiten weiter; ein 503 ohne Angaben (Proxy) sperrt nicht.
        assertFalse(locks(SyncOutcome.Completed, notices(window(true))))
        assertFalse(locks(SyncOutcome.Maintenance("x", declared = false), null))
        // Update sperrt auch, wenn die Wartung die Apps offen lässt.
        assertTrue(locks(rejected, notices(window(true, ",\"lockApps\":false"), """{"id":"u1","phase":"update","phaseEndsAt":"${at(30)}"}""")))
        for (phase in listOf("update", "finish", "rollback", "failed")) assertTrue(AppLockRule.updateLocks(state(phase, -5, 30), now))
        assertFalse(AppLockRule.updateLocks(state("announce", -5, 30), now))
        assertTrue(AppLockRule.updateLocks(state("announce", -65, -5), now))
        assertFalse(AppLockRule.updateLocks(null, now))
    }

    @Test
    fun standDesUpdatesNebenDerApi() = kotlinx.coroutines.runBlocking {
        var expires = at(3600)
        val paths = mutableListOf<String>()
        val http = okhttp3.OkHttpClient.Builder().addInterceptor { chain ->
            paths += chain.request().url.encodedPath
            okhttp3.Response.Builder().request(chain.request()).protocol(okhttp3.Protocol.HTTP_1_1).code(200).message("OK")
                .body(okhttp3.ResponseBody.create(null, """{"id":"u1","phase":"update","expiresAt":"$expires","source":"update.sh"}""")).build()
        }.build()
        val api = EstrichOneApi("https://estrich.example.com", MemorySessionStore(), SoftwareDeviceKeys(), http)
        assertEquals("update", api.updateStatus(now)?.phase)
        expires = at(-1)
        assertEquals(null, api.updateStatus(now))
        assertEquals(listOf("/update-status.json", "/update-status.json"), paths)
    }

    @Test
    fun hinweiseAufHeuteUndLeiste() {
        fun item(id: String, kind: NoticeItem.Kind, hours: Long? = null) =
            NoticeItem(id, kind, id, "", "", "", "", "", hours?.let { now.plusSeconds(it * 3600) }, null)
        val list = listOf(item("c", NoticeItem.Kind.Critical), item("w", NoticeItem.Kind.Warning), item("m", NoticeItem.Kind.Maintenance), item("i", NoticeItem.Kind.Info))
        val (cards, rest) = NoticePresentation.today(list)
        assertEquals(listOf("c", "w"), cards.map { it.id })
        assertEquals(listOf("m", "i"), rest.map { it.id })
        assertTrue(NoticePresentation.showsInStrip(item("m", NoticeItem.Kind.Maintenance, 23), now))
        assertFalse(NoticePresentation.showsInStrip(item("m", NoticeItem.Kind.Maintenance, 25), now))
        assertTrue(NoticePresentation.showsInStrip(list[0], now))
        assertFalse(NoticePresentation.showsInStrip(list[3], now))
    }
}

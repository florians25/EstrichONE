package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.time.Instant

class ServerProblemTests {
    private val trace = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"

    @Test
    fun jederFehlerHatEinenRuhigenZustand() {
        val unreachable = ServerProblem.of(ApiException(0, "NETWORK", "x"))!!
        assertEquals(ServerProblemKind.Unreachable, unreachable.kind)
        assertEquals("Server nicht erreichbar", unreachable.title)
        assertTrue(unreachable.retryable)
        assertTrue(unreachable.keepsLocalDataUsable)
        assertTrue(unreachable.hint.contains("automatisch"))
        assertEquals(ServerProblemKind.Offline, ServerProblem.of(ApiException(0, "NETWORK", "x"), deviceOnline = false)!!.kind)
        assertEquals(ServerProblemKind.Timeout, ServerProblem.of(ApiException(0, ApiException.TIMEOUT_CODE, "x"))!!.kind)
        assertEquals(ServerProblemKind.Unreachable, ServerProblem.of(ApiException(502, "SERVER_UNAVAILABLE", "x"))!!.kind)
        val maintenance = ServerProblem.of(ApiException(503, "MAINTENANCE", "Umzug auf neue Hardware."))!!
        assertEquals(ServerProblemKind.Maintenance, maintenance.kind)
        assertEquals("Umzug auf neue Hardware.", maintenance.text)
        assertEquals(ServerProblemKind.SessionExpired, ServerProblem.of(ApiException(401, "UNAUTHORIZED", "x"))!!.kind)
        assertEquals(listOf(ServerProblemAction.SignIn), ServerProblem.sessionExpired().actions)
        assertEquals(ServerProblemKind.Forbidden, ServerProblem.of(ApiException(403, "FORBIDDEN", "x"))!!.kind)
        val gone = ServerProblem.of(ApiException(404, "NOT_FOUND", "x"))!!
        assertEquals(ServerProblemKind.NotFound, gone.kind)
        assertFalse(gone.retryable)
        assertFalse(gone.keepsLocalDataUsable)
        assertTrue(ServerProblem.update("1.2.0").text.contains("Version 1.2.0"))
    }

    @Test
    fun serverfehlerMitFehlernummerZumKopieren() {
        val problem = ServerProblem.of(ApiException(500, "INTERNAL_ERROR", "Interner Fehler", trace))!!
        assertEquals(ServerProblemKind.ServerError, problem.kind)
        assertEquals("4bf92f3577b34da6a3ce929d0e0e4736", problem.shortRequestId)
        assertTrue(ServerProblemAction.CopyDetails in problem.actions)
        val details = problem.details("Bauakte", Instant.parse("2026-12-15T08:00:00Z"))
        assertTrue(details.contains("Fehlernummer: 4bf92f3577b34da6a3ce929d0e0e4736"))
        assertTrue(details.contains("Status: 500"))
        assertTrue(details.contains("Bildschirm: Bauakte"))
        assertFalse(details.contains("Interner Fehler"))
        // Ohne Kennung kein „Details kopieren“.
        assertFalse(ServerProblemAction.CopyDetails in ServerProblem.of(ApiException(500, null, "x"))!!.actions)
    }

    @Test
    fun stoerungBeimAbgleichHatEineEigeneSeite() {
        val failure = ServerProblem.systemFailure(ApiException(500, "INTERNAL", "x"))
        assertEquals("Technische Störung", failure?.title)
        assertEquals(ServerProblemKind.Unreachable, ServerProblem.systemFailure(ApiException(502, null, "x"))?.kind)
        assertNull(ServerProblem.systemFailure(ApiException(503, "MAINTENANCE", "x")))
        assertNull(ServerProblem.systemFailure(ApiException(422, null, "x")))
        assertEquals(listOf(2), (0..3).filter { ServerProblem.opensPage(it) })
    }

    @Test
    fun formularfehlerBleibenAnOrtUndStelle() {
        assertNull(ServerProblem.of(ApiException(400, "VALIDATION", "x")))
        assertNull(ServerProblem.of(ApiException(409, "CONFLICT", "x")))
        assertNull(ServerProblem.of(ApiException(403, "PASSWORD_CHANGE_REQUIRED", "x")))
        assertNull(ServerProblem.of(ApiException(0, Feedback.CERTIFICATE_CODE, "x")))
        assertNull(ServerProblem.of(IllegalStateException("x")))
    }

    @Test
    fun keineTrennstricheUndKeineTechnik() {
        val all = listOf(ServerProblem.offline(), ServerProblem.unreachable(), ServerProblem.timeout(), ServerProblem.maintenance(null),
            ServerProblem.update(null), ServerProblem.serverError(500, trace), ServerProblem.sessionExpired(), ServerProblem.forbidden(),
            ServerProblem.notFound())
        for (p in all) {
            val text = "${p.title} ${p.text} ${p.hint}"
            assertFalse(text.contains(" – ") || text.contains(" - "), text)
            assertFalse(Regex("Exception|Stack|HTTP", RegexOption.IGNORE_CASE).containsMatchIn(text), text)
        }
    }
}

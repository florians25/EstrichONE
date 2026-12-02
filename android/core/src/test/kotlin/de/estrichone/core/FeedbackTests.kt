package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class FeedbackTests {
    @Test
    fun signInErrors() {
        val wrong = Feedback.of(ApiException(401, "INVALID_CREDENTIALS", "Anmeldename oder Passwort ist nicht korrekt."))
        assertEquals(Feedback(FeedbackKind.Error, "Anmeldename oder Passwort ist nicht korrekt."), wrong)
        val locked = Feedback.of(ApiException(429, "LOGIN_LOCKED", "Die Anmeldung ist vorübergehend gesperrt."))
        assertTrue(locked.text.contains("vorübergehend gesperrt"))
        assertTrue(locked.text.contains("entsperren"))
        assertFalse(locked.retryable)
        val offline = Feedback.of(ApiException(0, "NETWORK", "Der Server ist nicht erreichbar."))
        assertTrue(offline.retryable)
        assertTrue(offline.text.startsWith("Server nicht erreichbar"))
        val certificate = Feedback.of(ApiException(0, Feedback.CERTIFICATE_CODE, "Das Sicherheitszertifikat des Servers ist ungültig."))
        assertFalse(certificate.retryable)
        assertTrue(certificate.text.contains("Sicherheitszertifikat"))
        assertEquals("Fehler: ${certificate.text}", certificate.announcement)
    }

    @Test
    fun retryAndDismissal() {
        assertTrue(Feedback.of(ApiException(500, null, "Interner Fehler")).retryable)
        assertFalse(Feedback.of(ApiException(503, "MAINTENANCE", "Wartung")).retryable)
        assertFalse(Feedback.of(ApiException(422, "INVALID", "Ungültig")).retryable)
        assertEquals(4_000L, Feedback.autoDismissMillis(FeedbackKind.Success))
        assertEquals(4_000L, Feedback.autoDismissMillis(FeedbackKind.Info))
        assertNull(Feedback.autoDismissMillis(FeedbackKind.Error))
        assertNull(Feedback.autoDismissMillis(FeedbackKind.Warning))
    }
}

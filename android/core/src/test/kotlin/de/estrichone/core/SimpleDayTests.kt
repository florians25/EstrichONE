package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class SimpleDayTests {
    @Test
    @DisplayName("Uhrzeit ohne führende Null")
    fun times() {
        assertEquals("Von 7:00 bis 13:30 Uhr", SimpleDay.timeText("07:00", "13:30"))
        assertEquals("Ab 10:15 Uhr", SimpleDay.timeText("10:15:00", null))
        assertEquals("Den ganzen Tag", SimpleDay.timeText(null, null))
    }

    @Test
    @DisplayName("Vorlesen nennt alle Angaben als Sätze")
    fun spoken() {
        val job = SimpleDay.Job("Neubau Musterweg", "07:00", "13:00", "Musterweg 1, 12345 Musterstadt", "Estrich einbauen", "mit Ben Beispiel",
            "Randstreifen\nschneiden", "Schlüssel im Büro!", listOf("Kein Strom vor Ort"))
        assertEquals("Ihre Baustelle: Neubau Musterweg. Von 7:00 bis 13:00 Uhr. Adresse: Musterweg 1, 12345 Musterstadt. Arbeit: Estrich einbauen. " +
            "Sie arbeiten mit Ben Beispiel. Achtung: Kein Strom vor Ort. Noch zu tun: Randstreifen schneiden. Hinweis vom Büro: Schlüssel im Büro!",
            SimpleDay.spokenText(job))
    }

    @Test
    @DisplayName("Fehlende Angaben entfallen")
    fun minimal() = assertEquals("Ihre Baustelle: Halle. Den ganzen Tag. Sie arbeiten heute allein.",
        SimpleDay.spokenText(SimpleDay.Job("Halle", activity = " ", colleagues = "allein eingeteilt", notes = "")))
}

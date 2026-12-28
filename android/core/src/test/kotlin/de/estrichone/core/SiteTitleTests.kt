package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class SiteTitleTests {
    @Test
    @DisplayName("Nachname und Ort, gleiche Regel wie im Web und auf iOS")
    fun rule() {
        listOf(
            Triple("Markus Huber", false, "Huber, Landshut"), Triple("Frau Dr. Anna von der Heide", false, "von der Heide, Landshut"),
            Triple("Huber, Markus", false, "Huber, Landshut"), Triple("Familie Huber", false, "Huber, Landshut"),
            Triple("Wohnbau Süd", true, "Wohnbau Süd, Landshut"), Triple("Wohnbau Süd GmbH", false, "Wohnbau Süd GmbH, Landshut"),
            Triple("", false, "Birkenweg 14, Landshut"),
        ).forEach { (name, company, expected) -> assertEquals(expected, SiteTitle.suggest(name, company, " Birkenweg 14 ", "Landshut")) }
    }

    @Test
    @DisplayName("Fehlende Angaben")
    fun missing() {
        assertEquals("Huber, Birkenweg 14", SiteTitle.suggest("Markus Huber", street = "Birkenweg 14", city = null))
        assertEquals("Huber", SiteTitle.suggest("Markus Huber", street = null, city = null))
        assertEquals("", SiteTitle.suggest(null, street = null, city = "Landshut"))
    }
}

package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class PersonNameTests {
    private fun plain(text: String) = text.replace('\u00A0', ' ')

    @Test
    @DisplayName("Kurzform: gleiche Regel wie im Web und auf iOS")
    fun rule() {
        listOf(
            "Florian Scheibel" to "F. Scheibel", "  Florian   Scheibel " to "F. Scheibel", "Karl-Heinz Müller" to "K.-H. Müller",
            "Anna Maria Huber-Lang" to "A. Huber-Lang", "Anna von der Heide" to "A. von der Heide", "Dr. Eva Berg" to "E. Berg",
            "Scheibel, Florian" to "F. Scheibel", "Max Huber (Leitung)" to "M. Huber (Leitung)", "özlem Kaya" to "Ö. Kaya",
            "F. Scheibel" to "F. Scheibel", "Lager" to "Lager", "" to "",
        ).forEach { (full, short) -> assertEquals(short, plain(PersonName.short(full))) }
    }

    @Test
    @DisplayName("Gleiche Kurzformen in einer Liste stehen ausgeschrieben")
    fun duplicates() {
        assertEquals("Max Huber, Maria Huber, L. Brandl", plain(PersonName.list(listOf("Max Huber", "Maria Huber", "Lukas Brandl"))))
        assertEquals("M. Huber, L. Brandl", plain(PersonName.list(listOf("Max Huber", "Lukas Brandl"))))
    }
}

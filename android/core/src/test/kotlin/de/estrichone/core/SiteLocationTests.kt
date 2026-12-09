package de.estrichone.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DisplayName
import org.junit.jupiter.api.Test

class SiteLocationTests {
    private fun bauakte(vararg extra: Pair<String, Any?>) = Bauakte(LocalEntity(EntityTypes.BAUAKTE, "0193a1b2-0000-7000-8000-000000000001",
        json("title" to "EFH Ahornweg", "street" to "Ahornweg 3", "postalCode" to "84028", "city" to "Landshut", *extra), SyncState.Synced))

    @Test
    @DisplayName("Herkunft: aus der Adresse ermittelt bzw. von Hand mit Angebot „Standort aus Adresse übernehmen“")
    fun source() {
        val fromAddress = SiteLocationStatus.of(bauakte("latitude" to 48.5, "longitude" to 12.1, "locationSource" to "address"), canEdit = true)
        assertEquals(SiteLocationStatus("Aus der Baustellenadresse ermittelt", null, false, null), fromAddress)
        val manual = bauakte("latitude" to 48.5, "longitude" to 12.1, "locationSource" to "manual")
        assertEquals("Standort aus Adresse übernehmen", SiteLocationStatus.of(manual, canEdit = true).action)
        assertNull(SiteLocationStatus.of(manual, canEdit = false).action)
        // Ältere Server ohne Angabe: vorhandener Standort gilt als von Hand gesetzt.
        assertEquals("Von Hand festgelegt", SiteLocationStatus.of(bauakte("latitude" to 48.5, "longitude" to 12.1), canEdit = true).text)
        assertEquals("none", bauakte().geocodeState)
    }

    @Test
    @DisplayName("Laufende, fehlgeschlagene, unbekannte und ausgeschaltete Ermittlung")
    fun states() {
        assertEquals("Standort wird aus der Adresse ermittelt.", SiteLocationStatus.of(bauakte("geocodeState" to "pending"), true).text)
        val failed = SiteLocationStatus.of(bauakte("geocodeState" to "failed"), true)
        assertTrue(failed.warning)
        assertTrue(failed.hint!!.contains("später erneut"))
        assertEquals("Erneut versuchen", failed.action)
        assertTrue(SiteLocationStatus.of(bauakte("geocodeState" to "notFound"), true).hint!!.contains("nicht gefunden"))
        assertFalse(SiteLocationStatus.of(bauakte("geocodeState" to "disabled"), true).warning)
        assertTrue(SiteLocationStatus.isGeocodable("Ahornweg 3", null, "Landshut"))
        assertFalse(SiteLocationStatus.isGeocodable(" ", "84028", null))
    }

    @Test
    @DisplayName("Meldungen zu abgelehnten Anfragen")
    fun messages() {
        assertTrue(SiteLocationStatus.message(ApiException(422, "ADDRESS_NOT_FOUND", "x")).contains("nicht gefunden"))
        assertTrue(SiteLocationStatus.message(ApiException(0, null, "offline")).contains("Ohne Verbindung"))
    }
}

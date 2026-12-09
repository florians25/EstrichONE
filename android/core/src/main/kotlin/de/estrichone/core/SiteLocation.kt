package de.estrichone.core

import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject

/**
 * Anzeige zum Standort einer Bauakte: Herkunft (von Hand oder aus der Baustellenadresse), Hinweis bei Problemen der
 * automatischen Ermittlung und ob „Standort aus Adresse übernehmen“ angeboten wird. Gleicher Wortlaut wie im Web und unter iOS.
 */
data class SiteLocationStatus(val text: String?, val hint: String?, val warning: Boolean, val action: String?) {
    companion object {
        /** Wie der Server: Straße und PLZ oder Ort. */
        fun isGeocodable(street: String?, postalCode: String?, city: String?): Boolean =
            !street.isNullOrBlank() && (!postalCode.isNullOrBlank() || !city.isNullOrBlank())

        fun of(b: Bauakte, canEdit: Boolean): SiteLocationStatus {
            val offerable = canEdit && isGeocodable(b.street, b.postalCode, b.city)
            return when (b.geocodeState) {
                "pending" -> SiteLocationStatus("Standort wird aus der Adresse ermittelt.", null, false, null)
                "failed" -> SiteLocationStatus(null, "Der Standort konnte nicht aus der Adresse ermittelt werden, weil der Kartendienst nicht " +
                    "erreichbar war. EstrichONE versucht es automatisch später erneut.", true, if (offerable) "Erneut versuchen" else null)
                "notFound" -> SiteLocationStatus(null, "Der Kartendienst hat die Baustellenadresse nicht gefunden. Bitte prüfen Sie die Adresse.", true, null)
                "disabled" -> SiteLocationStatus(null, "Die automatische Standortermittlung ist ausgeschaltet.", false, null)
                else -> when {
                    !b.hasLocation -> SiteLocationStatus(null, null, false, null)
                    b.locationSource == "address" -> SiteLocationStatus("Aus der Baustellenadresse ermittelt", null, false, null)
                    // Von Hand gesetzt (auch ältere Server ohne Angabe zur Herkunft).
                    else -> SiteLocationStatus("Von Hand festgelegt", null, false, if (offerable) "Standort aus Adresse übernehmen" else null)
                }
            }
        }

        /** Meldung zu einer abgelehnten Anfrage „Standort aus Adresse übernehmen“. */
        fun message(error: ApiException): String = when {
            error.isOffline -> "Ohne Verbindung nicht möglich. Bitte später erneut versuchen."
            error.code == "ADDRESS_NOT_FOUND" -> "Der Kartendienst hat die Adresse nicht gefunden. Bitte prüfen Sie die Adresse."
            error.code == "ADDRESS_INCOMPLETE" -> "Für den Standort braucht die Baustellenadresse Straße und PLZ oder Ort."
            error.code == "GEOCODING_DISABLED" -> "Die automatische Standortermittlung ist ausgeschaltet."
            error.code == "GEOCODER_UNAVAILABLE" -> "Der Kartendienst ist gerade nicht erreichbar. Bitte später erneut versuchen."
            else -> error.message ?: "Der Standort konnte nicht übernommen werden."
        }
    }
}

/** „Standort aus Adresse übernehmen“: Der Server ermittelt den Standort sofort (online); danach die Bauakte abgleichen. */
suspend fun EstrichOneApi.locationFromAddress(bauakteId: String) =
    send<JsonElement>("POST", "bauakten/$bauakteId/location/from-address", JsonObject(emptyMap()))

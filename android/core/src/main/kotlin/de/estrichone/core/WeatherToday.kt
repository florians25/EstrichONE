package de.estrichone.core

import kotlinx.serialization.Serializable

/** Wetter von heute für die Startseite (wie WeatherToday.swift; vom Server, Quelle Deutscher Wetterdienst). */
@Serializable
data class WeatherToday(
    val condition: String,
    val text: String,
    val temperature: Int,
    val low: Int? = null,
    val high: Int? = null,
    val rainChance: Int? = null,
    val place: String? = null,
    val source: String? = null,
) {
    /** „4 °C“ */
    val temperatureText: String get() = "$temperature\u00A0°C"

    /** „1 bis 6 °C, Regen 70 %“; ohne Angaben `null`. Regen erst ab 20 %. */
    val detailText: String?
        get() = listOfNotNull(
            if (low != null && high != null) (if (low == high) "$low\u00A0°C" else "$low bis $high\u00A0°C") else null,
            rainChance?.takeIf { it >= 20 }?.let { "Regen $it\u00A0%" },
        ).takeIf { it.isNotEmpty() }?.joinToString(", ")
}

/** Wetter an der Baustelle, ohne Angabe am Lager. `null`: ausgeschaltet, ohne Standort, ohne Verbindung oder älterer Server. */
suspend fun EstrichOneApi.weatherToday(bauakteId: String?): WeatherToday? = try {
    send<WeatherToday>("GET", "weather/today", null, query = mapOf("bauakteId" to bauakteId))
} catch (e: kotlinx.coroutines.CancellationException) {
    throw e
} catch (_: Exception) {
    null
}

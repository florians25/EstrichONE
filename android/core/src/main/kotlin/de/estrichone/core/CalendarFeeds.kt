package de.estrichone.core

import kotlinx.serialization.Serializable

// Kalender abonnieren (iCal, wie EstrichCore Calendar/CalendarFeeds.swift): geheime Abo-Adresse für einen oder mehrere
// Kalender und die eigenen Einsätze. Die Adresse liefert der Server nur direkt nach dem Erzeugen oder Neuerzeugen.

/** Abo-Adresse (`CalendarFeedResponse`). */
@Serializable
data class CalendarFeed(
    val id: String,
    val name: String,
    val createdAt: String,
    val lastAccessAt: String? = null,
    val url: String? = null,
    val webcalUrl: String? = null,
    val calendarIds: List<String> = emptyList(),
    val includePlanning: Boolean = false,
    val label: String? = null,
    val calendarNames: List<String> = emptyList(),
) {
    /** Kurzbeschreibung: Kalender und Einsätze, sonst der Name. */
    val contents: String
        get() = (calendarNames + if (includePlanning) listOf("Meine Einsätze") else emptyList()).ifEmpty { listOf(name) }.joinToString(", ")

    /** Zum Abonnieren auf dem Gerät (webcal), sonst die https-Adresse. */
    val subscribeUrl: String? get() = webcalUrl ?: url
}

/** Neue Abo-Adresse (`POST calendar/feeds`). */
data class CalendarFeedRequest(val calendarIds: List<String>, val includePlanning: Boolean, val name: String?) {
    val isValid: Boolean get() = calendarIds.isNotEmpty() || includePlanning

    fun payload() = json("calendarIds" to calendarIds, "includePlanning" to includePlanning, "name" to name?.trim()?.ifEmpty { null })
}

/** Eigene Abo-Adressen (ohne die geheime Adresse). */
suspend fun EstrichOneApi.calendarFeeds(): List<CalendarFeed> = send("GET", "calendar/feeds", null)

/** Abo-Adresse erzeugen; die Antwort enthält die Adresse nur dieses eine Mal. */
suspend fun EstrichOneApi.createCalendarFeed(request: CalendarFeedRequest): CalendarFeed = send("POST", "calendar/feeds", request.payload())

/** Neue Adresse: die bisherige gilt sofort nicht mehr. */
suspend fun EstrichOneApi.rotateCalendarFeed(id: String): CalendarFeed = send("POST", "calendar/feeds/$id/rotate", null)

/** Adresse widerrufen: Abonnements erhalten nichts mehr. */
suspend fun EstrichOneApi.revokeCalendarFeed(id: String) = send<Unit>("DELETE", "calendar/feeds/$id", null)

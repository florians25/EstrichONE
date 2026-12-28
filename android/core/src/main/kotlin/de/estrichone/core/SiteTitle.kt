package de.estrichone.core

/**
 * Name des Bauvorhabens: Nachname des Kunden (bzw. Firma) und Ort, z. B. „Huber, Landshut“. Ohne Ort die Straße, ohne Kunde
 * Straße und Ort. Gleiche Regel wie im Web (`suggestedTitle`) und auf iOS (`SiteTitle`).
 */
object SiteTitle {
    fun suggest(customer: String?, isCompany: Boolean = false, street: String?, city: String?): String {
        val who = PersonName.surname(customer.orEmpty(), isCompany)
        val road = street.orEmpty().trim()
        val place = city.orEmpty().trim()
        val parts = if (who.isNotEmpty()) listOf(who, place.ifEmpty { road }) else if (road.isNotEmpty()) listOf(road, place) else emptyList()
        return parts.filter { it.isNotEmpty() }.joinToString(", ").take(200)
    }
}

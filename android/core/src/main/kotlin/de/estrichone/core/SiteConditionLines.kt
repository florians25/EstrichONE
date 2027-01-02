package de.estrichone.core

import kotlinx.serialization.json.JsonObject

/** Eine Baustellenbedingung zum Lesen, z. B. „Wasser vor Ort“: „Ja, Außenhahn an der Garage“. */
data class SiteCondition(
    val key: String,
    val label: String,
    val value: String,
    /** Kernaussage („Ja“, „Nein“, „Sattelzug möglich“); bei reinem Freitext `null`. */
    val status: String? = null,
    /** Zusatz zur Kernaussage (Ort, Hinweis zur Anlieferung) für eine eigene Zeile. */
    val note: String? = null,
    /** Vorhanden bzw. möglich, nicht vorhanden oder ohne Ja/Nein-Angabe (`null`). */
    val available: Boolean? = null,
)

/**
 * Baustellenbedingungen der Bauakte (`project`) als lesbare Zeilen, überall gleich wie auf dem Server (SiteConditions.cs), im Web und
 * in iOS: Zugang zum Gebäude, Anlieferung (Sattelzug), Mischplatz, Wasser, Strom, Restsand. Leere Angaben entfallen; „Nicht erfasst“
 * nur bei Wasser und Strom und nur, wenn sonst etwas erfasst ist. Werte beginnen groß („Ja, Unter dem Carport“, „Nein“).
 */
object SiteConditionLines {
    const val NOT_RECORDED = "Nicht erfasst"

    /** Für die Kolonne auf „Heute“: Zugang, Wasser, Strom, Restsand. */
    val CREW_KEYS = setOf("buildingAccess", "water", "power", "residualSand")

    private val residualSandDefaults = mapOf("container" to "Container", "bigPack" to "BigPack", "staysOnSite" to "Bleibt vor Ort")

    fun lines(project: JsonObject, lists: ValueLists? = null): List<SiteCondition> {
        fun text(value: String?): String? = value?.trim()?.takeIf { it.isNotEmpty() }
        fun join(first: String?, second: String?): String? = listOfNotNull(text(first), text(second)).joinToString(", ").takeIf { it.isNotEmpty() }
        fun supply(onSite: Boolean?, location: String?): String? = when (onSite) {
            true -> join("Ja", location)
            false -> "Nein"
            null -> null
        }

        val result = mutableListOf<SiteCondition>()
        fun add(key: String, label: String, value: String?, status: String? = null, note: String? = null, available: Boolean? = null) {
            text(value)?.let { result += SiteCondition(key, label, it, status, if (status == null) null else text(note), available) }
        }
        fun addSupply(key: String, label: String, value: String?, onSite: Boolean?, location: String?) =
            add(key, label, value, onSite?.let { if (it) "Ja" else "Nein" }, if (onSite == true) location else null, onSite)
        add("buildingAccess", "Zugang zum Gebäude", project.str("buildingAccess"))
        val trailer = when (project.bool("semiTrailerAccess")) {
            true -> "Sattelzug möglich"
            false -> "Kein Sattelzug"
            null -> null
        }
        add("delivery", "Anlieferung", join(trailer, project.str("semiTrailerNote")), trailer, project.str("semiTrailerNote"), project.bool("semiTrailerAccess"))
        val photos = project.strings("mixingSitePhotoIds").size
        add("mixingSite", "Mischplatz", text(project.str("mixingSite")) ?: when (photos) {
            0 -> null
            1 -> "1 Foto"
            else -> "$photos Fotos"
        })
        val water = supply(project.bool("waterOnSite"), project.str("waterOnSiteLocation"))
        val power = supply(project.bool("powerOnSite"), project.str("powerOnSiteLocation"))
        val sand = text(project.str("residualSand"))?.let { key ->
            lists?.label("residualSand", key)?.takeIf { it != key } ?: residualSandDefaults[key] ?: key
        }
        val any = result.isNotEmpty() || water != null || power != null || sand != null
        addSupply("water", "Wasser vor Ort", water ?: if (any) NOT_RECORDED else null, project.bool("waterOnSite"), project.str("waterOnSiteLocation"))
        addSupply("power", "Strom vor Ort", power ?: if (any) NOT_RECORDED else null, project.bool("powerOnSite"), project.str("powerOnSiteLocation"))
        add("residualSand", "Restsand", sand)
        return result
    }

    /** Alle Baustellenbedingungen in fester Reihenfolge; was fehlt, steht als „Nicht erfasst“ da (Übersicht der Bauakte). */
    fun allLines(project: JsonObject, lists: ValueLists? = null): List<SiteCondition> {
        val recorded = lines(project, lists).associateBy { it.key }
        return listOf("buildingAccess" to "Zugang zum Gebäude", "delivery" to "Anlieferung", "mixingSite" to "Mischplatz",
            "water" to "Wasser vor Ort", "power" to "Strom vor Ort", "residualSand" to "Restsand")
            .map { (key, label) -> recorded[key] ?: SiteCondition(key, label, NOT_RECORDED) }
    }

    /** Schlüssel des Formularfelds zu einer Bedingung (Wasser und Strom mit Ort, Anlieferung mit Hinweis). */
    fun fieldKey(key: String): String = when (key) {
        "delivery" -> "semiTrailerAccess"
        "water" -> "waterOnSite"
        "power" -> "powerOnSite"
        else -> key
    }

    /** Wunschtermin lesbar („15.03.2027“), sonst `null`. */
    fun desiredDateText(project: JsonObject): String? {
        val parts = project.str("desiredDate")?.take(10)?.split("-") ?: return null
        return if (parts.size == 3 && parts.all { it.isNotEmpty() }) "${parts[2]}.${parts[1]}.${parts[0]}" else null
    }
}

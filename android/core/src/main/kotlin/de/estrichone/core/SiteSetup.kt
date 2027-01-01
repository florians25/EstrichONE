package de.estrichone.core

import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlin.math.ceil
import kotlin.math.round

/**
 * Hilfen beim Anlegen einer Baustelle (wie EstrichCore `SiteSetup` auf iOS): Menge, Materialvorschlag, freie Kolonne und Kunde zur
 * Adresse. Alles sind Vorschläge, der Nutzer prüft und ändert sie. Den Aufbau gibt er selbst ein; ausgefüllt wird er nur aus einer
 * gewählten Anfrage oder Baustelle.
 */
object SiteSetup {
    private val decimals = java.text.DecimalFormatSymbols(java.util.Locale.GERMANY)

    private fun format(value: Double, digits: Int): String = java.text.DecimalFormat("#,##0." + "#".repeat(digits), decimals).format(value)

    /** Aufbau und Angaben einer vorhandenen Baustelle für eine neue: ohne Termine, Fläche, Fotos und Ortsangaben. */
    fun copied(project: Map<String, JsonElement>): Map<String, JsonElement> {
        val left = FormSchema.SITE_CONDITION_KEYS + setOf("desiredDate", "priority", "totalArea", "plannedStart", "plannedEnd", "siteAccess")
        return project.filter { (key, value) -> key !in left && !key.endsWith("PhotoIds") && value !is JsonNull }
    }

    // Menge und Material

    /** Estrichmenge in m³ aus Fläche und Nenndicke, auf eine Stelle gerundet. */
    fun volume(project: Map<String, JsonElement>): Double? {
        val p = JsonObject(project)
        val area = p.num("totalArea") ?: return null
        val thickness = p.num("nominalThicknessMm") ?: return null
        if (area <= 0 || thickness <= 0) return null
        return round(area * thickness / 100) / 10
    }

    /** „Ungefähr 9,3 m³ Estrich“. */
    fun volumeText(project: Map<String, JsonElement>): String? = volume(project)?.let { "Ungefähr ${format(it, 1)} m³ Estrich" }

    /**
     * Materialvorschlag aus Fläche und Aufbau. Überschlägige Mengen (Zementestrich: 300 kg Zement und 1,75 t Sand je m³, Dämmung mit 5 %
     * und Folie mit 10 % Zuschlag, ein Meter Randdämmstreifen je m²); die Positionen bleiben Entwürfe bis zur Prüfung.
     */
    fun materials(project: Map<String, JsonElement>, lists: ValueLists, neededBy: String? = null): List<ShoppingLine> {
        val p = JsonObject(project)
        val area = p.num("totalArea")?.takeIf { it > 0 } ?: return emptyList()
        val volume = volume(project)
        val screed = p.str("screedType")
        val leveling = p.str("baseLeveling")
        val heated = p.bool("underfloorHeating") == true
        val construction = p.str("construction")
        val lines = mutableListOf<ShoppingLine>()
        fun add(description: String, quantity: Double, unit: String, note: String = "") {
            if (quantity > 0) lines += ShoppingLine(description = description, quantity = quantity, unit = unit, notes = note, neededBy = neededBy, draft = true)
        }
        if (volume != null) when {
            screed == "ct" || (screed == null && leveling == "cement") -> {
                add("Estrichsand", ceil(volume * 1.75 * 2) / 2, "t")
                add("Zement", ceil(volume * 300 / 25), "Sack", "25 kg")
            }
            screed != null -> add(lists.label("screedType", screed) ?: "Estrich", volume, "m³")
            leveling != null -> add(lists.label("baseLeveling", leveling) ?: "Ausgleich", volume, "m³")
        }
        p.str("insulation")?.takeIf { it.isNotBlank() }?.let { insulation ->
            add(insulation + (p.num("insulationThicknessMm")?.let { ", ${it.toInt()} mm" } ?: ""), ceil(area * 1.05), "m²")
        }
        if (screed != null && construction != "bonded") {
            add("Randdämmstreifen", ceil(area), "m")
            add("PE-Folie", ceil(area * 1.1), "m²")
        }
        if (construction == "bonded") add("Haftbrücke", ceil(area), "m²")
        if (heated && screed == "ct") add("Estrichzusatz für Heizestrich", 1.0, "Stk", "Menge nach Angabe des Herstellers")
        if (heated) add("Fugenprofil", ceil(area / 40), "Stk")
        return lines
    }

    // Kolonne, Kunde und vorhandene Baustellen

    /** Kolonne für den Vorschlag: ohne Einsatz an diesem Tag und besetzt, die eigene zuerst. */
    fun freeCrew(plan: DayPlan): DayPlanCrew? = plan.sortedCrews.firstOrNull { it.stops.isEmpty() && (it.members.isEmpty() || it.available.isNotEmpty()) }

    private fun normalize(text: String?): String? = text?.let {
        java.text.Normalizer.normalize(it.lowercase().replace("ß", "ss"), java.text.Normalizer.Form.NFD).replace(Regex("\\p{M}+"), "")
            .replace(Regex("[^\\p{L}\\p{N}]+"), " ").trim().ifEmpty { null }
    }

    /** „Musterstr. 12“ = „Musterstraße 12“ = „Muster-Strasse 12“. */
    private fun normalizeStreet(street: String?): String? = normalize(street)?.replace(Regex("str(?=\\s|$)"), "strasse")?.replace(" ", "")

    private fun isHere(street: String?, city: String?, atStreet: String?, atCity: String?): Boolean {
        val wanted = normalizeStreet(street) ?: return false
        val place = normalize(city) ?: return false
        return wanted == normalizeStreet(atStreet) && place == normalize(atCity)
    }

    /** Kunde mit genau dieser Anschrift, sonst der Kunde einer vorhandenen Baustelle an dieser Adresse. */
    fun customer(street: String?, city: String?, contacts: List<Contact>, bauakten: List<Bauakte>): Contact? =
        contacts.firstOrNull { isHere(street, city, it.street, it.city) }
            ?: bauakten.firstOrNull { it.customerId != null && isHere(street, city, it.street, it.city) }?.let { site -> contacts.firstOrNull { it.id == site.customerId } }

    /** Vorhandene Bauakten an dieser Adresse. */
    fun sameAddress(street: String?, city: String?, bauakten: List<Bauakte>): List<Bauakte> = bauakten.filter { isHere(street, city, it.street, it.city) }

    // Anfrage

    /** Angaben einer Anfrage in die Felder der Bauakte: Fläche, Estrichart (Schlüssel oder Bezeichnung der Werteliste) und Wunschtermin. */
    fun project(inquiry: Inquiry, schema: FormSchema, lists: ValueLists): Map<String, JsonElement> {
        var result: Map<String, JsonElement> = emptyMap()
        fun set(key: String, value: JsonElement) {
            schema.fields.firstOrNull { it.key == key }?.let { result = BasicsGuide.setting(it, value, result) }
        }
        inquiry.areaSquareMeters?.takeIf { it > 0 }?.let { set("totalArea", JsonPrimitive(it)) }
        inquiry.desiredStart?.take(10)?.takeIf { ApiDate.day(it) != null }?.let { set("desiredDate", JsonPrimitive(it)) }
        inquiry.screedType?.trim()?.lowercase()?.takeIf { it.isNotEmpty() }?.let { screed ->
            lists.items("screedType").firstOrNull { it.key.lowercase() == screed || it.label.lowercase() == screed }?.let { set("screedType", JsonPrimitive(it.key)) }
        }
        return result
    }

    // Übersicht

    /** „Heizestrich CT-C25-F4, 65 mm“ aus den Angaben zum Aufbau. */
    fun buildUpText(project: Map<String, JsonElement>, lists: ValueLists): String? {
        val p = JsonObject(project)
        val screed = p.str("screedType")?.let { lists.short("screedType", it) }
        val strength = p.str("strengthClass")?.let { lists.label("strengthClass", it) }
        val leveling = p.str("baseLeveling")?.let { lists.label("baseLeveling", it) }
        // „CA-C25-F4“ nennt die Estrichart schon.
        val kind = if (strength != null && strength.startsWith("C") && strength.getOrNull(1)?.isLetter() == true) strength
            else listOfNotNull(screed, strength).joinToString("-")
        val heated = p.bool("underfloorHeating") == true || p.str("construction") == "heated"
        val name = listOfNotNull(if (heated) "Heizestrich" else null, kind.ifEmpty { leveling }).joinToString(" ").ifEmpty { null }
        return listOfNotNull(name, p.num("nominalThicknessMm")?.let { "${it.toInt()} mm" }).joinToString(", ").ifEmpty { null }
    }

    /** „142,5 m², EG und OG“. */
    fun areaText(project: Map<String, JsonElement>): String? {
        val p = JsonObject(project)
        val floors = p.str("floors").orEmpty().split(',').map { it.trim() }.filter { it.isNotEmpty() }
        val text = if (floors.size > 1) floors.dropLast(1).joinToString(", ") + " und " + floors.last() else floors.firstOrNull()
        return listOfNotNull(p.num("totalArea")?.let { "${format(it, 2)} m²" }, text).joinToString(", ").ifEmpty { null }
    }
}

/** Anlieferung auf der Baustelle, gespeichert in „Anlieferung mit Sattelzug möglich“ und dem Hinweis dazu. */
enum class SiteDelivery(val title: String) {
    SemiTrailer("Sattelzug"), Rigid("Solofahrzeug"), Van("Transporter");

    /** Setzt die Auswahl; ein eigener Hinweis bleibt stehen. */
    fun set(project: Map<String, JsonElement>): Map<String, JsonElement> {
        val words = JsonObject(project).str("semiTrailerNote").orEmpty().split(',').map { it.trim() }
            .filter { text -> text.isNotEmpty() && entries.none { "Nur ${it.title}" == text } }
        val note = (if (this == SemiTrailer) words else listOf("Nur $title") + words).joinToString(", ")
        return project + mapOf("semiTrailerAccess" to JsonPrimitive(this == SemiTrailer), "semiTrailerNote" to if (note.isEmpty()) JsonNull else JsonPrimitive(note))
    }

    companion object {
        fun of(project: Map<String, JsonElement>): SiteDelivery? {
            val p = JsonObject(project)
            return when (p.bool("semiTrailerAccess")) {
                true -> SemiTrailer
                false -> if (p.str("semiTrailerNote").orEmpty().contains(Van.title, ignoreCase = true)) Van else Rigid
                null -> null
            }
        }
    }
}

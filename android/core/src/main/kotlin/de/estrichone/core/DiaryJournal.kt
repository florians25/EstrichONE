package de.estrichone.core

import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.doubleOrNull
import kotlin.math.roundToInt

/** Niederschlag im Bautagebuch (Server: `DiaryPrecipitation`). */
enum class DiaryPrecipitation(val raw: String, val label: String) { None("none", "kein"), Light("light", "leicht"), Moderate("moderate", "mäßig"), Heavy("heavy", "stark") }

/** Wind im Bautagebuch (Server: `DiaryWind`). */
enum class DiaryWind(val raw: String, val label: String) { Calm("calm", "windstill"), Light("light", "schwach"), Strong("strong", "stark"), Storm("storm", "Sturm") }

/** Person vor Ort mit Stunden. */
data class DiaryStaff(val name: String, val hours: Double? = null, val role: String? = null, val userId: String? = null) {
    fun toJson(): JsonObject = json("userId" to userId, "name" to name.trim(), "hours" to hours, "role" to role.cleanText())
}

/** Ausgeführte Leistung: Raum oder Fläche mit m², Estrichart und Dicke. */
data class DiaryWork(val room: String, val areaSquareMeters: Double? = null, val screedType: String? = null, val thicknessMm: Int? = null,
                     val note: String? = null, val roomId: String? = null) {
    fun toJson(): JsonObject = json("roomId" to roomId, "room" to room.trim(), "areaSquareMeters" to areaSquareMeters, "screedType" to screedType.cleanText(),
        "thicknessMm" to thicknessMm, "note" to note.cleanText())

    companion object {
        /** Leistung aus einem Raum der Bauakte (Bezeichnung mit Geschoss, Fläche, Dicke). */
        fun of(room: Room, screedType: String?): DiaryWork =
            DiaryWork(listOfNotNull(room.name, room.floor).filter { it.isNotBlank() }.joinToString(" "), room.area, screedType, room.thickness, roomId = room.id)
    }
}

/** Materialeingang mit Lieferschein. */
data class DiaryDelivery(val material: String, val quantity: Double? = null, val unit: String? = null, val supplier: String? = null,
                         val deliveryNote: String? = null) {
    fun toJson(): JsonObject = json("material" to material.trim(), "quantity" to quantity, "unit" to unit.cleanText(), "supplier" to supplier.cleanText(),
        "deliveryNote" to deliveryNote.cleanText())
}

private fun String?.cleanText(): String? = this?.trim()?.takeIf { it.isNotEmpty() }

/**
 * Erweiterte Angaben des Tages nach VOB/B-Praxis (alles optional): Wetter mittags, Niederschlag, Wind, Personal mit Stunden,
 * Geräte, Leistungen, Materialeingang, Behinderungen und Bedenken, Vorkommnisse, Anordnungen, Besucher und eigene
 * Baustellenwerte aus dem Formular „Bautagebuch“ der Stammdaten.
 */
data class DiaryJournal(
    val temperatureNoon: Int? = null,
    val precipitation: DiaryPrecipitation? = null,
    val wind: DiaryWind? = null,
    val staff: List<DiaryStaff> = emptyList(),
    val equipment: List<String> = emptyList(),
    val work: List<DiaryWork> = emptyList(),
    val deliveries: List<DiaryDelivery> = emptyList(),
    val hindrances: String? = null,
    val hindranceNotice: Boolean = false,
    val concerns: String? = null,
    val incidents: String? = null,
    val instructions: String? = null,
    val visitors: String? = null,
    val values: Map<String, JsonElement> = emptyMap(),
    /** Tagesbericht: „Was ist noch zu tun?“ (für den nächsten Tag oder Einsatz). */
    val openTasks: String? = null,
    /** Tagesbericht: „Sonstige Anmerkungen“. */
    val remarks: String? = null,
) {
    /** Zeilen ohne Namen und leere Werte entfallen. */
    fun cleaned(): DiaryJournal = copy(
        staff = staff.filter { it.name.isNotBlank() }, work = work.filter { it.room.isNotBlank() }, deliveries = deliveries.filter { it.material.isNotBlank() },
        equipment = equipment.mapNotNull { it.cleanText() }.distinct(), values = values.filterValues { !isEmptyValue(it) },
    )

    /** Enthält der Tag außer dem Text eine Angabe? */
    val hasContent: Boolean
        get() = cleaned().let { c -> c.staff.isNotEmpty() || c.equipment.isNotEmpty() || hasEnteredContent }

    /** Selbst erfasste Angaben ohne die Vorbelegung aus der Planung (Personal, Geräte): entscheidet über den Entwurf. */
    val hasEnteredContent: Boolean
        get() = cleaned().let { c ->
            c.work.isNotEmpty() || c.deliveries.isNotEmpty() || c.values.isNotEmpty() || hindranceNotice ||
                listOf(hindrances, concerns, incidents, instructions, visitors, openTasks, remarks).any { it.cleanText() != null }
        }

    val hasHindrance: Boolean get() = hindranceNotice || hindrances.cleanText() != null || concerns.cleanText() != null
    val totalHours: Double get() = staff.mapNotNull { it.hours }.sum()
    val totalArea: Double get() = work.mapNotNull { it.areaSquareMeters }.sum()

    /** Felder für `diary.create`: nur gesetzte (ältere Server kennen sie nicht). */
    fun payload(): Map<String, JsonElement> {
        val c = cleaned()
        val result = mutableMapOf<String, JsonElement>()
        temperatureNoon?.let { result["temperatureNoonCelsius"] = JsonPrimitive(it) }
        precipitation?.let { result["precipitation"] = JsonPrimitive(it.raw) }
        wind?.let { result["wind"] = JsonPrimitive(it.raw) }
        if (c.staff.isNotEmpty()) result["staff"] = JsonArray(c.staff.map { it.toJson() })
        if (c.equipment.isNotEmpty()) result["equipment"] = JsonArray(c.equipment.map { JsonPrimitive(it) })
        if (c.work.isNotEmpty()) result["work"] = JsonArray(c.work.map { it.toJson() })
        if (c.deliveries.isNotEmpty()) result["deliveries"] = JsonArray(c.deliveries.map { it.toJson() })
        hindrances.cleanText()?.let { result["hindrances"] = JsonPrimitive(it) }
        if (hindranceNotice) result["hindranceNotice"] = JsonPrimitive(true)
        concerns.cleanText()?.let { result["concerns"] = JsonPrimitive(it) }
        incidents.cleanText()?.let { result["incidents"] = JsonPrimitive(it) }
        instructions.cleanText()?.let { result["instructions"] = JsonPrimitive(it) }
        visitors.cleanText()?.let { result["visitors"] = JsonPrimitive(it) }
        openTasks.cleanText()?.let { result["openTasks"] = JsonPrimitive(it) }
        remarks.cleanText()?.let { result["remarks"] = JsonPrimitive(it) }
        if (c.values.isNotEmpty()) result["values"] = JsonObject(c.values)
        return result
    }

    /** Für den Entwurf (als Text gespeichert). */
    fun toJson(): JsonObject = JsonObject(payload())

    companion object {
        fun isEmptyValue(value: JsonElement?): Boolean = when (value) {
            null, JsonNull -> true
            is JsonPrimitive -> value.isString && value.content.isBlank()
            is JsonArray -> value.isEmpty()
            else -> false
        }

        /** Aus den Daten eines Eintrags (Sync) oder eines Entwurfs. */
        fun from(d: JsonObject): DiaryJournal = DiaryJournal(
            temperatureNoon = d.long("temperatureNoonCelsius")?.toInt(),
            precipitation = DiaryPrecipitation.entries.firstOrNull { it.raw == d.str("precipitation") },
            wind = DiaryWind.entries.firstOrNull { it.raw == d.str("wind") },
            staff = d.arr("staff")?.mapNotNull { it as? JsonObject }?.mapNotNull { s ->
                s.str("name")?.takeIf { it.isNotBlank() }?.let { DiaryStaff(it, s.num("hours"), s.str("role"), s.str("userId")) }
            } ?: emptyList(),
            equipment = d.strings("equipment"),
            work = d.arr("work")?.mapNotNull { it as? JsonObject }?.mapNotNull { w ->
                w.str("room")?.takeIf { it.isNotBlank() }?.let { DiaryWork(it, w.num("areaSquareMeters"), w.str("screedType"), w.long("thicknessMm")?.toInt(), w.str("note"), w.str("roomId")) }
            } ?: emptyList(),
            deliveries = d.arr("deliveries")?.mapNotNull { it as? JsonObject }?.mapNotNull { x ->
                x.str("material")?.takeIf { it.isNotBlank() }?.let { DiaryDelivery(it, x.num("quantity"), x.str("unit"), x.str("supplier"), x.str("deliveryNote")) }
            } ?: emptyList(),
            hindrances = d.str("hindrances"), hindranceNotice = d.bool("hindranceNotice") ?: false, concerns = d.str("concerns"),
            incidents = d.str("incidents"), instructions = d.str("instructions"), visitors = d.str("visitors"),
            values = d.obj("values")?.toMap() ?: emptyMap(),
            openTasks = d.str("openTasks"), remarks = d.str("remarks"),
        )

        /**
         * „Noch zu tun“ für die nächste Kolonne: der Text des neuesten Tagesberichts (Tag, dann Erfassung). Hat der neueste Bericht
         * keinen solchen Text, ist nichts mehr offen.
         */
        fun latestOpenTasks(entries: List<DiaryEntry>): DiaryEntry? =
            entries.maxWithOrNull(compareBy<DiaryEntry>({ it.day }, { it.createdAt ?: "" }))?.takeIf { it.journal.openTasks.cleanText() != null }

        /**
         * Arbeitsstunden aus Beginn und Ende abzüglich Pause nach ArbZG (über 6 Std. 30 Min., über 9 Std. 45 Min.), auf
         * Viertelstunden gerundet (wie Web und iOS).
         */
        fun workHours(start: String?, end: String?): Double? {
            fun minutes(text: String?): Int? {
                val parts = text?.split(':') ?: return null
                if (parts.size < 2) return null
                val h = parts[0].toIntOrNull() ?: return null
                val m = parts[1].toIntOrNull() ?: return null
                return h * 60 + m
            }
            val a = minutes(start) ?: return null
            val b = minutes(end) ?: return null
            if (b <= a) return null
            val total = b - a
            val pause = if (total > 9 * 60) 45 else if (total > 6 * 60) 30 else 0
            return ((total - pause) / 60.0 * 4).roundToInt() / 4.0
        }

        /** Vorbelegung aus der Einsatzplanung des Tages: Personen ohne Doppelte mit Stunden, Geräte, Kolonne, Uhrzeiten. */
        fun prefill(jobs: List<PlannedJob>, day: String, bauakteId: String): Prefill {
            val today = jobs.filter { it.day == day && it.bauakteId.equals(bauakteId, ignoreCase = true) }.sortedBy { it.startTime ?: "99" }
            val start = today.mapNotNull { it.startTime }.minOrNull()
            val end = today.mapNotNull { it.endTime }.maxOrNull()
            val hours = workHours(start, end)
            val staff = today.flatMap { it.people }.distinctBy { it.id.lowercase() }.map { DiaryStaff(it.name, hours, userId = it.id.lowercase()) }
            val equipment = today.flatMap { it.resources }.map { it.name }.distinct()
            return Prefill(staff, equipment, today.firstNotNullOfOrNull { it.crewName }, start, end)
        }
    }

    data class Prefill(val staff: List<DiaryStaff>, val equipment: List<String>, val crew: String?, val startTime: String?, val endTime: String?)
}

/** Standardabschnitte des Bautagebuchs (Schlüssel wie im Formular, Typ „section“). */
enum class DiarySection(val key: String, val title: String) {
    Weather("weather", "Wetter"), Worktime("worktime", "Arbeitszeit und Kolonne"), Staff("staff", "Personal vor Ort"),
    Equipment("equipment", "Geräte und Fahrzeuge"), Work("work", "Ausgeführte Leistungen"), Deliveries("deliveries", "Materialeingang und Lieferscheine"),
    Text("text", "Tagesbericht"), Hindrances("hindrances", "Behinderungen und Bedenken"), Incidents("incidents", "Besondere Vorkommnisse"),
    Instructions("instructions", "Anordnungen des Auftraggebers"), Visitors("visitors", "Besucher"), Media("media", "Fotos, Videos und Sprachnotizen"),
    Signature("signature", "Unterschrift Bauleiter"),
}

/** Formular „Bautagebuch“ (Verwaltung › Stammdaten): Reihenfolge, Gruppen, ausgeblendete Abschnitte, eigene Felder. */
data class DiaryForm(val groups: List<Group>, val quickKeys: List<String> = emptyList(), val dailyReport: DailyReport = DailyReport.STANDARD) {
    /** Eintrag einer Gruppe: Standardabschnitt (`section` gesetzt) oder eigenes Feld. */
    data class Item(val key: String, val label: String, val type: String, val section: DiarySection?, val required: Boolean = false,
                    val unit: String? = null, val help: String? = null, val list: String? = null, val showIf: String? = null)

    /** Kurzfrage des Tagesberichts mit Nachfragen bei „Ja“ (eigene Felder mit „nur bei Ja“ auf diese Frage). */
    data class Question(val item: Item, val followUps: List<Item>)

    data class Group(val key: String, val label: String, val items: List<Item>)

    val items: List<Item> get() = groups.flatMap { it.items }
    val sections: Set<DiarySection> get() = items.mapNotNull { it.section }.toSet()
    val fields: List<Item> get() = items.filter { it.section == null }

    /** Kurzfragen in der Reihenfolge der Stammdaten: höchstens drei aktive eigene Felder kompakter Typen (ja/nein, Zahl, Auswahl, kurzer Text). */
    val questions: List<Question>
        get() {
            val byKey = fields.associateBy { it.key }
            return quickKeys.distinct().mapNotNull { byKey[it] }.filter { it.type in QUICK_TYPES && it.showIf == null }.take(MAX_QUESTIONS)
                .map { q -> Question(q, fields.filter { it.showIf == q.key }) }
        }

    /** Fehlende Pflichtangaben (Beschriftungen) in Anzeigereihenfolge. */
    fun missingRequired(text: String, weather: DiaryWeather?, journal: DiaryJournal, hasSignature: Boolean): List<String> {
        val c = journal.cleaned()
        return items.filter { it.required }.filter { item ->
            when (item.section) {
                DiarySection.Weather -> weather == null
                DiarySection.Text -> text.isBlank()
                DiarySection.Staff -> c.staff.isEmpty()
                DiarySection.Work -> c.work.isEmpty()
                DiarySection.Deliveries -> c.deliveries.isEmpty()
                DiarySection.Equipment -> c.equipment.isEmpty()
                DiarySection.Signature -> !hasSignature
                null -> c.values[item.key] == null
                else -> false
            }
        }.map { it.label }
    }

    companion object {
        /** Höchstzahl der Kurzfragen im Tagesbericht (wie der Server). */
        const val MAX_QUESTIONS = 3

        /** Typen, die als Kurzfrage taugen. */
        val QUICK_TYPES = setOf("boolean", "number", "integer", "select", "text")

        /** Typen eigener Felder, die die App anbietet. */
        val FIELD_TYPES = setOf("text", "textarea", "number", "integer", "boolean", "select", "date", "time", "photo")

        /** Ohne Formular (älterer Server): alle Standardabschnitte; Materialeingang und Wetter mit geringer Priorität am Ende. */
        val STANDARD = DiaryForm(listOf(
            Group("tag", "Arbeitstag", listOf(DiarySection.Worktime).map(::sectionItem)),
            Group("einsatz", "Personal und Leistung", listOf(DiarySection.Staff, DiarySection.Equipment, DiarySection.Work).map(::sectionItem)),
            Group("bericht", "Bericht", listOf(DiarySection.Text, DiarySection.Hindrances, DiarySection.Incidents, DiarySection.Instructions, DiarySection.Visitors).map(::sectionItem)),
            Group("nachweis", "Nachweise", listOf(DiarySection.Media, DiarySection.Signature).map(::sectionItem)),
            Group("material", "Materialeingang", listOf(DiarySection.Deliveries).map(::sectionItem)),
            Group("wetter", "Wetter", listOf(DiarySection.Weather).map(::sectionItem)),
        ))

        private fun sectionItem(section: DiarySection) = Item(section.key, section.title, "section", section)

        /** Aus dem Schema (Sync-Entität `formSchema`, key „bautagebuch“): aktive Felder, die für die Objektart gelten. */
        fun from(data: JsonObject, objectType: String?): DiaryForm {
            val groups = data.arr("groups")?.mapNotNull { it as? JsonObject }?.mapNotNull { g ->
                val items = g.arr("fields")?.mapNotNull { it as? JsonObject }?.mapNotNull { f ->
                    val key = f.str("key") ?: return@mapNotNull null
                    val type = f.str("type") ?: return@mapNotNull null
                    if (f.bool("inactive") == true) return@mapNotNull null
                    val types = f.strings("objectTypes")
                    if (types.isNotEmpty() && (objectType == null || objectType !in types)) return@mapNotNull null
                    val section = if (type == "section") DiarySection.entries.firstOrNull { it.key == key } ?: return@mapNotNull null else null
                    if (section == null && type !in FIELD_TYPES) return@mapNotNull null
                    Item(key, f.str("label") ?: key, type, section, f.bool("required") ?: false, f.str("unit"), f.str("help"), f.str("list"), f.str("showIf"))
                } ?: emptyList()
                if (items.isEmpty()) null else Group(g.str("key") ?: "", g.str("label") ?: "", items)
            } ?: emptyList()
            return DiaryForm(groups, data.strings("keyFields"), DailyReport.from(data.obj("dailyReport")))
        }

        /** Anzeige eines eigenen Werts („12,5 °C“, „ja“). */
        fun display(item: Item, value: JsonElement?): String? = when {
            value == null || value is JsonNull -> null
            value is JsonArray -> if (value.isEmpty()) null else if (value.size == 1) "1 Foto" else "${value.size} Fotos"
            value is JsonPrimitive && !value.isString && value.booleanOrNull != null -> if (value.booleanOrNull == true) "ja" else "nein"
            value is JsonPrimitive && !value.isString -> value.doubleOrNull?.let { listOfNotNull(formatNumber(it), item.unit).joinToString(" ") }
            value is JsonPrimitive -> value.contentOrNull?.takeIf { it.isNotBlank() }?.let { listOfNotNull(it, item.unit).joinToString(" ") }
            else -> null
        }
    }
}

/**
 * Kurze Erfassung des Tagesberichts nach Stammdaten › Tagesbericht: welche Felder erscheinen, welche Pflicht sind, ihre
 * Beschriftungen und Platzhalter sowie die Textbausteine. Ohne oder mit unbekannter Einstellung gilt die Vorgabe (bisheriges Verhalten).
 */
data class DailyReport(val fields: Map<Key, Field>, val phrases: List<String>) {
    enum class Key(val raw: String) { Text("text"), Media("media"), OpenTasks("openTasks"), Remarks("remarks"), Staff("staff"), Hindrances("hindrances"), Weather("weather") }

    data class Field(val key: Key, val visible: Boolean, val required: Boolean, val label: String, val placeholder: String? = null)

    fun field(key: Key): Field = fields[key] ?: DEFAULT_FIELDS.first { it.key == key }
    fun visible(key: Key): Boolean = field(key).visible

    /** Überschrift, bei Pflicht mit Stern. */
    fun header(key: Key): String = field(key).let { if (it.required) "${it.label} *" else it.label }

    /** Fehlende Pflichtangaben der kurzen Erfassung (Beschriftungen in Anzeigereihenfolge). */
    fun missingRequired(text: String, mediaCount: Int, journal: DiaryJournal, weather: DiaryWeather?): List<String> {
        val c = journal.cleaned()
        return Key.entries.map(::field).filter { it.visible && it.required }.filter { f ->
            when (f.key) {
                Key.Text -> text.isBlank()
                Key.Media -> mediaCount == 0
                Key.OpenTasks -> c.openTasks.cleanText() == null
                Key.Remarks -> c.remarks.cleanText() == null
                Key.Staff -> c.staff.isEmpty()
                Key.Hindrances -> c.hindrances.cleanText() == null
                Key.Weather -> weather == null
            }
        }.map { it.label }
    }

    companion object {
        val DEFAULT_FIELDS = listOf(
            Field(Key.Text, true, true, "Was wurde gemacht?", "Zum Beispiel Estrich im EG eingebracht, 65 mm"),
            Field(Key.Media, true, false, "Fotos und Videos"),
            Field(Key.OpenTasks, true, false, "Was ist noch zu tun?", "Für den nächsten Tag oder Einsatz"),
            Field(Key.Remarks, true, false, "Sonstige Anmerkungen", "Optional"),
            Field(Key.Staff, false, false, "Personal und Stunden"),
            Field(Key.Hindrances, false, false, "Behinderungen", "Zum Beispiel Zufahrt gesperrt, Vorgewerk nicht fertig"),
            Field(Key.Weather, false, false, "Wetter"),
        )

        val DEFAULT_PHRASES = listOf(
            "Estrich eingebracht", "Randdämmstreifen gesetzt", "Folie verlegt", "Aufheizen begonnen",
            "CM-Messung durchgeführt", "Baustelle nicht frei", "Wartezeit wegen Vorgewerk", "Material angeliefert",
        )

        val STANDARD = DailyReport(DEFAULT_FIELDS.associateBy { it.key }, DEFAULT_PHRASES)

        /**
         * Aus `dailyReport` des Formulars „bautagebuch“; fehlende oder unbekannte Angaben behalten die Vorgabe. „Was wurde gemacht?“
         * ist immer sichtbar und Pflicht, ein ausgeblendetes Feld nie Pflicht.
         */
        fun from(data: JsonObject?): DailyReport {
            if (data == null) return STANDARD
            val stored = data.arr("fields")?.mapNotNull { it as? JsonObject } ?: emptyList()
            val fields = DEFAULT_FIELDS.associate { d ->
                val f = stored.firstOrNull { it.str("key") == d.key.raw } ?: return@associate d.key to d
                val visible = d.key == Key.Text || (f.bool("visible") ?: d.visible)
                val required = d.key == Key.Text || (visible && (f.bool("required") ?: d.required))
                d.key to Field(d.key, visible, required, f.str("label").cleanText() ?: d.label, f.str("placeholder").cleanText())
            }
            val seen = mutableSetOf<String>()
            val phrases = if (data.arr("phrases") == null) DEFAULT_PHRASES
            else data.strings("phrases").mapNotNull { it.cleanText() }.filter { seen.add(it.lowercase()) }
            return DailyReport(fields, phrases)
        }
    }
}

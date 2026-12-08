package de.estrichone.core

/**
 * Geschosse zur Auswahl mit einem Tipp (wie EstrichCore `FloorChoice` auf iOS): zuerst die Geschosse der Bauakte (Formularfeld
 * „Geschosse“, z. B. „KG, EG, OG“ oder „EG bis 3. OG“, und die Geschosse der Räume), dahinter die übliche Liste. Sortiert wird
 * in der Reihenfolge des Baus: Tiefgarage, Keller, Erdgeschoss, Garage, Obergeschosse, Dach, Außenbereich. Getippt wird ein Geschoss
 * nur im Ausnahmefall („Weitere …“); vorhandene freie Werte bleiben erhalten und erscheinen in der Liste.
 */
object Floors {
    /** Übliche Geschosse, immer vollständig angeboten. */
    val standard = listOf("KG", "EG", "OG", "1. OG", "2. OG", "3. OG", "DG", "Spitzboden", "Tiefgarage", "Garage", "Außenbereich")

    private val aliases = mapOf(
        "KELLER" to "KG", "KELLERGESCHOSS" to "KG", "ERDGESCHOSS" to "EG", "OBERGESCHOSS" to "OG", "DACHGESCHOSS" to "DG",
        "UNTERGESCHOSS" to "UG", "TG" to "Tiefgarage", "AUSSEN" to "Außenbereich",
    )
    private val numberedUpper = Regex("^(\\d{1,2})\\.?OG$")

    /** Vergleichsschlüssel: Groß, ohne Leerzeichen („1. og“ und „1.OG“ sind gleich). */
    fun key(floor: String?): String = (floor ?: "").replace(Regex("\\s+"), "").uppercase()

    /** Einheitliche Schreibweise („eg“ → „EG“, „1.og“ → „1. OG“, „Erdgeschoss“ → „EG“); Unbekanntes bleibt, nur getrimmt. */
    fun normalize(floor: String?): String? {
        val text = floor?.trim()?.replace(Regex("\\s+"), " ")?.takeIf { it.isNotEmpty() } ?: return null
        val k = key(text)
        standard.firstOrNull { key(it) == k }?.let { return it }
        if (k == "UG") return "UG"
        aliases[k]?.let { return it }
        numberedUpper.find(k)?.let { return "${it.groupValues[1].toInt()}. OG" }
        return text
    }

    /** Rang in der Reihenfolge des Baus; ohne Angabe ganz hinten, Unbekanntes vor „ohne Angabe“. */
    fun rank(floor: String?): Int {
        val k = key(normalize(floor))
        if (k.isEmpty()) return 1000
        return when {
            k == "TIEFGARAGE" -> -10
            k == "KG" || k == "UG" -> 0
            k == "EG" -> 10
            // Garage (ebenerdig, oft Anbau): nach dem Erdgeschoss, vor den Obergeschossen.
            k == "GARAGE" -> 15
            k == "OG" -> 20
            numberedUpper.matches(k) -> 11 + 10 * (numberedUpper.find(k)!!.groupValues[1].toInt().coerceAtMost(6))
            k == "DG" -> 80
            k == "SPITZBODEN" -> 90
            k == "AUSSENBEREICH" -> 95
            else -> 500
        }
    }

    private val ladderTop = 9

    /** Stufe für „EG bis 3. OG“: KG 0, EG 1, n. OG n + 1, DG, Spitzboden; sonst `null`. */
    private fun step(floor: String): Int? = when (val k = key(floor)) {
        "KG", "UG" -> 0
        "EG" -> 1
        "OG" -> 2
        "DG" -> ladderTop + 2
        "SPITZBODEN" -> ladderTop + 3
        else -> numberedUpper.find(k)?.groupValues?.get(1)?.toInt()?.takeIf { it in 1..ladderTop }?.let { it + 1 }
    }

    private fun ofStep(step: Int): String = when (step) {
        0 -> "KG"
        1 -> "EG"
        ladderTop + 2 -> "DG"
        ladderTop + 3 -> "Spitzboden"
        else -> "${step - 1}. OG"
    }

    /** Geschosse aus dem Formularfeld („KG, EG, OG“, „EG bis 3. OG“, „EG/OG“), einheitlich geschrieben, ohne Doppelte. */
    fun parse(text: String?): List<String> {
        val result = ArrayList<String>()
        for (part in (text ?: "").split(Regex("[,;/+&\\n]|\\s+und\\s+"))) {
            val range = part.split(Regex("\\s+bis\\s+"), limit = 2)
            if (range.size == 2) {
                val from = normalize(range[0])?.let(::step)
                val to = normalize(range[1])?.let(::step)
                if (from != null && to != null && from <= to) {
                    // „EG bis 3. OG“: EG, 1. OG, 2. OG, 3. OG (das allgemeine „OG“ zählt dabei als 1. OG).
                    for (s in from..to) result += ofStep(s)
                    continue
                }
            }
            normalize(part)?.let { result += it }
        }
        return result.distinctBy(::key)
    }

    /** Geschosse der Bauakte: aus dem Formularfeld und den Räumen, in der Reihenfolge des Baus. */
    fun ofBauakte(planned: String?, roomFloors: List<String?>): List<String> =
        (parse(planned) + roomFloors.mapNotNull(::normalize)).distinctBy(::key).sortedBy(::rank)

    /**
     * Vollständige Auswahl: Geschosse der Bauakte (mit dem aktuellen Wert, auch wenn er frei eingegeben wurde) zuerst, dahinter
     * die übrigen der üblichen Liste in deren Reihenfolge.
     */
    fun choices(planned: String?, roomFloors: List<String?>, current: String? = null): List<String> {
        val own = (ofBauakte(planned, roomFloors) + listOfNotNull(normalize(current))).distinctBy(::key).sortedBy(::rank)
        val keys = own.map(::key).toSet()
        return own + standard.filter { key(it) !in keys }
    }

    /** Gleiches Geschoss (Schreibweise egal). */
    fun same(a: String?, b: String?): Boolean = key(normalize(a)).let { it.isNotEmpty() && it == key(normalize(b)) }

    /** Mehrfachauswahl im Formularfeld „Geschosse“: Geschoss hinzufügen oder entfernen, Ergebnis sortiert („KG, EG, OG“). */
    fun toggle(floor: String, inText: String?): String? {
        val current = parse(inText)
        val next = if (current.any { same(it, floor) }) current.filterNot { same(it, floor) } else current + listOfNotNull(normalize(floor))
        return next.sortedBy(::rank).joinToString(", ").ifEmpty { null }
    }

    /** Namen der Räume eines Geschosses (Paare aus Name und Geschoss), ohne Doppelte; ohne Geschoss keine. */
    fun roomNames(rooms: List<Pair<String, String?>>, floor: String?): List<String> =
        rooms.filter { same(it.second, floor) }.mapNotNull { it.first.trim().takeIf(String::isNotEmpty) }.distinctBy { it.lowercase() }

    /** Räume der Bauakte auf einem Geschoss. */
    fun rooms(rooms: List<Room>, floor: String?): List<String> = roomNames(rooms.map { it.name to it.floor }, floor)

    /** Auswahl für eine Bauakte (Formularfeld „Geschosse“ und Räume). */
    fun choices(bauakte: Bauakte?, rooms: List<Room>, current: String? = null): List<String> =
        choices(bauakte?.project?.get("floors")?.let { (it as? kotlinx.serialization.json.JsonPrimitive)?.takeIf { p -> p.isString }?.content }, rooms.map { it.floor }, current)

    /** Ort für Beschriftung und Messort: „Bad OG“, nur „OG“ oder nur „Bad“; leer `null`. */
    fun location(floor: String?, room: String?): String? {
        val f = normalize(floor)
        val r = room?.trim()?.takeIf { it.isNotEmpty() }
        return when {
            r == null -> f
            f == null -> r
            " $r ".contains(" $f ", ignoreCase = true) || r.split(' ').any { same(it, f) } -> r
            else -> "$r $f"
        }
    }

    /** Titel eines Mangels oder einer Aufgabe mit Ort davor („Bad OG: Riss an der Tür“); ohne Ort oder wenn er schon davor steht, unverändert. */
    fun titled(title: String, floor: String?, room: String?): String {
        val text = title.trim()
        val place = location(floor, room) ?: return text
        return if (text.lowercase().startsWith(place.lowercase())) text else "$place: $text"
    }

    /** Ort zurück in Geschoss und Raum zerlegen („Bad OG“ → OG, Bad), damit die Auswahl wieder markiert ist. */
    fun split(location: String?, choices: List<String>): Pair<String?, String?> {
        val text = location?.trim()?.takeIf { it.isNotEmpty() } ?: return null to null
        for (floor in choices.sortedByDescending { it.length }) {
            if (same(text, floor)) return floor to null
            if (text.endsWith(" $floor", ignoreCase = true)) return floor to text.dropLast(floor.length + 1).trim().ifEmpty { null }
        }
        return null to text
    }
}

/**
 * Letzte Auswahl von Geschoss und Raum je Bauakte: Wer mehrere Fotos, Messungen oder Mängel im selben Geschoss erfasst,
 * muss es nur einmal wählen. Liegt verschlüsselt in der Datenbank des Benutzers, nicht in der Outbox.
 */
class FloorMemory(private val backend: StorageBackend) {
    private fun key(bauakteId: String) = "floor:last:${bauakteId.lowercase()}"

    fun remember(bauakteId: String, floor: String?, room: String? = null) {
        val f = Floors.normalize(floor)
        val value = if (f == null) null else "$f|${room?.trim().orEmpty()}"
        backend.transaction { backend.setMeta(key(bauakteId), value) }
    }

    /** Zuletzt gewähltes Geschoss mit Raum; nichts gewählt: `null`. */
    fun last(bauakteId: String): Pair<String, String?>? {
        val parts = backend.meta(key(bauakteId))?.split('|', limit = 2) ?: return null
        val floor = parts[0].takeIf { it.isNotEmpty() } ?: return null
        return floor to parts.getOrNull(1)?.takeIf { it.isNotEmpty() }
    }
}

package de.estrichone.core

/**
 * Kurzform von Personennamen für enge Stellen (Heute, Besetzung, Kalender, Bauakte): „Florian Scheibel“ wird „F. Scheibel“.
 * Gleiche Regel wie im Web (personName.ts), auf dem Server und auf iOS. Bleiben zwei Personen in der Kurzform gleich
 * (Max und Maria Huber), steht bei beiden der volle Name. Protokolle, Unterschriften und Profil zeigen den vollen Namen.
 */
object PersonName {
    /** Namenszusätze, die zum Nachnamen gehören („Anna von der Heide“ wird „A. von der Heide“). */
    private val particles = setOf("von", "vom", "van", "der", "den", "de", "del", "della", "di", "da", "dos", "du", "la", "le", "zu", "zum",
        "zur", "ten", "ter", "el", "al", "bin")

    /** Titel vor dem Namen entfallen in der Kurzform. */
    private val titles = setOf("dr.", "prof.", "dipl.-ing.", "ing.", "herr", "frau")

    /** Geschütztes Leerzeichen: Initiale und Nachname stehen immer in einer Zeile. */
    private const val GAP = "\u00A0"
    private val blank = Regex("\\s+")

    @Volatile
    private var ambiguous: Set<String> = emptySet()

    /** Alle Personen des Betriebs bekannt machen (aus dem Verzeichnis), damit gleiche Kurzformen erkannt werden. */
    fun register(names: List<String>) {
        ambiguous = duplicates(names)
    }

    /** „F. Scheibel“; einzelne Wörter und schon gekürzte Namen bleiben unverändert, mehrdeutige Namen stehen voll. */
    fun short(name: String): String {
        val full = squash(name)
        val short = abbreviate(full)
        return if (short.lowercase() in ambiguous) full else short
    }

    /** Mehrere Personen in Kurzform; gleiche Kurzformen innerhalb der Liste werden ausgeschrieben. */
    fun short(names: List<String>): List<String> {
        val same = duplicates(names)
        return names.map { if (abbreviate(squash(it)).lowercase() in same) squash(it) else short(it) }
    }

    /** Aufzählung in Kurzform: „M. Huber, L. Brandl“. */
    fun list(names: List<String>): String = short(names).joinToString(", ")

    private fun squash(name: String): String = name.trim().replace(blank, " ")

    private fun abbreviate(name: String): String {
        // Zusätze in Klammern bleiben stehen: „Max Huber (Leitung)“.
        val open = if (name.endsWith(")")) name.indexOf('(') else -1
        var core = if (open > 0) name.substring(0, open).trim() else name
        val note = if (open > 0) " " + name.substring(open) else ""
        val comma = core.split(",").map { it.trim() }
        if (comma.size == 2 && comma.none { it.isEmpty() }) core = "${comma[1]} ${comma[0]}"
        var words = core.split(" ").filter { it.isNotEmpty() }
        while (words.size > 1 && words[0].lowercase() in titles) words = words.drop(1)
        if (words.size < 2) return name
        var start = words.size - 1
        while (start > 1 && words[start - 1].lowercase() in particles) start--
        // Der erste Name zählt; Doppelnamen mit Bindestrich behalten beide Anfangsbuchstaben.
        val initial = words[0].split("-").filter { it.isNotEmpty() }.joinToString("-") { it.take(1).uppercase() + "." }
        return if (initial.isEmpty()) name else initial + GAP + words.drop(start).joinToString(GAP) + note
    }

    private fun duplicates(names: List<String>): Set<String> =
        names.map { squash(it) }.distinctBy { it.lowercase() }.groupBy { abbreviate(it).lowercase() }.filterValues { it.size > 1 }.keys
}

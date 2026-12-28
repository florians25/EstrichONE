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

    /** Rechtsformen: Der Name gehört zu einer Firma, auch wenn der Kunde als Person geführt wird. */
    private val companyWords = setOf("gmbh", "mbh", "ag", "kg", "kgaa", "ohg", "ug", "gbr", "se", "e.k.", "e.k", "ek", "e.v.", "e.v", "ev", "eg")

    /** Nachname einer Person („Anna von der Heide“ wird „von der Heide“); Firmen behalten ihren Namen. */
    fun surname(name: String, isCompany: Boolean = false): String {
        val full = squash(name)
        val firm = '&' in full || full.lowercase().split(' ', ',', '(', ')').any { it in companyWords }
        if (isCompany || firm) return full
        val parts = split(full)
        return parts.words.drop(parts.start).joinToString(" ")
    }

    private fun abbreviate(name: String): String {
        val (words, start, note) = split(name)
        if (words.size < 2) return name
        // Der erste Name zählt; Doppelnamen mit Bindestrich behalten beide Anfangsbuchstaben.
        val initial = words[0].split("-").filter { it.isNotEmpty() }.joinToString("-") { it.take(1).uppercase() + "." }
        return if (initial.isEmpty()) name else initial + GAP + words.drop(start).joinToString(GAP) + note
    }

    /** Wörter ohne Titel in der Reihenfolge Vorname, Nachname; [start] ist der Beginn des Nachnamens. */
    private data class Parts(val words: List<String>, val start: Int, val note: String)

    private fun split(name: String): Parts {
        // Zusätze in Klammern bleiben stehen: „Max Huber (Leitung)“.
        val open = if (name.endsWith(")")) name.indexOf('(') else -1
        var core = if (open > 0) name.substring(0, open).trim() else name
        val note = if (open > 0) " " + name.substring(open) else ""
        val comma = core.split(",").map { it.trim() }
        if (comma.size == 2 && comma.none { it.isEmpty() }) core = "${comma[1]} ${comma[0]}"
        var words = core.split(" ").filter { it.isNotEmpty() }
        while (words.size > 1 && words[0].lowercase() in titles) words = words.drop(1)
        var start = maxOf(words.size - 1, 0)
        while (start > 1 && words[start - 1].lowercase() in particles) start--
        return Parts(words, start, note)
    }

    private fun duplicates(names: List<String>): Set<String> =
        names.map { squash(it) }.distinctBy { it.lowercase() }.groupBy { abbreviate(it).lowercase() }.filterValues { it.size > 1 }.keys
}

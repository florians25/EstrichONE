package de.estrichone.core

import java.util.Locale

/** Eine aus Text oder Diktat erkannte Position: Menge, Einheit (`null`: nicht genannt) und Bezeichnung. */
data class MaterialEntry(val quantity: Double, val unit: String?, val name: String) {
    /** Als freie Position, bei genau gleicher Bezeichnung mit dem Artikel aus [known]. Die genannte Einheit hat Vorrang. */
    fun suggestion(known: List<ShoppingSuggestion> = emptyList()): ShoppingSuggestion {
        val same = known.firstOrNull { !it.isFree && it.name.equals(name, ignoreCase = true) } ?: known.firstOrNull { it.name.equals(name, ignoreCase = true) }
        return same?.copy(unit = unit ?: same.unit) ?: ShoppingSuggestion.of(name, unit ?: ShoppingUnits.DEFAULT)
    }
}

/**
 * Freie Eingabe für den Materialbedarf (wie `MaterialEntryParser` auf iOS): „10 Rollen Randdämmstreifen, fünf Sack Zement und 2 Paletten
 * EPS 40 mm“ ergibt drei Positionen. Getrennt wird an Zeilenumbruch, Semikolon, Komma, Satzende und vor einer neuen Mengenangabe; Maße
 * wie „8 mm“ oder „4 m breit“ gehören zur Bezeichnung.
 */
object MaterialEntryParser {
    private val containers = mapOf(
        "stk" to "Stk", "stck" to "Stk", "stück" to "Stk", "stücke" to "Stk", "sack" to "Sack", "säcke" to "Sack", "säcken" to "Sack",
        "eimer" to "Eimer", "eimern" to "Eimer", "rolle" to "Rolle", "rollen" to "Rolle", "palette" to "Palette", "paletten" to "Palette",
        "paket" to "Paket", "pakete" to "Paket", "karton" to "Karton", "kartons" to "Karton", "kanister" to "Kanister", "bund" to "Bund",
        "beutel" to "Beutel", "dose" to "Dose", "dosen" to "Dose", "tube" to "Tube", "tuben" to "Tube", "kartusche" to "Kartusche",
        "kartuschen" to "Kartusche", "platte" to "Platte", "platten" to "Platte",
    )
    private val measures = mapOf(
        "kg" to "kg", "kilo" to "kg", "kilogramm" to "kg", "t" to "t", "tonne" to "t", "tonnen" to "t", "l" to "l", "liter" to "l",
        "m" to "m", "meter" to "m", "lfm" to "m", "m²" to "m²", "m2" to "m²", "qm" to "m²", "quadratmeter" to "m²",
        "m³" to "m³", "m3" to "m³", "cbm" to "m³", "kubikmeter" to "m³",
    )
    /** Nach einer Zahl: Maß in der Bezeichnung, keine Menge. */
    private val dimensions = setOf("mm", "cm", "millimeter", "zentimeter", "%", "prozent", "grad", "°c", "zoll", "er", "watt", "volt", "µ", "my")
    private val dimensionWords = setOf("breit", "breite", "lang", "länge", "hoch", "höhe", "dick", "dicke", "stark", "stärke", "tief")
    private val conjunctions = setOf("und", "sowie", "plus")
    private val fillers = setOf("wir", "ich", "brauche", "brauchen", "benötige", "benötigen", "benötigt", "bitte", "noch", "dazu", "außerdem", "und",
        "sowie", "plus", "dann", "auch", "bestellen", "bestelle")
    /** Davor gehört eine Menge zur Bezeichnung („Palette mit 40 Sack“). */
    private val binding = setOf("mit", "à", "a", "je", "zu", "x", "für", "von", "ca", "ca.", "pro")
    private val halves = setOf("halbe", "halber", "halben", "halbes")
    private val times = setOf("x", "×", "mal")

    private val ones = mapOf("ein" to 1, "eins" to 1, "eine" to 1, "einen" to 1, "einem" to 1, "einer" to 1, "zwei" to 2, "zwo" to 2, "drei" to 3,
        "vier" to 4, "fünf" to 5, "sechs" to 6, "sieben" to 7, "acht" to 8, "neun" to 9)
    private val teens = mapOf("zehn" to 10, "elf" to 11, "zwölf" to 12, "dreizehn" to 13, "vierzehn" to 14, "fünfzehn" to 15, "sechzehn" to 16,
        "siebzehn" to 17, "achtzehn" to 18, "neunzehn" to 19)
    private val tens = mapOf("zwanzig" to 20, "dreißig" to 30, "dreissig" to 30, "vierzig" to 40, "fünfzig" to 50, "sechzig" to 60, "siebzig" to 70,
        "achtzig" to 80, "neunzig" to 90)

    fun parse(text: String): List<MaterialEntry> = pieces(text).flatMap(::groups).mapNotNull(::entry)

    /**
     * Freitext zur gewählten Gruppe (gleiche Regeln am Desktop und auf iOS): „5 t 0/8“ unter Sand ergibt 5 t „Sand 0/8“, „20“ unter Zement
     * 20 Sack „Zement“. Nennt der Text schon eine Gruppe oder ein bekanntes Material, bleiben die Bezeichnungen, wie sie sind.
     */
    fun parse(text: String, group: MaterialGroup?, groups: List<MaterialGroup> = MaterialGroup.defaults,
              known: List<ShoppingSuggestion> = emptyList()): List<MaterialEntry> = grouped(text, parse(text), group, groups, known)

    /**
     * Genau eine Position aus dem Textfeld (wie auf iOS): Komma und „und“ gehören zur Bezeichnung. Eine Menge mit Einheit im Text („5 t 0/8“)
     * wird übernommen; `null` ohne Bezeichnung.
     */
    fun single(text: String, group: MaterialGroup?, groups: List<MaterialGroup> = MaterialGroup.defaults,
               known: List<ShoppingSuggestion> = emptyList()): MaterialEntry? {
        var words = text.split(' ', '\t', '\n', '\r', '\u00A0').filter { it.isNotEmpty() && it !in setOf("-", "*", "•") }
        while (words.size > 1 && key(words[0]) in fillers) words = words.drop(1)
        return grouped(text, listOfNotNull(if (words.isEmpty()) null else entry(words)), group, groups, known).firstOrNull()
    }

    private fun grouped(text: String, entries: List<MaterialEntry>, group: MaterialGroup?, groups: List<MaterialGroup>,
                        known: List<ShoppingSuggestion>): List<MaterialEntry> {
        if (group == null || group.isFree) return entries
        val plain = text.trim()
        if (plain.isEmpty()) return listOf(MaterialEntry(1.0, group.unit, group.label))
        number(plain)?.takeIf { it > 0 }?.let { return listOf(MaterialEntry(it, group.unit, group.label)) }
        val read = entries.map { entry ->
            if (entry.unit != null) return@map entry
            unit(entry.name)?.let { return@map MaterialEntry(entry.quantity, it, group.label) }
            // „0/8 5 t“: lose Ware mit der Menge am Ende.
            val words = entry.name.split(' ')
            val last = unit(words.last())?.takeIf { it in setOf("t", "m²", "m³") }
            val amount = if (words.size > 2) number(words[words.size - 2]) else null
            if (entry.quantity == 1.0 && last != null && amount != null && amount > 0) MaterialEntry(amount, last, words.dropLast(2).joinToString(" ")) else entry
        }
        val named = read.any { entry -> groups.any { !it.isFree && it.isNamedIn(entry.name) } }
        return read.map { entry ->
            val isKnown = known.any { it.name.equals(entry.name, ignoreCase = true) }
            val own = !isKnown && (!named || group.isNamedIn(entry.name))
            MaterialEntry(entry.quantity, entry.unit ?: group.unit.takeIf { own },
                if (!named && !isKnown && entry.name != group.label) "${group.label} ${entry.name}".take(300) else entry.name)
        }
    }

    private fun lower(word: String) = word.lowercase(Locale.GERMANY)

    /** Wort ohne Satzzeichen am Ende, klein („Sack,“ wird „sack“). */
    private fun key(word: String) = lower(word).trimEnd('.', ',', ':', '!', '?')

    // Stücke an Zeilenumbruch, Semikolon, Komma und Satzende

    private fun pieces(text: String): List<List<String>> {
        val result = mutableListOf<List<String>>()
        for (line in text.split('\n', '\r', ';')) {
            val parts = mutableListOf<List<String>>()
            for (part in commaParts(line)) {
                val words = part.split(' ', '\t', '\u00A0').filter { it.isNotEmpty() && it !in setOf("-", "*", "•") }
                if (words.isEmpty()) continue
                // „Folie, 4 m breit“: der Zusatz bleibt bei der Position.
                if (parts.isNotEmpty() && isRemark(words)) parts[parts.lastIndex] = parts.last().let { it.dropLast(1) + (it.last() + ",") } + words
                else parts += words
            }
            result += parts.flatMap(::sentences)
        }
        return result
    }

    /** Komma trennt, außer zwischen zwei Ziffern („2,5“). */
    private fun commaParts(line: String): List<String> {
        val parts = mutableListOf<String>()
        val current = StringBuilder()
        line.forEachIndexed { index, c ->
            val decimal = c == ',' && line.getOrNull(index - 1)?.isDigit() == true && line.getOrNull(index + 1)?.isDigit() == true
            if (c == ',' && !decimal) {
                parts += current.toString()
                current.clear()
            } else current.append(c)
        }
        return parts + current.toString()
    }

    private fun isRemark(words: List<String>): Boolean {
        if (key(words[0]) in dimensionWords) return true
        val start = if (number(words[0]) != null) 1 else return false
        return words.drop(start).take(2).any { key(it) in dimensionWords } || key(words.getOrNull(start) ?: "") in dimensions
    }

    /** Satzende vor einer neuen Menge („... Folie. 5 Sack Zement“). */
    private fun sentences(words: List<String>): List<List<String>> {
        val result = mutableListOf<List<String>>()
        var current = mutableListOf<String>()
        words.forEachIndexed { index, word ->
            current += word
            if (word.length > 2 && word.endsWith('.') && index + 1 < words.size && (quantity(words, index + 1) != null || key(words[index + 1]) in fillers)) {
                result += current
                current = mutableListOf()
            }
        }
        if (current.isNotEmpty()) result += current
        return result
    }

    // Mehrere Mengen in einem Stück

    private fun groups(words: List<String>): List<List<String>> {
        val result = mutableListOf<List<String>>()
        var start = 0
        while (start < words.size && key(words[start]) in fillers) start++
        var index = start + 1
        while (index < words.size) {
            val word = key(words[index])
            if (word in conjunctions && (quantity(words, index + 1) != null || endsWithQuantity(words, start, index))) {
                result += words.subList(start, index)
                start = index + 1
                index = start + 1
                continue
            }
            if (startsNewGroup(words, start, index)) {
                result += words.subList(start, index)
                start = index
            }
            index++
        }
        if (start < words.size) result += words.subList(start, words.size)
        return result
    }

    /** „Randdämmstreifen 10 Rollen und Folie …“: vor dem „und“ steht schon eine ganze Position mit der Menge am Ende. */
    private fun endsWithQuantity(words: List<String>, start: Int, end: Int): Boolean =
        end - start > 2 && quantity(words, start) == null && key(words[end - 1]) in containers && quantity(words, end - 2)?.next == end - 1

    private fun startsNewGroup(words: List<String>, start: Int, index: Int): Boolean {
        val found = quantity(words, index) ?: return false
        if (key(words[index - 1]) in binding || number(words[index - 1]) != null || key(words[index - 1]) in halves) return false
        val container = found.next < words.size && key(words[found.next]) in containers
        if (!container) return false
        val following = found.next + 1
        val first = quantity(words, start)
        if (first == null) {
            // „Randdämmstreifen 10 Rollen“: die Menge steht hinten und gehört zur laufenden Position.
            return following < words.size && key(words[following]) !in conjunctions && quantity(words, following) == null
        }
        // Zur laufenden Position muss schon eine Bezeichnung gehören, zur neuen ebenso.
        val described = first.next + (if (first.next < words.size && unit(words[first.next]) != null) 1 else 0)
        return described < index && following < words.size && key(words[following]) !in conjunctions
    }

    // Eine Position

    private data class Quantity(val value: Double, val next: Int)

    /** Menge an dieser Stelle; `null`, wenn dort keine steht oder die Zahl ein Maß ist („8 mm“, „2 x 5“). */
    private fun quantity(words: List<String>, index: Int): Quantity? {
        val word = words.getOrNull(index) ?: return null
        var value = number(word)
        var next = index + 1
        if (value == null && word.length > 1 && lower(word).last() in "x×") {
            value = number(word.dropLast(1)) ?: return null
        } else if (value == null) {
            return null
        } else if (next < words.size && value == 1.0 && !word[0].isDigit() && key(words[next]) in halves) {
            value = 0.5
            next++
        } else if (next < words.size && key(words[next]) in times) {
            next++
        }
        if (next < words.size && (key(words[next]) in dimensions || (next > index + 1 && number(words[next])?.let { words[next][0].isDigit() } == true))) return null
        if (next + 1 < words.size && key(words[next]) in measures && key(words[next + 1]) in dimensionWords) return null
        return if (value in 0.001..1_000_000.0) Quantity(value, next) else null
    }

    private fun unit(word: String): String? = key(word).let { containers[it] ?: measures[it] }

    private fun entry(words: List<String>): MaterialEntry? {
        if (words.isEmpty()) return null
        val leading = quantity(words, 0)
        if (leading != null) {
            val unit = words.getOrNull(leading.next)?.let(::unit)
            val rest = words.drop(leading.next + if (unit != null) 1 else 0)
            name(rest)?.let { return MaterialEntry(leading.value, unit, it) }
            // „5 Eimer“ ohne Bezeichnung: der Eimer selbst wird gebraucht.
            return name(words.drop(leading.next))?.let { MaterialEntry(leading.value, null, it) }
        }
        // „Randdämmstreifen 10 Rollen“
        for (index in 1 until words.size) {
            val found = quantity(words, index) ?: continue
            if (found.next == words.lastIndex && key(words[index - 1]) !in binding) {
                val unit = containers[key(words[found.next])] ?: continue
                name(words.take(index))?.let { return MaterialEntry(found.value, unit, it) }
            }
        }
        // „Sack Zement“: eine Einheit ohne Zahl ist einer davon.
        if (words.size > 1 && words[1][0].isUpperCase()) containers[key(words[0])]?.let { unit -> name(words.drop(1))?.let { return MaterialEntry(1.0, unit, it) } }
        return name(words)?.let { MaterialEntry(1.0, null, it) }
    }

    private fun name(words: List<String>): String? {
        val text = words.joinToString(" ").trim { it.isWhitespace() || it in ".,:;!?" }
        if (text.none { it.isLetterOrDigit() }) return null
        return text.take(300).replaceFirstChar { it.titlecase(Locale.GERMANY) }
    }

    // Zahlen

    private val plain = Regex("^\\d{1,7}([.,]\\d{1,3})?$")
    private val thousands = Regex("^\\d{1,3}(\\.\\d{3})+(,\\d{1,3})?$")

    /** „12“, „2,5“, „1.000“, „zwölf“, „fünfundzwanzig“, „zweihundert“, „anderthalb“, „zweieinhalb“. */
    internal fun number(word: String): Double? {
        val text = lower(word)
        if (thousands.matches(text)) return text.replace(".", "").replace(',', '.').toDoubleOrNull()
        if (plain.matches(text)) return text.replace(',', '.').toDoubleOrNull()
        if (text == "½" || text == "halbe" || text == "halber" || text == "halben") return 0.5
        if (text == "anderthalb" || text == "eineinhalb") return 1.5
        if (text.endsWith("einhalb")) return whole(text.removeSuffix("einhalb"))?.let { it + 0.5 }
        return whole(text)?.toDouble()
    }

    private fun whole(text: String): Int? {
        if (text.isEmpty()) return null
        ones[text]?.let { return it }
        for ((word, factor) in listOf("tausend" to 1000, "hundert" to 100)) {
            val at = text.indexOf(word)
            if (at < 0) continue
            val before = if (at == 0) 1 else whole(text.substring(0, at)) ?: return null
            val after = text.substring(at + word.length).removePrefix("und")
            return before * factor + (if (after.isEmpty()) 0 else whole(after) ?: return null)
        }
        teens[text]?.let { return it }
        tens[text]?.let { return it }
        val and = text.indexOf("und")
        if (and <= 0) return null
        return (ones[text.substring(0, and)] ?: return null) + (tens[text.substring(and + 3)] ?: return null)
    }
}

/** Gruppe beim Anfordern (Reiter über dem Textfeld, Werteliste „Materialgruppen“): Sand, Zement, Dämmung, Sonstiges. */
data class MaterialGroup(val key: String, val label: String) {
    /** Freier Text ohne Vorgabe. */
    val isFree: Boolean get() = key == OTHER

    /** Übliche Einheit, wenn keine genannt ist. */
    val unit: String? get() = when (key) {
        "sand" -> "t"
        "cement" -> "Sack"
        "insulation" -> "m²"
        else -> null
    }

    val placeholder: String get() = when (key) {
        "sand" -> "z. B. 5 t 0/8"
        "cement" -> "z. B. 20 Sack"
        "insulation" -> "z. B. 120 m² EPS 40 mm"
        OTHER -> "z. B. 10 Rollen Randdämmstreifen"
        else -> "Menge und Sorte"
    }

    /** Wortstamm („Dämm“), damit auch „Randdämmstreifen“ als genannt gilt. */
    internal fun isNamedIn(text: String): Boolean = text.contains(label.removeSuffix("ung"), ignoreCase = true)

    companion object {
        const val LIST = "materialGroup"
        const val OTHER = "other"
        val defaults = listOf(MaterialGroup("sand", "Sand"), MaterialGroup("cement", "Zement"), MaterialGroup("insulation", "Dämmung"), MaterialGroup(OTHER, "Sonstiges"))

        /** Gruppen aus den Wertelisten; ohne sie die vier üblichen. */
        fun all(lists: ValueLists): List<MaterialGroup> = lists.items(LIST).map { MaterialGroup(it.key, it.label) }.ifEmpty { defaults }
    }
}

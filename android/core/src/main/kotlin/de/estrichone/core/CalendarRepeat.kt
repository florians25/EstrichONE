package de.estrichone.core

import java.time.LocalDate

/**
 * Wiederholung eines Termins wie in der Weboberfläche (`web/webapp/util/calendarEventText.ts`, gleiche Texte) und auf iOS
 * (`CalendarRepeat.swift`): Vorlagen passend zum Beginn („Nie“, „Täglich“, „Werktags (Mo bis Fr)“, „Wöchentlich am
 * Dienstag“ …), welche Vorlage zu einer gespeicherten Regel passt, die Regel als lesbarer Satz und die Zusammenfassung
 * unter „Benutzerdefiniert“.
 */
object CalendarRepeat {
    /** Auswahl „Wiederholen“. */
    enum class Preset { None, Daily, Workdays, Weekly, Monthly, Yearly, Custom }

    /** Eine Vorlage mit Text und Regel ([Preset.Custom] ohne Regel: die Angaben darunter bestimmen sie). */
    data class Option(val preset: Preset, val text: String, val rule: CalendarRecurrence?)

    /** Montag bis Sonntag, Schlüssel wie in der API. */
    val weekdays = listOf("monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday")
    val workdays = weekdays.take(5)
    private val names = mapOf(
        "monday" to "Montag", "tuesday" to "Dienstag", "wednesday" to "Mittwoch", "thursday" to "Donnerstag", "friday" to "Freitag",
        "saturday" to "Samstag", "sunday" to "Sonntag",
    )
    private val shortNames = mapOf("monday" to "Mo", "tuesday" to "Di", "wednesday" to "Mi", "thursday" to "Do", "friday" to "Fr", "saturday" to "Sa", "sunday" to "So")
    private val months = listOf("Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember")

    /** Ausgeschriebener Wochentag („Mittwoch“). */
    fun name(weekday: String): String = names[weekday] ?: weekday

    /** Kurzer Wochentag für die Schalter („Mi“). */
    fun shortName(weekday: String): String = shortNames[weekday] ?: weekday

    /** Wochentag eines Datums als API-Schlüssel. */
    fun weekday(of: LocalDate): String = weekdays[of.dayOfWeek.value - 1]

    /** Vorlagen passend zum ersten Termin; „Nie“ heißt ohne Wiederholung. */
    fun options(start: LocalDate): List<Option> {
        val weekday = weekday(start)
        return listOf(
            Option(Preset.None, "Nie", CalendarRecurrence("none")),
            Option(Preset.Daily, "Täglich", CalendarRecurrence("daily")),
            Option(Preset.Workdays, "Werktags (Mo bis Fr)", CalendarRecurrence("weekly", weekdays = workdays)),
            Option(Preset.Weekly, "Wöchentlich am ${name(weekday)}", CalendarRecurrence("weekly", weekdays = listOf(weekday))),
            Option(Preset.Monthly, "Monatlich am ${start.dayOfMonth}.", CalendarRecurrence("monthly")),
            Option(Preset.Yearly, "Jährlich am ${start.dayOfMonth}. ${months[start.monthValue - 1]}", CalendarRecurrence("yearly")),
            Option(Preset.Custom, "Benutzerdefiniert", null),
        )
    }

    private fun sameDays(a: List<String>?, b: List<String>) = a != null && a.size == b.size && a.toSet() == b.toSet()

    /** Welche Vorlage passt zur Regel? Sonst „Benutzerdefiniert“ (Abstand, Ende oder andere Wochentage). */
    fun preset(rule: CalendarRecurrence?, start: LocalDate): Preset {
        if (rule == null || rule.frequency == "none") return Preset.None
        if (rule.interval != 1 || rule.until != null || rule.count != null) return Preset.Custom
        return when (rule.frequency) {
            "weekly" -> when {
                sameDays(rule.weekdays, workdays) -> Preset.Workdays
                rule.weekdays.isNullOrEmpty() || sameDays(rule.weekdays, listOf(weekday(start))) -> Preset.Weekly
                else -> Preset.Custom
            }
            "daily" -> Preset.Daily
            "monthly" -> Preset.Monthly
            "yearly" -> Preset.Yearly
            else -> Preset.Custom
        }
    }

    /** Regel einer Vorlage (`null` bei „Nie“ und „Benutzerdefiniert“). */
    fun rule(preset: Preset, start: LocalDate): CalendarRecurrence? =
        if (preset == Preset.None || preset == Preset.Custom) null else options(start).firstOrNull { it.preset == preset }?.rule

    /** Wiederholung als Satz, z. B. „Alle 2 Wochen am Montag und Mittwoch, bis 31.03.2027“. Ohne Wiederholung leer. */
    fun text(rule: CalendarRecurrence?, start: LocalDate): String {
        if (rule == null || rule.frequency == "none") return ""
        val n = rule.interval.coerceAtLeast(1)
        val chosen = preset(rule.copy(until = null, count = null), start)
        val month = months[start.monthValue - 1]
        var text = if (n == 1 && chosen != Preset.Custom) {
            options(start).firstOrNull { it.preset == chosen }?.text.orEmpty()
        } else {
            val days = (rule.weekdays?.takeIf { it.isNotEmpty() } ?: listOf(weekday(start)))
                .sortedBy { weekdays.indexOf(it).let { i -> if (i < 0) 7 else i } }.map(::name)
            val list = if (days.size > 1) "${days.dropLast(1).joinToString(", ")} und ${days.last()}" else days.firstOrNull().orEmpty()
            when (rule.frequency) {
                "daily" -> if (n == 1) "Täglich" else "Alle $n Tage"
                "weekly" -> "${if (n == 1) "Wöchentlich" else "Alle $n Wochen"} am $list"
                "monthly" -> "${if (n == 1) "Monatlich" else "Alle $n Monate"} am ${start.dayOfMonth}."
                "yearly" -> "${if (n == 1) "Jährlich" else "Alle $n Jahre"} am ${start.dayOfMonth}. $month"
                else -> ""
            }
        }
        val until = rule.until?.let(::untilText)
        if (until != null) text += ", bis $until"
        else if (rule.count != null) text += ", ${rule.count} Mal"
        return text
    }

    /** Zusammenfassung unter „Benutzerdefiniert“ als ganzer Satz („Wöchentlich am Mittwoch, bis 28.04.2027.“). */
    fun summary(rule: CalendarRecurrence?, start: LocalDate): String = text(rule, start).let { if (it.isEmpty()) "" else "$it." }

    /** „2027-04-28“ als „28.04.2027“. */
    private fun untilText(iso: String): String? {
        val parts = iso.take(10).split("-")
        return if (parts.size == 3) "${parts[2]}.${parts[1]}.${parts[0]}" else null
    }
}

/**
 * Angaben unter „Benutzerdefiniert“ wie im Web: alle n Tage, Wochen, Monate oder Jahre, Wochentage, Ende (nie, am Datum,
 * nach n Terminen). Vorschläge kommen aus dem Beginn (wöchentlich am Wochentag des Beginns, Ende drei Monate später, zehn
 * Termine).
 */
data class CalendarRepeatCustom(
    val frequency: String = "weekly",
    val interval: Int = 1,
    /** Gewählte Wochentage (nur wöchentlich, mindestens einer). */
    val weekdays: Set<String>,
    val end: End = End.Never,
    /** Letzter Tag (bei „Am“). */
    val until: LocalDate,
    /** Anzahl der Termine (bei „Nach“). */
    val count: Int = 10,
) {
    enum class End(val title: String) { Never("Nie"), Until("Am"), Count("Nach") }

    /** Wochentage Montag bis Sonntag in fester Reihenfolge. */
    val orderedWeekdays: List<String> get() = CalendarRepeat.weekdays.filter { it in weekdays }

    /** Wochentag ein- oder ausschalten; der letzte bleibt gewählt. */
    fun toggle(weekday: String): CalendarRepeatCustom = when {
        weekday in weekdays && weekdays.size > 1 -> copy(weekdays = weekdays - weekday)
        weekday in weekdays -> this
        else -> copy(weekdays = weekdays + weekday)
    }

    /** Beginn geändert: ein einzelner Wochentag folgt dem neuen Beginn (wie im Web). */
    fun follow(start: LocalDate): CalendarRepeatCustom = copy(
        weekdays = if (weekdays.size == 1) setOf(CalendarRepeat.weekday(start)) else weekdays,
        until = if (until.isBefore(start)) start.plusMonths(3) else until,
    )

    /** Regel aus den Angaben. */
    fun rule(): CalendarRecurrence = CalendarRecurrence(
        frequency, interval.coerceAtLeast(1), if (frequency == "weekly") orderedWeekdays else null,
        if (end == End.Until) until.toString() else null, if (end == End.Count) count.coerceAtLeast(1) else null,
    )

    companion object {
        val frequencies = listOf("daily", "weekly", "monthly", "yearly")

        /** Einheit passend zur Zahl („Woche“ bzw. „Wochen“). */
        fun unit(frequency: String, interval: Int): String {
            val pair = mapOf("daily" to ("Tag" to "Tage"), "weekly" to ("Woche" to "Wochen"), "monthly" to ("Monat" to "Monate"),
                "yearly" to ("Jahr" to "Jahre"))[frequency] ?: return frequency
            return if (interval == 1) pair.first else pair.second
        }

        /** Aus einer gespeicherten Regel lesen; ohne Regel Vorschläge aus dem Beginn. */
        fun of(rule: CalendarRecurrence?, start: LocalDate): CalendarRepeatCustom {
            val suggested = start.plusMonths(3)
            if (rule == null || rule.frequency !in frequencies) return CalendarRepeatCustom(weekdays = setOf(CalendarRepeat.weekday(start)), until = suggested)
            val until = rule.until?.let { runCatching { LocalDate.parse(it.take(10)) }.getOrNull() }
            return CalendarRepeatCustom(
                frequency = rule.frequency, interval = rule.interval.coerceAtLeast(1),
                weekdays = rule.weekdays?.takeIf { it.isNotEmpty() }?.toSet() ?: setOf(CalendarRepeat.weekday(start)),
                end = when {
                    until != null -> End.Until
                    rule.count != null -> End.Count
                    else -> End.Never
                },
                until = until ?: suggested, count = (rule.count ?: 10).coerceAtLeast(1),
            )
        }
    }
}

/** Auswahl „Wiederholen“ im Formular: Vorlage und Angaben unter „Benutzerdefiniert“ zusammen. */
data class CalendarRepeatChoice(val preset: CalendarRepeat.Preset, val custom: CalendarRepeatCustom) {
    /** Regel für den Termin; `null` ohne Wiederholung. */
    fun rule(start: LocalDate): CalendarRecurrence? = when (preset) {
        CalendarRepeat.Preset.None -> null
        CalendarRepeat.Preset.Custom -> custom.rule()
        else -> CalendarRepeat.rule(preset, start)
    }

    /** Zusammenfassung (nur bei „Benutzerdefiniert“ angezeigt). */
    fun summary(start: LocalDate): String = CalendarRepeat.summary(rule(start), start)

    companion object {
        fun of(rule: CalendarRecurrence?, start: LocalDate) = CalendarRepeatChoice(CalendarRepeat.preset(rule, start), CalendarRepeatCustom.of(rule, start))
    }
}

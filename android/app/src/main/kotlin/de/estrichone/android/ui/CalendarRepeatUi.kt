package de.estrichone.android.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.Remove
import androidx.compose.material.icons.filled.Repeat
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import de.estrichone.core.CalendarEventDraft
import de.estrichone.core.CalendarRepeat
import de.estrichone.core.CalendarRepeatChoice
import de.estrichone.core.CalendarRepeatCustom
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter

private val untilFormat = DateTimeFormatter.ofPattern("dd.MM.yyyy")

/**
 * Wiederholung direkt bei der Zeit wie im Web und auf iOS: Auswahl „Wiederholen“ (Nie, Täglich, Werktags, Wöchentlich am …,
 * Monatlich am …, Jährlich, Benutzerdefiniert). „Benutzerdefiniert“ klappt darunter auf: alle n Tage, Wochen, Monate oder
 * Jahre, Wochentage, Ende (nie, am Datum, nach n Terminen) und eine Zusammenfassung als Satz. Texte und Regeln aus
 * [CalendarRepeat] (Kern, unit-getestet). Meldet den geänderten Entwurf über [onChange].
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun CalendarRepeatRows(draft: CalendarEventDraft, onChange: (CalendarEventDraft) -> Unit, indent: Boolean = true) {
    val start = draft.start.toLocalDate()
    var choice by remember { mutableStateOf(CalendarRepeatChoice.of(draft.recurrence, start)) }
    var shownStart by remember { mutableStateOf(start) }
    var choosingPreset by remember { mutableStateOf(false) }
    var choosingUnit by remember { mutableStateOf(false) }
    var pickingUntil by remember { mutableStateOf(false) }
    fun update(next: CalendarRepeatChoice, day: LocalDate = start) {
        choice = next
        onChange(draft.copy(recurrence = next.rule(day)))
    }
    // Beginn geändert: ein einzelner Wochentag folgt ihm, Vorlagen rechnen vom neuen Tag aus.
    LaunchedEffect(start) {
        if (start != shownStart) {
            shownStart = start
            update(choice.copy(custom = choice.custom.follow(start)), start)
        }
    }
    val options = CalendarRepeat.options(start)
    RepeatLine(Icons.Filled.Repeat, indent) {
        Box(Modifier.weight(1f)) {
            Row(Modifier.clickable { choosingPreset = true }.padding(vertical = 8.dp).testTag("calendarRepeatPicker")
                .semantics { contentDescription = "Wiederholen, ${options.first { it.preset == choice.preset }.text}" },
                verticalAlignment = Alignment.CenterVertically) {
                Text(if (choice.preset == CalendarRepeat.Preset.None) "Wiederholen: Nie" else options.first { it.preset == choice.preset }.text,
                    style = MaterialTheme.typography.bodyLarge)
                Icon(Icons.Filled.ArrowDropDown, null, tint = tones.textSecondary)
            }
            DropdownMenu(choosingPreset, onDismissRequest = { choosingPreset = false }) {
                options.forEach { option ->
                    DropdownMenuItem(text = { Text(option.text) }, onClick = {
                        choosingPreset = false
                        update(choice.copy(preset = option.preset))
                    })
                }
            }
        }
    }
    if (choice.preset != CalendarRepeat.Preset.Custom) return
    val custom = choice.custom
    fun change(next: CalendarRepeatCustom) = update(choice.copy(custom = next))
    RepeatLine(null, indent) {
        Text("Wiederholen alle", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
        Stepper(custom.interval, 1..99, "Abstand", { change(custom.copy(interval = it)) }) { "$it" }
        Box {
            Row(Modifier.clickable { choosingUnit = true }.padding(8.dp).testTag("calendarRepeatUnit"), verticalAlignment = Alignment.CenterVertically) {
                Text(CalendarRepeatCustom.unit(custom.frequency, custom.interval), style = MaterialTheme.typography.bodyLarge)
                Icon(Icons.Filled.ArrowDropDown, null, tint = tones.textSecondary)
            }
            DropdownMenu(choosingUnit, onDismissRequest = { choosingUnit = false }) {
                CalendarRepeatCustom.frequencies.forEach { frequency ->
                    DropdownMenuItem(text = { Text(CalendarRepeatCustom.unit(frequency, custom.interval)) }, onClick = {
                        choosingUnit = false
                        change(custom.copy(frequency = frequency))
                    })
                }
            }
        }
    }
    if (custom.frequency == "weekly") {
        Column(Modifier.fillMaxWidth().padding(start = if (indent) 40.dp else 0.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text("An Wochentagen", style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                CalendarRepeat.weekdays.forEach { weekday ->
                    val chosen = weekday in custom.weekdays
                    Box(Modifier.weight(1f).heightIn(min = 40.dp).clip(CircleShape)
                        .then(if (chosen) Modifier.background(MaterialTheme.colorScheme.primary) else Modifier.border(1.dp, tones.separator, CircleShape))
                        .clickable { change(custom.toggle(weekday)) }
                        .semantics { contentDescription = CalendarRepeat.name(weekday); selected = chosen },
                        contentAlignment = Alignment.Center) {
                        Text(CalendarRepeat.shortName(weekday), fontWeight = FontWeight.SemiBold,
                            color = if (chosen) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurface)
                    }
                }
            }
        }
    }
    RepeatLine(null, indent) {
        Text("Endet", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
        SingleChoiceSegmentedButtonRow(Modifier.testTag("calendarRepeatEnd")) {
            CalendarRepeatCustom.End.entries.forEachIndexed { index, end ->
                SegmentedButton(selected = custom.end == end, onClick = { change(custom.copy(end = end)) },
                    shape = SegmentedButtonDefaults.itemShape(index, CalendarRepeatCustom.End.entries.size), icon = {}) { Text(end.title) }
            }
        }
    }
    when (custom.end) {
        CalendarRepeatCustom.End.Until -> RepeatLine(null, indent) {
            Text("Letzter Tag", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
            Text(custom.until.format(untilFormat), style = MaterialTheme.typography.bodyLarge, color = MaterialTheme.colorScheme.primary,
                modifier = Modifier.clickable { pickingUntil = true }.padding(8.dp).semantics { contentDescription = "Letzter Tag, ${custom.until.format(untilFormat)}" })
        }
        CalendarRepeatCustom.End.Count -> RepeatLine(null, indent) {
            Text("Anzahl", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
            Stepper(custom.count, 1..999, "Anzahl", { change(custom.copy(count = it)) }) { "$it Terminen" }
        }
        CalendarRepeatCustom.End.Never -> Unit
    }
    choice.summary(start).takeIf { it.isNotEmpty() }?.let { summary ->
        Text(summary, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary,
            modifier = Modifier.padding(start = if (indent) 40.dp else 0.dp).testTag("calendarRepeatSummary"))
    }

    if (pickingUntil) {
        val state = rememberDatePickerState(initialSelectedDateMillis = custom.until.atStartOfDay().toInstant(ZoneOffset.UTC).toEpochMilli())
        DatePickerDialog(onDismissRequest = { pickingUntil = false }, confirmButton = {
            TextButton(onClick = {
                state.selectedDateMillis?.let { millis ->
                    val date = Instant.ofEpochMilli(millis).atZone(ZoneOffset.UTC).toLocalDate()
                    change(custom.copy(until = if (date.isBefore(start)) start else date))
                }
                pickingUntil = false
            }) { Text("Übernehmen") }
        }, dismissButton = { TextButton(onClick = { pickingUntil = false }) { Text("Abbrechen") } }) { DatePicker(state) }
    }
}

/** Zeile wie im Formular: Symbol links (oder Einzug), Inhalt rechts. */
@Composable
private fun RepeatLine(icon: androidx.compose.ui.graphics.vector.ImageVector?, indent: Boolean, content: @Composable RowScope.() -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
        if (indent) Box(Modifier.width(40.dp)) { if (icon != null) Icon(icon, null, tint = tones.textSecondary) }
        else if (icon != null) {
            Icon(icon, null, tint = tones.textSecondary, modifier = Modifier.size(20.dp))
            Spacer(Modifier.width(12.dp))
        }
        content()
    }
}

/** Zahl mit Minus und Plus (Abstand, Anzahl). */
@Composable
private fun Stepper(value: Int, range: IntRange, label: String, onValue: (Int) -> Unit, text: (Int) -> String) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        IconButton(onClick = { onValue((value - 1).coerceIn(range)) }, enabled = value > range.first) { Icon(Icons.Filled.Remove, "$label verringern") }
        Text(text(value), style = MaterialTheme.typography.bodyLarge, color = Color.Unspecified)
        IconButton(onClick = { onValue((value + 1).coerceIn(range)) }, enabled = value < range.last) { Icon(Icons.Filled.Add, "$label erhöhen") }
    }
}

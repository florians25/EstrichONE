package de.estrichone.android.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Person
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.core.ApiException
import de.estrichone.core.DailyStaffing
import de.estrichone.core.FeedbackKind
import de.estrichone.core.InternalArea
import de.estrichone.core.InternalPlanning
import de.estrichone.core.InternalSlot
import de.estrichone.core.StaffingDay
import de.estrichone.core.StaffingQuickPlan
import de.estrichone.core.internalAreas
import de.estrichone.core.planInternal
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** Interne Bereiche des Tages (z. B. VERW): Bereich, Zeit, Personen mit x zum Herausnehmen. Ohne Bauakte und Route. */
@Composable
internal fun InternalBlock(slot: InternalSlot, onRemove: (StaffingDay.Person) -> Unit) {
    Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 16.dp, top = 12.dp, bottom = 8.dp).testTag("staffingInternal-${slot.areaCode}"),
        verticalAlignment = Alignment.CenterVertically) {
        AreaCode(slot.areaCode, slot.areaColor)
        Spacer(Modifier.width(10.dp))
        Text(slot.areaName, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f),
            maxLines = 1, overflow = TextOverflow.Ellipsis)
        Text(if (slot.standardRuleId == null) slot.timeText else "${slot.timeText}, Standard", style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
    }
    slot.notes?.takeIf { it.isNotBlank() }?.let { Secondary(it, Modifier.padding(start = 16.dp, end = 16.dp, bottom = 6.dp), maxLines = 2) }
    slot.people.forEach { person ->
        HorizontalDivider(Modifier.padding(start = 56.dp), color = tones.separator)
        Row(Modifier.fillMaxWidth().heightIn(min = 52.dp).padding(start = 20.dp, end = 4.dp).testTag("staffingInternalPerson-${person.name}"),
            verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Filled.Person, null, tint = tones.textSecondary, modifier = Modifier.size(22.dp))
            Spacer(Modifier.width(14.dp))
            Text(person.name, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
            IconButton(onClick = { onRemove(person) }, modifier = Modifier.testTag("staffingInternalRemove-${person.name}")) {
                Icon(Icons.Filled.Close, "${person.name} aus ${slot.areaCode} herausnehmen", tint = tones.danger)
            }
        }
    }
}

/** Kürzel eines Bereichs mit farbigem Rahmen (durchgezogen), z. B. „VERW“. */
@Composable
internal fun AreaCode(code: String, color: String?) {
    Box(Modifier.border(1.5.dp, parseColor(color) ?: MaterialTheme.colorScheme.primary, RoundedCornerShape(4.dp))
        .background(tones.fill, RoundedCornerShape(4.dp)).padding(horizontal = 6.dp, vertical = 1.dp)) {
        Text(code, style = MaterialTheme.typography.labelLarge, fontFamily = FontFamily.Monospace, fontWeight = FontWeight.SemiBold)
    }
}

/**
 * „Intern einplanen“ (wie StaffingQuickSheet.swift mit Bereich): Bereich wählen (VERW, LAGER …), Personen ankreuzen,
 * ganztägig oder mit Uhrzeit. Direkt an den Server (`POST /planning/internal`), ohne Verbindung nicht möglich.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun InternalPlanSheet(day: StaffingDay, onDismiss: () -> Unit, onDone: () -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    var areas by remember { mutableStateOf<List<InternalArea>?>(null) }
    var area by remember { mutableStateOf<InternalArea?>(null) }
    var selected by remember { mutableStateOf(emptySet<String>()) }
    var allDay by remember { mutableStateOf(false) }
    var start by remember { mutableStateOf(de.estrichone.core.PlanTime.clock(de.estrichone.core.PlanningWorkday.start)) }
    var end by remember { mutableStateOf(de.estrichone.core.PlanTime.clock(de.estrichone.core.PlanningWorkday.end)) }
    var saving by remember { mutableStateOf(false) }

    LaunchedEffect(Unit) {
        val loaded = runCatching { withContext(Dispatchers.IO) { session.api.internalAreas() } }.getOrDefault(emptyList())
        areas = loaded
        if (area == null) area = loaded.firstOrNull()
    }

    val people = StaffingQuickPlan.candidates(day)
    val chosen = people.filter { it.id in selected }
    val already = { person: StaffingDay.Person -> day.internalSlots.any { it.areaId == area?.id && it.contains(person.id) } }
    val timeValid = allDay || (start.length == 5 && end.length == 5 && end > start)

    fun submit() {
        val target = area ?: return
        saving = true
        scope.launch {
            runCatching {
                withContext(Dispatchers.IO) {
                    session.api.planInternal(target.id, chosen.map { it.id }, listOf(day.day), if (allDay) null else "$start:00", if (allDay) null else "$end:00")
                }
            }.onSuccess { result ->
                val hint = result.warnings.firstOrNull()?.let { ". Hinweis: $it" }.orEmpty()
                model.message(InternalPlanning.confirmation(chosen, target.code, 1) + hint)
                onDone()
            }.onFailure { error ->
                saving = false
                val offline = error is ApiException && error.isOffline
                if (offline) model.message("Keine Verbindung. Interne Bereiche lassen sich nur mit Verbindung planen.", FeedbackKind.Warning)
                else model.error(error.message ?: "Einplanen nicht möglich.")
            }
        }
    }

    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            TextButton(onClick = onDismiss, modifier = Modifier.width(112.dp)) { Text("Abbrechen", maxLines = 1) }
            Column(Modifier.weight(1f), horizontalAlignment = Alignment.CenterHorizontally) {
                Text("Intern einplanen", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 1)
                Text(de.estrichone.core.PlanChange.dayText(day.day), style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, maxLines = 1)
            }
            Spacer(Modifier.width(112.dp))
        }
        LazyColumn(Modifier.weight(1f, fill = false), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = 16.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)) {
            item(key = "area") { Column {
                SectionHeader("Bereich", Modifier.padding(top = 0.dp).semantics { heading() })
                when {
                    areas == null -> Secondary("Bereiche werden geladen …")
                    areas!!.isEmpty() -> Secondary("Keine internen Bereiche verfügbar. Ohne Verbindung lassen sich Bereiche nicht laden.")
                    else -> Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        areas!!.forEach { option ->
                            FilterChip(selected = area?.id == option.id, onClick = { area = option }, label = { Text(option.label, maxLines = 1) },
                                modifier = Modifier.testTag("internalArea-${option.code}"))
                        }
                    }
                }
                Secondary("Interne Zeit ohne Bauakte, z. B. Büro, Lager oder Schulung. Erscheint im Wochenplan als eigene Zeile.", Modifier.padding(top = 4.dp))
            } }
            item(key = "time") { Column {
                SectionHeader("Zeit")
                SectionCard {
                    Row(Modifier.fillMaxWidth().heightIn(min = 52.dp).clickable(role = Role.Switch) { allDay = !allDay }.padding(horizontal = 16.dp),
                        verticalAlignment = Alignment.CenterVertically) {
                        Text("Ganztägig", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                        Switch(checked = allDay, onCheckedChange = { allDay = it }, modifier = Modifier.testTag("internalAllDay"))
                    }
                    if (!allDay) {
                        Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                            TimeField(start, { start = it }, "Von", Modifier.weight(1f))
                            TimeField(end, { end = it }, "Bis", Modifier.weight(1f))
                        }
                        if (!timeValid) Text("Die Endzeit muss nach der Startzeit liegen.", style = MaterialTheme.typography.bodySmall, color = tones.danger,
                            modifier = Modifier.padding(start = 16.dp, bottom = 8.dp))
                    }
                }
            } }
            item(key = "people-header") { SectionHeader(if (selected.isEmpty()) "Mitarbeiter" else "Mitarbeiter (${selected.size} gewählt)") }
            item(key = "people") {
                SectionCard {
                    people.forEachIndexed { index, person ->
                        if (index > 0) RowDivider(56.dp)
                        val there = already(person)
                        val checked = there || person.id in selected
                        Row(Modifier.fillMaxWidth().heightIn(min = 56.dp)
                            .clickable(enabled = !there, role = Role.Checkbox) {
                                selected = if (person.id in selected) selected - person.id else selected + person.id
                            }
                            .padding(horizontal = 8.dp, vertical = 4.dp).testTag("internalPerson-${person.name}"),
                            verticalAlignment = Alignment.CenterVertically) {
                            Checkbox(checked = checked, onCheckedChange = null, enabled = !there)
                            Spacer(Modifier.width(8.dp))
                            Column(Modifier.weight(1f)) {
                                Text(person.name, style = MaterialTheme.typography.bodyLarge)
                                Secondary(if (there) "Bereits hier eingeplant" else DailyStaffing.status(person.id, day).text, maxLines = 2)
                            }
                        }
                    }
                }
            }
            if (chosen.isNotEmpty()) {
                val hints = StaffingQuickPlan.hints(chosen, null, day, area?.id)
                if (hints.isNotEmpty()) item(key = "hints") {
                    Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                        hints.forEach { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.warning) }
                    }
                }
            }
        }
        Button(onClick = { submit() }, enabled = area != null && chosen.isNotEmpty() && timeValid && !saving,
            modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp).heightIn(min = 48.dp).testTag("internalConfirm")) {
            Text(if (chosen.isEmpty()) "Einplanen" else "${StaffingQuickPlan.peopleText(chosen)} auf ${area?.code ?: "Bereich"} einplanen", maxLines = 1)
        }
    }
}

package de.estrichone.android.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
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
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.core.DailyStaffing
import de.estrichone.core.Dates
import de.estrichone.core.DayPlanCrew
import de.estrichone.core.DispatchDesk
import de.estrichone.core.FeedbackKind
import de.estrichone.core.PlanChange
import de.estrichone.core.PlanOutcome
import de.estrichone.core.PlanTime
import de.estrichone.core.PlanningWorkday
import de.estrichone.core.QuickPlan
import de.estrichone.core.StaffingDesk
import de.estrichone.core.StaffingQuickPlan
import de.estrichone.core.StaffingState
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate

/**
 * „Mitarbeiter einplanen“ aus der Bauakte (wie StaffingQuickSheet.swift): Tag wählen, Personen ankreuzen (frei zuerst,
 * mit Status und Hinweisen), „Einplanen“. Steht an dem Tag schon ein Einsatz der Baustelle, werden die Personen dort
 * ergänzt; sonst entsteht ein Einsatz ohne Kolonne zur Tagesarbeitszeit der Firma (z. B. 06:30 bis 15:00 Uhr) mit der Tätigkeit nach dem Stand der Bauakte. Ohne
 * Verbindung vorgemerkt wie in der Disposition. [planning]: „Einsatz anlegen“ aus der Disposition mit Kolonne und Uhrzeit,
 * auch ohne Personen.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun StaffingQuickSheet(
    bauakteId: String, title: String, activity: String, initialDay: String?,
    startTime: String = PlanTime.text(PlanningWorkday.start), heading: String = "Mitarbeiter einplanen", chooseActivity: Boolean = false,
    planning: Boolean = false, initialPeople: Set<String> = emptySet(),
    onDismiss: () -> Unit, onDone: () -> Unit,
) {
    val session = LocalSession.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val desk = remember(session) { StaffingDesk(session.api, session.store.backend) }
    val today = remember { LocalDate.now(Dates.zone) }
    val planned = remember(initialDay) { initialDay?.let { de.estrichone.core.ApiDate.day(it) }?.takeIf { it > today.plusDays(2) } }
    var date by remember { mutableStateOf(initialDay?.let { de.estrichone.core.ApiDate.day(it) }?.takeIf { !it.isBefore(today) } ?: today) }
    var state by remember { mutableStateOf<StaffingState?>(null) }
    var loading by remember { mutableStateOf(true) }
    var selected by remember { mutableStateOf(initialPeople) }
    var saving by remember { mutableStateOf(false) }
    var task by remember { mutableStateOf(activity) }
    // Aus der Disposition: Kolonne und Uhrzeit gleich mit festlegen.
    var crews by remember { mutableStateOf(emptyList<DayPlanCrew>()) }
    var crewId by remember { mutableStateOf<String?>(null) }
    var start by remember { mutableStateOf(startTime.take(5)) }
    var end by remember { mutableStateOf(PlanTime.clock(PlanningWorkday.end)) }

    LaunchedEffect(date) {
        loading = true
        val requested = date.toString()
        val loaded = withContext(Dispatchers.IO) { desk.load(requested) }
        val plan = if (planning) withContext(Dispatchers.IO) { desk.dispatch.load(requested) }.plan else null
        if (requested == date.toString()) {
            crews = plan?.sortedCrews.orEmpty()
            if (crews.none { it.id == crewId }) crewId = null
            state = loaded
            val known = loaded.day?.let { DailyStaffing.people(it).map { p -> p.id }.toSet() }.orEmpty()
            selected = selected.filter { it in known }.toSet()
            loading = false
        }
    }

    val day = state?.day?.takeIf { it.day == date.toString() }
    val existing = StaffingQuickPlan.existingJob(bauakteId, day)
    val people = day?.let { StaffingQuickPlan.candidates(it) }.orEmpty()
    val chosen = people.filter { it.id in selected }
    val timeValid = !planning || existing != null || (start.length == 5 && end.length == 5 && end > start)

    /** Kolonne wählen: ihre verfügbaren Mitarbeiter ersetzen die Auswahl der bisherigen Kolonne, einzeln Gewählte bleiben. */
    fun chooseCrew(id: String?) {
        val before = crews.firstOrNull { it.id == crewId }?.available?.map { it.id }.orEmpty().toSet()
        val known = people.map { it.id }.toSet()
        crewId = id
        selected = (selected - before) + crews.firstOrNull { it.id == id }?.available?.map { it.id }?.filter { it in known }.orEmpty()
    }

    fun submit() {
        val current = day
        // Neuer Einsatz: Ende der Tagesarbeitszeit der Firma, solange der Beginn davor liegt.
        val workdayEnd = PlanTime.text(PlanningWorkday.end)
        val from = if (existing != null) null else if (planning) "$start:00" else startTime
        val until = if (from == null) null else if (planning) "$end:00" else workdayEnd.takeIf { from < it }
        val change = StaffingQuickPlan.change(bauakteId, title, date.toString(), current, chosen, task, from, until,
            crewId = crewId.takeIf { existing == null }, allowsEmpty = planning)
        if (change == null) {
            model.message("Die gewählten Personen sind dort bereits eingeteilt.", FeedbackKind.Info)
            onDismiss()
            return
        }
        saving = true
        scope.launch {
            when (val outcome = withContext(Dispatchers.IO) { desk.dispatch.perform(change) }) {
                is PlanOutcome.Applied -> {
                    val hint = outcome.warnings.firstOrNull()?.let { ". Hinweis: $it" }.orEmpty()
                    model.message(StaffingQuickPlan.confirmation(chosen.size) + hint)
                    onDone()
                }
                PlanOutcome.Queued -> {
                    model.message(DispatchDesk.QUEUED, FeedbackKind.Info)
                    onDone()
                }
                is PlanOutcome.Failed -> {
                    saving = false
                    model.error(outcome.message)
                }
            }
        }
    }

    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            TextButton(onClick = onDismiss, modifier = Modifier.width(112.dp)) { Text("Abbrechen", maxLines = 1) }
            Column(Modifier.weight(1f), horizontalAlignment = Alignment.CenterHorizontally) {
                Text(heading, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 1)
                Text(title, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            Spacer(Modifier.width(112.dp))
        }
        LazyColumn(Modifier.weight(1f, fill = false), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = 16.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)) {
            item(key = "day") { Column {
                SectionHeader("Tag", Modifier.padding(top = 0.dp))
                Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    (QuickPlan.quickDays.map { (label, offset) -> label to today.plusDays(offset) } + listOfNotNull(planned?.let { PlanChange.dayText(it.toString()) to it }))
                        .forEach { (label, value) ->
                            FilterChip(selected = date == value, onClick = { date = value }, label = { Text(label, maxLines = 1) },
                                modifier = Modifier.testTag("staffingQuickDay-$label"))
                        }
                }
                if (existing != null) {
                    Secondary("Am ${PlanChange.dayText(date.toString())} besteht schon ein Einsatz: ${existing.timeText}, ${existing.activity}" +
                        (existing.crewName?.let { ", $it" } ?: "") + ". Die Personen werden dort ergänzt.", Modifier.padding(top = 4.dp))
                } else {
                    if (!planning) Secondary("Neuer Einsatz ab ${startTime.take(5)} Uhr: $task. Uhrzeit und Kolonne lassen sich in der Disposition ändern.",
                        Modifier.padding(top = 4.dp))
                }
            } }
            if (chooseActivity) item(key = "activity") { Column {
                SectionHeader("Tätigkeit")
                Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    QuickPlan.activities(activity).distinct().forEach { option ->
                        FilterChip(selected = task == option, onClick = { task = option }, label = { Text(option, maxLines = 1) },
                            modifier = Modifier.testTag("staffingQuickActivity-$option"))
                    }
                }
            } }
            if (planning && existing == null) {
                if (crews.isNotEmpty()) item(key = "crew") { Column {
                    SectionHeader("Kolonne")
                    Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        FilterChip(selected = crewId == null, onClick = { chooseCrew(null) }, label = { Text("Ohne Kolonne", maxLines = 1) })
                        crews.forEach { crew ->
                            FilterChip(selected = crewId == crew.id, onClick = { chooseCrew(crew.id) }, label = { Text(crew.name, maxLines = 1) },
                                modifier = Modifier.testTag("staffingQuickCrew-${crew.name}"))
                        }
                    }
                    if (crewId != null) Secondary("Die verfügbaren Mitarbeiter der Kolonne sind unten ausgewählt und lassen sich ändern.", Modifier.padding(top = 4.dp))
                } }
                item(key = "time") { Column {
                    SectionHeader("Uhrzeit")
                    Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                        TimeField(start, { start = it }, "Von", Modifier.weight(1f))
                        TimeField(end, { end = it }, "Bis", Modifier.weight(1f))
                    }
                    if (!timeValid) Text("Die Endzeit muss nach der Startzeit liegen.", style = MaterialTheme.typography.bodySmall, color = tones.danger, modifier = Modifier.padding(top = 4.dp))
                } }
            }
            item(key = "people-header") {
                SectionHeader(if (selected.isEmpty()) "Mitarbeiter" else "Mitarbeiter (${selected.size} gewählt)")
            }
            item(key = "people") {
                when {
                    day != null -> SectionCard {
                        people.forEachIndexed { index, person ->
                            if (index > 0) RowDivider(56.dp)
                            val status = DailyStaffing.status(person.id, day)
                            val already = existing?.contains(person.id) == true
                            val checked = already || person.id in selected
                            Row(Modifier.fillMaxWidth().heightIn(min = 56.dp)
                                .clickable(enabled = !already, role = Role.Checkbox) {
                                    selected = if (person.id in selected) selected - person.id else selected + person.id
                                }
                                .padding(horizontal = 8.dp, vertical = 4.dp).testTag("staffingQuickPerson-${person.name}"),
                                verticalAlignment = Alignment.CenterVertically) {
                                Checkbox(checked = checked, onCheckedChange = null, enabled = !already)
                                Spacer(Modifier.width(8.dp))
                                Column(Modifier.weight(1f)) {
                                    Text(person.name, style = MaterialTheme.typography.bodyLarge)
                                    Secondary(if (already) "Bereits hier eingeteilt" else status.text, maxLines = 2)
                                }
                            }
                        }
                    }
                    loading -> Row(verticalAlignment = Alignment.CenterVertically) {
                        CircularProgressIndicator(Modifier.padding(8.dp))
                        Secondary("Mitarbeiter werden geladen …")
                    }
                    else -> Secondary(state?.message ?: StaffingDesk.OFFLINE_UNAVAILABLE)
                }
            }
            if (day != null && chosen.isNotEmpty()) {
                val hints = StaffingQuickPlan.hints(chosen, bauakteId, day)
                if (hints.isNotEmpty()) item(key = "hints") {
                    Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                        hints.forEach { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.warning) }
                    }
                }
            }
        }
        Button(onClick = { submit() }, enabled = (chosen.isNotEmpty() || (planning && existing == null && day != null)) && timeValid && !saving,
            modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp).heightIn(min = 48.dp).testTag("staffingQuickConfirm")) {
            Text(if (chosen.isEmpty()) (if (planning) "Ohne Personen anlegen" else "Einplanen") else "${StaffingQuickPlan.peopleText(chosen)} einplanen", maxLines = 1)
        }
    }
}

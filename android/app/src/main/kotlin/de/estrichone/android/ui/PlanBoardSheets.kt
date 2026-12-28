package de.estrichone.android.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowForward
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Business
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material.icons.outlined.Circle
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.core.ApiException
import de.estrichone.core.BacklogEntry
import de.estrichone.core.DailyStaffing
import de.estrichone.core.DayPlanCrew
import de.estrichone.core.DispatchDesk
import de.estrichone.core.InternalSlot
import de.estrichone.core.PersonName
import de.estrichone.core.PlanChange
import de.estrichone.core.PlanChoice
import de.estrichone.core.PlanChoices
import de.estrichone.core.StaffingDay
import de.estrichone.core.planningBacklog
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext

/** Kopf der Blätter: „Abbrechen“, Titel und eine Zeile darunter. */
@Composable
private fun SheetHeader(title: String, subtitle: String, onDismiss: () -> Unit) {
    Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        TextButton(onClick = onDismiss, modifier = Modifier.width(112.dp)) { Text("Abbrechen", maxLines = 1) }
        Column(Modifier.weight(1f), horizontalAlignment = Alignment.CenterHorizontally) {
            Text(title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(subtitle, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        Spacer(Modifier.width(112.dp))
    }
}

/** Zeile mit Schalter; die ganze Zeile ist antippbar. */
@Composable
private fun ToggleRow(text: String, checked: Boolean, tag: String, onChange: (Boolean) -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 52.dp).clickable(role = Role.Switch) { onChange(!checked) }.padding(horizontal = 16.dp).testTag(tag),
        verticalAlignment = Alignment.CenterVertically) {
        Text(text, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
        Spacer(Modifier.width(12.dp))
        Switch(checked = checked, onCheckedChange = null)
    }
}

/**
 * Personen eines Einsatzes für den Tag wählen (wie PlanPeopleSheet auf iOS): alle Mitarbeiter mit Häkchen und Status, ein Tipp
 * auf „übernehmen“. Wer schon bei einem anderen Einsatz steht, wird dort auf Wunsch gleich herausgenommen.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun PlanPeopleSheet(job: StaffingDay.Job, day: StaffingDay, dayTitle: String, onDismiss: () -> Unit, onDone: (List<PlanChange.StaffAssignment>) -> Unit) {
    val before = remember { job.people.map { it.id }.toSet() }
    var selected by remember { mutableStateOf(before) }
    var movesOthers by remember { mutableStateOf(true) }
    var search by remember { mutableStateOf("") }
    // Gewählte in der Reihenfolge der Liste (Eingeteilte behalten ihren Platz).
    val chosen = DailyStaffing.people(day).map { it.id }.filter { it in selected }
    val elsewhere = DailyStaffing.elsewhere(chosen, job.assignmentId, day)
    val query = DailyStaffing.fold(search.trim())
    val others = DailyStaffing.candidates(job.assignmentId, day, search)
    val sections = listOf("Eingeteilt" to job.people.filter { query.isEmpty() || DailyStaffing.fold(it.name).contains(query) }) +
        listOf("Frei" to DailyStaffing.Kind.Free, "Bei anderem Einsatz" to DailyStaffing.Kind.Assigned, "Abwesend" to DailyStaffing.Kind.Absent)
            .map { (title, kind) -> title to others.filter { DailyStaffing.status(it.id, day).kind == kind } }
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        SheetHeader("Personen einteilen", job.title, onDismiss)
        OutlinedTextField(search, { search = it }, Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp), singleLine = true,
            leadingIcon = { Icon(Icons.Filled.Search, null) }, label = { Text("Name suchen") })
        LazyColumn(Modifier.weight(1f, fill = false), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = 16.dp), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            val filled = sections.filter { it.second.isNotEmpty() }
            if (filled.isEmpty()) {
                item(key = "none") {
                    EmptyState(Icons.Filled.Search, "Niemand gefunden", if (search.isBlank()) "Keine Mitarbeiter für diesen Tag bekannt." else "Kein Name passt zur Suche.")
                }
            }
            filled.forEach { (title, people) ->
                item(key = "header-$title") { SectionHeader(title, Modifier.padding(top = 0.dp)) }
                item(key = "card-$title") {
                    SectionCard {
                        people.forEachIndexed { index, person ->
                            if (index > 0) RowDivider(56.dp)
                            PickRow(person, job, day, person.id in selected) { selected = if (person.id in selected) selected - person.id else selected + person.id }
                        }
                    }
                }
            }
        }
        if (elsewhere.isNotEmpty()) {
            ToggleRow(if (elsewhere.map { it.userId }.toSet().size == 1) "Aus dem bisherigen Einsatz herausnehmen" else "Aus den bisherigen Einsätzen herausnehmen",
                movesOthers, "planMoveOthers") { movesOthers = it }
        }
        Button(onClick = { onDone(DailyStaffing.setting(chosen, job.assignmentId, day, movesOthers)) }, enabled = selected != before,
            modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp).padding(top = 8.dp).testTag("planPeopleConfirm")) {
            Text(when (selected.size) {
                0 -> if (before.isEmpty()) "Personen auswählen" else "Alle herausnehmen"
                1 -> "1 Person übernehmen"
                else -> "${selected.size} Personen übernehmen"
            }, maxLines = 1)
        }
        AppliesTo(dayTitle)
    }
}

@Composable
private fun AppliesTo(dayTitle: String) {
    Text("Gilt für $dayTitle.", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, textAlign = TextAlign.Center,
        modifier = Modifier.fillMaxWidth().padding(vertical = 10.dp))
}

@Composable
private fun PickRow(person: StaffingDay.Person, job: StaffingDay.Job, day: StaffingDay, checked: Boolean, onToggle: () -> Unit) {
    val status = DailyStaffing.status(person.id, day)
    val others = (status.jobs.filter { it.assignmentId != job.assignmentId }.map { it.title } + status.areas).joinToString(", ")
    // Wo die Person sonst noch steht; „Frei“ sagt schon die Überschrift.
    val detail = when {
        status.absence != null -> status.text
        others.isEmpty() -> null
        job.contains(person.id) -> "Auch bei $others"
        else -> others
    }
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).clickable(role = Role.Checkbox, onClickLabel = if (checked) "Abwählen" else "Auswählen", onClick = onToggle)
        .padding(horizontal = 16.dp, vertical = 8.dp).testTag("planPick-${person.name}"), verticalAlignment = Alignment.CenterVertically) {
        Icon(if (checked) Icons.Filled.CheckCircle else Icons.Outlined.Circle, if (checked) "Gewählt" else "Nicht gewählt",
            tint = if (checked) MaterialTheme.colorScheme.primary else tones.textTertiary, modifier = Modifier.size(26.dp))
        Spacer(Modifier.width(14.dp))
        Column(Modifier.weight(1f)) {
            Text(person.name, style = MaterialTheme.typography.bodyLarge)
            if (detail != null) Text(detail, style = MaterialTheme.typography.bodyMedium, color = if (status.absence != null) tones.warning else tones.textSecondary, maxLines = 2,
                overflow = TextOverflow.Ellipsis)
        }
    }
}

/** Auswahl im Blatt einer Person. */
internal sealed interface PersonAction {
    data class Assign(val job: StaffingDay.Job, val additional: Boolean) : PersonAction
    data class Remove(val job: StaffingDay.Job) : PersonAction
    data class RemoveInternal(val slot: InternalSlot) : PersonAction
    /** Baustelle, die an dem Tag noch nicht geplant ist, oder ein interner Bereich. */
    data object OtherSite : PersonAction
}

/** Eine Person für den Tag einteilen: Einsatz antippen setzt sie dorthin um, auf Wunsch zusätzlich; hier auch herausnehmen. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun PlanPersonSheet(person: StaffingDay.Person, day: StaffingDay, dayTitle: String, onDismiss: () -> Unit, onDone: (PersonAction) -> Unit) {
    var additional by remember { mutableStateOf(false) }
    val jobs = DailyStaffing.groups(day).flatMap { it.jobs }
    val current = jobs.filter { it.contains(person.id) }
    val slots = day.internalSlots.filter { it.contains(person.id) }
    val targets = jobs.filter { !it.contains(person.id) }
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        SheetHeader(person.name, dayTitle, onDismiss)
        LazyColumn(Modifier.weight(1f, fill = false), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 8.dp, bottom = 8.dp), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            day.absent.firstOrNull { it.id == person.id }?.let { absent ->
                item(key = "absent") {
                    Banner(absent.absenceNote?.takeIf { it.isNotBlank() }?.let { "An diesem Tag: $it" } ?: "An diesem Tag abwesend", Icons.Filled.Warning, tones.warning, tones.warningSoft)
                }
            }
            if (current.isNotEmpty() || slots.isNotEmpty()) {
                item(key = "current-header") { SectionHeader("Eingeteilt", Modifier.padding(top = 0.dp)) }
                item(key = "current") {
                    SectionCard {
                        current.forEachIndexed { index, job ->
                            if (index > 0) RowDivider(16.dp)
                            CurrentRow(job.title, detail(job)) { onDone(PersonAction.Remove(job)) }
                        }
                        slots.forEachIndexed { index, slot ->
                            if (index > 0 || current.isNotEmpty()) RowDivider(16.dp)
                            CurrentRow(slot.label, slot.timeText) { onDone(PersonAction.RemoveInternal(slot)) }
                        }
                    }
                }
            }
            item(key = "targets-header") {
                SectionHeader(if (current.isEmpty()) "Wohin?" else if (additional) "Zusätzlich einteilen bei" else "Umsetzen nach", Modifier.padding(top = 0.dp))
            }
            item(key = "targets") {
                SectionCard {
                    targets.forEach { job ->
                        TargetRow(job, adds = current.isEmpty() || additional) { onDone(PersonAction.Assign(job, additional && current.isNotEmpty())) }
                        RowDivider(16.dp)
                    }
                    RowItem("Andere Baustelle oder Bereich", icon = Icons.Filled.Business, showChevron = true, modifier = Modifier.testTag("planOtherSite"),
                        onClick = { onDone(PersonAction.OtherSite) })
                }
            }
            if (current.isNotEmpty() && targets.isNotEmpty()) {
                item(key = "additional") {
                    Column {
                        SectionCard { ToggleRow("Bisherigen Einsatz behalten", additional, "planAdditional") { additional = it } }
                        Secondary("Einschalten, wenn die Person an diesem Tag auf mehreren Baustellen arbeitet.", Modifier.padding(start = 4.dp, top = 6.dp))
                    }
                }
            }
        }
        AppliesTo(dayTitle)
    }
}

private fun detail(job: StaffingDay.Job): String = listOfNotNull(job.timeText, job.crewName).joinToString(", ")

@Composable
private fun CurrentRow(title: String, detail: String, onRemove: () -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).padding(start = 16.dp, end = 4.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(title, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
            Secondary(detail)
        }
        TextButton(onClick = onRemove, modifier = Modifier.testTag("planRemove-$title")) { Text("Herausnehmen", color = tones.danger, maxLines = 1) }
    }
}

@Composable
private fun TargetRow(job: StaffingDay.Job, adds: Boolean, onClick: () -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 64.dp).clickable(role = Role.Button, onClickLabel = if (adds) "Hier einteilen" else "Hierher umsetzen", onClick = onClick)
        .padding(horizontal = 16.dp, vertical = 10.dp).testTag("planTarget-${job.title}"), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(job.title, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
            Secondary(detail(job))
            Text(if (job.isUnstaffed) "Noch niemand eingeteilt" else PersonName.list(job.people.map { it.name }), style = MaterialTheme.typography.bodyMedium,
                color = if (job.isUnstaffed) tones.warning else tones.textSecondary)
        }
        Spacer(Modifier.width(12.dp))
        Icon(if (adds) Icons.Filled.Add else Icons.AutoMirrored.Filled.ArrowForward, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(24.dp))
    }
}

/** Baustelle für einen neuen Einsatz suchen: ungeplante zuerst, ohne Verbindung die Bauakten auf diesem Gerät; oben die internen Bereiche. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun PlanSiteSheet(desk: DispatchDesk, dayTitle: String, onDismiss: () -> Unit, onInternal: () -> Unit, onPick: (PlanChoice) -> Unit) {
    val session = LocalSession.current
    var search by remember { mutableStateOf("") }
    var backlog by remember { mutableStateOf<List<BacklogEntry>?>(null) }
    var offline by remember { mutableStateOf(false) }
    var choices by remember { mutableStateOf<List<PlanChoice>?>(null) }
    LaunchedEffect(Unit) {
        backlog = try {
            withContext(Dispatchers.IO) { desk.api.planningBacklog() }
        } catch (e: ApiException) {
            offline = true
            emptyList()
        }
    }
    LaunchedEffect(search, backlog, offline) {
        val loaded = backlog ?: return@LaunchedEffect
        if (choices != null) delay(150)
        choices = if (!offline) PlanChoices.from(loaded, DayPlanCrew(id = ""), search) else {
            val text = search.trim().lowercase()
            withContext(Dispatchers.IO) { session.service.bauakten() }
                .filter { text.isEmpty() || "${it.number ?: ""} ${it.title} ${it.city ?: ""}".lowercase().contains(text) }
                .take(60).map { PlanChoice(it.id, listOfNotNull(it.number, it.title).joinToString(", "), it.addressLine, isFree = false) }
        }
    }
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        SheetHeader("Einsatz anlegen", dayTitle, onDismiss)
        OutlinedTextField(search, { search = it }, Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp).testTag("planSiteSearch"), singleLine = true,
            leadingIcon = { Icon(Icons.Filled.Search, null) }, label = { Text("Baustelle suchen") })
        LazyColumn(Modifier.weight(1f, fill = false).imePadding(), contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = 32.dp), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            if (search.isBlank()) item(key = "internal") {
                SectionCard {
                    RowItem("Interner Bereich", subtitle = "Zum Beispiel Büro, Lager oder Schulung", icon = Icons.Filled.Business, showChevron = true,
                        modifier = Modifier.testTag("planInternalArea"), onClick = onInternal)
                }
            }
            if (offline) item(key = "offline") { Secondary("Ohne Verbindung: Bauakten auf diesem Gerät.", Modifier.padding(start = 4.dp)) }
            item(key = "sites") {
                val list = choices
                SectionCard {
                    when {
                        list == null -> Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically) {
                            CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp)
                            Spacer(Modifier.width(10.dp))
                            Secondary("Baustellen werden geladen")
                        }
                        list.isEmpty() -> Secondary("Keine passende Baustelle.", Modifier.padding(16.dp))
                        else -> list.forEachIndexed { index, choice ->
                            if (index > 0) RowDivider(16.dp)
                            Box(Modifier.testTag("planSite-${choice.title}")) {
                                RowItem(choice.title, subtitle = choice.subtitle, onClick = { onPick(choice) },
                                    trailing = { if (choice.isFree) Pill("Ungeplant", MaterialTheme.colorScheme.primary, tones.infoSoft) })
                            }
                        }
                    }
                }
            }
        }
    }
}

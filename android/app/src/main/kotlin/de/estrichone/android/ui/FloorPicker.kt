package de.estrichone.android.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Check
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.AssistChip
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp
import de.estrichone.core.Floors
import de.estrichone.core.Room

/** Geschosse und Räume einer Bauakte für die Schnellauswahl, dazu die zuletzt gewählte Stelle. */
data class FloorContext(val choices: List<String> = Floors.standard, val rooms: List<Room> = emptyList(), val last: Pair<String, String?>? = null) {
    fun rooms(floor: String?): List<String> = Floors.rooms(rooms, floor)
}

/** Geschosse der Bauakte (Basisdaten und Räume) und die letzte Auswahl; ohne Bauakte die übliche Liste. */
@Composable
fun rememberFloorContext(bauakteId: String?, current: String? = null): FloorContext {
    val session = LocalSession.current
    return remember(bauakteId) {
        if (bauakteId == null) FloorContext() else {
            val rooms = session.service.rooms(bauakteId)
            FloorContext(Floors.choices(session.service.bauakte(bauakteId), rooms, current), rooms, session.floors.last(bauakteId))
        }
    }
}

/**
 * Schnellauswahl des Geschosses: alle Geschosse als FilterChips (zuerst die der Bauakte, dann die üblichen), ein Tipp wählt,
 * ein erneuter Tipp hebt auf. Getippt wird nur im Ausnahmefall über „Weitere …“; ein freier Wert erscheint als eigener Chip.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun FloorChips(choices: List<String>, selected: String?, onSelect: (String?) -> Unit, modifier: Modifier = Modifier) {
    var other by remember { mutableStateOf(false) }
    val shown = selected?.takeIf { it.isNotBlank() && choices.none { c -> Floors.same(c, it) } }?.let { choices + it } ?: choices
    FlowRow(modifier.fillMaxWidth().testTag("floorChips"), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(0.dp)) {
        shown.forEach { floor ->
            val on = Floors.same(selected, floor)
            FilterChip(selected = on, onClick = { onSelect(if (on) null else floor) }, label = { Text(floor) },
                leadingIcon = if (on) { { Icon(Icons.Filled.Check, null, Modifier.size(FilterChipDefaults.IconSize)) } } else null,
                modifier = Modifier.heightIn(min = 48.dp))
        }
        AssistChip(onClick = { other = true }, label = { Text("Weitere …") },
            leadingIcon = { Icon(Icons.Filled.Add, null, Modifier.size(FilterChipDefaults.IconSize)) }, modifier = Modifier.heightIn(min = 48.dp))
    }
    if (other) OtherFloorDialog(onDismiss = { other = false }) { onSelect(it); other = false }
}

/** Seltener Ausweg: ein Geschoss, das in der Liste fehlt. */
@Composable
private fun OtherFloorDialog(onDismiss: () -> Unit, onApply: (String) -> Unit) {
    var text by remember { mutableStateOf("") }
    AlertDialog(onDismissRequest = onDismiss, title = { Text("Weiteres Geschoss") }, text = {
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Text("Nur nötig, wenn das Geschoss in der Liste fehlt.", style = MaterialTheme.typography.bodyMedium)
            OutlinedTextField(text, { text = it.take(50) }, label = { Text("Geschoss") }, placeholder = { Text("z. B. Zwischengeschoss, Haus B") },
                singleLine = true, modifier = Modifier.fillMaxWidth())
        }
    }, confirmButton = {
        TextButton(onClick = { Floors.normalize(text)?.let(onApply) ?: onDismiss() }, enabled = text.isNotBlank()) { Text("Übernehmen") }
    }, dismissButton = { TextButton(onClick = onDismiss) { Text("Abbrechen") } })
}

/** Räume des gewählten Geschosses als FilterChips; ein Tipp wählt, ein erneuter Tipp hebt auf. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun RoomChips(rooms: List<String>, selected: String?, onSelect: (String?) -> Unit) {
    FlowRow(Modifier.fillMaxWidth().testTag("roomChips"), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        rooms.forEach { name ->
            val on = selected.equals(name, ignoreCase = true)
            FilterChip(selected = on, onClick = { onSelect(if (on) null else name) }, label = { Text(name) },
                leadingIcon = if (on) { { Icon(Icons.Filled.Check, null, Modifier.size(FilterChipDefaults.IconSize)) } } else null,
                modifier = Modifier.heightIn(min = 48.dp))
        }
    }
}

/** Geschoss und Raum gemeinsam: erst das Geschoss, darunter die Räume dieses Geschosses (wenn es welche gibt). */
@Composable
fun FloorRoomPicker(context: FloorContext, floor: String?, room: String?, onChange: (floor: String?, room: String?) -> Unit, title: String = "Geschoss") {
    Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Text(title, style = MaterialTheme.typography.titleSmall)
        FloorChips(context.choices, floor, { next ->
            // Anderes Geschoss: ein Raum des vorigen passt nicht mehr.
            onChange(next, room?.takeIf { r -> context.rooms(next).any { it.equals(r, ignoreCase = true) } })
        })
        val rooms = context.rooms(floor)
        if (rooms.isNotEmpty()) {
            Text("Raum", style = MaterialTheme.typography.titleSmall)
            RoomChips(rooms, room) { onChange(floor, it) }
        }
    }
}

/** Formularfeld „Geschosse“ der Basisdaten: mehrere Geschosse mit je einem Tipp, gespeichert wie bisher als „KG, EG, OG“. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun FloorMultiChips(label: String, text: String?, help: String? = null, onChange: (String?) -> Unit) {
    var other by remember { mutableStateOf(false) }
    val chosen = Floors.parse(text)
    Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Text(label, style = MaterialTheme.typography.titleSmall)
        FlowRow(Modifier.fillMaxWidth().testTag("projectFloors"), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Floors.choices(text, emptyList<String?>()).forEach { floor ->
                val on = chosen.any { Floors.same(it, floor) }
                FilterChip(selected = on, onClick = { onChange(Floors.toggle(floor, text)) }, label = { Text(floor) },
                    leadingIcon = if (on) { { Icon(Icons.Filled.Check, null, Modifier.size(FilterChipDefaults.IconSize)) } } else null,
                    modifier = Modifier.heightIn(min = 48.dp))
            }
            AssistChip(onClick = { other = true }, label = { Text("Weitere …") },
                leadingIcon = { Icon(Icons.Filled.Add, null, Modifier.size(FilterChipDefaults.IconSize)) }, modifier = Modifier.heightIn(min = 48.dp))
        }
        help?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary) }
    }
    if (other) OtherFloorDialog(onDismiss = { other = false }) { floor ->
        if (chosen.none { Floors.same(it, floor) }) onChange(Floors.toggle(floor, text))
        other = false
    }
}

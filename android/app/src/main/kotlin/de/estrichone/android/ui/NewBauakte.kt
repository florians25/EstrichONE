package de.estrichone.android.ui

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.AddPhotoAlternate
import androidx.compose.material.icons.outlined.CameraAlt
import androidx.compose.material.icons.outlined.CalendarMonth
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import de.estrichone.android.Session
import de.estrichone.android.support.Images
import de.estrichone.core.FormField
import de.estrichone.core.FormSchema
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneOffset
import kotlinx.serialization.json.JsonNull

/** Werte des Bauvorhabens für die Anlage: nur sichtbare Felder mit Angabe, Texte ohne Leerzeichen am Rand, eigene Felder unter `custom`. */
fun creationProject(schema: FormSchema?, values: Map<String, JsonElement>): Map<String, JsonElement> {
    val project = mutableMapOf<String, JsonElement>()
    val custom = mutableMapOf<String, JsonElement>()
    val cleaned = schema?.clearingHidden(values) ?: values
    for (field in schema?.fields.orEmpty()) {
        if (!field.path.startsWith("project.") || !schema!!.isShown(field, cleaned)) continue
        val raw = schema.valueOf(field, cleaned) as? JsonPrimitive ?: continue
        if (raw is JsonNull) continue
        val value: JsonElement = if (raw.isString) raw.content.trim().ifEmpty { null }?.let(::JsonPrimitive) ?: continue else raw
        if (field.projectKey.startsWith("custom.")) custom[field.projectKey.removePrefix("custom.")] = value else project[field.projectKey] = value
    }
    if (custom.isNotEmpty()) project["custom"] = JsonObject(custom)
    return project
}

/** Datum (ISO, yyyy-MM-dd) mit Kalender zur Auswahl; „Entfernen“ leert es. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun DateField(label: String, value: String?, help: String? = null, onChange: (String?) -> Unit) {
    var picking by remember { mutableStateOf(false) }
    val day = value?.let { runCatching { LocalDate.parse(it.take(10)) }.getOrNull() }
    Box {
        OutlinedTextField(day?.format(java.time.format.DateTimeFormatter.ofPattern("dd.MM.yyyy")) ?: "", {}, label = label.takeIf { it.isNotEmpty() }?.let { { Text(it) } }, readOnly = true,
            placeholder = { Text("Termin wählen") }, supportingText = help?.let { { Text(it) } }, modifier = Modifier.fillMaxWidth(),
            trailingIcon = { Icon(Icons.Outlined.CalendarMonth, "Datum wählen") })
        Box(Modifier.matchParentSize().clickable { picking = true })
    }
    if (picking) {
        val state = rememberDatePickerState(initialSelectedDateMillis = (day ?: LocalDate.now()).atStartOfDay().toInstant(ZoneOffset.UTC).toEpochMilli())
        DatePickerDialog(onDismissRequest = { picking = false }, confirmButton = {
            TextButton(onClick = {
                state.selectedDateMillis?.let { onChange(Instant.ofEpochMilli(it).atZone(ZoneOffset.UTC).toLocalDate().toString()) }
                picking = false
            }) { Text("Übernehmen") }
        }, dismissButton = {
            Row {
                if (day != null) TextButton(onClick = { onChange(null); picking = false }) { Text("Entfernen") }
                TextButton(onClick = { picking = false }) { Text("Abbrechen") }
            }
        }) { DatePicker(state) }
    }
}

/** Fotos zu einem Feld der Basisdaten einer bestehenden Bauakte: Vorschau (Tippen öffnet) und Hinzufügen. */
@Composable
fun FieldPhotosRow(session: Session, bauakteId: String, field: FormField, ids: List<String>, editable: Boolean, onCamera: (() -> Unit)? = null, onChanged: () -> Unit) {
    val nav = LocalNav.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val files = remember(bauakteId, ids) { session.service.photos(bauakteId).filter { it.id in ids }.sortedBy { ids.indexOf(it.id) } }
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(FormSchema.MAX_FIELD_PHOTOS)) { uris ->
        if (uris.isEmpty()) return@rememberLauncherForActivityResult
        scope.launch {
            val photos = withContext(Dispatchers.IO) {
                uris.mapNotNull { uri -> runCatching { context.contentResolver.openInputStream(uri)?.use { it.readBytes() } }.getOrNull()?.let(Images::preparePhoto) }
            }
            withContext(Dispatchers.IO) { session.service.addFieldPhotos(bauakteId, field, photos) }
            onChanged()
        }
    }
    Column(verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.testTag("fieldPhotos")) {
        Text("Fotos zum ${field.label}", style = MaterialTheme.typography.titleSmall)
        if (files.isEmpty()) Secondary("Noch keine Fotos.")
        else Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            files.forEach { file -> Thumbnail(file, session, 88.dp) { nav.push(Route.Photo(file.id)) } }
        }
        // Kamera und Mediathek als zwei gleich große Knöpfe, wie auf dem iPhone.
        if (editable) Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            if (onCamera != null) OutlinedButton(onClick = onCamera, modifier = Modifier.weight(1f).heightIn(min = 52.dp).testTag("basicsCamera-${field.key}")) {
                Icon(Icons.Outlined.CameraAlt, null)
                Spacer(Modifier.width(8.dp))
                Text("Kamera", maxLines = 1)
            }
            OutlinedButton(onClick = { picker.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
                enabled = ids.size < FormSchema.MAX_FIELD_PHOTOS, modifier = Modifier.weight(1f).heightIn(min = 52.dp)) {
                Icon(Icons.Outlined.AddPhotoAlternate, null)
                Spacer(Modifier.width(8.dp))
                Text(if (onCamera != null) "Mediathek" else "Fotos hinzufügen", maxLines = 1)
            }
        }
    }
}

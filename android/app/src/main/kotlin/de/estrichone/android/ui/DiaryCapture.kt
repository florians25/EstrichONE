package de.estrichone.android.ui

import android.graphics.Bitmap
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import kotlinx.coroutines.launch
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.ExpandLess
import androidx.compose.material.icons.filled.ExpandMore
import androidx.compose.material.icons.filled.Remove
import androidx.compose.material.icons.outlined.MeetingRoom
import androidx.compose.material3.AssistChip
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.unit.dp
import androidx.compose.foundation.text.KeyboardOptions
import de.estrichone.core.Dates
import de.estrichone.core.DiaryDelivery
import de.estrichone.core.DiaryForm
import de.estrichone.core.DiaryJournal
import de.estrichone.core.DiaryPrecipitation
import de.estrichone.core.DiarySection
import de.estrichone.core.DiaryStaff
import de.estrichone.core.DiaryWeather
import de.estrichone.core.DiaryWind
import de.estrichone.core.DiaryWork
import de.estrichone.core.Drafts
import de.estrichone.core.EstrichOneApi
import de.estrichone.core.formatNumber
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.doubleOrNull
import java.io.ByteArrayOutputStream
import java.time.LocalDate

/**
 * Bautagebuch für heute (wie NewDiaryEntryView auf iOS): Abschnitte, Reihenfolge und eigene Baustellenwerte aus dem Formular
 * „Bautagebuch“ der Stammdaten. Personal, Stunden, Geräte und Uhrzeiten kommen aus der Einsatzplanung des Tages, Leistungen
 * aus den Räumen der Bauakte; alles bleibt änderbar. Entwurf bei jeder Eingabe gesichert, offline gespeichert und abgeglichen.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun DiarySheet(bauakteId: String, prefill: Map<String, String> = emptyMap(), onDismiss: () -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val day = remember { LocalDate.now(Dates.zone) }
    val bauakte = remember { session.service.bauakte(bauakteId) }
    val project = bauakte?.project
    fun projectText(key: String) = (project?.get(key) as? JsonPrimitive)?.takeIf { it.isString }?.content
    val form = remember { session.service.diaryForm(projectText("objectType")) }
    val lists = remember { session.service.valueLists() }
    val screedType = remember { lists.label("screedType", projectText("screedType")) }
    val rooms = remember { session.service.rooms(bauakteId) }
    val plan = remember { DiaryJournal.prefill(session.cachedPlan()?.assignments.orEmpty(), day.toString(), bauakteId) }

    var generation by remember { mutableIntStateOf(0) }
    val draft = rememberDraft(Drafts.DIARY, bauakteId, generation)
    fun initial(key: String) = draft?.get(key) ?: prefill[key].takeIf { generation == 0 } ?: ""
    var weather by remember(generation) { mutableStateOf(DiaryWeather.entries.firstOrNull { it.raw == draft?.get("weather") }) }
    var temperature by remember(generation) { mutableStateOf(initial("temperature")) }
    var start by remember(generation) { mutableStateOf(initial("start").ifEmpty { if (draft == null) plan.startTime?.take(5) ?: "" else "" }) }
    var end by remember(generation) { mutableStateOf(initial("end").ifEmpty { if (draft == null) plan.endTime?.take(5) ?: "" else "" }) }
    var crew by remember(generation) { mutableStateOf(draft?.get("crew") ?: plan.crew ?: "") }
    var text by remember(generation) { mutableStateOf(initial("text")) }
    var media by remember(generation) { mutableStateOf(initial("media").split(',').filter { it.isNotBlank() }) }
    var journal by remember(generation) {
        mutableStateOf(draft?.get("journal")?.let { raw ->
            runCatching { DiaryJournal.from(EstrichOneApi.json.parseToJsonElement(raw) as JsonObject) }.getOrNull()
        } ?: DiaryJournal(staff = plan.staff, equipment = plan.equipment))
    }
    var signature by remember(generation) { mutableStateOf<Bitmap?>(null) }
    var signer by remember(generation) { mutableStateOf(session.user.displayName) }
    // Vorbelegung aus der Planung allein ist kein Entwurf.
    val entered = text.isNotBlank() || temperature.isNotBlank() || weather != null || media.isNotEmpty() || journal.hasEnteredContent ||
        journal.temperatureNoon != null || journal.precipitation != null || journal.wind != null
    DraftAutosave(Drafts.DIARY, bauakteId, if (!entered) emptyMap() else mapOf(
        "weather" to (weather?.raw ?: ""), "temperature" to temperature, "start" to start, "end" to end, "crew" to crew, "text" to text,
        "media" to media.joinToString(","), "journal" to journal.toJson().toString()))
    val todaysPhotos = remember { session.service.photos(bauakteId).filter { it.time?.atZone(Dates.zone)?.toLocalDate() == day && it.isPhoto } }
    var attachPhotos by remember { mutableStateOf(true) }
    val missing = form.missingRequired(text, weather, journal, signature != null)
    val canSave = (text.isNotBlank() || journal.hasContent) && missing.isEmpty()

    FormSheet("Bautagebuch: ${Dates.relativeDay(day)}", bauakteId, onDismiss, canSave = canSave, onSave = {
        val attached = media.mapNotNull { session.service.file(it) }
        val workers = journal.cleaned().staff.size.takeIf { it > 0 }
        session.service.addDiary(bauakteId, day, text.trim(), weather, temperature.toIntOrNull(), workers,
            start.takeIf { it.length == 5 }?.let { "$it:00" }, end.takeIf { it.length == 5 }?.let { "$it:00" }, crew.trim().ifEmpty { null },
            photoFileIds = ((if (attachPhotos) todaysPhotos.map { it.id } else emptyList()) + attached.filter { it.isPhoto }.map { it.id }).distinct(),
            videoFileIds = attached.filter { it.isVideo }.map { it.id }, journal = journal,
            signaturePng = signature?.let { bitmap -> ByteArrayOutputStream().also { bitmap.compress(Bitmap.CompressFormat.PNG, 100, it) }.toByteArray() },
            signerName = signer.trim().ifEmpty { null })
        session.drafts.clear(Drafts.DIARY, bauakteId)
        model.message("Bautagebuch gespeichert.")
    }) {
        if (draft != null) DraftNotice { session.drafts.clear(Drafts.DIARY, bauakteId); generation++ }
        if (plan.staff.isNotEmpty() && draft == null) {
            Secondary("Personal, Stunden und Geräte aus der Einsatzplanung übernommen. Bitte prüfen.")
        }
        form.groups.forEach { group ->
            Text(group.label, style = SectionTitle, modifier = Modifier.padding(top = 8.dp))
            group.items.forEach { item ->
                Column(verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth().testTag("diaryItem-${item.key}")) {
                    when (item.section) {
                        DiarySection.Weather -> WeatherSection(item, weather, { weather = it }, temperature, { temperature = it }, journal) { journal = it }
                        DiarySection.Worktime -> {
                            ItemTitle(item)
                            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                                TimeField(start, { start = it }, "Beginn", Modifier.weight(1f))
                                TimeField(end, { end = it }, "Ende", Modifier.weight(1f))
                            }
                            OutlinedTextField(crew, { crew = it }, label = { Text("Kolonne") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                        }
                        DiarySection.Staff -> StaffSection(item, journal, DiaryJournal.workHours(start, end)) { journal = it }
                        DiarySection.Equipment -> EquipmentSection(item, journal, plan.equipment) { journal = it }
                        DiarySection.Work -> WorkSection(item, journal, rooms, screedType) { journal = it }
                        DiarySection.Deliveries -> DeliveriesSection(item, journal) { journal = it }
                        DiarySection.Text -> DictationField(text, { text = it }, requiredLabel(item, "Was wurde gemacht?"), minLines = 4)
                        DiarySection.Hindrances -> {
                            ItemTitle(item)
                            DictationField(journal.hindrances ?: "", { journal = journal.copy(hindrances = it) }, "Behinderungen (Ursache, Dauer, Folgen)", minLines = 2)
                            DictationField(journal.concerns ?: "", { journal = journal.copy(concerns = it) }, "Bedenken", minLines = 2)
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Column(Modifier.weight(1f)) {
                                    Text("Behinderungsanzeige gestellt")
                                    Secondary("Schriftliche Anzeige an den Auftraggeber nach § 6 VOB/B")
                                }
                                Switch(journal.hindranceNotice, { journal = journal.copy(hindranceNotice = it) }, Modifier.testTag("diaryHindranceNotice"))
                            }
                        }
                        DiarySection.Incidents -> DictationField(journal.incidents ?: "", { journal = journal.copy(incidents = it) }, requiredLabel(item, item.label), minLines = 2)
                        DiarySection.Instructions -> DictationField(journal.instructions ?: "", { journal = journal.copy(instructions = it) }, requiredLabel(item, item.label), minLines = 2)
                        DiarySection.Visitors -> OutlinedTextField(journal.visitors ?: "", { journal = journal.copy(visitors = it) }, label = { Text(requiredLabel(item, item.label)) },
                            placeholder = { Text("Name, Firma, Uhrzeit") }, modifier = Modifier.fillMaxWidth(),
                            keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences))
                        DiarySection.Media -> {
                            DiaryMediaSection(bauakteId, media) { media = it.distinct() }
                            if (todaysPhotos.any { it.id !in media }) {
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    Column(Modifier.weight(1f)) {
                                        Text("Fotos von heute anhängen")
                                        Secondary("${todaysPhotos.size} Foto${if (todaysPhotos.size == 1) "" else "s"} dieser Baustelle")
                                    }
                                    Switch(attachPhotos, { attachPhotos = it })
                                }
                            }
                        }
                        DiarySection.Signature -> {
                            OutlinedTextField(signer, { signer = it }, label = { Text("Name Bauleiter") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                            SignaturePad(requiredLabel(item, item.label), 140.dp) { signature = it }
                        }
                        null -> CustomValue(item, journal.values[item.key], lists, bauakteId) { value ->
                            journal = journal.copy(values = if (value == null) journal.values - item.key else journal.values + (item.key to value))
                        }
                    }
                }
            }
        }
        if (missing.isNotEmpty()) Secondary("Noch offen: ${missing.joinToString(", ")}", Modifier.testTag("diaryMissing"))
    }
}

private fun requiredLabel(item: DiaryForm.Item, label: String) = if (item.required) "$label *" else label

@Composable
private fun ItemTitle(item: DiaryForm.Item, trailing: String? = null) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text(requiredLabel(item, item.label), style = MaterialTheme.typography.titleSmall, modifier = Modifier.weight(1f))
        trailing?.let { Secondary(it) }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun WeatherSection(item: DiaryForm.Item, weather: DiaryWeather?, onWeather: (DiaryWeather?) -> Unit, temperature: String, onTemperature: (String) -> Unit,
                           journal: DiaryJournal, onJournal: (DiaryJournal) -> Unit) {
    // Wetter hat geringe Priorität: eingeklappt mit Kurzfassung, aufgeklappt nur bei vorhandenen Angaben oder auf Antippen.
    var expanded by rememberSaveable { mutableStateOf(weather != null || temperature.isNotBlank() || journal.temperatureNoon != null || journal.precipitation != null || journal.wind != null) }
    val summary = listOfNotNull(weather?.label, temperature.takeIf { it.isNotBlank() }?.let { "morgens $it °C" }, journal.temperatureNoon?.let { "mittags $it °C" },
        journal.precipitation?.let { "Niederschlag ${it.label}" }, journal.wind?.let { if (it == DiaryWind.Calm) it.label else "Wind ${it.label}" })
        .joinToString(", ").ifEmpty { "Keine Angabe" }
    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().clickable { expanded = !expanded }.testTag("diaryWeatherToggle")) {
        Column(Modifier.weight(1f)) {
            Text(requiredLabel(item, item.label), style = MaterialTheme.typography.titleSmall)
            Secondary(summary)
        }
        Icon(if (expanded) Icons.Filled.ExpandLess else Icons.Filled.ExpandMore, if (expanded) "Wetter einklappen" else "Wetter aufklappen")
    }
    if (!expanded) return
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        DiaryWeather.entries.forEach { w ->
            FilterChip(selected = weather == w, onClick = { onWeather(if (weather == w) null else w) }, label = { Text(w.label) },
                leadingIcon = { Icon(weatherIcon(w), null) }, modifier = Modifier.testTag("diaryWeather-${w.raw}"))
        }
    }
    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        NumberField(temperature, { onTemperature(it.take(3)) }, "Morgens", "°C", Modifier.weight(1f))
        NumberField(journal.temperatureNoon?.toString() ?: "", { onJournal(journal.copy(temperatureNoon = it.take(3).toIntOrNull())) }, "Mittags", "°C", Modifier.weight(1f))
    }
    Secondary("Niederschlag")
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        DiaryPrecipitation.entries.forEach { p ->
            FilterChip(selected = journal.precipitation == p, onClick = { onJournal(journal.copy(precipitation = if (journal.precipitation == p) null else p)) },
                label = { Text(p.label) })
        }
    }
    Secondary("Wind")
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        DiaryWind.entries.forEach { w ->
            FilterChip(selected = journal.wind == w, onClick = { onJournal(journal.copy(wind = if (journal.wind == w) null else w)) }, label = { Text(w.label) })
        }
    }
}

private fun hoursText(hours: Double?) = hours?.let { formatNumber(it) } ?: ""

@Composable
private fun StaffSection(item: DiaryForm.Item, journal: DiaryJournal, defaultHours: Double?, onJournal: (DiaryJournal) -> Unit) {
    val total = journal.cleaned().staff
    ItemTitle(item, if (total.isEmpty()) null else "${total.size} ${if (total.size == 1) "Person" else "Personen"}, ${formatNumber(journal.totalHours)} Std.")
    journal.staff.forEachIndexed { index, person ->
        fun update(change: DiaryStaff) = onJournal(journal.copy(staff = journal.staff.toMutableList().also { it[index] = change }))
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
            OutlinedTextField(person.name, { update(person.copy(name = it)) }, label = { Text("Name") }, singleLine = true, modifier = Modifier.weight(1f),
                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words))
            NumberField(hoursText(person.hours), { update(person.copy(hours = it.toDecimal())) }, "Std.", null, Modifier.weight(0.45f), decimal = true)
            IconButton(onClick = { onJournal(journal.copy(staff = journal.staff.filterIndexed { i, _ -> i != index })) }) { Icon(Icons.Filled.Remove, "Person entfernen") }
        }
    }
    OutlinedButton(onClick = { onJournal(journal.copy(staff = journal.staff + DiaryStaff("", defaultHours))) },
        modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).testTag("diaryAddStaff")) {
        Icon(Icons.Filled.Add, null)
        Text("Person", Modifier.padding(start = 6.dp))
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun EquipmentSection(item: DiaryForm.Item, journal: DiaryJournal, planned: List<String>, onJournal: (DiaryJournal) -> Unit) {
    var adding by remember { mutableStateOf("") }
    ItemTitle(item)
    val suggestions = (planned + listOf("Estrichpumpe", "Mischer", "Silo", "Transporter", "Lkw", "Glättmaschine", "Bautrockner")).distinct()
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        (suggestions + journal.equipment.filter { it !in suggestions }).forEach { name ->
            val on = name in journal.equipment
            FilterChip(selected = on, onClick = { onJournal(journal.copy(equipment = if (on) journal.equipment - name else journal.equipment + name)) }, label = { Text(name) })
        }
    }
    Row(verticalAlignment = Alignment.CenterVertically) {
        OutlinedTextField(adding, { adding = it }, label = { Text("Weiteres Gerät oder Fahrzeug") }, singleLine = true, modifier = Modifier.weight(1f))
        IconButton(onClick = {
            adding.trim().takeIf { it.isNotEmpty() }?.let { onJournal(journal.copy(equipment = (journal.equipment + it).distinct())) }
            adding = ""
        }, enabled = adding.isNotBlank()) { Icon(Icons.Filled.Add, "Hinzufügen") }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun WorkSection(item: DiaryForm.Item, journal: DiaryJournal, rooms: List<de.estrichone.core.Room>, screedType: String?, onJournal: (DiaryJournal) -> Unit) {
    val cleaned = journal.cleaned().work
    ItemTitle(item, if (cleaned.isEmpty() || journal.totalArea == 0.0) null else "${formatNumber(journal.totalArea)} m²")
    val open = rooms.filter { room -> journal.work.none { it.roomId == room.id } }
    if (open.isNotEmpty()) {
        Secondary("Räume der Bauakte antippen")
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            open.forEach { room ->
                AssistChip(onClick = { onJournal(journal.copy(work = journal.work + DiaryWork.of(room, screedType))) },
                    label = { Text(listOfNotNull(room.name, room.area?.let { "${formatNumber(it)} m²" }).joinToString(", ")) },
                    leadingIcon = { Icon(Icons.Outlined.MeetingRoom, null, Modifier.size(18.dp)) })
            }
        }
    }
    journal.work.forEachIndexed { index, work ->
        fun update(change: DiaryWork) = onJournal(journal.copy(work = journal.work.toMutableList().also { it[index] = change }))
        if (index > 0) HorizontalDivider(color = tones.separator)
        Row(verticalAlignment = Alignment.CenterVertically) {
            OutlinedTextField(work.room, { update(work.copy(room = it)) }, label = { Text("Raum oder Fläche") }, singleLine = true, modifier = Modifier.weight(1f))
            IconButton(onClick = { onJournal(journal.copy(work = journal.work.filterIndexed { i, _ -> i != index })) }) { Icon(Icons.Filled.Close, "Leistung entfernen") }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            NumberField(work.areaSquareMeters?.let { formatNumber(it) } ?: "", { update(work.copy(areaSquareMeters = it.toDecimal())) }, "Fläche", "m²", Modifier.weight(1f), decimal = true)
            NumberField(work.thicknessMm?.toString() ?: "", { update(work.copy(thicknessMm = it.take(3).toIntOrNull())) }, "Dicke", "mm", Modifier.weight(1f))
        }
        OutlinedTextField(work.screedType ?: "", { update(work.copy(screedType = it)) }, label = { Text("Estrichart") }, singleLine = true, modifier = Modifier.fillMaxWidth())
    }
    TextButton(onClick = { onJournal(journal.copy(work = journal.work + DiaryWork("", screedType = screedType))) }, modifier = Modifier.heightIn(min = 48.dp)) {
        Icon(Icons.Filled.Add, null)
        Text("Freie Fläche", Modifier.padding(start = 6.dp))
    }
}

@Composable
private fun DeliveriesSection(item: DiaryForm.Item, journal: DiaryJournal, onJournal: (DiaryJournal) -> Unit) {
    // Materialeingang hat geringe Priorität: eingeklappt mit Kurzfassung, aufgeklappt nur bei vorhandenen Lieferungen oder auf Antippen.
    var expanded by rememberSaveable { mutableStateOf(journal.deliveries.isNotEmpty()) }
    val named = journal.deliveries.map { it.material.trim() }.filter { it.isNotEmpty() }
    val summary = if (named.isEmpty()) "Keine Angabe" else "${if (named.size == 1) "1 Lieferung" else "${named.size} Lieferungen"}: ${named.joinToString(", ")}"
    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth().clickable { expanded = !expanded }.testTag("diaryDeliveriesToggle")) {
        Column(Modifier.weight(1f)) {
            Text(requiredLabel(item, item.label), style = MaterialTheme.typography.titleSmall)
            Secondary(summary)
        }
        Icon(if (expanded) Icons.Filled.ExpandLess else Icons.Filled.ExpandMore, if (expanded) "Materialeingang einklappen" else "Materialeingang aufklappen")
    }
    if (!expanded) return
    journal.deliveries.forEachIndexed { index, delivery ->
        fun update(change: DiaryDelivery) = onJournal(journal.copy(deliveries = journal.deliveries.toMutableList().also { it[index] = change }))
        if (index > 0) HorizontalDivider(color = tones.separator)
        Row(verticalAlignment = Alignment.CenterVertically) {
            OutlinedTextField(delivery.material, { update(delivery.copy(material = it)) }, label = { Text("Material") }, singleLine = true, modifier = Modifier.weight(1f))
            IconButton(onClick = { onJournal(journal.copy(deliveries = journal.deliveries.filterIndexed { i, _ -> i != index })) }) { Icon(Icons.Filled.Close, "Lieferung entfernen") }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            NumberField(delivery.quantity?.let { formatNumber(it) } ?: "", { update(delivery.copy(quantity = it.toDecimal())) }, "Menge", null, Modifier.weight(1f), decimal = true)
            OutlinedTextField(delivery.unit ?: "", { update(delivery.copy(unit = it)) }, label = { Text("Einheit") }, placeholder = { Text("t, m³, Sack") },
                singleLine = true, modifier = Modifier.weight(1f))
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedTextField(delivery.supplier ?: "", { update(delivery.copy(supplier = it)) }, label = { Text("Lieferant") }, singleLine = true, modifier = Modifier.weight(1f))
            OutlinedTextField(delivery.deliveryNote ?: "", { update(delivery.copy(deliveryNote = it)) }, label = { Text("Lieferschein") }, singleLine = true, modifier = Modifier.weight(1f))
        }
    }
    TextButton(onClick = { onJournal(journal.copy(deliveries = journal.deliveries + DiaryDelivery(""))) }, modifier = Modifier.heightIn(min = 48.dp)) {
        Icon(Icons.Filled.Add, null)
        Text("Lieferung", Modifier.padding(start = 6.dp))
    }
}

/** Eigenes Feld aus den Stammdaten: Zahl mit Einheit (Plus und Minus), Ja/Nein, Auswahl als Kacheln, Text, Datum, Uhrzeit, Foto. */
@Composable
private fun CustomValue(item: DiaryForm.Item, value: JsonElement?, lists: de.estrichone.core.ValueLists, bauakteId: String, onChange: (JsonElement?) -> Unit) {
    val primitive = value as? JsonPrimitive
    val text = primitive?.takeIf { it.isString }?.content
    ItemTitle(item)
    when (item.type) {
        "number", "integer" -> {
            val number = primitive?.takeIf { !it.isString }?.doubleOrNull
            val step = if (item.type == "integer") 1.0 else 0.5
            fun set(n: Double?) = onChange(n?.let { if (item.type == "integer") JsonPrimitive(it.toLong()) else JsonPrimitive(it) })
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                OutlinedButton(onClick = { set((number ?: 0.0) - step) }, modifier = Modifier.heightIn(min = 52.dp)) { Icon(Icons.Filled.Remove, "Weniger") }
                NumberField(number?.let { formatNumber(it) } ?: "", { set(it.toDecimal()) }, "Wert", item.unit, Modifier.weight(1f).testTag("diaryValue-${item.key}"),
                    decimal = item.type == "number")
                OutlinedButton(onClick = { set((number ?: 0.0) + step) }, modifier = Modifier.heightIn(min = 52.dp)) { Icon(Icons.Filled.Add, "Mehr") }
            }
        }
        "boolean" -> {
            val flag = primitive?.takeIf { !it.isString }?.booleanOrNull
            val options = listOf<Pair<Boolean?, String>>(true to "Ja", false to "Nein", null to "Keine Angabe")
            SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().testTag("diaryValue-${item.key}")) {
                options.forEachIndexed { index, (option, label) ->
                    SegmentedButton(selected = flag == option, onClick = { onChange(option?.let { JsonPrimitive(it) }) },
                        shape = SegmentedButtonDefaults.itemShape(index, options.size), modifier = Modifier.heightIn(min = 52.dp)) { Text(label, maxLines = 1) }
                }
            }
        }
        "select" -> ChoiceTiles(lists.items(item.list ?: "").map { it.key to it.label }, text) { key -> onChange(if (key == text) null else JsonPrimitive(key)) }
        "date" -> DateField("Datum", text) { onChange(it?.let { day -> JsonPrimitive(day) }) }
        "time" -> TimeField(text ?: "", { onChange(if (it.isEmpty()) null else JsonPrimitive(it)) }, "Uhrzeit")
        "textarea" -> DictationField(text ?: "", { onChange(if (it.isBlank()) null else JsonPrimitive(it.take(2000))) }, item.label, minLines = 3)
        "photo" -> {
            val ids = (value as? JsonArray)?.mapNotNull { (it as? JsonPrimitive)?.contentOrNull }.orEmpty()
            DiaryMediaSection(bauakteId, ids) { list -> onChange(if (list.isEmpty()) null else JsonArray(list.distinct().map { JsonPrimitive(it) })) }
        }
        else -> OutlinedTextField(text ?: "", { onChange(if (it.isEmpty()) null else JsonPrimitive(it)) }, placeholder = item.help?.let { { Text(it) } },
            singleLine = true, modifier = Modifier.fillMaxWidth().testTag("diaryValue-${item.key}"),
            keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences))
    }
    item.help?.takeIf { item.type != "text" }?.let { Secondary(it) }
}

/** Kurzfassung eines Eintrags für die Liste: Personal und Stunden, Fläche, Baustellenwerte (bewusst ohne Wetter, geringe Priorität). */
fun diaryFacts(entry: de.estrichone.core.DiaryEntry, form: DiaryForm): List<String> {
    val j = entry.journal
    val staff = if (j.staff.isNotEmpty()) "${j.staff.size} ${if (j.staff.size == 1) "Person" else "Personen"}${if (j.totalHours > 0) ", ${formatNumber(j.totalHours)} Std." else ""}"
    else entry.workers?.let { "$it Personen" }
    val time = listOfNotNull(Dates.clock(entry.startTime), Dates.clock(entry.endTime)).joinToString(" bis ").ifEmpty { null }
    val area = j.totalArea.takeIf { it > 0 }?.let { "${formatNumber(it)} m²" }
    val values = form.fields.mapNotNull { item -> DiaryForm.display(item, j.values[item.key])?.let { "${item.label}: $it" } }
    return listOfNotNull(staff, time, entry.crew, area) + values
}

/** Elemente des Berichts wie beim Server (`parts`), im Web und auf iOS; Materialeingang und Wetter mit geringer Priorität zuletzt. */
private val reportParts = listOf(
    "worktime" to "Arbeitszeit und Kolonne", "staff" to "Personal vor Ort", "equipment" to "Geräte und Fahrzeuge",
    "work" to "Ausgeführte Leistungen", "values" to "Baustellenwerte", "text" to "Tagesbericht",
    "hindrances" to "Behinderungen und Bedenken", "incidents" to "Besondere Vorkommnisse", "instructions" to "Anordnungen des Auftraggebers",
    "visitors" to "Besucher", "photos" to "Fotos", "signature" to "Unterschrift", "summary" to "Übersicht mit Summen",
    "deliveries" to "Materialeingang (kompakt)", "weather" to "Wetter (kompakt in einer Zeile)",
)

/**
 * Bautagebuch-Bericht oder Behinderungsprotokoll als PDF vom Server (wie DiaryReportView auf iOS): ein Tag, ein Zeitraum oder
 * die ganze Bauakte, Elemente wählbar. Das PDF öffnet sich zum Ansehen und Drucken oder geht direkt ans Teilen; auf Wunsch
 * legt der Server es zusätzlich in der Bauakte ab (Ordner Bautagebuch).
 */
@OptIn(ExperimentalLayoutApi::class, androidx.compose.material3.ExperimentalMaterial3Api::class)
@Composable
fun DiaryReportSheet(bauakteId: String, onDismiss: () -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val context = androidx.compose.ui.platform.LocalContext.current
    val scope = androidx.compose.runtime.rememberCoroutineScope()
    val bauakte = remember { session.service.bauakte(bauakteId) }
    val today = remember { LocalDate.now(Dates.zone).toString() }
    var hindrances by remember { mutableStateOf(false) }
    var range by remember { mutableIntStateOf(0) }
    var from by remember { mutableStateOf<String?>(today) }
    var to by remember { mutableStateOf<String?>(today) }
    var selected by remember { mutableStateOf(reportParts.map { it.first }.toSet()) }
    var pagePerDay by remember { mutableStateOf(false) }
    var store by remember { mutableStateOf(false) }
    var busy by remember { mutableStateOf(false) }
    val sheet = androidx.compose.material3.rememberModalBottomSheetState(skipPartiallyExpanded = true)

    fun create(share: Boolean) = scope.launch {
        busy = true
        val query = buildMap<String, String?> {
            put("kind", if (hindrances) "behinderungen" else "tagebuch")
            if (range != 2) { put("from", from); put("to", if (range == 0) from else to) }
            if (!hindrances && selected.size < reportParts.size) put("parts", reportParts.map { it.first }.filter { it in selected }.joinToString(","))
            if (!hindrances && pagePerDay) put("pagePerDay", "true")
            if (store) put("store", "true")
        }
        val pdf = runCatching { kotlinx.coroutines.withContext(kotlinx.coroutines.Dispatchers.IO) { session.api.bytes("bauakten/$bauakteId/diary/report.pdf", query) } }.getOrNull()
        busy = false
        val name = "${if (hindrances) "Behinderungsprotokoll" else "Bautagebuch"} ${bauakte?.numberText ?: ""}.pdf".replace(" .pdf", ".pdf")
        when {
            pdf == null -> model.error("Der Bericht ist nur mit Verbindung zum Server verfügbar. Bitte später erneut versuchen.")
            share -> if (!de.estrichone.android.support.Links.share(context, pdf, name, "application/pdf")) model.error("Keine App zum Teilen gefunden.")
            else -> if (!de.estrichone.android.support.Links.open(context, pdf, name, "application/pdf")) model.error("Keine App zum Anzeigen von PDF gefunden.")
        }
        if (pdf != null && store) model.message("Bericht in der Bauakte abgelegt (Ordner Bautagebuch).")
    }

    androidx.compose.material3.ModalBottomSheet(onDismissRequest = onDismiss, sheetState = sheet) {
        Column(Modifier.padding(horizontal = 20.dp).padding(bottom = 24.dp).verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text("Bautagebuch drucken", style = MaterialTheme.typography.titleLarge)
            val kinds = listOf("Bautagebuch", "Behinderungsprotokoll")
            SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().testTag("diaryReportKind")) {
                kinds.forEachIndexed { index, label ->
                    SegmentedButton(selected = (index == 1) == hindrances, onClick = { hindrances = index == 1 },
                        shape = SegmentedButtonDefaults.itemShape(index, kinds.size), modifier = Modifier.heightIn(min = 48.dp)) { Text(label, maxLines = 1) }
                }
            }
            Secondary(if (hindrances) "Alle Tage mit Behinderungen oder Bedenken als Tabelle, mit Hinweis auf § 6 VOB/B und Feldern für die Unterschriften."
                else "Wie das Bautagebuch der Bauakte, mit Briefkopf. Mehrere Tage mit Übersicht und Summen.")
            val ranges = listOf("Ein Tag", "Zeitraum", "Ganze Bauakte")
            SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth()) {
                ranges.forEachIndexed { index, label ->
                    SegmentedButton(selected = range == index, onClick = { range = index },
                        shape = SegmentedButtonDefaults.itemShape(index, ranges.size), modifier = Modifier.heightIn(min = 48.dp)) { Text(label, maxLines = 1) }
                }
            }
            if (range != 2) Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Column(Modifier.weight(1f)) { DateField(if (range == 0) "Tag" else "Von", from) { from = it } }
                if (range == 1) Column(Modifier.weight(1f)) { DateField("Bis", to) { to = it } }
            }
            if (!hindrances) {
                Text("Elemente", style = MaterialTheme.typography.titleSmall)
                val all = reportParts.map { it.first }.toSet()
                val presets = listOf("Alles" to all, "Nur Personal und Leistungen" to setOf("worktime", "staff", "work", "summary"), "Ohne Fotos" to all - "photos")
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    presets.forEach { (label, parts) -> FilterChip(selected = selected == parts, onClick = { selected = parts }, label = { Text(label) }) }
                }
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    reportParts.forEach { (key, label) ->
                        val on = key in selected
                        FilterChip(selected = on, onClick = { selected = if (on) selected - key else selected + key }, label = { Text(label) },
                            modifier = Modifier.testTag("diaryReportPart-$key"))
                    }
                }
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text("Jeden Tag auf neuer Seite", Modifier.weight(1f))
                    Switch(pagePerDay, { pagePerDay = it })
                }
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("In der Bauakte ablegen")
                    Secondary("Unter Protokolle, Ordner Bautagebuch")
                }
                Switch(store, { store = it })
            }
            val ready = !busy && (hindrances || selected.isNotEmpty()) && (range == 2 || from != null)
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                OutlinedButton(onClick = { create(share = true) }, enabled = ready, modifier = Modifier.weight(1f).heightIn(min = 52.dp)) { Text("Teilen") }
                androidx.compose.material3.Button(onClick = { create(share = false) }, enabled = ready,
                    modifier = Modifier.weight(1f).heightIn(min = 52.dp).testTag("diaryReportCreate")) { Text(if (busy) "Wird erstellt" else "Ansehen und drucken") }
            }
        }
    }
}

package de.estrichone.android.ui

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
import androidx.compose.material.icons.filled.Remove
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.unit.dp
import androidx.compose.foundation.text.KeyboardOptions
import de.estrichone.core.DailyReport
import de.estrichone.core.Dates
import de.estrichone.core.DiaryForm
import de.estrichone.core.DiaryJournal
import de.estrichone.core.DiaryStaff
import de.estrichone.core.DiaryWeather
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
import java.time.LocalDate

/**
 * Tagesbericht für heute (wie NewDiaryEntryView auf iOS und der Dialog im Web), in unter einer Minute auf einer Seite: „Was wurde
 * gemacht?“ (Pflicht) mit Fotos und Videos (Kamera, Galerie, Video mit Ton), „Was ist noch zu tun?“ für den nächsten Tag oder Einsatz,
 * „Sonstige Anmerkungen“ und darunter höchstens drei Kurzfragen aus den Stammdaten (Formular „Bautagebuch“). Welche Felder erscheinen,
 * ihre Beschriftungen und die Textbausteine legt Stammdaten › Tagesbericht fest; Personal mit Stunden, Behinderungen und Wetter sind
 * dort zuschaltbar. Entwurf bei jeder Eingabe gesichert, offline gespeichert und abgeglichen.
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
    val questions = remember(form) { form.questions }
    val report = form.dailyReport
    val lists = remember { session.service.valueLists() }

    var generation by remember { mutableIntStateOf(0) }
    val draft = rememberDraft(Drafts.DIARY, bauakteId, generation)
    fun initial(key: String) = draft?.get(key) ?: prefill[key].takeIf { generation == 0 } ?: ""
    var text by remember(generation) { mutableStateOf(initial("text")) }
    var openTasks by remember(generation) { mutableStateOf(initial("openTasks")) }
    var remarks by remember(generation) { mutableStateOf(initial("remarks")) }
    var media by remember(generation) { mutableStateOf(initial("media").split(',').filter { it.isNotBlank() }) }
    val saved = remember(generation) {
        draft?.get("journal")?.let { raw -> runCatching { DiaryJournal.from(EstrichOneApi.json.parseToJsonElement(raw) as JsonObject) }.getOrNull() }
    }
    var values by remember(generation) { mutableStateOf(saved?.values ?: emptyMap()) }
    var hindrances by remember(generation) { mutableStateOf(saved?.hindrances ?: "") }
    // Personal als Name und Stunden (Text, damit das Komma beim Tippen erhalten bleibt).
    var staff by remember(generation) { mutableStateOf<List<Pair<String, String>>>(saved?.staff?.map { it.name to (it.hours?.let { h -> formatNumber(h) } ?: "") } ?: emptyList()) }
    var weather by remember(generation) { mutableStateOf(DiaryWeather.entries.firstOrNull { it.raw == draft?.get("weather") }) }
    fun journal(v: Map<String, JsonElement>) = DiaryJournal(
        values = v,
        openTasks = openTasks.takeIf { report.visible(DailyReport.Key.OpenTasks) },
        remarks = remarks.takeIf { report.visible(DailyReport.Key.Remarks) },
        hindrances = hindrances.takeIf { report.visible(DailyReport.Key.Hindrances) },
        staff = if (report.visible(DailyReport.Key.Staff)) staff.map { (name, hours) -> DiaryStaff(name, hours.toDecimal()) } else emptyList(),
    )
    val entered = text.isNotBlank() || openTasks.isNotBlank() || remarks.isNotBlank() || media.isNotEmpty() || values.isNotEmpty() ||
        hindrances.isNotBlank() || staff.any { it.first.isNotBlank() } || weather != null
    DraftAutosave(Drafts.DIARY, bauakteId, if (!entered) emptyMap() else mapOf(
        "text" to text, "openTasks" to openTasks, "remarks" to remarks, "media" to media.joinToString(","), "weather" to (weather?.raw ?: ""),
        "journal" to journal(values).toJson().toString()))
    val todaysPhotos = remember { session.service.photos(bauakteId).filter { it.time?.atZone(Dates.zone)?.toLocalDate() == day && it.isPhoto } }
    var attachPhotos by remember { mutableStateOf(true) }
    // Nachfragen gelten nur bei „Ja“ auf ihre Frage.
    val answers = values.filterKeys { key -> questions.none { q -> q.followUps.any { it.key == key } && (values[q.item.key] as? JsonPrimitive)?.booleanOrNull != true } }
    val visibleMedia = if (report.visible(DailyReport.Key.Media)) media else emptyList()
    val missing = report.missingRequired(text, visibleMedia.size, journal(values), weather) +
        questions.flatMap { q -> listOf(q.item) + if ((values[q.item.key] as? JsonPrimitive)?.booleanOrNull == true) q.followUps else emptyList() }
            .filter { it.required && answers[it.key] == null }.map { it.label }

    FormSheet("Tagesbericht: ${Dates.relativeDay(day)}", bauakteId, onDismiss, canSave = missing.isEmpty(), onSave = {
        val attached = visibleMedia.mapNotNull { session.service.file(it) }
        session.service.addDiary(bauakteId, day, text.trim(), weather.takeIf { report.visible(DailyReport.Key.Weather) }, null, null,
            photoFileIds = ((if (attachPhotos) todaysPhotos.map { it.id } else emptyList()) + attached.filter { it.isPhoto }.map { it.id }).distinct(),
            videoFileIds = attached.filter { it.isVideo }.map { it.id },
            journal = journal(answers))
        session.drafts.clear(Drafts.DIARY, bauakteId)
        model.message("Tagesbericht gespeichert.")
    }) {
        if (draft != null) DraftNotice { session.drafts.clear(Drafts.DIARY, bauakteId); generation++ }
        Column(verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth().testTag("diaryItem-text")) {
            DictationField(text, { text = it }, report.header(DailyReport.Key.Text), minLines = 4, placeholder = report.field(DailyReport.Key.Text).placeholder,
                modifier = Modifier.testTag("diaryText"))
            if (report.phrases.isNotEmpty()) FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.testTag("diaryPhrases")) {
                report.phrases.forEach { phrase ->
                    FilterChip(selected = false, onClick = { text = text.trim().let { if (it.isEmpty()) phrase else "$it\n$phrase" } },
                        label = { Text(phrase) }, leadingIcon = { Icon(Icons.Filled.Add, null, Modifier.size(18.dp)) }, modifier = Modifier.heightIn(min = 48.dp))
                }
            }
            if (report.visible(DailyReport.Key.Media)) {
                Text(report.header(DailyReport.Key.Media), style = MaterialTheme.typography.titleSmall)
                DiaryMediaSection(bauakteId, media) { media = it.distinct() }
            }
            if (report.visible(DailyReport.Key.Media) && todaysPhotos.any { it.id !in media }) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f)) {
                        Text("Fotos von heute anhängen")
                        Secondary("${todaysPhotos.size} Foto${if (todaysPhotos.size == 1) "" else "s"} dieser Baustelle")
                    }
                    Switch(attachPhotos, { attachPhotos = it })
                }
            }
        }
        if (report.visible(DailyReport.Key.OpenTasks)) DictationField(openTasks, { openTasks = it }, report.header(DailyReport.Key.OpenTasks), minLines = 3,
            placeholder = report.field(DailyReport.Key.OpenTasks).placeholder, modifier = Modifier.testTag("diaryOpenTasks"))
        if (report.visible(DailyReport.Key.Remarks)) DictationField(remarks, { remarks = it }, report.header(DailyReport.Key.Remarks), minLines = 2,
            placeholder = report.field(DailyReport.Key.Remarks).placeholder, modifier = Modifier.testTag("diaryRemarks"))
        if (report.visible(DailyReport.Key.Staff)) {
            Text(report.header(DailyReport.Key.Staff), style = SectionTitle, modifier = Modifier.padding(top = 4.dp))
            staff.forEachIndexed { index, (name, hours) ->
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedTextField(name, { v -> staff = staff.toMutableList().also { it[index] = v to hours } }, label = { Text("Name") }, singleLine = true,
                        modifier = Modifier.weight(1f).testTag("diaryStaffName-$index"))
                    NumberField(hours, { v -> staff = staff.toMutableList().also { it[index] = name to v } }, "Stunden", modifier = Modifier.weight(0.5f), decimal = true)
                    OutlinedButton(onClick = { staff = staff.filterIndexed { i, _ -> i != index } }, modifier = Modifier.heightIn(min = 52.dp)) {
                        Icon(Icons.Filled.Remove, "Person entfernen")
                    }
                }
            }
            OutlinedButton(onClick = { staff = staff + ("" to "") }, modifier = Modifier.heightIn(min = 48.dp).testTag("diaryAddStaff")) {
                Icon(Icons.Filled.Add, null)
                Text("Person hinzufügen", Modifier.padding(start = 8.dp))
            }
            // Vorlage: Personal mit Stunden wie im letzten Bericht vor diesem Tag.
            val previous = remember { de.estrichone.core.DiaryDetail.previous(session.service.diary(bauakteId), day) }
            if (previous != null && previous.journal.staff.isNotEmpty()) {
                OutlinedButton(onClick = {
                    val current = DiaryJournal(staff = staff.filter { it.first.isNotBlank() }.map { (name, hours) -> DiaryStaff(name, hours.toDecimal()) })
                    staff = de.estrichone.core.DiaryDetail.template(previous, current).staff.map { it.name to (it.hours?.let { h -> formatNumber(h) } ?: "") }
                }, modifier = Modifier.heightIn(min = 48.dp).testTag("diaryTemplate")) {
                    Text("Wie im letzten Bericht (${previous.day?.let { Dates.relativeDay(it) } ?: ""})")
                }
            }
        }
        if (report.visible(DailyReport.Key.Hindrances)) DictationField(hindrances, { hindrances = it }, report.header(DailyReport.Key.Hindrances), minLines = 2,
            placeholder = report.field(DailyReport.Key.Hindrances).placeholder, modifier = Modifier.testTag("diaryHindrances"))
        if (report.visible(DailyReport.Key.Weather)) {
            Text(report.header(DailyReport.Key.Weather), style = SectionTitle, modifier = Modifier.padding(top = 4.dp))
            ChoiceTiles(DiaryWeather.entries.map { it.raw to it.label }, weather?.raw) { raw ->
                weather = if (raw == weather?.raw) null else DiaryWeather.entries.firstOrNull { it.raw == raw }
            }
        }
        if (questions.isNotEmpty()) {
            Text("Kurzfragen", style = SectionTitle, modifier = Modifier.padding(top = 4.dp))
            questions.forEach { q ->
                Column(verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth().testTag("diaryQuestion-${q.item.key}")) {
                    CustomValue(q.item, values[q.item.key], lists, bauakteId, quick = true) { value ->
                        values = if (value == null) values - q.item.key else values + (q.item.key to value)
                    }
                    if ((values[q.item.key] as? JsonPrimitive)?.booleanOrNull == true) {
                        q.followUps.forEach { f ->
                            CustomValue(f, values[f.key], lists, bauakteId, quick = true) { value ->
                                values = if (value == null) values - f.key else values + (f.key to value)
                            }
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

/** Eigenes Feld aus den Stammdaten: Zahl mit Einheit (Plus und Minus), Ja/Nein, Auswahl als Kacheln, Text, Datum, Uhrzeit, Foto. */
@Composable
private fun CustomValue(item: DiaryForm.Item, value: JsonElement?, lists: de.estrichone.core.ValueLists, bauakteId: String, quick: Boolean = false,
                        onChange: (JsonElement?) -> Unit) {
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
            // Kurzfrage: nur Ja und Nein, große Schaltflächen; erneutes Antippen hebt die Antwort auf.
            val options = if (quick) listOf<Pair<Boolean?, String>>(true to "Ja", false to "Nein") else listOf<Pair<Boolean?, String>>(true to "Ja", false to "Nein", null to "Keine Angabe")
            SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().testTag("diaryValue-${item.key}")) {
                options.forEachIndexed { index, (option, label) ->
                    SegmentedButton(selected = flag == option, onClick = { onChange(if (quick && flag == option) null else option?.let { JsonPrimitive(it) }) },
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
    "text" to "Was wurde gemacht, noch zu tun, Anmerkungen", "values" to "Kurzfragen und Baustellenwerte", "photos" to "Fotos und Videos",
    "worktime" to "Arbeitszeit und Kolonne", "staff" to "Personal vor Ort",
    "equipment" to "Geräte und Fahrzeuge", "work" to "Ausgeführte Leistungen",
    "hindrances" to "Behinderungen und Bedenken", "incidents" to "Besondere Vorkommnisse",
    "instructions" to "Anordnungen des Auftraggebers", "visitors" to "Besucher",
    "signature" to "Unterschrift Bauleiter", "summary" to "Übersicht mit Summen",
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
                val presets = listOf("Alles" to all, "Nur Texte und Kurzfragen" to setOf("text", "values", "summary"), "Nur Personal und Leistungen" to setOf("worktime", "staff", "work", "summary"), "Ohne Fotos" to all - "photos")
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

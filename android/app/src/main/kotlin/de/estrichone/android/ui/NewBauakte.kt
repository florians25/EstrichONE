package de.estrichone.android.ui

import android.graphics.BitmapFactory
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.PersonAdd
import androidx.compose.material.icons.outlined.AddPhotoAlternate
import androidx.compose.material.icons.outlined.CalendarMonth
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import de.estrichone.android.Session
import de.estrichone.android.support.Images
import de.estrichone.core.BauakteTemplate
import de.estrichone.core.FormField
import de.estrichone.core.FormSchema
import de.estrichone.core.FreeText
import de.estrichone.core.NewCustomer
import de.estrichone.core.ValueLists
import de.estrichone.core.display
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneOffset

/** Schritte der Anlage (wie iOS): Kunde, Baustelle, Objekt und Estrich, Baustellenbedingungen, Termine, Abschluss mit Freitexten. */
enum class NewBauakteStep(val title: String, val question: String, val hint: String) {
    Customer("Kunde", "Für wen bauen wir?", "Vorhandenen Kunden suchen oder neu erfassen, auch ohne Verbindung."),
    Site("Baustelle", "Wo ist die Baustelle?", "Bezeichnung, Art und Adresse."),
    Project("Objekt", "Was wird gebaut?", "Objekt, Fläche, Geschosse und Estrich. Alles optional und später ergänzbar."),
    Conditions("Bedingungen", "Wie sieht es vor Ort aus?", "Zugang, Mischplatz mit Fotos, Anlieferung, Wasser und Strom, Restsand."),
    Schedule("Termine", "Wann wünscht der Kunde?", "Wunschtermin und Priorität. Die Ausführung ergibt sich aus der Einsatzplanung."),
    Details("Abschluss", "Alles richtig?", "Hinweise und Beschreibung ergänzen, dann anlegen. Übertragen wird beim nächsten Abgleich."),
}

/** Für Bildschirmfotos: Assistent in diesem Schritt mit Beispielangaben öffnen. */
object NewBauaktePreset {
    var step: NewBauakteStep? = null
}

/**
 * Neue Bauakte als geführter Ablauf im Vollbild (offline möglich). Nicht wegwischbar: Die Zurück-Geste führt einen Schritt zurück
 * und fragt im ersten Schritt nach, wenn schon etwas erfasst ist; „Abbrechen“ (X oben) fragt ebenso nach.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun NewBauakteSheet(onDismiss: () -> Unit, inDialog: Boolean = true, onCreated: (String) -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val context = LocalContext.current
    val preset = remember { NewBauaktePreset.step }
    var step by remember { mutableStateOf(preset ?: NewBauakteStep.Customer) }
    var template by remember { mutableStateOf(BauakteTemplate.Standard) }
    var title by remember { mutableStateOf(if (preset != null) "EFH Brunner, Neubau" else "") }
    var street by remember { mutableStateOf(if (preset != null) "Birkenweg 14" else "") }
    var postalCode by remember { mutableStateOf(if (preset != null) "84036" else "") }
    var city by remember { mutableStateOf(if (preset != null) "Landshut" else "") }
    var customerSearch by remember { mutableStateOf("") }
    val contacts = remember { session.service.activeContacts() }
    var customerId by remember { mutableStateOf(if (preset != null) contacts.firstOrNull()?.id else null) }
    var newCustomer by remember { mutableStateOf(false) }
    var customerName by remember { mutableStateOf("") }
    var company by remember { mutableStateOf(false) }
    var phone by remember { mutableStateOf("") }
    var siteNotes by remember { mutableStateOf(if (preset == NewBauakteStep.Details) "Pumpe am Straßenrand aufstellen, Nachbarn vorher informieren." else "") }
    var description by remember { mutableStateOf("") }
    var error by remember { mutableStateOf<String?>(null) }
    var confirmCancel by remember { mutableStateOf(false) }
    val schema = remember { session.service.schema("bauakte") }
    val lists = remember { session.service.valueLists() }
    val parts = remember(schema) { schema?.creationParts() }
    // Werte des Bauvorhabens nach Feldschlüssel: Texte (auch Zahlen, Auswahl, Datum) und Ja/Nein (null = keine Angabe).
    val texts = remember { mutableStateMapOf<String, String>().apply { if (preset != null) putAll(NewBauakteDemo.texts(preset)) } }
    val flags = remember { mutableStateMapOf<String, Boolean?>().apply { if (preset != null) putAll(NewBauakteDemo.flags(preset)) } }
    // Fotos zu Feldern (Mischplatz), nach dem Anlegen gespeichert.
    val photoDrafts = remember { mutableStateMapOf<String, List<ByteArray>>() }
    var pickingFor by remember { mutableStateOf<String?>(null) }
    val scope = rememberCoroutineScope()
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(FormSchema.MAX_FIELD_PHOTOS)) { uris ->
        val key = pickingFor ?: return@rememberLauncherForActivityResult
        pickingFor = null
        scope.launch {
            val added = withContext(Dispatchers.IO) {
                uris.mapNotNull { uri -> runCatching { context.contentResolver.openInputStream(uri)?.use { it.readBytes() } }.getOrNull()?.let(Images::preparePhoto) }
            }
            photoDrafts[key] = ((photoDrafts[key] ?: emptyList()) + added).take(FormSchema.MAX_FIELD_PHOTOS)
        }
    }
    val modules by session.modules.collectAsState()
    var lexwareSync by remember(modules) { mutableStateOf(modules.lexwareSyncDefault) }
    val lexwareState = remember { LexwareCheckState() }
    var imported by remember { mutableStateOf<Pair<String, String>?>(null) }

    fun shown(field: FormField): Boolean = field.showIf?.let { owner -> schema?.fields?.any { it.key == owner } != true || flags[owner] == true } ?: true
    fun project(): Map<String, JsonElement> = buildProject(schema, texts, flags, ::shown)
    fun hasInput(): Boolean = title.isNotBlank() || customerId != null || newCustomer || street.isNotBlank() || city.isNotBlank() ||
        texts.values.any { it.isNotBlank() } || flags.values.any { it != null } || siteNotes.isNotBlank() || description.isNotBlank() ||
        photoDrafts.values.any { it.isNotEmpty() }
    /** Pflichtangaben bis einschließlich [upTo]: Kunde und Bezeichnung (weitere Pflichtfelder prüft der Server). */
    fun problem(upTo: NewBauakteStep): String? {
        if (customerId == null && !(newCustomer && customerName.isNotBlank())) return "Bitte einen Kunden wählen oder neu anlegen."
        if (upTo >= NewBauakteStep.Site && title.isBlank()) return "Bitte das Bauvorhaben angeben."
        return null
    }

    fun create() {
        try {
            val id = session.service.createBauakte(title, street, postalCode, city, template, customerId,
                if (newCustomer && customerName.isNotBlank()) NewCustomer(customerName, company, street, postalCode, city, phone,
                    lexwareSync = if (modules.lexwareOn) lexwareSync else null) else null,
                description = description, project = project(), siteNotes = siteNotes)
            for ((key, photos) in photoDrafts) {
                val field = schema?.fields?.firstOrNull { it.key == key } ?: continue
                if (photos.isNotEmpty()) session.service.addFieldPhotos(id, field, photos)
            }
            model.message("Bauakte angelegt. Sie wird beim nächsten Abgleich übertragen.")
            onCreated(id)
        } catch (e: IllegalArgumentException) {
            error = e.message
        }
    }
    fun submit(uncheckedConfirmed: Boolean = false) {
        problem(NewBauakteStep.Details)?.let { error = it; return }
        if (!(newCustomer && customerName.isNotBlank())) {
            create()
            return
        }
        scope.launch {
            if (lexwareState.confirm(session, customerName, company, street, postalCode, city, phone, uncheckedConfirmed)) create()
            else if (lexwareState.hits.isNotEmpty()) {
                error = "Dieser Kunde ist bereits in Lexware Office vorhanden. Bitte übernehmen Sie ihn oder wählen Sie „Trotzdem neu anlegen“."
            }
        }
    }
    fun next() {
        problem(step)?.let { error = it; return }
        error = null
        NewBauakteStep.entries.getOrNull(step.ordinal + 1)?.let { step = it }
    }
    fun back() {
        error = null
        if (step.ordinal > 0) step = NewBauakteStep.entries[step.ordinal - 1]
        else if (hasInput()) confirmCancel = true
        else onDismiss()
    }
    fun cancel() {
        if (hasInput()) confirmCancel = true else onDismiss()
    }

    val body: @Composable () -> Unit = {
        // Zurück-Geste (auch vorhersagend): einen Schritt zurück bzw. im ersten Schritt mit Rückfrage schließen.
        BackHandler(enabled = true) { back() }
        Surface(Modifier.fillMaxSize(), color = tones.canvas) {
            Scaffold(
                containerColor = tones.canvas,
                topBar = {
                    TopAppBar(
                        title = { Text("Neue Bauakte") },
                        navigationIcon = { IconButton(onClick = { cancel() }, modifier = Modifier.testTag("newBauakteCancel")) { Icon(Icons.Filled.Close, "Abbrechen") } },
                        colors = TopAppBarDefaults.topAppBarColors(containerColor = tones.canvas),
                    )
                },
                bottomBar = {
                    Row(Modifier.fillMaxWidth().navigationBarsPadding().imePadding().padding(horizontal = 20.dp, vertical = 12.dp),
                        horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        if (step.ordinal > 0) OutlinedButton(onClick = { back() }, modifier = Modifier.weight(1f)) { Text("Zurück") }
                        if (step != NewBauakteStep.Details) {
                            Button(onClick = { next() }, modifier = Modifier.weight(1f).testTag("wizardNext")) { Text("Weiter") }
                        } else {
                            Button(onClick = { submit() }, enabled = !lexwareState.running, modifier = Modifier.weight(1f).testTag("createBauakte")) { Text("Anlegen") }
                        }
                    }
                },
            ) { padding ->
                Column(Modifier.padding(padding).fillMaxSize().verticalScroll(rememberScrollState()).imePadding().padding(horizontal = 20.dp)
                    .padding(bottom = 24.dp).readable(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                    Text("Schritt ${step.ordinal + 1} von ${NewBauakteStep.entries.size}: ${step.title}", style = MaterialTheme.typography.labelLarge,
                        color = MaterialTheme.colorScheme.primary)
                    LinearProgressIndicator(progress = { (step.ordinal + 1f) / NewBauakteStep.entries.size }, modifier = Modifier.fillMaxWidth())
                    Text(step.question, style = MaterialTheme.typography.headlineSmall)
                    Secondary(step.hint)
                    error?.let { MessageBanner(de.estrichone.core.Feedback.error(it), onClose = { error = null }) }
                    when (step) {
                        NewBauakteStep.Customer -> {
                            if (!newCustomer) {
                                val chosen = contacts.firstOrNull { it.id == customerId }
                                val fromLexware = imported?.takeIf { it.first == customerId }
                                if (chosen == null && fromLexware != null) {
                                    SectionCard {
                                        RowItem(fromLexware.second, icon = Icons.Filled.PersonAdd, subtitle = "Aus Lexware Office übernommen", trailing = {
                                            IconButton(onClick = { customerId = null; imported = null }) { Icon(Icons.Filled.Close, "Kunde entfernen") }
                                        })
                                    }
                                } else if (chosen != null) {
                                    SectionCard {
                                        RowItem(chosen.name, icon = Icons.Filled.PersonAdd, subtitle = chosen.subtitle, trailing = {
                                            IconButton(onClick = { customerId = null }) { Icon(Icons.Filled.Close, "Kunde entfernen") }
                                        })
                                    }
                                } else {
                                    SearchField(customerSearch, { customerSearch = it }, "Kunde suchen")
                                    if (customerSearch.isNotBlank()) {
                                        SectionCard {
                                            contacts.filter { it.matches(customerSearch) }.take(5).forEachIndexed { i, c ->
                                                if (i > 0) RowDivider(16.dp)
                                                RowItem(c.name, subtitle = c.subtitle, onClick = { customerId = c.id; customerSearch = "" })
                                            }
                                        }
                                    }
                                    Text("+ Neuen Kunden anlegen", color = MaterialTheme.colorScheme.primary, style = MaterialTheme.typography.labelLarge,
                                        modifier = Modifier.clip(RoundedCornerShape(8.dp)).clickable { newCustomer = true; customerName = customerSearch }.padding(6.dp))
                                }
                            } else {
                                OutlinedTextField(customerName, { customerName = it }, label = { Text("Name des Kunden") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                                OutlinedTextField("wird automatisch vergeben", {}, label = { Text("Kundennummer") }, readOnly = true, enabled = false, singleLine = true,
                                    modifier = Modifier.fillMaxWidth())
                                val similar = remember(customerName) { duplicates(contacts, customerName, city) }
                                if (similar.isNotEmpty()) {
                                    Banner("Ähnliche Kunden vorhanden. Bitte prüfen.", Icons.Filled.PersonAdd, tones.warning, tones.warningSoft)
                                    SectionCard {
                                        similar.forEachIndexed { i, c ->
                                            if (i > 0) RowDivider(16.dp)
                                            RowItem(c.name, subtitle = c.subtitle, value = "Übernehmen", onClick = { customerId = c.id; newCustomer = false })
                                        }
                                    }
                                }
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    Text("Firma", modifier = Modifier.weight(1f))
                                    Switch(company, { company = it })
                                }
                                LexwareCustomerCheck(session, lexwareState, customerName, company, street, postalCode, city, phone,
                                    onImported = { id, name -> imported = id to name; customerId = id; newCustomer = false; error = null },
                                    onUnchecked = { submit(uncheckedConfirmed = true) })
                                if (modules.lexwareOn) {
                                    Row(verticalAlignment = Alignment.CenterVertically) {
                                        Column(Modifier.weight(1f)) {
                                            Text("Mit Lexware Office abgleichen")
                                            Secondary("Aus: Der Kunde bleibt nur in EstrichONE.")
                                        }
                                        Switch(lexwareSync, { lexwareSync = it })
                                    }
                                }
                                OutlinedTextField(phone, { phone = it }, label = { Text("Telefon (optional)") }, singleLine = true, modifier = Modifier.fillMaxWidth(),
                                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Phone))
                                Text("Vorhandenen Kunden wählen", color = MaterialTheme.colorScheme.primary, style = MaterialTheme.typography.labelLarge,
                                    modifier = Modifier.clip(RoundedCornerShape(8.dp)).clickable { newCustomer = false }.padding(6.dp))
                            }
                        }
                        NewBauakteStep.Site -> {
                            OutlinedTextField(title, { title = it }, label = { Text("Bauvorhaben") }, placeholder = { Text("z. B. EFH Müller, Neubau") }, singleLine = true,
                                modifier = Modifier.fillMaxWidth().testTag("newTitle"), keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences))
                            SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth()) {
                                BauakteTemplate.entries.forEachIndexed { index, t ->
                                    SegmentedButton(selected = template == t, onClick = { template = t }, shape = SegmentedButtonDefaults.itemShape(index, BauakteTemplate.entries.size)) {
                                        Text(t.title, maxLines = 1)
                                    }
                                }
                            }
                            OutlinedTextField(street, { street = it }, label = { Text("Straße und Hausnummer") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                                OutlinedTextField(postalCode, { postalCode = it.filter(Char::isDigit).take(5) }, label = { Text("PLZ") }, singleLine = true,
                                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number), modifier = Modifier.weight(0.35f))
                                OutlinedTextField(city, { city = it }, label = { Text("Ort") }, singleLine = true, modifier = Modifier.weight(0.65f))
                            }
                            Secondary("Die Nummer vergibt der Server beim nächsten Abgleich. Ohne Verbindung wird die Bauakte auf dem Gerät gespeichert.")
                        }
                        NewBauakteStep.Project -> parts?.objectGroups?.forEach { group ->
                            Text(group.label, style = SectionTitle, modifier = Modifier.padding(top = 8.dp))
                            group.fields.filter(::shown).forEach { field -> ProjectFieldInput(field, lists, texts, flags, triState = false) }
                        } ?: Secondary("Ohne Formular der Stammdaten lassen sich die Basisdaten nach dem Anlegen erfassen.")
                        NewBauakteStep.Conditions -> {
                            parts?.conditions?.filter(::shown)?.forEach { field ->
                                ProjectFieldInput(field, lists, texts, flags, triState = true)
                                if (field.photoKey != null) {
                                    FieldPhotoDrafts(field.label, photoDrafts[field.key].orEmpty(),
                                        onAdd = { pickingFor = field.key; picker.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
                                        onRemove = { index -> photoDrafts[field.key] = photoDrafts[field.key].orEmpty().filterIndexed { i, _ -> i != index } })
                                }
                            }
                        }
                        NewBauakteStep.Schedule -> parts?.schedule?.forEach { field -> ProjectFieldInput(field, lists, texts, flags, triState = false) }
                        NewBauakteStep.Details -> {
                            DictationField(siteNotes, { siteNotes = it.take(FreeText.SITE_NOTES_MAX) }, FreeText.SITE_NOTES_LABEL, minLines = 3)
                            Secondary(FreeText.SITE_NOTES_HELP)
                            DictationField(description, { description = it.take(FreeText.REMARKS_MAX) }, "Beschreibung", minLines = 3)
                            parts?.texts?.forEach { field -> ProjectFieldInput(field, lists, texts, flags, triState = false) }
                            Text("Übersicht", style = SectionTitle, modifier = Modifier.padding(top = 8.dp))
                            SectionCard {
                                val customer = contacts.firstOrNull { it.id == customerId }?.name ?: imported?.second ?: customerName.takeIf { newCustomer }?.let { "$it (neu)" }
                                val values = project()
                                val rows = listOfNotNull("Bauvorhaben" to title.ifBlank { "nicht angegeben" }, "Kunde" to (customer ?: "nicht gewählt"),
                                    "Baustelle" to listOf(street, listOf(postalCode, city).filter { it.isNotBlank() }.joinToString(" ")).filter { it.isNotBlank() }
                                        .joinToString(", ").ifBlank { "noch ohne Adresse" }) +
                                    schema?.fields.orEmpty().filter { it.type != "textarea" && shown(it) }.mapNotNull { f ->
                                        f.display(schema?.valueOf(f, values), lists)?.let { f.label to it }
                                    } + listOfNotNull(photoDrafts.values.sumOf { it.size }.takeIf { it > 0 }?.let { "Fotos" to if (it == 1) "1 Foto" else "$it Fotos" })
                                rows.forEachIndexed { i, (label, value) ->
                                    if (i > 0) RowDivider(16.dp)
                                    Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 10.dp)) {
                                        Text(label, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.weight(1f))
                                        Text(value, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1.4f))
                                    }
                                }
                            }
                        }
                    }
                    Spacer(Modifier.height(24.dp))
                }
            }
        }
        if (confirmCancel) {
            AlertDialog(onDismissRequest = { confirmCancel = false },
                title = { Text("Anlage abbrechen?") }, text = { Text("Die bisherigen Angaben gehen verloren.") },
                confirmButton = { TextButton(onClick = { confirmCancel = false; onDismiss() }) { Text("Verwerfen") } },
                dismissButton = { TextButton(onClick = { confirmCancel = false }) { Text("Weiter bearbeiten") } })
        }
    }
    // Vollbild-Dialog: nicht durch Tippen daneben oder Wischen zu schließen.
    if (inDialog) {
        Dialog(onDismissRequest = { cancel() },
            properties = DialogProperties(usePlatformDefaultWidth = false, dismissOnBackPress = false, dismissOnClickOutside = false, decorFitsSystemWindows = false)) {
            body()
        }
    } else {
        body()
    }
}

/** Werte des Bauvorhabens aus den Eingaben (nur sichtbare Felder; eigene Felder unter `custom`). */
fun buildProject(schema: FormSchema?, texts: Map<String, String>, flags: Map<String, Boolean?>, shown: (FormField) -> Boolean): Map<String, JsonElement> {
    val project = mutableMapOf<String, JsonElement>()
    val custom = mutableMapOf<String, JsonElement>()
    for (field in schema?.fields.orEmpty()) {
        if (!field.path.startsWith("project.") || !shown(field)) continue
        val raw = texts[field.key]?.trim()
        val value: JsonElement = when (field.type) {
            "boolean" -> flags[field.key]?.let(::JsonPrimitive)
            "number" -> raw?.toDecimal()?.let(::JsonPrimitive)
            "integer" -> raw?.toIntOrNull()?.let(::JsonPrimitive)
            else -> raw?.ifEmpty { null }?.let(::JsonPrimitive)
        } ?: continue
        if (field.projectKey.startsWith("custom.")) custom[field.projectKey.removePrefix("custom.")] = value else project[field.projectKey] = value
    }
    if (custom.isNotEmpty()) project["custom"] = JsonObject(custom)
    return project
}

/** Eingabe eines Feldes der Basisdaten bei der Anlage. Ja/Nein mit [triState] als „Keine Angabe, Ja, Nein“. */
@Composable
fun ProjectFieldInput(field: FormField, lists: ValueLists, texts: MutableMap<String, String>, flags: MutableMap<String, Boolean?>, triState: Boolean) {
    val text = texts[field.key] ?: ""
    when (field.type) {
        "boolean" -> if (triState) {
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Text(field.label, style = MaterialTheme.typography.bodyLarge)
                val options = listOf<Pair<Boolean?, String>>(null to "Keine Angabe", true to "Ja", false to "Nein")
                SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().testTag("field-${field.key}")) {
                    options.forEachIndexed { index, (value, label) ->
                        SegmentedButton(selected = flags[field.key] == value, onClick = { flags[field.key] = value },
                            shape = SegmentedButtonDefaults.itemShape(index, options.size)) { Text(label, maxLines = 1) }
                    }
                }
            }
        } else Row(verticalAlignment = Alignment.CenterVertically) {
            Text(field.label, modifier = Modifier.weight(1f))
            Switch(flags[field.key] == true, { flags[field.key] = it })
        }
        "select" -> SelectField(field.label, text.ifEmpty { null }, listOf("" to "Keine Angabe") + lists.items(field.list ?: "").map { it.key to it.label }) { texts[field.key] = it }
        "date" -> DateField(field.label, text.ifEmpty { null }, field.help) { texts[field.key] = it ?: "" }
        "textarea" -> DictationField(text, { texts[field.key] = it.take(2000) }, field.label, minLines = 3)
        else -> if (field.type == "text" && field.key == "floors") FloorMultiChips(field.label, text.ifEmpty { null }) { texts[field.key] = it ?: "" }
        else OutlinedTextField(text, { texts[field.key] = it }, label = { Text(field.label) }, supportingText = field.help?.let { { Text(it) } },
            suffix = field.unit?.let { { Text(it) } }, singleLine = true, modifier = Modifier.fillMaxWidth().testTag("field-${field.key}"),
            keyboardOptions = KeyboardOptions(keyboardType = if (field.type == "number" || field.type == "integer") KeyboardType.Decimal else KeyboardType.Text,
                capitalization = KeyboardCapitalization.Sentences))
    }
}

/** Datum (ISO, yyyy-MM-dd) mit Kalender zur Auswahl; „Entfernen“ leert es. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun DateField(label: String, value: String?, help: String? = null, onChange: (String?) -> Unit) {
    var picking by remember { mutableStateOf(false) }
    val day = value?.let { runCatching { LocalDate.parse(it.take(10)) }.getOrNull() }
    Box {
        OutlinedTextField(day?.format(java.time.format.DateTimeFormatter.ofPattern("dd.MM.yyyy")) ?: "", {}, label = { Text(label) }, readOnly = true,
            supportingText = help?.let { { Text(it) } }, modifier = Modifier.fillMaxWidth(),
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

/** Vorgemerkte Fotos zu einem Feld (Mischplatz) mit Vorschau und Entfernen. */
@Composable
fun FieldPhotoDrafts(label: String, photos: List<ByteArray>, onAdd: () -> Unit, onRemove: (Int) -> Unit) {
    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
        if (photos.isNotEmpty()) {
            Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                photos.forEachIndexed { index, bytes ->
                    val bitmap = remember(bytes) {
                        BitmapFactory.decodeByteArray(bytes, 0, bytes.size, BitmapFactory.Options().apply { inSampleSize = 4 })?.asImageBitmap()
                    }
                    Box {
                        if (bitmap != null) Image(bitmap, "Foto ${index + 1}", contentScale = ContentScale.Crop,
                            modifier = Modifier.size(width = 96.dp, height = 72.dp).clip(RoundedCornerShape(8.dp)))
                        IconButton(onClick = { onRemove(index) }, modifier = Modifier.align(Alignment.TopEnd).size(32.dp)) {
                            Icon(Icons.Filled.Close, "Foto ${index + 1} entfernen", tint = androidx.compose.ui.graphics.Color.White)
                        }
                    }
                }
            }
            Secondary(if (photos.size == 1) "1 Foto wird mit der Bauakte gespeichert." else "${photos.size} Fotos werden mit der Bauakte gespeichert.")
        }
        OutlinedButton(onClick = onAdd, enabled = photos.size < FormSchema.MAX_FIELD_PHOTOS, modifier = Modifier.testTag("fieldPhotosAdd")) {
            Icon(Icons.Outlined.AddPhotoAlternate, null)
            Spacer(Modifier.width(8.dp))
            Text("Fotos zum $label hinzufügen")
        }
    }
}

/** Beispielangaben für Bildschirmfotos der Anlage (erfundene Daten). */
object NewBauakteDemo {
    fun texts(step: NewBauakteStep): Map<String, String> = buildMap {
        if (step >= NewBauakteStep.Project) putAll(mapOf("objectType" to "efh", "floors" to "EG, OG, Garage", "totalArea" to "168", "screedType" to "ct",
            "nominalThicknessMm" to "65"))
        if (step >= NewBauakteStep.Conditions) putAll(mapOf("buildingAccess" to "Über die Garage, Schlüssel beim Nachbarn", "mixingSite" to "Hofeinfahrt links, befestigt",
            "semiTrailerNote" to "Enge Zufahrt, nur Solofahrzeug", "waterOnSiteLocation" to "Außenhahn an der Garage", "residualSand" to "bigPack"))
        if (step >= NewBauakteStep.Schedule) putAll(mapOf("desiredDate" to LocalDate.now().plusDays(21).toString(), "priority" to "normal"))
    }

    fun flags(step: NewBauakteStep): Map<String, Boolean?> = buildMap {
        if (step >= NewBauakteStep.Project) put("underfloorHeating", true)
        if (step >= NewBauakteStep.Conditions) putAll(mapOf("semiTrailerAccess" to false, "waterOnSite" to true, "powerOnSite" to false))
    }
}

/** Fotos zu einem Feld der Basisdaten einer bestehenden Bauakte: Vorschau (Tippen öffnet) und Hinzufügen. */
@Composable
fun FieldPhotosRow(session: Session, bauakteId: String, field: FormField, ids: List<String>, editable: Boolean, onChanged: () -> Unit) {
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
        if (editable) OutlinedButton(onClick = { picker.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
            enabled = ids.size < FormSchema.MAX_FIELD_PHOTOS) {
            Icon(Icons.Outlined.AddPhotoAlternate, null)
            Spacer(Modifier.width(8.dp))
            Text("Fotos hinzufügen")
        }
    }
}

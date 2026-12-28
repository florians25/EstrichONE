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
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.outlined.AddPhotoAlternate
import androidx.compose.material.icons.outlined.CalendarMonth
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DatePicker
import androidx.compose.material3.DatePickerDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.rememberDatePickerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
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
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.ImeAction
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
import kotlinx.serialization.json.JsonNull
import de.estrichone.core.BasicsStep
import de.estrichone.core.BasicsGuide
import androidx.window.core.layout.WindowWidthSizeClass
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.material3.adaptive.currentWindowAdaptiveInfo
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.background

/** Schritte der Anlage (wie iOS): Kunde, Baustelle, Objekt und Estrich, Baustellenbedingungen, Termine, Abschluss mit Freitexten. */
enum class NewBauakteStep(val title: String, val question: String, val hint: String) {
    Customer("Kunde", "Für wen bauen wir?", "Vorhandenen Kunden suchen oder neu erfassen, auch ohne Verbindung."),
    Site("Baustelle", "Wo ist die Baustelle?", "Adresse, Bezeichnung und Art."),
    Project("Objekt", "Was wird gebaut?", "Objekt, Fläche, Geschosse und Estrich. Antippen genügt, Zahlen mit Plus und Minus. Alles später ergänzbar."),
    Conditions("Bedingungen", "Wie sieht es vor Ort aus?", "Zugang, Mischplatz mit Fotos, Anlieferung, Wasser und Strom, Restsand."),
    Schedule("Termine", "Wann wünscht der Kunde?", "Wunschtermin und Priorität. Die Ausführung ergibt sich aus der Einsatzplanung."),
    Details("Abschluss", "Alles richtig?", "Hinweise und Beschreibung ergänzen, dann anlegen. Übertragen wird beim nächsten Abgleich."),
}

/** Für Bildschirmfotos: Assistent in diesem Schritt mit Beispielangaben öffnen. */
object NewBauaktePreset {
    var step: NewBauakteStep? = null
}

/** Schritt der Basisdaten mit denselben Feldern wie dieser Schritt der Anlage. */
private val NewBauakteStep.basicsStep: BasicsStep?
    get() = when (this) {
        NewBauakteStep.Project -> BasicsStep.Object
        NewBauakteStep.Conditions -> BasicsStep.Conditions
        NewBauakteStep.Schedule -> BasicsStep.Schedule
        NewBauakteStep.Details -> BasicsStep.Texts
        else -> null
    }

/**
 * Neue Bauakte als geführter Ablauf im Vollbild (offline möglich). Nicht wegwischbar: Die Zurück-Geste führt einen Schritt zurück
 * und fragt im ersten Schritt nach, wenn schon etwas erfasst ist; „Abbrechen“ (X oben) fragt ebenso nach. Eingaben wie bei
 * „Basisdaten erfassen“ ([BasicsFieldInput]): Kacheln für Wertelisten und Ja/Nein, Plus und Minus für Zahlen, Kalender für Termine.
 * Tablet (ab 840 dp): Schritte links, der Schritt rechts in lesbarer Breite.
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
    var title by remember { mutableStateOf("") }
    // Zuletzt automatisch eingetragene Bezeichnung; solange sie unverändert ist, folgt sie Kunde und Adresse.
    var automaticTitle by remember { mutableStateOf("") }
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
    val guide = remember(schema) { schema?.let(::BasicsGuide) }
    val lists = remember { session.service.valueLists() }
    // Werte des Bauvorhabens wie in „Basisdaten erfassen“ (eigene Felder unter `custom`).
    var values by remember { mutableStateOf(if (preset != null) NewBauakteDemo.values(preset) else emptyMap()) }
    // Fotos zu Feldern (Mischplatz), nach dem Anlegen gespeichert.
    val photoDrafts = remember {
        mutableStateMapOf<String, List<ByteArray>>().apply {
            // Bildschirmfotos: ein Beispielfoto zum Mischplatz (erfundene Daten).
            if (preset != null && preset >= NewBauakteStep.Conditions) {
                Images.demoContent(de.estrichone.core.DemoData.photos.first { it.caption == "Pumpe am Straßenrand" }.id)?.let { put("mixingSite", listOf(it)) }
            }
        }
    }
    var pickingFor by remember { mutableStateOf<String?>(null) }
    // Feld, zu dem die Kamera gerade ein Foto aufnimmt (übersteht das Neuerstellen, solange die Kamera-App offen ist).
    var capturingFor by androidx.compose.runtime.saveable.rememberSaveable { mutableStateOf<String?>(null) }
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
    val camera = rememberPhotoCapture("mischplatz") { photo ->
        val key = capturingFor ?: return@rememberPhotoCapture
        capturingFor = null
        photoDrafts[key] = ((photoDrafts[key] ?: emptyList()) + photo).take(FormSchema.MAX_FIELD_PHOTOS)
    }
    val modules by session.modules.collectAsState()
    var lexwareSync by remember(modules) { mutableStateOf(modules.lexwareSyncDefault) }
    val lexwareState = remember { LexwareCheckState() }
    var imported by remember { mutableStateOf<Pair<String, String>?>(null) }

    fun shown(field: FormField): Boolean = schema?.isShown(field, values) ?: true
    fun project(): Map<String, JsonElement> = creationProject(schema, values)
    val chosenCustomer = contacts.firstOrNull { it.id == customerId }
    val suggestion = de.estrichone.core.SiteTitle.suggest(
        chosenCustomer?.name ?: imported?.takeIf { it.first == customerId }?.second ?: customerName.takeIf { newCustomer },
        chosenCustomer?.isCompany ?: (newCustomer && company), street, city,
    )
    LaunchedEffect(suggestion) {
        // Von Hand geändert oder geleert: bleibt, wie es ist.
        if (title == automaticTitle) { automaticTitle = suggestion; title = suggestion }
    }

    fun hasInput(): Boolean = title != automaticTitle || customerId != null || newCustomer || street.isNotBlank() || city.isNotBlank() ||
        project().isNotEmpty() || siteNotes.isNotBlank() || description.isNotBlank() || photoDrafts.values.any { it.isNotEmpty() }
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
    /** Schrittliste (Tablet): zurück jederzeit, nach vorn nur mit den Pflichtangaben davor. */
    fun jump(target: NewBauakteStep) {
        if (target.ordinal > step.ordinal) {
            val before = NewBauakteStep.entries[target.ordinal - 1]
            problem(before)?.let { error = it; return }
        }
        error = null
        step = target
    }

    /** Felder eines Schritts in denselben Karten wie „Basisdaten erfassen“; Fotos zum Feld werden vorgemerkt. */
    @Composable
    fun FieldCards(item: BasicsStep) {
        val g = guide ?: return
        g.groups(item).forEach { group ->
            val fields = group.fields.filter(::shown)
            if (fields.isEmpty()) return@forEach
            Text(group.label, style = SectionTitle, modifier = Modifier.padding(top = 8.dp))
            SectionCard(padding = PaddingValues(16.dp)) {
                fields.forEachIndexed { index, field ->
                    if (index > 0) HorizontalDivider(Modifier.padding(vertical = 12.dp), color = tones.separator)
                    BasicsFieldInput(field, g, lists, values, null, onChange = { values = it }, onCamera = null)
                    if (field.photoKey != null) {
                        Spacer(Modifier.height(8.dp))
                        FieldPhotoDrafts(field.label, photoDrafts[field.key].orEmpty(),
                            onCamera = if (camera.available) ({ capturingFor = field.key; camera.launch() }) else null,
                            onAdd = { pickingFor = field.key; picker.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
                            onRemove = { index -> photoDrafts[field.key] = photoDrafts[field.key].orEmpty().filterIndexed { i, _ -> i != index } })
                    }
                }
            }
        }
    }

    @Composable
    fun StepContent() {
        when (step) {
            NewBauakteStep.Customer -> {
                ChoiceTiles(listOf("search" to "Kunde suchen", "new" to "Neuer Kunde"), if (newCustomer) "new" else "search") { key ->
                    if (key == "new" && !newCustomer) { newCustomer = true; customerName = customerSearch.trim() }
                    if (key == "search") newCustomer = false
                }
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
                        // Feld und Treffer zusammen heranrollen, damit die Treffer nicht hinter der Tastatur stehen.
                        Column(Modifier.fillMaxWidth().staysAboveKeyboard(customerSearch), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                            SearchField(customerSearch, { customerSearch = it }, "Kunde suchen: Name, Nummer, Ort", Modifier.testTag("newCustomerSearch"))
                            if (customerSearch.isNotBlank()) {
                                val found = contacts.filter { it.matches(customerSearch) }.take(5)
                                if (found.isEmpty()) Secondary("Kein Kunde gefunden. Mit „Neuer Kunde“ erfassen.")
                                else SectionCard {
                                    found.forEachIndexed { i, c ->
                                        if (i > 0) RowDivider(16.dp)
                                        RowItem(c.name, subtitle = c.subtitle, onClick = { customerId = c.id; customerSearch = "" })
                                    }
                                }
                            }
                        }
                    }
                } else {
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
                    Text("Neuer Kunde", style = SectionTitle, modifier = Modifier.padding(top = 8.dp))
                    SectionCard(padding = PaddingValues(16.dp)) {
                        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                            InputLabel("Art")
                            ChoiceTiles(listOf("person" to "Privatperson", "company" to "Firma"), if (company) "company" else "person") { company = it == "company" }
                            InputLabel(if (company) "Firmenname *" else "Vor- und Nachname *")
                            OutlinedTextField(customerName, { customerName = it }, singleLine = true, modifier = Modifier.fillMaxWidth().testTag("newCustomerName")
                                // Ähnliche Kunden erscheinen darüber und schieben das Feld nach unten.
                                .staysAboveKeyboard(similar.size),
                                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words, imeAction = ImeAction.Next))
                            InputLabel("Telefon")
                            OutlinedTextField(phone, { phone = it }, singleLine = true, modifier = Modifier.fillMaxWidth(), placeholder = { Text("optional") },
                                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Phone, imeAction = ImeAction.Done))
                            Secondary("Die Kundennummer wird automatisch vergeben.")
                            if (modules.lexwareOn) {
                                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.heightIn(min = 52.dp)) {
                                    Column(Modifier.weight(1f)) {
                                        Text("Mit Lexware Office abgleichen")
                                        Secondary("Aus: Der Kunde bleibt nur in EstrichONE.")
                                    }
                                    Switch(lexwareSync, { lexwareSync = it })
                                }
                            }
                        }
                    }
                    LexwareCustomerCheck(session, lexwareState, customerName, company, street, postalCode, city, phone,
                        onImported = { id, name -> imported = id to name; customerId = id; newCustomer = false; error = null },
                        onUnchecked = { submit(uncheckedConfirmed = true) })
                }
            }
            NewBauakteStep.Site -> {
                // Erst die Adresse: daraus entsteht der Vorschlag für die Bezeichnung.
                Text("Adresse der Baustelle", style = SectionTitle, modifier = Modifier.padding(top = 8.dp))
                SectionCard(padding = PaddingValues(16.dp)) {
                    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                        val chosen = contacts.firstOrNull { it.id == customerId }
                        if (chosen != null && street.isBlank() && city.isBlank() && (chosen.street != null || chosen.city != null)) {
                            OutlinedButton(onClick = { street = chosen.street ?: ""; postalCode = chosen.postalCode ?: ""; city = chosen.city ?: "" },
                                modifier = Modifier.fillMaxWidth().heightIn(min = 52.dp).testTag("newUseCustomerAddress")) { Text("Adresse des Kunden übernehmen") }
                        }
                        InputLabel("Straße und Hausnummer")
                        OutlinedTextField(street, { street = it }, singleLine = true, placeholder = { Text("z. B. Birkenweg 14") }, modifier = Modifier.fillMaxWidth(),
                            keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words, imeAction = ImeAction.Next))
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                            Column(Modifier.weight(0.35f), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                                InputLabel("PLZ")
                                OutlinedTextField(postalCode, { postalCode = it.filter(Char::isDigit).take(5) }, singleLine = true,
                                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number, imeAction = ImeAction.Next), modifier = Modifier.fillMaxWidth())
                            }
                            Column(Modifier.weight(0.65f), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                                InputLabel("Ort")
                                OutlinedTextField(city, { city = it }, singleLine = true, modifier = Modifier.fillMaxWidth().testTag("newCity"),
                                    keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Words, imeAction = ImeAction.Done))
                            }
                        }
                    }
                }
                Text("Bauvorhaben", style = SectionTitle, modifier = Modifier.padding(top = 8.dp))
                SectionCard(padding = PaddingValues(16.dp)) {
                    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                        InputLabel("Bezeichnung *")
                        OutlinedTextField(title, { title = it }, placeholder = { Text("z. B. Müller, Landshut") }, singleLine = true,
                            trailingIcon = if (title.isEmpty()) null else ({ IconButton(onClick = { title = "" }) { Icon(Icons.Filled.Close, "Bezeichnung leeren") } }),
                            modifier = Modifier.fillMaxWidth().testTag("newTitle"), keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences, imeAction = ImeAction.Done))
                        if (title.isBlank() && suggestion.isNotBlank()) {
                            TextButton(onClick = { automaticTitle = suggestion; title = suggestion }, modifier = Modifier.heightIn(min = 48.dp)) { Text("Vorschlag übernehmen: $suggestion") }
                        }
                        HorizontalDivider(Modifier.padding(vertical = 4.dp), color = tones.separator)
                        InputLabel("Art")
                        ChoiceTiles(BauakteTemplate.entries.map { it.key to it.title }, template.key) { key ->
                            BauakteTemplate.entries.firstOrNull { it.key == key }?.let { template = it }
                        }
                    }
                }
                Secondary("Die Nummer vergibt der Server beim nächsten Abgleich. Ohne Verbindung wird die Bauakte auf dem Gerät gespeichert.")
            }
            NewBauakteStep.Project, NewBauakteStep.Conditions, NewBauakteStep.Schedule -> {
                val item = step.basicsStep!!
                if (guide == null) Secondary("Ohne Formular der Stammdaten lassen sich die Basisdaten nach dem Anlegen erfassen.")
                else if (guide.groups(item).isEmpty()) Secondary("Für diesen Schritt sind im Formular Ihres Betriebs keine Felder vorgesehen.")
                FieldCards(item)
            }
            NewBauakteStep.Details -> {
                Text("Freitexte", style = SectionTitle, modifier = Modifier.padding(top = 8.dp))
                SectionCard(padding = PaddingValues(16.dp)) {
                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        DictationField(siteNotes, { siteNotes = it.take(FreeText.SITE_NOTES_MAX) }, FreeText.SITE_NOTES_LABEL, minLines = 3)
                        Secondary(FreeText.SITE_NOTES_HELP)
                        DictationField(description, { description = it.take(FreeText.REMARKS_MAX) }, "Beschreibung", minLines = 3)
                    }
                }
                FieldCards(BasicsStep.Texts)
                Text("Übersicht", style = SectionTitle, modifier = Modifier.padding(top = 8.dp))
                SectionCard {
                    val customer = contacts.firstOrNull { it.id == customerId }?.name ?: imported?.second ?: customerName.takeIf { newCustomer }?.let { "$it (neu)" }
                    val current = project()
                    val rows = listOfNotNull("Bauvorhaben" to title.ifBlank { "nicht angegeben" }, "Art" to template.title, "Kunde" to (customer ?: "nicht gewählt"),
                        "Baustelle" to listOf(street, listOf(postalCode, city).filter { it.isNotBlank() }.joinToString(" ")).filter { it.isNotBlank() }
                            .joinToString(", ").ifBlank { "noch ohne Adresse" }) +
                        schema?.fields.orEmpty().filter { it.type != "textarea" && shown(it) }.mapNotNull { f ->
                            f.display(schema?.valueOf(f, current), lists)?.let { f.label to it }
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
    }

    @Suppress("DEPRECATION")
    val wide = currentWindowAdaptiveInfo().windowSizeClass.windowWidthSizeClass == WindowWidthSizeClass.EXPANDED

    val body: @Composable () -> Unit = {
        // Zurück-Geste (auch vorhersagend): einen Schritt zurück bzw. im ersten Schritt mit Rückfrage schließen.
        BackHandler(enabled = true) { back() }
        Surface(Modifier.fillMaxSize(), color = tones.canvas) {
            Scaffold(
                containerColor = tones.canvas,
                topBar = {
                    HeaderStatusBar()
                    TopAppBar(
                        title = { Text("Neue Bauakte", fontWeight = FontWeight.Bold) },
                        navigationIcon = { IconButton(onClick = { cancel() }, modifier = Modifier.testTag("newBauakteCancel")) { Icon(Icons.Filled.Close, "Abbrechen") } },
                        modifier = Modifier.background(headerBrush()), colors = headerColors(),
                    )
                },
                bottomBar = {
                    // Solange geschrieben wird, gehört der Platz über der Tastatur den Feldern.
                    if (!keyboardOpen()) Row(Modifier.fillMaxWidth().navigationBarsPadding().padding(horizontal = 20.dp, vertical = 12.dp),
                        horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        if (step.ordinal > 0) OutlinedButton(onClick = { back() }, modifier = Modifier.weight(1f).heightIn(min = 52.dp)) { Text("Zurück") }
                        if (step != NewBauakteStep.Details) {
                            Button(onClick = { next() }, modifier = Modifier.weight(1f).heightIn(min = 52.dp).testTag("wizardNext")) { Text("Weiter") }
                        } else {
                            Button(onClick = { submit() }, enabled = !lexwareState.running, modifier = Modifier.weight(1f).heightIn(min = 52.dp).testTag("createBauakte")) {
                                Text("Anlegen")
                            }
                        }
                    }
                },
            ) { padding ->
                val header: @Composable (Boolean) -> Unit = { showsProgress ->
                    if (showsProgress) {
                        Text("Schritt ${step.ordinal + 1} von ${NewBauakteStep.entries.size}: ${step.title}", style = MaterialTheme.typography.labelLarge,
                            color = MaterialTheme.colorScheme.primary)
                        LinearProgressIndicator(progress = { (step.ordinal + 1f) / NewBauakteStep.entries.size }, modifier = Modifier.fillMaxWidth())
                    }
                    Text(step.question, style = MaterialTheme.typography.headlineSmall)
                    Secondary(step.hint)
                    error?.let { MessageBanner(de.estrichone.core.Feedback.error(it), onClose = { error = null }) }
                }
                // Jeder Schritt beginnt oben und mit geschlossener Tastatur; eine Fehlermeldung steht oben und wird gezeigt.
                val scroll = key(step) { rememberScrollState() }
                val focus = LocalFocusManager.current
                LaunchedEffect(step) { focus.clearFocus() }
                LaunchedEffect(error) { if (error != null) scroll.animateScrollTo(0) }
                if (wide) {
                    Row(Modifier.formKeyboard(padding).fillMaxSize()) {
                        NewBauakteStepList(step, Modifier.width(320.dp).fillMaxHeight(), ::jump)
                        Box(Modifier.fillMaxHeight().width(1.dp).background(tones.separator))
                        Column(Modifier.weight(1f).fillMaxHeight().verticalScroll(scroll).padding(horizontal = 24.dp, vertical = 16.dp)
                            .widthIn(max = 760.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                            header(false)
                            StepContent()
                            Spacer(Modifier.height(24.dp))
                        }
                    }
                } else {
                    Column(Modifier.formKeyboard(padding).fillMaxSize().verticalScroll(scroll).padding(horizontal = 20.dp)
                        .padding(bottom = 24.dp).readable(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                        header(true)
                        StepContent()
                        Spacer(Modifier.height(24.dp))
                    }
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

/** Bezeichnung über einer Eingabe (wie die Felder in „Basisdaten erfassen“). */
@Composable
private fun InputLabel(text: String) {
    Text(text, style = MaterialTheme.typography.titleSmall)
}

/** Tablet: alle Schritte der Anlage; erledigte mit Haken, antippen springt dorthin. */
@Composable
private fun NewBauakteStepList(step: NewBauakteStep, modifier: Modifier, onSelect: (NewBauakteStep) -> Unit) {
    Column(modifier.verticalScroll(rememberScrollState()).padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Text("Schritt ${step.ordinal + 1} von ${NewBauakteStep.entries.size}", style = MaterialTheme.typography.labelLarge, color = MaterialTheme.colorScheme.primary,
            modifier = Modifier.padding(horizontal = 12.dp, vertical = 8.dp))
        NewBauakteStep.entries.forEach { item ->
            val selected = item == step
            Row(Modifier.fillMaxWidth().heightIn(min = 64.dp).clip(RoundedCornerShape(12.dp))
                .background(if (selected) tones.infoSoft else androidx.compose.ui.graphics.Color.Transparent)
                .clickable { onSelect(item) }.padding(horizontal = 12.dp, vertical = 10.dp).testTag("newStep-${item.name}"),
                verticalAlignment = Alignment.CenterVertically) {
                Text("${item.ordinal + 1}", style = MaterialTheme.typography.titleMedium, color = MaterialTheme.colorScheme.primary, modifier = Modifier.width(28.dp))
                Column(Modifier.weight(1f)) {
                    Text(item.title, style = MaterialTheme.typography.titleSmall, fontWeight = if (selected) FontWeight.SemiBold else FontWeight.Normal)
                    Text(item.question, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, maxLines = 2)
                }
                if (item.ordinal < step.ordinal) Icon(Icons.Filled.CheckCircle, "Erledigt", tint = tones.success)
            }
        }
    }
}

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

/**
 * Vorgemerkte Fotos zu einem Feld (Mischplatz) mit Vorschau und Entfernen: direkt mit der Kamera aufnehmen ([onCamera], ohne
 * Kamera `null`) oder aus der Galerie wählen ([onAdd]).
 */
@OptIn(androidx.compose.foundation.layout.ExperimentalLayoutApi::class)
@Composable
fun FieldPhotoDrafts(label: String, photos: List<ByteArray>, onCamera: (() -> Unit)?, onAdd: () -> Unit, onRemove: (Int) -> Unit) {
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
        val room = photos.size < FormSchema.MAX_FIELD_PHOTOS
        androidx.compose.foundation.layout.FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            if (onCamera != null) {
                OutlinedButton(onClick = onCamera, enabled = room, modifier = Modifier.heightIn(min = 48.dp).testTag("fieldPhotosCamera")) {
                    Icon(Icons.Filled.PhotoCamera, null)
                    Spacer(Modifier.width(8.dp))
                    Text("Foto aufnehmen")
                }
            }
            OutlinedButton(onClick = onAdd, enabled = room, modifier = Modifier.heightIn(min = 48.dp).testTag("fieldPhotosAdd")
                .semantics { contentDescription = "Fotos zum $label aus der Galerie wählen" }) {
                Icon(Icons.Outlined.AddPhotoAlternate, null)
                Spacer(Modifier.width(8.dp))
                Text("Aus der Galerie")
            }
        }
    }
}

/** Beispielangaben für Bildschirmfotos der Anlage (erfundene Daten). */
object NewBauakteDemo {
    fun values(step: NewBauakteStep): Map<String, JsonElement> = buildMap {
        if (step >= NewBauakteStep.Project) putAll(mapOf("objectType" to JsonPrimitive("efh"), "floors" to JsonPrimitive("EG, OG, Garage"),
            "totalArea" to JsonPrimitive(168), "screedType" to JsonPrimitive("ct"), "nominalThicknessMm" to JsonPrimitive(65),
            "underfloorHeating" to JsonPrimitive(true)))
        if (step >= NewBauakteStep.Conditions) putAll(mapOf("buildingAccess" to JsonPrimitive("Über die Garage, Schlüssel beim Nachbarn"),
            "mixingSite" to JsonPrimitive("Hofeinfahrt links, befestigt"), "semiTrailerAccess" to JsonPrimitive(false),
            "semiTrailerNote" to JsonPrimitive("Enge Zufahrt, nur Solofahrzeug"), "waterOnSite" to JsonPrimitive(true),
            "waterOnSiteLocation" to JsonPrimitive("Außenhahn an der Garage"), "powerOnSite" to JsonPrimitive(false), "residualSand" to JsonPrimitive("bigPack")))
        if (step >= NewBauakteStep.Schedule) putAll(mapOf("desiredDate" to JsonPrimitive(LocalDate.now().plusDays(21).toString()),
            "priority" to JsonPrimitive("normal")))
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

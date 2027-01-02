package de.estrichone.android.ui

import androidx.compose.material.icons.filled.RadioButtonUnchecked
import androidx.compose.material.icons.filled.ExpandMore
import androidx.compose.material.icons.filled.ExpandLess
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.Role
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.border
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Error
import androidx.compose.material.icons.filled.Remove
import androidx.compose.material.icons.filled.ViewAgenda
import androidx.compose.material.icons.automirrored.filled.ListAlt
import androidx.compose.material.icons.outlined.CameraAlt
import androidx.compose.material.icons.outlined.Contacts
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilledTonalIconButton
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.adaptive.currentWindowAdaptiveInfo
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.positionInParent
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.window.core.layout.WindowWidthSizeClass
import de.estrichone.core.BasicsDraft
import de.estrichone.core.BasicsGuide
import de.estrichone.core.BasicsInput
import de.estrichone.core.BasicsStep
import de.estrichone.core.FormField
import de.estrichone.core.FormSchema
import de.estrichone.core.FreeText
import de.estrichone.core.ValueLists
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.first
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull

// „Basisdaten erfassen“ so angenehm wie die Erstbegehung (wie iOS BasicsGuideView): ein Thema je Schritt in der Reihenfolge von
// Web und Anlage, Fortschritt mit markierten Lücken, große Kacheln und Ja/Nein, Plus und Minus für Zahlen, Fotos zum Mischplatz
// direkt im Schritt (Kamera oder Galerie), Diktat bei Texten. Eingaben laufend als Entwurf, gesichert offline über den Abgleich.
// Tablet (ab 840 dp): Schritte links, der Schritt rechts in lesbarer Breite.

/** Beispielwerte für Bildschirmfotos (erfundene Daten): Schritt „Baustellenbedingungen“ ausgefüllt. */
object BasicsPreset {
    var demo: Boolean = false
}

private fun photoIds(values: Map<String, JsonElement>, key: String): List<String> =
    (values[key] as? JsonArray)?.mapNotNull { (it as? JsonPrimitive)?.contentOrNull }.orEmpty()

private fun withPhotos(values: Map<String, JsonElement>, key: String, add: List<String>): Map<String, JsonElement> =
    if (add.isEmpty()) values
    else values + (key to JsonArray((photoIds(values, key) + add).distinct().take(FormSchema.MAX_FIELD_PHOTOS).map { JsonPrimitive(it) }))

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun BasicsScreen(bauakteId: String, startStep: String?, all: Boolean = false) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val model = LocalModel.current
    val bauakte = remember(bauakteId) { session.service.bauakte(bauakteId) } ?: return
    val schema = remember { session.service.schema("bauakte") }
    if (schema == null) {
        ScreenScaffold("Basisdaten") { padding ->
            EmptyState(Icons.Outlined.Contacts, "Formular noch nicht geladen",
                "Bitte einmal mit Verbindung abgleichen, dann lassen sich die Basisdaten erfassen.", Modifier.padding(padding))
        }
        return
    }
    @Suppress("DEPRECATION")
    val wide = currentWindowAdaptiveInfo().windowSizeClass.windowWidthSizeClass == WindowWidthSizeClass.EXPANDED
    val guide = remember(schema) { BasicsGuide(schema) }
    val lists = remember { session.service.valueLists() }
    var generation by remember { mutableIntStateOf(0) }
    val stored = rememberDraft(BasicsDraft.FORM, bauakteId, generation)
    // Zurück aus der Kamera: derselbe Entwurf, ohne Hinweis; neue Fotos gehören zum Feld, für das die Kamera geöffnet wurde.
    val resumed = remember { (nav.resumedDraft == BasicsDraft.FORM).also { if (it) nav.resumedDraft = null } }
    val restored = remember(stored) { BasicsDraft.from(stored) }
    val baseNotes = bauakte.siteNotesAndAccess ?: ""
    val baseRemarks = bauakte.description ?: ""

    var values by remember(generation) {
        mutableStateOf(run {
            var start: Map<String, JsonElement> = restored?.values ?: bauakte.project
            val cameraField = schema.fields.firstOrNull { it.key == stored?.get("cameraField") }
            val since = stored?.get("cameraSince")?.toLongOrNull()
            val photoKey = cameraField?.photoKey
            if (photoKey != null && since != null) {
                val fresh = session.service.photos(bauakteId).filter { it.isPhoto && (it.time?.toEpochMilli() ?: 0L) >= since - 1000 }.map { it.id }
                start = withPhotos(start, photoKey, fresh)
            }
            if (BasicsPreset.demo) start = start + mapOf("buildingAccess" to JsonPrimitive("Über die Garage, Schlüssel beim Nachbarn"),
                "mixingSite" to JsonPrimitive("Hofeinfahrt links, befestigt"), "waterOnSite" to JsonPrimitive(true),
                "waterOnSiteLocation" to JsonPrimitive("Außenhahn an der Garage"), "powerOnSite" to JsonPrimitive(false), "residualSand" to JsonPrimitive("bigPack"))
            start
        })
    }
    var siteNotes by remember(generation) { mutableStateOf(restored?.siteNotes ?: baseNotes) }
    var remarks by remember(generation) { mutableStateOf(restored?.remarks ?: baseRemarks) }
    var title by remember(generation) { mutableStateOf(stored?.get("title") ?: bauakte.title) }
    var street by remember(generation) { mutableStateOf(stored?.get("street") ?: bauakte.street ?: "") }
    var postalCode by remember(generation) { mutableStateOf(stored?.get("postalCode") ?: bauakte.postalCode ?: "") }
    var city by remember(generation) { mutableStateOf(stored?.get("city") ?: bauakte.city ?: "") }
    var step by remember(generation) {
        mutableStateOf(BasicsStep.of(startStep) ?: restored?.step?.takeIf { resumed || stored != null } ?: guide.firstOpenStep(bauakte.project))
    }
    var error by remember { mutableStateOf<String?>(null) }
    var confirmCancel by remember { mutableStateOf(false) }
    // „Bearbeiten“: auf dem Telefon alle Angaben auf einer Seite, auf dem Tablet die Register links.
    var onePage by remember { mutableStateOf(all && !wide) }

    val draft = BasicsDraft(values, siteNotes, remarks, step, bauakte.project, baseNotes, baseRemarks)
    val addressChanged = title.trim() != bauakte.title || street.trim() != (bauakte.street ?: "") ||
        postalCode.trim() != (bauakte.postalCode ?: "") || city.trim() != (bauakte.city ?: "")
    val hasChanges = draft.hasChanges || addressChanged
    fun draftMap(force: Boolean = false): Map<String, String> =
        if (!force && !hasChanges) emptyMap()
        else draft.allFields() + mapOf("title" to title, "street" to street, "postalCode" to postalCode, "city" to city)

    KeepScreenOn()
    DraftAutosave(BasicsDraft.FORM, bauakteId, draftMap())

    fun close() {
        session.drafts.clear(BasicsDraft.FORM, bauakteId)
        nav.back()
    }

    fun cancel() {
        if (hasChanges) confirmCancel = true else close()
    }

    fun camera(field: FormField) {
        // Entwurf sofort sichern: Die Kamera ersetzt diese Seite, danach geht es hier im selben Schritt weiter.
        session.drafts.save(BasicsDraft.FORM, bauakteId, draftMap(force = true) +
            mapOf("cameraField" to field.key, "cameraSince" to System.currentTimeMillis().toString()))
        nav.resumedDraft = BasicsDraft.FORM
        nav.push(Route.Camera(bauakteId))
    }

    fun save() {
        val latest = session.service.bauakte(bauakteId) ?: bauakte
        // Fotos zum Feld werden beim Hinzufügen gleich gespeichert: aktuelle Liste übernehmen.
        var project: Map<String, JsonElement> = values
        schema.fields.mapNotNull { it.photoKey }.forEach { key -> project = withPhotos(project, key, photoIds(latest.project, key)) }
        val cleaned = schema.clearingHidden(project).toMutableMap()
        guide.firstStepMissingRequired(cleaned)?.let { missingStep ->
            step = missingStep
            if (!all) onePage = false
            error = "Bitte noch angeben: ${guide.state(missingStep, cleaned).missingRequired.joinToString(", ")}."
            return
        }
        val changes = mutableMapOf<String, Any?>()
        if (title.trim() != latest.title && title.isNotBlank()) changes["title"] = title.trim()
        if (street.trim() != (latest.street ?: "")) changes["street"] = street
        if (postalCode.trim() != (latest.postalCode ?: "")) changes["postalCode"] = postalCode
        if (city.trim() != (latest.city ?: "")) changes["city"] = city
        if (remarks.trim() != (latest.description ?: "").trim()) changes["description"] = remarks.take(FreeText.REMARKS_MAX)
        if (siteNotes.trim() != (latest.siteNotesAndAccess ?: "").trim()) {
            changes["siteNotes"] = siteNotes.take(FreeText.SITE_NOTES_MAX)
            // Älterer Server: Der noch getrennt gespeicherte Zugang steht jetzt in den Hinweisen, nichts doppelt.
            if (latest.legacySiteAccess != null) cleaned["siteAccess"] = JsonNull
        }
        if (BasicsDraft.normalized(cleaned) != BasicsDraft.normalized(latest.project) || cleaned["siteAccess"] == JsonNull && latest.legacySiteAccess != null) {
            changes["project"] = JsonObject(cleaned)
        }
        if (changes.isNotEmpty()) {
            session.service.updateBauakte(bauakteId, changes)
            model.message("Basisdaten gespeichert. Sie werden übertragen, sobald eine Verbindung besteht.")
        }
        close()
    }

    // Zurück-Geste: einen Schritt zurück, im ersten Schritt (oder auf einer Seite) mit Rückfrage schließen.
    BackHandler(enabled = true) {
        val previous = step.previous
        if (!onePage && previous != null) step = previous else cancel()
    }

    val stepContent: @Composable (BasicsStep) -> Unit = { item ->
        when (item) {
            BasicsStep.Parties -> PartiesStep(bauakteId)
            BasicsStep.Texts -> {
                SectionCard(padding = PaddingValues(16.dp)) {
                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        DictationField(siteNotes, { siteNotes = it.take(FreeText.SITE_NOTES_MAX) }, FreeText.SITE_NOTES_LABEL, minLines = 3)
                        Secondary(FreeText.SITE_NOTES_HELP)
                        DictationField(remarks, { remarks = it.take(FreeText.REMARKS_MAX) }, FreeText.REMARKS_LABEL, minLines = 4)
                    }
                }
                FieldGroups(guide, item, values, lists, bauakteId, onChange = { values = it }, onCamera = ::camera)
            }
            else -> {
                if (guide.groups(item).isEmpty()) Secondary("Für diesen Schritt sind im Formular Ihres Betriebs keine Felder vorgesehen.")
                FieldGroups(guide, item, values, lists, bauakteId, onChange = { values = it }, onCamera = ::camera)
                if (item == BasicsStep.Object) {
                    SectionCard(padding = PaddingValues(16.dp)) {
                        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                            Text("Bauvorhaben und Adresse", style = MaterialTheme.typography.titleSmall)
                            OutlinedTextField(title, { title = it }, label = { Text("Bauvorhaben") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                            OutlinedTextField(street, { street = it }, label = { Text("Straße") }, singleLine = true, modifier = Modifier.fillMaxWidth())
                            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                                OutlinedTextField(postalCode, { postalCode = it }, label = { Text("PLZ") }, singleLine = true, modifier = Modifier.weight(0.35f),
                                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number))
                                OutlinedTextField(city, { city = it }, label = { Text("Ort") }, singleLine = true, modifier = Modifier.weight(0.65f))
                            }
                        }
                    }
                }
            }
        }
    }

    val header: @Composable (Boolean) -> Unit = { showsProgress ->
        if (showsProgress) BasicsProgress(guide, values, step) { step = it }
        Text(step.question, style = MaterialTheme.typography.headlineSmall)
        Secondary(step.hint)
        guide.state(step, values).openText?.let { open ->
            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.testTag("basicsOpen")) {
                Icon(Icons.Filled.Error, null, tint = tones.warning, modifier = Modifier.size(18.dp))
                Text(open, style = MaterialTheme.typography.titleSmall, color = tones.warning, modifier = Modifier.padding(start = 6.dp))
            }
        }
    }

    Surface(Modifier.fillMaxSize(), color = tones.canvas) {
        Scaffold(
            containerColor = tones.canvas,
            topBar = {
                HeaderStatusBar()
                TopAppBar(
                    title = {
                        Column {
                            Text(if (all) "Bauakte bearbeiten" else "Basisdaten erfassen", fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            Text(bauakte.title, style = MaterialTheme.typography.bodySmall, color = HeaderSecondary, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        }
                    },
                    navigationIcon = { IconButton(onClick = { cancel() }, modifier = Modifier.testTag("basicsCancel")) { Icon(Icons.Filled.Close, "Abbrechen") } },
                    actions = {
                        // Als Symbol, damit der Titel auf dem Telefon nicht abgeschnitten wird.
                        if (!all) IconButton(onClick = { onePage = !onePage }, modifier = Modifier.testTag("basicsMode")) {
                            Icon(if (onePage) Icons.AutoMirrored.Filled.ListAlt else Icons.Filled.ViewAgenda,
                                if (onePage) "Schritt für Schritt" else "Alles auf einer Seite")
                        }
                    },
                    modifier = Modifier.background(headerBrush()), colors = headerColors(),
                )
            },
            bottomBar = {
                // Solange geschrieben wird, gehört der Platz über der Tastatur den Feldern.
                if (!keyboardOpen()) Row(Modifier.fillMaxWidth().navigationBarsPadding().padding(horizontal = 20.dp, vertical = 12.dp),
                    horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    // „Bauakte bearbeiten“ auf dem Tablet: Register links, unten nur „Sichern“.
                    val previous = step.previous.takeIf { !all }
                    val next = step.next.takeIf { !all }
                    if (!onePage && previous != null) OutlinedButton(onClick = { step = previous }, modifier = Modifier.weight(1f).heightIn(min = 52.dp)) { Text("Zurück") }
                    if (!onePage && next != null) {
                        Button(onClick = { step = next }, modifier = Modifier.weight(1f).heightIn(min = 52.dp).testTag("basicsNext")) { Text("Weiter") }
                        OutlinedButton(onClick = { save() }, modifier = Modifier.weight(1f).heightIn(min = 52.dp).testTag("basicsSave")) { Text("Sichern") }
                    } else {
                        Button(onClick = { save() }, modifier = Modifier.weight(1f).heightIn(min = 52.dp).testTag("basicsSave")) { Text("Sichern") }
                    }
                }
            },
        ) { padding ->
            // Jeder Schritt beginnt oben und mit geschlossener Tastatur; eine Fehlermeldung steht oben und wird gezeigt.
            val scroll = key(step, onePage) { rememberScrollState() }
            val focus = LocalFocusManager.current
            LaunchedEffect(step, onePage) { focus.clearFocus() }
            LaunchedEffect(error) { if (error != null) scroll.animateScrollTo(0) }
            // Auf einer Seite gleich zur Stelle des Abschnitts, aus dem „Bearbeiten“ kam.
            val offsets = remember { androidx.compose.runtime.mutableStateMapOf<BasicsStep, Int>() }
            val target = BasicsStep.of(startStep)
            if (onePage && all && target != null && target != BasicsStep.Object) {
                LaunchedEffect(Unit) { snapshotFlow { offsets[target] }.filterNotNull().first().let { scroll.scrollTo(it) } }
            }
            if (onePage) {
                Column(Modifier.formKeyboard(padding).fillMaxSize().verticalScroll(scroll).padding(horizontal = 20.dp)
                    .padding(bottom = 24.dp).readable(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                    if (stored != null && !resumed && restored?.hasChanges == true) DraftNotice { session.drafts.clear(BasicsDraft.FORM, bauakteId); generation++ }
                    error?.let { MessageBanner(de.estrichone.core.Feedback.error(it), onClose = { error = null }) }
                    BasicsStep.entries.forEach { item ->
                        Text(item.title, style = MaterialTheme.typography.titleLarge, modifier = Modifier.padding(top = 16.dp)
                            .onGloballyPositioned { offsets[item] = it.positionInParent().y.toInt() }.testTag("basicsPart-${item.raw}"))
                        stepContent(item)
                    }
                }
            } else if (wide) {
                Row(Modifier.formKeyboard(padding).fillMaxSize()) {
                    StepList(guide, values, step, if (all) "Abschnitte" else "Schritt ${step.number} von ${BasicsStep.entries.size}", Modifier.width(320.dp).fillMaxHeight()) { step = it }
                    Box(Modifier.fillMaxHeight().width(1.dp).background(tones.separator))
                    Column(Modifier.weight(1f).fillMaxHeight().verticalScroll(scroll).padding(horizontal = 24.dp, vertical = 16.dp)
                        .fillMaxWidth().wrapReadable(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                        if (stored != null && !resumed && restored?.hasChanges == true) DraftNotice { session.drafts.clear(BasicsDraft.FORM, bauakteId); generation++ }
                        error?.let { MessageBanner(de.estrichone.core.Feedback.error(it), onClose = { error = null }) }
                        if (all) Text(step.title, style = MaterialTheme.typography.titleLarge) else header(false)
                        stepContent(step)
                    }
                }
            } else {
                Column(Modifier.formKeyboard(padding).fillMaxSize().verticalScroll(scroll).padding(horizontal = 20.dp)
                    .padding(bottom = 24.dp).readable(), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                    if (stored != null && !resumed && restored?.hasChanges == true) DraftNotice { session.drafts.clear(BasicsDraft.FORM, bauakteId); generation++ }
                    error?.let { MessageBanner(de.estrichone.core.Feedback.error(it), onClose = { error = null }) }
                    header(true)
                    stepContent(step)
                }
            }
        }
        if (confirmCancel) {
            AlertDialog(onDismissRequest = { confirmCancel = false },
                title = { Text("Änderungen verwerfen?") },
                text = { Text("Behalten Sie den Entwurf, wird er beim nächsten Öffnen auf diesem Gerät angeboten.") },
                confirmButton = {
                    Column(horizontalAlignment = Alignment.End) {
                        TextButton(onClick = { confirmCancel = false; close() }, modifier = Modifier.testTag("basicsDiscard")) {
                            Text("Änderungen verwerfen", color = tones.danger)
                        }
                        TextButton(onClick = {
                            confirmCancel = false
                            session.drafts.save(BasicsDraft.FORM, bauakteId, draftMap(force = true))
                            nav.back()
                        }) { Text("Als Entwurf behalten") }
                        TextButton(onClick = { confirmCancel = false }) { Text("Weiter bearbeiten") }
                    }
                })
        }
    }
}

/** Tablet: Inhalt in lesbarer Breite links ausgerichtet neben der Schrittliste. */
private fun Modifier.wrapReadable(): Modifier = this.widthIn(max = 760.dp)

/** Fortschritt auf dem Telefon: fünf Balken, Schritte mit Lücken in Warnfarbe, antippen springt dorthin. */
@Composable
private fun BasicsProgress(guide: BasicsGuide, values: Map<String, JsonElement>, step: BasicsStep, onSelect: (BasicsStep) -> Unit) {
    Column(verticalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.testTag("basicsProgress")) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("Schritt ${step.number} von ${BasicsStep.entries.size}", style = MaterialTheme.typography.labelLarge,
                color = MaterialTheme.colorScheme.primary, modifier = Modifier.weight(1f))
            Text(step.shortTitle, style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
        }
        Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
            BasicsStep.entries.forEach { item ->
                val marked = guide.state(item, values).isMarked
                val color = when {
                    item == step -> MaterialTheme.colorScheme.primary
                    marked -> tones.warning
                    item.ordinal < step.ordinal -> MaterialTheme.colorScheme.primary.copy(alpha = 0.45f)
                    else -> tones.fillStrong
                }
                Column(Modifier.weight(1f).heightIn(min = 32.dp).clip(RoundedCornerShape(6.dp)).clickable { onSelect(item) }
                    .semantics { contentDescription = item.title + if (marked) ", Angaben fehlen" else "" }.testTag("basicsProgress-${item.raw}"),
                    horizontalAlignment = Alignment.CenterHorizontally) {
                    Box(Modifier.padding(top = 6.dp).fillMaxWidth().height(if (item == step) 6.dp else 4.dp).clip(RoundedCornerShape(3.dp)).background(color))
                    if (marked) Icon(Icons.Filled.Error, null, tint = tones.warning, modifier = Modifier.padding(top = 3.dp).size(12.dp))
                }
            }
        }
        val others = BasicsStep.entries.filter { it != step && guide.state(it, values).isMarked }
        if (others.isNotEmpty()) Secondary("Auch offen: ${others.joinToString(", ") { it.shortTitle }}")
    }
}

/** Tablet: alle Schritte mit Stand; antippen springt dorthin. */
@Composable
private fun StepList(guide: BasicsGuide, values: Map<String, JsonElement>, step: BasicsStep, title: String, modifier: Modifier, onSelect: (BasicsStep) -> Unit) {
    Column(modifier.verticalScroll(rememberScrollState()).padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Text(title, style = MaterialTheme.typography.labelLarge, color = MaterialTheme.colorScheme.primary,
            modifier = Modifier.padding(horizontal = 12.dp, vertical = 8.dp))
        BasicsStep.entries.forEach { item ->
            val state = guide.state(item, values)
            val selected = item == step
            Row(Modifier.fillMaxWidth().heightIn(min = 64.dp).clip(RoundedCornerShape(12.dp))
                .background(if (selected) tones.infoSoft else androidx.compose.ui.graphics.Color.Transparent)
                .clickable { onSelect(item) }.padding(horizontal = 12.dp, vertical = 10.dp).testTag("basicsStep-${item.raw}"),
                verticalAlignment = Alignment.CenterVertically) {
                Text("${item.number}", style = MaterialTheme.typography.titleMedium, color = MaterialTheme.colorScheme.primary, modifier = Modifier.width(28.dp))
                Column(Modifier.weight(1f)) {
                    Text(item.title, style = MaterialTheme.typography.titleSmall, fontWeight = if (selected) FontWeight.SemiBold else FontWeight.Normal)
                    val summary = when (item) {
                        BasicsStep.Parties -> "Kunde und Beteiligte"
                        BasicsStep.Texts -> "Hinweise, Bemerkungen"
                        else -> state.openText ?: if (state.total == 0) "Keine Felder" else "${state.filled} von ${state.total} erfasst"
                    }
                    Text(summary, style = MaterialTheme.typography.bodySmall, color = if (state.isMarked) tones.warning else tones.textSecondary, maxLines = 2)
                }
                when {
                    state.isMarked -> Icon(Icons.Filled.Error, "Angaben fehlen", tint = tones.warning)
                    state.total > 0 && state.filled == state.total -> Icon(Icons.Filled.CheckCircle, "Vollständig", tint = tones.success)
                }
            }
        }
    }
}

@Composable
private fun FieldGroups(guide: BasicsGuide, step: BasicsStep, values: Map<String, JsonElement>, lists: ValueLists, bauakteId: String,
                        onChange: (Map<String, JsonElement>) -> Unit, onCamera: (FormField) -> Unit) {
    guide.groups(step).forEach { group ->
        Text(group.label, style = SectionTitle, modifier = Modifier.padding(top = 8.dp))
        SectionCard(padding = PaddingValues(16.dp)) {
            val shown = group.fields.filter { guide.schema.isShown(it, values) }
            shown.forEachIndexed { index, field ->
                if (index > 0) HorizontalDivider(Modifier.padding(vertical = 12.dp), color = tones.separator)
                BasicsFieldInput(field, guide, lists, values, bauakteId, onChange, onCamera)
            }
        }
    }
}

/**
 * Ein Feld der Basisdaten: Bezeichnung mit „Pflicht“ bzw. „Wichtig“, wenn es fehlt, und die passende große Eingabe
 * ([BasicsGuide.input]); Fotos zum Feld (Mischplatz) direkt darunter mit Kamera und Galerie.
 */
@Composable
fun BasicsFieldInput(field: FormField, guide: BasicsGuide, lists: ValueLists, values: Map<String, JsonElement>, bauakteId: String?,
                     onChange: (Map<String, JsonElement>) -> Unit, onCamera: ((FormField) -> Unit)?, offersNone: Boolean = false, isSingle: Boolean = false) {
    val schema = guide.schema
    val current = schema.valueOf(field, values)
    val primitive = current as? JsonPrimitive
    val text = primitive?.takeIf { it.isString }?.content
    val empty = BasicsGuide.isEmpty(current)
    fun set(value: JsonElement?) = onChange(schema.clearingHidden(BasicsGuide.setting(field, value, values)))
    val important = field.key in guide.importantKeys
    val focus = LocalFocusManager.current
    Column(verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth().testTag("basicsField-${field.key}")) {
        // Einzelne Angabe im eigenen Fenster: Die Bezeichnung steht schon im Titel.
        if (!isSingle || (empty && (field.required || important))) Row(verticalAlignment = Alignment.CenterVertically) {
            if (isSingle) Spacer(Modifier.weight(1f))
            else Text(if (field.required) "${field.label} *" else field.label, style = MaterialTheme.typography.titleSmall, modifier = Modifier.weight(1f))
            if (empty && (field.required || important)) {
                Row(Modifier.clip(RoundedCornerShape(50)).background(tones.warningSoft).padding(horizontal = 10.dp, vertical = 4.dp)
                    .testTag("basicsMissing-${field.key}"), verticalAlignment = Alignment.CenterVertically) {
                    Icon(Icons.Filled.Error, null, tint = tones.warning, modifier = Modifier.size(14.dp))
                    Text(if (field.required) "Pflicht" else "Wichtig", style = MaterialTheme.typography.labelMedium, color = tones.warning,
                        modifier = Modifier.padding(start = 4.dp))
                }
            }
        }
        val options = lists.items(field.list ?: "").map { it.key to it.label }
        val asRows = BasicsGuide.tilesAsRows(options.map { it.second }) || LocalDensity.current.fontScale >= 1.5f
        when (BasicsGuide.input(field, lists)) {
            // Mit [offersNone] eine eigene Kachel „Keine Angabe“ (Schnelländerung, z. B. Art der Fußbodenheizung unter „Ja“).
            BasicsInput.Tiles -> if (asRows || isSingle) ChoiceList(field, options, text, alwaysOpen = isSingle, startsOpen = text == null) { key ->
                set(key?.let { JsonPrimitive(it) })
            } else ChoiceTiles(lists.items(field.list ?: "").map { it.key to it.label } + if (offersNone) listOf("" to "Keine Angabe") else emptyList(),
                if (offersNone) text ?: "" else text) { key -> set(if (key == text || key.isEmpty()) null else JsonPrimitive(key)) }
            BasicsInput.List -> ChoiceList(field, options, text, alwaysOpen = isSingle) { key -> set(key?.let { JsonPrimitive(it) }) }
            BasicsInput.YesNo -> {
                val flag = primitive?.takeIf { !it.isString }?.booleanOrNull
                val options = listOf<Pair<Boolean?, String>>(true to "Ja", false to "Nein", null to "Keine Angabe")
                SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth().testTag("basicsYesNo-${field.key}")) {
                    options.forEachIndexed { index, (value, label) ->
                        SegmentedButton(selected = flag == value, onClick = { focus.clearFocus(); set(value?.let { JsonPrimitive(it) }) },
                            shape = segmentShape(index, options.size), modifier = Modifier.heightIn(min = 52.dp)) { Text(label, maxLines = 1) }
                    }
                }
            }
            BasicsInput.Stepper -> NumberStepper(field, primitive?.takeIf { !it.isString }?.contentOrNull?.toDoubleOrNull()) { number ->
                set(number?.let { if (field.type == "integer") JsonPrimitive(it.toLong()) else JsonPrimitive(it) })
            }
            BasicsInput.Date -> DateField("Datum", text, field.help) { set(it?.let { day -> JsonPrimitive(day) }) }
            BasicsInput.Floors -> FloorMultiChips("Antippen, mehrere möglich", text, field.help) { set(it?.let { floors -> JsonPrimitive(floors) }) }
            BasicsInput.LongText -> DictationField(text ?: "", { set(if (it.isBlank()) null else JsonPrimitive(it.take(2000))) }, field.label, minLines = 3)
            // Die Bezeichnung steht schon über dem Feld; im Feld nur der Hinweis als Platzhalter.
            BasicsInput.Text -> OutlinedTextField(text ?: "", { set(if (it.isEmpty()) null else JsonPrimitive(it)) },
                placeholder = field.help?.let { { Text(it) } }, modifier = Modifier.fillMaxWidth().testTag("field-${field.key}"),
                keyboardOptions = KeyboardOptions(capitalization = KeyboardCapitalization.Sentences, imeAction = ImeAction.Done),
                trailingIcon = if (guide.offersDictation(field)) { { DictationButton { spoken -> set(JsonPrimitive(appendDictation(text ?: "", spoken))) } } } else null)
        }
        val photoKey = field.photoKey
        if (photoKey != null && bauakteId != null) {
            val session = LocalSession.current
            FieldPhotosRow(session, bauakteId, field, photoIds(values, photoKey), editable = true) {
                // Neu hinzugefügte Fotos stehen schon in der Bauakte: in die Eingaben übernehmen.
                val latest = session.service.bauakte(bauakteId)?.project ?: JsonObject(emptyMap())
                onChange(withPhotos(values, photoKey, photoIds(latest, photoKey)))
            }
            if (onCamera != null) OutlinedButton(onClick = { onCamera(field) }, modifier = Modifier.fillMaxWidth().heightIn(min = 52.dp).testTag("basicsCamera-${field.key}")) {
                Icon(Icons.Outlined.CameraAlt, null)
                Spacer(Modifier.width(8.dp))
                Text("Foto aufnehmen")
            }
        }
    }
}

/**
 * Werteliste als große Kacheln (zwei bis vier je Zeile, je nach Breite); erneutes Antippen hebt die Auswahl auf. Lange
 * Werte (z. B. Produktnamen) und große Schrift als Zeilen untereinander (auf dem Tablet zwei Spalten), damit keine
 * Bezeichnung abgeschnitten wird oder mitten im Wort umbricht. Kacheln einer Zeile sind gleich hoch.
 */
@Composable
internal fun ChoiceTiles(options: List<Pair<String, String>>, selected: String?, onSelect: (String) -> Unit) {
    val rows = BasicsGuide.tilesAsRows(options.map { it.second }) || LocalDensity.current.fontScale >= 1.5f
    val focus = LocalFocusManager.current
    BoxWithConstraints(Modifier.fillMaxWidth()) {
        // Kurze Werte wie „C25-F4“ zu dritt; die Kacheln füllen die Zeilen gleichmäßig (sechs Werte: 3 und 3 statt 4 und 2).
        val fitting = if (rows) (maxWidth / 300.dp).toInt().coerceIn(1, 2)
            else (maxWidth / (if (options.all { it.second.length <= 10 }) 100.dp else 150.dp)).toInt().coerceIn(2, 4)
        val lines = ((options.size + fitting - 1) / fitting).coerceAtLeast(1)
        val columns = ((options.size + lines - 1) / lines).coerceAtLeast(1)
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            options.chunked(columns).forEach { row ->
                Row(Modifier.height(IntrinsicSize.Min), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    row.forEach { (key, label) ->
                        val active = key == selected
                        ChoiceButton(label, active, Modifier.weight(1f).fillMaxHeight().testTag("basicsOption-$key")) { focus.clearFocus(); onSelect(key) }
                    }
                    repeat(columns - row.size) { Spacer(Modifier.weight(1f)) }
                }
            }
        }
    }
}

/**
 * Auswahl als Zeilen untereinander mit Haken, für lange Listen und lange Bezeichnungen. Zugeklappt steht nur der gewählte Wert da;
 * Antippen klappt die Liste am Feld auf, die Wahl klappt sie wieder zu. [alwaysOpen] beim Ändern einer einzelnen Angabe.
 */
@Composable
internal fun ChoiceList(field: FormField, options: List<Pair<String, String>>, selected: String?, alwaysOpen: Boolean = false, startsOpen: Boolean = false,
                        onSelect: (String?) -> Unit) {
    var open by remember(field.key) { mutableStateOf(startsOpen) }
    val focus = LocalFocusManager.current
    val current = options.firstOrNull { it.first == selected }?.second ?: selected
    val shape = RoundedCornerShape(FieldRadius)
    Column(Modifier.fillMaxWidth().clip(shape).background(tones.card).border(1.dp, tones.fieldBorder, shape)) {
        if (!alwaysOpen) Row(Modifier.fillMaxWidth().clickable(role = Role.Button, onClickLabel = if (open) "Auswahl zuklappen" else "Auswahl aufklappen") { focus.clearFocus(); open = !open }
            .heightIn(min = 52.dp).padding(horizontal = 16.dp, vertical = 8.dp).testTag("basicsList-${field.key}"), verticalAlignment = Alignment.CenterVertically) {
            Text(current ?: "Bitte wählen", style = MaterialTheme.typography.bodyLarge, fontWeight = if (current == null) FontWeight.Normal else FontWeight.SemiBold,
                color = if (current == null) tones.textSecondary else MaterialTheme.colorScheme.onSurface, modifier = Modifier.weight(1f))
            Icon(if (open) Icons.Filled.ExpandLess else Icons.Filled.ExpandMore, null, tint = MaterialTheme.colorScheme.primary)
        }
        if (open || alwaysOpen) (options + ("" to "Keine Angabe")).forEachIndexed { index, (key, label) ->
            val none = key.isEmpty()
            val active = if (none) current == null else key == selected
            if (index > 0 || !alwaysOpen) RowDivider()
            Row(Modifier.fillMaxWidth().background(if (active && !none) tones.infoSoft else Color.Transparent)
                .selectable(active, role = Role.RadioButton) { focus.clearFocus(); open = false; onSelect(key.ifEmpty { null }) }
                .heightIn(min = 48.dp).padding(horizontal = 16.dp, vertical = 8.dp).testTag(if (none) "basicsNone-${field.key}" else "basicsOption-$key"),
                verticalAlignment = Alignment.CenterVertically) {
                Text(label, style = MaterialTheme.typography.bodyLarge, fontWeight = if (active) FontWeight.SemiBold else FontWeight.Normal,
                    color = if (none) tones.textSecondary else MaterialTheme.colorScheme.onSurface, modifier = Modifier.weight(1f).padding(end = 12.dp))
                Icon(if (active) Icons.Filled.CheckCircle else Icons.Filled.RadioButtonUnchecked, null, tint = if (active) MaterialTheme.colorScheme.primary else tones.fieldBorder)
            }
        }
    }
}

/** Zahl mit großem Minus und Plus (Schrittweite nach [BasicsGuide.stepSize]) und Ziffernfeld; Komma erlaubt. */
@Composable
private fun NumberStepper(field: FormField, value: Double?, onChange: (Double?) -> Unit) {
    var text by remember(field.key) { mutableStateOf(BasicsGuide.numberText(value)) }
    // Von außen geändert (Plus, Minus, Entwurf verworfen): Text nachziehen, beim Tippen nicht dazwischenfunken.
    LaunchedEffect(value) { if (text.replace(',', '.').toDoubleOrNull() != value) text = BasicsGuide.numberText(value) }
    val focus = LocalFocusManager.current
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        FilledTonalIconButton(onClick = { focus.clearFocus(); onChange(BasicsGuide.stepped(value, -1, field)) }, enabled = (value ?: 0.0) > 0.0,
            modifier = Modifier.size(56.dp).testTag("basicsMinus-${field.key}")) { Icon(Icons.Filled.Remove, "${field.label} verringern") }
        OutlinedTextField(text, { input ->
            val filtered = input.filter { it.isDigit() || (field.type == "number" && (it == ',' || it == '.')) }
            text = filtered
            onChange(filtered.replace(',', '.').toDoubleOrNull())
        }, singleLine = true, suffix = field.unit?.let { { Text(it) } }, textStyle = MaterialTheme.typography.titleLarge.copy(textAlign = TextAlign.Center),
            keyboardOptions = KeyboardOptions(keyboardType = if (field.type == "integer") KeyboardType.Number else KeyboardType.Decimal, imeAction = ImeAction.Done),
            modifier = Modifier.weight(1f).testTag("basicsNumber-${field.key}"))
        FilledTonalIconButton(onClick = { focus.clearFocus(); onChange(BasicsGuide.stepped(value, 1, field)) }, modifier = Modifier.size(56.dp).testTag("basicsPlus-${field.key}")) {
            Icon(Icons.Filled.Add, "${field.label} erhöhen")
        }
    }
}

/** Beteiligte: Kunde und Beteiligte mit Anruf (pflegt das Büro). */
@Composable
private fun PartiesStep(bauakteId: String) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val bauakte = remember(bauakteId) { session.service.bauakte(bauakteId) }
    val customer = remember(bauakteId) { session.service.contact(bauakte?.customerId) }
    val parties by session.local(bauakteId) { session.service.parties(bauakteId) }
    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        customer?.let { c ->
            PersonCard("Bauherr/Kunde", c.name, listOfNotNull(c.customerNumber, c.addressLine).joinToString(", "), c.phone, c.email,
                onOpen = { nav.push(Route.Customer(c.id)) }, context = context, hintTitle = "Notiz zum Kunden", hint = c.notes)
        }
        bauakte?.let { b -> if (b.siteContactName != null || b.siteNotesAndAccess != null) SiteContactCard(b, context) }
        parties.forEach { p ->
            PersonCard(p.role.label + if (p.isPrimary) ", Hauptansprechpartner" else "", p.name,
                listOfNotNull(p.company, p.addressLine).joinToString("\n").ifEmpty { null }, p.bestPhone, p.email, null, context, hint = p.note)
        }
        if (customer == null && parties.isEmpty()) Secondary("Noch keine Beteiligten erfasst.")
        Secondary("Beteiligte pflegt das Büro. Änderungen bitte dort melden.")
    }
}

/**
 * Einzelnes Feld schnell ändern (Tippen auf eine Zeile der Wichtigsten Angaben): dieselbe Eingabe wie in der geführten
 * Erfassung, Sichern speichert sofort (offline über den Abgleich). Von hier geht es auch in die geführte Erfassung.
 */
@Composable
fun QuickFieldDialog(bauakteId: String, field: FormField, onDismiss: () -> Unit) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val model = LocalModel.current
    val schema = remember { session.service.schema("bauakte") } ?: return
    @Suppress("DEPRECATION")
    val wide = currentWindowAdaptiveInfo().windowSizeClass.windowWidthSizeClass == WindowWidthSizeClass.EXPANDED
    val guide = remember(schema) { BasicsGuide(schema) }
    val lists = remember { session.service.valueLists() }
    val bauakte = remember(bauakteId) { session.service.bauakte(bauakteId) } ?: return
    var values by remember { mutableStateOf<Map<String, JsonElement>>(bauakte.project) }
    var error by remember { mutableStateOf<String?>(null) }
    val step = guide.stepContaining(field.key)
    // Felder „nur bei Ja“ und der Hinweis zur Anlieferung gehören zu diesem Feld.
    fun belongsTo(other: FormField) = other.showIf == field.key || (field.key == "semiTrailerAccess" && other.key == "semiTrailerNote")
    AlertDialog(onDismissRequest = onDismiss, modifier = Modifier.testTag("quickField"),
        title = { Text(field.label) },
        text = {
            // Felder „nur bei Ja“ direkt darunter, z. B. bei Fußbodenheizung „Ja“ die Art der Fußbodenheizung.
            val dependents = schema.fields.filter { belongsTo(it) && schema.isShown(it, values) }
            Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                BasicsFieldInput(field, guide, lists, values, bauakteId, { values = it }, null, isSingle = true)
                dependents.forEach { dependent -> BasicsFieldInput(dependent, guide, lists, values, null, { values = it }, null, offersNone = !dependent.required) }
                error?.let { Text(it, color = tones.danger, style = MaterialTheme.typography.bodyMedium) }
                Secondary("Wird gleich gespeichert und übertragen, sobald eine Verbindung besteht.")
                if (step != null) TextButton(onClick = { onDismiss(); nav.push(Route.Basics(bauakteId, step.raw)) },
                    modifier = Modifier.heightIn(min = 48.dp).testTag("quickFieldOpenGuide")) { Text("${step.title} Schritt für Schritt") }
            }
        },
        confirmButton = {
            TextButton(onClick = {
                val cleaned = schema.clearingHidden(values)
                if (field.required && BasicsGuide.isEmpty(schema.valueOf(field, cleaned))) {
                    error = "Bitte noch angeben: ${field.label}."
                    return@TextButton
                }
                val latest = session.service.bauakte(bauakteId)?.project ?: bauakte.project
                // Nur dieses Feld und seine Felder „nur bei Ja“ übernehmen (Fotos und andere Angaben könnten sich inzwischen geändert haben).
                val dependents = schema.fields.filter(::belongsTo)
                val merged = schema.clearingHidden((listOf(field) + dependents).fold<FormField, Map<String, JsonElement>>(latest) { acc, f -> BasicsGuide.setting(f, schema.valueOf(f, cleaned), acc) })
                if (BasicsDraft.normalized(merged) != BasicsDraft.normalized(latest)) {
                    session.service.updateBauakte(bauakteId, mapOf("project" to JsonObject(merged)))
                    model.message("${field.label} gespeichert.")
                }
                onDismiss()
            }, modifier = Modifier.testTag("quickFieldSave")) { Text("Sichern") }
        },
        dismissButton = { TextButton(onClick = onDismiss) { Text("Abbrechen") } })
}

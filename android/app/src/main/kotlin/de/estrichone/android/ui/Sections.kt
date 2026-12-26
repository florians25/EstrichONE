package de.estrichone.android.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.SheetValue
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import de.estrichone.core.BasicsDraft
import de.estrichone.core.BasicsGuide
import de.estrichone.core.BasicsStep
import de.estrichone.core.FormField
import de.estrichone.core.FreeText
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject

/** Abschnitt der Bauakte, der über „Bearbeiten“ allein geändert wird (wie iOS `BauakteSection`). */
enum class BauakteSection(val title: String) {
    KeyFacts("Wichtigste Angaben"),
    Conditions("Baustellenbedingungen"),
    SiteNotes(FreeText.SITE_NOTES_LABEL),
    Remarks(FreeText.REMARKS_LABEL);

    val isText: Boolean get() = this == SiteNotes || this == Remarks
}

/** Für Bildschirmfotos: Beispieltext im Abschnitt „Bemerkungen“ (erfundene Daten). */
object SectionPreset {
    var demo: Boolean = false
}

/**
 * Nur einen Abschnitt der Bauakte bearbeiten (Tippen auf „Bearbeiten“ am Abschnitt) als Blatt von unten: dieselben großen Eingaben
 * wie „Basisdaten erfassen“, oben Abbrechen und Sichern. Übernommen werden nur die Felder dieses Abschnitts in den aktuellen Stand der
 * Bauakte; gespeichert wird offline über den Abgleich.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SectionEditSheet(bauakteId: String, section: BauakteSection, onDismiss: () -> Unit) {
    var dirty by remember { mutableStateOf(false) }
    var confirmDiscard by remember { mutableStateOf(false) }
    val currentDirty by rememberUpdatedState(dirty)
    val state = rememberModalBottomSheetState(skipPartiallyExpanded = !section.isText,
        confirmValueChange = { value -> value != SheetValue.Hidden || !currentDirty.also { if (it) confirmDiscard = true } })
    ModalBottomSheet(onDismissRequest = { if (dirty) confirmDiscard = true else onDismiss() }, sheetState = state, containerColor = tones.canvas) {
        SectionEditor(bauakteId, section, onChanged = { dirty = it }, onCancel = { if (dirty) confirmDiscard = true else onDismiss() }, onDone = onDismiss)
    }
    if (confirmDiscard) {
        AlertDialog(onDismissRequest = { confirmDiscard = false },
            title = { Text("Änderungen verwerfen?") },
            confirmButton = { TextButton(onClick = { confirmDiscard = false; onDismiss() }) { Text("Verwerfen", color = tones.danger) } },
            dismissButton = { TextButton(onClick = { confirmDiscard = false }) { Text("Weiter bearbeiten") } })
    }
}

/** Inhalt des Blatts (auch für Bildschirmfotos ohne Blatt). */
@Composable
fun SectionEditor(bauakteId: String, section: BauakteSection, onChanged: (Boolean) -> Unit = {}, onCancel: () -> Unit, onDone: () -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val bauakte = remember(bauakteId) { session.service.bauakte(bauakteId) } ?: return
    val schema = remember { session.service.schema("bauakte") }
    val guide = remember(schema) { schema?.let(::BasicsGuide) }
    val lists = remember { session.service.valueLists() }
    val fields: List<FormField> = remember(guide) {
        when (section) {
            BauakteSection.KeyFacts -> schema?.keyFieldList().orEmpty()
            BauakteSection.Conditions -> guide?.groups(BasicsStep.Conditions)?.flatMap { it.fields }.orEmpty()
            else -> emptyList()
        }
    }
    val baseText = (if (section == BauakteSection.SiteNotes) bauakte.siteNotesAndAccess else bauakte.description) ?: ""
    var text by remember {
        mutableStateOf(if (SectionPreset.demo && section == BauakteSection.Remarks && baseText.isBlank())
            "Estrich im OG erst nach Freigabe des Trockenbaus. Kunde wünscht Rückruf am Vortag." else baseText)
    }
    var values by remember { mutableStateOf<Map<String, JsonElement>>(bauakte.project) }
    var error by remember { mutableStateOf<String?>(null) }

    /** Nur die Felder dieses Abschnitts (und ihre Fotos) in [base] übernehmen. */
    fun merged(base: Map<String, JsonElement>): Map<String, JsonElement> {
        var result = base
        for (field in fields) {
            result = BasicsGuide.setting(field, schema?.valueOf(field, values), result)
            field.photoKey?.let { key -> values[key]?.let { result = result + (key to it) } }
        }
        return schema?.clearingHidden(result) ?: result
    }
    val changed = if (section.isText) text.trim() != baseText.trim()
        else BasicsDraft.normalized(merged(bauakte.project)) != BasicsDraft.normalized(bauakte.project)
    SideEffect { onChanged(changed) }

    fun save() {
        val latest = session.service.bauakte(bauakteId) ?: bauakte
        val changes = mutableMapOf<String, Any?>()
        when (section) {
            BauakteSection.SiteNotes -> if (text.trim() != (latest.siteNotesAndAccess ?: "").trim()) {
                changes["siteNotes"] = text.take(FreeText.SITE_NOTES_MAX)
                // Älterer Server: Der noch getrennt gespeicherte Zugang steht jetzt in den Hinweisen, nichts doppelt.
                if (latest.legacySiteAccess != null) changes["project"] = JsonObject(latest.project + ("siteAccess" to JsonNull))
            }
            BauakteSection.Remarks -> if (text.trim() != (latest.description ?: "").trim()) changes["description"] = text.take(FreeText.REMARKS_MAX)
            else -> {
                val project = merged(latest.project)
                val missing = fields.filter { it.required && schema?.isShown(it, project) != false && BasicsGuide.isEmpty(schema?.valueOf(it, project)) }
                if (missing.isNotEmpty()) {
                    error = "Bitte noch angeben: ${missing.joinToString(", ") { it.label }}."
                    return
                }
                if (BasicsDraft.normalized(project) != BasicsDraft.normalized(latest.project)) changes["project"] = JsonObject(project)
            }
        }
        if (changes.isNotEmpty()) {
            session.service.updateBauakte(bauakteId, changes)
            model.message("${section.title} gespeichert. Übertragen wird, sobald eine Verbindung besteht.")
        }
        onDone()
    }

    Column(Modifier.fillMaxWidth().navigationBarsPadding().imePadding().testTag("sectionEditor-${section.name}")) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            TextButton(onClick = onCancel, modifier = Modifier.heightIn(min = 48.dp).testTag("sectionEditCancel")) { Text("Abbrechen") }
            Text(section.title, style = MaterialTheme.typography.titleMedium, textAlign = TextAlign.Center, modifier = Modifier.weight(1f))
            Button(onClick = { save() }, modifier = Modifier.heightIn(min = 48.dp).testTag("sectionEditSave")) { Text("Sichern") }
        }
        Column(Modifier.verticalScroll(rememberScrollState()).padding(horizontal = 20.dp, vertical = 12.dp).readable(),
            verticalArrangement = Arrangement.spacedBy(12.dp)) {
            error?.let { MessageBanner(de.estrichone.core.Feedback.error(it), onClose = { error = null }) }
            if (section.isText) {
                SectionCard(padding = PaddingValues(16.dp)) {
                    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        if (section == BauakteSection.SiteNotes) {
                            DictationField(text, { text = it.take(FreeText.SITE_NOTES_MAX) }, FreeText.SITE_NOTES_LABEL, minLines = 4)
                            Secondary(FreeText.SITE_NOTES_HELP)
                        } else {
                            bauakte.originNote?.let { OriginNoteRow(it) }
                            DictationField(text, { text = it.take(FreeText.REMARKS_MAX) }, FreeText.REMARKS_LABEL, minLines = 4)
                        }
                    }
                }
            } else if (guide == null) {
                Secondary("Formular noch nicht geladen. Bitte einmal mit Verbindung abgleichen.")
            } else {
                val shown = fields.filter { guide.schema.isShown(it, values) }
                if (shown.isEmpty()) Secondary("Für diesen Abschnitt sind im Formular Ihres Betriebs keine Felder vorgesehen.")
                else SectionCard(padding = PaddingValues(16.dp)) {
                    shown.forEachIndexed { index, field ->
                        if (index > 0) HorizontalDivider(Modifier.padding(vertical = 12.dp), color = tones.separator)
                        BasicsFieldInput(field, guide, lists, values, bauakteId, onChange = { values = it }, onCamera = null)
                    }
                }
            }
            Secondary("Wird gleich gespeichert und übertragen, sobald eine Verbindung besteht.")
        }
    }
}

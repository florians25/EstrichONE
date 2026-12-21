package de.estrichone.android.ui

import android.graphics.BitmapFactory
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.AddPhotoAlternate
import androidx.compose.material.icons.outlined.Edit
import androidx.compose.material.icons.outlined.FilterList
import androidx.compose.material.icons.outlined.PictureAsPdf
import androidx.compose.material.icons.outlined.PostAdd
import androidx.compose.material3.AssistChip
import androidx.compose.material3.Button
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import de.estrichone.android.support.Images
import de.estrichone.core.Dates
import de.estrichone.core.DiaryDetail
import de.estrichone.core.DiaryEntry
import de.estrichone.core.DiaryReportList
import de.estrichone.core.FreeText
import de.estrichone.core.amendDiary
import de.estrichone.core.updateDiary
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate

/** Namen der Verfasser (Verzeichnis), dazu der eigene. */
@Composable
internal fun rememberDiaryNames(): Map<String, String> {
    val session = LocalSession.current
    val people = rememberRefreshable("directory/users") { session.api.directory() }.value
    return remember(people) { people.orEmpty().associate { it.id.lowercase() to it.displayName } + (session.user.id.lowercase() to session.user.displayName) }
}

/** Telefon: Tagesbericht als Karte mit aussagekräftiger Vorschau; Antippen öffnet den ganzen Bericht. */
@Composable
internal fun DiaryPreviewCard(entry: DiaryEntry, author: String?, onClick: () -> Unit) {
    val session = LocalSession.current
    val first = remember(entry.id, entry.photoFileIds) { (entry.photoFileIds + entry.videoFileIds).firstNotNullOfOrNull { session.service.file(it) } }
    SectionCard(Modifier.clickable(onClickLabel = "Bericht öffnen", onClick = onClick).testTag("diaryPreview"), padding = PaddingValues(16.dp)) {
        Row {
            Column(Modifier.weight(1f)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(entry.day?.let { Dates.long(it) } ?: "", style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                    SyncMark(entry.syncState)
                }
                Secondary(author ?: DiaryReportList.UNKNOWN_AUTHOR, maxLines = 1)
                if (entry.journal.hasHindrance) {
                    Text(if (entry.journal.hindranceNotice) "Behinderung angezeigt" else "Behinderung oder Bedenken", color = tones.warning,
                        style = MaterialTheme.typography.labelLarge, modifier = Modifier.padding(top = 4.dp))
                }
                Text(DiaryDetail.activity(entry) ?: "Ohne Text", style = MaterialTheme.typography.bodyLarge, maxLines = 3, overflow = TextOverflow.Ellipsis,
                    color = if (DiaryDetail.activity(entry) == null) tones.textSecondary else MaterialTheme.colorScheme.onSurface,
                    modifier = Modifier.padding(top = 4.dp))
                DiaryDetail.previewFacts(entry)?.let { Secondary(it, Modifier.padding(top = 4.dp), maxLines = 1) }
                entry.journal.openTasks?.takeIf { it.isNotBlank() }?.let {
                    Text("Noch zu tun: ${FreeText.withoutBullets(it).lines().map { l -> l.trim() }.filter { l -> l.isNotEmpty() }.joinToString(" ")}", style = MaterialTheme.typography.bodySmall, color = tones.warning, maxLines = 2,
                        overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(top = 4.dp))
                }
            }
            if (first != null) Box(Modifier.padding(start = 12.dp)) { Thumbnail(first, session, 64.dp) { onClick() } }
        }
    }
}

/** Filter der Tagesberichte (Verfasser, Zeitraum) als Chips mit Menü. */
@Composable
internal fun DiaryFilterRow(filter: DiaryDetail.Filter, authors: List<DiaryDetail.Author>, myId: String, count: Int, total: Int,
                            onChange: (DiaryDetail.Filter) -> Unit) {
    var authorMenu by remember { mutableStateOf(false) }
    var periodMenu by remember { mutableStateOf(false) }
    Row(Modifier.fillMaxWidth().testTag("diaryFilter"), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        Box {
            val label = when (val a = filter.author) {
                null -> "Alle Verfasser"
                myId -> "Meine Berichte"
                else -> authors.firstOrNull { it.id == a }?.name ?: "Verfasser"
            }
            AssistChip(onClick = { authorMenu = true }, label = { Text(label) }, leadingIcon = { Icon(Icons.Outlined.FilterList, null, Modifier.size(18.dp)) },
                modifier = Modifier.heightIn(min = 48.dp))
            DropdownMenu(authorMenu, { authorMenu = false }) {
                DropdownMenuItem(text = { Text("Alle Verfasser") }, onClick = { authorMenu = false; onChange(filter.copy(author = null)) })
                DropdownMenuItem(text = { Text("Meine Berichte") }, onClick = { authorMenu = false; onChange(filter.copy(author = myId)) })
                authors.filter { it.id != myId }.forEach { a ->
                    DropdownMenuItem(text = { Text(a.name) }, onClick = { authorMenu = false; onChange(filter.copy(author = a.id)) })
                }
            }
        }
        Box {
            AssistChip(onClick = { periodMenu = true }, label = { Text(filter.period.title) }, modifier = Modifier.heightIn(min = 48.dp))
            DropdownMenu(periodMenu, { periodMenu = false }) {
                DiaryDetail.Period.entries.forEach { p ->
                    DropdownMenuItem(text = { Text(p.title) }, onClick = { periodMenu = false; onChange(filter.copy(period = p)) })
                }
            }
        }
        Spacer(Modifier.weight(1f))
        Secondary(if (filter.isActive) "$count von $total" else if (total == 1) "1 Bericht" else "$total Berichte", maxLines = 1)
    }
}

/**
 * Ganzer Tagesbericht: alle Angaben, Kurzfragen, Fotos und Videos (Antippen zeigt sie groß, Videos mit Ton), Unterschrift; dezent Wetter und
 * Materialeingang. Im Rahmen der Rechte: eigenen Bericht am selben Tag bearbeiten, Fotos und Notiz ergänzen; PDF des Tages teilen.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun DiaryEntryScreen(bauakteId: String, entryId: String) {
    val session = LocalSession.current
    val model = LocalModel.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val entries by session.local(bauakteId) { session.service.diary(bauakteId) }
    val entry = entries.firstOrNull { it.id.equals(entryId, ignoreCase = true) }
    val names = rememberDiaryNames()
    val permissions by session.permissions.collectAsState()
    val form = remember(bauakteId) { session.service.diaryForm((session.service.bauakte(bauakteId)?.project?.get("objectType") as? kotlinx.serialization.json.JsonPrimitive)?.content) }
    var editing by remember { mutableStateOf(false) }
    var amending by remember { mutableStateOf(false) }
    var loadingPdf by remember { mutableStateOf(false) }
    val signature by produceState<androidx.compose.ui.graphics.ImageBitmap?>(null, entry?.id, entry?.hasSignature) {
        value = if (entry?.hasSignature == true && entry.syncState == de.estrichone.core.SyncState.Synced) runCatching {
            withContext(Dispatchers.IO) { session.api.bytes("bauakten/$bauakteId/diary/${entry.id}/signature.png") }
                ?.let { BitmapFactory.decodeByteArray(it, 0, it.size)?.asImageBitmap() }
        }.getOrNull() else null
    }
    if (entry == null) {
        ScreenScaffold("Tagesbericht") { padding -> Secondary("Der Bericht ist auf diesem Gerät nicht verfügbar.", Modifier.padding(padding.content())) }
        return
    }
    val abilities = DiaryDetail.abilities(entry, session.user.id, "diary.write" in permissions || permissions.isEmpty(), "bauakten.edit_all" in permissions,
        LocalDate.now(Dates.zone))
    val openPdf = {
        scope.launch {
            loadingPdf = true
            runCatching { session.synchronize() }
            val day = entry.day?.toString()
            val pdf = runCatching { withContext(Dispatchers.IO) { session.api.bytes("bauakten/$bauakteId/diary/report.pdf", mapOf("from" to day, "to" to day)) } }.getOrNull()
            loadingPdf = false
            when {
                pdf == null -> model.error("Das PDF erstellt der Server. Bitte mit Verbindung erneut versuchen.")
                !de.estrichone.android.support.Links.open(context, pdf, "Tagesbericht $day.pdf", "application/pdf") -> model.error("Keine App zum Anzeigen von PDF gefunden.")
            }
        }
    }
    ScreenScaffold("Tagesbericht", subtitle = entry.day?.let { Dates.long(it) }, actions = {
        IconButton(onClick = { openPdf() }, enabled = !loadingPdf, modifier = Modifier.testTag("diaryEntryPdf")) { Icon(Icons.Outlined.PictureAsPdf, "Als PDF teilen") }
        if (abilities.edit) IconButton(onClick = { editing = true }, modifier = Modifier.testTag("diaryEntryEdit")) { Icon(Icons.Outlined.Edit, "Bericht bearbeiten") }
    }, floating = {
        if (abilities.amend) AddButton("Ergänzen") { amending = true }
    }) { padding ->
        LazyColumn(contentPadding = padding.content(), verticalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.readable().testTag("diaryEntry")) {
            item {
                SectionCard(padding = PaddingValues(16.dp)) {
                    Text(entry.authorUserId?.let { names[it] } ?: DiaryReportList.UNKNOWN_AUTHOR, style = MaterialTheme.typography.titleMedium)
                    entry.createdAt?.let { de.estrichone.core.ApiDate.parse(it) }?.let { Secondary("Erfasst ${Dates.dateTime(it)}") }
                    if (entry.journal.hasHindrance) {
                        Text(if (entry.journal.hindranceNotice) "Behinderungsanzeige" else "Behinderung oder Bedenken", color = tones.warning,
                            style = MaterialTheme.typography.labelLarge, modifier = Modifier.padding(top = 4.dp))
                    }
                    DiaryDetail.weatherText(entry)?.let { Secondary(it, Modifier.padding(top = 6.dp)) }
                }
            }
            val blocks = DiaryDetail.blocks(entry)
            items(blocks, key = { it.key }) { block ->
                SectionCard(padding = PaddingValues(16.dp)) {
                    Text(block.title, style = MaterialTheme.typography.labelLarge, color = if (block.isWarning) tones.warning else tones.textSecondary)
                    Text(block.text, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.padding(top = 4.dp))
                }
            }
            val answers = DiaryReportList.answers(entry.journal.values, form.questions)
            if (answers.isNotEmpty()) item(key = "answers") {
                SectionCard(padding = PaddingValues(16.dp)) {
                    Text("Kurzfragen und Werte", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                    answers.forEach { a ->
                        Row(Modifier.padding(top = 6.dp)) {
                            Text(a.question, Modifier.weight(1f))
                            Text(a.answer, fontWeight = FontWeight.SemiBold)
                        }
                    }
                }
            }
            val files = (entry.photoFileIds + entry.videoFileIds).mapNotNull { session.service.file(it) }
            if (files.isNotEmpty()) item(key = "media") {
                SectionCard(padding = PaddingValues(16.dp)) {
                    Text(DiaryReportList.mediaText(files.count { it.isPhoto }, files.count { it.isVideo }), style = MaterialTheme.typography.labelLarge,
                        color = tones.textSecondary)
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.padding(top = 8.dp)) {
                        files.forEach { file -> Thumbnail(file, session, 96.dp) { nav.push(Route.Photo(file.id)) } }
                    }
                }
            }
            DiaryDetail.deliveriesText(entry)?.let { text ->
                item(key = "deliveries") {
                    SectionCard(padding = PaddingValues(16.dp)) {
                        Text("Materialeingang", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                        Secondary(text, Modifier.padding(top = 4.dp))
                    }
                }
            }
            if (entry.hasSignature) item(key = "signature") {
                SectionCard(padding = PaddingValues(16.dp)) {
                    Text("Unterschrift", style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
                    signature?.let { Image(it, "Unterschrift", Modifier.fillMaxWidth().heightIn(max = 120.dp).padding(top = 6.dp)) }
                    Secondary(entry.signedByName ?: "Bauleitung")
                }
            }
            if (abilities.amend) item(key = "hint") {
                Secondary(if (abilities.edit) "Ihren Bericht können Sie heute noch ändern. Danach lässt er sich ergänzen."
                    else "Ergänzungen stehen mit Datum und Uhrzeit unter Anmerkungen.", Modifier.padding(horizontal = 4.dp))
            }
        }
    }
    if (editing) DiaryEditSheet(entry, onDismiss = { editing = false }) { changes ->
        runCatching { session.service.updateDiary(entry.id, changes) }
            .onSuccess { session.synchronizeNow(); model.message("Bericht gespeichert."); editing = false }
            .onFailure { model.error(it.message ?: "Der Bericht konnte nicht gespeichert werden.") }
    }
    if (amending) DiaryAmendSheet(bauakteId, entry, onDismiss = { amending = false }) { note, photos ->
        runCatching { session.service.amendDiary(entry, note, photos) }
            .onSuccess { session.synchronizeNow(); model.message("Bericht ergänzt."); amending = false }
            .onFailure { model.error(it.message ?: "Der Bericht konnte nicht ergänzt werden.") }
    }
}

/** Eigenen Bericht am selben Tag ändern (Büro und Bauleitung jederzeit): Text, Noch zu tun, Behinderungen, Anmerkungen. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun DiaryEditSheet(entry: DiaryEntry, onDismiss: () -> Unit, onSave: (Map<String, Any?>) -> Unit) {
    var text by remember { mutableStateOf(entry.text) }
    var openTasks by remember { mutableStateOf(entry.journal.openTasks.orEmpty()) }
    var hindrances by remember { mutableStateOf(entry.journal.hindrances.orEmpty()) }
    var remarks by remember { mutableStateOf(entry.journal.remarks.orEmpty()) }
    fun changes(): Map<String, Any?> {
        val result = mutableMapOf<String, Any?>()
        fun compare(key: String, new: String, old: String?) {
            val cleaned = new.trim().ifEmpty { null }
            if (cleaned != old?.trim()?.ifEmpty { null }) result[key] = if (key == "text") cleaned.orEmpty() else cleaned
        }
        compare("text", text, entry.text)
        compare("openTasks", openTasks, entry.journal.openTasks)
        compare("hindrances", hindrances, entry.journal.hindrances)
        compare("remarks", remarks, entry.journal.remarks)
        return result
    }
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = 24.dp).navigationBarsPadding().imePadding()
            .testTag("diaryEditSheet"), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text("Bericht bearbeiten", style = MaterialTheme.typography.titleLarge)
            DictationField(text, { text = it }, "Was wurde gemacht?", minLines = 4)
            DictationField(openTasks, { openTasks = it }, "Noch zu tun", minLines = 2)
            DictationField(hindrances, { hindrances = it }, "Behinderungen", minLines = 2)
            DictationField(remarks, { remarks = it }, "Anmerkungen", minLines = 2)
            Row(Modifier.fillMaxWidth().padding(bottom = 16.dp)) {
                Spacer(Modifier.weight(1f))
                TextButton(onClick = onDismiss) { Text("Abbrechen") }
                Button(onClick = { changes().let { if (it.isEmpty()) onDismiss() else onSave(it) } }, modifier = Modifier.padding(start = 8.dp).testTag("diaryEditSave")) {
                    Text("Speichern")
                }
            }
        }
    }
}

/** Nachtrag: kurze Notiz (mit Datum und Uhrzeit unter Anmerkungen) und Fotos aus der Galerie. */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
private fun DiaryAmendSheet(bauakteId: String, entry: DiaryEntry, onDismiss: () -> Unit, onSave: (String, List<String>) -> Unit) {
    val session = LocalSession.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var note by remember { mutableStateOf("") }
    var photos by remember { mutableStateOf(listOf<String>()) }
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(10)) { uris ->
        if (uris.isEmpty()) return@rememberLauncherForActivityResult
        scope.launch {
            val added = withContext(Dispatchers.IO) {
                uris.mapNotNull { uri -> runCatching { context.contentResolver.openInputStream(uri)?.use { it.readBytes() } }.getOrNull()?.let(Images::preparePhoto) }
                    .map { session.service.addFile(bauakteId, "photo", it, "Foto.jpg", "image/jpeg", caption = "Tagesbericht ${entry.day ?: ""}") }
                    .filter { it.isNotEmpty() }
            }
            photos = photos + added
        }
    }
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = 24.dp).navigationBarsPadding().imePadding()
            .testTag("diaryAmendSheet"), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text("Bericht ergänzen", style = MaterialTheme.typography.titleLarge)
            DictationField(note, { note = it.take(2000) }, "Was ist nachzutragen?", minLines = 3)
            Secondary("Wird mit Datum und Uhrzeit unter Anmerkungen angefügt.")
            if (photos.isNotEmpty()) FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                photos.mapNotNull { session.service.file(it) }.forEach { file -> Thumbnail(file, session, 72.dp) {} }
            }
            OutlinedButton(onClick = { picker.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly)) },
                modifier = Modifier.heightIn(min = 48.dp).testTag("diaryAmendPhotos")) {
                Icon(Icons.Outlined.AddPhotoAlternate, null)
                Spacer(Modifier.width(8.dp))
                Text(if (photos.isEmpty()) "Fotos hinzufügen" else "Weitere Fotos")
            }
            HorizontalDivider(color = tones.separator)
            Row(Modifier.fillMaxWidth().padding(bottom = 16.dp)) {
                Spacer(Modifier.weight(1f))
                TextButton(onClick = onDismiss) { Text("Abbrechen") }
                Button(onClick = { onSave(note, photos) }, enabled = note.isNotBlank() || photos.isNotEmpty(),
                    modifier = Modifier.padding(start = 8.dp).testTag("diaryAmendSave")) {
                    Icon(Icons.Outlined.PostAdd, null, Modifier.size(18.dp))
                    Spacer(Modifier.width(8.dp))
                    Text("Ergänzen")
                }
            }
        }
    }
}

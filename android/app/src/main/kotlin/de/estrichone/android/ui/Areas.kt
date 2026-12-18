package de.estrichone.android.ui

import androidx.compose.material.icons.outlined.Email
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.heading
import androidx.compose.material.icons.outlined.Info
import androidx.compose.material.icons.outlined.Slideshow
import androidx.compose.material.icons.filled.PlayCircle
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.outlined.Circle
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.DocumentScanner
import androidx.compose.material.icons.filled.Videocam
import androidx.compose.material.icons.outlined.ReportProblem
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Email
import androidx.compose.material.icons.automirrored.filled.FactCheck
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.filled.PhotoLibrary
import androidx.compose.material.icons.filled.PictureAsPdf
import androidx.compose.material.icons.filled.PushPin
import androidx.compose.material.icons.filled.Share
import androidx.compose.material.icons.filled.Thermostat
import androidx.compose.material.icons.filled.UploadFile
import androidx.compose.material.icons.filled.VerifiedUser
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.GridView
import androidx.compose.material.icons.automirrored.outlined.MenuBook
import androidx.compose.material.icons.outlined.PhotoLibrary
import androidx.compose.material.icons.outlined.PushPin
import androidx.compose.material.icons.automirrored.outlined.StickyNote2
import androidx.compose.material.icons.automirrored.outlined.Assignment
import androidx.compose.material.icons.outlined.Contacts
import androidx.compose.material3.Button
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExtendedFloatingActionButton
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.withLink
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.dp
import de.estrichone.android.support.Links
import de.estrichone.core.CheckResult
import de.estrichone.core.FeedbackKind
import de.estrichone.android.AppModel
import de.estrichone.android.Session
import androidx.compose.material.icons.outlined.DownloadForOffline
import androidx.compose.material.icons.filled.OfflinePin
import androidx.compose.material.icons.filled.Inventory2
import de.estrichone.core.FileItem
import de.estrichone.core.ApiException
import de.estrichone.core.ArchivedFiles
import de.estrichone.core.Dates
import de.estrichone.core.DiaryWeather
import de.estrichone.core.DocumentCategory
import de.estrichone.core.FormField
import de.estrichone.core.SiteNote
import de.estrichone.core.WorkItemKind
import de.estrichone.core.display
import de.estrichone.core.formatNumber
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull
import java.time.Instant
import androidx.compose.material3.TextButton
import androidx.compose.ui.platform.testTag
import de.estrichone.core.InitialInspection
import androidx.compose.material.icons.filled.DoNotDisturbOn
import androidx.compose.material.icons.filled.CalendarMonth
import de.estrichone.core.InitialInspectionOverview
import de.estrichone.core.InitialInspectionStatus
import de.estrichone.core.PlannedJob
import java.time.LocalDate

/** Bauakte nur ansehen (nicht zugeteilt): keine Erfassen- und Bearbeiten-Knöpfe. */
val LocalViewOnly = androidx.compose.runtime.staticCompositionLocalOf { false }

@Composable
fun AreaScreen(bauakteId: String, area: AreaKind) {
    val session = LocalSession.current
    val revision by session.store.revision.collectAsState()
    val viewOnly = remember(revision, bauakteId) { session.store.isViewOnly(bauakteId) }
    androidx.compose.runtime.CompositionLocalProvider(LocalViewOnly provides viewOnly) { AreaContent(bauakteId, area) }
}

@Composable
private fun AreaContent(bauakteId: String, area: AreaKind) {
    when (area) {
        AreaKind.Notes -> NotesArea(bauakteId)
        AreaKind.Photos -> PhotosArea(bauakteId)
        AreaKind.Documents -> DocumentsArea(bauakteId)
        AreaKind.Tasks -> TasksArea(bauakteId)
        AreaKind.Diary -> DiaryArea(bauakteId)
        AreaKind.InitialInspection -> InitialInspectionArea(bauakteId)
        AreaKind.Protocols -> ProtocolsArea(bauakteId)
        AreaKind.Rooms -> RoomsArea(bauakteId)
        AreaKind.Contacts -> ContactsArea(bauakteId)
        AreaKind.Project -> BasicsScreen(bauakteId, null)
    }
}

@Composable
private fun AddButton(text: String, onClick: () -> Unit) {
    if (LocalViewOnly.current) return
    ExtendedFloatingActionButton(onClick = onClick, icon = { Icon(Icons.Filled.Add, null) }, text = { Text(text) })
}

@Composable
private fun NotesArea(id: String) {
    val session = LocalSession.current
    var adding by remember { mutableStateOf(false) }
    var deleting by remember { mutableStateOf<SiteNote?>(null) }
    val notes by session.local(id) { session.service.notes(id) }
    ScreenScaffold(AreaKind.Notes.title, floating = { AddButton("Notiz") { adding = true } }) { padding ->
        LazyColumn(contentPadding = padding.content(), verticalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.readable()) {
            if (notes.isEmpty()) item { EmptyState(Icons.AutoMirrored.Outlined.StickyNote2, "Noch keine Notizen", "Hinweise für alle, die auf der Baustelle arbeiten.") }
            items(notes, key = { it.id }) { note ->
                SectionCard(padding = PaddingValues(16.dp)) {
                    Row(verticalAlignment = Alignment.Top) {
                        Column(Modifier.weight(1f)) {
                            if (note.isPinned) Pill("Angeheftet", MaterialTheme.colorScheme.primary, tones.infoSoft, Icons.Filled.PushPin, Modifier.padding(bottom = 6.dp))
                            Text(note.text, style = MaterialTheme.typography.bodyLarge)
                            Row(Modifier.padding(top = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                                Secondary(note.createdAt?.let { Dates.ago(it) } ?: "")
                                Spacer(Modifier.width(6.dp))
                                SyncMark(note.syncState)
                            }
                        }
                        if (note.authorUserId == session.user.id && !LocalViewOnly.current) {
                            IconButton(onClick = { session.service.setNotePinned(note, !note.isPinned) }) {
                                Icon(if (note.isPinned) Icons.Filled.PushPin else Icons.Outlined.PushPin, if (note.isPinned) "Lösen" else "Anheften")
                            }
                            IconButton(onClick = { deleting = note }) { Icon(Icons.Filled.Delete, "Löschen", tint = tones.textSecondary) }
                        }
                    }
                }
            }
        }
    }
    if (adding) NoteSheet(id) { adding = false }
    deleting?.let { note ->
        ConfirmDialog("Notiz löschen?", "Die Notiz wird für alle entfernt.", "Löschen", { session.service.deleteNote(note) }, { deleting = null })
    }
}

@Composable
private fun PhotosArea(id: String) {
    val model = LocalModel.current
    val session = LocalSession.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var gallery by remember { mutableStateOf(false) }
    var video by remember { mutableStateOf(false) }
    // Auswahl zum Teilen mehrerer Fotos und Videos (lange drücken startet sie).
    var selected by remember { mutableStateOf<Set<String>>(emptySet()) }
    var sharing by remember { mutableStateOf<String?>(null) }
    val photos by session.local(id) { session.service.photos(id) }
    val selecting = selected.isNotEmpty()
    fun shareSelected() = scope.launch {
        val files = photos.filter { it.id in selected }
        val loaded = files.mapIndexedNotNull { index, file ->
            val text = if (file.isArchived) ArchivedFiles.LOADING_TEXT else "Wird vorbereitet …"
            sharing = if (files.size > 1) "$text ${index + 1} von ${files.size}" else text
            session.content(file)?.let { Triple(it, file.shareName, file.shareMime) }
        }
        sharing = null
        val missing = files.size - loaded.size
        if (missing > 0) model.message(if (files.any { it.isArchived }) "$missing Datei(en) konnten nicht geladen werden. Archivierte Dateien brauchen den Archivserver, bitte später erneut versuchen."
            else "$missing Datei(en) noch nicht übertragen und daher nicht verfügbar.", FeedbackKind.Warning)
        if (loaded.isNotEmpty() && Links.shareAll(context, loaded)) selected = emptySet()
    }
    ScreenScaffold(if (selecting) "${selected.size} ausgewählt" else AreaKind.Photos.title, actions = {
        if (selecting) {
            IconButton(onClick = { shareSelected() }, enabled = sharing == null) { Icon(Icons.Filled.Share, "Auswahl teilen") }
            IconButton(onClick = { selected = emptySet() }) { Icon(Icons.Filled.Close, "Auswahl beenden") }
        } else {
            if (photos.any { it.isPhoto }) IconButton(onClick = { nav.customerView = CustomerView.Photos(id) }) { Icon(Icons.Outlined.Slideshow, "Kundenansicht: Fotos im Vollbild zeigen") }
            IconButton(onClick = { gallery = true }) { Icon(Icons.Filled.PhotoLibrary, "Aus Galerie") }
            IconButton(onClick = { video = true }) { Icon(Icons.Filled.Videocam, "Video aufnehmen") }
        }
    }, floating = {
        if (!selecting) ExtendedFloatingActionButton(onClick = { nav.push(Route.Camera(id)) }, icon = { Icon(Icons.Filled.PhotoCamera, null) }, text = { Text("Foto") })
    }) { padding ->
        if (photos.isEmpty()) {
            EmptyState(Icons.Outlined.PhotoLibrary, "Noch keine Fotos", "Fotos werden sofort auf dem Gerät gespeichert und im Hintergrund übertragen.",
                Modifier.padding(padding))
        } else {
            val groups = photos.groupBy { it.time?.atZone(Dates.zone)?.toLocalDate() }
            LazyVerticalGrid(GridCells.Adaptive(112.dp), contentPadding = padding.content(), horizontalArrangement = Arrangement.spacedBy(6.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)) {
                item(span = { androidx.compose.foundation.lazy.grid.GridItemSpan(maxLineSpan) }) {
                    Secondary(sharing ?: if (selecting) "Weitere durch Tippen auswählen. Teilen über das Symbol oben rechts, auch Videos."
                        else "Lange drücken, um mehrere Fotos oder Videos auszuwählen und zu teilen.", Modifier.padding(start = 4.dp))
                }
                groups.forEach { (day, list) ->
                    item(span = { androidx.compose.foundation.lazy.grid.GridItemSpan(maxLineSpan) }) {
                        GroupLabel(day?.let { "${Dates.relativeDay(it)} (${list.size})" } ?: "Ohne Datum", Modifier.padding(start = 4.dp))
                    }
                    items(list, key = { it.id }) { file ->
                        val isSelected = file.id in selected
                        Box(Modifier.fillMaxWidth().aspectRatio(1f)) {
                            Thumbnail(file, session, 200.dp, Modifier.fillMaxSize(),
                                onLongClick = { selected = selected + file.id }) {
                                if (selecting) selected = if (isSelected) selected - file.id else selected + file.id else nav.push(Route.Photo(file.id))
                            }
                            if (selecting) {
                                Icon(if (isSelected) Icons.Filled.CheckCircle else Icons.Outlined.Circle, if (isSelected) "Ausgewählt" else "Nicht ausgewählt",
                                    tint = if (isSelected) MaterialTheme.colorScheme.primary else Color.White,
                                    modifier = Modifier.align(Alignment.TopStart).padding(6.dp).size(26.dp).clip(CircleShape)
                                        .background(if (isSelected) Color.White else Color.Black.copy(alpha = 0.3f)))
                            }
                        }
                    }
                }
            }
        }
    }
    if (gallery) GalleryImport(id) { gallery = false }
    if (video) VideoCapture(id) { video = false }
}

/** Großansicht eines Fotos mit Beschriftung, Teilen und Löschen. */
@Composable
fun PhotoScreen(fileId: String) {
    val model = LocalModel.current
    val session = LocalSession.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val file by session.local(fileId) { session.service.file(fileId) }
    var caption by remember(file?.caption) { mutableStateOf(file?.caption ?: "") }
    var deleting by remember { mutableStateOf(false) }
    var loading by remember { mutableStateOf<String?>(null) }
    var playing by remember { mutableStateOf<java.io.File?>(null) }
    playing?.let { VideoPlayerDialog(it) { playing = null } }
    val f = file ?: run { ScreenScaffold("Foto") { EmptyState(Icons.Outlined.PhotoLibrary, "Foto nicht gefunden", null, Modifier.padding(it)) }; return }
    val bitmap by produceState<android.graphics.Bitmap?>(null, fileId) { value = session.thumbnail(f, 1600) }
    val editable = remember(f) { (f.entity.data["bauakteId"] as? JsonPrimitive)?.content?.let { session.service.canEdit(it) } ?: true }
    ScreenScaffold(f.displayName, actions = {
        val site = f.bauakteId
        if (f.isPhoto && site != null) {
            IconButton(onClick = { nav.customerView = CustomerView.Photos(site, f.id) }) { Icon(Icons.Outlined.Slideshow, "Kundenansicht: im Vollbild zeigen") }
        }
        IconButton(onClick = {
            scope.launch {
                loading = ArchivedFiles.loadingText(f, if (f.isVideo) "Video wird vorbereitet …" else "Wird vorbereitet …")
                val bytes = loadForOpening(session, model, f)
                loading = null
                if (bytes != null) Links.share(context, bytes, f.shareName, f.shareMime)
            }
        }, enabled = loading == null) {
            Icon(Icons.Filled.Share, if (f.isVideo) "Video teilen" else "Teilen")
        }
        if (editable && (f.entity.data["uploadedByUserId"] == null || (f.entity.data["uploadedByUserId"] as? JsonPrimitive)?.content == session.user.id)) {
            IconButton(onClick = { deleting = true }) { Icon(Icons.Filled.Delete, "Löschen") }
        }
    }) { padding ->
        Column(Modifier.padding(padding).verticalScroll(rememberScrollState()).padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Box(Modifier.fillMaxWidth().aspectRatio(4f / 3f).clip(RoundedCornerShape(18.dp)).background(Color.Black), contentAlignment = Alignment.Center) {
                bitmap?.let { Image(it.asImageBitmap(), f.displayName, contentScale = ContentScale.Fit, modifier = Modifier.fillMaxSize()) }
                    ?: if (f.isVideo) Icon(Icons.Filled.Videocam, null, tint = Color.White.copy(alpha = 0.5f), modifier = Modifier.size(56.dp))
                    else androidx.compose.material3.CircularProgressIndicator()
                if (f.isVideo) {
                    // Video in der App mit Ton abspielen (echte Datei mit Videoendung im Cache).
                    IconButton(onClick = {
                        scope.launch {
                            loading = ArchivedFiles.loadingText(f, "Video wird geladen …")
                            val bytes = loadForOpening(session, model, f)
                            loading = null
                            if (bytes != null) playing = withContext(Dispatchers.IO) { cacheVideo(context, bytes, f.shareName) }
                        }
                    }, modifier = Modifier.size(72.dp)) {
                        Icon(Icons.Filled.PlayCircle, "Video abspielen", tint = Color.White, modifier = Modifier.size(64.dp))
                    }
                }
                loading?.let {
                    Row(Modifier.align(Alignment.BottomCenter).padding(12.dp).clip(RoundedCornerShape(50)).background(Color.Black.copy(alpha = 0.6f))
                        .padding(horizontal = 12.dp, vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
                        androidx.compose.material3.CircularProgressIndicator(Modifier.size(16.dp), color = Color.White, strokeWidth = 2.dp)
                        Spacer(Modifier.width(8.dp))
                        Text(it, color = Color.White, style = MaterialTheme.typography.labelLarge)
                    }
                }
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                Secondary(listOfNotNull(f.time?.let { Dates.dateTime(it) }, if (f.isStoredOnServer) "übertragen" else "wird übertragen",
                    ArchivedFiles.detail(f)).joinToString(", "), Modifier.weight(1f))
                SyncMark(f.syncState)
            }
            OutlinedTextField(caption, { caption = it }, label = { Text("Beschriftung") }, modifier = Modifier.fillMaxWidth(),
                trailingIcon = { DictationButton { caption = appendDictation(caption, it) } })
            Button(onClick = { session.service.updateFile(f, caption, f.category); nav.back() }, enabled = editable && caption != (f.caption ?: ""),
                modifier = Modifier.fillMaxWidth()) { Text("Beschriftung speichern") }
        }
    }
    if (deleting) ConfirmDialog("Foto löschen?", "Das Foto wird aus der Bauakte entfernt.", "Löschen", { session.service.deleteFile(f); nav.back() }, { deleting = false })
}

@Composable
private fun DocumentsArea(id: String) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    var importing by remember { mutableStateOf(false) }
    // Datei, die gerade geladen wird (Öffnen oder „Offline verfügbar machen“).
    var loading by remember { mutableStateOf<String?>(null) }
    val documents by session.local(id) { session.service.documents(id) }
    val keptOffline by session.offlineManual.collectAsState()
    val permissions by session.permissions.collectAsState()
    val canMail = de.estrichone.core.CustomerMailDraft.PERMISSION in permissions
    // Dokument für „Per E-Mail senden“ (Schlüssel `file:{id}`).
    var mailing by remember { mutableStateOf<String?>(null) }
    fun open(file: FileItem) {
        if (loading != null) return
        scope.launch {
            loading = file.id
            val bytes = loadForOpening(session, model, file) { open(file) }
            loading = null
            if (bytes != null && !Links.open(context, bytes, file.originalName.ifBlank { "Dokument.pdf" }, file.contentType)) {
                model.error("Keine App zum Öffnen dieses Dokuments gefunden.")
            }
        }
    }
    fun keepOffline(file: FileItem) {
        if (loading != null) return
        scope.launch {
            loading = file.id
            try {
                session.keepOffline(file)
                model.message(ArchivedFiles.MADE_AVAILABLE_OFFLINE)
            } catch (e: ApiException) {
                model.show(ArchivedFiles.feedback(e, file)) { keepOffline(file) }
            } finally {
                loading = null
            }
        }
    }
    ScreenScaffold(AreaKind.Documents.title, actions = {
        IconButton(onClick = { nav.push(Route.Camera(id, scan = true)) }) { Icon(Icons.Filled.DocumentScanner, "Scannen") }
    }, floating = {
        ExtendedFloatingActionButton(onClick = { importing = true }, icon = { Icon(Icons.Filled.UploadFile, null) }, text = { Text("Datei") })
    }) { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            if (documents.isEmpty()) item { EmptyState(Icons.Outlined.Description, "Keine Dokumente", "Lieferscheine, Pläne und Protokolle scannen oder als Datei ablegen.") }
            documents.groupBy { it.category ?: DocumentCategory.Other }.toSortedMap(compareBy { it.ordinal }).forEach { (category, list) ->
                item { GroupLabel("${category.title} (${list.size})") }
                item {
                    SectionCard {
                        list.forEachIndexed { index, file ->
                            if (index > 0) RowDivider()
                            val kept = file.id.lowercase() in keptOffline
                            val isLoading = loading == file.id
                            RowItem(file.displayName, icon = if (file.isArchived) Icons.Filled.Inventory2 else Icons.Filled.PictureAsPdf,
                                iconTint = if (file.isArchived) tones.textSecondary else tones.danger,
                                iconBackground = if (file.isArchived) tones.fill else tones.dangerSoft,
                                modifier = Modifier.testTag("document-${file.displayName}"),
                                subtitle = if (isLoading && file.isArchived) ArchivedFiles.LOADING_TEXT
                                    else listOfNotNull(file.time?.let { Dates.ago(it) }, "${(file.sizeBytes / 1024).coerceAtLeast(1)} KB",
                                        ArchivedFiles.detail(file, kept)).joinToString(", "),
                                onClick = { open(file) }, trailing = {
                                    when {
                                        isLoading -> androidx.compose.material3.CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
                                        // Archivierte Dateien werden nicht automatisch vorab geladen, auf Wunsch aber einzeln.
                                        file.isArchived && kept -> IconButton(onClick = { scope.launch { session.releaseOffline(file) } }) {
                                            Icon(Icons.Filled.OfflinePin, ArchivedFiles.REMOVE_OFFLINE, tint = tones.success)
                                        }
                                        file.isArchived -> IconButton(onClick = { keepOffline(file) }) {
                                            Icon(Icons.Outlined.DownloadForOffline, ArchivedFiles.MAKE_AVAILABLE_OFFLINE)
                                        }
                                        // Übertragene Dokumente: per E-Mail an Kunde oder Beteiligte (nur online).
                                        canMail && file.syncState == de.estrichone.core.SyncState.Synced ->
                                            IconButton(onClick = { mailing = "file:${file.id.lowercase()}" }, modifier = Modifier.testTag("mail-${file.displayName}")) {
                                                Icon(Icons.Outlined.Email, "Per E-Mail senden")
                                            }
                                        else -> SyncMark(file.syncState)
                                    }
                                })
                        }
                    }
                }
            }
        }
    }
    if (importing) DocumentImport(id) { importing = false }
    mailing?.let { key -> CustomerMailSheet(id, key) { mailing = null } }
}

/**
 * Datei zum Öffnen oder Teilen laden. Schlägt es fehl, erscheint eine verständliche Meldung oben im Banner (z. B.
 * Archivserver nicht erreichbar, mit „Erneut versuchen“) und das Ergebnis ist `null`.
 */
internal suspend fun loadForOpening(session: Session, model: AppModel, file: FileItem, retry: (() -> Unit)? = null): ByteArray? =
    try {
        session.open(file)
    } catch (e: ApiException) {
        model.show(if (e.code == "NOT_UPLOADED") de.estrichone.core.Feedback(FeedbackKind.Warning, "Noch nicht verfügbar, die Übertragung steht aus.")
            else ArchivedFiles.feedback(e, file), retry)
        null
    }

@Composable
private fun TasksArea(id: String) {
    val session = LocalSession.current
    var adding by remember { mutableStateOf<WorkItemKind?>(null) }
    var showDone by remember { mutableStateOf(false) }
    val tasks by session.local(id) { session.service.tasks(id) }
    val visible = tasks.filter { showDone || it.isOpen }
    ScreenScaffold(AreaKind.Tasks.title, actions = {
        IconButton(onClick = { adding = WorkItemKind.Defect }) { Icon(Icons.Outlined.ReportProblem, "Mangel melden") }
    }, floating = { AddButton("Aufgabe") { adding = WorkItemKind.Task } }) { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            item {
                Row(Modifier.padding(bottom = 8.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    FilterChip(!showDone, { showDone = false }, label = { Text("Offen (${tasks.count { it.isOpen }})") })
                    FilterChip(showDone, { showDone = true }, label = { Text("Alle (${tasks.size})") })
                }
            }
            if (visible.isEmpty()) item { EmptyState(Icons.AutoMirrored.Outlined.Assignment, "Keine offenen Aufgaben", "Offene Aufgaben und Mängel erscheinen hier.") }
            else item {
                SectionCard { visible.forEachIndexed { index, task -> if (index > 0) RowDivider(56.dp); TaskRow(task, session, task.description) } }
            }
        }
    }
    adding?.let { kind -> TaskSheet(id, kind) { adding = null } }
}

@Composable
private fun DiaryArea(id: String) {
    val session = LocalSession.current
    var adding by remember { mutableStateOf(false) }
    var printing by remember { mutableStateOf(false) }
    val entries by session.local(id) { session.service.diary(id) }
    val form = remember(id) { session.service.diaryForm((session.service.bauakte(id)?.project?.get("objectType") as? JsonPrimitive)?.content) }
    val tablet = isTabletLayout()
    ScreenScaffold(AreaKind.Diary.title, actions = {
        if (entries.isNotEmpty()) TextButton(onClick = { printing = true }, modifier = Modifier.testTag("diaryPrint")) { Text("Bericht") }
    }, floating = { AddButton("Eintrag") { adding = true } }) { padding ->
        LazyColumn(contentPadding = padding.content(), verticalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.readable()) {
            if (entries.isEmpty()) item { EmptyState(Icons.AutoMirrored.Outlined.MenuBook, "Noch kein Bautagebuch", "Ein Tagesbericht je Einsatz: was gemacht wurde, was noch zu tun ist, Fotos.") }
            // Tablet: Tagesberichte als Liste mit Spalten, Antippen klappt den Bericht auf (TabletStart.kt).
            if (tablet && entries.isNotEmpty()) item(key = "reportTable") { DiaryReportTable(id, entries, form) }
            else items(entries, key = { it.id }) { entry ->
                SectionCard(padding = PaddingValues(16.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(entry.day?.let { Dates.long(it) } ?: "", style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                        SyncMark(entry.syncState)
                    }
                    val facts = diaryFacts(entry, form)
                    if (facts.isNotEmpty()) Secondary(facts.joinToString(", "), Modifier.padding(top = 2.dp, bottom = 6.dp))
                    if (entry.journal.hasHindrance) {
                        Text(if (entry.journal.hindranceNotice) "Behinderung angezeigt" else "Behinderung oder Bedenken", color = tones.warning,
                            style = MaterialTheme.typography.labelLarge, modifier = Modifier.padding(bottom = 4.dp))
                    }
                    if (entry.text.isNotBlank()) Text(entry.text, style = MaterialTheme.typography.bodyLarge)
                    entry.journal.openTasks?.takeIf { it.isNotBlank() }?.let {
                        Text("Noch zu tun", style = MaterialTheme.typography.labelLarge, color = tones.warning, modifier = Modifier.padding(top = 6.dp))
                        Text(it, style = MaterialTheme.typography.bodyMedium)
                    }
                    entry.journal.remarks?.takeIf { it.isNotBlank() }?.let {
                        Secondary("Anmerkungen: $it", Modifier.padding(top = 4.dp))
                    }
                    entry.journal.work.takeIf { it.isNotEmpty() }?.let { work ->
                        Secondary("Leistungen: " + work.joinToString(", ") { w -> listOfNotNull(w.room, w.areaSquareMeters?.let { "${de.estrichone.core.formatNumber(it)} m²" }).joinToString(" ") },
                            Modifier.padding(top = 4.dp))
                    }
                    if (entry.hasSignature) Secondary("Unterschrieben${entry.signedByName?.let { " von $it" } ?: ""}", Modifier.padding(top = 4.dp))
                    DiaryEntryMedia(entry)
                }
            }
        }
    }
    if (adding) DiarySheet(id) { adding = false }
    if (printing) DiaryReportSheet(id) { printing = false }
}

/** Fotos und Videos eines Tagebucheintrags als Vorschaubilder (Videos mit Länge); Antippen öffnet die Ansicht. */
@OptIn(androidx.compose.foundation.layout.ExperimentalLayoutApi::class)
@Composable
private fun DiaryEntryMedia(entry: de.estrichone.core.DiaryEntry) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val files = (entry.photoFileIds + entry.videoFileIds).mapNotNull { session.service.file(it) }
    if (files.isEmpty()) return
    androidx.compose.foundation.layout.FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp),
        modifier = Modifier.padding(top = 10.dp)) {
        files.forEach { file ->
            Box {
                Thumbnail(file, session, 72.dp) { nav.push(Route.Photo(file.id)) }
                de.estrichone.core.videoLength(file.durationSeconds)?.let { length ->
                    Text(length, color = androidx.compose.ui.graphics.Color.White, style = MaterialTheme.typography.labelSmall,
                        modifier = Modifier.align(Alignment.BottomStart).padding(5.dp)
                            .background(androidx.compose.ui.graphics.Color.Black.copy(alpha = 0.6f), RoundedCornerShape(6.dp)).padding(horizontal = 5.dp, vertical = 1.dp))
                }
            }
        }
    }
}

/**
 * Bereich „Erstbegehung“ wie der Reiter „Erstbegehung“ der Dokumentation im Büro: Status (offen, geplant, durchgeführt,
 * nicht erforderlich), Termin aus der Planung, Durchführen bzw. Vermerk, alle Protokolle, Fotos und abgelegte Protokoll-PDFs.
 */
@Composable
private fun InitialInspectionArea(id: String) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val inspections by session.local(id) { session.service.inspections(id) }
    val bauakte by session.local(id) { session.service.bauakte(id) }
    val photos by session.local(id) { session.service.photos(id) }
    val documents by session.local(id) { session.service.documents(id).filter { InitialInspectionOverview.isProtocolDocument(it) } }
    val jobs by produceState<List<PlannedJob>>(emptyList(), id) { value = session.weekPlan()?.assignments.orEmpty() }
    var waiving by remember { mutableStateOf(false) }
    val canWaive = canWaiveInitialInspection(session)
    val b = bauakte
    val overview = b?.let { InitialInspectionOverview(it, inspections, jobs, LocalDate.now(Dates.zone).toString()) }
    val pending = overview?.status == InitialInspectionStatus.Open || overview?.status == InitialInspectionStatus.Planned
    val palette = tones
    val (tint, soft) = when (overview?.status) {
        InitialInspectionStatus.Planned -> palette.info to palette.infoSoft
        InitialInspectionStatus.Done -> palette.success to palette.successSoft
        InitialInspectionStatus.Waived -> palette.textSecondary to palette.fillStrong
        else -> palette.warning to palette.warningSoft
    }
    ScreenScaffold(AreaKind.InitialInspection.title, floating = {
        if (pending) AddButton("Durchführen") { nav.push(Route.Inspection(id, null)) }
    }) { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            if (b == null || overview == null) return@LazyColumn
            item { GroupLabel("Status") }
            item {
                SectionCard {
                    RowItem(overview.status.title, modifier = Modifier.testTag("initialInspectionStatus"), icon = Icons.AutoMirrored.Filled.FactCheck,
                        iconTint = tint, iconBackground = soft,
                        subtitle = overview.protocols.firstOrNull()?.performedAt?.let { "Durchgeführt am ${Dates.dateTime(it)}" })
                    RowDivider()
                    RowItem("Termin", modifier = Modifier.testTag("initialInspectionAppointment"), icon = Icons.Filled.CalendarMonth,
                        subtitle = overview.appointment?.let { InitialInspectionOverview.appointmentText(it) } ?: "nicht geplant (Termine plant das Büro)")
                }
            }
            when (overview.status) {
                InitialInspectionStatus.Waived -> item { InitialInspectionWaiverCard(session, b) }
                InitialInspectionStatus.Open, InitialInspectionStatus.Planned -> if (canWaive) {
                    item {
                        TextButton(onClick = { waiving = true }, modifier = Modifier.padding(top = 4.dp).testTag("waiveInitialInspectionButton")) {
                            Icon(Icons.Filled.DoNotDisturbOn, null)
                            Spacer(Modifier.width(8.dp))
                            Text(InitialInspection.WAIVE_BUTTON)
                        }
                    }
                }
                InitialInspectionStatus.Done -> Unit
            }
            if (overview.protocols.isNotEmpty()) {
                item { GroupLabel("Protokolle (${overview.protocols.size})") }
                item {
                    SectionCard {
                        overview.protocols.forEachIndexed { index, i ->
                            if (index > 0) RowDivider()
                            RowItem(i.title, icon = Icons.AutoMirrored.Filled.FactCheck,
                                iconTint = if (i.defects > 0) tones.warning else tones.success,
                                iconBackground = if (i.defects > 0) tones.warningSoft else tones.successSoft,
                                subtitle = (listOfNotNull(i.performedAt?.let { Dates.dateTime(it) }) +
                                    listOfNotNull(if (i.notRequired) "nicht erforderlich" else null, if (i.defects > 0) "${i.defects} Mangel" else "ohne Mängel")).joinToString(", "),
                                showChevron = true, onClick = { nav.push(Route.Inspection(id, i.id)) }, trailing = { SyncMark(i.syncState) })
                        }
                    }
                }
            }
            val shown = photos.filter { it.id in overview.photoIds }
            if (shown.isNotEmpty() || documents.isNotEmpty()) {
                item { GroupLabel("Fotos und Dokumente (${shown.size + documents.size})") }
                item {
                    SectionCard {
                        shown.forEachIndexed { index, photo ->
                            if (index > 0) RowDivider()
                            RowItem(photo.caption ?: "Foto", icon = Icons.Filled.PhotoCamera,
                                subtitle = photo.time?.let { Dates.ago(it) }, showChevron = true, onClick = { nav.push(Route.Photo(photo.id)) })
                        }
                        documents.forEachIndexed { index, file ->
                            if (index > 0 || shown.isNotEmpty()) RowDivider()
                            RowItem(file.displayName, icon = Icons.Filled.PictureAsPdf, iconTint = tones.danger, iconBackground = tones.dangerSoft,
                                subtitle = file.time?.let { Dates.ago(it) },
                                onClick = {
                                    scope.launch {
                                        val bytes = loadForOpening(session, model, file)
                                        if (bytes != null && !Links.open(context, bytes, file.originalName.ifBlank { "Erstbegehungsprotokoll.pdf" }, file.contentType)) {
                                            model.error("Keine App zum Öffnen dieses Dokuments gefunden.")
                                        }
                                    }
                                }, trailing = { SyncMark(file.syncState) })
                        }
                    }
                }
            }
        }
    }
    if (waiving) WaiveInitialInspectionDialog(session, id) { waiving = false }
}

/** Abnahmen und CM-Messungen (die Erstbegehung hat einen eigenen Bereich). */
@Composable
private fun ProtocolsArea(id: String) {
    val session = LocalSession.current
    val nav = LocalNav.current
    var menu by remember { mutableStateOf(false) }
    var cm by remember { mutableStateOf(false) }
    val measurements by session.local(id) { session.service.inspections(id).filter { it.isCmMeasurement } }
    val acceptances by session.local(id) { session.service.acceptances(id) }
    ScreenScaffold(AreaKind.Protocols.title, floating = {
        Box {
            AddButton("Protokoll") { menu = true }
            DropdownMenu(menu, { menu = false }) {
                DropdownMenuItem(text = { Text("CM-Messung") }, leadingIcon = { Icon(Icons.Filled.Thermostat, null) }, onClick = { menu = false; cm = true })
                DropdownMenuItem(text = { Text("Abnahme") }, leadingIcon = { Icon(Icons.Filled.VerifiedUser, null) }, onClick = { menu = false; nav.push(Route.Acceptance(id, null)) })
            }
        }
    }) { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            if (measurements.isEmpty() && acceptances.isEmpty()) {
                item { EmptyState(Icons.Filled.VerifiedUser, "Noch keine Protokolle", "CM-Messungen und die Abnahme werden hier festgehalten.") }
            }
            if (acceptances.isNotEmpty()) {
                item { GroupLabel("Abnahmen") }
                item {
                    SectionCard {
                        acceptances.forEachIndexed { index, a ->
                            if (index > 0) RowDivider()
                            RowItem("Abnahme, ${a.result?.label ?: "offen"}", icon = Icons.Filled.VerifiedUser,
                                subtitle = listOfNotNull(a.performedAt?.let { Dates.dateTime(it) }, a.stateLabel).joinToString(", "), showChevron = true,
                                onClick = { nav.push(Route.Acceptance(id, a.id)) }, trailing = { SyncMark(a.syncState) })
                        }
                    }
                }
            }
            if (measurements.isNotEmpty()) {
                item { GroupLabel("CM-Messungen") }
                item {
                    SectionCard {
                        measurements.forEachIndexed { index, i ->
                            if (index > 0) RowDivider()
                            val subtitle = listOfNotNull(i.location, i.measured?.let { "${formatNumber(it)} CM-%" },
                                when (i.isReady) { true -> "belegreif"; false -> "nicht belegreif"; null -> null })
                            RowItem(i.title, icon = Icons.Filled.Thermostat,
                                iconTint = if (i.isReady == false) tones.warning else tones.success,
                                iconBackground = if (i.isReady == false) tones.warningSoft else tones.successSoft,
                                subtitle = (listOfNotNull(i.performedAt?.let { Dates.dateTime(it) }) + subtitle).joinToString(", "),
                                trailing = { SyncMark(i.syncState) })
                        }
                    }
                }
            }
        }
    }
    if (cm) CmSheet(id) { cm = false }
}

@Composable
private fun RoomsArea(id: String) {
    val session = LocalSession.current
    var editing by remember { mutableStateOf<de.estrichone.core.Room?>(null) }
    var adding by remember { mutableStateOf(false) }
    val rooms by session.local(id) { session.service.rooms(id) }
    ScreenScaffold(AreaKind.Rooms.title, floating = { AddButton("Raum") { adding = true } }) { padding ->
        LazyColumn(contentPadding = padding.content(), modifier = Modifier.readable()) {
            if (rooms.isEmpty()) item { EmptyState(Icons.Outlined.GridView, "Noch keine Räume", "Räume mit Fläche und Aufbau erfassen. Die Summe erscheint hier.") }
            else item {
                val total = rooms.sumOf { it.area ?: 0.0 }
                val laid = rooms.filter { it.status != de.estrichone.core.RoomStatus.Planned }.sumOf { it.area ?: 0.0 }
                SectionCard(padding = PaddingValues(16.dp)) {
                    Row {
                        Column(Modifier.weight(1f)) { Secondary("Gesamtfläche"); Text("${formatNumber(total)} m²", style = MaterialTheme.typography.headlineSmall) }
                        Column(Modifier.weight(1f)) { Secondary("Eingebracht"); Text("${formatNumber(laid)} m²", style = MaterialTheme.typography.headlineSmall, color = tones.success) }
                    }
                    androidx.compose.material3.LinearProgressIndicator(progress = { if (total > 0) (laid / total).toFloat() else 0f },
                        modifier = Modifier.fillMaxWidth().padding(top = 12.dp), color = tones.success, trackColor = tones.fill)
                }
            }
            rooms.groupBy { it.floor ?: "Ohne Geschoss" }.forEach { (floor, list) ->
                item { GroupLabel("$floor, ${formatNumber(list.sumOf { it.area ?: 0.0 })} m²") }
                item {
                    SectionCard {
                        list.forEachIndexed { index, room ->
                            if (index > 0) RowDivider(16.dp)
                            RowItem(room.name, subtitle = listOfNotNull(room.thickness?.let { "$it mm" }, if (room.underfloorHeating) "FBH" else null, room.notes).joinToString(", "),
                                value = room.area?.let { "${formatNumber(it)} m²" }, onClick = { editing = room }, trailing = {
                                    Spacer(Modifier.width(8.dp))
                                    Pill(room.status.label, if (room.status == de.estrichone.core.RoomStatus.Planned) tones.textSecondary else tones.success,
                                        if (room.status == de.estrichone.core.RoomStatus.Planned) tones.fill else tones.successSoft)
                                })
                        }
                    }
                }
            }
        }
    }
    if (adding) RoomSheet(id, null) { adding = false }
    editing?.let { RoomSheet(id, it) { editing = null } }
}

@Composable
private fun ContactsArea(id: String) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val context = LocalContext.current
    val bauakte = remember { session.service.bauakte(id) }
    val customer = remember { session.service.contact(bauakte?.customerId) }
    val parties by session.local(id) { session.service.parties(id) }
    ScreenScaffold(AreaKind.Contacts.title) { padding ->
        LazyColumn(contentPadding = padding.content(), verticalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.readable()) {
            customer?.let { c ->
                item {
                    PersonCard("Bauherr/Kunde", c.name, listOfNotNull(c.customerNumber, c.addressLine).joinToString(", "), c.phone, c.email,
                        onOpen = { nav.push(Route.Customer(c.id)) }, context = context, hintTitle = "Notiz zum Kunden", hint = c.notes)
                }
            }
            bauakte?.let { b -> if (b.siteContactName != null || b.siteNotesAndAccess != null) item { SiteContactCard(b, context) } }
            items(parties, key = { it.id }) { p ->
                PersonCard(p.role.label + if (p.isPrimary) ", Hauptansprechpartner" else "", p.name,
                    listOfNotNull(p.company, p.addressLine).joinToString("\n").ifEmpty { null }, p.bestPhone, p.email, null, context, hint = p.note)
            }
            if (customer == null && parties.isEmpty()) item { EmptyState(Icons.Outlined.Contacts, "Keine Kontakte", "Beteiligte pflegt das Büro.") }
        }
    }
}

/** Ansprechpartner vor Ort mit den Hinweisen und dem Zugang der Baustelle (Wasser, Strom, Mischplatz …) als Punkte. */
@Composable
internal fun SiteContactCard(b: de.estrichone.core.Bauakte, context: android.content.Context) {
    PersonCard("Ansprechpartner vor Ort", b.siteContactName ?: "Baustelle", if (b.siteContactName == null) b.addressLine else null,
        b.siteContactPhone, null, null, context, hintTitle = de.estrichone.core.FreeText.SITE_NOTES_LABEL, hint = b.siteNotesAndAccess,
        hintIcon = Icons.Outlined.Info)
}

@Composable
internal fun PersonCard(role: String, name: String, detail: String?, phone: String?, email: String?, onOpen: (() -> Unit)?, context: android.content.Context,
    hintTitle: String = "Notiz", hint: String? = null, hintIcon: androidx.compose.ui.graphics.vector.ImageVector = Icons.AutoMirrored.Outlined.StickyNote2) {
    SectionCard(Modifier.then(if (onOpen != null) Modifier.clickable(onClick = onOpen) else Modifier), padding = PaddingValues(16.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Avatar(de.estrichone.core.initials(name))
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text(role, style = MaterialTheme.typography.labelLarge, color = MaterialTheme.colorScheme.primary)
                Text(name, style = MaterialTheme.typography.titleMedium)
                detail?.let { Secondary(it) }
            }
            if (email != null) IconButton(onClick = { Links.mail(context, email) }) { Icon(Icons.Filled.Email, "E-Mail an $name") }
            if (phone != null) CircleAction(Icons.Filled.Phone, "$name anrufen", { Links.call(context, phone) })
        }
        HintPoints(hintTitle, hint, hintIcon, Modifier.padding(top = 12.dp))
    }
}

/**
 * Kurze Hinweise an einem Kontakt (Hinweise und Zugang, Notiz): abgesetzter Block mit Überschrift und Symbol, jede Zeile
 * als eigener Punkt; Telefonnummern, Links und E-Mail-Adressen bleiben antippbar.
 */
@Composable
internal fun HintPoints(title: String, text: String?, icon: androidx.compose.ui.graphics.vector.ImageVector, modifier: Modifier = Modifier) {
    val points = remember(text) { de.estrichone.core.FreeText.points(text) }
    if (points.isEmpty()) return
    val linkStyle = androidx.compose.ui.text.TextLinkStyles(androidx.compose.ui.text.SpanStyle(color = MaterialTheme.colorScheme.primary,
        textDecoration = androidx.compose.ui.text.style.TextDecoration.Underline))
    Column(modifier.fillMaxWidth().background(tones.infoSoft, RoundedCornerShape(12.dp)).padding(12.dp).testTag("hintPoints"),
        verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.semantics { heading() }) {
            Icon(icon, null, tint = tones.info, modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(8.dp))
            Text(title, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold, color = tones.textSecondary)
        }
        points.forEach { point ->
            val line = remember(point, linkStyle) {
                androidx.compose.ui.text.buildAnnotatedString {
                    de.estrichone.core.FreeText.segments(point).forEach { part ->
                        val target = part.target
                        if (target == null) append(part.text)
                        else withLink(androidx.compose.ui.text.LinkAnnotation.Url(target, linkStyle)) { append(part.text) }
                    }
                }
            }
            Row(verticalAlignment = Alignment.Top) {
                if (points.size > 1) {
                    Box(Modifier.padding(top = 8.dp, end = 10.dp).size(5.dp).background(tones.textTertiary, CircleShape))
                }
                Text(line, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
            }
        }
    }
}

/**
 * „Hinweise und Zugang“ als Hinweisblock in Warnfarbe mit Punkten (Telefon und Tablet, [de.estrichone.core.OnSiteBoard.siteNotePoints]).
 * Punkte mit Bezeichnung zeigen sie fett vorweg, „Nicht erfasst“ zurückhaltend. Gleich wie `ConditionPointsBlock` auf iOS.
 */
@Composable
internal fun ConditionPointsBlock(points: List<de.estrichone.core.OnSiteBoard.ConditionPoint>, modifier: Modifier = Modifier, title: String? = null) {
    if (points.isEmpty()) return
    val linkStyle = androidx.compose.ui.text.TextLinkStyles(androidx.compose.ui.text.SpanStyle(color = MaterialTheme.colorScheme.primary,
        textDecoration = androidx.compose.ui.text.style.TextDecoration.Underline))
    val muted = tones.textTertiary
    Column(modifier.fillMaxWidth().background(tones.warningSoft, RoundedCornerShape(16.dp)).padding(16.dp).testTag("siteNotePoints"),
        verticalArrangement = Arrangement.spacedBy(6.dp)) {
        if (title != null) {
            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.semantics { heading() }) {
                Icon(Icons.Filled.Warning, null, tint = tones.warning, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(8.dp))
                Text(title, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold, color = tones.textSecondary)
            }
        }
        points.forEach { point ->
            val line = remember(point, linkStyle, muted) {
                androidx.compose.ui.text.buildAnnotatedString {
                    point.label?.let { label ->
                        withStyle(androidx.compose.ui.text.SpanStyle(fontWeight = FontWeight.SemiBold)) { append("$label: ") }
                    }
                    if (point.missing) {
                        withStyle(androidx.compose.ui.text.SpanStyle(color = muted)) { append(point.text) }
                    } else {
                        de.estrichone.core.FreeText.segments(point.text).forEach { part ->
                            val target = part.target
                            if (target == null) append(part.text)
                            else withLink(androidx.compose.ui.text.LinkAnnotation.Url(target, linkStyle)) { append(part.text) }
                        }
                    }
                }
            }
            Row(verticalAlignment = Alignment.Top, modifier = Modifier.testTag("conditionPoint-${point.id}")) {
                Box(Modifier.padding(top = 9.dp, end = 12.dp).size(6.dp).background(tones.warning, CircleShape))
                Text(line, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
            }
        }
    }
}

/**
 * Baustellenbedingungen (Zugang zum Gebäude, Anlieferung, Mischplatz, Wasser, Strom, Restsand) als ruhige Karte:
 * Bezeichnung links, Wert rechts, bei sehr großer Schrift untereinander; „Nicht erfasst“ zurückhaltend
 * ([de.estrichone.core.OnSiteBoard.conditionPoints]). Gleich wie `SiteConditionRow` auf iOS.
 */
@Composable
internal fun SiteConditionRows(
    points: List<de.estrichone.core.OnSiteBoard.ConditionPoint>,
    modifier: Modifier = Modifier,
    title: String? = null,
    showsFooter: Boolean = false,
    footer: @Composable () -> Unit = {},
) {
    if (points.isEmpty() && !showsFooter) return
    val large = androidx.compose.ui.platform.LocalDensity.current.fontScale >= 1.5f
    val linkStyle = androidx.compose.ui.text.TextLinkStyles(androidx.compose.ui.text.SpanStyle(color = MaterialTheme.colorScheme.primary,
        textDecoration = androidx.compose.ui.text.style.TextDecoration.Underline))
    SectionCard(modifier.testTag("siteConditionRows")) {
        if (title != null) {
            Row(Modifier.padding(start = 16.dp, end = 16.dp, top = 14.dp, bottom = 2.dp).semantics { heading() },
                verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Outlined.Info, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(8.dp))
                Text(title, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold, color = tones.textSecondary)
            }
        }
        points.forEachIndexed { index, point ->
            if (index > 0) HorizontalDivider(Modifier.padding(start = 16.dp), color = tones.separator)
            val value = remember(point, linkStyle) {
                androidx.compose.ui.text.buildAnnotatedString {
                    de.estrichone.core.FreeText.segments(point.text).forEach { part ->
                        val target = part.target
                        if (target == null || point.missing) append(part.text)
                        else withLink(androidx.compose.ui.text.LinkAnnotation.Url(target, linkStyle)) { append(part.text) }
                    }
                }
            }
            val valueText: @Composable (Modifier) -> Unit = { m ->
                Text(value, style = MaterialTheme.typography.bodyLarge, fontWeight = if (point.missing) FontWeight.Normal else FontWeight.SemiBold,
                    color = if (point.missing) tones.textTertiary else MaterialTheme.colorScheme.onSurface, modifier = m)
            }
            Row(Modifier.fillMaxWidth().heightIn(min = 44.dp).padding(horizontal = 16.dp, vertical = 10.dp)
                .semantics(mergeDescendants = true) {}.testTag("conditionPoint-${point.id}"), verticalAlignment = Alignment.Top) {
                if (large) {
                    Column(Modifier.weight(1f)) {
                        Text(point.label ?: "Hinweis", style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
                        valueText(Modifier)
                    }
                } else {
                    Text(point.label ?: "Hinweis", style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary,
                        modifier = Modifier.weight(0.42f).padding(top = 2.dp))
                    Spacer(Modifier.width(12.dp))
                    valueText(Modifier.weight(0.58f))
                }
            }
        }
        if (showsFooter) {
            if (points.isNotEmpty()) HorizontalDivider(Modifier.padding(start = 16.dp), color = tones.separator)
            Box(Modifier.padding(16.dp)) { footer() }
        }
    }
}

/** Auswahl aus einer Werteliste. */
@Composable
fun SelectField(label: String, selected: String?, options: List<Pair<String, String>>, onSelect: (String) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Box {
        OutlinedTextField(options.firstOrNull { it.first == selected }?.second ?: selected ?: "", {}, label = { Text(label) }, readOnly = true,
            modifier = Modifier.fillMaxWidth(), trailingIcon = { Icon(Icons.Filled.ArrowDropDown, null) })
        Box(Modifier.matchParentSize().clickable { open = true })
        DropdownMenu(open, { open = false }) {
            options.forEach { (key, text) -> DropdownMenuItem(text = { Text(text) }, onClick = { onSelect(key); open = false }) }
        }
    }
}

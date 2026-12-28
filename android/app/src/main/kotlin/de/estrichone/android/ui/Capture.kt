package de.estrichone.android.ui

import android.Manifest
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.camera.core.CameraSelector
import androidx.camera.core.ImageCapture
import androidx.camera.core.ImageCaptureException
import androidx.camera.core.ImageProxy
import androidx.camera.core.Preview
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.DocumentScanner
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.filled.PhotoLibrary
import androidx.compose.material.icons.filled.PictureAsPdf
import androidx.compose.material.icons.filled.Thermostat
import androidx.compose.material.icons.filled.UploadFile
import androidx.compose.material.icons.filled.Videocam
import androidx.compose.material.icons.automirrored.outlined.Assignment
import androidx.compose.material.icons.automirrored.outlined.FactCheck
import androidx.compose.material.icons.outlined.Folder
import androidx.compose.material.icons.automirrored.outlined.MenuBook
import androidx.compose.material.icons.outlined.ReportProblem
import androidx.compose.material.icons.automirrored.outlined.StickyNote2
import androidx.compose.material.icons.outlined.VerifiedUser
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilledIconButton
import androidx.compose.material3.IconButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateListOf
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
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.platform.LocalLifecycleOwner
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.core.content.ContextCompat
import de.estrichone.android.Session
import de.estrichone.android.support.Images
import de.estrichone.android.support.Videos
import de.estrichone.android.support.DeviceLocation
import de.estrichone.core.FeedbackKind
import de.estrichone.core.AppModules
import de.estrichone.core.BauakteRights
import de.estrichone.core.MaterialAccess
import androidx.compose.material.icons.outlined.Inventory2
import de.estrichone.core.PhotoKind
import de.estrichone.core.PhotoSeries
import de.estrichone.core.Floors
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.selection.selectable
import androidx.compose.material.icons.outlined.MeetingRoom
import androidx.compose.material.icons.outlined.Place
import androidx.compose.ui.semantics.Role
import kotlinx.coroutines.delay
import de.estrichone.core.Bauakte
import de.estrichone.core.Dates
import de.estrichone.core.CameraShots
import de.estrichone.core.VideoTarget
import de.estrichone.core.DocumentCategory
import de.estrichone.core.WorkItemKind
import de.estrichone.core.order
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.LocalDate

/** Aktion, für die noch die Baustelle gewählt wird (wie SiteTask auf iOS). */
enum class SiteTask(val title: String, val icon: ImageVector) {
    Photo("Fotos aufnehmen", Icons.Filled.PhotoCamera),
    Gallery("Aus Galerie", Icons.Filled.PhotoLibrary),
    Video("Video aufnehmen", Icons.Filled.Videocam),
    Scan("Dokument scannen", Icons.Filled.DocumentScanner),
    Upload("Datei hochladen", Icons.Filled.UploadFile),
    Diary("Tagesbericht", Icons.AutoMirrored.Outlined.MenuBook),
    Inspection("Erstbegehung", Icons.AutoMirrored.Outlined.FactCheck),
    Measurement("CM-Messung", Icons.Filled.Thermostat),
    Acceptance("Abnahme mit Unterschrift", Icons.Outlined.VerifiedUser),
    Defect("Mangel melden", Icons.Outlined.ReportProblem),
    Task("Aufgabe anlegen", Icons.AutoMirrored.Outlined.Assignment),
    Note("Notiz schreiben", Icons.AutoMirrored.Outlined.StickyNote2),
    Material("Material anfordern", Icons.Outlined.Inventory2),
    Open("Baustelle öffnen", Icons.Outlined.Folder);

    fun with(bauakteId: String?) = CaptureRequest(this, bauakteId)

    /**
     * Gehört zu einem eingeschalteten Modul (Systemeinstellungen › Module) und erlaubt es die Rolle? Der Bauarbeiter sieht nur
     * Tagesbericht, Fotos, Videos und „Material anfordern“. Ohne geladene Rechte wird alles angeboten (der Server entscheidet).
     */
    fun isAvailable(modules: AppModules, permissions: Set<String> = emptySet()): Boolean {
        val rights = BauakteRights.orUnknown(permissions)
        return when (this) {
            Diary -> modules.isOn(AppModules.DIARY) && rights.writesDiary
            Photo, Video, Gallery -> rights.uploadsPhotos
            Note -> rights.writesNotes
            Scan, Upload -> rights.uploadsPhotos && rights.seesDocuments
            Inspection, Measurement -> modules.isOn(AppModules.INSPECTIONS) && rights.writesInspections
            Acceptance -> modules.isOn(AppModules.ACCEPTANCE) && rights.writesInspections
            Defect -> modules.isOn(AppModules.DEFECTS) && rights.editsWork
            Task -> modules.isOn(AppModules.TASKS) && rights.editsWork
            Material -> MaterialAccess.of(modules, permissions).offersRequest
            else -> true
        }
    }
}

/** [prefill]: Vorgaben für das Formular (z. B. Beginn und Ende des Tagebuchs aus Ankunft und Abschluss). */
data class CaptureRequest(val task: SiteTask, val bauakteId: String?, val prefill: Map<String, String> = emptyMap())

/**
 * Aktionsblatt „Erfassen“ der Bauakte (Knopf „Erfassen“ unten in der Bauakte); ohne Bauakte wird zuerst die Baustelle gewählt.
 * Das Häufigste zuerst (Tagesbericht, Foto, Video, Notiz, Abnahme mit Unterschrift, Dokument scannen), alles Übrige unter
 * „Weitere“. Große Zeilen mit Text, gleich auf Telefon und Tablet.
 */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun CaptureHub(bauakteId: String?, onDismiss: () -> Unit) {
    val nav = LocalNav.current
    val session = LocalSession.current
    val title = bauakteId?.let { session.service.bauakte(it)?.title }
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Column(Modifier.verticalScroll(rememberScrollState()).padding(horizontal = 16.dp).padding(bottom = 28.dp)) {
            Text("Erfassen", style = MaterialTheme.typography.headlineSmall, modifier = Modifier.padding(start = 4.dp))
            Secondary(title?.let { "für $it" } ?: "Wird auf dem Gerät gespeichert und beim nächsten Abgleich übertragen.", Modifier.padding(start = 4.dp, bottom = 12.dp))
            listOf(
                "Häufig" to listOf(SiteTask.Diary, SiteTask.Photo, SiteTask.Video, SiteTask.Note, SiteTask.Acceptance, SiteTask.Scan),
                "Weitere" to listOf(SiteTask.Gallery, SiteTask.Upload, SiteTask.Defect, SiteTask.Task, SiteTask.Inspection, SiteTask.Measurement,
                    SiteTask.Material),
            ).map { (group, tasks) -> group to tasks.filter { it.isAvailable(modules, permissions) } }.filter { it.second.isNotEmpty() }.forEach { (group, tasks) ->
                GroupLabel(group, Modifier.padding(start = 0.dp))
                // Listenzeilen wie auf iOS statt großer Kacheln: ruhiger, auch mit langen Beschriftungen lesbar.
                SectionCard {
                    tasks.forEachIndexed { index, task ->
                        if (index > 0) RowDivider(52.dp)
                        RowItem(task.title, icon = task.icon, onClick = { onDismiss(); nav.captureTask = task.with(bauakteId) },
                            modifier = Modifier.heightIn(min = 64.dp).testTag("capture${task.name}"))
                    }
                }
            }
        }
    }
}

/** Baustelle wählen: heutige Einsätze zuerst, dann laufende, mit Suche (offline). */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun BauakteQuickPicker(title: String, onDone: (Bauakte?) -> Unit) {
    val session = LocalSession.current
    var search by remember { mutableStateOf("") }
    val todayIds by produceState(emptySet<String>()) {
        val today = LocalDate.now(Dates.zone).toString()
        value = session.weekPlan()?.assignments?.filter { it.day == today }?.map { it.bauakteId }?.toSet().orEmpty()
    }
    val all = remember { session.service.bauakten() }
    val customers = remember { session.service.contacts().associateBy { it.id } }
    ModalBottomSheet(onDismissRequest = { onDone(null) }, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Column(Modifier.padding(horizontal = 16.dp)) {
            Text(title, style = MaterialTheme.typography.titleLarge, modifier = Modifier.padding(bottom = 4.dp))
            Secondary("Baustelle wählen", Modifier.padding(bottom = 12.dp))
            SearchField(search, { search = it }, "Nummer, Bauvorhaben, Adresse, Kunde")
        }
        LazyColumn(contentPadding = androidx.compose.foundation.layout.PaddingValues(16.dp)) {
            val today = all.filter { it.id in todayIds }
            if (search.isBlank() && today.isNotEmpty()) {
                item { GroupLabel("Heute im Einsatz", Modifier.padding(start = 4.dp)) }
                item { PickerCard(today, customers, onDone) }
            }
            val others = all.filter { it.matches(search, customers[it.customerId]) && (search.isNotBlank() || (it.id !in todayIds && it.status.order <= 3)) }
            item { GroupLabel(if (search.isBlank()) "Laufende Baustellen" else "Treffer", Modifier.padding(start = 4.dp)) }
            item {
                if (others.isEmpty()) Secondary(if (search.isBlank()) "Keine weiteren laufenden Baustellen." else "Keine Bauakte gefunden.", Modifier.padding(8.dp))
                else PickerCard(others, customers, onDone)
            }
        }
    }
}

@Composable
private fun PickerCard(list: List<Bauakte>, customers: Map<String, de.estrichone.core.Contact>, onDone: (Bauakte?) -> Unit) {
    SectionCard {
        list.forEachIndexed { index, b ->
            if (index > 0) RowDivider(16.dp)
            BauakteRow(b, customers[b.customerId], null) { onDone(b) }
        }
    }
}

/** Ablauf nach der Wahl im Aktionsblatt: ggf. Baustelle wählen, dann Formular bzw. Kamera. */
@Composable
fun CaptureFlow(request: CaptureRequest, onDone: () -> Unit) {
    val nav = LocalNav.current
    var bauakteId by remember(request) { mutableStateOf(request.bauakteId) }
    val id = bauakteId
    if (id == null) {
        BauakteQuickPicker(request.task.title) { picked -> if (picked == null) onDone() else bauakteId = picked.id }
        return
    }
    when (request.task) {
        SiteTask.Photo, SiteTask.Scan, SiteTask.Open -> LaunchedEffect(id) {
            onDone()
            nav.tab = Tab.Bauakten
            nav.set(Tab.Bauakten, listOfNotNull(Route.Bauakte(id), when (request.task) {
                SiteTask.Photo -> Route.Camera(id)
                SiteTask.Scan -> Route.Camera(id, scan = true)
                else -> null
            }))
        }
        SiteTask.Gallery -> GalleryImport(id, onDone)
        SiteTask.Video -> VideoCapture(id, onDone)
        SiteTask.Upload -> DocumentImport(id, onDone)
        SiteTask.Diary -> DiarySheet(id, request.prefill, onDone)
        SiteTask.Measurement -> CmSheet(id, onDone)
        SiteTask.Defect -> TaskSheet(id, WorkItemKind.Defect, onDone)
        SiteTask.Task -> TaskSheet(id, WorkItemKind.Task, onDone)
        SiteTask.Note -> NoteSheet(id, onDone)
        // Materialbedarf: eigene Vollbild-Ansicht über der Bauakte (Zurück führt in die Bauakte).
        SiteTask.Material -> LaunchedEffect(id) {
            onDone()
            nav.set(Tab.Bauakten, listOf(Route.Bauakte(id), Route.Material(id)))
            nav.tab = Tab.Bauakten
        }
        SiteTask.Inspection, SiteTask.Acceptance -> LaunchedEffect(id) {
            onDone()
            nav.set(Tab.Bauakten, listOf(Route.Bauakte(id), if (request.task == SiteTask.Inspection) Route.Inspection(id, null) else Route.Acceptance(id, null)))
            nav.tab = Tab.Bauakten
        }
    }
}

/** Fotos aus der Galerie übernehmen (Photo Picker, ohne Speicherberechtigung). */
@Composable
fun GalleryImport(bauakteId: String, onDone: () -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(20)) { uris ->
        scope.launch {
            var count = 0
            for (uri in uris) if (importMedia(context, session, bauakteId, uri) != null) count++
            if (count > 0) model.message(if (count == 1) "1 Foto gespeichert." else "$count Fotos gespeichert.")
            onDone()
        }
    }
    LaunchedEffect(Unit) { launcher.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageAndVideo)) }
}

/** Foto oder Video aus der Galerie speichern; liefert die Datei-ID oder `null` (nicht lesbar bzw. nicht gespeichert). */
internal suspend fun importMedia(context: android.content.Context, session: Session, bauakteId: String, uri: Uri, caption: String? = null): String? {
    val type = context.contentResolver.getType(uri) ?: "image/jpeg"
    if (type.startsWith("video/")) {
        // Videos wie Aufnahmen auf 720p/2 Mbit/s verkleinern; gelingt das nicht, das Original übernehmen.
        val original = withContext(Dispatchers.IO) { Videos.durationSeconds(context, uri) }
        val small = Videos.compress(context.applicationContext, uri)
        val bytes = withContext(Dispatchers.IO) {
            small?.readBytes() ?: context.contentResolver.openInputStream(uri)?.use { it.readBytes() }
        } ?: return null
        small?.delete()
        val seconds = if (small != null) original?.coerceAtMost((VideoTarget.MAX_DURATION_MS / 1000).toInt()) else original
        return withContext(Dispatchers.IO) {
            session.service.addFile(bauakteId, "video", bytes, "Video.mp4", if (small != null) "video/mp4" else type, caption, durationSeconds = seconds)
        }.ifEmpty { null }
    }
    return withContext(Dispatchers.IO) {
        val bytes = context.contentResolver.openInputStream(uri)?.use { it.readBytes() } ?: return@withContext null
        session.service.addFile(bauakteId, "photo", Images.preparePhoto(bytes), "Foto.jpg", "image/jpeg", caption).ifEmpty { null }
    }
}

/** Kamera-App mit Höchstdauer (2 Minuten), wie auf iOS. */
internal class CaptureLimitedVideo : ActivityResultContracts.CaptureVideo() {
    override fun createIntent(context: android.content.Context, input: Uri) =
        super.createIntent(context, input).putExtra(android.provider.MediaStore.EXTRA_DURATION_LIMIT, (VideoTarget.MAX_DURATION_MS / 1000).toInt())
}

/**
 * Video mit der Kamera-App des Geräts aufnehmen, danach auf 720p/2 Mbit/s verkleinern (Videos.compress) und speichern.
 * Das Verkleinern läuft im Bereich der Sitzung weiter, auch wenn die Ansicht schon geschlossen ist.
 */
@Composable
fun VideoCapture(bauakteId: String, onDone: () -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val context = LocalContext.current
    val video = rememberVideoCapture("video", onCancel = onDone) { source ->
        model.message("Video wird für die Übertragung verkleinert …", FeedbackKind.Info)
        session.scope.launch {
            val id = runCatching { saveVideo(context, session, bauakteId, Uri.fromFile(source), caption = null) }.getOrNull()
            withContext(Dispatchers.IO) { source.delete() }
            if (id != null) model.message("Video gespeichert. Es wird übertragen, sobald eine Verbindung besteht.")
            else model.error("Das Video konnte nicht gespeichert werden. Bitte freien Speicher prüfen.")
        }
        onDone()
    }
    // Nur einmal: Wird die Ansicht neu erstellt, solange die Kamera-App offen ist, darf sie nicht ein zweites Mal starten.
    var started by androidx.compose.runtime.saveable.rememberSaveable { mutableStateOf(false) }
    LaunchedEffect(Unit) {
        if (started) return@LaunchedEffect
        started = true
        if (video.available) video.launch() else {
            model.error("Auf diesem Gerät ist keine Kamera verfügbar. Videos lassen sich aus der Galerie wählen.")
            onDone()
        }
    }
}

/** PDF oder Bild als Dokument hochladen (Speicherzugriffsframework, Art wählen). */
@Composable
fun DocumentImport(bauakteId: String, onDone: () -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val context = LocalContext.current
    var picked by remember { mutableStateOf<Pair<ByteArray, Pair<String, String>>?>(null) }
    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri == null) {
            onDone()
            return@rememberLauncherForActivityResult
        }
        val resolver = context.contentResolver
        val name = resolver.query(uri, null, null, null, null)?.use { c ->
            val index = c.getColumnIndex(android.provider.OpenableColumns.DISPLAY_NAME)
            if (c.moveToFirst() && index >= 0) c.getString(index) else null
        } ?: "Dokument.pdf"
        val bytes = resolver.openInputStream(uri)?.use { it.readBytes() }
        if (bytes == null) onDone() else picked = bytes to (name to (resolver.getType(uri) ?: "application/pdf"))
    }
    LaunchedEffect(Unit) { launcher.launch(arrayOf("application/pdf", "image/*")) }
    picked?.let { (bytes, meta) ->
        CategorySheet(meta.first.substringBeforeLast('.'), onDismiss = onDone) { caption, category ->
            session.service.addFile(bauakteId, "document", bytes, meta.first, meta.second, caption, category)
            model.message("Dokument gespeichert. Es wird übertragen, sobald eine Verbindung besteht.")
            onDone()
        }
    }
}

// Kamera

/** Zieldrehung der Aufnahme zur Lage des Geräts (Grad im Uhrzeigersinn aus dem Sensor). */
internal fun captureRotation(degrees: Int): Int = when (degrees) {
    in 45 until 135 -> android.view.Surface.ROTATION_270
    in 135 until 225 -> android.view.Surface.ROTATION_180
    in 225 until 315 -> android.view.Surface.ROTATION_90
    else -> android.view.Surface.ROTATION_0
}

/** Lautstärketaste als Auslöser (mit Handschuhen bedienbar, docs/reengineering/08). */
object VolumeShutter {
    var listener: (() -> Unit)? = null
}

/**
 * Kamera mit Serienaufnahme (CameraX). Jedes Foto wird sofort verschlüsselt auf dem Gerät gespeichert und angekündigt.
 * Im Scanmodus werden die Seiten gesammelt und als PDF abgelegt.
 */
@Composable
fun CameraScreen(bauakteId: String, scan: Boolean) {
    val context = LocalContext.current
    val nav = LocalNav.current
    val session = LocalSession.current
    val model = LocalModel.current
    val lifecycle = LocalLifecycleOwner.current
    val scope = rememberCoroutineScope()
    var granted by remember { mutableStateOf(ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted = it }
    val capture = remember { ImageCapture.Builder().setCaptureMode(ImageCapture.CAPTURE_MODE_MINIMIZE_LATENCY).build() }
    val shots = remember { mutableStateListOf<Bitmap>() }
    val pages = remember { mutableStateListOf<ByteArray>() }
    var busy by remember { mutableStateOf(false) }
    // Ausgelöste, noch nicht gespeicherte Fotos: „Fertig“ schließt erst, wenn sie gespeichert sind.
    var pendingShots by remember { mutableStateOf(CameraShots()) }
    var savedCount by remember { mutableIntStateOf(0) }
    var naming by remember { mutableStateOf(false) }
    var gallery by remember { mutableStateOf(false) }
    val bauakte = remember { session.service.bauakte(bauakteId) }
    // Serie: Art und Bereich vorab wählen, sie gelten für alle folgenden Fotos (heute gemerkt je Bauakte).
    val backend = session.store.backend
    val today = remember { LocalDate.now(Dates.zone).toString() }
    var series by remember {
        mutableStateOf(backend.meta("photo_series:$bauakteId")?.takeIf { it.startsWith("$today|") }?.let { PhotoSeries.decode(it.removePrefix("$today|")) }
            // Keine Serie von heute: zuletzt gewähltes Geschoss dieser Bauakte (auch aus Messung oder Mangel) vorschlagen.
            ?: PhotoSeries(area = session.floors.last(bauakteId)?.let { Floors.location(it.first, it.second) }))
    }
    fun keep(next: PhotoSeries) {
        series = next
        backend.transaction { backend.setMeta("photo_series:$bauakteId", "$today|${next.encode()}") }
    }
    var pickingArea by remember { mutableStateOf(false) }
    // Standort an Fotos: nur auf Wunsch (einmal einschalten, bleibt gemerkt) und nur während die Kamera offen ist.
    var locationOn by remember { mutableStateOf(backend.meta("photo_location") == "on" && DeviceLocation.granted(context)) }
    var position by remember { mutableStateOf<android.location.Location?>(null) }
    val locationPermission = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { result ->
        locationOn = result.values.any { it }
        backend.transaction { backend.setMeta("photo_location", if (locationOn) "on" else "off") }
        if (!locationOn) model.message("Ohne Freigabe werden Fotos ohne Standort gespeichert.", FeedbackKind.Warning)
    }
    LaunchedEffect(locationOn) {
        position = null
        while (locationOn) {
            DeviceLocation.current(context)?.let { position = it }
            delay(60_000)
        }
    }
    KeepScreenOn()

    // Quer gehalten bei gesperrter Bildschirmdrehung: Die Oberfläche bleibt hochkant, das Foto soll trotzdem aufrecht sein.
    DisposableEffect(Unit) {
        val listener = object : android.view.OrientationEventListener(context) {
            override fun onOrientationChanged(degrees: Int) {
                if (degrees == ORIENTATION_UNKNOWN) return
                capture.targetRotation = captureRotation(degrees)
            }
        }
        if (listener.canDetectOrientation()) listener.enable()
        onDispose { listener.disable() }
    }

    LaunchedEffect(Unit) { if (!granted) permission.launch(Manifest.permission.CAMERA) }

    fun shoot() {
        if (busy || !granted || pendingShots.closing) return
        busy = true
        pendingShots = pendingShots.pressed()
        capture.takePicture(ContextCompat.getMainExecutor(context), object : ImageCapture.OnImageCapturedCallback() {
            override fun onCaptureSuccess(image: ImageProxy) {
                val buffer = image.planes[0].buffer
                val raw = ByteArray(buffer.remaining()).also { buffer.get(it) }
                val rotation = image.imageInfo.rotationDegrees
                image.close()
                // Art, Bereich und Standort im Augenblick der Aufnahme festhalten (die Auswahl kann sich danach ändern).
                val caption = series.caption
                val place = position.takeIf { locationOn }
                // Im Bereich der Sitzung, nicht der Ansicht: Wer direkt nach dem Auslösen „Fertig“ oder „Zurück“ tippt,
                // verliert das Foto nicht (vorher brach das Schließen das Verkleinern und Speichern ab).
                session.scope.launch {
                    try {
                        val jpeg = withContext(Dispatchers.Default) { Images.preparePhoto(raw, rotation) }
                        Images.decode(jpeg, 200)?.let { shots.add(0, it) }
                        if (scan) pages.add(jpeg) else withContext(Dispatchers.IO) {
                            session.service.addFile(bauakteId, "photo", jpeg, "Foto.jpg", "image/jpeg", caption = caption, latitude = place?.latitude, longitude = place?.longitude)
                        }
                        savedCount++
                    } catch (e: Exception) {
                        model.error("Das Foto konnte nicht gespeichert werden: ${e.message}")
                    } finally {
                        busy = false
                        pendingShots = pendingShots.settled()
                    }
                }
            }

            override fun onError(exception: ImageCaptureException) {
                busy = false
                pendingShots = pendingShots.settled()
                model.error("Die Aufnahme ist fehlgeschlagen: ${exception.message}")
            }
        })
    }

    // „Fertig“: erst schließen, wenn alle ausgelösten Fotos gespeichert sind (höchstens 10 s warten).
    LaunchedEffect(pendingShots) {
        if (pendingShots.canClose) {
            if (scan && pages.isNotEmpty()) {
                // PDF benennen; wird das Blatt verworfen, geht es mit der Kamera weiter.
                pendingShots = CameraShots()
                naming = true
            } else {
                pendingShots = pendingShots.closed()
                nav.back()
            }
        } else if (pendingShots.closing && pendingShots.pending > 0) {
            kotlinx.coroutines.delay(10_000)
            pendingShots = pendingShots.forced()
        }
    }

    DisposableEffect(Unit) {
        VolumeShutter.listener = { shoot() }
        onDispose { VolumeShutter.listener = null }
    }

    Box(Modifier.fillMaxSize().background(Color.Black)) {
        HeaderStatusBar()
        if (granted) {
            AndroidView(factory = { ctx ->
                PreviewView(ctx).also { view ->
                    val future = ProcessCameraProvider.getInstance(ctx)
                    future.addListener({
                        val provider = future.get()
                        val preview = Preview.Builder().build().also { it.setSurfaceProvider(view.surfaceProvider) }
                        runCatching {
                            provider.unbindAll()
                            provider.bindToLifecycle(lifecycle, CameraSelector.DEFAULT_BACK_CAMERA, preview, capture)
                        }
                    }, ContextCompat.getMainExecutor(ctx))
                }
            }, modifier = Modifier.fillMaxSize())
        } else {
            EmptyState(Icons.Filled.PhotoCamera, "Kamera nicht freigegeben", "Bitte den Zugriff auf die Kamera erlauben. Alternativ Fotos aus der Galerie wählen.",
                Modifier.align(Alignment.Center)) {
                Button(onClick = { permission.launch(Manifest.permission.CAMERA) }) { Text("Zugriff erlauben") }
            }
        }
        Row(Modifier.fillMaxWidth().windowInsetsPadding(WindowInsets.statusBars).padding(8.dp), verticalAlignment = Alignment.CenterVertically) {
            IconButton(onClick = { nav.back() }) { Icon(Icons.AutoMirrored.Filled.ArrowBack, "Zurück", tint = Color.White) }
            Column(Modifier.weight(1f)) {
                Text(if (scan) "Dokument scannen" else "Fotos", color = Color.White, style = MaterialTheme.typography.titleMedium)
                Text(bauakte?.title ?: "", color = Color.White.copy(alpha = 0.8f), style = MaterialTheme.typography.bodySmall)
            }
            Text(if (scan) "${pages.size} Seiten" else "$savedCount Fotos", color = Color.White, style = MaterialTheme.typography.labelLarge,
                modifier = Modifier.clip(RoundedCornerShape(50)).background(Color.Black.copy(alpha = 0.5f)).padding(horizontal = 12.dp, vertical = 6.dp))
        }
        if (!scan) {
            // Art und Bereich der Serie: große Flächen (48 dp), mit Handschuhen bedienbar; die Wahl bleibt für die folgenden Fotos.
            Column(Modifier.fillMaxWidth().windowInsetsPadding(WindowInsets.statusBars).padding(top = 64.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Row(Modifier.horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    PhotoKind.entries.forEach { kind ->
                        CameraChip(kind.label, selected = series.kind == kind) { keep(series.copy(kind = if (series.kind == kind) null else kind)) }
                    }
                }
                Row(Modifier.horizontalScroll(rememberScrollState()).padding(horizontal = 12.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    CameraChip(series.area ?: "Raum oder Bereich", selected = series.area != null, icon = Icons.Outlined.MeetingRoom) { pickingArea = true }
                    CameraChip(if (locationOn) "Standort an" else "Standort aus", selected = locationOn, icon = Icons.Outlined.Place) {
                        if (locationOn) {
                            locationOn = false
                            backend.transaction { backend.setMeta("photo_location", "off") }
                        } else if (DeviceLocation.granted(context)) {
                            locationOn = true
                            backend.transaction { backend.setMeta("photo_location", "on") }
                        } else {
                            locationPermission.launch(DeviceLocation.permissions)
                        }
                    }
                }
            }
        }
        Column(Modifier.align(Alignment.BottomCenter).fillMaxWidth().background(Color.Black.copy(alpha = 0.55f))
            .windowInsetsPadding(WindowInsets.navigationBars).padding(vertical = 16.dp)) {
            LazyRow(Modifier.height(64.dp).padding(horizontal = 16.dp), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                items(shots) { bitmap ->
                    Image(bitmap.asImageBitmap(), null, contentScale = ContentScale.Crop, modifier = Modifier.size(56.dp).clip(RoundedCornerShape(10.dp)))
                }
            }
            Row(Modifier.fillMaxWidth().padding(top = 12.dp, start = 24.dp, end = 24.dp), verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.weight(1f), contentAlignment = Alignment.CenterStart) {
                    IconButton(onClick = { gallery = true }, modifier = Modifier.size(56.dp).clip(CircleShape).background(Color.White.copy(alpha = 0.18f))) {
                        Icon(Icons.Filled.PhotoLibrary, "Aus Galerie wählen", tint = Color.White)
                    }
                }
                Box(Modifier.size(78.dp).clip(CircleShape).border(4.dp, Color.White, CircleShape).padding(8.dp).clip(CircleShape)
                    .background(if (busy) Color.Gray else Color.White).clickable(enabled = granted) { shoot() }
                    .semantics { contentDescription = "Auslösen" })
                Box(Modifier.weight(1f), contentAlignment = Alignment.CenterEnd) {
                    FilledIconButton(onClick = { pendingShots = pendingShots.closeRequested() }, enabled = !pendingShots.closing, modifier = Modifier.size(56.dp),
                        colors = IconButtonDefaults.filledIconButtonColors(containerColor = tones.yellow, contentColor = tones.onYellow)) {
                        if (pendingShots.closing) CircularProgressIndicator(Modifier.size(22.dp), color = tones.onYellow, strokeWidth = 2.dp)
                        else Icon(if (scan) Icons.Filled.PictureAsPdf else Icons.Filled.Check, if (scan) "Als PDF ablegen" else "Fertig")
                    }
                }
            }
            Text(if (scan) "Auslösen auch mit der Lautstärketaste" else listOfNotNull(series.caption, "Auslösen auch mit der Lautstärketaste").joinToString(". "), color = Color.White.copy(alpha = 0.7f), style = MaterialTheme.typography.bodySmall,
                textAlign = TextAlign.Center, modifier = Modifier.fillMaxWidth().padding(top = 8.dp))
        }
    }
    if (gallery) GalleryImport(bauakteId) { gallery = false }
    if (pickingArea) {
        AreaSheet(series.area, rememberFloorContext(bauakteId), onDismiss = { pickingArea = false }) { area, floor, room ->
            keep(series.copy(area = area))
            // Geschoss auch für Messung, Mangel und den nächsten Raum vorschlagen.
            if (floor != null) session.floors.remember(bauakteId, floor, room)
            pickingArea = false
        }
    }
    if (naming) {
        CategorySheet("Scan ${Dates.date(LocalDate.now(Dates.zone))}", onDismiss = { naming = false }) { caption, category ->
            scope.launch {
                val pdf = withContext(Dispatchers.Default) { Images.pdf(pages.toList()) }
                session.service.addFile(bauakteId, "document", pdf, "${caption.ifBlank { "Scan" }}.pdf", "application/pdf", caption, category)
                model.message("PDF mit ${pages.size} Seiten gespeichert. Es wird übertragen, sobald eine Verbindung besteht.")
                naming = false
                nav.back()
            }
        }
    }
}

/** Kapsel über dem Kamerabild: mindestens 48 dp hoch, gewählt in Weiß mit dunkler Schrift (auch in der Sonne gut zu erkennen). */
@Composable
private fun CameraChip(text: String, selected: Boolean, icon: ImageVector? = null, onClick: () -> Unit) {
    Row(
        Modifier.heightIn(min = 48.dp).clip(RoundedCornerShape(50)).background(if (selected) Color.White else Color.Black.copy(alpha = 0.6f))
            .border(1.dp, Color.White.copy(alpha = if (selected) 0f else 0.7f), RoundedCornerShape(50))
            .selectable(selected = selected, role = Role.Button, onClick = onClick).padding(horizontal = 16.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        if (icon != null) {
            Icon(icon, null, tint = if (selected) Color.Black else Color.White, modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(6.dp))
        }
        Text(text, color = if (selected) Color.Black else Color.White, style = MaterialTheme.typography.labelLarge, fontWeight = FontWeight.SemiBold, maxLines = 1)
    }
}

/**
 * Raum oder Bereich der Fotoserie: Geschoss und Raum mit einem Tipp (Geschosse der Bauakte zuerst, dann die üblichen);
 * ein anderer Bereich nur im Ausnahmefall als Text (mit Diktat).
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun AreaSheet(current: String?, floors: FloorContext, onDismiss: () -> Unit, onPick: (area: String?, floor: String?, room: String?) -> Unit) {
    val start = remember { Floors.split(current, floors.choices) }
    var floor by remember { mutableStateOf(start.first) }
    var room by remember { mutableStateOf(start.second?.takeIf { r -> floors.rooms(start.first).any { it.equals(r, true) } }) }
    var text by remember { mutableStateOf(current ?: "") }
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Column(Modifier.verticalScroll(rememberScrollState()).padding(horizontal = 20.dp).padding(bottom = 28.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text("Raum oder Bereich", style = MaterialTheme.typography.headlineSmall)
            Secondary("Gilt für die folgenden Fotos und steht in ihrer Beschriftung.")
            FloorRoomPicker(floors, floor, room, { f, r ->
                floor = f
                room = r
                text = Floors.location(f, r) ?: ""
            })
            androidx.compose.material3.OutlinedTextField(text, { text = it }, label = { Text("Bereich") }, singleLine = true, modifier = Modifier.fillMaxWidth(),
                supportingText = { Text("Nur nötig für einen anderen Bereich, z. B. Garage oder Treppenhaus.") },
                trailingIcon = { DictationButton { text = appendDictation(text, it) } })
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                OutlinedButton(onClick = { onPick(null, null, null) }, modifier = Modifier.weight(1f)) { Text("Ohne Bereich") }
                Button(onClick = { onPick(text.trim().ifEmpty { null }, floor, room) }, modifier = Modifier.weight(1f).testTag("areaApply")) { Text("Übernehmen") }
            }
        }
    }
}

/** Beschriftung und Art eines Dokuments wählen. */
@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun CategorySheet(initialCaption: String, onDismiss: () -> Unit, onSave: (String, DocumentCategory) -> Unit) {
    var caption by remember { mutableStateOf(initialCaption) }
    var category by remember { mutableStateOf(DocumentCategory.Other) }
    ModalBottomSheet(onDismissRequest = onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = tones.canvas) {
        Column(Modifier.padding(horizontal = 20.dp).padding(bottom = 28.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text("Dokument ablegen", style = MaterialTheme.typography.headlineSmall)
            androidx.compose.material3.OutlinedTextField(caption, { caption = it }, label = { Text("Bezeichnung") }, singleLine = true, modifier = Modifier.fillMaxWidth(),
                trailingIcon = { DictationButton { caption = appendDictation(caption, it) } })
            Text("Art", style = MaterialTheme.typography.titleSmall)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                DocumentCategory.entries.forEach { c ->
                    FilterChip(selected = category == c, onClick = { category = c }, label = { Text(c.title) })
                }
            }
            Button(onClick = { onSave(caption.trim(), category) }, modifier = Modifier.fillMaxWidth()) { Text("Speichern") }
        }
    }
}

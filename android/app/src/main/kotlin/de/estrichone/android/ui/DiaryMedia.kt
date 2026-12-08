package de.estrichone.android.ui

import android.content.Context
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.filled.PhotoLibrary
import androidx.compose.material.icons.filled.Videocam
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp
import de.estrichone.android.Session
import de.estrichone.android.support.Images
import de.estrichone.android.support.Links
import de.estrichone.android.support.Videos
import de.estrichone.core.DiaryEntry
import de.estrichone.core.FeedbackKind
import de.estrichone.core.VideoTarget
import de.estrichone.core.FileItem
import de.estrichone.core.videoLength
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/**
 * Fotos und Videos im Bautagebuch-Eintrag: mit der Kamera aufnehmen (Foto oder Video, höchstens 2 Minuten) oder aus der
 * Galerie wählen (Photo Picker, ohne Speicherberechtigung). Jede Aufnahme wird sofort wie die Fotos der Bauakte auf dem Gerät
 * gespeichert und offline übertragen (Videos vorher auf 720p verkleinert); der Eintrag verknüpft sie. Entfernen löst nur
 * die Verknüpfung, die Aufnahme bleibt in der Bauakte.
 */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun DiaryMediaSection(bauakteId: String, attached: List<String>, onChange: (List<String>) -> Unit) {
    val session = LocalSession.current
    val model = LocalModel.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var busy by remember { mutableIntStateOf(0) }
    var photoTarget by remember { mutableStateOf<Pair<java.io.File, Uri>?>(null) }
    var videoTarget by remember { mutableStateOf<Pair<java.io.File, Uri>?>(null) }
    val files = attached.mapNotNull { session.service.file(it) }
    val videos = files.count { it.isVideo }
    val current by androidx.compose.runtime.rememberUpdatedState(attached)

    fun add(id: String?) {
        if (id.isNullOrEmpty()) {
            model.message("Die Aufnahme konnte nicht gespeichert werden. Bitte freien Speicher prüfen.", FeedbackKind.Error)
        } else {
            onChange(current + id)
        }
    }

    val takePhoto = rememberLauncherForActivityResult(ActivityResultContracts.TakePicture()) { ok ->
        val target = photoTarget ?: return@rememberLauncherForActivityResult
        if (!ok || target.first.length() == 0L) return@rememberLauncherForActivityResult
        busy++
        scope.launch {
            val id = withContext(Dispatchers.IO) {
                val bytes = target.first.readBytes().also { target.first.delete() }
                session.service.addFile(bauakteId, "photo", Images.preparePhoto(bytes), "Foto.jpg", "image/jpeg", caption = DIARY_CAPTION)
            }
            add(id)
            busy--
        }
    }
    val recordVideo = rememberLauncherForActivityResult(CaptureLimitedVideo()) { ok ->
        val target = videoTarget ?: return@rememberLauncherForActivityResult
        if (!ok || target.first.length() == 0L) return@rememberLauncherForActivityResult
        busy++
        session.scope.launch {
            val id = saveVideo(context, session, bauakteId, Uri.fromFile(target.first))
            target.first.delete()
            add(id)
            busy--
        }
    }
    val pick = rememberLauncherForActivityResult(ActivityResultContracts.PickMultipleVisualMedia(10)) { uris ->
        if (uris.isEmpty()) return@rememberLauncherForActivityResult
        busy++
        session.scope.launch {
            val ids = uris.mapNotNull { uri -> importMedia(context, session, bauakteId, uri, DIARY_CAPTION) }
            if (ids.size < uris.size) model.message("Nicht alle Aufnahmen konnten übernommen werden.", FeedbackKind.Error)
            onChange(current + ids)
            busy--
        }
    }

    Column(verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.testTag("diaryMedia")) {
        Text("Fotos und Videos", style = MaterialTheme.typography.titleSmall)
        if (files.isNotEmpty()) {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                files.forEach { file -> AttachedMedia(file, session) { onChange(current - file.id) } }
            }
        }
        if (busy > 0) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
                Secondary("Aufnahme wird gespeichert, Videos werden für die Übertragung verkleinert …")
            }
        }
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedButton(onClick = {
                val target = Links.captureUri(context, "diary-${System.currentTimeMillis()}.jpg")
                photoTarget = target
                takePhoto.launch(target.second)
            }) {
                Icon(Icons.Filled.PhotoCamera, null, Modifier.padding(end = 6.dp).size(18.dp))
                Text("Foto")
            }
            OutlinedButton(onClick = {
                val target = Links.captureUri(context, "diary-${System.currentTimeMillis()}.mp4")
                videoTarget = target
                recordVideo.launch(target.second)
            }, enabled = videos < DiaryEntry.MAX_VIDEOS) {
                Icon(Icons.Filled.Videocam, null, Modifier.padding(end = 6.dp).size(18.dp))
                Text("Video")
            }
            OutlinedButton(onClick = { pick.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageAndVideo)) }) {
                Icon(Icons.Filled.PhotoLibrary, null, Modifier.padding(end = 6.dp).size(18.dp))
                Text("Galerie")
            }
        }
        Secondary("Videos höchstens 2 Minuten, sie werden vor dem Speichern verkleinert. Die Übertragung läuft im Hintergrund, auch ohne Verbindung.")
    }
}

/** Vorschau einer verknüpften Aufnahme mit Länge (Videos) und Schaltfläche zum Entfernen. */
@Composable
private fun AttachedMedia(file: FileItem, session: Session, onRemove: () -> Unit) {
    Box {
        Thumbnail(file, session, 84.dp) {}
        videoLength(file.durationSeconds)?.let { length ->
            Text(length, color = Color.White, style = MaterialTheme.typography.labelSmall,
                modifier = Modifier.align(Alignment.BottomStart).padding(6.dp).background(Color.Black.copy(alpha = 0.6f), RoundedCornerShape(6.dp))
                    .padding(horizontal = 5.dp, vertical = 1.dp))
        }
        IconButton(onClick = onRemove, modifier = Modifier.align(Alignment.TopStart).size(32.dp)) {
            Icon(Icons.Filled.Close, "Aus dem Eintrag entfernen", tint = Color.White,
                modifier = Modifier.size(22.dp).background(Color.Black.copy(alpha = 0.55f), CircleShape).padding(3.dp))
        }
    }
}

/** Beschriftung der Aufnahmen aus dem Bautagebuch (in der Bauakte und im Bericht erkennbar). */
private const val DIARY_CAPTION = "Bautagebuch"

/** Video verkleinern (720p, 2 Mbit/s) und speichern; Länge für Anzeige und PDF. Liefert die Datei-ID oder `null`. */
internal suspend fun saveVideo(context: Context, session: Session, bauakteId: String, source: Uri, caption: String? = DIARY_CAPTION): String? {
    val original = withContext(Dispatchers.IO) { Videos.durationSeconds(context, source) }
    val small = Videos.compress(context.applicationContext, source)
    // Die verkleinerte Fassung endet nach höchstens 2 Minuten.
    val seconds = if (small != null) original?.coerceAtMost((VideoTarget.MAX_DURATION_MS / 1000).toInt()) else original
    return withContext(Dispatchers.IO) {
        val bytes = small?.readBytes() ?: context.contentResolver.openInputStream(source)?.use { it.readBytes() } ?: return@withContext null
        small?.delete()
        session.service.addFile(bauakteId, "video", bytes, "Video.mp4", "video/mp4", caption, durationSeconds = seconds).ifEmpty { null }
    }
}

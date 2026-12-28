package de.estrichone.android.ui

import android.Manifest
import android.content.ActivityNotFoundException
import android.content.pm.PackageManager
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.LocalContext
import androidx.core.content.ContextCompat
import de.estrichone.android.support.Images
import de.estrichone.android.support.Links
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File

/** Einzelnes Foto mit der Kamera-App des Geräts: [available] ohne Kamera `false`, [launch] fragt bei Bedarf nach dem Zugriff. */
class PhotoCapture(val available: Boolean, val launch: () -> Unit)

/**
 * Ein Foto mit der Kamera-App aufnehmen und verkleinert (wie die übrigen Fotos, höchstens 3000 px) an [onPhoto] geben.
 * Stürzt nie ab: ohne Kamera wird die Schaltfläche ausgeblendet ([PhotoCapture.available]), ohne Zugriff fragt Android
 * zuerst nach (die App führt die Kamera-Berechtigung, ohne sie verweigert Android den Aufruf der Kamera-App), fehlt eine
 * Kamera-App oder wird der Zugriff abgelehnt, erscheint ein Hinweis. Der Pfad der Aufnahme übersteht das Neuerstellen der
 * Ansicht, während die Kamera-App offen ist.
 */
@Composable
fun rememberPhotoCapture(name: String, onPhoto: (ByteArray) -> Unit): PhotoCapture {
    val context = LocalContext.current
    val model = LocalModel.current
    val scope = rememberCoroutineScope()
    val deliver by rememberUpdatedState(onPhoto)
    var target by rememberSaveable { mutableStateOf<String?>(null) }
    val available = remember { context.packageManager.hasSystemFeature(PackageManager.FEATURE_CAMERA_ANY) }

    val take = rememberLauncherForActivityResult(ActivityResultContracts.TakePicture()) { ok ->
        val file = target?.let(::File) ?: return@rememberLauncherForActivityResult
        target = null
        if (!ok || file.length() == 0L) {
            file.delete()
            return@rememberLauncherForActivityResult
        }
        scope.launch {
            val photo = withContext(Dispatchers.IO) {
                runCatching { Images.preparePhoto(file.readBytes()) }.getOrNull().also { file.delete() }
            }
            if (photo != null) deliver(photo) else model.error("Das Foto konnte nicht gelesen werden. Bitte erneut aufnehmen.")
        }
    }

    fun start() {
        try {
            val (file, uri) = Links.captureUri(context, "$name-${System.currentTimeMillis()}.jpg")
            target = file.path
            take.launch(uri)
        } catch (e: ActivityNotFoundException) {
            target = null
            model.error("Auf diesem Gerät ist keine Kamera-App verfügbar. Fotos lassen sich aus der Galerie wählen.")
        } catch (e: SecurityException) {
            target = null
            model.error("Die App darf die Kamera nicht verwenden. Bitte den Zugriff in den Einstellungen erlauben.")
        } catch (e: IllegalArgumentException) {
            target = null
            model.error("Die Kamera konnte nicht geöffnet werden. Bitte erneut versuchen.")
        }
    }

    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        if (granted) start()
        else model.error("Ohne Zugriff auf die Kamera lassen sich keine Fotos aufnehmen. Bitte den Zugriff in den Einstellungen erlauben, " +
            "Fotos aus der Galerie lassen sich weiterhin wählen.")
    }

    return PhotoCapture(available) {
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) start()
        else permission.launch(Manifest.permission.CAMERA)
    }
}

/**
 * Ein Video mit der Kamera-App aufnehmen (höchstens 2 Minuten) und als Datei an [onVideo] geben; wer sie bekommt, löscht sie.
 * Fragt wie [rememberPhotoCapture] zuerst nach dem Zugriff, sonst verweigert Android den Aufruf und die App stürzt ab.
 * [onCancel]: abgebrochen, abgelehnt oder keine Kamera-App.
 */
@Composable
fun rememberVideoCapture(name: String, onCancel: () -> Unit = {}, onVideo: (File) -> Unit): PhotoCapture {
    val context = LocalContext.current
    val model = LocalModel.current
    val deliver by rememberUpdatedState(onVideo)
    val cancelled by rememberUpdatedState(onCancel)
    var target by rememberSaveable { mutableStateOf<String?>(null) }
    val available = remember { context.packageManager.hasSystemFeature(PackageManager.FEATURE_CAMERA_ANY) }

    val record = rememberLauncherForActivityResult(CaptureLimitedVideo()) { ok ->
        val file = target?.let(::File)
        target = null
        when {
            file == null -> cancelled()
            !ok || file.length() == 0L -> { file.delete(); cancelled() }
            else -> deliver(file)
        }
    }

    fun refuse(message: String) {
        target = null
        model.error(message)
        cancelled()
    }

    fun start() {
        try {
            val (file, uri) = Links.captureUri(context, "$name-${System.currentTimeMillis()}.mp4")
            target = file.path
            record.launch(uri)
        } catch (e: ActivityNotFoundException) {
            refuse("Auf diesem Gerät ist keine Kamera-App für Videos verfügbar. Videos lassen sich aus der Galerie wählen.")
        } catch (e: SecurityException) {
            refuse("Die App darf die Kamera nicht verwenden. Bitte den Zugriff in den Einstellungen erlauben.")
        } catch (e: IllegalArgumentException) {
            refuse("Die Kamera konnte nicht geöffnet werden. Bitte erneut versuchen.")
        }
    }

    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        if (granted) start()
        else refuse("Ohne Zugriff auf die Kamera lassen sich keine Videos aufnehmen. Bitte den Zugriff in den Einstellungen erlauben, " +
            "Videos aus der Galerie lassen sich weiterhin wählen.")
    }

    return PhotoCapture(available) {
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) start()
        else permission.launch(Manifest.permission.CAMERA)
    }
}

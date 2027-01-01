package de.estrichone.android.support

import android.content.Context
import android.graphics.Bitmap
import android.media.MediaDataSource
import android.media.MediaMetadataRetriever
import android.net.Uri
import androidx.annotation.OptIn
import androidx.media3.common.MediaItem
import androidx.media3.common.MimeTypes
import androidx.media3.common.util.UnstableApi
import androidx.media3.effect.Presentation
import androidx.media3.transformer.Composition
import androidx.media3.transformer.DefaultEncoderFactory
import androidx.media3.transformer.EditedMediaItem
import androidx.media3.transformer.Effects
import androidx.media3.transformer.ExportException
import androidx.media3.transformer.ExportResult
import androidx.media3.transformer.Transformer
import androidx.media3.transformer.VideoEncoderSettings
import de.estrichone.core.VideoTarget
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.withContext
import java.io.File
import kotlin.coroutines.resume

/**
 * Videos vor dem Speichern verkleinern (wie VideoCompressor auf iOS): höchstens 720p mit etwa 2 Mbit/s, H.264 (im Browser
 * überall abspielbar – der Server wandelt Videos nicht um, HEVC spielen nicht alle Browser); Ton AAC; höchstens 2 Minuten. Rechnerisch rund 15 MB je Minute statt 100 MB
 * und mehr aus der Kamera-App.
 */
object Videos {
    /** Verkleinerte Fassung im Cache oder `null`, wenn das Umkodieren nicht gelingt (dann bleibt das Original). */
    @OptIn(UnstableApi::class)
    suspend fun compress(context: Context, source: Uri): File? {
        val (width, height) = withContext(Dispatchers.IO) { displaySize(context, source) } ?: return null
        val (targetWidth, targetHeight) = VideoTarget.size(width, height)
        val output = File(File(context.cacheDir, "capture").apply { mkdirs() }, "video-${System.currentTimeMillis()}-720p.mp4")
        // Transformer verlangt einen Thread mit Looper; Rückmeldungen kommen auf demselben Thread.
        val ok = withContext(Dispatchers.Main) {
            suspendCancellableCoroutine { continuation ->
                val transformer = Transformer.Builder(context)
                    .setVideoMimeType(MimeTypes.VIDEO_H264)
                    .setAudioMimeType(MimeTypes.AUDIO_AAC)
                    .setEncoderFactory(
                        DefaultEncoderFactory.Builder(context)
                            .setRequestedVideoEncoderSettings(VideoEncoderSettings.Builder().setBitrate(VideoTarget.VIDEO_BITRATE).build())
                            // Ohne passenden Kodierer: die nächstmögliche Einstellung des Geräts.
                            .setEnableFallback(true)
                            .build(),
                    )
                    .addListener(object : Transformer.Listener {
                        override fun onCompleted(composition: Composition, exportResult: ExportResult) {
                            if (continuation.isActive) continuation.resume(true)
                        }

                        override fun onError(composition: Composition, exportResult: ExportResult, exportException: ExportException) {
                            if (continuation.isActive) continuation.resume(false)
                        }
                    })
                    .build()
                val item = MediaItem.Builder()
                    .setUri(source)
                    .setClippingConfiguration(MediaItem.ClippingConfiguration.Builder().setEndPositionMs(VideoTarget.MAX_DURATION_MS).build())
                    .build()
                val edited = EditedMediaItem.Builder(item)
                    .setEffects(Effects(emptyList(), listOf(Presentation.createForWidthAndHeight(targetWidth, targetHeight, Presentation.LAYOUT_SCALE_TO_FIT))))
                    .build()
                transformer.start(edited, output.absolutePath)
            }
        }
        if (!ok || output.length() == 0L) {
            output.delete()
            return null
        }
        return output
    }

    /** Einzelbild für die Vorschau, aus dem Speicher gelesen (keine Datei auf dem Gerät); `null`, wenn sich das Video nicht lesen lässt. */
    fun frame(data: ByteArray, size: Int): Bitmap? = runCatching {
        MediaMetadataRetriever().run {
            try {
                setDataSource(Memory(data))
                // Etwas nach dem Anfang, dort sind Aufnahmen oft noch dunkel; sehr kurze Videos beginnen bei null.
                getScaledFrameAtTime(400_000, MediaMetadataRetriever.OPTION_CLOSEST_SYNC, size, size)
                    ?: getScaledFrameAtTime(0, MediaMetadataRetriever.OPTION_CLOSEST_SYNC, size, size)
            } finally {
                release()
            }
        }
    }.getOrNull()

    private class Memory(private val data: ByteArray) : MediaDataSource() {
        override fun readAt(position: Long, buffer: ByteArray, offset: Int, size: Int): Int {
            if (position >= data.size) return -1
            val count = minOf(size.toLong(), data.size - position).toInt()
            data.copyInto(buffer, offset, position.toInt(), position.toInt() + count)
            return count
        }

        override fun getSize(): Long = data.size.toLong()

        override fun close() = Unit
    }

    /** Länge in ganzen Sekunden (gerundet) oder `null`, wenn sie sich nicht lesen lässt. */
    fun durationSeconds(context: Context, source: Uri): Int? = runCatching {
        MediaMetadataRetriever().run {
            try {
                setDataSource(context, source)
                extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)?.toLongOrNull()?.let { ((it + 500) / 1000).toInt() }?.takeIf { it > 0 }
            } finally {
                release()
            }
        }
    }.getOrNull()

    /** Breite und Höhe wie angezeigt (Drehung berücksichtigt). */
    private fun displaySize(context: Context, source: Uri): Pair<Int, Int>? = runCatching {
        MediaMetadataRetriever().run {
            try {
                setDataSource(context, source)
                val width = extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_WIDTH)?.toIntOrNull() ?: return@run null
                val height = extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_HEIGHT)?.toIntOrNull() ?: return@run null
                val rotation = extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_ROTATION)?.toIntOrNull() ?: 0
                if (rotation % 180 != 0) height to width else width to height
            } finally {
                release()
            }
        }
    }.getOrNull()
}

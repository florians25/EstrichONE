package de.estrichone.android.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.FileDownload
import androidx.compose.material.icons.outlined.Image
import androidx.compose.material.icons.outlined.PictureAsPdf
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp
import de.estrichone.android.support.Links
import de.estrichone.core.CalendarAgenda
import de.estrichone.core.CalendarAttachment
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/**
 * Anhänge eines Termins in der Detailansicht (höchstens drei). Die Terminliste kennt nur die Anzahl, die Dateien kommen aus
 * dem Termin selbst. Antippen lädt die Datei und öffnet sie mit einer passenden App; dort lässt sie sich speichern oder teilen.
 */
@Composable
internal fun CalendarAttachmentList(eventId: String) {
    val session = LocalSession.current
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val attachments by produceState<List<CalendarAttachment>?>(null, eventId) {
        value = withContext(Dispatchers.IO) {
            runCatching { CalendarAgenda(session.store, session.api).detail(eventId)?.attachments }.getOrNull().orEmpty()
        }
    }
    var opening by remember { mutableStateOf<String?>(null) }
    var failure by remember { mutableStateOf<String?>(null) }
    Column(Modifier.fillMaxWidth().padding(top = Space.s), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Text("Anhänge", style = MaterialTheme.typography.titleSmall)
        val list = attachments
        when {
            list == null -> CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
            list.isEmpty() -> Secondary("Anhänge sind nur mit Verbindung verfügbar.")
            else -> list.forEach { attachment ->
                Row(
                    Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).clickable(enabled = opening == null) {
                        opening = attachment.id
                        failure = null
                        scope.launch {
                            val bytes = withContext(Dispatchers.IO) { runCatching { session.api.bytes(attachment.contentPath) }.getOrNull() }
                            opening = null
                            if (bytes == null) failure = "Die Datei ließ sich nicht laden. Bitte mit Verbindung erneut versuchen."
                            else if (!Links.open(context, bytes, attachment.fileName.ifBlank { "Anhang" }, attachment.contentType)) {
                                failure = "Keine App zum Öffnen dieser Datei gefunden."
                            }
                        }
                    }.padding(vertical = Space.s).testTag("calendarAttachment"),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Icon(attachmentIcon(attachment.contentType), null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(20.dp))
                    Spacer(Modifier.width(Space.m))
                    Column(Modifier.weight(1f)) {
                        Text(attachment.fileName, style = MaterialTheme.typography.bodyLarge, maxLines = 2)
                        Secondary(attachment.sizeText)
                    }
                    if (opening == attachment.id) CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
                    else Icon(Icons.Outlined.FileDownload, "Öffnen", tint = tones.textSecondary, modifier = Modifier.size(20.dp))
                }
            }
        }
        failure?.let { Text(it, style = MaterialTheme.typography.bodySmall, color = tones.danger) }
    }
}

private fun attachmentIcon(contentType: String) = when {
    contentType.startsWith("image/") -> Icons.Outlined.Image
    contentType == "application/pdf" -> Icons.Outlined.PictureAsPdf
    else -> Icons.Outlined.Description
}

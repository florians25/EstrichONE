package de.estrichone.android.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.ContentCopy
import androidx.compose.material.icons.filled.Share
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.dp
import de.estrichone.android.support.Links
import de.estrichone.core.ApiDate
import de.estrichone.core.ApiException
import de.estrichone.core.CalendarFeed
import de.estrichone.core.CalendarFeedRequest
import de.estrichone.core.CalendarInfo
import de.estrichone.core.Dates
import de.estrichone.core.calendarFeeds
import de.estrichone.core.createCalendarFeed
import de.estrichone.core.revokeCalendarFeed
import de.estrichone.core.rotateCalendarFeed
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.format.DateTimeFormatter

/**
 * Kalender abonnieren (iCal): geheime Abo-Adresse für einen oder mehrere sichtbare Kalender und auf Wunsch die eigenen
 * Einsätze. Andere Kalender-Apps zeigen die Termine nur lesend. Die Adresse liefert der Server nur direkt nach dem Erzeugen;
 * sie lässt sich teilen, kopieren, neu erzeugen und widerrufen.
 */
@Composable
internal fun CalendarFeedsSheet(calendars: List<CalendarInfo>, planningAvailable: Boolean) {
    val session = LocalSession.current
    val context = LocalContext.current
    val clipboard = LocalClipboardManager.current
    val scope = rememberCoroutineScope()
    val visible = remember(calendars) { calendars.filter { it.isActive } }
    var feeds by remember { mutableStateOf(emptyList<CalendarFeed>()) }
    var selected by remember { mutableStateOf(visible.filter { it.kind == "personal" && it.access == "manage" }.take(1).map { it.id }.toSet()) }
    var planning by remember { mutableStateOf(false) }
    var label by remember { mutableStateOf("") }
    var fresh by remember { mutableStateOf<CalendarFeed?>(null) }
    var error by remember { mutableStateOf<String?>(null) }
    var busy by remember { mutableStateOf(false) }
    var rotating by remember { mutableStateOf<CalendarFeed?>(null) }
    var revoking by remember { mutableStateOf<CalendarFeed?>(null) }
    val stamp = remember { DateTimeFormatter.ofPattern("dd.MM.yyyy HH:mm") }

    fun perform(action: suspend () -> Unit) {
        scope.launch {
            busy = true
            try {
                action()
                error = null
                feeds = withContext(Dispatchers.IO) { session.api.calendarFeeds() }
            } catch (e: ApiException) {
                error = e.message
            } finally {
                busy = false
            }
        }
    }

    LaunchedEffect(Unit) { perform { } }

    val request = CalendarFeedRequest(visible.filter { it.id in selected }.map { it.id }, planningAvailable && planning, label)
    Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = Space.l).padding(bottom = 32.dp)) {
        Text("Kalender abonnieren", style = MaterialTheme.typography.titleLarge)
        Secondary("Mit einer Abo-Adresse zeigt die Kalender-App auf dem Gerät (oder Outlook am Rechner) Ihre Termine an: nur lesend, mit etwas " +
            "Verzögerung, drei Monate zurück und zwölf Monate voraus. Wer die Adresse kennt, sieht die Termine.", Modifier.padding(top = Space.xs))
        error?.let { Text(it, Modifier.padding(top = Space.s), color = MaterialTheme.colorScheme.error) }

        fresh?.let { feed ->
            val url = feed.url ?: return@let
            Surface(Modifier.fillMaxWidth().padding(top = Space.m), color = MaterialTheme.colorScheme.secondaryContainer, shape = MaterialTheme.shapes.medium) {
                Column(Modifier.padding(Space.m)) {
                    Text("Neue Adresse für ${feed.name}", style = MaterialTheme.typography.titleSmall)
                    SelectionContainer {
                        Text(url, Modifier.padding(vertical = Space.xs).testTag("calendarFeedUrl"), fontFamily = FontFamily.Monospace,
                            style = MaterialTheme.typography.bodySmall)
                    }
                    Secondary("Die Adresse ist nur jetzt sichtbar. Bitte teilen oder kopieren und nicht an andere weitergeben.")
                    Row(Modifier.padding(top = Space.s), horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                        Button(onClick = { Links.shareText(context, url, "Kalender-Abo") }, Modifier.testTag("calendarFeedShare")) {
                            Icon(Icons.Filled.Share, null)
                            Spacer(Modifier.width(Space.xs))
                            Text("Teilen")
                        }
                        OutlinedButton(onClick = { clipboard.setText(AnnotatedString(url)) }, Modifier.testTag("calendarFeedCopy")) {
                            Icon(Icons.Filled.ContentCopy, null)
                            Spacer(Modifier.width(Space.xs))
                            Text("Kopieren")
                        }
                    }
                    feed.subscribeUrl?.takeIf { it.startsWith("webcal://") }?.let { webcal ->
                        TextButton(onClick = { if (!Links.subscribe(context, webcal)) error = "Keine Kalender-App für Abonnements gefunden. Bitte die Adresse kopieren." }) {
                            Text("In der Kalender-App abonnieren")
                        }
                    }
                }
            }
        }

        GroupLabel("Neue Abo-Adresse", Modifier.padding(start = 0.dp))
        visible.forEach { info ->
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Checkbox(checked = info.id in selected, onCheckedChange = { on -> selected = if (on) selected + info.id else selected - info.id })
                Column(Modifier.weight(1f)) {
                    Text(info.name, style = MaterialTheme.typography.bodyLarge)
                    Secondary(info.kindText)
                }
            }
        }
        if (planningAvailable) {
            Row(Modifier.fillMaxWidth().testTag("calendarFeedPlanning"), verticalAlignment = Alignment.CenterVertically) {
                Checkbox(checked = planning, onCheckedChange = { planning = it })
                Text("Meine Einsätze (Baustellenplanung)", style = MaterialTheme.typography.bodyLarge)
            }
        }
        OutlinedTextField(label, { label = it.take(100) }, Modifier.fillMaxWidth().padding(top = Space.xs), label = { Text("Bezeichnung (optional)") },
            placeholder = { Text("z. B. Handy") }, singleLine = true)
        Button(onClick = { perform { fresh = withContext(Dispatchers.IO) { session.api.createCalendarFeed(request) }; label = "" } },
            Modifier.padding(top = Space.s).testTag("calendarFeedCreate"), enabled = !busy && request.isValid) { Text("Adresse erzeugen") }

        HorizontalDivider(Modifier.padding(top = Space.l), color = tones.separator)
        GroupLabel("Ihre Abo-Adressen", Modifier.padding(start = 0.dp))
        if (feeds.isEmpty() && !busy) Secondary("Noch keine Abo-Adresse angelegt.")
        feeds.forEach { feed ->
            Column(Modifier.fillMaxWidth().padding(vertical = Space.xs)) {
                Text(feed.name, style = MaterialTheme.typography.bodyLarge)
                if (feed.label != null) Secondary(feed.contents)
                Secondary(ApiDate.parse(feed.lastAccessAt)?.let { "Zuletzt abgerufen ${stamp.format(it.atZone(Dates.zone))}" } ?: "Noch nicht abgerufen")
                Row(horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                    TextButton(onClick = { rotating = feed }) { Text("Neue Adresse") }
                    TextButton(onClick = { revoking = feed }) { Text("Widerrufen", color = MaterialTheme.colorScheme.error) }
                }
            }
        }
        Secondary("Neue Adresse: die bisherige gilt sofort nicht mehr. Widerrufen: Abonnements erhalten keine Termine mehr.")
    }

    rotating?.let { feed ->
        AlertDialog(onDismissRequest = { rotating = null }, title = { Text("Neue Adresse erzeugen?") },
            text = { Text("Die bisherige Adresse für ${feed.name} gilt sofort nicht mehr. Abonnements müssen mit der neuen Adresse neu eingerichtet werden.") },
            confirmButton = { TextButton(onClick = { rotating = null; perform { fresh = withContext(Dispatchers.IO) { session.api.rotateCalendarFeed(feed.id) } } }) { Text("Neu erzeugen") } },
            dismissButton = { TextButton(onClick = { rotating = null }) { Text("Abbrechen") } })
    }
    revoking?.let { feed ->
        AlertDialog(onDismissRequest = { revoking = null }, title = { Text("Adresse widerrufen?") },
            text = { Text("Abonnements von ${feed.name} erhalten danach keine Termine mehr.") },
            confirmButton = {
                TextButton(onClick = {
                    revoking = null
                    perform {
                        withContext(Dispatchers.IO) { session.api.revokeCalendarFeed(feed.id) }
                        if (fresh?.id == feed.id) fresh = null
                    }
                }) { Text("Widerrufen", color = MaterialTheme.colorScheme.error) }
            },
            dismissButton = { TextButton(onClick = { revoking = null }) { Text("Abbrechen") } })
    }
}

package de.estrichone.android.ui

import android.content.Context
import android.os.Handler
import android.os.Looper
import android.speech.tts.TextToSpeech
import android.speech.tts.UtteranceProgressListener
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.VolumeUp
import androidx.compose.material.icons.automirrored.outlined.MenuBook
import androidx.compose.material.icons.filled.Directions
import androidx.compose.material.icons.filled.Phone
import androidx.compose.material.icons.filled.PhotoCamera
import androidx.compose.material.icons.filled.Stop
import androidx.compose.material.icons.outlined.Folder
import androidx.compose.material.icons.outlined.TouchApp
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import de.estrichone.android.Session
import de.estrichone.android.support.Links
import de.estrichone.core.DiaryJournal
import de.estrichone.core.NotificationRoute
import de.estrichone.core.PlannedJob
import de.estrichone.core.SimpleDay
import de.estrichone.core.StartTile
import de.estrichone.core.TodayStaffing
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.util.Locale

/**
 * „Einfache Ansicht“ (Mehr › Einstellungen, je Person): auf Heute nur das, was auf der Baustelle zählt, mit klaren, ausgeschriebenen Knöpfen, Vorlesen und „Büro anrufen“. Alle Funktionen bleiben erreichbar.
 * Die Schriftgröße richtet sich wie überall nach den Einstellungen des Geräts.
 */

/** Großer Knopf über die ganze Breite: Symbol links, ganze Wörter statt Kürzel. */
@Composable
fun BigButton(icon: ImageVector, text: String, tag: String, primary: Boolean = false, onClick: () -> Unit) {
    val container = if (primary) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.primaryContainer
    val content = if (primary) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onPrimaryContainer
    Surface(onClick = onClick, modifier = Modifier.fillMaxWidth().heightIn(min = 52.dp).testTag(tag), shape = RoundedCornerShape(16.dp),
        color = container, contentColor = content) {
        Row(Modifier.padding(horizontal = 16.dp, vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
            Icon(icon, null, Modifier.size(24.dp))
            Spacer(Modifier.width(16.dp))
            Text(text, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.Medium, modifier = Modifier.weight(1f))
        }
    }
}

/** Einmalige Frage auf Heute, ob die einfache Ansicht gewünscht ist; danach nur noch unter Mehr. */
@Composable
fun SimpleViewOffer() {
    val session = LocalSession.current
    val model = LocalModel.current
    SectionCard(Modifier.padding(top = Space.s).testTag("simpleViewOffer"), padding = PaddingValues(16.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Outlined.TouchApp, null, Modifier.size(28.dp), tint = MaterialTheme.colorScheme.primary)
            Spacer(Modifier.width(12.dp))
            Text("Auf Heute nur das Wichtigste anzeigen?", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
        }
        Text("Die einfache Ansicht zeigt Ihren Einsatz mit klaren Knöpfen. Sie können jederzeit unter Mehr wechseln.",
            style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.padding(vertical = 10.dp))
        BigButton(Icons.Outlined.TouchApp, "Ja, einschalten", "simpleViewAccept", primary = true) { model.setSimpleView(session.user.id, true) }
        TextButton(onClick = { model.answerSimpleView(session.user.id) }, modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).testTag("simpleViewDecline")) {
            Text("Nein, so lassen")
        }
    }
}

/**
 * Der laufende bzw. nächste Einsatz in ganzen Sätzen: zuerst Zeit, Ort und Arbeit mit den Knöpfen für den Weg, dann
 * „Noch zu tun“ mit den Knöpfen für die Arbeit auf der Baustelle.
 */
@Composable
fun SimpleJobCard(job: PlannedJob, session: Session) {
    val nav = LocalNav.current
    val context = LocalContext.current
    val bauakte by session.local(job.bauakteId) { session.service.bauakte(job.bauakteId) }
    val openTasks by session.local(job.bauakteId) { DiaryJournal.latestOpenTasks(session.service.diary(job.bauakteId))?.journal?.openTasks }
    val modules by session.modules.collectAsState()
    val permissions by session.permissions.collectAsState()
    val allowed = StartTile.available(modules, permissions, chatAvailable = false)
    val phone = bauakte?.siteContactPhone?.takeIf { it.isNotBlank() }
    val facts = SimpleDay.Job(job.bauakteTitle, job.startTime, job.endTime, job.bauakteAddress, job.activity,
        TodayStaffing.colleaguesText(job.people, session.user.id, full = true), openTasks, job.notes, job.warnings)
    val reader = rememberReader()
    SectionCard(Modifier.testTag("simpleJob"), padding = PaddingValues(16.dp)) {
        Text(SimpleDay.timeText(job.startTime, job.endTime), style = MaterialTheme.typography.titleMedium, color = MaterialTheme.colorScheme.primary,
            fontWeight = FontWeight.SemiBold)
        Text(job.bauakteTitle, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(top = 4.dp))
        job.bauakteAddress?.let { Text(it, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.padding(top = 4.dp)) }
        Text(job.activity, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.padding(top = 8.dp))
        SimpleDay.colleaguesText(facts.colleagues)?.let { Text(it, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.padding(top = 4.dp)) }
        job.warnings.forEach { Note("Achtung", it, tones.warning) }
        Column(Modifier.padding(top = 16.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            job.bauakteAddress?.let { address ->
                BigButton(Icons.Filled.Directions, "Zur Baustelle fahren", "simpleRoute", primary = true) {
                    Links.route(context, address, bauakte?.latitude, bauakte?.longitude)
                }
            }
            phone?.let { number ->
                BigButton(Icons.Filled.Phone, bauakte?.siteContactName?.takeIf { it.isNotBlank() }?.let { "$it anrufen" } ?: "Baustelle anrufen", "simpleCall") {
                    Links.call(context, number)
                }
            }
            BigButton(if (reader.speaking) Icons.Filled.Stop else Icons.AutoMirrored.Filled.VolumeUp,
                if (reader.speaking) "Vorlesen beenden" else "Vorlesen", "simpleRead") { reader.toggle(SimpleDay.spokenText(facts)) }
        }
        if (reader.unavailable) {
            Text("Auf diesem Gerät ist keine deutsche Sprachausgabe eingerichtet.", style = MaterialTheme.typography.bodyMedium, color = tones.warning,
                modifier = Modifier.padding(top = 8.dp))
        }
        openTasks?.takeIf { it.isNotBlank() }?.let { Note("Noch zu tun", it.trim(), tones.warning) }
        job.notes?.takeIf { it.isNotBlank() }?.let { Note("Hinweis vom Büro", it.trim(), tones.textSecondary) }
        Column(Modifier.padding(top = 16.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            if (StartTile.Photo in allowed) {
                BigButton(Icons.Filled.PhotoCamera, "Foto machen", "simplePhoto") { nav.captureIn(job.bauakteId, SiteTask.Photo) }
            }
            if (StartTile.Diary in allowed) {
                BigButton(Icons.AutoMirrored.Outlined.MenuBook, "Tagesbericht schreiben", "simpleDiary") { nav.captureIn(job.bauakteId, SiteTask.Diary) }
            }
            if (StartTile.Material in allowed) {
                BigButton(SiteTask.Material.icon, "Material anfordern", "simpleMaterial") { nav.captureIn(job.bauakteId, SiteTask.Material) }
            }
            BigButton(Icons.Outlined.Folder, "Alles zur Baustelle ansehen", "simpleOpen") { nav.open(NotificationRoute.Bauakte(job.bauakteId)) }
        }
    }
}

@Composable
private fun Note(title: String, text: String, color: Color) {
    Column(Modifier.padding(top = 10.dp)) {
        Text(title, style = MaterialTheme.typography.titleSmall, color = color, fontWeight = FontWeight.SemiBold)
        Text(text, style = MaterialTheme.typography.bodyLarge)
    }
}

/** Unter dem Einsatz: große Kacheln zu den Bereichen, „Büro anrufen“ und der Weg zurück zur normalen Ansicht. */
@Composable
fun SimpleStart(withoutJob: Boolean) {
    val session = LocalSession.current
    val model = LocalModel.current
    val context = LocalContext.current
    var phone by remember { mutableStateOf(if (session.isDemo) null else model.prefs.officePhone) }
    LaunchedEffect(session) {
        runCatching { withContext(Dispatchers.IO) { session.api.company() } }.onSuccess {
            phone = it.phone?.trim()?.ifEmpty { null }
            if (!session.isDemo) model.prefs.officePhone = phone
        }
    }
    val always = setOf(StartTile.Jobs, StartTile.Bauakten, StartTile.Chat, StartTile.Calendar, StartTile.NewSite)
    Column(Modifier.padding(top = Space.m), verticalArrangement = Arrangement.spacedBy(Space.s)) {
        // Mit Einsatz stehen Foto, Tagesbericht und Material schon als große Knöpfe an der Baustelle.
        StartTiles { it in always || (withoutJob && it != StartTile.Customers) }
        phone?.let { number -> BigButton(Icons.Filled.Phone, "Büro anrufen", "simpleOffice") { Links.call(context, number) } }
        TextButton(onClick = { model.setSimpleView(session.user.id, false) }, modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).testTag("simpleViewLeave")) {
            Text("Zur normalen Ansicht")
        }
    }
}

/** Sprachausgabe des Geräts (deutsch); sie startet erst beim ersten Antippen und endet mit dem Verlassen der Seite. */
class Reader(private val context: Context) {
    var speaking by mutableStateOf(false)
        private set
    var unavailable by mutableStateOf(false)
        private set
    private var engine: TextToSpeech? = null
    private var ready = false
    private val main = Handler(Looper.getMainLooper())

    fun toggle(text: String) {
        if (speaking) return stop()
        speaking = true
        unavailable = false
        if (ready) return speak(text)
        engine?.shutdown()
        engine = TextToSpeech(context) { status -> main.post { started(status, text) } }
    }

    private fun started(status: Int, text: String) {
        val tts = engine ?: return
        if (status != TextToSpeech.SUCCESS || tts.setLanguage(Locale.GERMANY) < TextToSpeech.LANG_AVAILABLE) {
            speaking = false
            unavailable = true
            return
        }
        tts.setSpeechRate(0.9f)
        tts.setOnUtteranceProgressListener(object : UtteranceProgressListener() {
            override fun onStart(id: String?) = Unit
            override fun onDone(id: String?) { main.post { speaking = false } }
            @Deprecated("Vorgabe der Schnittstelle")
            override fun onError(id: String?) { main.post { speaking = false } }
        })
        ready = true
        if (speaking) speak(text)
    }

    private fun speak(text: String) {
        if (engine?.speak(text, TextToSpeech.QUEUE_FLUSH, null, "einsatz") != TextToSpeech.SUCCESS) speaking = false
    }

    private fun stop() {
        speaking = false
        engine?.stop()
    }

    fun release() {
        engine?.shutdown()
        engine = null
        ready = false
        speaking = false
    }
}

@Composable
private fun rememberReader(): Reader {
    val context = LocalContext.current.applicationContext
    val reader = remember { Reader(context) }
    DisposableEffect(reader) { onDispose { reader.release() } }
    return reader
}

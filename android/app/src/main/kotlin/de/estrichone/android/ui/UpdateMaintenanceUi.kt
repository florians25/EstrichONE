package de.estrichone.android.ui

import android.view.ViewGroup
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.systemBarsPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Build
import androidx.compose.material.icons.filled.CloudUpload
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.Schedule
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.compose.ui.window.DialogWindowProvider
import de.estrichone.android.Session
import de.estrichone.android.SyncStatus
import de.estrichone.core.AppLockRule
import de.estrichone.core.NoticePresentation
import de.estrichone.core.SystemNotices
import de.estrichone.core.UpdateMaintenance
import de.estrichone.core.UpdatePresentation
import de.estrichone.core.UpdateScreen
import kotlinx.coroutines.delay
import java.time.Instant

/** Sekundentakt für Countdowns, solange ein Update läuft. */
@Composable
private fun updateScreen(state: UpdateMaintenance): UpdateScreen {
    var now by remember { mutableStateOf(Instant.now()) }
    LaunchedEffect(state.id, state.phase) { while (true) { now = Instant.now(); delay(1_000) } }
    return UpdatePresentation.screen(state, now)
}

/** Leiste oben: „Update auf Version X beginnt in 0:59 – bitte Arbeit speichern“ (wie im Web). */
@Composable
fun UpdateAnnounceBar(session: Session) {
    val state by session.update.collectAsState()
    val current = state ?: return
    val screen = updateScreen(current)
    if (!screen.banner) return
    Row(
        Modifier.fillMaxWidth().background(tones.warningSoft).statusBarsPadding().padding(horizontal = 16.dp, vertical = 10.dp)
            .semantics { contentDescription = screen.bannerText },
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Icon(Icons.Filled.CloudUpload, null, tint = tones.warning)
        Text(screen.bannerText, style = MaterialTheme.typography.bodyMedium.copy(fontWeight = FontWeight.SemiBold, fontFeatureSettings = "tnum"))
    }
}

/**
 * Sperrt die App während eines Updates immer und während einer Wartung, wenn dort „Apps sperren“ eingeschaltet ist
 * ([AppLockRule]). Eigenes Fenster, damit auch offene Blätter, Dialoge und die Kamera verdeckt sind; Eingaben darunter bleiben stehen.
 */
@Composable
fun SystemLockOverlay(session: Session) {
    val update by session.update.collectAsState()
    val status by session.status.collectAsState()
    val notices by session.notices.collectAsState()
    val screen = update?.let { updateScreen(it) }
    when {
        screen?.page == true -> LockWindow { UpdateLockContent(session, screen) }
        AppLockRule.maintenanceLocks(status.outcome, notices, Instant.now()) -> LockWindow { MaintenanceLockContent(session, status, notices) }
    }
}

@Composable
private fun LockWindow(content: @Composable () -> Unit) {
    Dialog(onDismissRequest = {}, properties = DialogProperties(dismissOnBackPress = false, dismissOnClickOutside = false,
        usePlatformDefaultWidth = false, decorFitsSystemWindows = false)) {
        val window = (LocalView.current.parent as? DialogWindowProvider)?.window
        SideEffect {
            window?.setLayout(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT)
            window?.setDimAmount(0f)
        }
        content()
    }
}

/** Wartung: Grund, voraussichtliches Ende und was auf dem Gerät noch wartet; die App gibt sich danach selbst wieder frei (wie iOS). */
@Composable
private fun MaintenanceLockContent(session: Session, status: SyncStatus, notices: SystemNotices?) {
    val end = notices?.maintenance?.takeIf { it.active }?.end
    val period = NoticePresentation.period(null, end, Instant.now())
    val waiting = status.summary.pendingOperations + status.summary.pendingUploads
    // Kurz nach dem geplanten Ende selbst nachfragen (zusätzlich zum Abgleich alle 30 Sekunden).
    LaunchedEffect(end) {
        val left = end?.let { java.time.Duration.between(Instant.now(), it).toMillis() } ?: return@LaunchedEffect
        if (left > 0) { delay(left + 5_000); session.synchronizeNow() }
    }
    Box(Modifier.fillMaxSize().background(tones.canvas).verticalScroll(rememberScrollState()).systemBarsPadding().padding(20.dp),
        contentAlignment = Alignment.Center) {
        Column(Modifier.widthIn(max = 440.dp).fillMaxWidth().padding(vertical = 24.dp).testTag("maintenanceLock"),
            horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(16.dp)) {
            IconTile(Icons.Filled.Build, tones.warning, tones.warningSoft, 64.dp)
            Text("Wartungsarbeiten", style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.Bold)
            Text(status.maintenanceMessage ?: "EstrichONE wird gerade gewartet.", style = MaterialTheme.typography.bodyLarge,
                color = tones.textSecondary, textAlign = TextAlign.Center)
            SectionCard {
                if (period.isNotEmpty()) {
                    RowItem("Voraussichtlich", icon = Icons.Filled.Schedule, subtitle = period)
                    RowDivider()
                }
                RowItem("Auf diesem Gerät", icon = Icons.Filled.Lock, subtitle = when (waiting) {
                    0 -> "Alles übertragen"
                    1 -> "1 Änderung wartet sicher"
                    else -> "$waiting Änderungen warten sicher"
                })
            }
            OutlinedButton(onClick = { session.synchronizeNow() }, enabled = !status.running, modifier = Modifier.fillMaxWidth().height(52.dp)) {
                Text(if (status.running) "Wird geprüft …" else "Erneut prüfen")
            }
            Secondary("Die App gibt sich nach der Wartung automatisch wieder frei. Ihre Daten bleiben verschlüsselt auf dem Gerät und werden danach übertragen.")
            session.demo?.let { demo ->
                TextButton(onClick = { demo.maintenance = false; session.synchronizeNow() }) { Text("Wartung beenden (Demo)") }
            }
        }
    }
}

/** Update: Phase, Zielversion, Schritte, Countdown, Fortschritt (wie Web und iOS). */
@Composable
private fun UpdateLockContent(session: Session, screen: UpdateScreen) {
    val offline by session.updateOffline.collectAsState()
    Box(Modifier.fillMaxSize().background(tones.canvas).padding(20.dp), contentAlignment = Alignment.Center) {
        Surface(shape = RoundedCornerShape(20.dp), color = tones.card, tonalElevation = 2.dp, shadowElevation = 6.dp,
            modifier = Modifier.widthIn(max = 480.dp).fillMaxWidth()) {
            Column(Modifier.padding(24.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Icon(Icons.Filled.CloudUpload, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(36.dp))
                Text(screen.title, style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.Bold)
                if (screen.version.isNotEmpty()) Text("Zielversion ${screen.version}", color = tones.textSecondary)
                Row(Modifier.fillMaxWidth().padding(top = 12.dp), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    screen.steps.forEach { (label, step) ->
                        Column(Modifier.weight(1f)) {
                            Box(Modifier.fillMaxWidth().height(4.dp).clip(RoundedCornerShape(2.dp)).background(
                                when (step) { "done" -> tones.success; "now" -> MaterialTheme.colorScheme.primary; else -> tones.fillStrong },
                            ))
                            Spacer(Modifier.height(6.dp))
                            Text(label, style = MaterialTheme.typography.labelMedium,
                                fontWeight = if (step == "now") FontWeight.Bold else FontWeight.Normal,
                                color = if (step == "now") MaterialTheme.colorScheme.onSurface else tones.textSecondary)
                        }
                    }
                }
                Text(screen.countdownLabel, color = tones.textSecondary, modifier = Modifier.padding(top = 8.dp))
                if (screen.countdown.isNotEmpty()) {
                    Text(screen.countdown, fontSize = 40.sp, fontWeight = FontWeight.Bold, style = MaterialTheme.typography.displaySmall.copy(fontFeatureSettings = "tnum"))
                }
                LinearProgressIndicator(progress = { screen.progress }, modifier = Modifier.fillMaxWidth().height(6.dp).clip(RoundedCornerShape(3.dp)),
                    color = if (screen.failed) tones.danger else MaterialTheme.colorScheme.primary, trackColor = tones.fill)
                Text(screen.text, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.padding(top = 4.dp))
                Text(
                    if (offline) "Der Server wird gerade getauscht. Die App wartet automatisch." else "Die App prüft alle 5 Sekunden und geht nach der Freigabe zur Anmeldung.",
                    style = MaterialTheme.typography.bodySmall, color = tones.textSecondary,
                )
            }
        }
    }
}

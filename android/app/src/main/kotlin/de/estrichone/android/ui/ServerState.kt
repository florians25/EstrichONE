package de.estrichone.android.ui

import androidx.activity.compose.LocalOnBackPressedDispatcherOwner
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.systemBarsPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Build
import androidx.compose.material.icons.filled.CloudOff
import androidx.compose.material.icons.filled.ContentCopy
import androidx.compose.material.icons.filled.ErrorOutline
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.automirrored.filled.Login
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Schedule
import androidx.compose.material.icons.filled.SearchOff
import androidx.compose.material.icons.filled.SystemUpdate
import androidx.compose.material.icons.filled.WifiOff
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import de.estrichone.android.Session
import de.estrichone.core.ServerProblem
import de.estrichone.core.ServerProblemAction
import de.estrichone.core.ServerProblemKind
import kotlinx.coroutines.delay

/** Symbol und Farbe je Zustand: ruhig (Info), Wartung gelb, Fehler rot. */
private data class StateLook(val icon: ImageVector, val tint: Color, val background: Color)

@Composable
private fun look(kind: ServerProblemKind): StateLook = when (kind) {
    ServerProblemKind.Offline -> StateLook(Icons.Filled.WifiOff, tones.textSecondary, tones.fill)
    ServerProblemKind.Unreachable -> StateLook(Icons.Filled.CloudOff, tones.info, tones.infoSoft)
    ServerProblemKind.Timeout -> StateLook(Icons.Filled.Schedule, tones.info, tones.infoSoft)
    ServerProblemKind.Maintenance -> StateLook(Icons.Filled.Build, tones.warning, tones.warningSoft)
    ServerProblemKind.Update -> StateLook(Icons.Filled.SystemUpdate, tones.info, tones.infoSoft)
    ServerProblemKind.ServerError -> StateLook(Icons.Filled.ErrorOutline, tones.danger, tones.dangerSoft)
    ServerProblemKind.SessionExpired -> StateLook(Icons.Filled.Lock, tones.info, tones.infoSoft)
    ServerProblemKind.Forbidden -> StateLook(Icons.Filled.Lock, tones.textSecondary, tones.fill)
    ServerProblemKind.NotFound -> StateLook(Icons.Filled.SearchOff, tones.textSecondary, tones.fill)
}

/** Sekunden bis zum automatischen Neuversuch: erst 15, nach einer Minute 30. */
internal fun autoRetrySeconds(attempt: Int): Int = if (attempt < 4) 15 else 30

/**
 * Einheitlicher Zustand für „der Server liefert gerade nicht“ (gleich Web und iOS): Symbol, was passiert ist, was man tun
 * kann, ob Gespeichertes nutzbar bleibt. Mit [onRetry] versucht die Ansicht es selbst erneut (Countdown) und bietet
 * „Erneut versuchen“; bei Serverfehlern die Fehlernummer mit „Fehlernummer kopieren“. „Zurück“ nutzt die Zurück-Navigation,
 * „Anmelden“ [onSignIn]. Verwendet von [LoadView] (alle Seiten, die online laden) und als eigene Seite.
 */
@Composable
fun ServerStateView(
    problem: ServerProblem,
    modifier: Modifier = Modifier,
    screen: String = "",
    onRetry: (() -> Unit)? = null,
    onSignIn: (() -> Unit)? = null,
) {
    val style = look(problem.kind)
    val clipboard = LocalClipboardManager.current
    val back = LocalOnBackPressedDispatcherOwner.current?.onBackPressedDispatcher
    var copied by remember(problem) { mutableStateOf(false) }
    var attempt by remember(problem) { mutableIntStateOf(0) }
    var left by remember(problem) { mutableIntStateOf(autoRetrySeconds(0)) }
    val autoRetry = problem.retryable && onRetry != null
    LaunchedEffect(problem, autoRetry) {
        if (!autoRetry) return@LaunchedEffect
        while (true) {
            delay(1_000)
            left -= 1
            if (left <= 0) {
                attempt += 1
                left = autoRetrySeconds(attempt)
                onRetry?.invoke()
            }
        }
    }
    Column(
        modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = 32.dp, vertical = 40.dp).testTag("serverState"),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Column(Modifier.widthIn(max = 440.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            Box(Modifier.size(72.dp).clip(CircleShape).background(style.background), contentAlignment = Alignment.Center) {
                Icon(style.icon, null, tint = style.tint, modifier = Modifier.size(34.dp))
            }
            Spacer(Modifier.height(Space.l))
            Text(problem.title, style = MaterialTheme.typography.titleLarge, textAlign = TextAlign.Center,
                modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite })
            Spacer(Modifier.height(Space.s))
            Text(problem.text, style = MaterialTheme.typography.bodyLarge, textAlign = TextAlign.Center)
            Spacer(Modifier.height(Space.s))
            Text(problem.hint, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, textAlign = TextAlign.Center)
            problem.shortRequestId?.let {
                Spacer(Modifier.height(Space.m))
                Text("Fehlernummer: $it", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary, textAlign = TextAlign.Center,
                    modifier = Modifier.testTag("serverStateNumber"))
            }
            Spacer(Modifier.height(Space.xl))
            Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Space.s), horizontalAlignment = Alignment.CenterHorizontally) {
                if (ServerProblemAction.Retry in problem.actions && onRetry != null) {
                    Button(onClick = { left = autoRetrySeconds(attempt); onRetry() }, modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp)) {
                        Icon(Icons.Filled.Refresh, null, Modifier.size(18.dp))
                        Spacer(Modifier.size(Space.s))
                        Text("Erneut versuchen")
                    }
                }
                if (ServerProblemAction.SignIn in problem.actions && onSignIn != null) {
                    Button(onClick = onSignIn, modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp)) {
                        Icon(Icons.AutoMirrored.Filled.Login, null, Modifier.size(18.dp))
                        Spacer(Modifier.size(Space.s))
                        Text("Erneut anmelden")
                    }
                }
                if (ServerProblemAction.Back in problem.actions && back != null) {
                    OutlinedButton(onClick = { back.onBackPressed() }, modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp)) {
                        Icon(Icons.AutoMirrored.Filled.ArrowBack, null, Modifier.size(18.dp))
                        Spacer(Modifier.size(Space.s))
                        Text("Zurück")
                    }
                }
                if (ServerProblemAction.CopyDetails in problem.actions) {
                    TextButton(onClick = { clipboard.setText(AnnotatedString(problem.details(screen))); copied = true },
                        colors = ButtonDefaults.textButtonColors(), modifier = Modifier.heightIn(min = 48.dp)) {
                        Icon(Icons.Filled.ContentCopy, null, Modifier.size(18.dp))
                        Spacer(Modifier.size(Space.s))
                        Text(if (copied) "Fehlernummer kopiert" else "Fehlernummer kopieren")
                    }
                }
            }
            if (autoRetry) {
                Spacer(Modifier.height(Space.m))
                Text("Automatischer Neuversuch in $left s", style = MaterialTheme.typography.bodySmall, color = tones.textSecondary,
                    textAlign = TextAlign.Center)
            }
        }
    }
}

/** Schmale Leiste für denselben Zustand über vorhandenen Inhalten (z. B. Liste vom Gerät, Server gerade weg). */
@Composable
fun ServerStateBanner(problem: ServerProblem, modifier: Modifier = Modifier, onRetry: (() -> Unit)? = null, onDetails: (() -> Unit)? = null) {
    val style = look(problem.kind)
    Banner("${problem.title}. ${if (problem.keepsLocalDataUsable) "Gespeichertes bleibt nutzbar." else problem.text}", style.icon, style.tint,
        style.background, modifier.testTag("serverStateBanner"), action = when {
            onDetails != null -> "Details"
            problem.retryable && onRetry != null -> "Erneut versuchen"
            else -> null
        }, onAction = onDetails ?: onRetry)
}

/**
 * Störungsseite der App (wie iOS): was los ist, was nutzbar bleibt, Fehlernummer und automatischer Neuversuch. Öffnet sich über
 * „Details“ in der Leiste und einmal von selbst, wenn der Server wiederholt mit einem Fehler antwortet.
 */
@Composable
fun ServerOutageOverlay(session: Session) {
    val visible by session.outagePage.collectAsState()
    val status by session.status.collectAsState()
    val problem = status.failure ?: return
    if (!visible) return
    Dialog(onDismissRequest = { session.showOutage(false) }, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Surface(Modifier.fillMaxSize(), color = tones.canvas) {
            Column(Modifier.fillMaxSize().systemBarsPadding().testTag("outagePage"), horizontalAlignment = Alignment.CenterHorizontally) {
                ServerStateView(problem, Modifier.weight(1f), screen = "Abgleich", onRetry = { session.synchronizeNow() })
                OutlinedButton(onClick = { session.showOutage(false) },
                    modifier = Modifier.padding(Space.l).widthIn(max = 440.dp).fillMaxWidth().heightIn(min = 48.dp)) {
                    Text("Offline weiterarbeiten")
                }
            }
        }
    }
}

/** Ladeanzeige während eines Neuversuchs (gleiche Fläche wie der Zustand, damit nichts springt). */
@Composable
fun ServerStateChecking(modifier: Modifier = Modifier) {
    Box(modifier.fillMaxWidth().padding(vertical = 80.dp), contentAlignment = Alignment.Center) {
        CircularProgressIndicator(Modifier.size(32.dp))
    }
}

package de.estrichone.android.ui

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Error
import androidx.compose.material.icons.filled.Info
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import de.estrichone.core.Feedback
import de.estrichone.core.FeedbackKind
import kotlinx.coroutines.delay
import java.util.concurrent.atomic.AtomicLong

/** Meldung für das Banner oben; [retry] zeigt „Erneut versuchen“. Jede neue Meldung hat eine eigene [id]. */
class BannerMessage(val feedback: Feedback, val retry: (() -> Unit)? = null, val id: Long = ids.incrementAndGet()) {
    private companion object {
        val ids = AtomicLong()
    }
}

private fun symbol(kind: FeedbackKind): ImageVector = when (kind) {
    FeedbackKind.Error -> Icons.Filled.Error
    FeedbackKind.Warning -> Icons.Filled.Warning
    FeedbackKind.Success -> Icons.Filled.CheckCircle
    FeedbackKind.Info -> Icons.Filled.Info
}

@Composable
private fun colors(kind: FeedbackKind): Pair<Color, Color> = when (kind) {
    FeedbackKind.Error -> tones.danger to tones.dangerSoft
    FeedbackKind.Warning -> tones.warning to tones.warningSoft
    FeedbackKind.Success -> tones.success to tones.successSoft
    FeedbackKind.Info -> tones.info to tones.infoSoft
}

/**
 * Banner oben unter der Navigationsleiste: Symbol, Text, ggf. „Erneut versuchen“, Schließen. Deckend, Text bricht bei
 * großer Schrift um, TalkBack kündigt die Meldung an (Live-Region), Dunkelmodus über die Tones.
 */
@Composable
fun MessageBanner(feedback: Feedback, onClose: () -> Unit, modifier: Modifier = Modifier, onRetry: (() -> Unit)? = null) {
    val (accent, background) = colors(feedback.kind)
    Surface(
        modifier = modifier.widthIn(max = 640.dp).fillMaxWidth().testTag("messageBanner")
            .semantics {
                liveRegion = if (feedback.kind == FeedbackKind.Error) LiveRegionMode.Assertive else LiveRegionMode.Polite
            },
        shape = RoundedCornerShape(14.dp),
        color = background,
        shadowElevation = 3.dp,
    ) {
        Row(Modifier.border(1.dp, accent.copy(alpha = 0.35f), RoundedCornerShape(14.dp)).padding(start = 14.dp, top = 10.dp, bottom = 10.dp, end = 4.dp),
            verticalAlignment = Alignment.Top) {
            Icon(symbol(feedback.kind), null, tint = accent, modifier = Modifier.padding(top = 2.dp).size(22.dp))
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f).padding(top = 2.dp), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                Text(feedback.text, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurface,
                    modifier = Modifier.semantics { contentDescription = feedback.announcement })
                if (onRetry != null) {
                    TextButton(onClick = { onClose(); onRetry() }, modifier = Modifier.heightIn(min = 48.dp).testTag("messageBannerRetry")) {
                        Text("Erneut versuchen")
                    }
                }
            }
            IconButton(onClick = onClose, modifier = Modifier.testTag("messageBannerClose")) {
                Icon(Icons.Filled.Close, "Meldung schließen", tint = tones.textSecondary)
            }
        }
    }
}

/**
 * Zeigt [message] animiert oben an; Erfolg und Hinweise blenden nach wenigen Sekunden aus ([Feedback.autoDismissMillis]),
 * Fehler und Warnungen bleiben bis zum Schließen.
 */
@Composable
fun MessageBannerHost(message: BannerMessage?, onDismiss: (Long) -> Unit, modifier: Modifier = Modifier) {
    LaunchedEffect(message?.id) {
        val current = message ?: return@LaunchedEffect
        Feedback.autoDismissMillis(current.feedback.kind)?.let {
            delay(it)
            onDismiss(current.id)
        }
    }
    AnimatedVisibility(visible = message != null, modifier = modifier,
        enter = slideInVertically { -it } + fadeIn(), exit = slideOutVertically { -it } + fadeOut()) {
        message?.let { MessageBanner(it.feedback, onClose = { onDismiss(it.id) }, modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp), onRetry = it.retry) }
    }
}

/** Fehler der Einrichtung bzw. Anmeldung als Banner (ohne Animation, oben über dem Formular). */
@Composable
fun FeedbackBanner(feedback: Feedback?, onClose: () -> Unit, onRetry: (() -> Unit)? = null, modifier: Modifier = Modifier) {
    if (feedback == null) return
    MessageBanner(feedback, onClose, modifier, onRetry = if (feedback.retryable) onRetry else null)
}

/**
 * Bildschirmfehler (z. B. Speichern fehlgeschlagen) an das Banner der Hauptansicht oben übergeben; [onShown] setzt den
 * lokalen Fehler zurück, damit er nicht doppelt erscheint.
 */
@Composable
fun ErrorToBanner(error: String?, onShown: () -> Unit) {
    val model = LocalModel.current
    androidx.compose.runtime.LaunchedEffect(error) {
        if (error != null) {
            model.error(error)
            onShown()
        }
    }
}

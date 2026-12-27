package de.estrichone.android.ui

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.shape.CircleShape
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
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.LocalAccessibilityManager
import androidx.compose.ui.semantics.CustomAccessibilityAction
import androidx.compose.ui.semantics.customActions
import androidx.compose.ui.text.font.FontWeight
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

/** Erhöhte, deckende Fläche für Meldungen: hell weiß, dunkel eine Stufe heller als die Karten. */
@Composable
private fun messageSurface(): Color = if (tones.dark) MaterialTheme.colorScheme.surfaceContainerHigh else tones.card

/** Kurzmeldung (Erfolg, Hinweis): schlanke Kapsel über dem Inhalt, blendet selbst aus. */
private val Feedback.isToast get() = kind == FeedbackKind.Success || kind == FeedbackKind.Info

/**
 * Kurzmeldung als kompakte Kapsel (Erfolg, Hinweis): Symbol in der Farbe der Art und Text, keine Schaltflächen.
 * Antippen schließt sie; lange Texte und große Schrift brechen um. TalkBack kündigt sie an (Live-Region).
 */
@Composable
fun MessageToast(feedback: Feedback, onClose: () -> Unit, modifier: Modifier = Modifier) {
    val (accent, _) = colors(feedback.kind)
    val shape = if (feedback.text.length <= 48) RoundedCornerShape(percent = 50) else RoundedCornerShape(24.dp)
    Surface(
        onClick = onClose,
        modifier = modifier.widthIn(max = 560.dp).heightIn(min = 48.dp).testTag("messageToast")
            .semantics {
                liveRegion = LiveRegionMode.Polite
                customActions = listOf(CustomAccessibilityAction("Meldung schließen") { onClose(); true })
            },
        shape = shape,
        color = messageSurface(),
        border = BorderStroke(0.5.dp, tones.separator),
        shadowElevation = 6.dp,
    ) {
        Row(Modifier.padding(start = 14.dp, end = 18.dp, top = 12.dp, bottom = 12.dp), verticalAlignment = Alignment.CenterVertically) {
            Icon(symbol(feedback.kind), null, tint = accent, modifier = Modifier.size(20.dp))
            Spacer(Modifier.width(8.dp))
            Text(feedback.text, style = MaterialTheme.typography.bodyMedium.copy(fontWeight = FontWeight.SemiBold),
                color = MaterialTheme.colorScheme.onSurface,
                modifier = Modifier.semantics { contentDescription = feedback.announcement })
        }
    }
}

/**
 * Meldung, die stehen bleibt (Fehler, Warnung): deckende Karte mit Symbol, Text, ggf. „Erneut versuchen“ und Schließen.
 * Gleiche Formensprache wie die Kurzmeldung; die Farbe tragen nur Symbol und eine feine Kante. Text bricht bei großer
 * Schrift um, TalkBack kündigt die Meldung an (Live-Region), Dunkelmodus über die Tones.
 */
@Composable
fun MessageBanner(feedback: Feedback, onClose: () -> Unit, modifier: Modifier = Modifier, onRetry: (() -> Unit)? = null) {
    val (accent, _) = colors(feedback.kind)
    val shape = RoundedCornerShape(CardRadius)
    Surface(
        modifier = modifier.widthIn(max = 640.dp).fillMaxWidth().testTag("messageBanner")
            .semantics {
                liveRegion = if (feedback.kind == FeedbackKind.Error) LiveRegionMode.Assertive else LiveRegionMode.Polite
            },
        shape = shape,
        color = messageSurface(),
        border = BorderStroke(1.dp, accent.copy(alpha = 0.28f)),
        shadowElevation = 4.dp,
    ) {
        Row(Modifier.padding(start = 14.dp, top = 12.dp, bottom = 12.dp, end = 4.dp), verticalAlignment = Alignment.Top) {
            Icon(symbol(feedback.kind), null, tint = accent, modifier = Modifier.padding(top = 1.dp).size(20.dp))
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                Text(feedback.text, style = MaterialTheme.typography.bodyMedium.copy(fontWeight = FontWeight.SemiBold),
                    color = MaterialTheme.colorScheme.onSurface,
                    modifier = Modifier.semantics { contentDescription = feedback.announcement })
                if (onRetry != null) {
                    TextButton(onClick = { onClose(); onRetry() }, contentPadding = PaddingValues(horizontal = 0.dp),
                        modifier = Modifier.heightIn(min = 48.dp).testTag("messageBannerRetry")) {
                        Text("Erneut versuchen")
                    }
                }
            }
            IconButton(onClick = onClose, modifier = Modifier.size(40.dp).offset(y = (-8).dp).testTag("messageBannerClose")) {
                Box(Modifier.size(26.dp).background(tones.fill, CircleShape), contentAlignment = Alignment.Center) {
                    Icon(Icons.Filled.Close, "Meldung schließen", tint = tones.textSecondary, modifier = Modifier.size(16.dp))
                }
            }
        }
    }
}

/**
 * Zeigt [message] animiert oben an. Erfolg und Hinweise erscheinen als Kapsel über dem Inhalt und blenden nach wenigen
 * Sekunden aus ([Feedback.autoDismissMillis], mit Bedienungshilfen so lange wie vom System empfohlen); Fehler und
 * Warnungen bleiben als Karte bis zum Schließen.
 */
@Composable
fun MessageBannerHost(message: BannerMessage?, onDismiss: (Long) -> Unit, modifier: Modifier = Modifier) {
    val accessibility = LocalAccessibilityManager.current
    LaunchedEffect(message?.id) {
        val current = message ?: return@LaunchedEffect
        if (Live.holdsMessages) return@LaunchedEffect
        Feedback.autoDismissMillis(current.feedback.kind)?.let {
            delay(accessibility?.calculateRecommendedTimeoutMillis(it, containsIcons = true, containsText = true) ?: it)
            onDismiss(current.id)
        }
    }
    // Beim Ausblenden die letzte Meldung weiter zeigen, damit sie sichtbar herausgleitet.
    var last by remember { mutableStateOf(message) }
    if (message != null) last = message
    AnimatedVisibility(visible = message != null, modifier = modifier,
        enter = slideInVertically { -it / 2 } + fadeIn(), exit = slideOutVertically { -it / 2 } + fadeOut()) {
        last?.let {
            if (it.feedback.isToast) {
                Box(Modifier.fillMaxWidth().padding(horizontal = 24.dp, vertical = 8.dp), contentAlignment = Alignment.TopCenter) {
                    MessageToast(it.feedback, onClose = { onDismiss(it.id) })
                }
            } else {
                MessageBanner(it.feedback, onClose = { onDismiss(it.id) }, modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp), onRetry = it.retry)
            }
        }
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

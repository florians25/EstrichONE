package de.estrichone.android.ui

import android.content.Intent
import android.speech.RecognizerIntent
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.wrapContentHeight
import androidx.compose.foundation.layout.wrapContentWidth
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Edit
import androidx.compose.material.icons.automirrored.filled.KeyboardArrowRight
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.CloudOff
import androidx.compose.material.icons.filled.CloudUpload
import androidx.compose.material.icons.filled.ErrorOutline
import androidx.compose.material.icons.filled.Mic
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.MutableState
import androidx.compose.runtime.State
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import de.estrichone.android.Session
import de.estrichone.core.ApiException
import de.estrichone.core.ServerProblem
import de.estrichone.core.BauaktePhase
import de.estrichone.core.BauakteStatus
import de.estrichone.core.ChatLimits
import de.estrichone.core.SyncOutcome
import de.estrichone.core.SyncState
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

// Bausteine der Oberfläche (wie ios/EstrichONE/Design): Karten auf grauem Grund, Zeilen mit Symbolkachel, Statusfarben.

/** Regelmäßiges Nachladen (Chat, Countdown); in Screenshot-Tests aus, damit die Oberfläche zur Ruhe kommt. */
object Live {
    @Volatile
    var polling = true

    /** Feste Uhrzeit für Screenshots (sonst `null`: die echte Uhr). */
    @Volatile
    var fixedTime: java.time.LocalTime? = null

    /** Screenshots: Kurzmeldungen stehen lassen, bis die Aufnahme fertig ist. */
    @Volatile
    var holdsMessages = false

    /** Tablet: „Bauakte vor Ort“ als Vorgabe, solange nichts gewählt ist (Screenshots schalten es für die übrigen Szenen ab). */
    @Volatile
    var onSiteDefault = true

    /** Uhrzeit für „Jetzt“/„in 2 Std.“ auf Heute. */
    fun clock(): java.time.LocalTime = fixedTime ?: java.time.LocalTime.now(de.estrichone.core.Dates.zone)
}

object Space {
    val xs = 4.dp
    val s = 8.dp
    val m = 12.dp
    val l = 16.dp
    val xl = 24.dp
    val section = 28.dp
}

/** Weiße (dunkel: graue) Karte mit Standardecken (Material 3, 16 dp). */
@Composable
fun SectionCard(modifier: Modifier = Modifier, padding: PaddingValues = PaddingValues(0.dp), content: @Composable ColumnScope.() -> Unit) {
    Surface(modifier = modifier.fillMaxWidth(), shape = RoundedCornerShape(16.dp), color = tones.card, tonalElevation = 0.dp) {
        Column(Modifier.padding(padding), content = content)
    }
}

/**
 * Zeile [index] von [count] einer Karte, die über mehrere Listenelemente geht (LazyColumn): oben bzw. unten abgerundet,
 * Trennlinie zwischen den Zeilen. So bleibt die Kartenoptik erhalten, ohne alle Zeilen auf einmal zu zeichnen.
 */
@Composable
fun CardSlot(index: Int, count: Int, divider: Dp = 16.dp, content: @Composable ColumnScope.() -> Unit) {
    val top = if (index == 0) 16.dp else 0.dp
    val bottom = if (index == count - 1) 16.dp else 0.dp
    Surface(Modifier.fillMaxWidth(), shape = RoundedCornerShape(topStart = top, topEnd = top, bottomStart = bottom, bottomEnd = bottom), color = tones.card) {
        Column {
            if (index > 0) RowDivider(divider)
            content()
        }
    }
}

/** Überschrift eines Abschnitts mit optionaler Aktion rechts („Alle (5)“). */
@Composable
fun SectionHeader(title: String, modifier: Modifier = Modifier, action: String? = null, onAction: (() -> Unit)? = null) {
    Row(modifier.fillMaxWidth().padding(top = Space.xl, bottom = Space.s, start = 4.dp, end = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(title, style = SectionTitle, modifier = Modifier.weight(1f).semantics { this.contentDescription = title })
        if (action == "Bearbeiten" && onAction != null) {
            // Stift rechts, nur mit Recht zum Bearbeiten.
            androidx.compose.material3.IconButton(onClick = onAction) {
                Icon(Icons.Outlined.Edit, "$title bearbeiten", tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(20.dp))
            }
        } else if (action != null && onAction != null) {
            // Mindestens 48 dp hoch: auch mit Handschuhen gut zu treffen.
            Row(Modifier.heightIn(min = 48.dp).clip(RoundedCornerShape(8.dp)).clickable(role = Role.Button, onClick = onAction).padding(horizontal = 6.dp, vertical = 4.dp),
                verticalAlignment = Alignment.CenterVertically) {
                Text(action, color = MaterialTheme.colorScheme.primary, style = MaterialTheme.typography.labelLarge)
                Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(20.dp))
            }
        }
    }
}

/** Kleine Gruppenüberschrift in Listen („Heute im Einsatz“). */
@Composable
fun GroupLabel(text: String, modifier: Modifier = Modifier) {
    Text(text, style = MaterialTheme.typography.titleSmall, color = tones.textSecondary,
        modifier = modifier.padding(start = 20.dp, top = Space.l, bottom = Space.s))
}

/** Symbol vor Zeilen – schlicht wie in Material-3-Listen (ohne getönte Kachel); `background` bleibt aus Kompatibilität. */
@Composable
@Suppress("UNUSED_PARAMETER")
fun IconTile(icon: ImageVector, tint: Color = MaterialTheme.colorScheme.primary, background: Color = tones.infoSoft, size: Dp = 36.dp) {
    Box(Modifier.size(size), contentAlignment = Alignment.Center) {
        Icon(icon, null, tint = tint, modifier = Modifier.size(24.dp))
    }
}

/** Zeile in einer Karte: Symbol, Titel, Untertitel, Wert bzw. Pfeil. */
@Composable
fun RowItem(
    title: String,
    modifier: Modifier = Modifier,
    icon: ImageVector? = null,
    iconTint: Color = MaterialTheme.colorScheme.primary,
    iconBackground: Color = tones.infoSoft,
    subtitle: String? = null,
    value: String? = null,
    showChevron: Boolean = false,
    titleColor: Color = Color.Unspecified,
    onClick: (() -> Unit)? = null,
    trailing: (@Composable RowScope.() -> Unit)? = null,
) {
    Row(
        modifier.fillMaxWidth().heightIn(min = 56.dp)
            .then(if (onClick != null) Modifier.clickable(role = Role.Button, onClick = onClick) else Modifier)
            .padding(horizontal = Space.l, vertical = 10.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        if (icon != null) {
            IconTile(icon, iconTint, iconBackground)
            Spacer(Modifier.width(Space.m))
        }
        Column(Modifier.weight(1f)) {
            Text(title, style = MaterialTheme.typography.bodyLarge, color = titleColor)
            if (!subtitle.isNullOrBlank()) Text(subtitle, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary)
        }
        if (value != null) Text(value, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = Modifier.padding(start = Space.s))
        trailing?.invoke(this)
        if (showChevron) Icon(Icons.AutoMirrored.Filled.KeyboardArrowRight, null, tint = tones.textTertiary, modifier = Modifier.padding(start = 4.dp))
    }
}

/**
 * Eine Angabe in Detailansichten (Bauakte, Basisdaten, Baustellenbedingungen, Kundenkarte, Lexware Office), wie ein ListItem von
 * Material 3 mit Überzeile: Symbol links, Bezeichnung klein und sekundär oben, Wert darunter. Der Wert steht immer linksbündig unter
 * der Bezeichnung und bricht vollständig um, ob kurz oder lang; alle Zeilen haben dieselben Abstände. TalkBack liest
 * „Bezeichnung: Wert“. Rechts optional ein Zubehör (Stift, Pfeil, Stern).
 */
@Composable
fun ValueRow(
    label: String,
    value: String?,
    modifier: Modifier = Modifier,
    icon: ImageVector? = null,
    iconTint: Color = MaterialTheme.colorScheme.primary,
    valueColor: Color = Color.Unspecified,
    note: String? = null,
    onClick: (() -> Unit)? = null,
    onClickLabel: String? = null,
    trailing: (@Composable RowScope.() -> Unit)? = null,
) {
    val shown = value ?: "Keine Angabe"
    Row(
        modifier.fillMaxWidth().heightIn(min = 56.dp)
            .then(if (onClick != null) Modifier.clickable(onClickLabel = onClickLabel, role = Role.Button, onClick = onClick) else Modifier)
            .padding(horizontal = Space.l, vertical = Space.m),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        if (icon != null) {
            // Oben neben der Bezeichnung, auch wenn der Wert über mehrere Zeilen geht.
            Icon(icon, null, tint = iconTint, modifier = Modifier.align(Alignment.Top).size(24.dp))
            Spacer(Modifier.width(Space.l))
        }
        Column(Modifier.weight(1f).clearAndSetSemantics { contentDescription = listOfNotNull("$label: $shown", note).joinToString(", ") }) {
            Text(label, style = MaterialTheme.typography.labelLarge, color = tones.textSecondary)
            Text(shown, style = MaterialTheme.typography.bodyLarge, textAlign = TextAlign.Start,
                color = if (value == null) tones.textTertiary else if (valueColor == Color.Unspecified) MaterialTheme.colorScheme.onSurface else valueColor)
            if (!note.isNullOrBlank()) Text(note, style = MaterialTheme.typography.bodySmall, color = tones.textSecondary)
        }
        trailing?.invoke(this)
    }
}

@Composable
fun RowDivider(inset: Dp = 64.dp) {
    HorizontalDivider(Modifier.padding(start = inset), color = tones.separator)
}

/** Runde Schaltfläche mit Symbol (Anrufen, Route): 48 dp Trefferfläche, ruhige getönte Fläche (Material 3). */
@Composable
fun CircleAction(icon: ImageVector, label: String, onClick: () -> Unit, tint: Color = MaterialTheme.colorScheme.primary, background: Color = tones.infoSoft) {
    Box(
        Modifier.size(48.dp).clip(CircleShape).clickable(role = Role.Button, onClick = onClick).semantics { contentDescription = label },
        contentAlignment = Alignment.Center,
    ) {
        Box(Modifier.size(40.dp).clip(CircleShape).background(background), contentAlignment = Alignment.Center) {
            Icon(icon, null, tint = tint, modifier = Modifier.size(20.dp))
        }
    }
}

/**
 * Beschriftete Schnellaktion (Route, Anrufen, Chat, Bauakte): kleines Symbol in getönter Kapsel, darunter die Beschriftung, wie
 * die Navigationsleiste von Material 3. Mindestens 56 dp hoch (Tippfläche über 48 dp). Mehrere davon teilen sich eine Zeile gleichmäßig.
 */
@Composable
fun QuickAction(icon: ImageVector, label: String, modifier: Modifier = Modifier, enabled: Boolean = true, primary: Boolean = false, clickLabel: String? = null,
                onClick: () -> Unit) {
    val container = if (primary) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.primaryContainer
    val content = if (primary) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onPrimaryContainer
    Column(
        modifier.heightIn(min = 56.dp).clip(RoundedCornerShape(12.dp)).clickable(enabled = enabled, role = Role.Button, onClickLabel = clickLabel ?: label, onClick = onClick)
            .alpha(if (enabled) 1f else 0.38f).padding(vertical = 4.dp),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
    ) {
        Box(Modifier.size(width = 48.dp, height = 28.dp).clip(RoundedCornerShape(14.dp)).background(container), contentAlignment = Alignment.Center) {
            Icon(icon, null, tint = content, modifier = Modifier.size(18.dp))
        }
        Spacer(Modifier.height(4.dp))
        Text(label, style = MaterialTheme.typography.labelMedium, color = MaterialTheme.colorScheme.onSurface, maxLines = 1, softWrap = false,
            overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center)
    }
}

/** Zeile gleich breiter [QuickAction]s. */
@Composable
fun QuickActionRow(modifier: Modifier = Modifier, content: @Composable RowScope.() -> Unit) {
    Row(modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(4.dp), verticalAlignment = Alignment.Top, content = content)
}

/** Eine Aktion für [ActionButtonRow]: Symbol, kurze Beschriftung, optional Testkennung und ausführliche Beschreibung für TalkBack. */
data class RowAction(val icon: ImageVector, val label: String, val tag: String? = null, val description: String? = null, val onClick: () -> Unit)

/**
 * Reihe gleichrangiger Aktionen in einer Karte (Einplanen, Mitarbeiter, Verschieben): alle gleich breit und gleich hoch, Symbol über
 * einzeiliger Beschriftung wie [QuickAction], nie umbrochen. Bei sehr großer Schrift stehen die Aktionen untereinander über die
 * ganze Breite, Symbol links neben dem Text.
 */
@Composable
fun ActionButtonRow(actions: List<RowAction>, modifier: Modifier = Modifier) {
    if (actions.isEmpty()) return
    val stacked = androidx.compose.ui.platform.LocalDensity.current.fontScale >= 1.5f
    if (stacked) {
        Column(modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            actions.forEach { action ->
                Row(
                    Modifier.fillMaxWidth().heightIn(min = 56.dp).clip(RoundedCornerShape(12.dp)).background(MaterialTheme.colorScheme.primaryContainer)
                        .clickable(role = Role.Button, onClickLabel = action.description ?: action.label, onClick = action.onClick)
                        .then(if (action.tag != null) Modifier.testTag(action.tag) else Modifier).padding(horizontal = 16.dp, vertical = 8.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Icon(action.icon, null, tint = MaterialTheme.colorScheme.onPrimaryContainer, modifier = Modifier.size(24.dp))
                    Spacer(Modifier.width(12.dp))
                    Text(action.label, style = MaterialTheme.typography.labelLarge, color = MaterialTheme.colorScheme.onPrimaryContainer)
                }
            }
        }
    } else {
        QuickActionRow(modifier) {
            actions.forEach { action ->
                QuickAction(action.icon, action.label, Modifier.weight(1f).then(if (action.tag != null) Modifier.testTag(action.tag) else Modifier),
                    clickLabel = action.description, onClick = action.onClick)
            }
        }
    }
}

/** Kennzahl mit Beschriftung (Mein Tag): große Zahl, darunter kurze Beschriftung; antippbar. */
@Composable
fun StatTile(value: String, label: String, modifier: Modifier = Modifier, accent: Color = MaterialTheme.colorScheme.onSurface, onClick: (() -> Unit)? = null) {
    Column(
        modifier.clip(RoundedCornerShape(12.dp)).background(tones.card)
            .then(if (onClick != null) Modifier.clickable(role = Role.Button, onClick = onClick) else Modifier)
            .heightIn(min = 72.dp).padding(horizontal = 12.dp, vertical = 10.dp),
        verticalArrangement = Arrangement.Center,
    ) {
        Text(value, style = MaterialTheme.typography.headlineSmall, fontWeight = FontWeight.SemiBold, color = accent, maxLines = 1)
        Text(label, style = MaterialTheme.typography.labelMedium, color = tones.textSecondary, maxLines = 2, overflow = TextOverflow.Ellipsis)
    }
}

/**
 * Statusfarben der Bauakte: eine zentrale Definition für Text bzw. Punkt ([statusColor]) und helle Fläche ([statusSoft]).
 * Gilt für Listen, Kopf der Bauakte, Heute und Kunden.
 */
@Composable
fun statusColor(status: BauakteStatus): Color = when (status) {
    BauakteStatus.InProgress -> tones.info
    BauakteStatus.Drying -> tones.warning
    BauakteStatus.Planned -> tones.textSecondary
    BauakteStatus.Inquiry -> if (tones.dark) Color(0xFFB79BFF) else Color(0xFF7B4FD0)
    BauakteStatus.Completed -> tones.success
    BauakteStatus.Cancelled -> tones.danger
}

@Composable
fun statusSoft(status: BauakteStatus): Color = when (status) {
    BauakteStatus.InProgress -> tones.infoSoft
    BauakteStatus.Drying -> tones.warningSoft
    BauakteStatus.Planned -> tones.fill
    BauakteStatus.Inquiry -> if (tones.dark) Color(0xFF2A2140) else Color(0xFFF1EBFC)
    BauakteStatus.Completed -> tones.successSoft
    BauakteStatus.Cancelled -> tones.dangerSoft
}

/** „● In Ausführung“. */
@Composable
fun StatusLabel(status: BauakteStatus, short: Boolean = true, modifier: Modifier = Modifier) {
    val color = statusColor(status)
    Row(modifier, verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(8.dp).clip(CircleShape).background(color))
        Spacer(Modifier.width(6.dp))
        Text(if (short && status == BauakteStatus.Drying) "Trocknung" else status.label, style = MaterialTheme.typography.labelLarge, color = color)
    }
}

/** Status als Kennzeichen mit heller Fläche (Listen, Kopf der Bauakte). */
@Composable
fun StatusChip(status: BauakteStatus, modifier: Modifier = Modifier, short: Boolean = true, dropDown: Boolean = false) {
    val color = statusColor(status)
    Row(modifier.clip(RoundedCornerShape(8.dp)).background(statusSoft(status)).padding(start = 8.dp, end = if (dropDown) 2.dp else 8.dp, top = 3.dp, bottom = 3.dp),
        verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(6.dp).clip(CircleShape).background(color))
        Spacer(Modifier.width(6.dp))
        Text(if (short && status == BauakteStatus.Drying) "Trocknung" else status.label, style = MaterialTheme.typography.labelMedium,
            fontWeight = FontWeight.SemiBold, color = color, maxLines = 1)
        if (dropDown) Icon(Icons.Filled.ArrowDropDown, "Status ändern", tint = color, modifier = Modifier.size(18.dp))
    }
}

/** Farbe einer Phase (feines Statusmodell); Phasen ohne eigene Farbe wie ihr grober Status. */
@Composable
fun phaseColor(phase: BauaktePhase): Color = when (phase) {
    BauaktePhase.Quoted, BauaktePhase.Inquiry -> statusColor(BauakteStatus.Inquiry)
    BauaktePhase.ReadyForCovering, BauaktePhase.Accepted, BauaktePhase.Invoiced -> tones.success
    BauaktePhase.Review, BauaktePhase.Paused -> tones.warning
    BauaktePhase.Declined -> tones.danger
    else -> statusColor(phase.status)
}

@Composable
fun phaseSoft(phase: BauaktePhase): Color = when (phase) {
    BauaktePhase.Quoted, BauaktePhase.Inquiry -> statusSoft(BauakteStatus.Inquiry)
    BauaktePhase.ReadyForCovering, BauaktePhase.Accepted, BauaktePhase.Invoiced -> tones.successSoft
    BauaktePhase.Review, BauaktePhase.Paused -> tones.warningSoft
    BauaktePhase.Declined -> tones.dangerSoft
    else -> statusSoft(phase.status)
}

/** „● Belegreif“ (Phase). */
@Composable
fun PhaseLabel(phase: BauaktePhase, modifier: Modifier = Modifier) {
    val color = phaseColor(phase)
    Row(modifier, verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(8.dp).clip(CircleShape).background(color))
        Spacer(Modifier.width(6.dp))
        Text(phase.label, style = MaterialTheme.typography.labelLarge, color = color)
    }
}

/** Phase als Kennzeichen mit heller Fläche (Listen, Kopf der Bauakte, Heute). */
@Composable
fun PhaseChip(phase: BauaktePhase, modifier: Modifier = Modifier, dropDown: Boolean = false) {
    val color = phaseColor(phase)
    Row(modifier.clip(RoundedCornerShape(8.dp)).background(phaseSoft(phase)).padding(start = 8.dp, end = if (dropDown) 2.dp else 8.dp, top = 3.dp, bottom = 3.dp),
        verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(6.dp).clip(CircleShape).background(color))
        Spacer(Modifier.width(6.dp))
        Text(phase.label, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold, color = color, maxLines = 1)
        if (dropDown) Icon(Icons.Filled.ArrowDropDown, "Status ändern", tint = color, modifier = Modifier.size(18.dp))
    }
}

/** Kleiner Hinweis mit Hintergrund („Mangel“, „in 2 Tagen“). */
@Composable
fun Pill(text: String, color: Color, background: Color, icon: ImageVector? = null, modifier: Modifier = Modifier) {
    Row(modifier.clip(RoundedCornerShape(8.dp)).background(background).padding(horizontal = 8.dp, vertical = 3.dp),
        verticalAlignment = Alignment.CenterVertically) {
        if (icon != null) {
            Icon(icon, null, tint = color, modifier = Modifier.size(14.dp))
            Spacer(Modifier.width(4.dp))
        }
        Text(text, color = color, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold, maxLines = 1)
    }
}

/** Kennzahl in der Kopfzeile der Bauakte („142,5 m²“). */
@Composable
fun Tag(text: String) {
    Text(text, style = MaterialTheme.typography.labelMedium, color = tones.textSecondary)
}

/** Zahl als Abzeichen. */
@Composable
fun CountBadge(count: Int, modifier: Modifier = Modifier) {
    if (count <= 0) return
    Box(modifier.heightIn(min = 18.dp).widthIn(min = 18.dp).clip(CircleShape).background(tones.badge).padding(horizontal = 5.dp),
        contentAlignment = Alignment.Center) {
        Text(if (count > 99) "99+" else count.toString(), color = Color.White, style = MaterialTheme.typography.labelSmall, fontWeight = FontWeight.Bold)
    }
}

/** Kennzeichnung eines noch nicht übertragenen bzw. abgelehnten Datensatzes. */
@Composable
fun SyncMark(state: SyncState) {
    when (state) {
        SyncState.Pending -> Icon(Icons.Filled.CloudUpload, "Wird übertragen", tint = tones.textTertiary, modifier = Modifier.size(16.dp))
        SyncState.Problem -> Icon(Icons.Filled.ErrorOutline, "Nicht übertragen", tint = tones.danger, modifier = Modifier.size(16.dp))
        SyncState.Synced -> Unit
    }
}

/** Großer Aktionsknopf (Foto, Tagebuch, Mangel, Akte) wie auf iOS. */
@Composable
fun ActionTile(icon: ImageVector, label: String, primary: Boolean = false, modifier: Modifier = Modifier, onClick: () -> Unit) {
    val bg = if (primary) MaterialTheme.colorScheme.primary else tones.fill
    val fg = if (primary) MaterialTheme.colorScheme.onPrimary else MaterialTheme.colorScheme.onSurface
    Column(
        modifier.heightIn(min = 76.dp).clip(RoundedCornerShape(16.dp)).background(bg).clickable(role = Role.Button, onClick = onClick)
            .padding(vertical = 12.dp, horizontal = 4.dp),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
    ) {
        Icon(icon, null, tint = if (primary) fg else MaterialTheme.colorScheme.primary, modifier = Modifier.size(26.dp))
        Spacer(Modifier.height(6.dp))
        Text(label, color = fg, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis,
            textAlign = TextAlign.Center)
    }
}

/** Leerer Zustand mit Symbol und Erklärung. */
@Composable
fun EmptyState(icon: ImageVector, title: String, text: String? = null, modifier: Modifier = Modifier, action: (@Composable () -> Unit)? = null) {
    Column(modifier.fillMaxWidth().padding(horizontal = 32.dp, vertical = 40.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Box(Modifier.size(64.dp).clip(CircleShape).background(tones.fill), contentAlignment = Alignment.Center) {
            Icon(icon, null, tint = tones.textTertiary, modifier = Modifier.size(30.dp))
        }
        Spacer(Modifier.height(Space.m))
        Text(title, style = MaterialTheme.typography.titleMedium, textAlign = TextAlign.Center)
        if (text != null) {
            Spacer(Modifier.height(4.dp))
            Text(text, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, textAlign = TextAlign.Center)
        }
        if (action != null) {
            Spacer(Modifier.height(Space.l))
            action()
        }
    }
}

/** Runder Kreis mit Initialen. */
@Composable
fun Avatar(initials: String, size: Dp = 44.dp, background: Color = tones.infoSoft, color: Color = MaterialTheme.colorScheme.primary) {
    Box(Modifier.size(size).clip(CircleShape).background(background), contentAlignment = Alignment.Center) {
        Text(initials, color = color, fontWeight = FontWeight.SemiBold, style = if (size > 48.dp) MaterialTheme.typography.titleLarge else MaterialTheme.typography.titleSmall)
    }
}

/** Hinweisleiste (Demo, Offline, Wartung). */
@Composable
fun Banner(text: String, icon: ImageVector, color: Color, background: Color, modifier: Modifier = Modifier, action: String? = null, onAction: (() -> Unit)? = null) {
    Row(modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).background(background).padding(horizontal = 14.dp, vertical = 10.dp),
        verticalAlignment = Alignment.CenterVertically) {
        Icon(icon, null, tint = color, modifier = Modifier.size(20.dp))
        Spacer(Modifier.width(10.dp))
        Text(text, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
        if (action != null && onAction != null) {
            Text(action, color = MaterialTheme.colorScheme.primary, style = MaterialTheme.typography.labelLarge,
                modifier = Modifier.heightIn(min = 48.dp).clip(RoundedCornerShape(8.dp)).clickable(role = Role.Button, onClick = onAction)
                    .wrapContentHeight(Alignment.CenterVertically).padding(horizontal = 8.dp, vertical = 6.dp))
        }
    }
}

@Composable
fun OfflineBanner(session: Session) {
    val status = session.status.collectAsState().value
    val notices = session.notices.collectAsState().value
    status.maintenanceMessage?.let {
        // Mit den Einzelheiten vom Server steht die Wartung schon als Karte auf „Heute“ bzw. als Leiste oben.
        if (notices?.maintenance?.active == true) return
        Banner("Wartung: $it Erfasstes bleibt auf dem Gerät.", Icons.Filled.ErrorOutline, tones.warning, tones.warningSoft, Modifier.padding(bottom = Space.s))
        return
    }
    // Server nicht erreichbar bzw. gestört: ruhige Leiste, Gespeichertes bleibt nutzbar, Erfasstes wartet in der Outbox.
    val problem = status.failure ?: when (val outcome = status.outcome) {
        SyncOutcome.Offline -> ServerProblem.unreachable()
        is SyncOutcome.Failed -> ServerProblem.of(outcome.error)?.takeIf { it.keepsLocalDataUsable }
        else -> null
    }
    if (problem != null) {
        ServerStateBanner(problem, Modifier.padding(bottom = Space.s), onRetry = { session.synchronizeNow() },
            onDetails = status.failure?.let { { session.showOutage(true) } })
    }
}

/** Mikrofon: Android-Spracheingabe, Ergebnis wird an den Text angehängt. */
@Composable
fun DictationButton(onText: (String) -> Unit) {
    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
        result.data?.getStringArrayListExtra(RecognizerIntent.EXTRA_RESULTS)?.firstOrNull()?.let(onText)
    }
    val context = LocalContext.current
    IconButton(onClick = {
        val intent = Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH)
            .putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
            .putExtra(RecognizerIntent.EXTRA_LANGUAGE, "de-DE")
            .putExtra(RecognizerIntent.EXTRA_PROMPT, "Sprechen Sie jetzt")
        if (intent.resolveActivity(context.packageManager) != null) launcher.launch(intent)
    }) { Icon(Icons.Filled.Mic, "Diktieren") }
}

fun appendDictation(current: String, spoken: String) = ChatLimits.appendDictation(current, spoken)

// Laden mit Fehleranzeige

sealed interface Load<out T> {
    data object Loading : Load<Nothing>
    data class Done<T>(val value: T) : Load<T>
    /** [problem]: Server nicht erreichbar, Zeitüberschreitung, Wartung, 5xx, abgelaufen, keine Berechtigung, nicht gefunden. */
    data class Failed(val message: String, val problem: ServerProblem? = null) : Load<Nothing>
}

suspend fun <T> attempt(fetch: suspend () -> T): Load<T> = try {
    Load.Done(withContext(Dispatchers.IO) { fetch() })
} catch (e: ApiException) {
    Load.Failed(e.message ?: "Fehler", ServerProblem.of(e))
}

/** Lädt bei Änderung von [key] neu; Fehler der API werden als Text angezeigt. */
@Composable
fun <T> rememberLoad(key: Any?, fetch: suspend () -> T): MutableState<Load<T>> {
    val state = remember(key) { mutableStateOf<Load<T>>(Load.Loading) }
    LaunchedEffect(key, state.value is Load.Loading) {
        if (state.value is Load.Loading) state.value = attempt(fetch)
    }
    return state
}

/** Abfrage mit Nachladen: zeigt den letzten Stand sofort und lädt im Hintergrund nach (ohne blockierenden Ladekreis). */
class Refreshable<T> internal constructor(val load: Load<T>, val refreshing: Boolean, private val trigger: MutableState<Int>) {
    val value: T? get() = (load as? Load.Done<T>)?.value

    fun refresh() {
        trigger.value++
    }
}

/**
 * Wie [rememberLoad], aber mit Zwischenspeicher in der Sitzung ([cacheKey]): Beim Wiederöffnen erscheint der letzte Stand
 * sofort, ein Fehler beim Nachladen überschreibt geladene Daten nicht.
 */
@Composable
fun <T> rememberRefreshable(cacheKey: String, fetch: suspend () -> T): Refreshable<T> {
    val session = LocalSession.current
    @Suppress("UNCHECKED_CAST")
    val state = remember(cacheKey) { mutableStateOf<Load<T>>((session.memo[cacheKey] as? T)?.let { Load.Done(it) } ?: Load.Loading) }
    val refreshing = remember(cacheKey) { mutableStateOf(false) }
    val trigger = remember(cacheKey) { mutableStateOf(0) }
    LaunchedEffect(cacheKey, trigger.value) {
        refreshing.value = true
        val result = attempt(fetch)
        if (result is Load.Done) result.value?.let { session.memo[cacheKey] = it }
        if (result is Load.Done || state.value !is Load.Done) state.value = result
        refreshing.value = false
    }
    return Refreshable(state.value, refreshing.value, trigger)
}

/** Ergebnis einer Abfrage auf den lokalen Stand; neu bei jeder Änderung (Revision). */
@Composable
fun <T> Session.local(vararg keys: Any?, query: () -> T): State<T> {
    val revision = store.revision.collectAsState().value
    return produceState(initialValue = remember(*keys) { query() }, revision, *keys) { value = query() }
}

/** Platzhalter beim ersten Laden: graue Zeilen in einer Karte statt eines Drehkreisels. */
@Composable
fun SkeletonRows(rows: Int = 5, modifier: Modifier = Modifier) {
    SectionCard(modifier.padding(top = Space.s).semantics { contentDescription = "Wird geladen" }) {
        repeat(rows) { index ->
            if (index > 0) RowDivider(16.dp)
            Column(Modifier.fillMaxWidth().heightIn(min = 56.dp).padding(horizontal = 16.dp, vertical = 12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Box(Modifier.fillMaxWidth(if (index % 2 == 0) 0.7f else 0.55f).height(14.dp).clip(RoundedCornerShape(4.dp)).background(tones.fill))
                Box(Modifier.fillMaxWidth(0.4f).height(12.dp).clip(RoundedCornerShape(4.dp)).background(tones.fill))
            }
        }
    }
}

/**
 * Laden, Fehler, Inhalt. Fehler des Servers erscheinen als einheitlicher Zustand ([ServerStateView]): mit [onRetry]
 * versucht die Seite es selbst erneut und bietet „Erneut versuchen“; Fehlernummer bei Serverfehlern.
 */
@Composable
fun LoadView(load: Load<*>, onRetry: (() -> Unit)? = null, screen: String = "", content: @Composable () -> Unit) {
    when (load) {
        Load.Loading -> SkeletonRows()
        is Load.Failed -> load.problem?.let { ServerStateView(it, screen = screen, onRetry = onRetry) }
            ?: EmptyState(Icons.Filled.CloudOff, "Nicht verfügbar", load.message)
        is Load.Done<*> -> content()
    }
}


@Composable
fun Secondary(text: String, modifier: Modifier = Modifier, maxLines: Int = Int.MAX_VALUE) {
    Text(text, style = MaterialTheme.typography.bodyMedium, color = tones.textSecondary, modifier = modifier, maxLines = maxLines, overflow = TextOverflow.Ellipsis)
}

@Composable
fun Tinted(color: Color, content: @Composable () -> Unit) = CompositionLocalProvider(LocalContentColor provides color, content = content)

/** Volle Breite, auf Tablets lesbar begrenzt und mittig. */
fun Modifier.readable(): Modifier = this.fillMaxWidth().wrapContentWidth(Alignment.CenterHorizontally).widthIn(max = 920.dp)

fun Modifier.screen(): Modifier = this.fillMaxSize()

package de.estrichone.android.ui

import android.app.Activity
import android.content.Context
import android.content.ContextWrapper
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.CloudOff
import androidx.compose.material.icons.filled.CloudUpload
import androidx.compose.material.icons.filled.Done
import androidx.compose.material.icons.filled.ErrorOutline
import androidx.compose.material.icons.filled.Sync
import androidx.compose.material3.ButtonColors
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ProvideTextStyle
import androidx.compose.material3.SelectableChipColors
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBarColors
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.DialogWindowProvider
import androidx.core.view.WindowCompat

// Knöpfe, Chips und Kopfzeile des Designs. Die Bausteine heißen wie die von Material 3 und liegen im selben Paket wie die Seiten:
// Ohne eigenen Import nehmen alle Seiten diese Fassung (gleiche Parameter, anderes Aussehen).

/** Radius der Karten und Knöpfe bzw. der Eingabe- und Suchfelder. */
val CardRadius = 20.dp
val FieldRadius = 14.dp

private val ButtonShape: Shape = RoundedCornerShape(CardRadius)
private val ButtonPadding = PaddingValues(horizontal = 20.dp, vertical = 10.dp)

@Composable
private fun ButtonText(content: @Composable () -> Unit) =
    ProvideTextStyle(MaterialTheme.typography.labelLarge.copy(fontWeight = FontWeight.Bold, fontSize = 15.sp), content)

/** Hauptknopf: gelb gefüllt, fette dunkle Schrift, mindestens 52 dp hoch. */
@Composable
fun Button(
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    shape: Shape = ButtonShape,
    colors: ButtonColors? = null,
    contentPadding: PaddingValues = ButtonPadding,
    content: @Composable RowScope.() -> Unit,
) {
    val interaction = remember { MutableInteractionSource() }
    val pressed by interaction.collectIsPressedAsState()
    androidx.compose.material3.Button(
        onClick = onClick, modifier = modifier.heightIn(min = 52.dp), enabled = enabled, shape = shape,
        colors = colors ?: ButtonDefaults.buttonColors(containerColor = if (pressed) tones.yellowPressed else tones.yellow, contentColor = tones.onYellow),
        contentPadding = contentPadding, interactionSource = interaction,
    ) { ButtonText { Row(verticalAlignment = Alignment.CenterVertically) { content() } } }
}

/** Nebenknopf: Kartenfläche mit Rahmen und Schrift in der Akzentfarbe. */
@Composable
fun OutlinedButton(
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    shape: Shape = ButtonShape,
    contentPadding: PaddingValues = ButtonPadding,
    content: @Composable RowScope.() -> Unit,
) {
    val accent = MaterialTheme.colorScheme.primary
    androidx.compose.material3.OutlinedButton(
        onClick = onClick, modifier = modifier.heightIn(min = 52.dp), enabled = enabled, shape = shape,
        colors = ButtonDefaults.outlinedButtonColors(containerColor = tones.card, contentColor = accent),
        border = BorderStroke(1.5.dp, if (enabled) accent else tones.separator), contentPadding = contentPadding,
    ) { ButtonText { Row(verticalAlignment = Alignment.CenterVertically) { content() } } }
}

/** Kleiner Knopf in Listen: Akzentfläche, Schrift in der Akzentfarbe. */
@Composable
fun FilledTonalButton(
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    contentPadding: PaddingValues = ButtonPadding,
    content: @Composable RowScope.() -> Unit,
) {
    androidx.compose.material3.FilledTonalButton(
        onClick = onClick, modifier = modifier, enabled = enabled, shape = ButtonShape,
        colors = ButtonDefaults.filledTonalButtonColors(containerColor = tones.infoSoft, contentColor = MaterialTheme.colorScheme.primary),
        contentPadding = contentPadding,
    ) { ButtonText { Row(verticalAlignment = Alignment.CenterVertically) { content() } } }
}

/** Farben der Filterchips: gewählt in der Akzentfarbe gefüllt, sonst Kartenfläche. */
@Composable
fun chipColors(): SelectableChipColors = FilterChipDefaults.filterChipColors(
    containerColor = tones.card, labelColor = MaterialTheme.colorScheme.onSurface, iconColor = MaterialTheme.colorScheme.primary,
    selectedContainerColor = MaterialTheme.colorScheme.primary, selectedLabelColor = MaterialTheme.colorScheme.onPrimary,
    selectedLeadingIconColor = MaterialTheme.colorScheme.onPrimary, selectedTrailingIconColor = MaterialTheme.colorScheme.onPrimary,
)

/** Filterchip als Pille. */
@Composable
fun FilterChip(
    selected: Boolean,
    onClick: () -> Unit,
    label: @Composable () -> Unit,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    leadingIcon: (@Composable () -> Unit)? = null,
    trailingIcon: (@Composable () -> Unit)? = null,
    colors: SelectableChipColors? = null,
) {
    androidx.compose.material3.FilterChip(
        selected = selected, onClick = onClick, label = label, modifier = modifier, enabled = enabled, leadingIcon = leadingIcon, trailingIcon = trailingIcon,
        shape = CircleShape, colors = colors ?: chipColors(),
        border = FilterChipDefaults.filterChipBorder(enabled = enabled, selected = selected, borderColor = tones.separator, selectedBorderColor = Color.Transparent),
    )
}

/** Runder gelber Knopf unten rechts. */
@Composable
fun FloatingActionButton(onClick: () -> Unit, modifier: Modifier = Modifier, content: @Composable () -> Unit) {
    androidx.compose.material3.FloatingActionButton(onClick = onClick, modifier = modifier, shape = CircleShape,
        containerColor = tones.yellow, contentColor = tones.onYellow, content = content)
}

/** Gelber Knopf unten rechts mit Beschriftung; [expanded] = false zeigt nur das Symbol. */
@Composable
fun ExtendedFloatingActionButton(
    text: @Composable () -> Unit,
    icon: @Composable () -> Unit,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    expanded: Boolean = true,
) {
    androidx.compose.material3.ExtendedFloatingActionButton(
        text = { ButtonText(text) }, icon = icon, onClick = onClick, modifier = modifier, expanded = expanded, shape = CircleShape,
        containerColor = tones.yellow, contentColor = tones.onYellow,
    )
}

/** Runder Schnellknopf (48 dp): Anrufen grün, Route und Standort gelb, sonst Akzentfläche. */
enum class RoundKind { Phone, Place, Soft }

@Composable
fun RoundAction(icon: ImageVector, label: String, kind: RoundKind, modifier: Modifier = Modifier, size: Dp = 48.dp, onClick: () -> Unit) {
    val (background, tint) = when (kind) {
        RoundKind.Phone -> tones.phone to Color.White
        RoundKind.Place -> tones.yellow to tones.onYellow
        RoundKind.Soft -> tones.infoSoft to MaterialTheme.colorScheme.primary
    }
    Box(
        modifier.size(size).clip(CircleShape).background(background).clickable(onClick = onClick)
            .clearAndSetSemantics { contentDescription = label; role = Role.Button },
        contentAlignment = Alignment.Center,
    ) { Icon(icon, null, tint = tint, modifier = Modifier.size(24.dp)) }
}

// Kopfzeile

/** Verlauf der Kopfzeile von links oben nach rechts unten. */
@Composable
fun headerBrush(): Brush = Brush.linearGradient(listOf(tones.headerStart, tones.headerEnd))

/** Zweitrangige Schrift auf der Kopfzeile. */
val HeaderSecondary = Color.White.copy(alpha = 0.75f)

/** Farben der oberen Leiste über dem Verlauf ([Modifier.background] mit [headerBrush]). */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun headerColors(): TopAppBarColors = TopAppBarDefaults.topAppBarColors(
    containerColor = Color.Transparent, scrolledContainerColor = Color.Transparent, navigationIconContentColor = Color.White,
    titleContentColor = Color.White, actionIconContentColor = Color.White,
)

/** Textknopf in der Kopfzeile, weiß auf blau. */
@Composable
fun HeaderTextButton(text: String, modifier: Modifier = Modifier, onClick: () -> Unit) {
    TextButton(onClick = onClick, modifier = modifier, colors = ButtonDefaults.textButtonColors(contentColor = Color.White)) {
        Text(text, fontWeight = FontWeight.Bold)
    }
}

/** Übertragungsstand als Pille in der Kopfzeile; öffnet die Synchronisation. */
@Composable
fun SyncPill(modifier: Modifier = Modifier) {
    val session = LocalSession.current
    val nav = LocalNav.current
    val status by session.status.collectAsState()
    val waiting = status.summary.pendingOperations + status.summary.pendingUploads
    val (icon, text) = when {
        status.running -> Icons.Filled.Sync to "Überträgt"
        status.summary.hasProblems -> Icons.Filled.ErrorOutline to "Prüfen"
        status.offline -> Icons.Filled.CloudOff to "Offline"
        waiting > 0 -> Icons.Filled.CloudUpload to "$waiting offen"
        else -> Icons.Filled.Done to "Gesichert"
    }
    Box(
        modifier.heightIn(min = 48.dp).clip(RoundedCornerShape(24.dp)).clickable { nav.push(Route.Sync) }
            .clearAndSetSemantics { contentDescription = "Synchronisation: ${status.shortText}"; role = Role.Button }.testTag("syncPill"),
        contentAlignment = Alignment.Center,
    ) {
        Row(Modifier.clip(CircleShape).background(Color.White.copy(alpha = 0.18f)).padding(start = 10.dp, end = 12.dp, top = 6.dp, bottom = 6.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Icon(icon, null, tint = Color.White, modifier = Modifier.size(16.dp))
            Spacer(Modifier.width(6.dp))
            BarFontScale { Text(text, color = Color.White, style = MaterialTheme.typography.labelLarge, fontWeight = FontWeight.SemiBold, maxLines = 1) }
        }
    }
}

// Symbole der Statusleiste

/** Zählt, was gerade hinter der Statusleiste liegt: blaue Kopfzeilen bzw. helle Hinweisleisten darüber. */
object BehindStatusBar {
    var headers by mutableIntStateOf(0)
    var strips by mutableIntStateOf(0)

    /** Blaue Kopfzeile unter der Statusleiste: Symbole weiß. */
    val isBlue: Boolean get() = headers > 0 && strips == 0
}

/** In jeder Kopfzeile: helle Symbole der Statusleiste, solange sie zu sehen ist (auch in einem eigenen Vollbildfenster). */
@Composable
fun HeaderStatusBar() {
    val view = LocalView.current
    val window = (view.parent as? DialogWindowProvider)?.window
    if (window != null) {
        SideEffect { WindowCompat.getInsetsController(window, view).isAppearanceLightStatusBars = false }
    } else {
        DisposableEffect(Unit) {
            BehindStatusBar.headers += 1
            onDispose { BehindStatusBar.headers -= 1 }
        }
    }
}

/** Solange [visible], liegt eine helle Hinweisleiste hinter der Statusleiste. */
@Composable
fun StripStatusBar(visible: Boolean) {
    if (visible) DisposableEffect(Unit) {
        BehindStatusBar.strips += 1
        onDispose { BehindStatusBar.strips -= 1 }
    }
}

/** Symbole der Statusleiste passend zu Erscheinungsbild und Kopfzeile. */
@Composable
internal fun StatusBarStyle(dark: Boolean) {
    val view = LocalView.current
    val light = !dark && !BehindStatusBar.isBlue
    SideEffect {
        val window = view.context.activity()?.window ?: return@SideEffect
        WindowCompat.getInsetsController(window, view).isAppearanceLightStatusBars = light
    }
}

private tailrec fun Context.activity(): Activity? = when (this) {
    is Activity -> this
    is ContextWrapper -> baseContext.activity()
    else -> null
}

package de.estrichone.android.ui

import androidx.compose.ui.semantics.selected
import androidx.compose.ui.draw.clip
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.clickable
import androidx.compose.foundation.border
import androidx.compose.foundation.background
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.BottomSheetDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.ProvideTextStyle
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SegmentedButton as MaterialSegment
import androidx.compose.material3.SheetState
import androidx.compose.material3.SingleChoiceSegmentedButtonRowScope
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

// Eingabefelder, Umschalter und Blätter des Designs. Namen und Parameter wie in Material 3 (siehe Design.kt).

/** Beschriftung über einem Feld. */
@Composable
fun FieldLabel(content: @Composable () -> Unit) {
    CompositionLocalProvider(androidx.compose.material3.LocalContentColor provides tones.textSecondary) {
        ProvideTextStyle(MaterialTheme.typography.labelLarge.copy(fontSize = 13.5.sp, fontWeight = FontWeight.Medium), content)
    }
}

/** Eingabefeld: Beschriftung darüber statt im Rahmen, Kartenfläche mit feinem Rahmen. */
@Composable
fun OutlinedTextField(
    value: String,
    onValueChange: (String) -> Unit,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    readOnly: Boolean = false,
    textStyle: TextStyle = LocalTextStyle.current,
    label: (@Composable () -> Unit)? = null,
    placeholder: (@Composable () -> Unit)? = null,
    leadingIcon: (@Composable () -> Unit)? = null,
    trailingIcon: (@Composable () -> Unit)? = null,
    suffix: (@Composable () -> Unit)? = null,
    supportingText: (@Composable () -> Unit)? = null,
    isError: Boolean = false,
    visualTransformation: VisualTransformation = VisualTransformation.None,
    keyboardOptions: KeyboardOptions = KeyboardOptions.Default,
    keyboardActions: KeyboardActions = KeyboardActions.Default,
    singleLine: Boolean = false,
    maxLines: Int = if (singleLine) 1 else Int.MAX_VALUE,
    minLines: Int = 1,
    interactionSource: MutableInteractionSource? = null,
    shape: Shape = RoundedCornerShape(FieldRadius),
) {
    val field: @Composable (Modifier) -> Unit = { inner ->
        androidx.compose.material3.OutlinedTextField(
            value = value, onValueChange = onValueChange, modifier = inner, enabled = enabled, readOnly = readOnly, textStyle = textStyle,
            placeholder = placeholder, leadingIcon = leadingIcon, trailingIcon = trailingIcon, suffix = suffix, supportingText = supportingText,
            isError = isError, visualTransformation = visualTransformation, keyboardOptions = keyboardOptions, keyboardActions = keyboardActions,
            singleLine = singleLine, maxLines = maxLines, minLines = minLines, interactionSource = interactionSource, shape = shape,
            colors = OutlinedTextFieldDefaults.colors(
                focusedContainerColor = tones.card, unfocusedContainerColor = tones.card, disabledContainerColor = tones.fill, errorContainerColor = tones.card,
                unfocusedBorderColor = tones.fieldBorder, focusedBorderColor = MaterialTheme.colorScheme.primary, disabledBorderColor = tones.separator,
                unfocusedPlaceholderColor = tones.textTertiary, focusedPlaceholderColor = tones.textTertiary,
                unfocusedTrailingIconColor = MaterialTheme.colorScheme.primary, focusedTrailingIconColor = MaterialTheme.colorScheme.primary,
                unfocusedLeadingIconColor = tones.textSecondary, focusedLeadingIconColor = tones.textSecondary,
            ),
        )
    }
    if (label == null) {
        field(modifier)
    } else {
        // Zusammen gelesen: „Straße und Hausnummer, Ahornweg 3“.
        Column(modifier.semantics(mergeDescendants = true) {}, verticalArrangement = Arrangement.spacedBy(6.dp)) {
            FieldLabel(label)
            field(Modifier.fillMaxWidth())
        }
    }
}

/** Auswahlknopf: Text auf Kartenfläche, gewählt in Markenblau mit weißer Schrift. Schließt die Tastatur. */
@Composable
fun ChoiceButton(title: String, selected: Boolean, modifier: Modifier = Modifier, onClick: () -> Unit) {
    val focus = androidx.compose.ui.platform.LocalFocusManager.current
    val shape = RoundedCornerShape(FieldRadius)
    androidx.compose.foundation.layout.Box(
        modifier.clip(shape).background(if (selected) tones.brand else tones.card).border(1.dp, if (selected) tones.brand else tones.fieldBorder, shape)
            .clickable(role = androidx.compose.ui.semantics.Role.Button) { focus.clearFocus(); onClick() }.semantics { this.selected = selected }
            .heightIn(min = 50.dp).padding(horizontal = 8.dp, vertical = 8.dp),
        contentAlignment = androidx.compose.ui.Alignment.Center,
    ) {
        androidx.compose.material3.Text(title, style = MaterialTheme.typography.labelLarge.copy(hyphens = androidx.compose.ui.text.style.Hyphens.Auto), fontWeight = FontWeight.SemiBold,
            textAlign = androidx.compose.ui.text.style.TextAlign.Center, color = if (selected) Color.White else MaterialTheme.colorScheme.onSurface)
    }
}

/** Form eines Felds im Umschalter: außen leicht gerundet, innen gerade. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun segmentShape(index: Int, count: Int): Shape = SegmentedButtonDefaults.itemShape(index, count, RoundedCornerShape(FieldRadius))

/** Umschalter: Rechteck auf Kartenfläche, gewählt in Markenblau mit weißer Schrift, ohne Haken. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SingleChoiceSegmentedButtonRowScope.SegmentedButton(
    selected: Boolean,
    onClick: () -> Unit,
    shape: Shape,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    label: @Composable () -> Unit,
) {
    val colors = SegmentedButtonDefaults.colors(
        activeContainerColor = tones.brand, activeContentColor = Color.White, activeBorderColor = tones.brand,
        inactiveContainerColor = tones.card, inactiveContentColor = MaterialTheme.colorScheme.onSurface, inactiveBorderColor = tones.fieldBorder,
    )
    MaterialSegment(selected = selected, onClick = onClick, shape = shape, modifier = modifier.heightIn(min = 46.dp), enabled = enabled, colors = colors,
        border = BorderStroke(1.dp, if (selected) tones.brand else tones.fieldBorder), icon = {},
        label = { ProvideTextStyle(MaterialTheme.typography.labelLarge.copy(fontWeight = FontWeight.SemiBold), label) })
}

/** Blatt von unten: immer ganz geöffnet, auf dem Grund der Seiten; auf Tablets breit genug für Formulare. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ModalBottomSheet(
    onDismissRequest: () -> Unit,
    modifier: Modifier = Modifier,
    sheetState: SheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
    containerColor: Color = tones.canvas,
    content: @Composable ColumnScope.() -> Unit,
) {
    androidx.compose.material3.ModalBottomSheet(
        onDismissRequest = onDismissRequest, modifier = modifier, sheetState = sheetState, sheetMaxWidth = 760.dp, containerColor = containerColor,
        contentColor = MaterialTheme.colorScheme.onBackground, shape = RoundedCornerShape(topStart = 18.dp, topEnd = 18.dp),
        dragHandle = { BottomSheetDefaults.DragHandle(color = tones.fillStrong) },
    ) {
        // Aus der Kopfzeile geöffnet: Symbolknöpfe im Blatt sind wieder normale.
        CompositionLocalProvider(LocalInHeader provides false, LocalAppBar provides null) { content() }
    }
}

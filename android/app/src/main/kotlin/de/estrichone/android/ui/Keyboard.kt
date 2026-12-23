package de.estrichone.android.ui

import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.isImeVisible
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.relocation.BringIntoViewRequester
import androidx.compose.foundation.relocation.bringIntoViewRequester
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalFocusManager
import kotlinx.coroutines.delay

/** Bildschirmtastatur offen. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun keyboardOpen(): Boolean = WindowInsets.isImeVisible

/**
 * Inhalt eines Formulars im Scaffold, vor `verticalScroll`: Der sichtbare Bereich endet an der Tastatur (Abstand nur einmal
 * gerechnet), dadurch rollt das Feld mit dem Fokus von selbst heran. Tippen auf eine freie Stelle schließt die Tastatur.
 */
@Composable
fun Modifier.formKeyboard(padding: PaddingValues): Modifier {
    val focus = LocalFocusManager.current
    return this.padding(padding).consumeWindowInsets(padding).imePadding()
        .pointerInput(focus) { detectTapGestures { focus.clearFocus() } }
}

/** Hält den Bereich über der Tastatur, solange darin geschrieben wird, auch wenn sich mit [change] der Inhalt ändert. */
@Composable
fun Modifier.staysAboveKeyboard(change: Any?): Modifier {
    val requester = remember { BringIntoViewRequester() }
    var focused by remember { mutableStateOf(false) }
    val open = keyboardOpen()
    LaunchedEffect(focused, open, change) {
        if (!focused || !open) return@LaunchedEffect
        // Tastatur und neuer Inhalt brauchen einen Moment, bis der sichtbare Bereich feststeht.
        delay(300)
        requester.bringIntoView()
    }
    return this.bringIntoViewRequester(requester).onFocusChanged { focused = it.hasFocus }
}

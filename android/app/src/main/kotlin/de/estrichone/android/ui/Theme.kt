package de.estrichone.android.ui

import android.os.Build
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ColorScheme
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Shapes
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.material3.dynamicLightColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

// Farben wie auf iOS (ios/EstrichONE/Design/Theme.swift): blaue Kopfzeile mit Verlauf, hellblauer Grund, weiße Karten, Hauptknöpfe
// in Gelb, Anrufen in Grün. Statusfarben mit hellen Flächen. Dynamische Farben (Material You) nur auf Wunsch und nur für den Grund.

val Navy = Color(0xFF07174F)
val NavyLight = Color(0xFF0B2A9C)
val Ice = Color(0xFFCFE5FF)

/** Statusfarben, die Material 3 nicht mitbringt. */
@Immutable
data class Tones(
    val success: Color, val successSoft: Color,
    val warning: Color, val warningSoft: Color,
    val danger: Color, val dangerSoft: Color,
    val info: Color, val infoSoft: Color,
    val badge: Color,
    val canvas: Color, val card: Color, val fill: Color, val fillStrong: Color, val separator: Color,
    val textSecondary: Color, val textTertiary: Color,
    /** Verlauf der Kopfzeile, links oben nach rechts unten; Schrift darauf immer weiß. */
    val headerStart: Color, val headerEnd: Color,
    /** Grün für Anrufen, Symbol darauf weiß. */
    val phone: Color,
    val dark: Boolean,
) {
    /** Gelb der Hauptknöpfe (hell und dunkel gleich), gedrückt und Schrift darauf. */
    val yellow: Color get() = Color(0xFFF5C800)
    val yellowPressed: Color get() = Color(0xFFDDB400)
    val onYellow: Color get() = Color(0xFF0B1645)
}

private val LightTones = Tones(
    success = Color(0xFF1C7A45), successSoft = Color(0xFFE5F4EB),
    warning = Color(0xFF9A5800), warningSoft = Color(0xFFFFF3DD),
    danger = Color(0xFFC0262D), dangerSoft = Color(0xFFFDECEC),
    info = Color(0xFF0B2A8F), infoSoft = Color(0xFFE6EDFC),
    badge = Color(0xFFD70015),
    canvas = Color(0xFFE9F0FB), card = Color(0xFFFFFFFF), fill = Color(0xFFEEF3FC), fillStrong = Color(0xFFDDE6F7), separator = Color(0xFFD9E1EF),
    textSecondary = Color(0xFF4B5678), textTertiary = Color(0xFF5D688A),
    headerStart = Color(0xFF0B2A9C), headerEnd = Color(0xFF07174F), phone = Color(0xFF1F7A4D), dark = false,
)

private val DarkTones = Tones(
    success = Color(0xFF5FCF8C), successSoft = Color(0xFF13291C),
    warning = Color(0xFFF3B54A), warningSoft = Color(0xFF2E2410),
    danger = Color(0xFFFF7B7B), dangerSoft = Color(0xFF351617),
    info = Color(0xFF9DB8FF), infoSoft = Color(0xFF1C2A52),
    badge = Color(0xFFE0353F),
    canvas = Color(0xFF090F20), card = Color(0xFF141C33), fill = Color(0xFF1E2844), fillStrong = Color(0xFF2A3657), separator = Color(0xFF2A3556),
    textSecondary = Color(0xFFAFBAD6), textTertiary = Color(0xFF8E9ABA),
    headerStart = Color(0xFF0B1F6B), headerEnd = Color(0xFF050D2E), phone = Color(0xFF2A8F5C), dark = true,
)

private val LightScheme = lightColorScheme(
    primary = LightTones.info, onPrimary = Color.White, primaryContainer = LightTones.infoSoft, onPrimaryContainer = LightTones.info,
    secondary = LightTones.info, onSecondary = Color.White, secondaryContainer = LightTones.fillStrong, onSecondaryContainer = LightTones.info,
    tertiary = Color(0xFF1C7A45), tertiaryContainer = Color(0xFFE5F4EB), onTertiaryContainer = Color(0xFF0E4A28),
    background = LightTones.canvas, onBackground = Color(0xFF0E1A45), surface = LightTones.canvas, onSurface = Color(0xFF0E1A45),
    surfaceVariant = LightTones.fill, onSurfaceVariant = LightTones.textSecondary,
    surfaceContainerLowest = Color.White, surfaceContainerLow = Color.White, surfaceContainer = Color(0xFFF7F9FE),
    surfaceContainerHigh = Color(0xFFF1F5FD), surfaceContainerHighest = LightTones.fillStrong,
    outline = Color(0xFF7C88A8), outlineVariant = LightTones.separator,
    error = LightTones.danger, onError = Color.White, errorContainer = LightTones.dangerSoft, onErrorContainer = Color(0xFF7A1015),
)

private val DarkScheme = darkColorScheme(
    primary = DarkTones.info, onPrimary = Color(0xFF0B1645), primaryContainer = DarkTones.infoSoft, onPrimaryContainer = DarkTones.info,
    secondary = DarkTones.info, onSecondary = Color(0xFF0B1645), secondaryContainer = DarkTones.fillStrong, onSecondaryContainer = Color(0xFFC9D7FF),
    tertiary = Color(0xFF5FCF8C), tertiaryContainer = Color(0xFF13291C), onTertiaryContainer = Color(0xFFBFF0D2),
    background = DarkTones.canvas, onBackground = Color(0xFFE8EDFA), surface = DarkTones.canvas, onSurface = Color(0xFFE8EDFA),
    surfaceVariant = DarkTones.fill, onSurfaceVariant = DarkTones.textSecondary,
    surfaceContainerLowest = Color(0xFF070C1A), surfaceContainerLow = DarkTones.card, surfaceContainer = Color(0xFF18213B),
    surfaceContainerHigh = DarkTones.fill, surfaceContainerHighest = DarkTones.fillStrong,
    outline = Color(0xFF7A86A8), outlineVariant = DarkTones.separator,
    error = DarkTones.danger, onError = Color(0xFF4A0003), errorContainer = DarkTones.dangerSoft, onErrorContainer = Color(0xFFFFD9D8),
)

val LocalTones = staticCompositionLocalOf { LightTones }

/** Schriftskala von Material 3 ohne Anpassungen (skaliert mit der Schriftgröße des Systems). */
private val Type = Typography()

/** Eckradien von Material 3. */
private val AppShapes = Shapes()

/** Erscheinungsbild: System, hell oder dunkel (Mehr › Darstellung). */
enum class Appearance(val title: String) { System("Wie System"), Light("Hell"), Dark("Dunkel") }

@Composable
fun EstrichTheme(appearance: Appearance = Appearance.System, dynamicColor: Boolean = false, content: @Composable () -> Unit) {
    val dark = when (appearance) {
        Appearance.System -> isSystemInDarkTheme()
        Appearance.Light -> false
        Appearance.Dark -> true
    }
    val tones = if (dark) DarkTones else LightTones
    val scheme: ColorScheme = if (dynamicColor && Build.VERSION.SDK_INT >= 31) {
        val context = LocalContext.current
        val dynamic = if (dark) dynamicDarkColorScheme(context) else dynamicLightColorScheme(context)
        // Nur neutrale Flächen aus dem Hintergrundbild; Akzent und Status bleiben EstrichONE (Entscheidung E-17).
        (if (dark) DarkScheme else LightScheme).copy(
            background = dynamic.surface, surface = dynamic.surface, surfaceContainer = dynamic.surfaceContainer,
            surfaceContainerHigh = dynamic.surfaceContainerHigh, surfaceContainerHighest = dynamic.surfaceContainerHighest,
        )
    } else if (dark) {
        DarkScheme
    } else {
        LightScheme
    }
    StatusBarStyle(dark)
    CompositionLocalProvider(LocalTones provides tones.copy(canvas = scheme.background)) {
        MaterialTheme(colorScheme = scheme, typography = Type, shapes = AppShapes) {
            // Text außerhalb von Flächen (Einrichtung, Blätter) in der Schriftfarbe des Hintergrunds, auch dunkel.
            CompositionLocalProvider(LocalContentColor provides scheme.onBackground, content = content)
        }
    }
}

/** Kurzer Zugriff in Composables. */
val tones: Tones @Composable get() = LocalTones.current

val SectionTitle: TextStyle @Composable get() = MaterialTheme.typography.titleMedium

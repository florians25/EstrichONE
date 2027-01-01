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

// Farben wie auf iOS (ios/EstrichONE/Design/Theme.swift, docs/corporate-design.md): blaue Kopfzeile mit Verlauf, heller Grund, weiße
// Karten mit feinem Rahmen, Hauptknöpfe in Markenblau, das Pluszeichen in Hellblau, Anrufen in Grün. Dazu Akzentfarben mit fester
// Bedeutung ([Tone]). Dynamische Farben (Material You) nur auf Wunsch und nur für den Grund.

val Navy = Color(0xFF06173A)
val NavyLight = Color(0xFF0B4BAB)
val Ice = Color(0xFFE6F1FD)

/** Hellblau des Pluszeichens und Schrift darauf. */
val Sky = Color(0xFF4CA4FF)
val OnSky = Navy

/** Statusfarben, die Material 3 nicht mitbringt. */
@Immutable
data class Tones(
    val success: Color, val successSoft: Color,
    val warning: Color, val warningSoft: Color,
    val danger: Color, val dangerSoft: Color,
    val info: Color, val infoSoft: Color,
    val turquoise: Color, val turquoiseSoft: Color,
    /** Kräftigere Bernsteinfläche hinter Symbolen; Hinweise stehen auf [hint]. */
    val amberSoft: Color,
    val neutral: Color, val neutralSoft: Color,
    /** Hinweise zur Baustelle: Fläche und Rahmen. */
    val hint: Color, val hintBorder: Color,
    val badge: Color,
    val canvas: Color, val card: Color, val fill: Color, val fillStrong: Color, val separator: Color, val fieldBorder: Color,
    val textSecondary: Color, val textTertiary: Color,
    /** Gefüllte Hauptknöpfe und Auswahl, Schrift darauf weiß. */
    val brand: Color, val brandPressed: Color,
    /** Verlauf der Kopfzeile von oben nach unten; Schrift darauf immer weiß. */
    val headerStart: Color, val headerEnd: Color,
    /** Grün für Anrufen, Symbol darauf weiß. */
    val phone: Color,
    val dark: Boolean,
)

private val LightTones = Tones(
    success = Color(0xFF17693F), successSoft = Color(0xFFDAF2E4),
    warning = Color(0xFF874A00), warningSoft = Color(0xFFFFF1D6),
    danger = Color(0xFFB02A25), dangerSoft = Color(0xFFFDE0DD),
    info = Color(0xFF0B4BAB), infoSoft = Color(0xFFE6F1FD),
    turquoise = Color(0xFF0A6B6B), turquoiseSoft = Color(0xFFD5F2F0), amberSoft = Color(0xFFFFE7BD),
    neutral = Color(0xFF45536E), neutralSoft = Color(0xFFE9ECF2),
    hint = Color(0xFFFFF6E4), hintBorder = Color(0xFFF4D9A6),
    badge = Color(0xFFD02F29),
    canvas = Color(0xFFF2F4F8), card = Color(0xFFFFFFFF), fill = Color(0xFFEFF3F9), fillStrong = Color(0xFFDDE6F3), separator = Color(0xFFE1E5EE),
    fieldBorder = Color(0xFFCFDBEA),
    textSecondary = Color(0xFF55647F), textTertiary = Color(0xFF5F6E89),
    brand = Color(0xFF0B4BAB), brandPressed = Color(0xFF083A86),
    headerStart = Color(0xFF0C51AE), headerEnd = Color(0xFF082F6C), phone = Color(0xFF1B7F4B), dark = false,
)

private val DarkTones = Tones(
    success = Color(0xFF7FDBA6), successSoft = Color(0xFF153D2B),
    warning = Color(0xFFFFC766), warningSoft = Color(0xFF3A2E14),
    danger = Color(0xFFFF9A94), dangerSoft = Color(0xFF4A2024),
    info = Color(0xFF7DBCFF), infoSoft = Color(0xFF1B3259),
    turquoise = Color(0xFF6FDCD6), turquoiseSoft = Color(0xFF123C42), amberSoft = Color(0xFF47340F),
    neutral = Color(0xFFB9C6DC), neutralSoft = Color(0xFF26344F),
    hint = Color(0xFF2E2717), hintBorder = Color(0xFF574722),
    badge = Color(0xFFD02F29),
    canvas = Color(0xFF0A1224), card = Color(0xFF16213A), fill = Color(0xFF1F2C49), fillStrong = Color(0xFF2C3B5E), separator = Color(0xFF26344F),
    fieldBorder = Color(0xFF3A4B70),
    textSecondary = Color(0xFFA3B2CC), textTertiary = Color(0xFF93A3C0),
    brand = Color(0xFF2468D8), brandPressed = Color(0xFF1C55B4),
    headerStart = Color(0xFF0B3A80), headerEnd = Color(0xFF06204C), phone = Color(0xFF1F8A53), dark = true,
)

private val LightScheme = lightColorScheme(
    primary = LightTones.info, onPrimary = Color.White, primaryContainer = LightTones.infoSoft, onPrimaryContainer = LightTones.info,
    secondary = LightTones.info, onSecondary = Color.White, secondaryContainer = LightTones.brand, onSecondaryContainer = Color.White,
    tertiary = LightTones.success, tertiaryContainer = LightTones.successSoft, onTertiaryContainer = LightTones.success,
    background = LightTones.canvas, onBackground = Color(0xFF1D2B45), surface = LightTones.canvas, onSurface = Color(0xFF1D2B45),
    surfaceVariant = LightTones.fill, onSurfaceVariant = LightTones.textSecondary,
    surfaceContainerLowest = Color.White, surfaceContainerLow = Color.White, surfaceContainer = Color.White,
    surfaceContainerHigh = Color.White, surfaceContainerHighest = LightTones.fillStrong,
    outline = LightTones.fieldBorder, outlineVariant = LightTones.separator,
    error = LightTones.danger, onError = Color.White, errorContainer = LightTones.dangerSoft, onErrorContainer = LightTones.danger,
)

private val DarkScheme = darkColorScheme(
    primary = DarkTones.info, onPrimary = Navy, primaryContainer = DarkTones.infoSoft, onPrimaryContainer = DarkTones.info,
    secondary = DarkTones.info, onSecondary = Navy, secondaryContainer = DarkTones.brand, onSecondaryContainer = Color.White,
    tertiary = DarkTones.success, tertiaryContainer = DarkTones.successSoft, onTertiaryContainer = DarkTones.success,
    background = DarkTones.canvas, onBackground = Color(0xFFEEF3FB), surface = DarkTones.canvas, onSurface = Color(0xFFEEF3FB),
    surfaceVariant = DarkTones.fill, onSurfaceVariant = DarkTones.textSecondary,
    surfaceContainerLowest = Color(0xFF070D1B), surfaceContainerLow = DarkTones.card, surfaceContainer = DarkTones.card,
    surfaceContainerHigh = DarkTones.card, surfaceContainerHighest = DarkTones.fillStrong,
    outline = DarkTones.fieldBorder, outlineVariant = DarkTones.separator,
    error = DarkTones.danger, onError = Color(0xFF4A0003), errorContainer = DarkTones.dangerSoft, onErrorContainer = DarkTones.danger,
)

/** Farbton einer Kachel oder eines Symbols: Blau Baustellen, Kunden, Nachrichten; Türkis Planung; Bernstein Erfassen; Grün Personal
 *  und Erledigtes; Koralle Dringendes; Grau Verwaltung. */
enum class Tone {
    Blue, Turquoise, Amber, Green, Coral, Grey;

    val ink: Color
        @Composable get() = when (this) {
            Blue -> tones.info
            Turquoise -> tones.turquoise
            Amber -> tones.warning
            Green -> tones.success
            Coral -> tones.danger
            Grey -> tones.neutral
        }

    val soft: Color
        @Composable get() = when (this) {
            Blue -> tones.infoSoft
            Turquoise -> tones.turquoiseSoft
            Amber -> tones.amberSoft
            Green -> tones.successSoft
            Coral -> tones.dangerSoft
            Grey -> tones.neutralSoft
        }

    companion object {
        /** Ton eines Namens (Initialen), unverändert über Starts und Geräte. */
        fun ofName(name: String): Tone = listOf(Blue, Turquoise, Green, Amber)[name.codePoints().reduce(0) { sum, c -> (sum * 31 + c) and 0xFFFF } % 4]
    }
}

val LocalTones = staticCompositionLocalOf { LightTones }

/** Schriftskala von Material 3, Titel kräftiger und Fließtext in der Größe von iOS (skaliert mit der Schriftgröße des Systems). */
private val Type = Typography().run {
    copy(
        titleLarge = titleLarge.copy(fontWeight = FontWeight.Bold, fontSize = 20.sp, lineHeight = 26.sp),
        titleMedium = titleMedium.copy(fontWeight = FontWeight.SemiBold, fontSize = 16.sp, letterSpacing = 0.sp),
        titleSmall = titleSmall.copy(fontWeight = FontWeight.SemiBold, letterSpacing = 0.sp),
        bodyLarge = bodyLarge.copy(fontSize = 16.sp, lineHeight = 22.sp, letterSpacing = 0.sp),
        bodyMedium = bodyMedium.copy(letterSpacing = 0.sp),
        bodySmall = bodySmall.copy(fontSize = 12.5.sp, letterSpacing = 0.sp),
        labelLarge = labelLarge.copy(letterSpacing = 0.sp),
        labelMedium = labelMedium.copy(letterSpacing = 0.sp),
        labelSmall = labelSmall.copy(letterSpacing = 0.sp),
    )
}

/** Eckradien: Karten 14, Felder und Knöpfe 12, Kennzeichen 8. */
private val AppShapes = Shapes(extraSmall = RoundedCornerShape(10.dp), small = RoundedCornerShape(10.dp), medium = RoundedCornerShape(12.dp),
    large = RoundedCornerShape(14.dp), extraLarge = RoundedCornerShape(18.dp))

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

/** Überschrift über Karten: klein, halbfett, grau. */
val SectionTitle: TextStyle @Composable get() = MaterialTheme.typography.titleSmall.copy(fontSize = 13.5.sp, color = tones.textSecondary)

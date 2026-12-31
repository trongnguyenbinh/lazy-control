package io.github.hlgaukll.lazycontrol.pages

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Shapes
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Immutable
internal class Glow(val first: Color, val second: Color)

@Immutable
internal class Tones(val panel: Color, val soft: Color, val warning: Color, val warningSoft: Color, val error: Color, val errorSoft: Color)

private val accent = Color(0xFF7A5CF0)
private val lightText = Color(0xFF1D1A2B)
private val darkText = Color(0xFFF3F1FB)
private val lightGlow = Glow(Color(0xFFD5CBFF), Color(0xFFFFDCEC))
private val darkGlow = Glow(Color(0xFF34246E), Color(0xFF1D2F57))

private val lightTones = Tones(
    Color(0xB8FFFFFF), Color(0x1F7A5CF0), Color(0xFF7A4A00), Color(0xFFFDECCB), Color(0xFFA3192B), Color(0xFFFDE0E3)
)
private val darkTones = Tones(
    Color(0x99262338), Color(0x2EA08BFF), Color(0xFFF3C77A), Color(0xFF40311A), Color(0xFFFFB0B8), Color(0xFF4A2029)
)

private val lightColors = lightColorScheme(
    primary = accent,
    onPrimary = Color.White,
    primaryContainer = Color(0xFFD5CBFF),
    onPrimaryContainer = Color(0xFF2A1C6B),
    secondary = Color(0xFF5134C4),
    onSecondary = Color.White,
    secondaryContainer = Color(0xFFDDD5FF),
    onSecondaryContainer = Color(0xFF2A1C6B),
    tertiary = Color(0xFF5134C4),
    background = Color(0xFFECE8F8),
    onBackground = lightText,
    surface = Color(0xFFF6F3FC),
    onSurface = lightText,
    surfaceVariant = Color(0xFFDFDAEF),
    onSurfaceVariant = Color(0xFF5B5670),
    surfaceContainer = Color(0xFFF6F3FC),
    surfaceContainerHigh = Color.White,
    surfaceContainerHighest = Color(0xFFE3DEF2),
    outline = Color(0xFF7D7793),
    outlineVariant = Color(0x1F1D1A2B)
)

private val darkColors = darkColorScheme(
    primary = accent,
    onPrimary = Color.White,
    primaryContainer = Color(0xFF34246E),
    onPrimaryContainer = Color(0xFFE6DFFF),
    secondary = Color(0xFFC3B7FF),
    onSecondary = Color(0xFF2A1C6B),
    secondaryContainer = Color(0xFF453A78),
    onSecondaryContainer = darkText,
    tertiary = Color(0xFFC3B7FF),
    background = Color(0xFF14121D),
    onBackground = darkText,
    surface = Color(0xFF1F1C2D),
    onSurface = darkText,
    surfaceVariant = Color(0xFF353049),
    onSurfaceVariant = Color(0xFFB3ADC9),
    surfaceContainer = Color(0xFF1F1C2D),
    surfaceContainerHigh = Color(0xFF353049),
    surfaceContainerHighest = Color(0xFF353049),
    outline = Color(0xFF8E88A6),
    outlineVariant = Color(0x24FFFFFF)
)

private val shapes = Shapes(small = RoundedCornerShape(10.dp), medium = RoundedCornerShape(16.dp), large = RoundedCornerShape(16.dp), extraLarge = RoundedCornerShape(24.dp))

private val fonts = Typography().run {
    copy(
        headlineMedium = headlineMedium.copy(fontSize = 24.sp, lineHeight = 32.sp, fontWeight = FontWeight.SemiBold),
        titleMedium = titleMedium.copy(fontSize = 15.sp, lineHeight = 22.sp, fontWeight = FontWeight.SemiBold),
        bodyLarge = bodyLarge.copy(fontSize = 15.sp, lineHeight = 22.sp),
        bodyMedium = bodyMedium.copy(fontSize = 13.sp, lineHeight = 19.sp)
    )
}

internal val LocalGlow = staticCompositionLocalOf { lightGlow }
internal val LocalTones = staticCompositionLocalOf { lightTones }

@Composable
internal fun LazyControlTheme(content: @Composable () -> Unit) {
    val isDark = isSystemInDarkTheme()
    val glow = if (isDark) darkGlow else lightGlow
    val tones = if (isDark) darkTones else lightTones
    CompositionLocalProvider(LocalGlow provides glow, LocalTones provides tones) {
        MaterialTheme(colorScheme = if (isDark) darkColors else lightColors, shapes = shapes, typography = fonts, content = content)
    }
}

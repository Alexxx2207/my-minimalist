package dev.myminimalist.ui

import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.graphics.Color

private val Ink = Color(0xFFE8E8E8)
private val Dim = Color(0xFF8C8C8C)

private val MonoScheme = darkColorScheme(
    primary = Color.White,
    onPrimary = Color.Black,
    primaryContainer = Color(0xFF262626),
    onPrimaryContainer = Ink,
    secondary = Color(0xFFBDBDBD),
    onSecondary = Color.Black,
    secondaryContainer = Color(0xFF2A2A2A),
    onSecondaryContainer = Ink,
    tertiary = Color(0xFFBDBDBD),
    background = Color.Black,
    onBackground = Ink,
    surface = Color.Black,
    onSurface = Ink,
    surfaceVariant = Color(0xFF161616),
    onSurfaceVariant = Dim,
    surfaceContainer = Color(0xFF121212),
    surfaceContainerHigh = Color(0xFF1A1A1A),
    surfaceContainerHighest = Color(0xFF222222),
    surfaceContainerLow = Color(0xFF0C0C0C),
    surfaceContainerLowest = Color.Black,
    outline = Color(0xFF444444),
    outlineVariant = Color(0xFF2A2A2A),
    error = Color(0xFFFF8A80),
    onError = Color.Black,
)

/**
 * Black, white and grey only: nothing on screen competes for attention. Screens draw straight on the black
 * window without a Surface, so the default text colour is set here; otherwise plain Text would be black.
 */
@Composable
fun MinimalTheme(content: @Composable () -> Unit) {
    MaterialTheme(colorScheme = MonoScheme) {
        CompositionLocalProvider(LocalContentColor provides MonoScheme.onBackground, content = content)
    }
}

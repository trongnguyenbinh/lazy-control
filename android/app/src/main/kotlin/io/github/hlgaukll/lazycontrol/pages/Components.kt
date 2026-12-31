package io.github.hlgaukll.lazycontrol.pages

import androidx.annotation.DrawableRes
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R

private val buttonShape = RoundedCornerShape(14.dp)

internal enum class Tone { WARNING, ERROR }

@Composable
internal fun Modifier.glowingPage(): Modifier {
    val glow = LocalGlow.current
    val page = MaterialTheme.colorScheme.background
    return drawBehind {
        drawRect(page)
        drawRect(Brush.radialGradient(listOf(glow.first, Color.Transparent), Offset(size.width * 0.1f, 0f), size.maxDimension * 0.45f))
        val second = Offset(size.width * 0.95f, size.height * 0.24f)
        drawRect(Brush.radialGradient(listOf(glow.second, Color.Transparent), second, size.maxDimension * 0.4f))
    }
}

@Composable
internal fun PageList(padding: PaddingValues, content: LazyListScope.() -> Unit) {
    Box(Modifier.fillMaxSize().padding(padding), contentAlignment = Alignment.TopCenter) {
        LazyColumn(
            modifier = Modifier.widthIn(max = 640.dp).fillMaxSize(),
            contentPadding = PaddingValues(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
            content = content
        )
    }
}

@Composable
internal fun PageTitle(text: String) {
    Text(text, Modifier.padding(vertical = 4.dp).semantics { heading() }, style = MaterialTheme.typography.headlineMedium)
}

@Composable
internal fun SectionTitle(text: String) {
    Text(text, Modifier.padding(top = 8.dp).semantics { heading() }, style = MaterialTheme.typography.titleMedium)
}

@Composable
internal fun Hint(text: String, modifier: Modifier = Modifier, align: TextAlign? = null) {
    Text(text, modifier, color = MaterialTheme.colorScheme.onSurfaceVariant, textAlign = align, style = MaterialTheme.typography.bodyMedium)
}

@Composable
internal fun NumberedSteps(steps: List<String>, style: TextStyle = LocalTextStyle.current) {
    steps.forEachIndexed { index, step ->
        Row(Modifier.fillMaxWidth().semantics(mergeDescendants = true) { }, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Text("${index + 1}.", style = style)
            Text(step, Modifier.weight(1f), style = style)
        }
    }
}

@Composable
internal fun Panel(isActive: Boolean = false, content: @Composable ColumnScope.() -> Unit) {
    Surface(
        modifier = Modifier.fillMaxWidth(),
        shape = MaterialTheme.shapes.medium,
        color = LocalTones.current.panel,
        contentColor = MaterialTheme.colorScheme.onSurface,
        border = if (isActive) BorderStroke(2.dp, MaterialTheme.colorScheme.primary) else BorderStroke(1.dp, MaterialTheme.colorScheme.outlineVariant)
    ) {
        Column(Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(8.dp), content = content)
    }
}

@Composable
internal fun CardTitle(@DrawableRes icon: Int, text: String, tools: @Composable () -> Unit = {}) {
    Row(
        modifier = Modifier.fillMaxWidth().heightIn(min = 28.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Icon(painterResource(icon), contentDescription = null, modifier = Modifier.size(20.dp), tint = MaterialTheme.colorScheme.secondary)
        Text(text, Modifier.weight(1f).semantics { heading() }, style = MaterialTheme.typography.titleMedium)
        tools()
    }
}

@Composable
internal fun <T> Rows(entries: List<T>, content: @Composable (T) -> Unit) {
    entries.forEachIndexed { index, entry ->
        if (index > 0) HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
        content(entry)
    }
}

@Composable
internal fun Banner(text: String, tone: Tone, action: @Composable () -> Unit = {}) {
    val tones = LocalTones.current
    Surface(
        modifier = Modifier.fillMaxWidth().semantics { liveRegion = LiveRegionMode.Polite },
        shape = RoundedCornerShape(12.dp),
        color = if (tone == Tone.ERROR) tones.errorSoft else tones.warningSoft,
        contentColor = if (tone == Tone.ERROR) tones.error else tones.warning
    ) {
        Column(Modifier.padding(horizontal = 14.dp, vertical = 10.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Text(text)
            action()
        }
    }
}

@Composable
internal fun InfoRow(@DrawableRes icon: Int, label: String, hint: String, value: String? = null, press: (() -> Unit)? = null) {
    val row = Modifier.fillMaxWidth().heightIn(min = 52.dp)
    Row(
        modifier = if (press == null) row.semantics(mergeDescendants = true) { } else row.clickable(role = Role.Button, onClick = press),
        horizontalArrangement = Arrangement.spacedBy(12.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Icon(painterResource(icon), contentDescription = null, tint = MaterialTheme.colorScheme.secondary)
        Column(Modifier.weight(1f)) {
            Text(label)
            Hint(hint)
        }
        if (value != null) Text(value, Modifier.weight(1f), textAlign = TextAlign.End)
        if (press != null) Icon(painterResource(R.drawable.ic_open), contentDescription = null, tint = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}

@Composable
internal fun RoundIcon(@DrawableRes icon: Int, isActive: Boolean) {
    val colors = MaterialTheme.colorScheme
    Surface(
        shape = CircleShape,
        color = if (isActive) colors.primary else colors.surfaceVariant,
        contentColor = if (isActive) colors.onPrimary else colors.onSurfaceVariant
    ) {
        Icon(painterResource(icon), contentDescription = null, modifier = Modifier.padding(10.dp).size(20.dp))
    }
}

@Composable
internal fun SwitchRow(
    @DrawableRes icon: Int,
    label: String,
    isOn: Boolean,
    hint: String? = null,
    change: (Boolean) -> Unit
) {
    Row(
        modifier = Modifier.fillMaxWidth().heightIn(min = 52.dp).toggleable(isOn, role = Role.Switch, onValueChange = change),
        horizontalArrangement = Arrangement.spacedBy(12.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Icon(painterResource(icon), contentDescription = null, tint = MaterialTheme.colorScheme.secondary)
        Column(Modifier.weight(1f)) {
            Text(label, style = MaterialTheme.typography.bodyLarge)
            if (hint != null) Hint(hint)
        }
        Switch(checked = isOn, onCheckedChange = null)
    }
}

@Composable
internal fun MainButton(@DrawableRes icon: Int, label: String, modifier: Modifier = Modifier, isEnabled: Boolean = true, press: () -> Unit) {
    Button(press, modifier.heightIn(min = 48.dp), enabled = isEnabled, shape = buttonShape) { ButtonContent(icon, label) }
}

@Composable
internal fun SideButton(
    @DrawableRes icon: Int,
    label: String,
    modifier: Modifier = Modifier,
    isEnabled: Boolean = true,
    isDangerous: Boolean = false,
    press: () -> Unit
) {
    val color = if (isDangerous) LocalTones.current.error else MaterialTheme.colorScheme.secondary
    val colors = ButtonDefaults.outlinedButtonColors(contentColor = color)
    OutlinedButton(press, modifier.heightIn(min = 48.dp), enabled = isEnabled, shape = buttonShape, colors = colors) { ButtonContent(icon, label) }
}

@Composable
internal fun QuietButton(label: String, modifier: Modifier = Modifier, press: () -> Unit) {
    TextButton(press, modifier, colors = ButtonDefaults.textButtonColors(contentColor = MaterialTheme.colorScheme.secondary)) { Text(label) }
}

@Composable
private fun ButtonContent(@DrawableRes icon: Int, label: String) {
    Icon(painterResource(icon), contentDescription = null, modifier = Modifier.size(ButtonDefaults.IconSize))
    Text(label, Modifier.padding(start = ButtonDefaults.IconSpacing))
}

@Composable
internal fun IconAction(@DrawableRes icon: Int, name: String, press: () -> Unit) {
    IconButton(press) { Icon(painterResource(icon), contentDescription = name) }
}

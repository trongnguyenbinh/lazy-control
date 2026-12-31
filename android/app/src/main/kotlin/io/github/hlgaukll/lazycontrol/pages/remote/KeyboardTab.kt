package io.github.hlgaukll.lazycontrol.pages.remote

import android.util.TypedValue
import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.relocation.BringIntoViewRequester
import androidx.compose.foundation.relocation.bringIntoViewRequester
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.LocalTones
import io.github.hlgaukll.lazycontrol.pages.MainButton
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.steering.KeyModifier
import io.github.hlgaukll.lazycontrol.steering.Latch
import io.github.hlgaukll.lazycontrol.steering.PcKey
import io.github.hlgaukll.lazycontrol.steering.Shortcut
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs

private const val TEXT_SIZE = 16f

private class KeyFace(val key: PcKey, @param:StringRes val name: Int, @param:DrawableRes val icon: Int? = null)

private val editingKeys = listOf(
    KeyFace(PcKey.ESCAPE, R.string.key_escape),
    KeyFace(PcKey.TAB, R.string.key_tab),
    KeyFace(PcKey.ENTER, R.string.key_enter),
    KeyFace(PcKey.BACKSPACE, R.string.key_backspace),
    KeyFace(PcKey.DELETE, R.string.key_delete),
    KeyFace(PcKey.LEFT, R.string.key_left, R.drawable.ic_back),
    KeyFace(PcKey.UP, R.string.key_up, R.drawable.ic_up),
    KeyFace(PcKey.DOWN, R.string.key_down, R.drawable.ic_down),
    KeyFace(PcKey.RIGHT, R.string.key_right, R.drawable.ic_right),
    KeyFace(PcKey.HOME, R.string.key_home),
    KeyFace(PcKey.END, R.string.key_end),
    KeyFace(PcKey.PAGE_UP, R.string.key_page_up),
    KeyFace(PcKey.PAGE_DOWN, R.string.key_page_down)
)
private val functionKeys = PcKey.F1..PcKey.F12
private val modifiers = listOf(
    KeyModifier.CTRL to R.string.key_ctrl, KeyModifier.ALT to R.string.key_alt,
    KeyModifier.SHIFT to R.string.key_shift, KeyModifier.WINDOWS to R.string.key_windows
)
private val shortcuts = listOf(
    Shortcut.START_MENU to R.string.remote_start_menu, Shortcut.COPY to R.string.remote_copy,
    Shortcut.PASTE to R.string.remote_paste, Shortcut.UNDO to R.string.remote_undo
)

@Composable
internal fun KeyboardTab(state: RemoteState, model: RemoteModel) {
    val input = model.input
    Pad(input, 140.dp)
    TextPanel(state, model)
    KeyRow {
        for ((modifier, name) in modifiers) LatchKey(stringResource(name), state.view.latches[modifier]) { input.latch(modifier) }
        for ((shortcut, name) in shortcuts) TapKey(stringResource(name)) { input.send(shortcut) }
    }
    Hint(stringResource(R.string.remote_latch_hint))
    KeyRow { for (face in editingKeys) HeldKey(face.key, stringResource(face.name), face.icon, input) }
    KeyRow { for (key in PcKey.entries.filter { it in functionKeys }) HeldKey(key, key.name, null, input) }
}

@Composable
private fun TextPanel(state: RemoteState, model: RemoteModel) = Panel {
    TextOnPc(state.isPassword, model)
    MainButton(R.drawable.ic_send, stringResource(R.string.remote_send), Modifier.fillMaxWidth(), press = model.input::sendText)
    if (!state.isPassword) {
        SwitchRow(R.drawable.ic_keyboard, stringResource(R.string.remote_at_once), state.sendsLettersAtOnce, change = model::setLettersAtOnce)
    }
    val hint = stringResource(R.string.remote_password_hint)
    SwitchRow(R.drawable.ic_password, stringResource(R.string.remote_password), state.isPassword, hint, model::setPassword)
    Hint(stringResource(R.string.remote_keyboard_hint))
}

@Composable
private fun TextOnPc(isPassword: Boolean, model: RemoteModel) {
    var shown by remember { mutableStateOf<RemoteField?>(null) }
    LaunchedEffect(shown) { shown?.let { field -> model.input.fieldCuts.collect { field.takeRest() } } }
    val colors = MaterialTheme.colorScheme
    val hint = stringResource(R.string.remote_field)
    val requester = remember { BringIntoViewRequester() }
    var hasFocus by remember { mutableStateOf(false) }
    val keyboardHeight = WindowInsets.ime.getBottom(LocalDensity.current)
    LaunchedEffect(hasFocus, keyboardHeight) { if (hasFocus && keyboardHeight > 0) requester.bringIntoView() }
    Surface(
        modifier = Modifier.fillMaxWidth().bringIntoViewRequester(requester),
        shape = MaterialTheme.shapes.small,
        color = colors.surface,
        contentColor = colors.onSurface,
        border = if (hasFocus) BorderStroke(2.dp, colors.primary) else BorderStroke(1.dp, colors.outline)
    ) {
        AndroidView(
            factory = { context -> RemoteField(context, model) { hasFocus = it }.apply {
                setTextSize(TypedValue.COMPLEX_UNIT_SP, TEXT_SIZE)
                shown = this
            } },
            modifier = Modifier.fillMaxWidth().heightIn(min = 56.dp).padding(horizontal = 12.dp),
            update = { field ->
                field.hint = hint
                field.setTextColor(colors.onSurface.toArgb())
                field.setHintTextColor(colors.onSurfaceVariant.toArgb())
                field.setPassword(isPassword)
            }
        )
    }
}

@Composable
private fun HeldKey(key: PcKey, name: String, @DrawableRes icon: Int?, input: SteeredPcs) =
    HoldButton(name, icon = icon, press = { input.press(key) }, release = { input.release(key) })

@Composable
private fun TapKey(name: String, press: () -> Unit) = HoldButton(name, press = press, release = { })

@Composable
private fun LatchKey(name: String, latch: Latch?, press: () -> Unit) {
    val state = stringResource(
        when (latch) {
            null -> R.string.remote_latch_off
            Latch.ONCE -> R.string.remote_latch_once
            Latch.STAYS -> R.string.remote_latch_stays
        }
    )
    val colors = MaterialTheme.colorScheme
    val shape = MaterialTheme.shapes.small
    Surface(
        modifier = Modifier.clip(shape).toggleable(latch != null, role = Role.Button) { press() }.semantics { stateDescription = state },
        shape = shape,
        color = if (latch == Latch.STAYS) colors.primary else if (latch == Latch.ONCE) LocalTones.current.soft else LocalTones.current.panel,
        contentColor = if (latch == Latch.STAYS) colors.onPrimary else colors.onSurface,
        border = if (latch == null) BorderStroke(1.dp, colors.outline) else BorderStroke(2.dp, colors.primary)
    ) {
        Box(Modifier.defaultMinSize(48.dp, 48.dp).padding(horizontal = 10.dp, vertical = 8.dp), contentAlignment = Alignment.Center) { Text(name) }
    }
}

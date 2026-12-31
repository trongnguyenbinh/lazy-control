package io.github.hlgaukll.lazycontrol.pages.remote

import androidx.annotation.DrawableRes
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.focusable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.waitForUpOrCancellation
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.input.key.Key
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.key
import androidx.compose.ui.input.key.onKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.input.pointer.AwaitPointerEventScope
import androidx.compose.ui.input.pointer.PointerEventTimeoutCancellationException
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.pages.LocalTones

private const val SCROLL_CHECK = 100L
private val pressKeys = setOf(Key.Enter, Key.NumPadEnter, Key.DirectionCenter, Key.Spacebar)

@Composable
internal fun HoldButton(
    label: String,
    modifier: Modifier = Modifier,
    @DrawableRes icon: Int? = null,
    isInstant: Boolean = false,
    press: () -> Unit,
    release: () -> Unit
) {
    val pressNow by rememberUpdatedState(press)
    val releaseNow by rememberUpdatedState(release)
    var isHeld by remember { mutableStateOf(false) }
    var hasFocus by remember { mutableStateOf(false) }
    val hold = { isDown: Boolean ->
        if (isHeld != isDown) {
            isHeld = isDown
            if (isDown) pressNow() else releaseNow()
        }
    }
    DisposableEffect(Unit) { onDispose { hold(false) } }
    val colors = MaterialTheme.colorScheme
    Surface(
        modifier = modifier
            .semantics(mergeDescendants = true) {
                role = Role.Button
                contentDescription = label
                onClick {
                    hold(true)
                    hold(false)
                    true
                }
            }
            .onFocusChanged {
                hasFocus = it.isFocused
                if (!it.isFocused) hold(false)
            }
            .onKeyEvent { event ->
                if (event.key !in pressKeys) return@onKeyEvent false
                if (event.nativeKeyEvent.repeatCount == 0) hold(event.type == KeyEventType.KeyDown)
                true
            }
            .focusable()
            .pointerInput(isInstant) {
                awaitEachGesture {
                    val finger = awaitFirstDown()
                    try {
                        if (isInstant) {
                            finger.consume()
                            hold(true)
                            awaitLift()
                        } else {
                            holdUnlessScrolling(hold)
                        }
                    } finally {
                        hold(false)
                    }
                }
            },
        shape = MaterialTheme.shapes.small,
        color = if (isHeld) LocalTones.current.soft else LocalTones.current.panel,
        contentColor = if (isHeld) colors.secondary else colors.onSurface,
        border = if (hasFocus) BorderStroke(3.dp, colors.primary) else BorderStroke(1.dp, colors.outline)
    ) {
        Box(Modifier.defaultMinSize(48.dp, 48.dp).padding(horizontal = 10.dp, vertical = 8.dp), contentAlignment = Alignment.Center) {
            if (icon != null) Icon(painterResource(icon), contentDescription = null) else Text(label)
        }
    }
}

private suspend fun AwaitPointerEventScope.awaitLift() {
    do {
        val event = awaitPointerEvent()
        event.changes.forEach { it.consume() }
    } while (event.changes.any { it.pressed })
}

private suspend fun AwaitPointerEventScope.holdUnlessScrolling(hold: (Boolean) -> Unit) {
    try {
        if (withTimeout(SCROLL_CHECK) { waitForUpOrCancellation() } != null) hold(true)
    } catch (_: PointerEventTimeoutCancellationException) {
        hold(true)
        waitForUpOrCancellation()
    }
}

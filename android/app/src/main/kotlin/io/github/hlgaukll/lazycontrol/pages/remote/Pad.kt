package io.github.hlgaukll.lazycontrol.pages.remote

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.focusable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.systemGestureExclusion
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.input.key.Key
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.key
import androidx.compose.ui.input.key.onKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.input.pointer.PointerEvent
import androidx.compose.ui.input.pointer.changedToDownIgnoreConsumed
import androidx.compose.ui.input.pointer.changedToUpIgnoreConsumed
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.CustomAccessibilityAction
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.customActions
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Density
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.LocalTones
import io.github.hlgaukll.lazycontrol.steering.MouseButton
import io.github.hlgaukll.lazycontrol.steering.Spot
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs

private const val KEY_STEP = 10

private enum class Direction(val label: Int, val key: Key, val x: Int, val y: Int) {
    LEFT(R.string.remote_move_left, Key.DirectionLeft, -KEY_STEP, 0),
    RIGHT(R.string.remote_move_right, Key.DirectionRight, KEY_STEP, 0),
    UP(R.string.remote_move_up, Key.DirectionUp, 0, -KEY_STEP),
    DOWN(R.string.remote_move_down, Key.DirectionDown, 0, KEY_STEP)
}

@Composable
internal fun Pad(input: SteeredPcs, height: Dp) {
    val name = stringResource(R.string.remote_touchpad)
    val moves = Direction.entries.map { CustomAccessibilityAction(stringResource(it.label)) { input.movePointer(it.x, it.y).let { true } } }
    var hasFocus by remember { mutableStateOf(false) }
    val colors = MaterialTheme.colorScheme
    Surface(
        modifier = Modifier.fillMaxWidth().height(height)
            .semantics(mergeDescendants = true) {
                contentDescription = name
                customActions = moves
            }
            .onFocusChanged { hasFocus = it.isFocused }
            .onKeyEvent { event ->
                val direction = Direction.entries.find { it.key == event.key }
                if (event.type == KeyEventType.KeyDown) {
                    if (direction != null) input.stepPointer(direction.x, direction.y, event.nativeKeyEvent.repeatCount > 0)
                    if (event.key == Key.Enter && event.nativeKeyEvent.repeatCount == 0) input.click(MouseButton.LEFT)
                }
                direction != null || event.key == Key.Enter
            }
            .focusable()
            .systemGestureExclusion()
            .pointerInput(input) {
                try {
                    awaitPointerEventScope { while (true) pass(awaitPointerEvent(), input) }
                } finally {
                    input.touchCancelled()
                }
            },
        shape = MaterialTheme.shapes.medium,
        color = LocalTones.current.panel,
        contentColor = colors.onSurface,
        border = if (hasFocus) BorderStroke(3.dp, colors.primary) else BorderStroke(1.dp, colors.outline)
    ) {
        Box(Modifier.fillMaxSize().padding(16.dp), contentAlignment = Alignment.Center) {
            Hint(stringResource(R.string.remote_pad_hint), align = TextAlign.Center)
        }
    }
}

private fun Density.pass(event: PointerEvent, input: SteeredPcs) {
    val changes = event.changes
    if (changes.any { it.isConsumed }) {
        input.touchCancelled()
        return
    }
    val moved = changes.filter { it.pressed && it.previousPressed && it.position != it.previousPosition }
    if (moved.isNotEmpty()) {
        val spots = moved.associate { it.id.value to Spot(it.position.x.toDp().value.toDouble(), it.position.y.toDp().value.toDouble()) }
        input.touchMoved(spots, moved.maxOf { it.uptimeMillis })
    }
    for (change in changes) {
        if (change.changedToDownIgnoreConsumed()) {
            input.touchDown(change.id.value, change.position.x.toDp().value.toDouble(), change.position.y.toDp().value.toDouble())
        }
        if (change.changedToUpIgnoreConsumed()) input.touchUp(change.id.value)
        change.consume()
    }
}

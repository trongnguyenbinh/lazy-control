package io.github.hlgaukll.lazycontrol.pages.remote

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.FlowRowScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Slider
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalWindowInfo
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.steering.MouseButton
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import kotlin.math.roundToInt

private const val PAD_SHARE = 0.4f
private val smallestPad = 220.dp
private val speedSteps = listOf(25, 50, 75, 100, 125, 150, 175, 200, 250, 300, 350, 400)

@Composable
internal fun TouchpadTab(state: RemoteState, model: RemoteModel) {
    val input = model.input
    val window = with(LocalDensity.current) { LocalWindowInfo.current.containerSize.height.toDp() }
    Pad(input, (window * PAD_SHARE).coerceAtLeast(smallestPad))
    MouseButtons(input)
    ScrollButtons(input)
    Panel {
        Speed(state.pad.speed, model::setSpeed)
        SwitchRow(R.drawable.ic_down, stringResource(R.string.remote_reversed), state.pad.isReversed, change = model::setReversed)
    }
}

@Composable
private fun MouseButtons(input: SteeredPcs) = KeyRow {
    val names = listOf(
        MouseButton.LEFT to R.string.remote_left, MouseButton.MIDDLE to R.string.remote_middle, MouseButton.RIGHT to R.string.remote_right
    )
    for ((button, name) in names) {
        HoldButton(stringResource(name), Modifier.weight(1f), isInstant = true, press = { input.press(button) }, release = { input.release(button) })
    }
}

@Composable
private fun ScrollButtons(input: SteeredPcs) = KeyRow {
    HoldButton(stringResource(R.string.remote_scroll_up), Modifier.weight(1f), press = { input.scroll(1, 0) }, release = { })
    HoldButton(stringResource(R.string.remote_scroll_down), Modifier.weight(1f), press = { input.scroll(-1, 0) }, release = { })
    HoldButton(stringResource(R.string.remote_scroll_left), Modifier.weight(1f), press = { input.scroll(0, -1) }, release = { })
    HoldButton(stringResource(R.string.remote_scroll_right), Modifier.weight(1f), press = { input.scroll(0, 1) }, release = { })
}

@Composable
private fun Speed(percent: Int, change: (Int) -> Unit) {
    var index by remember(percent) { mutableIntStateOf(speedSteps.indexOfLast { it <= percent }.coerceAtLeast(0)) }
    val name = stringResource(R.string.remote_speed)
    val value = stringResource(R.string.manage_level, speedSteps[index])
    Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
        Icon(painterResource(R.drawable.ic_speed), contentDescription = null, tint = MaterialTheme.colorScheme.secondary)
        Text(name, Modifier.weight(1f))
        Text(value)
    }
    Slider(
        value = index.toFloat(),
        onValueChange = { index = it.roundToInt() },
        modifier = Modifier.semantics {
            contentDescription = name
            stateDescription = value
        },
        valueRange = 0f..speedSteps.lastIndex.toFloat(),
        steps = speedSteps.size - 2,
        onValueChangeFinished = { change(speedSteps[index]) }
    )
}

@Composable
internal fun KeyRow(content: @Composable FlowRowScope.() -> Unit) = FlowRow(
    modifier = Modifier.fillMaxWidth(),
    horizontalArrangement = Arrangement.spacedBy(8.dp),
    verticalArrangement = Arrangement.spacedBy(8.dp),
    content = content
)

package io.github.hlgaukll.lazycontrol.pages.home

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.clickable
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Slider
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.link.PcSound
import io.github.hlgaukll.lazycontrol.link.PcState
import io.github.hlgaukll.lazycontrol.manage.Battery
import io.github.hlgaukll.lazycontrol.manage.PcAction
import io.github.hlgaukll.lazycontrol.manage.PcView
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.QuietButton
import io.github.hlgaukll.lazycontrol.pages.SideButton
import kotlin.math.roundToInt
import kotlinx.coroutines.delay

@Composable
internal fun PcControls(pc: PairedPc, view: PcView, actions: ManageActions) = Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
    val state = view.state
    if (state == null) {
        Hint(stringResource(missingRightOf(pc)))
    } else {
        state.battery?.let { BatteryLine(it) }
        state.sound?.let { Volume(it) { percent -> actions.setVolume(pc.id, percent) } }
        Commands(state) { actions.order(pc.id, it) }
        Power(pc.name, view) { actions.order(pc.id, it) }
    }
    view.notice?.let { Text(stringResource(textOf(it), pc.name), Modifier.semantics { liveRegion = LiveRegionMode.Polite }) }
}

@Composable
private fun BatteryLine(battery: Battery) = Row(
    modifier = Modifier.semantics(mergeDescendants = true) { },
    horizontalArrangement = Arrangement.spacedBy(8.dp),
    verticalAlignment = Alignment.CenterVertically
) {
    Icon(painterResource(R.drawable.ic_battery), contentDescription = null, tint = MaterialTheme.colorScheme.secondary)
    Text(stringResource(if (battery.isCharging) R.string.manage_charging else R.string.manage_battery, battery.percent))
}

@Composable
private fun Volume(sound: PcSound, change: (Int) -> Unit) {
    var isMoving by remember { mutableStateOf(false) }
    var chosen by remember { mutableIntStateOf(sound.volume) }
    val label = stringResource(R.string.manage_volume)
    LaunchedEffect(sound.volume, isMoving) {
        if (isMoving) return@LaunchedEffect
        delay(SETTLE_TIME)
        chosen = sound.volume
    }
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
        val icon = if (sound.isMuted) R.drawable.ic_muted else R.drawable.ic_volume
        Icon(painterResource(icon), contentDescription = null, tint = MaterialTheme.colorScheme.secondary)
        Slider(
            value = chosen.toFloat(),
            onValueChange = {
                isMoving = true
                val percent = it.roundToInt()
                if (percent != chosen) {
                    chosen = percent
                    change(percent)
                }
            },
            modifier = Modifier.weight(1f).semantics { contentDescription = label },
            valueRange = 0f..FULL,
            onValueChangeFinished = { isMoving = false }
        )
        Text(stringResource(R.string.manage_level, chosen))
    }
}

@Composable
private fun Commands(state: PcState, order: (PcAction) -> Unit) = FlowRow(
    horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)
) {
    state.sound?.let { sound ->
        if (sound.isMuted) {
            SideButton(R.drawable.ic_volume, stringResource(R.string.manage_unmute)) { order(PcAction.UNMUTE) }
        } else {
            SideButton(R.drawable.ic_muted, stringResource(R.string.manage_mute)) { order(PcAction.MUTE) }
        }
    }
    val lock = stringResource(if (state.isLocked) R.string.manage_locked else R.string.manage_lock)
    SideButton(R.drawable.ic_lock, lock, isEnabled = !state.isLocked) { order(PcAction.LOCK) }
    if (state.canSleep) SideButton(R.drawable.ic_sleep, stringResource(R.string.manage_sleep)) { order(PcAction.SLEEP) }
    if (state.isRinging) {
        SideButton(R.drawable.ic_ring, stringResource(R.string.manage_stop_ring)) { order(PcAction.STOP_RING) }
    } else {
        SideButton(R.drawable.ic_ring, stringResource(R.string.manage_ring)) { order(PcAction.RING) }
    }
}

@Composable
private fun Power(pcName: String, view: PcView, order: (PcAction) -> Unit) {
    var asked by rememberSaveable { mutableStateOf<PcAction?>(null) }
    val running = view.runningCountdown()
    LaunchedEffect(running) { if (running != null) asked = null }
    if (running == null) {
        PowerSection { asked = it }
    } else {
        Text(stringResource(textOf(running)), Modifier.semantics { liveRegion = LiveRegionMode.Polite })
        if (view.ownCountdown == null) {
            Hint(stringResource(R.string.manage_countdown_other))
        } else {
            SideButton(R.drawable.ic_cancel, stringResource(R.string.cancel)) { order(PcAction.CANCEL) }
        }
    }
    asked?.takeIf { running == null }?.let { action ->
        PowerQuestion(pcName, action, { asked = null }) { order(action) }
    }
}

@Composable
private fun PowerSection(ask: (PcAction) -> Unit) {
    var isOpen by rememberSaveable { mutableStateOf(false) }
    val description = stringResource(if (isOpen) R.string.section_open else R.string.section_closed)
    Row(
        modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).semantics { stateDescription = description }
            .clickable(role = Role.Button) { isOpen = !isOpen },
        horizontalArrangement = Arrangement.spacedBy(8.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Icon(painterResource(R.drawable.ic_shut_down), contentDescription = null, tint = MaterialTheme.colorScheme.secondary)
        Text(stringResource(R.string.manage_power), Modifier.weight(1f))
        Icon(painterResource(if (isOpen) R.drawable.ic_section_open else R.drawable.ic_open), contentDescription = null)
    }
    if (!isOpen) return
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
        SideButton(R.drawable.ic_restart, stringResource(R.string.manage_restart)) { ask(PcAction.RESTART) }
        SideButton(R.drawable.ic_shut_down, stringResource(R.string.manage_shut_down), isDangerous = true) { ask(PcAction.SHUT_DOWN) }
    }
}

@Composable
private fun PowerQuestion(pcName: String, action: PcAction, close: () -> Unit, confirm: () -> Unit) {
    val cancel = remember { FocusRequester() }
    val isRestart = action == PcAction.RESTART
    AlertDialog(
        onDismissRequest = close,
        title = { Text(stringResource(if (isRestart) R.string.manage_restart_title else R.string.manage_shut_down_title, pcName)) },
        text = { Text(stringResource(R.string.manage_power_text)) },
        confirmButton = {
            QuietButton(stringResource(if (isRestart) R.string.manage_restart else R.string.manage_shut_down)) {
                close()
                confirm()
            }
        },
        dismissButton = {
            QuietButton(stringResource(R.string.cancel), Modifier.focusRequester(cancel), close)
            LaunchedEffect(cancel) { cancel.requestFocus() }
        }
    )
}

private const val FULL = 100f
private const val SETTLE_TIME = 1_500L

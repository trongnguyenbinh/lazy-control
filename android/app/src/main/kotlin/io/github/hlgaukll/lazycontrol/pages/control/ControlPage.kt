package io.github.hlgaukll.lazycontrol.pages.control

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.annotation.StringRes
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.InfoRow
import io.github.hlgaukll.lazycontrol.pages.NumberedSteps
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.pages.Tone
import io.github.hlgaukll.lazycontrol.pages.askForNotices
import io.github.hlgaukll.lazycontrol.pages.openSettings

@Composable
internal fun ControlPage(pc: PairedPc, state: ControlState, actions: ControlActions, close: () -> Unit, padding: PaddingValues) {
    val status = state.statusOf(pc)
    PageList(padding) {
        item { PageTitle(pc.name) }
        item { SideButton(R.drawable.ic_back, stringResource(R.string.back), press = close) }
        if (state.isStopped) {
            item {
                Banner(stringResource(R.string.control_stopped_hint), Tone.WARNING) {
                    SideButton(R.drawable.ic_control, stringResource(R.string.control_allow_again), press = actions::allowAgain)
                }
            }
        }
        item {
            Panel(status == ControlStatus.READY) {
                CardTitle(R.drawable.ic_control, stringResource(R.string.control_title))
                Text(stringResource(textOf(status)), Modifier.semantics { liveRegion = LiveRegionMode.Polite })
                Hint(stringResource(R.string.control_meaning))
                SwitchRow(R.drawable.ic_control, stringResource(R.string.control_switch), pc.controls) { actions.allowControl(pc.id, it) }
            }
        }
        item { ServiceStep(state.isServiceOn) }
        item { StayStep(state.isStayingConnected, actions) }
        item { TypingStep(state.isTelexOn, actions) }
    }
}

@StringRes
internal fun textOf(status: ControlStatus): Int = when (status) {
    ControlStatus.NOT_ALLOWED -> R.string.control_off
    ControlStatus.SERVICE_OFF -> R.string.control_service_off
    ControlStatus.STOPPED -> R.string.control_stopped
    ControlStatus.OFFLINE -> R.string.control_offline
    ControlStatus.PC_TOO_OLD -> R.string.control_pc_old
    ControlStatus.READY -> R.string.control_ready
}

@Composable
private fun ServiceStep(isOn: Boolean) = Panel {
    val context = LocalContext.current
    CardTitle(if (isOn) R.drawable.ic_check else R.drawable.ic_general, stringResource(R.string.control_service))
    if (isOn) {
        Text(stringResource(R.string.control_service_on))
        return@Panel
    }
    val names = settingsNamesOf(Build.MANUFACTURER)
    val openLabel = stringResource(names.openLabel)
    Text(stringResource(R.string.control_service_steps))
    NumberedSteps(
        listOf(
            stringResource(R.string.control_step_open, openLabel),
            stringResource(names.listStep),
            stringResource(R.string.control_step_choose),
            stringResource(R.string.control_step_turn_on)
        )
    )
    OpenButton(openLabel) { openSettings(context, Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)) }
    Hint(stringResource(R.string.control_service_warning))
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
        HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
        RestrictedHelp { openAppInfo(context) }
    }
    Hint(stringResource(R.string.control_protected))
}

@Composable
internal fun RestrictedHelp(openApp: () -> Unit) {
    val openLabel = stringResource(R.string.control_open_app)
    CompositionLocalProvider(LocalContentColor provides MaterialTheme.colorScheme.onSurfaceVariant) {
        Text(stringResource(R.string.control_restricted), Modifier.semantics { heading() }, style = MaterialTheme.typography.titleSmall)
        Hint(stringResource(R.string.control_restricted_steps))
        NumberedSteps(
            listOf(
                stringResource(R.string.control_restricted_try),
                stringResource(R.string.control_restricted_open, openLabel),
                stringResource(R.string.control_restricted_allow),
                stringResource(R.string.control_restricted_again)
            ),
            MaterialTheme.typography.bodyMedium
        )
    }
    OpenButton(openLabel, openApp)
}

@Composable
private fun StayStep(isOn: Boolean, actions: ControlActions) = Panel {
    val askForNotices = askForNotices(actions::noticesRefused)
    val icon = if (isOn) R.drawable.ic_check else R.drawable.ic_stay_connected
    SwitchRow(icon, stringResource(R.string.connect_stay), isOn, stringResource(R.string.control_stay_hint)) {
        if (it) askForNotices()
        actions.setStayingConnected(it)
    }
}

@Composable
private fun TypingStep(isTelexOn: Boolean, actions: ControlActions) = Panel {
    if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) {
        InfoRow(R.drawable.ic_connect, stringResource(R.string.control_no_typing), stringResource(R.string.control_no_typing_hint))
        return@Panel
    }
    InfoRow(R.drawable.ic_control, stringResource(R.string.control_typing), stringResource(R.string.control_typing_hint))
    SwitchRow(R.drawable.ic_general, stringResource(R.string.control_telex), isTelexOn, stringResource(R.string.control_telex_hint), actions::setTelex)
}

@Composable
private fun OpenButton(label: String, press: () -> Unit) = FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
    SideButton(R.drawable.ic_open, label, press = press)
}

internal fun openAppInfo(context: Context) =
    openSettings(context, Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", context.packageName, null)))

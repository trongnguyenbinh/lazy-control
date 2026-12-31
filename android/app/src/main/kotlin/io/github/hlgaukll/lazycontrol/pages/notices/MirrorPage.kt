package io.github.hlgaukll.lazycontrol.pages.notices

import android.content.Context
import android.content.Intent
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.annotation.StringRes
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import io.github.hlgaukll.lazycontrol.Parts
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.InfoRow
import io.github.hlgaukll.lazycontrol.pages.NumberedSteps
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.pages.askForNotices
import io.github.hlgaukll.lazycontrol.pages.control.RestrictedHelp
import io.github.hlgaukll.lazycontrol.pages.control.openAppInfo
import io.github.hlgaukll.lazycontrol.pages.openSettings

@Composable
internal fun MirrorPages(parts: Parts, pc: PairedPc, state: MirrorState, close: () -> Unit, padding: PaddingValues) {
    var isShowingApps by rememberSaveable { mutableStateOf(false) }
    var asked by rememberSaveable { mutableStateOf<MirrorRight?>(null) }
    val closeApps = {
        isShowingApps = false
        asked = null
    }
    if (!isShowingApps) {
        val openApps = { right: MirrorRight? ->
            asked = right
            isShowingApps = true
        }
        return MirrorPage(pc, state, parts.mirroring, parts.access.component.flattenToString(), openApps, close, padding)
    }
    BackHandler(onBack = closeApps)
    val rows by parts.apps.rows.collectAsStateWithLifecycle()
    val confirm = {
        parts.mirroring.confirmApps(pc.id, asked)
        closeApps()
    }
    AppsPage(rows, parts.apps, confirm.takeIf { asked != null || !state.hasCheckedApps }, closeApps, padding)
}

@Composable
private fun MirrorPage(
    pc: PairedPc, state: MirrorState, actions: MirrorActions, component: String, openApps: (MirrorRight?) -> Unit, close: () -> Unit,
    padding: PaddingValues
) {
    val status = state.statusOf(pc)
    LifecycleResumeEffect(actions) {
        actions.checkAccess()
        onPauseOrDispose { }
    }
    PageList(padding) {
        item { PageTitle(pc.name) }
        item { SideButton(R.drawable.ic_back, stringResource(R.string.back), press = close) }
        item { FromHere(pc, state, status, actions, openApps) }
        if (!state.isSupported) {
            item { Panel { Text(stringResource(R.string.mirror_not_supported)) } }
        } else {
            item { AccessStep(state.isAccessGiven, component, actions) }
        }
        item { ToHere(pc, actions) }
    }
}

@Composable
private fun FromHere(pc: PairedPc, state: MirrorState, status: MirrorStatus, actions: MirrorActions, openApps: (MirrorRight?) -> Unit) =
    Panel(status == MirrorStatus.READY) {
        val rights = pc.mirror
        fun allow(right: MirrorRight, isOn: Boolean) =
            if (isOn && right.needsApps && !state.hasCheckedApps) openApps(right) else actions.allow(pc.id, right, isOn)
        CardTitle(R.drawable.ic_phone, stringResource(R.string.mirror_from_here))
        Text(stringResource(textOf(status)), Modifier.semantics { liveRegion = LiveRegionMode.Polite })
        SwitchRow(R.drawable.ic_notices, stringResource(R.string.mirror_gets), rights.getsNotices, stringResource(R.string.mirror_gets_hint)) {
            allow(MirrorRight.GETS, it)
        }
        if (rights.getsNotices) {
            val hint = stringResource(R.string.mirror_replies_hint)
            SwitchRow(R.drawable.ic_keyboard, stringResource(R.string.mirror_replies), rights.repliesToNotices, hint) { allow(MirrorRight.REPLIES, it) }
        }
        SwitchRow(R.drawable.ic_volume, stringResource(R.string.mirror_player), rights.controlsPlayer, stringResource(R.string.mirror_player_hint)) {
            allow(MirrorRight.PLAYER, it)
        }
        InfoRow(R.drawable.ic_hide, stringResource(R.string.apps_title), stringResource(R.string.apps_row_hint)) { openApps(null) }
    }

@Composable
private fun ToHere(pc: PairedPc, actions: MirrorActions) = Panel {
    val askForNotices = askForNotices(actions::noticesRefused)
    CardTitle(R.drawable.ic_pc, stringResource(R.string.mirror_to_here))
    SwitchRow(R.drawable.ic_notices, stringResource(R.string.mirror_shows), pc.mirror.showsNotices, stringResource(R.string.mirror_shows_hint)) {
        if (it) askForNotices()
        actions.allow(pc.id, MirrorRight.SHOWS, it)
    }
}

@Composable
private fun AccessStep(isGiven: Boolean, component: String, actions: MirrorActions) = Panel {
    val context = LocalContext.current
    CardTitle(if (isGiven) R.drawable.ic_check else R.drawable.ic_general, stringResource(R.string.mirror_access))
    Text(stringResource(if (isGiven) R.string.mirror_access_on else R.string.mirror_access_why))
    if (!isGiven) {
        val openLabel = stringResource(R.string.mirror_access_open)
        Hint(stringResource(R.string.mirror_access_warning))
        NumberedSteps(
            listOf(
                stringResource(R.string.control_step_open, openLabel),
                stringResource(R.string.mirror_step_choose),
                stringResource(R.string.mirror_step_turn_on)
            )
        )
        SideButton(R.drawable.ic_open, openLabel) { if (!openAccess(context, component)) actions.accessPageMissing() }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
            RestrictedHelp { openAppInfo(context) }
        }
    }
}

private fun openAccess(context: Context, component: String): Boolean {
    val list = Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)
    if (Build.VERSION.SDK_INT < Build.VERSION_CODES.R) return openSettings(context, list)
    val detail = Intent(Settings.ACTION_NOTIFICATION_LISTENER_DETAIL_SETTINGS)
        .putExtra(Settings.EXTRA_NOTIFICATION_LISTENER_COMPONENT_NAME, component)
    return openSettings(context, detail, list)
}

@StringRes
internal fun textOf(status: MirrorStatus): Int = when (status) {
    MirrorStatus.OFF -> R.string.mirror_off
    MirrorStatus.NOT_SUPPORTED -> R.string.mirror_not_supported
    MirrorStatus.NO_ACCESS -> R.string.mirror_no_access
    MirrorStatus.APPS_UNCHECKED -> R.string.mirror_apps_unchecked
    MirrorStatus.OFFLINE -> R.string.mirror_offline
    MirrorStatus.PC_TOO_OLD -> R.string.mirror_pc_old
    MirrorStatus.PC_REFUSES -> R.string.mirror_pc_refuses
    MirrorStatus.READY -> R.string.mirror_ready
}

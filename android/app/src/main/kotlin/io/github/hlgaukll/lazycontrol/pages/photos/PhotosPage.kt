package io.github.hlgaukll.lazycontrol.pages.photos

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts.RequestMultiplePermissions
import androidx.annotation.StringRes
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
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
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.LifecycleResumeEffect
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.look.PhotoAccess
import io.github.hlgaukll.lazycontrol.look.PhotoPermission
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.QuietButton
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.pages.Tone
import io.github.hlgaukll.lazycontrol.pages.control.openAppInfo
import io.github.hlgaukll.lazycontrol.pages.openNotices

@Composable
internal fun PhotosPage(pc: PairedPc, state: PhotosState, actions: PhotosActions, close: () -> Unit, padding: PaddingValues) {
    var isAsking by rememberSaveable { mutableStateOf(false) }
    var wasAsked by rememberSaveable { mutableStateOf(false) }
    val request = rememberLauncherForActivityResult(RequestMultiplePermissions()) {
        wasAsked = true
        actions.check()
    }
    LifecycleResumeEffect(actions) {
        actions.check()
        onPauseOrDispose { }
    }
    PageList(padding) {
        item { PageTitle(pc.name) }
        item { SideButton(R.drawable.ic_back, stringResource(R.string.back), press = close) }
        if (state.isLooking(pc)) {
            item {
                Banner(stringResource(R.string.photos_looking, pc.name), Tone.WARNING) {
                    SideButton(R.drawable.ic_cancel, stringResource(R.string.photos_stop)) { actions.stop(pc.id) }
                }
            }
        }
        if (state.statusOf(pc) == PhotosStatus.STOPPED) {
            item {
                Banner(stringResource(R.string.photos_stopped_hint), Tone.WARNING) {
                    SideButton(R.drawable.ic_photos, stringResource(R.string.control_allow_again)) { actions.allowAgain(pc.id) }
                }
            }
        }
        item { Permissions(pc, state, actions) { isAsking = true } }
        if (pc.content.seesPhotos) {
            item { AccessCard(state, wasAsked) { request.launch(PhotoPermission.asked) } }
            if (!state.canShowNotice) item { NoticeCard() }
        }
    }
    if (isAsking) {
        AllowDialog(pc, { isAsking = false }) { whileLocked, getsFiles ->
            isAsking = false
            actions.allow(pc.id, whileLocked, getsFiles)
            val missing = PhotoPermission.missing(state.access, state.canShowNotice)
            if (!state.isControlled && missing.isNotEmpty()) request.launch(missing)
        }
    }
}

@Composable
private fun Permissions(pc: PairedPc, state: PhotosState, actions: PhotosActions, ask: () -> Unit) {
    val status = state.statusOf(pc)
    Panel(status == PhotosStatus.READY || status == PhotosStatus.SOME) {
        val rights = pc.content
        CardTitle(R.drawable.ic_photos, stringResource(R.string.photos_card))
        Text(stringResource(textOf(status)), Modifier.semantics { liveRegion = LiveRegionMode.Polite })
        SwitchRow(R.drawable.ic_photos, stringResource(R.string.photos_sees), rights.seesPhotos, stringResource(R.string.photos_sees_hint)) {
            if (it) ask() else actions.forbid(pc.id)
        }
        if (rights.seesPhotos) {
            val hint = stringResource(R.string.photos_locked_hint)
            SwitchRow(R.drawable.ic_lock, stringResource(R.string.photos_locked), rights.whileLocked, hint) { actions.setWhileLocked(pc.id, it) }
        }
    }
}

@Composable
private fun AccessCard(state: PhotosState, wasAsked: Boolean, ask: () -> Unit) = Panel {
    val context = LocalContext.current
    CardTitle(if (state.access == PhotoAccess.ALL) R.drawable.ic_check else R.drawable.ic_general, stringResource(R.string.photos_access))
    Text(stringResource(textOf(state.access)), Modifier.semantics { liveRegion = LiveRegionMode.Polite })
    if (state.isControlled && state.access != PhotoAccess.ALL) Hint(stringResource(R.string.photos_controlled))
    when (state.access) {
        PhotoAccess.ALL -> Unit
        PhotoAccess.SOME -> SideButton(R.drawable.ic_photos, stringResource(R.string.photos_change), isEnabled = !state.isControlled, press = ask)
        PhotoAccess.NONE -> {
            SideButton(R.drawable.ic_photos, stringResource(R.string.photos_ask), isEnabled = !state.isControlled, press = ask)
            if (wasAsked) {
                Hint(stringResource(R.string.photos_refused))
                SideButton(R.drawable.ic_open, stringResource(R.string.control_open_app), isEnabled = !state.isControlled) { openAppInfo(context) }
            }
        }
    }
}

@Composable
private fun NoticeCard() = Panel {
    val context = LocalContext.current
    CardTitle(R.drawable.ic_notices, stringResource(R.string.photos_notice))
    Text(stringResource(R.string.photos_notice_why))
    SideButton(R.drawable.ic_open, stringResource(R.string.open_settings)) { openNotices(context) }
}

@Composable
private fun AllowDialog(pc: PairedPc, close: () -> Unit, allow: (Boolean, Boolean) -> Unit) {
    var whileLocked by rememberSaveable { mutableStateOf(false) }
    var getsFiles by rememberSaveable { mutableStateOf(false) }
    AlertDialog(
        onDismissRequest = close,
        title = { Text(stringResource(R.string.photos_allow_title, pc.name)) },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(stringResource(R.string.photos_allow_text))
                SwitchRow(R.drawable.ic_lock, stringResource(R.string.photos_locked), whileLocked, stringResource(R.string.photos_locked_hint)) {
                    whileLocked = it
                }
                if (!pc.getsFiles) {
                    val hint = stringResource(R.string.photos_files_hint)
                    SwitchRow(R.drawable.ic_gets_files, stringResource(R.string.connect_gets), getsFiles, hint) { getsFiles = it }
                }
                Hint(stringResource(R.string.photos_allow_next))
            }
        },
        confirmButton = { Button({ allow(whileLocked, getsFiles) }) { Text(stringResource(R.string.photos_allow)) } },
        dismissButton = { QuietButton(stringResource(R.string.cancel), press = close) }
    )
}

@StringRes
private fun textOf(access: PhotoAccess): Int = when (access) {
    PhotoAccess.ALL -> R.string.photos_access_all
    PhotoAccess.SOME -> R.string.photos_access_some
    PhotoAccess.NONE -> R.string.photos_access_none
}

@StringRes
internal fun textOf(status: PhotosStatus): Int = when (status) {
    PhotosStatus.OFF -> R.string.photos_off
    PhotosStatus.STOPPED -> R.string.photos_stopped
    PhotosStatus.NO_ACCESS -> R.string.photos_no_access
    PhotosStatus.NO_NOTICE -> R.string.photos_no_notice
    PhotosStatus.OFFLINE -> R.string.control_offline
    PhotosStatus.PC_TOO_OLD -> R.string.control_pc_old
    PhotosStatus.NOT_BUILT -> R.string.photos_not_built
    PhotosStatus.SOME -> R.string.photos_some
    PhotosStatus.READY -> R.string.photos_ready
}

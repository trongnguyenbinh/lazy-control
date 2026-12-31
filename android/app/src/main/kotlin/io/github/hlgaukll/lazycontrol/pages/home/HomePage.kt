package io.github.hlgaukll.lazycontrol.pages.home

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.clip.ClipNote
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.manage.PcView
import io.github.hlgaukll.lazycontrol.manage.Ringing
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.MainButton
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.QuietButton
import io.github.hlgaukll.lazycontrol.pages.RoundIcon
import io.github.hlgaukll.lazycontrol.pages.Rows
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.Tone
import io.github.hlgaukll.lazycontrol.pages.TransferEntry
import io.github.hlgaukll.lazycontrol.pages.TransferRow
import io.github.hlgaukll.lazycontrol.pages.clipboard.textOf
import io.github.hlgaukll.lazycontrol.pages.textOf

@Composable
internal fun HomePage(
    state: HomeState, players: List<PlayerRow>, actions: HomeActions, manage: ManageActions, playing: PlayersActions, padding: PaddingValues
) = PageList(padding) {
    item { PageTitle(stringResource(R.string.page_home)) }
    state.ringing?.let { item { RingingBanner(it, manage) } }
    state.clipNote?.let { item { ClipBanner(it, manage) } }
    if (state.mustPairAgain) {
        item {
            Banner(stringResource(R.string.status_pair_again), Tone.ERROR) {
                SideButton(R.drawable.ic_connect, stringResource(R.string.home_open_connect), press = actions::openConnect)
            }
        }
    }
    if (state.connected.isEmpty()) item { NoPc(actions) }
    items(state.connected, key = { it.id }) { ConnectedPc(it, state.isFilesOn, state.views[it.id] ?: PcView(), manage) }
    items(players, key = { "player ${it.pcId}" }) { PlayerCard(it, playing) }
    item { SideButton(R.drawable.ic_notices, stringResource(R.string.notices_title), Modifier.fillMaxWidth(), press = actions::openNotices) }
    item { SideButton(R.drawable.ic_remote, stringResource(R.string.remote_title), Modifier.fillMaxWidth(), press = actions::openRemote) }
    item { SideButton(R.drawable.ic_clipboard, stringResource(R.string.clipboard_send), Modifier.fillMaxWidth(), press = actions::openClipboard) }
    item { MainButton(R.drawable.ic_send, stringResource(R.string.files_send), Modifier.fillMaxWidth(), press = actions::openFiles) }
    if (state.latest.isNotEmpty()) item { Latest(state.latest, actions) }
}

@Composable
private fun Latest(rows: List<TransferRow>, actions: HomeActions) = Panel {
    CardTitle(R.drawable.ic_files, stringResource(R.string.home_latest)) { QuietButton(stringResource(R.string.home_all), press = actions::openFiles) }
    Rows(rows) { TransferEntry(it, null) }
}

@Composable
private fun NoPc(actions: HomeActions) = Panel {
    Column(
        modifier = Modifier.fillMaxWidth().padding(vertical = 20.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(8.dp)
    ) {
        RoundIcon(R.drawable.ic_connect, false)
        Text(stringResource(R.string.home_none), style = MaterialTheme.typography.titleMedium)
        Hint(stringResource(R.string.home_none_hint), Modifier.widthIn(max = 420.dp), TextAlign.Center)
        MainButton(R.drawable.ic_connect, stringResource(R.string.home_open_connect), press = actions::openConnect)
    }
}

@Composable
private fun ConnectedPc(pc: PairedPc, isFilesOn: Boolean, view: PcView, manage: ManageActions) = Panel(isActive = true) {
    PcLine(pc.name, stringResource(textOf(pc.status(isFilesOn))), true)
    PcControls(pc, view, manage)
}

@Composable
private fun RingingBanner(ringing: Ringing, manage: ManageActions) = Banner(stringResource(R.string.ringing_text, ringing.pcName), Tone.WARNING) {
    SideButton(R.drawable.ic_cancel, stringResource(R.string.ringing_stop), press = manage::stopRinging)
}

@Composable
private fun ClipBanner(note: ClipNote, manage: ManageActions) = Banner(stringResource(textOf(note)), Tone.WARNING) {
    QuietButton(stringResource(R.string.close), press = manage::hideClipNote)
}

@Composable
private fun PcLine(title: String, hint: String, isActive: Boolean) {
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) {
        RoundIcon(R.drawable.ic_pc, isActive)
        Column {
            Text(title, style = MaterialTheme.typography.titleMedium)
            Hint(hint)
        }
    }
}

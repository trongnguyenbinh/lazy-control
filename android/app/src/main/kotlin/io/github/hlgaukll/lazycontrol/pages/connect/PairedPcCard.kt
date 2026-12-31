package io.github.hlgaukll.lazycontrol.pages.connect

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.QuietButton
import io.github.hlgaukll.lazycontrol.pages.RoundIcon
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.pages.textOf

@Composable
internal fun PairedPcCard(
    pc: PairedPc, isFilesOn: Boolean, actions: ConnectActions, askForNotices: () -> Unit, pages: @Composable () -> Unit
) = Panel(pc.isConnected) {
    var isRemoving by rememberSaveable { mutableStateOf(false) }
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) {
        RoundIcon(R.drawable.ic_pc, pc.isConnected)
        Column(Modifier.weight(1f)) {
            Text(pc.name, style = MaterialTheme.typography.titleMedium)
            Hint(stringResource(textOf(pc.status(isFilesOn))))
        }
    }
    SwitchRow(R.drawable.ic_gets_files, stringResource(R.string.connect_gets), pc.getsFiles) { actions.allow(pc.id, it, pc.sendsFiles) }
    SwitchRow(R.drawable.ic_sends_files, stringResource(R.string.connect_sends), pc.sendsFiles) { actions.allow(pc.id, pc.getsFiles, it) }
    val sendsHint = stringResource(R.string.connect_sends_clipboard_hint)
    val managesHint = stringResource(R.string.connect_manages_hint)
    SwitchRow(R.drawable.ic_clipboard, stringResource(R.string.connect_gets_clipboard), pc.getsClipboard, stringResource(R.string.connect_gets_clipboard_hint)) {
        actions.allowClipboard(pc.id, it, pc.sendsClipboard)
    }
    SwitchRow(R.drawable.ic_clipboard, stringResource(R.string.connect_sends_clipboard), pc.sendsClipboard, sendsHint) {
        actions.allowClipboard(pc.id, pc.getsClipboard, it)
    }
    SwitchRow(R.drawable.ic_ring, stringResource(R.string.connect_manages), pc.managesPhone, managesHint) {
        if (it) askForNotices()
        actions.allowManaging(pc.id, it)
    }
    pages()
    SideButton(R.drawable.ic_remove, stringResource(R.string.connect_remove), isDangerous = true) { isRemoving = true }
    if (isRemoving) RemoveDialog(pc.name, { isRemoving = false }) { actions.remove(pc.id) }
}

@Composable
private fun RemoveDialog(name: String, close: () -> Unit, remove: () -> Unit) = AlertDialog(
    onDismissRequest = close,
    title = { Text(stringResource(R.string.connect_remove_title, name)) },
    text = { Text(stringResource(R.string.connect_remove_text)) },
    confirmButton = {
        QuietButton(stringResource(R.string.connect_remove_confirm)) {
            close()
            remove()
        }
    },
    dismissButton = { QuietButton(stringResource(R.string.cancel), press = close) }
)

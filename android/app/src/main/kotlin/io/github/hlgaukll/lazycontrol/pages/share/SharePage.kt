package io.github.hlgaukll.lazycontrol.pages.share

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.LazyControlTheme
import io.github.hlgaukll.lazycontrol.pages.MainButton
import io.github.hlgaukll.lazycontrol.pages.MessageScaffold
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.PcChoice
import io.github.hlgaukll.lazycontrol.pages.QuietButton
import io.github.hlgaukll.lazycontrol.pages.Tone
import io.github.hlgaukll.lazycontrol.pages.clipboard.textOf
import io.github.hlgaukll.lazycontrol.pages.titleOf

@Composable
internal fun SharePage(state: ShareState, actions: ShareActions, messages: Messages, close: () -> Unit) = LazyControlTheme {
    MessageScaffold(messages) { padding ->
        PageList(padding) {
            item { PageTitle(stringResource(R.string.share_title)) }
            item { if (state.isWithheld) WithheldPanel(close) else SharePanel(state, actions, close) }
        }
    }
}

@Composable
private fun SharePanel(state: ShareState, actions: ShareActions, close: () -> Unit) = Panel {
    var chosenId by rememberSaveable { mutableStateOf<String?>(null) }
    val receiver = state.receivers.find { it.id == chosenId } ?: state.receivers.firstOrNull()
    if (state.count > 0) {
        CardTitle(R.drawable.ic_files, pluralStringResource(R.plurals.share_count, state.count, state.count))
        if (state.names.isNotEmpty()) Hint(titleOf(state.names.joinToString(), state.count - state.names.size + 1))
    }
    if (state.isText) {
        CardTitle(R.drawable.ic_clipboard, pluralStringResource(R.plurals.share_characters, state.characters, state.characters))
        Hint(stringResource(R.string.share_text_hint))
    }
    if (state.isEmpty) Text(stringResource(R.string.share_nothing))
    if (state.refused > 0) Hint(pluralStringResource(R.plurals.share_left_out, state.refused, state.refused))
    if (state.phase != SharePhase.SENT) {
        if (state.receivers.size > 1) PcChoice(state.receivers, receiver) { chosenId = it.id }
        if (state.receivers.size == 1 && receiver != null) Text(stringResource(R.string.files_to, receiver.name))
    }
    PhaseText(state)
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
        if (state.canSend) {
            val isEnabled = state.phase != SharePhase.WAITING
            MainButton(R.drawable.ic_send, stringResource(R.string.share_send), isEnabled = isEnabled) { actions.send(receiver?.id) }
        }
        QuietButton(stringResource(R.string.close), press = close)
    }
}

@Composable
private fun WithheldPanel(close: () -> Unit) = Panel {
    Banner(stringResource(R.string.share_withheld), Tone.WARNING)
    QuietButton(stringResource(R.string.close), press = close)
}

@Composable
private fun PhaseText(state: ShareState) {
    if (state.phase == SharePhase.NO_PC) return Banner(stringResource(R.string.share_no_pc), Tone.WARNING)
    state.reason?.let { return Banner(stringResource(textOf(it)), Tone.WARNING) }
    val text = when (state.phase) {
        SharePhase.READY, SharePhase.NO_PC, SharePhase.REFUSED -> return
        SharePhase.WAITING -> stringResource(R.string.share_waiting)
        SharePhase.SENT -> stringResource(if (state.isText) R.string.clipboard_sent else R.string.share_sent, state.sentTo)
    }
    Text(text, Modifier.semantics { liveRegion = LiveRegionMode.Polite })
}

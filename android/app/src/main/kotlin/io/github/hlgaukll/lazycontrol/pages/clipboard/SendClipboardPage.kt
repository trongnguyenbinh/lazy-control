package io.github.hlgaukll.lazycontrol.pages.clipboard

import android.view.accessibility.AccessibilityManager
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.Messages
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.LazyControlTheme
import io.github.hlgaukll.lazycontrol.pages.MainButton
import io.github.hlgaukll.lazycontrol.pages.MessageScaffold
import io.github.hlgaukll.lazycontrol.pages.PageList
import io.github.hlgaukll.lazycontrol.pages.PageTitle
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.QuietButton
import io.github.hlgaukll.lazycontrol.pages.Tone
import kotlinx.coroutines.delay

@Composable
internal fun SendClipboardPage(state: SendClipboardState, messages: Messages, send: () -> Unit, close: () -> Unit) = LazyControlTheme {
    if (state.phase == SendClipboardPhase.SENT) CloseSoon(close)
    MessageScaffold(messages) { padding ->
        PageList(padding) {
            item { PageTitle(stringResource(R.string.clipboard_send)) }
            item { SendPanel(state, send, close) }
        }
    }
}

@Composable
private fun SendPanel(state: SendClipboardState, send: () -> Unit, close: () -> Unit) = Panel {
    when (state.phase) {
        SendClipboardPhase.ASKING -> Hint(stringResource(R.string.clipboard_ask))
        SendClipboardPhase.WAITING -> Status(stringResource(R.string.share_waiting))
        SendClipboardPhase.SENT -> Status(stringResource(R.string.clipboard_sent, state.sentTo.joinToString()))
        SendClipboardPhase.NOT_SENT -> state.reason?.let { Banner(stringResource(textOf(it)), Tone.WARNING) }
    }
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
        if (state.phase == SendClipboardPhase.ASKING) MainButton(R.drawable.ic_clipboard, stringResource(R.string.clipboard_send), press = send)
        if (state.phase == SendClipboardPhase.NOT_SENT) MainButton(R.drawable.ic_clipboard, stringResource(R.string.clipboard_again), press = send)
        QuietButton(stringResource(R.string.close), press = close)
    }
}

@Composable
private fun Status(text: String) = Text(text, Modifier.semantics { liveRegion = LiveRegionMode.Polite })

@Composable
private fun CloseSoon(close: () -> Unit) {
    val manager = LocalContext.current.getSystemService(AccessibilityManager::class.java)
    LaunchedEffect(manager) {
        if (manager.isTouchExplorationEnabled) return@LaunchedEffect
        delay(manager.getRecommendedTimeoutMillis(CLOSE_AFTER, AccessibilityManager.FLAG_CONTENT_TEXT).toLong())
        close()
    }
}

private const val CLOSE_AFTER = 2_000

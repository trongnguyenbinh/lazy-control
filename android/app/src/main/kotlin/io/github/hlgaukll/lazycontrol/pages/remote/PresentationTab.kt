package io.github.hlgaukll.lazycontrol.pages.remote

import android.os.SystemClock
import android.text.format.DateUtils
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.InfoRow
import io.github.hlgaukll.lazycontrol.pages.MainButton
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.SwitchRow
import io.github.hlgaukll.lazycontrol.steering.MediaKey
import io.github.hlgaukll.lazycontrol.steering.PcKey
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import kotlinx.coroutines.delay

private const val SECOND = 1_000L

@Composable
internal fun PresentationTab(state: RemoteState, model: RemoteModel) {
    val input = model.input
    AwakeScreen()
    MainButton(R.drawable.ic_right, stringResource(R.string.remote_next), Modifier.fillMaxWidth().heightIn(min = 120.dp)) { input.tap(PcKey.RIGHT) }
    SideButton(R.drawable.ic_back, stringResource(R.string.remote_previous), Modifier.fillMaxWidth().heightIn(min = 80.dp)) { input.tap(PcKey.LEFT) }
    KeyRow {
        SideButton(R.drawable.ic_presentation, stringResource(R.string.remote_start), press = model::startPresentation)
        SideButton(R.drawable.ic_hide, stringResource(R.string.remote_black)) { input.tap(PcKey.B) }
        SideButton(R.drawable.ic_cancel, stringResource(R.string.remote_end), press = model::endPresentation)
    }
    Panel {
        state.startedAt?.let { Elapsed(it) }
        val hint = stringResource(R.string.remote_slides_hint)
        SwitchRow(R.drawable.ic_presentation, stringResource(R.string.remote_slides), state.isGoogleSlides, hint, model::setGoogleSlides)
    }
    MediaKeys(input)
}

@Composable
private fun MediaKeys(input: SteeredPcs) = Panel {
    CardTitle(R.drawable.ic_volume, stringResource(R.string.remote_media))
    KeyRow {
        SideButton(R.drawable.ic_resume, stringResource(R.string.remote_play)) { input.tap(MediaKey.PLAY_OR_PAUSE) }
        SideButton(R.drawable.ic_previous, stringResource(R.string.remote_media_previous)) { input.tap(MediaKey.PREVIOUS) }
        SideButton(R.drawable.ic_next, stringResource(R.string.remote_media_next)) { input.tap(MediaKey.NEXT) }
        SideButton(R.drawable.ic_volume, stringResource(R.string.remote_quieter)) { input.tap(MediaKey.QUIETER) }
        SideButton(R.drawable.ic_volume, stringResource(R.string.remote_louder)) { input.tap(MediaKey.LOUDER) }
        SideButton(R.drawable.ic_muted, stringResource(R.string.manage_mute)) { input.tap(MediaKey.MUTE) }
    }
}

@Composable
private fun Elapsed(startedAt: Long) {
    var now by remember(startedAt) { mutableLongStateOf(SystemClock.elapsedRealtime()) }
    LaunchedEffect(startedAt) {
        while (true) {
            now = SystemClock.elapsedRealtime()
            delay(SECOND - (now - startedAt).mod(SECOND))
        }
    }
    val time = DateUtils.formatElapsedTime((now - startedAt).coerceAtLeast(0) / SECOND)
    InfoRow(R.drawable.ic_time, stringResource(R.string.remote_time), stringResource(R.string.remote_time_hint), time)
}

@Composable
private fun AwakeScreen() {
    val view = LocalView.current
    DisposableEffect(view) {
        view.keepScreenOn = true
        onDispose { view.keepScreenOn = false }
    }
}

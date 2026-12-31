package io.github.hlgaukll.lazycontrol.pages.home

import android.os.SystemClock
import android.text.format.DateUtils
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Slider
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.unit.dp
import io.github.hlgaukll.lazycontrol.R
import io.github.hlgaukll.lazycontrol.pages.Banner
import io.github.hlgaukll.lazycontrol.pages.CardTitle
import io.github.hlgaukll.lazycontrol.pages.Hint
import io.github.hlgaukll.lazycontrol.pages.IconAction
import io.github.hlgaukll.lazycontrol.pages.Panel
import io.github.hlgaukll.lazycontrol.pages.SideButton
import io.github.hlgaukll.lazycontrol.pages.Tone
import io.github.hlgaukll.lazycontrol.pages.notices.PictureOrIcon
import io.github.hlgaukll.lazycontrol.pages.notices.WantPicture
import io.github.hlgaukll.lazycontrol.pictures.PictureName
import io.github.hlgaukll.lazycontrol.playing.PlayerAction
import io.github.hlgaukll.lazycontrol.playing.PlayerPhase
import io.github.hlgaukll.lazycontrol.playing.PlayerView
import io.github.hlgaukll.lazycontrol.playing.PlayingTrack
import kotlinx.coroutines.delay

@Composable
internal fun PlayerCard(row: PlayerRow, actions: PlayersActions) {
    val view = row.view
    val track = view.state?.track
    if (view.isStopped) {
        Banner(stringResource(R.string.player_flood, view.pcName), Tone.WARNING) {
            SideButton(R.drawable.ic_volume, stringResource(R.string.player_show_again)) { actions.showAgain(row.pcId) }
        }
    } else if (track != null) {
        Panel(view.isCurrent) {
            CardTitle(R.drawable.ic_volume, stringResource(R.string.player_title, view.pcName))
            if (!view.isCurrent) Hint(stringResource(R.string.notices_not_current))
            TrackLine(row, track) { actions.wantPicture(row.pcId, it) }
            Position(view, track) { actions.act(row.pcId, PlayerAction.SEEK, it) }
            Buttons(view) { actions.act(row.pcId, it) }
        }
    }
}

@Composable
private fun TrackLine(row: PlayerRow, track: PlayingTrack, want: (PictureName) -> Unit) = Row(
    modifier = Modifier.semantics(mergeDescendants = true) { },
    horizontalArrangement = Arrangement.spacedBy(12.dp),
    verticalAlignment = Alignment.CenterVertically
) {
    WantPicture(track.cover, row.cover, want)
    PictureOrIcon(row.cover, R.drawable.ic_volume, 56.dp)
    Column {
        Text(track.title ?: track.app, style = MaterialTheme.typography.titleSmall)
        track.artist?.let { Text(it) }
        Hint(track.app)
    }
}

@Composable
private fun Position(view: PlayerView, track: PlayingTrack, seek: (Int) -> Unit) {
    var now by remember { mutableLongStateOf(SystemClock.elapsedRealtime()) }
    LaunchedEffect(view) {
        now = SystemClock.elapsedRealtime()
        while (view.isCurrent && view.state?.phase == PlayerPhase.PLAYING) {
            delay(TICK)
            now = SystemClock.elapsedRealtime()
        }
    }
    val position = view.positionAt(maxOf(now, view.receivedAt)) ?: return
    val length = track.length ?: return Hint(timeOf(position))
    var chosen by remember(track.number) { mutableStateOf(false) }
    var target by remember(track.number) { mutableFloatStateOf(0f) }
    val shown = if (chosen) target.toInt() else position
    val times = stringResource(R.string.player_times, timeOf(shown), timeOf(length))
    if (PlayerAction.SEEK in view.actions) {
        val label = stringResource(R.string.player_position)
        Slider(
            value = shown.toFloat(),
            onValueChange = {
                chosen = true
                target = it
            },
            modifier = Modifier.semantics {
                contentDescription = label
                stateDescription = times
            },
            valueRange = 0f..length.toFloat(),
            onValueChangeFinished = {
                if (chosen) seek(target.toInt())
                chosen = false
            }
        )
    }
    Hint(times)
}

@Composable
private fun Buttons(view: PlayerView, act: (PlayerAction) -> Unit) = Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
    val isPlaying = view.state?.phase == PlayerPhase.PLAYING
    if (PlayerAction.PREVIOUS in view.actions) IconAction(R.drawable.ic_previous, stringResource(R.string.remote_media_previous)) { act(PlayerAction.PREVIOUS) }
    if (isPlaying && PlayerAction.PAUSE in view.actions) IconAction(R.drawable.ic_pause, stringResource(R.string.player_pause)) { act(PlayerAction.PAUSE) }
    if (!isPlaying && PlayerAction.PLAY in view.actions) IconAction(R.drawable.ic_resume, stringResource(R.string.player_play)) { act(PlayerAction.PLAY) }
    if (PlayerAction.NEXT in view.actions) IconAction(R.drawable.ic_next, stringResource(R.string.remote_media_next)) { act(PlayerAction.NEXT) }
}

private fun timeOf(milliseconds: Int): String = DateUtils.formatElapsedTime(milliseconds / 1_000L)

private const val TICK = 1_000L

package io.github.hlgaukll.lazycontrol.playing

import android.media.session.PlaybackState

enum class PlayerMotion { PLAYING, WAITING, PAUSED, NONE }

internal fun motionOf(state: Int?): PlayerMotion = when (state) {
    PlaybackState.STATE_PLAYING, PlaybackState.STATE_FAST_FORWARDING, PlaybackState.STATE_REWINDING -> PlayerMotion.PLAYING
    PlaybackState.STATE_BUFFERING, PlaybackState.STATE_CONNECTING, PlaybackState.STATE_SKIPPING_TO_NEXT,
    PlaybackState.STATE_SKIPPING_TO_PREVIOUS, PlaybackState.STATE_SKIPPING_TO_QUEUE_ITEM -> PlayerMotion.WAITING
    PlaybackState.STATE_PAUSED -> PlayerMotion.PAUSED
    else -> PlayerMotion.NONE
}

private val flagsOfActions = mapOf(
    PlayerAction.PLAY to (PlaybackState.ACTION_PLAY or PlaybackState.ACTION_PLAY_PAUSE),
    PlayerAction.PAUSE to (PlaybackState.ACTION_PAUSE or PlaybackState.ACTION_PLAY_PAUSE),
    PlayerAction.NEXT to PlaybackState.ACTION_SKIP_TO_NEXT,
    PlayerAction.PREVIOUS to PlaybackState.ACTION_SKIP_TO_PREVIOUS,
    PlayerAction.SEEK to PlaybackState.ACTION_SEEK_TO
)

internal fun actionsOf(offered: Long): Set<PlayerAction> = flagsOfActions.filterValues { offered and it != 0L }.keys

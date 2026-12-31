package io.github.hlgaukll.lazycontrol.playing

import io.github.hlgaukll.lazycontrol.link.ShownName
import io.github.hlgaukll.lazycontrol.notices.NoticeText
import io.github.hlgaukll.lazycontrol.pictures.SmallPicture
import kotlin.math.roundToInt

class LocalPlayer(
    val app: String,
    val appId: String,
    val isPlaying: Boolean,
    val title: String?,
    val artist: String?,
    val position: Long?,
    val measuredAt: Long,
    val length: Long?,
    val speed: Double,
    val can: Set<PlayerAction>,
    val cover: SmallPicture?
) {
    internal fun isSameTrack(other: LocalPlayer?) =
        other != null && appId == other.appId && title == other.title && artist == other.artist

    internal fun stateAt(now: Long, number: Int): PlayingState {
        val known = if (speed.isNaN()) 0.0 else speed.coerceIn(0.0, FASTEST)
        val percent = (known * PlayingTrack.NORMAL_SPEED).roundToInt().takeIf { it in PlayingTrack.speeds }
        val end = length?.takeIf { it in 1..Int.MAX_VALUE.toLong() }
        return PlayingState(
            if (isPlaying) PlayerPhase.PLAYING else PlayerPhase.PAUSED,
            PlayingTrack(
                ShownName.clean(app, NoticeText.MAX_APP), number, NoticeText.cutLine(title), NoticeText.cutLine(artist),
                positionAt(now, percent, end), end?.toInt(), percent, can, cover?.name
            )
        )
    }

    private fun positionAt(now: Long, percent: Int?, end: Long?): Int? {
        if (position == null || position < 0 || isPlaying && percent == null) return null
        val passed = if (isPlaying && percent != null) (now - measuredAt).coerceAtLeast(0) * percent / PlayingTrack.NORMAL_SPEED else 0
        return (position + passed).coerceAtMost(end ?: Long.MAX_VALUE).takeIf { it <= Int.MAX_VALUE }?.toInt()
    }

    private companion object {
        const val FASTEST = 10.0
    }
}

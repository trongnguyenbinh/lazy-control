package io.github.hlgaukll.lazycontrol.playing

import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.Pump
import io.github.hlgaukll.lazycontrol.link.RateLimit
import io.github.hlgaukll.lazycontrol.pictures.GivenPictures
import kotlin.math.abs

internal class SentPlayer {
    private val limit = RateLimit(MAX_STATES)
    private val acts = RateLimit(MAX_ACTS)
    private var last: PlayingState? = null
    private var lastAt = 0L
    val covers = GivenPictures()

    var isOn = false
        private set

    fun turn(isOn: Boolean) {
        this.isOn = isOn
        last = null
    }

    fun forget() {
        last = null
    }

    fun takeAct(now: Long): Boolean = acts.take(now)

    fun next(now: Long, state: PlayingState): Pump.Step {
        if (!isOn || isKnown(state, now)) return Pump.Step()
        val freeAt = limit.freeAt(now)
        if (freeAt > now) return Pump.Step(at = freeAt)
        limit.take(now)
        last = state
        lastAt = now
        return Pump.Step(Message(MessageType.PLAYING, state.write()))
    }

    private fun isKnown(state: PlayingState, now: Long): Boolean {
        val known = last ?: return false
        val isEqual = known.copy(track = known.track?.copy(position = null)) == state.copy(track = state.track?.copy(position = null))
        val expected = known.positionAfter(now - lastAt)
        val actual = state.track?.position
        return isEqual && if (expected == null || actual == null) expected == actual else abs(expected - actual) <= MAX_JUMP
    }

    private companion object {
        const val MAX_STATES = 5
        const val MAX_ACTS = 10
        const val MAX_JUMP = 2_000
    }
}

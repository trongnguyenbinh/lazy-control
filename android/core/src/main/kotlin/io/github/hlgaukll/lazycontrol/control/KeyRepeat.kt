package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.Clock
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

internal class KeyRepeat(private val clock: Clock) {
    private val next = MutableStateFlow<Long?>(null)
    private var held: Keystroke? = null

    val nextAt: StateFlow<Long?> = next.asStateFlow()

    fun start(stroke: Keystroke) {
        held = stroke
        next.value = clock.milliseconds() + FIRST_WAIT
    }

    fun stop() {
        held = null
        next.value = null
    }

    fun keep(keys: Set<Int>) {
        if (held?.usage !in keys) stop()
    }

    fun takeDue(): Keystroke? {
        val at = next.value ?: return null
        val now = clock.milliseconds()
        if (now < at) return null
        next.value = now + INTERVAL
        return held?.repeated()
    }

    private companion object {
        const val FIRST_WAIT = 500L
        const val INTERVAL = 50L
    }
}

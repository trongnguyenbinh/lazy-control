package io.github.hlgaukll.lazycontrol.link

import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.collectLatest

internal class DueTime(private val clock: Clock) {
    private val next = MutableStateFlow<Long?>(null)

    fun set(at: Long?) {
        next.value = at
    }

    suspend fun run(due: () -> Unit): Unit = next.collectLatest { at ->
        while (at != null && clock.milliseconds() < at) delay(at - clock.milliseconds())
        if (at != null) due()
    }
}

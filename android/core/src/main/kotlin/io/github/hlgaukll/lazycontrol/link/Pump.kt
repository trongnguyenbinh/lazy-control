package io.github.hlgaukll.lazycontrol.link

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.withTimeoutOrNull

internal class Pump(private val clock: Clock) {
    class Step(val message: Message? = null, val at: Long? = null, val appId: String? = null)

    private val changes = MutableStateFlow(0)

    fun wake() = changes.update { it + 1 }

    suspend fun run(next: () -> Step, mayGo: (String) -> Boolean, send: suspend (Message, () -> Boolean) -> Unit) {
        while (true) {
            val seen = changes.value
            val step = next()
            when {
                step.message != null -> send(step.message) { step.appId == null || mayGo(step.appId) }
                step.at != null -> withTimeoutOrNull(step.at - clock.milliseconds()) { changes.first { it != seen } }
                else -> changes.first { it != seen }
            }
        }
    }
}

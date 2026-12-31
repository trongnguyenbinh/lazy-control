package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.look.Look
import io.github.hlgaukll.lazycontrol.look.LookEffect
import io.github.hlgaukll.lazycontrol.look.LookMoment
import java.io.IOException
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.withTimeoutOrNull

internal typealias OpenContent = suspend (Int, suspend (Connection) -> Unit) -> Unit

internal class ContentLink(
    private val look: StateFlow<LookMoment>, clock: Clock, private val times: LinkTimes, private val serve: suspend (Connection) -> Unit
) {
    private val attempts = LookAttempts(clock, times)
    private var current: Connection? = null

    suspend fun keep(open: OpenContent): Unit = look.map { it.current }.distinctUntilChanged().collectLatest { if (it != null) keep(it, open) }

    suspend fun take(connection: Connection, number: Int, greet: suspend () -> Unit) {
        val moment = withTimeoutOrNull(times.lookWait) { look.first { it.effectOf(number) != LookEffect.WAITS } }
        if (moment?.effectOf(number) != LookEffect.TAKES) return
        replace(connection)
        firstOf({ awaitEnd(moment.current) }) {
            within(times.hello) { greet() }
            serve(connection)
        }
    }

    private suspend fun keep(wanted: Look, open: OpenContent) {
        attempts.turnTo(wanted.number)
        while (attempts.isPossible) {
            delay(attempts.wait)
            attempts.began()
            var hasFailed = false
            try {
                open(wanted.number) {
                    attempts.opened()
                    serve(it)
                }
            } catch (_: IOException) {
                hasFailed = true
            } finally {
                attempts.ended(hasFailed)
            }
        }
    }

    private suspend fun awaitEnd(taken: Look?) {
        look.first { it.current != taken }
    }

    @Synchronized
    private fun replace(connection: Connection) {
        current?.close()
        current = connection
    }
}

package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.mapNotNull

internal class InterruptedDialException : IOException("Another address was announced.")

internal class DialRound(
    private val stored: List<PcAddress>, private val known: List<PcAddress>, private var seen: Int,
    private val current: Flow<Appearance?>, private val clock: Clock, private val pause: Long
) {
    private val waiting = ArrayDeque(known)
    private var announced: PcAddress? = null

    var lastDial: Long? = null
        private set

    val hasSeveral: Boolean get() = (known + listOfNotNull(announced)).distinct().size > 1

    suspend fun next(): PcAddress? {
        if (announced == null && newIn(current.first()) != null) {
            if (waiting.isEmpty()) awaitPause()
            if (untilPauseEnds() <= 0) newIn(current.first())?.let(::putFirst)
        }
        val address = waiting.removeFirstOrNull() ?: return null
        if (address !in stored) awaitPause()
        newIn(current.first())?.takeIf { it.address == address }?.let { seen = it.number }
        lastDial = clock.milliseconds()
        return address
    }

    suspend fun connect(address: PcAddress, action: suspend () -> Unit) {
        firstOf({ interrupt(address) }) { action() }
    }

    suspend fun awaitAppearance() {
        current.first { newIn(it) != null }
    }

    private suspend fun interrupt(address: PcAddress) {
        if (announced != null) awaitCancellation()
        awaitPause()
        val newer = current.mapNotNull(::newIn).first { it.address != address }
        waiting.addLast(address)
        putFirst(newer)
        throw InterruptedDialException()
    }

    private fun newIn(appearance: Appearance?) = appearance?.takeIf { it.number > seen }

    private fun untilPauseEnds(): Long = lastDial?.let { it + pause - clock.milliseconds() } ?: 0

    private suspend fun awaitPause() {
        while (untilPauseEnds() > 0) delay(untilPauseEnds())
    }

    private fun putFirst(appearance: Appearance) {
        seen = appearance.number
        announced = appearance.address
        waiting.remove(appearance.address)
        waiting.addFirst(appearance.address)
    }
}

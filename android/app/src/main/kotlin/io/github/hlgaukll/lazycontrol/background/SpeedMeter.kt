package io.github.hlgaukll.lazycontrol.background

import io.github.hlgaukll.lazycontrol.connection.TransferItem

class SpeedMeter {
    private class Sample(val time: Long, val moved: Long)

    private val samples = ArrayDeque<Sample>()
    private var doneBefore = emptyMap<Int, Long>()
    private var moved = 0L

    fun measure(now: Long, transfers: List<TransferItem>): Long {
        val done = transfers.associate { it.number to it.doneBytes }
        moved += done.entries.sumOf { (number, bytes) -> (bytes - (doneBefore[number] ?: bytes)).coerceAtLeast(0) }
        doneBefore = done
        samples.addLast(Sample(now, moved))
        while (samples.size > 2 && now - samples[1].time >= WINDOW) samples.removeFirst()
        val first = samples.first()
        return if (now == first.time) 0 else (moved - first.moved) * SECOND / (now - first.time)
    }

    private companion object {
        const val WINDOW = 5_000L
        const val SECOND = 1_000L
    }
}

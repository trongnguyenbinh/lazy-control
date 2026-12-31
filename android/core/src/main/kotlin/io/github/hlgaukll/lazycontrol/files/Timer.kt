package io.github.hlgaukll.lazycontrol.files

import kotlinx.coroutines.async
import kotlinx.coroutines.cancelChildren
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.selects.select

interface Timer {
    fun now(): Long

    fun date(): Long

    suspend fun sleep(milliseconds: Long)
}

object SystemTimer : Timer {
    private const val NANOSECONDS = 1_000_000

    override fun now(): Long = System.nanoTime() / NANOSECONDS

    override fun date(): Long = System.currentTimeMillis()

    override suspend fun sleep(milliseconds: Long) = delay(milliseconds)
}

internal suspend fun <T : Any> Timer.within(limit: Long, work: suspend () -> T): T? = coroutineScope {
    val working = async { work() }
    val alarm = launch { sleep(limit) }
    val result = select<T?> {
        working.onAwait { it }
        alarm.onJoin { null }
    }
    coroutineContext.cancelChildren()
    result
}

package io.github.hlgaukll.lazycontrol.link

import java.io.Closeable
import java.io.IOException
import java.net.SocketTimeoutException
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelChildren
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.selects.select
import kotlinx.coroutines.withTimeoutOrNull

private const val MAX_BLOCKED_THREADS = 256
private val blockingCalls = Dispatchers.IO.limitedParallelism(MAX_BLOCKED_THREADS)

internal suspend fun <T> blocking(resource: Closeable, call: () -> T): T = coroutineScope {
    val work = async(blockingCalls) { call() }
    try {
        work.await()
    } catch (error: CancellationException) {
        resource.close()
        throw error
    }
}

internal suspend fun <T : Any> within(limit: Long, block: suspend CoroutineScope.() -> T): T =
    withTimeoutOrNull(limit, block) ?: throw SocketTimeoutException("The other side took too long.")

internal suspend fun <T> firstOf(stop: suspend () -> T, work: suspend CoroutineScope.() -> T): T = coroutineScope {
    val stopping = async { stop() }
    val working = async { work() }
    val result = select {
        stopping.onAwait { it }
        working.onAwait { it }
    }
    coroutineContext.cancelChildren()
    result
}

internal suspend fun ignoringLostConnection(report: (Exception) -> Unit, block: suspend () -> Unit) {
    try {
        block()
    } catch (error: CancellationException) {
        throw error
    } catch (_: IOException) {
        return
    } catch (error: Exception) {
        report(error)
    }
}

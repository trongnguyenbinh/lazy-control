package io.github.hlgaukll.lazycontrol.link

import java.io.EOFException
import kotlin.coroutines.CoroutineContext
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.TimeoutCancellationException
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.ensureActive

internal class LinkTrace(private val report: (LinkStep, Exception) -> Unit) {
    suspend fun <T> during(step: LinkStep, action: suspend () -> T): T = try {
        action()
    } catch (error: Exception) {
        val isStopped = error is CancellationException && error !is TimeoutCancellationException || isStopped(currentCoroutineContext())
        val isOrdinaryEnd = (step == LinkStep.DATA || step == LinkStep.CONTENT) && error is EOFException
        if (!isStopped && !isOrdinaryEnd) tell(step, error)
        throw error
    }

    private fun isStopped(context: CoroutineContext): Boolean = try {
        context.ensureActive()
        false
    } catch (_: TimeoutCancellationException) {
        false
    } catch (_: CancellationException) {
        true
    }

    fun tell(step: LinkStep, error: Exception) {
        try {
            report(step, error)
        } catch (_: Exception) {
            return
        }
    }
}

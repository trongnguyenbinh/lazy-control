package io.github.hlgaukll.lazycontrol.files

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

internal class ActivityWatch(private val timer: Timer) {
    private val next = MutableStateFlow<Long?>(null)

    val nextChange: StateFlow<Long?> = next.asStateFlow()

    fun activityOf(exchanges: List<Pair<Exchange, TransferState>>): TransferActivity {
        val now = timer.now()
        for ((exchange, state) in exchanges) {
            exchange.waitingSince = if (state in waitingStates) exchange.waitingSince ?: now else null
        }
        val ends = exchanges.mapNotNull { it.first.waitingSince }.map { it + WAITING_LIMIT }.filter { it > now }
        next.value = ends.minOrNull()
        val states = exchanges.map { it.second }
        return when {
            ends.isNotEmpty() || states.any { it in workingStates } -> TransferActivity.WORKING
            states.any { it in waitingStates } -> TransferActivity.WAITING
            states.isNotEmpty() -> TransferActivity.PAUSED
            else -> TransferActivity.NONE
        }
    }

    private companion object {
        const val WAITING_LIMIT = 600_000L
        val waitingStates = setOf(TransferState.WAITING, TransferState.OFFERED)
        val workingStates = setOf(TransferState.PREPARING, TransferState.RUNNING)
    }
}

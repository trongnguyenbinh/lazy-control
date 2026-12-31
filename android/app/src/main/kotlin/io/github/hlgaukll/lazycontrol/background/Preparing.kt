package io.github.hlgaukll.lazycontrol.background

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

class Preparing(
    private val scope: CoroutineScope,
    private val choosingLimit: Long = CHOOSING_LIMIT,
    private val restAfterSending: Long = REST_AFTER_SENDING
) {
    private val isChoosing = MutableStateFlow(false)
    private val sends = MutableStateFlow(0)
    private var choosing: Job? = null

    val isOn: Flow<Boolean> = combine(isChoosing, sends) { chooses, count -> chooses || count > 0 }

    fun beginChoosing() {
        isChoosing.value = true
        choosing?.cancel()
        choosing = scope.launch {
            delay(choosingLimit)
            isChoosing.value = false
        }
    }

    fun endChoosing() {
        choosing?.cancel()
        isChoosing.value = false
    }

    suspend fun <T> during(send: suspend () -> T): T {
        sends.update { it + 1 }
        endChoosing()
        try {
            return send()
        } finally {
            scope.launch {
                delay(restAfterSending)
                sends.update { it - 1 }
            }
        }
    }

    private companion object {
        const val CHOOSING_LIMIT = 600_000L
        const val REST_AFTER_SENDING = 60_000L
    }
}

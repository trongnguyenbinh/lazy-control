package io.github.hlgaukll.lazycontrol

import androidx.annotation.StringRes
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.receiveAsFlow

class Messages {
    private val waiting = Channel<Int>(CAPACITY, BufferOverflow.DROP_OLDEST)

    val all: Flow<Int> = waiting.receiveAsFlow()

    fun tell(@StringRes text: Int) {
        waiting.trySend(text)
    }

    private companion object {
        const val CAPACITY = 8
    }
}

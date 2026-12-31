package io.github.hlgaukll.lazycontrol.clipboard

import io.github.hlgaukll.lazycontrol.link.Message
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.getAndUpdate

internal class ContentSlot {
    private class Parcel(val message: Message) {
        val isSent = CompletableDeferred<Boolean>()
    }

    private val waiting = MutableStateFlow<Parcel?>(null)
    private var isEnded = false

    suspend fun send(message: Message): Boolean {
        val parcel = Parcel(message)
        put(parcel)
        try {
            return parcel.isSent.await()
        } finally {
            waiting.compareAndSet(parcel, null)
        }
    }

    suspend fun serve(mayGo: () -> Boolean, write: suspend (Message) -> Unit) {
        while (true) {
            val parcel = waiting.filterNotNull().first()
            if (!waiting.compareAndSet(parcel, null)) continue
            try {
                if (mayGo()) {
                    write(parcel.message)
                    parcel.isSent.complete(true)
                }
            } finally {
                parcel.isSent.complete(false)
            }
        }
    }

    fun drop() {
        waiting.getAndUpdate { null }?.isSent?.complete(false)
    }

    @Synchronized
    fun end() {
        isEnded = true
        drop()
    }

    @Synchronized
    private fun put(parcel: Parcel) {
        if (isEnded) parcel.isSent.complete(false) else waiting.getAndUpdate { parcel }?.isSent?.complete(false)
    }
}

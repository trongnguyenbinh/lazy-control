package io.github.hlgaukll.lazycontrol.link

import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.asSharedFlow

internal class LinkEvents {
    private val flow = MutableSharedFlow<LinkEvent>(extraBufferCapacity = CAPACITY, onBufferOverflow = BufferOverflow.DROP_OLDEST)

    val all: SharedFlow<LinkEvent> = flow.asSharedFlow()

    fun tell(event: LinkEvent) {
        flow.tryEmit(event)
    }

    fun failed(error: Exception) = tell(LinkEvent.Failed(error.javaClass.simpleName))

    private companion object {
        const val CAPACITY = 64
    }
}

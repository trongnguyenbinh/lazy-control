package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.Gesture
import io.github.hlgaukll.lazycontrol.control.GesturePlayer
import io.github.hlgaukll.lazycontrol.control.GestureResult
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update

class GestureGate(private val post: (() -> Unit) -> Unit, report: (Long, GestureResult) -> Unit) : GesturePlayer {
    private val outstanding = Outstanding(report)
    private val cancels = MutableStateFlow(emptySet<Long>())
    private var stage: Stage? = null

    val cancelling: StateFlow<Set<Long>> = cancels.asStateFlow()

    override fun play(gesture: Gesture) {
        if (gesture is Gesture.CancelFinger) cancels.update { it + gesture.id }
        post { perform(gesture) }
    }

    fun open(stage: Stage) {
        this.stage = stage
    }

    fun close() {
        stage = null
        outstanding.cancelAll()
        cancels.value = emptySet()
    }

    private fun perform(gesture: Gesture) {
        outstanding.add(gesture.id)
        val current = stage ?: return finish(gesture.id, GestureResult.REFUSED)
        current.perform(gesture) { finish(gesture.id, it) }
    }

    private fun finish(id: Long, result: GestureResult) {
        cancels.update { it - id }
        outstanding.finish(id, result)
    }
}

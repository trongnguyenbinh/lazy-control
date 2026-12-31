package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.Gesture
import io.github.hlgaukll.lazycontrol.control.GestureResult

fun interface Stage {
    fun perform(gesture: Gesture, finished: (GestureResult) -> Unit)
}

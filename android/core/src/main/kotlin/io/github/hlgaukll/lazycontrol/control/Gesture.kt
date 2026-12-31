package io.github.hlgaukll.lazycontrol.control

sealed interface Gesture {
    val id: Long

    data class Stroke(
        override val id: Long, val from: Point, val to: Point, val duration: Long, val isContinuation: Boolean, val staysDown: Boolean
    ) : Gesture

    data class Action(override val id: Long, val action: DeviceAction) : Gesture

    data class CancelFinger(override val id: Long) : Gesture
}

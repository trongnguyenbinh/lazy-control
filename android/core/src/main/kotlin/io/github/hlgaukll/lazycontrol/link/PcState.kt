package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.manage.Battery

enum class PcCountdown(override val wireName: String) : WireNamed {
    RESTART("restart"),
    SHUT_DOWN("shutDown")
}

data class PcSound(val volume: Int, val isMuted: Boolean)

data class PcState(
    val battery: Battery?,
    val sound: PcSound?,
    val canSleep: Boolean,
    val isLocked: Boolean,
    val isRinging: Boolean,
    val countdown: PcCountdown?
)

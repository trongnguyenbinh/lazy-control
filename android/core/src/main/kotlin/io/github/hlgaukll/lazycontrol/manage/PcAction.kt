package io.github.hlgaukll.lazycontrol.manage

import io.github.hlgaukll.lazycontrol.link.WireNamed

enum class PcAction(override val wireName: String, val hasCountdown: Boolean = false) : WireNamed {
    VOLUME("volume"),
    MUTE("mute"),
    UNMUTE("unmute"),
    RING("ring"),
    STOP_RING("stopRing"),
    LOCK("lock"),
    SLEEP("sleep"),
    RESTART("restart", hasCountdown = true),
    SHUT_DOWN("shutDown", hasCountdown = true),
    CANCEL("cancel")
}

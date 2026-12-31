package io.github.hlgaukll.lazycontrol.link

internal data class ShortTimes(val control: Long? = null, val countdown: Long? = null, val steering: Long? = null) {
    val since: Long? get() = listOfNotNull(control, countdown, steering).minOrNull()
}

package io.github.hlgaukll.lazycontrol.link

internal class LookAttempts(private val clock: Clock, private val times: LinkTimes) {
    private var look = 0
    private var failures = 0
    private var beganAt: Long? = null
    private var openedAt: Long? = null

    val isPossible: Boolean get() = failures < MAX_FAILURES
    val wait: Long get() = beganAt?.let { (it + times.contentRetry - clock.milliseconds()).coerceAtLeast(0) } ?: 0

    fun turnTo(look: Int) {
        if (look == this.look) return
        this.look = look
        failures = 0
        beganAt = null
    }

    fun began() {
        beganAt = clock.milliseconds()
        openedAt = null
    }

    fun opened() {
        openedAt = clock.milliseconds()
    }

    fun ended(hasFailed: Boolean) {
        val wasSteady = openedAt?.let { clock.milliseconds() - it >= times.contentSteady } == true
        if (wasSteady) failures = 0 else if (hasFailed) failures++
    }

    private companion object {
        const val MAX_FAILURES = 3
    }
}

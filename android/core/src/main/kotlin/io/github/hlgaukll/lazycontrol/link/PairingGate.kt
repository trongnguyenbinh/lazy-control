package io.github.hlgaukll.lazycontrol.link

internal class PairingGate(private val clock: Clock) {
    private var isBusy = false
    private var failures = 0
    private var lockedAt: Long? = null

    @get:Synchronized
    @set:Synchronized
    var isOpen = false

    private val isLocked: Boolean get() = lockedAt?.let { clock.milliseconds() - it < LOCK_TIME } == true

    @Synchronized
    fun tryAccept(): Boolean = isOpen && !isLocked && tryStart()

    @Synchronized
    fun tryStart(): Boolean = !isBusy.also { isBusy = true }

    @Synchronized
    fun end() {
        isBusy = false
    }

    @Synchronized
    fun count(isPaired: Boolean) {
        failures = if (isPaired) 0 else failures + 1
        if (failures < MAX_FAILURES) return
        failures = 0
        lockedAt = clock.milliseconds()
    }

    private companion object {
        const val MAX_FAILURES = 5
        const val LOCK_TIME = 600_000L
    }
}

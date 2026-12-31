package io.github.hlgaukll.lazycontrol.network

import io.github.hlgaukll.lazycontrol.link.Clock

internal class SettledTethers(private val clock: Clock) {
    private val since = HashMap<Tether, Long>()

    fun among(candidates: List<Tether>): List<Tether> {
        val now = clock.milliseconds()
        since.keys.retainAll(candidates.toSet())
        return candidates.filter { now - since.getOrPut(it) { now } >= if (it.mayBeWifi) WIFI_DELAY else 0 }
    }

    private companion object {
        const val WIFI_DELAY = 3_000L
    }
}

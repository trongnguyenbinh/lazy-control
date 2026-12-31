package io.github.hlgaukll.lazycontrol.ring

import io.github.hlgaukll.lazycontrol.manage.Battery

internal object BatteryLevel {
    private const val FULL = 100

    fun of(level: Int, scale: Int, plugged: Int): Battery? =
        if (scale <= 0 || level !in 0..scale) null else Battery((level.toLong() * FULL / scale).toInt(), plugged > 0)
}

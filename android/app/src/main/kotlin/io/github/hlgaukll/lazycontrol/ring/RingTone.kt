package io.github.hlgaukll.lazycontrol.ring

import kotlin.math.PI
import kotlin.math.sin

internal object RingTone {
    const val RATE = 44_100
    private const val LOUDNESS = 0.8 * Short.MAX_VALUE
    private const val FADE = RATE / 100
    private const val TONE = RATE / 4
    private const val LOW = 880
    private const val HIGH = 1_320
    private val starts = listOf(0 to LOW, RATE * 3 / 10 to HIGH)

    fun oneSecond(): ShortArray {
        val samples = ShortArray(RATE)
        for ((start, frequency) in starts) {
            for (index in 0 until TONE) {
                val fade = minOf(1.0, index.toDouble() / FADE, (TONE - 1 - index).toDouble() / FADE)
                samples[start + index] = (sin(2 * PI * frequency * index / RATE) * fade * LOUDNESS).toInt().toShort()
            }
        }
        return samples
    }
}

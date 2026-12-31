package io.github.hlgaukll.lazycontrol.ring

import io.github.hlgaukll.lazycontrol.manage.Battery
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class RingTest {
    @Test
    fun `the battery is a share of its scale`() {
        assertEquals(Battery(64, false), BatteryLevel.of(64, 100, 0))
        assertEquals(Battery(50, true), BatteryLevel.of(100, 200, 2))
        assertEquals(Battery(100, true), BatteryLevel.of(255, 255, 1))
        for ((level, scale) in listOf(-1 to 100, 50 to -1, 0 to 0, 101 to 100)) assertNull(BatteryLevel.of(level, scale, 0))
    }

    @Test
    fun `a low alarm volume goes up to half and back unless it was changed`() {
        val raised = AlarmVolume.raise(1, 15, false)!!
        assertEquals(8, raised.raised)
        assertEquals(1, raised.afterwards(8))
        assertNull(raised.afterwards(5))
        assertEquals(4, AlarmVolume.raise(0, 7, false)?.raised)
        assertNull(AlarmVolume.raise(4, 7, false))
        assertNull(AlarmVolume.raise(7, 7, false))
        assertNull(AlarmVolume.raise(0, 7, true))
    }

    @Test
    fun `the tone lasts one second, is loud and starts and ends silent`() {
        val samples = RingTone.oneSecond()
        assertEquals(44_100, samples.size)
        assertEquals(listOf(0, 0), listOf(samples.first().toInt(), samples.last().toInt()))
        assertTrue(samples.maxOf { it.toInt() } in 24_000..27_000)
        assertTrue(samples.toList().zipWithNext().all { (a, b) -> kotlin.math.abs(a - b) < 6_000 })
    }
}

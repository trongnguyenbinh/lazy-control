package io.github.hlgaukll.lazycontrol.steering

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class TouchpadTest {
    private val log = mutableListOf<String>()
    private val pad = Touchpad(object : PadOutput {
        override fun move(x: Int, y: Int) {
            log += "move $x $y"
        }

        override fun scroll(wheel: Int, pan: Int) {
            log += "scroll $wheel $pan"
        }

        override fun press(button: MouseButton) {
            log += "press $button"
        }

        override fun release(button: MouseButton) {
            log += "release $button"
        }
    })
    private var now = 0L

    private fun down(id: Long = 1, x: Double = 100.0, y: Double = 100.0) = pad.down(id, Spot(x, y), now)

    private fun moveTo(x: Double, y: Double, after: Long = 1_000) {
        now += after
        pad.moved(mapOf(1L to Spot(x, y)), now)
    }

    private fun bothTo(x: Double, y: Double) {
        now += 100
        pad.moved(mapOf(1L to Spot(x, y), 2L to Spot(x + 50, y)), now)
    }

    private fun up(id: Long = 1, after: Long = 50) {
        now += after
        pad.up(id, now)
    }

    private fun pass(time: Long) {
        now += time
        pad.releaseDue(now)
    }

    @Test
    fun `a tap presses at once and releases after 200 ms`() {
        down()
        moveTo(107.0, 100.0, after = 20)
        assertTrue(log.isEmpty())
        up()
        assertEquals(listOf("press LEFT"), log)
        pass(199)
        assertEquals(1, log.size)
        pass(1)
        assertEquals(listOf("press LEFT", "release LEFT"), log)
    }

    @Test
    fun `two taps are a double click`() {
        repeat(2) {
            down()
            up()
            now += 100
        }
        pass(200)
        assertEquals(listOf("press LEFT", "release LEFT", "press LEFT", "release LEFT"), log)
    }

    @Test
    fun `a tap and a movement within 200 ms drag until the finger lifts`() {
        down()
        up()
        now += 150
        down()
        pass(500)
        assertEquals(listOf("press LEFT"), log)
        moveTo(120.0, 100.0)
        moveTo(130.0, 100.0)
        up()
        assertEquals(listOf("press LEFT", "move 10 0", "release LEFT"), log)
        pass(1_000)
        assertEquals(3, log.size)
    }

    @Test
    fun `a finger that rests is no tap`() {
        down()
        up(after = 301)
        assertTrue(log.isEmpty())
    }

    @Test
    fun `movement starts after 8 dp and keeps the rest of a fraction`() {
        down()
        moveTo(108.0, 100.0)
        assertTrue(log.isEmpty())
        moveTo(109.0, 100.0)
        moveTo(109.6, 100.0, after = 1_000_000)
        assertTrue(log.isEmpty())
        moveTo(110.2, 100.0, after = 1_000_000)
        assertEquals(listOf("move 1 0"), log)
    }

    @Test
    fun `speed multiplies and fast fingers get up to three times`() {
        pad.speed = 2.0
        down()
        moveTo(200.0, 100.0)
        moveTo(260.0, 100.0, after = 100)
        moveTo(380.0, 100.0, after = 10)
        assertEquals(listOf("move 360 0", "move 720 0"), log)
        pad.speed = 1.0
        moveTo(410.0, 100.0, after = 100)
        assertEquals("move 60 0", log.last())
    }

    @Test
    fun `two fingers scroll one step for 40 dp in the direction of the larger movement`() {
        down()
        down(2, 150.0)
        bothTo(100.0, 110.0)
        bothTo(140.0, 149.0)
        assertTrue(log.isEmpty())
        bothTo(300.0, 190.0)
        assertEquals(listOf("scroll 2 0"), log)
        bothTo(100.0, 110.0)
        assertEquals("scroll -2 0", log.last())
        up(2)
        moveTo(500.0, 500.0)
        up()
        assertEquals(2, log.size)
    }

    @Test
    fun `content follows the fingers sideways, and reversing turns both round`() {
        pad.isReversed = true
        down()
        down(2, 150.0)
        bothTo(110.0, 100.0)
        bothTo(150.0, 100.0)
        assertEquals(listOf("scroll 0 1"), log)
        pad.isReversed = false
        bothTo(190.0, 100.0)
        assertEquals("scroll 0 -1", log.last())
    }

    @Test
    fun `a tap with two fingers is a right click, with three nothing`() {
        down()
        down(2, 150.0)
        up(2)
        up()
        assertEquals(listOf("press RIGHT", "release RIGHT"), log)
        down()
        down(2, 150.0)
        down(3, 200.0)
        up(2)
        up(3)
        up()
        assertEquals(2, log.size)
    }

    @Test
    fun `a touch that the system ends releases the button and clicks nothing`() {
        down()
        up()
        down()
        moveTo(150.0, 100.0)
        pad.cancel()
        assertEquals(listOf("press LEFT", "release LEFT"), log)
        down()
        pad.cancel()
        assertEquals(2, log.size)
    }

    @Test
    fun `after forgetting, fingers that are still down do nothing until all have lifted`() {
        down()
        up()
        down()
        moveTo(150.0, 100.0)
        pad.forget()
        moveTo(250.0, 100.0)
        down(2, 150.0)
        bothTo(300.0, 300.0)
        up(2)
        up()
        pass(1_000)
        assertEquals(listOf("press LEFT"), log)
        down()
        up()
        assertEquals("press LEFT", log.last())
        assertEquals(2, log.size)
    }
}

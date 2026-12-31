package io.github.hlgaukll.lazycontrol.link

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class LookAttemptsTest {
    private val clock = TestClock()
    private val attempts = LookAttempts(clock, LinkTimes()).apply { turnTo(1) }

    private fun attempt(openFor: Long?, hasFailed: Boolean = true) {
        attempts.began()
        if (openFor != null) {
            attempts.opened()
            clock.now += openFor
        }
        attempts.ended(hasFailed)
    }

    @Test
    fun `a new look is tried at once, the same one 5 s after the last attempt began`() {
        assertEquals(0, attempts.wait)
        attempt(openFor = 1_000)
        assertEquals(4_000, attempts.wait)
        attempts.turnTo(1)
        assertEquals(4_000, attempts.wait)
        attempts.turnTo(2)
        assertEquals(0, attempts.wait)
    }

    @Test
    fun `three failures in a row are enough until the next look`() {
        attempt(null)
        attempt(9_999)
        assertTrue(attempts.isPossible)
        attempt(null)
        assertFalse(attempts.isPossible)
        attempts.turnTo(1)
        assertFalse(attempts.isPossible)
        attempts.turnTo(2)
        assertTrue(attempts.isPossible)
    }

    @Test
    fun `a connection that stayed open for 10 s begins the count again`() {
        attempt(null)
        attempt(null)
        attempt(10_000)
        attempt(null)
        attempt(null)
        assertTrue(attempts.isPossible)
        attempt(null)
        assertFalse(attempts.isPossible)
    }

    @Test
    fun `an end because of a condition is no failure`() {
        repeat(5) { attempt(1_000, hasFailed = false) }
        assertTrue(attempts.isPossible)
    }
}

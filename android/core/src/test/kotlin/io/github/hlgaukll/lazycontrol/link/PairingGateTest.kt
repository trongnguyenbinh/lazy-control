package io.github.hlgaukll.lazycontrol.link

import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class PairingGateTest {
    private var now = 1_000L
    private val gate = PairingGate { now }

    @Test
    fun `it accepts only while the user asked for it`() {
        assertFalse(gate.tryAccept())
        gate.isOpen = true
        assertTrue(gate.tryAccept())
    }

    @Test
    fun `one pairing runs at a time`() {
        gate.isOpen = true
        assertTrue(gate.tryStart())
        assertFalse(gate.tryAccept())
        assertFalse(gate.tryStart())
        gate.end()
        assertTrue(gate.tryAccept())
        assertFalse(gate.tryStart())
    }

    @Test
    fun `five failures in a row close it for ten minutes`() {
        gate.isOpen = true
        repeat(4) { gate.count(isPaired = false) }
        assertTrue(accepts())
        gate.count(isPaired = false)
        assertFalse(accepts())
        now += 599_999
        assertFalse(accepts())
        assertTrue(gate.tryStart())
        gate.end()
        now += 1
        assertTrue(accepts())
        repeat(4) { gate.count(isPaired = false) }
        assertTrue(accepts())
    }

    @Test
    fun `a completed pairing sets the count to zero`() {
        gate.isOpen = true
        repeat(4) { gate.count(isPaired = false) }
        gate.count(isPaired = true)
        repeat(4) { gate.count(isPaired = false) }
        assertTrue(accepts())
    }

    private fun accepts() = gate.tryAccept().also { if (it) gate.end() }
}

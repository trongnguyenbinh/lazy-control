package io.github.hlgaukll.lazycontrol.pages

import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PcSession
import io.github.hlgaukll.lazycontrol.pages.control.ControlState
import io.github.hlgaukll.lazycontrol.pages.control.ControlStatus
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class ControlStateTest {
    private val pc = PairedPc("a", "PC", session = PcSession(4, true), controls = true)
    private val state = ControlState(isServiceOn = true)

    @Test
    fun `the first thing that is missing is named`() {
        assertEquals(ControlStatus.READY, state.statusOf(pc))
        assertEquals(ControlStatus.PC_TOO_OLD, state.statusOf(pc.copy(session = PcSession(3, true))))
        assertEquals(ControlStatus.OFFLINE, state.statusOf(pc.copy(session = null)))
        assertEquals(ControlStatus.STOPPED, state.copy(isStopped = true).statusOf(pc.copy(session = null)))
        assertEquals(ControlStatus.SERVICE_OFF, ControlState(isStopped = true).statusOf(pc))
        assertEquals(ControlStatus.NOT_ALLOWED, ControlState().statusOf(pc.copy(controls = false)))
    }

    @Test
    fun `control is off after pairing`() {
        assertEquals(ControlStatus.NOT_ALLOWED, state.statusOf(PairedPc("a", "PC", session = PcSession(4, true))))
    }
}

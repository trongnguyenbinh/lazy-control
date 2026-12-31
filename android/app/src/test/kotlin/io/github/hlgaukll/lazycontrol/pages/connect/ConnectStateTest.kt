package io.github.hlgaukll.lazycontrol.pages.connect

import io.github.hlgaukll.lazycontrol.connection.NearbyPc
import io.github.hlgaukll.lazycontrol.connection.PairedPc
import io.github.hlgaukll.lazycontrol.connection.PcSession
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class ConnectStateTest {
    private val paired = PairedPc("a", "PC")

    @Test
    fun `the cable is offered without a network and without a PC`() {
        assertEquals(true, ConnectState(readiness = Readiness.NO_NETWORK).offersCable)
        assertEquals(true, ConnectState(readiness = Readiness.READY).offersCable)
        assertEquals(true, ConnectState(readiness = Readiness.READY, paired = listOf(paired)).offersCable)
    }

    @Test
    fun `the cable is not offered when a PC is there or nothing can connect`() {
        assertEquals(false, ConnectState(readiness = Readiness.READY, nearby = listOf(NearbyPc("b", "PC"))).offersCable)
        assertEquals(false, ConnectState(readiness = Readiness.READY, paired = listOf(paired.copy(session = PcSession(4, true)))).offersCable)
        assertEquals(false, ConnectState(readiness = Readiness.STOPPED).offersCable)
        assertEquals(false, ConnectState(readiness = Readiness.FAILED).offersCable)
    }
}

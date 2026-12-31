package io.github.hlgaukll.lazycontrol.manage

import io.github.hlgaukll.lazycontrol.link.PcCountdown
import io.github.hlgaukll.lazycontrol.link.PcState
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Test

class PcViewTest {
    private fun state(countdown: PcCountdown?) =
        PcState(null, null, canSleep = true, isLocked = false, isRinging = false, countdown = countdown)

    @Test
    fun `the own countdown comes before the one the PC tells`() {
        assertEquals(PcCountdown.RESTART, PcView(state(PcCountdown.SHUT_DOWN), PcAction.RESTART).runningCountdown())
        assertEquals(PcCountdown.SHUT_DOWN, PcView(state(null), PcAction.SHUT_DOWN).runningCountdown())
        assertEquals(PcCountdown.RESTART, PcView(state(PcCountdown.RESTART)).runningCountdown())
        assertNull(PcView(state(null)).runningCountdown())
        assertNull(PcView().runningCountdown())
    }
}

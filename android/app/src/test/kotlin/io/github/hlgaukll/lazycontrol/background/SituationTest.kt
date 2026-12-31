package io.github.hlgaukll.lazycontrol.background

import io.github.hlgaukll.lazycontrol.connection.Work
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class SituationTest {
    private fun check(situation: Situation, link: Boolean, service: Boolean, awake: Boolean) =
        assertEquals(listOf(link, service, awake), listOf(situation.needsLink, situation.needsService, situation.keepsAwake), "$situation")

    @Test
    fun `the table of states`() {
        check(Situation(), link = false, service = false, awake = false)
        check(Situation(isVisible = true), link = true, service = false, awake = false)
        check(Situation(isPreparing = true), link = true, service = true, awake = false)
        check(Situation(isStayingConnected = true), link = true, service = true, awake = false)
        check(Situation(isControlled = true), link = true, service = true, awake = true)
        check(Situation(isManaging = true), link = true, service = true, awake = true)
        check(Situation(isLookedAt = true), link = true, service = true, awake = false)
        check(Situation(isLookedAt = true, isAnswering = true), link = true, service = true, awake = true)
        check(Situation(work = Work.WORKING), link = true, service = true, awake = true)
        check(Situation(work = Work.WAITING), link = true, service = true, awake = false)
        check(Situation(work = Work.PAUSED), link = true, service = true, awake = false)
    }
}

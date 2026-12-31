package io.github.hlgaukll.lazycontrol.manage

import io.github.hlgaukll.lazycontrol.link.FakePcPeer
import io.github.hlgaukll.lazycontrol.link.ManageReason
import io.github.hlgaukll.lazycontrol.link.ManageReply
import io.github.hlgaukll.lazycontrol.link.ManageResult
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.PcState
import io.github.hlgaukll.lazycontrol.link.TestClock
import kotlinx.coroutines.async
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.yield
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(20)
class ManagedPcsTest {
    private val clock = TestClock()
    private val pcs = ManagedPcs(clock)
    private val peer = FakePcPeer()
    private val state = PcState(null, null, canSleep = true, isLocked = false, isRinging = false, countdown = null)
    private val view get() = pcs.view.value.getValue("desk")
    private val sent get() = peer.texts(MessageType.MANAGE)

    private fun allow() {
        pcs.connected(peer)
        pcs.stateChanged(peer, state)
    }

    private fun reply(request: Int, result: ManageResult, reason: ManageReason? = null) = pcs.replied(peer, ManageReply(request, result, reason))

    @Test
    fun `commands go only to a computer that allows them, each with a new number`() {
        pcs.order("desk", PcAction.LOCK)
        pcs.connected(peer)
        pcs.order("desk", PcAction.LOCK)
        pcs.setVolume("desk", 5)
        assertTrue(sent.isEmpty())
        assertNull(view.state)
        pcs.stateChanged(peer, state)
        assertEquals(state, view.state)
        pcs.order("desk", PcAction.LOCK)
        pcs.order("desk", PcAction.RING)
        assertEquals(listOf("""{"request":1,"action":"lock"}""", """{"request":2,"action":"ring"}"""), sent)
        pcs.stateChanged(peer, null)
        pcs.order("desk", PcAction.LOCK)
        assertEquals(2, sent.size)
    }

    @Test
    fun `without a reply for 5 s a command is not confirmed, and a late yes takes that back`() {
        allow()
        pcs.order("desk", PcAction.LOCK)
        clock.now += 4_999
        pcs.refresh()
        assertNull(view.notice)
        clock.now += 1
        pcs.refresh()
        assertEquals(PcNotice(PcAction.LOCK, NoticeKind.NOT_CONFIRMED), view.notice)
        assertEquals(1, sent.size)
        reply(1, ManageResult.ACCEPTED)
        assertNull(view.notice)
    }

    @Test
    fun `a refusal and a later failure are shown, an unknown number is not`() {
        allow()
        pcs.order("desk", PcAction.SLEEP)
        reply(9, ManageResult.REFUSED, ManageReason.BUSY)
        assertNull(view.notice)
        reply(1, ManageResult.ACCEPTED)
        reply(1, ManageResult.FAILED, ManageReason.ERROR)
        assertEquals(PcNotice(PcAction.SLEEP, NoticeKind.FAILED, ManageReason.ERROR), view.notice)
        pcs.order("desk", PcAction.LOCK)
        assertNull(view.notice)
        reply(2, ManageResult.REFUSED, ManageReason.NOT_ALLOWED)
        assertEquals(PcNotice(PcAction.LOCK, NoticeKind.REFUSED, ManageReason.NOT_ALLOWED), view.notice)
    }

    @Test
    fun `the volume goes out at most every 100 ms and the last value always`() {
        allow()
        listOf(10, 11, 12).forEach { pcs.setVolume("desk", it) }
        assertEquals(listOf("""{"request":1,"action":"volume","value":10}"""), sent)
        clock.now += 99
        pcs.refresh()
        assertEquals(1, sent.size)
        clock.now += 1
        pcs.refresh()
        pcs.refresh()
        assertEquals("""{"request":2,"action":"volume","value":12}""", sent.last())
        assertEquals(2, sent.size)
        clock.now += 100
        pcs.setVolume("desk", 13)
        assertEquals(3, sent.size)
    }

    @Test
    fun `a countdown has short times until its end`() {
        for (end in listOf(ManageResult.ENDING, ManageResult.CANCELLED, ManageResult.REFUSED, ManageResult.FAILED)) {
            peer.countdowns.clear()
            peer.posted.clear()
            allow()
            pcs.order("desk", PcAction.CANCEL)
            assertTrue(sent.isEmpty())
            pcs.order("desk", PcAction.RESTART)
            pcs.order("desk", PcAction.SHUT_DOWN)
            assertEquals(listOf("""{"request":1,"action":"restart"}"""), sent)
            assertEquals(listOf(true), peer.countdowns)
            assertEquals(PcAction.RESTART, view.ownCountdown)
            reply(1, ManageResult.ACCEPTED)
            clock.now += 6_000
            pcs.refresh()
            assertNull(view.notice)
            assertEquals(listOf(true), peer.countdowns)
            reply(1, end, if (end == ManageResult.REFUSED || end == ManageResult.FAILED) ManageReason.STOPPED else null)
            assertEquals(listOf(true, false), peer.countdowns)
            assertNull(view.ownCountdown)
            assertEquals(PcAction.RESTART, view.notice?.action)
            pcs.disconnected(peer)
        }
    }

    @Test
    fun `cancel has its own number and does not end the countdown by itself`() {
        allow()
        pcs.order("desk", PcAction.SHUT_DOWN)
        reply(1, ManageResult.ACCEPTED)
        pcs.order("desk", PcAction.CANCEL)
        assertEquals("""{"request":2,"action":"cancel"}""", sent.last())
        reply(2, ManageResult.ACCEPTED)
        assertEquals(PcAction.SHUT_DOWN, view.ownCountdown)
        reply(1, ManageResult.CANCELLED)
        assertNull(view.ownCountdown)
        assertEquals(PcNotice(PcAction.SHUT_DOWN, NoticeKind.CANCELLED), view.notice)
    }

    @Test
    fun `a restart that Windows stopped after the end of the countdown is shown`() {
        allow()
        pcs.order("desk", PcAction.RESTART)
        reply(1, ManageResult.ACCEPTED)
        reply(1, ManageResult.ENDING)
        reply(1, ManageResult.FAILED, ManageReason.STOPPED)
        assertEquals(PcNotice(PcAction.RESTART, NoticeKind.FAILED, ManageReason.STOPPED), view.notice)
        assertEquals(listOf(true, false), peer.countdowns)
    }

    @Test
    fun `a connection lost during a countdown is told`() = runBlocking<Unit> {
        allow()
        pcs.order("desk", PcAction.RESTART)
        val told = async { pcs.interruptedCountdowns.first() }
        yield()
        pcs.disconnected(peer)
        assertEquals("Desk", told.await())
        assertTrue(pcs.view.value.isEmpty())
    }
}

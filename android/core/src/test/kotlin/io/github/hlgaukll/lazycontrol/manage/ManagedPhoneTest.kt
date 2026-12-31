package io.github.hlgaukll.lazycontrol.manage

import io.github.hlgaukll.lazycontrol.link.FakePcPeer
import io.github.hlgaukll.lazycontrol.link.ManageCommand
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.TestClock
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class ManagedPhoneTest {
    private val clock = TestClock()
    private val sound = mutableListOf<String>()
    private val player = object : RingPlayer {
        override fun start(number: Long) {
            sound += "start $number"
        }

        override fun stop() {
            sound += "stop"
        }
    }
    private val phone = ManagedPhone(player, clock)
    private val peer = FakePcPeer(managesPhone = true)

    private fun FakePcPeer.states() = texts(MessageType.MANAGE_STATE)

    private fun FakePcPeer.replies() = texts(MessageType.MANAGE_REPLY)

    private fun ring(from: FakePcPeer = peer, request: Int = 1) = phone.received(from, ManageCommand(request, "ring"))

    private fun state(rest: String = "", isRinging: Boolean = false) =
        """{"allowed":true,$rest"canSleep":false,"locked":false,"ringing":$isRinging,"wake":[]}"""

    private fun accepted(request: Int) = """{"request":$request,"result":"accepted"}"""

    private fun refused(request: Int, reason: String) = """{"request":$request,"result":"refused","reason":"$reason"}"""

    @Test
    fun `the state is told at the start and a changed permission at once`() {
        peer.managesPhone = false
        phone.batteryChanged(Battery(64, false))
        phone.connected(peer)
        assertEquals(listOf("""{"allowed":false}"""), peer.states())
        assertFalse(phone.isWatched.value)
        peer.managesPhone = true
        phone.refresh()
        assertEquals(state(""""battery":64,"charging":false,"""), peer.states().last())
        assertTrue(phone.isWatched.value)
        peer.managesPhone = false
        phone.refresh()
        assertEquals("""{"allowed":false}""", peer.states().last())
        assertEquals(3, peer.states().size)
        phone.batteryChanged(Battery(63, false))
        clock.now += 5_000
        phone.refresh()
        assertEquals(3, peer.states().size)
    }

    @Test
    fun `changed values go out once a second with the last value`() {
        phone.connected(peer)
        phone.batteryChanged(Battery(50, false))
        phone.batteryChanged(Battery(51, true))
        assertEquals(listOf(state()), peer.states())
        clock.now += 1_000
        phone.refresh()
        phone.refresh()
        assertEquals(listOf(state(), state(""""battery":51,"charging":true,""")), peer.states())
    }

    @Test
    fun `ringing is accepted when it is heard and ends with stop`() {
        phone.connected(peer)
        ring()
        assertEquals(listOf("start 1"), sound)
        assertTrue(peer.replies().isEmpty())
        assertEquals(Ringing("Desk", false), phone.ringing.value)
        phone.answered(1, true)
        assertEquals(listOf(accepted(1)), peer.replies())
        assertEquals(Ringing("Desk", true), phone.ringing.value)
        clock.now += 1_000
        phone.refresh()
        assertEquals(state(isRinging = true), peer.states().last())
        ring(request = 2)
        assertEquals(accepted(2), peer.replies().last())
        phone.received(peer, ManageCommand(3, "stopRing"))
        assertEquals(accepted(3), peer.replies().last())
        assertEquals(listOf("start 1", "stop"), sound)
        assertNull(phone.ringing.value)
        phone.received(peer, ManageCommand(4, "stopRing"))
        assertEquals(accepted(4), peer.replies().last())
        assertEquals(2, sound.size)
    }

    @Test
    fun `a phone that cannot ring refuses everyone who asked`() {
        val other = FakePcPeer("other", "Other", managesPhone = true)
        phone.connected(peer)
        phone.connected(other)
        ring()
        ring(other, 7)
        phone.answered(1, false)
        assertEquals(listOf(refused(1, "unavailable")), peer.replies())
        assertEquals(listOf(refused(7, "unavailable")), other.replies())
        assertNull(phone.ringing.value)
        assertEquals(listOf("start 1"), sound)
        ring(request = 2)
        phone.answered(1, true)
        assertEquals(Ringing("Desk", false), phone.ringing.value)
        phone.answered(2, true)
        assertEquals(accepted(2), peer.replies().last())
    }

    @Test
    fun `ringing ends after 30 s, with the session, with the permission and by the user`() {
        val ends = listOf<(FakePcPeer) -> Unit>(
            {
                clock.now += 29_999
                phone.refresh()
                assertEquals(true, phone.ringing.value?.isHeard)
                clock.now += 1
                phone.refresh()
            },
            { phone.disconnected(it) },
            {
                it.managesPhone = false
                phone.refresh()
            },
            { phone.stopRinging() }
        )
        ends.forEachIndexed { index, end ->
            val asking = FakePcPeer(managesPhone = true)
            phone.connected(asking)
            ring(asking)
            phone.answered(index + 1L, true)
            end(asking)
            assertNull(phone.ringing.value, "$index")
            assertEquals("stop", sound.last())
            assertEquals(2 * (index + 1), sound.size)
            phone.disconnected(asking)
        }
    }

    @Test
    fun `another computer may stop, but its end does not`() {
        val other = FakePcPeer("other", "Other", managesPhone = true)
        phone.connected(peer)
        phone.connected(other)
        ring()
        phone.answered(1, true)
        ring(other)
        phone.disconnected(other)
        assertEquals(Ringing("Desk", true), phone.ringing.value)
        phone.connected(other)
        phone.received(other, ManageCommand(1, "stopRing"))
        assertNull(phone.ringing.value)
    }

    @Test
    fun `other commands are unavailable and without permission all are not allowed`() {
        phone.connected(peer)
        phone.received(peer, ManageCommand(1, "lock"))
        phone.received(peer, ManageCommand(2, "volume", 3))
        phone.received(peer, ManageCommand(3, "dance"))
        assertEquals((1..3).map { refused(it, "unavailable") }, peer.replies())
        peer.managesPhone = false
        ring(request = 4)
        phone.received(peer, ManageCommand(5, "dance"))
        assertEquals((4..5).map { refused(it, "notAllowed") }, peer.replies().drop(3))
        val stranger = FakePcPeer(managesPhone = true)
        ring(stranger, 6)
        assertEquals(listOf(refused(6, "notAllowed")), stranger.replies())
        assertTrue(sound.isEmpty())
    }

    @Test
    fun `at most 20 commands in a second from one computer`() {
        val other = FakePcPeer("other", "Other", managesPhone = true)
        phone.connected(peer)
        phone.connected(other)
        (1..22).forEach { phone.received(peer, ManageCommand(it, "stopRing")) }
        assertEquals((1..20).map(::accepted) + listOf(refused(21, "busy"), refused(22, "busy")), peer.replies())
        phone.received(other, ManageCommand(1, "stopRing"))
        assertEquals(listOf(accepted(1)), other.replies())
        clock.now += 1_000
        phone.received(peer, ManageCommand(23, "stopRing"))
        assertEquals(accepted(23), peer.replies().last())
    }
}

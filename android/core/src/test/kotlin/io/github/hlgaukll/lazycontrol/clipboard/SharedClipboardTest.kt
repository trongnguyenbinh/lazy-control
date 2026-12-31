package io.github.hlgaukll.lazycontrol.clipboard

import io.github.hlgaukll.lazycontrol.link.FakePcPeer
import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.TestClock
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout
import org.junit.jupiter.api.assertThrows

@Timeout(20)
class SharedClipboardTest {
    private val clock = TestClock()
    private val taken = mutableListOf<Pair<String, ClipboardContent>>()
    private val clipboard = SharedClipboard(clock) { id, content -> taken += id to content }
    private val written = mutableListOf<String>()
    private val peer = FakePcPeer()

    private fun flags(peer: FakePcPeer) = peer.posted.filter { it.type == MessageType.CLIPBOARD_ON }.map { it.content.single().toInt() }

    private fun CoroutineScope.serve(peer: FakePcPeer) =
        launch { peer.outgoing.serve({ clipboard.mayGet(peer) }) { written += "${peer.id} ${it.content.decodeToString()}" } }

    private fun text(text: String) = ClipboardContent.Text(text)

    @Test
    fun `the computer hears whether its content is taken, at the start and at each change`() {
        clipboard.connected(peer)
        assertEquals(listOf(0), flags(peer))
        clipboard.refresh()
        assertEquals(listOf(0), flags(peer))
        peer.sendsClipboard = true
        clipboard.refresh()
        peer.getsClipboard = true
        clipboard.refresh()
        assertEquals(listOf(0, 1), flags(peer))
        val again = FakePcPeer(sendsClipboard = true)
        clipboard.connected(again)
        assertEquals(listOf(1), flags(again))
    }

    @Test
    fun `content is taken only with permission and checked only then`() {
        val broken = Message(MessageType.TEXT)
        clipboard.connected(peer)
        clipboard.received(peer, broken)
        assertTrue(taken.isEmpty())
        peer.sendsClipboard = true
        clipboard.received(peer, Message(MessageType.TEXT, "a".encodeToByteArray()))
        assertEquals("desk" to "a", taken.single().let { (id, content) -> id to (content as ClipboardContent.Text).text })
        assertThrows<InvalidContentException> { clipboard.received(peer, broken) }
        peer.hasClipboard = false
        clipboard.received(peer, broken)
        assertEquals(1, taken.size)
    }

    @Test
    fun `an answer decides, and without one for 5 s the app counts as old`() {
        clipboard.connected(peer)
        assertEquals(mapOf("desk" to ClipboardAnswer.WAITING), clipboard.answers.value)
        clock.now += 4_999
        clipboard.refresh()
        assertEquals(ClipboardAnswer.WAITING, clipboard.answers.value["desk"])
        clock.now += 1
        clipboard.refresh()
        assertEquals(ClipboardAnswer.MISSING, clipboard.answers.value["desk"])
        clipboard.answered(peer, true)
        assertEquals(ClipboardAnswer.TAKES, clipboard.answers.value["desk"])
        clipboard.answered(peer, false)
        clock.now += 60_000
        clipboard.refresh()
        assertEquals(ClipboardAnswer.REFUSES, clipboard.answers.value["desk"])
        clipboard.disconnected(peer)
        assertTrue(clipboard.answers.value.isEmpty())
    }

    @Test
    fun `a device without the messages gets none and its answer is ignored`() {
        val old = FakePcPeer(hasClipboard = false)
        clipboard.connected(old)
        clipboard.answered(old, true)
        assertTrue(old.posted.isEmpty())
        assertEquals(ClipboardAnswer.MISSING, clipboard.answers.value["desk"])
    }

    @Test
    fun `content goes to the computers that may get it and take it`() = runBlocking<Unit> {
        val peers = listOf(
            FakePcPeer("both", getsClipboard = true), FakePcPeer("notAllowed"), FakePcPeer("refuses", getsClipboard = true),
            FakePcPeer("silent", getsClipboard = true), FakePcPeer("notChosen", getsClipboard = true)
        )
        peers.forEach { clipboard.connected(it) }
        peers.filter { it.id != "silent" }.forEach { clipboard.answered(it, it.id != "refuses") }
        val serving = peers.map { serve(it) }
        assertEquals(setOf("both"), clipboard.send(setOf("both", "notAllowed", "refuses", "silent"), text("a")))
        assertEquals(listOf("both a"), written)
        serving.forEach { it.cancelAndJoin() }
    }

    @Test
    fun `content that waits is dropped by a no, by the user, by newer content and by the end`() = runBlocking<Unit> {
        val drops = listOf(
            { clipboard.answered(peer, false) },
            {
                peer.getsClipboard = false
                clipboard.refresh()
            },
            { clipboard.disconnected(peer) }
        )
        for (drop in drops) {
            peer.getsClipboard = true
            clipboard.connected(peer)
            clipboard.answered(peer, true)
            val sending = async { clipboard.send(setOf("desk"), text("old")) }
            delay(50)
            drop()
            assertEquals(emptySet<String>(), sending.await())
        }
        val fresh = FakePcPeer(getsClipboard = true)
        clipboard.connected(fresh)
        clipboard.answered(fresh, true)
        val older = async { clipboard.send(setOf("desk"), text("old")) }
        delay(50)
        val newer = async { clipboard.send(setOf("desk"), text("new")) }
        delay(50)
        val serving = serve(fresh)
        assertEquals(emptySet<String>(), older.await())
        assertEquals(setOf("desk"), newer.await())
        assertEquals(listOf("desk new"), written)
        serving.cancelAndJoin()
    }

    @Test
    fun `a send that was given up is not sent later, and one while control runs is refused`() = runBlocking<Unit> {
        peer.getsClipboard = true
        clipboard.connected(peer)
        clipboard.answered(peer, true)
        val sending = async { clipboard.send(setOf("desk"), text("old")) }
        delay(50)
        sending.cancelAndJoin()
        val serving = launch { peer.outgoing.serve({ false }) { written += "wrong" } }
        assertEquals(emptySet<String>(), clipboard.send(setOf("desk"), text("a")))
        assertTrue(written.isEmpty())
        serving.cancelAndJoin()
        assertFalse(clipboard.answers.value.isEmpty())
    }

    @Test
    fun `content that breaks the rules cannot be sent`() {
        assertThrows<IllegalArgumentException> { runBlocking { clipboard.send(setOf("desk"), text("")) } }
    }
}

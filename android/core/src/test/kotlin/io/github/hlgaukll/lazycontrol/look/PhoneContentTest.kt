package io.github.hlgaukll.lazycontrol.look

import io.github.hlgaukll.lazycontrol.link.ContentRights
import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.link.TestClock
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.atomic.AtomicInteger
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.cancel
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

class PhoneContentTest {
    private class Peer(override val id: String, override var contentRights: ContentRights = ContentRights(seesPhotos = true)) : ContentPeer {
        val states = mutableListOf<String>()
        override val name = "PC $id"
        override val look = MutableStateFlow(LookMoment())

        override fun post(message: Message) {
            check(message.type == MessageType.CONTENT_STATE)
            states += Regex("\"photos\":\"([a-z]+)\"").find(message.content.decodeToString())!!.groupValues[1]
        }
    }

    private val clock = TestClock()
    private val signs = mutableListOf<List<String>>()
    private var access = ContentAccess(PhotoAccess.ALL, canShowNotice = true, isLocked = false, wasUnlocked = true)
    private var beforeSign = {}
    private val content = PhoneContent(clock, hasPhotos = true, { access }) { lookers ->
        beforeSign()
        signs += lookers.map { it.id }
    }

    private fun connect(peer: Peer) = peer.also { content.connected(it) }

    @Test
    fun `each PC gets its state at the start and at each change, once`() {
        val allowed = connect(Peer("a"))
        val other = connect(Peer("b", ContentRights()))
        content.refresh()
        access = access.copy(isLocked = true)
        content.refresh()
        access = access.copy(photos = PhotoAccess.SOME, isLocked = false)
        content.refresh()
        access = access.copy(canShowNotice = false)
        content.refresh()
        assertEquals(listOf("ready", "locked", "some", "missing"), allowed.states)
        assertEquals(listOf("off"), other.states)
        other.contentRights = ContentRights(seesPhotos = true)
        content.refresh()
        assertEquals(listOf("off", "missing"), other.states)
    }

    @Test
    fun `while there is no list of photos yet, the state is off whatever is allowed, and nobody is said to look`() {
        val content = PhoneContent(clock, hasPhotos = false, { access }) { signs += it.map(Looker::id) }
        val peer = Peer("a", ContentRights(seesPhotos = true, whileLocked = true))
        content.connected(peer)
        content.turned(peer, 1)
        content.refresh()
        assertEquals(listOf("off"), peer.states)
        assertNull(peer.look.value.current)
        assertEquals(emptyList<List<String>>(), signs)
    }

    @Test
    fun `the user sees who looks before the look is open, also while the phone is locked`() {
        val peer = connect(Peer("a"))
        var wasOpen = true
        beforeSign = { wasOpen = peer.look.value.current != null }
        content.turned(peer, 1)
        assertEquals(false, wasOpen)
        assertEquals(1, peer.look.value.current?.number)
        beforeSign = {}
        access = access.copy(isLocked = true)
        content.refresh()
        content.turned(peer, 2)
        assertEquals(listOf(listOf("a")), signs)
        content.turned(peer, 0)
        assertEquals(listOf(listOf("a"), emptyList()), signs)
        assertNull(peer.look.value.current)
    }

    @Test
    fun `an access that goes away ends the look, and when it comes back the connection is a new one`() {
        val peer = connect(Peer("a"))
        content.turned(peer, 1)
        val first = peer.look.value.current
        access = access.copy(photos = PhotoAccess.NONE)
        content.refresh()
        assertNull(peer.look.value.current)
        access = access.copy(photos = PhotoAccess.ALL)
        content.refresh()
        val second = peer.look.value.current
        assertEquals(listOf(1, 1, false), listOf(first?.number, second?.number, first == second))
        assertEquals(listOf(listOf("a"), emptyList(), listOf("a")), signs)
    }

    @Test
    fun `a stop holds for one PC at once and until it is allowed again`() {
        val stopped = connect(Peer("a"))
        val other = connect(Peer("b"))
        content.turned(stopped, 1)
        content.turned(other, 1)
        content.stop("a")
        assertEquals(listOf("ready", "off"), stopped.states)
        assertEquals(listOf("ready"), other.states)
        assertEquals(listOf("b"), content.lookers.value.map { it.id })
        content.disconnected(stopped)
        val again = connect(Peer("a"))
        assertEquals(listOf("off"), again.states)
        content.allowAgain("a")
        assertEquals(listOf("off", "ready"), again.states)
    }

    @Test
    fun `a PC that was removed is not stopped after pairing again`() {
        content.stop("a")
        content.refresh(setOf("b"))
        assertEquals(listOf("ready"), connect(Peer("a")).states)
    }

    @Test
    fun `the end of the session ends the look`() {
        val peer = connect(Peer("a"))
        content.turned(peer, 1)
        content.disconnected(peer)
        assertEquals(emptyList<Looker>(), content.lookers.value)
        assertEquals(listOf(listOf("a"), emptyList()), signs)
    }

    @Test
    fun `a wrong number changes nothing and is refused`() {
        val peer = connect(Peer("a"))
        content.turned(peer, 2)
        assertThrows<InvalidContentException> { content.turned(peer, 2) }
        assertEquals(2, peer.look.value.current?.number)
    }

    private fun message(type: MessageType, text: String) = Message(type, text.encodeToByteArray())

    private fun list(number: Int, area: String = "photos") = message(MessageType.CONTENT_ASK, """{"request":$number,"area":"$area","count":10}""")

    private fun picture(number: Int) = Message(MessageType.PICTURE_ASK, byteArrayOf(number.toByte(), 0, 0, 0, 5, 0, 0, 0, 1))

    private fun answers(peer: Peer, vararg asked: Message, before: () -> Unit = {}): List<String> = runBlocking {
        val incoming = Channel<Message>(Channel.UNLIMITED)
        val sent = CopyOnWriteArrayList<String>()
        val scope = CoroutineScope(coroutineContext + Job())
        asked.forEach { incoming.trySend(it) }
        val requests = asked.count { it.type != MessageType.CONTENT_CANCEL }
        val done = Job()
        before()
        scope.launch {
            content.serve(peer, { incoming.receive() }) {
                sent += if (it.type == MessageType.CONTENT_FAILED) "${it.content[0]}: ${it.content[4]}" else it.content.decodeToString()
                if (sent.size == requests) done.complete()
            }
        }
        withTimeout(5_000) { done.join() }
        scope.cancel()
        sent
    }

    @Test
    fun `asks for lists, pictures and actions get the answer for what the phone does not have`() {
        val peer = connect(Peer("a"))
        val get = message(MessageType.CONTENT_ACT, """{"request":5,"action":"get","entries":[1]}""")
        val expected = listOf("1: 1", "2: 1", "3: 1", "4: 2", """{"request":5,"result":"refused","reason":"unavailable"}""")
        assertEquals(expected, answers(peer, list(1), list(2, "albums"), list(3, "folder"), picture(4), get))
    }

    @Test
    fun `a locked phone answers a list with reason 4, but not one of an area it does not know`() {
        val peer = connect(Peer("a"))
        assertEquals(listOf("1: 4", "2: 1"), answers(peer, list(1), list(2, "folder")) { access = access.copy(isLocked = true) })
        assertEquals(listOf("ready", "locked"), peer.states)
    }

    @Test
    fun `a cancelled request gets one answer`() {
        val cancel = Message(MessageType.CONTENT_CANCEL, byteArrayOf(1, 0, 0, 0))
        assertEquals(listOf("1: 6", "2: 1"), answers(connect(Peer("a")), list(1), cancel, cancel, list(2)))
    }

    @Test
    fun `a request is open until its answer is written, and what goes beyond the limit waits for that`() = runBlocking<Unit> {
        val incoming = Channel<Message>(Channel.UNLIMITED)
        val sent = Channel<Int>(Channel.UNLIMITED)
        val isFree = Job()
        val read = AtomicInteger()
        val peer = connect(Peer("a"))
        val serving = launch {
            content.serve(peer, { incoming.receive().also { read.incrementAndGet() } }) {
                isFree.join()
                sent.trySend(it.content[0].toInt())
            }
        }
        for (number in 1..4) incoming.trySend(list(number))
        delay(100)
        incoming.trySend(list(5))
        incoming.trySend(Message(MessageType.CONTENT_CANCEL, byteArrayOf(1, 0, 0, 0)))
        delay(200)
        assertEquals(listOf(5, true), listOf(read.get(), content.isAnswering.first()))
        isFree.complete()
        withTimeout(5_000) { assertEquals(listOf(1, 2, 3, 4, 5), List(5) { sent.receive() }) }
        incoming.trySend(list(6))
        withTimeout(5_000) { assertEquals(6, sent.receive()) }
        withTimeout(5_000) { content.isAnswering.first { !it } }
        serving.cancel()
    }

    @Test
    fun `a connection that ends with open requests leaves none behind`() = runBlocking<Unit> {
        val incoming = Channel<Message>(Channel.UNLIMITED)
        val peer = connect(Peer("a"))
        val serving = launch { content.serve(peer, { incoming.receive() }) { awaitCancellation() } }
        for (number in 1..3) incoming.trySend(list(number))
        withTimeout(5_000) { content.isAnswering.first { it } }
        serving.cancelAndJoin()
        assertEquals(false, content.isAnswering.first())
    }

    @Test
    fun `the eleventh list within a second is one too many`() {
        val desk = ContentDesk(clock, MutableStateFlow(0)) { AreaState.READY }
        fun reasonFor(number: Int) = runBlocking {
            var reason = 0
            desk.answer(desk.received(list(number))!!) { reason = it.content[4].toInt() }
            reason
        }
        assertEquals(List(10) { 1 } + 5, (1..11).map(::reasonFor))
        clock.now += 1_000
        assertEquals(1, reasonFor(12))
    }
}

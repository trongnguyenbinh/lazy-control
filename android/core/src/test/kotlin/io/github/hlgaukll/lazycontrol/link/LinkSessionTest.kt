package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.files.Offer
import io.github.hlgaukll.lazycontrol.files.OfferId
import io.github.hlgaukll.lazycontrol.files.OfferKind
import java.io.IOException
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.util.concurrent.atomic.AtomicInteger
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout
import org.junit.jupiter.api.assertThrows

@Timeout(60)
class LinkSessionTest {
    private val links = mutableListOf<TestLink>()
    private val peers = mutableListOf<FakePeer>()
    private val lower = TestIdentities.lower
    private val higher = TestIdentities.higher

    @AfterEach
    fun stop() = runBlocking {
        peers.forEach { it.close() }
        links.forEach { it.stop() }
    }

    @Test
    fun `the times are those of the contract`() {
        val times = LinkTimes()
        assertEquals(listOf<Long>(10_000, 60_000, 5_000, 15_000, 3_000), listOf(times.hello, times.pairing, times.alive, times.silence, times.secondDial))
        assertEquals(listOf<Long>(5_000, 3_000, 10_000, 60_000), listOf(times.filesRetry, times.announce, times.forget, times.afterUse))
    }

    @Test
    fun `known devices connect, connect again after a lost connection and after a restart`() = runBlocking<Unit> {
        val hub = DiscoveryHub()
        val a = link(lower, hub, known(higher))
        val b = link(higher, hub, known(lower))
        a.connectedTo(higher)
        b.connectedTo(lower)
        repeat(3) {
            val before = listOf(a, b).map { it.startedCount() }
            a.sockets.cut()
            b.sockets.cut()
            eventually { a.startedCount() > before[0] && b.startedCount() > before[1] }
            a.connectedTo(higher)
            b.connectedTo(lower)
        }
        b.stop()
        a.link.connected.until { it.isEmpty() }
        b.start()
        a.connectedTo(higher)
        b.connectedTo(lower)
        assertEquals(DeviceKind.PHONE, a.store.saved.single().kind)
        assertEquals(b.address(), a.store.saved.single().addresses.first())
        assertEquals(setOf("127.0.0.1"), a.sockets.hosts.toSet())
    }

    @Test
    fun `the higher one opens the session when the lower cannot`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher))
        val b = link(higher, null, listOf(KnownPc(lower.id, "A", listOf(a.address()))))
        b.connectedTo(lower)
        a.connectedTo(higher)
        assertTrue(a.sockets.dialed.isEmpty())
    }

    @Test
    fun `an unknown certificate gets no session, no data and no files`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher))
        val stranger = peer(TestIdentities.highest)
        listOf(Purpose.SESSION, Purpose.DATA, Purpose.FILES, Purpose.PAIR).forEach { purpose ->
            val connection = stranger.dial(a.address().port)
            connection.send(stranger.hello(purpose))
            assertTrue(connection.isRefused(), purpose.name)
        }
        assertTrue(a.link.connected.value.isEmpty())
    }

    @Test
    fun `data and files need the session of the same certificate`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher) + known(TestIdentities.highest))
        a.link.setFiles(true)
        val desk = peer(higher)
        desk.openSession(a.address().port)
        val other = peer(TestIdentities.highest)
        listOf(Purpose.DATA, Purpose.FILES).forEach { purpose ->
            val connection = other.dial(a.address().port)
            connection.send(other.hello(purpose))
            assertTrue(connection.isRefused())
        }
        val wrongToken = desk.dial(a.address().port)
        wrongToken.send(desk.hello(Purpose.FILES, "f".repeat(32)))
        assertTrue(wrongToken.isRefused())
        val second = desk.dial(a.address().port)
        second.send(desk.hello(Purpose.DATA))
        assertTrue(second.isRefused())
        a.connectedTo(higher)
    }

    @Test
    fun `a first message other than hello closes the connection`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher))
        val connection = peer(higher).dial(a.address().port)
        connection.send(Message(MessageType.ALIVE))
        assertTrue(connection.isRefused())
    }

    @Test
    fun `another certificate than expected gets nothing and the user is told once`() = runBlocking<Unit> {
        val wrong = peer(TestIdentities.highest)
        val server = wrong.listen()
        val events = mutableListOf<LinkEvent>()
        val a = TestLink(lower, null, listOf(KnownPc(higher.id, "Desk", listOf(PcAddress("127.0.0.1", server.localPort))))).also { links += it }
        val listening = launch { a.link.events.collect { events += it } }
        delay(50)
        a.start()
        repeat(2) { assertTrue(kotlinx.coroutines.withContext(kotlinx.coroutines.Dispatchers.IO) { wrong.accept(server) }.isRefused()) }
        delay(100)
        assertEquals(listOf<LinkEvent>(LinkEvent.PairAgain(higher.id, "Desk")), events)
        listening.cancel()
    }

    @Test
    fun `the user is told again when the certificate changes again after a session`() = runBlocking<Unit> {
        val wrong = peer(TestIdentities.highest)
        val server = wrong.listen()
        val warnings = AtomicInteger()
        val a = TestLink(lower, null, listOf(KnownPc(higher.id, "Desk", listOf(PcAddress("127.0.0.1", server.localPort))))).also { links += it }
        val listening = launch(start = CoroutineStart.UNDISPATCHED) { a.link.events.collect { if (it is LinkEvent.PairAgain) warnings.incrementAndGet() } }
        val serving = launch(Dispatchers.IO) { answerUntilClosed(wrong, server) }
        try {
            a.start()
            eventually { warnings.get() == 1 }
            val desk = peer(higher)
            desk.openSession(a.address().port)
            a.connectedTo(higher)
            desk.close()
            eventually { warnings.get() == 2 }
        } finally {
            server.close()
            serving.join()
            listening.cancel()
        }
    }

    @Test
    fun `the user is told again when the PC connected while the wrong certificate was found`() = runBlocking<Unit> {
        val wrong = peer(TestIdentities.highest)
        val server = wrong.listen()
        val warnings = AtomicInteger()
        val silentPort = 2
        val addresses = listOf(server.localPort, silentPort).map { PcAddress("127.0.0.1", it) }
        val a = TestLink(lower, null, listOf(KnownPc(higher.id, "Desk", addresses)), quick.copy(connect = 2_000)).also { links += it }
        a.sockets.silentPorts += silentPort
        val listening = launch(start = CoroutineStart.UNDISPATCHED) { a.link.events.collect { if (it is LinkEvent.PairAgain) warnings.incrementAndGet() } }
        val serving = launch(Dispatchers.IO) { answerUntilClosed(wrong, server) }
        try {
            a.start()
            eventually { silentPort in a.sockets.dialed }
            val desk = peer(higher)
            desk.openSession(a.address().port)
            a.connectedTo(higher)
            assertEquals(0, warnings.get())
            eventually { warnings.get() == 1 }
            assertEquals(1, a.link.connected.value.size)
            desk.close()
            eventually { warnings.get() == 2 }
        } finally {
            server.close()
            serving.join()
            listening.cancel()
        }
    }

    @Test
    fun `control and managing are refused, the rest of a computer is ignored`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher))
        val control = peer(higher).openSession(a.address().port)
        assertArrayEquals("""{"allowed":false}""".encodeToByteArray(), control.next(MessageType.MANAGE_STATE).content)
        control.send(Message(MessageType.ENTER, """{"edge":0,"fraction":0.5}""".encodeToByteArray()))
        assertArrayEquals(byteArrayOf(0), control.next(MessageType.ENTER_REPLY).content)
        control.send(Message(MessageType.LEAVE))
        control.send(Message(MessageType.PLACE, byteArrayOf(2)))
        control.send(Message(MessageType.MANAGE_STATE, ManageState.NOT_ALLOWED))
        control.send(offer(OfferKind.COPY))
        control.send(offer(OfferKind.DRAG))
        control.send(offer(OfferKind.SEND))
        control.send(Message(MessageType.MANAGE, """{"request":9,"action":"lock"}""".encodeToByteArray()))
        assertEquals(ManageReply(9, ManageResult.REFUSED, ManageReason.NOT_ALLOWED), ManageReply.read(control.next(MessageType.MANAGE_REPLY).content))
        assertEquals(listOf("started", "received OFFER"), a.handler.log)
        a.connectedTo(higher)
    }

    @Test
    fun `older computers get only what they know`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher), quick.copy(alive = 100))
        a.link.setFiles(true)
        val first = peer(higher, 1).openSession(a.address().port)
        assertEquals(setOf(MessageType.ALIVE), first.collect(400).toSet())
        a.link.connected.until { it.isEmpty() }
        val second = peer(higher, 2).openSession(a.address().port)
        assertEquals(setOf(MessageType.ALIVE, MessageType.FILES_ON), second.collect(400).toSet())
    }

    @Test
    fun `an invalid message ends the session`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher))
        val control = peer(higher).openSession(a.address().port)
        a.connectedTo(higher)
        control.send(Message(MessageType.FILES_ON, byteArrayOf(2)))
        a.link.connected.until { it.isEmpty() }
        eventually { a.handler.log.last() == "ended" }
    }

    @Test
    fun `a silent computer is dropped and signs of life are sent`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher), quick.copy(alive = 200, silence = 1_000))
        val start = System.nanoTime()
        val control = peer(higher).openSession(a.address().port)
        val types = control.collect(5_000)
        val passed = (System.nanoTime() - start) / 1_000_000
        assertTrue(passed in 900..2_000, "$passed ms")
        assertTrue(types.count { it == MessageType.ALIVE } in 3..5, "$types")
        a.link.connected.until { it.isEmpty() }
    }

    @Test
    fun `a session that hears signs of life stays`() = runBlocking<Unit> {
        val hub = DiscoveryHub()
        val times = quick.copy(alive = 100, silence = 400)
        val a = link(lower, hub, known(higher), times)
        link(higher, hub, known(lower), times)
        a.connectedTo(higher)
        delay(1_500)
        assertEquals(listOf("started", "received FILES_ON"), a.handler.log)
    }

    @Test
    fun `the session opened by the lower one stays, a newer one of the same side replaces`() = runBlocking<Unit> {
        val a = link(higher, null, known(lower))
        val desk = peer(lower)
        desk.openSession(a.address().port)
        a.connectedTo(lower)
        val newer = desk.dial(a.address().port)
        newer.send(desk.hello(Purpose.SESSION, "a".repeat(32)))
        assertEquals("a".repeat(32), newer.readHello().session)
        eventually { a.handler.log.toList() == listOf("started", "ended", "started") }
        a.link.connected.until { it.size == 1 }
    }

    @Test
    fun `a session whose data connection hangs gives way to a new one at once`() = runBlocking<Unit> {
        val desk = peer(lower)
        val server = desk.listen()
        val a = link(higher, null, listOf(KnownPc(lower.id, "Desk", listOf(PcAddress("127.0.0.1", server.localPort)))), quick.copy(hello = 6_000))
        withContext(Dispatchers.IO) {
            val hanging = desk.accept(server)
            val hello = hanging.readHello()
            hanging.send(desk.hello(Purpose.SESSION, hello.session))
            server.accept()
        }
        val start = System.nanoTime()
        desk.openSession(a.address().port)
        a.connectedTo(lower)
        val passed = (System.nanoTime() - start) / 1_000_000
        assertTrue(passed < 3_000, "$passed ms")
    }

    @Test
    fun `a session of the higher one does not replace that of the lower`() = runBlocking<Unit> {
        val hub = DiscoveryHub()
        val a = link(lower, hub, known(higher))
        val b = link(higher, hub, known(lower))
        a.connectedTo(higher)
        b.connectedTo(lower)
        val second = peer(higher).dial(a.address().port)
        second.send(FakePeer(higher).hello(Purpose.SESSION))
        assertTrue(second.isRefused())
        assertEquals(0, a.handler.log.count { it == "ended" })
    }

    @Test
    fun `files open when both are on, once, and close with one of them`() = runBlocking<Unit> {
        val hub = DiscoveryHub()
        val a = link(lower, hub, known(higher))
        val b = link(higher, hub, known(lower))
        a.connectedTo(higher)
        a.link.setFiles(true)
        delay(300)
        assertEquals(0, a.handler.files.get() + b.handler.files.get())
        b.link.setFiles(true)
        eventually { a.handler.files.get() == 1 && b.handler.files.get() == 1 }
        val socketsBefore = a.sockets.opened.size
        assertEquals(0, b.sockets.opened.size)
        b.link.setFiles(false)
        eventually { a.handler.files.get() == 0 && b.handler.files.get() == 0 }
        b.link.setFiles(true)
        eventually { a.handler.files.get() == 1 && b.handler.files.get() == 1 }
        assertEquals(socketsBefore + 1, a.sockets.opened.size)
        a.sockets.opened.last().close()
        eventually { a.sockets.opened.size == socketsBefore + 2 && a.handler.files.get() == 1 && b.handler.files.get() == 1 }
        assertEquals(1, a.handler.log.count { it == "started" })
        assertTrue(a.link.connected.value.single().hasFilesOn)
    }

    @Test
    fun `messages of the files connection arrive`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher))
        a.link.setFiles(true)
        val desk = peer(higher)
        val control = desk.openSession(a.address().port)
        control.send(Message(MessageType.FILES_ON, byteArrayOf(1)))
        val files = desk.dial(a.address().port)
        files.send(desk.hello(Purpose.FILES))
        assertEquals(Purpose.FILES, files.readHello().purpose)
        files.send(Message(MessageType.READ_FAILED, byteArrayOf(1, 0, 0, 0, 1)))
        eventually { "files READ_FAILED" in a.handler.log }
        files.send(Message(MessageType.ALIVE))
        assertTrue(files.isRefused())
        a.connectedTo(higher)
        eventually { a.handler.files.get() == 0 }
    }

    @Test
    fun `a message is sent only over a session`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher))
        assertThrows<IOException> { runBlocking { a.link.send(higher.id, offer(OfferKind.SEND)) } }
        val control = peer(higher).openSession(a.address().port)
        a.connectedTo(higher)
        a.link.send(higher.id, offer(OfferKind.SEND))
        assertEquals("a", Offer.read(control.next(MessageType.OFFER).content).name)
    }

    @Test
    fun `a removed device is disconnected and stays away`() = runBlocking<Unit> {
        val hub = DiscoveryHub()
        val a = link(lower, hub, known(higher))
        val b = link(higher, hub, known(lower))
        a.connectedTo(higher)
        a.link.forget(higher.id)
        a.link.connected.until { it.isEmpty() }
        b.link.connected.until { it.isEmpty() }
        delay(900)
        assertTrue(a.link.connected.value.isEmpty())
        assertTrue(a.store.saved.isEmpty())
    }

    @Test
    fun `sixteen connections may wait for their hello, the next is closed`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher), quick.copy(hello = 1_500))
        val port = a.address().port
        val waiting = List(16) { raw(port) }
        delay(200)
        assertEquals(-1, endOf(raw(port)))
        val start = System.nanoTime()
        waiting.forEach { assertEquals(-1, endOf(it)) }
        assertTrue((System.nanoTime() - start) / 1_000_000 < 2_500)
        peer(higher).openSession(port)
    }

    @Test
    fun `it ends cleanly`() = runBlocking<Unit> {
        val hub = DiscoveryHub()
        val a = link(lower, hub, known(higher))
        val b = link(higher, hub, known(lower))
        listOf(a, b).forEach { it.link.setFiles(true) }
        eventually { a.handler.files.get() == 1 && b.handler.files.get() == 1 }
        val port = a.address().port
        raw(port)
        withTimeout(2_000) { a.stop() }
        assertTrue(a.sockets.opened.all { it.isClosed })
        assertThrows<IOException> { raw(port) }
        assertEquals("ended", a.handler.log.last())
        assertEquals(null, a.link.port.value)
        assertTrue(a.link.connected.value.isEmpty() && a.link.nearby.value.isEmpty())
    }

    @Test
    fun `it listens again after its socket was lost`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher))
        a.sockets.listeners.single().close()
        eventually { a.sockets.listeners.size == 2 }
        a.link.port.until { it == a.sockets.listeners.last().localPort }
        peer(higher).openSession(a.address().port)
        a.connectedTo(higher)
    }

    @Test
    fun `a store that cannot write does not end a session`() = runBlocking<Unit> {
        val a = link(lower, null, known(higher))
        a.store.isBroken = true
        peer(higher).openSession(a.address().port)
        a.connectedTo(higher)
    }

    @Test
    fun `it goes on for a while after it was needed`() = runBlocking<Unit> {
        val a = TestLink(lower).also { links += it }
        val needed = kotlinx.coroutines.flow.MutableStateFlow(true)
        val job = launch { a.link.runWhile(needed) }
        val port = a.link.port.until { it != null }
        needed.value = false
        delay(100)
        needed.value = true
        delay(300)
        assertEquals(port, a.link.port.value)
        needed.value = false
        a.link.port.until(1_000) { it == null }
        needed.value = true
        a.link.port.until { it != null }
        job.cancel()
    }

    @Test
    fun `discovery announces the phone and ignores what is wrong`() = runBlocking<Unit> {
        val hub = DiscoveryHub()
        val a = link(lower, hub)
        eventually { hub.sent.size >= 2 }
        assertEquals(Announcement(4, lower.id, "Phone", a.address().port, DeviceKind.PHONE), Announcement.read(hub.sent.first()))
        hub.say(ByteArray(600))
        hub.say("x".encodeToByteArray())
        hub.say(Announcement(4, higher.id, "Desk", 50_000, DeviceKind.PC).write())
        val nearby = a.link.nearby.until { it.isNotEmpty() }
        assertEquals(listOf(NearbyPc(higher.id, "Desk", DeviceKind.PC, PcAddress("127.0.0.1", 50_000))), nearby)
        assertFalse(nearby.any { it.id == lower.id })
    }

    private fun TestLink.startedCount() = handler.log.count { it == "started" }

    private fun endOf(socket: Socket) = try {
        socket.getInputStream().read()
    } catch (_: IOException) {
        -1
    }

    private fun raw(port: Int) = Socket().apply { connect(InetSocketAddress(LoopbackSockets.loopback, port), 2_000) }

    private fun offer(kind: OfferKind) = Message(MessageType.OFFER, Offer(OfferId.random(), kind, 1, "a", false).write())

    private fun known(identity: Identity) = listOf(KnownPc(identity.id, "Desk"))

    private fun peer(identity: Identity, version: Int = 4) = FakePeer(identity, version).also { peers += it }

    private fun answerUntilClosed(peer: FakePeer, server: ServerSocket) {
        while (!server.isClosed) {
            try {
                peer.accept(server)
            } catch (_: IOException) {
                continue
            }
        }
    }

    private suspend fun link(identity: Identity, hub: DiscoveryHub?, known: List<KnownPc> = emptyList(), times: LinkTimes = quick) =
        TestLink(identity, hub, known, times).also {
            links += it
            it.start()
        }
}

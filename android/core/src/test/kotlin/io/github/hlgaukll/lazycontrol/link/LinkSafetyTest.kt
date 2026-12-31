package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.clipboard.SharedClipboard
import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.look.ContentAccess
import io.github.hlgaukll.lazycontrol.look.PhoneContent
import io.github.hlgaukll.lazycontrol.manage.ManagedPcs
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import io.github.hlgaukll.lazycontrol.mirror.Mirror
import io.github.hlgaukll.lazycontrol.manage.RingPlayer
import io.github.hlgaukll.lazycontrol.steering.SteeredPcs
import io.github.hlgaukll.lazycontrol.files.Offer
import io.github.hlgaukll.lazycontrol.files.OfferId
import io.github.hlgaukll.lazycontrol.files.OfferKind
import java.io.IOException
import java.util.concurrent.atomic.AtomicInteger
import kotlin.concurrent.thread
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout
import org.junit.jupiter.api.assertThrows

@Timeout(60)
class LinkSafetyTest {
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
    fun `nothing is taken for sending before the data connection is there or after it was refused`() = runBlocking<Unit> {
        val desk = peer(higher)
        val server = desk.listen()
        val a = link(lower, listOf(KnownPc(higher.id, "Desk", listOf(PcAddress("127.0.0.1", server.localPort)))))
        val control = withContext(Dispatchers.IO) { desk.accept(server) }
        control.send(desk.hello(Purpose.SESSION, control.readHello().session))
        val data = withContext(Dispatchers.IO) { desk.accept(server) }
        assertEquals(Purpose.DATA, data.readHello().purpose)
        assertEquals(9, a.refusedSends(higher))
        data.close()
        assertTrue(control.isRefused())
        assertEquals(9, a.refusedSends(higher))
        assertTrue(a.handler.log.isEmpty())
    }

    @Test
    fun `nothing is taken for sending by a session that is replaced before it runs`() = runBlocking<Unit> {
        val desk = peer(lower)
        val server = desk.listen()
        val a = link(higher, listOf(KnownPc(lower.id, "Desk", listOf(PcAddress("127.0.0.1", server.localPort)))))
        val control = withContext(Dispatchers.IO) { desk.accept(server) }
        control.send(desk.hello(Purpose.SESSION, control.readHello().session))
        val data = withContext(Dispatchers.IO) { desk.accept(server) }
        data.readHello()
        val newer = desk.dial(a.address().port)
        newer.send(desk.hello(Purpose.SESSION))
        assertEquals(desk.session, newer.readHello().session)
        a.connectedTo(lower)
        assertTrue(control.isRefused())
        repeat(9) { a.link.send(lower.id, offer()) }
        repeat(9) { assertEquals("a", Offer.read(newer.next(MessageType.OFFER).content).name) }
        assertEquals(listOf("started"), a.handler.log.toList())
    }

    @Test
    fun `a session that never ran lets nobody wait`() = runBlocking<Unit> {
        val desk = peer(higher)
        val server = desk.listen()
        val accepted = async(Dispatchers.IO) { desk.accept(server) }
        val connection = withContext(Dispatchers.IO) { peer(lower).dial(server.localPort) }
        accepted.await()
        val clock = Clock { System.nanoTime() / 1_000_000 }
        val ringer = object : RingPlayer {
            override fun start(number: Long) = Unit

            override fun stop() = Unit
        }
        val surroundings = SessionSurroundings(
            MutableStateFlow(false), TestHandler(), clock, quick, ControlledDevice({ }, clock), SharedClipboard(clock) { _, _ -> },
            ManagedPhone(ringer, clock), ManagedPcs(clock), SteeredPcs(clock, ControlledDevice({ }, clock)),
            Mirror(clock, NoNotices, { _, _ -> }, emptyList()),
            PhoneContent(clock, hasPhotos = false, { ContentAccess() }, { }), LinkTrace { _, _ -> }
        ) { null }
        val session = Session(connection, Hello(4, "Desk", Purpose.SESSION, desk.session, DeviceKind.PC), isOwn = true, surroundings)
        val sessions = Sessions(lower.id)
        val waiting = async(Dispatchers.Default) { runCatching { repeat(9) { session.send(offer()) } } }
        delay(100)
        assertTrue(waiting.isActive)
        val end = runCatching { sessions.hold(session) { throw IOException("The data connection was refused.") } }.exceptionOrNull()
        assertEquals("The data connection was refused.", end?.message)
        assertTrue(withTimeout(2_000) { waiting.await() }.exceptionOrNull() is IOException)
        assertTrue(runCatching { withTimeout(2_000) { session.send(offer()) } }.exceptionOrNull() is IOException)
    }

    @Test
    fun `a paired device that cannot be stored is reported`() = runBlocking<Unit> {
        val a = link(lower)
        val b = link(higher)
        val events = mutableListOf<LinkEvent>()
        val listening = launch { a.link.events.collect { events += it } }
        a.store.isBroken = true
        b.link.isPairingOpen = true
        delay(50)
        val result = async { a.link.pair(b.address(), null) }
        listOf(a, b).forEach { link ->
            link.link.pairing.until { it?.digits != null }
            link.confirm()
        }
        assertEquals(PairingResult.FAILED, result.await())
        delay(50)
        assertEquals(listOf<LinkEvent>(LinkEvent.Failed("IOException")), events)
        listening.cancel()
    }

    @Test
    fun `changing addresses do not shorten the pause between dials`() = runBlocking<Unit> {
        val hub = DiscoveryHub()
        val dials = AtomicInteger()
        val desk = peer(higher)
        val ports = List(2) {
            val server = desk.listen()
            thread(isDaemon = true) {
                try {
                    while (true) {
                        server.accept().close()
                        dials.incrementAndGet()
                    }
                } catch (_: IOException) {
                    return@thread
                }
            }
            server.localPort
        }
        link(lower, known(higher), hub, quick.copy(shortestRetry = 500, retry = 1_500))
        val start = System.nanoTime()
        while ((System.nanoTime() - start) / 1_000_000 < 2_200) {
            ports.forEach {
                hub.say(Announcement(4, higher.id, "Desk", it, DeviceKind.PC).write())
                delay(20)
            }
        }
        assertTrue(dials.get() in 3..5, "${dials.get()}")
    }

    @Test
    fun `the pause between dials is a second`() = assertEquals(1_000, LinkTimes().shortestRetry)

    @Test
    fun `files and sockets stay away from the thread of the caller`() = runBlocking<Unit> {
        val caller = Thread.currentThread()
        val desk = peer(higher)
        val server = desk.listen()
        val address = PcAddress("127.0.0.1", server.localPort)
        val a = TestLink(lower, null, listOf(KnownPc(higher.id, "Desk", listOf(address)))).also { links += it }
        val job = launch { a.link.run() }
        val control = withContext(Dispatchers.IO) { desk.accept(server) }
        control.send(desk.hello(Purpose.SESSION, control.readHello().session))
        val data = withContext(Dispatchers.IO) { desk.accept(server) }
        data.send(desk.hello(Purpose.DATA, data.readHello().session))
        a.connectedTo(higher)
        a.link.allow(higher.id, getsFiles = true, sendsFiles = true)
        assertTrue(a.store.saved.single().getsFiles)
        a.link.forget(higher.id)
        assertTrue(a.store.saved.isEmpty())
        a.link.connected.until { it.isEmpty() }
        job.cancelAndJoin()
        assertTrue(a.sockets.listeners.single().isClosed && a.sockets.opened.all { it.isClosed })
        assertFalse(caller in a.store.threads)
        assertFalse(caller in a.sockets.threads)
    }

    @Test
    fun `a change of one permission leaves the other as it is stored`() = runBlocking<Unit> {
        val a = link(lower, listOf(KnownPc(higher.id, "Desk", getsFiles = true, sendsClipboard = true)))
        fun saved() = a.store.saved.single()
        a.link.allow(higher.id, getsFiles = false)
        a.link.allow(higher.id, sendsFiles = true)
        assertTrue(!saved().getsFiles && saved().sendsFiles)
        a.link.allowClipboard(higher.id, sendsClipboard = false)
        a.link.allowClipboard(higher.id, getsClipboard = true)
        assertTrue(saved().getsClipboard && !saved().sendsClipboard)
    }

    @Test
    fun `a connection from outside the networks is closed`() = runBlocking<Unit> {
        val a = link(lower, known(higher))
        a.sockets.isOffline = true
        val port = a.address().port
        assertThrows<IOException> { peer(higher).dial(port) }
        a.sockets.isOffline = false
        peer(higher).openSession(a.address().port)
        a.connectedTo(higher)
    }

    @Test
    fun `a device removed while its session waits gets none`() = runBlocking<Unit> {
        val a = link(higher, known(lower))
        val desk = peer(lower)
        desk.openSession(a.address().port)
        a.connectedTo(lower)
        val isFree = CompletableDeferred<Unit>()
        a.handler.beforeEnd = { isFree.await() }
        val newer = desk.dial(a.address().port)
        newer.send(desk.hello(Purpose.SESSION, "a".repeat(32)))
        a.link.connected.until { it.isEmpty() }
        a.link.forget(lower.id)
        isFree.complete(Unit)
        assertTrue(newer.isRefused())
        assertEquals(1, a.handler.log.count { it == "started" })
    }

    private suspend fun TestLink.refusedSends(to: Identity) = List(9) {
        runCatching { withTimeout(1_000) { link.send(to.id, offer()) } }.exceptionOrNull()
    }.count { it is IOException }

    private fun offer() = Message(MessageType.OFFER, Offer(OfferId.random(), OfferKind.SEND, 1, "a", false).write())

    private fun known(identity: Identity) = listOf(KnownPc(identity.id, "Desk"))

    private fun peer(identity: Identity) = FakePeer(identity).also { peers += it }

    private suspend fun link(identity: Identity, known: List<KnownPc> = emptyList(), hub: DiscoveryHub? = null, times: LinkTimes = quick) =
        TestLink(identity, hub, known, times).also {
            links += it
            it.start()
        }
}

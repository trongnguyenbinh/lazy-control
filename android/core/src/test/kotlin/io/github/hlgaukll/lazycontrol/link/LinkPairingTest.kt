package io.github.hlgaukll.lazycontrol.link

import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(60)
class LinkPairingTest {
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
    fun `two devices pair and connect`() = runBlocking<Unit> {
        val hub = DiscoveryHub()
        val a = link(higher, hub, "A")
        val b = link(lower, hub, "B")
        b.link.isPairingOpen = true
        val found = a.link.nearby.until { it.isNotEmpty() }.single()
        val result = async { a.link.pair(found.address, found.id) }
        val shownByA = a.link.pairing.until { it?.digits != null }!!
        val shownByB = b.link.pairing.until { it?.digits != null }!!
        assertEquals(shownByA.digits, shownByB.digits)
        assertEquals(listOf("B", "A"), listOf(shownByA.name, shownByB.name))
        a.confirm()
        a.link.pairing.until { it?.isConfirmed == true }
        delay(100)
        assertTrue(a.store.saved.isEmpty() && b.store.saved.isEmpty())
        b.confirm()
        assertEquals(PairingResult.PAIRED, result.await())
        a.connectedTo(lower)
        b.connectedTo(higher)
        assertNull(a.link.pairing.value)
        val stored = a.store.saved.single()
        assertEquals("B", stored.name)
        assertFalse(stored.getsFiles || stored.sendsFiles)
    }

    @Test
    fun `a stored device pairs again and keeps every permission`() = runBlocking<Unit> {
        val a = link(lower)
        val b = link(higher, known = listOf(allowed(lower)))
        pair(a, b)
        eventually { b.store.saved.single().name == "Phone" }
        assertEquals(allowed(lower).copy(name = "Phone"), b.store.saved.single().copy(addresses = emptyList()))
    }

    @Test
    fun `a device that was removed starts with every permission off`() = runBlocking<Unit> {
        val a = link(lower)
        val b = link(higher, known = listOf(allowed(lower)))
        b.link.forget(lower.id)
        pair(a, b)
        eventually { b.store.saved.isNotEmpty() }
        assertEquals(KnownPc(lower.id, "Phone", kind = DeviceKind.PHONE), b.store.saved.single().copy(addresses = emptyList()))
    }

    @Test
    fun `another identity gets no permission from a stored device with its name and address`() = runBlocking<Unit> {
        val a = link(lower)
        val stored = allowed(TestIdentities.highest).copy(name = "Phone", addresses = listOf(a.address()))
        val b = link(higher, known = listOf(stored))
        pair(b, a)
        eventually { b.store.saved.size == 2 }
        assertEquals(stored, b.store.saved.first())
        assertEquals(KnownPc(lower.id, "Phone", listOf(a.address()), kind = DeviceKind.PHONE), b.store.saved.last())
    }

    @Test
    fun `a cancelled pairing leaves a stored device as it was`() = runBlocking<Unit> {
        val a = link(lower)
        val b = link(higher, known = listOf(allowed(lower)))
        b.link.isPairingOpen = true
        val result = async { a.link.pair(b.address(), null) }
        b.link.pairing.until { it?.digits != null }
        b.link.cancelPairing()
        assertEquals(PairingResult.FAILED, result.await())
        b.link.pairing.until { it == null }
        assertEquals(listOf(allowed(lower)), b.store.saved)
    }

    @Test
    fun `it is refused while the page is closed`() = runBlocking<Unit> {
        val a = link(lower)
        val b = link(higher)
        assertEquals(PairingResult.FAILED, a.link.pair(b.address(), null))
        assertEquals(PairingResult.FAILED, a.link.pair(PcAddress("127.0.0.1", 1), null))
    }

    @Test
    fun `another device than the chosen one is not paired`() = runBlocking<Unit> {
        val a = link(lower)
        val b = link(higher)
        b.link.isPairingOpen = true
        assertEquals(PairingResult.FAILED, a.link.pair(b.address(), TestIdentities.highest.id))
        assertNull(b.link.pairing.value)
    }

    @Test
    fun `a user who cancels ends it for both`() = runBlocking<Unit> {
        val a = link(lower)
        val b = link(higher)
        b.link.isPairingOpen = true
        val result = async { a.link.pair(b.address(), null) }
        a.link.pairing.until { it?.digits != null }
        b.link.pairing.until { it?.digits != null }
        assertEquals(PairingResult.BUSY, a.link.pair(b.address(), null))
        a.link.cancelPairing()
        assertEquals(PairingResult.CANCELLED, result.await())
        b.link.pairing.until { it == null }
        assertTrue(a.store.saved.isEmpty() && b.store.saved.isEmpty())
    }

    @Test
    fun `a tap at any moment does no harm`() = runBlocking<Unit> {
        val a = link(lower)
        val b = link(higher)
        b.link.isPairingOpen = true
        repeat(5) {
            val result = async { a.link.pair(b.address(), null) }
            while (!result.isCompleted) {
                a.confirm()
                b.confirm()
                delay(1)
            }
            assertEquals(PairingResult.PAIRED, result.await())
            b.link.pairing.until { it == null }
        }
    }

    @Test
    fun `a tap before the digits are shown confirms nothing`() = runBlocking<Unit> {
        val a = link(lower)
        val desk = peer(higher)
        a.link.isPairingOpen = true
        val connection = desk.dial(a.address().port)
        connection.send(desk.hello(Purpose.PAIR))
        connection.readHello()
        a.link.confirmPairing("")
        val exchange = PairingExchange(higher.id, lower.id)
        connection.send(exchange.start())
        connection.send(exchange.receive(connection.next(MessageType.PAIR_HASH))!!)
        exchange.receive(connection.next(MessageType.PAIR_NUMBER))
        val shown = a.link.pairing.until { it?.digits != null }!!
        assertEquals(exchange.digits, shown.digits)
        assertFalse(shown.isConfirmed)
        a.link.confirmPairing("another")
        delay(100)
        assertFalse(a.link.pairing.value!!.isConfirmed)
    }

    @Test
    fun `when both choose each other the connection of the lower one stays`() = runBlocking<Unit> {
        repeat(5) {
            val hub = DiscoveryHub()
            val a = link(lower, hub)
            val b = link(higher, hub)
            listOf(a, b).forEach { it.link.isPairingOpen = true }
            val toB = a.link.nearby.until { it.isNotEmpty() }.single()
            val toA = b.link.nearby.until { it.isNotEmpty() }.single()
            val fromA = async { a.link.pair(toB.address, toB.id) }
            val fromB = async { b.link.pair(toA.address, toA.id) }
            confirm(a)
            confirm(b)
            assertEquals(PairingResult.PAIRED, fromA.await())
            assertTrue(fromB.await() in setOf(PairingResult.CROSSED, PairingResult.FAILED))
            a.connectedTo(higher)
            b.connectedTo(lower)
            a.stop()
            b.stop()
        }
    }

    @Test
    fun `five that break off after the hash close it`() = runBlocking<Unit> {
        val a = link(lower)
        val desk = peer(higher)
        a.link.isPairingOpen = true
        repeat(5) {
            val connection = desk.dial(a.address().port)
            connection.send(desk.hello(Purpose.PAIR))
            connection.readHello()
            connection.next(MessageType.PAIR_HASH)
            connection.send(Message(MessageType.PAIR_HASH, ByteArray(32)))
            connection.next(MessageType.PAIR_NUMBER)
            connection.send(Message(MessageType.PAIR_NUMBER, ByteArray(32)))
            assertTrue(connection.isRefused())
            a.link.pairing.until { it == null }
            delay(50)
        }
        val connection = desk.dial(a.address().port)
        connection.send(desk.hello(Purpose.PAIR))
        assertTrue(connection.isRefused())
    }

    @Test
    fun `five that break off before the hash do not close it`() = runBlocking<Unit> {
        val a = link(lower)
        val desk = peer(higher)
        a.link.isPairingOpen = true
        repeat(5) {
            val connection = desk.dial(a.address().port)
            connection.send(desk.hello(Purpose.PAIR))
            connection.readHello()
            a.link.pairing.until { it != null }
            connection.close()
            a.link.pairing.until { it == null }
            delay(50)
        }
        val b = link(TestIdentities.highest)
        val result = async { b.link.pair(a.address(), null) }
        confirm(a)
        confirm(b)
        assertEquals(PairingResult.PAIRED, result.await())
    }

    @Test
    fun `stopping while the digits are shown cancels pairing`() = runBlocking<Unit> {
        val a = link(lower)
        val b = link(higher)
        b.link.isPairingOpen = true
        val result = async { a.link.pair(b.address(), null) }
        b.link.pairing.until { it?.digits != null }
        confirm(a)
        a.link.pairing.until { it?.isConfirmed == true }
        a.stop()
        assertEquals(PairingResult.CANCELLED, result.await())
        assertNull(a.link.pairing.value)
        b.link.pairing.until { it == null }
        assertTrue(a.store.saved.isEmpty() && b.store.saved.isEmpty())
    }

    @Test
    fun `a device that cannot be stored is not paired`() = runBlocking<Unit> {
        val a = link(lower)
        val b = link(higher)
        a.store.isBroken = true
        b.link.isPairingOpen = true
        val result = async { a.link.pair(b.address(), null) }
        confirm(a)
        confirm(b)
        assertEquals(PairingResult.FAILED, result.await())
        assertTrue(a.link.known.value.isEmpty())
    }

    @Test
    fun `it ends after its time`() = runBlocking<Unit> {
        val times = quick.copy(pairing = 700)
        val a = link(lower, times = times)
        val b = link(higher, times = times)
        b.link.isPairingOpen = true
        val start = System.nanoTime()
        assertEquals(PairingResult.FAILED, a.link.pair(b.address(), null))
        assertTrue((System.nanoTime() - start) / 1_000_000 in 600..2_000)
        b.link.pairing.until { it == null }
    }

    private fun allowed(identity: Identity) = KnownPc(
        identity.id, "Old", getsFiles = true, sendsFiles = true, kind = DeviceKind.PHONE, controls = true, getsClipboard = true, sendsClipboard = true,
        managesPhone = true, mirror = MirrorRights(getsNotices = true, repliesToNotices = true, showsNotices = true, controlsPlayer = true)
    )

    private suspend fun pair(from: TestLink, to: TestLink) = coroutineScope {
        to.link.isPairingOpen = true
        val result = async { from.link.pair(to.address(), null) }
        confirm(from)
        confirm(to)
        assertEquals(PairingResult.PAIRED, result.await())
    }

    private suspend fun confirm(link: TestLink) {
        link.link.pairing.until { it?.digits != null }
        link.confirm()
    }

    private fun peer(identity: Identity) = FakePeer(identity).also { peers += it }

    private suspend fun link(
        identity: Identity, hub: DiscoveryHub? = null, name: String = "Phone", known: List<KnownPc> = emptyList(), times: LinkTimes = quick
    ) = TestLink(identity, hub, known, times, name).also {
        links += it
        it.start()
    }
}

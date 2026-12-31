package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.control.Screen
import io.github.hlgaukll.lazycontrol.look.ContentAccess
import io.github.hlgaukll.lazycontrol.look.PhoneContent
import io.github.hlgaukll.lazycontrol.look.PhotoAccess
import java.io.IOException
import java.net.ServerSocket
import java.net.SocketTimeoutException
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.atomic.AtomicInteger
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withContext
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout
import org.junit.jupiter.api.assertThrows

@Timeout(60)
class LinkContentTest {
    private val clock = Clock { System.nanoTime() / 1_000_000 }
    private val peers = mutableListOf<FakePeer>()
    private val signs = CopyOnWriteArrayList<List<String>>()
    private val allowed = ContentRights(seesPhotos = true)
    private var phone: TestLink? = null

    @Volatile
    private var access = ContentAccess(PhotoAccess.ALL, canShowNotice = true, isLocked = false, wasUnlocked = true)
    private val reads = AtomicInteger()
    private val device = ControlledDevice({ }, clock)
    private val content = PhoneContent(clock, hasPhotos = true, { access.also { reads.incrementAndGet() } }) { lookers -> signs += lookers.map { it.name } }

    @AfterEach
    fun stop() = runBlocking {
        peers.forEach { it.close() }
        phone?.stop() ?: Unit
    }

    private suspend fun phone(rights: ContentRights = allowed, addresses: List<PcAddress> = emptyList(), pc: Identity = TestIdentities.higher) =
        TestLink(TestIdentities.lower, known = listOf(KnownPc(pc.id, "Desk", addresses, content = rights)), clock = clock, controlled = device, content = content).also {
            phone = it
            it.start()
        }

    private fun desk(version: Int = 4, kind: DeviceKind = DeviceKind.PC) = FakePeer(TestIdentities.higher, version, kind).also { peers += it }

    private fun on(look: Int) = Message(MessageType.CONTENT_ON, byteArrayOf(look.toByte(), 0, 0, 0))

    private fun list(number: Int) = Message(MessageType.CONTENT_ASK, """{"request":$number,"area":"photos","count":1}""".encodeToByteArray())

    private suspend fun FakePeer.look(port: Int, look: Int): Connection = dial(port).also { it.send(hello(Purpose.CONTENT, look = look)) }

    private suspend fun Connection.state() = next(MessageType.CONTENT_STATE).content.decodeToString()

    private suspend fun Connection.failure() = next(MessageType.CONTENT_FAILED).content.toList()

    @Test
    fun `the times are those of the contract`() {
        val times = LinkTimes()
        assertEquals(listOf(5_000L, 10_000L, 5_000L), listOf(times.contentRetry, times.contentSteady, times.lookWait))
    }

    @Test
    fun `a PC is told what it may see, looks, asks and ends the look`() = runBlocking<Unit> {
        val port = phone().address().port
        val desk = desk()
        val control = desk.openSession(port)
        assertEquals("""{"photos":"ready","place":false,"can":[]}""", control.state())
        control.send(on(1))
        val content = desk.look(port, 1)
        assertEquals(1, content.readHello().look)
        assertEquals(listOf(listOf("Desk")), signs)
        content.send(list(1))
        assertEquals(listOf<Byte>(1, 0, 0, 0, 1), content.failure())
        control.send(on(0))
        assertTrue(content.isRefused())
        eventually { signs.last().isEmpty() }
        assertEquals(1, phone!!.link.connected.value.size)
    }

    @Test
    fun `a connection that overtakes the number of its look waits, and an older look is refused`() = runBlocking<Unit> {
        val port = phone().address().port
        val desk = desk()
        val control = desk.openSession(port)
        val early = desk.look(port, 2)
        delay(100)
        control.send(on(2))
        assertEquals(2, early.readHello().look)
        assertTrue(desk.look(port, 1).isRefused())
        assertTrue(desk.look(port, 3).isRefused())
        early.send(list(1))
        assertEquals(1, early.failure().first().toInt())
    }

    @Test
    fun `a newer connection of the same look replaces the old one, and a wrong message closes only that connection`() = runBlocking<Unit> {
        val port = phone().address().port
        val desk = desk()
        val control = desk.openSession(port)
        control.send(on(1))
        val first = desk.look(port, 1).also { it.readHello() }
        val second = desk.look(port, 1).also { it.readHello() }
        assertTrue(first.isRefused())
        second.send(Message(MessageType.CONTENT_CHANGED, byteArrayOf(1)))
        assertTrue(second.isRefused())
        val third = desk.look(port, 1).also { it.readHello() }
        third.send(list(1))
        assertEquals(1, third.failure().first().toInt())
        assertEquals(1, phone!!.handler.log.count { it == "started" })
    }

    @Test
    fun `a stop, a permission that is taken away and a lost access end the connection`() = runBlocking<Unit> {
        val phone = phone()
        val port = phone.address().port
        val desk = desk()
        val control = desk.openSession(port)
        val ends = listOf<suspend () -> Unit>(
            { content.stop(TestIdentities.higher.id) },
            { phone.link.allowContent(TestIdentities.higher.id) { ContentRights() } },
            {
                access = ContentAccess()
                content.refresh()
            }
        )
        control.state()
        ends.forEachIndexed { index, end ->
            control.send(on(index + 1))
            val look = desk.look(port, index + 1).also { it.readHello() }
            end()
            assertTrue(look.isRefused())
            assertFalse("ready" in control.state())
            assertTrue(desk.look(port, index + 1).isRefused())
            content.allowAgain(TestIdentities.higher.id)
            phone.link.allowContent(TestIdentities.higher.id) { allowed }
            if (index < 2) while ("ready" !in control.state()) continue
        }
    }

    @Test
    fun `a lock keeps the connection and answers with reason 4`() = runBlocking<Unit> {
        val port = phone().address().port
        val desk = desk()
        val control = desk.openSession(port)
        control.state()
        control.send(on(1))
        val look = desk.look(port, 1).also { it.readHello() }
        access = access.copy(isLocked = true)
        look.send(list(1))
        assertEquals(4, look.failure().last().toInt())
        assertTrue("locked" in control.state())
    }

    @Test
    fun `a number that is not higher ends the session`() = runBlocking<Unit> {
        val control = desk().openSession(phone().address().port)
        control.send(on(2))
        control.send(on(2))
        phone!!.link.connected.until { it.isEmpty() }
    }

    @Test
    fun `an older PC and another phone get no state, begin no look and get no connection`() = runBlocking<Unit> {
        for ((version, kind) in listOf(3 to DeviceKind.PC, 4 to DeviceKind.PHONE)) {
            val port = phone().address().port
            val desk = desk(version, kind)
            val control = desk.openSession(port)
            repeat(2) { control.send(on(1)) }
            assertTrue(desk.look(port, 1).isRefused())
            assertEquals(1, phone!!.link.connected.value.size)
            assertTrue(signs.isEmpty())
            assertFalse(MessageType.CONTENT_STATE in control.collect(300))
            phone!!.stop()
        }
    }

    @Test
    fun `a state from the PC is ignored`() = runBlocking<Unit> {
        val control = desk().openSession(phone().address().port)
        control.send(Message(MessageType.CONTENT_STATE, "{}".encodeToByteArray()))
        delay(200)
        assertEquals(1, phone!!.link.connected.value.size)
    }

    private fun ServerSocket.hears(time: Int): Boolean {
        soTimeout = time
        return try {
            accept().close()
            true
        } catch (_: SocketTimeoutException) {
            false
        }
    }

    private suspend fun answered(desk: FakePeer, server: ServerSocket): Pair<Connection, Hello> = withContext(Dispatchers.IO) {
        val connection = desk.accept(server)
        val hello = connection.readHello()
        connection.send(desk.hello(hello.purpose, hello.session, hello.look))
        connection to hello
    }

    @Test
    fun `the phone opens the connection when it opened the session, and gives up after three failures until the next look`() = runBlocking<Unit> {
        val desk = desk()
        val server = desk.listen()
        phone(addresses = listOf(PcAddress("127.0.0.1", server.localPort)))
        val (control, session) = answered(desk, server)
        assertEquals(Purpose.DATA, answered(desk, server).second.purpose)
        assertFalse(withContext(Dispatchers.IO) { server.hears(500) })
        control.send(on(1))
        server.soTimeout = 5_000
        val (look, hello) = answered(desk, server)
        assertEquals(listOf(Purpose.CONTENT, session.session, 1), listOf(hello.purpose, hello.session, hello.look))
        look.send(list(1))
        assertEquals(1, look.failure().first().toInt())
        look.close()
        repeat(2) { assertTrue(withContext(Dispatchers.IO) { server.hears(3_000) }) }
        assertFalse(withContext(Dispatchers.IO) { server.hears(1_500) })
        control.send(on(2))
        server.soTimeout = 5_000
        assertEquals(2, answered(desk, server).second.look)
        assertEquals(1, phone!!.link.connected.value.size)
    }

    @Test
    fun `no permission for looking is added while a PC controls the phone`() {
        val none = KnownPc(TestIdentities.higher.id, "Desk")
        for (rights in listOf(ContentRights(seesPhotos = true), ContentRights(whileLocked = true))) {
            assertTrue(none.copy(content = rights).hasMoreRightsThan(none))
        }
        val stopped = none.copy(content = ContentRights(isStopped = true))
        assertTrue(none.hasMoreRightsThan(stopped))
        assertFalse(stopped.hasMoreRightsThan(none))
    }

    @Test
    fun `a connection that is open and silent is not refused`() = runBlocking<Unit> {
        val desk = desk()
        val control = desk.openSession(phone().address().port)
        control.state()
        control.send(on(1))
        val look = desk.look(phone!!.address().port, 1).also { it.readHello() }
        assertFalse(look.isRefused(300))
    }

    @Test
    fun `a session that is lost during a look leaves nobody looking`() = runBlocking<Unit> {
        val desk = desk()
        val control = desk.openSession(phone().address().port)
        control.send(on(1))
        val look = desk.look(phone!!.address().port, 1).also { it.readHello() }
        control.close()
        assertTrue(look.isRefused())
        eventually { signs.last().isEmpty() }
        assertTrue(content.lookers.value.isEmpty())
    }

    @Test
    fun `the end of a look closes the connection that the phone opened`() = runBlocking<Unit> {
        val desk = desk()
        val server = desk.listen()
        phone(addresses = listOf(PcAddress("127.0.0.1", server.localPort)))
        val control = answered(desk, server).first
        answered(desk, server)
        control.send(on(1))
        val first = answered(desk, server).first
        control.send(on(2))
        assertTrue(first.isRefused())
        val (second, hello) = answered(desk, server)
        assertEquals(2, hello.look)
        control.send(on(0))
        assertTrue(second.isRefused())
        assertFalse(withContext(Dispatchers.IO) { server.hears(1_000) })
        assertTrue(content.lookers.value.isEmpty())
    }

    @Test
    fun `a stop that is only in memory is not lifted while a PC controls the phone`() = runBlocking<Unit> {
        val phone = phone()
        val pcId = TestIdentities.higher.id
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        phone.link.allowControl(pcId, true)
        val control = desk().openSession(phone.address().port)
        control.send(Message(MessageType.ENTER, """{"edge":0,"fraction":0.5}""".encodeToByteArray()))
        control.next(MessageType.ENTER_REPLY)
        content.stop(pcId)
        assertTrue(runCatching { phone.link.allowContent(pcId) { it.copy(isStopped = false) } }.exceptionOrNull() is IOException)
        assertTrue(runCatching { phone.link.allowContent(pcId) { allowed } }.exceptionOrNull() is IOException)
        control.send(Message(MessageType.LEAVE))
        device.view.until { it.controller == null }
        phone.link.allowContent(pcId) { it.copy(isStopped = false) }
        assertEquals(allowed, phone.link.known.value.single().content)
    }

    @Test
    fun `many looks at once are taken slowly and in order`() = runBlocking<Unit> {
        val desk = desk()
        val control = desk.openSession(phone().address().port)
        control.state()
        reads.set(0)
        for (look in 1..30) control.send(on(look))
        delay(300)
        assertTrue(reads.get() in 1..25, "${reads.get()} reads")
        delay(900)
        assertEquals(30, desk.look(phone!!.address().port, 30).readHello().look)
        assertEquals(1, phone!!.link.connected.value.size)
    }

    @Test
    fun `without a store the permission is not given`() = runBlocking<Unit> {
        val phone = phone(ContentRights())
        phone.store.isBroken = true
        assertThrows<IOException> { runBlocking { phone.link.allowContent(TestIdentities.higher.id) { allowed } } }
        assertEquals(ContentRights(), phone.link.known.value.single().content)
    }
}

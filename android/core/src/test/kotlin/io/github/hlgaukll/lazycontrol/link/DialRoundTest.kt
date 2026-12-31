package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import java.net.ServerSocket
import java.util.concurrent.atomic.AtomicLong
import kotlin.concurrent.thread
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withContext
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(60)
class DialRoundTest {
    private val lower = TestIdentities.lower
    private val higher = TestIdentities.higher
    private val desk = FakePeer(higher)
    private val hub = DiscoveryHub()
    private val times = quick.copy(hello = 9_000, connect = 100, retry = 60_000)
    private var phone: TestLink? = null

    @AfterEach
    fun stop() = runBlocking {
        phone?.stop()
        desk.close()
    }

    @Test
    fun `a connect has 3 seconds and the whole greeting 10`() {
        assertEquals(listOf<Long>(3_000, 10_000), listOf(LinkTimes().connect, LinkTimes().hello))
    }

    @Test
    fun `silent addresses do not hold up the one that answers`() = runBlocking<Unit> {
        val server = desk.listen()
        val phone = phone(listOf(1, 2, 3), server.localPort)
        assertEquals(Purpose.SESSION, greeted(server))
        assertEquals(listOf(1, 2, 3, server.localPort), phone.sockets.dialed.toList())
        assertEquals(listOf(100, 100, 100, 100), phone.sockets.limits.toList())
    }

    @Test
    fun `a single address gets the time of the whole greeting`() = runBlocking<Unit> {
        val phone = phone(listOf(1))
        eventually { phone.sockets.limits.size == 1 }
        assertEquals(listOf(9_000), phone.sockets.limits.toList())
    }

    @Test
    fun `an address announced during a round is tried at once`() = runBlocking<Unit> {
        val server = desk.listen()
        val phone = phone(listOf(1))
        eventually { phone.sockets.dialed.size == 1 }
        announce(server.localPort)
        assertEquals(Purpose.SESSION, greeted(server))
        assertEquals(listOf(1, server.localPort), phone.sockets.dialed.toList())
    }

    @Test
    fun `the address that was interrupted has its turn again, and a round is interrupted once`() = runBlocking<Unit> {
        val phone = phone(listOf(1), times.copy(connect = 600), listOf(KnownPc(higher.id, "Desk", listOf(PcAddress("127.0.0.1", 1)))))
        phone.sockets.silentPorts += listOf(2, 3)
        eventually { phone.sockets.dialed.size == 1 }
        announce(2)
        eventually { phone.sockets.dialed.size == 3 }
        announce(3)
        delay(300)
        assertEquals(listOf(1, 2, 1), phone.sockets.dialed.toList())
    }

    @Test
    fun `an address announced while a dead one hangs waits only for the pause between dials`() = runBlocking<Unit> {
        val server = desk.listen()
        val phone = phone(listOf(1), times.copy(connect = 5_000, shortestRetry = 500), desk(1))
        eventually { phone.sockets.dialed.size == 1 }
        announce(server.localPort)
        assertEquals(Purpose.SESSION, greeted(server))
        assertEquals(listOf(1, server.localPort), phone.sockets.dialed.toList())
        assertTrue(phone.pauseBefore(1) in 495..1_500, "${phone.pauseBefore(1)} ms")
    }

    @Test
    fun `an address announced while the others fail quickly holds up neither them nor the pause`() = runBlocking<Unit> {
        val phone = phone(listOf(1, 2, 3), times.copy(connect = 60, shortestRetry = 800), desk(1, 2, 3))
        phone.sockets.silentPorts += listOf(4, 5)
        eventually { phone.sockets.dialed.size == 1 }
        announce(4)
        eventually { phone.sockets.dialed.size == 4 }
        announce(5)
        eventually { phone.sockets.dialed.size == 5 }
        assertEquals(listOf(1, 2, 3, 4), phone.sockets.dialed.take(4))
        assertTrue(phone.pauseBefore(1) < 600 && phone.pauseBefore(2) < 600, "${phone.sockets.dialedAt}")
        assertTrue(phone.pauseBefore(3) >= 795, "${phone.pauseBefore(3)} ms")
        assertTrue(phone.pauseBefore(4) >= 795, "${phone.pauseBefore(4)} ms")
    }

    @Test
    fun `a stored address that is announced again jumps the queue once`() = runBlocking<Unit> {
        val phone = phone(listOf(1, 2, 3, 4), times.copy(connect = 2_000, shortestRetry = 300), desk(1, 2, 3, 4))
        eventually { phone.sockets.dialed.size == 1 }
        announce(4)
        eventually { phone.sockets.dialed.size == 2 }
        assertTrue(phone.pauseBefore(1) in 295..1_500, "${phone.pauseBefore(1)} ms")
        repeat(5) {
            announce(4)
            delay(100)
        }
        assertEquals(listOf(1, 4), phone.sockets.dialed.toList())
        eventually { phone.sockets.dialed.size == 5 }
        assertEquals(listOf(1, 4, 2, 3, 1), phone.sockets.dialed.toList())
    }

    @Test
    fun `a lone address is not interrupted by its own announcement`() = runBlocking<Unit> {
        val phone = phone(listOf(1))
        eventually { phone.sockets.dialed.size == 1 }
        announce(1)
        delay(700)
        assertEquals(listOf(1), phone.sockets.dialed.toList())
    }

    @Test
    fun `a lone address keeps the time of the whole greeting in its early turn`() = runBlocking<Unit> {
        val phone = phone(listOf(1), times.copy(hello = 500), desk(1))
        eventually { phone.sockets.dialed.size == 1 }
        announce(1)
        eventually { phone.sockets.dialed.size == 2 }
        assertEquals(listOf(500, 500), phone.sockets.limits.toList())
        assertTrue(phone.pauseBefore(1) >= 495, "${phone.pauseBefore(1)} ms")
    }

    @Test
    fun `an address announced during its own dial has its early turn after that dial`() = runBlocking<Unit> {
        val phone = phone(listOf(1, 2), times.copy(connect = 500), desk(1, 2))
        eventually { phone.sockets.dialed.size == 1 }
        announce(1)
        eventually { phone.sockets.dialed.size == 3 }
        assertEquals(listOf(1, 1, 2), phone.sockets.dialed.toList())
        assertTrue(phone.pauseBefore(1) >= 495, "${phone.pauseBefore(1)} ms")
    }

    @Test
    fun `an address announced before its turn in the queue is dialled once`() = runBlocking<Unit> {
        val phone = phone(listOf(1, 2), times.copy(connect = 300, shortestRetry = 600), desk(1, 2))
        eventually { phone.sockets.dialed.size == 1 }
        announce(2)
        delay(2_000)
        assertEquals(listOf(1, 2), phone.sockets.dialed.toList())
    }

    @Test
    fun `the pause between dials holds from one round to the next`() = runBlocking<Unit> {
        val server = desk.listen()
        closeAll(server)
        val phone = phone(listOf(1), times.copy(connect = 1_200, shortestRetry = 1_000), desk(1, server.localPort))
        eventually { phone.sockets.dialed.size == 2 }
        delay(200)
        announce(server.localPort)
        eventually { phone.sockets.dialed.size >= 3 }
        assertEquals(listOf(1, server.localPort, server.localPort), phone.sockets.dialed.take(3))
        assertTrue(phone.pauseBefore(2) >= 995, "${phone.pauseBefore(2)} ms")
    }

    @Test
    fun `an address known only from an announcement keeps the pause also after its interruption`() = runBlocking<Unit> {
        val server = desk.listen()
        closeAll(server)
        val phone = phone(listOf(1), times.copy(connect = 5_000, shortestRetry = 500), desk())
        announce(1)
        eventually { phone.sockets.dialed.size == 1 }
        announce(server.localPort)
        eventually { phone.sockets.dialed.size >= 3 }
        assertEquals(listOf(1, server.localPort, 1), phone.sockets.dialed.take(3))
        assertTrue(phone.pauseBefore(1) >= 495, "${phone.pauseBefore(1)} ms")
        assertTrue(phone.pauseBefore(2) >= 495, "${phone.pauseBefore(2)} ms")
    }

    private fun closeAll(server: ServerSocket) = thread(isDaemon = true) {
        try {
            while (true) server.accept().close()
        } catch (_: IOException) {
            return@thread
        }
    }

    @Test
    fun `a stored address that is announced ends the wait between rounds once`() = runBlocking<Unit> {
        val phone = phone(listOf(1, 2), times.copy(shortestRetry = 400), desk(1, 2))
        eventually { phone.sockets.dialed.size == 2 }
        delay(600)
        assertEquals(listOf(1, 2), phone.sockets.dialed.toList())
        announce(2)
        eventually(1_500) { phone.sockets.dialed.size == 4 }
        assertEquals(listOf(1, 2, 2, 1), phone.sockets.dialed.toList())
        repeat(8) {
            announce(2)
            delay(100)
        }
        assertEquals(listOf(1, 2, 2, 1), phone.sockets.dialed.toList())
    }

    private fun desk(vararg ports: Int) = listOf(KnownPc(higher.id, "Desk", ports.map { PcAddress("127.0.0.1", it) }))

    private fun TestLink.pauseBefore(dial: Int) = sockets.dialedAt[dial] - sockets.dialedAt[dial - 1]

    @Test
    fun `the end of a session is reported with its reason`() = runBlocking<Unit> {
        val server = desk.listen()
        val reasons = listOf<Pair<suspend (Connection) -> Unit, List<Class<out Exception>>>>(
            suspend { control: Connection -> control.close() } to listOf(java.io.EOFException::class.java, java.net.SocketException::class.java),
            suspend { _: Connection -> phone!!.stop() } to listOf(SessionStoppedException::class.java),
            suspend { _: Connection -> desk.openSession(phone!!.address().port); Unit } to listOf(SessionReplacedException::class.java),
            suspend { _: Connection -> phone!!.link.forget(higher.id) } to listOf(SessionStoppedException::class.java)
        )
        for ((end, reason) in reasons) {
            val phone = phone(emptyList(), known = listOf(KnownPc(higher.id, "Desk")))
            val control = desk.openSession(phone.address().port)
            phone.connectedTo(higher)
            end(control)
            eventually { phone.trace.any { it.first == LinkStep.SESSION } }
            val told = phone.trace.first { it.first == LinkStep.SESSION }.second.javaClass
            assertTrue(told in reason, told.name)
            phone.stop()
        }
        server.close()
    }

    @Test
    fun `silence is reported with its length, and one that began in the sleep of the phone by another name`() = runBlocking<Unit> {
        val short = phone(emptyList(), times.copy(silence = 300), listOf(KnownPc(higher.id, "Desk")))
        desk.openSession(short.address().port)
        eventually { short.trace.any { it.first == LinkStep.SESSION } }
        val silence = short.trace.single { it.first == LinkStep.SESSION }.second as SilenceException
        assertEquals(SilenceException::class.java, silence.javaClass)
        assertTrue(silence.milliseconds in 300..5_000, "${silence.milliseconds} ms")
        short.stop()

        val jump = AtomicLong()
        val slept = phone(emptyList(), times.copy(alive = 500), listOf(KnownPc(higher.id, "Desk"))) { jump.get() + System.nanoTime() / 1_000_000 }
        desk.openSession(slept.address().port)
        slept.connectedTo(higher)
        jump.set(60_000)
        eventually { slept.trace.any { it.first == LinkStep.SESSION } }
        val long = slept.trace.single { it.first == LinkStep.SESSION }.second as SilenceAfterSleepException
        assertTrue(long.milliseconds in 60_000..70_000, "${long.milliseconds} ms")
    }

    private suspend fun greeted(server: ServerSocket): Purpose = withContext(Dispatchers.IO) {
        server.soTimeout = 5_000
        desk.accept(server).readHello().purpose
    }

    private suspend fun announce(port: Int) {
        eventually { hub.sent.isNotEmpty() }
        hub.say(Announcement(4, higher.id, "Desk", port, DeviceKind.PC).write())
    }

    private suspend fun phone(silent: List<Int>, vararg answering: Int): TestLink =
        phone(silent, times, listOf(KnownPc(higher.id, "Desk", (silent + answering.toList()).map { PcAddress("127.0.0.1", it) })))

    private suspend fun phone(
        silent: List<Int>, times: LinkTimes = this.times, known: List<KnownPc>, clock: Clock = Clock { System.nanoTime() / 1_000_000 }
    ): TestLink = TestLink(lower, hub, known, times, clock = clock).also {
        phone = it
        it.sockets.silentPorts += silent
        it.start()
    }
}

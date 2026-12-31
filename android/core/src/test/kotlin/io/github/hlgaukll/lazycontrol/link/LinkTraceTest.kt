package io.github.hlgaukll.lazycontrol.link

import java.io.EOFException
import java.net.ConnectException
import java.net.InetAddress
import java.net.ServerSocket
import java.net.SocketException
import java.util.concurrent.CopyOnWriteArrayList
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout
import org.junit.jupiter.api.assertThrows

@Timeout(60)
class LinkTraceTest {
    @Test
    fun `a refused dial reports its step, and a fault of the report does not stop the link`() = runBlocking<Unit> {
        val closed = ServerSocket(0, 1, InetAddress.getLoopbackAddress()).use { it.localPort }
        val known = KnownPc(TestIdentities.higher.id, "Desk", listOf(PcAddress("127.0.0.1", closed)))
        val steps = CopyOnWriteArrayList<Pair<LinkStep, Class<out Exception>>>()
        val link = Link(
            TestIdentities.lower, { "Phone" }, MemoryStore(listOf(known)), LoopbackSockets(null), { System.nanoTime() / 1_000_000 }, TestHandler(), quick
        ) { step, error ->
            steps += step to error.javaClass
            error("The report has a fault.")
        }
        val job = launch(kotlinx.coroutines.Dispatchers.Default) { link.run() }
        eventually { steps.size >= 2 }
        job.cancelAndJoin()
        assertEquals(setOf(LinkStep.ROUND to NotConnectedException::class.java, LinkStep.DIAL to ConnectException::class.java), steps.toSet())
    }

    @Test
    fun `the other side closing a session is not reported, a broken session and an end during hello are`() {
        val steps = mutableListOf<Pair<LinkStep, Class<out Exception>>>()
        val trace = LinkTrace { step, error -> steps += step to error.javaClass }
        assertThrows<EOFException> { runBlocking { trace.during<Unit>(LinkStep.DATA) { throw EOFException() } } }
        assertThrows<SocketException> { runBlocking { trace.during<Unit>(LinkStep.DATA) { throw SocketException() } } }
        assertThrows<EOFException> { runBlocking { trace.during<Unit>(LinkStep.HELLO) { throw EOFException() } } }
        assertEquals(listOf(LinkStep.DATA to SocketException::class.java, LinkStep.HELLO to EOFException::class.java), steps)
    }
}

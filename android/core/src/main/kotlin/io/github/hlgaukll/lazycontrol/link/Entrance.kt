package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import java.net.ServerSocket
import java.net.Socket
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Semaphore

internal class Entrance(
    private val sockets: NetworkSockets,
    private val connector: Connector,
    private val known: KnownPcs,
    private val sessions: Sessions,
    private val desk: PairingDesk,
    private val surroundings: SessionSurroundings,
    private val events: LinkEvents
) {
    private val times = surroundings.times

    suspend fun run(listener: ServerSocket): Unit = coroutineScope {
        val places = Semaphore(MAX_WAITING)
        while (true) {
            val raw = connector.trace.during(LinkStep.ACCEPT) { blocking(listener) { listener.accept() } }
            if (isOnNetwork(raw) && places.tryAcquire()) launch { raw.use { serve(it, places) } } else raw.close()
        }
    }

    private fun isOnNetwork(raw: Socket) =
        sockets.networks().any { network -> network.inetAddresses.asSequence().any { it == raw.localAddress } }

    private suspend fun serve(raw: Socket, places: Semaphore) = ignoringLostConnection(events::failed) {
        val (connection, hello) = try {
            connector.accept(raw)
        } finally {
            places.release()
        }
        val greet = suspend { connector.greet(connection, hello.purpose, hello.session, hello.look) }
        when (hello.purpose) {
            Purpose.PAIR -> desk.accept(connection, hello)
            Purpose.SESSION -> serveSession(connection, hello, greet)
            Purpose.DATA -> connector.trace.during(LinkStep.DATA) { sessionOf(connection, hello)?.serveData(connection, greet) }
            Purpose.FILES -> connector.trace.during(LinkStep.FILES) { sessionOf(connection, hello)?.serveFiles(connection, greet) }
            Purpose.CONTENT -> connector.trace.during(LinkStep.CONTENT) { sessionOf(connection, hello)?.serveContent(connection, hello.look ?: 0, greet) }
        }
    }

    private suspend fun serveSession(connection: Connection, hello: Hello, greet: suspend () -> Unit) {
        if (known.find(connection.peerId) == null) return
        val session = Session(connection, hello, isOwn = false, surroundings)
        sessions.hold(session) {
            if (known.find(connection.peerId) == null) return@hold
            within(times.hello) { greet() }
            known.met(connection.peerId, hello)
            session.run(
                data = null,
                openFiles = { throw IOException("The other side opens this connection.") },
                openContent = { _, _ -> throw IOException("The other side opens this connection.") },
                changed = { sessions.show(session) }
            )
        }
    }

    private fun sessionOf(connection: Connection, hello: Hello) =
        sessions.find(connection.peerId)?.takeIf { !it.isOwn && it.token == hello.session }

    private companion object {
        const val MAX_WAITING = 16
    }
}

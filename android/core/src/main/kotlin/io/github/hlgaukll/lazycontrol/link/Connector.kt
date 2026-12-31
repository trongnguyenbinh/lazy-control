package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import java.net.InetSocketAddress
import java.net.Socket

internal class WrongCertificateException : IOException("The other side shows another certificate.")

internal class Connector(
    private val ownId: String,
    private val name: () -> String,
    private val sockets: NetworkSockets,
    private val secureSockets: SecureSockets,
    private val clock: Clock,
    private val times: LinkTimes,
    val trace: LinkTrace
) {
    suspend fun <T> dial(
        address: PcAddress, expectedId: String?, purpose: Purpose, session: String, connect: suspend (suspend () -> Unit) -> Unit = { it() },
        limit: Long = times.hello, look: Int? = null, use: suspend (Connection, Hello) -> T
    ): T = sockets.open(address.host).use { raw ->
        val (connection, hello) = within(times.hello) {
            trace.during(LinkStep.DIAL) { connect { blocking(raw) { raw.connect(InetSocketAddress(address.host, address.port), limit.toInt()) } } }
            val connection = trace.during(LinkStep.HANDSHAKE) { blocking(raw) { secure(raw, isClient = true) } }
            if (expectedId != null && connection.peerId != expectedId) throw WrongCertificateException()
            if (connection.peerId == ownId) refuse("This device has reached itself.")
            val hello = trace.during(LinkStep.HELLO) {
                greet(connection, purpose, session, look)
                connection.readHello()
            }
            if (hello.purpose != purpose || hello.session != session || hello.look != look) refuse("The answer belongs to another connection.")
            connection to hello
        }
        use(connection, hello)
    }

    suspend fun accept(raw: Socket): Pair<Connection, Hello> = within(times.hello) {
        val connection = trace.during(LinkStep.HANDSHAKE) { blocking(raw) { secure(raw, isClient = false) } }
        connection to trace.during(LinkStep.HELLO) { connection.readHello() }
    }

    suspend fun greet(connection: Connection, purpose: Purpose, session: String, look: Int? = null) {
        val hello = Hello(Hello.CURRENT_VERSION, name(), purpose, session, DeviceKind.PHONE, look)
        connection.send(Message(MessageType.HELLO, hello.write()))
    }

    private fun secure(raw: Socket, isClient: Boolean): Connection {
        raw.tcpNoDelay = true
        return Connection(raw, secureSockets.secure(raw, isClient), clock)
    }
}

package io.github.hlgaukll.lazycontrol.link

import java.io.BufferedInputStream
import java.io.Closeable
import java.io.InputStream
import java.net.Socket
import javax.net.ssl.SSLSocket
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

internal class Connection(private val raw: Socket, secure: SSLSocket, private val clock: Clock) : Closeable {
    private val input = BufferedInputStream(HeardInput(secure.inputStream))
    private val output = secure.outputStream
    private val sending = Mutex()

    val peerId: String = DeviceId.of(secure.session.peerCertificates.first())
    val remoteHost: String = raw.inetAddress.hostAddress.orEmpty()
    val openedAt: Long = clock.milliseconds()

    @Volatile
    var lastSent: Long = openedAt
        private set

    @Volatile
    var lastHeard: Long = openedAt
        private set

    suspend fun read(allowed: Set<MessageType>): Message = blocking(this) { Message.read(input, allowed) }

    suspend fun readHello(): Hello = Hello.read(read(setOf(MessageType.HELLO)).content)

    suspend fun send(message: Message, mayGo: () -> Boolean = { true }) {
        sending.withLock {
            if (!mayGo()) return
            blocking(this) {
                output.write(message.write())
                output.flush()
            }
            lastSent = clock.milliseconds()
        }
    }

    override fun close() = raw.close()

    private inner class HeardInput(private val source: InputStream) : InputStream() {
        override fun read(): Int = source.read().also { note(it) }

        override fun read(target: ByteArray, offset: Int, length: Int): Int = source.read(target, offset, length).also { note(it) }

        private fun note(result: Int) {
            if (result >= 0) lastHeard = clock.milliseconds()
        }
    }
}

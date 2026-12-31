package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import java.net.ConnectException
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.NetworkInterface
import java.net.ServerSocket
import java.net.Socket
import java.net.SocketAddress
import java.net.SocketException
import java.net.SocketTimeoutException
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.CopyOnWriteArraySet
import java.util.concurrent.CountDownLatch
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

class LoopbackSockets(private val hub: DiscoveryHub? = null) : NetworkSockets {
    val opened = CopyOnWriteArrayList<Socket>()
    val hosts = CopyOnWriteArrayList<String>()
    val dialed = CopyOnWriteArrayList<Int>()
    val dialedAt = CopyOnWriteArrayList<Long>()
    val limits = CopyOnWriteArrayList<Int>()
    val silentPorts = CopyOnWriteArraySet<Int>()
    val listeners = CopyOnWriteArrayList<ServerSocket>()
    val threads = CopyOnWriteArraySet<Thread>()
    var isOffline = false

    override fun networks(): List<NetworkInterface> =
        if (isOffline) emptyList() else listOf(NetworkInterface.getByInetAddress(loopback))

    override fun listen(port: Int): ServerSocket = object : ServerSocket(0, 50, loopback) {
        override fun close() {
            threads += Thread.currentThread()
            super.close()
        }
    }.also {
        threads += Thread.currentThread()
        listeners += it
    }

    override fun open(host: String): Socket = object : Socket() {
        private val closed = CountDownLatch(1)

        override fun connect(endpoint: SocketAddress, timeout: Int) {
            val target = endpoint as InetSocketAddress
            dialedAt += System.nanoTime() / 1_000_000
            dialed += target.port
            limits += timeout
            if (target.port in silentPorts) {
                if (closed.await(timeout.toLong(), TimeUnit.MILLISECONDS)) throw SocketException("Closed.")
                throw SocketTimeoutException("No answer.")
            }
            if (!target.address.isLoopbackAddress || target.port == 48610) throw ConnectException("Tests stay away from this address.")
            super.connect(endpoint, timeout)
        }

        override fun close() {
            closed.countDown()
            threads += Thread.currentThread()
            super.close()
        }
    }.also {
        hosts += host
        opened += it
    }

    override fun openDiscovery(): DiscoveryPort? = hub?.open()

    fun cut() = opened.forEach { it.close() }

    companion object {
        val loopback: InetAddress = InetAddress.getByName("127.0.0.1")
    }
}

class DiscoveryHub {
    private val ports = CopyOnWriteArrayList<Port>()
    val sent = CopyOnWriteArrayList<ByteArray>()

    fun open(): DiscoveryPort = Port().also { ports += it }

    fun say(datagram: ByteArray) = ports.forEach { it.queue += datagram }

    private inner class Port : DiscoveryPort {
        val queue = LinkedBlockingQueue<ByteArray>()

        override fun send(datagram: ByteArray) {
            sent += datagram
            say(datagram)
        }

        override fun receive(): Datagram {
            val bytes = queue.take()
            if (bytes.isEmpty()) throw IOException("closed")
            return Datagram(bytes, "127.0.0.1")
        }

        override fun close() {
            ports -= this
            queue += ByteArray(0)
        }
    }
}

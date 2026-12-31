package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import java.net.DatagramPacket
import java.net.InetAddress
import java.net.MulticastSocket
import java.net.NetworkInterface
import java.net.SocketAddress
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Test

class MulticastPortTest {
    private class SilentSocket : MulticastSocket(null as SocketAddress?) {
        var isRefusing = true
        var joins = 0
        var sent = 0
        val senders = ArrayDeque<InetAddress>()

        override fun joinGroup(group: SocketAddress, network: NetworkInterface) {
            joins++
            if (isRefusing) throw IOException("No network.")
        }

        override fun setNetworkInterface(network: NetworkInterface) = Unit

        override fun receive(packet: DatagramPacket) {
            packet.address = senders.removeFirstOrNull() ?: throw IOException("Closed.")
            packet.data[0] = senders.size.toByte()
            packet.length = 1
        }

        override fun send(packet: DatagramPacket) {
            sent++
        }
    }

    @Test
    fun `a network that could not be joined is tried again, a joined one is not`() {
        var networks = listOf(NetworkInterface.getByInetAddress(LoopbackSockets.loopback))
        val socket = SilentSocket()
        MulticastPort(socket, { networks }) { Origin.NETWORK }.use { port ->
            repeat(2) { port.send(ByteArray(1)) }
            assertEquals(2, socket.joins)
            socket.isRefusing = false
            repeat(3) { port.send(ByteArray(1)) }
            assertEquals(3, socket.joins)
            val same = networks
            networks = emptyList()
            port.send(ByteArray(1))
            networks = same
            port.send(ByteArray(1))
            assertEquals(4, socket.joins)
            assertEquals(6, socket.sent)
        }
    }

    @Test
    fun `a datagram tells whether it came over a direct network`() {
        val socket = SilentSocket()
        val origins = mapOf(address("10.0.0.5") to Origin.NETWORK, address("192.168.42.5") to Origin.TETHER)
        socket.senders += origins.keys
        MulticastPort(socket, { emptyList() }, origins::get).use { port ->
            assertEquals(listOf("10.0.0.5", false), port.receive().let { listOf(it.host, it.isDirect) })
            assertEquals(listOf("192.168.42.5", true), port.receive().let { listOf(it.host, it.isDirect) })
        }
    }

    @Test
    fun `datagrams from elsewhere are skipped`() {
        val socket = SilentSocket()
        val near = address("10.0.0.5")
        socket.senders += listOf(address("8.8.8.8"), address("100.64.0.1"), near, address("8.8.8.8"))
        MulticastPort(socket, { emptyList() }) { if (it == near) Origin.NETWORK else null }.use { port ->
            val heard = port.receive()
            assertEquals("10.0.0.5", heard.host)
            assertEquals(listOf<Byte>(1), heard.content.toList())
            assertThrows(IOException::class.java) { port.receive() }
        }
    }

    private fun address(text: String) = InetAddress.getByName(text)
}

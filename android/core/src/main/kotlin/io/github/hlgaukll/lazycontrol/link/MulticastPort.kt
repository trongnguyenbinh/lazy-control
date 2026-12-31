package io.github.hlgaukll.lazycontrol.link

import java.io.IOException
import java.net.DatagramPacket
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.MulticastSocket
import java.net.NetworkInterface

class MulticastPort(
    private val socket: MulticastSocket, private val networks: () -> List<NetworkInterface>, private val originOf: (InetAddress) -> Origin?
) : DiscoveryPort {
    private val group = InetSocketAddress(InetAddress.getByAddress(GROUP), PORT)
    private var joined = emptySet<NetworkInterface>()

    init {
        socket.timeToLive = 1
    }

    override fun send(datagram: ByteArray) {
        val current = networks().toSet()
        joined = joined.intersect(current)
        (current - joined).forEach {
            attempt {
                socket.joinGroup(group, it)
                joined += it
            }
        }
        current.forEach {
            attempt {
                socket.networkInterface = it
                socket.send(DatagramPacket(datagram, datagram.size, group))
            }
        }
    }

    override fun receive(): Datagram {
        while (true) {
            val packet = DatagramPacket(ByteArray(Announcement.MAX_SIZE + 1), Announcement.MAX_SIZE + 1)
            socket.receive(packet)
            val origin = originOf(packet.address) ?: continue
            return Datagram(packet.data.copyOf(packet.length), packet.address.hostAddress.orEmpty(), origin == Origin.TETHER)
        }
    }

    override fun close() = socket.close()

    private fun attempt(action: () -> Unit) {
        try {
            action()
        } catch (error: IOException) {
            if (socket.isClosed) throw error
        }
    }

    companion object {
        const val PORT = 48610
        private val GROUP = byteArrayOf(239.toByte(), 255.toByte(), 76, 67)
    }
}

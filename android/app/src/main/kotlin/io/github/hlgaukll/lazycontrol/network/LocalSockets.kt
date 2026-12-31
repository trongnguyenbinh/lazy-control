package io.github.hlgaukll.lazycontrol.network

import android.net.Network
import android.net.wifi.WifiManager
import io.github.hlgaukll.lazycontrol.link.Origin
import java.io.IOException
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.MulticastSocket
import java.net.NetworkInterface
import java.net.ServerSocket
import java.net.Socket

class LocalSockets(private val network: LocalNetwork, private val wifi: WifiManager) {
    @Volatile
    private var multicast: MulticastSocket? = null

    init {
        network.whenChanged { multicast?.close() }
    }

    fun networks(): List<NetworkInterface> {
        network.lookForTethers()
        if (!network.isUsable) multicast?.close()
        return network.interfaces()
    }

    fun originOf(source: InetAddress): Origin? = network.originOf(source)

    fun listen(port: Int): ServerSocket = LocalServerSocket(network).apply { listenOn(port) }

    fun open(host: String): Socket {
        network.lookForTethers()
        return when (val route = network.routeTo(InetAddress.getByName(host))) {
            is DialRoute.FromTether -> openAt(route.address)
            is DialRoute.Through -> route.network.socketFactory.createSocket()
            DialRoute.None -> throw IOException("No local network leads to this address.")
        }
    }

    fun openMulticast(port: Int): MulticastSocket? {
        network.lookForTethers()
        val current = network.current.value
        val hasTether = network.hasTether
        if (!network.isUsable) return null
        val socket = LockedMulticastSocket(wifi.createMulticastLock(LOCK))
        try {
            socket.listenOn(port)
            current?.let { bind(socket, it, hasTether) }
            multicast = socket
            if (network.current.value != current) throw IOException("The network has changed.")
            return socket
        } catch (error: IOException) {
            socket.close()
            throw error
        }
    }

    private fun bind(socket: MulticastSocket, current: Network, hasTether: Boolean) {
        try {
            current.bindSocket(socket)
        } catch (error: IOException) {
            if (!hasTether) throw error
        }
    }

    private fun openAt(address: InetAddress): Socket {
        val socket = Socket()
        try {
            socket.bind(InetSocketAddress(address, ANY_PORT))
            return socket
        } catch (error: IOException) {
            socket.close()
            throw error
        }
    }

    private companion object {
        const val LOCK = "LazyControl:discovery"
        const val ANY_PORT = 0
    }
}

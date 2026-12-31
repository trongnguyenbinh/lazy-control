package io.github.hlgaukll.lazycontrol.network

import java.io.IOException
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket

internal class LocalServerSocket(private val network: LocalNetwork) : ServerSocket() {
    fun listenOn(port: Int) {
        try {
            reuseAddress = true
            bind(InetSocketAddress(port))
        } catch (error: IOException) {
            close()
            throw error
        }
    }

    override fun accept(): Socket {
        while (true) {
            val socket = super.accept()
            if (network.holds(socket.localAddress)) return socket
            socket.close()
        }
    }
}

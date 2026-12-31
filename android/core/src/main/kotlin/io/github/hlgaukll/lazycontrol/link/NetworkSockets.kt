package io.github.hlgaukll.lazycontrol.link

import java.net.NetworkInterface
import java.net.ServerSocket
import java.net.Socket

interface NetworkSockets {
    fun networks(): List<NetworkInterface>

    fun listen(port: Int): ServerSocket

    fun open(host: String): Socket

    fun openDiscovery(): DiscoveryPort?
}

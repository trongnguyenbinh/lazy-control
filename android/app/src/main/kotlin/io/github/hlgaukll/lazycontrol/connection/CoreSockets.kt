package io.github.hlgaukll.lazycontrol.connection

import io.github.hlgaukll.lazycontrol.link.DiscoveryPort
import io.github.hlgaukll.lazycontrol.link.MulticastPort
import io.github.hlgaukll.lazycontrol.link.NetworkSockets
import io.github.hlgaukll.lazycontrol.network.LocalSockets

class CoreSockets(private val sockets: LocalSockets) : NetworkSockets {
    override fun networks() = sockets.networks()

    override fun listen(port: Int) = sockets.listen(port)

    override fun open(host: String) = sockets.open(host)

    override fun openDiscovery(): DiscoveryPort? =
        sockets.openMulticast(MulticastPort.PORT)?.let { MulticastPort(it, sockets::networks, sockets::originOf) }
}

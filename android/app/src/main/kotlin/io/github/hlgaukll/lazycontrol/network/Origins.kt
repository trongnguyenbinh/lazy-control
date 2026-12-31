package io.github.hlgaukll.lazycontrol.network

import io.github.hlgaukll.lazycontrol.link.Origin
import java.net.InetAddress

internal object Origins {
    fun of(source: InetAddress, chosen: List<InterfaceAddressFacts>?, others: List<InterfaceAddressFacts>, tethers: List<Tether>): Origin? = when {
        tethers.any { it.holds(source) } -> Origin.TETHER
        chosen == null -> null
        chosen.any { it.holds(source) } -> Origin.NETWORK
        others.any { it.address == source || it.holds(source) } -> null
        source.isPrivateIpv4 -> Origin.NETWORK
        else -> null
    }
}

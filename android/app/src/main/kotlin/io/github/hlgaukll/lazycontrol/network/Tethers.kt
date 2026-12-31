package io.github.hlgaukll.lazycontrol.network

import java.net.InetAddress

internal data class Tether(val name: String, val address: InetAddress, val prefix: Int) {
    val mayBeWifi: Boolean get() = name.startsWith(WIFI_NAME)

    fun holds(other: InetAddress): Boolean = InterfaceAddressFacts(address, prefix).holds(other)

    private companion object {
        const val WIFI_NAME = "wlan"
    }
}

internal object Tethers {
    private val NAMES = Regex("(usb|rndis|ncm|wlan|swlan|softap|ap)[0-9]+|ap_br_(wlan|swlan|softap|ap)[0-9]+")
    private val PREFIXES = 8..30

    fun among(all: List<InterfaceFacts>, taken: Set<String>): List<Tether> =
        all.filter { it.name !in taken && canTether(it) }.flatMap { found ->
            found.addresses.filter(::isPrivate).map { Tether(found.name, it.address, it.prefix) }
        }

    private fun canTether(found: InterfaceFacts) =
        NAMES.matches(found.name) && found.isUp && found.hasMulticast && !found.isLoopback && !found.isPointToPoint

    private fun isPrivate(found: InterfaceAddressFacts) = found.address.isPrivateIpv4 && found.prefix in PREFIXES
}

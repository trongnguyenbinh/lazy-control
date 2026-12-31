package io.github.hlgaukll.lazycontrol.network

import java.net.Inet4Address
import java.net.InetAddress
import java.net.NetworkInterface
import java.net.SocketException
import java.nio.ByteBuffer

internal val InetAddress.isPrivateIpv4: Boolean get() = this is Inet4Address && isSiteLocalAddress

internal data class InterfaceAddressFacts(val address: InetAddress, val prefix: Int) {
    fun holds(other: InetAddress): Boolean =
        address is Inet4Address && other is Inet4Address && other != address && prefix in PREFIXES &&
            (bitsOf(other) xor bitsOf(address)) ushr (Int.SIZE_BITS - prefix) == 0

    private fun bitsOf(address: InetAddress) = ByteBuffer.wrap(address.address).int

    private companion object {
        val PREFIXES = 1..32
    }
}

internal data class InterfaceFacts(
    val name: String,
    val isUp: Boolean,
    val isLoopback: Boolean,
    val isPointToPoint: Boolean,
    val hasMulticast: Boolean,
    val addresses: List<InterfaceAddressFacts>
) {
    companion object {
        fun all(): List<InterfaceFacts> = try {
            NetworkInterface.getNetworkInterfaces()?.toList().orEmpty().mapNotNull(::of)
        } catch (_: SocketException) {
            emptyList()
        }

        private fun of(network: NetworkInterface): InterfaceFacts? = try {
            InterfaceFacts(
                network.name, network.isUp, network.isLoopback, network.isPointToPoint, network.supportsMulticast(),
                network.interfaceAddresses.map { InterfaceAddressFacts(it.address, it.networkPrefixLength.toInt()) }
            )
        } catch (_: SocketException) {
            null
        }
    }
}

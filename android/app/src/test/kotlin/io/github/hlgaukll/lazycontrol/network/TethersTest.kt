package io.github.hlgaukll.lazycontrol.network

import java.net.InetAddress
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class TethersTest {
    private val address = InterfaceAddressFacts(ip("192.168.42.129"), 24)
    private val cable = InterfaceFacts("rndis0", isUp = true, isLoopback = false, isPointToPoint = false, hasMulticast = true, listOf(address))

    private fun ip(text: String) = InetAddress.getByName(text)

    private fun names(vararg all: InterfaceFacts, taken: Set<String> = emptySet()) = Tethers.among(all.toList(), taken).map { it.name }

    private fun with(ip: String, prefix: Int = 24) = cable.copy(addresses = listOf(InterfaceAddressFacts(ip(ip), prefix)))

    @Test
    fun `interfaces of USB tethering and of the own hotspot are taken`() {
        val known = listOf("rndis0", "usb0", "ncm0", "ap0", "swlan0", "softap0", "wlan1", "ap_br_wlan2", "ap_br_softap0")
        assertEquals(known, names(*known.map { cable.copy(name = it) }.toTypedArray()))
        assertEquals(listOf(Tether("rndis0", ip("192.168.42.129"), 24)), Tethers.among(listOf(cable), emptySet()))
    }

    @Test
    fun `mobile networks, VPNs and others are never taken, also with a private address`() {
        val others = listOf(
            "rmnet0", "rmnet_data0", "ccmni0", "wwan0", "seth_lte0", "pdp_ip0", "tun0", "tap0", "wg0", "ppp0", "ipsec0", "v4-rmnet_data0", "v4-wlan0",
            "p2p-wlan0-0", "p2p0", "bt-pan", "dummy0", "lo", "eth0", "usb", "xusb0", "usb0x", "RNDIS0"
        )
        assertEquals(emptyList<String>(), names(*others.map { cable.copy(name = it) }.toTypedArray()))
    }

    @Test
    fun `an interface that Android lists as a network of its own is not taken`() {
        assertEquals(listOf("rndis0"), names(cable, cable.copy(name = "wlan0"), taken = setOf("wlan0")))
        assertEquals(emptyList<String>(), names(cable, taken = setOf("rndis0")))
    }

    @Test
    fun `the state of the interface counts`() {
        assertEquals(emptyList<String>(), names(cable.copy(isUp = false)))
        assertEquals(emptyList<String>(), names(cable.copy(isLoopback = true)))
        assertEquals(emptyList<String>(), names(cable.copy(isPointToPoint = true)))
        assertEquals(emptyList<String>(), names(cable.copy(hasMulticast = false)))
        assertEquals(emptyList<String>(), names(cable.copy(addresses = emptyList())))
    }

    @Test
    fun `only a private IPv4 address counts`() {
        for (private in listOf("10.0.0.1", "10.255.1.1", "172.16.0.1", "172.31.9.1", "192.168.0.1")) assertEquals(listOf("rndis0"), names(with(private)), private)
        for (other in listOf("9.1.1.1", "11.0.0.1", "172.15.0.1", "172.32.0.1", "192.167.1.1", "192.169.1.1", "100.64.0.1", "169.254.3.4", "8.8.8.8", "127.0.0.1")) {
            assertEquals(emptyList<String>(), names(with(other)), other)
        }
        assertEquals(emptyList<String>(), names(with("fe80::1", 64)))
        assertEquals(emptyList<String>(), names(with("fd00::1", 64)))
    }

    @Test
    fun `an address without room for another device does not count`() {
        assertEquals(listOf("rndis0"), names(with("192.168.42.1", 30)))
        for (prefix in listOf(31, 32, 0, -1)) assertEquals(emptyList<String>(), names(with("192.168.42.1", prefix)), "$prefix")
    }

    @Test
    fun `the IPv4 address is found beside others`() {
        val both = cable.copy(addresses = listOf(InterfaceAddressFacts(ip("fe80::1"), 64), address))
        assertEquals(listOf(ip("192.168.42.129")), Tethers.among(listOf(both), emptySet()).map { it.address })
    }

    @Test
    fun `a tether holds the other addresses of its network`() {
        val small = Tether("ncm0", ip("192.168.42.129"), 25)
        for (inside in listOf("192.168.42.130", "192.168.42.254", "192.168.42.128")) assertTrue(small.holds(ip(inside)), inside)
        for (outside in listOf("192.168.42.129", "192.168.42.127", "192.168.43.130", "8.8.8.8", "fe80::1")) assertFalse(small.holds(ip(outside)), outside)
        val odd = Tether("ncm0", ip("172.16.5.1"), 20)
        assertTrue(odd.holds(ip("172.16.15.255")))
        assertFalse(odd.holds(ip("172.16.16.1")))
    }
}

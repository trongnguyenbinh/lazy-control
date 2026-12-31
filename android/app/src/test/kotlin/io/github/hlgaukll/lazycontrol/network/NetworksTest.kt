package io.github.hlgaukll.lazycontrol.network

import java.net.InetAddress
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class NetworksTest {
    private val wifi = facts("wlan0", "192.168.1.20")
    private val ethernet = facts("eth0", "192.168.5.20").copy(isEthernet = true)
    private val mobile = facts("usb0", "10.64.3.2")
    private val hotspot = facts("wlan1", "192.168.42.129").copy(isTether = true)

    private fun address(text: String) = InterfaceAddressFacts(InetAddress.getByName(text), 24)

    private fun facts(name: String, ip: String) = NetworkFacts(link = LinkFacts(name, listOf(address(ip))))

    @Test
    fun `Ethernet goes before Wi-Fi, otherwise the first one is chosen`() {
        assertEquals("b", Networks.chosen(linkedMapOf("a" to wifi, "b" to ethernet)))
        assertEquals("a", Networks.chosen(linkedMapOf("a" to wifi, "b" to wifi)))
        assertEquals(null, Networks.chosen(emptyMap<String, NetworkFacts>()))
    }

    @Test
    fun `a network without properties and a tether are not chosen`() {
        assertEquals("b", Networks.chosen(linkedMapOf("a" to NetworkFacts(isEthernet = true), "b" to wifi)))
        assertEquals("b", Networks.chosen(linkedMapOf("a" to hotspot, "b" to wifi)))
        assertEquals(null, Networks.chosen(mapOf("a" to hotspot.copy(isEthernet = true))))
    }

    @Test
    fun `an interface that Android lists as another network is never a tether`() {
        val interfaces = listOf("wlan0", "usb0", "wlan1", "rndis0").map {
            InterfaceFacts(it, isUp = true, isLoopback = false, isPointToPoint = false, hasMulticast = true, listOf(address("192.168.42.129")))
        }
        val taken = Networks.taken(listOf(wifi, mobile, hotspot, NetworkFacts()))
        assertEquals(setOf("wlan0", "usb0"), taken)
        assertEquals(listOf("wlan1", "rndis0"), Tethers.among(interfaces, taken).map { it.name })
    }

    @Test
    fun `the addresses of others leave out the chosen network and tethers`() {
        val all = mapOf("a" to wifi, "b" to mobile, "c" to hotspot, "d" to NetworkFacts())
        assertEquals(listOf(address("10.64.3.2")), Networks.addressesBeside("a", all))
        assertEquals(listOf(address("192.168.1.20"), address("10.64.3.2")), Networks.addressesBeside(null, all))
    }
}

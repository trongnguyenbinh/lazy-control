package io.github.hlgaukll.lazycontrol.network

import io.github.hlgaukll.lazycontrol.link.Origin
import java.net.InetAddress
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class OriginsTest {
    private val cable = Tether("rndis0", ip("192.168.42.129"), 24)
    private val mobile = facts("10.64.3.2", 29)
    private val vpn = facts("10.8.0.2", 24)

    private fun ip(text: String) = InetAddress.getByName(text)

    private fun facts(address: String, prefix: Int) = InterfaceAddressFacts(ip(address), prefix)

    private fun origin(source: String, own: String = "192.168.1.20", prefix: Int = 24, tethers: List<Tether> = listOf(cable)) =
        Origins.of(ip(source), listOf(facts("fe80::1", 64), facts(own, prefix)), listOf(mobile, vpn), tethers)

    @Test
    fun `a source in the Wi-Fi or in a tether is known`() {
        assertEquals(Origin.NETWORK, origin("192.168.1.7"))
        assertEquals(Origin.TETHER, origin("192.168.42.7"))
    }

    @Test
    fun `with Wi-Fi a private source outside its prefix counts`() {
        for (source in listOf("192.168.2.7", "10.0.0.1", "172.16.8.1")) assertEquals(Origin.NETWORK, origin(source), source)
        assertEquals(Origin.NETWORK, origin("192.168.1.7", prefix = 32))
        assertEquals(Origin.NETWORK, origin("192.168.42.7", tethers = emptyList()))
    }

    @Test
    fun `a source in the mobile network or a VPN never counts`() {
        for (source in listOf("10.64.3.1", "10.64.3.2", "10.8.0.1", "10.8.0.2")) assertEquals(null, origin(source), source)
    }

    @Test
    fun `the network of the Wi-Fi goes before that of a VPN`() {
        assertEquals(Origin.NETWORK, origin("10.8.0.9", own = "10.8.0.77"))
    }

    @Test
    fun `a public source counts only inside the prefix of the Wi-Fi`() {
        for (source in listOf("8.8.8.8", "100.64.0.1", "169.254.1.1", "172.32.0.1", "fe80::2", "fd00::1")) assertEquals(null, origin(source), source)
        assertEquals(Origin.NETWORK, origin("131.107.5.9", own = "131.107.5.1"))
        assertEquals(null, origin("131.107.6.9", own = "131.107.5.1"))
        assertEquals(null, origin("131.107.5.9", own = "131.107.5.1", prefix = 0))
    }

    @Test
    fun `without Wi-Fi and Ethernet only tethers count`() {
        fun alone(source: String) = Origins.of(ip(source), null, listOf(mobile, vpn), listOf(cable))
        assertEquals(Origin.TETHER, alone("192.168.42.7"))
        for (source in listOf("192.168.1.7", "10.0.0.1", "10.64.3.1", "8.8.8.8")) assertEquals(null, alone(source), source)
    }

    @Test
    fun `the tether wins when both networks hold the source`() {
        assertEquals(Origin.TETHER, origin("192.168.42.7", own = "192.168.42.20"))
    }
}

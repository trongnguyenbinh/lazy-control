package io.github.hlgaukll.lazycontrol.network

import java.net.InetAddress
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class DialRouteTest {
    private val cable = Tether("rndis0", ip("192.168.42.129"), 24)
    private val hotspot = Tether("ap0", ip("192.168.43.1"), 24)

    private fun ip(text: String) = InetAddress.getByName(text)

    private fun route(host: String, chosen: String? = null) = DialRoute.to(ip(host), listOf(cable, hotspot), chosen)

    @Test
    fun `an address in a tether is dialled from the own address there`() {
        assertEquals(DialRoute.FromTether(ip("192.168.42.129")), route("192.168.42.7"))
        assertEquals(DialRoute.FromTether(ip("192.168.43.1")), route("192.168.43.7", chosen = "wifi"))
    }

    @Test
    fun `every other address goes through the chosen network`() {
        for (host in listOf("192.168.1.7", "10.0.0.1", "8.8.8.8")) assertEquals(DialRoute.Through("wifi"), route(host, chosen = "wifi"), host)
    }

    @Test
    fun `without a chosen network there is no way, so the default network is never used`() {
        for (host in listOf("192.168.1.7", "10.0.0.1", "8.8.8.8", "192.168.42.129")) assertEquals(DialRoute.None, route(host), host)
        assertEquals(DialRoute.None, DialRoute.to(ip("192.168.42.7"), emptyList(), null))
    }
}

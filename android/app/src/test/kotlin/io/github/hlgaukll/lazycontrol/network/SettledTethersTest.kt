package io.github.hlgaukll.lazycontrol.network

import java.net.InetAddress
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class SettledTethersTest {
    private var now = 50_000L
    private val settled = SettledTethers { now }
    private val cable = Tether("rndis0", InetAddress.getByName("192.168.42.129"), 24)
    private val wifi = Tether("wlan0", InetAddress.getByName("192.168.1.20"), 24)

    private fun look(at: Long, vararg candidates: Tether): List<Tether> {
        now = 50_000 + at
        return settled.among(candidates.toList())
    }

    @Test
    fun `a cable counts at once, a wlan interface after 3 seconds`() {
        assertEquals(listOf(cable), look(0, cable, wifi))
        assertEquals(listOf(cable), look(2_999, cable, wifi))
        assertEquals(listOf(cable, wifi), look(3_000, cable, wifi))
    }

    @Test
    fun `a wlan interface that Android lists meanwhile starts anew`() {
        assertEquals(emptyList<Tether>(), look(0, wifi))
        assertEquals(emptyList<Tether>(), look(1_000))
        assertEquals(emptyList<Tether>(), look(3_500, wifi))
        assertEquals(listOf(wifi), look(6_500, wifi))
    }

    @Test
    fun `another address starts anew`() {
        look(0, wifi)
        val moved = wifi.copy(address = InetAddress.getByName("192.168.7.1"))
        assertEquals(emptyList<Tether>(), look(3_000, moved))
        assertEquals(listOf(moved), look(6_000, moved))
    }

    @Test
    fun `other hotspot interfaces count at once`() {
        val others = listOf("ap0", "swlan0", "softap0", "ap_br_wlan2").map { cable.copy(name = it) }
        assertEquals(others, look(0, *others.toTypedArray()))
    }
}

package io.github.hlgaukll.lazycontrol.link

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class NearbyListTest {
    private var now = 0L
    private val list = NearbyList("0".repeat(64)) { now }

    @Test
    fun `it lists others by name and not itself`() {
        hear(1, "b")
        hear(2, "a")
        hear(0, "own")
        assertEquals(listOf("a", "b"), list.all.value.map { it.name })
        assertEquals(PcAddress("10.0.0.1", 48610), list.find(id(1))?.address)
        hear(1, "c")
        assertEquals(listOf("a", "c"), list.all.value.map { it.name })
    }

    @Test
    fun `it holds 64 and still updates them`() {
        (1..65).forEach { hear(it, "pc") }
        assertEquals(64, list.all.value.size)
        hear(64, "new")
        assertEquals("new", list.find(id(64))?.name)
        assertEquals(null, list.find(id(65)))
    }

    @Test
    fun `one that is silent for 10 seconds is removed`() {
        hear(1, "a")
        now = 5_000
        hear(2, "b")
        now = 9_999
        list.expire(10_000)
        assertEquals(2, list.all.value.size)
        now = 10_000
        list.expire(10_000)
        assertEquals(listOf("b"), list.all.value.map { it.name })
    }

    @Test
    fun `an address appears when it is new, changed or back after the silence`() {
        val numbers = mutableListOf<Int>()
        fun say(host: String) {
            list.hear(Announcement(4, id(1), "a", 48610, DeviceKind.PC), host)
            numbers += list.appearances.value.getValue(id(1)).number
        }
        say("10.0.0.1")
        say("10.0.0.1")
        say("10.0.0.2")
        now = 10_000
        list.expire(10_000)
        assertEquals(null, list.appearances.value[id(1)])
        say("10.0.0.2")
        assertEquals(listOf(1, 1, 2, 3), numbers)
    }

    @Test
    fun `an address over a cable stays until it falls silent, then the one over Wi-Fi is back`() {
        fun say(host: String, isDirect: Boolean) = list.hear(Announcement(4, id(1), "a", 48610, DeviceKind.PC), host, isDirect)
        fun host() = list.find(id(1))?.address?.host
        say("10.0.0.1", false)
        say("192.168.42.5", true)
        now = 9_000
        say("10.0.0.1", false)
        assertEquals("192.168.42.5", host())
        now = 9_999
        list.expire(10_000)
        assertEquals("192.168.42.5", host())
        now = 10_000
        list.expire(10_000)
        assertEquals("10.0.0.1", host())
        now = 18_999
        list.expire(10_000)
        assertEquals("10.0.0.1", host())
        now = 19_000
        list.expire(10_000)
        assertEquals(null, host())
    }

    @Test
    fun `falling back to the address over Wi-Fi is a new appearance, hearing it beside the cable is not`() {
        fun say(host: String, isDirect: Boolean) = list.hear(Announcement(4, id(1), "a", 48610, DeviceKind.PC), host, isDirect)
        fun seen() = list.appearances.value.getValue(id(1)).let { it.number to it.address.host }
        say("192.168.42.5", true)
        now = 5_000
        say("10.0.0.1", false)
        say("10.0.0.2", false)
        assertEquals(1 to "192.168.42.5", seen())
        now = 10_000
        list.expire(10_000)
        assertEquals(2 to "10.0.0.2", seen())
        say("192.168.42.5", true)
        assertEquals(3 to "192.168.42.5", seen())
    }

    @Test
    fun `a silent address over Wi-Fi is not kept for the cable`() {
        fun say(host: String, isDirect: Boolean) = list.hear(Announcement(4, id(1), "a", 48610, DeviceKind.PC), host, isDirect)
        say("10.0.0.1", false)
        now = 9_000
        say("192.168.42.5", true)
        now = 10_000
        list.expire(10_000)
        assertEquals("192.168.42.5", list.find(id(1))?.address?.host)
        now = 19_000
        list.expire(10_000)
        assertEquals(null, list.find(id(1)))
    }

    private fun id(number: Int) = number.toString().padStart(64, '0')

    private fun hear(number: Int, name: String) = list.hear(Announcement(4, id(number), name, 48610, DeviceKind.PC), "10.0.0.$number")
}

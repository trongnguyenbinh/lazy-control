package io.github.hlgaukll.lazycontrol.link

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

class KnownPcTest {
    private val id = "a7937b64b8caa58f03721bb6bacf5c78cb235febe0e70b1b84cd99541461a08e"
    private val home = PcAddress("192.168.1.5", 48610)
    private val work = PcAddress("10.0.0.7", 50000)

    @Test
    fun `permissions are off at first`() {
        val pc = KnownPc(id, "Desk")
        assertFalse(pc.getsFiles)
        assertFalse(pc.sendsFiles)
        assertEquals(DeviceKind.PC, pc.kind)
    }

    @Test
    fun `the last address comes first, once, and four are kept`() {
        val pc = KnownPc(id, "Desk").reachedAt(home).reachedAt(work).reachedAt(home)
        assertEquals(listOf(home, work), pc.addresses)
        val many = (1..5).fold(KnownPc(id, "Desk")) { known, last -> known.reachedAt(PcAddress("10.0.0.$last", 48610)) }
        assertEquals(listOf("10.0.0.5", "10.0.0.4", "10.0.0.3", "10.0.0.2"), many.addresses.map { it.host })
    }

    @Test
    fun `a session updates name and kind and keeps the permissions`() {
        val pc = KnownPc(id, "Desk", listOf(home), getsFiles = true)
        val seen = pc.seenAs(Hello(4, "New\nname", Purpose.PAIR, "", DeviceKind.PHONE))
        assertEquals(KnownPc(id, "Newname", listOf(home), getsFiles = true, kind = DeviceKind.PHONE), seen)
    }

    @Test
    fun `wrong values cannot be stored`() {
        assertThrows<IllegalArgumentException> { KnownPc(id.uppercase(), "Desk") }
        assertThrows<IllegalArgumentException> { KnownPc("", "Desk") }
        assertThrows<IllegalArgumentException> { PcAddress("", 1) }
        assertThrows<IllegalArgumentException> { PcAddress("a", 0) }
        assertThrows<IllegalArgumentException> { PcAddress("a", 65536) }
    }
}

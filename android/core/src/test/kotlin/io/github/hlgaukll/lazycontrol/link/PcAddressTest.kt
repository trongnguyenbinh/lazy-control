package io.github.hlgaukll.lazycontrol.link

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Test

class PcAddressTest {
    @Test
    fun `a typed address is read`() {
        assertEquals(PcAddress("192.168.1.5", 48610), PcAddress.parse(" 192.168.1.5 "))
        assertEquals(PcAddress("192.168.1.5", 50000), PcAddress.parse("192.168.1.5:50000"))
        assertEquals(PcAddress("10.0.0.255", 1), PcAddress.parse("10.0.0.255:1"))
    }

    @Test
    fun `something else is refused`() {
        listOf(
            "", "a", "192.168.1", "192.168.1.256", "192.168.1.5.6", "192.168.1.05", "1.2.3.4:", "1.2.3.4:0", "1.2.3.4:65536", "1.2.3.4:+5",
            "1.2.3.4:5:6", "::1", "example.com", "-1.2.3.4", "1.2.3.4/24", "\u0661.2.3.4", "1.2.3.4:99999999999"
        ).forEach { assertNull(PcAddress.parse(it), it) }
    }
}

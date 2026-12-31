package io.github.hlgaukll.lazycontrol

import io.github.hlgaukll.lazycontrol.link.SilenceException
import java.io.IOException
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class LinkLogTest {
    @Test
    fun `only a silence adds a number`() {
        assertEquals("SESSION: io.github.hlgaukll.lazycontrol.link.SilenceException 15012 ms", LinkLog.lineOf("SESSION", SilenceException(15_012)))
        assertEquals("DIAL: java.io.IOException", LinkLog.lineOf("DIAL", IOException("192.0.2.1")))
    }

    @Test
    fun `the chain has classes and no messages`() {
        val error = IOException("192.0.2.1", IllegalStateException("secret name"))
        assertEquals("java.io.IOException < java.lang.IllegalStateException", LinkLog.chainOf(error))
    }

    @Test
    fun `a chain that turns back on itself ends`() {
        val first = IOException()
        first.initCause(IOException(first))
        assertEquals(8, LinkLog.chainOf(first).split(" < ").size)
    }
}

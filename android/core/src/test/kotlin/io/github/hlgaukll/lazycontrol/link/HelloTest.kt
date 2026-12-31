package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

class HelloTest {
    private val session = "00112233445566778899aabbccddeeff"

    @Test
    fun `the hello of a phone is written like the sample`() {
        val hello = Hello(4, "Phone", Purpose.SESSION, session, DeviceKind.PHONE)
        assertArrayEquals(content("hello of a phone"), hello.write())
        assertEquals(hello, Hello.read(content("hello of a phone")))
    }

    @Test
    fun `a missing, unknown or wrong kind is a computer`() {
        assertEquals(DeviceKind.PC, Hello.read(content("hello")).kind)
        assertEquals(DeviceKind.PC, Hello.read(content("hello with an unknown kind")).kind)
        assertEquals(DeviceKind.PC, read("""{"version":4,"name":"a","purpose":"pair","session":"","kind":1}""").kind)
        assertEquals(DeviceKind.PC, read("""{"version":4,"name":"a","purpose":"pair","session":"","kind":null}""").kind)
        assertEquals(DeviceKind.PC, read("""{"version":4,"name":"a","purpose":"pair","session":"","kind":["phone"]}""").kind)
    }

    @Test
    fun `the lower version counts`() {
        val old = Hello.read(content("hello"))
        assertEquals(1, old.commonVersion)
        assertFalse(old.hasFiles)
        assertTrue(Hello.read(content("hello for files")).hasFiles)
        assertFalse(Hello.read(content("hello for files")).hasManaging)
        assertEquals(4, Hello.read(content("hello with an unknown kind")).commonVersion)
        assertTrue(Hello.read(content("hello with an unknown kind")).hasManaging)
    }

    @Test
    fun `invalid content is refused`() {
        listOf(
            """{"version":0,"name":"a","purpose":"pair","session":""}""",
            """{"version":4,"purpose":"pair","session":""}""",
            """{"version":4,"name":"a","purpose":"other","session":""}""",
            """{"version":4,"name":"a","purpose":1,"session":"$session"}""",
            """{"version":4,"name":"a","purpose":"1","session":"$session"}""",
            """{"version":4,"name":"a","purpose":"PAIR","session":""}""",
            """{"version":4,"name":"a","purpose":"pair","session":"$session"}""",
            """{"version":4,"name":"a","purpose":"session","session":""}""",
            """{"version":4,"name":"a","purpose":"session","session":"${session.dropLast(1)}g"}""",
            """{"version":4,"name":"a","purpose":"session","session":"${session.uppercase()}"}""",
            """{"version":4,"name":"a","purpose":"session"}"""
        ).forEach { assertThrows<InvalidContentException>(it) { read(it) } }
    }

    @Test
    fun `the name is cleaned in both directions`() {
        assertEquals("ab", read("""{"version":4,"name":"a\n\u0085b","purpose":"pair","session":""}""").name)
        val long = "x".repeat(63) + "\uD83D\uDE00"
        assertEquals("x".repeat(63), read("""{"version":4,"name":"$long","purpose":"pair","session":""}""").name)
        val written = Hello(4, "\u0000" + "\u1EC7".repeat(70) + "\uD800", Purpose.PAIR, "", DeviceKind.PHONE).write()
        assertEquals("\u1EC7".repeat(64), Hello.read(written).name)
        assertEquals("a", Hello.read(Hello(4, "\uD800a", Purpose.PAIR, "", DeviceKind.PHONE).write()).name)
    }

    private fun read(text: String) = Hello.read(text.encodeToByteArray())

    private fun content(name: String) = ProtocolSamples.message(name).drop(5).toByteArray()
}

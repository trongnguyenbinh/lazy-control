package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import io.github.hlgaukll.lazycontrol.text
import java.io.ByteArrayInputStream
import java.io.EOFException
import java.io.InputStream
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DynamicTest
import org.junit.jupiter.api.DynamicTest.dynamicTest
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.TestFactory
import org.junit.jupiter.api.assertThrows

class MessageTest {
    private val anyType = MessageType.entries.toSet()

    @TestFactory
    fun `valid samples are read and written back to the same bytes`(): List<DynamicTest> {
        assertEquals(37, ProtocolSamples.messages.size)
        return ProtocolSamples.messages.map { sample ->
            dynamicTest(sample.text("name")) {
                val bytes = sample.text("message").hexToByteArray()
                val message = Message.read(ByteArrayInputStream(bytes), anyType)
                assertEquals(sample.text("type").toInt(), message.type.number)
                assertArrayEquals(sample.text("content").hexToByteArray(), message.content)
                assertArrayEquals(bytes, message.write())
            }
        }
    }

    @TestFactory
    fun `invalid samples are refused`(): List<DynamicTest> {
        assertEquals(56, ProtocolSamples.invalid.size)
        return ProtocolSamples.invalid.map { sample ->
            dynamicTest(sample.text("name")) {
                assertThrows<InvalidContentException> { read(sample.text("message")) }
            }
        }
    }

    @Test
    fun `a higher type is skipped`() {
        assertEquals(MessageType.ALIVE, read("03000000c80102030000000005").type)
        assertEquals(MessageType.ALIVE, read("00000000330000000005").type)
    }

    @Test
    fun `type 0 and a negative length are refused`() {
        assertThrows<InvalidContentException> { read("0000000000") }
        assertThrows<InvalidContentException> { read("ffffffff0e") }
        assertThrows<InvalidContentException> { read("ffffffffc8") }
    }

    @Test
    fun `a message on the wrong connection is refused before its content is read`() {
        val header = ByteArrayInputStream("0000a0000f".hexToByteArray())
        assertThrows<InvalidContentException> { Message.read(header, MessageType.on(Purpose.SESSION)) }
        assertThrows<InvalidContentException> { Message.read(ByteArrayInputStream("0000000005".hexToByteArray()), setOf(MessageType.HELLO)) }
    }

    @Test
    fun `a connection that ends inside a message is reported`() {
        assertThrows<EOFException> { read("") }
        assertThrows<EOFException> { read("0100") }
        assertThrows<EOFException> { read("0100000010") }
    }

    @Test
    fun `content that arrives in pieces is joined`() {
        val bytes = "0000000005".hexToByteArray() + ProtocolSamples.message("offer")
        val slow = object : InputStream() {
            private val source = ByteArrayInputStream(bytes)
            override fun read() = source.read()
            override fun read(target: ByteArray, offset: Int, length: Int) = source.read(target, offset, minOf(length, 1))
        }
        assertEquals(MessageType.ALIVE, Message.read(slow, anyType).type)
        assertEquals(MessageType.OFFER, Message.read(slow, anyType).type)
    }

    @Test
    fun `each connection has its types`() {
        assertEquals(setOf(2, 3, 4), numbersOn(Purpose.PAIR))
        assertEquals(setOf(5, 6, 7, 8, 9, 10, 11, 12, 13, 16, 17, 18, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 60, 61), numbersOn(Purpose.SESSION))
        assertEquals(setOf(14, 15, 39), numbersOn(Purpose.DATA))
        assertEquals(setOf(19, 20, 21, 22, 23), numbersOn(Purpose.FILES))
        assertEquals(setOf(62, 63, 64, 65, 66, 67, 68, 69, 70), numbersOn(Purpose.CONTENT))
    }

    @Test
    fun `a number between two known types is skipped like a higher one, but 0 is refused`() {
        for (type in listOf("28", "33", "3b", "47", "ff")) assertEquals(MessageType.ALIVE, read("01000000" + type + "00" + "0000000005").type)
        assertThrows<InvalidContentException> { read("0000000000" + "0000000005") }
    }

    @Test
    fun `content of a wrong size cannot be made`() {
        assertThrows<IllegalArgumentException> { Message(MessageType.ALIVE, ByteArray(1)) }
        assertThrows<IllegalArgumentException> { Message(MessageType.PAIR_HASH, ByteArray(31)) }
        assertThrows<IllegalArgumentException> { Message(MessageType.HELLO, ByteArray(1025)) }
    }

    @Test
    fun `what a computer may send to a phone is read`() {
        assertEquals(MessageType.LEAVE, read("0000000008").type)
        assertEquals(MessageType.PICTURE, read("010000000f00").type)
        assertEquals(MessageType.TEXT, read("000000000e").type)
        assertEquals(MessageType.TAKE_BACK, read("000000000b").type)
        assertTrue(Flag.read(read("010000000c01").content))
        assertThrows<InvalidContentException> { read("010000000702") }
        assertThrows<InvalidContentException> { json(6, """{"edge":4,"fraction":0.5}""") }
        assertThrows<InvalidContentException> { json(6, """{"edge":1}""") }
        assertThrows<InvalidContentException> { json(6, """{"edge":1,"fraction":1e999}""") }
        assertEquals(MessageType.ENTER, json(6, """{"fraction":0}""").type)
        assertEquals(MessageType.ENTER, json(6, """{"edge":3,"fraction":1e-1}""").type)
    }

    @Test
    fun `content that is not strict JSON is refused`() {
        listOf(
            "", "[]", "null", "7", "{", "{}}", """{"request":1,"action":"lock",}""", """{"request":"1","action":"lock"}""",
            """{"request":1.0,"action":"lock"}""", """{"request":+1,"action":"lock"}""", """{"request":01,"action":"lock"}""",
            """{"request":2147483648,"action":"lock"}""", """{"request":1,"action":lock}""", """{"request":1,"action":3}""",
            """{"request":1,"action":null}""", """{"Request":1,"action":"lock"}""", """{"request":1,"action":"\ud800"}""",
            """{"request":1,"action":"volume","value":"3"}""", "[".repeat(200)
        ).forEach { assertThrows<InvalidContentException>(it) { json(25, it) } }
        assertThrows<InvalidContentException> { raw(25, """{"request":1,"action":"""".encodeToByteArray() + "ff227d".hexToByteArray()) }
        assertThrows<InvalidContentException> { json(20, "[".repeat(262_144)) }
        assertEquals(1, ManageCommand.read(json(25, """{"later":{"a":[1]},"request":1,"action":"lock"}""").content).request)
    }

    @Test
    fun `an error does not repeat the content`() {
        val error = assertThrows<InvalidContentException> { json(17, """{"name":"secret.txt",""") }
        assertFalse(error.stackTraceToString().contains("secret"))
        assertNull(error.cause)
    }

    private fun numbersOn(purpose: Purpose) = MessageType.on(purpose).map { it.number }.toSet()

    private fun read(hex: String) = Message.read(ByteArrayInputStream(hex.hexToByteArray()), anyType)

    private fun json(type: Int, content: String) = raw(type, content.encodeToByteArray())

    private fun raw(type: Int, content: ByteArray): Message {
        val header = byteArrayOf(content.size.toByte(), (content.size shr 8).toByte(), (content.size shr 16).toByte(), 0, type.toByte())
        return Message.read(ByteArrayInputStream(header + content), anyType)
    }
}

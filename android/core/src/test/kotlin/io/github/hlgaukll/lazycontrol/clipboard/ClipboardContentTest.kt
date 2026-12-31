package io.github.hlgaukll.lazycontrol.clipboard

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.text
import kotlinx.serialization.json.JsonObject
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.DynamicTest
import org.junit.jupiter.api.DynamicTest.dynamicTest
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.TestFactory
import org.junit.jupiter.api.assertThrows

class ClipboardContentTest {
    private fun messageOf(sample: JsonObject) =
        Message(MessageType.of(sample.text("type").toInt())!!, sample.text("content").hexToByteArray())

    private fun png(width: Long, height: Long): ByteArray {
        val size = listOf(width, height).joinToString("") { it.toString(16).padStart(8, '0') }
        return ("89504e470d0a1a0a0000000d49484452$size").hexToByteArray()
    }

    @TestFactory
    fun `accepted samples are read and written back`(): List<DynamicTest> {
        assertEquals(2, ProtocolSamples.acceptedContent.size)
        return ProtocolSamples.acceptedContent.map { sample ->
            dynamicTest(sample.text("name")) {
                val message = messageOf(sample)
                val again = ClipboardContent.read(message).toMessage()
                assertEquals(message.type, again.type)
                assertArrayEquals(message.content, again.content)
            }
        }
    }

    @TestFactory
    fun `refused samples are refused`(): List<DynamicTest> {
        assertEquals(7, ProtocolSamples.refusedContent.size)
        return ProtocolSamples.refusedContent.map { sample ->
            dynamicTest(sample.text("name")) { assertThrows<InvalidContentException> { ClipboardContent.read(messageOf(sample)) } }
        }
    }

    @Test
    fun `a text is measured in bytes`() {
        assertEquals(ContentFault.EMPTY, ClipboardContent.Text("").fault)
        assertNull(ClipboardContent.Text("a".repeat(1_048_576)).fault)
        assertEquals(ContentFault.TOO_LARGE, ClipboardContent.Text("a".repeat(1_048_577)).fault)
        assertEquals(ContentFault.TOO_LARGE, ClipboardContent.Text("\u1EA1".repeat(349_526)).fault)
        assertNull(ClipboardContent.Text("\u1EA1".repeat(349_525)).fault)
    }

    @Test
    fun `a picture is measured by its header and its bytes`() {
        assertNull(ClipboardContent.Picture(png(8_000, 8_000)).fault)
        assertNull(ClipboardContent.Picture(png(64_000_000, 1)).fault)
        assertEquals(ContentFault.TOO_LARGE, ClipboardContent.Picture(png(64_000_001, 1)).fault)
        assertEquals(ContentFault.TOO_LARGE, ClipboardContent.Picture(png(4_294_967_295, 4_294_967_295)).fault)
        assertEquals(ContentFault.TOO_LARGE, ClipboardContent.Picture(png(2_147_483_648, 2)).fault)
        assertEquals(ContentFault.NOT_A_PICTURE, ClipboardContent.Picture(png(5, 0)).fault)
        assertNull(ClipboardContent.Picture(png(1, 1).copyOf(10_485_760)).fault)
        assertEquals(ContentFault.TOO_LARGE, ClipboardContent.Picture(png(1, 1).copyOf(10_485_761)).fault)
    }

    @Test
    fun `content is in no text of the types and in no error`() {
        assertFalse("secret" in ClipboardContent.Text("secret").toString())
        assertFalse("secret" in ClipboardContent.Text("secret").toMessage().toString())
        val message = Message(MessageType.TEXT, "secret".encodeToByteArray() + 0xff.toByte())
        val error = assertThrows<InvalidContentException> { ClipboardContent.read(message) }
        assertFalse("secret" in error.stackTraceToString())
    }
}

package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.files.Piece
import io.github.hlgaukll.lazycontrol.files.ReadFailure
import io.github.hlgaukll.lazycontrol.files.ReadRequest
import java.io.ByteArrayInputStream
import java.io.EOFException
import java.nio.ByteBuffer
import java.nio.ByteOrder
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.DynamicTest.dynamicTest
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.TestFactory
import org.junit.jupiter.api.assertThrows

class MessageLimitTest {
    private val id = "00112233445566778899aabbccddeeff"
    private val state = """"canSleep":true,"locked":false,"ringing":false"""

    @TestFactory
    fun `content of the largest size is read and one byte more is refused`() = listOf(
        Triple(1, 1024, """{"version":4,"name":"a","purpose":"pair","session":""}"""),
        Triple(6, 256, """{"fraction":0}"""),
        Triple(17, 4096, """{"id":"$id","kind":"send","count":1,"name":"a","again":false}"""),
        Triple(18, 128, """{"id":"$id","state":"done"}"""),
        Triple(19, 256, """{"request":1,"id":"$id","from":0}"""),
        Triple(20, 262_144, """{"request":1,"items":[],"more":false}"""),
        Triple(24, 1024, """{"allowed":false}"""),
        Triple(25, 256, """{"request":1,"action":"lock"}"""),
        Triple(26, 128, """{"request":1,"result":"accepted"}"""),
        Triple(27, 128, """{"state":"off","typing":false}"""),
        Triple(31, 10_240, """{"id":1,"app":"a","appId":"a","time":0,"quiet":true,"reply":false}"""),
        Triple(33, 8192, """{"request":1,"id":1,"action":"dismiss"}"""),
        Triple(36, 4096, """{"state":"none"}"""),
        Triple(37, 128, """{"action":"play"}"""),
        Triple(14, 1_048_576, "a")
    ).map { (type, size, content) ->
        dynamicTest("type $type, $size bytes") {
            assertEquals(size, read(type, content.padEnd(size).encodeToByteArray()).content.size)
            assertThrows<InvalidContentException> { header(type, size + 1) }
        }
    }

    @TestFactory
    fun `binary content of the largest size is read and one byte more is refused`() =
        listOf(15 to 10_485_760, 22 to 1_048_580).map { (type, size) ->
            dynamicTest("type $type, $size bytes") {
                assertEquals(size, read(type, ByteArray(size)).content.size)
                assertThrows<InvalidContentException> { header(type, size + 1) }
            }
        }

    @Test
    fun `text to type has at most 15000 bytes`() {
        assertEquals(15_000, read(28, "\u1EA1".repeat(5_000).encodeToByteArray()).content.size)
        assertThrows<InvalidContentException> { header(28, 15_001) }
        assertThrows<InvalidContentException> { header(28, 0) }
    }

    @Test
    fun `a later type is skipped up to 65536 bytes`() {
        assertEquals(MessageType.ALIVE, Message.read(ByteArrayInputStream(bytes(51, ByteArray(65_536)) + bytes(5, ByteArray(0))), all).type)
        assertThrows<InvalidContentException> { header(51, 65_537) }
        assertThrows<InvalidContentException> { header(255, 65_537) }
        assertThrows<EOFException> { header(255, 65_536) }
    }

    @Test
    fun `reports have the size of their number`() {
        listOf(1 to 8, 2 to 7, 3 to 2).forEach { (number, size) ->
            read(9, byteArrayOf(number.toByte()) + ByteArray(size))
            assertThrows<InvalidContentException> { read(9, byteArrayOf(number.toByte()) + ByteArray(size - 1)) }
            if (size < 8) assertThrows<InvalidContentException> { read(9, byteArrayOf(number.toByte()) + ByteArray(size + 1)) }
        }
    }

    @Test
    fun `text has to be UTF-8`() {
        read(14, "Ch\u00E0o \uD83D\uDE00".encodeToByteArray())
        listOf("ff", "61c3", "eda080", "c080").forEach { assertThrows<InvalidContentException>(it) { read(14, it.hexToByteArray()) } }
    }

    @Test
    fun `eight addresses for waking are accepted`() {
        val addresses = List(8) { "\"0a1b2c3d4e5$it\"" }.joinToString(",")
        read(24, """{"allowed":true,$state,"wake":[$addresses]}""".encodeToByteArray())
    }

    @TestFactory
    fun `a state needs each of its flags`() = listOf("canSleep", "locked", "ringing").flatMap { name ->
        val flags = listOf("canSleep", "locked", "ringing").associateWith { "true" }
        listOf(flags - name, flags + (name to "1"), flags + (name to "\"true\""), flags + (name to "null")).map { changed ->
            dynamicTest("$name ${changed[name]}") {
                val text = changed.entries.joinToString(",") { "\"${it.key}\":${it.value}" }
                assertThrows<InvalidContentException> { read(24, """{"allowed":true,$text,"wake":[]}""".encodeToByteArray()) }
            }
        }
    }

    @Test
    fun `short content read directly is refused`() {
        listOf(0, 1, 3, 4).forEach { size ->
            assertThrows<InvalidContentException> { Piece.read(ByteArray(size)) }
            assertThrows<InvalidContentException> { ReadFailure.read(ByteArray(size)) }
        }
        assertThrows<InvalidContentException> { ReadFailure.read(byteArrayOf(0, 0, 0, 0, 1, 0)) }
        assertThrows<InvalidContentException> { ReadRequest.read(ByteArray(35)) }
        assertThrows<InvalidContentException> { Flag.read(ByteArray(0)) }
        assertThrows<InvalidContentException> { Flag.read(byteArrayOf(1, 1)) }
    }

    private val all = MessageType.entries.toSet()

    private fun read(type: Int, content: ByteArray) = Message.read(ByteArrayInputStream(bytes(type, content)), all)

    private fun header(type: Int, size: Int) = Message.read(ByteArrayInputStream(bytes(type, ByteArray(0), size)), all)

    private fun bytes(type: Int, content: ByteArray, size: Int = content.size) =
        ByteBuffer.allocate(5 + content.size).order(ByteOrder.LITTLE_ENDIAN).putInt(size).put(type.toByte()).put(content).array()
}

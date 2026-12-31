package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class ClipContentTest {
    private fun reasonOf(content: ClipboardContent) = (ClipReading.of(content) as? ClipReading.Refused)?.reason

    @Test
    fun `private content and content of a PC are refused`() {
        assertNull(ClipMarks.refusalOf { false })
        assertEquals(NotSent.PRIVATE, ClipMarks.refusalOf { it == "android.content.extra.IS_SENSITIVE" })
        assertEquals(NotSent.FROM_PC, ClipMarks.refusalOf { it == "io.github.hlgaukll.lazycontrol.FROM_PC" })
        assertEquals(NotSent.FROM_PC, ClipMarks.refusalOf { true })
        assertNull(ClipMarks.refusalOf { it == "android.content.extra.IS_REMOTE_DEVICE" })
    }

    @Test
    fun `a fault of the content becomes a reason`() {
        assertNull(reasonOf(ClipboardContent.Text("a")))
        assertEquals(NotSent.NOTHING, reasonOf(ClipboardContent.Text("")))
        assertEquals(NotSent.TEXT_TOO_LARGE, reasonOf(ClipboardContent.Text("a".repeat(1_048_577))))
        assertEquals(NotSent.PICTURE_TOO_LARGE, reasonOf(ClipboardContent.Picture(ByteArray(10_485_761))))
        assertEquals(NotSent.NOT_READ, reasonOf(ClipboardContent.Picture(ByteArray(30))))
    }

    @Test
    fun `bytes are taken up to the limit`() {
        val bytes = ByteArray(100_000) { it.toByte() }
        assertArrayEquals(bytes, LimitedBytes.of(bytes.inputStream(), 100_000))
        assertNull(LimitedBytes.of(bytes.inputStream(), 99_999))
        val target = LimitedBytes(2)
        target.write(7)
        target.write(8)
        assertArrayEquals(byteArrayOf(7, 8), target.bytes())
        target.write(9)
        assertTrue(target.isFull)
        assertNull(target.bytes())
    }

    @Test
    fun `a received text of more than 200000 units is not set`() {
        assertNull(ClipNote.of(ClipboardContent.Text("a".repeat(200_000))))
        assertEquals(ClipNote.TOO_LONG, ClipNote.of(ClipboardContent.Text("a".repeat(200_001))))
        assertNull(ClipNote.of(ClipboardContent.Picture(ByteArray(300_000))))
    }

    @Test
    fun `one picture is held for an hour and while its PC may send`() {
        var now = 0L
        val shelf = PictureShelf { now }
        val first = shelf.put("a", byteArrayOf(1))
        val second = shelf.put("a", byteArrayOf(2))
        assertNull(shelf.find(first))
        assertNull(shelf.find(null))
        assertArrayEquals(byteArrayOf(2), shelf.find(second))
        shelf.keepOnlyFrom(setOf("a", "b"))
        now = 3_599_999
        assertArrayEquals(byteArrayOf(2), shelf.find(second))
        now = 3_600_000
        assertNull(shelf.find(second))
        val third = shelf.put("a", byteArrayOf(3))
        shelf.keepOnlyFrom(setOf("b"))
        assertNull(shelf.find(third))
        val fourth = shelf.put("a", byteArrayOf(4))
        shelf.clear()
        assertNull(shelf.find(fourth))
    }
}

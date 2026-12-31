package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import java.nio.ByteBuffer
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

class FileContentsTest {
    private val id = "00112233445566778899aabbccddeeff"

    @Test
    fun `an offer matches the sample`() {
        val offer = Offer(id, OfferKind.SEND, 2, "report.docx", false)
        assertEquals(offer, Offer.read(content("offer")))
        assertArrayEquals(content("offer"), offer.write())
    }

    @Test
    fun `the name of an offer is cleaned and always fits`() {
        assertEquals("ab", Offer.read("""{"id":"$id","kind":"shelf","count":100000,"name":"a\u0000b","again":true}""".encodeToByteArray()).name)
        listOf("\u1EC7", "\"").forEach {
            val written = Offer(id, OfferKind.SEND, 1, it.repeat(300), false).write()
            assertTrue(written.size <= 4096)
            assertEquals(it.repeat(255), Offer.read(written).name)
        }
    }

    @Test
    fun `an invalid offer is refused`() {
        listOf(
            """{"id":"$id","kind":"send","count":100001,"name":"a","again":true}""",
            """{"id":"$id","kind":"send","count":1,"name":"a"}""",
            """{"id":"$id","kind":"send","count":1,"again":true}""",
            """{"id":"$id","kind":0,"count":1,"name":"a","again":true}""",
            """{"id":"$id","kind":"0","count":1,"name":"a","again":true}""",
            """{"id":"$id","kind":"send","count":1,"name":"a","again":1}""",
            """{"id":"$id","kind":"send","count":1,"name":"a","again":"true"}"""
        ).forEach { assertThrows<InvalidContentException>(it) { Offer.read(it.encodeToByteArray()) } }
        assertThrows<IllegalArgumentException> { Offer("x", OfferKind.SEND, 1, "a", false) }
        assertThrows<IllegalArgumentException> { Offer(id, OfferKind.SEND, 0, "a", false) }
    }

    @Test
    fun `new identifiers are valid and differ`() {
        val ids = List(2) { OfferId.random() }
        assertTrue(ids.all(OfferId::isValid))
        assertEquals(2, ids.toSet().size)
    }

    @Test
    fun `a state matches the sample`() {
        val state = OfferState(id, OfferStatus.PAUSED)
        assertEquals(state, OfferState.read(content("offerState paused")))
        assertArrayEquals(content("offerState paused"), state.write())
        assertEquals(
            listOf("accepted", "refused", "paused", "running", "done", "failed", "cancelled", "replaced", "gone"),
            OfferStatus.entries.map { it.wireName }
        )
    }

    @Test
    fun `a request for a list matches the sample`() {
        val request = ListRequest(7u, id, 0)
        assertEquals(request, ListRequest.read(content("list")))
        assertArrayEquals(content("list"), request.write())
        assertEquals(4294967295u, ListRequest.read("""{"request":4294967295,"id":"$id","from":100000}""".encodeToByteArray()).request)
        listOf(
            """{"request":4294967296,"id":"$id","from":0}""", """{"request":-1,"id":"$id","from":0}""",
            """{"request":1,"id":"$id","from":100001}""", """{"request":1,"id":"$id"}"""
        ).forEach { assertThrows<InvalidContentException>(it) { ListRequest.read(it.encodeToByteArray()) } }
    }

    @Test
    fun `a page of items matches the sample`() {
        val page = ItemsPage(
            7u,
            listOf(FileItem("photos", null, 1767225600000), FileItem("photos/a.jpg", 5000000000, 1767225600000, 3)),
            false
        )
        assertEquals(page, ItemsPage.read(content("items")))
        assertArrayEquals(content("items"), page.write())
        assertTrue(page.items[0].isFolder)
        assertFalse(page.items[1].isFolder)
    }

    @Test
    fun `a page with wrong items is refused`() {
        fun page(item: String) = """{"request":7,"items":[$item],"more":false}""".encodeToByteArray()
        ItemsPage.read(page(""))
        ItemsPage.read(page("""{"path":"a","size":0,"modified":253402300799999,"zone":4}"""))
        listOf(
            "1", "null", """{"path":"a","size":0}""", """{"size":0,"modified":0}""", """{"path":"a","size":null,"modified":0}""",
            """{"path":"a","size":9223372036854775808,"modified":0}""", """{"path":"a","size":0,"modified":253402300800000}"""
        ).forEach { assertThrows<InvalidContentException>(it) { ItemsPage.read(page(it)) } }
    }

    @Test
    fun `a request for a piece matches the sample`() {
        val request = ReadRequest(8u, id, 1, 4294967296, 1048576)
        assertEquals(request, ReadRequest.read(content("read")))
        assertArrayEquals(content("read"), request.write())
    }

    @Test
    fun `a request outside the ranges is refused`() {
        listOf(
            "08000000${id}a08601000000000000000000" + "01000000",
            "08000000${id}ffffffff0000000000000000" + "01000000",
            "08000000${id}010000000000000000000080" + "01000000",
            "08000000${id}010000000000000000000000" + "ffffffff"
        ).forEach { assertThrows<InvalidContentException>(it) { ReadRequest.read(it.hexToByteArray()) } }
        assertEquals(99999, ReadRequest.read("08000000${id}9f860100000000000000000001000000".hexToByteArray()).item)
    }

    @Test
    fun `a piece has to lie inside the file`() {
        val file = FileItem("a", 100, 0)
        assertTrue(file.holds(0, 100))
        assertTrue(file.holds(99, 1))
        assertFalse(file.holds(99, 2))
        assertFalse(file.holds(100, 1))
        assertFalse(file.holds(9223372036854775807, 1))
        assertFalse(FileItem("a", null, 0).holds(0, 1))
        assertFalse(FileItem("a", 0, 0).holds(0, 1))
    }

    @Test
    fun `a piece matches the sample`() {
        val piece = Piece.read(content("bytes"))
        assertEquals(8u, piece.request)
        assertEquals(ByteBuffer.wrap("abc".encodeToByteArray()), piece.data)
        assertArrayEquals(content("bytes"), piece.write())
        assertArrayEquals(content("bytes"), piece.write())
    }

    @Test
    fun `a failed request matches the sample`() {
        val failure = ReadFailure(8u, ReadFailureReason.CHANGED)
        assertEquals(failure, ReadFailure.read(content("readFailed changed")))
        assertArrayEquals(content("readFailed changed"), failure.write())
        assertThrows<InvalidContentException> { ReadFailure.read("0800000000".hexToByteArray()) }
    }

    private fun content(name: String) = ProtocolSamples.message(name).drop(5).toByteArray()
}

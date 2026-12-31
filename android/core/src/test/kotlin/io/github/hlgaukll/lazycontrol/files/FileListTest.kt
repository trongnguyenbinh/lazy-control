package io.github.hlgaukll.lazycontrol.files

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DynamicTest.dynamicTest
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.TestFactory

class FileListTest {
    private val list = FileList()

    @TestFactory
    fun `paths of the samples that are allowed`() = ProtocolSamples.allowedPaths.map { path ->
        dynamicTest(path.take(20)) { assertTrue(FilePaths.isAllowed(path)) }
    }

    @TestFactory
    fun `paths of the samples that are refused`() = ProtocolSamples.refusedPaths.map { path ->
        dynamicTest("'${path.take(20)}'") { assertFalse(FilePaths.isAllowed(path)) }
    }

    @Test
    fun `every reserved name is refused, others are not`() {
        val digits = "0123456789\u00B9\u00B2\u00B3"
        val names = listOf("CON", "PRN", "AUX", "NUL", "CONIN\$", "CONOUT\$") + digits.flatMap { listOf("COM$it", "LPT$it") }
        assertEquals(32, names.size)
        names.flatMap { listOf(it, it.lowercase(), "$it.txt", "a/$it", "$it .a.b") }.forEach { assertFalse(FilePaths.isAllowed(it), it) }
        listOf("COM", "LPT", "COM\u2074", "COM00", "PRN1", "AUX-1", "a.PRN", "CONIN").forEach { assertTrue(FilePaths.isAllowed(it), it) }
    }

    @Test
    fun `a path has at most 1024 characters`() {
        val folders = ("a".repeat(255) + "/").repeat(3)
        assertTrue(FilePaths.isAllowed(folders + "b".repeat(252) + "/ccc"))
        assertFalse(FilePaths.isAllowed(folders + "b".repeat(252) + "/cccc"))
    }

    @Test
    fun `a folder comes before its content`() {
        assertFalse(list.add(file("a/b")))
        assertTrue(list.add(folder("a")))
        assertTrue(list.add(file("A/b")))
        assertTrue(list.add(file("c")))
        assertFalse(list.add(file("c/d")))
        assertEquals(3, list.items.size)
    }

    @Test
    fun `the same path does not come twice, whatever its case`() {
        assertTrue(list.add(file("Ch\u00E0o.txt")))
        assertFalse(list.add(file("CH\u00C0O.TXT")))
        assertFalse(list.add(folder("ch\u00E0o.txt")))
        assertTrue(list.add(file("I")))
        assertTrue(list.add(file("\u0131")))
        assertTrue(list.add(file("s.txt")))
        assertTrue(list.add(file("\u017F.txt")))
        assertTrue(list.add(file("stra\u00DFe")))
        assertTrue(list.add(file("STRASSE")))
    }

    @Test
    fun `sizes add up to at most the largest number`() {
        assertTrue(list.add(file("a", 9223372036854775806)))
        assertFalse(list.add(file("b", 2)))
        assertTrue(list.add(file("b", 1)))
        assertEquals(9223372036854775807, list.totalSize)
    }

    @Test
    fun `it holds at most 100000 items`() {
        repeat(100000) { assertTrue(list.add(file("$it"))) }
        assertFalse(list.add(file("x")))
    }

    @Test
    fun `a path that is not allowed is refused`() {
        assertFalse(list.add(file("../a")))
        assertTrue(list.items.isEmpty())
    }

    private fun file(path: String, size: Long = 1) = FileItem(path, size, 0)

    private fun folder(path: String) = FileItem(path, null, 0)
}

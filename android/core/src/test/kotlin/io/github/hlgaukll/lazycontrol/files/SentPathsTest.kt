package io.github.hlgaukll.lazycontrol.files

import kotlin.random.Random
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class SentPathsTest {
    private val paths = SentPaths()

    @Test
    fun `a name that fits stays as it is`() {
        listOf("a.txt", ".gitignore", "Ch\u00E0o t\u1EC7p.docx", "console.log", "com10.txt", "\uD83D\uDE00.png").forEach { assertEquals(it, file(it)) }
    }

    @Test
    fun `characters that are not allowed are replaced`() {
        assertEquals("a_b_c_d_e_f_g_h_i_j", file("a/b\\c:d*e?f\"g<h>i|j"))
        assertEquals("a_b_c_d", file("a\u0000b\tc\u0085d"))
        assertEquals("a_b", file("a\uD800b"))
        assertEquals("a_", file("a."))
        assertEquals("b_", file("b "))
        assertEquals("c._", file("c.."))
        assertEquals("_", file("."))
        assertEquals("._", file(".."))
    }

    @Test
    fun `an empty or missing name becomes file`() {
        assertEquals("file", file(""))
        assertEquals("file (2)", file(null))
    }

    @Test
    fun `a reserved name gets a character in front`() {
        assertEquals("_CON", file("CON"))
        assertEquals("_nul.txt", file("nul.txt"))
        assertEquals("_com1.tar.gz", file("com1.tar.gz"))
        assertEquals("_LPT\u00B9", file("LPT\u00B9"))
        assertEquals("_nul .txt", file("nul .txt"))
        assertEquals("_conout$.txt", file("conout$.txt"))
        assertEquals("aux_", file("aux."))
    }

    @Test
    fun `the same name again gets a number before its extension`() {
        assertEquals("IMG_1.jpg", file("IMG_1.jpg"))
        assertEquals("img_1 (2).JPG", file("img_1.JPG"))
        assertEquals("IMG_1 (3).jpg", file("IMG_1.jpg"))
        assertEquals("a (2).txt", file("a (2).txt"))
        assertEquals("a.txt", file("a.txt"))
        assertEquals("a (3).txt", file("a.txt"))
        assertEquals("x_y", file("x:y"))
        assertEquals("x_y (2)", file("x?y"))
        assertEquals(".env", file(".env"))
        assertEquals(".env (2)", file(".env"))
        assertEquals("b.tar.gz", file("b.tar.gz"))
        assertEquals("b.tar (2).gz", file("b.tar.gz"))
    }

    @Test
    fun `a folder gets its number at the end and keeps its content`() {
        val first = paths.addFolder("v1.2")
        val second = paths.addFolder("v1.2")
        assertEquals(listOf("v1.2", "v1.2 (2)"), listOf(first.path, second.path))
        assertEquals("v1.2/a.txt", paths.addFile("a.txt", first))
        assertEquals("v1.2 (2)/a.txt", paths.addFile("a.txt", second))
        assertEquals("v1.2/A (2).txt", paths.addFile("A.txt", first))
        assertEquals("a.txt", file("a.txt"))
    }

    @Test
    fun `a long name is shortened before its number and extension`() {
        assertEquals("a".repeat(255), file("a".repeat(255)))
        assertEquals("b".repeat(251) + ".jpg", file("b".repeat(300) + ".jpg"))
        assertEquals("b".repeat(247) + " (2).jpg", file("b".repeat(301) + ".jpg"))
        assertEquals("b".repeat(247) + " (3).jpg", file("b".repeat(251) + ".jpg"))
        assertEquals("c".repeat(255), folder("c".repeat(256)))
        assertEquals("c".repeat(251) + " (2)", folder("c".repeat(256)))
        assertEquals("_CON." + "d".repeat(250), folder("CON." + "d".repeat(251)))
    }

    @Test
    fun `a shortened name still fits`() {
        assertEquals("a".repeat(254) + "_", file("a".repeat(254) + " " + "b".repeat(9)))
        assertEquals("a".repeat(254), file("a".repeat(254) + "\uD83D\uDE00"))
        assertEquals("x." + "y".repeat(253), file("x." + "y".repeat(400)))
    }

    @Test
    fun `a name that shortening makes reserved is changed`() {
        val part = file("CON" + " ".repeat(300) + "x.txt")!!
        assertTrue(FilePaths.isAllowed(part), part)
        assertEquals("_CON" + " ".repeat(247) + ".txt", part)
        val second = file("con" + " ".repeat(300) + "y.txt")!!
        assertTrue(FilePaths.isAllowed(second), second)
        assertEquals("con" + " ".repeat(244) + " (2).txt", second)
    }

    @Test
    fun `a path above 1024 characters is left out`() {
        var folder = SentFolder.ROOT
        repeat(4) { folder = paths.addFolder("f".repeat(250), folder) }
        assertEquals(1003, folder.path!!.length)
        assertEquals("${folder.path}/${"a".repeat(20)}", paths.addFile("a".repeat(20), folder))
        assertNull(paths.addFile("a".repeat(21), folder))
    }

    @Test
    fun `the content of a folder that is left out is left out too`() {
        var folder = SentFolder.ROOT
        repeat(4) { folder = paths.addFolder("f".repeat(250), folder) }
        val leftOut = paths.addFolder("g".repeat(21), folder)
        assertNull(leftOut.path)
        assertNull(paths.addFile("a", leftOut))
        val inner = paths.addFolder("b", leftOut)
        assertNull(inner.path)
        assertNull(paths.addFile("a", inner))
        assertEquals("a", file("a"))
        assertEquals("b", folder("b"))
    }

    @Test
    fun `an extension has at most 32 characters`() {
        val longest = "." + "e".repeat(31)
        assertEquals("a$longest", file("a$longest"))
        assertEquals("a (2)$longest", file("a$longest"))
        assertEquals("b" + longest + "e", file("b" + longest + "e"))
        assertEquals("b" + longest + "e (2)", file("b" + longest + "e"))
    }

    @Test
    fun `many files with one name stay quick`() {
        repeat(100000) { file("image.jpg") }
        assertEquals("image (100001).jpg", file("image.jpg"))
    }

    @Test
    fun `whatever the names are, the list is allowed`() {
        val random = Random(7)
        val pieces = listOf("a", "A", ".", " ", "/", "CON", "com1", "\u00B9", "\uD83D", "\uDE00", "\u0000", "(2)", " (2)", "\u0131", "i", "I", "\u00DF", "z".repeat(120))
        val list = FileList()
        val folders = mutableListOf(SentFolder.ROOT)
        repeat(20000) {
            val name = List(random.nextInt(5)) { pieces.random(random) }.joinToString("")
            val isFolder = random.nextInt(50) == 0
            val parent = folders.random(random)
            val folder = if (isFolder) paths.addFolder(name, parent) else null
            val path = (if (folder == null) paths.addFile(name, parent) else folder.path) ?: return@repeat
            assertTrue(list.add(FileItem(path, if (isFolder) null else 1, 0)), path)
            if (folder != null) folders += folder
        }
    }

    private fun file(name: String?) = paths.addFile(name)

    private fun folder(name: String) = paths.addFolder(name).path
}

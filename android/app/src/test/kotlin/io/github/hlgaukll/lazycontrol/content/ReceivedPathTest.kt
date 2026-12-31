package io.github.hlgaukll.lazycontrol.content

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class ReceivedPathTest {
    @Test
    fun `a file goes below the receiving folder`() {
        val path = ReceivedPath("photo.JPG")
        assertEquals(listOf("Download/Lazy Control/", "photo.JPG", "jpg"), listOf(path.folder, path.name, path.extension))
    }

    @Test
    fun `folders are kept`() {
        val path = ReceivedPath("a/b/a")
        assertEquals(listOf("Download/Lazy Control/a/b/", "a", ""), listOf(path.folder, path.name, path.extension))
    }

    @Test
    fun `wildcards are taken as text`() {
        assertEquals("100\\% a\\_b\\\\c", ReceivedPath.exactly("100% a_b\\c"))
    }
}

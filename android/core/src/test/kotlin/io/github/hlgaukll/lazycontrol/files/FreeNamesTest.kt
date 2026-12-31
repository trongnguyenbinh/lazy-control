package io.github.hlgaukll.lazycontrol.files

import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class FreeNamesTest {
    private fun names(maxBytes: Int = 255, vararg taken: String) = FreeNames(maxBytes) { it in taken }

    @Test
    fun `a taken name gets a number before its extension`() = runBlocking {
        val names = names(255, "a.txt", "b.c")
        assertEquals("a (2).txt", names.take("", "a.txt", isFolder = false))
        assertEquals("a (3).txt", names.take("", "a.txt", isFolder = false))
        assertEquals("A (2) (2).txt", names.take("", "A (2).txt", isFolder = false))
        assertEquals("b.c (2)", names.take("", "b.c", isFolder = true))
        assertEquals("d/a.txt", names.take("d/", "a.txt", isFolder = false))
    }

    @Test
    fun `a name too long for the storage is shortened before its extension`() = runBlocking {
        val names = names(12)
        assertEquals("éééé.txt", names.take("", "éééééé.txt", isFolder = false))
        assertEquals("éé (2).txt", names.take("", "éééééé.txt", isFolder = false))
        assertEquals("abcdefghijk", names.take("", "abcdefghijk lm", isFolder = true))
        assertEquals("\uD83D\uDE00\uD83D\uDE00.txt", names.take("", "\uD83D\uDE00\uD83D\uDE00\uD83D\uDE00.txt", isFolder = false))
    }

    @Test
    fun `a released name is free again`() = runBlocking {
        val names = names()
        assertEquals("a", names.take("", "a", isFolder = true))
        names.release("a")
        assertEquals("a", names.take("", "a", isFolder = true))
    }
}

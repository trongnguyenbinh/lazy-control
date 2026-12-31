package io.github.hlgaukll.lazycontrol.clip

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.yield
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Test

class ClipKeeperTest {
    private val allowed = mutableSetOf("a")
    private val set = mutableListOf<String>()
    private var isTaken = true

    private fun CoroutineScope.keeper() = ClipKeeper(this, { pcId, _ -> isTaken.also { if (it) set += pcId } }) { it in allowed }

    @Test
    fun `content of an allowed PC is set`() = runBlocking {
        val keeper = keeper()
        keeper.received("a", ClipboardContent.Text("x"))
        yield()
        assertEquals(listOf("a"), set)
        assertNull(keeper.note.value)
    }

    @Test
    fun `content whose permission was taken away meanwhile is dropped`() = runBlocking {
        val keeper = keeper()
        keeper.received("a", ClipboardContent.Text("x"))
        keeper.received("a", ClipboardContent.Picture(ByteArray(8)))
        keeper.received("a", ClipboardContent.Text("x".repeat(200_001)))
        allowed.clear()
        yield()
        assertEquals(emptyList<String>(), set)
        assertNull(keeper.note.value)
    }

    @Test
    fun `a text that is too long or refused by Android leaves a note`() = runBlocking {
        val keeper = keeper()
        keeper.received("a", ClipboardContent.Text("x".repeat(200_001)))
        yield()
        assertEquals(ClipNote.TOO_LONG, keeper.note.value)
        assertEquals(emptyList<String>(), set)
        isTaken = false
        keeper.received("a", ClipboardContent.Text("x"))
        yield()
        assertEquals(ClipNote.REFUSED, keeper.note.value)
    }
}

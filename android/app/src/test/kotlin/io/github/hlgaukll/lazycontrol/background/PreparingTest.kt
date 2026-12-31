package io.github.hlgaukll.lazycontrol.background

import java.io.IOException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout
import org.junit.jupiter.api.assertThrows

@Timeout(20)
class PreparingTest {
    private fun CoroutineScope.preparing() = Preparing(this, choosingLimit = 200, restAfterSending = 100)

    private suspend fun Preparing.awaitOff() = withTimeout(5_000) { isOn.first { !it } }

    @Test
    fun `choosing ends with its limit`() = runBlocking<Unit> {
        val preparing = preparing()
        assertFalse(preparing.isOn.first())
        preparing.beginChoosing()
        assertTrue(preparing.isOn.first())
        preparing.awaitOff()
    }

    @Test
    fun `a window closed without a choice ends it at once`() = runBlocking<Unit> {
        val preparing = preparing()
        preparing.beginChoosing()
        preparing.endChoosing()
        assertFalse(preparing.isOn.first())
    }

    @Test
    fun `sending keeps it on longer than both limits, and another send does not end it`() = runBlocking<Unit> {
        val preparing = preparing()
        val isRead = CompletableDeferred<Unit>()
        preparing.beginChoosing()
        val slow = launch { preparing.during { isRead.await() } }
        assertEquals(7, preparing.during { 7 })
        delay(500)
        assertTrue(preparing.isOn.first())
        isRead.complete(Unit)
        slow.join()
        assertTrue(preparing.isOn.first())
        preparing.awaitOff()
    }

    @Test
    fun `a failed send ends it too`() = runBlocking<Unit> {
        val preparing = preparing()
        assertThrows<IOException> { runBlocking { preparing.during<Unit> { throw IOException("The folder cannot be read.") } } }
        preparing.awaitOff()
    }
}

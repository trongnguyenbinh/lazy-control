package io.github.hlgaukll.lazycontrol.connection

import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class ReachTest {
    private val view = MutableStateFlow(DeskView(receivers = setOf("other")))

    @Test
    fun `a PC that comes back in time is reached`() = runBlocking<Unit> {
        launch {
            delay(50)
            view.value = DeskView(receivers = setOf("other", "a"))
        }
        assertTrue(view.reaches("a", 5_000))
    }

    @Test
    fun `another PC does not count and waiting ends`() = runBlocking<Unit> {
        assertFalse(view.reaches("a", 50))
    }
}

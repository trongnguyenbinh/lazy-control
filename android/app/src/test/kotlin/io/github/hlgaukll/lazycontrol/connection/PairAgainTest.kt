package io.github.hlgaukll.lazycontrol.connection

import io.github.hlgaukll.lazycontrol.link.ConnectedPc
import io.github.hlgaukll.lazycontrol.link.DeviceKind
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.launch
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class PairAgainTest {
    private val scope = CoroutineScope(Dispatchers.Unconfined)
    private val changed = MutableSharedFlow<String>(extraBufferCapacity = 8)
    private val connected = MutableStateFlow(emptyList<ConnectedPc>())
    private var shown = emptySet<String>()

    init {
        scope.launch { pcsToPairAgain(changed, connected).collect { shown = it } }
    }

    @AfterEach
    fun stop() = scope.cancel()

    private fun connect(vararg ids: String) {
        connected.value = ids.map { ConnectedPc(it, it, DeviceKind.PC, 4, false) }
    }

    @Test
    fun `a PC that connects again is only offline after that`() {
        changed.tryEmit("a")
        changed.tryEmit("b")
        assertEquals(setOf("a", "b"), shown)
        connect("a")
        assertEquals(setOf("b"), shown)
        connect()
        assertEquals(setOf("b"), shown)
        changed.tryEmit("a")
        assertEquals(setOf("a", "b"), shown)
    }

    @Test
    fun `a PC that is connected at that moment is not marked`() {
        connect("a")
        changed.tryEmit("a")
        connect()
        assertEquals(emptySet<String>(), shown)
    }
}

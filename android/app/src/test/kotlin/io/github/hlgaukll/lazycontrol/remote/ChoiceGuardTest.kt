package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.ControlView
import io.github.hlgaukll.lazycontrol.control.Controller
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class ChoiceGuardTest {
    private val view = MutableStateFlow(ControlView())
    private val controlled = ControlView(Controller("a", "PC"))
    private val guard = ChoiceGuard(CoroutineScope(Dispatchers.Unconfined), view)

    @Test
    fun `a choice without a PC is safe`() {
        assertTrue(guard.isSafe)
        guard.begin()
        assertTrue(guard.isSafe)
    }

    @Test
    fun `a choice during which a PC controlled the device stays unsafe after control`() {
        guard.begin()
        view.value = controlled
        assertFalse(guard.isSafe)
        view.value = ControlView()
        assertFalse(guard.isSafe)
        guard.begin()
        assertTrue(guard.isSafe)
    }

    @Test
    fun `a choice that begins during control is unsafe`() {
        view.value = controlled
        guard.begin()
        view.value = ControlView()
        assertFalse(guard.isSafe)
    }
}

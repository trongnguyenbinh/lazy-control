package io.github.hlgaukll.lazycontrol.remote

import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class SignGuardTest {
    private var isCancelling = false
    private val guard = SignGuard { isCancelling }

    @Test
    fun `without a cancel both buttons act`() {
        guard.began(100f, 40f)
        assertTrue(guard.mayStop(100f, 40f))
        assertTrue(guard.mayMove())
    }

    @Test
    fun `while a finger is being cancelled the user can stop but not move the sign`() {
        guard.began(900f, 700f)
        isCancelling = true
        guard.began(100f, 40f)
        assertTrue(guard.mayStop(400f, 40f))
        assertFalse(guard.mayMove())
    }

    @Test
    fun `a stop before the touch of the cancel counts`() {
        isCancelling = true
        assertTrue(guard.mayStop(400f, 40f))
    }

    @Test
    fun `neither the touch of the cancel nor the press it cancels can stop`() {
        guard.began(400f, 40f)
        isCancelling = true
        assertFalse(guard.mayStop(400f, 40f))
        guard.began(100f, 60f)
        assertFalse(guard.mayStop(100.4f, 59.6f))
        assertFalse(guard.mayStop(400f, 40f))
    }

    @Test
    fun `older touches of the PC do not block the user`() {
        guard.began(400f, 40f)
        guard.began(900f, 700f)
        isCancelling = true
        guard.began(100f, 40f)
        assertTrue(guard.mayStop(400f, 40f))
    }
}

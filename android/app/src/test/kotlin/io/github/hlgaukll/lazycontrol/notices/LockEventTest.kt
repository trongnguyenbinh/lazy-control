package io.github.hlgaukll.lazycontrol.notices

import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class LockEventTest {
    private val open = LockFacts(isInteractive = true, isKeyguardShown = false, isSecure = true)

    @Test
    fun `the screen that turns off locks, whatever the device says`() {
        assertTrue(LockEvent.SCREEN_OFF.isLockedAfter(false, open))
        assertTrue(LockEvent.SCREEN_OFF.isLockedAfter(false, open.copy(isSecure = false)))
    }

    @Test
    fun `the user who is present unlocks once the lock screen is gone`() {
        assertFalse(LockEvent.USER_PRESENT.isLockedAfter(true, open))
        assertTrue(LockEvent.USER_PRESENT.isLockedAfter(true, open.copy(isKeyguardShown = true)))
        assertTrue(LockEvent.USER_PRESENT.isLockedAfter(true, open.copy(isInteractive = false)))
    }

    @Test
    fun `the screen that turns on unlocks only a device without a lock`() {
        assertFalse(LockEvent.SCREEN_ON.isLockedAfter(true, open.copy(isSecure = false)))
        assertTrue(LockEvent.SCREEN_ON.isLockedAfter(true, open.copy(isSecure = false, isKeyguardShown = true)))
        assertTrue(LockEvent.SCREEN_ON.isLockedAfter(true, open))
        assertFalse(LockEvent.SCREEN_ON.isLockedAfter(false, open))
    }

    @Test
    fun `a check only locks`() {
        assertTrue(LockEvent.CHECK.isLockedAfter(true, open))
        assertTrue(LockEvent.CHECK.isLockedAfter(false, open.copy(isKeyguardShown = true)))
        assertFalse(LockEvent.CHECK.isLockedAfter(false, open))
    }
}

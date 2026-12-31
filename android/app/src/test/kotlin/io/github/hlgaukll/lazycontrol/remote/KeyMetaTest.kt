package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.KeyPress
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class KeyMetaTest {
    @Test
    fun `held keys are named on the key event`() {
        assertEquals(0, metaOf(KeyPress(29, false, false, false, false)))
        assertEquals(0x41, metaOf(KeyPress(29, hasShift = true, hasCtrl = false, hasAlt = false, hasCapsLock = false)))
        assertEquals(0x3000, metaOf(KeyPress(29, hasShift = false, hasCtrl = true, hasAlt = false, hasCapsLock = false)))
        assertEquals(0x12, metaOf(KeyPress(29, hasShift = false, hasCtrl = false, hasAlt = true, hasCapsLock = false)))
        assertEquals(0x100000, metaOf(KeyPress(29, hasShift = false, hasCtrl = false, hasAlt = false, hasCapsLock = true)))
        assertEquals(0x103053, metaOf(KeyPress(29, hasShift = true, hasCtrl = true, hasAlt = true, hasCapsLock = true)))
    }
}

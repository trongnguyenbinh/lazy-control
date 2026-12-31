package io.github.hlgaukll.lazycontrol.remote

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Test

class BeforeCursorTest {
    @Test
    fun `the characters right before the cursor are found`() {
        assertEquals("viet", beforeCursor("viet", 4, 4, 4))
        assertEquals("viet", beforeCursor("mot viet", 8, 8, 4))
        assertEquals("mot", beforeCursor("mot viet", 3, 3, 3))
    }

    @Test
    fun `a selection in either direction gives nothing`() {
        assertNull(beforeCursor("viet nam", 4, 8, 4))
        assertNull(beforeCursor("viet nam", 8, 4, 4))
    }

    @Test
    fun `fewer characters than asked for give nothing`() {
        assertNull(beforeCursor("viet", 3, 3, 4))
        assertNull(beforeCursor("", 0, 0, 1))
    }

    @Test
    fun `a cursor beyond the text gives nothing`() {
        assertNull(beforeCursor("viet", 5, 5, 4))
    }

    @Test
    fun `negative values give nothing`() {
        assertNull(beforeCursor("viet", -1, -1, 4))
        assertNull(beforeCursor("viet", 4, -1, 4))
        assertNull(beforeCursor("viet", 2, 2, -1))
        assertNull(beforeCursor("viet", -1, -1, -2))
    }
}

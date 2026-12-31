package io.github.hlgaukll.lazycontrol.link

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class ShownNameTest {
    @Test
    fun `a name that is empty after cleaning is shown as a question mark`() {
        assertEquals("?", ShownName.clean("", 64))
        assertEquals("?", ShownName.clean("\n\u0000", 64))
        assertEquals("a", ShownName.clean("a", 64))
    }
}

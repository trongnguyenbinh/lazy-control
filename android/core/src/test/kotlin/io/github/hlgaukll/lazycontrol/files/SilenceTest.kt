package io.github.hlgaukll.lazycontrol.files

import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Test

class SilenceTest {
    private val silence = Silence()

    @Test
    fun `the third silent connection ends it, however often each is reported`() {
        repeat(32) { silence.note(1) }
        repeat(32) { silence.note(2) }
        assertThrows(SilentPcException::class.java) { silence.note(3) }
        assertThrows(SilentPcException::class.java) { silence.note(3) }
    }

    @Test
    fun `a late report about an earlier connection does not count again`() {
        silence.note(1)
        silence.note(2)
        silence.note(1)
        silence.note(2)
        assertThrows(SilentPcException::class.java) { silence.note(3) }
    }

    @Test
    fun `an answer starts the count again, also for reports that come after it`() {
        silence.note(1)
        silence.note(2)
        silence.end(3)
        silence.note(2)
        silence.note(4)
        silence.note(5)
        assertThrows(SilentPcException::class.java) { silence.note(6) }
    }

    @Test
    fun `a connection that answered first and then fell silent counts`() {
        silence.end(1)
        silence.note(1)
        silence.note(2)
        assertThrows(SilentPcException::class.java) { silence.note(3) }
    }

    @Test
    fun `a late answer of an earlier connection leaves the later ones counted`() {
        silence.note(2)
        silence.note(3)
        silence.end(1)
        assertThrows(SilentPcException::class.java) { silence.note(4) }
    }
}

package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import io.github.hlgaukll.lazycontrol.link.InvalidContentException
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.assertThrows

class ControlContentTest {
    @Test
    fun `the states of the samples are read and written`() {
        val states = mapOf(
            "controlState off" to ControlState(Readiness.OFF, false),
            "controlState locked" to ControlState(Readiness.LOCKED, true),
            "controlState ready" to ControlState(Readiness.READY, true),
            "controlState ready without typing" to ControlState(Readiness.READY, false)
        )
        states.forEach { (name, state) ->
            assertEquals(state, ControlState.read(content(name)), name)
            assertArrayEquals(content(name), state.write(), name)
        }
        assertEquals(ControlState(Readiness.OFF, true), ControlState.read(content("controlState with an unknown state")))
    }

    @Test
    fun `text to type has 1 to 5000 units and no control characters but two`() {
        assertEquals("Ch\u00E0o\n\tb\u1EA1n \uD83D\uDC4B", WrittenText.read(content("write")))
        assertEquals(5_000, WrittenText.read("\u1EA1".repeat(5_000).encodeToByteArray()).length)
        assertEquals("\u2028\uFEFF", WrittenText.read("\u2028\uFEFF".encodeToByteArray()))
        listOf("", "\u0000", "a\r", "\u007F", "\u0080", "\u009F", "\uD83D\uDC4B".repeat(2_500) + "a").forEach {
            assertThrows<InvalidContentException> { WrittenText.read(it.encodeToByteArray()) }
        }
    }

    @Test
    fun `an entry names an edge or none`() {
        assertEquals(Entry(ScreenEdge.LEFT, 0.25), Entry.read(content("enter")))
        assertEquals(Entry(ScreenEdge.BOTTOM, 1.0), Entry.read("""{"edge":3,"fraction":1}""".encodeToByteArray()))
        assertEquals(Entry(null, 0.0), Entry.read("""{"fraction":0}""".encodeToByteArray()))
        assertThrows<InvalidContentException> { Entry.read("""{"edge":4,"fraction":0}""".encodeToByteArray()) }
    }

    @Test
    fun `the position on the edge is written like the sample`() {
        assertArrayEquals(content("edge at the middle"), EdgePosition.write(0.5))
        assertEquals(0.5, EdgePosition.read(content("edge at the middle")))
        assertThrows<InvalidContentException> { EdgePosition.read(ByteArray(7)) }
        assertThrows<IllegalArgumentException> { EdgePosition.write(1.01) }
    }

    @Test
    fun `reports are read with their signs`() {
        assertEquals(InputReport.Mouse(0, 5, -2, 0, 0), InputReport.read(content("report mouse 5 right, 2 up")))
        assertEquals(InputReport.Mouse(0x1F, -32_768, 32_767, -128, 127), InputReport.read("021f0080ff7f807f".hexToByteArray()))
        assertEquals(InputReport.Keyboard(1, setOf(6)), InputReport.read(content("report keyboard Ctrl+C")))
        assertEquals(InputReport.Keyboard(0x80, setOf(4, 0xE0)), InputReport.read("018000040400e00000".hexToByteArray()))
        assertEquals(InputReport.Media(0x0223), InputReport.read("032302".hexToByteArray()))
        listOf("", "02", "0400", "03e9", "0300e900").forEach {
            assertThrows<InvalidContentException>(it) { InputReport.read(it.hexToByteArray()) }
        }
    }

    private fun content(name: String) = ProtocolSamples.message(name).drop(5).toByteArray()
}

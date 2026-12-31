package io.github.hlgaukll.lazycontrol.steering

import io.github.hlgaukll.lazycontrol.ProtocolSamples
import io.github.hlgaukll.lazycontrol.control.ControlState
import io.github.hlgaukll.lazycontrol.control.Readiness
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import io.github.hlgaukll.lazycontrol.text
import java.io.ByteArrayInputStream
import kotlinx.serialization.json.int
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.DynamicTest
import org.junit.jupiter.api.DynamicTest.dynamicTest
import org.junit.jupiter.api.TestFactory

class RemoteSamplesTest {
    private val written: Map<String, SteeredPcs.() -> Unit> = mapOf(
        "report move 12 left, 3 down" to { movePointer(-12, 3) },
        "report left button down" to { press(MouseButton.LEFT) },
        "report right button down" to { press(MouseButton.RIGHT) },
        "report wheel 1 step up" to { scroll(1, 0) },
        "report wheel 2 steps down" to { scroll(-2, 0) },
        "report wheel 1 step right" to { scroll(0, 1) },
        "report Esc" to { press(PcKey.ESCAPE) },
        "report Enter" to { enter() },
        "report Backspace" to { press(PcKey.BACKSPACE) },
        "report Alt+Tab" to {
            latch(KeyModifier.ALT)
            press(PcKey.TAB)
        },
        "report Windows key" to { send(Shortcut.START_MENU) },
        "report Ctrl+V" to { send(Shortcut.PASTE) },
        "report Ctrl+Z" to { send(Shortcut.UNDO) },
        "report next slide, Right arrow" to { tap(PcKey.RIGHT) },
        "report previous slide, Left arrow" to { tap(PcKey.LEFT) },
        "report start of a presentation, F5" to { tap(PcKey.F5) },
        "report start of a presentation, Ctrl+F5" to { send(Shortcut.START_GOOGLE_SLIDES) },
        "report black screen, B" to { tap(PcKey.B) },
        "report play or pause" to { tap(MediaKey.PLAY_OR_PAUSE) },
        "write a word of a phone" to { typed("tiếng ", 6) },
        "write an emoji" to { typed("\uD83D\uDC4D", 2) },
        "write two lines" to { typed("a\nb", 3) }
    )
    private val behindOthers: Map<String, SteeredPcs.() -> Unit> = mapOf(
        "report no button" to { click(MouseButton.LEFT) },
        "report no key" to { tap(PcKey.ESCAPE) },
        "report no media key" to { tap(MediaKey.MUTE) }
    )

    @TestFactory
    fun `every message is read, and every one of the phone is written by its action`(): List<DynamicTest> {
        assertEquals(29, ProtocolSamples.remoteMessages.size)
        return ProtocolSamples.remoteMessages.map { sample ->
            dynamicTest(sample.text("name")) {
                val bytes = sample.text("message").hexToByteArray()
                val message = Message.read(ByteArrayInputStream(bytes), MessageType.entries.toSet())
                assertEquals(sample.text("type").toInt(), message.type.number)
                assertArrayEquals(sample.text("content").hexToByteArray(), message.content)
                when (val name = sample.text("name")) {
                    "controlState of a PC, ready" -> assertEquals(ControlState(Readiness.READY, true), ControlState.read(message.content))
                    "controlState of a PC, locked" -> assertEquals(ControlState(Readiness.LOCKED, true), ControlState.read(message.content))
                    "controlState of a PC, off" -> assertEquals(ControlState(Readiness.OFF, false), ControlState.read(message.content))
                    "enter without an edge" -> assertEquals(listOf(sample.text("message")), sentAfter(isEntered = false) { movePointer(1, 0) })
                    in behindOthers -> assertEquals(sample.text("message"), sentAfter { behindOthers.getValue(name)() }.last())
                    else -> assertEquals(sample.text("message"), sentAfter { written.getValue(name)() }.first())
                }
            }
        }
    }

    @TestFactory
    fun `every step of typing sends the messages of the sample`(): List<DynamicTest> {
        assertEquals(7, ProtocolSamples.remoteTyping.size)
        return ProtocolSamples.remoteTyping.map { sample ->
            dynamicTest(sample.text("name")) {
                val desk = Desk().apply { inControl() }
                for (step in sample.getValue("steps").jsonArray.map { it.jsonObject }) {
                    desk.pcs.typed(step.text("text"), step.getValue("finished").jsonPrimitive.int)
                    assertEquals(step.getValue("messages").jsonArray.map { it.jsonPrimitive.content }, desk.sent())
                    desk.pass(500)
                }
            }
        }
    }

    private fun sentAfter(isEntered: Boolean = true, act: SteeredPcs.() -> Unit): List<String> {
        val desk = Desk().apply { if (isEntered) inControl() else ready() }
        desk.pcs.act()
        return desk.sent()
    }
}

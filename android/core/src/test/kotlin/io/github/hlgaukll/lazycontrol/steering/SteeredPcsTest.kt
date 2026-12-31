package io.github.hlgaukll.lazycontrol.steering

import io.github.hlgaukll.lazycontrol.control.ControlPeer
import io.github.hlgaukll.lazycontrol.control.Screen
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.DynamicTest
import org.junit.jupiter.api.DynamicTest.dynamicTest
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.TestFactory

class SteeredPcsTest {
    private val desk = Desk()
    private val pcs = desk.pcs
    private val view get() = pcs.view.value
    private val nothing = emptyList<String>()

    private fun answer(id: String = "desk") = view.answers[id]

    @Test
    fun `only a computer that is ready and chosen is entered`() {
        pcs.connected(desk.peer)
        pcs.aim("desk")
        for (state in listOf(null, "off", "locked", "sleeping")) {
            state?.let(desk::state)
            pcs.movePointer(1, 0)
            pcs.click(MouseButton.LEFT)
            pcs.tap(PcKey.ESCAPE)
            pcs.typed("a ", 2)
            assertEquals(nothing, desk.sent())
        }
        desk.state()
        pcs.aim(null)
        pcs.movePointer(1, 0)
        assertEquals(nothing, desk.sent())
        pcs.aim("desk")
        assertEquals(nothing, desk.sent())
        pcs.movePointer(1, 0)
        assertEquals(listOf(ENTER), desk.sent())
        assertEquals(listOf(true), desk.peer.times)
        assertNull(view.controlledId)
        desk.reply()
        assertEquals("desk", view.controlledId)
        assertEquals(listOf(move(1, 0)), desk.sent())
    }

    @Test
    fun `the state of each computer is shown and none for 5 s means that it is missing`() {
        pcs.connected(desk.peer)
        val other = FakeSteeredPeer("other")
        pcs.connected(other)
        assertEquals(SteeringAnswer.WAITING, answer())
        desk.state("locked", from = other)
        desk.pass(4_999)
        assertEquals(SteeringAnswer.WAITING, answer())
        desk.pass(1)
        assertEquals(SteeringAnswer.MISSING, answer())
        assertEquals(SteeringAnswer.LOCKED, answer("other"))
        desk.state()
        assertEquals(SteeringAnswer.READY, answer())
        desk.state("later")
        assertEquals(SteeringAnswer.OFF, answer())
        pcs.disconnected(other)
        assertEquals(setOf("desk"), view.answers.keys)
    }

    @Test
    fun `a refusal drops the input, and only a touch that begins later enters again, 2 s after the first`() {
        desk.ready()
        pcs.touchDown(1, 0.0, 0.0)
        pcs.touchMoved(mapOf(1L to Spot(20.0, 0.0)), 10)
        pcs.touchMoved(mapOf(1L to Spot(40.0, 0.0)), 20)
        pcs.press(PcKey.LEFT)
        assertEquals(listOf(ENTER), desk.sent())
        desk.reply(false)
        assertEquals(SteeringNotice.REFUSED, view.notice)
        assertEquals(listOf(true, false), desk.peer.times)
        pcs.release(PcKey.LEFT)
        desk.pass(5_000)
        pcs.touchMoved(mapOf(1L to Spot(90.0, 0.0)), 5_020)
        assertEquals(nothing, desk.sent())
        pcs.touchUp(1)
        pcs.touchDown(1, 0.0, 0.0)
        pcs.touchUp(1)
        assertEquals(listOf(ENTER), desk.sent())
        assertNull(view.notice)
        desk.reply()
        assertEquals(listOf(LEFT_DOWN), desk.sent())
    }

    @Test
    fun `input that begins within 2 s of the last entry is dropped as a whole`() {
        desk.ready()
        pcs.tap(PcKey.ESCAPE)
        desk.sent()
        desk.reply(false)
        desk.pass(1_999)
        pcs.touchDown(1, 0.0, 0.0)
        pcs.press(MouseButton.LEFT)
        desk.pass(1)
        pcs.touchMoved(mapOf(1L to Spot(20.0, 0.0)), 10)
        pcs.touchMoved(mapOf(1L to Spot(40.0, 0.0)), 20)
        pcs.release(MouseButton.LEFT)
        assertEquals(nothing, desk.sent())
        pcs.press(MouseButton.LEFT)
        assertEquals(listOf(ENTER), desk.sent())
    }

    @Test
    fun `the 2 s also count over a new session`() {
        desk.inControl()
        pcs.disconnected(desk.peer)
        val again = FakeSteeredPeer()
        pcs.connected(again)
        desk.state(from = again)
        pcs.movePointer(1, 0)
        assertEquals(nothing, desk.sent(again))
        desk.pass(2_000)
        pcs.movePointer(1, 0)
        assertEquals(listOf(ENTER), desk.sent(again))
    }

    @Test
    fun `no reply within 800 ms counts as refused, and a late one is not taken for the next`() {
        desk.ready()
        pcs.movePointer(1, 0)
        desk.sent()
        desk.pass(799)
        assertNull(view.notice)
        desk.pass(1)
        assertEquals(SteeringNotice.REFUSED, view.notice)
        assertEquals(listOf(LEAVE), desk.sent())
        desk.pass(1_200)
        pcs.movePointer(2, 0)
        assertEquals(listOf(ENTER), desk.sent())
        desk.reply()
        assertEquals(nothing, desk.sent())
        assertNull(view.controlledId)
        desk.reply()
        assertEquals(listOf(move(2, 0)), desk.sent())
    }

    @Test
    fun `control taken back before the reply counts as refused and is left`() {
        desk.ready()
        pcs.movePointer(1, 0)
        desk.sent()
        desk.takeBack()
        assertEquals(listOf(LEAVE), desk.sent())
        desk.reply()
        assertNull(view.controlledId)
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `control taken back forgets held keys and buttons for good`() {
        desk.inControl()
        pcs.press(PcKey.LEFT)
        pcs.press(MouseButton.LEFT)
        pcs.latch(KeyModifier.CTRL)
        pcs.latch(KeyModifier.CTRL)
        desk.sent()
        desk.takeBack()
        assertEquals(SteeringNotice.TAKEN_BACK, view.notice)
        assertTrue(view.latches.isEmpty())
        pcs.release(PcKey.LEFT)
        pcs.release(MouseButton.LEFT)
        desk.pass(60_000)
        assertEquals(nothing, desk.sent())
        pcs.tap(PcKey.TAB)
        desk.sent()
        desk.reply()
        assertEquals(listOf(key(0x2B), NO_KEY), desk.sent())
    }

    @Test
    fun `a state other than ready ends control like taking it back`() {
        desk.inControl()
        desk.state("locked")
        assertNull(view.controlledId)
        assertEquals(nothing, desk.sent())
        assertEquals(listOf(true, false), desk.peer.times)
        desk.state()
        desk.pass(2_000)
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `10 s after the last input the phone leaves, and the next input enters again`() {
        desk.inControl()
        desk.pass(9_000)
        pcs.movePointer(1, 0)
        desk.sent()
        desk.pass(9_900)
        assertEquals(nothing, desk.sent())
        desk.pass(100)
        assertEquals(listOf(LEAVE), desk.sent())
        assertNull(view.notice)
        pcs.movePointer(1, 0)
        assertEquals(listOf(ENTER), desk.sent())
    }

    @Test
    fun `a finger that rests over the 10 s goes on moving`() {
        desk.ready()
        pcs.touchDown(1, 0.0, 0.0)
        pcs.touchMoved(mapOf(1L to Spot(20.0, 0.0)), 10)
        pcs.touchMoved(mapOf(1L to Spot(40.0, 0.0)), 1_010)
        desk.sent()
        desk.reply()
        desk.sent()
        desk.pass(10_000)
        assertEquals(listOf(LEAVE), desk.sent())
        pcs.touchMoved(mapOf(1L to Spot(60.0, 0.0)), 21_010)
        assertEquals(listOf(ENTER), desk.sent())
    }

    @Test
    fun `a held button or key keeps control`() {
        desk.inControl()
        pcs.press(MouseButton.MIDDLE)
        desk.sent()
        desk.pass(60_000)
        assertEquals(nothing, desk.sent())
        pcs.release(MouseButton.MIDDLE)
        pcs.press(PcKey.DOWN)
        desk.sent()
        desk.pass(60_000)
        assertEquals(nothing, desk.sent())
        pcs.release(PcKey.DOWN)
        assertEquals(listOf(NO_KEY), desk.sent())
        desk.pass(10_000)
        assertEquals(listOf(LEAVE), desk.sent())
    }

    @Test
    fun `a key that stays pressed is released after 30 s without input`() {
        desk.inControl()
        pcs.latch(KeyModifier.ALT)
        pcs.latch(KeyModifier.ALT)
        assertEquals(listOf(key(0, 4)), desk.sent())
        desk.pass(20_000)
        pcs.tap(PcKey.TAB)
        assertEquals(listOf(key(0x2B, 4), key(0, 4)), desk.sent())
        desk.pass(29_999)
        assertEquals(nothing, desk.sent())
        desk.pass(1)
        assertEquals(listOf(NO_KEY, LEAVE), desk.sent())
        assertTrue(view.latches.isEmpty())
    }

    @Test
    fun `leaving the page sends what came before it, then leaves, and nothing comes back`() {
        desk.inControl()
        pcs.press(MouseButton.LEFT)
        pcs.press(PcKey.UP)
        pcs.movePointer(4, 0)
        pcs.aim(null)
        assertEquals(listOf(LEFT_DOWN, key(0x52), move(4, 0, 1), LEAVE), desk.sent())
        pcs.release(MouseButton.LEFT)
        pcs.release(PcKey.UP)
        desk.pass(5_000)
        pcs.aim("desk")
        assertEquals(nothing, desk.sent())
        pcs.movePointer(1, 0)
        desk.sent()
        desk.reply()
        assertEquals(listOf(move(1, 0)), desk.sent())
    }

    @Test
    fun `leaving before the reply drops the input`() {
        desk.ready()
        pcs.press(MouseButton.LEFT)
        desk.sent()
        pcs.aim(null)
        assertEquals(listOf(LEAVE), desk.sent())
        desk.reply()
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `another computer is entered only after the first is left`() {
        desk.inControl()
        val other = FakeSteeredPeer("other")
        pcs.connected(other)
        desk.state(from = other)
        pcs.aim("other")
        assertEquals(listOf(LEAVE), desk.sent())
        pcs.movePointer(1, 0)
        assertEquals(listOf(ENTER), desk.sent(other))
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `an entry of the same computer drops the own attempt without leaving`() {
        desk.ready()
        pcs.movePointer(1, 0)
        desk.sent()
        pcs.entering(desk.peer)
        desk.reply()
        assertEquals(nothing, desk.sent())
        assertNull(view.controlledId)
        assertEquals(listOf(true, false), desk.peer.times)
    }

    @Test
    fun `a computer that controls this device ends control and no input enters meanwhile`() {
        val peer = object : ControlPeer {
            override val id = "other"
            override val name = "Other"
            override val isAllowed = true

            override fun post(message: Message) = Unit

            override fun setControl(isOn: Boolean) = Unit
        }
        desk.controlled.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        desk.controlled.connected(peer)
        desk.inControl()
        desk.controlled.received(peer, Message(MessageType.ENTER, """{"fraction":0}""".encodeToByteArray()))
        pcs.refresh()
        assertEquals(listOf(LEAVE), desk.sent())
        desk.pass(5_000)
        pcs.movePointer(1, 0)
        pcs.tap(PcKey.ENTER)
        assertEquals(nothing, desk.sent())
        desk.controlled.received(peer, Message(MessageType.LEAVE))
        pcs.movePointer(1, 0)
        assertEquals(listOf(ENTER), desk.sent())
    }

    @Test
    fun `closing the link leaves and takes no input until it opens again`() {
        desk.inControl()
        pcs.linkChanged(isOpen = false)
        assertEquals(listOf(LEAVE), desk.sent())
        desk.pass(5_000)
        pcs.movePointer(1, 0)
        assertEquals(nothing, desk.sent())
        pcs.linkChanged(isOpen = true)
        pcs.movePointer(1, 0)
        assertEquals(listOf(ENTER), desk.sent())
    }

    @Test
    fun `taps, drags and buttons of the page work together`() {
        desk.inControl()
        pcs.touchDown(1, 0.0, 0.0)
        pcs.touchUp(1)
        assertEquals(listOf(LEFT_DOWN), desk.sent())
        desk.pass(200)
        assertEquals(listOf(NO_BUTTON), desk.sent())
        pcs.press(MouseButton.LEFT)
        pcs.touchDown(2, 0.0, 0.0)
        pcs.touchMoved(mapOf(2L to Spot(10.0, 0.0)), 1_000)
        pcs.touchMoved(mapOf(2L to Spot(15.0, 0.0)), 2_000_000)
        pcs.touchCancelled()
        pcs.release(MouseButton.LEFT)
        assertEquals(listOf(LEFT_DOWN, move(5, 0, 1), NO_BUTTON), desk.sent())
        pcs.scroll(1, 0)
        pcs.scroll(0, -1)
        assertEquals(listOf(wheel(1, -1)), desk.sent())
    }

    @Test
    fun `one tap on Ctrl holds for the next key only, the third tap releases`() {
        desk.inControl()
        pcs.latch(KeyModifier.CTRL)
        assertEquals(mapOf(KeyModifier.CTRL to Latch.ONCE), view.latches)
        assertEquals(nothing, desk.sent())
        pcs.press(PcKey.END)
        assertTrue(view.latches.isEmpty())
        pcs.release(PcKey.END)
        assertEquals(listOf(key(0x4D, 1), NO_KEY), desk.sent())
        repeat(2) { pcs.latch(KeyModifier.WINDOWS) }
        assertEquals(mapOf(KeyModifier.WINDOWS to Latch.STAYS), view.latches)
        pcs.latch(KeyModifier.WINDOWS)
        assertEquals(listOf(key(0, 8), NO_KEY), desk.sent())
    }

    @TestFactory
    fun `a latch without control is forgotten on every way out`(): List<DynamicTest> {
        val controller = object : ControlPeer {
            override val id = "third"
            override val name = "Third"
            override val isAllowed = true

            override fun post(message: Message) = Unit

            override fun setControl(isOn: Boolean) = Unit
        }
        val ways: Map<String, Desk.() -> Unit> = mapOf(
            "another PC" to { pcs.aim("other") },
            "the page goes away" to { pcs.aim(null) },
            "the link closes" to { pcs.linkChanged(isOpen = false) },
            "the PC disconnects" to { pcs.disconnected(peer) },
            "the PC is locked" to { state("locked") },
            "the PC takes control back" to { takeBack() },
            "the PC enters this device" to { pcs.entering(peer) },
            "another PC controls this device" to {
                controlled.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
                controlled.connected(controller)
                controlled.received(controller, Message(MessageType.ENTER, """{"fraction":0}""".encodeToByteArray()))
                pcs.refresh()
            }
        )
        return ways.map { (name, leave) ->
            dynamicTest(name) {
                val desk = Desk().apply { ready() }
                val other = FakeSteeredPeer("other")
                desk.pcs.connected(other)
                desk.state(from = other)
                desk.pcs.latch(KeyModifier.CTRL)
                assertEquals(mapOf(KeyModifier.CTRL to Latch.ONCE), desk.pcs.view.value.latches)
                assertEquals(nothing, desk.sent())
                desk.leave()
                assertTrue(desk.pcs.view.value.latches.isEmpty())
                assertEquals(nothing, desk.sent())
            }
        }
    }

    @Test
    fun `a letter for another computer has no Ctrl of the one before`() {
        desk.ready()
        val other = FakeSteeredPeer("other")
        pcs.connected(other)
        desk.state(from = other)
        pcs.latch(KeyModifier.CTRL)
        pcs.aim("other")
        pcs.typed("w", 1)
        desk.sent(other)
        desk.reply(from = other)
        assertEquals(listOf(write("w")), desk.sent(other))
    }

    @Test
    fun `repeats of a key that was pressed before control ended do nothing`() {
        desk.inControl()
        pcs.stepPointer(10, 0, isRepeat = false)
        pcs.stepPointer(10, 0, isRepeat = true)
        pcs.tap(PcKey.BACKSPACE, isRepeat = true)
        assertEquals(listOf(move(20, 0), BACKSPACE, NO_KEY), desk.sent())
        desk.takeBack()
        desk.pass(5_000)
        pcs.stepPointer(10, 0, isRepeat = true)
        pcs.tap(PcKey.BACKSPACE, isRepeat = true)
        assertEquals(nothing, desk.sent())
        pcs.keyStarted()
        pcs.tap(PcKey.BACKSPACE, isRepeat = true)
        assertEquals(listOf(ENTER), desk.sent())
        desk.reply(false)
        desk.pass(5_000)
        pcs.stepPointer(10, 0, isRepeat = false)
        assertEquals(listOf(ENTER), desk.sent())
    }

    @Test
    fun `a key pressed within the 2 s does not enter by its repeats`() {
        desk.ready()
        pcs.movePointer(1, 0)
        desk.sent()
        desk.reply(false)
        pcs.stepPointer(10, 0, isRepeat = false)
        desk.pass(3_000)
        pcs.stepPointer(10, 0, isRepeat = true)
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `the computer that got input is known until another one is chosen`() {
        assertNull(view.usedId)
        pcs.aim("desk")
        pcs.typed("", 0)
        assertNull(view.usedId)
        pcs.typed("a", 0)
        assertEquals("desk", view.usedId)
        pcs.aim("other")
        assertNull(view.usedId)
        pcs.touchDown(1, 0.0, 0.0)
        assertEquals("other", view.usedId)
    }

    @Test
    fun `a reply at 800 ms counts as refused also when no timer has run, and an accepted one is left`() {
        for (isAccepted in listOf(true, false)) {
            val desk = Desk().apply { ready() }
            desk.pcs.movePointer(1, 0)
            desk.sent()
            desk.clock.now += 800
            desk.reply(isAccepted)
            assertNull(desk.pcs.view.value.controlledId)
            assertEquals(SteeringNotice.REFUSED, desk.pcs.view.value.notice)
            assertEquals(if (isAccepted) listOf(LEAVE) else nothing, desk.sent())
        }
        desk.ready()
        pcs.movePointer(1, 0)
        desk.sent()
        desk.clock.now += 799
        desk.reply()
        assertEquals("desk", view.controlledId)
    }

    @Test
    fun `latches can be released without the end of control`() {
        desk.inControl()
        repeat(2) { pcs.latch(KeyModifier.CTRL) }
        pcs.latch(KeyModifier.ALT)
        desk.sent()
        pcs.releaseLatches()
        assertEquals(listOf(NO_KEY), desk.sent())
        assertTrue(view.latches.isEmpty())
        assertEquals("desk", view.controlledId)
    }
}

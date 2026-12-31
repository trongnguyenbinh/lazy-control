package io.github.hlgaukll.lazycontrol.steering

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class SteeredTypingTest {
    private val desk = Desk()
    private val pcs = desk.pcs
    private val nothing = emptyList<String>()

    @Test
    fun `a click sends the open word first and cuts`() {
        desk.inControl()
        pcs.typed("one two", 4)
        pcs.click(MouseButton.LEFT)
        assertEquals(listOf(write("one "), write("two"), LEFT_DOWN, NO_BUTTON), desk.sent())
        assertEquals("", pcs.fieldRest("one two"))
        assertNull(pcs.fieldRest(""))
        pcs.typed("", 0)
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `movement alone does not cut, a wheel step and a key do`() {
        desk.inControl()
        pcs.typed("one ", 4)
        pcs.movePointer(5, 5)
        assertNull(pcs.fieldRest("one "))
        pcs.scroll(1, 0)
        assertEquals("", pcs.fieldRest("one "))
        pcs.typed("two ", 4)
        pcs.tap(PcKey.LEFT)
        assertEquals("", pcs.fieldRest("two "))
    }

    @Test
    fun `Enter sends the open word and then the key`() {
        desk.inControl()
        pcs.typed("yes", 0)
        pcs.typed("yes\n", 4)
        assertEquals(listOf(write("yes"), key(0x28), NO_KEY), desk.sent())
        assertEquals("yes", pcs.fieldRest("yes\n"))
        assertEquals("", pcs.fieldRest("yes"))
        pcs.typed("no", 0)
        pcs.enter()
        assertEquals(listOf(write("no"), key(0x28), NO_KEY), desk.sent())
    }

    @Test
    fun `a letter with Ctrl is a key and leaves the field, also when it is refused`() {
        desk.inControl()
        pcs.typed("one tw", 4)
        pcs.latch(KeyModifier.CTRL)
        assertEquals(listOf(write("one "), write("tw")), desk.sent())
        assertEquals("", pcs.fieldRest("one tw"))
        pcs.typed("S", 0)
        assertEquals(listOf(key(0x16, 1), NO_KEY), desk.sent())
        assertEquals("", pcs.fieldRest("S"))
        repeat(2) { pcs.latch(KeyModifier.ALT) }
        pcs.typed("0", 1)
        assertEquals("", pcs.fieldRest("0"))
        assertEquals(listOf(key(0, 4), key(0x27, 4), key(0, 4)), desk.sent())
        desk.takeBack()
        desk.pass(2_000)
        repeat(2) { pcs.latch(KeyModifier.CTRL) }
        pcs.typed("z", 1)
        assertEquals("", pcs.fieldRest("z"))
        desk.sent()
        desk.reply(false)
        assertNull(pcs.fieldRest(""))
    }

    @Test
    fun `text releases every held key before it`() {
        desk.inControl()
        repeat(2) { pcs.latch(KeyModifier.SHIFT) }
        desk.sent()
        pcs.typed("a ", 2)
        assertEquals(listOf(NO_KEY, write("a ")), desk.sent())
        assertTrue(pcs.view.value.latches.isEmpty())
    }

    @Test
    fun `text that a computer refuses stays in the field and goes with the next input`() {
        desk.ready()
        pcs.typed("one ", 4)
        pcs.click(MouseButton.LEFT)
        assertNull(pcs.fieldRest("one "))
        desk.sent()
        desk.reply(false)
        assertNull(pcs.fieldRest("one "))
        desk.pass(2_000)
        pcs.typed("one ", 4)
        assertEquals(nothing, desk.sent())
        pcs.typed("one two ", 8)
        desk.sent()
        desk.reply()
        assertEquals(listOf(write("one two ")), desk.sent())
    }

    @Test
    fun `text typed before the reply goes out after it and leaves the field then`() {
        desk.ready()
        pcs.typed("one ", 4)
        pcs.tap(PcKey.TAB)
        assertEquals(listOf(ENTER), desk.sent())
        val before = pcs.fieldCuts.value
        desk.reply()
        assertTrue(pcs.fieldCuts.value > before)
        assertEquals("", pcs.fieldRest("one "))
        assertEquals(listOf(write("one "), key(0x2B), NO_KEY), desk.sent())
    }

    @Test
    fun `while Windows drops the input nothing is written, reports go on and the text stays`() {
        desk.inControl()
        pcs.typed("one ", 4)
        desk.sent()
        desk.blocked(true)
        assertTrue(pcs.view.value.isBlocked)
        assertEquals("", pcs.fieldRest("one "))
        pcs.typed("two ", 4)
        pcs.click(MouseButton.LEFT)
        assertEquals(listOf(LEFT_DOWN, NO_BUTTON), desk.sent())
        assertNull(pcs.fieldRest("two "))
        desk.blocked(false)
        assertFalse(pcs.view.value.isBlocked)
        pcs.sendText()
        assertEquals(listOf(write("two ")), desk.sent())
    }

    @Test
    fun `a computer that cannot type gets no text`() {
        desk.pcs.connected(desk.peer)
        desk.state(typing = false)
        pcs.aim("desk")
        pcs.typed("one ", 4)
        assertEquals(nothing, desk.sent())
        assertFalse(pcs.view.value.takesText)
        pcs.tap(PcKey.TAB)
        desk.sent()
        desk.reply()
        assertEquals(listOf(key(0x2B), NO_KEY), desk.sent())
    }

    @Test
    fun `30 s without typing and the end of control cut, and a word that is open stays`() {
        desk.inControl()
        pcs.typed("one two", 4)
        desk.pass(9_000)
        pcs.press(MouseButton.LEFT)
        pcs.typed("a b", 2)
        desk.sent()
        desk.pass(29_999)
        assertNull(pcs.fieldRest("a b"))
        desk.pass(1)
        assertEquals("b", pcs.fieldRest("a b"))
        desk.takeBack()
        pcs.typed("b", 1)
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `a pasted text over 5000 units is cut and the page is told`() {
        desk.inControl()
        val text = "a".repeat(4_999) + "\uD83D\uDC4D"
        pcs.typed(text, text.length)
        assertEquals(listOf(write("a".repeat(4_999))), desk.sent())
        assertEquals(SteeringNotice.TOO_LONG, pcs.view.value.notice)
        assertEquals("", pcs.fieldRest(text))
        pcs.typed("b ", 2)
        assertEquals(null, pcs.view.value.notice)
    }

    @Test
    fun `a correction has at most 200 Backspaces`() {
        desk.inControl()
        val text = "a".repeat(200)
        pcs.typed(text, 200)
        desk.sent()
        pcs.typed("", 0)
        assertEquals(200, desk.sent().count { it == BACKSPACE })
        pcs.typed(text + "a", 201)
        desk.sent()
        assertEquals("", pcs.fieldRest(text + "a"))
        pcs.typed("", 0)
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `Backspace in the empty field is a key, and leaving the tab sends the open word and forgets it`() {
        desk.inControl()
        pcs.tap(PcKey.BACKSPACE)
        assertEquals(listOf(BACKSPACE, NO_KEY), desk.sent())
        pcs.typed("one", 0)
        assertEquals("one", pcs.fieldText)
        pcs.closeText()
        assertEquals(listOf(write("one")), desk.sent())
        assertEquals("", pcs.fieldText)
        pcs.sendText()
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `the view has no typed text`() {
        desk.inControl()
        pcs.typed("secret", 0)
        assertFalse("secret" in pcs.view.value.toString())
        assertFalse("secret" in pcs.toString())
    }

    @Test
    fun `every Enter that goes to the computer is counted, one that cannot follow the text is not`() {
        desk.pcs.connected(desk.peer)
        pcs.aim("desk")
        pcs.press(PcKey.ENTER)
        assertEquals(0, pcs.enters.value)
        desk.inControl()
        pcs.press(PcKey.ENTER)
        assertEquals(1, pcs.enters.value)
        pcs.release(PcKey.ENTER)
        pcs.enter()
        assertEquals(2, pcs.enters.value)
        pcs.typed("a\n", 2)
        assertEquals(2, pcs.enters.value)
        pcs.typed("a\n\n", 3)
        assertEquals(3, pcs.enters.value)
        desk.blocked(true)
        pcs.enter()
        assertEquals(3, pcs.enters.value)
    }

    @Test
    fun `a word that cannot go out before leaving stays and goes nowhere by itself`() {
        desk.pcs.connected(desk.peer)
        pcs.aim("desk")
        pcs.typed("one", 0)
        pcs.closeText()
        pcs.aim(null)
        assertEquals("one", pcs.fieldText)
        desk.state()
        pcs.aim("desk")
        pcs.click(MouseButton.LEFT)
        assertEquals(listOf(ENTER), desk.sent())
        desk.reply()
        assertEquals(listOf(LEFT_DOWN, NO_BUTTON), desk.sent())
        assertEquals("one", pcs.fieldText)
        pcs.openText()
        pcs.sendText()
        assertEquals(listOf(write("one")), desk.sent())
        assertEquals("", pcs.fieldRest("one"))
    }

    @Test
    fun `a word that waits for the reply while the page closes stays`() {
        desk.ready()
        pcs.typed("one", 0)
        pcs.closeText()
        pcs.aim(null)
        assertEquals("one", pcs.fieldText)
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `a word that waits for the reply while the tab closes goes, or stays after a refusal`() {
        for (isAccepted in listOf(true, false)) {
            val desk = Desk().apply { ready() }
            desk.pcs.typed("one", 0)
            desk.pcs.closeText()
            assertEquals(listOf(ENTER), desk.sent())
            desk.reply(isAccepted)
            assertEquals(if (isAccepted) listOf(write("one")) else nothing, desk.sent())
            assertEquals(if (isAccepted) "" else "one", desk.pcs.fieldText)
        }
    }

    @Test
    fun `sent text is dropped when the field goes away, the open word stays`() {
        desk.inControl()
        pcs.typed("one two", 4)
        desk.sent()
        pcs.hideText()
        assertEquals("two", pcs.fieldText)
        assertEquals(nothing, desk.sent())
        pcs.typed("x", 1)
        assertEquals("two", pcs.fieldText)
        pcs.openText()
        pcs.typed("two ", 4)
        assertEquals(listOf(write("two ")), desk.sent())
    }

    @Test
    fun `the end of control drops sent text also without a field`() {
        desk.ready()
        pcs.typed("one two", 4)
        desk.sent()
        pcs.hideText()
        desk.reply()
        assertEquals("two", pcs.fieldText)
    }

    private fun fillTextLimit() {
        desk.inControl()
        val text = "a".repeat(5_000)
        pcs.typed(text, 5_000)
        pcs.fieldRest(text)
        desk.sent()
        pcs.typed("word ", 5)
        pcs.fieldRest("word ")
        assertNull(pcs.next(desk.peer)?.message)
    }

    @Test
    fun `a word that waits for the text limit comes back when the page goes away`() {
        fillTextLimit()
        val before = pcs.fieldCuts.value
        pcs.aim(null)
        assertEquals(listOf(LEAVE), desk.sent())
        assertTrue(pcs.fieldCuts.value > before)
        assertEquals("word ", pcs.fieldRest("word ") ?: pcs.fieldText)
    }

    @Test
    fun `a word that waits for the text limit comes back into a field that is closed`() {
        fillTextLimit()
        pcs.closeText()
        pcs.aim(null)
        desk.sent()
        assertEquals("word ", pcs.fieldText)
    }

    @Test
    fun `a word that waits for the text limit does not go out once Windows drops the input`() {
        fillTextLimit()
        desk.blocked(true)
        assertEquals("word ", pcs.fieldRest("word ") ?: pcs.fieldText)
        desk.pass(2_000)
        assertEquals(nothing, desk.sent())
        desk.blocked(false)
        assertEquals(nothing, desk.sent())
        pcs.sendText()
        assertEquals(listOf(write("word ")), desk.sent())
    }

    @Test
    fun `waiting text comes back when the computer ends control or disconnects`() {
        for (end in listOf<Desk.() -> Unit>({ takeBack() }, { pcs.disconnected(peer) })) {
            val desk = Desk().apply { inControl() }
            desk.pcs.typed("word ", 5)
            desk.end()
            assertEquals("word ", desk.pcs.fieldRest("word ") ?: desk.pcs.fieldText)
        }
    }

    @Test
    fun `a password never comes back`() {
        for (end in listOf<Desk.() -> Unit>({ takeBack() }, { blocked(true) }, { pcs.disconnected(peer) })) {
            val desk = Desk().apply { inControl() }
            desk.pcs.setSecret(true)
            desk.pcs.typed("secret", 6)
            desk.end()
            assertEquals("", desk.pcs.fieldRest("secret") ?: desk.pcs.fieldText)
        }
        desk.ready()
        pcs.setSecret(true)
        pcs.typed("secret", 6)
        desk.sent()
        desk.reply(false)
        assertEquals("", pcs.fieldRest("secret") ?: pcs.fieldText)
    }

    @Test
    fun `a word that was refused stays aside while a password is typed`() {
        desk.ready()
        pcs.typed("one", 0)
        pcs.setSecret(true)
        assertEquals("", pcs.fieldText)
        desk.sent()
        desk.reply(false)
        assertEquals("", pcs.fieldRest("") ?: pcs.fieldText)
        pcs.setSecret(false)
        assertEquals("one", pcs.fieldText)
    }

    @Test
    fun `a password that was not sent goes away with its field`() {
        desk.pcs.connected(desk.peer)
        pcs.aim("desk")
        pcs.setSecret(true)
        pcs.typed("secret", 6)
        assertEquals("secret", pcs.fieldText)
        pcs.hideText()
        assertEquals("", pcs.fieldText)
    }
}

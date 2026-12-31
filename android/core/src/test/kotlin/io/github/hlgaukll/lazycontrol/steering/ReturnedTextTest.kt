package io.github.hlgaukll.lazycontrol.steering

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class ReturnedTextTest {
    private val desk = Desk()
    private val pcs = desk.pcs
    private val nothing = emptyList<String>()

    private fun wordComesBack() {
        desk.inControl()
        pcs.typed("one ", 4)
        desk.blocked(true)
        desk.blocked(false)
    }

    @Test
    fun `a letter typed before the returned word is in the field waits for it`() {
        wordComesBack()
        pcs.typed("one two ", 8)
        assertEquals(nothing, desk.sent())
        assertEquals("one two ", pcs.fieldRest("one two ") ?: pcs.fieldText)
        pcs.typed("one two x ", 10)
        assertEquals(listOf(write("one two x ")), desk.sent())
    }

    private fun fieldAfter(text: String): String {
        pcs.typed(text, text.length)
        return pcs.fieldRest(text) ?: pcs.fieldText
    }

    @Test
    fun `a word that the keyboard corrects before it is back is in the field once`() {
        desk.inControl()
        pcs.typed("teh", 3)
        desk.blocked(true)
        assertEquals("the ", fieldAfter("the "))
        desk.blocked(false)
        assertEquals(nothing, desk.sent())
        pcs.sendText()
        assertEquals(listOf(write("the ")), desk.sent())
        assertEquals("", pcs.fieldRest("the "))
    }

    @Test
    fun `a returned word that the keyboard deletes before it is back stays deleted`() {
        desk.inControl()
        pcs.typed("teh", 3)
        desk.blocked(true)
        assertEquals("", fieldAfter(""))
        desk.blocked(false)
        pcs.sendText()
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `text that arrived before the corrected word is not in the field again`() {
        desk.inControl()
        pcs.typed("one ", 4)
        assertEquals(listOf(write("one ")), desk.sent())
        pcs.typed("one teh", 7)
        desk.blocked(true)
        assertEquals("the ", fieldAfter("one the "))
    }

    @Test
    fun `a corrected word stands behind returned text that had left the field`() {
        desk.inControl()
        pcs.typed("one ", 4)
        pcs.click(MouseButton.LEFT)
        assertEquals("", pcs.fieldRest("one "))
        pcs.typed("teh", 3)
        desk.blocked(true)
        assertEquals("one the ", fieldAfter("the "))
    }

    @Test
    fun `a word corrected after a click and then returned is in the field as it was corrected`() {
        desk.inControl()
        pcs.typed("teh", 3)
        pcs.click(MouseButton.LEFT)
        pcs.typed("the ", 4)
        desk.blocked(true)
        assertEquals("the ", fieldAfter("the "))
    }

    @Test
    fun `a word that is deleted and typed again after a click comes back although the same word arrived before`() {
        desk.inControl()
        pcs.typed("one two", 7)
        pcs.click(MouseButton.LEFT)
        pcs.typed("one ", 4)
        assertEquals(listOf(write("one two"), LEFT_DOWN, NO_BUTTON), desk.sent())
        pcs.typed("one two", 7)
        desk.blocked(true)
        assertEquals("two", fieldAfter("one two"))
    }

    @Test
    fun `a corrected word that the PC refused waits in the field`() {
        desk.ready()
        pcs.typed("teh", 3)
        assertEquals(listOf(ENTER), desk.sent())
        desk.reply(false)
        assertEquals("the ", fieldAfter("the "))
        assertEquals(nothing, desk.sent())
    }

    @Test
    fun `a word that comes back after the user chose another PC is neither lost nor sent by itself`() {
        val other = FakeSteeredPeer("other")
        desk.inControl()
        pcs.connected(other)
        desk.state(from = other)
        pcs.typed("one ", 4)
        pcs.click(MouseButton.LEFT)
        assertEquals("", pcs.fieldRest("one "))
        pcs.aim("other")
        pcs.typed("two ", 4)
        assertEquals(listOf(ENTER), desk.sent(other))
        desk.reply(from = other)
        assertEquals(listOf(write("two ")), desk.sent(other))
        pcs.disconnected(desk.peer)
        assertEquals("one three", fieldAfter("two three"))
        assertEquals(nothing, desk.sent(other))
        pcs.sendText()
        assertEquals(listOf(write("one three")), desk.sent(other))
    }

    @Test
    fun `a click before the returned word is in the field sends no text, and all of it goes in order afterwards`() {
        wordComesBack()
        pcs.typed("one two", 4)
        pcs.click(MouseButton.LEFT)
        assertEquals(listOf(LEFT_DOWN, NO_BUTTON), desk.sent())
        assertEquals("one two", pcs.fieldRest("one two") ?: pcs.fieldText)
        pcs.sendText()
        assertEquals(listOf(write("one two")), desk.sent())
        assertEquals("", pcs.fieldRest("one two"))
    }

    @Test
    fun `Enter before the returned word is in the field keeps the word and its order`() {
        wordComesBack()
        pcs.typed("one two", 4)
        pcs.typed("one two\n", 8)
        assertEquals(listOf(key(0x28), NO_KEY), desk.sent())
        assertEquals("one two", pcs.fieldRest("one two\n"))
        assertEquals("one two", pcs.fieldRest("one two") ?: pcs.fieldText)
        pcs.sendText()
        assertEquals(listOf(write("one two")), desk.sent())
    }

    private fun wordWaitsBehindLeaving() {
        desk.inControl()
        desk.clock.now += 1_900
        val text = "a".repeat(5_000)
        pcs.typed(text, 5_000)
        pcs.fieldRest(text)
        desk.sent()
        pcs.typed("one ", 4)
        pcs.fieldRest("one ")
        pcs.aim(null)
        pcs.aim("desk")
        desk.clock.now += 200
    }

    @Test
    fun `text of the next control does not overtake a word that leaving gives back`() {
        wordWaitsBehindLeaving()
        pcs.typed("one two ", 8)
        assertEquals(listOf(LEAVE, ENTER), desk.sent())
        desk.reply()
        assertEquals("one two ", pcs.fieldRest("one two ") ?: pcs.fieldText)
        assertEquals(nothing, desk.sent())
        pcs.sendText()
        assertEquals(listOf(write("one two ")), desk.sent())
        assertEquals("", pcs.fieldRest("one two "))
    }

    @Test
    fun `a password behind a word that leaving gives back still goes, and the word stays aside`() {
        wordWaitsBehindLeaving()
        pcs.setSecret(true)
        pcs.typed("secret", 6)
        assertEquals(listOf(LEAVE, ENTER), desk.sent())
        desk.reply()
        assertEquals(listOf(write("secret")), desk.sent())
        assertEquals("secret", pcs.fieldRest("secret") ?: pcs.fieldText)
        pcs.setSecret(false)
        assertEquals("one ", pcs.fieldText)
    }

    @Test
    fun `a password is never mixed with a word that has not reached the field`() {
        wordComesBack()
        pcs.setSecret(true)
        assertEquals("", pcs.fieldRest("") ?: pcs.fieldText)
        pcs.typed("secret", 6)
        assertEquals(listOf(write("secret")), desk.sent())
        pcs.typed("secrets", 7)
        desk.blocked(true)
        assertEquals("", pcs.fieldRest("secrets") ?: pcs.fieldText)
        desk.blocked(false)
        pcs.setSecret(false)
        assertEquals("one ", pcs.fieldText)
        pcs.sendText()
        assertEquals(listOf(write("one ")), desk.sent())
    }

    @Test
    fun `a correction that is blocked deletes nothing later, and only its new letters stay`() {
        desk.inControl()
        pcs.typed("hello", 5)
        assertEquals(listOf(write("hello")), desk.sent())
        pcs.typed("help", 4)
        desk.blocked(true)
        assertEquals("p", pcs.fieldRest("help"))
        desk.blocked(false)
        pcs.sendText()
        assertEquals(listOf(NO_KEY, NO_KEY, write("p")), desk.sent())
    }

    @Test
    fun `a correction that waits for a limit is finished when nothing blocks it`() {
        desk.inControl()
        pcs.typed("hello", 5)
        desk.sent()
        repeat(500) { pcs.click(MouseButton.LEFT) }
        pcs.fieldRest("hello")
        pcs.typed("hello", 5)
        pcs.typed("help", 4)
        val sent = desk.sent()
        assertEquals(listOf(write("hello"), BACKSPACE, NO_KEY, BACKSPACE, NO_KEY, write("p")), sent.takeLast(6))
    }
}

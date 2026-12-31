package io.github.hlgaukll.lazycontrol.steering

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class TypedTextTest {
    private val typed = TypedText()

    private fun type(text: String, finished: Int = text.length): Pair<Int, String> {
        typed.changed(text, finished)
        return typed.next(isWhole = false).let { it.backspaces to it.text }
    }

    @Test
    fun `an emoji of several parts and a flag are one character each`() {
        val family = "\uD83D\uDC68\u200D\uD83D\uDC69\u200D\uD83D\uDC67"
        val flag = "\uD83C\uDDFB\uD83C\uDDF3"
        assertEquals(0 to "$family$flag", type("$family$flag"))
        assertEquals(1 to "", type(family))
        assertEquals(1 to "", type(""))
    }

    @Test
    fun `a sign that joins the last character replaces the whole character`() {
        type("ok \uD83D\uDC4D")
        assertEquals(1 to "\uD83D\uDC4D\uD83C\uDFFD", type("ok \uD83D\uDC4D\uD83C\uDFFD"))
        assertEquals(1 to "\uD83D\uDC4D", type("ok \uD83D\uDC4D"))
    }

    @Test
    fun `line ends, control characters and halves of pairs are cleaned`() {
        assertEquals(0 to "a\nb\nc\td", type("a\r\nb\rc\td\u0007\uD83D"))
    }

    @Test
    fun `from 150 units on the end of a word cuts, above 200 anything does`() {
        type("a".repeat(148) + " ")
        assertFalse(typed.mustCut)
        type("a".repeat(148) + " b")
        assertFalse(typed.mustCut)
        type("a".repeat(148) + " b ")
        assertTrue(typed.mustCut)
        typed.clear()
        type("a".repeat(200))
        assertFalse(typed.mustCut)
        type("a".repeat(201))
        assertTrue(typed.mustCut)
    }

    @Test
    fun `a cut keeps what was not sent and forgets the rest`() {
        type("one two", 4)
        typed.cut()
        assertEquals("two", typed.rest("one two"))
        assertNull(typed.rest("two"))
        assertEquals(0 to "", type("two"))
        assertEquals(0 to "two ", type("two "))
    }

    @Test
    fun `a change between the cut and the emptying of the field counts from the cut`() {
        type("one ")
        typed.cut()
        assertEquals(0 to "two ", type("one two "))
        assertEquals("two ", typed.rest("one two "))
        assertEquals(1 to "", type("two"))
    }

    @Test
    fun `text taken back before the field was emptied deletes nothing and sends nothing twice`() {
        type("one ")
        typed.cut()
        assertEquals(0 to "", type("on"))
        assertEquals("", typed.rest("on"))
    }

    @Test
    fun `sent text is remembered after a cut only until the field was asked, also when the user has emptied it`() {
        type("one ")
        typed.cut()
        type("")
        assertTrue(typed.hasGone)
        assertNull(typed.rest(""))
        assertFalse(typed.hasGone)
    }

    @Test
    fun `a second text that returns is kept after a first one that covered all that was sent`() {
        type("b")
        typed.next(true)
        typed.cut()
        type("")
        typed.giveBack("xb")
        typed.giveBack("b")
        assertEquals("xb", typed.rest(""))
    }

    @Test
    fun `text that a computer refused counts as not sent, what was sent before stays sent`() {
        type("one ")
        typed.cut()
        type("one two ")
        typed.cut()
        typed.giveBack("two ")
        assertEquals("two ", typed.rest("one two "))
        assertEquals(0 to "", type("two "))
        assertEquals("two ", typed.next(isWhole = true).text)
    }

    @Test
    fun `only a single line feed at the end is the Enter key`() {
        type("abc")
        assertTrue(typed.isEnter("abc\n"))
        assertFalse(typed.isEnter("abcd\n"))
        assertFalse(typed.isEnter("abc\n\n"))
        assertFalse(typed.isEnter("ab\nc"))
    }

    @Test
    fun `nothing that can be logged has the text`() {
        type("secret ")
        typed.changed("secret word", 7)
        assertFalse("secret" in typed.toString())
        assertFalse("word" in typed.next(isWhole = true).toString())
    }

    @Test
    fun `a sign that joined a character from before the cut is never deleted with it`() {
        type("\uD83D\uDC4D")
        typed.cut()
        assertEquals(0 to "\uD83C\uDFFD", type("\uD83D\uDC4D\uD83C\uDFFD"))
        assertEquals("\uD83C\uDFFD", typed.rest("\uD83D\uDC4D\uD83C\uDFFD"))
        typed.clear()
        type("\uD83C\uDFFDab")
        assertEquals(2 to "", type(""))
        type("\u0301")
        assertEquals(0 to "", type(""))
    }

    @Test
    fun `text that comes back stands before the field and is not sent by itself`() {
        type("one two ")
        typed.cut()
        typed.giveBack("two ")
        assertEquals("two x", typed.rest("one two x"))
        assertEquals(0 to "", type("two x"))
        assertEquals(0 to "two xy", type("two xy"))
    }
}

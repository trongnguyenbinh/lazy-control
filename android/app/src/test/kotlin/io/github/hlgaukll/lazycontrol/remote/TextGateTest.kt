package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.Field
import io.github.hlgaukll.lazycontrol.control.FieldKind
import io.github.hlgaukll.lazycontrol.control.KeyPress
import io.github.hlgaukll.lazycontrol.control.WordChange
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class TextGateTest {
    private val waiting = ArrayDeque<() -> Unit>()
    private val typed = mutableListOf<String>()
    private var now = 0L
    private var lost = 0
    private var before: String? = null
    private var readTime = 0L
    private var reads = 0
    private val gate = TextGate(waiting::addLast, { now }) { lost++ }
    private val field = object : TextStage {
        override fun tellField() = Unit

        override fun textBeforeCursor(length: Int): String? {
            reads++
            now += readTime
            return before
        }

        override fun commit(text: String) {
            typed += text
        }

        override fun deleteBefore(length: Int) {
            typed += "delete $length"
        }

        override fun press(key: KeyPress) {
            typed += "key ${key.keyCode}"
        }

        override fun performAction() {
            typed += "action"
        }
    }

    private val plain = Field(FieldKind.TEXT, false)
    private val change = WordChange(word = "viet", removed = 2, text = "ệt", typed = "j")

    private fun settle() {
        while (waiting.isNotEmpty()) waiting.removeFirst()()
    }

    @Test
    fun `nothing is typed inside the call, and the order is kept`() {
        gate.open(field)
        before = "viet"
        gate.replace(change)
        gate.commit("a")
        gate.press(KeyPress(66, false, false, false, false))
        gate.performAction()
        assertEquals(emptyList<String>(), typed)
        assertEquals(0, reads)
        settle()
        assertEquals(listOf("delete 2", "ệt", "a", "key 66", "action"), typed)
        assertEquals(0, lost)
    }

    @Test
    fun `what was meant for a field does not reach the next one`() {
        gate.open(field)
        gate.commit("a")
        gate.inputChanged(plain, isRestart = false)
        gate.commit("b")
        settle()
        assertEquals(listOf("b"), typed)
    }

    @Test
    fun `a restart of the same field drops nothing`() {
        gate.open(field)
        gate.inputChanged(plain, isRestart = false)
        gate.commit("a")
        gate.inputChanged(Field(FieldKind.TEXT, false), isRestart = true)
        settle()
        assertEquals(listOf("a"), typed)
    }

    @Test
    fun `a restart as another kind of field, with another action or as no field drops what was meant before`() {
        gate.open(field)
        for (next in listOf(Field(FieldKind.PLAIN, false), Field(FieldKind.TEXT, true), null)) {
            gate.inputChanged(plain, isRestart = false)
            gate.commit("a")
            gate.inputChanged(next, isRestart = true)
            settle()
            assertEquals(emptyList<String>(), typed, next.toString())
        }
    }

    @Test
    fun `when something else stands before the cursor nothing is deleted and the key stays a letter`() {
        gate.open(field)
        for (found in listOf("vier", "Viet", "", null)) {
            typed.clear()
            lost = 0
            before = found
            gate.replace(change)
            assertEquals(0, lost)
            settle()
            assertEquals(listOf("j"), typed, found)
            assertEquals(1, lost, found)
        }
    }

    @Test
    fun `after a slow answer the field is not read again until another input starts`() {
        gate.open(field)
        readTime = 500
        gate.replace(change)
        gate.replace(change)
        settle()
        assertEquals(1, reads)
        assertEquals(listOf("j", "j"), typed)
        assertEquals(2, lost)
        gate.inputChanged(plain, isRestart = false)
        readTime = 499
        before = "viet"
        gate.replace(change)
        gate.replace(change)
        settle()
        assertEquals(3, reads)
        assertEquals(2, lost)
    }

    @Test
    fun `only a change of a word reads the field`() {
        gate.open(field)
        gate.commit("a")
        gate.press(KeyPress(67, false, false, false, false))
        gate.performAction()
        settle()
        assertEquals(0, reads)
    }

    @Test
    fun `without the service nothing is typed, also later`() {
        gate.commit("a")
        settle()
        gate.open(field)
        gate.commit("b")
        gate.close()
        settle()
        gate.open(field)
        settle()
        assertEquals(emptyList<String>(), typed)
    }
}

package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.FieldKind
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Test

class EditorTest {
    private fun kindOf(inputType: Int) = Editor(inputType).field.kind

    private fun actionOf(imeOptions: Int, ownAction: Int? = null) = Editor(1, imeOptions, ownAction).action

    @Test
    fun `text, a message and the address bar of a browser are text`() {
        for (type in listOf(0x1, 0x11, 0x41, 0x20001)) assertEquals(FieldKind.TEXT, kindOf(type), type.toString(16))
    }

    @Test
    fun `passwords, numbers, phone numbers, times and mail addresses count as passwords, which have no Telex`() {
        val types = listOf(0x81, 0x91, 0xE1, 0x80081, 0x12, 0x2, 0x82, 0x1002, 0x3, 0x4, 0x14, 0x21, 0xD1, 0x80021)
        for (type in types) assertEquals(FieldKind.PLAIN, kindOf(type), type.toString(16))
    }

    @Test
    fun `only the empty type takes nothing but keys`() {
        assertEquals(FieldKind.KEYS_ONLY, kindOf(0))
        assertEquals(FieldKind.TEXT, kindOf(0x20000))
    }

    @Test
    fun `Enter performs the action that the field names`() {
        assertEquals(3, actionOf(3))
        assertEquals(6, actionOf(0x2000006))
        assertEquals(true, Editor(1, 3).field.hasAction)
    }

    @Test
    fun `Enter has no action when the field names none or keeps Enter`() {
        assertNull(actionOf(0))
        assertNull(actionOf(1))
        assertNull(actionOf(0x40000004))
        assertNull(actionOf(0x40000000, 77))
        assertEquals(false, Editor(1, 0x40000004).field.hasAction)
    }

    @Test
    fun `an action of the app itself comes before the usual one`() {
        assertEquals(77, actionOf(3, 77))
        assertEquals(77, actionOf(0, 77))
    }
}

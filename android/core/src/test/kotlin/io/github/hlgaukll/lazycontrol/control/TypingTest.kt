package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class TypingTest {
    private class Desk(override val id: String) : ControlPeer {
        val sent = mutableListOf<Message>()
        override val name = "Desk"
        override val isAllowed = true

        override fun post(message: Message) {
            sent += message
        }

        override fun setControl(isOn: Boolean) = Unit

        fun states() = sent.filter { it.type == MessageType.CONTROL_STATE }.map { it.content.decodeToString() }
    }

    private inner class Editor : TextPlayer {
        val log = mutableListOf<String>()
        var text = ""
        var at = 0

        override fun commit(text: String) {
            log += "+$text"
            this.text = this.text.take(at) + text + this.text.drop(at)
            at += text.length
        }

        override fun replace(change: WordChange) {
            if (!text.take(at).endsWith(change.word)) {
                log += "lost"
                return commit(change.typed)
            }
            log += "-${change.removed}"
            text = text.take(at - change.removed) + text.drop(at)
            at -= change.removed
            commit(change.text)
        }

        override fun press(key: KeyPress) {
            val held = listOf("shift" to key.hasShift, "ctrl" to key.hasCtrl, "alt" to key.hasAlt, "caps" to key.hasCapsLock)
            log += (held.filter { it.second }.map { it.first } + key.keyCode.toString()).joinToString(" ")
            if (key.keyCode == 67 && at > 0) {
                text = text.take(at - 1) + text.drop(at)
                at--
            }
        }

        override fun performAction() {
            log += "action"
        }
    }

    private val gestures = mutableListOf<Gesture>()
    private var now = 10_000L
    private val editor = Editor()
    private val device = ControlledDevice({ gestures += it }, { now }, editor)
    private val desk = Desk("a")
    private val plainText = Field(FieldKind.TEXT, hasAction = false)

    @Test
    fun `typing is told only while it is possible and control is allowed`() {
        device.connected(desk)
        device.typingChanged(true)
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        device.typingChanged(false)
        device.typingChanged(true)
        device.lockChanged(true)
        device.serviceStopped()
        val expected = listOf("off" to false, "ready" to true, "ready" to false, "ready" to true, "locked" to true, "off" to false)
        assertEquals(expected.map { (state, typing) -> """{"state":"$state","typing":$typing}""" }, desk.states())
        device.lockChanged(false)
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        assertEquals("""{"state":"ready","typing":false}""", desk.states().last())
    }

    @Test
    fun `a device without a text player never types`() {
        val other = ControlledDevice({ }, { now })
        other.connected(desk)
        other.typingChanged(true)
        other.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        assertEquals("""{"state":"ready","typing":false}""", desk.states().last())
    }

    @Test
    fun `keys give the characters of the US layout`() {
        start(telex = false)
        "4567890-=[]\\;'`,./ abz".forEach { type(it.toString()) }
        "$%^&*()_+{}|:\"~<>?ABZ!@#".forEach { type(it.toString()) }
        assertEquals("4567890-=[]\\;'`,./ abz$%^&*()_+{}|:\"~<>?ABZ!@#", editor.text)
        editor.text = ""
        editor.at = 0
        (0x54..0x57).forEach { tap(it) }
        (0x59..0x63).forEach { tap(it) }
        tap(0x64)
        tap(0x32, SHIFT)
        assertEquals("/*-+1234567890.\\|", editor.text)
    }

    @Test
    fun `caps lock turns letters only and shift turns them back`() {
        start(telex = false)
        tap(CAPS)
        type("a1")
        tap(A, SHIFT)
        tap(A, 0x20)
        tap(CAPS)
        type("a")
        tap(CAPS)
        leave()
        enter()
        type("a")
        assertEquals("A1aaaa", editor.text)
    }

    @Test
    fun `Telex writes into the field`() {
        start()
        type("Tieengs Vieetj dduowcj gox ddungs.")
        assertEquals("Tiếng Việt được gõ đúng.", editor.text)
    }

    @Test
    fun `Telex can be turned off and forgets the word`() {
        start()
        type("a")
        device.telexChanged(false)
        type("as")
        device.telexChanged(true)
        type("s")
        assertEquals("aass", editor.text)
    }

    @Test
    fun `a password and a field for keys get no Telex`() {
        start()
        device.fieldChanged(Field(FieldKind.PLAIN, hasAction = false))
        type("As")
        assertEquals(listOf("+A", "+s"), editor.log)
        editor.log.clear()
        device.fieldChanged(Field(FieldKind.KEYS_ONLY, hasAction = true))
        type("aS1!")
        tap(CAPS)
        type("a")
        tap(ENTER)
        assertEquals(listOf("29", "shift 47", "8", "shift 8", "caps 29", "caps 66"), editor.log)
    }

    @Test
    fun `without a field nothing is typed`() {
        start()
        device.fieldChanged(null)
        type("as")
        tap(ENTER)
        write("text")
        device.fieldChanged(plainText)
        type("s")
        assertEquals(listOf("+s"), editor.log)
    }

    @Test
    fun `keys without a character go as key events`() {
        start()
        val codes = mapOf(
            0x28 to 66, 0x2A to 67, 0x2B to 61, 0x4A to 122, 0x4B to 92, 0x4C to 112, 0x4D to 123, 0x4E to 93, 0x4F to 22, 0x50 to 21, 0x51 to 20,
            0x52 to 19, 0x49 to 124, 0x58 to 160, 0x3A to 131, 0x45 to 142
        )
        codes.keys.forEach { tap(it) }
        tap(A, 0x01)
        tap(0x06, 0x10)
        tap(0x1D, 0x03)
        tap(0x50, 0x04)
        tap(0x4F, SHIFT)
        tap(0x65)
        assertEquals(codes.values.map { it.toString() } + listOf("ctrl 29", "ctrl 31", "shift ctrl 54", "alt 21", "shift 22"), editor.log)
    }

    @Test
    fun `Enter performs the action that a field names`() {
        start()
        device.fieldChanged(plainText.copy(hasAction = true))
        tap(ENTER)
        tap(0x58)
        tap(ENTER, SHIFT)
        tap(ENTER, 0x01)
        assertEquals(listOf("action", "action", "shift 66", "ctrl 66"), editor.log)
        editor.log.clear()
        keys(0, ENTER)
        now += 500
        device.repeatDue()
        assertEquals(listOf("action"), editor.log)
    }

    @Test
    fun `the word is forgotten and the text stays`() {
        val ends = listOf<Pair<String, () -> Unit>>(
            "space" to { type(" ") }, "digit" to { type("1") }, "sign" to { type(",") }, "Enter" to { tap(ENTER) }, "Tab" to { tap(0x2B) },
            "cursor" to { tap(0x50) }, "Ctrl" to { tap(0x06, 0x01) }, "click" to { click() }, "swipe" to { wheel() },
            "field" to { device.fieldChanged(plainText) }, "no field" to { device.fieldChanged(null); device.fieldChanged(plainText) },
            "write" to { write("x") }, "touch" to { click(GestureResult.CANCELLED); now += 1_000 }, "Back" to { tap(0x29); finish() },
            "end" to { leave(); enter() }, "lost word" to { device.wordLost() }, "other field" to { device.fieldChanged(plainText.copy(hasAction = true), isRestart = true) }
        )
        ends.forEach { (name, end) ->
            start()
            device.fieldChanged(plainText)
            type("a")
            end()
            editor.log.clear()
            type("s")
            assertEquals(listOf("+s"), editor.log, name)
            leave()
        }
    }

    @Test
    fun `volume keys keep the word`() {
        start()
        type("a")
        send(MessageType.REPORT, "03e900".hexToByteArray())
        finish()
        type("s")
        assertEquals("á", editor.text)
    }

    @Test
    fun `Backspace goes as a key and takes the letter from the word`() {
        start()
        type("toans")
        tap(BACKSPACE)
        type("n")
        assertEquals("toán", editor.text)
        repeat(4) { tap(BACKSPACE) }
        type("s")
        assertEquals("s", editor.text)
        assertEquals("67", editor.log[editor.log.size - 2])
        tap(BACKSPACE, 0x01)
        type("a")
        assertEquals("+a", editor.log.last())
    }

    @Test
    fun `a field for numbers gets characters without Telex`() {
        start()
        device.fieldChanged(Field(FieldKind.PLAIN, hasAction = true))
        type("1as")
        tap(ENTER)
        assertEquals(listOf("+1", "+a", "+s", "action"), editor.log)
    }

    @Test
    fun `a change names the whole word, what goes and the key`() {
        val changes = mutableListOf<List<Any>>()
        val player = object : TextPlayer by editor {
            override fun replace(change: WordChange) {
                changes += listOf(change.word, change.removed, change.text, change.typed)
            }
        }
        val other = ControlledDevice({ gestures += it }, { now }, player)
        other.connected(desk)
        other.telexChanged(true)
        other.typingChanged(true)
        other.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        other.fieldChanged(plainText)
        other.received(desk, Message(MessageType.ENTER, """{"fraction":0.5}""".encodeToByteArray()))
        listOf("17", "08", "08", "17", "0d").forEach { usage ->
            val modifiers = if (usage == "0d") "02" else "00"
            other.received(desk, Message(MessageType.REPORT, "01${modifiers}00${usage}0000000000".hexToByteArray()))
            other.received(desk, Message(MessageType.REPORT, ByteArray(9).also { it[0] = 1 }))
        }
        assertEquals(listOf(listOf("te", 1, "ê", "e"), listOf("têt", 2, "ệt", "J")), changes)
        assertEquals("tet", editor.text)
    }

    @Test
    fun `a word that is not in the field gets the key and is forgotten`() {
        start()
        type("toa")
        editor.at = 1
        type("s")
        assertEquals("tsoa", editor.text)
        assertEquals(listOf("lost", "+s"), editor.log.takeLast(2))
        device.wordLost()
        type("as")
        assertEquals("tsáoa", editor.text)
    }

    @Test
    fun `a restart of the same field keeps the word`() {
        start()
        type("a")
        device.fieldChanged(plainText, isRestart = true)
        type("s")
        assertEquals("á", editor.text)
        device.fieldChanged(null, isRestart = true)
        device.fieldChanged(plainText, isRestart = true)
        type("s")
        assertEquals(listOf("-1", "+á", "+s"), editor.log.takeLast(3))
    }

    @Test
    fun `text sent within a second of a touch is dropped`() {
        start()
        click(GestureResult.CANCELLED)
        now += 999
        write("early")
        now += 1
        write("late")
        assertEquals(listOf("+late"), editor.log)
    }

    @Test
    fun `any later key and the Windows key end the repeat`() {
        val later = listOf(
            "Esc" to { keys(0, A, 0x29) }, "Caps Lock" to { keys(0, A, CAPS) }, "Alt and Tab" to { keys(0x04, A, 0x2B) },
            "Windows" to { keys(0x08, A) }, "unknown" to { keys(0, A, 0x65) }
        )
        later.forEach { (name, press) ->
            start()
            keys(0, A)
            press()
            finish()
            editor.log.clear()
            now += 5_000
            device.repeatDue()
            assertTrue(editor.log.isEmpty(), name)
            leave()
        }
        start()
        keys(0, A)
        keys(SHIFT, A)
        now += 500
        device.repeatDue()
        assertEquals(2, editor.log.count { it == "+a" })
    }

    @Test
    fun `a held key repeats until it is released`() {
        start()
        keys(0, A)
        now += 499
        device.repeatDue()
        assertEquals("a", editor.text)
        now += 1
        device.repeatDue()
        device.repeatDue()
        assertEquals("aa", editor.text)
        now += 50
        device.repeatDue()
        assertEquals("aaa", editor.text)
        keys(0, A, 0x05)
        now += 500
        device.repeatDue()
        assertEquals("aaabb", editor.text)
        keys(0, A)
        now += 500
        device.repeatDue()
        assertEquals("aaabb", editor.text)
    }

    @Test
    fun `a held key does not pile up behind a gesture`() {
        start()
        keys(0, A)
        mouse(1)
        mouse(0)
        repeat(20) {
            now += 500
            device.repeatDue()
        }
        finish()
        finish()
        assertEquals("a", editor.text)
        now += 50
        device.repeatDue()
        assertEquals("aa", editor.text)
    }

    @Test
    fun `repeating ends with control, a touch, a stop and without typing`() {
        val ends = listOf<() -> Unit>(
            { leave() }, { device.stop() }, { device.typingChanged(false) }, { device.serviceStopped() },
            { click(GestureResult.CANCELLED); now += 1_000 }
        )
        ends.forEach { end ->
            start()
            keys(0, A)
            end()
            editor.log.clear()
            now += 5_000
            device.repeatDue()
            assertTrue(editor.log.isEmpty())
            leave()
            device.typingChanged(false)
        }
    }

    @Test
    fun `a key pressed during the pause types nothing, also later`() {
        start()
        click(GestureResult.CANCELLED)
        keys(0, A)
        now += 1_000
        device.repeatDue()
        keys(0, A)
        assertTrue(editor.log.isEmpty())
        keys(0)
        keys(0, A)
        assertEquals(listOf("+a"), editor.log)
    }

    @Test
    fun `keys and text wait for the click before them`() {
        start()
        mouse(1)
        mouse(0)
        type("a")
        write("text")
        type("b")
        assertTrue(editor.log.isEmpty())
        finish()
        assertTrue(editor.log.isEmpty())
        finish()
        assertEquals(listOf("+a", "+text", "+b"), editor.log)
    }

    @Test
    fun `text that waits is dropped at the end of control`() {
        start()
        mouse(1)
        write("text")
        leave()
        finish()
        assertTrue(editor.log.isEmpty())
    }

    @Test
    fun `text comes only from the one that controls and while typing is possible`() {
        start()
        val other = Desk("b")
        device.connected(other)
        device.received(other, Message(MessageType.WRITE, "x".encodeToByteArray()))
        device.typingChanged(false)
        write("x")
        type("a")
        device.typingChanged(true)
        leave()
        write("x")
        assertTrue(editor.log.isEmpty())
        enter()
        write("Chào\n\tbạn")
        assertEquals(listOf("+Chào\n\tbạn"), editor.log)
    }

    @Test
    fun `more text than fits takes control back`() {
        start()
        mouse(1)
        repeat(256) { write("x") }
        assertFalse(desk.sent.any { it.type == MessageType.TAKE_BACK })
        write("x")
        assertTrue(desk.sent.any { it.type == MessageType.TAKE_BACK })
        assertTrue(editor.log.isEmpty())
    }

    @Test
    fun `keys for the device and with the Windows key are not typed`() {
        start()
        tap(0x29)
        finish()
        tap(0x2B, 0x04)
        finish()
        tap(0x08, 0x08)
        finish()
        assertTrue(editor.log.isEmpty())
        val actions = gestures.filterIsInstance<Gesture.Action>().map { it.action }
        assertEquals(listOf(DeviceAction.BACK, DeviceAction.RECENT_APPS, DeviceAction.HOME), actions)
    }

    @Test
    fun `nothing that is typed shows in a text for people`() {
        assertEquals("KeyPress", KeyPress(29, hasShift = false, hasCtrl = false, hasAlt = false, hasCapsLock = false).toString())
        val report = InputReport.read("0102000400000000".hexToByteArray() + 0)
        assertEquals("Keyboard", report.toString())
        val change = WordChange("secret", 1, "secret", "secret")
        assertEquals("WordChange", change.toString())
        val steps = listOf(TypingStep.Text("secret"), TypingStep.Stroke(Keystroke(4, Key.of(4)!!, KeyPress(29, false, false, false, false))))
        steps.forEach { assertFalse("secret" in "$it" || "29" in it.toString().substringBefore('@')) }
    }

    private fun start(telex: Boolean = true) {
        device.connected(desk)
        device.telexChanged(telex)
        device.allowAgain()
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        device.typingChanged(true)
        device.fieldChanged(plainText)
        enter()
    }

    private fun enter() = send(MessageType.ENTER, """{"fraction":0.5}""".encodeToByteArray())

    private fun leave() = send(MessageType.LEAVE)

    private fun write(text: String) = send(MessageType.WRITE, text.encodeToByteArray())

    private fun mouse(buttons: Int, wheel: Int = 0) = send(MessageType.REPORT, byteArrayOf(2, buttons.toByte(), 0, 0, 0, 0, wheel.toByte(), 0))

    private fun click(result: GestureResult = GestureResult.COMPLETED) {
        mouse(1)
        mouse(0)
        finish(result)
        finish()
    }

    private fun wheel() {
        mouse(0, 1)
        finish()
    }

    private fun finish(result: GestureResult = GestureResult.COMPLETED) {
        gestures.lastOrNull()?.let { device.played(it.id, result) }
    }

    private fun type(text: String) = text.forEach { char ->
        val usage = (0..0x38).first { Key.of(it)?.plain == char || Key.of(it)?.shifted == char }
        tap(usage, if (Key.of(usage)?.plain == char) 0 else SHIFT)
    }

    private fun tap(usage: Int, modifiers: Int = 0) {
        keys(modifiers, usage)
        keys(0)
    }

    private fun keys(modifiers: Int, vararg usages: Int) =
        send(MessageType.REPORT, byteArrayOf(1, modifiers.toByte(), 0) + ByteArray(6) { usages.getOrElse(it) { 0 }.toByte() })

    private fun send(type: MessageType, content: ByteArray = ByteArray(0)) = device.received(desk, Message(type, content))

    private companion object {
        const val A = 0x04
        const val ENTER = 0x28
        const val BACKSPACE = 0x2A
        const val CAPS = 0x39
        const val SHIFT = 0x02
    }
}

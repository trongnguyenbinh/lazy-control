package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import kotlin.random.Random
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class TelexFieldTest {
    private class Desk : ControlPeer {
        override val id = "a"
        override val name = "Desk"
        override val isAllowed = true

        override fun post(message: Message) = Unit

        override fun setControl(isOn: Boolean) = Unit
    }

    private class Box(private val limit: Int = Int.MAX_VALUE, private val refused: String = "") {
        private var letters = emptyList<Pair<Char, Boolean>>()
        private var anchor = 0
        private var head = 0
        private val start get() = minOf(anchor, head)
        private val end get() = maxOf(anchor, head)

        val text get() = letters.map { it.first }.joinToString("")
        val foreign get() = letters.filter { it.second }.map { it.first }.joinToString("")
        val size get() = letters.size
        val cursor get() = head

        fun select(from: Int, to: Int) {
            anchor = from.coerceIn(0, size)
            head = to.coerceIn(0, size)
        }

        fun insert(text: String, isForeign: Boolean = false) {
            val kept = text.filter { it !in refused }.take(limit - (size - (end - start)))
            letters = letters.take(start) + kept.map { it to isForeign } + letters.drop(end)
            (start + kept.length).let { select(it, it) }
        }

        fun before(count: Int) = text.substring(0, start).takeLast(count)

        fun removeBefore(count: Int) {
            val from = start - count
            letters = letters.take(from) + letters.drop(start)
            select(anchor - count, head - count)
        }

        fun press(key: KeyPress) {
            when (key.keyCode) {
                66, 61 -> insert(" ")
                67 -> if (start != end) insert("") else if (start > 0) removeBefore(1)
                21 -> (head - 1).let { select(it, it) }
                22 -> (head + 1).let { select(it, it) }
            }
        }
    }

    private class Run(seed: Int, private val box: Box, private val isLate: Boolean, private val hasUser: Boolean) {
        private val random = Random(seed)
        private val desk = Desk()
        private val gestures = ArrayDeque<Gesture>()
        private val field = ArrayDeque<() -> Unit>()
        private val main = ArrayDeque<() -> Unit>()
        private val steps = mutableListOf<String>()
        private var now = 100_000L
        private var word = TelexWord()
        private var expected = START
        var replaced = 0
            private set
        var lost = 0
            private set

        private val player = object : TextPlayer {
            override fun commit(text: String) {
                field += { box.insert(text) }
            }

            override fun replace(change: WordChange) {
                field += { answer(change) }
            }

            override fun press(key: KeyPress) {
                field += { box.press(key) }
            }

            override fun performAction() = Unit
        }
        private val device = ControlledDevice({ gestures += it }, { now }, player)

        init {
            box.insert(START, isForeign = true)
            device.typingChanged(true)
            device.telexChanged(true)
            device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
            device.connected(desk)
            device.received(desk, Message(MessageType.ENTER, """{"fraction":0.5}""".encodeToByteArray()))
            device.fieldChanged(Field(FieldKind.TEXT, hasAction = false))
        }

        fun play(count: Int) {
            repeat(count) {
                step()
                if (isLate) work(random.nextInt(4)) else work(Int.MAX_VALUE)
            }
            work(Int.MAX_VALUE)
            if (!hasUser) assertEquals(expected, box.text, steps.joinToString("\n"))
        }

        private fun answer(change: WordChange) {
            val answer = if (hasUser && random.nextInt(20) == 0) null else box.before(change.word.length)
            if (answer != change.word) {
                box.insert(change.typed)
                main += { device.wordLost() }
                lost++
                return
            }
            val before = box.foreign
            box.removeBefore(change.removed)
            assertEquals(before, box.foreign, steps.joinToString("\n"))
            box.insert(change.text)
            replaced++
        }

        private fun work(count: Int) {
            var left = count
            while (left-- > 0 && (field.isNotEmpty() || main.isNotEmpty())) {
                val isMain = field.isEmpty() || main.isNotEmpty() && random.nextBoolean()
                (if (isMain) main else field).removeFirst()()
            }
        }

        private fun step() {
            when (random.nextInt(100)) {
                in 0 until 60 -> letter(LETTERS.random(random).let { if (random.nextInt(12) == 0) it.uppercaseChar() else it })
                in 60 until 68 -> backspace()
                in 68 until 74 -> alone("space", " ") { tap(0x2C) }
                in 74 until 77 -> alone("digit", "1") { tap(0x1E) }
                in 77 until 79 -> alone("write", "v1") { device.received(desk, Message(MessageType.WRITE, "v1".encodeToByteArray())) }
                in 79 until 81 -> alone("wheel", "") { wheel() }
                in 81 until 83 -> alone("end", "") { restart() }
                in 83 until 85 -> alone("touch", "") { touch() }
                else -> if (hasUser) move()
            }
        }

        private fun letter(char: Char) {
            steps += "key $char"
            word.type(char).let { expected = expected.dropLast(it.removed) + it.text }
            tap(0x04 + (char.lowercaseChar() - 'a'), if (char.isUpperCase()) 0x02 else 0)
        }

        private fun backspace() {
            steps += "Backspace"
            word.removeLast()
            expected = expected.dropLast(1)
            tap(0x2A)
        }

        private fun alone(name: String, text: String, act: () -> Unit) {
            steps += name
            word = TelexWord()
            expected += text
            act()
        }

        private fun move() {
            val to = if (random.nextInt(3) == 0) random.nextInt(box.size + 1) else box.cursor + random.nextInt(-6, 7)
            val from = if (random.nextInt(6) == 0) random.nextInt(box.size + 1) else to
            steps += "user $from $to"
            box.select(from, to)
        }

        private fun restart() {
            device.received(desk, Message(MessageType.LEAVE))
            device.received(desk, Message(MessageType.ENTER, """{"fraction":0.5}""".encodeToByteArray()))
        }

        private fun touch() {
            report("0201000000000000")
            finish(GestureResult.CANCELLED)
            report("0200000000000000")
            now += 1_000
        }

        private fun wheel() {
            report("0200000000000100")
            finish(GestureResult.COMPLETED)
        }

        private fun tap(usage: Int, modifiers: Int = 0) {
            report("01%02x00%02x0000000000".format(modifiers, usage))
            report("010000000000000000")
        }

        private fun report(hex: String) = device.received(desk, Message(MessageType.REPORT, hex.hexToByteArray()))

        private fun finish(result: GestureResult) {
            while (gestures.isNotEmpty()) device.played(gestures.removeFirst().id, result)
        }
    }

    @Test
    fun `without moves of the user the field shows what the composer means`() {
        val runs = runs { Run(it, Box(), isLate = false, hasUser = false) } + runs { Run(it, Box(), isLate = true, hasUser = false) }
        assertEquals(0, runs.sumOf { it.lost })
        assertTrue(runs.sumOf { it.replaced } > 1_000)
    }

    @Test
    fun `moves of the user at any moment never cost a character of the field`() {
        val runs = runs { Run(it, Box(), isLate = false, hasUser = true) } + runs { Run(it, Box(), isLate = true, hasUser = true) }
        assertTrue(runs.sumOf { it.lost } > 100, "${runs.sumOf { it.lost }} lost")
        assertTrue(runs.sumOf { it.replaced } > 1_000)
    }

    @Test
    fun `a field that refuses letters never loses a character`() {
        val boxes = listOf({ Box(limit = START.length) }, { Box(limit = START.length + 3) }, { Box(refused = "aoeuAOEU") })
        val runs = boxes.flatMap { box -> runs { Run(it, box(), isLate = true, hasUser = true) } }
        assertTrue(runs.sumOf { it.lost } > 100, "${runs.sumOf { it.lost }} lost")
    }

    private fun runs(create: (Int) -> Run) = (0 until 1_000).map { seed -> create(seed).also { it.play(60) } }

    private companion object {
        const val START = "Qb 123, vb. 45 q"
        const val LETTERS = "aaaeeeooouuiydddwwwssffrrxjzngnghctmpkl"
    }
}

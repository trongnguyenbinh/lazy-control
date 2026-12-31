package io.github.hlgaukll.lazycontrol.steering

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import kotlin.random.Random

class RandomTypingTest {
    private class Computer {
        var text = ""
            private set
        var openEntries = 0
            private set
        private var correctable = 0

        fun cut() {
            correctable = 0
        }

        fun answered() {
            openEntries--
        }

        fun take(message: String) {
            if (message == ENTER) openEntries++
            when {
                message == BACKSPACE -> {
                    assertTrue(correctable > 0, "a Backspace went to text from before a cut")
                    text = text.dropLast(1)
                    correctable--
                }
                message == LEFT_DOWN || message == LEAVE || message == ENTER -> cut()
                message.substring(8, 10) == WRITE_TYPE -> {
                    val added = message.drop(10).hexToByteArray().decodeToString()
                    text += added
                    correctable += added.length
                }
            }
        }
    }

    private class Run(seed: Int) {
        private val random = Random(seed)
        private val desk = Desk().apply { ready() }
        private val pcs = desk.pcs
        private val computer = Computer()
        private var field = ""
        private var wanted = ""
        private var fixed = 0
        private var isInBatch = false
        private var isBlocked = false
        private var letters = 0
        private val isActive get() = desk.peer.times.lastOrNull() == true
        private val isWaiting get() = isActive && pcs.view.value.controlledId == null
        var unfinishedCorrections = 0
            private set
        var lateChanges = 0
            private set
        private var returnedEnd = 0
        var changedReturns = 0
            private set

        fun play() {
            repeat(STEPS) {
                act()
                takeRest()
                check()
            }
            finish()
        }

        private fun act() {
            when (random.nextInt(100)) {
                in 0..29 -> type(0)
                in 30..49 -> type(random.nextInt(1, 4))
                in 50..64 -> deliver(random.nextInt(1, 6))
                in 65..69 -> click()
                in 70..77 -> block(!isBlocked)
                in 78..79 -> mayEnd { desk.takeBack() }
                in 80..89 -> if (isWaiting) answer(random.nextInt(3) > 0)
                in 90..94 -> mayEnd { desk.pass(random.nextLong(3_000)) }
                else -> isInBatch = !isInBatch
            }
        }

        private fun type(removed: Int) {
            val count = minOf(removed, field.length - fixed)
            if (field.length - count < returnedEnd) changedReturns++
            val added = String(CharArray(random.nextInt(if (count == 0) 1 else 0, 4)) { FIRST_LETTER + letters++ })
            field = field.dropLast(count) + added
            wanted = wanted.dropLast(count) + added
            if (isInBatch && fixed > 0 && isActive && !isWaiting && !isBlocked) lateChanges++
            pcs.typed(field, random.nextInt(field.length + 1))
        }

        private fun click() {
            pcs.click(MouseButton.LEFT)
            fixed = field.length
        }

        private fun block(isOn: Boolean) {
            if (!isActive || isWaiting) return
            isBlocked = isOn
            desk.blocked(isOn)
            if (isOn) textStopped()
        }

        private fun answer(isAccepted: Boolean) {
            deliver(Int.MAX_VALUE)
            while (computer.openEntries > 1) reply(false)
            mayEnd { reply(isAccepted) }
        }

        private fun reply(isAccepted: Boolean) {
            computer.answered()
            desk.reply(isAccepted)
        }

        private fun mayEnd(event: () -> Unit) {
            val wasActive = isActive
            event()
            if (!wasActive || isActive) return
            isBlocked = false
            deliver(Int.MAX_VALUE)
            textStopped()
        }

        private fun textStopped() {
            computer.cut()
            val shared = wanted.commonPrefixWith(computer.text).length
            if (shared < computer.text.length) {
                assertTrue(computer.text.drop(shared).none { it in wanted }, "text overtook other text")
                wanted = computer.text + wanted.drop(shared)
                unfinishedCorrections++
            }
            fixed = maxOf(0, field.length - (wanted.length - computer.text.length))
            if (fixed < field.length) returnedEnd = field.length
        }

        private fun deliver(count: Int) {
            repeat(count) {
                val step = pcs.next(desk.peer) ?: return
                step.message?.let { computer.take(it.write().toHexString()) }
                step.at?.let { desk.clock.now = it }
            }
        }

        private fun takeRest() {
            if (isInBatch) return
            repeat(2) { field = pcs.fieldRest(field) ?: pcs.fieldText }
            if (!isWaiting) fixed = 0
            returnedEnd = 0
        }

        private fun check() {
            if (isInBatch || isWaiting) return
            assertTrue(wanted.endsWith(field), "the field shows something else than the end of the text")
            if (!isActive) assertEquals(wanted, computer.text + field)
        }

        private fun finish() {
            isInBatch = false
            if (isWaiting) answer(true)
            if (isBlocked) block(false)
            takeRest()
            mayEnd { desk.pass(2_000) }
            takeRest()
            pcs.sendText()
            if (isWaiting) answer(true)
            deliver(Int.MAX_VALUE)
            takeRest()
            assertEquals(wanted, computer.text)
            assertEquals("", field)
        }
    }

    @Test
    fun `whatever is held back, the computer gets the typed text once and in order`() {
        var unfinishedCorrections = 0
        var lateChanges = 0
        var changedReturns = 0
        for (seed in 1..2_000) {
            val run = Run(seed)
            try {
                run.play()
            } catch (failure: AssertionError) {
                throw AssertionError("seed $seed: ${failure.message}", failure)
            }
            unfinishedCorrections += run.unfinishedCorrections
            lateChanges += run.lateChanges
            changedReturns += run.changedReturns
        }
        assertTrue(unfinishedCorrections > 100, "$unfinishedCorrections")
        assertTrue(lateChanges > 1_000, "$lateChanges")
        assertTrue(changedReturns > 1_000, "$changedReturns")
    }

    private companion object {
        const val STEPS = 60
        const val FIRST_LETTER = '\u4E00'
        const val WRITE_TYPE = "1c"
    }
}

package io.github.hlgaukll.lazycontrol.steering

import io.github.hlgaukll.lazycontrol.control.InputReport
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class OutgoingInputTest {
    private val outgoing = OutgoingInput()
    private var now = 10_000L

    private fun take(): String? = outgoing.next(now)?.message?.write()?.toHexString()

    private fun all(): List<Pair<Long, String>> {
        val sent = mutableListOf<Pair<Long, String>>()
        while (true) {
            val step = outgoing.next(now) ?: return sent
            step.message?.let { sent += now to it.write().toHexString() }
            step.at?.let {
                assertTrue(it > now)
                now = it
            }
        }
    }

    @Test
    fun `movement is added up, but not across a button`() {
        outgoing.move(0, 1, 2, 0, 0)
        outgoing.move(0, 3, -1, 0, 0)
        outgoing.report(InputReport.Mouse(1, 0, 0, 0, 0))
        outgoing.move(1, 5, 0, 0, 0)
        outgoing.move(1, 5, 0, 0, 0)
        assertEquals(listOf(move(4, 1), LEFT_DOWN, move(10, 0, 1)), all().map { it.second })
    }

    @Test
    fun `movement goes out at most 125 times a second and nothing of it is lost`() {
        val sent = mutableListOf<String>()
        repeat(1_000) {
            outgoing.move(0, 1, 0, 0, 0)
            take()?.let { sent += it }
            now++
        }
        assertEquals(125, sent.size)
        sent += all().map { it.second }
        assertEquals(1_000, sent.sumOf { it.substring(14, 16).toInt(16) })
    }

    @Test
    fun `movement and wheel beyond one report are divided`() {
        outgoing.move(0, 40_000, -40_000, 0, 0)
        assertEquals(listOf(move(32_767, -32_767), move(7_233, -7_233)), all().map { it.second })
        outgoing.move(0, 0, 0, 130, -130)
        assertEquals(listOf(wheel(127, -127), wheel(3, -3)), all().map { it.second })
        outgoing.move(0, 5, 0, 0, 0)
        outgoing.move(0, -5, 0, 0, 0)
        assertEquals(emptyList<String>(), all().map { it.second })
    }

    @Test
    fun `at most 1000 messages go out in any second`() {
        repeat(1_500) { outgoing.report(InputReport.Media(it % 2)) }
        val times = all().map { it.first }
        assertEquals(1_500, times.size)
        assertTrue(times.all { start -> times.count { it in start until start + 1_000 } <= 1_000 })
    }

    @Test
    fun `at most 5000 units of text go out in any second`() {
        repeat(3) { outgoing.write("a".repeat(2_500), isSecret = false) }
        val times = all().map { it.first }
        assertEquals(listOf(0L, 0L, 1_000L), times.map { it - times.first() })
    }

    @Test
    fun `input behind an entry waits for the answer`() {
        outgoing.enter()
        outgoing.move(0, 1, 0, 0, 0)
        assertEquals(ENTER, take())
        assertEquals(null, take())
        assertEquals(null, outgoing.next(now))
        outgoing.open()
        assertEquals(move(1, 0), take())
    }

    @Test
    fun `an entry that has not gone out is taken back without a trace`() {
        outgoing.enter()
        outgoing.leave()
        outgoing.open()
        outgoing.enter()
        outgoing.write("a", isSecret = false)
        assertFalse(outgoing.cancelEntry())
        assertEquals(listOf(ENTER, null, LEAVE, null), List(4) { step -> take().also { if (step == 1) outgoing.open() } })
    }

    @Test
    fun `leaving waits for no limit and drops what would have to wait`() {
        repeat(1_200) { outgoing.report(InputReport.Media(it % 2)) }
        outgoing.leave()
        val sent = all()
        assertTrue(sent.size in 900..1_000)
        assertEquals(LEAVE, sent.last().second)
        assertEquals(10_000L, sent.last().first)
    }

    @Test
    fun `leaving still plays a click behind a movement in its place`() {
        outgoing.move(0, 1, 0, 0, 0)
        take()
        outgoing.move(0, 2, 0, 0, 0)
        outgoing.report(InputReport.Mouse(1, 0, 0, 0, 0))
        outgoing.leave()
        assertEquals(listOf(move(2, 0), LEFT_DOWN, LEAVE), all().map { it.second })
    }

    @Test
    fun `text that leaving drops comes back, corrected, and a secret does not`() {
        outgoing.write("a".repeat(5_000), isSecret = false)
        take()
        outgoing.write("words ", isSecret = false)
        repeat(2) { outgoing.backspace(isSecret = false) }
        outgoing.write(" ", isSecret = false)
        outgoing.write("secret", isSecret = true)
        outgoing.backspace(isSecret = true)
        outgoing.leave()
        assertEquals("", outgoing.takeReturned())
        assertEquals(LEAVE, take())
        assertEquals("word ", outgoing.takeReturned())
        assertEquals("", outgoing.takeReturned())
    }

    @Test
    fun `text is withheld, but no release and no other report`() {
        outgoing.report(InputReport.Mouse(1, 0, 0, 0, 0))
        outgoing.write("one ", isSecret = false)
        outgoing.backspace(isSecret = false)
        outgoing.report(InputReport.Mouse(0, 0, 0, 0, 0))
        outgoing.withholdText()
        assertEquals(listOf(LEFT_DOWN, NO_KEY, NO_BUTTON), all().map { it.second })
        assertEquals("one", outgoing.takeReturned())
    }
}

package io.github.hlgaukll.lazycontrol.remote

import io.github.hlgaukll.lazycontrol.control.DeviceAction
import io.github.hlgaukll.lazycontrol.control.Gesture
import io.github.hlgaukll.lazycontrol.control.GestureResult
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Test

class GestureGateTest {
    private val waiting = ArrayDeque<() -> Unit>()
    private val played = mutableListOf<Pair<Long, GestureResult>>()
    private val running = mutableMapOf<Long, (GestureResult) -> Unit>()
    private val gate = GestureGate(waiting::addLast) { id, result -> played += id to result }
    private val stage = Stage { gesture, finished -> running[gesture.id] = finished }

    private fun settle() {
        while (waiting.isNotEmpty()) waiting.removeFirst()()
    }

    private fun home(id: Long) = Gesture.Action(id, DeviceAction.HOME)

    @Test
    fun `nothing is played or reported inside play`() {
        gate.open(stage)
        gate.play(home(1))
        assertEquals(emptySet<Long>(), running.keys)
        settle()
        assertEquals(setOf(1L), running.keys)
        assertEquals(emptyList<Pair<Long, GestureResult>>(), played)
    }

    @Test
    fun `without the service a gesture is refused`() {
        gate.play(home(1))
        assertEquals(emptyList<Pair<Long, GestureResult>>(), played)
        settle()
        assertEquals(listOf(1L to GestureResult.REFUSED), played)
    }

    @Test
    fun `each gesture is reported once, also when the service ends and Android answers late`() {
        gate.open(stage)
        gate.play(home(1))
        gate.play(home(2))
        settle()
        running.getValue(1)(GestureResult.COMPLETED)
        running.getValue(1)(GestureResult.CANCELLED)
        gate.close()
        running.getValue(2)(GestureResult.COMPLETED)
        assertEquals(listOf(1L to GestureResult.COMPLETED, 2L to GestureResult.CANCELLED), played)
    }

    @Test
    fun `a cancel counts from the call until it is reported`() {
        gate.open(stage)
        gate.play(home(1))
        gate.play(Gesture.CancelFinger(2))
        assertEquals(setOf(2L), gate.cancelling.value)
        settle()
        running.getValue(1)(GestureResult.CANCELLED)
        assertEquals(setOf(2L), gate.cancelling.value)
        running.getValue(2)(GestureResult.COMPLETED)
        assertEquals(emptySet<Long>(), gate.cancelling.value)
        gate.play(Gesture.CancelFinger(3))
        gate.close()
        assertEquals(emptySet<Long>(), gate.cancelling.value)
    }

    @Test
    fun `a gesture that is refused at once is reported after play, not inside it`() {
        gate.open { _, finished -> finished(GestureResult.REFUSED) }
        gate.play(home(1))
        gate.play(Gesture.CancelFinger(2))
        assertEquals(emptyList<Pair<Long, GestureResult>>(), played)
        settle()
        assertEquals(listOf(1L to GestureResult.REFUSED, 2L to GestureResult.REFUSED), played)
    }

    @Test
    fun `a cancel is played while an action still runs, and both are reported`() {
        gate.open(stage)
        gate.play(home(1))
        settle()
        gate.play(Gesture.CancelFinger(2))
        settle()
        assertEquals(setOf(1L, 2L), running.keys)
        running.getValue(2)(GestureResult.COMPLETED)
        running.getValue(1)(GestureResult.COMPLETED)
        assertEquals(listOf(2L to GestureResult.COMPLETED, 1L to GestureResult.COMPLETED), played)
    }
}

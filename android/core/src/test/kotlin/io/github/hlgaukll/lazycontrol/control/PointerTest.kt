package io.github.hlgaukll.lazycontrol.control

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class PointerTest {
    private val screen = Screen(1_001, 2_001, 2.0, 500)
    private val pointer = Pointer(screen)

    @Test
    fun `it starts in the middle and moves by the density`() {
        assertEquals(Point(500.0, 1_000.0), pointer.position)
        assertNull(pointer.move(10, -20))
        assertEquals(Point(520.0, 960.0), pointer.position)
    }

    @Test
    fun `it enters just inside the edge`() {
        val places = mapOf(
            ScreenEdge.LEFT to Point(3.0, 500.0), ScreenEdge.TOP to Point(250.0, 3.0),
            ScreenEdge.RIGHT to Point(997.0, 500.0), ScreenEdge.BOTTOM to Point(250.0, 1_997.0)
        )
        places.forEach { (edge, place) ->
            pointer.enter(Entry(edge, 0.25))
            assertEquals(place, pointer.position)
        }
        pointer.enter(Entry(null, 0.0))
        assertEquals(Point(250.0, 1_997.0), pointer.position)
    }

    @Test
    fun `movement beyond an edge is counted before the density`() {
        pointer.enter(Entry(ScreenEdge.LEFT, 0.5))
        assertEquals(Pointer.Push(ScreenEdge.LEFT, 0.5, 8.5), pointer.move(-10, 0))
        assertEquals(Point(0.0, 1_000.0), pointer.position)
        assertEquals(Pointer.Push(ScreenEdge.LEFT, 0.51, 15.0), pointer.move(-15, 10))
        assertEquals(Pointer.Push(ScreenEdge.RIGHT, 0.51, 500.0), pointer.move(1_000, 0))
        assertEquals(Pointer.Push(ScreenEdge.TOP, 1.0, 490.0), pointer.move(0, -1_000))
        assertEquals(Pointer.Push(ScreenEdge.BOTTOM, 1.0, 1.0), pointer.move(0, 1_001))
    }

    @Test
    fun `the edge with the larger push counts at a corner`() {
        pointer.enter(Entry(ScreenEdge.LEFT, 0.0))
        assertEquals(ScreenEdge.TOP, pointer.move(-5, -9)!!.edge)
        assertEquals(ScreenEdge.LEFT, pointer.move(-9, -5)!!.edge)
        assertEquals(Point(0.0, 0.0), pointer.position)
    }

    @Test
    fun `it keeps its fraction when the screen turns`() {
        pointer.enter(Entry(ScreenEdge.LEFT, 0.25))
        pointer.move(99, 0)
        assertEquals(Point(201.0, 500.0), pointer.position)
        pointer.turnTo(Screen(2_001, 1_001, 2.0, 500))
        assertEquals(402.0, pointer.position.x, 1e-9)
        assertEquals(250.0, pointer.position.y, 1e-9)
        pointer.move(10_000, 10_000)
        assertEquals(Point(2_000.0, 1_000.0), pointer.position)
    }

    @Test
    fun `a push needs 15 units without a rest of more than 500 ms`() {
        val push = EdgePush()
        assertFalse(push.feed(ScreenEdge.LEFT, 14.0, 0))
        assertTrue(push.feed(ScreenEdge.LEFT, 1.0, 500))
        assertFalse(push.feed(ScreenEdge.LEFT, 14.0, 600))
        assertFalse(push.feed(ScreenEdge.LEFT, 14.0, 1_101))
        assertFalse(push.feed(ScreenEdge.TOP, 14.0, 1_102))
        assertFalse(push.feed(ScreenEdge.LEFT, 14.0, 1_103))
        assertTrue(push.feed(ScreenEdge.LEFT, 1.0, 1_104))
        assertTrue(EdgePush().feed(ScreenEdge.LEFT, 15.0, 0))
    }
}

package io.github.hlgaukll.lazycontrol.control

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class GesturePlannerTest {
    private val screen = Screen(1_000, 2_000, 2.0, 500)
    private val played = mutableListOf<Gesture>()
    private val blocked = mutableListOf<Boolean>()
    private var now = 10_000L
    private val planner = GesturePlanner({ played += it }, { now }, { blocked += it }).apply { begin(screen) }
    private val here = Point(500.0, 1_000.0)
    private val there = Point(520.0, 1_010.0)

    @Test
    fun `a fast click is held for 40 ms`() {
        planner.press(here)
        planner.release(here)
        assertEquals(listOf("down 500,1000 for 16"), told())
        now += 20
        finish()
        assertEquals("up 500,1000 to 500,1000 for 20", told().last())
        finish()
        assertEquals(2, played.size)
        assertFalse(planner.isInjecting)
    }

    @Test
    fun `a slow click ends with the shortest stroke`() {
        planner.press(here)
        finish()
        assertTrue(planner.isInjecting)
        now += 700
        planner.release(here)
        assertEquals(listOf("down 500,1000 for 16", "up 500,1000 to 500,1000 for 16"), told())
    }

    @Test
    fun `a drag goes to the newest position when the stroke before is finished`() {
        planner.press(here)
        planner.moveTo(Point(505.0, 1_000.0))
        planner.moveTo(there)
        finish()
        assertEquals("drag 500,1000 to 520,1010 for 16", told().last())
        finish()
        assertEquals(2, played.size)
        planner.moveTo(here)
        assertEquals("drag 520,1010 to 500,1000 for 16", told().last())
        planner.moveTo(there)
        planner.release(there)
        now += 100
        finish()
        finish()
        assertEquals(listOf("drag 500,1000 to 520,1010 for 16", "up 520,1010 to 520,1010 for 16"), told().takeLast(2))
    }

    @Test
    fun `a press between two movements stays where it was`() {
        planner.press(here)
        planner.moveTo(there)
        planner.release(there)
        planner.moveTo(here)
        planner.press(here)
        repeat(3) {
            now += 50
            finish()
        }
        assertEquals(
            listOf("down 500,1000 for 16", "drag 500,1000 to 520,1010 for 16", "up 520,1010 to 520,1010 for 16", "down 500,1000 for 16"), told()
        )
    }

    @Test
    fun `movement without a button plays nothing`() {
        planner.moveTo(there)
        assertTrue(played.isEmpty())
    }

    @Test
    fun `the right button is a long press`() {
        planner.pressLong(there)
        assertEquals(listOf("tap 520,1010 to 520,1010 for 600"), told())
    }

    @Test
    fun `wheel steps are added together, up to half the screen`() {
        planner.scroll(1, 0, here)
        assertEquals("tap 500,1000 to 500,1128 for 80", told().last())
        planner.scroll(-1, 0, here)
        planner.scroll(-2, 0, there)
        finish()
        assertEquals("tap 520,1010 to 520,626 for 80", told().last())
        planner.scroll(127, 0, here)
        planner.scroll(127, 0, here)
        finish()
        assertEquals(1_000.0, (played.last() as Gesture.Stroke).run { to.y - from.y })
        planner.scroll(0, 2, here)
        finish()
        assertEquals("tap 500,1000 to 244,1000 for 80", told().last())
        planner.scroll(1, 0, here)
        planner.scroll(-1, 0, here)
        finish()
        assertFalse(planner.isInjecting)
    }

    @Test
    fun `a swipe keeps away from the edges of the screen`() {
        planner.scroll(1, 0, Point(0.0, 1_999.0))
        assertEquals("tap 64,1807 to 64,1935 for 80", told().last())
        planner.scroll(-1, 0, Point(999.0, 1_999.0))
        finish()
        assertEquals("tap 935,1935 to 935,1807 for 80", told().last())
    }

    @Test
    fun `wheel and right button do nothing while the left button is held`() {
        planner.press(here)
        planner.scroll(1, 0, here)
        planner.pressLong(here)
        finish()
        planner.release(here)
        finish()
        assertEquals(2, played.size)
        planner.scroll(1, 0, here)
        assertEquals(3, played.size)
    }

    @Test
    fun `changes are played in their order and one at a time`() {
        planner.act(DeviceAction.HOME)
        planner.press(here)
        planner.release(here)
        planner.act(DeviceAction.BACK)
        planner.act(DeviceAction.BACK)
        repeat(5) {
            assertEquals(it + 1, played.size)
            finish()
        }
        assertEquals(listOf("HOME", "down 500,1000 for 16", "up 500,1000 to 500,1000 for 40", "BACK", "BACK"), told())
    }

    @Test
    fun `256 changes may wait`() {
        planner.act(DeviceAction.HOME)
        repeat(256) {
            planner.act(DeviceAction.BACK)
            planner.scroll(1, 0, here)
        }
        assertFalse(planner.isOverfull)
        planner.act(DeviceAction.BACK)
        assertTrue(planner.isOverfull)
        planner.end()
        assertFalse(planner.isOverfull)
    }

    @Test
    fun `after a touch by the user nothing is played for a second`() {
        planner.press(here)
        planner.act(DeviceAction.HOME)
        finish(GestureResult.CANCELLED)
        now += 999
        planner.moveTo(there)
        planner.scroll(1, 0, here)
        planner.pressLong(here)
        planner.act(DeviceAction.BACK)
        planner.release(here)
        planner.press(here)
        now += 1
        planner.moveTo(here)
        planner.release(here)
        assertEquals(1, played.size)
        planner.press(here)
        assertEquals("down 500,1000 for 16", told().last())
        assertEquals(2, played.size)
        assertTrue(blocked.isEmpty())
    }

    @Test
    fun `a button held over the pause counts as released until it is released`() {
        planner.press(here)
        finish()
        planner.moveTo(there)
        finish(GestureResult.CANCELLED)
        now += 5_000
        planner.moveTo(here)
        assertEquals(2, played.size)
        planner.release(here)
        assertEquals(2, played.size)
        planner.press(here)
        assertEquals(3, played.size)
        finish(GestureResult.CANCELLED)
        now += 500
        planner.press(here)
        assertEquals(3, played.size)
    }

    @Test
    fun `the end cancels a finger and plays nothing more`() {
        planner.press(here)
        finish()
        planner.end()
        assertEquals("cancel", told().last())
        finish()
        planner.press(here)
        assertEquals(2, played.size)
        planner.begin(screen)
        planner.press(here)
        val running = played.last().id
        planner.act(DeviceAction.BACK)
        planner.end()
        assertEquals("cancel", told().last())
        planner.played(running, GestureResult.CANCELLED)
        assertTrue(planner.isInjecting)
        planner.begin(screen)
        planner.press(here)
        assertEquals("cancel", told().last())
        finish()
        assertEquals("down 500,1000 for 16", told().last())
    }

    @Test
    fun `the end cancels a long press and a swipe that still run`() {
        planner.pressLong(here)
        planner.end()
        assertEquals("cancel", told().last())
        finish()
        planner.begin(screen)
        planner.scroll(1, 0, here)
        planner.end()
        assertEquals("cancel", told().last())
        assertEquals(4, played.size)
    }

    @Test
    fun `the end without a finger cancels nothing`() {
        planner.act(DeviceAction.HOME)
        planner.end()
        assertEquals(listOf("HOME"), told())
        finish()
        planner.end()
        assertEquals(listOf("HOME"), told())
        assertFalse(planner.isInjecting)
    }

    @Test
    fun `turning the screen cancels a held finger, control goes on`() {
        val turned = Screen(2_000, 1_000, 2.0, 500)
        planner.press(here)
        finish()
        planner.turnTo(turned)
        assertEquals("cancel", told().last())
        finish()
        planner.moveTo(there)
        planner.release(there)
        assertEquals(2, played.size)
        planner.scroll(100, 0, Point(5.0, 5.0))
        assertEquals("tap 64,64 to 64,564 for 80", told().last())
        planner.turnTo(screen)
        assertEquals(3, played.size)
        finish()
        planner.press(here)
        assertEquals("down 500,1000 for 16", told().last())
    }

    @Test
    fun `a second click that waits is played after the screen turned`() {
        planner.press(here)
        finish()
        planner.moveTo(there)
        planner.moveTo(here)
        planner.release(here)
        planner.press(Point(500.0, 1_500.0))
        planner.release(Point(500.0, 1_500.0))
        planner.act(DeviceAction.HOME)
        planner.turnTo(Screen(2_000, 1_000, 2.0, 500))
        repeat(4) { finish() }
        val played = listOf(
            "down 500,1000 for 16", "drag 500,1000 to 520,1010 for 16", "cancel",
            "down 500,999 for 16", "up 500,999 to 500,999 for 40", "HOME"
        )
        assertEquals(played, told())
        assertFalse(planner.isInjecting)
    }

    @Test
    fun `a touch while a finger is cancelled starts the pause too`() {
        planner.press(here)
        finish()
        planner.turnTo(screen)
        planner.release(here)
        planner.press(here)
        planner.act(DeviceAction.HOME)
        finish(GestureResult.CANCELLED)
        planner.moveTo(there)
        assertEquals(listOf("down 500,1000 for 16", "cancel"), told())
        now += 1_000
        planner.press(here)
        assertEquals(3, played.size)
    }

    @Test
    fun `input that Android refuses is told once until it works again`() {
        planner.scroll(1, 0, here)
        finish(GestureResult.REFUSED)
        planner.scroll(1, 0, here)
        finish(GestureResult.REFUSED)
        assertEquals(listOf(true), blocked)
        planner.act(DeviceAction.BACK)
        finish()
        assertEquals(listOf(true), blocked)
        planner.scroll(1, 0, here)
        finish()
        assertEquals(listOf(true, false), blocked)
        planner.act(DeviceAction.RECENT_APPS)
        finish(GestureResult.REFUSED)
        assertEquals(2, blocked.size)
    }

    @Test
    fun `a refused drag cancels the finger that is down`() {
        planner.press(here)
        finish()
        planner.moveTo(there)
        finish(GestureResult.REFUSED)
        assertEquals("cancel", told().last())
        finish()
        assertEquals(listOf(true), blocked)
        planner.moveTo(here)
        planner.release(here)
        assertEquals(3, played.size)
        assertFalse(planner.isInjecting)
    }

    @Test
    fun `control starts as not blocked`() {
        planner.scroll(1, 0, here)
        finish(GestureResult.REFUSED)
        planner.end()
        planner.begin(screen)
        planner.scroll(1, 0, here)
        finish()
        assertEquals(listOf(true), blocked)
    }

    @Test
    fun `an unknown or repeated result changes nothing`() {
        planner.press(here)
        planner.release(here)
        val first = played.last().id
        planner.played(first + 7, GestureResult.CANCELLED)
        finish()
        planner.played(first, GestureResult.CANCELLED)
        assertEquals(2, played.size)
        finish()
        planner.press(here)
        assertEquals(3, played.size)
    }

    @Test
    fun `a player that answers at once works too`() {
        lateinit var direct: GesturePlanner
        val order = mutableListOf<Gesture>()
        direct = GesturePlanner({
            order += it
            direct.played(it.id, GestureResult.COMPLETED)
        }, { now }, { blocked += it })
        direct.begin(screen)
        direct.press(here)
        direct.moveTo(there)
        direct.release(there)
        direct.scroll(1, 1, here)
        direct.end()
        assertEquals(5, order.size)
        assertFalse(direct.isInjecting)
    }

    @Test
    fun `a service that is gone leaves nothing running`() {
        planner.press(here)
        planner.act(DeviceAction.BACK)
        assertTrue(planner.isInjecting)
        planner.forget()
        assertFalse(planner.isInjecting)
        planner.end()
        assertEquals(1, played.size)
    }

    private fun finish(result: GestureResult = GestureResult.COMPLETED) = planner.played(played.last().id, result)

    private fun told() = played.map(::tell)

    private fun tell(gesture: Gesture): String = when (gesture) {
        is Gesture.Action -> gesture.action.name
        is Gesture.CancelFinger -> "cancel"
        is Gesture.Stroke -> {
            val path = "${name(gesture.from)} to ${name(gesture.to)} for ${gesture.duration}"
            when (gesture.isContinuation to gesture.staysDown) {
                false to true -> "down ${name(gesture.from)} for ${gesture.duration}"
                true to true -> "drag $path"
                true to false -> "up $path"
                else -> "tap $path"
            }
        }
    }

    private fun name(point: Point) = "${point.x.toInt()},${point.y.toInt()}"
}

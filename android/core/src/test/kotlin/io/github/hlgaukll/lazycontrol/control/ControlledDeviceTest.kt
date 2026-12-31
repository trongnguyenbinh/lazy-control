package io.github.hlgaukll.lazycontrol.control

import io.github.hlgaukll.lazycontrol.link.Flag
import io.github.hlgaukll.lazycontrol.link.Message
import io.github.hlgaukll.lazycontrol.link.MessageType
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class ControlledDeviceTest {
    private class Desk(override val id: String, override var isAllowed: Boolean = true) : ControlPeer {
        val sent = mutableListOf<String>()
        override val name = "Desk $id"

        override fun post(message: Message) {
            sent += when (message.type) {
                MessageType.CONTROL_STATE -> message.content.decodeToString().substringAfter(""""state":"""").substringBefore('"')
                MessageType.ENTER_REPLY -> if (Flag.read(message.content)) "accepted" else "refused"
                MessageType.EDGE -> "edge ${EdgePosition.read(message.content)}"
                MessageType.BLOCKED -> "blocked ${Flag.read(message.content)}"
                else -> message.type.name
            }
        }

        override fun setControl(isOn: Boolean) {
            sent += if (isOn) "control on" else "control off"
        }

        fun taken() = sent.toList().also { sent.clear() }
    }

    private val screen = Screen(1_001, 2_001, 1.0, 500)
    private val gestures = mutableListOf<Gesture>()
    private var now = 10_000L
    private val device = ControlledDevice({ gestures += it }, { now })
    private val desk = Desk("a")
    private val other = Desk("b")

    @Test
    fun `a permission taken away during an update still takes back first`() {
        var isGranted = true
        var readsLeft = Int.MAX_VALUE
        val sent = mutableListOf<MessageType>()
        val peer = object : ControlPeer {
            override val id = "a"
            override val name = "Desk"
            override val isAllowed: Boolean get() = isGranted.also { if (--readsLeft == 0) isGranted = false }
            override fun post(message: Message) { sent += message.type }
            override fun setControl(isOn: Boolean) = Unit
        }
        device.connected(peer)
        device.serviceStarted(screen)
        enter(peer)
        sent.clear()
        readsLeft = 1
        device.refresh()
        device.refresh()
        assertEquals(listOf(MessageType.TAKE_BACK, MessageType.CONTROL_STATE), sent)
    }

    @Test
    fun `the state needs the service, the permission and an unlocked screen`() {
        device.connected(desk)
        assertEquals(listOf("off"), desk.taken())
        enter(desk)
        assertEquals(listOf("refused"), desk.taken())
        device.serviceStarted(screen)
        device.serviceStarted(screen)
        assertEquals(listOf("ready"), desk.taken())
        device.lockChanged(true)
        assertEquals(listOf("locked"), desk.taken())
        enter(desk)
        assertEquals(listOf("refused"), desk.taken())
        desk.isAllowed = false
        device.refresh()
        assertEquals(listOf("off"), desk.taken())
        device.lockChanged(false)
        assertEquals(emptyList<String>(), desk.taken())
        enter(desk)
        assertEquals(listOf("refused"), desk.taken())
        assertNull(device.view.value.controller)
    }

    @Test
    fun `the permission is asked again for each entry`() {
        ready()
        desk.isAllowed = false
        enter(desk)
        assertEquals("refused", desk.sent.first())
        assertNull(device.pointer.value)
    }

    @Test
    fun `a report after the permission is gone is not played`() {
        ready()
        enter(desk)
        desk.taken()
        desk.isAllowed = false
        mouse(desk, buttons = 1, x = 10)
        assertTrue(gestures.isEmpty())
        assertEquals(listOf("TAKE_BACK", "control off", "off"), desk.taken())
        assertNull(device.pointer.value)
    }

    @Test
    fun `an accepted entry shows the pointer at its edge`() {
        ready()
        assertNull(device.pointer.value)
        enter(desk)
        assertEquals(listOf("accepted", "control on"), desk.taken())
        assertEquals(Controller("a", "Desk a"), device.view.value.controller)
        assertEquals(Point(3.0, 1_000.0), device.pointer.value)
        mouse(desk, x = 7)
        assertEquals(Point(10.0, 1_000.0), device.pointer.value)
        send(desk, MessageType.LEAVE)
        assertEquals(listOf("control off"), desk.taken())
        assertNull(device.pointer.value)
        assertNull(device.view.value.controller)
        mouse(desk, buttons = 1)
        send(desk, MessageType.LEAVE)
        assertTrue(gestures.isEmpty() && desk.taken().isEmpty())
    }

    @Test
    fun `one computer controls at a time and the others stay ready`() {
        ready()
        enter(desk)
        desk.taken()
        enter(other)
        assertEquals(listOf("refused"), other.taken())
        mouse(other, buttons = 1)
        send(other, MessageType.LEAVE)
        assertTrue(gestures.isEmpty())
        assertEquals("a", device.view.value.controller?.id)
        device.disconnected(desk)
        assertNull(device.view.value.controller)
        assertEquals(listOf("control off"), desk.taken())
        enter(other)
        assertEquals(listOf("accepted", "control on"), other.taken())
    }

    @Test
    fun `a second entry of the same computer starts anew`() {
        ready()
        enter(desk)
        mouse(desk, buttons = 1)
        desk.taken()
        enter(desk)
        assertEquals(listOf("accepted", "control on"), desk.taken().filter { it != "control off" })
        assertTrue(gestures.last() is Gesture.CancelFinger)
    }

    @Test
    fun `whatever takes the state from ready takes control back first`() {
        val ends = listOf<Pair<String, () -> Unit>>(
            "locked" to { device.lockChanged(true) },
            "off" to { device.stop() },
            "off" to { device.serviceStopped() },
            "off" to {
                desk.isAllowed = false
                device.refresh()
            }
        )
        ends.forEach { (state, end) ->
            ready()
            enter(desk)
            mouse(desk, buttons = 1)
            desk.taken()
            end()
            assertEquals(listOf("TAKE_BACK", "control off", state), desk.taken())
            assertNull(device.pointer.value)
            device.disconnected(desk)
            device.disconnected(other)
            gestures.lastOrNull()?.let { device.played(it.id, GestureResult.COMPLETED) }
            device.serviceStopped()
            device.lockChanged(false)
            device.allowAgain()
            desk.isAllowed = true
        }
    }

    @Test
    fun `a stop holds for every computer until the user allows it again`() {
        ready()
        enter(desk)
        mouse(desk, buttons = 1)
        device.stop()
        assertTrue(device.view.value.isStopped)
        assertEquals("off", other.taken().last())
        enter(desk)
        assertEquals("refused", desk.taken().last())
        assertFalse(device.allowAgain())
        assertTrue(device.view.value.isStopped)
        device.played(gestures.last().id, GestureResult.COMPLETED)
        assertTrue(device.allowAgain())
        assertFalse(device.view.value.isStopped)
        assertEquals(listOf("ready"), desk.taken())
        enter(desk)
        assertEquals("accepted", desk.taken().first())
        assertFalse(device.allowAgain())
    }

    @Test
    fun `a stop also works before anybody controls`() {
        device.stop()
        ready(state = "off")
        assertTrue(device.view.value.isStopped)
    }

    @Test
    fun `pushing over the edge it came from is told, not with a button held`() {
        ready()
        enter(desk)
        desk.taken()
        mouse(desk, x = -17)
        assertTrue(desk.taken().isEmpty())
        mouse(desk, buttons = 2, x = -100)
        assertTrue(desk.taken().isEmpty())
        mouse(desk, x = -1, y = 100)
        assertEquals(listOf("edge 0.55"), desk.taken())
        mouse(desk, x = 1_100)
        mouse(desk, y = -2_000)
        assertTrue(desk.taken().isEmpty())
        assertEquals("a", device.view.value.controller?.id)
    }

    @Test
    fun `an entry without an edge is left by no push`() {
        ready()
        send(desk, MessageType.ENTER, """{"fraction":0}""".encodeToByteArray())
        desk.taken()
        assertEquals(Point(500.0, 1_000.0), device.pointer.value)
        listOf(-3_000 to 0, 3_000 to 0, 0 to -3_000, 0 to 3_000).forEach { (x, y) -> mouse(desk, x = x, y = y) }
        assertTrue(desk.taken().isEmpty())
    }

    @Test
    fun `the edge keeps its number when the screen turns`() {
        ready()
        enter(desk)
        mouse(desk, buttons = 1, x = 497)
        desk.taken()
        device.screenChanged(Screen(2_001, 1_001, 1.0, 500))
        assertEquals(Point(1_000.0, 500.0), device.pointer.value)
        assertTrue(gestures.last() is Gesture.CancelFinger)
        device.played(gestures.last().id, GestureResult.COMPLETED)
        val before = gestures.size
        mouse(desk, buttons = 1, x = 5)
        mouse(desk)
        assertEquals(before, gestures.size)
        mouse(desk, x = -1_020)
        assertEquals(listOf("edge 0.5"), desk.taken())
    }

    @Test
    fun `more changes than fit take control back`() {
        ready()
        enter(desk)
        desk.taken()
        repeat(257) {
            keys(desk, "0029")
            keys(desk, "0000")
        }
        assertTrue(desk.taken().isEmpty())
        keys(desk, "0029")
        assertEquals(listOf("TAKE_BACK", "control off"), desk.taken())
    }

    @Test
    fun `buttons and keys become their actions once`() {
        ready()
        enter(desk)
        val expected = listOf(
            "0029" to DeviceAction.BACK, "0800" to DeviceAction.HOME, "8000" to DeviceAction.HOME,
            "042b" to DeviceAction.RECENT_APPS, "402b" to DeviceAction.RECENT_APPS
        )
        expected.forEach { (report, action) ->
            keys(desk, report)
            keys(desk, report)
            assertEquals(action, finishAction(), report)
            assertNull(finishAction(), report)
            keys(desk, "0000")
        }
        listOf("002b", "0004", "022b", "0101").forEach { keys(desk, it) }
        assertNull(finishAction())
        val media = mapOf(
            "e900" to DeviceAction.VOLUME_UP, "ea00" to DeviceAction.VOLUME_DOWN, "e200" to DeviceAction.MUTE, "cd00" to DeviceAction.PLAY_OR_PAUSE,
            "b700" to DeviceAction.STOP, "b500" to DeviceAction.NEXT, "b600" to DeviceAction.PREVIOUS
        )
        media.forEach { (usage, action) ->
            report(desk, "03$usage")
            report(desk, "03$usage")
            assertEquals(action, finishAction(), usage)
            assertNull(finishAction(), usage)
            report(desk, "030000")
        }
        report(desk, "032302")
        mouse(desk, buttons = 8)
        assertEquals(DeviceAction.BACK, finishAction())
        mouse(desk, buttons = 0x14)
        assertNull(finishAction())
        assertEquals("a", device.view.value.controller?.id)
    }

    @Test
    fun `too many keys at once do not press one twice`() {
        ready()
        enter(desk)
        keys(desk, "0029")
        assertEquals(DeviceAction.BACK, finishAction())
        report(desk, "010000010101010101")
        keys(desk, "0029")
        assertNull(finishAction())
    }

    @Test
    fun `reports are followed while the user touches the screen`() {
        ready()
        enter(desk)
        keys(desk, "0400")
        mouse(desk, buttons = 1, x = 100)
        device.played(gestures.last().id, GestureResult.CANCELLED)
        val before = gestures.size
        mouse(desk, x = 5)
        keys(desk, "0429")
        mouse(desk, buttons = 1)
        assertEquals(Point(108.0, 1_000.0), device.pointer.value)
        now += 1_000
        mouse(desk, buttons = 1, x = 5)
        assertEquals(before, gestures.size)
        mouse(desk)
        mouse(desk, buttons = 1)
        assertEquals(before + 1, gestures.size)
        assertEquals("a", device.view.value.controller?.id)
        assertFalse("TAKE_BACK" in desk.taken())
    }

    @Test
    fun `a gesture that Android refuses is told to the one that controls`() {
        ready()
        enter(desk)
        desk.taken()
        report(desk, "02000000000001ff")
        device.played(gestures.last().id, GestureResult.REFUSED)
        assertEquals(listOf("blocked true"), desk.taken())
        assertTrue(other.taken().isEmpty())
        device.played(gestures.last().id, GestureResult.COMPLETED)
        assertEquals(listOf("blocked false"), desk.taken())
    }

    @Test
    fun `text and unknown keys do nothing while typing is not there`() {
        ready()
        enter(desk)
        desk.taken()
        send(desk, MessageType.WRITE, "secret".encodeToByteArray())
        keys(desk, "0004")
        assertTrue(gestures.isEmpty() && desk.taken().isEmpty())
    }

    @Test
    fun `a button is played before the movement of its report`() {
        ready()
        enter(desk)
        mouse(desk, buttons = 1, x = 10)
        assertEquals(Point(3.0, 1_000.0), (gestures.single() as Gesture.Stroke).from)
        device.played(gestures.last().id, GestureResult.COMPLETED)
        assertEquals(Point(13.0, 1_000.0), (gestures.last() as Gesture.Stroke).to)
    }

    @Test
    fun `it is busy while a computer controls or a gesture runs`() {
        assertFalse(device.isBusy)
        ready()
        enter(desk)
        assertTrue(device.isBusy)
        mouse(desk, buttons = 1)
        send(desk, MessageType.LEAVE)
        assertTrue(device.isBusy)
        device.played(gestures.last().id, GestureResult.COMPLETED)
        assertFalse(device.isBusy)
    }

    private fun ready(state: String = "ready") {
        device.connected(desk)
        device.connected(other)
        device.serviceStarted(screen)
        assertEquals(state, desk.taken().last())
        assertEquals(state, other.taken().last())
    }

    private fun finishAction(): DeviceAction? {
        val last = gestures.lastOrNull() ?: return null
        gestures.clear()
        device.played(last.id, GestureResult.COMPLETED)
        return (last as Gesture.Action).action
    }

    private fun enter(peer: ControlPeer) = send(peer, MessageType.ENTER, """{"edge":0,"fraction":0.5}""".encodeToByteArray())

    private fun mouse(peer: Desk, buttons: Int = 0, x: Int = 0, y: Int = 0) = send(
        peer, MessageType.REPORT, byteArrayOf(2, buttons.toByte(), x.toByte(), (x shr 8).toByte(), y.toByte(), (y shr 8).toByte(), 0, 0)
    )

    private fun keys(peer: Desk, modifiersAndKey: String) = report(peer, "01" + modifiersAndKey.take(2) + "00" + modifiersAndKey.drop(2) + "0000000000")

    private fun report(peer: Desk, hex: String) = send(peer, MessageType.REPORT, hex.hexToByteArray())

    private fun send(peer: ControlPeer, type: MessageType, content: ByteArray = ByteArray(0)) = device.received(peer, Message(type, content))
}

package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.clipboard.ClipboardAnswer
import io.github.hlgaukll.lazycontrol.clipboard.ClipboardContent
import io.github.hlgaukll.lazycontrol.clipboard.SharedClipboard
import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.control.Screen
import io.github.hlgaukll.lazycontrol.manage.Battery
import io.github.hlgaukll.lazycontrol.manage.ManagedPcs
import io.github.hlgaukll.lazycontrol.manage.ManagedPhone
import io.github.hlgaukll.lazycontrol.manage.PcAction
import io.github.hlgaukll.lazycontrol.manage.RingPlayer
import java.util.concurrent.CopyOnWriteArrayList
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(60)
class LinkShareTest {
    private class Wires(val control: Connection, val data: Connection)

    private val clock = Clock { System.nanoTime() / 1_000_000 }
    private val higher = TestIdentities.higher
    private val taken = CopyOnWriteArrayList<ClipboardContent>()
    private val sound = CopyOnWriteArrayList<String>()
    private val player = object : RingPlayer {
        override fun start(number: Long) {
            sound += "start"
        }

        override fun stop() {
            sound += "stop"
        }
    }
    private val device = ControlledDevice({ }, clock)
    private val clipboard = SharedClipboard(clock) { _, content -> taken += content }
    private val phone = ManagedPhone(player, clock)
    private val pcs = ManagedPcs(clock)
    private val store = MemoryStore()
    private val peers = mutableListOf<FakePeer>()
    private lateinit var link: Link
    private var job: Job? = null

    @AfterEach
    fun stop() = runBlocking<Unit> {
        peers.forEach { it.close() }
        job?.cancelAndJoin()
    }

    private suspend fun start(change: KnownPc.() -> KnownPc = { this }, times: LinkTimes = quick): Int {
        store.saved = listOf(KnownPc(higher.id, "Desk").change())
        link = Link(TestIdentities.lower, { "Phone" }, store, LoopbackSockets(null), clock, TestHandler(), times, device, clipboard, phone, pcs)
        job = CoroutineScope(Dispatchers.Default).launch { link.run() }
        return link.port.until { it != null }!!
    }

    private suspend fun open(port: Int, version: Int = 4, kind: DeviceKind = DeviceKind.PC): Wires {
        val peer = FakePeer(higher, version, kind).also { peers += it }
        val control = peer.dial(port)
        control.send(peer.hello(Purpose.SESSION))
        control.readHello()
        val data = peer.dial(port)
        data.send(peer.hello(Purpose.DATA))
        data.readHello()
        return Wires(control, data)
    }

    private fun json(type: MessageType, text: String) = Message(type, text.encodeToByteArray())

    private suspend fun Connection.text(type: MessageType) = next(type).content.decodeToString()

    @Test
    fun `a text goes both ways while both sides allow it`() = runBlocking<Unit> {
        val wires = open(start())
        assertArrayEquals(byteArrayOf(0), wires.control.next(MessageType.CLIPBOARD_ON).content)
        wires.control.send(Message(MessageType.CLIPBOARD_ON, Flag.write(true)))
        clipboard.answers.until { it[higher.id] == ClipboardAnswer.TAKES }
        wires.data.send(json(MessageType.TEXT, "early"))
        assertTrue(clipboard.send(setOf(higher.id), ClipboardContent.Text("no")).isEmpty())
        link.allowClipboard(higher.id, getsClipboard = true, sendsClipboard = true)
        assertArrayEquals(byteArrayOf(1), wires.control.next(MessageType.CLIPBOARD_ON).content)
        assertEquals(setOf(higher.id), clipboard.send(setOf(higher.id), ClipboardContent.Text("from the phone")))
        assertEquals("from the phone", wires.data.text(MessageType.TEXT))
        wires.data.send(json(MessageType.TEXT, "from the PC"))
        eventually { taken.isNotEmpty() }
        assertEquals("from the PC", (taken.single() as ClipboardContent.Text).text)
    }

    @Test
    fun `wrong content closes the session only when it is taken`() = runBlocking<Unit> {
        val port = start()
        val ignored = open(port)
        ignored.data.send(Message(MessageType.PICTURE, byteArrayOf(1)))
        delay(300)
        assertEquals(1, link.connected.value.size)
        link.allowClipboard(higher.id, getsClipboard = false, sendsClipboard = true)
        ignored.data.send(Message(MessageType.PICTURE, byteArrayOf(1)))
        link.connected.until { it.isEmpty() }
        assertTrue(taken.isEmpty())
    }

    @Test
    fun `nothing is sent while a computer controls, and content is still taken`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val wires = open(start({ copy(controls = true, getsClipboard = true, sendsClipboard = true) }))
        wires.control.send(Message(MessageType.CLIPBOARD_ON, Flag.write(true)))
        clipboard.answers.until { it[higher.id] == ClipboardAnswer.TAKES }
        wires.control.send(json(MessageType.ENTER, """{"fraction":0.5}"""))
        wires.control.next(MessageType.ENTER_REPLY)
        assertTrue(clipboard.send(setOf(higher.id), ClipboardContent.Text("no")).isEmpty())
        wires.data.send(json(MessageType.TEXT, "yes"))
        eventually { taken.size == 1 }
        wires.control.send(Message(MessageType.LEAVE))
        device.view.until { it.controller == null }
        assertEquals(setOf(higher.id), clipboard.send(setOf(higher.id), ClipboardContent.Text("after")))
        assertEquals("after", wires.data.text(MessageType.TEXT))
    }

    @Test
    fun `an older computer gets no clipboard and no state of the phone but can be managed`() = runBlocking<Unit> {
        val wires = open(start({ copy(getsClipboard = true, sendsClipboard = true, managesPhone = true) }), version = 3)
        assertEquals("""{"allowed":false}""", wires.control.text(MessageType.MANAGE_STATE))
        wires.data.send(json(MessageType.TEXT, "no"))
        wires.control.send(json(MessageType.MANAGE, """{"request":1,"action":"ring"}"""))
        assertEquals("""{"request":1,"result":"refused","reason":"notAllowed"}""", wires.control.text(MessageType.MANAGE_REPLY))
        wires.control.send(json(MessageType.MANAGE_STATE, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":[]}"""))
        pcs.view.until { it[higher.id]?.state != null }
        assertEquals(ClipboardAnswer.MISSING, clipboard.answers.value[higher.id])
        assertFalse(MessageType.CLIPBOARD_ON in wires.control.collect(300))
        assertTrue(taken.isEmpty() && sound.isEmpty())
    }

    @Test
    fun `another phone gets nothing of this`() = runBlocking<Unit> {
        val wires = open(start({ copy(getsClipboard = true, sendsClipboard = true, managesPhone = true) }), kind = DeviceKind.PHONE)
        assertEquals("""{"allowed":false}""", wires.control.text(MessageType.MANAGE_STATE))
        wires.data.send(json(MessageType.TEXT, "no"))
        assertFalse(MessageType.CLIPBOARD_ON in wires.control.collect(300))
        assertTrue(taken.isEmpty() && pcs.view.value.isEmpty())
    }

    @Test
    fun `the phone rings for a computer and stops with its session`() = runBlocking<Unit> {
        phone.batteryChanged(Battery(64, false))
        val wires = open(start({ copy(managesPhone = true) }))
        assertTrue(""""battery":64""" in wires.control.text(MessageType.MANAGE_STATE))
        wires.control.send(json(MessageType.MANAGE, """{"request":1,"action":"ring"}"""))
        eventually { sound.size == 1 }
        phone.answered(1, true)
        assertEquals("""{"request":1,"result":"accepted"}""", wires.control.text(MessageType.MANAGE_REPLY))
        assertTrue(""""ringing":true""" in wires.control.text(MessageType.MANAGE_STATE))
        wires.control.close()
        eventually { sound.last() == "stop" }
        assertEquals(null, phone.ringing.value)
    }

    @Test
    fun `during a countdown the times are short and a silent computer is dropped`() = runBlocking<Unit> {
        val wires = open(start())
        wires.control.send(json(MessageType.MANAGE_STATE, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":[]}"""))
        pcs.view.until { it[higher.id]?.state != null }
        delay(1_300)
        assertEquals(1, link.connected.value.size)
        pcs.order(higher.id, PcAction.RESTART)
        assertEquals("""{"request":1,"action":"restart"}""", wires.control.text(MessageType.MANAGE))
        val start = System.nanoTime()
        val types = wires.control.collect(5_000)
        val passed = (System.nanoTime() - start) / 1_000_000
        assertTrue(passed in 800..1_600, "$passed ms")
        assertTrue(types.count { it == MessageType.ALIVE } in 3..5, "$types")
    }

    @Test
    fun `after a cancelled countdown the times are long again`() = runBlocking<Unit> {
        val wires = open(start())
        wires.control.send(json(MessageType.MANAGE_STATE, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":[]}"""))
        pcs.view.until { it[higher.id]?.state != null }
        pcs.order(higher.id, PcAction.SHUT_DOWN)
        wires.control.next(MessageType.MANAGE)
        wires.control.send(json(MessageType.MANAGE_REPLY, """{"request":1,"result":"accepted"}"""))
        wires.control.send(json(MessageType.MANAGE_REPLY, """{"request":1,"result":"cancelled"}"""))
        pcs.view.until { it[higher.id]?.ownCountdown == null && it[higher.id]?.notice != null }
        delay(1_500)
        assertEquals(1, link.connected.value.size)
    }

    @Test
    fun `the clipboard and managing count as rights`() {
        val none = KnownPc(higher.id, "Desk")
        for (more in listOf(none.copy(getsClipboard = true), none.copy(sendsClipboard = true), none.copy(managesPhone = true))) {
            assertTrue(more.hasMoreRightsThan(none))
            assertFalse(none.hasMoreRightsThan(more))
        }
    }
}

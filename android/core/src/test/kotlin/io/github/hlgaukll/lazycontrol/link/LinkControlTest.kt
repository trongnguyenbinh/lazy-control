package io.github.hlgaukll.lazycontrol.link

import io.github.hlgaukll.lazycontrol.control.Controller
import io.github.hlgaukll.lazycontrol.control.ControlledDevice
import io.github.hlgaukll.lazycontrol.control.Field
import io.github.hlgaukll.lazycontrol.control.FieldKind
import io.github.hlgaukll.lazycontrol.control.Gesture
import io.github.hlgaukll.lazycontrol.control.GestureResult
import io.github.hlgaukll.lazycontrol.control.KeyPress
import io.github.hlgaukll.lazycontrol.control.Screen
import io.github.hlgaukll.lazycontrol.control.TextPlayer
import io.github.hlgaukll.lazycontrol.control.WordChange
import java.io.IOException
import java.util.concurrent.CopyOnWriteArrayList
import kotlinx.coroutines.async
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeoutOrNull
import org.junit.jupiter.api.AfterEach
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.Timeout

@Timeout(60)
class LinkControlTest {
    private val gestures = CopyOnWriteArrayList<Gesture>()
    private val device = ControlledDevice({ gestures += it }, { System.nanoTime() / 1_000_000 })
    private val links = mutableListOf<TestLink>()
    private val peers = mutableListOf<FakePeer>()
    private val lower = TestIdentities.lower
    private val higher = TestIdentities.higher

    @AfterEach
    fun stop() = runBlocking {
        peers.forEach { it.close() }
        links.forEach { it.stop() }
    }

    @Test
    fun `a computer that may control enters, moves and leaves`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val a = link(known(higher))
        val control = peer(higher).openSession(a.address().port)
        assertEquals("""{"state":"off","typing":false}""", control.next(MessageType.CONTROL_STATE).content.decodeToString())
        a.link.allowControl(higher.id, true)
        assertTrue(a.store.saved.single().controls)
        assertEquals("""{"state":"ready","typing":false}""", control.next(MessageType.CONTROL_STATE).content.decodeToString())
        control.enter()
        assertArrayEquals(byteArrayOf(1), control.next(MessageType.ENTER_REPLY).content)
        assertEquals(Controller(higher.id, "Desk"), device.view.value.controller)
        control.send(Message(MessageType.REPORT, "02010a0000000000".hexToByteArray()))
        eventually { gestures.size == 1 }
        control.send(Message(MessageType.WRITE, "a".encodeToByteArray()))
        control.send(Message(MessageType.LEAVE))
        eventually { gestures.last() is Gesture.CancelFinger }
        a.connectedTo(higher)
    }

    @Test
    fun `during control the times are short, after it long again`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val a = link(known(higher, controls = true))
        val control = peer(higher).openSession(a.address().port)
        control.next(MessageType.CONTROL_STATE)
        control.enter()
        control.next(MessageType.ENTER_REPLY)
        val entered = System.nanoTime()
        assertEquals(MessageType.ALIVE, control.next(MessageType.ALIVE).type)
        assertTrue(since(entered) < 200)
        repeat(6) {
            delay(250)
            control.send(Message(MessageType.ALIVE))
        }
        assertEquals(Controller(higher.id, "Desk"), device.view.value.controller)
        control.send(Message(MessageType.LEAVE))
        delay(1_500)
        a.connectedTo(higher)
        control.enter()
        control.next(MessageType.ENTER_REPLY)
        val again = System.nanoTime()
        val heard = control.collect(5_000)
        assertTrue(since(again) in 900..1_600, "${since(again)} ms")
        assertTrue(heard.count { it == MessageType.ALIVE } in 3..5, "$heard")
        assertFalse(MessageType.TAKE_BACK in heard)
        eventually { device.view.value.controller == null }
    }

    @Test
    fun `closing the link takes control back and starting it again allows it`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val a = link(known(higher, controls = true) + KnownPc(TestIdentities.highest.id, "Other", controls = true))
        val control = peer(higher).openSession(a.address().port)
        val other = peer(TestIdentities.highest).openSession(a.address().port)
        other.next(MessageType.CONTROL_STATE)
        control.next(MessageType.CONTROL_STATE)
        control.enter()
        control.next(MessageType.ENTER_REPLY)
        control.send(Message(MessageType.REPORT, "0201000000000000".hexToByteArray()))
        eventually { gestures.size == 1 }
        val start = System.nanoTime()
        a.stop()
        assertTrue(since(start) < 1_000, "${since(start)} ms")
        assertTrue(gestures.last() is Gesture.CancelFinger)
        val messages = control.collect(5_000).filter { it != MessageType.ALIVE }
        assertEquals(listOf(MessageType.TAKE_BACK, MessageType.CONTROL_STATE), messages.takeLast(2))
        assertEquals("""{"state":"off","typing":false}""", other.next(MessageType.CONTROL_STATE).content.decodeToString())
        a.start()
        val again = peer(higher).openSession(a.address().port)
        assertEquals("""{"state":"ready","typing":false}""", again.next(MessageType.CONTROL_STATE).content.decodeToString())
    }

    @Test
    fun `closing the link waits until a slow computer has the last messages`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val a = link(known(higher, controls = true), quick.copy(controlSilence = 20_000, farewell = 20_000))
        val control = peer(higher).openSession(a.address().port)
        control.enter()
        control.next(MessageType.ENTER_REPLY)
        val large = Message(MessageType.WRITE, "\u1EA1".repeat(5_000).encodeToByteArray())
        while (withTimeoutOrNull(500) { a.link.send(higher.id, large) } != null) assertTrue(a.link.connected.value.size == 1)
        val closing = async { a.stop() }
        eventually { device.view.value.controller == null }
        delay(300)
        assertTrue(closing.isActive)
        val messages = control.collect(10_000).filter { it == MessageType.TAKE_BACK || it == MessageType.CONTROL_STATE }
        assertEquals(listOf(MessageType.TAKE_BACK, MessageType.CONTROL_STATE), messages)
        closing.await()
    }

    @Test
    fun `a held key repeats while the link runs and ends with control`() = runBlocking<Unit> {
        val texts = CopyOnWriteArrayList<String>()
        val player = object : TextPlayer {
            override fun commit(text: String) {
                texts += text
            }

            override fun replace(change: WordChange) = Unit

            override fun press(key: KeyPress) = Unit

            override fun performAction() = Unit
        }
        val typing = ControlledDevice({ }, { System.nanoTime() / 1_000_000 }, player)
        typing.typingChanged(true)
        typing.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        typing.fieldChanged(Field(FieldKind.TEXT, hasAction = false))
        val a = TestLink(lower, null, known(higher, controls = true), controlled = typing).also { links += it }
        a.start()
        val control = peer(higher).openSession(a.address().port)
        assertEquals("""{"state":"ready","typing":true}""", control.next(MessageType.CONTROL_STATE).content.decodeToString())
        control.enter()
        control.next(MessageType.ENTER_REPLY)
        control.send(Message(MessageType.WRITE, "text".encodeToByteArray()))
        control.send(Message(MessageType.REPORT, "010000040000000000".hexToByteArray()))
        eventually { texts.size >= 5 }
        control.send(Message(MessageType.LEAVE))
        eventually { typing.view.value.controller == null }
        val typed = texts.toList()
        assertEquals(listOf("text", "a", "a"), typed.take(3))
        delay(300)
        assertEquals(typed, texts.toList())
    }

    @Test
    fun `computers of older versions and phones cannot control`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val a = link(known(higher, controls = true))
        listOf(FakePeer(higher, 3), FakePeer(higher, 4, DeviceKind.PHONE)).forEach { peer ->
            peers += peer
            val control = peer.openSession(a.address().port)
            control.enter()
            assertArrayEquals(byteArrayOf(0), control.next(MessageType.ENTER_REPLY).content)
            control.send(Message(MessageType.REPORT, "02010a0000000000".hexToByteArray()))
            assertFalse(MessageType.CONTROL_STATE in control.collect(300))
            peer.close()
            a.link.connected.until { it.isEmpty() }
        }
        assertTrue(gestures.isEmpty())
    }

    @Test
    fun `a removed computer and an invalid message end control`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val a = link(known(higher, controls = true))
        val control = peer(higher).openSession(a.address().port)
        control.enter()
        control.next(MessageType.ENTER_REPLY)
        control.send(Message(MessageType.REPORT, ByteArray(8)))
        eventually { device.view.value.controller == null }
        a.link.connected.until { it.isEmpty() }
        val second = peer(higher).openSession(a.address().port)
        second.enter()
        second.next(MessageType.ENTER_REPLY)
        a.link.forget(higher.id)
        eventually { device.view.value.controller == null }
    }

    @Test
    fun `no right is given while a computer controls`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val a = link(known(higher, controls = true) + KnownPc(TestIdentities.highest.id, "Other", sendsFiles = true))
        val control = peer(higher).openSession(a.address().port)
        control.enter()
        control.next(MessageType.ENTER_REPLY)
        val other = TestIdentities.highest.id
        assertTrue(runCatching { a.link.allowControl(other, true) }.exceptionOrNull() is IOException)
        assertTrue(runCatching { a.link.allow(other, getsFiles = true, sendsFiles = true) }.exceptionOrNull() is IOException)
        a.link.allow(other, getsFiles = false, sendsFiles = true)
        a.link.allow(other, getsFiles = false, sendsFiles = false)
        assertEquals(KnownPc(other, "Other"), a.link.known.value.single { it.id == other })
        a.link.allowControl(higher.id, false)
        control.next(MessageType.TAKE_BACK)
        assertEquals("""{"state":"off","typing":false}""", control.next(MessageType.CONTROL_STATE).content.decodeToString())
        a.link.allowControl(other, true)
    }

    @Test
    fun `pairing cannot be confirmed by the one that controls`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val a = link(known(higher, controls = true))
        val control = peer(higher).openSession(a.address().port)
        val b = TestLink(TestIdentities.highest).also { links += it }
        b.start()
        a.link.isPairingOpen = true
        val result = async { b.link.pair(a.address(), null) }
        a.link.pairing.until { it?.digits != null }
        b.link.pairing.until { it?.digits != null }
        control.enter()
        control.next(MessageType.ENTER_REPLY)
        a.confirm()
        delay(200)
        assertFalse(a.link.pairing.value!!.isConfirmed)
        control.send(Message(MessageType.LEAVE))
        eventually { device.view.value.controller == null }
        a.confirm()
        b.confirm()
        assertEquals(PairingResult.PAIRED, result.await())
    }

    @Test
    fun `pairing again leaves the right to control on`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val a = link(listOf(KnownPc(higher.id, "Old", getsFiles = true, controls = true)))
        val b = TestLink(higher).also { links += it }
        b.start()
        a.link.isPairingOpen = true
        val result = async { b.link.pair(a.address(), null) }
        listOf(a, b).forEach { link ->
            link.link.pairing.until { it?.digits != null }
            link.confirm()
        }
        assertEquals(PairingResult.PAIRED, result.await())
        eventually { a.store.saved.single().name == "Phone" }
        assertTrue(a.store.saved.single().getsFiles)
        assertTrue(a.store.saved.single().controls)
    }

    @Test
    fun `an answer to a gesture may come from any thread`() = runBlocking<Unit> {
        device.serviceStarted(Screen(1_000, 2_000, 1.0, 500))
        val a = link(known(higher, controls = true))
        val control = peer(higher).openSession(a.address().port)
        control.enter()
        control.next(MessageType.ENTER_REPLY)
        val answering = async(kotlinx.coroutines.Dispatchers.Default) {
            var answered = 0
            while (answered < 200) {
                val gesture = gestures.getOrNull(answered)
                if (gesture == null) delay(1) else device.played(gesture.id, GestureResult.COMPLETED).also { answered++ }
            }
        }
        repeat(100) {
            control.send(Message(MessageType.REPORT, "0201000000000000".hexToByteArray()))
            control.send(Message(MessageType.REPORT, "0200000000000000".hexToByteArray()))
        }
        kotlinx.coroutines.withTimeout(10_000) { answering.await() }
        assertEquals(200, gestures.size)
        assertEquals(List(200) { it % 2 == 0 }, gestures.map { (it as Gesture.Stroke).staysDown })
    }

    private fun since(start: Long) = (System.nanoTime() - start) / 1_000_000

    private suspend fun Connection.enter() = send(Message(MessageType.ENTER, """{"edge":0,"fraction":0.5}""".encodeToByteArray()))

    private fun known(identity: Identity, controls: Boolean = false) = listOf(KnownPc(identity.id, "Desk", controls = controls))

    private fun peer(identity: Identity) = FakePeer(identity).also { peers += it }

    private suspend fun link(known: List<KnownPc>, times: LinkTimes = quick) = TestLink(lower, null, known, times, controlled = device).also {
        links += it
        it.start()
    }
}
